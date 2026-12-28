using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PureCS.Core.Cut;

namespace PureCS.Tools.CutPart2Compare
{
    public static class Program
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static double Pd(string s) { return double.Parse(s, Inv); }
        private static int Pi(string s) { return int.Parse(s, Inv); }
        private static bool Pb(string s) { return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase); }
        private static string Fd(double v) { return v.ToString("R", Inv); }

        private static CutPoint Pt(string[] f, int idx) { return new CutPoint(Pd(f[idx]), Pd(f[idx + 1])); }

        private static List<CutPoint> ParsePts(string s)
        {
            List<CutPoint> res = new List<CutPoint>();
            if (string.IsNullOrEmpty(s)) return res;
            string[] items = s.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                string[] xy = items[i].Split(',');
                res.Add(new CutPoint(Pd(xy[0]), Pd(xy[1])));
            }
            return res;
        }

        private static List<double> ParseDbls(string s)
        {
            List<double> res = new List<double>();
            if (string.IsNullOrEmpty(s)) return res;
            string[] items = s.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                res.Add(Pd(items[i]));
            }
            return res;
        }

        private static List<string> ParseStrs(string s)
        {
            List<string> res = new List<string>();
            if (string.IsNullOrEmpty(s)) return res;
            string[] items = s.Split(',');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                res.Add(items[i]);
            }
            return res;
        }

        private static string FmtPt(CutPoint p) { return Fd(p.X) + "," + Fd(p.Y); }

        private static string FmtPts(IList<CutPoint> pts)
        {
            if (pts == null || pts.Count == 0) return "";
            string[] arr = new string[pts.Count];
            for (int i = 0; i < pts.Count; i++) arr[i] = FmtPt(pts[i]);
            return string.Join(";", arr);
        }

        private static string FmtDbls(IList<double> vals)
        {
            if (vals == null || vals.Count == 0) return "";
            string[] arr = new string[vals.Count];
            for (int i = 0; i < vals.Count; i++) arr[i] = Fd(vals[i]);
            return string.Join(";", arr);
        }

        private static string FmtBools(IList<bool> vals)
        {
            if (vals == null || vals.Count == 0) return "";
            string[] arr = new string[vals.Count];
            for (int i = 0; i < vals.Count; i++) arr[i] = vals[i] ? "1" : "0";
            return string.Join(";", arr);
        }

        private static CutEntity ParseEnt(string s)
        {
            // h|layer|closed|pts|buls
            string[] p = s.Split('|');
            return new CutEntity(p[0], p[1], Pb(p[2]), ParsePts(p[3]), ParseDbls(p[4]));
        }

        private static Dictionary<string, CutEntity> ParseEnts(string s)
        {
            Dictionary<string, CutEntity> d = new Dictionary<string, CutEntity>();
            if (string.IsNullOrEmpty(s)) return d;
            string[] items = s.Split('~');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                CutEntity e = ParseEnt(items[i]);
                d[e.Handle] = e;
            }
            return d;
        }

        private static CutLoop ParseLoop(string s)
        {
            // h|pts|buls|area
            string[] p = s.Split('|');
            return new CutLoop(p[0], ParsePts(p[1]), ParseDbls(p[2]), Pd(p[3]));
        }

        private static List<CutLoop> ParseLoops(string s)
        {
            List<CutLoop> list = new List<CutLoop>();
            if (string.IsNullOrEmpty(s)) return list;
            string[] items = s.Split('~');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                list.Add(ParseLoop(items[i]));
            }
            return list;
        }

        private static CutTie ParseTie(string s)
        {
            // p0|p1|bb|bulge|tuple|handle|path
            string[] p = s.Split('|');
            string[] p0 = p[0].Split(',');
            string[] p1 = p[1].Split(',');
            CutTie t = new CutTie();
            t.P0 = new CutPoint(Pd(p0[0]), Pd(p0[1]));
            t.P1 = new CutPoint(Pd(p1[0]), Pd(p1[1]));
            if (p[2].Length > 0)
            {
                string[] b = p[2].Split(',');
                t.Bb = new CutBBox(Pd(b[0]), Pd(b[1]), Pd(b[2]), Pd(b[3]));
                t.HasBb = true;
            }
            t.Bulge = Pd(p[3]);
            t.IsTupleStyle = Pb(p[4]);
            t.Handle = p[5];
            List<CutPoint> path = ParsePts(p[6]);
            t.Path = path.Count > 0 ? path : null;
            return t;
        }

        private static List<CutTie> ParseTies(string s)
        {
            List<CutTie> list = new List<CutTie>();
            if (string.IsNullOrEmpty(s)) return list;
            string[] items = s.Split('~');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                list.Add(ParseTie(items[i]));
            }
            return list;
        }

        private static CutEdge ParseEdge(string s)
        {
            // a|b|bulge|cut|path
            string[] p = s.Split('|');
            CutEdge e = new CutEdge(Pi(p[0]), Pi(p[1]), Pb(p[3]));
            e.Bulge = Pd(p[2]);
            List<CutPoint> path = ParsePts(p[4]);
            e.Path = path.Count > 0 ? path : null;
            return e;
        }

        private static List<CutEdge> ParseEdges(string s)
        {
            List<CutEdge> list = new List<CutEdge>();
            if (string.IsNullOrEmpty(s)) return list;
            string[] items = s.Split('~');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                list.Add(ParseEdge(items[i]));
            }
            return list;
        }

        private static CutBBox ParseBBox(string s)
        {
            string[] p = s.Split(',');
            return new CutBBox(Pd(p[0]), Pd(p[1]), Pd(p[2]), Pd(p[3]));
        }

        private sealed class OverBox
        {
            public double Value;
            public OverBox(double v) { Value = v; }
            public double Get() { return Value; }
        }

        private sealed class FaultBox
        {
            public bool Called;
            public List<string> Uncut = new List<string>();
            public string Outer = "";
            public void Hook(List<string> u, string o, IDictionary<string, CutEntity> ents)
            {
                if (ents == null) return;
                Called = true;
                Uncut = new List<string>(u);
                Outer = o;
            }
        }

        private sealed class PlanCapture
        {
            public string Handle = "";
            public bool HadGrid;
            public int TieCount;
            public CutPoint FirstPt;
            public CutPlanResult FakeLocal(
                string handle,
                IDictionary<string, CutEntity> ents,
                IList<CutTie> ties,
                bool verbose,
                CutTieGrid tieGrid)
            {
                if (verbose) { /* keep flag read */ }
                Handle = handle;
                HadGrid = tieGrid != null;
                TieCount = ties.Count;
                CutEntity e = ents[handle];
                FirstPt = e.Points[0];
                CutPlanResult res = new CutPlanResult();
                res.Pieces = new List<CutPiece>();
                List<CutPoint> pts = new List<CutPoint>(e.Points);
                List<double> bl = new List<double>(e.Bulges);
                res.Pieces.Add(new CutPiece("p0", pts, bl));
                return res;
            }
        }

        private static string FormatRingPlan(CutRingPlanResult r)
        {
            if (r == null) return "NONE";
            List<string> parts = new List<string>();
            for (int i = 0; i < r.Pieces.Count; i++)
            {
                CutPiece pc = r.Pieces[i];
                double area = AcutGeometry.AreaExact(pc.Points, pc.Bulges);
                parts.Add(pc.Name + "|" + Fd(area) + "|" + FmtPts(pc.Points) + "|" + FmtDbls(pc.Bulges));
            }
            return string.Join("\t", new string[] {
                "OK",
                r.Handle,
                string.Join(",", r.Holes.ToArray()),
                r.Ring ? "1" : "0",
                r.Layer,
                Fd(r.AOrig),
                Fd(r.AOuter),
                Fd(r.AHole),
                Fd(r.ASum),
                Fd(r.Over),
                r.Bad.ToString(Inv),
                string.Join("~", parts.ToArray())
            });
        }

        private static string HandleCmd(string line)
        {
            string[] f = line.Split('\t');
            string op = f[0];
            if (op == "DEFAULT_CFG")
            {
                CutPlanConfig c = FacesAndPlanning.DEFAULT_CFG;
                FacesAndPlanning.NoopLog("test");
                FacesAndPlanning.NoopLog(null);
                return string.Join("\t", new string[] { Fd(c.BboxMargin), Fd(c.AreaTolRel), Fd(c.SumTolRel) });
            }
            if (op == "NEAREST_LOOP")
            {
                CutPoint pt = Pt(f, 1);
                CutLoop lp = ParseLoop(f[3]);
                bool useBbs = Pb(f[4]);
                List<CutBBox> ebbs = null;
                if (useBbs)
                {
                    ebbs = new List<CutBBox>(lp.V.Count);
                    for (int i = 0; i < lp.V.Count; i++)
                        ebbs.Add(AcutGeometry.SegBboxExact(lp.V[i], lp.V[(i + 1) % lp.V.Count], lp.B[i]));
                }
                CutLoopNearest r = FacesAndPlanning.NearestLoop(pt, lp, ebbs, 1e18);
                return r.SegIndex.ToString(Inv) + "\t" + Fd(r.T) + "\t" + Fd(r.Dist);
            }
            if (op == "LOOP_OF")
            {
                CutPoint pt = Pt(f, 1);
                List<CutLoop> loops = ParseLoops(f[3]);
                bool useBbs = Pb(f[4]);
                List<List<CutBBox>> leb = null;
                List<CutBBox> lb = null;
                if (useBbs)
                {
                    leb = new List<List<CutBBox>>(loops.Count);
                    lb = new List<CutBBox>(loops.Count);
                    for (int li = 0; li < loops.Count; li++)
                    {
                        CutLoop lp = loops[li];
                        List<CutBBox> ebbs = new List<CutBBox>(lp.V.Count);
                        for (int i = 0; i < lp.V.Count; i++)
                            ebbs.Add(AcutGeometry.SegBboxExact(lp.V[i], lp.V[(i + 1) % lp.V.Count], lp.B[i]));
                        leb.Add(ebbs);
                        lb.Add(CurvesAndHits.BboxExact(lp.V, lp.B));
                    }
                }
                CutLoopOfResult? r = FacesAndPlanning.LoopOf(pt, loops, leb, lb);
                if (!r.HasValue) return "NONE";
                CutLoopOfResult v = r.Value;
                return v.LoopIndex.ToString(Inv) + "\t" + v.SegIndex.ToString(Inv) + "\t" + Fd(v.T) + "\t" + Fd(v.Dist);
            }
            if (op == "IN_MATERIAL")
            {
                CutPoint pt = Pt(f, 1);
                List<CutLoop> loops = ParseLoops(f[3]);
                int ns = Pi(f[4]);
                return FacesAndPlanning.InMaterial(pt, loops, ns) ? "1" : "0";
            }
            if (op == "DIST_LOOPS")
            {
                CutPoint pt = Pt(f, 1);
                List<CutLoop> loops = ParseLoops(f[3]);
                return Fd(FacesAndPlanning.DistLoops(pt, loops));
            }
            if (op == "PATH_HITS")
            {
                List<CutPoint> path = ParsePts(f[1]);
                List<CutLoop> loops = ParseLoops(f[2]);
                List<CutChainHit> hits = FacesAndPlanning.PathHits(path, loops);
                List<string> outArr = new List<string>(hits.Count);
                for (int i = 0; i < hits.Count; i++)
                    outArr.Add(Fd(hits[i].S) + "|" + FmtPt(hits[i].Point));
                return string.Join("~", outArr.ToArray());
            }
            if (op == "RING_CHORDS")
            {
                List<CutTie> ties = ParseTies(f[1]);
                List<CutLoop> loops = ParseLoops(f[2]);
                bool useGrid = Pb(f[3]);
                CutTieGrid grid = useGrid ? OffsetAndPaths.BuildTieGrid(ties) : null;
                List<CutRingChord> chords = FacesAndPlanning.RingChords(ties, loops, false, grid, null, null);
                List<string> outArr = new List<string>(chords.Count);
                for (int i = 0; i < chords.Count; i++)
                {
                    CutRingChord c = chords[i];
                    outArr.Add(FmtPt(c.P0) + "|" + FmtPt(c.P1) + "|" + Fd(c.Bulge) + "|" + FmtPts(c.Path));
                }
                return string.Join("~", outArr.ToArray());
            }
            if (op == "EDGE_DIRS")
            {
                List<CutPoint> nodes = ParsePts(f[1]);
                CutEdge e = ParseEdge(f[2]);
                CutPoint[] d = FacesAndPlanning.EdgeDirs(e, nodes);
                return FmtPt(d[0]) + "\t" + FmtPt(d[1]);
            }
            if (op == "EDGE_CURVATURES")
            {
                List<CutPoint> nodes = ParsePts(f[1]);
                CutEdge e = ParseEdge(f[2]);
                double[] k = FacesAndPlanning.EdgeCurvatures(e, nodes);
                return Fd(k[0]) + "\t" + Fd(k[1]);
            }
            if (op == "SORT_HE")
            {
                List<CutHalfEdgeEntry> lst = new List<CutHalfEdgeEntry>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split('~');
                    for (int i = 0; i < items.Length; i++)
                    {
                        string[] p = items[i].Split('|');
                        double ang = Pd(p[2]);
                        lst.Add(new CutHalfEdgeEntry(
                            Pi(p[0]), Pi(p[1]),
                            new CutPoint(Math.Cos(ang), Math.Sin(ang)), ang, Pd(p[3])));
                    }
                }
                FacesAndPlanning.SortVertexHalfedges(lst);
                List<string> outArr = new List<string>(lst.Count);
                for (int i = 0; i < lst.Count; i++)
                    outArr.Add(lst[i].EdgeIndex.ToString(Inv) + "," + lst[i].Dir.ToString(Inv));
                return string.Join(";", outArr.ToArray());
            }
            if (op == "GRAPH_FACES")
            {
                List<CutPoint> nodes = ParsePts(f[1]);
                List<CutEdge> edges = ParseEdges(f[2]);
                List<List<CutHalfEdge>> faces = FacesAndPlanning.GraphFaces(nodes, edges);
                List<string> outArr = new List<string>(faces.Count);
                for (int i = 0; i < faces.Count; i++)
                {
                    List<CutHalfEdge> cyc = faces[i];
                    List<string> hs = new List<string>(cyc.Count);
                    for (int j = 0; j < cyc.Count; j++)
                        hs.Add(cyc[j].EdgeIndex.ToString(Inv) + "," + cyc[j].Dir.ToString(Inv));
                    outArr.Add(string.Join(";", hs.ToArray()));
                }
                return string.Join("~", outArr.ToArray());
            }
            if (op == "FACE_POLY")
            {
                List<CutPoint> nodes = ParsePts(f[1]);
                List<CutEdge> edges = ParseEdges(f[2]);
                List<CutHalfEdge> cyc = new List<CutHalfEdge>();
                string[] items = f[3].Split(';');
                for (int i = 0; i < items.Length; i++)
                {
                    string[] p = items[i].Split(',');
                    cyc.Add(new CutHalfEdge(Pi(p[0]), Pi(p[1])));
                }
                CutFacePoly fp = FacesAndPlanning.FacePoly(cyc, edges, nodes);
                return FmtPts(fp.Points) + "\t" + FmtDbls(fp.Bulges) + "\t" + FmtBools(fp.CutFlags);
            }
            if (op == "IS_FRAME")
            {
                CutLoop lp = ParseLoop(f[1]);
                int selfIdx = Pi(f[2]);
                string[] bxStrs = f[3].Split('~');
                List<CutBBox> bbs = new List<CutBBox>(bxStrs.Length);
                for (int i = 0; i < bxStrs.Length; i++) bbs.Add(ParseBBox(bxStrs[i]));
                return FacesAndPlanning.IsDrawingFrameLoop(lp, bbs[selfIdx], bbs, selfIdx) ? "1" : "0";
            }
            if (op == "GROUP_SHAPES")
            {
                List<string> handles = ParseStrs(f[1]);
                Dictionary<string, CutEntity> ents = ParseEnts(f[2]);
                List<CutShapeGroup> groups = FacesAndPlanning.GroupShapes(handles, ents, false, null);
                List<string> outArr = new List<string>(groups.Count);
                for (int i = 0; i < groups.Count; i++)
                    outArr.Add(groups[i].Outer + "|" + string.Join(",", groups[i].Holes.ToArray()));
                return string.Join("~", outArr.ToArray());
            }
            if (op == "PLAN_RING")
            {
                string outer = f[1];
                List<string> holes = ParseStrs(f[2]);
                Dictionary<string, CutEntity> ents = ParseEnts(f[3]);
                List<CutTie> ties = ParseTies(f[4]);
                double overMm = Pd(f[5]);
                bool useGrid = Pb(f[6]);
                bool useLocal = Pb(f[7]);
                CutShapeGroup sh = new CutShapeGroup(outer, holes);
                OverBox ov = new OverBox(overMm);
                FaultBox fb = new FaultBox();
                CutTieGrid grid = useGrid ? OffsetAndPaths.BuildTieGrid(ties) : null;
                try
                {
                    CutRingPlanResult r = useLocal
                        ? FacesAndPlanning.PlanRingLocal(sh, ents, ties, false, grid, null, null, ov.Get, fb.Hook)
                        : FacesAndPlanning.PlanRing(sh, ents, ties, false, grid, null, null, ov.Get, fb.Hook);
                    return FormatRingPlan(r);
                }
                catch (Exception ex)
                {
                    return "ERR\t" + (fb.Called ? "1" : "0") + "\t" + string.Join(",", fb.Uncut.ToArray()) + "\t" + ex.Message;
                }
            }
            if (op == "PLAN_WRAP")
            {
                string h = f[1];
                Dictionary<string, CutEntity> ents = ParseEnts(f[2]);
                List<CutTie> ties = ParseTies(f[3]);
                bool useGrid = Pb(f[4]);
                CutTieGrid grid = useGrid ? OffsetAndPaths.BuildTieGrid(ties) : null;
                PlanCapture cap = new PlanCapture();
                try
                {
                    CutPlanResult r = FacesAndPlanning.Plan(h, ents, ties, false, grid, null, cap.FakeLocal);
                    CutPiece pc = r.Pieces[0];
                    return string.Join("\t", new string[] {
                        "OK",
                        cap.Handle,
                        cap.HadGrid ? "1" : "0",
                        cap.TieCount.ToString(Inv),
                        FmtPt(cap.FirstPt),
                        FmtPts(pc.Points),
                        FmtDbls(pc.Bulges)
                    });
                }
                catch (Exception ex)
                {
                    return "ERR\t" + ex.Message;
                }
            }
            throw new InvalidOperationException("Unknown op: " + op);
        }

        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--help") return 0;
            Console.InputEncoding = System.Text.Encoding.UTF8;
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                Console.WriteLine(HandleCmd(line));
            }
            return 0;
        }
    }
}
