using System;
using System.Collections.Generic;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// 1:1 port of src/impurity_cleanup_core_geometry.py (part 2: arrowhead, intersection,
    /// open contour touch, and loop-chained open curve recovery).
    /// </summary>
    public static partial class ImpurityGeometry
    {
        // V2 Source: src/impurity_cleanup_core_geometry.py:357-374 (_is_acute_arrowhead)
        public static bool IsAcuteArrowhead(ImpurityEntity ent)
        {
            if (ent == null || ent.Closed || ent.Nv != 3 || ent.Pts == null || ent.Pts.Count != 3)
            {
                return false;
            }
            if (ent.MaxDim > 35.0 || ent.MaxDim < 0.5)
            {
                return false;
            }
            ImpurityPoint p0 = ent.Pts[0];
            ImpurityPoint p1 = ent.Pts[1];
            ImpurityPoint p2 = ent.Pts[2];
            double v1x = p0.X - p1.X;
            double v1y = p0.Y - p1.Y;
            double v2x = p2.X - p1.X;
            double v2y = p2.Y - p1.Y;
            double l1 = Hypot(v1x, v1y);
            double l2 = Hypot(v2x, v2y);
            if (l1 <= 0.2 || l2 <= 0.2 || l1 > 35.0 || l2 > 35.0)
            {
                return false;
            }
            double ratio = Math.Min(l1, l2) / Math.Max(l1, l2);
            if (ratio < 0.55)
            {
                return false;
            }
            double cosA = (v1x * v2x + v1y * v2y) / (l1 * l2);
            return cosA > 0.15;
        }

        // V2 Source: src/acut_geometry.py:418-430 (point_to_seg_dist)
        public static double PointToSegDist(double px, double py, ImpurityPoint p0, ImpurityPoint p1)
        {
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double l2 = dx * dx + dy * dy;
            if (l2 <= 1e-12)
            {
                return Hypot(px - p0.X, py - p0.Y);
            }
            double t = ((px - p0.X) * dx + (py - p0.Y) * dy) / l2;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            return Hypot(px - (p0.X + t * dx), py - (p0.Y + t * dy));
        }

        private static double Orient(ImpurityPoint p, ImpurityPoint q, ImpurityPoint r)
        {
            return (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        }

        private static bool OnSeg(ImpurityPoint p, ImpurityPoint q, ImpurityPoint r)
        {
            return Math.Min(p.X, r.X) - 1e-6 <= q.X && q.X <= Math.Max(p.X, r.X) + 1e-6
                && Math.Min(p.Y, r.Y) - 1e-6 <= q.Y && q.Y <= Math.Max(p.Y, r.Y) + 1e-6;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:381-413 (_segs_intersect)
        public static bool SegsIntersect(ImpurityPoint a1, ImpurityPoint a2, ImpurityPoint b1, ImpurityPoint b2)
        {
            if (Math.Max(a1.X, a2.X) < Math.Min(b1.X, b2.X) - 1e-6
                || Math.Max(b1.X, b2.X) < Math.Min(a1.X, a2.X) - 1e-6
                || Math.Max(a1.Y, a2.Y) < Math.Min(b1.Y, b2.Y) - 1e-6
                || Math.Max(b1.Y, b2.Y) < Math.Min(a1.Y, a2.Y) - 1e-6)
            {
                return false;
            }
            double o1 = Orient(a1, a2, b1);
            double o2 = Orient(a1, a2, b2);
            double o3 = Orient(b1, b2, a1);
            double o4 = Orient(b1, b2, a2);
            if (((o1 > 0.0 && o2 < 0.0) || (o1 < 0.0 && o2 > 0.0))
                && ((o3 > 0.0 && o4 < 0.0) || (o3 < 0.0 && o4 > 0.0)))
            {
                return true;
            }
            double la = Hypot(a2.X - a1.X, a2.Y - a1.Y);
            double lb = Hypot(b2.X - b1.X, b2.Y - b1.Y);
            double scaleAb = la * lb;
            double eps = scaleAb > 1e-18 ? 1e-9 * scaleAb : 1e-12 * Math.Max(1.0, Math.Max(la, lb));
            if (Math.Abs(o1) <= eps && OnSeg(a1, b1, a2)) return true;
            if (Math.Abs(o2) <= eps && OnSeg(a1, b2, a2)) return true;
            if (Math.Abs(o3) <= eps && OnSeg(b1, a1, b2)) return true;
            if (Math.Abs(o4) <= eps && OnSeg(b1, a2, b2)) return true;
            return false;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:416-431 (_open_sample_points)
        public static List<ImpurityPoint> OpenSamplePoints(ImpurityEntity ent)
        {
            List<ImpurityPoint> outPts = new List<ImpurityPoint>();
            if (ent == null)
            {
                return outPts;
            }
            if (ent.Pts != null && ent.Pts.Count >= 2)
            {
                return new List<ImpurityPoint>(ent.Pts);
            }
            if (ent.HasStartPt)
            {
                outPts.Add(ent.StartPt);
            }
            if (ent.HasEndPt)
            {
                outPts.Add(ent.EndPt);
            }
            if (outPts.Count == 0 && ent.HasBbox)
            {
                outPts.Add(new ImpurityPoint(ent.Bbox.MinX, ent.Bbox.MinY));
                outPts.Add(new ImpurityPoint(ent.Bbox.MaxX, ent.Bbox.MaxY));
            }
            return outPts;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:434-504 (_open_touches_contour_boundary)
        public static bool OpenTouchesContourBoundary(ImpurityEntity openEnt, ImpurityEntity contourEnt, double tol)
        {
            if (openEnt == null || contourEnt == null || !openEnt.HasBbox || !contourEnt.HasBbox)
            {
                return false;
            }
            ImpurityBox ob = openEnt.Bbox;
            ImpurityBox cb = contourEnt.Bbox;
            double cMinDim = contourEnt.MinDim > 0.0 ? contourEnt.MinDim : tol;
            double effTol = Math.Min(tol, Math.Max(1.0, cMinDim * 0.25));
            if (!BboxesOverlap(ob, cb, effTol))
            {
                return false;
            }
            List<ImpurityPoint> opts = OpenSamplePoints(openEnt);
            if (opts.Count == 0)
            {
                return false;
            }
            if (contourEnt.Etype == "CIRCLE")
            {
                double cx = contourEnt.Center.X;
                double cy = contourEnt.Center.Y;
                double r = contourEnt.Radius;
                bool hasIn = false;
                bool hasOut = false;
                for (int i = 0; i < opts.Count; i++)
                {
                    double d = Hypot(opts[i].X - cx, opts[i].Y - cy);
                    if (Math.Abs(d - r) <= effTol)
                    {
                        return true;
                    }
                    if (d < r) hasIn = true;
                    else hasOut = true;
                }
                if (hasIn && hasOut)
                {
                    return true;
                }
                for (int i = 0; i < opts.Count - 1; i++)
                {
                    double dSeg = PointToSegDist(cx, cy, opts[i], opts[i + 1]);
                    double d0 = Hypot(opts[i].X - cx, opts[i].Y - cy);
                    double d1 = Hypot(opts[i + 1].X - cx, opts[i + 1].Y - cy);
                    if (dSeg <= r + effTol && Math.Max(d0, d1) >= r - effTol)
                    {
                        return true;
                    }
                }
                return false;
            }
            List<ImpurityPoint> cpts = ClosedPolyDensePts(contourEnt);
            int nC = cpts.Count;
            if (nC < 2)
            {
                return true;
            }
            bool pIn = false;
            bool pOut = false;
            for (int i = 0; i < opts.Count; i++)
            {
                if (PointInClosedEntity(opts[i].X, opts[i].Y, contourEnt))
                {
                    pIn = true;
                }
                else
                {
                    pOut = true;
                }
            }
            if (pIn && pOut)
            {
                return true;
            }
            double obX0 = ob.MinX - effTol;
            double obY0 = ob.MinY - effTol;
            double obX1 = ob.MaxX + effTol;
            double obY1 = ob.MaxY + effTol;
            for (int i = 0; i < nC; i++)
            {
                ImpurityPoint c0 = cpts[i];
                ImpurityPoint c1 = cpts[(i + 1) % nC];
                double ex0 = c0.X < c1.X ? c0.X : c1.X;
                double ex1 = c0.X < c1.X ? c1.X : c0.X;
                if (ex1 < obX0 || ex0 > obX1)
                {
                    continue;
                }
                double ey0 = c0.Y < c1.Y ? c0.Y : c1.Y;
                double ey1 = c0.Y < c1.Y ? c1.Y : c0.Y;
                if (ey1 < obY0 || ey0 > obY1)
                {
                    continue;
                }
                for (int j = 0; j < opts.Count; j++)
                {
                    ImpurityPoint op = opts[j];
                    if (ex0 - effTol <= op.X && op.X <= ex1 + effTol
                        && ey0 - effTol <= op.Y && op.Y <= ey1 + effTol)
                    {
                        if (PointToSegDist(op.X, op.Y, c0, c1) <= effTol)
                        {
                            return true;
                        }
                    }
                }
                for (int j = 0; j < opts.Count - 1; j++)
                {
                    if (SegsIntersect(opts[j], opts[j + 1], c0, c1))
                    {
                        return true;
                    }
                    if (PointToSegDist(c0.X, c0.Y, opts[j], opts[j + 1]) <= effTol)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private struct LoopEdge
        {
            public int U;
            public int V;
            public ImpurityEntity Ent;

            public LoopEdge(int u, int v, ImpurityEntity ent)
            {
                U = u;
                V = v;
                Ent = ent;
            }
        }

        private struct CoreSeg
        {
            public ImpurityPoint P0;
            public ImpurityPoint P1;
            public ImpurityBox Bbox;

            public CoreSeg(ImpurityPoint p0, ImpurityPoint p1, ImpurityBox bbox)
            {
                P0 = p0;
                P1 = p1;
                Bbox = bbox;
            }
        }

        private static int UnionFind(List<int> parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        private static int GetLoopNode(
            ImpurityPoint pt,
            double cell,
            double joinTol,
            List<ImpurityPoint> nodes,
            List<int> nodeParent,
            Dictionary<ImpurityGridKey, List<int>> grid)
        {
            int gx = (int)Math.Floor(pt.X / cell);
            int gy = (int)Math.Floor(pt.Y / cell);
            double tolLim = joinTol + 1e-9;
            List<int> hits = new List<int>();
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    List<int> bucket;
                    if (!grid.TryGetValue(new ImpurityGridKey(gx + dx, gy + dy), out bucket))
                    {
                        continue;
                    }
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        int nid = bucket[i];
                        ImpurityPoint np = nodes[nid];
                        if (Hypot(pt.X - np.X, pt.Y - np.Y) <= tolLim)
                        {
                            hits.Add(nid);
                        }
                    }
                }
            }
            if (hits.Count > 0)
            {
                int root = UnionFind(nodeParent, hits[0]);
                for (int i = 1; i < hits.Count; i++)
                {
                    int ro = UnionFind(nodeParent, hits[i]);
                    if (ro != root)
                    {
                        nodeParent[ro] = root;
                    }
                }
                return root;
            }
            int newId = nodes.Count;
            nodes.Add(pt);
            nodeParent.Add(newId);
            ImpurityGridKey key = new ImpurityGridKey(gx, gy);
            List<int> list;
            if (!grid.TryGetValue(key, out list))
            {
                list = new List<int>();
                grid[key] = list;
            }
            list.Add(newId);
            return newId;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:507-693 (_find_loop_chained_open_info)
        public static ImpurityLoopInfo FindLoopChainedOpenInfo(
            IList<ImpurityEntity> openEnts,
            double minLoopDim,
            double joinTol,
            double maxLoopDim)
        {
            ImpurityLoopInfo result = new ImpurityLoopInfo();
            if (openEnts == null || openEnts.Count == 0)
            {
                return result;
            }
            double cell = Math.Max(1.0, joinTol);
            List<ImpurityPoint> nodes = new List<ImpurityPoint>();
            List<int> nodeParent = new List<int>();
            Dictionary<ImpurityGridKey, List<int>> grid = new Dictionary<ImpurityGridKey, List<int>>();
            List<LoopEdge> edges = new List<LoopEdge>();

            for (int i = 0; i < openEnts.Count; i++)
            {
                ImpurityEntity ent = openEnts[i];
                if (!ent.HasStartPt || !ent.HasEndPt)
                {
                    continue;
                }
                bool hasBulge = false;
                if (ent.Bulges != null)
                {
                    for (int bi = 0; bi < ent.Bulges.Count; bi++)
                    {
                        if (Math.Abs(ent.Bulges[bi]) > 1e-4)
                        {
                            hasBulge = true;
                            break;
                        }
                    }
                }
                if (ent.Gap <= joinTol && (ent.Nv >= 3 || hasBulge))
                {
                    if (ent.MaxDim >= minLoopDim && ent.MaxDim < maxLoopDim)
                    {
                        result.KeptHandles[ent.Handle] = true;
                        if (ent.HasBbox)
                        {
                            result.LoopBboxes.Add(ent.Bbox);
                        }
                        continue;
                    }
                }
                int u = GetLoopNode(ent.StartPt, cell, joinTol, nodes, nodeParent, grid);
                int v = GetLoopNode(ent.EndPt, cell, joinTol, nodes, nodeParent, grid);
                edges.Add(new LoopEdge(u, v, ent));
            }

            if (edges.Count == 0)
            {
                return result;
            }
            for (int i = 0; i < edges.Count; i++)
            {
                LoopEdge e = edges[i];
                e.U = UnionFind(nodeParent, e.U);
                e.V = UnionFind(nodeParent, e.V);
                edges[i] = e;
            }

            List<int> parent = new List<int>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                parent.Add(i);
            }
            for (int i = 0; i < edges.Count; i++)
            {
                int ru = UnionFind(parent, edges[i].U);
                int rv = UnionFind(parent, edges[i].V);
                if (ru != rv)
                {
                    parent[ru] = rv;
                }
            }

            Dictionary<int, Dictionary<int, bool>> compNodes = new Dictionary<int, Dictionary<int, bool>>();
            Dictionary<int, List<LoopEdge>> compEdges = new Dictionary<int, List<LoopEdge>>();
            List<int> compOrder = new List<int>();
            for (int i = 0; i < edges.Count; i++)
            {
                LoopEdge e = edges[i];
                int r = UnionFind(parent, e.U);
                Dictionary<int, bool> ns;
                if (!compNodes.TryGetValue(r, out ns))
                {
                    ns = new Dictionary<int, bool>();
                    compNodes[r] = ns;
                    compEdges[r] = new List<LoopEdge>();
                    compOrder.Add(r);
                }
                ns[e.U] = true;
                ns[e.V] = true;
                compEdges[r].Add(e);
            }

            List<CoreSeg> coreSegments = new List<CoreSeg>();
            for (int ci = 0; ci < compOrder.Count; ci++)
            {
                int r = compOrder[ci];
                List<LoopEdge> elist = compEdges[r];
                int vCnt = compNodes[r].Count;
                int eCnt = elist.Count;
                if (eCnt - vCnt + 1 < 1)
                {
                    continue;
                }
                Dictionary<int, List<int>> adj = new Dictionary<int, List<int>>();
                Dictionary<int, int> deg = new Dictionary<int, int>();
                for (int idx = 0; idx < elist.Count; idx++)
                {
                    int u = elist[idx].U;
                    int v = elist[idx].V;
                    List<int> lu;
                    if (!adj.TryGetValue(u, out lu))
                    {
                        lu = new List<int>();
                        adj[u] = lu;
                    }
                    lu.Add(idx);
                    List<int> lv;
                    if (!adj.TryGetValue(v, out lv))
                    {
                        lv = new List<int>();
                        adj[v] = lv;
                    }
                    lv.Add(idx);
                    int du;
                    deg.TryGetValue(u, out du);
                    deg[u] = du + 1;
                    int dv;
                    deg.TryGetValue(v, out dv);
                    deg[v] = dv + 1;
                }
                bool[] removed = new bool[elist.Count];
                List<int> queue = new List<int>();
                foreach (KeyValuePair<int, int> kv in deg)
                {
                    if (kv.Value == 1)
                    {
                        queue.Add(kv.Key);
                    }
                }
                while (queue.Count > 0)
                {
                    int last = queue.Count - 1;
                    int nd = queue[last];
                    queue.RemoveAt(last);
                    int d;
                    if (!deg.TryGetValue(nd, out d) || d != 1)
                    {
                        continue;
                    }
                    List<int> inc;
                    if (!adj.TryGetValue(nd, out inc))
                    {
                        continue;
                    }
                    for (int ii = 0; ii < inc.Count; ii++)
                    {
                        int idx = inc[ii];
                        if (removed[idx])
                        {
                            continue;
                        }
                        removed[idx] = true;
                        int u = elist[idx].U;
                        int v = elist[idx].V;
                        deg[u] = deg[u] - 1;
                        deg[v] = deg[v] - 1;
                        if (deg[u] == 1) queue.Add(u);
                        if (deg[v] == 1) queue.Add(v);
                    }
                }

                List<ImpurityEntity> coreEnts = new List<ImpurityEntity>();
                bool hasBx = false;
                double xmin = 0.0;
                double ymin = 0.0;
                double xmax = 0.0;
                double ymax = 0.0;
                for (int idx = 0; idx < elist.Count; idx++)
                {
                    if (removed[idx])
                    {
                        continue;
                    }
                    ImpurityEntity ce = elist[idx].Ent;
                    coreEnts.Add(ce);
                    if (ce.HasBbox)
                    {
                        if (!hasBx)
                        {
                            xmin = ce.Bbox.MinX;
                            ymin = ce.Bbox.MinY;
                            xmax = ce.Bbox.MaxX;
                            ymax = ce.Bbox.MaxY;
                            hasBx = true;
                        }
                        else
                        {
                            if (ce.Bbox.MinX < xmin) xmin = ce.Bbox.MinX;
                            if (ce.Bbox.MinY < ymin) ymin = ce.Bbox.MinY;
                            if (ce.Bbox.MaxX > xmax) xmax = ce.Bbox.MaxX;
                            if (ce.Bbox.MaxY > ymax) ymax = ce.Bbox.MaxY;
                        }
                    }
                }
                if (coreEnts.Count == 0 || !hasBx)
                {
                    continue;
                }
                double md = Math.Max(xmax - xmin, ymax - ymin);
                if (md >= minLoopDim && md < maxLoopDim)
                {
                    result.LoopBboxes.Add(new ImpurityBox(xmin, ymin, xmax, ymax));
                    for (int idx = 0; idx < coreEnts.Count; idx++)
                    {
                        ImpurityEntity ce = coreEnts[idx];
                        result.KeptHandles[ce.Handle] = true;
                        if (ce.Etype == "LINE" && ce.HasStartPt && ce.HasEndPt)
                        {
                            coreSegments.Add(new CoreSeg(ce.StartPt, ce.EndPt, ce.HasBbox
                                ? ce.Bbox
                                : new ImpurityBox(
                                    Math.Min(ce.StartPt.X, ce.EndPt.X),
                                    Math.Min(ce.StartPt.Y, ce.EndPt.Y),
                                    Math.Max(ce.StartPt.X, ce.EndPt.X),
                                    Math.Max(ce.StartPt.Y, ce.EndPt.Y))));
                        }
                        else if (ce.Etype == "LWPOLYLINE" && ce.Pts != null && ce.Pts.Count >= 2)
                        {
                            for (int si = 0; si < ce.Pts.Count - 1; si++)
                            {
                                ImpurityPoint p0 = ce.Pts[si];
                                ImpurityPoint p1 = ce.Pts[si + 1];
                                coreSegments.Add(new CoreSeg(p0, p1, new ImpurityBox(
                                    Math.Min(p0.X, p1.X),
                                    Math.Min(p0.Y, p1.Y),
                                    Math.Max(p0.X, p1.X),
                                    Math.Max(p0.Y, p1.Y))));
                            }
                        }
                    }
                }
            }

            if (coreSegments.Count > 0)
            {
                List<ImpurityBox> segBoxes = new List<ImpurityBox>(coreSegments.Count);
                for (int i = 0; i < coreSegments.Count; i++)
                {
                    segBoxes.Add(coreSegments[i].Bbox);
                }
                ImpurityBboxGrid segGrid = BuildBboxGrid(segBoxes, null, 0.0, 64);
                for (int i = 0; i < openEnts.Count; i++)
                {
                    ImpurityEntity ent = openEnts[i];
                    if (result.KeptHandles.ContainsKey(ent.Handle) || ent.Etype != "LINE")
                    {
                        continue;
                    }
                    if (!ent.HasStartPt || !ent.HasEndPt || ent.Perim < minLoopDim)
                    {
                        continue;
                    }
                    ImpurityPoint sp = ent.StartPt;
                    ImpurityPoint ep = ent.EndPt;
                    bool spHit = false;
                    List<int> spCands = QueryBboxGrid(segGrid, new ImpurityBox(sp.X, sp.Y, sp.X, sp.Y), 1.5, 256);
                    for (int ci = 0; ci < spCands.Count; ci++)
                    {
                        CoreSeg seg = coreSegments[spCands[ci]];
                        if (seg.Bbox.MinX - 1.5 <= sp.X && sp.X <= seg.Bbox.MaxX + 1.5
                            && seg.Bbox.MinY - 1.5 <= sp.Y && sp.Y <= seg.Bbox.MaxY + 1.5
                            && PointToSegDist(sp.X, sp.Y, seg.P0, seg.P1) <= 1.0)
                        {
                            spHit = true;
                            break;
                        }
                    }
                    if (!spHit)
                    {
                        continue;
                    }
                    bool epHit = false;
                    List<int> epCands = QueryBboxGrid(segGrid, new ImpurityBox(ep.X, ep.Y, ep.X, ep.Y), 1.5, 256);
                    for (int ci = 0; ci < epCands.Count; ci++)
                    {
                        CoreSeg seg = coreSegments[epCands[ci]];
                        if (seg.Bbox.MinX - 1.5 <= ep.X && ep.X <= seg.Bbox.MaxX + 1.5
                            && seg.Bbox.MinY - 1.5 <= ep.Y && ep.Y <= seg.Bbox.MaxY + 1.5
                            && PointToSegDist(ep.X, ep.Y, seg.P0, seg.P1) <= 1.0)
                        {
                            epHit = true;
                            break;
                        }
                    }
                    if (epHit)
                    {
                        result.KeptHandles[ent.Handle] = true;
                    }
                }
            }

            return result;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:696-700 (_find_loop_chained_open_handles)
        public static Dictionary<string, bool> FindLoopChainedOpenHandles(
            IList<ImpurityEntity> openEnts,
            double minLoopDim,
            double joinTol)
        {
            return FindLoopChainedOpenInfo(openEnts, minLoopDim, joinTol, 25000.0).KeptHandles;
        }
    }
}
