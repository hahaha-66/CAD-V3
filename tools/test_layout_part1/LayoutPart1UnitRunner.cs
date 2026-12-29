using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;
using PureCS.Core.Layout;

namespace PureCS.Tools.LayoutPart1Unit
{
    public static class LayoutPart1UnitRunner
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int _passed;
        private static int _failed;

        public static int Main(string[] args)
        {
            try
            {
                TestProfileClearance();
                TestMergeXSpans();
                TestRectangleProfileInvariants();
                TestLShapeProfileInvariants();
                TestForceBBoxCollapsesLShape();
                TestGapKernelSymmetry();
                TestBuildFrontierFlatAndSpike();
                TestDilationCacheCoversProfile();
                TestPlaceOnBoardEmptyAndMinX();
                TestPlaceOnBoardOutOfBoundsReturnsNull();
                TestSequentialPlacementZeroOverlap();
                TestMinLegalXMultiRespectsForbidden();
                TestMarkBoardUpdatesFreeStats();
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("UNIT FAIL: unhandled_exception :: " + ex.ToString());
            }

            Console.WriteLine(string.Format(
                Inv,
                "SUMMARY: passed={0} failed={1} total={2}",
                _passed,
                _failed,
                _passed + _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("UNIT PASS: " + name + " :: " + detail);
            }
            else
            {
                _failed++;
                Console.WriteLine("UNIT FAIL: " + name + " :: " + detail);
            }
        }

        private static bool Near(double a, double b, double tol)
        {
            return Math.Abs(a - b) <= tol;
        }

        private static LayoutPiece MakePolyPiece(
            string handle,
            List<Point2D> pts,
            Dictionary<string, List<Point2D>> vertices)
        {
            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxX = double.MinValue;
            double maxY = double.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                if (pts[i].X < minX) minX = pts[i].X;
                if (pts[i].Y < minY) minY = pts[i].Y;
                if (pts[i].X > maxX) maxX = pts[i].X;
                if (pts[i].Y > maxY) maxY = pts[i].Y;
            }
            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.LL = new Point2D(minX, minY);
            c.UR = new Point2D(maxX, maxY);
            c.Bulges = new List<double>();
            vertices[handle] = pts;

            LayoutPiece piece = new LayoutPiece();
            piece.Label = handle;
            piece.Width = maxX - minX;
            piece.Height = maxY - minY;
            piece.RotatedBBox = new BBox(minX, minY, maxX, maxY);
            piece.RotationAngle = 0.0;
            piece.RotationPoint = new Point2D(minX, minY);
            piece.Members = new List<ScanContour>();
            piece.Members.Add(c);
            return piece;
        }

        private static List<Point2D> RectPts(double x0, double y0, double w, double h)
        {
            List<Point2D> pts = new List<Point2D>();
            pts.Add(new Point2D(x0, y0));
            pts.Add(new Point2D(x0 + w, y0));
            pts.Add(new Point2D(x0 + w, y0 + h));
            pts.Add(new Point2D(x0, y0 + h));
            return pts;
        }

        private static List<Point2D> LShapePts(double w, double h, double leg)
        {
            // Full width w along bottom [0, leg], narrow leg along left [leg, h]
            List<Point2D> pts = new List<Point2D>();
            pts.Add(new Point2D(0.0, 0.0));
            pts.Add(new Point2D(w, 0.0));
            pts.Add(new Point2D(w, leg));
            pts.Add(new Point2D(leg, leg));
            pts.Add(new Point2D(leg, h));
            pts.Add(new Point2D(0.0, h));
            return pts;
        }

        private static BoardState MakeEmptyBoard(double innerW, int bandCount, double pieceGap, double step)
        {
            BoardState board = new BoardState();
            board.Occupancy = new List<double>(bandCount);
            board.Forbidden = new List<List<Span2D>>(bandCount);
            for (int i = 0; i < bandCount; i++)
            {
                board.Occupancy.Add(0.0);
                board.Forbidden.Add(new List<Span2D>());
            }
            board.InnerW = innerW;
            board.Step = step;
            board.PieceGap = pieceGap;
            board.Kernel = ProfileAndFrontier._gap_kernel(
                ProfileAndFrontier._profile_clearance(pieceGap, 0.0), step);
            board.Frontier = ProfileAndFrontier._build_frontier(board.Occupancy, board.Kernel);
            ProfileAndFrontier._update_board_free_stats(board);
            return board;
        }

        private static void TestProfileClearance()
        {
            double c0 = ProfileAndFrontier._profile_clearance(0.0, 0.0);
            double cExtra = ProfileAndFrontier._profile_clearance(0.0, 2.5);
            double cSmall = ProfileAndFrontier._profile_clearance(0.5, 0.0);
            double cStd = ProfileAndFrontier._profile_clearance(15.0, 0.0);
            bool ok = Near(c0, 0.0, 1.0e-9) &&
                Near(cExtra, 2.5, 1.0e-9) &&
                Near(cSmall, 1.0, 1.0e-9) &&
                Near(cStd, 15.75, 1.0e-9) &&
                cSmall < cStd;
            Check("profile_clearance", ok,
                string.Format(Inv, "c0={0} cExtra={1} cSmall={2} cStd={3}", c0, cExtra, cSmall, cStd));
        }

        private static void TestMergeXSpans()
        {
            List<Span2D> raw = new List<Span2D>();
            raw.Add(new Span2D(30.0, 10.0));
            raw.Add(new Span2D(25.0, 40.0));
            raw.Add(new Span2D(40.5, 50.0));
            raw.Add(new Span2D(80.0, 90.0));
            List<Span2D> merged = ProfileAndFrontier._merge_x_spans(raw, 1.0, false);
            bool ok = merged.Count == 2 &&
                Near(merged[0].Start, 10.0, 1.0e-9) &&
                Near(merged[0].End, 50.0, 1.0e-9) &&
                Near(merged[1].Start, 80.0, 1.0e-9) &&
                Near(merged[1].End, 90.0, 1.0e-9);
            Check("merge_x_spans", ok, "merged_count=" + merged.Count.ToString(Inv));
        }

        private static void TestRectangleProfileInvariants()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double w = 100.0;
            double h = 60.0;
            double step = 2.0;
            LayoutPiece piece = MakePolyPiece("RECT", RectPts(10.0, 20.0, w, h), verts);
            PieceProfile profile = ProfileAndFrontier._piece_profile(piece, verts, step, false);
            bool boundsOk = true;
            for (int i = 0; i < profile.Left.Count; i++)
            {
                if (profile.Left[i].HasValue && profile.Right[i].HasValue)
                {
                    if (!Near(profile.Left[i].Value, 0.0, 0.5) || !Near(profile.Right[i].Value, w, 0.5))
                    {
                        boundsOk = false;
                        break;
                    }
                }
            }
            bool areaOk = profile.ProfileArea.HasValue && Near(profile.ProfileArea.Value, w * h, w * step * 2.0);
            bool ok = !profile.IsNonrect && !profile.HasMulti && boundsOk && areaOk && profile.Left.Count > 0;
            Check("rectangle_profile_invariants", ok,
                string.Format(Inv, "bands={0} nonrect={1} area={2}",
                    profile.Left.Count, profile.IsNonrect,
                    profile.ProfileArea.HasValue ? profile.ProfileArea.Value.ToString("F1", Inv) : "null"));
        }

        private static void TestLShapeProfileInvariants()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double w = 120.0;
            double h = 100.0;
            double leg = 30.0;
            double step = 2.0;
            LayoutPiece piece = MakePolyPiece("LSHAPE", LShapePts(w, h, leg), verts);
            PieceProfile profile = ProfileAndFrontier._piece_profile(piece, verts, step, false);
            double expectedArea = w * leg + leg * (h - leg);
            double bboxArea = w * h;
            double bottomRight = profile.Right[0].HasValue ? profile.Right[0].Value : -1.0;
            double topRight = profile.Right[profile.Right.Count - 2].HasValue
                ? profile.Right[profile.Right.Count - 2].Value
                : -1.0;
            bool ok = profile.IsNonrect &&
                bottomRight > topRight + 50.0 &&
                profile.ProfileArea.HasValue &&
                profile.ProfileArea.Value < bboxArea * 0.8 &&
                Near(profile.ProfileArea.Value, expectedArea, w * step * 2.5);
            Check("lshape_profile_invariants", ok,
                string.Format(Inv, "nonrect={0} bottomR={1:F1} topR={2:F1} area={3:F1}",
                    profile.IsNonrect, bottomRight, topRight,
                    profile.ProfileArea.HasValue ? profile.ProfileArea.Value : -1.0));
        }

        private static void TestForceBBoxCollapsesLShape()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            LayoutPiece piece = MakePolyPiece("LBBOX", LShapePts(120.0, 100.0, 30.0), verts);
            PieceProfile bboxProfile = ProfileAndFrontier._piece_profile(piece, verts, 2.0, true);
            bool allFull = true;
            for (int i = 0; i < bboxProfile.Right.Count; i++)
            {
                if (bboxProfile.Right[i].HasValue && !Near(bboxProfile.Right[i].Value, 120.0, 0.5))
                {
                    allFull = false;
                    break;
                }
            }
            Check("force_bbox_collapses_lshape", !bboxProfile.IsNonrect && allFull,
                "nonrect=" + bboxProfile.IsNonrect + " allFull=" + allFull);
        }

        private static void TestGapKernelSymmetry()
        {
            List<KernelBand> kernel = ProfileAndFrontier._gap_kernel(10.0, 2.0);
            bool hasZero = false;
            bool symmetric = true;
            Dictionary<int, double> map = new Dictionary<int, double>();
            for (int i = 0; i < kernel.Count; i++)
            {
                map[kernel[i].Offset] = kernel[i].Required;
                if (kernel[i].Offset == 0 && Near(kernel[i].Required, 10.0, 1.0e-9))
                {
                    hasZero = true;
                }
            }
            foreach (KeyValuePair<int, double> pair in map)
            {
                double mirror;
                if (!map.TryGetValue(-pair.Key, out mirror) || !Near(pair.Value, mirror, 1.0e-9))
                {
                    symmetric = false;
                    break;
                }
            }
            Check("gap_kernel_symmetry", kernel.Count > 1 && hasZero && symmetric,
                "count=" + kernel.Count.ToString(Inv) + " hasZero=" + hasZero + " sym=" + symmetric);
        }

        private static void TestBuildFrontierFlatAndSpike()
        {
            List<KernelBand> kernel = ProfileAndFrontier._gap_kernel(10.0, 2.0);
            List<double> flat = new List<double>();
            for (int i = 0; i < 20; i++) flat.Add(50.0);
            List<double> flatFrontier = ProfileAndFrontier._build_frontier(flat, kernel);
            bool flatOk = true;
            for (int i = 0; i < flatFrontier.Count; i++)
            {
                if (!Near(flatFrontier[i], 60.0, 1.0e-9))
                {
                    flatOk = false;
                    break;
                }
            }

            List<double> spike = new List<double>();
            for (int i = 0; i < 20; i++) spike.Add(0.0);
            spike[10] = 100.0;
            List<double> spikeFrontier = ProfileAndFrontier._build_frontier(spike, kernel);
            bool spikeOk = Near(spikeFrontier[10], 110.0, 1.0e-9) &&
                spikeFrontier[9] > 100.0 &&
                spikeFrontier[11] > 100.0 &&
                Near(spikeFrontier[0], 10.0, 1.0e-9);
            Check("build_frontier_flat_and_spike", flatOk && spikeOk,
                string.Format(Inv, "flatOk={0} s9={1:F2} s10={2:F2} s0={3:F2}",
                    flatOk, spikeFrontier[9], spikeFrontier[10], spikeFrontier[0]));
        }

        private static void TestDilationCacheCoversProfile()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double step = 2.0;
            LayoutPiece piece = MakePolyPiece("LDIL", LShapePts(100.0, 80.0, 25.0), verts);
            PieceProfile profile = ProfileAndFrontier._piece_profile(piece, verts, step, false);
            List<KernelBand> kernel = ProfileAndFrontier._gap_kernel(10.0, step);
            DilationResult dil = PlacementAndDilation._profile_dilation_cache(profile, kernel, step, false);
            bool covered = dil != null &&
                !dil.IsMulti &&
                dil.KPad > 0 &&
                dil.LocalLo != null &&
                dil.LocalHi != null &&
                dil.LocalLo.Count >= profile.Left.Count &&
                dil.LocalHi.Count == dil.LocalLo.Count;
            bool widerThanProfile = covered;
            if (covered)
            {
                int centerIdx = dil.KPad;
                if (centerIdx >= 0 && centerIdx < dil.LocalHi.Count && profile.Right[0].HasValue)
                {
                    widerThanProfile = dil.LocalHi[centerIdx].HasValue &&
                        dil.LocalHi[centerIdx].Value >= profile.Right[0].Value + 9.9;
                }
            }
            Check("dilation_cache_covers_profile", covered && widerThanProfile,
                covered
                    ? string.Format(Inv, "kPad={0} len={1} wider={2}", dil.KPad, dil.LocalLo.Count, widerThanProfile)
                    : "null_or_short");
        }

        private static void TestPlaceOnBoardEmptyAndMinX()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double step = 2.0;
            LayoutPiece piece = MakePolyPiece("P1", RectPts(0.0, 0.0, 100.0, 80.0), verts);
            piece.Profile = ProfileAndFrontier._piece_profile(piece, verts, step, false);
            LayoutOptions opts = new LayoutOptions();
            opts.InnerW = 500.0;
            opts.InnerH = 400.0;
            opts.PieceGap = 10.0;
            BoardState board = MakeEmptyBoard(opts.InnerW, (int)(opts.InnerH / step) + 2, opts.PieceGap, step);

            double clearance = ProfileAndFrontier._profile_clearance(opts.PieceGap, 0.0);
            PlacementSpot s0 = PlacementAndDilation._place_on_board(board, piece, opts, 0.0);
            PlacementSpot s50 = PlacementAndDilation._place_on_board(board, piece, opts, 50.0);
            bool ok = s0 != null && Near(s0.X, clearance, 1.0e-6) && s0.BaseBand == 0 &&
                s50 != null && Near(s50.X, 50.0, 1.0e-6) && s50.BaseBand == 0;
            Check("place_on_board_empty_and_minx", ok,
                string.Format(Inv, "s0=({0},{1}) s50=({2},{3}) clearance={4}",
                    s0 == null ? -1 : s0.X, s0 == null ? -1 : s0.BaseBand,
                    s50 == null ? -1 : s50.X, s50 == null ? -1 : s50.BaseBand,
                    clearance));
        }

        private static void TestPlaceOnBoardOutOfBoundsReturnsNull()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double step = 2.0;
            LayoutPiece piece = MakePolyPiece("BIG", RectPts(0.0, 0.0, 200.0, 100.0), verts);
            piece.Profile = ProfileAndFrontier._piece_profile(piece, verts, step, false);
            LayoutOptions opts = new LayoutOptions();
            opts.InnerW = 300.0;
            opts.InnerH = 300.0;
            opts.PieceGap = 10.0;
            BoardState board = MakeEmptyBoard(opts.InnerW, (int)(opts.InnerH / step) + 2, opts.PieceGap, step);

            PlacementSpot overflowX = PlacementAndDilation._place_on_board(board, piece, opts, 150.0);
            LayoutPiece tall = MakePolyPiece("TALL", RectPts(0.0, 0.0, 50.0, 500.0), verts);
            tall.Profile = ProfileAndFrontier._piece_profile(tall, verts, step, false);
            PlacementSpot overflowY = PlacementAndDilation._place_on_board(board, tall, opts, 0.0);
            Check("place_on_board_oob_returns_null", overflowX == null && overflowY == null,
                "overflowX=" + (overflowX == null) + " overflowY=" + (overflowY == null));
        }

        private static void TestSequentialPlacementZeroOverlap()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double step = 2.0;
            LayoutOptions opts = new LayoutOptions();
            opts.InnerW = 500.0;
            opts.InnerH = 300.0;
            opts.PieceGap = 10.0;
            BoardState board = MakeEmptyBoard(opts.InnerW, (int)(opts.InnerH / step) + 2, opts.PieceGap, step);

            LayoutPiece p1 = MakePolyPiece("A", RectPts(0.0, 0.0, 100.0, 100.0), verts);
            p1.Profile = ProfileAndFrontier._piece_profile(p1, verts, step, false);
            LayoutPiece p2 = MakePolyPiece("B", RectPts(0.0, 0.0, 100.0, 100.0), verts);
            p2.Profile = ProfileAndFrontier._piece_profile(p2, verts, step, false);

            PlacementSpot s1 = PlacementAndDilation._place_on_board(board, p1, opts, 0.0);
            if (s1 != null)
            {
                PlacementAndDilation._mark_board(board, p1, s1.X, s1.BaseBand);
            }
            PlacementSpot s2 = PlacementAndDilation._place_on_board(board, p2, opts, 0.0);
            if (s2 != null)
            {
                PlacementAndDilation._mark_board(board, p2, s2.X, s2.BaseBand);
            }

            bool noOverlap = false;
            if (s1 != null && s2 != null)
            {
                double x1_0 = s1.X;
                double y1_0 = s1.BaseBand * step;
                double x1_1 = x1_0 + p1.Width;
                double y1_1 = y1_0 + p1.Height;
                double x2_0 = s2.X;
                double y2_0 = s2.BaseBand * step;
                double x2_1 = x2_0 + p2.Width;
                double y2_1 = y2_0 + p2.Height;
                double sepX = Math.Max(x1_0 - x2_1, x2_0 - x1_1);
                double sepY = Math.Max(y1_0 - y2_1, y2_0 - y1_1);
                noOverlap = Math.Max(sepX, sepY) >= opts.PieceGap - 0.5;
            }
            Check("sequential_placement_zero_overlap", s1 != null && s2 != null && noOverlap,
                s1 != null && s2 != null
                    ? string.Format(Inv, "s1=({0:F1},{1:F1}) s2=({2:F1},{3:F1})",
                        s1.X, s1.BaseBand * step, s2.X, s2.BaseBand * step)
                    : "placement_null");
        }

        private static void TestMinLegalXMultiRespectsForbidden()
        {
            List<BandMulti> rows = new List<BandMulti>();
            List<Span2D> segs = new List<Span2D>();
            segs.Add(new Span2D(0.0, 20.0));
            rows.Add(new BandMulti(0, segs));

            List<List<Span2D>> forbidden = new List<List<Span2D>>();
            List<Span2D> f0 = new List<Span2D>();
            f0.Add(new Span2D(10.0, 40.0));
            forbidden.Add(f0);

            double x = ProfileAndFrontier._min_legal_x_multi(
                0, rows, forbidden, 0.0, 200.0, null, null, null);
            bool ok = Near(x, 40.0, 1.0e-6);
            Check("min_legal_x_multi_forbidden", ok, "x=" + x.ToString("F3", Inv));
        }

        private static void TestMarkBoardUpdatesFreeStats()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double step = 2.0;
            LayoutOptions opts = new LayoutOptions();
            opts.InnerW = 400.0;
            opts.InnerH = 200.0;
            opts.PieceGap = 10.0;
            BoardState board = MakeEmptyBoard(opts.InnerW, (int)(opts.InnerH / step) + 2, opts.PieceGap, step);
            double initialFreeArea = board.FreeArea.HasValue ? board.FreeArea.Value : 0.0;
            double initialUsed = board.LiveUsedWidth.HasValue ? board.LiveUsedWidth.Value : 0.0;

            LayoutPiece p = MakePolyPiece("M1", RectPts(0.0, 0.0, 100.0, 60.0), verts);
            p.Profile = ProfileAndFrontier._piece_profile(p, verts, step, false);
            PlacementAndDilation._mark_board(board, p, 0.0, 0);
            ProfileAndFrontier._update_board_free_stats(board);

            double afterFreeArea = board.FreeArea.HasValue ? board.FreeArea.Value : 0.0;
            double afterUsed = board.LiveUsedWidth.HasValue ? board.LiveUsedWidth.Value : 0.0;
            bool ok = afterUsed >= 99.0 &&
                afterUsed > initialUsed &&
                afterFreeArea < initialFreeArea;
            Check("mark_board_updates_free_stats", ok,
                string.Format(Inv, "used={0:F1}->{1:F1} freeArea={2:F0}->{3:F0}",
                    initialUsed, afterUsed, initialFreeArea, afterFreeArea));
        }
    }
}
