using System;
using System.Collections.Generic;
using PureCS.Core.Overlap;

namespace PureCS.Tests.OverlapCoreUnit
{
    internal static class OverlapCoreUnitRunner
    {
        private static int _passed;
        private static int _failed;

        private delegate void ActionDelegate();

        private static int Main()
        {
            Run("ExactDuplicateLinesAndReversed", delegate { TestExactAndReversedLines(); });
            Run("PartialOverlapPreserved", delegate { TestPartialOverlapPreserved(); });
            Run("CollinearSubsumedLine", delegate { TestCollinearSubsumedLine(); });
            Run("SubsumedDisabledKeepsBoth", delegate { TestSubsumedDisabled(); });
            Run("CircleDuplicateAndNonOverlap", delegate { TestCircles(); });
            Run("ArcDuplicateAndSubsumed", delegate { TestArcs(); });
            Run("PolylineDuplicateAndClosedCircleEquiv", delegate { TestPolylineDuplicateAndCircle(); });
            Run("DifferentLayerOrColorKept", delegate { TestLayerAndColorSeparation(); });
            Run("CleanLayerAndInBlockSkipped", delegate { TestSkippedEntities(); });
            Run("ValidatePlanCatchesInvariants", delegate { TestValidatePlanInvariants(); });
            Run("GeometryMathHelpers", delegate { TestGeometryHelpers(); });
            Run("EmptyAndInvalidPointsHandled", delegate { TestEmptyAndInvalidPoints(); });

            Console.WriteLine("SUMMARY: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, ActionDelegate test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond)
            {
                throw new InvalidOperationException(msg);
            }
        }

        private static void AssertEqual(int expected, int actual, string msg)
        {
            if (expected != actual)
            {
                throw new InvalidOperationException(msg + " (expected=" + expected + ", actual=" + actual + ")");
            }
        }

        private static void AssertEqualStr(string expected, string actual, string msg)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(msg + " (expected=" + expected + ", actual=" + actual + ")");
            }
        }

        private static OverlapEntity Line(string h, double x0, double y0, double x1, double y1, string layer, int color)
        {
            OverlapEntity e = new OverlapEntity();
            e.Handle = h;
            e.Type = "LINE";
            e.Layer = layer;
            e.HasColor = true;
            e.Color = color;
            e.Points.Add(new OverlapPoint(x0, y0));
            e.Points.Add(new OverlapPoint(x1, y1));
            return e;
        }

        private static OverlapEntity Circle(string h, double cx, double cy, double r, string layer, int color)
        {
            OverlapEntity e = new OverlapEntity();
            e.Handle = h;
            e.Type = "CIRCLE";
            e.Layer = layer;
            e.HasColor = true;
            e.Color = color;
            e.Closed = true;
            // Core encodes circle as two opposite diameter endpoints
            e.Points.Add(new OverlapPoint(cx - r, cy));
            e.Points.Add(new OverlapPoint(cx + r, cy));
            return e;
        }

        private static OverlapEntity Arc(string h, double x0, double y0, double x1, double y1, double bulge, string layer, int color)
        {
            OverlapEntity e = new OverlapEntity();
            e.Handle = h;
            e.Type = "ARC";
            e.Layer = layer;
            e.HasColor = true;
            e.Color = color;
            e.Points.Add(new OverlapPoint(x0, y0));
            e.Points.Add(new OverlapPoint(x1, y1));
            e.Bulges.Add(bulge);
            e.Bulges.Add(0.0);
            return e;
        }

        private static OverlapEntity Poly(string h, OverlapPoint[] pts, double[] buls, bool closed, string layer, int color)
        {
            OverlapEntity e = new OverlapEntity();
            e.Handle = h;
            e.Type = "LWPOLYLINE";
            e.Layer = layer;
            e.HasColor = true;
            e.Color = color;
            e.Closed = closed;
            for (int i = 0; i < pts.Length; i++) e.Points.Add(pts[i]);
            for (int i = 0; i < buls.Length; i++) e.Bulges.Add(buls[i]);
            return e;
        }

        private static void TestExactAndReversedLines()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Line("A1", 0, 0, 100, 0, "0", 7));
            ents.Add(Line("A2", 100, 0, 0, 0, "0", 7)); // reversed duplicate
            ents.Add(Line("A3", 0, 0, 100, 0, "0", 7)); // exact duplicate
            ents.Add(Line("A4", 0, 20, 100, 20, "0", 7)); // distinct

            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(4, plan.ScannedCount, "scanned 4");
            AssertEqual(1, plan.GroupCount, "1 dup group");
            AssertEqual(2, plan.DeleteCount, "2 duplicates deleted");
            Assert(!plan.DeleteHandles.Contains("A4"), "distinct line A4 preserved");
            Assert(!plan.DeleteHandles.Contains(plan.Items[0].Keep), "kept handle not in delete list");
        }

        private static void TestPartialOverlapPreserved()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Line("B1", 0, 0, 100, 0, "0", 7));
            ents.Add(Line("B2", 50, 0, 150, 0, "0", 7)); // partial overlap only, neither subsumed
            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(0, plan.DeleteCount, "partial overlap keeps both segments");
        }

        private static void TestCollinearSubsumedLine()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Line("10", 0, 0, 100, 0, "0", 7));
            ents.Add(Line("20", 20, 0, 60, 0, "0", 7));
            OverlapPlan plan = OverlapCore.BuildPlan(ents, null, true);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(1, plan.SubsumedCount, "short line subsumed");
            AssertEqual(1, plan.DeleteCount, "1 deleted");
            Assert(plan.DeleteHandles.Contains("20"), "SHORT (20) deleted");
            Assert(!plan.DeleteHandles.Contains("10"), "LONG (10) kept");
        }

        private static void TestSubsumedDisabled()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Line("10", 0, 0, 100, 0, "0", 7));
            ents.Add(Line("20", 20, 0, 60, 0, "0", 7));
            OverlapPlan plan = OverlapCore.BuildPlan(ents, null, false);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(0, plan.SubsumedCount, "subsumed disabled");
            AssertEqual(0, plan.DeleteCount, "both kept when subsumed disabled");
        }

        private static void TestCircles()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Circle("C1", 10, 20, 5, "0", 3));
            ents.Add(Circle("C2", 10, 20, 5, "0", 3)); // duplicate
            ents.Add(Circle("C3", 10, 20, 8, "0", 3)); // concentric different radius
            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(1, plan.DeleteCount, "duplicate circle deleted");
            Assert(!plan.DeleteHandles.Contains("C3"), "different radius kept");
        }

        private static void TestArcs()
        {
            // Semicircle from (0,0) to (10,0) with bulge=1.0
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Arc("A1", 0, 0, 10, 0, 1.0, "0", 4));
            ents.Add(Arc("A2", 10, 0, 0, 0, -1.0, "0", 4)); // reversed same arc
            ents.Add(Arc("A3", 0, 0, 10, 0, 0.5, "0", 4)); // different bulge
            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(1, plan.DeleteCount, "reversed duplicate arc deleted");
            Assert(!plan.DeleteHandles.Contains("A3"), "different bulge arc kept");
        }

        private static void TestPolylineDuplicateAndCircle()
        {
            OverlapPoint[] rect1 = new OverlapPoint[]
            {
                new OverlapPoint(0, 0), new OverlapPoint(50, 0),
                new OverlapPoint(50, 30), new OverlapPoint(0, 30)
            };
            OverlapPoint[] rect2 = new OverlapPoint[]
            {
                new OverlapPoint(50, 0), new OverlapPoint(50, 30),
                new OverlapPoint(0, 30), new OverlapPoint(0, 0)
            }; // rotated start vertex
            double[] zero4 = new double[] { 0, 0, 0, 0 };

            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Poly("D1", rect1, zero4, true, "0", 2));
            ents.Add(Poly("D2", rect2, zero4, true, "0", 2));

            // Closed 2-vertex circle polyline (bulge=1,1) vs CIRCLE
            OverlapPoint[] cp = new OverlapPoint[] { new OverlapPoint(100, 0), new OverlapPoint(120, 0) };
            double[] cb = new double[] { 1.0, 1.0 };
            ents.Add(Poly("E1", cp, cb, true, "0", 2));
            ents.Add(Circle("CC", 110, 0, 10, "0", 2));

            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(2, plan.DeleteCount, "rotated rect dup + circle-equiv poly dup deleted");
            AssertEqual(2, plan.GroupCount, "2 groups");
        }

        private static void TestLayerAndColorSeparation()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Line("F1", 0, 0, 100, 0, "LayerA", 1));
            ents.Add(Line("F2", 0, 0, 100, 0, "LayerB", 1));
            ents.Add(Line("F3", 0, 0, 100, 0, "LayerA", 2));
            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(0, plan.DeleteCount, "different layer/color lines all kept");
        }

        private static void TestSkippedEntities()
        {
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(Line("1A", 0, 0, 10, 0, "杂质隔离层", 8)); // excluded before scan
            ents.Add(Line("1B", 0, 0, 10, 0, "杂质隔离层", 8)); // excluded before scan
            OverlapEntity blk = Line("1C", 0, 0, 10, 0, "0", 7);
            blk.InBlock = true;
            ents.Add(blk); // excluded before scan
            OverlapEntity unsup = new OverlapEntity();
            unsup.Handle = "1D";
            unsup.Type = "TEXT";
            unsup.Layer = "0";
            ents.Add(unsup); // scanned and skipped

            OverlapPlan plan = OverlapCore.BuildPlan(ents, "杂质隔离层", true);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan valid");
            AssertEqual(0, plan.DeleteCount, "none deleted");
            AssertEqual(1, plan.ScannedCount, "cleanLayer/inBlock excluded before scan; TEXT scanned");
            AssertEqual(1, plan.Skipped.Count, "unsupported TEXT recorded in Skipped");
        }

        private static void TestValidatePlanInvariants()
        {
            OverlapPlan bad = new OverlapPlan();
            OverlapPlanItem item = new OverlapPlanItem();
            item.Keep = "A1";
            item.Delete.Add("A1"); // keep also in delete
            item.Delete.Add("A2");
            bad.Items.Add(item);
            bad.DeleteHandles.Add("A1");
            bad.DeleteHandles.Add("A2");
            bad.DeleteHandles.Add("A2"); // duplicate delete handle
            List<string> problems = OverlapCore.ValidatePlan(bad);
            Assert(problems.Count >= 2, "ValidatePlan catches keep-in-delete and duplicate delete");
        }

        private static void TestGeometryHelpers()
        {
            OverlapPoint mid = OverlapCore.ArcPointAt(new OverlapPoint(0, 0), new OverlapPoint(10, 0), 1.0, 0.5);
            Assert(Math.Abs(mid.X - 5.0) < 1e-6 && Math.Abs(mid.Y - (-5.0)) < 1e-6, "ArcPointAt semicircle midpoint");

            double cx, cy, r, sw;
            Assert(OverlapCore.ArcCircleParams(new OverlapPoint(0, 0), new OverlapPoint(10, 0), 1.0, out cx, out cy, out r, out sw),
                "ArcCircleParams ok");
            Assert(Math.Abs(cx - 5.0) < 1e-6 && Math.Abs(cy) < 1e-6 && Math.Abs(r - 5.0) < 1e-6, "circle params match");

            Assert(OverlapCore.IsStraightBulge(new OverlapPoint(0, 0), new OverlapPoint(10, 0), 0.0), "bulge 0 is straight");
            Assert(!OverlapCore.IsStraightBulge(new OverlapPoint(0, 0), new OverlapPoint(10, 0), 0.5), "bulge 0.5 not straight");

            double ccx, ccy, diam;
            List<OverlapPoint> cpts = new List<OverlapPoint>(new OverlapPoint[] { new OverlapPoint(0, 0), new OverlapPoint(20, 0) });
            List<double> cbuls = new List<double>(new double[] { 1.0, 1.0 });
            Assert(OverlapCore.ClosedPolyAsCircle(cpts, cbuls, OverlapCore.TOLERANCE, OverlapCore.BULGE_TOLERANCE, out ccx, out ccy, out diam),
                "ClosedPolyAsCircle detects circle");
            Assert(Math.Abs(diam - 20.0) < 1e-5, "diameter 20");

            List<OverlapVertexPair> rev = OverlapCore.ReversePairs(OverlapCore.VertexPairs(cpts, cbuls), true);
            AssertEqual(2, rev.Count, "ReversePairs keeps count");
            Assert(Math.Abs(rev[0].Bulge - (-1.0)) < 1e-6, "ReversePairs negates bulge");
            AssertEqualStr("LINE", OverlapCore.SUPPORTED_TYPES[0], "SUPPORTED_TYPES[0]=LINE");
        }

        private static void TestEmptyAndInvalidPoints()
        {
            OverlapPlan emptyPlan = OverlapCore.BuildPlan(new List<OverlapEntity>());
            AssertEqual(0, OverlapCore.ValidatePlan(emptyPlan).Count, "empty plan valid");
            AssertEqual(0, emptyPlan.DeleteCount, "empty plan deletes 0");

            OverlapEntity badPt = Line("BAD1", double.NaN, 0, 10, 0, "0", 7);
            badPt.HasInvalidPoint = true;
            List<OverlapEntity> ents = new List<OverlapEntity>();
            ents.Add(badPt);
            ents.Add(Line("01", 0, 0, 10, 0, "0", 7));
            OverlapPlan plan = OverlapCore.BuildPlan(ents);
            AssertEqual(0, OverlapCore.ValidatePlan(plan).Count, "plan with invalid entity still valid");
            AssertEqual(0, plan.DeleteCount, "invalid entity skipped safely");
            Assert(plan.Skipped.Count >= 1, "invalid entity recorded in Skipped");
        }
    }
}
