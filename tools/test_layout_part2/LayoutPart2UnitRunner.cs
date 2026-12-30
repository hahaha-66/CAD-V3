using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;
using PureCS.Core.Layout;

namespace PureCS.Tools.LayoutPart2Unit
{
    public static class LayoutPart2UnitRunner
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int _passed;
        private static int _failed;

        public static int Main(string[] args)
        {
            try
            {
                TestNormalizeOptionsDefaults();
                TestNormalizeOptionsCustomAndInvalidMode();
                TestLayoutParamsNullAndCustom();
                TestParsePianCount();
                TestCollectSelectedPiecesAndMissing();
                TestCollectRejectsOversizedPiece();
                TestPackSingleBoardWithinInnerBox();
                TestPackSingleBoardPairwiseNoOverlap();
                TestPackMultiBoardSpillover();
                TestPackCompactModeAllItemsPlaced();
                TestPackTailReorderModeAllItemsPlaced();
                TestPackStrictLabelOrderPreserved();
                TestPackEmptyInput();
                TestSyntheticGroupsForUnlabeled();
                TestCompactOrientationsLocksNonrectAndKeepsRectRotatable();
                TestCompactOrientationsLocksRectWithMicroArcBend();
                TestAllThreeModesKeepCurvedPiecesLeftFacing();
                TestFitRotationOversizeHeightPrefersTiltLeftFacingBeforeHorizontal();
                TestFitRotationVeryTallPieceFallsBackToClockwise90Upward();
                TestFitRotationExtremeDiagonalPieceFallsBackToHighTilt();
                TestCompactOrientationsAllowsStraightLShapeButLocksBulgeArc();
                TestCompactOrientationsLocksThickLShapeOnlyIfCurvedNotStraight();
                TestCompactModeRotatesLShapeToNestLongArcsAndKeepsArcsLeftFacing();
                TestCompactObbRotatesDiagonalStripAndLocksCurvedDiagonal();
                TestEnhancedYRefinementTightensShiftedStepNesting();
                TestCompactFineStepTightensMultiArcStripsWithZeroGapViolation();
                TestCompactConcavityAndWasteScoringFillsUChannel();
                TestCompactOverflowPromotionAndAreaThresholdMergesBoards();
                TestTailReorderThreeToTwoAndZeroExpansionBackfill();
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

        private static AlignGroup MakeRectGroup(
            string label,
            string handle,
            double x0,
            double y0,
            double w,
            double h,
            Dictionary<string, List<Point2D>> vertices)
        {
            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.Area = w * h;
            c.Length = 2.0 * (w + h);
            c.LL = new Point2D(x0, y0);
            c.UR = new Point2D(x0 + w, y0 + h);
            c.Bulges = new List<double>();
            List<Point2D> pts = new List<Point2D>();
            pts.Add(new Point2D(x0, y0));
            pts.Add(new Point2D(x0 + w, y0));
            pts.Add(new Point2D(x0 + w, y0 + h));
            pts.Add(new Point2D(x0, y0 + h));
            vertices[handle] = pts;

            AlignGroup g = new AlignGroup();
            g.Label = label;
            g.BBox = new BBox(x0, y0, x0 + w, y0 + h);
            g.Members = new List<ScanContour>();
            g.Members.Add(c);
            g.Anchor = c;

            ScanText t = new ScanText();
            t.Handle = "T_" + handle;
            t.EType = "AcDbText";
            t.Label = label;
            t.Raw = label;
            t.Text = label;
            t.Height = 60.0;
            t.Width = 100.0;
            t.Insert = new Point2D(x0 + 10.0, y0 + 10.0);
            t.LL = new Point2D(x0 + 10.0, y0 + 10.0);
            t.UR = new Point2D(x0 + 110.0, y0 + 70.0);
            g.Text = t;
            return g;
        }

        private static LayoutOptions MakeOpts(double boardW, double boardH, double gap, string mode)
        {
            Dictionary<string, object> raw = new Dictionary<string, object>();
            raw["board_w"] = boardW;
            raw["board_h"] = boardH;
            raw["left_margin"] = 15.0;
            raw["right_margin"] = 15.0;
            raw["top_margin"] = 40.0;
            raw["bottom_margin"] = 10.0;
            raw["piece_gap"] = gap;
            raw["pack_mode"] = mode;
            return OptionsAndPieces.normalize_options(raw);
        }

        private static void TestNormalizeOptionsDefaults()
        {
            LayoutOptions opts = OptionsAndPieces.normalize_options(null);
            bool ok = Near(opts.BoardW, OptionsAndPieces.BOARD_W, 1.0e-6) &&
                Near(opts.BoardH, OptionsAndPieces.BOARD_H, 1.0e-6) &&
                Near(opts.InnerW, opts.BoardW - opts.LeftMargin - opts.RightMargin, 1.0e-6) &&
                Near(opts.InnerH, opts.BoardH - opts.TopMargin - opts.BottomMargin, 1.0e-6) &&
                opts.PackMode == OptionsAndPieces.DEFAULT_PACK_MODE;
            Check("normalize_options_defaults", ok,
                string.Format(Inv, "board={0}x{1} inner={2}x{3} mode={4}",
                    opts.BoardW, opts.BoardH, opts.InnerW, opts.InnerH, opts.PackMode));
        }

        private static void TestNormalizeOptionsCustomAndInvalidMode()
        {
            Dictionary<string, object> raw = new Dictionary<string, object>();
            raw["board_w"] = 1000.0;
            raw["board_h"] = 2000.0;
            raw["left_margin"] = 20.0;
            raw["right_margin"] = 30.0;
            raw["top_margin"] = 50.0;
            raw["bottom_margin"] = 10.0;
            raw["piece_gap"] = 12.0;
            raw["pack_mode"] = OptionsAndPieces.PACK_MODE_COMPACT;
            LayoutOptions opts = OptionsAndPieces.normalize_options(raw);

            Dictionary<string, object> bad = new Dictionary<string, object>();
            bad["pack_mode"] = "nonexistent_mode";
            bool threw = false;
            try
            {
                OptionsAndPieces.normalize_options(bad);
            }
            catch (ArgumentException ex)
            {
                threw = ex.Message.IndexOf("nonexistent_mode", StringComparison.Ordinal) >= 0;
            }

            bool ok = Near(opts.InnerW, 950.0, 1.0e-6) &&
                Near(opts.InnerH, 1940.0, 1.0e-6) &&
                Near(opts.PieceGap, 12.0, 1.0e-6) &&
                opts.PackMode == OptionsAndPieces.PACK_MODE_COMPACT &&
                threw;
            Check("normalize_options_custom_and_invalid_mode", ok,
                string.Format(Inv, "inner={0}x{1} gap={2} mode={3} bad_threw={4}",
                    opts.InnerW, opts.InnerH, opts.PieceGap, opts.PackMode, threw));
        }

        private static void TestLayoutParamsNullAndCustom()
        {
            LayoutOptions dflt = OptionsAndPieces.layout_params(null);
            Dictionary<string, object> raw = new Dictionary<string, object>();
            raw["board_width"] = 800.0;
            raw["board_height"] = 1500.0;
            raw["piece_gap"] = 8.0;
            LayoutOptions custom = OptionsAndPieces.layout_params(raw);

            Dictionary<string, object> nested = new Dictionary<string, object>();
            Dictionary<string, object> inner = new Dictionary<string, object>();
            inner["board_w"] = 900.0;
            inner["board_h"] = 1800.0;
            nested["params"] = inner;
            LayoutOptions fromParams = OptionsAndPieces.layout_params(nested);

            bool ok = Near(dflt.BoardW, OptionsAndPieces.BOARD_W, 1.0e-6) &&
                Near(custom.BoardW, 800.0, 1.0e-6) &&
                Near(custom.BoardH, 1500.0, 1.0e-6) &&
                Near(custom.PieceGap, 8.0, 1.0e-6) &&
                Near(fromParams.BoardW, 900.0, 1.0e-6) &&
                Near(fromParams.BoardH, 1800.0, 1.0e-6);
            Check("layout_params_null_and_custom", ok,
                string.Format(Inv, "dfltW={0} custom={1}x{2} nested={3}x{4}",
                    dflt.BoardW, custom.BoardW, custom.BoardH, fromParams.BoardW, fromParams.BoardH));
        }

        private static void TestParsePianCount()
        {
            string[] features = new string[] { "片", "PIAN" };
            int? c1 = OptionsAndPieces._parse_pian_count("A1-3片", features);
            int? c2 = OptionsAndPieces._parse_pian_count("B2-2PIAN", features);
            int? cNone = OptionsAndPieces._parse_pian_count("C3", features);
            bool ok = c1.HasValue && c1.Value == 3 &&
                c2.HasValue && c2.Value == 2 &&
                !cNone.HasValue;
            Check("parse_pian_count", ok,
                string.Format(Inv, "c1={0} c2={1} cNone={2}",
                    c1.HasValue ? c1.Value.ToString(Inv) : "null",
                    c2.HasValue ? c2.Value.ToString(Inv) : "null",
                    cNone.HasValue ? cNone.Value.ToString(Inv) : "null"));
        }

        private static void TestCollectSelectedPiecesAndMissing()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeRectGroup("A1", "H1", 0.0, 0.0, 200.0, 300.0, verts));
            groups.Add(MakeRectGroup("A2", "H2", 300.0, 0.0, 200.0, 300.0, verts));
            List<string> selected = new List<string>(new string[] { "H1", "H2", "MISSING9" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, 1000.0, 1000.0,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool ok = col.Pieces.Count == 2 &&
                col.CoveredHandles.Count == 2 &&
                col.MissingHandles.Count == 1 &&
                col.MissingHandles[0] == "MISSING9";
            Check("collect_selected_pieces_and_missing", ok,
                string.Format(Inv, "pieces={0} covered={1} missing={2}",
                    col.Pieces.Count, col.CoveredHandles.Count, col.MissingHandles.Count));
        }

        private static void TestCollectRejectsOversizedPiece()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeRectGroup("BIG1", "HBIG", 0.0, 0.0, 5000.0, 5000.0, verts));
            groups.Add(MakeRectGroup("OK1", "HOK", 0.0, 6000.0, 200.0, 300.0, verts));
            List<string> selected = new List<string>(new string[] { "HBIG", "HOK" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, 1000.0, 1500.0,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool rejectedOversized = false;
            for (int i = 0; i < col.Rejected.Count; i++)
            {
                LayoutRejection r = col.Rejected[i] as LayoutRejection;
                if (r != null && r.Oversized)
                {
                    rejectedOversized = true;
                }
            }
            bool ok = col.Pieces.Count == 1 && rejectedOversized;
            Check("collect_rejects_oversized_piece", ok,
                string.Format(Inv, "pieces={0} rejected={1} oversized={2}",
                    col.Pieces.Count, col.Rejected.Count, rejectedOversized));
        }

        private static LayoutCollected BuildPackFixture(
            int count,
            double w,
            double h,
            LayoutOptions opts,
            out Dictionary<string, List<Point2D>> verts,
            out BBox drawBox)
        {
            verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            string[] labels = new string[count];
            for (int i = 0; i < count; i++)
            {
                labels[i] = "A" + (count - i).ToString(Inv);
                string hnd = "H" + (i + 1).ToString(Inv);
                double x0 = i * (w + 100.0);
                groups.Add(MakeRectGroup(labels[i], hnd, x0, 0.0, w, h, verts));
                selected.Add(hnd);
            }
            drawBox = new BBox(0.0, 0.0, count * (w + 100.0), h);
            return OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, opts.LayoutPianFeatures);
        }

        private static void TestPackSingleBoardWithinInnerBox()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER);
            Dictionary<string, List<Point2D>> verts;
            BBox drawBox;
            LayoutCollected col = BuildPackFixture(4, 300.0, 400.0, opts, out verts, out drawBox);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, drawBox, opts, verts, null, true);
            bool insideAll = true;
            if (res.Boards.Count == 1)
            {
                BBox inner = res.Boards[0].InnerBox;
                for (int i = 0; i < res.Boards[0].Items.Count; i++)
                {
                    BBox st = res.Boards[0].Items[i].ShapeTarget;
                    if (st.X0 < inner.X0 - 0.5 || st.X1 > inner.X1 + 0.5 ||
                        st.Y0 < inner.Y0 - 0.5 || st.Y1 > inner.Y1 + 0.5)
                    {
                        insideAll = false;
                        break;
                    }
                }
            }
            bool ok = res.Boards.Count == 1 && res.Items.Count == 4 && insideAll;
            Check("pack_single_board_within_inner_box", ok,
                string.Format(Inv, "boards={0} items={1} insideAll={2}",
                    res.Boards.Count, res.Items.Count, insideAll));
        }

        private static void TestPackSingleBoardPairwiseNoOverlap()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER);
            Dictionary<string, List<Point2D>> verts;
            BBox drawBox;
            LayoutCollected col = BuildPackFixture(6, 300.0, 400.0, opts, out verts, out drawBox);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, drawBox, opts, verts, null, true);
            bool allSeparated = true;
            double minFoundGap = double.MaxValue;
            for (int bi = 0; bi < res.Boards.Count; bi++)
            {
                List<BoardItem> items = res.Boards[bi].Items;
                for (int i = 0; i < items.Count; i++)
                {
                    BBox a = items[i].ShapeTarget;
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        BBox b = items[j].ShapeTarget;
                        double dx = Math.Max(a.X0 - b.X1, b.X0 - a.X1);
                        double dy = Math.Max(a.Y0 - b.Y1, b.Y0 - a.Y1);
                        double gap = Math.Max(dx, dy);
                        if (gap < minFoundGap) minFoundGap = gap;
                        if (gap < opts.PieceGap - 0.5)
                        {
                            allSeparated = false;
                        }
                    }
                }
            }
            Check("pack_pairwise_no_overlap", res.Items.Count == 6 && allSeparated,
                string.Format(Inv, "boards={0} items={1} minGap={2:F2}",
                    res.Boards.Count, res.Items.Count,
                    minFoundGap == double.MaxValue ? -1.0 : minFoundGap));
        }

        private static void TestPackMultiBoardSpillover()
        {
            LayoutOptions opts = MakeOpts(1000.0, 1000.0, 15.0, OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER);
            Dictionary<string, List<Point2D>> verts;
            BBox drawBox;
            LayoutCollected col = BuildPackFixture(6, 400.0, 400.0, opts, out verts, out drawBox);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, drawBox, opts, verts, null, true);
            bool disjointBoards = true;
            for (int i = 1; i < res.Boards.Count; i++)
            {
                if (res.Boards[i].Box.X0 <= res.Boards[i - 1].Box.X1)
                {
                    disjointBoards = false;
                    break;
                }
            }
            bool ok = res.Boards.Count >= 2 && res.Items.Count == 6 && disjointBoards;
            Check("pack_multi_board_spillover", ok,
                string.Format(Inv, "boards={0} items={1} disjoint={2}",
                    res.Boards.Count, res.Items.Count, disjointBoards));
        }

        private static void TestPackCompactModeAllItemsPlaced()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts;
            BBox drawBox;
            LayoutCollected col = BuildPackFixture(5, 350.0, 500.0, opts, out verts, out drawBox);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, drawBox, opts, verts, null, true);
            bool fillOk = res.Boards.Count > 0 &&
                res.Boards[0].Fill.HasValue &&
                res.Boards[0].Fill.Value > 0.0 &&
                res.Boards[0].Fill.Value <= 1.0 + 1.0e-6;
            Check("pack_compact_mode_all_placed", res.Items.Count == 5 && fillOk,
                string.Format(Inv, "boards={0} items={1} fill0={2}",
                    res.Boards.Count, res.Items.Count,
                    res.Boards.Count > 0 && res.Boards[0].Fill.HasValue
                        ? res.Boards[0].Fill.Value.ToString("F3", Inv)
                        : "null"));
        }

        private static void TestPackTailReorderModeAllItemsPlaced()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_TAIL_REORDER);
            Dictionary<string, List<Point2D>> verts;
            BBox drawBox;
            LayoutCollected col = BuildPackFixture(5, 350.0, 500.0, opts, out verts, out drawBox);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, drawBox, opts, verts, null, true);
            Check("pack_tail_reorder_all_placed", res.Boards.Count >= 1 && res.Items.Count == 5,
                string.Format(Inv, "boards={0} items={1}", res.Boards.Count, res.Items.Count));
        }

        private static void TestPackStrictLabelOrderPreserved()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeRectGroup("A10", "H10", 0.0, 0.0, 250.0, 300.0, verts));
            groups.Add(MakeRectGroup("A2", "H2", 400.0, 0.0, 250.0, 300.0, verts));
            groups.Add(MakeRectGroup("A1", "H1", 800.0, 0.0, 250.0, 300.0, verts));
            List<string> selected = new List<string>(new string[] { "H10", "H2", "H1" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, new BBox(0.0, 0.0, 1200.0, 400.0), opts, verts, null, true);
            bool orderOk = res.Items.Count == 3 &&
                res.Items[0].Label == "A1" &&
                res.Items[1].Label == "A2" &&
                res.Items[2].Label == "A10";
            Check("pack_strict_label_order", orderOk,
                res.Items.Count == 3
                    ? res.Items[0].Label + "," + res.Items[1].Label + "," + res.Items[2].Label
                    : "count=" + res.Items.Count.ToString(Inv));
        }

        private static void TestPackEmptyInput()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER);
            PackBoardsResult res = PackingStrategy._pack_boards(
                new List<LayoutPiece>(),
                new BBox(0.0, 0.0, 100.0, 100.0),
                opts,
                new Dictionary<string, List<Point2D>>(),
                null,
                true);
            Check("pack_empty_input", res.Boards.Count == 0 && res.Items.Count == 0,
                string.Format(Inv, "boards={0} items={1}", res.Boards.Count, res.Items.Count));
        }

        private static void TestSyntheticGroupsForUnlabeled()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            AlignGroup g = MakeRectGroup("", "HUNLAB", 0.0, 0.0, 200.0, 300.0, verts);
            List<ScanContour> contours = new List<ScanContour>();
            contours.Add(g.Members[0]);
            List<string> missing = new List<string>(new string[] { "HUNLAB" });
            List<AlignGroup> synth = PackingStrategy._build_synthetic_groups_for_unlabeled(
                contours, missing, verts);
            ScanTextPart2 synthText = synth.Count == 1 ? synth[0].Text as ScanTextPart2 : null;
            bool ok = synth.Count == 1 &&
                synth[0].Members.Count == 1 &&
                synthText != null && synthText.Synthetic;
            Check("synthetic_groups_for_unlabeled", ok,
                string.Format(Inv, "synth_count={0} synthetic_text={1}",
                    synth.Count, synthText != null && synthText.Synthetic));
        }

        private static AlignGroup MakeBowedGroup(
            string label,
            string handle,
            double x0,
            double y0,
            double w,
            double h,
            double bowX,
            Dictionary<string, List<Point2D>> vertices)
        {
            int segs = 16;
            List<Point2D> pts = new List<Point2D>();
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;

            for (int i = 0; i <= segs; i++)
            {
                double t = (double)i / (double)segs;
                double x = x0 + w + bowX * Math.Sin(Math.PI * t);
                double y = y0 + h * t;
                pts.Add(new Point2D(x, y));
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
            for (int i = segs; i >= 0; i--)
            {
                double t = (double)i / (double)segs;
                double x = x0 + bowX * Math.Sin(Math.PI * t);
                double y = y0 + h * t;
                pts.Add(new Point2D(x, y));
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }

            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.Area = w * h;
            c.Length = 2.0 * (w + h);
            c.LL = new Point2D(minX, minY);
            c.UR = new Point2D(maxX, maxY);
            c.Bulges = new List<double>();
            vertices[handle] = pts;

            AlignGroup g = new AlignGroup();
            g.Label = label;
            g.BBox = new BBox(minX, minY, maxX, maxY);
            g.Members = new List<ScanContour>();
            g.Members.Add(c);
            g.Anchor = c;

            ScanText tText = new ScanText();
            tText.Handle = "T_" + handle;
            tText.EType = "AcDbText";
            tText.Label = label;
            tText.Raw = label;
            tText.Text = label;
            tText.Height = 40.0;
            tText.Width = 80.0;
            tText.Insert = new Point2D(minX + 10.0, minY + 10.0);
            tText.LL = new Point2D(minX + 10.0, minY + 10.0);
            tText.UR = new Point2D(minX + 90.0, minY + 50.0);
            g.Text = tText;
            return g;
        }

        private static double NormalizedAngleDeltaRad(double a, double b)
        {
            double diff = AlignMath.PyMod(a - b + Math.PI, 2.0 * Math.PI) - Math.PI;
            return diff;
        }

        private static void TestCompactOrientationsLocksNonrectAndKeepsRectRotatable()
        {
            LayoutOptions opts = MakeOpts(1220.0, 1220.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeBowedGroup("B1", "HB1", 0.0, 0.0, 160.0, 600.0, -50.0, verts));
            groups.Add(MakeRectGroup("R1", "HR1", 400.0, 0.0, 200.0, 500.0, verts));
            List<string> selected = new List<string>(new string[] { "HB1", "HR1" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool ok = false;
            string detail = "pieces=" + col.Pieces.Count.ToString(Inv);
            if (col.Pieces.Count == 2)
            {
                LayoutPiece bowedPiece = col.Pieces[0].Label == "B1" ? col.Pieces[0] : col.Pieces[1];
                LayoutPiece rectPiece = col.Pieces[0].Label == "R1" ? col.Pieces[0] : col.Pieces[1];
                bowedPiece.Profile = ProfileAndFrontier._piece_profile(
                    bowedPiece, verts, OptionsAndPieces.PROFILE_STEP, false);
                rectPiece.Profile = ProfileAndFrontier._piece_profile(
                    rectPiece, verts, OptionsAndPieces.PROFILE_STEP, false);

                List<LayoutPiece> bowedVariants = PackingBoard._compact_orientations(
                    bowedPiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                List<LayoutPiece> rectVariants = PackingBoard._compact_orientations(
                    rectPiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());

                bool bowedLocked = bowedVariants.Count == 1 &&
                    Near(NormalizedAngleDeltaRad(bowedVariants[0].RotationAngle, bowedPiece.RotationAngle), 0.0, 1.0e-6);
                bool rectHas0And90 = rectVariants.Count == 2 &&
                    Near(NormalizedAngleDeltaRad(rectVariants[0].RotationAngle, rectPiece.RotationAngle), 0.0, 1.0e-6) &&
                    Near(NormalizedAngleDeltaRad(rectVariants[1].RotationAngle, rectPiece.RotationAngle + Math.PI * 0.5), 0.0, 1.0e-6);
                ok = bowedLocked && rectHas0And90;
                detail = string.Format(Inv,
                    "bowedCount={0} bowedIsNonrect={1} rectCount={2} rectDelta1Deg={3:F1}",
                    bowedVariants.Count,
                    bowedPiece.Profile != null && bowedPiece.Profile.IsNonrect,
                    rectVariants.Count,
                    rectVariants.Count > 1
                        ? NormalizedAngleDeltaRad(rectVariants[1].RotationAngle, rectPiece.RotationAngle) * 180.0 / Math.PI
                        : double.NaN);
            }
            Check("compact_orientations_locks_nonrect_and_keeps_rect_rotatable", ok, detail);
        }

        private static void TestCompactOrientationsLocksRectWithMicroArcBend()
        {
            LayoutOptions opts = MakeOpts(1220.0, 1220.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeRectGroup("R2", "HR2", 0.0, 0.0, 200.0, 500.0, verts));
            List<string> selected = new List<string>(new string[] { "HR2" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool ok = false;
            string detail = "pieces=" + col.Pieces.Count.ToString(Inv);
            if (col.Pieces.Count == 1)
            {
                LayoutPiece basePiece = col.Pieces[0];
                PieceProfile exactProfile = new PieceProfile();
                exactProfile.IsNonrect = false;
                exactProfile.HasMulti = false;
                exactProfile.ProfileArea = basePiece.Width * basePiece.Height;
                basePiece.Profile = exactProfile;

                LayoutPiece posBendPiece = LayoutPart2.ShallowCopyPiece(basePiece);
                posBendPiece.Profile = exactProfile;
                posBendPiece.ArcBendBefore = 0.002;
                LayoutPart2.SetCompactVariants(posBendPiece, null);

                LayoutPiece negBendPiece = LayoutPart2.ShallowCopyPiece(basePiece);
                negBendPiece.Profile = exactProfile;
                negBendPiece.ArcBendBefore = -0.002;
                LayoutPart2.SetCompactVariants(negBendPiece, null);

                List<LayoutPiece> posVariants = PackingBoard._compact_orientations(
                    posBendPiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                List<LayoutPiece> negVariants = PackingBoard._compact_orientations(
                    negBendPiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());

                ok = posVariants.Count == 1 &&
                    negVariants.Count == 1 &&
                    Near(NormalizedAngleDeltaRad(posVariants[0].RotationAngle, posBendPiece.RotationAngle), 0.0, 1.0e-6) &&
                    Near(NormalizedAngleDeltaRad(negVariants[0].RotationAngle, negBendPiece.RotationAngle), 0.0, 1.0e-6);
                detail = string.Format(Inv,
                    "posBendCount={0} negBendCount={1} w={2:F1} h={3:F1} area={4:F1}",
                    posVariants.Count,
                    negVariants.Count,
                    basePiece.Width,
                    basePiece.Height,
                    exactProfile.ProfileArea.Value);
            }
            Check("compact_orientations_locks_rect_with_micro_arc_bend", ok, detail);
        }

        private static void TestAllThreeModesKeepCurvedPiecesLeftFacing()
        {
            string[] modes = new string[]
            {
                OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER,
                OptionsAndPieces.PACK_MODE_TAIL_REORDER,
                OptionsAndPieces.PACK_MODE_COMPACT
            };
            bool allOk = true;
            string detail = "";
            for (int mi = 0; mi < modes.Length; mi++)
            {
                string mode = modes[mi];
                LayoutOptions opts = MakeOpts(1000.0, 1050.0, 15.0, mode);
                Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
                List<AlignGroup> groups = new List<AlignGroup>();
                List<string> selected = new List<string>();
                double[] widths = new double[] { 280.0, 280.0, 280.0, 180.0 };
                double[] heights = new double[] { 550.0, 550.0, 550.0, 800.0 };
                double[] bows = new double[] { -60.0, 60.0, -60.0, 50.0 };
                for (int i = 0; i < bows.Length; i++)
                {
                    string hnd = "HC" + (i + 1).ToString(Inv);
                    string lbl = "C" + (i + 1).ToString(Inv);
                    groups.Add(MakeBowedGroup(lbl, hnd, i * 450.0, 0.0, widths[i], heights[i], bows[i], verts));
                    selected.Add(hnd);
                }
                LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                    groups, selected, verts, opts.InnerW, opts.InnerH,
                    OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
                Dictionary<string, double> baseAngles = new Dictionary<string, double>();
                for (int i = 0; i < col.Pieces.Count; i++)
                {
                    baseAngles[col.Pieces[i].Label] = col.Pieces[i].RotationAngle;
                }
                BBox drawBox = new BBox(-100.0, 0.0, 2600.0, 920.0);
                PackBoardsResult res = PackingStrategy._pack_boards(
                    col.Pieces, drawBox, opts, verts, null, true);
                bool modeOk = res.Items.Count == bows.Length;
                int badCount = 0;
                double maxScore = double.NegativeInfinity;
                double maxAbsDeltaDeg = 0.0;
                for (int i = 0; i < res.Items.Count; i++)
                {
                    BoardItem item = res.Items[i];
                    double score = OptionsAndPieces._bend_score_at(
                        item.Members, verts, item.RotationPoint, item.RotationAngle);
                    if (score > maxScore) maxScore = score;
                    double deltaDeg = Math.Abs(
                        NormalizedAngleDeltaRad(item.RotationAngle, baseAngles[item.Label])) * 180.0 / Math.PI;
                    if (deltaDeg > maxAbsDeltaDeg) maxAbsDeltaDeg = deltaDeg;
                    if (score > DeviationAndRotation.ARC_BEND_EPS || deltaDeg > 1.0)
                    {
                        badCount++;
                        modeOk = false;
                    }
                }
                if (!modeOk) allOk = false;
                if (detail.Length > 0) detail += " | ";
                detail += string.Format(Inv, "{0}:boards={1},bad={2},maxScore={3:F4},maxDeltaDeg={4:F1}",
                    mode, res.Boards.Count, badCount, maxScore, maxAbsDeltaDeg);
            }
            Check("all_three_modes_keep_curved_pieces_left_facing", allOk, detail);
        }

        private static void TestFitRotationOversizeHeightPrefersTiltLeftFacingBeforeHorizontal()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            AlignGroup g = MakeBowedGroup("T1", "HT1", 0.0, 0.0, 120.0, 1320.0, 40.0, verts);
            double innerW = 2400.0;
            double innerH = 1200.0;
            LeftFacingRotationResult baseRot = DeviationAndRotation.LeftFacingRotation(g.Members, verts);
            FitRotationResult fit = OptionsAndPieces._fit_rotation(
                g.Members, verts, g.BBox.Value, innerW, innerH);
            bool ok = false;
            string detail = "unplaced";
            if (fit.Angle.HasValue)
            {
                double delta = Math.Abs(NormalizedAngleDeltaRad(fit.Angle.Value, baseRot.Angle));
                double foldDeg = delta * 180.0 / Math.PI;
                if (foldDeg > 90.0) foldDeg = 180.0 - foldDeg;
                double score = OptionsAndPieces._bend_score_at(
                    g.Members, verts, OptionsAndPieces._box_center(g.BBox.Value), fit.Angle.Value);
                ok = fit.Reason != null &&
                    fit.Reason.IndexOf("倾斜", StringComparison.Ordinal) >= 0 &&
                    foldDeg > 0.5 && foldDeg <= 45.0 + 1.0e-6 &&
                    score <= DeviationAndRotation.ARC_BEND_EPS &&
                    fit.Width <= innerW + OptionsAndPieces.EPS &&
                    fit.Height <= innerH + OptionsAndPieces.EPS;
                detail = string.Format(Inv, "reason={0} tiltDeg={1:F1} score={2:F4} size={3:F1}x{4:F1}",
                    fit.Reason, foldDeg, score, fit.Width, fit.Height);
            }
            Check("fit_rotation_oversize_height_prefers_tilt_left_facing_before_horizontal", ok, detail);
        }

        private static void TestFitRotationVeryTallPieceFallsBackToClockwise90Upward()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            AlignGroup g = MakeBowedGroup("V1", "HV1", 0.0, 0.0, 250.0, 2000.0, -50.0, verts);
            double innerW = 2400.0;
            double innerH = 1200.0;
            LeftFacingRotationResult baseRot = DeviationAndRotation.LeftFacingRotation(g.Members, verts);
            Point2D center = OptionsAndPieces._box_center(g.BBox.Value);
            FitRotationResult fit = OptionsAndPieces._fit_rotation(
                g.Members, verts, g.BBox.Value, innerW, innerH);
            bool ok = false;
            string detail = "unplaced";
            if (fit.Angle.HasValue)
            {
                double expectedCw90 = baseRot.Angle - Math.PI / 2.0;
                bool isCw90 = Near(NormalizedAngleDeltaRad(fit.Angle.Value, expectedCw90), 0.0, 1.0e-6);
                bool notCcw90 = !Near(NormalizedAngleDeltaRad(fit.Angle.Value, baseRot.Angle + Math.PI / 2.0), 0.0, 1.0e-6);
                List<Point2D> srcPts = verts["HV1"];
                List<Point2D> rotPts = new List<Point2D>();
                double minX = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                for (int i = 0; i < srcPts.Count; i++)
                {
                    Point2D rp = DeviationAndRotation.RotatePoint(srcPts[i], center, fit.Angle.Value);
                    rotPts.Add(rp);
                    if (rp.X < minX) minX = rp.X;
                    if (rp.X > maxX) maxX = rp.X;
                }
                double spanX = maxX - minX;
                double midSumY = 0.0;
                int midCnt = 0;
                double endSumY = 0.0;
                int endCnt = 0;
                for (int i = 0; i < rotPts.Count; i++)
                {
                    double fx = (rotPts[i].X - minX) / spanX;
                    if (fx >= 0.40 && fx <= 0.60)
                    {
                        midSumY += rotPts[i].Y;
                        midCnt++;
                    }
                    else if (fx <= 0.15 || fx >= 0.85)
                    {
                        endSumY += rotPts[i].Y;
                        endCnt++;
                    }
                }
                double midAvgY = midCnt > 0 ? midSumY / midCnt : 0.0;
                double endAvgY = endCnt > 0 ? endSumY / endCnt : 0.0;
                bool bulgeUp = midCnt > 0 && endCnt > 0 && midAvgY > endAvgY + 10.0;
                ok = isCw90 && notCcw90 && bulgeUp &&
                    fit.Width <= innerW + OptionsAndPieces.EPS &&
                    fit.Height <= innerH + OptionsAndPieces.EPS;
                detail = string.Format(Inv, "reason={0} isCw90={1} midY={2:F1} endY={3:F1} size={4:F1}x{5:F1}",
                    fit.Reason, isCw90, midAvgY, endAvgY, fit.Width, fit.Height);
            }
            Check("fit_rotation_very_tall_piece_falls_back_to_clockwise_90_upward", ok, detail);
        }

        private static void TestFitRotationExtremeDiagonalPieceFallsBackToHighTilt()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            AlignGroup g = MakeRectGroup("D1", "HD1", 0.0, 0.0, 20.0, 2600.0, verts);
            double innerW = 2400.0;
            double innerH = 1200.0;
            LeftFacingRotationResult baseRot = DeviationAndRotation.LeftFacingRotation(g.Members, verts);
            FitRotationResult fit = OptionsAndPieces._fit_rotation(
                g.Members, verts, g.BBox.Value, innerW, innerH);
            bool ok = false;
            string detail = "unplaced";
            if (fit.Angle.HasValue)
            {
                double delta = Math.Abs(NormalizedAngleDeltaRad(fit.Angle.Value, baseRot.Angle));
                double foldDeg = delta * 180.0 / Math.PI;
                if (foldDeg > 90.0) foldDeg = 180.0 - foldDeg;
                ok = fit.Reason != null &&
                    fit.Reason.IndexOf("倾斜", StringComparison.Ordinal) >= 0 &&
                    foldDeg > 45.0 && foldDeg <= 89.0 + 1.0e-6 &&
                    fit.Width <= innerW + OptionsAndPieces.EPS &&
                    fit.Height <= innerH + OptionsAndPieces.EPS;
                detail = string.Format(Inv, "reason={0} tiltDeg={1:F1} size={2:F1}x{3:F1}",
                    fit.Reason, foldDeg, fit.Width, fit.Height);
            }
            Check("fit_rotation_extreme_diagonal_piece_falls_back_to_high_tilt", ok, detail);
        }

        private static AlignGroup MakeStraightLGroup(
            string label,
            string handle,
            double x0,
            double y0,
            double sizeW,
            double sizeH,
            double armThick,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<Point2D> pts = new List<Point2D>();
            // "┌" shape: vertical arm at left, horizontal arm at top
            pts.Add(new Point2D(x0, y0));
            pts.Add(new Point2D(x0 + armThick, y0));
            pts.Add(new Point2D(x0 + armThick, y0 + sizeH - armThick));
            pts.Add(new Point2D(x0 + sizeW, y0 + sizeH - armThick));
            pts.Add(new Point2D(x0 + sizeW, y0 + sizeH));
            pts.Add(new Point2D(x0, y0 + sizeH));
            vertices[handle] = pts;

            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.Area = armThick * sizeH + (sizeW - armThick) * armThick;
            c.Length = 2.0 * (sizeW + sizeH);
            c.LL = new Point2D(x0, y0);
            c.UR = new Point2D(x0 + sizeW, y0 + sizeH);
            c.Bulges = new List<double>(new double[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 });

            AlignGroup g = new AlignGroup();
            g.Label = label;
            g.BBox = new BBox(x0, y0, x0 + sizeW, y0 + sizeH);
            g.Members = new List<ScanContour>();
            g.Members.Add(c);
            g.Anchor = c;

            ScanText t = new ScanText();
            t.Handle = "T_" + handle;
            t.EType = "AcDbText";
            t.Label = label;
            t.Raw = label;
            t.Text = label;
            t.Height = 30.0;
            t.Width = 60.0;
            t.Insert = new Point2D(x0 + 5.0, y0 + 10.0);
            t.LL = new Point2D(x0 + 5.0, y0 + 10.0);
            t.UR = new Point2D(x0 + 65.0, y0 + 40.0);
            g.Text = t;
            return g;
        }

        private static AlignGroup MakeBulgeArcRectGroup(
            string label,
            string handle,
            double x0,
            double y0,
            double w,
            double h,
            double bulge,
            Dictionary<string, List<Point2D>> vertices)
        {
            AlignGroup g = MakeRectGroup(label, handle, x0, y0, w, h, vertices);
            g.Members[0].Bulges = new List<double>(new double[] { 0.0, 0.0, bulge, 0.0 });
            return g;
        }

        private static AlignGroup MakeEntityTypeGroup(
            string label,
            string handle,
            string eType,
            double x0,
            double y0,
            double w,
            double h,
            Dictionary<string, List<Point2D>> vertices)
        {
            AlignGroup g = MakeRectGroup(label, handle, x0, y0, w, h, vertices);
            g.Members[0].EType = eType;
            g.Members[0].Bulges = new List<double>();
            return g;
        }

        private static AlignGroup MakeLongLeftArcGroup(
            string label,
            string handle,
            double x0,
            double y0,
            double stripW,
            double h,
            double bowX,
            bool attachBulge,
            Dictionary<string, List<Point2D>> vertices)
        {
            int segs = 12;
            List<Point2D> pts = new List<Point2D>();
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            for (int i = 0; i <= segs; i++)
            {
                double t = (double)i / (double)segs;
                double x = x0 + stripW + bowX * Math.Sin(Math.PI * t);
                double y = y0 + h * t;
                pts.Add(new Point2D(x, y));
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
            for (int i = segs; i >= 0; i--)
            {
                double t = (double)i / (double)segs;
                double x = x0 + bowX * Math.Sin(Math.PI * t);
                double y = y0 + h * t;
                pts.Add(new Point2D(x, y));
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
            vertices[handle] = pts;

            List<double> bulges = new List<double>();
            if (attachBulge)
            {
                for (int i = 0; i < pts.Count; i++)
                {
                    bulges.Add(i == 0 ? 0.05 : 0.0);
                }
            }

            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.Area = stripW * h;
            c.Length = 2.0 * (stripW + h);
            c.LL = new Point2D(minX, minY);
            c.UR = new Point2D(maxX, maxY);
            c.Bulges = bulges;

            AlignGroup g = new AlignGroup();
            g.Label = label;
            g.BBox = new BBox(minX, minY, maxX, maxY);
            g.Members = new List<ScanContour>();
            g.Members.Add(c);
            g.Anchor = c;

            ScanText labelText = new ScanText();
            labelText.Handle = "T_" + handle;
            labelText.EType = "AcDbText";
            labelText.Label = label;
            labelText.Raw = label;
            labelText.Text = label;
            labelText.Height = 40.0;
            labelText.Width = 80.0;
            labelText.Insert = new Point2D(minX + 10.0, minY + 10.0);
            labelText.LL = new Point2D(minX + 10.0, minY + 10.0);
            labelText.UR = new Point2D(minX + 90.0, minY + 50.0);
            g.Text = labelText;
            return g;
        }

        private static bool HasVariantAtAngle(List<LayoutPiece> variants, double targetAngle)
        {
            for (int i = 0; i < variants.Count; i++)
            {
                if (Near(NormalizedAngleDeltaRad(variants[i].RotationAngle, targetAngle), 0.0, 1.0e-6))
                {
                    return true;
                }
            }
            return false;
        }

        private static void TestCompactOrientationsAllowsStraightLShapeButLocksBulgeArc()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeStraightLGroup("L1", "HL1", 0.0, 0.0, 600.5, 600.5, 45.0, verts));
            groups.Add(MakeBulgeArcRectGroup("BG1", "HBG1", 800.0, 0.0, 200.0, 500.0, 0.15, verts));
            groups.Add(MakeEntityTypeGroup("AR1", "HAR1", "AcDbArc", 1200.0, 0.0, 200.0, 500.0, verts));
            groups.Add(MakeEntityTypeGroup("SP1", "HSP1", "AcDbSpline", 1600.0, 0.0, 200.0, 500.0, verts));
            List<string> selected = new List<string>(new string[] { "HL1", "HBG1", "HAR1", "HSP1" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool ok = false;
            string detail = "pieces=" + col.Pieces.Count.ToString(Inv);
            if (col.Pieces.Count == 4)
            {
                Dictionary<string, LayoutPiece> byLabel = new Dictionary<string, LayoutPiece>();
                for (int i = 0; i < col.Pieces.Count; i++)
                {
                    LayoutPiece p = col.Pieces[i];
                    p.Profile = ProfileAndFrontier._piece_profile(
                        p, verts, OptionsAndPieces.PROFILE_STEP, false);
                    byLabel[p.Label] = p;
                }
                LayoutPiece lPiece = byLabel["L1"];
                LayoutPiece bulgePiece = byLabel["BG1"];
                LayoutPiece arcPiece = byLabel["AR1"];
                LayoutPiece splinePiece = byLabel["SP1"];

                List<LayoutPiece> lVars = PackingBoard._compact_orientations(
                    lPiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                List<LayoutPiece> bulgeVars = PackingBoard._compact_orientations(
                    bulgePiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                List<LayoutPiece> arcVars = PackingBoard._compact_orientations(
                    arcPiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                List<LayoutPiece> splineVars = PackingBoard._compact_orientations(
                    splinePiece, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());

                bool lOk = lVars.Count == 4 &&
                    HasVariantAtAngle(lVars, lPiece.RotationAngle) &&
                    HasVariantAtAngle(lVars, lPiece.RotationAngle + Math.PI) &&
                    HasVariantAtAngle(lVars, lPiece.RotationAngle + Math.PI * 0.5) &&
                    HasVariantAtAngle(lVars, lPiece.RotationAngle + Math.PI * 1.5);
                bool bulgeOk = bulgeVars.Count == 1 &&
                    Near(NormalizedAngleDeltaRad(bulgeVars[0].RotationAngle, bulgePiece.RotationAngle), 0.0, 1.0e-6);
                bool arcOk = arcVars.Count == 1 &&
                    Near(NormalizedAngleDeltaRad(arcVars[0].RotationAngle, arcPiece.RotationAngle), 0.0, 1.0e-6);
                bool splineOk = splineVars.Count == 1 &&
                    Near(NormalizedAngleDeltaRad(splineVars[0].RotationAngle, splinePiece.RotationAngle), 0.0, 1.0e-6);
                ok = lOk && bulgeOk && arcOk && splineOk;
                detail = string.Format(Inv,
                    "L1={0} BG1={1} AR1={2} SP1={3}",
                    lVars.Count, bulgeVars.Count, arcVars.Count, splineVars.Count);
            }
            Check("compact_orientations_allows_straight_l_shape_but_locks_bulge_arc", ok, detail);
        }

        private static void TestCompactOrientationsLocksThickLShapeOnlyIfCurvedNotStraight()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakeStraightLGroup("TL1", "HTL1", 0.0, 0.0, 400.0, 400.0, 100.0, verts));
            List<string> selected = new List<string>(new string[] { "HTL1" });
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool ok = false;
            string detail = "pieces=" + col.Pieces.Count.ToString(Inv);
            if (col.Pieces.Count == 1)
            {
                LayoutPiece p = col.Pieces[0];
                p.Profile = ProfileAndFrontier._piece_profile(
                    p, verts, OptionsAndPieces.PROFILE_STEP, false);
                double rawBend = OptionsAndPieces._bend_score_at(
                    p.Members, verts, p.RotationPoint, 0.0);
                List<LayoutPiece> vars = PackingBoard._compact_orientations(
                    p, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                bool hasHighRawBend = Math.Abs(rawBend) > DeviationAndRotation.ARC_BEND_EPS;
                ok = hasHighRawBend &&
                    vars.Count == 4 &&
                    HasVariantAtAngle(vars, p.RotationAngle) &&
                    HasVariantAtAngle(vars, p.RotationAngle + Math.PI) &&
                    HasVariantAtAngle(vars, p.RotationAngle + Math.PI * 0.5) &&
                    HasVariantAtAngle(vars, p.RotationAngle + Math.PI * 1.5);
                detail = string.Format(Inv,
                    "variants={0} rawBend={1:F4} arcBendBefore={2:F4} isNonrect={3}",
                    vars.Count,
                    rawBend,
                    p.ArcBendBefore,
                    p.Profile != null && p.Profile.IsNonrect);
            }
            Check("compact_orientations_locks_thick_l_shape_only_if_curved_not_straight", ok, detail);
        }

        private static void TestCompactModeRotatesLShapeToNestLongArcsAndKeepsArcsLeftFacing()
        {
            LayoutOptions opts = MakeOpts(1220.0, 2400.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            groups.Add(MakeStraightLGroup("L1", "HL1", 0.0, 0.0, 600.5, 600.5, 45.0, verts));
            selected.Add("HL1");
            double[] heights = new double[] { 2100.0, 2000.0, 1900.0, 1800.0 };
            for (int i = 0; i < heights.Length; i++)
            {
                string hnd = "HA" + (i + 1).ToString(Inv);
                string lbl = "A" + (i + 1).ToString(Inv);
                groups.Add(MakeLongLeftArcGroup(lbl, hnd, 800.0 + i * 300.0, 0.0, 100.0, heights[i], -50.0, (i % 2 == 0), verts));
                selected.Add(hnd);
            }
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            Dictionary<string, double> baseAngles = new Dictionary<string, double>();
            for (int i = 0; i < col.Pieces.Count; i++)
            {
                baseAngles[col.Pieces[i].Label] = col.Pieces[i].RotationAngle;
            }
            BBox drawBox = new BBox(0.0, 0.0, 2400.0, 2200.0);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, drawBox, opts, verts, null, true);

            bool singleBoard = res.Boards.Count == 1 && res.Items.Count == 5;
            bool arcsLeftOk = true;
            double maxArcDeltaDeg = 0.0;
            double maxArcScore = double.NegativeInfinity;
            double lDeltaDeg = 0.0;
            double usedW = 0.0;
            if (res.Boards.Count >= 1)
            {
                double innerX0 = res.Boards[0].InnerBox.X0;
                double maxX1 = innerX0;
                for (int i = 0; i < res.Boards[0].Items.Count; i++)
                {
                    BoardItem item = res.Boards[0].Items[i];
                    if (item.ShapeTarget.X1 > maxX1)
                    {
                        maxX1 = item.ShapeTarget.X1;
                    }
                    double dDeg = Math.Abs(
                        NormalizedAngleDeltaRad(item.RotationAngle, baseAngles[item.Label])) * 180.0 / Math.PI;
                    if (item.Label == "L1")
                    {
                        lDeltaDeg = dDeg;
                    }
                    else
                    {
                        double score = OptionsAndPieces._bend_score_at(
                            item.Members, verts, item.RotationPoint, item.RotationAngle);
                        if (dDeg > maxArcDeltaDeg) maxArcDeltaDeg = dDeg;
                        if (score > maxArcScore) maxArcScore = score;
                        if (dDeg > 1.0 || score > DeviationAndRotation.ARC_BEND_EPS)
                        {
                            arcsLeftOk = false;
                        }
                    }
                }
                usedW = maxX1 - innerX0;
            }
            bool lRotated = lDeltaDeg > 1.0;
            bool savedWidth = usedW > 0.0 && usedW < 900.0;
            bool ok = singleBoard && arcsLeftOk && lRotated && savedWidth;
            Check("compact_mode_rotates_l_shape_to_nest_long_arcs_and_keeps_arcs_left_facing", ok,
                string.Format(Inv,
                    "boards={0} items={1} usedW={2:F1} lDeltaDeg={3:F1} maxArcDeltaDeg={4:F1} maxArcScore={5:F4}",
                    res.Boards.Count, res.Items.Count, usedW, lDeltaDeg, maxArcDeltaDeg, maxArcScore));
        }

        private static LayoutOptions MakeOptsMargins(
            double boardW,
            double boardH,
            double leftMargin,
            double rightMargin,
            double topMargin,
            double bottomMargin,
            double gap,
            string mode)
        {
            Dictionary<string, object> raw = new Dictionary<string, object>();
            raw["board_w"] = boardW;
            raw["board_h"] = boardH;
            raw["left_margin"] = leftMargin;
            raw["right_margin"] = rightMargin;
            raw["top_margin"] = topMargin;
            raw["bottom_margin"] = bottomMargin;
            raw["piece_gap"] = gap;
            raw["pack_mode"] = mode;
            return OptionsAndPieces.normalize_options(raw);
        }

        private static Dictionary<string, object> MakeRawOptsMargins(
            double boardW,
            double boardH,
            double leftMargin,
            double rightMargin,
            double topMargin,
            double bottomMargin,
            double gap,
            string mode)
        {
            Dictionary<string, object> raw = new Dictionary<string, object>();
            raw["board_w"] = boardW;
            raw["board_h"] = boardH;
            raw["left_margin"] = leftMargin;
            raw["right_margin"] = rightMargin;
            raw["top_margin"] = topMargin;
            raw["bottom_margin"] = bottomMargin;
            raw["piece_gap"] = gap;
            raw["pack_mode"] = mode;
            return raw;
        }

        private static double PolygonSignedArea(List<Point2D> pts)
        {
            double sum = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Point2D a = pts[i];
                Point2D b = pts[(i + 1) % n];
                sum += a.X * b.Y - b.X * a.Y;
            }
            return 0.5 * sum;
        }

        private static double PolygonPerimeter(List<Point2D> pts)
        {
            double len = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Point2D a = pts[i];
                Point2D b = pts[(i + 1) % n];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                len += Math.Sqrt(dx * dx + dy * dy);
            }
            return len;
        }

        private static AlignGroup MakePolygonGroup(
            string label,
            string handle,
            List<Point2D> pts,
            string eType,
            List<double> bulges,
            Dictionary<string, List<Point2D>> vertices)
        {
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            for (int i = 0; i < pts.Count; i++)
            {
                if (pts[i].X < minX) minX = pts[i].X;
                if (pts[i].Y < minY) minY = pts[i].Y;
                if (pts[i].X > maxX) maxX = pts[i].X;
                if (pts[i].Y > maxY) maxY = pts[i].Y;
            }
            vertices[handle] = pts;

            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = eType;
            c.Layer = "0";
            c.Closed = true;
            c.Flags = 1;
            c.Area = Math.Abs(PolygonSignedArea(pts));
            c.Length = PolygonPerimeter(pts);
            c.LL = new Point2D(minX, minY);
            c.UR = new Point2D(maxX, maxY);
            c.Bulges = bulges != null ? bulges : new List<double>();

            AlignGroup g = new AlignGroup();
            g.Label = label;
            g.BBox = new BBox(minX, minY, maxX, maxY);
            g.Members = new List<ScanContour>();
            g.Members.Add(c);
            g.Anchor = c;

            ScanText t = new ScanText();
            t.Handle = "T_" + handle;
            t.EType = "AcDbText";
            t.Label = label;
            t.Raw = label;
            t.Text = label;
            t.Height = 30.0;
            t.Width = 60.0;
            t.Insert = new Point2D(minX + 5.0, minY + 5.0);
            t.LL = new Point2D(minX + 5.0, minY + 5.0);
            t.UR = new Point2D(minX + 65.0, minY + 35.0);
            g.Text = t;
            return g;
        }

        private static List<Point2D> MakeRotatedRectPts(
            double cx,
            double cy,
            double w,
            double h,
            double angleDeg)
        {
            double rad = angleDeg * Math.PI / 180.0;
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
            double hw = w * 0.5;
            double hh = h * 0.5;
            double[] lx = new double[] { -hw, hw, hw, -hw };
            double[] ly = new double[] { -hh, -hh, hh, hh };
            List<Point2D> pts = new List<Point2D>();
            for (int i = 0; i < 4; i++)
            {
                double x = cx + lx[i] * cos - ly[i] * sin;
                double y = cy + lx[i] * sin + ly[i] * cos;
                pts.Add(new Point2D(x, y));
            }
            return pts;
        }

        private static List<Point2D> TransformItemPolygon(
            BoardItem item,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<Point2D> result = new List<Point2D>();
            if (item.Members == null || item.Members.Count == 0) return result;
            List<Point2D> src;
            if (!vertices.TryGetValue(item.Members[0].Handle, out src) || src == null)
            {
                return result;
            }
            for (int i = 0; i < src.Count; i++)
            {
                Point2D rp = DeviationAndRotation.RotatePoint(
                    src[i], item.RotationPoint, item.RotationAngle);
                result.Add(new Point2D(rp.X + item.ShapeDx, rp.Y + item.ShapeDy));
            }
            return result;
        }

        private static double PointToSegmentDist(Point2D p, Point2D a, Point2D b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            if (len2 <= 1.0e-12)
            {
                double px = p.X - a.X;
                double py = p.Y - a.Y;
                return Math.Sqrt(px * px + py * py);
            }
            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            double cx = a.X + t * dx;
            double cy = a.Y + t * dy;
            double ex = p.X - cx;
            double ey = p.Y - cy;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        private static double Cross(Point2D o, Point2D a, Point2D b)
        {
            return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        }

        private static bool OnSegment(Point2D p, Point2D a, Point2D b)
        {
            return p.X >= Math.Min(a.X, b.X) - 1.0e-9 &&
                p.X <= Math.Max(a.X, b.X) + 1.0e-9 &&
                p.Y >= Math.Min(a.Y, b.Y) - 1.0e-9 &&
                p.Y <= Math.Max(a.Y, b.Y) + 1.0e-9;
        }

        private static bool SegmentsIntersect(Point2D a, Point2D b, Point2D c, Point2D d)
        {
            double d1 = Cross(c, d, a);
            double d2 = Cross(c, d, b);
            double d3 = Cross(a, b, c);
            double d4 = Cross(a, b, d);
            if (((d1 > 1.0e-9 && d2 < -1.0e-9) || (d1 < -1.0e-9 && d2 > 1.0e-9)) &&
                ((d3 > 1.0e-9 && d4 < -1.0e-9) || (d3 < -1.0e-9 && d4 > 1.0e-9)))
            {
                return true;
            }
            if (Math.Abs(d1) <= 1.0e-9 && OnSegment(a, c, d)) return true;
            if (Math.Abs(d2) <= 1.0e-9 && OnSegment(b, c, d)) return true;
            if (Math.Abs(d3) <= 1.0e-9 && OnSegment(c, a, b)) return true;
            if (Math.Abs(d4) <= 1.0e-9 && OnSegment(d, a, b)) return true;
            return false;
        }

        private static bool PointInPolygon(Point2D p, List<Point2D> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Point2D pi = poly[i];
                Point2D pj = poly[j];
                bool cond = ((pi.Y > p.Y) != (pj.Y > p.Y)) &&
                    (p.X < (pj.X - pi.X) * (p.Y - pi.Y) / (pj.Y - pi.Y) + pi.X);
                if (cond) inside = !inside;
            }
            return inside;
        }

        private static double PolygonMinDistance(List<Point2D> a, List<Point2D> b)
        {
            if (a.Count == 0 || b.Count == 0) return double.PositiveInfinity;
            int na = a.Count;
            int nb = b.Count;
            for (int i = 0; i < na; i++)
            {
                Point2D a1 = a[i];
                Point2D a2 = a[(i + 1) % na];
                for (int j = 0; j < nb; j++)
                {
                    Point2D b1 = b[j];
                    Point2D b2 = b[(j + 1) % nb];
                    if (SegmentsIntersect(a1, a2, b1, b2)) return 0.0;
                }
            }
            if (PointInPolygon(a[0], b) || PointInPolygon(b[0], a)) return 0.0;
            double best = double.PositiveInfinity;
            for (int i = 0; i < na; i++)
            {
                for (int j = 0; j < nb; j++)
                {
                    double d = PointToSegmentDist(a[i], b[j], b[(j + 1) % nb]);
                    if (d < best) best = d;
                }
            }
            for (int j = 0; j < nb; j++)
            {
                for (int i = 0; i < na; i++)
                {
                    double d = PointToSegmentDist(b[j], a[i], a[(i + 1) % na]);
                    if (d < best) best = d;
                }
            }
            return best;
        }

        private static double MinPairwisePolygonGap(
            List<BoardState> boards,
            Dictionary<string, List<Point2D>> vertices)
        {
            double minGap = double.PositiveInfinity;
            for (int bi = 0; bi < boards.Count; bi++)
            {
                List<BoardItem> items = boards[bi].Items;
                List<List<Point2D>> polys = new List<List<Point2D>>();
                for (int i = 0; i < items.Count; i++)
                {
                    polys.Add(TransformItemPolygon(items[i], vertices));
                }
                for (int i = 0; i < polys.Count; i++)
                {
                    for (int j = i + 1; j < polys.Count; j++)
                    {
                        double d = PolygonMinDistance(polys[i], polys[j]);
                        if (d < minGap) minGap = d;
                    }
                }
            }
            return minGap;
        }

        private static double BoardUsedWidth(BoardState board)
        {
            double x0 = board.InnerBox.X0;
            double maxX1 = x0;
            for (int i = 0; i < board.Items.Count; i++)
            {
                if (board.Items[i].ShapeTarget.X1 > maxX1)
                {
                    maxX1 = board.Items[i].ShapeTarget.X1;
                }
            }
            return maxX1 - x0;
        }

        private static BBox ComputeDrawBox(List<AlignGroup> groups)
        {
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            for (int i = 0; i < groups.Count; i++)
            {
                BBox b = groups[i].BBox.Value;
                if (b.X0 < minX) minX = b.X0;
                if (b.Y0 < minY) minY = b.Y0;
                if (b.X1 > maxX) maxX = b.X1;
                if (b.Y1 > maxY) maxY = b.Y1;
            }
            return new BBox(minX, minY, maxX, maxY);
        }

        private static LayoutResult RunViaOrchestrate(
            List<AlignGroup> groups,
            Dictionary<string, List<Point2D>> vertices,
            Dictionary<string, object> rawOpts)
        {
            ScanData scan = new ScanData();
            scan.VerticesMap = vertices;
            AlignPlan plan = new AlignPlan();
            plan.Groups = groups;
            plan.SelectedHandles = new List<string>();
            for (int i = 0; i < groups.Count; i++)
            {
                AlignGroup g = groups[i];
                for (int j = 0; j < g.Members.Count; j++)
                {
                    scan.Contours.Add(g.Members[j]);
                    plan.SelectedHandles.Add(g.Members[j].Handle);
                }
                if (g.Text != null)
                {
                    scan.Texts.Add(g.Text);
                }
            }
            return OrchestrateAndValidate.layout_selected(plan, scan, plan.SelectedHandles, rawOpts);
        }

        private static void TestCompactObbRotatesDiagonalStripAndLocksCurvedDiagonal()
        {
            LayoutOptions opts = MakeOptsMargins(2440.0, 1220.0, 15.0, 15.0, 15.0, 15.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                string lbl = "S" + (i + 1).ToString(Inv);
                string hnd = "HS" + (i + 1).ToString(Inv);
                List<Point2D> pts = MakeRotatedRectPts(300.0 + i * 700.0, 300.0, 600.0, 80.0, 38.0);
                groups.Add(MakePolygonGroup(lbl, hnd, pts, "AcDbPolyline", new List<double>(), verts));
                selected.Add(hnd);
            }
            List<Point2D> curvedPts = MakeRotatedRectPts(3500.0, 300.0, 600.0, 80.0, 38.0);
            List<double> curvedBulges = new List<double>(new double[] { 0.0, 0.05, 0.0, 0.0 });
            AlignGroup curvedGroup = MakePolygonGroup("CS1", "HCS1", curvedPts, "AcDbPolyline", curvedBulges, verts);
            List<AlignGroup> orientGroups = new List<AlignGroup>();
            orientGroups.Add(groups[0]);
            orientGroups.Add(curvedGroup);
            List<string> orientSelected = new List<string>(new string[] { "HS1", "HCS1" });

            LayoutCollected orientCol = OptionsAndPieces.collect_selected_pieces(
                orientGroups, orientSelected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            bool hasUprightVariant = false;
            double minVariantW = double.PositiveInfinity;
            int curvedVarCount = -1;
            bool curvedLocked = false;
            int straightVarCount = 0;
            for (int i = 0; i < orientCol.Pieces.Count; i++)
            {
                LayoutPiece p = orientCol.Pieces[i];
                p.Profile = ProfileAndFrontier._piece_profile(
                    p, verts, OptionsAndPieces.PROFILE_STEP, false);
                List<LayoutPiece> vars = PackingBoard._compact_orientations(
                    p, verts, opts, OptionsAndPieces.PROFILE_STEP,
                    new Dictionary<string, List<LayoutPiece>>());
                if (p.Label == "S1")
                {
                    straightVarCount = vars.Count;
                    for (int vi = 0; vi < vars.Count; vi++)
                    {
                        if (vars[vi].Width < minVariantW) minVariantW = vars[vi].Width;
                        if (vars[vi].Width <= 115.0)
                        {
                            hasUprightVariant = true;
                        }
                    }
                }
                else if (p.Label == "CS1")
                {
                    curvedVarCount = vars.Count;
                    curvedLocked = vars.Count == 1 &&
                        Near(NormalizedAngleDeltaRad(vars[0].RotationAngle, p.RotationAngle), 0.0, 1.0e-6);
                }
            }

            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, ComputeDrawBox(groups), opts, verts, null, true);
            double usedW = res.Boards.Count > 0 ? BoardUsedWidth(res.Boards[0]) : double.PositiveInfinity;
            double minGap = MinPairwisePolygonGap(res.Boards, verts);
            bool packOk = res.Boards.Count == 1 && res.Items.Count == 4 && usedW < 500.0 && minGap >= opts.PieceGap - 0.5;
            bool ok = hasUprightVariant && curvedLocked && packOk;
            Check("compact_obb_rotates_diagonal_strip_and_locks_curved_diagonal", ok,
                string.Format(Inv,
                    "s1Vars={0} minVarW={1:F1} upright={2} curvedVars={3} curvedLocked={4} boards={5} items={6} usedW={7:F1} minGap={8:F2}",
                    straightVarCount, minVariantW, hasUprightVariant, curvedVarCount, curvedLocked,
                    res.Boards.Count, res.Items.Count, usedW,
                    minGap == double.PositiveInfinity ? -1.0 : minGap));
        }

        private static void TestEnhancedYRefinementTightensShiftedStepNesting()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            // Piece A: height 900, width 350, right recess at Y in [380, 560] (height 180, depth 180 -> x=170)
            List<Point2D> ptsA = new List<Point2D>();
            ptsA.Add(new Point2D(0.0, 0.0));
            ptsA.Add(new Point2D(350.0, 0.0));
            ptsA.Add(new Point2D(350.0, 380.0));
            ptsA.Add(new Point2D(170.0, 380.0));
            ptsA.Add(new Point2D(170.0, 560.0));
            ptsA.Add(new Point2D(350.0, 560.0));
            ptsA.Add(new Point2D(350.0, 900.0));
            ptsA.Add(new Point2D(0.0, 900.0));
            // Piece B: height 900, narrow body x in [160, 280] (width 120), left tongue at Y in [250, 380] (height 130, depth 160 -> x=0)
            // Net recess height 180 >= tongue 130 + 2*gap(15) + 20 = 180. Ideal dy=155 (window [145,165]).
            // Tightly nested total width: 350 + 15 + 120 = 485 mm. Unnested: 350 + 15 + 280 = 645 mm.
            List<Point2D> ptsB = new List<Point2D>();
            ptsB.Add(new Point2D(160.0 + 500.0, 0.0));
            ptsB.Add(new Point2D(280.0 + 500.0, 0.0));
            ptsB.Add(new Point2D(280.0 + 500.0, 900.0));
            ptsB.Add(new Point2D(160.0 + 500.0, 900.0));
            ptsB.Add(new Point2D(160.0 + 500.0, 380.0));
            ptsB.Add(new Point2D(0.0 + 500.0, 380.0));
            ptsB.Add(new Point2D(0.0 + 500.0, 250.0));
            ptsB.Add(new Point2D(160.0 + 500.0, 250.0));

            List<AlignGroup> groups = new List<AlignGroup>();
            groups.Add(MakePolygonGroup("A1", "HA1", ptsA, "AcDbPolyline", new List<double>(), verts));
            groups.Add(MakePolygonGroup("A2", "HA2", ptsB, "AcDbPolyline", new List<double>(), verts));
            List<string> selected = new List<string>(new string[] { "HA1", "HA2" });
            BBox drawBox = ComputeDrawBox(groups);

            string[] modes = new string[]
            {
                OptionsAndPieces.PACK_MODE_TAIL_REORDER,
                OptionsAndPieces.PACK_MODE_COMPACT
            };
            bool allOk = true;
            string detail = "";
            for (int mi = 0; mi < modes.Length; mi++)
            {
                LayoutOptions opts = MakeOptsMargins(2440.0, 1220.0, 15.0, 15.0, 15.0, 15.0, 15.0, modes[mi]);
                LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                    groups, selected, verts, opts.InnerW, opts.InnerH,
                    OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
                PackBoardsResult res = PackingStrategy._pack_boards(
                    col.Pieces, drawBox, opts, verts, null, true);
                double usedW = res.Boards.Count > 0 ? BoardUsedWidth(res.Boards[0]) : double.PositiveInfinity;
                double minGap = MinPairwisePolygonGap(res.Boards, verts);
                bool modeOk = res.Boards.Count == 1 && res.Items.Count == 2 &&
                    usedW < 490.0 && minGap >= opts.PieceGap - 0.5;
                if (!modeOk) allOk = false;
                if (detail.Length > 0) detail += " | ";
                detail += string.Format(Inv, "{0}:boards={1},items={2},usedW={3:F1},minGap={4:F2}",
                    modes[mi], res.Boards.Count, res.Items.Count, usedW,
                    minGap == double.PositiveInfinity ? -1.0 : minGap);
            }
            Check("enhanced_y_refinement_tightens_shifted_step_nesting", allOk, detail);
        }

        private static void TestCompactFineStepTightensMultiArcStripsWithZeroGapViolation()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            for (int i = 0; i < 12; i++)
            {
                string lbl = "ARC" + (i + 1).ToString(Inv);
                string hnd = "HARC" + (i + 1).ToString(Inv);
                groups.Add(MakeLongLeftArcGroup(lbl, hnd, i * 120.0, 0.0, 50.0, 1000.0, -8.0, true, verts));
            }
            Dictionary<string, object> rawOpts = MakeRawOptsMargins(
                900.0, 1220.0, 15.0, 15.0, 15.0, 15.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, double> baseAngles = new Dictionary<string, double>();
            LayoutOptions opts = OptionsAndPieces.normalize_options(rawOpts);
            List<string> selected = new List<string>();
            for (int i = 0; i < groups.Count; i++)
            {
                selected.Add(groups[i].Members[0].Handle);
            }
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            for (int i = 0; i < col.Pieces.Count; i++)
            {
                baseAngles[col.Pieces[i].Label] = col.Pieces[i].RotationAngle;
            }

            LayoutResult res = RunViaOrchestrate(groups, verts, rawOpts);
            double usedW = res.Boards.Count > 0 ? BoardUsedWidth(res.Boards[0]) : double.PositiveInfinity;
            double minGap = MinPairwisePolygonGap(res.Boards, verts);
            double maxDeltaDeg = 0.0;
            bool leftOk = true;
            for (int i = 0; i < res.Items.Count; i++)
            {
                BoardItem it = res.Items[i];
                double dDeg = Math.Abs(NormalizedAngleDeltaRad(it.RotationAngle, baseAngles[it.Label])) * 180.0 / Math.PI;
                if (dDeg > maxDeltaDeg) maxDeltaDeg = dDeg;
                if (dDeg > 1.0) leftOk = false;
            }
            bool ok = res.Boards.Count == 1 && res.Items.Count == 12 &&
                leftOk && minGap >= opts.PieceGap - 0.5 && usedW <= 799.0;
            Check("compact_fine_step_tightens_multi_arc_strips_with_zero_gap_violation", ok,
                string.Format(Inv,
                    "boards={0} items={1} usedW={2:F1} minGap={3:F2} maxDeltaDeg={4:F1} leftOk={5}",
                    res.Boards.Count, res.Items.Count, usedW,
                    minGap == double.PositiveInfinity ? -1.0 : minGap, maxDeltaDeg, leftOk));
        }

        private static void TestCompactConcavityAndWasteScoringFillsUChannel()
        {
            LayoutOptions opts = MakeOptsMargins(2440.0, 1220.0, 15.0, 15.0, 15.0, 15.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            // U/C-channel opening right: 420x1000, flange/spine thickness 100 -> cavity 320x800
            List<Point2D> uPts = new List<Point2D>();
            uPts.Add(new Point2D(0.0, 0.0));
            uPts.Add(new Point2D(420.0, 0.0));
            uPts.Add(new Point2D(420.0, 100.0));
            uPts.Add(new Point2D(100.0, 100.0));
            uPts.Add(new Point2D(100.0, 900.0));
            uPts.Add(new Point2D(420.0, 900.0));
            uPts.Add(new Point2D(420.0, 1000.0));
            uPts.Add(new Point2D(0.0, 1000.0));
            groups.Add(MakePolygonGroup("U1", "HU1", uPts, "AcDbPolyline", new List<double>(), verts));
            selected.Add("HU1");
            for (int i = 0; i < 3; i++)
            {
                string lbl = "B" + (i + 1).ToString(Inv);
                string hnd = "HB" + (i + 1).ToString(Inv);
                groups.Add(MakeRectGroup(lbl, hnd, 600.0 + i * 260.0, 0.0, 200.0, 200.0, verts));
                selected.Add(hnd);
            }
            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, ComputeDrawBox(groups), opts, verts, null, true);
            double usedW = res.Boards.Count > 0 ? BoardUsedWidth(res.Boards[0]) : double.PositiveInfinity;
            double minGap = MinPairwisePolygonGap(res.Boards, verts);
            bool ok = res.Boards.Count == 1 && res.Items.Count == 4 &&
                usedW <= 440.0 && minGap >= opts.PieceGap - 0.5;
            Check("compact_concavity_and_waste_scoring_fills_u_channel", ok,
                string.Format(Inv, "boards={0} items={1} usedW={2:F1} minGap={3:F2}",
                    res.Boards.Count, res.Items.Count, usedW,
                    minGap == double.PositiveInfinity ? -1.0 : minGap));
        }

        private static void TestCompactOverflowPromotionAndAreaThresholdMergesBoards()
        {
            // Inner board 1150 x 1190 (area = 1,368,500), gap = 15.
            // Optimal 1-board packing:
            //   Col 1 (width 550): 550x600 + gap(15) + 550x560 = 1175 <= 1190
            //   Col 2 (width 550): 550x580 + gap(15) + L-piece(550x570, arm 120, area 120000) with 400x400 inside cavity
            //   Total width = 550 + 15 + 550 = 1115 <= 1150
            //   Total actual area = 330000 + 308000 + 319000 + 120000 + 160000 = 1,237,000 (90.4% <= 92%).
            LayoutOptions opts = MakeOptsMargins(1180.0, 1220.0, 15.0, 15.0, 15.0, 15.0, 15.0, OptionsAndPieces.PACK_MODE_COMPACT);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            groups.Add(MakeRectGroup("P1", "HP1", 0.0, 0.0, 600.0, 550.0, verts));
            selected.Add("HP1");
            groups.Add(MakeRectGroup("P2", "HP2", 700.0, 0.0, 580.0, 550.0, verts));
            selected.Add("HP2");
            groups.Add(MakeRectGroup("P3", "HP3", 1400.0, 0.0, 560.0, 550.0, verts));
            selected.Add("HP3");
            groups.Add(MakeStraightLGroup("P4", "HP4", 2100.0, 0.0, 550.0, 570.0, 120.0, verts));
            selected.Add("HP4");
            groups.Add(MakeRectGroup("P5", "HP5", 2800.0, 0.0, 400.0, 400.0, verts));
            selected.Add("HP5");

            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, ComputeDrawBox(groups), opts, verts, null, true);
            double usedW = res.Boards.Count > 0 ? BoardUsedWidth(res.Boards[0]) : double.PositiveInfinity;
            double minGap = MinPairwisePolygonGap(res.Boards, verts);
            bool ok = res.Boards.Count == 1 && res.Items.Count == 5 && minGap >= opts.PieceGap - 0.5;
            Check("compact_overflow_promotion_and_area_threshold_merges_boards", ok,
                string.Format(Inv, "boards={0} items={1} usedW={2:F1} minGap={3:F2}",
                    res.Boards.Count, res.Items.Count, usedW,
                    minGap == double.PositiveInfinity ? -1.0 : minGap));
        }

        private static void TestTailReorderThreeToTwoAndZeroExpansionBackfill()
        {
            // Inner board 1000 x 1000, gap = 15.
            // Sequential label order: A1(450x900) -> B1, A2(600x900) -> B2, A3(450x900) -> B3, A4(arc 180+30 x 900) -> B3.
            // Optimal 2-board packing: [A2(600), A4(210)] = 825 <= 1000, [A1(450), A3(450)] = 915 <= 1000.
            LayoutOptions opts = MakeOptsMargins(1030.0, 1030.0, 15.0, 15.0, 15.0, 15.0, 15.0, OptionsAndPieces.PACK_MODE_TAIL_REORDER);
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            List<AlignGroup> groups = new List<AlignGroup>();
            List<string> selected = new List<string>();
            groups.Add(MakeRectGroup("A1", "HA1", 0.0, 0.0, 450.0, 900.0, verts));
            selected.Add("HA1");
            groups.Add(MakeRectGroup("A2", "HA2", 600.0, 0.0, 600.0, 900.0, verts));
            selected.Add("HA2");
            groups.Add(MakeRectGroup("A3", "HA3", 1300.0, 0.0, 450.0, 900.0, verts));
            selected.Add("HA3");
            groups.Add(MakeLongLeftArcGroup("A4", "HA4", 1900.0, 0.0, 180.0, 900.0, -30.0, true, verts));
            selected.Add("HA4");

            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups, selected, verts, opts.InnerW, opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT, null);
            Dictionary<string, double> baseAngles = new Dictionary<string, double>();
            for (int i = 0; i < col.Pieces.Count; i++)
            {
                baseAngles[col.Pieces[i].Label] = col.Pieces[i].RotationAngle;
            }
            PackBoardsResult res = PackingStrategy._pack_boards(
                col.Pieces, ComputeDrawBox(groups), opts, verts, null, true);
            double minGap = MinPairwisePolygonGap(res.Boards, verts);
            double arcDeltaDeg = 0.0;
            double arcScore = double.NegativeInfinity;
            bool arcOk = false;
            for (int i = 0; i < res.Items.Count; i++)
            {
                BoardItem it = res.Items[i];
                if (it.Label == "A4")
                {
                    arcDeltaDeg = Math.Abs(NormalizedAngleDeltaRad(it.RotationAngle, baseAngles["A4"])) * 180.0 / Math.PI;
                    arcScore = OptionsAndPieces._bend_score_at(it.Members, verts, it.RotationPoint, it.RotationAngle);
                    arcOk = arcDeltaDeg <= 1.0 && arcScore <= DeviationAndRotation.ARC_BEND_EPS;
                }
            }
            bool ok = res.Boards.Count <= 2 && res.Items.Count == 4 &&
                arcOk && minGap >= opts.PieceGap - 0.5;
            Check("tail_reorder_three_to_two_and_zero_expansion_backfill", ok,
                string.Format(Inv,
                    "boards={0} items={1} minGap={2:F2} arcDeltaDeg={3:F1} arcScore={4:F4} arcOk={5}",
                    res.Boards.Count, res.Items.Count,
                    minGap == double.PositiveInfinity ? -1.0 : minGap,
                    arcDeltaDeg, arcScore, arcOk));
        }
    }
}
