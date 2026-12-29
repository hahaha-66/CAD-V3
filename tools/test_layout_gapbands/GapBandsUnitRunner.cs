using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;
using PureCS.Core.Layout;

namespace PureCS.Tools.GapBandsUnit
{
    public static class GapBandsUnitRunner
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int _passed;
        private static int _failed;

        public static int Main(string[] args)
        {
            try
            {
                TestThresholdsZeroAndNegativeGap();
                TestThresholdsModesOrdering();
                TestGlobalOutlineBandsRect();
                TestGlobalOutlineBandsMultiDisjoint();
                TestSpansMinHGap();
                TestGlobalBandsMinGapNormalAndFast();
                TestGlobalBandsMinGapLShapeOffset();
                TestBandsInteriorOverlap();
                TestPreverifyCleanBoard();
                TestPreverifyDetectsTooCloseViolation();
                TestPreverifyDetectsOverlapInZeroGapMode();
                TestPackWithPreverifyHealClean();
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

        private static List<Point2D> RectPts(double x0, double y0, double x1, double y1)
        {
            List<Point2D> pts = new List<Point2D>();
            pts.Add(new Point2D(x0, y0));
            pts.Add(new Point2D(x1, y0));
            pts.Add(new Point2D(x1, y1));
            pts.Add(new Point2D(x0, y1));
            return pts;
        }

        private static BoardItemPart2 MakeBoardRectItem(
            string label,
            string handle,
            double x0,
            double y0,
            double x1,
            double y1,
            Dictionary<string, List<Point2D>> vertices)
        {
            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.LL = new Point2D(x0, y0);
            c.UR = new Point2D(x1, y1);
            c.Bulges = new List<double>();
            vertices[handle] = RectPts(x0, y0, x1, y1);

            BoardItemPart2 item = new BoardItemPart2();
            item.Label = label;
            item.Width = x1 - x0;
            item.Height = y1 - y0;
            item.RotatedBBox = new BBox(x0, y0, x1, y1);
            item.ShapeTarget = new BBox(x0, y0, x1, y1);
            item.RotationAngle = 0.0;
            item.RotationPoint = new Point2D(x0, y0);
            item.ShapeDx = 0.0;
            item.ShapeDy = 0.0;
            item.Members = new List<ScanContour>();
            item.Members.Add(c);
            return item;
        }

        private static void TestThresholdsZeroAndNegativeGap()
        {
            GapCheckThresholds t0 = GapBandsAndVerify.gap_check_thresholds(0.0, "preverify");
            GapCheckThresholds tNull = GapBandsAndVerify.gap_check_thresholds((double?)null, "preverify");
            GapCheckThresholds tNeg = GapBandsAndVerify.gap_check_thresholds(-5.0, "validate");
            bool ok = t0.ZeroGapMode && Near(t0.Threshold, 0.5, 1.0e-9) && Near(t0.OverlapTol, 0.5, 1.0e-9) &&
                tNull.ZeroGapMode && tNeg.ZeroGapMode;
            Check("thresholds_zero_and_negative", ok,
                string.Format(Inv, "t0=({0},{1}) tNull={2} tNeg={3}",
                    t0.ZeroGapMode, t0.Threshold, tNull.ZeroGapMode, tNeg.ZeroGapMode));
        }

        private static void TestThresholdsModesOrdering()
        {
            GapCheckThresholds tVal = GapBandsAndVerify.gap_check_thresholds(15.0, "validate");
            GapCheckThresholds tPre = GapBandsAndVerify.gap_check_thresholds(15.0, "preverify");
            GapCheckThresholds tCad = GapBandsAndVerify.gap_check_thresholds(15.0, "cad_verify");
            bool ok = !tVal.ZeroGapMode && !tPre.ZeroGapMode && !tCad.ZeroGapMode &&
                Near(tVal.Threshold, 14.95, 1.0e-6) &&
                Near(tPre.Threshold, 14.85, 1.0e-6) &&
                Near(tCad.Threshold, 14.40, 1.0e-6) &&
                tVal.Threshold > tPre.Threshold &&
                tPre.Threshold > tCad.Threshold;
            Check("thresholds_modes_ordering", ok,
                string.Format(Inv, "val={0:F2} pre={1:F2} cad={2:F2}",
                    tVal.Threshold, tPre.Threshold, tCad.Threshold));
        }

        private static void TestGlobalOutlineBandsRect()
        {
            double step = 5.0;
            Dictionary<int, double[]> bands = GapBandsAndVerify._global_outline_bands(
                RectPts(10.0, 0.0, 110.0, 50.0), step);
            bool boundsOk = bands.Count >= 9;
            foreach (KeyValuePair<int, double[]> kv in bands)
            {
                if (!Near(kv.Value[0], 10.0, 0.5) || !Near(kv.Value[1], 110.0, 0.5))
                {
                    boundsOk = false;
                    break;
                }
            }
            Check("global_outline_bands_rect", boundsOk, "band_count=" + bands.Count.ToString(Inv));
        }

        private static void TestGlobalOutlineBandsMultiDisjoint()
        {
            double step = 5.0;
            List<List<Point2D>> loops = new List<List<Point2D>>();
            loops.Add(RectPts(0.0, 0.0, 50.0, 50.0));
            loops.Add(RectPts(100.0, 0.0, 150.0, 50.0));
            BandMap bm = GapBandsAndVerify._global_outline_bands_multi(loops, step);
            bool twoSegs = bm.Count >= 9;
            foreach (KeyValuePair<int, List<Span2D>> kv in bm)
            {
                if (kv.Value.Count != 2 ||
                    !Near(kv.Value[0].Start, 0.0, 0.5) ||
                    !Near(kv.Value[0].End, 50.0, 0.5) ||
                    !Near(kv.Value[1].Start, 100.0, 0.5) ||
                    !Near(kv.Value[1].End, 150.0, 0.5))
                {
                    twoSegs = false;
                    break;
                }
            }
            Check("global_outline_bands_multi_disjoint", twoSegs, "band_count=" + bm.Count.ToString(Inv));
        }

        private static void TestSpansMinHGap()
        {
            List<Span2D> sa = new List<Span2D>(new Span2D[] { new Span2D(0.0, 50.0) });
            List<Span2D> sbSep = new List<Span2D>(new Span2D[] { new Span2D(70.0, 120.0) });
            List<Span2D> sbTouch = new List<Span2D>(new Span2D[] { new Span2D(50.0, 90.0) });
            List<Span2D> sbOverlap = new List<Span2D>(new Span2D[] { new Span2D(40.0, 90.0) });

            double gSep = GapBandsAndVerify._spans_min_h_gap(sa, sbSep);
            double gTouch = GapBandsAndVerify._spans_min_h_gap(sa, sbTouch);
            double gOver = GapBandsAndVerify._spans_min_h_gap(sa, sbOverlap);
            bool ok = Near(gSep, 20.0, 1.0e-9) &&
                Near(gTouch, 0.0, 1.0e-9) &&
                Near(gOver, 0.0, 1.0e-9);
            Check("spans_min_h_gap", ok,
                string.Format(Inv, "sep={0} touch={1} overlap={2}", gSep, gTouch, gOver));
        }

        private static void TestGlobalBandsMinGapNormalAndFast()
        {
            double step = 2.0;
            List<List<Point2D>> loopA = new List<List<Point2D>>();
            loopA.Add(RectPts(0.0, 0.0, 100.0, 100.0));
            List<List<Point2D>> loopB = new List<List<Point2D>>();
            loopB.Add(RectPts(120.0, 0.0, 220.0, 100.0));
            BandMap bmA = GapBandsAndVerify._global_outline_bands_multi(loopA, step);
            BandMap bmB = GapBandsAndVerify._global_outline_bands_multi(loopB, step);

            bool oldFast = GapBandsAndVerify._GLOBAL_GAP_FAST_MODE;
            double? gNormal;
            double? gFast;
            try
            {
                GapBandsAndVerify._GLOBAL_GAP_FAST_MODE = false;
                gNormal = GapBandsAndVerify._global_bands_min_gap(bmA, bmB, step, 50.0, null);
                GapBandsAndVerify._GLOBAL_GAP_FAST_MODE = true;
                gFast = GapBandsAndVerify._global_bands_min_gap(bmA, bmB, step, 50.0, null);
            }
            finally
            {
                GapBandsAndVerify._GLOBAL_GAP_FAST_MODE = oldFast;
            }
            bool ok = gNormal.HasValue && Near(gNormal.Value, 20.0, 1.5) &&
                gFast.HasValue && Near(gFast.Value, 20.0, 1.5);
            Check("global_bands_min_gap_normal_and_fast", ok,
                string.Format(Inv, "normal={0} fast={1}",
                    gNormal.HasValue ? gNormal.Value.ToString("F2", Inv) : "null",
                    gFast.HasValue ? gFast.Value.ToString("F2", Inv) : "null"));
        }

        private static void TestGlobalBandsMinGapLShapeOffset()
        {
            double step = 2.0;
            List<Point2D> lPts = new List<Point2D>();
            lPts.Add(new Point2D(0.0, 0.0));
            lPts.Add(new Point2D(100.0, 0.0));
            lPts.Add(new Point2D(100.0, 30.0));
            lPts.Add(new Point2D(30.0, 30.0));
            lPts.Add(new Point2D(30.0, 100.0));
            lPts.Add(new Point2D(0.0, 100.0));
            List<List<Point2D>> loopL = new List<List<Point2D>>();
            loopL.Add(lPts);
            // Small square tucked into the upper-right cutout of the L-shape with 15mm gap
            List<List<Point2D>> loopSq = new List<List<Point2D>>();
            loopSq.Add(RectPts(45.0, 45.0, 95.0, 95.0));

            BandMap bmL = GapBandsAndVerify._global_outline_bands_multi(loopL, step);
            BandMap bmSq = GapBandsAndVerify._global_outline_bands_multi(loopSq, step);
            double? gap = GapBandsAndVerify._global_bands_min_gap(bmL, bmSq, step, 50.0, null);
            bool ok = gap.HasValue && gap.Value >= 13.0 && gap.Value <= 17.0;
            Check("global_bands_min_gap_lshape_nested", ok,
                "gap=" + (gap.HasValue ? gap.Value.ToString("F2", Inv) : "null"));
        }

        private static void TestBandsInteriorOverlap()
        {
            double step = 2.0;
            List<List<Point2D>> loopA = new List<List<Point2D>>();
            loopA.Add(RectPts(0.0, 0.0, 100.0, 100.0));
            List<List<Point2D>> loopSep = new List<List<Point2D>>();
            loopSep.Add(RectPts(105.0, 0.0, 200.0, 100.0));
            List<List<Point2D>> loopTouch = new List<List<Point2D>>();
            loopTouch.Add(RectPts(99.8, 0.0, 200.0, 100.0));
            List<List<Point2D>> loopOver = new List<List<Point2D>>();
            loopOver.Add(RectPts(90.0, 0.0, 200.0, 100.0));

            BandMap bmA = GapBandsAndVerify._global_outline_bands_multi(loopA, step);
            bool oSep = GapBandsAndVerify._bands_interior_overlap(
                bmA, GapBandsAndVerify._global_outline_bands_multi(loopSep, step), 0.5);
            bool oTouch = GapBandsAndVerify._bands_interior_overlap(
                bmA, GapBandsAndVerify._global_outline_bands_multi(loopTouch, step), 0.5);
            bool oOver = GapBandsAndVerify._bands_interior_overlap(
                bmA, GapBandsAndVerify._global_outline_bands_multi(loopOver, step), 0.5);
            Check("bands_interior_overlap", !oSep && !oTouch && oOver,
                string.Format(Inv, "sep={0} touch={1} over={2}", oSep, oTouch, oOver));
        }

        private static void TestPreverifyCleanBoard()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            BoardState board = new BoardState();
            board.Index = 1;
            board.Box = new BBox(0.0, 0.0, 1000.0, 1000.0);
            board.InnerBox = new BBox(15.0, 15.0, 985.0, 985.0);
            board.Items.Add(MakeBoardRectItem("P1", "H1", 20.0, 20.0, 220.0, 220.0, verts));
            board.Items.Add(MakeBoardRectItem("P2", "H2", 240.0, 20.0, 440.0, 220.0, verts));
            List<BoardState> boards = new List<BoardState>();
            boards.Add(board);
            List<GapViolation> viols = GapBandsAndVerify._global_band_preverify(
                boards, 15.0, verts, OptionsAndPieces.PROFILE_STEP);
            Check("preverify_clean_board", viols.Count == 0,
                "violations=" + viols.Count.ToString(Inv));
        }

        private static void TestPreverifyDetectsTooCloseViolation()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            BoardState board = new BoardState();
            board.Index = 1;
            board.Box = new BBox(0.0, 0.0, 1000.0, 1000.0);
            board.InnerBox = new BBox(15.0, 15.0, 985.0, 985.0);
            // Actual horizontal gap = 5mm < required 15mm
            board.Items.Add(MakeBoardRectItem("P1", "H1", 20.0, 20.0, 220.0, 220.0, verts));
            board.Items.Add(MakeBoardRectItem("P2", "H2", 225.0, 20.0, 425.0, 220.0, verts));
            List<BoardState> boards = new List<BoardState>();
            boards.Add(board);
            List<GapViolation> viols = GapBandsAndVerify._global_band_preverify(
                boards, 15.0, verts, OptionsAndPieces.PROFILE_STEP);
            bool ok = viols.Count == 1 &&
                viols[0].BoardIndex == 1 &&
                viols[0].Gap >= 3.0 && viols[0].Gap <= 7.0;
            Check("preverify_detects_too_close", ok,
                viols.Count > 0
                    ? string.Format(Inv, "count={0} pair={1}/{2} gap={3:F2}",
                        viols.Count, viols[0].LabelA, viols[0].LabelB, viols[0].Gap)
                    : "count=0");
        }

        private static void TestPreverifyDetectsOverlapInZeroGapMode()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            BoardState board = new BoardState();
            board.Index = 2;
            board.Box = new BBox(0.0, 0.0, 1000.0, 1000.0);
            board.InnerBox = new BBox(15.0, 15.0, 985.0, 985.0);
            board.Items.Add(MakeBoardRectItem("A", "HA", 20.0, 20.0, 220.0, 220.0, verts));
            board.Items.Add(MakeBoardRectItem("B", "HB", 200.0, 20.0, 400.0, 220.0, verts));
            List<BoardState> boards = new List<BoardState>();
            boards.Add(board);
            List<GapViolation> viols = GapBandsAndVerify._global_band_preverify(
                boards, 0.0, verts, OptionsAndPieces.PROFILE_STEP);
            Check("preverify_detects_overlap_zero_gap", viols.Count == 1 && viols[0].BoardIndex == 2,
                "violations=" + viols.Count.ToString(Inv));
        }

        private static void TestPackWithPreverifyHealClean()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                string hnd = "HP" + (i + 1).ToString(Inv);
                string lbl = "K" + (i + 1).ToString(Inv);
                double x0 = i * 350.0;
                ScanContour c = new ScanContour();
                c.Handle = hnd;
                c.EType = "AcDbPolyline";
                c.Layer = "0";
                c.Closed = true;
                c.Flags = 1;
                c.Area = 250.0 * 350.0;
                c.Length = 1200.0;
                c.LL = new Point2D(x0, 0.0);
                c.UR = new Point2D(x0 + 250.0, 350.0);
                c.Bulges = new List<double>();
                verts[hnd] = RectPts(x0, 0.0, x0 + 250.0, 350.0);

                AlignGroup g = new AlignGroup();
                g.Label = lbl;
                g.BBox = new BBox(x0, 0.0, x0 + 250.0, 350.0);
                g.Members = new List<ScanContour>();
                g.Members.Add(c);
                g.Anchor = c;
                ScanText t = new ScanText();
                t.Handle = "TP" + (i + 1).ToString(Inv);
                t.EType = "AcDbText";
                t.Label = lbl;
                t.Raw = lbl;
                t.Text = lbl;
                t.Height = 60.0;
                t.Width = 100.0;
                t.Insert = new Point2D(x0 + 10.0, 10.0);
                t.LL = new Point2D(x0 + 10.0, 10.0);
                t.UR = new Point2D(x0 + 110.0, 70.0);
                g.Text = t;
                groups.Add(g);
                selected.Add(hnd);
            }
            LayoutOptions opts = OptionsAndPieces.normalize_options(null);
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, opts.LayoutPianFeatures);
            PreverifyHealResult res = GapBandsAndVerify._pack_with_preverify_heal(
                col.Pieces, new BBox(0.0, 0.0, 1400.0, 350.0), opts, verts, null, true);
            Check("pack_with_preverify_heal_clean",
                res.PreverifyClean && res.Boards.Count >= 1 && res.Items.Count == 4,
                string.Format(Inv, "clean={0} boards={1} items={2}",
                    res.PreverifyClean, res.Boards.Count, res.Items.Count));
        }
    }
}
