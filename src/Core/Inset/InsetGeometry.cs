using System;
using System.Collections.Generic;

namespace PureCS.Core.Inset
{
    /// <summary>
    /// Strict 1:1 C# 2.0 port of V2 src/autoinset_geometry.py.
    /// Zero AutoCAD dependency.
    /// </summary>
    public static class InsetGeometry
    {
        private struct HeapEntry
        {
            public double MaxX;
            public int Index;

            public HeapEntry(double maxX, int index)
            {
                MaxX = maxX;
                Index = index;
            }
        }

        private sealed class ActiveMinHeap
        {
            private readonly List<HeapEntry> _items = new List<HeapEntry>();

            public int Count
            {
                get { return _items.Count; }
            }

            public HeapEntry Peek()
            {
                return _items[0];
            }

            public void Push(double maxX, int index)
            {
                _items.Add(new HeapEntry(maxX, index));
                int child = _items.Count - 1;
                while (child > 0)
                {
                    int parent = (child - 1) >> 1;
                    if (Compare(_items[child], _items[parent]) >= 0)
                    {
                        break;
                    }
                    HeapEntry tmp = _items[child];
                    _items[child] = _items[parent];
                    _items[parent] = tmp;
                    child = parent;
                }
            }

            public HeapEntry Pop()
            {
                HeapEntry top = _items[0];
                int lastIdx = _items.Count - 1;
                HeapEntry last = _items[lastIdx];
                _items.RemoveAt(lastIdx);
                if (lastIdx > 0)
                {
                    _items[0] = last;
                    int parent = 0;
                    int count = _items.Count;
                    while (true)
                    {
                        int left = (parent << 1) + 1;
                        if (left >= count)
                        {
                            break;
                        }
                        int right = left + 1;
                        int smallest = left;
                        if (right < count && Compare(_items[right], _items[left]) < 0)
                        {
                            smallest = right;
                        }
                        if (Compare(_items[smallest], _items[parent]) >= 0)
                        {
                            break;
                        }
                        HeapEntry tmp = _items[parent];
                        _items[parent] = _items[smallest];
                        _items[smallest] = tmp;
                        parent = smallest;
                    }
                }
                return top;
            }

            private static int Compare(HeapEntry a, HeapEntry b)
            {
                int cmp = a.MaxX.CompareTo(b.MaxX);
                if (cmp != 0)
                {
                    return cmp;
                }
                return a.Index.CompareTo(b.Index);
            }
        }

        private struct AreaIndexPair
        {
            public double Area;
            public int Index;

            public AreaIndexPair(double area, int index)
            {
                Area = area;
                Index = index;
            }
        }

        private struct PieceSortEntry
        {
            public InsetPieceItem Item;
            public int Order;

            public PieceSortEntry(InsetPieceItem item, int order)
            {
                Item = item;
                Order = order;
            }
        }

        // V2 Source: src/autoinset_geometry.py:26-38 (_obj_bbox)
        public static InsetBox ObjBbox(InsetObject o)
        {
            if (o.HasBbox)
            {
                return o.Bbox;
            }
            if (o.Type == "C")
            {
                double cx = o.Cx;
                double cy = o.Cy;
                double r = o.R;
                return new InsetBox(cx - r, cy - r, cx + r, cy + r);
            }
            if (o.Points != null && o.Points.Count > 0)
            {
                double minX = o.Points[0].X;
                double minY = o.Points[0].Y;
                double maxX = minX;
                double maxY = minY;
                for (int i = 1; i < o.Points.Count; i++)
                {
                    double px = o.Points[i].X;
                    double py = o.Points[i].Y;
                    if (px < minX) minX = px;
                    if (px > maxX) maxX = px;
                    if (py < minY) minY = py;
                    if (py > maxY) maxY = py;
                }
                return new InsetBox(minX, minY, maxX, maxY);
            }
            return new InsetBox(0.0, 0.0, 0.0, 0.0);
        }

        // V2 Source: src/autoinset_geometry.py:41-59 (_is_rect_like)
        public static bool IsRectLike(InsetObject o)
        {
            if (o.Type != "P")
            {
                return false;
            }
            List<InsetPoint> pts = o.Points;
            List<double> bl = o.Bulges;
            int nPts = pts == null ? 0 : pts.Count;
            if (bl != null && bl.Count > 0)
            {
                for (int i = 0; i < bl.Count; i++)
                {
                    if (Math.Abs(bl[i]) > 0.02)
                    {
                        return false;
                    }
                }
            }
            InsetBox bb = ObjBbox(o);
            double bw = Math.Max(0.0, bb.MaxX - bb.MinX);
            double bh = Math.Max(0.0, bb.MaxY - bb.MinY);
            double boxA = bw * bh;
            if (boxA <= 0.0)
            {
                return false;
            }
            double area = o.Area;
            if (nPts == 4 && area >= 0.92 * boxA)
            {
                return true;
            }
            if (nPts <= 8 && area >= 0.96 * boxA)
            {
                return true;
            }
            return false;
        }

        // V2 Source: src/autoinset_geometry.py:62-78 (is_frame_entity)
        public static bool IsFrameEntity(InsetObject o)
        {
            if (o.Type != "P")
            {
                return false;
            }
            double area = o.Area;
            if (area < InsetConstants.FRAME_AREA)
            {
                return false;
            }
            int nPts = o.Points == null ? 0 : o.Points.Count;
            if (nPts == 4)
            {
                return true;
            }
            if (o.HasBbox)
            {
                double bw = Math.Max(0.0, o.Bbox.MaxX - o.Bbox.MinX);
                double bh = Math.Max(0.0, o.Bbox.MaxY - o.Bbox.MinY);
                if (bw * bh > 0.0 && area >= 0.98 * bw * bh && nPts <= 6)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/autoinset_geometry.py:81-83 (box_contains)
        public static bool BoxContains(InsetBox a, InsetBox b)
        {
            return (a.MinX <= b.MinX + InsetConstants.EPS_BOX &&
                    a.MinY <= b.MinY + InsetConstants.EPS_BOX &&
                    a.MaxX >= b.MaxX - InsetConstants.EPS_BOX &&
                    a.MaxY >= b.MaxY - InsetConstants.EPS_BOX);
        }

        // V2 Source: src/autoinset_geometry.py:86-117 (_precompute_contour)
        public static InsetPrecomputedContour PrecomputeContour(InsetObject o)
        {
            InsetBox bb = ObjBbox(o);
            if (o.Type == "C")
            {
                InsetPrecomputedContour preC = new InsetPrecomputedContour("C", bb);
                preC.Cx = o.Cx;
                preC.Cy = o.Cy;
                preC.R = o.R;
                return preC;
            }
            List<InsetPoint> pts = o.Points;
            List<double> bl = o.Bulges;
            int m = pts == null ? 0 : pts.Count;
            if (m < 2)
            {
                return new InsetPrecomputedContour("B", bb);
            }
            InsetPrecomputedContour preP = new InsetPrecomputedContour("P", bb);
            int blCount = bl == null ? 0 : bl.Count;
            for (int i = 0; i < m; i++)
            {
                InsetPoint p0 = pts[i];
                InsetPoint p1 = pts[(i + 1) % m];
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                double segLenSq = dx * dx + dy * dy;
                if (segLenSq <= 1.0e-18)
                {
                    continue;
                }
                double b = i < blCount ? bl[i] : 0.0;
                if (Math.Abs(b) <= 1.0e-12 || (0.5 * Math.Abs(b) * Math.Sqrt(segLenSq) < 1.0e-9))
                {
                    preP.Edges.Add(new InsetEdge(
                        p0.X, p0.Y, p1.X, p1.Y, dx, dy, segLenSq,
                        0.0, 0.0, 0.0, 0.0, 0.0));
                }
                else
                {
                    InsetArcParams ap = InsetPrimitiveMath.ArcParams(p0, p1, b);
                    if (ap == null)
                    {
                        preP.Edges.Add(new InsetEdge(
                            p0.X, p0.Y, p1.X, p1.Y, dx, dy, segLenSq,
                            0.0, 0.0, 0.0, 0.0, 0.0));
                    }
                    else
                    {
                        preP.Edges.Add(new InsetEdge(
                            p0.X, p0.Y, p1.X, p1.Y, dx, dy, segLenSq,
                            b, ap.CenterX, ap.CenterY, ap.Radius, 0.0));
                    }
                }
            }
            return preP;
        }

        // V2 Source: src/autoinset_geometry.py:120-203 (_point_winding_and_boundary)
        public static bool PointWindingAndBoundary(
            InsetPoint pt, InsetPrecomputedContour pre, double btol, out bool onBoundary)
        {
            double qx = pt.X;
            double qy = pt.Y;
            if (pre.Kind == "C")
            {
                double d = InsetPrimitiveMath.Hypot(qx - pre.Cx, qy - pre.Cy);
                onBoundary = Math.Abs(d - pre.R) <= btol;
                return d <= pre.R + btol;
            }
            if (pre.Kind == "B")
            {
                onBoundary = false;
                return (pre.Bbox.MinX <= qx && qx <= pre.Bbox.MaxX &&
                        pre.Bbox.MinY <= qy && qy <= pre.Bbox.MaxY);
            }

            InsetBox bb = pre.Bbox;
            if (qx < bb.MinX - btol || qx > bb.MaxX + btol ||
                qy < bb.MinY - btol || qy > bb.MaxY + btol)
            {
                onBoundary = false;
                return false;
            }

            int wn = 0;
            bool onBnd = false;
            double btolSq = btol * btol;
            List<InsetEdge> edges = pre.Edges;
            for (int i = 0; i < edges.Count; i++)
            {
                InsetEdge e = edges[i];
                double x0 = e.X0;
                double y0 = e.Y0;
                double x1 = e.X1;
                double y1 = e.Y1;
                double dx = e.Dx;
                double dy = e.Dy;
                double c = dx * (qy - y0) - dy * (qx - x0);
                double coordScale = Math.Max(
                    Math.Max(Math.Abs(x0), Math.Abs(y0)),
                    Math.Max(Math.Abs(qx), Math.Abs(qy)));
                double epsC = (1.0e-11 + 1.0e-14 * coordScale) * (Math.Abs(dx) + Math.Abs(dy));
                bool cPos;
                if (c > epsC)
                {
                    cPos = true;
                }
                else if (c < -epsC)
                {
                    cPos = false;
                }
                else if (dy > 0.0)
                {
                    cPos = true;
                }
                else if (dy < 0.0)
                {
                    cPos = false;
                }
                else
                {
                    cPos = dx > 0.0;
                }

                if (y0 <= qy && y1 > qy)
                {
                    if (cPos) wn += 1;
                }
                else if (y1 <= qy && y0 > qy)
                {
                    if (!cPos) wn -= 1;
                }

                double b = e.Bulge;
                if (b == 0.0)
                {
                    if (!onBnd)
                    {
                        double lx = x0 < x1 ? x0 : x1;
                        double hx = x0 < x1 ? x1 : x0;
                        double ly = y0 < y1 ? y0 : y1;
                        double hy = y0 < y1 ? y1 : y0;
                        if (lx - btol <= qx && qx <= hx + btol &&
                            ly - btol <= qy && qy <= hy + btol)
                        {
                            double t = ((qx - x0) * dx + (qy - y0) * dy) / e.SegLenSq;
                            if (t < 0.0) t = 0.0;
                            else if (t > 1.0) t = 1.0;
                            double px = x0 + t * dx;
                            double py = y0 + t * dy;
                            double pdx = qx - px;
                            double pdy = qy - py;
                            if (pdx * pdx + pdy * pdy <= btolSq)
                            {
                                onBnd = true;
                            }
                        }
                    }
                }
                else
                {
                    // Cancellation-free algebraic identity (safe for tiny bulges 1e-12..1e-7)
                    double dotEp = (qx - x0) * (qx - x1) + (qy - y0) * (qy - y1);
                    double lhs = 2.0 * b * dotEp;
                    double rhs = (1.0 - b * b) * c;
                    bool inCap = b > 0.0 ? (lhs < rhs) : (lhs > rhs);
                    if (!onBnd)
                    {
                        double band = (4.0 * Math.Abs(b) * e.R * btol) + (2.0 * Math.Abs(b) * btolSq);
                        if (Math.Abs(lhs - rhs) <= band)
                        {
                            double tolC = btol * (Math.Abs(dx) + Math.Abs(dy) + 1.0);
                            if ((b > 0.0 && c <= tolC) || (b < 0.0 && c >= -tolC))
                            {
                                onBnd = true;
                            }
                        }
                    }
                    if (inCap)
                    {
                        if (b > 0.0)
                        {
                            if (!cPos) wn += 1;
                        }
                        else
                        {
                            if (cPos) wn -= 1;
                        }
                    }
                }
            }

            onBoundary = onBnd;
            return (wn != 0) || onBnd;
        }

        // V2 Source: src/autoinset_geometry.py:206-212 (point_in)
        public static bool PointIn(InsetPoint pt, InsetObject o)
        {
            InsetPrecomputedContour pre = o.PreContour;
            if (pre == null)
            {
                pre = PrecomputeContour(o);
            }
            bool onBnd;
            return PointWindingAndBoundary(pt, pre, 1.0e-4, out onBnd);
        }

        // V2 Source: src/autoinset_geometry.py:215-236 (outline_pts)
        public static List<InsetPoint> OutlinePts(InsetObject o, int n)
        {
            List<InsetPoint> outPts = new List<InsetPoint>();
            if (o.Type == "C")
            {
                for (int k = 0; k < n; k++)
                {
                    double a = 2.0 * Math.PI * k / n;
                    outPts.Add(new InsetPoint(
                        o.Cx + o.R * Math.Cos(a),
                        o.Cy + o.R * Math.Sin(a)));
                }
                return outPts;
            }
            List<InsetPoint> v = o.Points;
            List<double> b = o.Bulges;
            if (v == null || v.Count == 0)
            {
                return outPts;
            }
            int m = v.Count;
            int blCount = b == null ? 0 : b.Count;
            for (int i = 0; i < m; i++)
            {
                outPts.Add(v[i]);
                double bi = i < blCount ? b[i] : 0.0;
                if (Math.Abs(bi) > 1e-12 && m > 1)
                {
                    outPts.Add(InsetPrimitiveMath.ArcMid(v[i], v[(i + 1) % m], bi));
                }
            }
            return outPts;
        }

        // V2 Source: src/autoinset_geometry.py:239-247 (all_inside)
        public static bool AllInside(InsetObject inner, InsetObject outer)
        {
            List<InsetPoint> pts = OutlinePts(inner, 16);
            if (pts.Count == 0)
            {
                InsetPoint cen = inner.HasCenter ? inner.Center : new InsetPoint(0.0, 0.0);
                return PointIn(cen, outer);
            }
            for (int i = 0; i < pts.Count; i++)
            {
                if (!PointIn(pts[i], outer))
                {
                    return false;
                }
            }
            return true;
        }

        private static InsetPoint EdgeTestPoint(List<InsetPoint> pts, List<double> bl, int m, int i)
        {
            InsetPoint p0 = pts[i];
            InsetPoint p1 = pts[(i + 1) % m];
            double b = (bl != null && i < bl.Count) ? bl[i] : 0.0;
            if (Math.Abs(b) > 1.0e-12)
            {
                return InsetPrimitiveMath.ArcMid(p0, p1, b);
            }
            return new InsetPoint((p0.X + p1.X) * 0.5, (p0.Y + p1.Y) * 0.5);
        }

        // V2 Source: src/autoinset_geometry.py:250-288 (_iter_inner_test_points)
        public static IEnumerable<InsetPoint> IterInnerTestPoints(InsetObject inner)
        {
            if (inner.Type == "C")
            {
                double cx = inner.Cx;
                double cy = inner.Cy;
                double r = inner.R;
                yield return new InsetPoint(cx, cy);
                yield return new InsetPoint(cx + r, cy);
                yield return new InsetPoint(cx - r, cy);
                yield return new InsetPoint(cx, cy + r);
                yield return new InsetPoint(cx, cy - r);
                yield break;
            }
            List<InsetPoint> pts = inner.Points;
            List<double> bl = inner.Bulges;
            int m = pts == null ? 0 : pts.Count;
            if (m >= 2)
            {
                int step = Math.Max(1, m / 2);
                yield return EdgeTestPoint(pts, bl, m, 0);
                if (step > 0 && step < m)
                {
                    yield return EdgeTestPoint(pts, bl, m, step);
                }
                for (int idx = 1; idx < m; idx++)
                {
                    if (idx != step)
                    {
                        yield return EdgeTestPoint(pts, bl, m, idx);
                    }
                }
                for (int idx = 0; idx < m; idx++)
                {
                    yield return pts[idx];
                }
            }
            if (inner.HasCenter)
            {
                yield return inner.Center;
            }
        }

        // V2 Source: src/autoinset_geometry.py:291-307 (_contour_contains)
        public static bool ContourContains(InsetPrecomputedContour outerPre, InsetObject inner)
        {
            bool decided = false;
            bool decidedVal = false;
            int checkedOffBnd = 0;
            foreach (InsetPoint pt in IterInnerTestPoints(inner))
            {
                bool onBnd;
                bool inside = PointWindingAndBoundary(pt, outerPre, 1.0e-4, out onBnd);
                if (onBnd)
                {
                    continue;
                }
                if (!inside)
                {
                    return false;
                }
                decided = true;
                decidedVal = true;
                checkedOffBnd += 1;
                if (checkedOffBnd >= 2)
                {
                    return true;
                }
            }
            if (decided)
            {
                return decidedVal;
            }
            return false;
        }

        // V2 Source: src/autoinset_geometry.py:310-363 (_detect_partition_frames)
        public static Dictionary<int, bool> DetectPartitionFrames(List<InsetObject> objs, int[] rawParent)
        {
            int n = objs.Count;
            Dictionary<int, bool> frameSet = new Dictionary<int, bool>();
            for (int i = 0; i < n; i++)
            {
                if (IsFrameEntity(objs[i]))
                {
                    frameSet[i] = true;
                }
            }

            List<int> ascOrder = new List<int>(n);
            for (int i = 0; i < n; i++)
            {
                ascOrder.Add(i);
            }
            ascOrder.Sort(delegate(int a, int b)
            {
                int cmp = objs[a].Area.CompareTo(objs[b].Area);
                return cmp != 0 ? cmp : a.CompareTo(b);
            });

            List<int>[] effChildren = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                effChildren[i] = new List<int>();
            }
            for (int k = 0; k < ascOrder.Count; k++)
            {
                int idx = ascOrder[k];
                int p = rawParent[idx];
                if (p >= 0)
                {
                    effChildren[p].Add(idx);
                }
            }

            for (int k = 0; k < ascOrder.Count; k++)
            {
                int j = ascOrder[k];
                InsetObject oj = objs[j];
                if (frameSet.ContainsKey(j))
                {
                    if (rawParent[j] >= 0)
                    {
                        effChildren[rawParent[j]].AddRange(effChildren[j]);
                    }
                    continue;
                }
                if (!IsRectLike(oj))
                {
                    continue;
                }
                double area = oj.Area;
                InsetBox bb = ObjBbox(oj);
                double bw = Math.Max(0.0, bb.MaxX - bb.MinX);
                double bh = Math.Max(0.0, bb.MaxY - bb.MinY);
                double span = Math.Max(bw, bh);
                if (span <= InsetConstants.FRAME_MIN_SPAN && area <= InsetConstants.PANEL_MAX_AREA)
                {
                    continue;
                }
                List<int> ckids = new List<int>();
                List<int> ej = effChildren[j];
                for (int m = 0; m < ej.Count; m++)
                {
                    int c = ej[m];
                    if (!frameSet.ContainsKey(c) && objs[c].Area > 1.0e-6)
                    {
                        ckids.Add(c);
                    }
                }
                if (ckids.Count == 0)
                {
                    continue;
                }
                double childAreaSum = 0.0;
                int partKidsCount = 0;
                for (int m = 0; m < ckids.Count; m++)
                {
                    int c = ckids[m];
                    childAreaSum += objs[c].Area;
                    InsetBox cbb = ObjBbox(objs[c]);
                    double cspan = Math.Max(cbb.MaxX - cbb.MinX, cbb.MaxY - cbb.MinY);
                    if (cspan >= InsetConstants.PART_MIN_SPAN)
                    {
                        partKidsCount += 1;
                    }
                }
                bool isPartition = false;
                if (span > InsetConstants.FRAME_MIN_SPAN && partKidsCount >= 2 && childAreaSum < 0.85 * area)
                {
                    isPartition = true;
                }
                else if (area > 2.5e7 && partKidsCount >= 1 && childAreaSum < 0.50 * area)
                {
                    isPartition = true;
                }
                else if (area > InsetConstants.PANEL_MAX_AREA && span > InsetConstants.FRAME_MIN_SPAN && partKidsCount >= 2)
                {
                    isPartition = true;
                }
                if (isPartition)
                {
                    frameSet[j] = true;
                    if (rawParent[j] >= 0)
                    {
                        effChildren[rawParent[j]].AddRange(ckids);
                    }
                }
            }
            return frameSet;
        }

        // V2 Source: src/autoinset_geometry.py:366-505 (build_pieces)
        public static List<List<InsetPieceItem>> BuildPieces(List<InsetObject> objs)
        {
            return BuildPieces(objs, null);
        }

        // V2 Source: src/autoinset_geometry.py:366-505 (build_pieces)
        public static List<List<InsetPieceItem>> BuildPieces(List<InsetObject> objs, double? ratio)
        {
            int n = objs.Count;
            if (n == 0)
            {
                return new List<List<InsetPieceItem>>();
            }

            InsetBox[] bbs = new InsetBox[n];
            double[] areas = new double[n];
            bool[] standaloneFrame = new bool[n];
            InsetPrecomputedContour[] pres = new InsetPrecomputedContour[n];
            for (int i = 0; i < n; i++)
            {
                bbs[i] = ObjBbox(objs[i]);
                areas[i] = objs[i].Area;
                standaloneFrame[i] = IsFrameEntity(objs[i]);
                if (areas[i] > 1.0e-6 && !standaloneFrame[i])
                {
                    pres[i] = PrecomputeContour(objs[i]);
                }
            }

            List<int> addOrder = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (pres[i] != null)
                {
                    addOrder.Add(i);
                }
            }
            addOrder.Sort(delegate(int a, int b)
            {
                double ka = bbs[a].MinX - InsetConstants.EPS_BOX;
                double kb = bbs[b].MinX - InsetConstants.EPS_BOX;
                int cmp = ka.CompareTo(kb);
                if (cmp != 0) return cmp;
                cmp = (-areas[a]).CompareTo(-areas[b]);
                if (cmp != 0) return cmp;
                return a.CompareTo(b);
            });

            List<int> queryOrder = new List<int>(n);
            for (int i = 0; i < n; i++)
            {
                queryOrder.Add(i);
            }
            queryOrder.Sort(delegate(int a, int b)
            {
                int cmp = bbs[a].MinX.CompareTo(bbs[b].MinX);
                if (cmp != 0) return cmp;
                cmp = (-areas[a]).CompareTo(-areas[b]);
                if (cmp != 0) return cmp;
                return a.CompareTo(b);
            });

            double bucketH;
            if (addOrder.Count > 0)
            {
                List<double> heights = new List<double>(addOrder.Count);
                for (int k = 0; k < addOrder.Count; k++)
                {
                    int idx = addOrder[k];
                    heights.Add(Math.Max(0.0, bbs[idx].MaxY - bbs[idx].MinY));
                }
                heights.Sort();
                bucketH = heights[heights.Count / 2];
                if (bucketH < 1.0)
                {
                    bucketH = 1.0;
                }
            }
            else
            {
                bucketH = 100.0;
            }
            double invBucketH = 1.0 / bucketH;

            ActiveMinHeap activeHeap = new ActiveMinHeap();
            Dictionary<int, Dictionary<int, bool>> yBuckets = new Dictionary<int, Dictionary<int, bool>>();
            Dictionary<int, bool> largeActive = new Dictionary<int, bool>();
            Dictionary<int, int[]> bucketSpan = new Dictionary<int, int[]>();
            int addPtr = 0;
            int mAdd = addOrder.Count;
            int[] rawParent = new int[n];
            for (int i = 0; i < n; i++)
            {
                rawParent[i] = -1;
            }

            for (int qi = 0; qi < queryOrder.Count; qi++)
            {
                int i = queryOrder[qi];
                if (areas[i] <= 1.0e-6 || standaloneFrame[i])
                {
                    continue;
                }
                InsetBox bi = bbs[i];
                double ai = areas[i];
                double qx = bi.MinX;
                while (addPtr < mAdd && bbs[addOrder[addPtr]].MinX - InsetConstants.EPS_BOX <= qx)
                {
                    int jAdd = addOrder[addPtr];
                    InsetBox bj = bbs[jAdd];
                    int b0 = (int)Math.Floor((bj.MinY - InsetConstants.EPS_BOX) * invBucketH);
                    int b1 = (int)Math.Floor((bj.MaxY + InsetConstants.EPS_BOX) * invBucketH);
                    if (b1 - b0 > 4)
                    {
                        largeActive[jAdd] = true;
                        bucketSpan[jAdd] = null;
                    }
                    else
                    {
                        bucketSpan[jAdd] = new int[] { b0, b1 };
                        for (int b = b0; b <= b1; b++)
                        {
                            Dictionary<int, bool> bk;
                            if (!yBuckets.TryGetValue(b, out bk))
                            {
                                bk = new Dictionary<int, bool>();
                                yBuckets[b] = bk;
                            }
                            bk[jAdd] = true;
                        }
                    }
                    activeHeap.Push(bj.MaxX, jAdd);
                    addPtr += 1;
                }
                while (activeHeap.Count > 0 && activeHeap.Peek().MaxX < qx - InsetConstants.EPS_BOX)
                {
                    HeapEntry rem = activeHeap.Pop();
                    int jRem = rem.Index;
                    int[] span;
                    if (bucketSpan.TryGetValue(jRem, out span))
                    {
                        bucketSpan.Remove(jRem);
                        if (span == null)
                        {
                            largeActive.Remove(jRem);
                        }
                        else
                        {
                            for (int b = span[0]; b <= span[1]; b++)
                            {
                                Dictionary<int, bool> bk;
                                if (yBuckets.TryGetValue(b, out bk))
                                {
                                    bk.Remove(jRem);
                                    if (bk.Count == 0)
                                    {
                                        yBuckets.Remove(b);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        largeActive.Remove(jRem);
                    }
                }

                int qb = (int)Math.Floor(bi.MinY * invBucketH);
                List<AreaIndexPair> cands = new List<AreaIndexPair>();
                Dictionary<int, bool> qBucket;
                if (yBuckets.TryGetValue(qb, out qBucket))
                {
                    foreach (int j in qBucket.Keys)
                    {
                        if (j == i) continue;
                        double aj = areas[j];
                        if (aj <= ai) continue;
                        if (ratio.HasValue && aj > ai * ratio.Value) continue;
                        if (!BoxContains(bbs[j], bi)) continue;
                        cands.Add(new AreaIndexPair(aj, j));
                    }
                }
                if (largeActive.Count > 0)
                {
                    foreach (int j in largeActive.Keys)
                    {
                        if (j == i) continue;
                        double aj = areas[j];
                        if (aj <= ai) continue;
                        if (ratio.HasValue && aj > ai * ratio.Value) continue;
                        if (!BoxContains(bbs[j], bi)) continue;
                        cands.Add(new AreaIndexPair(aj, j));
                    }
                }
                if (cands.Count == 0)
                {
                    continue;
                }
                cands.Sort(delegate(AreaIndexPair a, AreaIndexPair b)
                {
                    int cmp = a.Area.CompareTo(b.Area);
                    return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
                });
                for (int ci = 0; ci < cands.Count; ci++)
                {
                    int j = cands[ci].Index;
                    if (ContourContains(pres[j], objs[i]))
                    {
                        rawParent[i] = j;
                        break;
                    }
                }
            }

            Dictionary<int, bool> frameSet = DetectPartitionFrames(objs, rawParent);
            for (int idx = 0; idx < n; idx++)
            {
                objs[idx].IsFrame = frameSet.ContainsKey(idx);
            }

            int[] parent = new int[n];
            for (int i = 0; i < n; i++)
            {
                if (frameSet.ContainsKey(i))
                {
                    parent[i] = -1;
                    continue;
                }
                int p = rawParent[i];
                while (p >= 0 && frameSet.ContainsKey(p))
                {
                    p = rawParent[p];
                }
                parent[i] = p;
            }

            List<int>[] kids = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                kids[i] = new List<int>();
            }
            List<int> roots = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (parent[i] < 0)
                {
                    roots.Add(i);
                }
                else
                {
                    kids[parent[i]].Add(i);
                }
            }
            roots.Sort(delegate(int a, int b)
            {
                int cmp = (-areas[a]).CompareTo(-areas[b]);
                return cmp != 0 ? cmp : a.CompareTo(b);
            });

            List<List<InsetPieceItem>> pieces = new List<List<InsetPieceItem>>();
            for (int ri = 0; ri < roots.Count; ri++)
            {
                int r = roots[ri];
                Stack<InsetPieceItem> stack = new Stack<InsetPieceItem>();
                stack.Push(new InsetPieceItem(r, 0));
                List<PieceSortEntry> entries = new List<PieceSortEntry>();
                int order = 0;
                while (stack.Count > 0)
                {
                    InsetPieceItem cur = stack.Pop();
                    entries.Add(new PieceSortEntry(cur, order));
                    order += 1;
                    List<int> ck = kids[cur.Index];
                    for (int ci = 0; ci < ck.Count; ci++)
                    {
                        stack.Push(new InsetPieceItem(ck[ci], cur.Level + 1));
                    }
                }
                entries.Sort(delegate(PieceSortEntry a, PieceSortEntry b)
                {
                    int cmp = (-areas[a.Item.Index]).CompareTo(-areas[b.Item.Index]);
                    if (cmp != 0) return cmp;
                    cmp = a.Item.Level.CompareTo(b.Item.Level);
                    if (cmp != 0) return cmp;
                    return a.Order.CompareTo(b.Order);
                });
                List<InsetPieceItem> items = new List<InsetPieceItem>(entries.Count);
                for (int ei = 0; ei < entries.Count; ei++)
                {
                    items.Add(entries[ei].Item);
                }
                pieces.Add(items);
            }
            return pieces;
        }
    }
}
