using System;
using System.Collections.Generic;
using PureCS.Core.Cut;

namespace PureCS.Tools.CutPart2Unit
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

        private static List<CutPoint> MakeRect(double x0, double y0, double x1, double y1)
        {
            List<CutPoint> pts = new List<CutPoint>(4);
            pts.Add(new CutPoint(x0, y0));
            pts.Add(new CutPoint(x1, y0));
            pts.Add(new CutPoint(x1, y1));
            pts.Add(new CutPoint(x0, y1));
            return pts;
        }

        private static List<double> Zeros(int n)
        {
            List<double> b = new List<double>(n);
            for (int i = 0; i < n; i++) b.Add(0.0);
            return b;
        }

        private static double OverZero()
        {
            return 0.0;
        }

        private sealed class FaultRecorder
        {
            public bool Called;
            public string Outer = "";
            public List<string> Uncut = new List<string>();
            public void Record(List<string> uncut, string outer, IDictionary<string, CutEntity> ents)
            {
                if (ents == null) return;
                Called = true;
                Outer = outer;
                Uncut = new List<string>(uncut);
            }
        }

        private sealed class LocalCapture
        {
            public string Handle = "";
            public bool SawGrid;
            public CutPoint FirstPt;
            public CutPlanResult FakeLocal(
                string handle,
                IDictionary<string, CutEntity> ents,
                IList<CutTie> ties,
                bool verbose,
                CutTieGrid tieGrid)
            {
                if (verbose || ties == null) { /* silence warning */ }
                Handle = handle;
                SawGrid = tieGrid != null;
                CutEntity e = ents[handle];
                FirstPt = e.Points[0];
                CutPlanResult r = new CutPlanResult();
                r.Pieces = new List<CutPiece>();
                r.Pieces.Add(new CutPiece("p0", new List<CutPoint>(e.Points), new List<double>(e.Bulges)));
                return r;
            }
        }

        private static void TestDefaultConfigAndNoopLog()
        {
            CutPlanConfig c = FacesAndPlanning.DEFAULT_CFG;
            Assert(c != null, "DEFAULT_CFG not null");
            Assert(c.BboxMargin > 0.0 && c.AreaTolRel > 0.0 && c.SumTolRel > 0.0, "DEFAULT_CFG positive tolerances");
            FacesAndPlanning.NoopLog("unit-test");
            FacesAndPlanning.NoopLog(null);
            Assert(true, "NoopLog tolerates normal and null messages");
        }

        private static void TestNearestLoopAndLoopOf()
        {
            CutLoop outer = new CutLoop("O", MakeRect(0, 0, 100, 100), Zeros(4), 10000.0);
            CutLoop inner = new CutLoop("I", MakeRect(30, 30, 70, 70), Zeros(4), 1600.0);
            List<CutLoop> loops = new List<CutLoop>();
            loops.Add(outer);
            loops.Add(inner);

            CutLoopNearest nl = FacesAndPlanning.NearestLoop(new CutPoint(50.0, 2.0), outer);
            Assert(nl.SegIndex == 0, "NearestLoop picks bottom edge 0");
            AssertNear(nl.T, 0.5, 1e-9, "NearestLoop T=0.5");
            AssertNear(nl.Dist, 2.0, 1e-9, "NearestLoop dist=2");

            CutLoopOfResult? lof = FacesAndPlanning.LoopOf(new CutPoint(50.0, 31.0), loops);
            Assert(lof.HasValue, "LoopOf returns match");
            Assert(lof.Value.LoopIndex == 1, "LoopOf picks inner loop");
            AssertNear(lof.Value.Dist, 1.0, 1e-9, "LoopOf dist=1");
            AssertNear(FacesAndPlanning.DistLoops(new CutPoint(50.0, 31.0), loops), 1.0, 1e-9, "DistLoops agrees with LoopOf");

            // Consistency with precomputed bboxes
            List<List<CutBBox>> leb = new List<List<CutBBox>>();
            List<CutBBox> lb = new List<CutBBox>();
            for (int li = 0; li < loops.Count; li++)
            {
                CutLoop lp = loops[li];
                List<CutBBox> eb = new List<CutBBox>();
                for (int i = 0; i < lp.V.Count; i++)
                    eb.Add(AcutGeometry.SegBboxExact(lp.V[i], lp.V[(i + 1) % lp.V.Count], lp.B[i]));
                leb.Add(eb);
                lb.Add(CurvesAndHits.BboxExact(lp.V, lp.B));
            }
            CutLoopOfResult? lofCached = FacesAndPlanning.LoopOf(new CutPoint(50.0, 31.0), loops, leb, lb);
            Assert(lofCached.HasValue && lofCached.Value.LoopIndex == lof.Value.LoopIndex && Math.Abs(lofCached.Value.Dist - lof.Value.Dist) <= 1e-9,
                "LoopOf cached bbox matches uncached");
        }

        private static void TestInMaterial()
        {
            CutLoop outer = new CutLoop("O", MakeRect(0, 0, 100, 100), Zeros(4), 10000.0);
            CutLoop hole = new CutLoop("H", MakeRect(30, 30, 70, 70), Zeros(4), 1600.0);
            List<CutLoop> loops = new List<CutLoop>();
            loops.Add(outer);
            loops.Add(hole);

            Assert(!FacesAndPlanning.InMaterial(new CutPoint(-10.0, 50.0), loops), "exterior not in material");
            Assert(FacesAndPlanning.InMaterial(new CutPoint(15.0, 50.0), loops), "ring band in material");
            Assert(!FacesAndPlanning.InMaterial(new CutPoint(50.0, 50.0), loops), "inside hole not in material");
        }

        private static void TestPathHitsAndRingChords()
        {
            CutLoop outer = new CutLoop("O", MakeRect(0, 0, 100, 100), Zeros(4), 10000.0);
            List<CutLoop> loops = new List<CutLoop>();
            loops.Add(outer);

            List<CutPoint> line = new List<CutPoint>();
            line.Add(new CutPoint(-10.0, 50.0));
            line.Add(new CutPoint(110.0, 50.0));
            List<CutChainHit> hits = FacesAndPlanning.PathHits(line, loops);
            Assert(hits.Count == 2, "PathHits horizontal across square = 2");

            CutTie t = new CutTie();
            t.P0 = new CutPoint(-10.0, 50.0);
            t.P1 = new CutPoint(110.0, 50.0);
            t.Handle = "T1";
            List<CutTie> ties = new List<CutTie>();
            ties.Add(t);
            CutTieGrid grid = OffsetAndPaths.BuildTieGrid(ties);
            List<CutRingChord> chordsNoGrid = FacesAndPlanning.RingChords(ties, loops);
            List<CutRingChord> chordsGrid = FacesAndPlanning.RingChords(ties, loops, false, grid, null, null);
            Assert(chordsNoGrid.Count == 1, "RingChords produces 1 chord across square");
            Assert(chordsGrid.Count == chordsNoGrid.Count, "RingChords grid matches uncached count");
            AssertNear(AcutGeometry.Dist(chordsNoGrid[0].P0, chordsNoGrid[0].P1), 100.0, 1e-6, "RingChord length = 100");
        }

        private static void TestEdgeDirsCurvaturesAndSort()
        {
            List<CutPoint> nodes = new List<CutPoint>();
            nodes.Add(new CutPoint(0.0, 0.0));
            nodes.Add(new CutPoint(10.0, 0.0));

            CutEdge lineE = new CutEdge(0, 1, false);
            CutPoint[] ld = FacesAndPlanning.EdgeDirs(lineE, nodes);
            double[] lk = FacesAndPlanning.EdgeCurvatures(lineE, nodes);
            AssertNear(ld[0].X, 1.0, 1e-9, "line EdgeDirs start +X");
            AssertNear(ld[1].X, -1.0, 1e-9, "line EdgeDirs end -X");
            AssertNear(lk[0], 0.0, 1e-9, "line curvature start 0");
            AssertNear(lk[1], 0.0, 1e-9, "line curvature end 0");

            CutEdge arcE = new CutEdge(0, 1, true);
            arcE.Bulge = 1.0; // semicircle R=5
            double[] ak = FacesAndPlanning.EdgeCurvatures(arcE, nodes);
            AssertNear(Math.Abs(ak[0]), 0.2, 1e-8, "semicircle curvature magnitude 1/R = 0.2");
            AssertNear(ak[0], -ak[1], 1e-8, "arc curvature opposite sign at opposite ends");

            List<CutHalfEdgeEntry> lst = new List<CutHalfEdgeEntry>();
            lst.Add(new CutHalfEdgeEntry(2, 0, new CutPoint(0, 1), Math.PI * 0.5, 0.0));
            lst.Add(new CutHalfEdgeEntry(0, 0, new CutPoint(1, 0), 0.0, 0.0));
            lst.Add(new CutHalfEdgeEntry(1, 0, new CutPoint(1, 0), 0.0, 0.5));
            FacesAndPlanning.SortVertexHalfedges(lst);
            Assert(lst[0].EdgeIndex == 0 && lst[1].EdgeIndex == 1 && lst[2].EdgeIndex == 2, "SortVertexHalfedges orders by angle then curvature");
        }

        private static void TestGraphFacesSingleAndBisectedRect()
        {
            // Single rectangle 10x10
            List<CutPoint> nodes = MakeRect(0, 0, 10, 10);
            List<CutEdge> edges = new List<CutEdge>();
            edges.Add(new CutEdge(0, 1, false));
            edges.Add(new CutEdge(1, 2, false));
            edges.Add(new CutEdge(2, 3, false));
            edges.Add(new CutEdge(3, 0, false));

            List<List<CutHalfEdge>> faces = FacesAndPlanning.GraphFaces(nodes, edges);
            Assert(faces.Count == 2, "single rect GraphFaces count = 2");
            int heSum = 0;
            double areaSum = 0.0;
            for (int i = 0; i < faces.Count; i++)
            {
                heSum += faces[i].Count;
                CutFacePoly fp = FacesAndPlanning.FacePoly(faces[i], edges, nodes);
                areaSum += AcutGeometry.SignedArea(fp.Points, fp.Bulges);
            }
            Assert(heSum == 2 * edges.Count, "single rect halfedge conservation sum == 2*E");
            AssertNear(areaSum, 0.0, 1e-8, "single rect signed area conservation sum == 0");

            // Bisected rectangle 20x10 -> 3 faces, inner areas sum to 200
            List<CutPoint> n2 = new List<CutPoint>();
            n2.Add(new CutPoint(0, 0)); n2.Add(new CutPoint(10, 0)); n2.Add(new CutPoint(20, 0));
            n2.Add(new CutPoint(20, 10)); n2.Add(new CutPoint(10, 10)); n2.Add(new CutPoint(0, 10));
            List<CutEdge> e2 = new List<CutEdge>();
            e2.Add(new CutEdge(0, 1, false)); e2.Add(new CutEdge(1, 2, false));
            e2.Add(new CutEdge(2, 3, false)); e2.Add(new CutEdge(3, 4, false));
            e2.Add(new CutEdge(4, 5, false)); e2.Add(new CutEdge(5, 0, false));
            e2.Add(new CutEdge(1, 4, true)); // internal cut
            List<List<CutHalfEdge>> f2 = FacesAndPlanning.GraphFaces(n2, e2);
            Assert(f2.Count == OffsetAndPaths.EulerExpectedFaces(n2, e2), "bisected rect matches Euler formula = 3");
            int heSum2 = 0;
            double posSum = 0.0;
            double negSum = 0.0;
            for (int i = 0; i < f2.Count; i++)
            {
                heSum2 += f2[i].Count;
                CutFacePoly fp = FacesAndPlanning.FacePoly(f2[i], e2, n2);
                double sa = AcutGeometry.SignedArea(fp.Points, fp.Bulges);
                if (sa > 0) posSum += sa;
                else negSum += sa;
            }
            Assert(heSum2 == 2 * e2.Count, "bisected rect halfedge conservation sum == 2*E");
            AssertNear(posSum, 200.0, 1e-8, "bisected rect inner areas sum to 200");
            AssertNear(posSum + negSum, 0.0, 1e-8, "bisected rect total signed area == 0");
        }

        private static void TestGraphFacesWithArcEdge()
        {
            // Semicircle + chord: 2 nodes, 2 edges (one straight, one bulge=1)
            List<CutPoint> nodes = new List<CutPoint>();
            nodes.Add(new CutPoint(0.0, 0.0));
            nodes.Add(new CutPoint(10.0, 0.0));
            CutEdge chord = new CutEdge(0, 1, false);
            CutEdge arc = new CutEdge(1, 0, true);
            arc.Bulge = 1.0;
            List<CutEdge> edges = new List<CutEdge>();
            edges.Add(chord);
            edges.Add(arc);

            List<List<CutHalfEdge>> faces = FacesAndPlanning.GraphFaces(nodes, edges);
            Assert(faces.Count == 2, "semicircle graph yields 2 faces");
            double expected = 0.5 * Math.PI * 25.0;
            double saSum = 0.0;
            bool foundPos = false;
            for (int i = 0; i < faces.Count; i++)
            {
                CutFacePoly fp = FacesAndPlanning.FacePoly(faces[i], edges, nodes);
                double sa = AcutGeometry.SignedArea(fp.Points, fp.Bulges);
                saSum += sa;
                if (Math.Abs(sa - expected) <= 1e-7) foundPos = true;
            }
            Assert(foundPos, "semicircle face area equals pi*r^2/2");
            AssertNear(saSum, 0.0, 1e-7, "semicircle signed area conservation == 0");
        }

        private static void TestIsDrawingFrameLoop()
        {
            CutLoop frame = new CutLoop("F", MakeRect(0, 0, 20000, 12000), Zeros(4), 2.4e8);
            CutLoop p1 = new CutLoop("P1", MakeRect(100, 100, 500, 500), Zeros(4), 160000.0);
            CutLoop p2 = new CutLoop("P2", MakeRect(700, 100, 1100, 500), Zeros(4), 160000.0);
            CutLoop p3 = new CutLoop("P3", MakeRect(1300, 100, 1700, 500), Zeros(4), 160000.0);
            List<CutBBox> bbs = new List<CutBBox>();
            bbs.Add(CurvesAndHits.BboxExact(frame.V, frame.B));
            bbs.Add(CurvesAndHits.BboxExact(p1.V, p1.B));
            bbs.Add(CurvesAndHits.BboxExact(p2.V, p2.B));
            bbs.Add(CurvesAndHits.BboxExact(p3.V, p3.B));

            Assert(FacesAndPlanning.IsDrawingFrameLoop(frame, bbs[0], bbs, 0), "giant enclosing rect detected as drawing frame");
            Assert(!FacesAndPlanning.IsDrawingFrameLoop(p1, bbs[1], bbs, 1), "small part rect not a drawing frame");
        }

        private static void TestGroupShapes()
        {
            Dictionary<string, CutEntity> ents = new Dictionary<string, CutEntity>();
            ents["O1"] = new CutEntity("O1", "CUT", true, MakeRect(0, 0, 100, 100), Zeros(4));
            ents["H1"] = new CutEntity("H1", "CUT", true, MakeRect(30, 30, 70, 70), Zeros(4));
            ents["O2"] = new CutEntity("O2", "CUT", true, MakeRect(200, 0, 300, 100), Zeros(4));
            List<string> handles = new List<string>(new string[] { "O1", "H1", "O2" });
            List<CutShapeGroup> groups = FacesAndPlanning.GroupShapes(handles, ents);
            Assert(groups.Count == 2, "GroupShapes produces 2 top-level shape groups");

            bool foundRing = false;
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].Outer == "O1")
                {
                    foundRing = (groups[i].Holes.Count == 1 && groups[i].Holes[0] == "H1");
                }
            }
            Assert(foundRing, "GroupShapes attaches hole H1 to outer O1");
        }

        private static void TestPlanRingSingleCutAndOriginShift()
        {
            Dictionary<string, CutEntity> ents = new Dictionary<string, CutEntity>();
            ents["S1"] = new CutEntity("S1", "CUT", true, MakeRect(0, 0, 100, 100), Zeros(4));
            CutTie t = new CutTie();
            t.P0 = new CutPoint(-10.0, 50.0);
            t.P1 = new CutPoint(110.0, 50.0);
            t.Handle = "T1";
            List<CutTie> ties = new List<CutTie>();
            ties.Add(t);
            CutShapeGroup sg = new CutShapeGroup("S1", new List<string>());
            FaultRecorder fr = new FaultRecorder();

            CutRingPlanResult res = FacesAndPlanning.PlanRing(sg, ents, ties, false, null, null, null, OverZero, fr.Record);
            Assert(res != null, "PlanRing square returns result");
            Assert(res.Ring, "PlanRing marks Ring flag true");
            Assert(res.Bad == 0, "PlanRing square Bad == 0");
            Assert(res.Pieces.Count == 2, "PlanRing horizontal cut splits square into 2 pieces");
            AssertNear(res.AOrig, 10000.0, 1e-4, "PlanRing AOrig = 10000");
            AssertNear(res.ASum, res.AOrig, 1e-4, "PlanRing area conservation ASum == AOrig");
            Assert(!fr.Called, "fault hook not called on valid cut");

            // Large origin shift invariance (1e6, 2e6)
            double ox = 1000000.0;
            double oy = 2000000.0;
            Dictionary<string, CutEntity> farEnts = new Dictionary<string, CutEntity>();
            farEnts["S1"] = new CutEntity("S1", "CUT", true, MakeRect(ox, oy, ox + 100, oy + 100), Zeros(4));
            CutTie tf = new CutTie();
            tf.P0 = new CutPoint(ox - 10.0, oy + 50.0);
            tf.P1 = new CutPoint(ox + 110.0, oy + 50.0);
            tf.Bb = new CutBBox(ox - 10.0, oy + 50.0, ox + 110.0, oy + 50.0);
            tf.HasBb = true;
            tf.Handle = "T1";
            List<CutTie> farTies = new List<CutTie>();
            farTies.Add(tf);
            CutRingPlanResult farRes = FacesAndPlanning.PlanRing(sg, farEnts, farTies, false, null, null, null, OverZero, fr.Record);
            Assert(farRes.Pieces.Count == 2 && farRes.Bad == 0, "PlanRing far origin yields 2 clean pieces");
            AssertNear(farRes.ASum, 10000.0, 1e-3, "PlanRing far origin preserves area");
        }

        private static void TestPlanRingAnnularAndUncutFault()
        {
            Dictionary<string, CutEntity> ents = new Dictionary<string, CutEntity>();
            ents["O1"] = new CutEntity("O1", "CUT", true, MakeRect(0, 0, 100, 100), Zeros(4));
            ents["H1"] = new CutEntity("H1", "CUT", true, MakeRect(30, 30, 70, 70), Zeros(4));
            CutTie t = new CutTie();
            t.P0 = new CutPoint(-10.0, 50.0);
            t.P1 = new CutPoint(110.0, 50.0);
            t.Handle = "T1";
            List<CutTie> ties = new List<CutTie>();
            ties.Add(t);
            CutShapeGroup sg = new CutShapeGroup("O1", new List<string>(new string[] { "H1" }));
            FaultRecorder fr = new FaultRecorder();

            CutRingPlanResult res = FacesAndPlanning.PlanRingLocal(sg, ents, ties, false, null, null, null, OverZero, fr.Record);
            Assert(res.Ring, "annular shape sets Ring=true");
            Assert(res.Bad == 0, "annular PlanRingLocal Bad==0");
            Assert(res.Pieces.Count >= 2, "annular horizontal cut yields >=2 pieces");
            AssertNear(res.AOrig, 8400.0, 1e-4, "annular AOrig = 10000 - 1600 = 8400");
            AssertNear(res.ASum, res.AOrig, 1e-3, "annular area conservation ASum == AOrig");

            // Empty ties returns null cleanly
            CutRingPlanResult noneRes = FacesAndPlanning.PlanRingLocal(sg, ents, new List<CutTie>(), false, null, null, null, OverZero, fr.Record);
            Assert(noneRes == null, "PlanRingLocal returns null when there are no chords");

            // Outer-only chord leaves inner hole H1 uncut -> invokes faultHook and throws
            CutTie outerOnly = new CutTie();
            outerOnly.P0 = new CutPoint(-10.0, 15.0);
            outerOnly.P1 = new CutPoint(110.0, 15.0);
            outerOnly.Handle = "T_OUT";
            List<CutTie> outerOnlyTies = new List<CutTie>();
            outerOnlyTies.Add(outerOnly);
            FaultRecorder frUncut = new FaultRecorder();
            bool threw = false;
            try
            {
                FacesAndPlanning.PlanRingLocal(sg, ents, outerOnlyTies, false, null, null, null, OverZero, frUncut.Record);
            }
            catch (Exception)
            {
                threw = true;
            }
            Assert(threw, "PlanRingLocal throws when hole remains uncut");
            Assert(frUncut.Called && frUncut.Uncut.Contains("H1"), "PlanRingLocal invokes faultHook with uncut hole H1");
        }

        private static void TestPlanWrapperOriginShift()
        {
            double ox = 1000000.0;
            double oy = 1000000.0;
            Dictionary<string, CutEntity> ents = new Dictionary<string, CutEntity>();
            ents["S1"] = new CutEntity("S1", "CUT", true, MakeRect(ox, oy, ox + 100, oy + 100), Zeros(4));
            LocalCapture cap = new LocalCapture();
            CutPlanResult res = FacesAndPlanning.Plan("S1", ents, new List<CutTie>(), false, null, null, cap.FakeLocal);
            Assert(cap.Handle == "S1", "Plan forwards handle");
            Assert(Math.Abs(cap.FirstPt.X) < 1000.0 && Math.Abs(cap.FirstPt.Y) < 1000.0, "Plan shifts far entity into local coordinates");
            Assert(res.Pieces.Count == 1, "Plan returns piece list");
            AssertNear(res.Pieces[0].Points[0].X, ox, 1e-6, "Plan shifts resulting pieces back to world X");
            AssertNear(res.Pieces[0].Points[0].Y, oy, 1e-6, "Plan shifts resulting pieces back to world Y");
        }

        public static int Main()
        {
            TestDefaultConfigAndNoopLog();
            TestNearestLoopAndLoopOf();
            TestInMaterial();
            TestPathHitsAndRingChords();
            TestEdgeDirsCurvaturesAndSort();
            TestGraphFacesSingleAndBisectedRect();
            TestGraphFacesWithArcEdge();
            TestIsDrawingFrameLoop();
            TestGroupShapes();
            TestPlanRingSingleCutAndOriginShift();
            TestPlanRingAnnularAndUncutFault();
            TestPlanWrapperOriginShift();

            Console.WriteLine("CutPart2UnitRunner: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
