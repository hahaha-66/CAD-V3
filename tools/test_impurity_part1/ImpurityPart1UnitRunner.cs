using System;
using System.Collections.Generic;
using PureCS.Core.Impurity;

namespace PureCS.Tools.ImpurityPart1Unit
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

        private static ImpurityRawEntity MakeRectPoly(string h, string layer, int eff, double x0, double y0, double w, double ht)
        {
            ImpurityRawEntity r = new ImpurityRawEntity();
            r.Handle = h;
            r.Etype = "LWPOLYLINE";
            r.Layer = layer;
            r.HasEff = true;
            r.Eff = eff;
            r.HasTc = true;
            r.Tc = 0;
            r.Closed = true;
            r.Pts = new List<ImpurityPoint>();
            r.Pts.Add(new ImpurityPoint(x0, y0));
            r.Pts.Add(new ImpurityPoint(x0 + w, y0));
            r.Pts.Add(new ImpurityPoint(x0 + w, y0 + ht));
            r.Pts.Add(new ImpurityPoint(x0, y0 + ht));
            r.HasBulges = true;
            r.Bulges = new List<double>(new double[] { 0.0, 0.0, 0.0, 0.0 });
            r.HasBbox = true;
            r.Bbox = new ImpurityBox(x0, y0, x0 + w, y0 + ht);
            r.HasArea = true;
            r.Area = w * ht;
            r.HasPerim = true;
            r.Perim = 2.0 * (w + ht);
            r.HasNv = true;
            r.Nv = 4;
            return r;
        }

        private static ImpurityRawEntity MakeCircle(string h, string layer, int eff, double cx, double cy, double rad)
        {
            ImpurityRawEntity r = new ImpurityRawEntity();
            r.Handle = h;
            r.Etype = "CIRCLE";
            r.Layer = layer;
            r.HasEff = true;
            r.Eff = eff;
            r.HasTc = true;
            r.Tc = 0;
            r.Closed = true;
            r.HasCenter = true;
            r.Center = new ImpurityPoint(cx, cy);
            r.Radius = rad;
            r.HasBbox = true;
            r.Bbox = new ImpurityBox(cx - rad, cy - rad, cx + rad, cy + rad);
            r.HasArea = true;
            r.Area = Math.PI * rad * rad;
            return r;
        }

        private static ImpurityRawEntity MakeLine(string h, string layer, int eff, double x0, double y0, double x1, double y1)
        {
            ImpurityRawEntity r = new ImpurityRawEntity();
            r.Handle = h;
            r.Etype = "LINE";
            r.Layer = layer;
            r.HasEff = true;
            r.Eff = eff;
            r.HasTc = true;
            r.Tc = 0;
            r.Closed = false;
            r.HasStartPt = true;
            r.StartPt = new ImpurityPoint(x0, y0);
            r.HasEndPt = true;
            r.EndPt = new ImpurityPoint(x1, y1);
            r.Pts = new List<ImpurityPoint>();
            r.Pts.Add(r.StartPt);
            r.Pts.Add(r.EndPt);
            r.HasBbox = true;
            r.Bbox = new ImpurityBox(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
            return r;
        }

        private static ImpurityRawEntity MakeText(string h, string etype, string layer, int eff, string text, double x, double y, double height)
        {
            ImpurityRawEntity r = new ImpurityRawEntity();
            r.Handle = h;
            r.Etype = etype;
            r.Layer = layer;
            r.HasEff = true;
            r.Eff = eff;
            r.Text = text;
            r.TextHeight = height;
            r.HasBbox = true;
            r.Bbox = new ImpurityBox(x, y, x + Math.Max(5.0, height * 2.0), y + height);
            return r;
        }

        private static bool AlwaysCancel()
        {
            return true;
        }

        private static void TestTextNormalizationAndMtextStrip()
        {
            Assert(ImpurityText.CleanHandle("  a1b2 ") == "A1B2", "CleanHandle trims and uppercases");
            Assert(ImpurityText.NormalizeCleanMode(null).Length > 0, "NormalizeCleanMode handles null");
            Assert(ImpurityText.NormalizeCleanScope(null).Length > 0, "NormalizeCleanScope handles null");

            string stripped = ImpurityText.StripCadText(@"{\fArial|b0;\C1;\H3.5;120%%c\P\S+0.1/-0.1;}");
            Assert(stripped.IndexOf("\\f", StringComparison.Ordinal) < 0, "StripCadText removes font code");
            Assert(stripped.IndexOf("\\C", StringComparison.Ordinal) < 0, "StripCadText removes color code");
            Assert(stripped.IndexOf("\\H", StringComparison.Ordinal) < 0, "StripCadText removes height code");
            Assert(stripped.IndexOf("{", StringComparison.Ordinal) < 0 && stripped.IndexOf("}", StringComparison.Ordinal) < 0, "StripCadText removes braces");
            Assert(stripped.IndexOf("Ø", StringComparison.Ordinal) >= 0, "StripCadText converts %%c to Ø");
            Assert(stripped.IndexOf("\n", StringComparison.Ordinal) >= 0, "StripCadText converts \\P to newline");
        }

        private static void TestProtectedTextAndNumericLabels()
        {
            Assert(ImpurityText.IsDimNumericText("120.5"), "120.5 recognized as numeric dim");
            Assert(!ImpurityText.IsDimNumericText("2025-12-01"), "date-like string rejected as dim numeric");
            Assert(!ImpurityText.IsDimNumericText(""), "empty text rejected as dim numeric");

            ImpurityRawEntity dim = new ImpurityRawEntity();
            dim.Handle = "D1"; dim.Etype = "DIMENSION"; dim.Layer = "0";
            Assert(ImpurityText.IsProtectedDimOrLabelRaw(dim), "DIMENSION entity is protected");

            ImpurityRawEntity mtext = MakeText("T1", "MTEXT", "0", 7, @"{\C2;Part A}", 10, 10, 5);
            Assert(ImpurityText.IsProtectedDimOrLabelRaw(mtext), "non-empty MTEXT is protected");

            ImpurityRawEntity emptyText = MakeText("T2", "MTEXT", "0", 7, @"{\C2;  }", 10, 10, 5);
            Assert(!ImpurityText.IsProtectedDimOrLabelRaw(emptyText), "whitespace-only MTEXT not protected");

            ImpurityRawEntity smallIns = new ImpurityRawEntity();
            smallIns.Handle = "I1"; smallIns.Etype = "INSERT"; smallIns.Layer = "0";
            smallIns.AttrTexts = new List<string>(new string[] { "A1" });
            smallIns.HasBbox = true; smallIns.Bbox = new ImpurityBox(0, 0, 50, 20);
            Assert(ImpurityText.IsProtectedDimOrLabelRaw(smallIns), "small labeled INSERT protected");

            ImpurityRawEntity hugeIns = new ImpurityRawEntity();
            hugeIns.Handle = "I2"; hugeIns.Etype = "INSERT"; hugeIns.Layer = "0";
            hugeIns.AttrTexts = new List<string>(new string[] { "TITLE" });
            hugeIns.HasBbox = true; hugeIns.Bbox = new ImpurityBox(0, 0, 1200, 900);
            Assert(!ImpurityText.IsProtectedDimOrLabelRaw(hugeIns), "huge INSERT (>800) not treated as compact label");
        }

        private static void TestFeatureMatchAndManualKeep()
        {
            List<ImpurityRawEntity> ents = new List<ImpurityRawEntity>();
            ents.Add(MakeRectPoly("A1", "0", 1, 0, 0, 100, 100));
            ents.Add(MakeRectPoly("A2", "0", 1, 200, 0, 100, 100));
            ents.Add(MakeRectPoly("B1", "0", 2, 400, 0, 50, 50));
            ents.Add(MakeRectPoly("CLN", "CLEAN_OUT", 1, 600, 0, 100, 100));

            string k1 = ImpurityText.EntityFeatureKey(ents[0]);
            string k2 = ImpurityText.EntityFeatureKey(ents[1]);
            Assert(k1.Length > 0 && k1 == k2, "identical style/type entities share FeatureKey");

            ImpurityFeatureMatchResult mr = ImpurityText.MatchEntitiesByFeature(ents, new string[] { "A1" }, "CLEAN_OUT");
            Assert(mr.MatchedHandles.Contains("A1") && mr.MatchedHandles.Contains("A2"), "feature match finds A1 & A2");
            Assert(!mr.MatchedHandles.Contains("CLN"), "feature match skips clean layer");

            ImpurityCleanupOptions opts = new ImpurityCleanupOptions();
            opts.CleanLayer = "CLEAN_OUT";
            ImpurityManualKeepPlan mk = ImpurityText.BuildManualKeepPlan(ents, new string[] { "A1" }, opts);
            Assert(mk.KeepHandles.Contains("A1"), "manual keep retains picked handle");
            Assert(mk.IsolateHandles.Contains("B1"), "manual keep isolates unmatched entity");
        }

        private static void TestGeometryPrimitivesAndSpatialIndex()
        {
            Assert(ImpurityGeometry.CanonEtype("AcDbPolyline") == "LWPOLYLINE" || ImpurityGeometry.CanonEtype("lwpolyline") == "LWPOLYLINE",
                "CanonEtype normalizes polyline type");

            List<ImpurityPoint> sq = new List<ImpurityPoint>(new ImpurityPoint[] {
                new ImpurityPoint(0, 0), new ImpurityPoint(10, 0), new ImpurityPoint(10, 5), new ImpurityPoint(0, 5)
            });
            List<double> zb = new List<double>(new double[] { 0, 0, 0, 0 });
            double a;
            double p;
            ImpurityGeometry.PolyAreaAndPerim(sq, zb, true, out a, out p);
            AssertNear(a, 50.0, 1e-8, "PolyAreaAndPerim area=50");
            AssertNear(p, 30.0, 1e-8, "PolyAreaAndPerim perim=30");

            ImpurityBox bb;
            Assert(ImpurityGeometry.TryPolyBbox(sq, zb, true, out bb), "TryPolyBbox succeeds");
            AssertNear(bb.MaxX, 10.0, 1e-9, "TryPolyBbox maxX=10");
            AssertNear(bb.MaxY, 5.0, 1e-9, "TryPolyBbox maxY=5");

            Assert(ImpurityGeometry.PipRay(5.0, 2.5, sq), "PipRay inside rect");
            Assert(!ImpurityGeometry.PipRay(15.0, 2.5, sq), "PipRay outside rect");
            Assert(ImpurityGeometry.BboxStrictlyContains(new ImpurityBox(0, 0, 100, 100), new ImpurityBox(10, 10, 90, 90), 0.0),
                "BboxStrictlyContains true");
            Assert(ImpurityGeometry.BboxesOverlap(new ImpurityBox(0, 0, 10, 10), new ImpurityBox(9, 9, 20, 20), 0.0),
                "BboxesOverlap true");

            List<ImpurityBox> boxes = new List<ImpurityBox>(new ImpurityBox[] {
                new ImpurityBox(0, 0, 10, 10),
                new ImpurityBox(50, 50, 60, 60)
            });
            List<bool> valid = new List<bool>(new bool[] { true, true });
            ImpurityBboxGrid grid = ImpurityGeometry.BuildBboxGrid(boxes, valid, 20.0, 64);
            List<int> hits = ImpurityGeometry.QueryBboxGrid(grid, new ImpurityBox(-1, -1, 11, 11), 0.0, 64);
            Assert(hits.Count == 1 && hits[0] == 0, "BboxGrid returns only overlapping box 0");
        }

        private static void TestOpenGeometryAndLoopChaining()
        {
            AssertNear(ImpurityGeometry.PointToSegDist(5, 4, new ImpurityPoint(0, 0), new ImpurityPoint(10, 0)), 4.0, 1e-9,
                "PointToSegDist perpendicular=4");
            Assert(ImpurityGeometry.SegsIntersect(new ImpurityPoint(0, 0), new ImpurityPoint(10, 10),
                new ImpurityPoint(0, 10), new ImpurityPoint(10, 0)), "SegsIntersect X crossing");
            Assert(!ImpurityGeometry.SegsIntersect(new ImpurityPoint(0, 0), new ImpurityPoint(10, 0),
                new ImpurityPoint(0, 5), new ImpurityPoint(10, 5)), "SegsIntersect parallel false");

            // 4 open LINE segments forming a closed 100x80 contour loop must be chained & kept
            List<ImpurityEntity> loopEnts = new List<ImpurityEntity>();
            loopEnts.Add(ImpurityClassify.NormalizeEntity(MakeLine("L1", "0", 1, 0, 0, 100, 0)));
            loopEnts.Add(ImpurityClassify.NormalizeEntity(MakeLine("L2", "0", 1, 100, 0, 100, 80)));
            loopEnts.Add(ImpurityClassify.NormalizeEntity(MakeLine("L3", "0", 1, 100, 80, 0, 80)));
            loopEnts.Add(ImpurityClassify.NormalizeEntity(MakeLine("L4", "0", 1, 0, 80, 0, 0)));
            loopEnts.Add(ImpurityClassify.NormalizeEntity(MakeLine("STRAY", "0", 1, 500, 500, 505, 500)));

            ImpurityLoopInfo info = ImpurityGeometry.FindLoopChainedOpenInfo(loopEnts, 10.0, 2.0, 25000.0);
            Assert(info.KeptHandles.ContainsKey("L1") && info.KeptHandles.ContainsKey("L2")
                && info.KeptHandles.ContainsKey("L3") && info.KeptHandles.ContainsKey("L4"),
                "FindLoopChainedOpenInfo keeps all 4 loop edges");
            Assert(!info.KeptHandles.ContainsKey("STRAY"), "FindLoopChainedOpenInfo excludes stray short line");
        }

        private static void TestNormalizeEntity()
        {
            ImpurityEntity rect = ImpurityClassify.NormalizeEntity(MakeRectPoly("R1", "0", 1, 0, 0, 100, 50));
            Assert(rect != null && rect.Closed && rect.Nv == 4, "NormalizeEntity closed rect");
            AssertNear(rect.W, 100.0, 1e-6, "normalized width=100");
            AssertNear(rect.HDim, 50.0, 1e-6, "normalized height=50");

            ImpurityEntity circ = ImpurityClassify.NormalizeEntity(MakeCircle("C1", "0", 2, 10, 20, 15));
            Assert(circ != null && circ.Closed && circ.Etype == "CIRCLE", "NormalizeEntity circle");
            AssertNear(circ.Area, Math.PI * 225.0, 1e-4, "normalized circle area");

            ImpurityEntity txt = ImpurityClassify.NormalizeEntity(MakeText("T1", "MTEXT", "0", 7, @"{\C3;50}", 0, 0, 8.0));
            Assert(txt != null && txt.CleanText == "50", "NormalizeEntity strips MTEXT");
            AssertNear(ImpurityText.EffectiveTextHeight(txt), 8.0, 1e-9, "EffectiveTextHeight=8");
        }

        private static void TestInduceSampleStyleBenchmarks()
        {
            List<ImpurityEntity> all = new List<ImpurityEntity>();
            ImpurityEntity e1 = ImpurityClassify.NormalizeEntity(MakeRectPoly("O1", "0", 1, 0, 0, 200, 150));
            ImpurityEntity e2 = ImpurityClassify.NormalizeEntity(MakeCircle("DEBRIS", "0", 8, 500, 500, 0.5));
            all.Add(e1);
            all.Add(e2);
            List<ImpurityEntity> picked = new List<ImpurityEntity>();
            picked.Add(e1);

            ImpuritySampleBenchmarks bm = ImpurityClassify.InduceSampleStyleBenchmarks(picked, all);
            Assert(bm.ClosedStyles.Count >= 1, "benchmarks capture picked closed style");
            Assert(bm.RefContourDim >= 150.0, "benchmarks compute positive RefContourDim");
        }

        private static void TestBuildCleanupPlanSyntheticDrawing()
        {
            List<ImpurityRawEntity> drawing = new List<ImpurityRawEntity>();
            // Legal contour picked as sample + matching sibling
            drawing.Add(MakeRectPoly("OUT1", "0", 1, 0, 0, 300, 200));
            drawing.Add(MakeRectPoly("OUT2", "0", 1, 400, 0, 250, 180));
            // Tiny isolated debris with unrelated color (clutter)
            drawing.Add(MakeRectPoly("DEB1", "0", 8, 1000, 1000, 1.0, 1.0));
            drawing.Add(MakeLine("DEB2", "0", 8, 1100, 1000, 1102, 1001));
            // Protected DIMENSION & labeled MTEXT
            ImpurityRawEntity dim = new ImpurityRawEntity();
            dim.Handle = "DIM1"; dim.Etype = "DIMENSION"; dim.Layer = "0"; dim.HasEff = true; dim.Eff = 3;
            dim.HasBbox = true; dim.Bbox = new ImpurityBox(0, 210, 300, 230);
            drawing.Add(dim);
            drawing.Add(MakeText("TXT1", "MTEXT", "0", 7, @"{\C2;A-01}", 10, 10, 10));

            ImpurityCleanupOptions opts = new ImpurityCleanupOptions();
            opts.CleanLayer = "IMPURITY_ISOLATED";

            ImpurityCleanupPlan plan = ImpurityClassify.BuildCleanupPlan(drawing, new string[] { "OUT1" }, opts);
            Assert(!plan.EmptySelection, "plan EmptySelection is false");

            Dictionary<string, bool> keepSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < plan.KeepHandles.Count; i++) keepSet[plan.KeepHandles[i]] = true;
            Dictionary<string, bool> isoSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < plan.IsolateHandles.Count; i++) isoSet[plan.IsolateHandles[i]] = true;

            // Partition disjointness invariant
            bool disjoint = true;
            for (int i = 0; i < plan.KeepHandles.Count; i++)
            {
                if (isoSet.ContainsKey(plan.KeepHandles[i])) disjoint = false;
            }
            Assert(disjoint, "keep and isolate handle sets are strictly disjoint");
            Assert(keepSet.ContainsKey("OUT1"), "picked legal contour kept");
            Assert(keepSet.ContainsKey("OUT2"), "same-style sibling contour kept");
            Assert(keepSet.ContainsKey("DIM1"), "DIMENSION entity protected and kept");
            Assert(keepSet.ContainsKey("TXT1"), "labeled MTEXT protected and kept");
            Assert(isoSet.ContainsKey("DEB1") || isoSet.ContainsKey("DEB2"), "unrelated tiny debris isolated");
        }

        private static void TestEmptySelectionAndProtectedLayers()
        {
            List<ImpurityRawEntity> drawing = new List<ImpurityRawEntity>();
            drawing.Add(MakeRectPoly("A", "0", 1, 0, 0, 100, 100));
            drawing.Add(MakeRectPoly("P", "SAFE_LAYER", 8, 500, 500, 1, 1));

            ImpurityCleanupPlan emptyPlan = ImpurityClassify.BuildCleanupPlan(drawing, new string[0], new ImpurityCleanupOptions());
            Assert(emptyPlan.EmptySelection && emptyPlan.IsolateHandles.Count == 0, "empty selection isolates nothing");

            ImpurityCleanupOptions opts = new ImpurityCleanupOptions();
            opts.ProtectedLayers = new List<string>(new string[] { "SAFE_LAYER" });
            ImpurityCleanupPlan protPlan = ImpurityClassify.BuildCleanupPlan(drawing, new string[] { "A" }, opts);
            Assert(!protPlan.IsolateHandles.Contains("P"), "entity on protected layer never isolated");
        }

        private static void TestVerifyInvariantsAndCancellation()
        {
            List<ImpurityRawEntity> drawing = new List<ImpurityRawEntity>();
            drawing.Add(MakeRectPoly("OUT1", "0", 1, 0, 0, 200, 150));
            ImpurityRawEntity dim = new ImpurityRawEntity();
            dim.Handle = "DIM1"; dim.Etype = "DIMENSION"; dim.Layer = "0"; dim.HasEff = true; dim.Eff = 3;
            drawing.Add(dim);

            // Corrupt plan tries to isolate picked sample and protected DIMENSION
            ImpurityCleanupPlan corrupt = new ImpurityCleanupPlan();
            corrupt.IsolateHandles = new List<string>(new string[] { "OUT1", "DIM1" });
            corrupt.IsolateReasons["OUT1"] = "bad";
            corrupt.IsolateReasons["DIM1"] = "bad";
            ImpurityCleanupPlan fixedPlan = ImpurityClassify.VerifyCleanupInvariants(drawing, corrupt, new string[] { "OUT1" });
            Assert(!fixedPlan.IsolateHandles.Contains("OUT1"), "VerifyCleanupInvariants reverts picked handle");
            Assert(!fixedPlan.IsolateHandles.Contains("DIM1"), "VerifyCleanupInvariants reverts protected DIMENSION");
            Assert(fixedPlan.AutoRevertedHandles.Count >= 1, "AutoRevertedHandles records reverted items");

            // Cancellation check throws ImpurityCancelledException
            ImpurityCleanupOptions cancelOpts = new ImpurityCleanupOptions();
            cancelOpts.CancelCheck = AlwaysCancel;
            bool cancelled = false;
            try
            {
                ImpurityClassify.BuildCleanupPlan(drawing, new string[] { "OUT1" }, cancelOpts);
            }
            catch (ImpurityCancelledException)
            {
                cancelled = true;
            }
            Assert(cancelled, "CancelCheck triggers ImpurityCancelledException");
        }

        public static int Main()
        {
            TestTextNormalizationAndMtextStrip();
            TestProtectedTextAndNumericLabels();
            TestFeatureMatchAndManualKeep();
            TestGeometryPrimitivesAndSpatialIndex();
            TestOpenGeometryAndLoopChaining();
            TestNormalizeEntity();
            TestInduceSampleStyleBenchmarks();
            TestBuildCleanupPlanSyntheticDrawing();
            TestEmptySelectionAndProtectedLayers();
            TestVerifyInvariantsAndCancellation();

            Console.WriteLine("ImpurityPart1UnitRunner: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
