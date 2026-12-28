using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Cut
{
    public sealed class CutPlanConfig
    {
        public double BboxMargin;
        public double AreaTolRel;
        public double SumTolRel;

        public CutPlanConfig(double bboxMargin, double areaTolRel, double sumTolRel)
        {
            BboxMargin = bboxMargin;
            AreaTolRel = areaTolRel;
            SumTolRel = sumTolRel;
        }
    }

    public sealed class CutEntity
    {
        public string Handle;
        public string Layer;
        public bool Closed;
        public List<CutPoint> Points;
        public List<double> Bulges;

        public CutEntity()
        {
        }

        public CutEntity(string handle, string layer, bool closed, List<CutPoint> points, List<double> bulges)
        {
            Handle = handle;
            Layer = layer;
            Closed = closed;
            Points = points;
            Bulges = bulges;
        }

        public CutEntity Clone()
        {
            return new CutEntity(
                Handle,
                Layer,
                Closed,
                Points != null ? new List<CutPoint>(Points) : null,
                Bulges != null ? new List<double>(Bulges) : null);
        }
    }

    public sealed class CutLoop
    {
        public string Handle;
        public List<CutPoint> V;
        public List<double> B;
        public double Area;

        public CutLoop()
        {
        }

        public CutLoop(string handle, List<CutPoint> v, List<double> b, double area)
        {
            Handle = handle;
            V = v;
            B = b;
            Area = area;
        }
    }

    public struct CutLoopNearest
    {
        public int SegIndex;
        public double T;
        public double Dist;

        public CutLoopNearest(int segIndex, double t, double dist)
        {
            SegIndex = segIndex;
            T = t;
            Dist = dist;
        }
    }

    public struct CutLoopOfResult
    {
        public int LoopIndex;
        public int SegIndex;
        public double T;
        public double Dist;

        public CutLoopOfResult(int loopIndex, int segIndex, double t, double dist)
        {
            LoopIndex = loopIndex;
            SegIndex = segIndex;
            T = t;
            Dist = dist;
        }
    }

    public struct CutLoopRef
    {
        public int LoopIndex;
        public int SegIndex;
        public double T;

        public CutLoopRef(int loopIndex, int segIndex, double t)
        {
            LoopIndex = loopIndex;
            SegIndex = segIndex;
            T = t;
        }
    }

    public sealed class CutRingChord
    {
        public CutPoint P0;
        public CutPoint P1;
        public double Bulge;
        public List<CutPoint> Path;
        public List<CutLoopRef> On;

        public CutRingChord()
        {
        }

        public CutRingChord(CutPoint p0, CutPoint p1, double bulge, List<CutPoint> path)
        {
            P0 = p0;
            P1 = p1;
            Bulge = bulge;
            Path = path;
        }
    }

    public struct CutHalfEdge : IEquatable<CutHalfEdge>
    {
        public int EdgeIndex;
        public int Dir;

        public CutHalfEdge(int edgeIndex, int dir)
        {
            EdgeIndex = edgeIndex;
            Dir = dir;
        }

        public bool Equals(CutHalfEdge other)
        {
            return EdgeIndex == other.EdgeIndex && Dir == other.Dir;
        }

        public override bool Equals(object obj)
        {
            if (obj is CutHalfEdge)
            {
                return Equals((CutHalfEdge)obj);
            }
            return false;
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (EdgeIndex * 397) ^ Dir;
            }
        }
    }

    public sealed class CutHalfEdgeEntry
    {
        public int EdgeIndex;
        public int Dir;
        public CutPoint Tangent;
        public double Angle;
        public double Curvature;

        public CutHalfEdgeEntry(int edgeIndex, int dir, CutPoint tangent, double angle, double curvature)
        {
            EdgeIndex = edgeIndex;
            Dir = dir;
            Tangent = tangent;
            Angle = angle;
            Curvature = curvature;
        }
    }

    public sealed class CutFacePoly
    {
        public List<CutPoint> Points;
        public List<double> Bulges;
        public List<bool> CutFlags;

        public CutFacePoly(List<CutPoint> points, List<double> bulges, List<bool> cutFlags)
        {
            Points = points;
            Bulges = bulges;
            CutFlags = cutFlags;
        }
    }

    public sealed class CutShapeGroup
    {
        public string Outer;
        public List<string> Holes;

        public CutShapeGroup(string outer, List<string> holes)
        {
            Outer = outer;
            Holes = holes;
        }
    }

    public sealed class CutRingPlanResult
    {
        public string Handle;
        public List<string> Holes;
        public bool Ring;
        public string Layer;
        public double AOrig;
        public double AOuter;
        public double AHole;
        public double ASum;
        public double Over;
        public int Bad;
        public List<CutPiece> Pieces;

        public CutRingPlanResult()
        {
            Holes = new List<string>();
            Pieces = new List<CutPiece>();
        }
    }

    public delegate void CutLogDelegate(string msg);
    public delegate double CutOverMmDelegate();
    public delegate void CutFaultHookDelegate(List<string> uncutHoles, string outerHandle, IDictionary<string, CutEntity> ents);
    public delegate CutPlanResult CutPlanLocalDelegate(
        string handle,
        IDictionary<string, CutEntity> ents,
        IList<CutTie> ties,
        bool verbose,
        CutTieGrid tieGrid);

    public static partial class FacesAndPlanning
    {
        // V2 Source: src/core/cut/faces_and_planning.py:46-50 (DEFAULT_CFG)
        public static readonly CutPlanConfig DEFAULT_CFG = new CutPlanConfig(30.0, 1e-7, 1e-7);

        private struct IndexedChainHit
        {
            public int Index;
            public CutChainHit Hit;

            public IndexedChainHit(int index, CutChainHit hit)
            {
                Index = index;
                Hit = hit;
            }
        }

        private struct IndexedArcHit
        {
            public int Index;
            public double T;
            public CutPoint Point;

            public IndexedArcHit(int index, double t, CutPoint point)
            {
                Index = index;
                T = t;
                Point = point;
            }
        }

        private struct IndexedHalfEdgeEntry
        {
            public int Index;
            public CutHalfEdgeEntry Entry;

            public IndexedHalfEdgeEntry(int index, CutHalfEdgeEntry entry)
            {
                Index = index;
                Entry = entry;
            }
        }

        private static int CompareIndexedChainHit(IndexedChainHit a, IndexedChainHit b)
        {
            int c = a.Hit.S.CompareTo(b.Hit.S);
            if (c != 0)
            {
                return c;
            }
            return a.Index.CompareTo(b.Index);
        }

        private static int CompareIndexedArcHit(IndexedArcHit a, IndexedArcHit b)
        {
            int c = a.T.CompareTo(b.T);
            if (c != 0)
            {
                return c;
            }
            return a.Index.CompareTo(b.Index);
        }

        private static int CompareIndexedHalfEdgeByAngleCurv(IndexedHalfEdgeEntry a, IndexedHalfEdgeEntry b)
        {
            int c = a.Entry.Angle.CompareTo(b.Entry.Angle);
            if (c != 0)
            {
                return c;
            }
            c = a.Entry.Curvature.CompareTo(b.Entry.Curvature);
            if (c != 0)
            {
                return c;
            }
            return a.Index.CompareTo(b.Index);
        }

        private static int CompareIndexedHalfEdgeByCurv(IndexedHalfEdgeEntry a, IndexedHalfEdgeEntry b)
        {
            int c = a.Entry.Curvature.CompareTo(b.Entry.Curvature);
            if (c != 0)
            {
                return c;
            }
            return a.Index.CompareTo(b.Index);
        }

        private static double MaxAbsBBox(CutBBox bb)
        {
            double m = Math.Abs(bb.MinX);
            double v = Math.Abs(bb.MinY);
            if (v > m) m = v;
            v = Math.Abs(bb.MaxX);
            if (v > m) m = v;
            v = Math.Abs(bb.MaxY);
            if (v > m) m = v;
            return m;
        }

        private static List<CutPoint> ShiftPointsLocal(IList<CutPoint> pts, double ox, double oy)
        {
            List<CutPoint> res = new List<CutPoint>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                res.Add(new CutPoint(pts[i].X - ox, pts[i].Y - oy));
            }
            return res;
        }

        private static string Fmt(string format, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:53-54 (_noop_log)
        public static void NoopLog(string msg)
        {
            if (msg == null)
            {
                return;
            }
        }

        // V2 Source: src/core/cut/faces_and_planning.py:57-78 (plan)
        public static CutPlanResult Plan(
            string handle,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties,
            bool verbose,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            CutPlanLocalDelegate planLocalFn)
        {
            CutEntity band;
            if (ents == null || !ents.TryGetValue(handle, out band) || band == null)
            {
                throw new InvalidOperationException("找不到对象 " + handle);
            }
            if (!band.Closed)
            {
                throw new InvalidOperationException("不是闭合多段线");
            }
            CutBBox rawBb = CurvesAndHits.BboxExact(band.Points, band.Bulges);
            if (MaxAbsBBox(rawBb) > CurvesAndHits.ORIGIN_SHIFT_THRESHOLD)
            {
                double ox = 0.5 * (rawBb.MinX + rawBb.MaxX);
                double oy = 0.5 * (rawBb.MinY + rawBb.MaxY);
                CutPlanConfig effCfg = cfg != null ? cfg : DEFAULT_CFG;
                double m = effCfg.BboxMargin + CurvesAndHits.TIE_EXTEND_MM;
                List<CutTie> nearTies = OffsetAndPaths.QueryTieGrid(ties, tieGrid, rawBb, m);
                CutEntity localBand = band.Clone();
                localBand.Points = ShiftPointsLocal(band.Points, ox, oy);
                Dictionary<string, CutEntity> localEnts = new Dictionary<string, CutEntity>(StringComparer.Ordinal);
                localEnts[handle] = localBand;
                List<CutTie> localTies = OffsetAndPaths.ShiftTiesLocal(nearTies, ox, oy);
                if (planLocalFn == null)
                {
                    throw new InvalidOperationException("plan_local_fn is required");
                }
                CutPlanResult res = planLocalFn(handle, localEnts, localTies, verbose, null);
                return OffsetAndPaths.ShiftPlanResult(res, ox, oy);
            }
            if (planLocalFn == null)
            {
                throw new InvalidOperationException("plan_local_fn is required");
            }
            return planLocalFn(handle, ents, ties, verbose, tieGrid);
        }

        public static CutPlanResult Plan(
            string handle,
            IDictionary<string, CutEntity> ents,
            IList<CutTie> ties,
            CutPlanLocalDelegate planLocalFn)
        {
            return Plan(handle, ents, ties, true, null, null, planLocalFn);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:97-112 (_nearest_loop)
        public static CutLoopNearest NearestLoop(
            CutPoint pt,
            CutLoop loop,
            IList<CutBBox> edgeBbs,
            double maxD)
        {
            List<CutPoint> V = loop.V;
            List<double> B = loop.B;
            int bestI = 0;
            double bestT = 0.0;
            double bestD = maxD;
            double px = pt.X;
            double py = pt.Y;
            int n = V.Count;
            for (int i = 0; i < n; i++)
            {
                if (edgeBbs != null)
                {
                    CutBBox eb = edgeBbs[i];
                    if (px < eb.MinX - bestD || px > eb.MaxX + bestD ||
                        py < eb.MinY - bestD || py > eb.MaxY + bestD)
                    {
                        continue;
                    }
                }
                CutNearestResult nr = CurvesAndHits.NearestT(pt, V[i], V[(i + 1) % n], B[i]);
                if (nr.Dist < bestD)
                {
                    bestI = i;
                    bestT = nr.T;
                    bestD = nr.Dist;
                }
            }
            return new CutLoopNearest(bestI, bestT, bestD);
        }

        public static CutLoopNearest NearestLoop(CutPoint pt, CutLoop loop)
        {
            return NearestLoop(pt, loop, null, 1e18);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:115-131 (_loop_of)
        public static CutLoopOfResult? LoopOf(
            CutPoint pt,
            IList<CutLoop> loops,
            IList<List<CutBBox>> loopEdgeBbs,
            IList<CutBBox> loopBbs)
        {
            bool hasBest = false;
            CutLoopOfResult best = new CutLoopOfResult(0, 0, 0.0, 1e18);
            double bestD = 1e18;
            double px = pt.X;
            double py = pt.Y;
            for (int li = 0; li < loops.Count; li++)
            {
                CutLoop loop = loops[li];
                if (loopBbs != null && hasBest)
                {
                    CutBBox lb = loopBbs[li];
                    if (px < lb.MinX - bestD || px > lb.MaxX + bestD ||
                        py < lb.MinY - bestD || py > lb.MaxY + bestD)
                    {
                        continue;
                    }
                }
                IList<CutBBox> ebbs = loopEdgeBbs != null ? loopEdgeBbs[li] : null;
                CutLoopNearest nr = NearestLoop(pt, loop, ebbs, bestD);
                if (!hasBest || nr.Dist < bestD)
                {
                    best = new CutLoopOfResult(li, nr.SegIndex, nr.T, nr.Dist);
                    hasBest = true;
                    bestD = nr.Dist;
                }
            }
            if (!hasBest)
            {
                return null;
            }
            return best;
        }

        public static CutLoopOfResult? LoopOf(CutPoint pt, IList<CutLoop> loops)
        {
            return LoopOf(pt, loops, null, null);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:134-141 (_in_material)
        public static bool InMaterial(CutPoint pt, IList<CutLoop> loops, int ns)
        {
            if (!CurvesAndHits.InsidePoly(pt, loops[0].V, loops[0].B, ns))
            {
                return false;
            }
            for (int i = 1; i < loops.Count; i++)
            {
                if (CurvesAndHits.InsidePoly(pt, loops[i].V, loops[i].B, ns))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool InMaterial(CutPoint pt, IList<CutLoop> loops)
        {
            return InMaterial(pt, loops, 64);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:144-151 (_dist_loops)
        public static double DistLoops(CutPoint pt, IList<CutLoop> loops)
        {
            double best = 1e18;
            for (int i = 0; i < loops.Count; i++)
            {
                double d = CurvesAndHits.DistToOutline(pt, loops[i].V, loops[i].B);
                if (d < best)
                {
                    best = d;
                }
            }
            return best;
        }

        // V2 Source: src/core/cut/faces_and_planning.py:154-195 (_path_hits)
        public static List<CutChainHit> PathHits(IList<CutPoint> path, IList<CutLoop> loops)
        {
            List<IndexedChainHit> hits = new List<IndexedChainHit>();
            double acc = 0.0;
            List<List<CutBBox>> loopBbs = new List<List<CutBBox>>(loops.Count);
            for (int li = 0; li < loops.Count; li++)
            {
                List<CutPoint> V = loops[li].V;
                List<double> B = loops[li].B;
                int n = V.Count;
                List<CutBBox> ebbs = new List<CutBBox>(n);
                for (int i = 0; i < n; i++)
                {
                    ebbs.Add(AcutGeometry.SegBboxExact(V[i], V[(i + 1) % n], B[i]));
                }
                loopBbs.Add(ebbs);
            }
            for (int k = 0; k < path.Count - 1; k++)
            {
                CutPoint p = path[k];
                CutPoint q = path[k + 1];
                double len = AcutGeometry.Dist(p, q);
                if (len < 1e-12)
                {
                    continue;
                }
                double px0 = p.X <= q.X ? p.X : q.X;
                double px1 = p.X <= q.X ? q.X : p.X;
                double py0 = p.Y <= q.Y ? p.Y : q.Y;
                double py1 = p.Y <= q.Y ? q.Y : p.Y;
                for (int li = 0; li < loops.Count; li++)
                {
                    List<CutPoint> V = loops[li].V;
                    List<double> B = loops[li].B;
                    List<CutBBox> ebbs = loopBbs[li];
                    int n = V.Count;
                    for (int i = 0; i < n; i++)
                    {
                        CutBBox eb = ebbs[i];
                        if (eb.MinX > px1 + 1e-5 || px0 > eb.MaxX + 1e-5 ||
                            eb.MinY > py1 + 1e-5 || py0 > eb.MaxY + 1e-5)
                        {
                            continue;
                        }
                        CutPoint a = V[i];
                        CutPoint b = V[(i + 1) % n];
                        List<CutHit> raw;
                        if (Math.Abs(B[i]) < 1e-12)
                        {
                            raw = AcutGeometry.SegSegHits(p, q, a, b);
                        }
                        else
                        {
                            raw = AcutGeometry.LineArcHits(p, q, a, b, B[i]);
                        }
                        for (int r = 0; r < raw.Count; r++)
                        {
                            double tVal = raw[r].T;
                            CutPoint hp = new CutPoint(
                                p.X + tVal * (q.X - p.X),
                                p.Y + tVal * (q.Y - p.Y));
                            hits.Add(new IndexedChainHit(hits.Count, new CutChainHit(acc + tVal * len, hp)));
                        }
                    }
                }
                acc += len;
            }
            hits.Sort(CompareIndexedChainHit);
            List<CutChainHit> outList = new List<CutChainHit>();
            for (int i = 0; i < hits.Count; i++)
            {
                CutChainHit h = hits[i].Hit;
                if (outList.Count > 0 && Math.Abs(h.S - outList[outList.Count - 1].S) < 1e-6)
                {
                    continue;
                }
                outList.Add(h);
            }
            return outList;
        }

        // V2 Source: src/core/cut/faces_and_planning.py:200-310 (ring_chords)
        public static List<CutRingChord> RingChords(
            IList<CutTie> ties,
            IList<CutLoop> loops,
            bool verbose,
            CutTieGrid tieGrid,
            CutPlanConfig cfg,
            CutLogDelegate logFn)
        {
            CutBBox bb = CurvesAndHits.BboxExact(loops[0].V, loops[0].B);
            CutPlanConfig effCfg = cfg != null ? cfg : DEFAULT_CFG;
            CutLogDelegate log = logFn != null ? logFn : new CutLogDelegate(NoopLog);
            double mg = effCfg.BboxMargin + CurvesAndHits.TIE_EXTEND_MM;
            List<CutRingChord> chords = new List<CutRingChord>();
            int nSkip = 0;
            CutTieGrid grid = tieGrid != null ? tieGrid : OffsetAndPaths.BuildTieGrid(ties);
            List<CutTie> candTies = OffsetAndPaths.QueryTieGrid(ties, grid, bb, mg);
            for (int ti = 0; ti < candTies.Count; ti++)
            {
                CutTie t = candTies[ti];
                CutPoint p0 = t.P0;
                CutPoint p1 = t.P1;
                CutBBox tbb = t.HasBb ? t.Bb : OffsetAndPaths.TieBbox(t);
                List<CutPoint> tpath = t.Path;
                double tbul = t.IsTupleStyle ? 0.0 : t.Bulge;
                if (tbb.MinX > bb.MaxX + mg || tbb.MaxX < bb.MinX - mg ||
                    tbb.MinY > bb.MaxY + mg || tbb.MaxY < bb.MinY - mg)
                {
                    continue;
                }
                if (Math.Abs(tbul) >= 1e-12)
                {
                    List<IndexedArcHit> rawHits = new List<IndexedArcHit>();
                    for (int li = 0; li < loops.Count; li++)
                    {
                        List<CutPoint> V = loops[li].V;
                        List<double> B = loops[li].B;
                        int n = V.Count;
                        for (int i = 0; i < n; i++)
                        {
                            List<CutHit> hitsArc = AcutGeometry.ArcArcHits(
                                p0, p1, tbul, V[i], V[(i + 1) % n], B[i], 1e-6);
                            for (int hi = 0; hi < hitsArc.Count; hi++)
                            {
                                rawHits.Add(new IndexedArcHit(rawHits.Count, hitsArc[hi].T, hitsArc[hi].Point));
                            }
                        }
                    }
                    rawHits.Sort(CompareIndexedArcHit);
                    List<IndexedArcHit> ahits = new List<IndexedArcHit>();
                    for (int i = 0; i < rawHits.Count; i++)
                    {
                        IndexedArcHit rh = rawHits[i];
                        if (ahits.Count > 0)
                        {
                            IndexedArcHit prev = ahits[ahits.Count - 1];
                            if (Math.Abs(rh.T - prev.T) < 1e-7 || AcutGeometry.Dist(rh.Point, prev.Point) < 1e-6)
                            {
                                continue;
                            }
                        }
                        ahits.Add(rh);
                    }
                    if (ahits.Count < 2)
                    {
                        continue;
                    }
                    for (int k = 0; k < ahits.Count - 1; k++)
                    {
                        double t0 = ahits[k].T;
                        CutPoint pa = ahits[k].Point;
                        double t1 = ahits[k + 1].T;
                        CutPoint pb = ahits[k + 1].Point;
                        if (t1 - t0 < 1e-9 || AcutGeometry.Dist(pa, pb) < 1e-9)
                        {
                            continue;
                        }
                        CutPoint mid = AcutGeometry.ArcPointAt(p0, p1, tbul, 0.5 * (t0 + t1));
                        if (!InMaterial(mid, loops) || DistLoops(mid, loops) < 0.5)
                        {
                            nSkip += 1;
                            continue;
                        }
                        chords.Add(new CutRingChord(pa, pb, AcutGeometry.ArcSubBulge(tbul, t0, t1), null));
                    }
                    continue;
                }
                List<CutPoint> path;
                if (tpath != null && tpath.Count >= 2)
                {
                    path = new List<CutPoint>(tpath);
                }
                else
                {
                    path = new List<CutPoint>(2);
                    path.Add(p0);
                    path.Add(p1);
                }
                List<CutChainHit> hits = PathHits(path, loops);
                if (hits.Count < 2)
                {
                    double totL = 0.0;
                    for (int ii = 0; ii < path.Count - 1; ii++)
                    {
                        totL += AcutGeometry.Dist(path[ii], path[ii + 1]);
                    }
                    CutPoint mid0 = totL > 1e-6 ? OffsetAndPaths.PathAt(path, totL * 0.5) : path[0];
                    if (InMaterial(mid0, loops) && DistLoops(mid0, loops) >= 0.5)
                    {
                        List<CutPoint> extPath = OffsetAndPaths.ExtendPathEnds(path, CurvesAndHits.TIE_EXTEND_MM);
                        List<CutChainHit> extHits = PathHits(extPath, loops);
                        if (extHits.Count >= 2)
                        {
                            path = extPath;
                            hits = extHits;
                        }
                    }
                }
                if (hits.Count < 2)
                {
                    continue;
                }
                for (int k = 0; k < hits.Count - 1; k++)
                {
                    double s0 = hits[k].S;
                    CutPoint pa = hits[k].Point;
                    double s1 = hits[k + 1].S;
                    CutPoint pb = hits[k + 1].Point;
                    if (s1 - s0 < 1e-9 || AcutGeometry.Dist(pa, pb) < 1e-9)
                    {
                        continue;
                    }
                    CutPoint mid = OffsetAndPaths.PathAt(path, (s0 + s1) / 2.0);
                    if (!InMaterial(mid, loops) || DistLoops(mid, loops) < 0.5)
                    {
                        nSkip += 1;
                        continue;
                    }
                    chords.Add(new CutRingChord(pa, pb, 0.0, OffsetAndPaths.PathSlice(path, s0, s1)));
                }
            }
            List<CutRingChord> uniq = new List<CutRingChord>();
            for (int ci = 0; ci < chords.Count; ci++)
            {
                CutRingChord c = chords[ci];
                bool dup = false;
                double cBul = c.Bulge;
                for (int ui = 0; ui < uniq.Count; ui++)
                {
                    CutRingChord u = uniq[ui];
                    bool sameEnds =
                        (AcutGeometry.Dist(c.P0, u.P0) < 1e-6 && AcutGeometry.Dist(c.P1, u.P1) < 1e-6) ||
                        (AcutGeometry.Dist(c.P0, u.P1) < 1e-6 && AcutGeometry.Dist(c.P1, u.P0) < 1e-6);
                    if (!sameEnds)
                    {
                        continue;
                    }
                    double uBul = u.Bulge;
                    if (Math.Abs(cBul) >= 1e-12 || Math.Abs(uBul) >= 1e-12)
                    {
                        CutPoint mc = AcutGeometry.ArcPointAt(c.P0, c.P1, cBul, 0.5);
                        CutPoint mu = AcutGeometry.ArcPointAt(u.P0, u.P1, uBul, 0.5);
                        if (AcutGeometry.Dist(mc, mu) < 1e-4)
                        {
                            dup = true;
                            break;
                        }
                        continue;
                    }
                    List<CutPoint> cp = c.Path;
                    if (cp == null)
                    {
                        cp = new List<CutPoint>(2);
                        cp.Add(c.P0);
                        cp.Add(c.P1);
                    }
                    List<CutPoint> up = u.Path;
                    if (up == null)
                    {
                        up = new List<CutPoint>(2);
                        up.Add(u.P0);
                        up.Add(u.P1);
                    }
                    if (OffsetAndPaths.SamePath(cp, up))
                    {
                        dup = true;
                        break;
                    }
                }
                if (!dup)
                {
                    uniq.Add(c);
                }
            }
            if (verbose && nSkip > 0)
            {
                log(Fmt("  切割线共 {0} 段落在孔洞里/贴着轮廓，已忽略", nSkip));
            }
            return uniq;
        }

        public static List<CutRingChord> RingChords(IList<CutTie> ties, IList<CutLoop> loops)
        {
            return RingChords(ties, loops, true, null, null, null);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:313-340 (_edge_dirs)
        public static CutPoint[] EdgeDirs(CutEdge e, IList<CutPoint> nodes)
        {
            List<CutPoint> path = e.Path;
            CutPoint u0;
            CutPoint u1;
            if (path != null && path.Count >= 2)
            {
                CutPoint pStart = path[0];
                CutPoint pNext = path[1];
                for (int k = 1; k < path.Count; k++)
                {
                    if (AcutGeometry.Dist(pStart, path[k]) > 1e-9)
                    {
                        pNext = path[k];
                        break;
                    }
                }
                CutPoint pEnd = path[path.Count - 1];
                CutPoint pPrev = path[path.Count - 2];
                for (int k = path.Count - 2; k >= 0; k--)
                {
                    if (AcutGeometry.Dist(pEnd, path[k]) > 1e-9)
                    {
                        pPrev = path[k];
                        break;
                    }
                }
                u0 = new CutPoint(pNext.X - pStart.X, pNext.Y - pStart.Y);
                u1 = new CutPoint(pPrev.X - pEnd.X, pPrev.Y - pEnd.Y);
            }
            else
            {
                CutPoint a = nodes[e.A];
                CutPoint b = nodes[e.B];
                u0 = CurvesAndHits.TangStart(a, b, e.Bulge);
                CutPoint t1 = CurvesAndHits.TangEnd(a, b, e.Bulge);
                u1 = new CutPoint(-t1.X, -t1.Y);
            }
            double l0 = AcutGeometry.Hypot(u0.X, u0.Y);
            if (l0 == 0.0) l0 = 1.0;
            double l1 = AcutGeometry.Hypot(u1.X, u1.Y);
            if (l1 == 0.0) l1 = 1.0;
            return new CutPoint[]
            {
                new CutPoint(u0.X / l0, u0.Y / l0),
                new CutPoint(u1.X / l1, u1.Y / l1)
            };
        }

        // V2 Source: src/core/cut/faces_and_planning.py:343-355 (_edge_curvatures)
        public static double[] EdgeCurvatures(CutEdge e, IList<CutPoint> nodes)
        {
            double b = e.Bulge;
            if (Math.Abs(b) < 1e-12 || (e.Path != null && e.Path.Count > 2))
            {
                return new double[] { 0.0, 0.0 };
            }
            CutPoint a = nodes[e.A];
            CutPoint bp = nodes[e.B];
            double chord = AcutGeometry.Dist(a, bp);
            if (chord < 1e-12)
            {
                return new double[] { 0.0, 0.0 };
            }
            double k = (4.0 * b) / (chord * (1.0 + b * b));
            return new double[] { k, -k };
        }

        // V2 Source: src/core/cut/faces_and_planning.py:358-390 (_sort_vertex_halfedges)
        public static void SortVertexHalfedges(List<CutHalfEdgeEntry> lst)
        {
            int n = lst.Count;
            if (n == 0)
            {
                return;
            }
            List<IndexedHalfEdgeEntry> indexed = new List<IndexedHalfEdgeEntry>(n);
            for (int k = 0; k < n; k++)
            {
                indexed.Add(new IndexedHalfEdgeEntry(k, lst[k]));
            }
            indexed.Sort(CompareIndexedHalfEdgeByAngleCurv);
            for (int k = 0; k < n; k++)
            {
                lst[k] = indexed[k].Entry;
            }
            if (n <= 1)
            {
                return;
            }
            int i = 0;
            while (i < n)
            {
                int j = i + 1;
                while (j < n && Math.Abs(lst[j].Angle - lst[i].Angle) <= 1e-5)
                {
                    j += 1;
                }
                if (j - i > 1)
                {
                    List<IndexedHalfEdgeEntry> sub = new List<IndexedHalfEdgeEntry>(j - i);
                    for (int k = i; k < j; k++)
                    {
                        sub.Add(new IndexedHalfEdgeEntry(k - i, lst[k]));
                    }
                    sub.Sort(CompareIndexedHalfEdgeByCurv);
                    for (int k = i; k < j; k++)
                    {
                        lst[k] = sub[k - i].Entry;
                    }
                }
                i = j;
            }
            if (lst[n - 1].Angle >= Math.PI - 1e-5 && lst[0].Angle <= -Math.PI + 1e-5)
            {
                int hEnd = 0;
                while (hEnd < n && lst[hEnd].Angle <= -Math.PI + 1e-5)
                {
                    hEnd += 1;
                }
                int tStart = n;
                while (tStart > hEnd && lst[tStart - 1].Angle >= Math.PI - 1e-5)
                {
                    tStart -= 1;
                }
                if (hEnd >= tStart)
                {
                    List<IndexedHalfEdgeEntry> allIdx = new List<IndexedHalfEdgeEntry>(n);
                    for (int k = 0; k < n; k++)
                    {
                        allIdx.Add(new IndexedHalfEdgeEntry(k, lst[k]));
                    }
                    allIdx.Sort(CompareIndexedHalfEdgeByCurv);
                    for (int k = 0; k < n; k++)
                    {
                        lst[k] = allIdx[k].Entry;
                    }
                }
                else
                {
                    List<IndexedHalfEdgeEntry> wrap = new List<IndexedHalfEdgeEntry>((n - tStart) + hEnd);
                    for (int k = tStart; k < n; k++)
                    {
                        wrap.Add(new IndexedHalfEdgeEntry(wrap.Count, lst[k]));
                    }
                    for (int k = 0; k < hEnd; k++)
                    {
                        wrap.Add(new IndexedHalfEdgeEntry(wrap.Count, lst[k]));
                    }
                    wrap.Sort(CompareIndexedHalfEdgeByCurv);
                    List<CutHalfEdgeEntry> reordered = new List<CutHalfEdgeEntry>(n);
                    for (int k = hEnd; k < tStart; k++)
                    {
                        reordered.Add(lst[k]);
                    }
                    for (int k = 0; k < wrap.Count; k++)
                    {
                        reordered.Add(wrap[k].Entry);
                    }
                    lst.Clear();
                    lst.AddRange(reordered);
                }
            }
        }

        // V2 Source: src/core/cut/faces_and_planning.py:393-443 (_graph_faces)
        public static List<List<CutHalfEdge>> GraphFaces(IList<CutPoint> nodes, IList<CutEdge> edges)
        {
            List<List<CutHalfEdgeEntry>> outLists = new List<List<CutHalfEdgeEntry>>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                outLists.Add(new List<CutHalfEdgeEntry>());
            }
            for (int ei = 0; ei < edges.Count; ei++)
            {
                CutEdge e = edges[ei];
                CutPoint[] d = EdgeDirs(e, nodes);
                double[] k = EdgeCurvatures(e, nodes);
                double ang0 = Math.Atan2(d[0].Y, d[0].X);
                double ang1 = Math.Atan2(d[1].Y, d[1].X);
                outLists[e.A].Add(new CutHalfEdgeEntry(ei, 0, d[0], ang0, k[0]));
                outLists[e.B].Add(new CutHalfEdgeEntry(ei, 1, d[1], ang1, k[1]));
            }
            Dictionary<CutHalfEdge, CutHalfEdge> nextHe = new Dictionary<CutHalfEdge, CutHalfEdge>();
            for (int li = 0; li < outLists.Count; li++)
            {
                List<CutHalfEdgeEntry> lst = outLists[li];
                SortVertexHalfedges(lst);
                int m = lst.Count;
                for (int idx = 0; idx < m; idx++)
                {
                    CutHalfEdge tw = new CutHalfEdge(lst[idx].EdgeIndex, lst[idx].Dir);
                    CutHalfEdgeEntry nxtEntry = lst[AcutGeometry.PosModInt(idx - 1, m)];
                    nextHe[tw] = new CutHalfEdge(nxtEntry.EdgeIndex, nxtEntry.Dir);
                }
            }

            Dictionary<CutHalfEdge, bool> visited = new Dictionary<CutHalfEdge, bool>();
            List<List<CutHalfEdge>> faces = new List<List<CutHalfEdge>>();
            int halfedgeCount = 2 * edges.Count;
            for (int ei = 0; ei < edges.Count; ei++)
            {
                for (int dd = 0; dd <= 1; dd++)
                {
                    CutHalfEdge h = new CutHalfEdge(ei, dd);
                    if (visited.ContainsKey(h))
                    {
                        continue;
                    }
                    List<CutHalfEdge> cyc = new List<CutHalfEdge>();
                    CutHalfEdge cur = h;
                    while (true)
                    {
                        if (cur.Equals(h) && cyc.Count > 0)
                        {
                            break;
                        }
                        if (visited.ContainsKey(cur))
                        {
                            throw new InvalidOperationException("面遍历提前进入已访问半边，切割图拓扑不一致");
                        }
                        if (cyc.Count >= halfedgeCount)
                        {
                            throw new InvalidOperationException("面遍历超过半边总数，切割图可能存在退化边");
                        }
                        if (cur.EdgeIndex < 0 || cur.EdgeIndex >= edges.Count || (cur.Dir != 0 && cur.Dir != 1))
                        {
                            throw new InvalidOperationException("面遍历遇到无效半边");
                        }
                        visited[cur] = true;
                        cyc.Add(cur);
                        CutHalfEdge tw = new CutHalfEdge(cur.EdgeIndex, 1 - cur.Dir);
                        CutHalfEdge nxtCur;
                        if (!nextHe.TryGetValue(tw, out nxtCur))
                        {
                            throw new InvalidOperationException("面遍历在顶点处找不到反向半边");
                        }
                        cur = nxtCur;
                    }
                    faces.Add(cyc);
                }
            }
            if (visited.Count != halfedgeCount)
            {
                throw new InvalidOperationException("面遍历未能覆盖全部半边");
            }
            return faces;
        }

        // V2 Source: src/core/cut/faces_and_planning.py:446-466 (_face_poly)
        public static CutFacePoly FacePoly(IList<CutHalfEdge> cyc, IList<CutEdge> edges, IList<CutPoint> nodes)
        {
            List<CutPoint> pts = new List<CutPoint>();
            List<double> bl = new List<double>();
            List<bool> cut = new List<bool>();
            for (int i = 0; i < cyc.Count; i++)
            {
                CutHalfEdge he = cyc[i];
                CutEdge e = edges[he.EdgeIndex];
                List<CutPoint> path = e.Path;
                if (he.Dir == 0)
                {
                    pts.Add(nodes[e.A]);
                    bl.Add(e.Bulge);
                    cut.Add(e.Cut);
                    if (path != null && path.Count > 2)
                    {
                        for (int k = 1; k < path.Count - 1; k++)
                        {
                            pts.Add(path[k]);
                            bl.Add(0.0);
                            cut.Add(e.Cut);
                        }
                    }
                }
                else
                {
                    pts.Add(nodes[e.B]);
                    bl.Add(-e.Bulge);
                    cut.Add(e.Cut);
                    if (path != null && path.Count > 2)
                    {
                        for (int k = path.Count - 2; k >= 1; k--)
                        {
                            pts.Add(path[k]);
                            bl.Add(0.0);
                            cut.Add(e.Cut);
                        }
                    }
                }
            }
            return new CutFacePoly(pts, bl, cut);
        }

        // V2 Source: src/core/cut/faces_and_planning.py:469-499 (_is_drawing_frame_loop)
        public static bool IsDrawingFrameLoop(CutLoop loop, CutBBox box, IList<CutBBox> allBoxes, int selfIndex)
        {
            double area = loop.Area;
            double bw = Math.Max(0.0, box.MaxX - box.MinX);
            double bh = Math.Max(0.0, box.MaxY - box.MinY);
            if (bw <= 1e-6 || bh <= 1e-6)
            {
                return false;
            }
            if (area < 5.0e7 && Math.Max(bw, bh) < 15000.0)
            {
                return false;
            }
            if (area < 0.96 * bw * bh || loop.V.Count > 8)
            {
                return false;
            }
            if (area >= 1.0e8)
            {
                return true;
            }
            int enclosed = 0;
            for (int i = 0; i < allBoxes.Count; i++)
            {
                if (i == selfIndex)
                {
                    continue;
                }
                CutBBox ob = allBoxes[i];
                if (ob.MinX >= box.MinX - 1e-3 && ob.MinY >= box.MinY - 1e-3 &&
                    ob.MaxX <= box.MaxX + 1e-3 && ob.MaxY <= box.MaxY + 1e-3 &&
                    (ob.MaxX - ob.MinX) * (ob.MaxY - ob.MinY) < 0.85 * bw * bh)
                {
                    enclosed += 1;
                    if (enclosed >= 2)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
