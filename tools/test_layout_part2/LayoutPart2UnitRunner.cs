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
    }
}
