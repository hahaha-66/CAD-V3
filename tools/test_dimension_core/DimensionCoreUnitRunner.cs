using System;
using System.Collections.Generic;
using PureCS.Core.Dimension;

namespace PureCS.Tools.DimensionCoreUnit
{
    public static class Program
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string msg)
        {
            if (cond)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg);
            }
        }

        private static void AssertNear(double actual, double expected, double tol, string msg)
        {
            if (Math.Abs(actual - expected) <= tol)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg + " (expected=" + expected + ", actual=" + actual + ", tol=" + tol + ")");
            }
        }

        private static DimensionContour MakeRect(string handle, string layer, int color, double x0, double y0, double x1, double y1)
        {
            DimensionContour c = new DimensionContour();
            c.Handle = handle;
            c.EntityType = "AcDbPolyline";
            c.Layer = layer;
            c.Color = color;
            c.EffectiveColor = color;
            c.Closed = true;
            c.Ll = new object[] { x0, y0 };
            c.Ur = new object[] { x1, y1 };
            return c;
        }

        private static DimensionContour MakeCircle(string handle, string layer, int color, double cx, double cy, double r)
        {
            DimensionContour c = new DimensionContour();
            c.Handle = handle;
            c.EntityType = "AcDbCircle";
            c.Layer = layer;
            c.Color = color;
            c.EffectiveColor = color;
            c.Closed = true;
            c.Radius = r;
            c.P10 = new object[] { cx, cy };
            c.Ll = new object[] { cx - r, cy - r };
            c.Ur = new object[] { cx + r, cy + r };
            return c;
        }

        private static void TestRoundedText()
        {
            Assert(DimensionCore.RoundedText(12.345, 2) == "12.35",
                "RoundedText 2 decimals uses AwayFromZero");
            Assert(DimensionCore.RoundedText(10.0, 0) == "10", "RoundedText 0 decimals");
            Assert(DimensionCore.RoundedText(10.25, 1) == "10.3",
                "RoundedText 1 decimal uses AwayFromZero");
            Assert(DimensionCore.RoundedText(null, 2) == "", "RoundedText null returns empty");
            Assert(DimensionCore.RoundedText(double.NaN, 2) == "", "RoundedText NaN returns empty");
        }

        private static void TestResolveStyleAndFallbacks()
        {
            DimensionStyle def = DimensionCore.ResolveStyle(null);
            Assert(def.Color >= 1 && def.Color <= 255, "default style ACI color in [1,255]");
            Assert(def.TextHeight > 0.0 && def.ArrowSize > 0.0 && def.ExtensionOffset > 0.0, "default sizes positive");

            DimensionOptions bad = new DimensionOptions();
            bad.Color = 300;
            bad.TextHeight = -5.0;
            bad.ArrowSize = 0.0;
            bad.ExtensionOffset = -1.0;
            bad.ExtensionLength = double.NaN;
            bad.TextGap = double.PositiveInfinity;
            DimensionStyle fixedSt = DimensionCore.ResolveStyle(bad);
            Assert(fixedSt.Color == def.Color, "out-of-range color falls back to default");
            AssertNear(fixedSt.TextHeight, def.TextHeight, 1e-9, "negative text height falls back");
            AssertNear(fixedSt.ArrowSize, def.ArrowSize, 1e-9, "zero arrow size falls back");
            AssertNear(fixedSt.ExtensionOffset, def.ExtensionOffset, 1e-9, "negative ext offset falls back");
            AssertNear(fixedSt.ExtensionLength, def.ExtensionLength, 1e-9, "NaN ext length falls back");
            AssertNear(fixedSt.TextGap, def.TextGap, 1e-9, "Inf text gap falls back");

            DimensionOptions custom = new DimensionOptions();
            custom.Color = 3;
            custom.Decimals = 2;
            custom.TextHeight = 15.0;
            custom.ArrowSize = 6.0;
            DimensionStyle cs = DimensionCore.ResolveStyle(custom);
            Assert(cs.Color == 3 && cs.Decimals == 2, "custom color/decimals preserved");
            AssertNear(cs.TextHeight, 15.0, 1e-9, "custom text height preserved");
            AssertNear(cs.ArrowSize, 6.0, 1e-9, "custom arrow size preserved");
        }

        private static void TestSingleRectPlanAndAlignment()
        {
            List<DimensionContour> contours = new List<DimensionContour>();
            contours.Add(MakeRect("R1", "0", 1, 10.0, 20.0, 110.0, 70.0));
            DimensionOptions opts = new DimensionOptions();
            opts.Offset = 15.0;
            opts.Decimals = 1;

            DimensionPlan plan = DimensionCore.BuildPlan(contours, new string[] { "R1" }, new int[0], opts);
            Assert(plan.Mode == "plain", "single rect mode is plain");
            Assert(plan.MatchedCount == 1, "MatchedCount=1");
            Assert(plan.Items.Count == 1, "1 plan item");
            Assert(plan.Skipped.Count == 0, "0 skipped");
            Assert(DimensionCore.ValidatePlan(plan).Count == 0, "ValidatePlan has 0 problems");

            DimensionPlanItem it = plan.Items[0];
            AssertNear(it.Width, 100.0, 1e-6, "rect width=100");
            AssertNear(it.Height, 50.0, 1e-6, "rect height=50");
            AssertNear(it.Center.X, 60.0, 1e-6, "rect center X=60");
            AssertNear(it.Center.Y, 45.0, 1e-6, "rect center Y=45");

            bool hasHoriz = false;
            bool hasVert = false;
            for (int i = 0; i < it.Dimensions.Count; i++)
            {
                DimensionEntry d = it.Dimensions[i];
                double dx = Math.Abs(d.P2.X - d.P1.X);
                double dy = Math.Abs(d.P2.Y - d.P1.Y);
                if (dx > dy)
                {
                    hasHoriz = true;
                    AssertNear(dx, 100.0, 1e-6, "horizontal dim spans width 100");
                    AssertNear(dy, 0.0, 1e-6, "horizontal dim P1/P2 share Y");
                    Assert(d.Location != null && (d.Location.Y >= 70.0 || d.Location.Y <= 20.0), "horizontal dim placed outside rect Y span");
                }
                else
                {
                    hasVert = true;
                    AssertNear(dy, 50.0, 1e-6, "vertical dim spans height 50");
                    AssertNear(dx, 0.0, 1e-6, "vertical dim P1/P2 share X");
                    Assert(d.Location != null && (d.Location.X >= 110.0 || d.Location.X <= 10.0), "vertical dim placed outside rect X span");
                }
            }
            Assert(hasHoriz && hasVert, "rect plan contains both horizontal and vertical dimensions");
        }

        private static void TestCirclePlan()
        {
            List<DimensionContour> contours = new List<DimensionContour>();
            contours.Add(MakeCircle("C1", "0", 2, 50.0, 60.0, 25.0));
            DimensionPlan plan = DimensionCore.BuildPlan(contours, new string[] { "C1" }, new int[] { 2 }, new DimensionOptions());
            Assert(plan.Items.Count == 1, "circle plan has 1 item");
            Assert(DimensionCore.ValidatePlan(plan).Count == 0, "circle plan validates cleanly");
            DimensionPlanItem it = plan.Items[0];
            Assert(it.HasRadius && it.HasDiameter, "circle item records radius and diameter");
            AssertNear(it.Radius, 25.0, 1e-6, "circle radius=25");
            AssertNear(it.Diameter, 50.0, 1e-6, "circle diameter=50");
            AssertNear(it.Center.X, 50.0, 1e-6, "circle center X=50");
            AssertNear(it.Center.Y, 60.0, 1e-6, "circle center Y=60");
        }

        private static void TestColorAndLayerFiltering()
        {
            List<DimensionContour> contours = new List<DimensionContour>();
            contours.Add(MakeRect("A", "0", 1, 0, 0, 50, 30));
            contours.Add(MakeRect("B", "0", 1, 100, 0, 150, 30));
            contours.Add(MakeRect("C", "0", 3, 200, 0, 250, 30)); // wrong color
            DimensionPlan initPlan = DimensionCore.BuildPlan(contours, new string[] { "A" }, new int[0], new DimensionOptions());
            contours.Add(MakeRect("D", initPlan.Layer, 1, 300, 0, 350, 30)); // on dimension layer

            DimensionPlan plan = DimensionCore.BuildPlan(contours, new string[] { "A" }, new int[0], new DimensionOptions());
            Assert(plan.MatchedCount == 2, "only same-color non-dim-layer contours A,B matched");
            Assert(plan.Items.Count == 2, "2 dimensioned items");
            Assert(DimensionCore.ValidatePlan(plan).Count == 0, "filtered plan validates cleanly");
        }

        private static void TestMultiRowDeterministicOrderingAndAvoidance()
        {
            List<DimensionContour> contours = new List<DimensionContour>();
            // Deliberately unsorted order across two rows
            contours.Add(MakeRect("R2B", "0", 1, 120, 200, 180, 240));
            contours.Add(MakeRect("R1B", "0", 1, 120, 0, 180, 40));
            contours.Add(MakeRect("R2A", "0", 1, 0, 200, 60, 240));
            contours.Add(MakeRect("R1A", "0", 1, 0, 0, 60, 40));

            DimensionOptions opts = new DimensionOptions();
            opts.RowTolerance = 10.0;
            opts.Offset = 12.0;

            DimensionPlan p1 = DimensionCore.BuildPlan(contours, new string[] { "R1A" }, new int[] { 1 }, opts);
            // Reverse input order -> must yield identical deterministic item order
            contours.Reverse();
            DimensionPlan p2 = DimensionCore.BuildPlan(contours, new string[] { "R1A" }, new int[] { 1 }, opts);

            Assert(p1.Items.Count == 4 && p2.Items.Count == 4, "all 4 rects dimensioned");
            for (int i = 0; i < 4; i++)
            {
                Assert(p1.Items[i].Handle == p2.Items[i].Handle, "deterministic handle order independent of input permutation");
                Assert(p1.Items[i].Offset > 0.0, "positive dimension offset");
                for (int d = 0; d < p1.Items[i].Dimensions.Count; d++)
                {
                    DimensionEntry de = p1.Items[i].Dimensions[d];
                    Assert(!double.IsNaN(de.P1.X) && !double.IsNaN(de.P1.Y) && !double.IsNaN(de.P2.X) && !double.IsNaN(de.P2.Y),
                        "dimension endpoints finite");
                    if (de.HasTextClearance)
                    {
                        Assert(de.TextClearance >= 0.0, "non-negative text clearance");
                    }
                }
            }
            Assert(DimensionCore.ValidatePlan(p1).Count == 0, "multi-row plan validates cleanly");
        }

        private static void TestDegenerateAndBoundaryInputs()
        {
            DimensionPlan empty = DimensionCore.BuildPlan(new List<DimensionContour>(), new string[0], new int[0], new DimensionOptions());
            Assert(empty.Items.Count == 0, "empty input produces 0 items");

            DimensionPlan missingSel = DimensionCore.BuildPlan(new List<DimensionContour>(), new string[] { "NO_SUCH" }, new int[0], new DimensionOptions());
            Assert(missingSel.Problems.Count > 0, "missing selected handle records problem");

            List<DimensionContour> bad = new List<DimensionContour>();
            DimensionContour openPoly = MakeRect("OPEN", "0", 1, 0, 0, 50, 50);
            openPoly.Closed = false;
            bad.Add(openPoly);
            DimensionContour noBox = new DimensionContour();
            noBox.Handle = "NOBOX";
            noBox.EntityType = "AcDbPolyline";
            noBox.Layer = "0";
            noBox.Color = 1;
            noBox.EffectiveColor = 1;
            noBox.Closed = true;
            bad.Add(noBox);

            DimensionPlan plan = DimensionCore.BuildPlan(bad, new string[0], new int[] { 1 }, new DimensionOptions());
            Assert(plan.Items.Count == 0, "open/missing-bbox contours produce 0 items");
            Assert(plan.Skipped.Count >= 1, "degenerate contours recorded as skipped");
        }

        private static void TestCutlinePlanSegmented()
        {
            List<DimensionContour> contours = new List<DimensionContour>();
            contours.Add(MakeRect("S1", "0", 1, 0.0, 0.0, 100.0, 80.0));

            DimensionCutLine cut = new DimensionCutLine();
            cut.H = "CUT1";
            cut.Type = "AcDbLine";
            cut.Eff = 2;
            cut.Closed = false;
            cut.Pts.Add(new object[] { -10.0, 30.0 });
            cut.Pts.Add(new object[] { 110.0, 30.0 });
            cut.Bul.Add(0.0);
            cut.Bul.Add(0.0);

            List<DimensionCutLine> cuts = new List<DimensionCutLine>();
            cuts.Add(cut);
            DimensionReference refObj = new DimensionReference("CUT1", 2);
            DimensionOptions opts = new DimensionOptions();
            opts.Decimals = 1;
            opts.Offset = 15.0;

            DimensionPlan plan = DimensionCore.BuildCutlinePlan(contours, cuts, new string[] { "S1" }, new int[] { 1 }, opts, refObj);
            Assert(plan.Items.Count == 1, "cutline plan has 1 item");
            Assert(plan.HasSegmentedCount && plan.SegmentedCount == 1, "cutline plan segments contour");
            Assert(DimensionCore.ValidatePlan(plan).Count == 0, "segmented cutline plan validates cleanly");

            DimensionPlanItem it = plan.Items[0];
            Assert(it.HasCutCount && it.CutCount >= 1, "item records CutCount >= 1");
            double vertSum = 0.0;
            for (int i = 0; i < it.Dimensions.Count; i++)
            {
                DimensionEntry d = it.Dimensions[i];
                double dx = Math.Abs(d.P2.X - d.P1.X);
                double dy = Math.Abs(d.P2.Y - d.P1.Y);
                if (dy > dx)
                {
                    vertSum += dy;
                }
            }
            AssertNear(vertSum, 80.0, 1e-4, "segmented vertical dimensions sum to contour height 80");
        }

        private static void TestCutlinePlanFallbackAndReference()
        {
            List<DimensionContour> contours = new List<DimensionContour>();
            contours.Add(MakeRect("S1", "0", 1, 0.0, 0.0, 100.0, 80.0));
            DimensionCutLine miss = new DimensionCutLine();
            miss.H = "CUT_MISS";
            miss.Type = "AcDbLine";
            miss.Eff = 2;
            miss.Closed = false;
            miss.Pts.Add(new object[] { -10.0, 500.0 });
            miss.Pts.Add(new object[] { 110.0, 500.0 });
            miss.Bul.Add(0.0);
            miss.Bul.Add(0.0);
            List<DimensionCutLine> cuts = new List<DimensionCutLine>();
            cuts.Add(miss);
            DimensionReference refObj = new DimensionReference("CUT_MISS", 2);

            // Non-intersecting cutline -> fallback count incremented, plan still valid
            DimensionPlan plan = DimensionCore.BuildCutlinePlan(contours, cuts, new string[] { "S1" }, new int[] { 1 }, new DimensionOptions(), refObj);
            Assert(plan.Items.Count == 1, "cutline fallback still dimensions contour");
            Assert(plan.HasFallbackCount && plan.FallbackCount == 1, "fallback count = 1 when no cutline hits");
            Assert(DimensionCore.ValidatePlan(plan).Count == 0, "cutline fallback validates cleanly");
        }

        private static void TestValidatePlanDetectsCorruption()
        {
            List<string> nullProbs = DimensionCore.ValidatePlan(null);
            Assert(nullProbs.Count == 0, "ValidatePlan safely handles null plan");

            List<DimensionContour> contours = new List<DimensionContour>();
            contours.Add(MakeRect("R1", "0", 1, 0, 0, 100, 50));
            DimensionPlan plan = DimensionCore.BuildPlan(contours, new string[] { "R1" }, new int[] { 1 }, new DimensionOptions());
            plan.Items[0].Dimensions[0].P2 = null;
            List<string> probs = DimensionCore.ValidatePlan(plan);
            Assert(probs.Count > 0, "ValidatePlan catches null dimension endpoint");

            DimensionPlan plan2 = DimensionCore.BuildPlan(contours, new string[] { "R1" }, new int[] { 1 }, new DimensionOptions());
            plan2.Items[0].Dimensions[0].DisplayText = "";
            Assert(DimensionCore.ValidatePlan(plan2).Count > 0, "ValidatePlan catches empty DisplayText");

            DimensionPlan plan3 = DimensionCore.BuildPlan(contours, new string[] { "R1" }, new int[] { 1 }, new DimensionOptions());
            plan3.Items.Add(plan3.Items[0]);
            Assert(DimensionCore.ValidatePlan(plan3).Count > 0, "ValidatePlan catches duplicate item handle");
        }

        public static int Main()
        {
            TestRoundedText();
            TestResolveStyleAndFallbacks();
            TestSingleRectPlanAndAlignment();
            TestCirclePlan();
            TestColorAndLayerFiltering();
            TestMultiRowDeterministicOrderingAndAvoidance();
            TestDegenerateAndBoundaryInputs();
            TestCutlinePlanSegmented();
            TestCutlinePlanFallbackAndReference();
            TestValidatePlanDetectsCorruption();

            Console.WriteLine("DimensionCoreUnitRunner: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
