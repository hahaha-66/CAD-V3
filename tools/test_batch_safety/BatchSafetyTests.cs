using System;
using System.Collections.Generic;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Common;
using PureCS.Core.Layout;

namespace PureCS.Tests
{
    internal static class BatchSafetyTests
    {
        private static int _passed;
        private static int _failed;

        private static void Check(bool condition, string name)
        {
            if (condition)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        private static void CheckNear(double actual, double expected, double tol, string name)
        {
            if (Math.Abs(actual - expected) <= tol)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine(
                    "FAIL: " + name +
                    " (actual=" + actual.ToString("0.######") +
                    ", expected=" + expected.ToString("0.######") + ")");
            }
        }

        private static int Main()
        {
            TestFilterNewLayerHandles();
            TestCollectExistingLabels();
            TestPlanFromScanContinuesAutoLabels();
            TestAlignAvoidanceShiftY();
            TestShiftLayoutVertically();
            TestParseMaxBoardNumberAndFormatTag();
            TestLayoutAvoidanceShiftX();
            TestShiftLayoutHorizontallyDedupsSharedRefs();
            TestBounds2DAndCrossTaskExcludedLayers();
            TestShouldKeepLayoutScanText();
            TestShouldProtectDimensionInScope();
            TestIsDuplicateDimension();
            TestShouldKeepCutLineForContours();
            TestComputePostCleanupLayerState();
            TestPlanFromScanBatchSelectedAllowsExistingAlignLayer();
            TestComputeBoardNumberOffsetWithVectorFrames();
            TestIsDuplicateDimensionWithAltLoc();

            Console.WriteLine("PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void TestFilterNewLayerHandles()
        {
            List<string> actual = new List<string>();
            actual.Add("  a1 ");
            actual.Add("B2");
            actual.Add("c3");
            actual.Add("");
            actual.Add(null);
            actual.Add("C3");

            Dictionary<string, bool> pre = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            pre["A1"] = true;
            pre[" b2 "] = true;

            // Normalize pre keys the same way caller does, while FilterNewLayerHandles also handles norm lookup.
            Dictionary<string, bool> preNorm = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            preNorm["A1"] = true;
            preNorm["B2"] = true;

            Dictionary<string, bool> filtered = AlignBatchSafety.FilterNewLayerHandles(actual, preNorm);
            Check(filtered.Count == 1, "FilterNewLayerHandles count == 1");
            Check(filtered.ContainsKey("C3"), "FilterNewLayerHandles keeps C3");
            Check(filtered.ContainsKey("c3"), "FilterNewLayerHandles case-insensitive lookup");
            Check(!filtered.ContainsKey("A1"), "FilterNewLayerHandles skips A1");
            Check(!filtered.ContainsKey("B2"), "FilterNewLayerHandles skips B2");

            Dictionary<string, bool> withNullPre = AlignBatchSafety.FilterNewLayerHandles(actual, null);
            Check(withNullPre.Count == 3, "FilterNewLayerHandles null pre keeps all non-empty unique handles");

            // Case-sensitive preExistingHandles with lowercase & padded keys
            Dictionary<string, bool> preSensitive = new Dictionary<string, bool>(StringComparer.Ordinal);
            preSensitive["a1"] = true;
            preSensitive[" b2 "] = true;
            Dictionary<string, bool> filteredSensitive = AlignBatchSafety.FilterNewLayerHandles(actual, preSensitive);
            Check(filteredSensitive.Count == 1 && filteredSensitive.ContainsKey("C3"),
                "FilterNewLayerHandles handles case-sensitive padded preExistingHandles");
        }

        private static void TestCollectExistingLabels()
        {
            ScanData scan = new ScanData();
            ScanText t1 = new ScanText();
            t1.Handle = "1";
            t1.Label = "BH1";
            t1.Raw = "BH1";
            scan.Texts.Add(t1);

            ScanText t2 = new ScanText();
            t2.Handle = "2";
            t2.Raw = "{\\fSimSun;A10}";
            scan.Texts.Add(t2);

            List<AlignGroup> groups = new List<AlignGroup>();
            AlignGroup g1 = new AlignGroup();
            g1.Label = "BH2";
            groups.Add(g1);

            AlignOptions opts = new AlignOptions();
            opts.ExtraExistingLabels = new List<string>();
            opts.ExtraExistingLabels.Add("BH1");
            opts.ExtraExistingLabels.Add("bh2");
            opts.ExtraExistingLabels.Add("  BH3  ");
            opts.ExtraExistingLabels.Add("{\\fSimSun|b0;BH4}");
            opts.ExtraExistingLabels.Add("");
            opts.ExtraExistingLabels.Add(null);

            List<string> labels = AlignBatchSafety.CollectExistingLabels(scan, groups, opts);
            Check(labels.Count == 5, "CollectExistingLabels count == 5 (got " + labels.Count + ")");
            Check(labels.Contains("BH1"), "CollectExistingLabels contains BH1");
            Check(labels.Contains("A10"), "CollectExistingLabels contains cleaned A10");
            Check(labels.Contains("BH2"), "CollectExistingLabels contains BH2");
            Check(labels.Contains("BH3"), "CollectExistingLabels contains trimmed BH3");
            Check(labels.Contains("BH4"), "CollectExistingLabels contains cleaned BH4");

            List<string> noOpts = AlignBatchSafety.CollectExistingLabels(scan, groups, null);
            Check(noOpts.Count == 3, "CollectExistingLabels null options keeps scan+groups");
        }

        private static ScanContour MakeRectContour(string handle, string layer, double x0, double y0, double x1, double y1, int color)
        {
            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = layer;
            c.Color = color;
            c.Closed = true;
            c.Area = Math.Abs((x1 - x0) * (y1 - y0));
            c.LL = new Point2D(x0, y0);
            c.UR = new Point2D(x1, y1);
            return c;
        }

        private static List<Point2D> MakeRectVerts(double x0, double y0, double x1, double y1)
        {
            List<Point2D> pts = new List<Point2D>();
            pts.Add(new Point2D(x0, y0));
            pts.Add(new Point2D(x1, y0));
            pts.Add(new Point2D(x1, y1));
            pts.Add(new Point2D(x0, y1));
            return pts;
        }

        private static void TestPlanFromScanContinuesAutoLabels()
        {
            ScanData scan = new ScanData();
            ScanContour c = MakeRectContour("10A", "0", 0, 0, 200, 400, 7);
            scan.Contours.Add(c);
            scan.VerticesMap["10A"] = MakeRectVerts(0, 0, 200, 400);

            AlignOptions opts = new AlignOptions();
            opts.AlignLayer = Defaults.ALIGN_DEFAULT_LAYER;
            opts.AlignUnlabeledMode = LabelsAndProbe.UNLABELED_MODE_AUTO;
            opts.AlignAutoLabelPrefix = "BH";
            opts.ExtraExistingLabels = new List<string>();
            opts.ExtraExistingLabels.Add("BH1");
            opts.ExtraExistingLabels.Add("BH2");

            AlignPlan plan = AlignPlanRunner.PlanFromScan(scan, opts);
            Check(plan != null, "PlanFromScan returns non-null plan");
            Check(plan != null && plan.Groups.Count == 1, "PlanFromScan creates 1 unlabeled group");
            Check(plan != null && plan.Groups.Count == 1 && plan.Groups[0].Label == "BH3",
                "PlanFromScan continues auto label to BH3 (avoiding BH1/BH2)");
        }

        private static void TestAlignAvoidanceShiftY()
        {
            AlignLayout layout = new AlignLayout();
            layout.DestY = 0.0;
            layout.LabelLineY = -250.0;
            layout.LabelTextHeight = 100.0;
            layout.LabelGap = 180.0;

            AlignLayoutItem item = new AlignLayoutItem();
            item.ShapeTarget = new BBox(0.0, -200.0, 100.0, 200.0);
            item.LabelTarget = new Point2D(50.0, -250.0);
            item.ShapeDy = 10.0;
            item.RotationPoint = new Point2D(50.0, 0.0);
            layout.Items.Add(item);

            BBox? planned = AlignBatchSafety.ComputePlannedLayoutBox(layout);
            Check(planned.HasValue, "ComputePlannedLayoutBox returns value");
            CheckNear(planned.Value.X0, 0.0, 1e-6, "planned.X0");
            CheckNear(planned.Value.X1, 100.0, 1e-6, "planned.X1");
            CheckNear(planned.Value.Y1, 200.0, 1e-6, "planned.Y1");
            CheckNear(planned.Value.Y0, -250.0 - 100.0 * 1.3, 1e-6, "planned.Y0 includes label reserve");

            CheckNear(AlignBatchSafety.ComputeAvoidanceShiftY(null, layout, 200.0), 0.0, 1e-6,
                "ComputeAvoidanceShiftY null box -> 0");

            BBox farBox = new BBox(5000.0, 5000.0, 6000.0, 6000.0);
            CheckNear(AlignBatchSafety.ComputeAvoidanceShiftY(farBox, layout, 200.0), 0.0, 1e-6,
                "ComputeAvoidanceShiftY non-overlapping box -> 0");

            BBox overlappingBox = new BBox(20.0, -100.0, 500.0, 300.0);
            double shift = AlignBatchSafety.ComputeAvoidanceShiftY(overlappingBox, layout, 200.0);
            // targetTop = -100 - 200 = -300; planned.Y1 = 200; deltaY = -500
            CheckNear(shift, -500.0, 1e-6, "ComputeAvoidanceShiftY overlapping box shifts down to clear margin");

            AlignLayout empty = new AlignLayout();
            Check(!AlignBatchSafety.ComputePlannedLayoutBox(empty).HasValue,
                "ComputePlannedLayoutBox empty layout -> null");
            CheckNear(AlignBatchSafety.ComputeAvoidanceShiftY(overlappingBox, empty, 200.0), 0.0, 1e-6,
                "ComputeAvoidanceShiftY empty layout -> 0");
        }

        private static void TestShiftLayoutVertically()
        {
            AlignLayout layout = new AlignLayout();
            layout.DestY = 100.0;
            layout.LabelLineY = -100.0;
            layout.FinalBottom = -200.0;

            AlignLayoutItem item = new AlignLayoutItem();
            item.ShapeDy = 25.0;
            item.ShapeTarget = new BBox(10.0, 20.0, 110.0, 220.0);
            item.LabelTarget = new Point2D(60.0, -100.0);
            item.OrigLabelTarget = new Point2D(60.0, -110.0);
            item.RotationPoint = new Point2D(999.0, 888.0);
            layout.Items.Add(item);

            AlignBatchSafety.ShiftLayoutVertically(layout, -500.0);
            CheckNear(layout.DestY, -400.0, 1e-6, "ShiftLayoutVertically DestY");
            CheckNear(layout.LabelLineY, -600.0, 1e-6, "ShiftLayoutVertically LabelLineY");
            CheckNear(layout.FinalBottom, -700.0, 1e-6, "ShiftLayoutVertically FinalBottom");
            CheckNear(item.ShapeDy.Value, -475.0, 1e-6, "ShiftLayoutVertically ShapeDy");
            CheckNear(item.ShapeTarget.Value.Y0, -480.0, 1e-6, "ShiftLayoutVertically ShapeTarget.Y0");
            CheckNear(item.ShapeTarget.Value.Y1, -280.0, 1e-6, "ShiftLayoutVertically ShapeTarget.Y1");
            CheckNear(item.ShapeTarget.Value.X0, 10.0, 1e-6, "ShiftLayoutVertically keeps X0");
            CheckNear(item.LabelTarget.Value.Y, -600.0, 1e-6, "ShiftLayoutVertically LabelTarget.Y");
            CheckNear(item.OrigLabelTarget.Value.Y, -610.0, 1e-6, "ShiftLayoutVertically OrigLabelTarget.Y");
            CheckNear(item.RotationPoint.Value.X, 999.0, 1e-6, "ShiftLayoutVertically preserves RotationPoint.X");
            CheckNear(item.RotationPoint.Value.Y, 888.0, 1e-6, "ShiftLayoutVertically preserves RotationPoint.Y");

            AlignLayout sentinel = new AlignLayout();
            sentinel.DestY = 10.0;
            sentinel.FinalBottom = double.MaxValue;
            AlignBatchSafety.ShiftLayoutVertically(sentinel, -50.0);
            Check(sentinel.FinalBottom == double.MaxValue, "ShiftLayoutVertically leaves MaxValue FinalBottom");
            CheckNear(sentinel.DestY, -40.0, 1e-6, "ShiftLayoutVertically shifts DestY with sentinel FinalBottom");

            AlignBatchSafety.ShiftLayoutVertically(layout, 1e-12);
            CheckNear(layout.DestY, -400.0, 1e-6, "ShiftLayoutVertically ignores tiny deltaY");
        }

        private static void TestParseMaxBoardNumberAndFormatTag()
        {
            List<string> texts = new List<string>();
            texts.Add("板1");
            texts.Add("板 12");
            texts.Add("第3板");
            texts.Add("第 15 板");
            texts.Add("{\\fSimSun|b0|i0|c134|p2;板 4}");
            texts.Add("门板99");
            texts.Add("模板88");
            texts.Add("板0");
            texts.Add("A1");
            texts.Add("");
            texts.Add(null);

            Check(LayoutBatchSafety.ParseMaxBoardNumber(texts) == 15,
                "ParseMaxBoardNumber finds max 15 and ignores 门板99/模板88/板0");

            List<string> single = new List<string>();
            single.Add("{\\fSimSun|b0|i0|c134|p2;板 7}");
            Check(LayoutBatchSafety.ParseMaxBoardNumber(single) == 7,
                "ParseMaxBoardNumber parses MText wrapped board tag");

            List<string> none = new List<string>();
            none.Add("门板5");
            none.Add("BH12");
            Check(LayoutBatchSafety.ParseMaxBoardNumber(none) == 0,
                "ParseMaxBoardNumber returns 0 when no board tag matches");
            Check(LayoutBatchSafety.ParseMaxBoardNumber(null) == 0,
                "ParseMaxBoardNumber handles null list");

            Check(LayoutBatchSafety.FormatBoardTag(1, 0) == "板1", "FormatBoardTag(1, 0)");
            Check(LayoutBatchSafety.FormatBoardTag(1, 3) == "板4", "FormatBoardTag(1, 3)");
            Check(LayoutBatchSafety.FormatBoardTag(2, -5) == "板2", "FormatBoardTag ignores negative offset");
        }

        private static void TestLayoutAvoidanceShiftX()
        {
            LayoutResult layout = new LayoutResult();
            BoardStatePart2 board = new BoardStatePart2();
            board.Index = 1;
            board.Box = new BBox(0.0, 0.0, 1220.0, 2440.0);
            board.InnerBox = new BBox(10.0, 10.0, 1210.0, 2430.0);
            List<BoardFooterLine> footers = new List<BoardFooterLine>();
            footers.Add(new BoardFooterLine("summary", "sum", 610.0, -180.0, 100.0, 1000.0, 7));
            LayoutPart2.SetFooterLineObjects(board, footers);
            layout.Boards.Add(board);

            BBox? planned = LayoutBatchSafety.ComputePlannedBoardsBox(layout);
            Check(planned.HasValue, "ComputePlannedBoardsBox returns value");
            CheckNear(planned.Value.X0, 0.0, 1e-6, "planned boards X0");
            CheckNear(planned.Value.X1, 1220.0, 1e-6, "planned boards X1");
            CheckNear(planned.Value.Y1, 2560.0, 1e-6, "planned boards Y1 includes +120 tag reserve");
            CheckNear(planned.Value.Y0, -280.0, 1e-6, "planned boards Y0 includes footer line");

            CheckNear(LayoutBatchSafety.ComputeAvoidanceShiftX(null, layout, 600.0), 0.0, 1e-6,
                "ComputeAvoidanceShiftX null box -> 0");

            BBox farBox = new BBox(10000.0, 0.0, 12000.0, 2440.0);
            CheckNear(LayoutBatchSafety.ComputeAvoidanceShiftX(farBox, layout, 600.0), 0.0, 1e-6,
                "ComputeAvoidanceShiftX non-overlapping -> 0");

            BBox overlappingBox = new BBox(0.0, 0.0, 1500.0, 2440.0);
            // targetLeft = 1500 + 600 = 2100; planned.X0 = 0; deltaX = 2100
            CheckNear(LayoutBatchSafety.ComputeAvoidanceShiftX(overlappingBox, layout, 600.0), 2100.0, 1e-6,
                "ComputeAvoidanceShiftX overlapping shifts right by 2100");
        }

        private static void TestShiftLayoutHorizontallyDedupsSharedRefs()
        {
            LayoutResult layout = new LayoutResult();
            BoardStatePart2 board = new BoardStatePart2();
            board.Index = 1;
            board.Box = new BBox(0.0, 0.0, 1220.0, 2440.0);
            board.InnerBox = new BBox(10.0, 10.0, 1210.0, 2430.0);
            List<BoardFooterLine> footers = new List<BoardFooterLine>();
            footers.Add(new BoardFooterLine("summary", "sum", 610.0, -100.0, 50.0, 1000.0, 7));
            LayoutPart2.SetFooterLineObjects(board, footers);

            BoardItem sharedItem = new BoardItem();
            sharedItem.SlotBox = new BBox(20.0, 20.0, 220.0, 420.0);
            sharedItem.ShapeTarget = new BBox(25.0, 25.0, 215.0, 415.0);
            sharedItem.ShapeDx = 100.0;
            sharedItem.ShapeDy = 50.0;
            sharedItem.LabelTarget = new Point2D(120.0, 220.0);
            sharedItem.LabelBox = new BBox(80.0, 200.0, 160.0, 240.0);
            sharedItem.RotationPoint = new Point2D(777.0, 666.0);

            // Simulate PackingBoard.cs:363 where BOTH board.Items and layout.Items hold the same object ref!
            board.Items.Add(sharedItem);
            layout.Items.Add(sharedItem);
            layout.Boards.Add(board);

            LayoutBatchSafety.ShiftLayoutHorizontally(layout, 2100.0);

            CheckNear(board.Box.X0, 2100.0, 1e-6, "ShiftLayoutHorizontally board.Box.X0");
            CheckNear(board.Box.X1, 3320.0, 1e-6, "ShiftLayoutHorizontally board.Box.X1");
            CheckNear(board.InnerBox.X0, 2110.0, 1e-6, "ShiftLayoutHorizontally board.InnerBox.X0");
            CheckNear(board.InnerBox.X1, 3310.0, 1e-6, "ShiftLayoutHorizontally board.InnerBox.X1");
            CheckNear(LayoutPart2.GetFooterLineObjects(board)[0].X, 2710.0, 1e-6,
                "ShiftLayoutHorizontally footer X");

            // MUST be shifted ONCE (not 4200!)
            CheckNear(sharedItem.ShapeDx, 2200.0, 1e-6, "ShiftLayoutHorizontally ShapeDx shifted ONCE");
            CheckNear(sharedItem.SlotBox.X0, 2120.0, 1e-6, "ShiftLayoutHorizontally SlotBox.X0 shifted ONCE");
            CheckNear(sharedItem.SlotBox.X1, 2320.0, 1e-6, "ShiftLayoutHorizontally SlotBox.X1 shifted ONCE");
            CheckNear(sharedItem.ShapeTarget.X0, 2125.0, 1e-6, "ShiftLayoutHorizontally ShapeTarget.X0 shifted ONCE");
            CheckNear(sharedItem.ShapeTarget.X1, 2315.0, 1e-6, "ShiftLayoutHorizontally ShapeTarget.X1 shifted ONCE");
            CheckNear(sharedItem.LabelTarget.Value.X, 2220.0, 1e-6, "ShiftLayoutHorizontally LabelTarget.X shifted ONCE");
            CheckNear(sharedItem.LabelBox.Value.X0, 2180.0, 1e-6, "ShiftLayoutHorizontally LabelBox.X0 shifted ONCE");
            CheckNear(sharedItem.LabelBox.Value.X1, 2260.0, 1e-6, "ShiftLayoutHorizontally LabelBox.X1 shifted ONCE");
            CheckNear(sharedItem.RotationPoint.X, 777.0, 1e-6, "ShiftLayoutHorizontally preserves RotationPoint.X");
            CheckNear(sharedItem.RotationPoint.Y, 666.0, 1e-6, "ShiftLayoutHorizontally preserves RotationPoint.Y");
        }

        private static bool ListContainsIgnoreCase(IList<string> list, string target)
        {
            if (list == null)
            {
                return false;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void TestBounds2DAndCrossTaskExcludedLayers()
        {
            Bounds2D a = new Bounds2D(0.0, 0.0, 100.0, 100.0);
            Bounds2D b = new Bounds2D(150.0, 50.0, 250.0, 150.0);
            Check(!a.Intersects(b, 0.0), "Bounds2D.Intersects without pad is false");
            Check(a.Intersects(b, 50.0), "Bounds2D.Intersects with pad=50 touches");
            Bounds2D u = Bounds2D.Union(a, b);
            CheckNear(u.MinX, 0.0, 1e-6, "Bounds2D.Union MinX");
            CheckNear(u.MinY, 0.0, 1e-6, "Bounds2D.Union MinY");
            CheckNear(u.MaxX, 250.0, 1e-6, "Bounds2D.Union MaxX");
            CheckNear(u.MaxY, 150.0, 1e-6, "Bounds2D.Union MaxY");

            TaskLayerConfig cfg = new TaskLayerConfig();
            cfg.CleanLayer = "杂质隔离层";
            cfg.CleanOutputLayer = "净图输出层";
            cfg.InsetLayer = "内缩层";
            cfg.CutLayer = "切割层";
            cfg.AlignLayer = "水平对齐层";
            cfg.LayoutLayer = "排版层";
            cfg.FrameLayer = "板框层";
            cfg.DimensionLayer = "标注尺寸层";

            List<string> userExcl = new List<string>();
            userExcl.Add("  用户排除层  ");
            userExcl.Add("用户排除层");
            userExcl.Add("");
            userExcl.Add(null);

            string[] geomTasks = new string[] { "BH", "NS", "qg", "DQ", "QC" };
            for (int i = 0; i < geomTasks.Length; i++)
            {
                string tk = geomTasks[i];
                List<string> ex = TaskBatchIsolation.BuildCrossTaskExcludedLayers(tk, cfg, userExcl);
                Check(ListContainsIgnoreCase(ex, "用户排除层"), tk + " keeps userExcluded");
                Check(ListContainsIgnoreCase(ex, cfg.DimensionLayer), tk + " excludes DimensionLayer");
                Check(ListContainsIgnoreCase(ex, cfg.LayoutLayer), tk + " excludes LayoutLayer");
                Check(ListContainsIgnoreCase(ex, cfg.FrameLayer), tk + " excludes FrameLayer");
                Check(ex.Count == 4, tk + " exact deduped count == 4");
            }

            List<string> pb = TaskBatchIsolation.BuildCrossTaskExcludedLayers("PB", cfg, userExcl);
            Check(ListContainsIgnoreCase(pb, "用户排除层"), "PB keeps userExcluded");
            Check(ListContainsIgnoreCase(pb, cfg.DimensionLayer), "PB excludes DimensionLayer");
            Check(!ListContainsIgnoreCase(pb, cfg.AlignLayer), "PB must NOT exclude AlignLayer");
            Check(!ListContainsIgnoreCase(pb, cfg.InsetLayer), "PB must NOT exclude InsetLayer");
            Check(!ListContainsIgnoreCase(pb, cfg.CutLayer), "PB must NOT exclude CutLayer");
            Check(!ListContainsIgnoreCase(pb, cfg.CleanOutputLayer), "PB must NOT exclude CleanOutputLayer");

            List<string> jt = TaskBatchIsolation.BuildCrossTaskExcludedLayers("JT", cfg, userExcl);
            Check(ListContainsIgnoreCase(jt, cfg.DimensionLayer), "JT excludes DimensionLayer");
            Check(ListContainsIgnoreCase(jt, cfg.LayoutLayer), "JT excludes LayoutLayer");
            Check(ListContainsIgnoreCase(jt, cfg.FrameLayer), "JT excludes FrameLayer");
            Check(ListContainsIgnoreCase(jt, cfg.AlignLayer), "JT excludes AlignLayer");
            Check(jt.Count == 5, "JT exact deduped count == 5");

            List<string> bz = TaskBatchIsolation.BuildCrossTaskExcludedLayers("BZ", cfg, userExcl);
            Check(bz.Count == 1 && ListContainsIgnoreCase(bz, "用户排除层"), "BZ keeps only userExcluded");
            Check(!ListContainsIgnoreCase(bz, cfg.AlignLayer), "BZ must NOT exclude AlignLayer");
            Check(!ListContainsIgnoreCase(bz, cfg.LayoutLayer), "BZ must NOT exclude LayoutLayer");
            Check(!ListContainsIgnoreCase(bz, cfg.FrameLayer), "BZ must NOT exclude FrameLayer");
            Check(!ListContainsIgnoreCase(bz, cfg.InsetLayer), "BZ must NOT exclude InsetLayer");
            Check(!ListContainsIgnoreCase(bz, cfg.CutLayer), "BZ must NOT exclude CutLayer");
            Check(!ListContainsIgnoreCase(bz, cfg.CleanOutputLayer), "BZ must NOT exclude CleanOutputLayer");

            // Self-exclusion & layer "0" guards
            TaskLayerConfig conflictZero = new TaskLayerConfig();
            conflictZero.DimensionLayer = "0";
            conflictZero.LayoutLayer = "排版层";
            conflictZero.FrameLayer = "0";
            conflictZero.AlignLayer = "0";
            string[] allAuto = new string[] { "BH", "NS", "QG", "DQ", "PB", "QC", "JT" };
            for (int i = 0; i < allAuto.Length; i++)
            {
                List<string> ex0 = TaskBatchIsolation.BuildCrossTaskExcludedLayers(allAuto[i], conflictZero, null);
                Check(!ListContainsIgnoreCase(ex0, "0"), allAuto[i] + " never auto-excludes layer 0");
            }

            TaskLayerConfig conflictPb = new TaskLayerConfig();
            conflictPb.AlignLayer = "水平对齐层";
            conflictPb.DimensionLayer = "水平对齐层";
            List<string> pbConflict = TaskBatchIsolation.BuildCrossTaskExcludedLayers("PB", conflictPb, null);
            Check(!ListContainsIgnoreCase(pbConflict, "水平对齐层"), "PB must NOT self-exclude AlignLayer when DimensionLayer collides");

            TaskLayerConfig conflictQgDq = new TaskLayerConfig();
            conflictQgDq.InsetLayer = "内缩层";
            conflictQgDq.CutLayer = "切割层";
            conflictQgDq.LayoutLayer = "内缩层";
            conflictQgDq.FrameLayer = "切割层";
            List<string> qgConflict = TaskBatchIsolation.BuildCrossTaskExcludedLayers("QG", conflictQgDq, null);
            Check(!ListContainsIgnoreCase(qgConflict, "内缩层"), "QG must NOT self-exclude InsetLayer");
            List<string> dqConflict = TaskBatchIsolation.BuildCrossTaskExcludedLayers("DQ", conflictQgDq, null);
            Check(!ListContainsIgnoreCase(dqConflict, "内缩层"), "DQ must NOT self-exclude InsetLayer");
            Check(!ListContainsIgnoreCase(dqConflict, "切割层"), "DQ must NOT self-exclude CutLayer");

            TaskLayerConfig conflictJt = new TaskLayerConfig();
            conflictJt.CleanOutputLayer = "净图输出层";
            conflictJt.LayoutLayer = "净图输出层";
            List<string> jtConflict = TaskBatchIsolation.BuildCrossTaskExcludedLayers("JT", conflictJt, null);
            Check(!ListContainsIgnoreCase(jtConflict, "净图输出层"), "JT must NOT self-exclude CleanOutputLayer");
        }

        private static void TestShouldKeepLayoutScanText()
        {
            Bounds2D sel = new Bounds2D(0.0, 0.0, 1000.0, 1000.0);
            Bounds2D nearText = new Bounds2D(1200.0, 100.0, 1250.0, 140.0);
            Bounds2D midText = new Bounds2D(1400.0, 100.0, 1450.0, 140.0);
            Bounds2D farText = new Bounds2D(5000.0, 5000.0, 5100.0, 5100.0);

            Check(TaskBatchIsolation.ShouldKeepLayoutScanText("A1", farText, null, null, 300.0, 500.0),
                "ShouldKeepLayoutScanText full-drawing mode keeps far text");

            Dictionary<string, bool> picked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            picked["F9"] = true;

            Check(TaskBatchIsolation.ShouldKeepLayoutScanText(" f9 ", farText, sel, picked, 300.0, 500.0),
                "ShouldKeepLayoutScanText keeps picked text case-insensitive/trimmed even if far");
            Check(TaskBatchIsolation.ShouldKeepLayoutScanText("B1", nearText, sel, picked, 300.0, 500.0),
                "ShouldKeepLayoutScanText keeps text within padWithPicked=300");
            Check(!TaskBatchIsolation.ShouldKeepLayoutScanText("B2", midText, sel, picked, 300.0, 500.0),
                "ShouldKeepLayoutScanText drops unpicked text outside padWithPicked=300");
            Check(!TaskBatchIsolation.ShouldKeepLayoutScanText("B3", null, sel, picked, 300.0, 500.0),
                "ShouldKeepLayoutScanText drops unpicked text without bounds when picked set non-empty");

            Check(TaskBatchIsolation.ShouldKeepLayoutScanText("C1", midText, sel, null, 300.0, 500.0),
                "ShouldKeepLayoutScanText keeps text within padWithoutPicked=500");
            Check(!TaskBatchIsolation.ShouldKeepLayoutScanText("C2", farText, sel, null, 300.0, 500.0),
                "ShouldKeepLayoutScanText drops text outside padWithoutPicked=500");
            Check(TaskBatchIsolation.ShouldKeepLayoutScanText("C3", null, sel, null, 300.0, 500.0),
                "ShouldKeepLayoutScanText conservatively keeps text without bounds when no picked set");
        }

        private static void TestShouldProtectDimensionInScope()
        {
            Bounds2D scope = new Bounds2D(0.0, 0.0, 500.0, 500.0);
            Bounds2D inside = new Bounds2D(100.0, 100.0, 200.0, 200.0);
            Bounds2D near = new Bounds2D(650.0, 100.0, 750.0, 200.0);
            Bounds2D far = new Bounds2D(1000.0, 1000.0, 1200.0, 1200.0);

            Check(TaskBatchIsolation.ShouldProtectDimensionInScope(null, far, 200.0),
                "ShouldProtectDimensionInScope null scope -> true");
            Check(TaskBatchIsolation.ShouldProtectDimensionInScope(scope, null, 200.0),
                "ShouldProtectDimensionInScope null dimBounds -> true");
            Check(TaskBatchIsolation.ShouldProtectDimensionInScope(scope, inside, 200.0),
                "ShouldProtectDimensionInScope inside -> true");
            Check(TaskBatchIsolation.ShouldProtectDimensionInScope(scope, near, 200.0),
                "ShouldProtectDimensionInScope within pad -> true");
            Check(!TaskBatchIsolation.ShouldProtectDimensionInScope(scope, far, 200.0),
                "ShouldProtectDimensionInScope far -> false");
            Check(TaskBatchIsolation.ShouldProtectDimensionInScope(scope, near, 0.0),
                "ShouldProtectDimensionInScope non-positive pad defaults to 200");
        }

        private static DimSignature MakeSig(string kind, double x1, double y1, double x2, double y2, double lx, double ly)
        {
            DimSignature s = new DimSignature();
            s.Kind = kind;
            s.X1 = x1;
            s.Y1 = y1;
            s.X2 = x2;
            s.Y2 = y2;
            s.LocX = lx;
            s.LocY = ly;
            return s;
        }

        private static void TestIsDuplicateDimension()
        {
            List<DimSignature> existing = new List<DimSignature>();
            existing.Add(MakeSig("horizontal", 0.0, 0.0, 100.0, 0.0, 50.0, -30.0));
            existing.Add(MakeSig("vertical", 0.0, 0.0, 0.0, 200.0, -30.0, 100.0));
            existing.Add(MakeSig("aligned", 0.0, 0.0, 30.0, 40.0, 25.0, 10.0));
            existing.Add(MakeSig("diameter", 10.0, 10.0, 50.0, 10.0, 0.0, 0.0));

            Check(!TaskBatchIsolation.IsDuplicateDimension(existing[0], null, 1.0, 5.0),
                "IsDuplicateDimension null list -> false");
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("HORIZONTAL", 100.3, -0.2, 0.2, 0.3, 99.0, -27.0), existing, 1.0, 5.0),
                "IsDuplicateDimension horizontal reversed within tol -> true");
            Check(!TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("horizontal", 0.0, 0.0, 100.0, 0.0, 50.0, -50.0), existing, 1.0, 5.0),
                "IsDuplicateDimension horizontal different LocY -> false");
            Check(!TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("vertical", 0.0, 0.0, 100.0, 0.0, 50.0, -30.0), existing, 1.0, 5.0),
                "IsDuplicateDimension different kind -> false");
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("vertical", 0.0, 200.4, 0.2, -0.2, -26.5, 50.0), existing, 1.0, 5.0),
                "IsDuplicateDimension vertical reversed within tol -> true");
            Check(!TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("vertical", 0.0, 0.0, 0.0, 200.0, -45.0, 100.0), existing, 1.0, 5.0),
                "IsDuplicateDimension vertical different LocX -> false");
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("aligned", 30.2, 39.8, 0.1, 0.2, 26.0, 12.0), existing, 1.0, 5.0),
                "IsDuplicateDimension aligned reversed within tol -> true");
            Check(!TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("aligned", 0.0, 0.0, 30.0, 40.0, 60.0, 80.0), existing, 1.0, 5.0),
                "IsDuplicateDimension aligned far offset -> false");
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("diameter", 49.6, 10.3, 10.2, 9.7, 99.0, 99.0), existing, 1.0, 5.0),
                "IsDuplicateDimension diameter reversed within pointTol -> true");
            Check(!TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("diameter", 10.0, 10.0, 60.0, 10.0, 0.0, 0.0), existing, 1.0, 5.0),
                "IsDuplicateDimension diameter different chord -> false");
            // 45-degree rotated diameter with same center (30, 10) and diameter 40
            double r45 = 20.0 * Math.Sqrt(0.5);
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("diameter", 30.0 - r45, 10.0 - r45, 30.0 + r45, 10.0 + r45, 0.0, 0.0), existing, 1.0, 5.0),
                "IsDuplicateDimension 45-deg rotated diameter matches 0-deg -> true");
            // Different center, same diameter 40
            Check(!TaskBatchIsolation.IsDuplicateDimension(
                MakeSig("diameter", 20.0, 10.0, 60.0, 10.0, 0.0, 0.0), existing, 1.0, 5.0),
                "IsDuplicateDimension diameter different center -> false");
        }

        private static void TestShouldKeepCutLineForContours()
        {
            List<Bounds2D> boxes = new List<Bounds2D>();
            boxes.Add(new Bounds2D(0.0, 0.0, 500.0, 500.0));
            Bounds2D sameZone = new Bounds2D(100.0, -100.0, 100.0, 600.0);
            Bounds2D otherZone = new Bounds2D(2000.0, 2000.0, 2500.0, 2500.0);

            Check(TaskBatchIsolation.ShouldKeepCutLineForContours("C1", "R1", otherZone, null, 200.0),
                "ShouldKeepCutLineForContours empty boxes -> true");
            Check(TaskBatchIsolation.ShouldKeepCutLineForContours(" r1 ", "R1", otherZone, boxes, 200.0),
                "ShouldKeepCutLineForContours always keeps reference cut line");
            Check(TaskBatchIsolation.ShouldKeepCutLineForContours("C2", "R1", null, boxes, 200.0),
                "ShouldKeepCutLineForContours null cutBounds -> true");
            Check(TaskBatchIsolation.ShouldKeepCutLineForContours("C3", "R1", sameZone, boxes, 200.0),
                "ShouldKeepCutLineForContours same zone -> true");
            Check(!TaskBatchIsolation.ShouldKeepCutLineForContours("C4", "R1", otherZone, boxes, 200.0),
                "ShouldKeepCutLineForContours other zone -> false");
        }

        private static void TestComputePostCleanupLayerState()
        {
            bool finalOff;
            bool finalFrozen;
            bool finalLocked;

            TaskBatchIsolation.ComputePostCleanupLayerState(false, true, true, out finalOff, out finalFrozen, out finalLocked);
            Check(!finalOff && !finalFrozen && finalLocked, "ComputePostCleanupLayerState new layer -> on/thawed/locked");

            TaskBatchIsolation.ComputePostCleanupLayerState(true, true, false, out finalOff, out finalFrozen, out finalLocked);
            Check(finalOff && !finalFrozen && finalLocked, "ComputePostCleanupLayerState existing off -> keeps off & locked");

            TaskBatchIsolation.ComputePostCleanupLayerState(true, false, true, out finalOff, out finalFrozen, out finalLocked);
            Check(!finalOff && finalFrozen && finalLocked, "ComputePostCleanupLayerState existing frozen -> keeps frozen & locked");

            TaskBatchIsolation.ComputePostCleanupLayerState(true, true, true, out finalOff, out finalFrozen, out finalLocked);
            Check(finalOff && finalFrozen && finalLocked, "ComputePostCleanupLayerState existing off+frozen -> keeps both & locked");
        }

        private static void TestPlanFromScanBatchSelectedAllowsExistingAlignLayer()
        {
            ScanData scan = new ScanData();
            string alignLayer = Defaults.ALIGN_DEFAULT_LAYER;

            for (int i = 0; i < 4; i++)
            {
                string oldH = "E" + (i + 1).ToString();
                double ox = i * 300.0;
                scan.Contours.Add(MakeRectContour(oldH, alignLayer, ox, -2000.0, ox + 200.0, -1600.0, 7));
                scan.VerticesMap[oldH] = MakeRectVerts(ox, -2000.0, ox + 200.0, -1600.0);
            }
            ScanText oldText = new ScanText();
            oldText.Handle = "ET1";
            oldText.Layer = alignLayer;
            oldText.Label = "BH1";
            oldText.Raw = "BH1";
            oldText.Text = "BH1";
            oldText.Insert = new Point2D(100.0, -2100.0);
            oldText.LL = new Point2D(50.0, -2150.0);
            oldText.UR = new Point2D(150.0, -2080.0);
            scan.Texts.Add(oldText);

            List<string> selectedNew = new List<string>();
            for (int i = 0; i < 11; i++)
            {
                string h = "N" + (i + 1).ToString("D2");
                double nx = i * 300.0;
                scan.Contours.Add(MakeRectContour(h, "0", nx, 0.0, nx + 200.0, 400.0, 7));
                scan.VerticesMap[h] = MakeRectVerts(nx, 0.0, nx + 200.0, 400.0);
                selectedNew.Add(h);
            }

            AlignOptions batchOpts = new AlignOptions();
            batchOpts.AlignLayer = alignLayer;
            batchOpts.AlignUnlabeledMode = LabelsAndProbe.UNLABELED_MODE_AUTO;
            batchOpts.AlignAutoLabelPrefix = "BH";
            batchOpts.SelectedHandles = selectedNew;
            batchOpts.ExtraExistingLabels = new List<string>();
            batchOpts.ExtraExistingLabels.Add("BH1");

            AlignPlan batchPlan = AlignPlanRunner.PlanFromScan(scan, batchOpts);
            Check(batchPlan != null && batchPlan.Problems.Count == 0,
                "BatchSelected plan has 0 problems (got " + (batchPlan == null ? -1 : batchPlan.Problems.Count) + ")");
            Check(batchPlan != null && batchPlan.Layout != null && batchPlan.Layout.Items.Count == 11,
                "BatchSelected plan layout has 11 items");
            bool startsAtBh2 = false;
            if (batchPlan != null && batchPlan.Groups != null)
            {
                for (int i = 0; i < batchPlan.Groups.Count; i++)
                {
                    if (batchPlan.Groups[i].Label == "BH1")
                    {
                        startsAtBh2 = false;
                        break;
                    }
                    if (batchPlan.Groups[i].Label == "BH2")
                    {
                        startsAtBh2 = true;
                    }
                }
            }
            Check(startsAtBh2, "BatchSelected plan continues auto label from BH2 (no BH1)");

            AlignOptions fullOpts = new AlignOptions();
            fullOpts.AlignLayer = alignLayer;
            fullOpts.AlignUnlabeledMode = LabelsAndProbe.UNLABELED_MODE_AUTO;
            fullOpts.AlignAutoLabelPrefix = "BH";
            AlignPlan fullPlan = AlignPlanRunner.PlanFromScan(scan, fullOpts);
            bool hasDuplicateGuard = false;
            if (fullPlan != null && fullPlan.Problems != null)
            {
                for (int i = 0; i < fullPlan.Problems.Count; i++)
                {
                    if (fullPlan.Problems[i].IndexOf("避免重复移动", StringComparison.Ordinal) >= 0)
                    {
                        hasDuplicateGuard = true;
                        break;
                    }
                }
            }
            Check(hasDuplicateGuard, "Full-drawing mode still blocks when align layer is non-empty");
        }

        private static void TestComputeBoardNumberOffsetWithVectorFrames()
        {
            List<BBox> oneBoardFrames = new List<BBox>();
            oneBoardFrames.Add(new BBox(0.0, 0.0, 1220.0, 2440.0));
            oneBoardFrames.Add(new BBox(20.0, 20.0, 1200.0, 2420.0));
            for (int i = 0; i < 4; i++)
            {
                oneBoardFrames.Add(new BBox(i * 50.0, 2500.0, i * 50.0 + 40.0, 2620.0));
            }
            Check(LayoutBatchSafety.CountExistingTopLevelBoardFrames(oneBoardFrames, 300.0, 300.0) == 1,
                "CountExistingTopLevelBoardFrames 1 outer + 1 inner + 4 strokes == 1");
            Check(LayoutBatchSafety.ComputeBoardNumberOffset(new List<string>(), oneBoardFrames) == 1,
                "ComputeBoardNumberOffset 1 board with empty texts == 1");

            List<BBox> twoBoardFrames = new List<BBox>(oneBoardFrames);
            twoBoardFrames.Add(new BBox(1820.0, 0.0, 3040.0, 2440.0));
            twoBoardFrames.Add(new BBox(1840.0, 20.0, 3020.0, 2420.0));
            twoBoardFrames.Add(new BBox(1820.5, 0.5, 3040.5, 2440.5)); // duplicate outer within 1.0
            for (int i = 0; i < 4; i++)
            {
                twoBoardFrames.Add(new BBox(1820.0 + i * 50.0, 2500.0, 1820.0 + i * 50.0 + 40.0, 2620.0));
            }
            Check(LayoutBatchSafety.CountExistingTopLevelBoardFrames(twoBoardFrames, 300.0, 300.0) == 2,
                "CountExistingTopLevelBoardFrames 2 outers (+1 dup) + 2 inners + 8 strokes == 2");
            Check(LayoutBatchSafety.ComputeBoardNumberOffset(new List<string>(), twoBoardFrames) == 2,
                "ComputeBoardNumberOffset 2 boards with empty texts == 2");

            List<string> textWithBoard5 = new List<string>();
            textWithBoard5.Add("板5");
            Check(LayoutBatchSafety.ComputeBoardNumberOffset(textWithBoard5, twoBoardFrames) == 5,
                "ComputeBoardNumberOffset prefers max(text=5, frames=2) == 5");
        }

        private static DimSignature MakeSigWithAlt(
            string kind, double x1, double y1, double x2, double y2,
            double lx, double ly, double altX, double altY)
        {
            DimSignature s = MakeSig(kind, x1, y1, x2, y2, lx, ly);
            s.HasAltLoc = true;
            s.AltLocX = altX;
            s.AltLocY = altY;
            return s;
        }

        private static void TestIsDuplicateDimensionWithAltLoc()
        {
            List<DimSignature> existing = new List<DimSignature>();
            existing.Add(MakeSigWithAlt("horizontal", 0.0, 0.0, 400.0, 0.0, 200.0, 295.0, 200.0, 295.0));

            DimSignature candShifted = MakeSigWithAlt("horizontal", 0.0, 0.0, 400.0, 0.0, 200.0, 250.0, 200.0, 295.0);
            Check(TaskBatchIsolation.IsDuplicateDimension(candShifted, existing, 1.0, 50.0),
                "IsDuplicateDimension matches AutoCAD 2007 TextPosition-shifted DimLinePoint");

            DimSignature candBottom = MakeSigWithAlt("horizontal", 0.0, 0.0, 400.0, 0.0, 200.0, -50.0, 200.0, -50.0);
            Check(!TaskBatchIsolation.IsDuplicateDimension(candBottom, existing, 1.0, 50.0),
                "IsDuplicateDimension does not confuse opposite-side dimension (300mm away)");

            List<DimSignature> existingVert = new List<DimSignature>();
            existingVert.Add(MakeSigWithAlt("vertical", 0.0, 0.0, 0.0, 400.0, -95.0, 200.0, -95.0, 200.0));
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSigWithAlt("vertical", 0.0, 0.0, 0.0, 400.0, -50.0, 200.0, -95.0, 200.0), existingVert, 1.0, 50.0),
                "IsDuplicateDimension vertical matches AltLocX");

            List<DimSignature> existingAligned = new List<DimSignature>();
            existingAligned.Add(MakeSigWithAlt("aligned", 0.0, 0.0, 300.0, 400.0, 190.0, 160.0, 190.0, 160.0));
            Check(TaskBatchIsolation.IsDuplicateDimension(
                MakeSigWithAlt("aligned", 0.0, 0.0, 300.0, 400.0, 150.0, 200.0, 190.0, 160.0), existingAligned, 1.0, 50.0),
                "IsDuplicateDimension aligned matches AltLoc");
        }
    }
}
