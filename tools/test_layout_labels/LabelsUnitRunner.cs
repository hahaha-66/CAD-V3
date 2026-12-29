using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;
using PureCS.Core.Layout;

namespace PureCS.Tools.LayoutLabelsUnit
{
    public static class LayoutLabelsUnitRunner
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int _passed;
        private static int _failed;

        public static int Main(string[] args)
        {
            try
            {
                TestEstimateTextWidthUnits();
                TestIntersectXIntervals();
                TestPlaceItemLabelInsideLargeRect();
                TestPlaceItemLabelInsideTallNarrowRect();
                TestPlaceItemLabelInsideTinyPieceFallback();
                TestGroupBoardItemsByRow();
                TestComputeRowBaselineY();
                TestBoardHasPianItems();
                TestFooterLinesEmptyOptions();
                TestFooterLinesMaterialQuantityCustomer();
                TestFooterLinesRepeatOverridesQuantity();
                TestFooterLinesLongTextHeightClamped();
                TestPlaceBoardLabelsMultiRowAndEmptyBoard();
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

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static PieceProfile MakeRectProfile(double w, double h, double step)
        {
            int bands = Math.Max(1, (int)Math.Ceiling(h / step));
            PieceProfile profile = new PieceProfile();
            profile.Step = step;
            profile.MaxBandThickness = w;
            profile.Left = new List<double?>(bands);
            profile.Right = new List<double?>(bands);
            profile.Spans = new List<List<Span2D>>(bands);
            profile.LabelIndices = new List<int>(bands);
            for (int i = 0; i < bands; i++)
            {
                profile.Left.Add(0.0);
                profile.Right.Add(w);
                List<Span2D> row = new List<Span2D>();
                row.Add(new Span2D(0.0, w));
                profile.Spans.Add(row);
                profile.LabelIndices.Add(i);
            }
            profile.LabelPrecompBox = new List<object>();
            profile.LabelPrecompBox.Add(null);
            return profile;
        }

        private static BoardItemPart2 MakeItem(
            string label,
            double x0,
            double y0,
            double w,
            double h,
            double labelW,
            double labelH)
        {
            BoardItemPart2 item = new BoardItemPart2();
            item.Label = label;
            item.ShapeTarget = new BBox(x0, y0, x0 + w, y0 + h);
            item.Width = w;
            item.Height = h;
            item.LabelWidth = labelW;
            item.LabelHeight = labelH;
            item.LabelTextHeight = labelH;
            item.Profile = MakeRectProfile(w, h, 2.0);
            return item;
        }

        private static void TestEstimateTextWidthUnits()
        {
            double wEmpty = Labels._estimate_text_width_units("");
            double wAscii = Labels._estimate_text_width_units("ABCD");
            double wCjk = Labels._estimate_text_width_units("你好世界");
            double wLong = Labels._estimate_text_width_units("ABCD1234");
            bool ok = wEmpty > 0.0 && wEmpty < wAscii &&
                wAscii > 0.0 &&
                wCjk > wAscii &&
                wLong > wAscii;
            Check("estimate_text_width_units", ok,
                string.Format(Inv, "empty={0:F2} ascii={1:F2} cjk={2:F2} long={3:F2}",
                    wEmpty, wAscii, wCjk, wLong));
        }

        private static void TestIntersectXIntervals()
        {
            List<Span2D> a = new List<Span2D>(new Span2D[] {
                new Span2D(0.0, 50.0), new Span2D(80.0, 120.0)
            });
            List<Span2D> b = new List<Span2D>(new Span2D[] {
                new Span2D(30.0, 90.0)
            });
            List<Span2D> inter = Labels._intersect_x_intervals(a, b);
            List<Span2D> empty = Labels._intersect_x_intervals(
                new List<Span2D>(new Span2D[] { new Span2D(0.0, 10.0) }),
                new List<Span2D>(new Span2D[] { new Span2D(20.0, 30.0) }));
            bool ok = inter.Count == 2 &&
                Near(inter[0].Start, 30.0, 1.0e-9) &&
                Near(inter[0].End, 50.0, 1.0e-9) &&
                Near(inter[1].Start, 80.0, 1.0e-9) &&
                Near(inter[1].End, 90.0, 1.0e-9) &&
                empty.Count == 0;
            Check("intersect_x_intervals", ok,
                string.Format(Inv, "inter_count={0} empty_count={1}", inter.Count, empty.Count));
        }

        private static void TestPlaceItemLabelInsideLargeRect()
        {
            BoardItemPart2 item = MakeItem("A1", 100.0, 200.0, 600.0, 400.0, 120.0, 80.0);
            Labels._place_item_label_inside(item, null);
            bool inside = item.LabelInsidePiece.HasValue && item.LabelInsidePiece.Value &&
                item.LabelTarget.HasValue &&
                item.LabelBox.HasValue &&
                item.LabelBox.Value.X0 >= item.ShapeTarget.X0 - 0.5 &&
                item.LabelBox.Value.X1 <= item.ShapeTarget.X1 + 0.5 &&
                item.LabelBox.Value.Y0 >= item.ShapeTarget.Y0 - 0.5 &&
                item.LabelBox.Value.Y1 <= item.ShapeTarget.Y1 + 0.5;
            bool unrotated = item.LabelRotation.HasValue && Near(item.LabelRotation.Value, 0.0, 1.0e-6);
            Check("place_item_label_inside_large_rect", inside && unrotated,
                string.Format(Inv, "inside={0} rot={1}",
                    item.LabelInsidePiece.HasValue ? item.LabelInsidePiece.Value.ToString() : "null",
                    item.LabelRotation.HasValue ? item.LabelRotation.Value.ToString("F4", Inv) : "null"));
        }

        private static void TestPlaceItemLabelInsideTallNarrowRect()
        {
            BoardItemPart2 item = MakeItem("LONG1", 0.0, 0.0, 100.0, 700.0, 320.0, 80.0);
            Labels._place_item_label_inside(item, null);
            bool inside = item.LabelInsidePiece.HasValue && item.LabelInsidePiece.Value &&
                item.LabelBox.HasValue &&
                item.LabelBox.Value.X0 >= -0.5 && item.LabelBox.Value.X1 <= 100.5 &&
                item.LabelBox.Value.Y0 >= -0.5 && item.LabelBox.Value.Y1 <= 700.5;
            bool rotated = item.LabelRotation.HasValue && Math.Abs(item.LabelRotation.Value) > 1.0;
            Check("place_item_label_inside_tall_narrow_rotates", inside && rotated,
                string.Format(Inv, "inside={0} rot={1}",
                    item.LabelInsidePiece.HasValue ? item.LabelInsidePiece.Value.ToString() : "null",
                    item.LabelRotation.HasValue ? item.LabelRotation.Value.ToString("F4", Inv) : "null"));
        }

        private static void TestPlaceItemLabelInsideTinyPieceFallback()
        {
            BoardItemPart2 item = MakeItem("Z99", 50.0, 50.0, 20.0, 20.0, 150.0, 100.0);
            Labels._place_item_label_inside(item, null);
            bool finite = item.LabelTarget.HasValue &&
                IsFinite(item.LabelTarget.Value.X) &&
                IsFinite(item.LabelTarget.Value.Y) &&
                item.LabelBox.HasValue &&
                IsFinite(item.LabelBox.Value.X0) &&
                IsFinite(item.LabelBox.Value.Y1);
            Check("place_item_label_inside_tiny_fallback", finite,
                item.LabelTarget.HasValue
                    ? string.Format(Inv, "target=({0:F1},{1:F1}) h={2}",
                        item.LabelTarget.Value.X, item.LabelTarget.Value.Y,
                        item.LabelTextHeight.HasValue ? item.LabelTextHeight.Value.ToString("F1", Inv) : "null")
                    : "target=null");
        }

        private static void TestGroupBoardItemsByRow()
        {
            List<BoardItem> items = new List<BoardItem>();
            items.Add(MakeItem("R1B", 400.0, 0.0, 200.0, 200.0, 80.0, 50.0));
            items.Add(MakeItem("R1A", 0.0, 10.0, 200.0, 200.0, 80.0, 50.0));
            items.Add(MakeItem("R2A", 0.0, 500.0, 200.0, 200.0, 80.0, 50.0));
            List<List<BoardItem>> rows = Labels._group_board_items_by_row(items);
            bool ok = rows.Count == 2 &&
                ((rows[0].Count == 2 && rows[1].Count == 1) || (rows[0].Count == 1 && rows[1].Count == 2));
            Check("group_board_items_by_row", ok, "row_count=" + rows.Count.ToString(Inv));
        }

        private static void TestComputeRowBaselineY()
        {
            List<BoardItem> emptyRow = new List<BoardItem>();
            double? nullY = Labels._compute_row_baseline_y(emptyRow);

            List<BoardItem> row = new List<BoardItem>();
            row.Add(MakeItem("A", 0.0, 100.0, 300.0, 200.0, 100.0, 60.0));
            row.Add(MakeItem("B", 350.0, 100.0, 300.0, 200.0, 100.0, 60.0));
            double? y = Labels._compute_row_baseline_y(row);
            bool ok = !nullY.HasValue && y.HasValue && y.Value >= 100.0 && y.Value <= 300.0;
            Check("compute_row_baseline_y", ok,
                "y=" + (y.HasValue ? y.Value.ToString("F2", Inv) : "null"));
        }

        private static void TestBoardHasPianItems()
        {
            LayoutOptions opts = new LayoutOptions();
            opts.LayoutPianFeatures = new List<string>(new string[] { "片", "PIAN" });

            BoardStatePart2 plainBoard = new BoardStatePart2();
            plainBoard.Box = new BBox(0.0, 0.0, 1220.0, 2400.0);
            plainBoard.Items.Add(MakeItem("A1", 0.0, 0.0, 200.0, 200.0, 80.0, 50.0));

            BoardStatePart2 pianBoard = new BoardStatePart2();
            pianBoard.Box = new BBox(0.0, 0.0, 1220.0, 2400.0);
            BoardItemPart2 pItem = MakeItem("B1-3片", 0.0, 0.0, 200.0, 200.0, 80.0, 50.0);
            pItem.PianExpanded = true;
            pianBoard.Items.Add(pItem);

            bool ok = !Labels._board_has_pian_items(plainBoard, opts) &&
                Labels._board_has_pian_items(pianBoard, opts) &&
                !Labels._board_has_pian_items(null, opts);
            Check("board_has_pian_items", ok, "plain=False pian=True null=False");
        }

        private static void TestFooterLinesEmptyOptions()
        {
            BoardStatePart2 board = new BoardStatePart2();
            board.Box = new BBox(0.0, 0.0, 1220.0, 2400.0);
            LayoutOptions opts = new LayoutOptions();
            List<BoardFooterLine> lines = Labels._build_board_footer_lines(board, opts);
            Check("footer_lines_empty_options", lines.Count == 0, "lines=" + lines.Count.ToString(Inv));
        }

        private static void TestFooterLinesMaterialQuantityCustomer()
        {
            BoardStatePart2 board = new BoardStatePart2();
            board.Box = new BBox(100.0, 500.0, 1320.0, 2900.0);
            LayoutOptions opts = new LayoutOptions();
            opts.Material = "MDF-18";
            opts.Quantity = "5";
            opts.Customer = "CUST-A";
            opts.LabelGap = 15.0;

            List<BoardFooterLine> lines = Labels._build_board_footer_lines(board, opts);
            bool ok = lines.Count == 3 &&
                lines[0].Kind == "material" && lines[0].Text == "MDF-18" &&
                lines[1].Kind == "quantity" && lines[1].Text == "5" &&
                lines[2].Kind == "customer" && lines[2].Text == "CUST-A" &&
                Near(lines[0].X, 710.0, 1.0e-6) &&
                lines[0].Y < board.Box.Y0 &&
                lines[1].Y < lines[0].Y &&
                lines[2].Y < lines[1].Y;
            Check("footer_lines_material_qty_customer", ok,
                lines.Count == 3
                    ? string.Format(Inv, "count=3 y0={0:F1} y1={1:F1} y2={2:F1}",
                        lines[0].Y, lines[1].Y, lines[2].Y)
                    : "count=" + lines.Count.ToString(Inv));
        }

        private static void TestFooterLinesRepeatOverridesQuantity()
        {
            BoardStatePart2 board = new BoardStatePart2();
            board.Box = new BBox(0.0, 0.0, 1220.0, 2400.0);
            board.RepeatCount = 3;
            BoardItemPart2 pItem = MakeItem("C1-3片", 0.0, 0.0, 200.0, 200.0, 80.0, 50.0);
            pItem.PianExpanded = true;
            board.Items.Add(pItem);

            LayoutOptions opts = new LayoutOptions();
            opts.Material = "PLY-12";
            opts.Quantity = "99";
            opts.LabelGap = 15.0;
            opts.LayoutPianFeatures = new List<string>(new string[] { "片" });

            List<BoardFooterLine> lines = Labels._build_board_footer_lines(board, opts);
            bool hasQty3 = false;
            bool hasRepeat = false;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Kind == "quantity" && lines[i].Text == "3") hasQty3 = true;
                if (lines[i].Kind == "repeat" && lines[i].Text.IndexOf("3", StringComparison.Ordinal) >= 0) hasRepeat = true;
            }
            Check("footer_lines_repeat_overrides_qty", hasQty3 && hasRepeat,
                string.Format(Inv, "count={0} qty3={1} repeat={2}", lines.Count, hasQty3, hasRepeat));
        }

        private static void TestFooterLinesLongTextHeightClamped()
        {
            BoardStatePart2 board = new BoardStatePart2();
            board.Box = new BBox(0.0, 0.0, 600.0, 1000.0);
            LayoutOptions opts = new LayoutOptions();
            opts.Customer = "VERY_LONG_CUSTOMER_NAME_ABCDEFGHIJKLMNOPQRSTUVWXYZ_0123456789";
            opts.LabelGap = 15.0;

            List<BoardFooterLine> lines = Labels._build_board_footer_lines(board, opts);
            bool ok = lines.Count == 1 &&
                lines[0].Height >= 24.0 &&
                lines[0].Height < 66.0 &&
                lines[0].MaxWidth > 500.0;
            Check("footer_lines_long_text_clamped", ok,
                lines.Count == 1
                    ? string.Format(Inv, "h={0:F2} maxW={1:F1}", lines[0].Height, lines[0].MaxWidth)
                    : "count=" + lines.Count.ToString(Inv));
        }

        private static void TestPlaceBoardLabelsMultiRowAndEmptyBoard()
        {
            BoardStatePart2 board = new BoardStatePart2();
            board.Box = new BBox(0.0, 0.0, 1220.0, 2400.0);
            board.Items.Add(MakeItem("A1", 20.0, 20.0, 400.0, 300.0, 100.0, 60.0));
            board.Items.Add(MakeItem("A2", 460.0, 20.0, 400.0, 300.0, 100.0, 60.0));
            board.Items.Add(MakeItem("B1", 20.0, 500.0, 400.0, 300.0, 100.0, 60.0));
            LayoutOptions opts = new LayoutOptions();
            opts.Material = "OAK";
            opts.LabelGap = 15.0;
            List<BoardFooterLine> footer = Labels._place_board_labels(board, opts);
            bool allPlaced = true;
            for (int i = 0; i < board.Items.Count; i++)
            {
                if (!board.Items[i].LabelTarget.HasValue || !board.Items[i].LabelBox.HasValue)
                {
                    allPlaced = false;
                    break;
                }
            }

            BoardStatePart2 emptyBoard = new BoardStatePart2();
            emptyBoard.Box = new BBox(0.0, 0.0, 1220.0, 2400.0);
            List<BoardFooterLine> emptyFooter = Labels._place_board_labels(emptyBoard, new LayoutOptions());
            Check("place_board_labels_multirow_and_empty",
                allPlaced && footer.Count == 1 && emptyFooter.Count == 0,
                string.Format(Inv, "allPlaced={0} footer={1} emptyFooter={2}",
                    allPlaced, footer.Count, emptyFooter.Count));
        }
    }
}
