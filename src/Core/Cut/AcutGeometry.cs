using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Cut
{
    public static class AcutGeometry
    {
        // V2 Source: src/acut_geometry.py:8-8 (CLOSED_AREA_TOL)
        public const double CLOSED_AREA_TOL = 1e-6;

        public static double Hypot(double dx, double dy)
        {
            if (double.IsNaN(dx) || double.IsNaN(dy))
            {
                return double.NaN;
            }
            if (double.IsInfinity(dx) || double.IsInfinity(dy))
            {
                return double.PositiveInfinity;
            }
            double ax = Math.Abs(dx);
            double ay = Math.Abs(dy);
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

        public static double PosMod(double a, double m)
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

        public static int PosModInt(int a, int m)
        {
            int r = a % m;
            return r < 0 ? r + m : r;
        }

        public static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        // V2 Source: src/acut_geometry.py:11-12 (dist)
        public static double Dist(CutPoint p, CutPoint q)
        {
            return Hypot(p.X - q.X, p.Y - q.Y);
        }

        // V2 Source: src/acut_geometry.py:15-30 (arc_params)
        public static CutArcParams ArcParams(CutPoint p0, CutPoint p1, double bulge)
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
            CutPoint center = new CutPoint(mx - uy * offset, my + ux * offset);
            double startAngle = Math.Atan2(p0.Y - center.Y, p0.X - center.X);
            double theta = 4.0 * Math.Atan(bulge);
            return new CutArcParams(center, radius, startAngle, theta);
        }

        // V2 Source: src/acut_geometry.py:33-47 (arc_sweep_delta)
        public static double ArcSweepDelta(double ang, double startAngle, double sweep, double tol)
        {
            double twoPi = 2.0 * Math.PI;
            double d;
            if (sweep > 0.0)
            {
                d = PosMod(ang - startAngle, twoPi);
            }
            else
            {
                d = PosMod(startAngle - ang, twoPi);
            }
            if (d > twoPi - tol)
            {
                d -= twoPi;
            }
            return d;
        }

        public static double ArcSweepDelta(double ang, double startAngle, double sweep)
        {
            return ArcSweepDelta(ang, startAngle, sweep, 1e-9);
        }

        // V2 Source: src/acut_geometry.py:49-50 (area_exact)
        public static double AreaExact(IList<CutPoint> points, IList<double> bulges)
        {
            return Math.Abs(SignedArea(points, bulges));
        }

        // V2 Source: src/acut_geometry.py:53-74 (closed_has_area)
        public static bool ClosedHasArea(IList<CutPoint> points, IList<double> bulges, double tol)
        {
            if (points == null || points.Count < 2)
            {
                return false;
            }
            int count = points.Count;
            double[] bul = new double[count];
            if (bulges != null)
            {
                int copy = bulges.Count < count ? bulges.Count : count;
                for (int i = 0; i < copy; i++)
                {
                    bul[i] = bulges[i];
                }
            }
            return AreaExact(points, bul) > tol;
        }

        public static bool ClosedHasArea(IList<CutPoint> points, IList<double> bulges)
        {
            return ClosedHasArea(points, bulges, CLOSED_AREA_TOL);
        }

        // V2 Source: src/acut_geometry.py:77-113 (signed_area)
        public static double SignedArea(IList<CutPoint> points, IList<double> bulges)
        {
            int count = points != null ? points.Count : 0;
            if (count < 2)
            {
                return 0.0;
            }
            if (bulges == null || bulges.Count != count)
            {
                throw new ArgumentException("bulges must contain one value per vertex");
            }

            double originX = points[0].X;
            double originY = points[0].Y;
            double twiceArea = 0.0;
            for (int i = 0; i < count; i++)
            {
                CutPoint point = points[i];
                CutPoint nextPoint = points[(i + 1) % count];
                double x0 = point.X - originX;
                double y0 = point.Y - originY;
                double x1 = nextPoint.X - originX;
                double y1 = nextPoint.Y - originY;
                twiceArea += x0 * y1 - x1 * y0;

                double bulge = bulges[i];
                if (Math.Abs(bulge) <= 1e-12)
                {
                    continue;
                }
                double chord = Dist(point, nextPoint);
                if (chord <= 1e-12)
                {
                    continue;
                }
                double theta = 4.0 * Math.Atan(bulge);
                double absTheta = Math.Abs(theta);
                double segmentArea;
                if (absTheta < 1e-3)
                {
                    double theta2 = theta * theta;
                    double ratio = theta * (1.0 / 12.0 + theta2 *
                        (1.0 / 360.0 + theta2 / 10080.0));
                    segmentArea = chord * chord * ratio;
                }
                else
                {
                    double halfSine = Math.Sin(theta / 2.0);
                    if (Math.Abs(halfSine) <= 1e-15)
                    {
                        continue;
                    }
                    double radius = chord / (2.0 * halfSine);
                    segmentArea = 0.5 * radius * radius * (theta - Math.Sin(theta));
                }
                twiceArea += 2.0 * segmentArea;
            }
            return 0.5 * twiceArea;
        }

        // V2 Source: src/acut_geometry.py:116-141 (arc_point_at)
        public static CutPoint ArcPointAt(CutPoint p0, CutPoint p1, double bulge, double t)
        {
            if (t <= 0.0)
            {
                return new CutPoint(p0.X, p0.Y);
            }
            if (t >= 1.0)
            {
                return new CutPoint(p1.X, p1.Y);
            }
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            if (Math.Abs(bulge) < 1e-12)
            {
                return new CutPoint(p0.X + t * dx, p0.Y + t * dy);
            }
            if (Math.Abs(bulge) < 1e-5)
            {
                double chord = Hypot(dx, dy);
                if (chord < 1e-12)
                {
                    return new CutPoint(p0.X, p0.Y);
                }
                double theta = 4.0 * Math.Atan(bulge);
                double den = Math.Sin(0.5 * theta);
                if (Math.Abs(den) <= 1e-15)
                {
                    return new CutPoint(p0.X + t * dx, p0.Y + t * dy);
                }
                double k = (Math.Sin(0.5 * t * theta) * Math.Sin(0.5 * (1.0 - t) * theta)) / den;
                return new CutPoint(p0.X + t * dx + k * dy, p0.Y + t * dy - k * dx);
            }
            CutArcParams ap = ArcParams(p0, p1, bulge);
            if (ap == null)
            {
                return new CutPoint(p0.X + t * dx, p0.Y + t * dy);
            }
            double ang = ap.StartAngle + ap.Sweep * t;
            return new CutPoint(
                ap.Center.X + ap.Radius * Math.Cos(ang),
                ap.Center.Y + ap.Radius * Math.Sin(ang));
        }

        // V2 Source: src/acut_geometry.py:144-149 (arc_sub_bulge)
        public static double ArcSubBulge(double bulge, double t0, double t1)
        {
            double dt = t1 - t0;
            if (Math.Abs(bulge) < 1e-14 || Math.Abs(dt) < 1e-14)
            {
                return 0.0;
            }
            return Math.Tan(Math.Atan(bulge) * dt);
        }

        // V2 Source: src/acut_geometry.py:152-165 (seg_bbox_exact)
        public static CutBBox SegBboxExact(CutPoint p0, CutPoint p1, double bulge)
        {
            double minX = p0.X < p1.X ? p0.X : p1.X;
            double maxX = p0.X > p1.X ? p0.X : p1.X;
            double minY = p0.Y < p1.Y ? p0.Y : p1.Y;
            double maxY = p0.Y > p1.Y ? p0.Y : p1.Y;
            if (Math.Abs(bulge) >= 1e-12)
            {
                CutArcParams ap = ArcParams(p0, p1, bulge);
                if (ap != null)
                {
                    double absTh = Math.Abs(ap.Sweep);
                    double[] cardinals = new double[] { 0.0, 0.5 * Math.PI, Math.PI, 1.5 * Math.PI };
                    for (int i = 0; i < cardinals.Length; i++)
                    {
                        double ang = cardinals[i];
                        double d = ArcSweepDelta(ang, ap.StartAngle, ap.Sweep, 1e-9);
                        if (-1e-9 <= d && d <= absTh + 1e-9)
                        {
                            double x = ap.Center.X + ap.Radius * Math.Cos(ang);
                            double y = ap.Center.Y + ap.Radius * Math.Sin(ang);
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
            }
            return new CutBBox(minX, minY, maxX, maxY);
        }

        public static CutBBox SegBboxExact(CutPoint p0, CutPoint p1)
        {
            return SegBboxExact(p0, p1, 0.0);
        }

        private static int CompareHitByT(CutHit a, CutHit b)
        {
            return a.T.CompareTo(b.T);
        }

        // V2 Source: src/acut_geometry.py:168-217 (seg_seg_hits)
        public static List<CutHit> SegSegHits(CutPoint a0, CutPoint a1, CutPoint b0, CutPoint b1, double tol)
        {
            double rx = a1.X - a0.X;
            double ry = a1.Y - a0.Y;
            double sx = b1.X - b0.X;
            double sy = b1.Y - b0.Y;
            double la2 = rx * rx + ry * ry;
            double lb2 = sx * sx + sy * sy;
            if (la2 < 1e-18 || lb2 < 1e-18)
            {
                return new List<CutHit>();
            }
            double den = rx * sy - ry * sx;
            double la = Math.Sqrt(la2);
            double lb = Math.Sqrt(lb2);
            double tTolA = Math.Max(tol, 1e-6 / Math.Max(la, 1.0));
            double tTolB = Math.Max(tol, 1e-6 / Math.Max(lb, 1.0));
            if (Math.Abs(den) > 1e-12 * Math.Sqrt(la2 * lb2))
            {
                double dx = b0.X - a0.X;
                double dy = b0.Y - a0.Y;
                double ta = (dx * sy - dy * sx) / den;
                double ub = (dx * ry - dy * rx) / den;
                if (-tTolA <= ta && ta <= 1.0 + tTolA && -tTolB <= ub && ub <= 1.0 + tTolB)
                {
                    double taC = Math.Max(0.0, Math.Min(1.0, ta));
                    double ubC = Math.Max(0.0, Math.Min(1.0, ub));
                    CutPoint pt = new CutPoint(a0.X + taC * rx, a0.Y + taC * ry);
                    List<CutHit> single = new List<CutHit>(1);
                    single.Add(new CutHit(taC, ubC, pt));
                    return single;
                }
                return new List<CutHit>();
            }

            // Parallel segments: check perpendicular distance for collinear touch/overlap
            double perp = Math.Abs((b0.X - a0.X) * (-ry) + (b0.Y - a0.Y) * rx) / la;
            if (perp > 1e-5)
            {
                return new List<CutHit>();
            }
            List<CutHit> cands = new List<CutHit>(4);
            CutPoint[] bPts = new CutPoint[] { b0, b1 };
            double[] bUs = new double[] { 0.0, 1.0 };
            for (int i = 0; i < 2; i++)
            {
                CutPoint ptB = bPts[i];
                double taVal = ((ptB.X - a0.X) * rx + (ptB.Y - a0.Y) * ry) / la2;
                if (-tTolA <= taVal && taVal <= 1.0 + tTolA)
                {
                    double taC = Math.Max(0.0, Math.Min(1.0, taVal));
                    cands.Add(new CutHit(taC, bUs[i], new CutPoint(a0.X + taC * rx, a0.Y + taC * ry)));
                }
            }
            CutPoint[] aPts = new CutPoint[] { a0, a1 };
            double[] aTs = new double[] { 0.0, 1.0 };
            for (int i = 0; i < 2; i++)
            {
                CutPoint ptA = aPts[i];
                double ubVal = ((ptA.X - b0.X) * sx + (ptA.Y - b0.Y) * sy) / lb2;
                if (-tTolB <= ubVal && ubVal <= 1.0 + tTolB)
                {
                    double ubC = Math.Max(0.0, Math.Min(1.0, ubVal));
                    cands.Add(new CutHit(aTs[i], ubC, new CutPoint(a0.X + aTs[i] * rx, a0.Y + aTs[i] * ry)));
                }
            }
            cands.Sort(CompareHitByT);
            List<CutHit> outList = new List<CutHit>();
            for (int i = 0; i < cands.Count; i++)
            {
                CutHit item = cands[i];
                if (outList.Count > 0 && Dist(item.Point, outList[outList.Count - 1].Point) <= 1e-6)
                {
                    continue;
                }
                outList.Add(item);
            }
            return outList;
        }

        public static List<CutHit> SegSegHits(CutPoint a0, CutPoint a1, CutPoint b0, CutPoint b1)
        {
            return SegSegHits(a0, a1, b0, b1, 1e-7);
        }

        // V2 Source: src/acut_geometry.py:220-283 (line_arc_hits)
        public static List<CutHit> LineArcHits(
            CutPoint p0,
            CutPoint p1,
            CutPoint a0,
            CutPoint a1,
            double bulge,
            double tol)
        {
            if (Math.Abs(bulge) < 1e-12)
            {
                return SegSegHits(p0, p1, a0, a1, tol);
            }
            CutArcParams ap = ArcParams(a0, a1, bulge);
            if (ap == null)
            {
                return SegSegHits(p0, p1, a0, a1, tol);
            }
            double cx = ap.Center.X;
            double cy = ap.Center.Y;
            double r = ap.Radius;
            double ang0 = ap.StartAngle;
            double th = ap.Sweep;
            double absTh = Math.Abs(th);
            if (r < 1e-12 || absTh < 1e-14)
            {
                return SegSegHits(p0, p1, a0, a1, tol);
            }
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double A = dx * dx + dy * dy;
            if (A < 1e-18)
            {
                return new List<CutHit>();
            }
            double lineLen = Math.Sqrt(A);
            double tTol = Math.Max(tol, 1e-6 / Math.Max(lineLen, 1.0));
            double angTol = Math.Max(1e-12, Math.Min(1e-5, Math.Max(tol * absTh, 1e-6 / Math.Max(r, 1e-9))));

            double ux = p0.X - a0.X;
            double uy = p0.Y - a0.Y;
            double rx = a0.X - cx;
            double ry = a0.Y - cy;
            double fx = ux + rx;
            double fy = uy + ry;
            double Bq = 2.0 * (fx * dx + fy * dy);
            double C = (ux * ux + uy * uy) + 2.0 * (ux * rx + uy * ry);
            double disc = Bq * Bq - 4.0 * A * C;
            double[] rawTs;
            if (disc < 0.0)
            {
                double miss = -disc / (8.0 * A * Math.Max(r, 1e-9));
                if (miss > 1e-6)
                {
                    return new List<CutHit>();
                }
                rawTs = new double[] { -Bq / (2.0 * A) };
            }
            else
            {
                double sq = Math.Sqrt(disc);
                if (sq / lineLen <= 1e-4)
                {
                    rawTs = new double[] { -Bq / (2.0 * A) };
                }
                else
                {
                    rawTs = new double[] { (-Bq - sq) / (2.0 * A), (-Bq + sq) / (2.0 * A) };
                }
            }

            List<CutHit> outList = new List<CutHit>(2);
            for (int i = 0; i < rawTs.Length; i++)
            {
                double t = rawTs[i];
                if (-tTol <= t && t <= 1.0 + tTol)
                {
                    double tc = Math.Max(0.0, Math.Min(1.0, t));
                    double px = p0.X + tc * dx;
                    double py = p0.Y + tc * dy;
                    double ang = Math.Atan2(py - cy, px - cx);
                    double da = ArcSweepDelta(ang, ang0, th, angTol);
                    if (-angTol <= da && da <= absTh + angTol)
                    {
                        double uc = Math.Max(0.0, Math.Min(1.0, da / absTh));
                        CutPoint ptExact = ArcPointAt(a0, a1, bulge, uc);
                        CutPoint ptCand = new CutPoint(px, py);
                        if (0.0 < tc && tc < 1.0 && Dist(ptCand, ptExact) <= 1e-4)
                        {
                            px = ptExact.X;
                            py = ptExact.Y;
                        }
                        outList.Add(new CutHit(tc, uc, new CutPoint(px, py)));
                    }
                }
            }
            outList.Sort(CompareHitByT);
            List<CutHit> dedup = new List<CutHit>(outList.Count);
            for (int i = 0; i < outList.Count; i++)
            {
                CutHit item = outList[i];
                if (dedup.Count > 0 && Dist(item.Point, dedup[dedup.Count - 1].Point) <= 1e-5)
                {
                    continue;
                }
                dedup.Add(item);
            }
            return dedup;
        }

        public static List<CutHit> LineArcHits(
            CutPoint p0,
            CutPoint p1,
            CutPoint a0,
            CutPoint a1,
            double bulge)
        {
            return LineArcHits(p0, p1, a0, a1, bulge, 1e-7);
        }

        // V2 Source: src/acut_geometry.py:286-395 (arc_arc_hits)
        public static List<CutHit> ArcArcHits(
            CutPoint a0,
            CutPoint a1,
            double bulA,
            CutPoint b0,
            CutPoint b1,
            double bulB,
            double tol)
        {
            bool aIsArc = Math.Abs(bulA) >= 1e-12;
            bool bIsArc = Math.Abs(bulB) >= 1e-12;
            if (!aIsArc && !bIsArc)
            {
                return SegSegHits(a0, a1, b0, b1, tol);
            }
            if (!aIsArc && bIsArc)
            {
                return LineArcHits(a0, a1, b0, b1, bulB, tol);
            }
            if (aIsArc && !bIsArc)
            {
                List<CutHit> swapped = LineArcHits(b0, b1, a0, a1, bulA, tol);
                List<CutHit> res = new List<CutHit>(swapped.Count);
                for (int i = 0; i < swapped.Count; i++)
                {
                    res.Add(new CutHit(swapped[i].U, swapped[i].T, swapped[i].Point));
                }
                res.Sort(CompareHitByT);
                return res;
            }

            CutArcParams apA = ArcParams(a0, a1, bulA);
            CutArcParams apB = ArcParams(b0, b1, bulB);
            if (apA == null || apB == null)
            {
                return SegSegHits(a0, a1, b0, b1, tol);
            }
            double cx1 = apA.Center.X;
            double cy1 = apA.Center.Y;
            double r1 = apA.Radius;
            double ang1 = apA.StartAngle;
            double th1 = apA.Sweep;
            double cx2 = apB.Center.X;
            double cy2 = apB.Center.Y;
            double r2 = apB.Radius;
            double ang2 = apB.StartAngle;
            double th2 = apB.Sweep;
            double absTh1 = Math.Abs(th1);
            double absTh2 = Math.Abs(th2);
            if (r1 < 1e-12 || r2 < 1e-12 || absTh1 < 1e-14 || absTh2 < 1e-14)
            {
                return new List<CutHit>();
            }

            double angTol1 = Math.Max(1e-12, Math.Min(1e-5, Math.Max(tol * absTh1, 1e-6 / Math.Max(r1, 1e-9))));
            double angTol2 = Math.Max(1e-12, Math.Min(1e-5, Math.Max(tol * absTh2, 1e-6 / Math.Max(r2, 1e-9))));
            double dx = cx2 - cx1;
            double dy = cy2 - cy1;
            double d = Hypot(dx, dy);

            double cocircDTol = Math.Max(1e-6, 1e-8 * Math.Max(r1, r2));
            if (d <= cocircDTol)
            {
                double e0 = Math.Abs(Hypot(b0.X - cx1, b0.Y - cy1) - r1);
                double e1 = Math.Abs(Hypot(b1.X - cx1, b1.Y - cy1) - r1);
                double e2 = Math.Abs(Hypot(a0.X - cx2, a0.Y - cy2) - r2);
                double e3 = Math.Abs(Hypot(a1.X - cx2, a1.Y - cy2) - r2);
                double epErr = Math.Max(Math.Max(e0, e1), Math.Max(e2, e3));
                if (epErr <= 1e-5 || (d <= 1e-6 && Math.Abs(r1 - r2) <= 1e-5))
                {
                    List<CutHit> cands = new List<CutHit>(4);
                    CutPoint[] bPts = new CutPoint[] { b0, b1 };
                    double[] bUs = new double[] { 0.0, 1.0 };
                    for (int i = 0; i < 2; i++)
                    {
                        CutPoint ptB = bPts[i];
                        double da = ArcSweepDelta(Math.Atan2(ptB.Y - cy1, ptB.X - cx1), ang1, th1, angTol1);
                        if (-angTol1 <= da && da <= absTh1 + angTol1)
                        {
                            double taC = Math.Max(0.0, Math.Min(1.0, da / absTh1));
                            cands.Add(new CutHit(taC, bUs[i], ArcPointAt(a0, a1, bulA, taC)));
                        }
                    }
                    CutPoint[] aPts = new CutPoint[] { a0, a1 };
                    double[] aTs = new double[] { 0.0, 1.0 };
                    for (int i = 0; i < 2; i++)
                    {
                        CutPoint ptA = aPts[i];
                        double db = ArcSweepDelta(Math.Atan2(ptA.Y - cy2, ptA.X - cx2), ang2, th2, angTol2);
                        if (-angTol2 <= db && db <= absTh2 + angTol2)
                        {
                            double ubC = Math.Max(0.0, Math.Min(1.0, db / absTh2));
                            cands.Add(new CutHit(aTs[i], ubC, ptA));
                        }
                    }
                    cands.Sort(CompareHitByT);
                    List<CutHit> cocircOut = new List<CutHit>();
                    for (int i = 0; i < cands.Count; i++)
                    {
                        CutHit item = cands[i];
                        if (cocircOut.Count > 0 && Dist(item.Point, cocircOut[cocircOut.Count - 1].Point) <= 1e-5)
                        {
                            continue;
                        }
                        cocircOut.Add(item);
                    }
                    return cocircOut;
                }
                if (d <= 1e-6)
                {
                    return new List<CutHit>();
                }
            }

            if (d - (r1 + r2) > 1e-6 || Math.Abs(r1 - r2) - d > 1e-6)
            {
                return new List<CutHit>();
            }

            double ux = dx / d;
            double uy = dy / d;
            double nx = -uy;
            double ny = ux;
            double aDist = ((r1 - r2) * (r1 + r2) + d * d) / (2.0 * d);
            double h2 = (r1 - Math.Abs(aDist)) * (r1 + Math.Abs(aDist));
            double mx = cx1 + aDist * ux;
            double my = cy1 + aDist * uy;
            CutPoint[] ptsCand;
            if (h2 <= 0.0)
            {
                ptsCand = new CutPoint[] { new CutPoint(mx, my) };
            }
            else
            {
                double h = Math.Sqrt(h2);
                if (2.0 * h <= 1e-4)
                {
                    ptsCand = new CutPoint[] { new CutPoint(mx, my) };
                }
                else
                {
                    ptsCand = new CutPoint[]
                    {
                        new CutPoint(mx + h * nx, my + h * ny),
                        new CutPoint(mx - h * nx, my - h * ny)
                    };
                }
            }

            List<CutHit> outList = new List<CutHit>(2);
            for (int i = 0; i < ptsCand.Length; i++)
            {
                double px = ptsCand[i].X;
                double py = ptsCand[i].Y;
                double da = ArcSweepDelta(Math.Atan2(py - cy1, px - cx1), ang1, th1, angTol1);
                if (!(-angTol1 <= da && da <= absTh1 + angTol1))
                {
                    continue;
                }
                double db = ArcSweepDelta(Math.Atan2(py - cy2, px - cx2), ang2, th2, angTol2);
                if (!(-angTol2 <= db && db <= absTh2 + angTol2))
                {
                    continue;
                }
                double taC = Math.Max(0.0, Math.Min(1.0, da / absTh1));
                double ubC = Math.Max(0.0, Math.Min(1.0, db / absTh2));
                CutPoint pt = ArcPointAt(a0, a1, bulA, taC);
                outList.Add(new CutHit(taC, ubC, pt));
            }
            outList.Sort(CompareHitByT);
            List<CutHit> dedup = new List<CutHit>(outList.Count);
            for (int i = 0; i < outList.Count; i++)
            {
                CutHit item = outList[i];
                if (dedup.Count > 0 && Dist(item.Point, dedup[dedup.Count - 1].Point) <= 1e-5)
                {
                    continue;
                }
                dedup.Add(item);
            }
            return dedup;
        }

        public static List<CutHit> ArcArcHits(
            CutPoint a0,
            CutPoint a1,
            double bulA,
            CutPoint b0,
            CutPoint b1,
            double bulB)
        {
            return ArcArcHits(a0, a1, bulA, b0, b1, bulB, 1e-7);
        }

        // V2 Source: src/acut_geometry.py:398-402 (points_bbox)
        public static CutBBox PointsBbox(IList<CutPoint> pts)
        {
            if (pts == null || pts.Count == 0)
            {
                throw new ArgumentException("pts must be non-empty");
            }
            double minX = pts[0].X;
            double maxX = pts[0].X;
            double minY = pts[0].Y;
            double maxY = pts[0].Y;
            for (int i = 1; i < pts.Count; i++)
            {
                CutPoint p = pts[i];
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            return new CutBBox(minX, minY, maxX, maxY);
        }

        // V2 Source: src/acut_geometry.py:405-415 (finite_or_none)
        public static double? FiniteOrNone(object value)
        {
            if (value == null)
            {
                return null;
            }
            double number;
            if (value is double)
            {
                number = (double)value;
            }
            else if (value is float)
            {
                number = (float)value;
            }
            else if (value is int)
            {
                number = (int)value;
            }
            else if (value is long)
            {
                number = (long)value;
            }
            else if (value is decimal)
            {
                number = (double)(decimal)value;
            }
            else
            {
                if (!double.TryParse(
                    value.ToString().Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out number))
                {
                    return null;
                }
            }
            if (!IsFinite(number))
            {
                return null;
            }
            return number;
        }

        // V2 Source: src/acut_geometry.py:418-430 (point_to_seg_dist)
        public static double PointToSegDist(double px, double py, CutPoint p0, CutPoint p1, double eps)
        {
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double l2 = dx * dx + dy * dy;
            if (l2 <= eps)
            {
                return Hypot(px - p0.X, py - p0.Y);
            }
            double t = ((px - p0.X) * dx + (py - p0.Y) * dy) / l2;
            if (t < 0.0)
            {
                t = 0.0;
            }
            else if (t > 1.0)
            {
                t = 1.0;
            }
            return Hypot(px - (p0.X + t * dx), py - (p0.Y + t * dy));
        }

        public static double PointToSegDist(double px, double py, CutPoint p0, CutPoint p1)
        {
            return PointToSegDist(px, py, p0, p1, 1e-12);
        }

        // V2 Source: src/acut_geometry.py:433-461 (polyline_perimeter)
        public static double PolylinePerimeter(IList<CutPoint> pts, IList<double> bulges, bool closed)
        {
            if (pts == null || pts.Count < 2)
            {
                return 0.0;
            }
            int count = pts.Count;
            double[] bul = new double[count];
            if (bulges != null)
            {
                int copy = bulges.Count < count ? bulges.Count : count;
                for (int i = 0; i < copy; i++)
                {
                    bul[i] = bulges[i];
                }
            }
            int nSeg = closed ? count : count - 1;
            double total = 0.0;
            for (int i = 0; i < nSeg; i++)
            {
                CutPoint p0 = pts[i];
                CutPoint p1 = pts[(i + 1) % count];
                double chord = Dist(p0, p1);
                if (chord <= 1e-12)
                {
                    continue;
                }
                double b = bul[i];
                if (Math.Abs(b) <= 1e-12)
                {
                    total += chord;
                }
                else
                {
                    double theta = Math.Abs(4.0 * Math.Atan(b));
                    double halfSine = Math.Abs(Math.Sin(0.5 * theta));
                    if (halfSine <= 1e-15)
                    {
                        total += chord;
                    }
                    else
                    {
                        double radius = chord / (2.0 * halfSine);
                        total += radius * theta;
                    }
                }
            }
            return total;
        }

        public static double PolylinePerimeter(IList<CutPoint> pts, IList<double> bulges)
        {
            return PolylinePerimeter(pts, bulges, true);
        }

        // V2 Source: src/acut_geometry.py:464-518 (clean_polyline_vertices)
        public static CutPolyline CleanPolylineVertices(
            IList<CutPoint> pts,
            IList<double> bulges,
            bool closed,
            double minSeg)
        {
            List<CutPoint> origPts = pts != null ? new List<CutPoint>(pts) : new List<CutPoint>();
            int count = origPts.Count;
            List<double> origBul = new List<double>(count);
            for (int i = 0; i < count; i++)
            {
                if (bulges != null && i < bulges.Count)
                {
                    origBul.Add(bulges[i]);
                }
                else
                {
                    origBul.Add(0.0);
                }
            }
            if (count < 2)
            {
                return new CutPolyline(origPts, origBul);
            }

            int minVerts;
            if (closed)
            {
                if (count == 2)
                {
                    bool hasArc = false;
                    for (int i = 0; i < origBul.Count; i++)
                    {
                        if (Math.Abs(origBul[i]) > 1e-6)
                        {
                            hasArc = true;
                            break;
                        }
                    }
                    if (hasArc)
                    {
                        return new CutPolyline(origPts, origBul);
                    }
                }
                minVerts = 3;
            }
            else
            {
                minVerts = 2;
            }
            if (count <= minVerts)
            {
                return new CutPolyline(origPts, origBul);
            }

            List<CutPoint> outPts = new List<CutPoint>();
            List<double> outBul = new List<double>();
            outPts.Add(origPts[0]);
            outBul.Add(origBul[0]);
            for (int i = 1; i < count; i++)
            {
                CutPoint pPrev = outPts[outPts.Count - 1];
                double bPrev = outBul[outBul.Count - 1];
                CutPoint pCur = origPts[i];
                double bCur = origBul[i];
                double chord = Dist(pPrev, pCur);
                double sagitta = 0.25 * chord * Math.Abs(bPrev);
                int remainingAfter = count - 1 - i;
                if (chord < minSeg && sagitta < 0.005 && (outPts.Count + remainingAfter) >= minVerts)
                {
                    outBul[outBul.Count - 1] = bCur;
                }
                else
                {
                    outPts.Add(pCur);
                    outBul.Add(bCur);
                }
            }

            if (closed)
            {
                while (outPts.Count > minVerts)
                {
                    double chord = Dist(outPts[outPts.Count - 1], outPts[0]);
                    double sagitta = 0.25 * chord * Math.Abs(outBul[outBul.Count - 1]);
                    if (chord < minSeg && sagitta < 0.005)
                    {
                        outPts.RemoveAt(outPts.Count - 1);
                        outBul.RemoveAt(outBul.Count - 1);
                    }
                    else
                    {
                        break;
                    }
                }
            }

            return new CutPolyline(outPts, outBul);
        }

        public static CutPolyline CleanPolylineVertices(IList<CutPoint> pts, IList<double> bulges)
        {
            return CleanPolylineVertices(pts, bulges, true, 0.05);
        }
    }
}
