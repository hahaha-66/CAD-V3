using System;
using System.Collections.Generic;

namespace PureCS.Core.Cut
{
    public static partial class OffsetAndPaths
    {
        private static int CompareSplitMarkByT(CutSplitMark a, CutSplitMark b)
        {
            return a.T.CompareTo(b.T);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:479-508 (_seg_cross_ties)
        public static CutParamHit? SegCrossTies(CutPoint p1, CutPoint p2, CutPoint p3, CutPoint p4, double eps)
        {
            double ax = p2.X - p1.X;
            double ay = p2.Y - p1.Y;
            double bx = p4.X - p3.X;
            double by = p4.Y - p3.Y;
            double la2 = ax * ax + ay * ay;
            double lb2 = bx * bx + by * by;
            if (la2 < 1e-24 || lb2 < 1e-24)
            {
                return null;
            }
            double den = ax * by - ay * bx;
            if (Math.Abs(den) <= 1e-12 * Math.Sqrt(la2 * lb2))
            {
                return null;
            }
            double dx = p3.X - p1.X;
            double dy = p3.Y - p1.Y;
            double t = (dx * by - bx * dy) / den;
            double u = (dx * ay - ax * dy) / den;
            if (t < -eps || t > 1.0 + eps || u < -eps || u > 1.0 + eps)
            {
                return null;
            }
            bool tIn = eps < t && t < 1.0 - eps;
            bool uIn = eps < u && u < 1.0 - eps;
            if (!(tIn || uIn))
            {
                return null;
            }
            return new CutParamHit(
                Math.Max(0.0, Math.Min(1.0, t)),
                Math.Max(0.0, Math.Min(1.0, u)));
        }

        public static CutParamHit? SegCrossTies(CutPoint p1, CutPoint p2, CutPoint p3, CutPoint p4)
        {
            return SegCrossTies(p1, p2, p3, p4, 1e-7);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:511-535 (_seg_cross)
        public static CutParamHit? SegCross(CutPoint p1, CutPoint p2, CutPoint p3, CutPoint p4, double eps)
        {
            double ax = p2.X - p1.X;
            double ay = p2.Y - p1.Y;
            double bx = p4.X - p3.X;
            double by = p4.Y - p3.Y;
            double la2 = ax * ax + ay * ay;
            double lb2 = bx * bx + by * by;
            if (la2 < 1e-24 || lb2 < 1e-24)
            {
                return null;
            }
            double den = ax * by - ay * bx;
            if (Math.Abs(den) <= 1e-12 * Math.Sqrt(la2 * lb2))
            {
                return null;
            }
            double dx = p3.X - p1.X;
            double dy = p3.Y - p1.Y;
            double t = (dx * by - bx * dy) / den;
            double u = (dx * ay - ax * dy) / den;
            if (t < eps || t > 1.0 - eps || u < eps || u > 1.0 - eps)
            {
                return null;
            }
            return new CutParamHit(t, u);
        }

        public static CutParamHit? SegCross(CutPoint p1, CutPoint p2, CutPoint p3, CutPoint p4)
        {
            return SegCross(p1, p2, p3, p4, 1e-7);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:538-556 (_seg_cross_ties_inclusive)
        public static CutParamHit? SegCrossTiesInclusive(CutPoint a1, CutPoint a2, CutPoint b1, CutPoint b2, double tol)
        {
            double ax = a2.X - a1.X;
            double ay = a2.Y - a1.Y;
            double bx = b2.X - b1.X;
            double by = b2.Y - b1.Y;
            double la = AcutGeometry.Hypot(ax, ay);
            double lb = AcutGeometry.Hypot(bx, by);
            if (la < 1e-12 || lb < 1e-12)
            {
                return null;
            }
            double den = ax * by - ay * bx;
            if (Math.Abs(den) < 1e-12 * la * lb)
            {
                return null;
            }
            double dx = b1.X - a1.X;
            double dy = b1.Y - a1.Y;
            double t = (dx * by - dy * bx) / den;
            double u = (dx * ay - ax * dy) / den;
            double ta = tol / Math.Max(la, 1.0);
            double tb = tol / Math.Max(lb, 1.0);
            if (t < -ta || t > 1.0 + ta || u < -tb || u > 1.0 + tb)
            {
                return null;
            }
            return new CutParamHit(
                Math.Max(0.0, Math.Min(1.0, t)),
                Math.Max(0.0, Math.Min(1.0, u)));
        }

        public static CutParamHit? SegCrossTiesInclusive(CutPoint a1, CutPoint a2, CutPoint b1, CutPoint b2)
        {
            return SegCrossTiesInclusive(a1, a2, b1, b2, 1e-4);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:559-598 (_split_polyline)
        public static List<CutSplitPart> SplitPolyline(
            IList<CutPoint> pl,
            IDictionary<int, List<CutSplitMark>> marks,
            int nFirst,
            int nLast)
        {
            int n = pl.Count - 1;
            if (marks == null || marks.Count == 0)
            {
                List<CutSplitPart> whole = new List<CutSplitPart>(1);
                whole.Add(new CutSplitPart(nFirst, nLast, new List<CutPoint>(pl)));
                return whole;
            }
            List<CutSplitPart> parts = new List<CutSplitPart>();
            int a = nFirst;
            List<CutPoint> cur = new List<CutPoint>();
            cur.Add(pl[0]);
            for (int i = 0; i < n; i++)
            {
                CutPoint p = pl[i];
                CutPoint q = pl[i + 1];
                List<CutSplitMark> segMarks;
                if (marks.TryGetValue(i, out segMarks) && segMarks != null && segMarks.Count > 0)
                {
                    segMarks = new List<CutSplitMark>(segMarks);
                    segMarks.Sort(CompareSplitMarkByT);
                    bool hasPrev = false;
                    CutPoint prevPt = new CutPoint(0.0, 0.0);
                    int prevXid = -1;
                    for (int m = 0; m < segMarks.Count; m++)
                    {
                        double t = segMarks[m].T;
                        int xid = segMarks[m].NodeId;
                        if (xid == a)
                        {
                            continue;
                        }
                        CutPoint pt = new CutPoint(p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y));
                        if (hasPrev && (xid == prevXid || AcutGeometry.Dist(pt, prevPt) < 1e-6))
                        {
                            continue;
                        }
                        prevPt = pt;
                        prevXid = xid;
                        hasPrev = true;
                        if (cur.Count == 0 || AcutGeometry.Dist(cur[cur.Count - 1], pt) > 1e-6)
                        {
                            cur.Add(pt);
                        }
                        if (cur.Count >= 2)
                        {
                            parts.Add(new CutSplitPart(a, xid, cur));
                        }
                        a = xid;
                        cur = new List<CutPoint>();
                        cur.Add(pt);
                    }
                }
                if (i == n - 1)
                {
                    if (a != nLast)
                    {
                        if (cur.Count == 0 || AcutGeometry.Dist(cur[cur.Count - 1], pl[pl.Count - 1]) > 1e-6)
                        {
                            cur.Add(pl[pl.Count - 1]);
                        }
                        if (cur.Count >= 2)
                        {
                            parts.Add(new CutSplitPart(a, nLast, cur));
                        }
                    }
                }
                else
                {
                    if (cur.Count == 0 || AcutGeometry.Dist(cur[cur.Count - 1], pl[i + 1]) > 1e-6)
                    {
                        cur.Add(pl[i + 1]);
                    }
                }
            }
            return parts;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:601-626 (_euler_expected_faces)
        public static int EulerExpectedFaces(IList<CutPoint> nodes, IList<CutEdge> edges)
        {
            // Parameter nodes is kept for 1:1 V2 signature compatibility.
            if (nodes != null && nodes.Count < 0)
            {
                return 1;
            }
            if (edges == null || edges.Count == 0)
            {
                return 1;
            }
            Dictionary<int, List<int>> adj = new Dictionary<int, List<int>>();
            for (int i = 0; i < edges.Count; i++)
            {
                int a = edges[i].A;
                int b = edges[i].B;
                List<int> listA;
                if (!adj.TryGetValue(a, out listA))
                {
                    listA = new List<int>();
                    adj[a] = listA;
                }
                listA.Add(b);
                List<int> listB;
                if (!adj.TryGetValue(b, out listB))
                {
                    listB = new List<int>();
                    adj[b] = listB;
                }
                listB.Add(a);
            }
            int vUsed = adj.Count;
            int eUsed = edges.Count;
            Dictionary<int, bool> seen = new Dictionary<int, bool>(vUsed);
            int comps = 0;
            Stack<int> stack = new Stack<int>();
            foreach (KeyValuePair<int, List<int>> kv in adj)
            {
                int v = kv.Key;
                if (seen.ContainsKey(v))
                {
                    continue;
                }
                comps += 1;
                stack.Push(v);
                seen[v] = true;
                while (stack.Count > 0)
                {
                    int cur = stack.Pop();
                    List<int> nbs = adj[cur];
                    for (int j = 0; j < nbs.Count; j++)
                    {
                        int nb = nbs[j];
                        if (!seen.ContainsKey(nb))
                        {
                            seen[nb] = true;
                            stack.Push(nb);
                        }
                    }
                }
            }
            return eUsed - vUsed + comps + 1;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:629-673 (_prune_dangle_edges)
        public static List<CutEdge> PruneDangleEdges(IList<CutEdge> edges, int boundaryNodeCount)
        {
            if (edges == null || edges.Count == 0)
            {
                return new List<CutEdge>();
            }
            bool[] alive = new bool[edges.Count];
            for (int i = 0; i < alive.Length; i++)
            {
                alive[i] = true;
            }
            bool changed = true;
            while (changed)
            {
                changed = false;
                Dictionary<int, int> deg = new Dictionary<int, int>();
                Dictionary<int, List<int>> inc = new Dictionary<int, List<int>>();
                for (int ei = 0; ei < edges.Count; ei++)
                {
                    if (!alive[ei])
                    {
                        continue;
                    }
                    int a = edges[ei].A;
                    int b = edges[ei].B;
                    int da;
                    deg[a] = deg.TryGetValue(a, out da) ? da + 1 : 1;
                    int db;
                    deg[b] = deg.TryGetValue(b, out db) ? db + 1 : 1;
                    List<int> incA;
                    if (!inc.TryGetValue(a, out incA))
                    {
                        incA = new List<int>();
                        inc[a] = incA;
                    }
                    incA.Add(ei);
                    List<int> incB;
                    if (!inc.TryGetValue(b, out incB))
                    {
                        incB = new List<int>();
                        inc[b] = incB;
                    }
                    incB.Add(ei);
                }
                foreach (KeyValuePair<int, int> kv in deg)
                {
                    int v = kv.Key;
                    int d = kv.Value;
                    if (v >= boundaryNodeCount && d <= 1)
                    {
                        List<int> incList;
                        if (inc.TryGetValue(v, out incList))
                        {
                            for (int j = 0; j < incList.Count; j++)
                            {
                                int ei = incList[j];
                                if (alive[ei] && edges[ei].Cut)
                                {
                                    alive[ei] = false;
                                    changed = true;
                                }
                            }
                        }
                    }
                }
            }

            if (boundaryNodeCount > 0)
            {
                Dictionary<int, List<int>> adj = new Dictionary<int, List<int>>();
                for (int ei = 0; ei < edges.Count; ei++)
                {
                    if (!alive[ei])
                    {
                        continue;
                    }
                    int a = edges[ei].A;
                    int b = edges[ei].B;
                    List<int> listA;
                    if (!adj.TryGetValue(a, out listA))
                    {
                        listA = new List<int>();
                        adj[a] = listA;
                    }
                    listA.Add(b);
                    List<int> listB;
                    if (!adj.TryGetValue(b, out listB))
                    {
                        listB = new List<int>();
                        adj[b] = listB;
                    }
                    listB.Add(a);
                }
                Dictionary<int, bool> reach = new Dictionary<int, bool>();
                Stack<int> stack = new Stack<int>();
                foreach (KeyValuePair<int, List<int>> kv in adj)
                {
                    if (kv.Key < boundaryNodeCount)
                    {
                        reach[kv.Key] = true;
                        stack.Push(kv.Key);
                    }
                }
                while (stack.Count > 0)
                {
                    int cur = stack.Pop();
                    List<int> nbs = adj[cur];
                    for (int j = 0; j < nbs.Count; j++)
                    {
                        int nb = nbs[j];
                        if (!reach.ContainsKey(nb))
                        {
                            reach[nb] = true;
                            stack.Push(nb);
                        }
                    }
                }
                for (int ei = 0; ei < edges.Count; ei++)
                {
                    if (alive[ei] && edges[ei].Cut)
                    {
                        if (!reach.ContainsKey(edges[ei].A) || !reach.ContainsKey(edges[ei].B))
                        {
                            alive[ei] = false;
                        }
                    }
                }
            }

            List<CutEdge> res = new List<CutEdge>();
            for (int ei = 0; ei < edges.Count; ei++)
            {
                if (alive[ei])
                {
                    res.Add(edges[ei]);
                }
            }
            return res;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:676-679 (_tie_bbox)
        public static CutBBox TieBbox(CutTie t)
        {
            return t.Bb;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:682-699 (_build_tie_grid)
        public static CutTieGrid BuildTieGrid(IList<CutTie> ties, double cellSize)
        {
            if (ties == null || ties.Count < 24 || cellSize <= 0.0)
            {
                return null;
            }
            Dictionary<CutGridKey, List<CutTieGridEntry>> buckets = new Dictionary<CutGridKey, List<CutTieGridEntry>>();
            List<CutTieGridEntry> large = new List<CutTieGridEntry>();
            for (int idx = 0; idx < ties.Count; idx++)
            {
                CutTie t = ties[idx];
                CutBBox tbb = TieBbox(t);
                int x0 = (int)Math.Floor(tbb.MinX / cellSize);
                int y0 = (int)Math.Floor(tbb.MinY / cellSize);
                int x1 = (int)Math.Floor(tbb.MaxX / cellSize);
                int y1 = (int)Math.Floor(tbb.MaxY / cellSize);
                long span = (long)(x1 - x0 + 1) * (long)(y1 - y0 + 1);
                CutTieGridEntry entry = new CutTieGridEntry(idx, t);
                if (span > 128)
                {
                    large.Add(entry);
                    continue;
                }
                for (int gx = x0; gx <= x1; gx++)
                {
                    for (int gy = y0; gy <= y1; gy++)
                    {
                        CutGridKey key = new CutGridKey(gx, gy);
                        List<CutTieGridEntry> list;
                        if (!buckets.TryGetValue(key, out list))
                        {
                            list = new List<CutTieGridEntry>();
                            buckets[key] = list;
                        }
                        list.Add(entry);
                    }
                }
            }
            return new CutTieGrid(buckets, large, cellSize);
        }

        public static CutTieGrid BuildTieGrid(IList<CutTie> ties)
        {
            return BuildTieGrid(ties, 500.0);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:702-718 (_query_tie_grid)
        public static List<CutTie> QueryTieGrid(IList<CutTie> ties, CutTieGrid grid, CutBBox bb, double margin)
        {
            if (grid == null)
            {
                return new List<CutTie>(ties);
            }
            double cellSize = grid.CellSize;
            int x0 = (int)Math.Floor((bb.MinX - margin) / cellSize);
            int y0 = (int)Math.Floor((bb.MinY - margin) / cellSize);
            int x1 = (int)Math.Floor((bb.MaxX + margin) / cellSize);
            int y1 = (int)Math.Floor((bb.MaxY + margin) / cellSize);
            long span = (long)(x1 - x0 + 1) * (long)(y1 - y0 + 1);
            if (span > 256)
            {
                return new List<CutTie>(ties);
            }
            Dictionary<int, CutTie> seen = new Dictionary<int, CutTie>();
            for (int i = 0; i < grid.Large.Count; i++)
            {
                CutTieGridEntry e = grid.Large[i];
                seen[e.Index] = e.Tie;
            }
            for (int gx = x0; gx <= x1; gx++)
            {
                for (int gy = y0; gy <= y1; gy++)
                {
                    List<CutTieGridEntry> list;
                    if (grid.Buckets.TryGetValue(new CutGridKey(gx, gy), out list))
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            CutTieGridEntry e = list[i];
                            seen[e.Index] = e.Tie;
                        }
                    }
                }
            }
            List<int> keys = new List<int>(seen.Keys);
            keys.Sort();
            List<CutTie> outList = new List<CutTie>(keys.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                outList.Add(seen[keys[i]]);
            }
            return outList;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:724-787 (_sanitize_closed_contour)
        public static CutSanitizeResult SanitizeClosedContour(
            IList<CutPoint> V,
            IList<double> B,
            double dupTol,
            double spikeTol)
        {
            List<CutPoint> pts = V != null ? new List<CutPoint>(V) : new List<CutPoint>();
            List<double> bul = B != null ? new List<double>(B) : new List<double>();
            while (bul.Count < pts.Count)
            {
                bul.Add(0.0);
            }
            int origN = pts.Count;
            if (origN <= 2)
            {
                return new CutSanitizeResult(pts, bul, 0);
            }

            // Pass 1: drop consecutive duplicate vertices (zero-length segments).
            List<CutPoint> v1 = new List<CutPoint>(origN);
            List<double> b1 = new List<double>(origN);
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                CutPoint p = pts[i];
                CutPoint q = pts[(i + 1) % n];
                double dd = AcutGeometry.Dist(p, q);
                if (dd <= 1e-12 || (dd < dupTol && 0.5 * dd * Math.Abs(bul[i]) < dupTol))
                {
                    continue;
                }
                v1.Add(p);
                b1.Add(bul[i]);
            }
            if (v1.Count >= 2)
            {
                double ddEnd = AcutGeometry.Dist(v1[0], v1[v1.Count - 1]);
                if (ddEnd <= 1e-12 || (ddEnd < dupTol && 0.5 * ddEnd * Math.Abs(b1[b1.Count - 1]) < dupTol))
                {
                    v1.RemoveAt(v1.Count - 1);
                    b1.RemoveAt(b1.Count - 1);
                }
            }
            if (v1.Count < 2)
            {
                return new CutSanitizeResult(pts, bul, 0);
            }

            // Pass 2: collapse tiny straight micro-foldback spikes.
            bool changed = true;
            while (changed && v1.Count > 2)
            {
                changed = false;
                int m = v1.Count;
                for (int i = 0; i < m; i++)
                {
                    int ip = (i - 1 + m) % m;
                    int inext = (i + 1) % m;
                    if (Math.Abs(b1[ip]) > 1e-9 || Math.Abs(b1[i]) > 1e-9)
                    {
                        continue;
                    }
                    if (m <= 3 && Math.Abs(b1[inext]) < 1e-9)
                    {
                        continue;
                    }
                    CutPoint a = v1[ip];
                    CutPoint b = v1[i];
                    CutPoint c = v1[inext];
                    double d1 = AcutGeometry.Dist(a, b);
                    double d2 = AcutGeometry.Dist(b, c);
                    if (d1 < dupTol || d2 < dupTol)
                    {
                        v1.RemoveAt(i);
                        b1.RemoveAt(i);
                        changed = true;
                        break;
                    }
                    if (Math.Min(d1, d2) <= spikeTol)
                    {
                        double ux = (b.X - a.X) / d1;
                        double uy = (b.Y - a.Y) / d1;
                        double vx = (c.X - b.X) / d2;
                        double vy = (c.Y - b.Y) / d2;
                        if (ux * vx + uy * vy < -0.98)
                        {
                            v1.RemoveAt(i);
                            b1.RemoveAt(i);
                            changed = true;
                            break;
                        }
                    }
                }
            }
            return new CutSanitizeResult(v1, b1, Math.Max(0, origN - v1.Count));
        }

        public static CutSanitizeResult SanitizeClosedContour(IList<CutPoint> V, IList<double> B)
        {
            return SanitizeClosedContour(V, B, 1e-4, 1e-3);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:790-798 (_extend_seg_ends)
        public static CutSegPair ExtendSegEnds(CutPoint p, CutPoint q, double ext)
        {
            double len = AcutGeometry.Dist(p, q);
            if (len < 1e-9 || ext <= 0.0)
            {
                return new CutSegPair(p, q);
            }
            double ux = (q.X - p.X) / len;
            double uy = (q.Y - p.Y) / len;
            return new CutSegPair(
                new CutPoint(p.X - ux * ext, p.Y - uy * ext),
                new CutPoint(q.X + ux * ext, q.Y + uy * ext));
        }

        public static CutSegPair ExtendSegEnds(CutPoint p, CutPoint q)
        {
            return ExtendSegEnds(p, q, CurvesAndHits.TIE_EXTEND_MM);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:801-816 (_extend_path_ends)
        public static List<CutPoint> ExtendPathEnds(IList<CutPoint> path, double ext)
        {
            if (path == null || path.Count < 2 || ext <= 0.0)
            {
                return path != null ? new List<CutPoint>(path) : new List<CutPoint>();
            }
            List<CutPoint> outPts = new List<CutPoint>(path);
            double l0 = AcutGeometry.Dist(outPts[0], outPts[1]);
            if (l0 > 1e-9)
            {
                double ux = (outPts[1].X - outPts[0].X) / l0;
                double uy = (outPts[1].Y - outPts[0].Y) / l0;
                outPts[0] = new CutPoint(outPts[0].X - ux * ext, outPts[0].Y - uy * ext);
            }
            int last = outPts.Count - 1;
            double l1 = AcutGeometry.Dist(outPts[last - 1], outPts[last]);
            if (l1 > 1e-9)
            {
                double ux = (outPts[last].X - outPts[last - 1].X) / l1;
                double uy = (outPts[last].Y - outPts[last - 1].Y) / l1;
                outPts[last] = new CutPoint(outPts[last].X + ux * ext, outPts[last].Y + uy * ext);
            }
            return outPts;
        }

        public static List<CutPoint> ExtendPathEnds(IList<CutPoint> path)
        {
            return ExtendPathEnds(path, CurvesAndHits.TIE_EXTEND_MM);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:819-820 (_point_to_seg_dist)
        public static double PointToSegDist(CutPoint pt, CutPoint a, CutPoint b)
        {
            return AcutGeometry.PointToSegDist(pt.X, pt.Y, a, b, 1e-18);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:823-844 (_shift_ties_local)
        public static List<CutTie> ShiftTiesLocal(IList<CutTie> ties, double ox, double oy)
        {
            List<CutTie> outList = new List<CutTie>(ties.Count);
            for (int i = 0; i < ties.Count; i++)
            {
                CutTie t = ties[i];
                CutTie nt = t.Clone();
                nt.P0 = new CutPoint(t.P0.X - ox, t.P0.Y - oy);
                nt.P1 = new CutPoint(t.P1.X - ox, t.P1.Y - oy);
                nt.Bb = new CutBBox(
                    t.Bb.MinX - ox,
                    t.Bb.MinY - oy,
                    t.Bb.MaxX - ox,
                    t.Bb.MaxY - oy);
                if (t.Path != null && t.Path.Count > 0)
                {
                    List<CutPoint> sp = new List<CutPoint>(t.Path.Count);
                    for (int j = 0; j < t.Path.Count; j++)
                    {
                        sp.Add(new CutPoint(t.Path[j].X - ox, t.Path[j].Y - oy));
                    }
                    nt.Path = sp;
                }
                outList.Add(nt);
            }
            return outList;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:847-860 (_shift_plan_result)
        public static CutPlanResult ShiftPlanResult(CutPlanResult res, double ox, double oy)
        {
            if (res == null || (Math.Abs(ox) < 1e-12 && Math.Abs(oy) < 1e-12))
            {
                return res;
            }
            List<CutPiece> newPieces = new List<CutPiece>();
            if (res.Pieces != null)
            {
                for (int i = 0; i < res.Pieces.Count; i++)
                {
                    CutPiece item = res.Pieces[i];
                    List<CutPoint> shifted = new List<CutPoint>(item.Points.Count);
                    for (int j = 0; j < item.Points.Count; j++)
                    {
                        shifted.Add(new CutPoint(item.Points[j].X + ox, item.Points[j].Y + oy));
                    }
                    newPieces.Add(new CutPiece(item.Name, shifted, item.Bulges, item.Extra));
                }
            }
            res.Pieces = newPieces;
            return res;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:863-875 (_path_at)
        public static CutPoint PathAt(IList<CutPoint> path, double s)
        {
            double acc = 0.0;
            for (int k = 0; k < path.Count - 1; k++)
            {
                CutPoint p = path[k];
                CutPoint q = path[k + 1];
                double len = AcutGeometry.Dist(p, q);
                if (len < 1e-12)
                {
                    continue;
                }
                if (acc + len >= s - 1e-12)
                {
                    double t = Math.Min(1.0, Math.Max(0.0, (s - acc) / len));
                    return new CutPoint(p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y));
                }
                acc += len;
            }
            return path[path.Count - 1];
        }

        // V2 Source: src/core/cut/offset_and_paths.py:878-891 (_path_slice)
        public static List<CutPoint> PathSlice(IList<CutPoint> path, double s0, double s1)
        {
            List<CutPoint> outPts = new List<CutPoint>();
            outPts.Add(PathAt(path, s0));
            double acc = 0.0;
            for (int k = 0; k < path.Count - 1; k++)
            {
                CutPoint p = path[k];
                CutPoint q = path[k + 1];
                double len = AcutGeometry.Dist(p, q);
                if (len < 1e-12)
                {
                    continue;
                }
                acc += len;
                if (s0 + 1e-9 < acc && acc < s1 - 1e-9)
                {
                    outPts.Add(path[k + 1]);
                }
            }
            outPts.Add(PathAt(path, s1));
            return outPts;
        }
    }
}
