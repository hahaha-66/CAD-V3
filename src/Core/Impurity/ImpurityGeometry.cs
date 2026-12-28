using System;
using System.Collections.Generic;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// 1:1 port of src/impurity_cleanup_core_geometry.py plus the 4 primitive helpers
    /// it calls from src/acut_geometry.py (dist, arc_params, arc_sweep_delta, seg_bbox_exact, point_to_seg_dist).
    /// </summary>
    public static partial class ImpurityGeometry
    {
        // Overflow/underflow-safe equivalent of Python math.hypot(dx, dy)
        public static double Hypot(double dx, double dy)
        {
            double ax = Math.Abs(dx);
            double ay = Math.Abs(dy);
            if (double.IsNaN(ax) || double.IsNaN(ay))
            {
                return double.NaN;
            }
            if (double.IsInfinity(ax) || double.IsInfinity(ay))
            {
                return double.PositiveInfinity;
            }
            if (ax < ay)
            {
                double tmp = ax;
                ax = ay;
                ay = tmp;
            }
            if (ax == 0.0)
            {
                return 0.0;
            }
            double r = ay / ax;
            return ax * Math.Sqrt(1.0 + r * r);
        }

        // V2 Source: src/acut_geometry.py:11-12 (dist)
        public static double Dist(ImpurityPoint p, ImpurityPoint q)
        {
            return Hypot(p.X - q.X, p.Y - q.Y);
        }

        // V2 Source: src/acut_geometry.py:15-30 (arc_params)
        public static ImpurityArcParams ArcParams(ImpurityPoint p0, ImpurityPoint p1, double bulge)
        {
            if (Math.Abs(bulge) < 1e-14)
            {
                return null;
            }
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double chord = Hypot(dx, dy);
            if (chord < 1e-12)
            {
                return null;
            }
            double ux = dx / chord;
            double uy = dy / chord;
            double offset = chord * (1.0 - bulge * bulge) / (4.0 * bulge);
            double radius = Hypot(chord * 0.5, offset);
            double mx = (p0.X + p1.X) * 0.5;
            double my = (p0.Y + p1.Y) * 0.5;
            double cx = mx - uy * offset;
            double cy = my + ux * offset;
            double startAngle = Math.Atan2(p0.Y - cy, p0.X - cx);
            double theta = 4.0 * Math.Atan(bulge);
            return new ImpurityArcParams(cx, cy, radius, startAngle, theta);
        }

        // Python-style positive modulo: ((a % m) + m) % m
        private static double PyMod(double a, double m)
        {
            double r = a % m;
            if (r < 0.0)
            {
                r += m;
            }
            if (r >= m)
            {
                r = 0.0;
            }
            return r;
        }

        // V2 Source: src/acut_geometry.py:33-46 (arc_sweep_delta)
        public static double ArcSweepDelta(double ang, double startAngle, double sweep, double tol)
        {
            double twoPi = 2.0 * Math.PI;
            double d = sweep > 0.0
                ? PyMod(ang - startAngle, twoPi)
                : PyMod(startAngle - ang, twoPi);
            if (d > twoPi - tol)
            {
                d -= twoPi;
            }
            return d;
        }

        // V2 Source: src/acut_geometry.py:152-165 (seg_bbox_exact)
        public static ImpurityBox SegBboxExact(ImpurityPoint p0, ImpurityPoint p1, double bulge)
        {
            double xmin = p0.X < p1.X ? p0.X : p1.X;
            double xmax = p0.X > p1.X ? p0.X : p1.X;
            double ymin = p0.Y < p1.Y ? p0.Y : p1.Y;
            double ymax = p0.Y > p1.Y ? p0.Y : p1.Y;
            if (Math.Abs(bulge) >= 1e-12)
            {
                ImpurityArcParams ap = ArcParams(p0, p1, bulge);
                if (ap != null)
                {
                    double[] cardinal = new double[] { 0.0, 0.5 * Math.PI, Math.PI, 1.5 * Math.PI };
                    double absTh = Math.Abs(ap.Sweep);
                    for (int i = 0; i < 4; i++)
                    {
                        double ang = cardinal[i];
                        double d = ArcSweepDelta(ang, ap.StartAngle, ap.Sweep, 1e-9);
                        if (d >= -1e-9 && d <= absTh + 1e-9)
                        {
                            double ex = ap.CenterX + ap.Radius * Math.Cos(ang);
                            double ey = ap.CenterY + ap.Radius * Math.Sin(ang);
                            if (ex < xmin) xmin = ex;
                            if (ex > xmax) xmax = ex;
                            if (ey < ymin) ymin = ey;
                            if (ey > ymax) ymax = ey;
                        }
                    }
                }
            }
            return new ImpurityBox(xmin, ymin, xmax, ymax);
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:11-31 (_canon_etype)
        public static string CanonEtype(string raw)
        {
            string t = (raw ?? "").Trim().ToUpperInvariant();
            if (t.StartsWith("ACDB", StringComparison.Ordinal))
            {
                t = t.Substring(4);
            }
            if (t == "POLYLINE")
            {
                return "LWPOLYLINE";
            }
            if (t == "BLOCKREFERENCE")
            {
                return "INSERT";
            }
            if (t == "P")
            {
                return "LWPOLYLINE";
            }
            if (t == "C")
            {
                return "CIRCLE";
            }
            if (t == "L")
            {
                return "LINE";
            }
            if (t == "A")
            {
                return "ARC";
            }
            if (t == "T")
            {
                return "TEXT";
            }
            if (t == "M")
            {
                return "MTEXT";
            }
            return t;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:34-74 (_poly_area_and_perim)
        public static void PolyAreaAndPerim(
            IList<ImpurityPoint> pts,
            IList<double> bulges,
            bool closed,
            out double area,
            out double perim)
        {
            int n = pts == null ? 0 : pts.Count;
            if (n < 2)
            {
                area = 0.0;
                perim = 0.0;
                return;
            }
            double ox = pts[0].X;
            double oy = pts[0].Y;
            double twiceArea = 0.0;
            perim = 0.0;
            int segCount = closed ? n : (n - 1);
            int bLen = bulges == null ? 0 : bulges.Count;
            for (int i = 0; i < segCount; i++)
            {
                ImpurityPoint p0 = pts[i];
                ImpurityPoint p1 = pts[(i + 1) % n];
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                double chord = Hypot(dx, dy);
                double b = i < bLen ? bulges[i] : 0.0;
                if (Math.Abs(b) > 1e-9 && chord > 1e-12)
                {
                    double theta = 4.0 * Math.Atan(b);
                    double absTheta = Math.Abs(theta);
                    double halfSin = Math.Sin(absTheta * 0.5);
                    if (absTheta < 1e-3)
                    {
                        perim += chord * (1.0 + theta * theta / 24.0);
                        if (closed)
                        {
                            double t2 = theta * theta;
                            double segA = chord * chord * theta * (
                                1.0 / 12.0 + t2 * (1.0 / 360.0 + t2 / 10080.0));
                            twiceArea += 2.0 * segA;
                        }
                    }
                    else if (Math.Abs(halfSin) > 1e-12)
                    {
                        double radius = chord / (2.0 * halfSin);
                        perim += radius * absTheta;
                        if (closed)
                        {
                            double segA = 0.5 * radius * radius * (theta - Math.Sin(theta));
                            twiceArea += 2.0 * segA;
                        }
                    }
                    else
                    {
                        perim += chord;
                    }
                }
                else
                {
                    perim += chord;
                }
                if (closed)
                {
                    double x0 = p0.X - ox;
                    double y0 = p0.Y - oy;
                    double x1 = p1.X - ox;
                    double y1 = p1.Y - oy;
                    twiceArea += x0 * y1 - x1 * y0;
                }
            }
            area = closed ? 0.5 * Math.Abs(twiceArea) : 0.0;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:77-89 (_arc_bbox_expand)
        public static ImpurityBox ArcBboxExpand(
            ImpurityPoint p0,
            ImpurityPoint p1,
            double bulge,
            double xmin,
            double ymin,
            double xmax,
            double ymax)
        {
            if (Math.Abs(bulge) <= 1e-9)
            {
                return new ImpurityBox(xmin, ymin, xmax, ymax);
            }
            ImpurityBox sb = SegBboxExact(p0, p1, bulge);
            if (sb.MinX < xmin) xmin = sb.MinX;
            if (sb.MaxX > xmax) xmax = sb.MaxX;
            if (sb.MinY < ymin) ymin = sb.MinY;
            if (sb.MaxY > ymax) ymax = sb.MaxY;
            return new ImpurityBox(xmin, ymin, xmax, ymax);
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:92-114 (_poly_bbox)
        public static bool TryPolyBbox(
            IList<ImpurityPoint> pts,
            IList<double> bulges,
            bool closed,
            out ImpurityBox bbox)
        {
            if (pts == null || pts.Count == 0)
            {
                bbox = new ImpurityBox(0.0, 0.0, 0.0, 0.0);
                return false;
            }
            double xmin = pts[0].X;
            double xmax = xmin;
            double ymin = pts[0].Y;
            double ymax = ymin;
            int n = pts.Count;
            for (int i = 1; i < n; i++)
            {
                ImpurityPoint p = pts[i];
                if (p.X < xmin) xmin = p.X;
                if (p.X > xmax) xmax = p.X;
                if (p.Y < ymin) ymin = p.Y;
                if (p.Y > ymax) ymax = p.Y;
            }
            if (bulges != null && bulges.Count > 0)
            {
                int segCount = closed ? n : (n - 1 > 0 ? n - 1 : 0);
                int bLen = bulges.Count;
                for (int i = 0; i < segCount; i++)
                {
                    double b = i < bLen ? bulges[i] : 0.0;
                    if (Math.Abs(b) > 1e-9)
                    {
                        ImpurityBox exp = ArcBboxExpand(pts[i], pts[(i + 1) % n], b, xmin, ymin, xmax, ymax);
                        xmin = exp.MinX;
                        ymin = exp.MinY;
                        xmax = exp.MaxX;
                        ymax = exp.MaxY;
                    }
                }
            }
            bbox = new ImpurityBox(xmin, ymin, xmax, ymax);
            return true;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:116-120 (_canon_style)
        public static ImpurityStyle CanonStyle(ImpurityStyle style)
        {
            if (style.Eff == 7 && style.Tc == ImpurityConsts.PURE_WHITE_TC)
            {
                return new ImpurityStyle(7, 0);
            }
            return style;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:123-130 (_style_in)
        public static bool StyleIn(ImpurityStyle style, Dictionary<ImpurityStyle, bool> allowedStyles)
        {
            if (allowedStyles == null || allowedStyles.Count == 0)
            {
                return false;
            }
            if (allowedStyles.ContainsKey(style))
            {
                return true;
            }
            ImpurityStyle cs = CanonStyle(style);
            if (cs != style)
            {
                return allowedStyles.ContainsKey(cs);
            }
            if (cs.Eff == 7 && cs.Tc == 0)
            {
                return allowedStyles.ContainsKey(new ImpurityStyle(7, ImpurityConsts.PURE_WHITE_TC));
            }
            return false;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:133-146 (_closed_poly_dense_pts)
        public static List<ImpurityPoint> ClosedPolyDensePts(ImpurityEntity ent)
        {
            if (ent == null || ent.Pts == null)
            {
                return new List<ImpurityPoint>();
            }
            if (ent.Pts.Count < 2)
            {
                return ent.Pts;
            }
            bool hasBulge = false;
            if (ent.Bulges != null)
            {
                for (int i = 0; i < ent.Bulges.Count; i++)
                {
                    if (Math.Abs(ent.Bulges[i]) > 1e-4)
                    {
                        hasBulge = true;
                        break;
                    }
                }
            }
            if (hasBulge)
            {
                if (ent.DensePts == null)
                {
                    ent.DensePts = SampleClosedPoly(ent.Pts, ent.Bulges);
                }
                return ent.DensePts;
            }
            return ent.Pts;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:149-161 (_point_in_closed_entity)
        public static bool PointInClosedEntity(double px, double py, ImpurityEntity ent)
        {
            if (ent == null || !ent.HasBbox)
            {
                return false;
            }
            ImpurityBox bbox = ent.Bbox;
            if (px < bbox.MinX - 1e-6 || px > bbox.MaxX + 1e-6 || py < bbox.MinY - 1e-6 || py > bbox.MaxY + 1e-6)
            {
                return false;
            }
            if (ent.Etype == "CIRCLE" && ent.HasCenter && ent.Radius > 0.0)
            {
                return Hypot(px - ent.Center.X, py - ent.Center.Y) < ent.Radius - 1e-5;
            }
            List<ImpurityPoint> poly = ClosedPolyDensePts(ent);
            if (poly.Count < 3)
            {
                return false;
            }
            return PipRay(px, py, poly);
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:164-181 (_sample_closed_poly)
        public static List<ImpurityPoint> SampleClosedPoly(IList<ImpurityPoint> pts, IList<double> bulges)
        {
            List<ImpurityPoint> outPts = new List<ImpurityPoint>();
            if (pts == null || pts.Count == 0)
            {
                return outPts;
            }
            int n = pts.Count;
            int bLen = bulges == null ? 0 : bulges.Count;
            for (int i = 0; i < n; i++)
            {
                ImpurityPoint p0 = pts[i];
                ImpurityPoint p1 = pts[(i + 1) % n];
                outPts.Add(p0);
                double b = i < bLen ? bulges[i] : 0.0;
                if (Math.Abs(b) > 1e-4 && Dist(p0, p1) > 1e-9)
                {
                    ImpurityArcParams ap = ArcParams(p0, p1, b);
                    if (ap != null)
                    {
                        int steps = (int)(Math.Abs(ap.Sweep) / (Math.PI / 12.0)) + 1;
                        if (steps > 16) steps = 16;
                        if (steps < 4) steps = 4;
                        for (int s = 1; s < steps; s++)
                        {
                            double ang = ap.StartAngle + ap.Sweep * ((double)s / (double)steps);
                            outPts.Add(new ImpurityPoint(
                                ap.CenterX + ap.Radius * Math.Cos(ang),
                                ap.CenterY + ap.Radius * Math.Sin(ang)));
                        }
                    }
                }
            }
            return outPts;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:184-196 (_pip_ray)
        public static bool PipRay(double px, double py, IList<ImpurityPoint> poly)
        {
            bool inside = false;
            int n = poly == null ? 0 : poly.Count;
            if (n < 3)
            {
                return false;
            }
            double x0 = poly[n - 1].X;
            double y0 = poly[n - 1].Y;
            for (int i = 0; i < n; i++)
            {
                double x1 = poly[i].X;
                double y1 = poly[i].Y;
                if ((y1 > py) != (y0 > py))
                {
                    double xInt = x0 + (py - y0) * (x1 - x0) / (y1 - y0);
                    if (px < xInt)
                    {
                        inside = !inside;
                    }
                }
                x0 = x1;
                y0 = y1;
            }
            return inside;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:199-215 (_sample_probe_point)
        public static bool TrySampleProbePoint(ImpurityEntity ent, out ImpurityPoint probe)
        {
            if (ent == null)
            {
                probe = new ImpurityPoint(0.0, 0.0);
                return false;
            }
            if (ent.Etype == "CIRCLE" && ent.HasCenter)
            {
                probe = ent.Center;
                return true;
            }
            if (ent.Pts != null && ent.Pts.Count >= 3)
            {
                double sx = 0.0;
                double sy = 0.0;
                int n = ent.Pts.Count;
                for (int i = 0; i < n; i++)
                {
                    sx += ent.Pts[i].X;
                    sy += ent.Pts[i].Y;
                }
                double cx = sx / (double)n;
                double cy = sy / (double)n;
                if (PointInClosedEntity(cx, cy, ent))
                {
                    probe = new ImpurityPoint(cx, cy);
                    return true;
                }
                int mid = n / 2;
                probe = new ImpurityPoint(
                    (ent.Pts[0].X + ent.Pts[mid].X) * 0.5,
                    (ent.Pts[0].Y + ent.Pts[mid].Y) * 0.5);
                return true;
            }
            if (ent.Pts != null && ent.Pts.Count > 0)
            {
                probe = ent.Pts[0];
                return true;
            }
            if (ent.HasBbox)
            {
                probe = new ImpurityPoint(
                    (ent.Bbox.MinX + ent.Bbox.MaxX) * 0.5,
                    (ent.Bbox.MinY + ent.Bbox.MaxY) * 0.5);
                return true;
            }
            probe = new ImpurityPoint(0.0, 0.0);
            return false;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:218-224 (_bbox_strictly_contains)
        public static bool BboxStrictlyContains(ImpurityBox outerB, ImpurityBox innerB, double tol)
        {
            return outerB.MinX <= innerB.MinX + tol
                && outerB.MinY <= innerB.MinY + tol
                && outerB.MaxX >= innerB.MaxX - tol
                && outerB.MaxY >= innerB.MaxY - tol;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:227-231 (_bboxes_overlap)
        public static bool BboxesOverlap(ImpurityBox b1, ImpurityBox b2, double pad)
        {
            return !(b1.MaxX + pad < b2.MinX
                || b1.MinX - pad > b2.MaxX
                || b1.MaxY + pad < b2.MinY
                || b1.MinY - pad > b2.MaxY);
        }

        private sealed class SapSortItem
        {
            public ImpuritySapEntry Entry;
            public int Order;

            public SapSortItem(ImpuritySapEntry entry, int order)
            {
                Entry = entry;
                Order = order;
            }
        }

        private static int CompareSapSortItem(SapSortItem a, SapSortItem b)
        {
            if (a.Entry.X0 < b.Entry.X0) return -1;
            if (a.Entry.X0 > b.Entry.X0) return 1;
            if (a.Order < b.Order) return -1;
            if (a.Order > b.Order) return 1;
            return 0;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:234-251 (_make_sap_index)
        public static ImpuritySapIndex MakeSapIndex(
            IList<int> indices,
            IList<ImpurityBox> bboxes,
            IList<bool> validFlags)
        {
            ImpuritySapIndex sap = new ImpuritySapIndex();
            List<SapSortItem> items = new List<SapSortItem>();
            for (int i = 0; i < indices.Count; i++)
            {
                int idx = indices[i];
                if (validFlags != null && !validFlags[idx])
                {
                    continue;
                }
                ImpurityBox bb = bboxes[idx];
                items.Add(new SapSortItem(new ImpuritySapEntry(bb.MinX, bb.MaxX, bb.MinY, bb.MaxY, idx), i));
            }
            items.Sort(CompareSapSortItem);
            int n = items.Count;
            sap.Entries = new List<ImpuritySapEntry>(n);
            sap.X0s = new double[n];
            sap.X1Prefix = new double[n];
            double running = 0.0;
            bool hasRunning = false;
            for (int i = 0; i < n; i++)
            {
                ImpuritySapEntry e = items[i].Entry;
                sap.Entries.Add(e);
                sap.X0s[i] = e.X0;
                if (!hasRunning || e.X1 > running)
                {
                    running = e.X1;
                    hasRunning = true;
                }
                sap.X1Prefix[i] = running;
            }
            return sap;
        }

        private static int BisectRight(double[] a, double x)
        {
            int lo = 0;
            int hi = a.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (x < a[mid])
                {
                    hi = mid;
                }
                else
                {
                    lo = mid + 1;
                }
            }
            return lo;
        }

        private static int BisectLeft(double[] a, double x, int lo, int hi)
        {
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (a[mid] < x)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:254-268 (_query_sap_index)
        public static List<int> QuerySapIndex(ImpuritySapIndex sap, double qx0, double qy0, double qx1, double qy1)
        {
            List<int> outList = new List<int>();
            if (sap == null || sap.Entries.Count == 0)
            {
                return outList;
            }
            int hi = BisectRight(sap.X0s, qx1);
            if (hi <= 0 || sap.X1Prefix[hi - 1] < qx0)
            {
                return outList;
            }
            int lo = BisectLeft(sap.X1Prefix, qx0, 0, hi);
            for (int pos = lo; pos < hi; pos++)
            {
                ImpuritySapEntry e = sap.Entries[pos];
                if (e.X1 < qx0 || e.Y1 < qy0 || e.Y0 > qy1)
                {
                    continue;
                }
                outList.Add(e.Index);
            }
            return outList;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:280-316 (_build_bbox_grid)
        public static ImpurityBboxGrid BuildBboxGrid(
            IList<ImpurityBox> bboxes,
            IList<bool> validFlags,
            double cellSizeOpt,
            int maxItemCells)
        {
            ImpurityBboxGrid grid = new ImpurityBboxGrid();
            List<double> spans = new List<double>();
            bool autoCell = cellSizeOpt <= 0.0;
            for (int idx = 0; idx < bboxes.Count; idx++)
            {
                if (validFlags != null && !validFlags[idx])
                {
                    continue;
                }
                grid.ValidAll.Add(idx);
                if (autoCell)
                {
                    ImpurityBox bb = bboxes[idx];
                    double span = Math.Max(bb.MaxX - bb.MinX, bb.MaxY - bb.MinY);
                    if (span > 0.0)
                    {
                        spans.Add(span);
                    }
                }
            }
            double cellSize;
            if (autoCell)
            {
                if (spans.Count > 0)
                {
                    spans.Sort();
                    double med = spans[spans.Count / 2];
                    cellSize = Math.Max(20.0, Math.Min(2000.0, med));
                }
                else
                {
                    cellSize = 100.0;
                }
            }
            else
            {
                cellSize = Math.Max(1.0, cellSizeOpt);
            }
            grid.CellSize = cellSize;
            double inv = 1.0 / cellSize;
            for (int i = 0; i < grid.ValidAll.Count; i++)
            {
                int idx = grid.ValidAll[i];
                ImpurityBox bb = bboxes[idx];
                int gx0 = (int)Math.Floor(bb.MinX * inv);
                int gx1 = (int)Math.Floor(bb.MaxX * inv);
                int gy0 = (int)Math.Floor(bb.MinY * inv);
                int gy1 = (int)Math.Floor(bb.MaxY * inv);
                if ((long)(gx1 - gx0 + 1) * (long)(gy1 - gy0 + 1) > maxItemCells)
                {
                    grid.Large.Add(idx);
                    continue;
                }
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    for (int gy = gy0; gy <= gy1; gy++)
                    {
                        ImpurityGridKey key = new ImpurityGridKey(gx, gy);
                        List<int> cell;
                        if (!grid.Buckets.TryGetValue(key, out cell))
                        {
                            cell = new List<int>();
                            grid.Buckets[key] = cell;
                        }
                        cell.Add(idx);
                    }
                }
            }
            grid.LargeSap = MakeSapIndex(grid.Large, bboxes, validFlags);
            grid.AllSap = MakeSapIndex(grid.ValidAll, bboxes, validFlags);
            return grid;
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:319-354 (_query_bbox_grid)
        public static List<int> QueryBboxGrid(
            ImpurityBboxGrid gridInfo,
            ImpurityBox box,
            double pad,
            int maxQueryCells)
        {
            List<int> outList = new List<int>();
            if (gridInfo == null || gridInfo.ValidAll.Count == 0)
            {
                return outList;
            }
            double qx0 = box.MinX - pad;
            double qy0 = box.MinY - pad;
            double qx1 = box.MaxX + pad;
            double qy1 = box.MaxY + pad;
            double inv = 1.0 / gridInfo.CellSize;
            int gx0 = (int)Math.Floor(qx0 * inv);
            int gx1 = (int)Math.Floor(qx1 * inv);
            int gy0 = (int)Math.Floor(qy0 * inv);
            int gy1 = (int)Math.Floor(qy1 * inv);
            if ((long)(gx1 - gx0 + 1) * (long)(gy1 - gy0 + 1) > maxQueryCells)
            {
                if (gridInfo.AllSap != null)
                {
                    return QuerySapIndex(gridInfo.AllSap, qx0, qy0, qx1, qy1);
                }
                return new List<int>(gridInfo.ValidAll);
            }
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            List<int> largeHits = gridInfo.LargeSap != null
                ? QuerySapIndex(gridInfo.LargeSap, qx0, qy0, qx1, qy1)
                : gridInfo.Large;
            for (int i = 0; i < largeHits.Count; i++)
            {
                int idx = largeHits[i];
                seen[idx] = true;
                outList.Add(idx);
            }
            for (int gx = gx0; gx <= gx1; gx++)
            {
                for (int gy = gy0; gy <= gy1; gy++)
                {
                    List<int> cell;
                    if (!gridInfo.Buckets.TryGetValue(new ImpurityGridKey(gx, gy), out cell))
                    {
                        continue;
                    }
                    for (int i = 0; i < cell.Count; i++)
                    {
                        int idx = cell[i];
                        if (!seen.ContainsKey(idx))
                        {
                            seen[idx] = true;
                            outList.Add(idx);
                        }
                    }
                }
            }
            return outList;
        }
    }
}
