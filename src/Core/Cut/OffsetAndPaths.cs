using System;
using System.Collections.Generic;

namespace PureCS.Core.Cut
{
    public static partial class OffsetAndPaths
    {
        private struct CrossingEdge
        {
            public double Ax0;
            public double Ax1;
            public double Ay0;
            public double Ay1;
            public int Index;
            public CutPoint P1;
            public CutPoint P2;
            public double Bulge;

            public CrossingEdge(
                double ax0,
                double ax1,
                double ay0,
                double ay1,
                int index,
                CutPoint p1,
                CutPoint p2,
                double bulge)
            {
                Ax0 = ax0;
                Ax1 = ax1;
                Ay0 = ay0;
                Ay1 = ay1;
                Index = index;
                P1 = p1;
                P2 = p2;
                Bulge = bulge;
            }
        }

        private static int CompareCrossingEdgeByX0(CrossingEdge a, CrossingEdge b)
        {
            return a.Ax0.CompareTo(b.Ax0);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:24-36 (_line_line)
        public static CutPoint? LineLine(CutPoint p1, CutPoint p2, CutPoint p3, CutPoint p4)
        {
            double ax = p2.X - p1.X;
            double ay = p2.Y - p1.Y;
            double bx = p4.X - p3.X;
            double by = p4.Y - p3.Y;
            double den = ax * by - ay * bx;
            if (Math.Abs(den) < 1e-12)
            {
                return null;
            }
            double t = ((p3.X - p1.X) * by - (p3.Y - p1.Y) * bx) / den;
            return new CutPoint(p1.X + ax * t, p1.Y + ay * t);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:39-60 (_line_circle)
        public static List<CutPoint> LineCircle(
            CutPoint p1,
            CutPoint p2,
            CutPoint c,
            double r,
            CutPoint? onCirclePt)
        {
            double dx = p2.X - p1.X;
            double dy = p2.Y - p1.Y;
            double l2 = dx * dx + dy * dy;
            if (l2 < 1e-18)
            {
                return new List<CutPoint>();
            }
            double fx = p1.X - c.X;
            double fy = p1.Y - c.Y;
            double b = 2.0 * (fx * dx + fy * dy);
            double cc;
            if (onCirclePt.HasValue)
            {
                CutPoint refPt = onCirclePt.Value;
                double ux = p1.X - refPt.X;
                double uy = p1.Y - refPt.Y;
                double rx = refPt.X - c.X;
                double ry = refPt.Y - c.Y;
                cc = (ux * ux + uy * uy) + 2.0 * (ux * rx + uy * ry);
            }
            else
            {
                cc = fx * fx + fy * fy - r * r;
            }
            double disc = b * b - 4.0 * l2 * cc;
            if (disc < -1e-9 * l2)
            {
                return new List<CutPoint>();
            }
            double sq = Math.Sqrt(Math.Max(0.0, disc));
            double t0 = (-b - sq) / (2.0 * l2);
            double t1 = (-b + sq) / (2.0 * l2);
            List<CutPoint> res = new List<CutPoint>(2);
            res.Add(new CutPoint(p1.X + dx * t0, p1.Y + dy * t0));
            res.Add(new CutPoint(p1.X + dx * t1, p1.Y + dy * t1));
            return res;
        }

        public static List<CutPoint> LineCircle(CutPoint p1, CutPoint p2, CutPoint c, double r)
        {
            return LineCircle(p1, p2, c, r, null);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:63-65 (_ang_diff)
        public static double AngDiff(double aNew, double aOld)
        {
            return Math.Atan2(Math.Sin(aNew - aOld), Math.Cos(aNew - aOld));
        }

        // V2 Source: src/core/cut/offset_and_paths.py:68-86 (_circle_circle_near)
        public static CutPoint? CircleCircleNear(CutPoint c1, double r1, CutPoint c2, double r2, CutPoint near)
        {
            double dx = c2.X - c1.X;
            double dy = c2.Y - c1.Y;
            double dd = AcutGeometry.Hypot(dx, dy);
            if (dd <= 1e-9 || dd > r1 + r2 + 1e-6 || dd < Math.Abs(r1 - r2) - 1e-6)
            {
                return null;
            }
            double ux = dx / dd;
            double uy = dy / dd;
            double nx = -uy;
            double ny = ux;
            double aDist = ((r1 - r2) * (r1 + r2) + dd * dd) / (2.0 * dd);
            double h2 = (r1 - Math.Abs(aDist)) * (r1 + Math.Abs(aDist));
            double mx = c1.X + aDist * ux;
            double my = c1.Y + aDist * uy;
            if (h2 <= 0.0)
            {
                return new CutPoint(mx, my);
            }
            double hh = Math.Sqrt(h2);
            CutPoint pA = new CutPoint(mx + hh * nx, my + hh * ny);
            CutPoint pB = new CutPoint(mx - hh * nx, my - hh * ny);
            return AcutGeometry.Dist(pA, near) <= AcutGeometry.Dist(pB, near) ? pA : pB;
        }

        // V2 Source: src/core/cut/offset_and_paths.py:89-107 (_intersect_offset_curves)
        public static CutPoint? IntersectOffsetCurves(CutOffsetCurve ca, CutOffsetCurve cb, CutPoint near)
        {
            if (!ca.IsCircle && !cb.IsCircle)
            {
                return LineLine(ca.P0, ca.P1, cb.P0, cb.P1);
            }
            if (!ca.IsCircle && cb.IsCircle)
            {
                CutPoint? refPt = cb.HasRef ? (CutPoint?)cb.Ref : null;
                List<CutPoint> hits = LineCircle(ca.P0, ca.P1, cb.Center, cb.Radius, refPt);
                if (hits.Count == 0)
                {
                    return null;
                }
                CutPoint best = hits[0];
                double bestD = AcutGeometry.Dist(best, near);
                for (int i = 1; i < hits.Count; i++)
                {
                    double d = AcutGeometry.Dist(hits[i], near);
                    if (d < bestD)
                    {
                        best = hits[i];
                        bestD = d;
                    }
                }
                return best;
            }
            if (ca.IsCircle && !cb.IsCircle)
            {
                CutPoint? refPt = ca.HasRef ? (CutPoint?)ca.Ref : null;
                List<CutPoint> hits = LineCircle(cb.P0, cb.P1, ca.Center, ca.Radius, refPt);
                if (hits.Count == 0)
                {
                    return null;
                }
                CutPoint best = hits[0];
                double bestD = AcutGeometry.Dist(best, near);
                for (int i = 1; i < hits.Count; i++)
                {
                    double d = AcutGeometry.Dist(hits[i], near);
                    if (d < bestD)
                    {
                        best = hits[i];
                        bestD = d;
                    }
                }
                return best;
            }
            return CircleCircleNear(ca.Center, ca.Radius, cb.Center, cb.Radius, near);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:110-245 (grow_piece)
        public static CutGrowResult GrowPiece(
            IList<CutPoint> pts,
            IList<double> bl,
            IList<bool> cut,
            double d)
        {
            int L = pts != null ? pts.Count : 0;
            List<CutPoint> origPts = pts != null ? new List<CutPoint>(pts) : new List<CutPoint>();
            List<double> origBl = bl != null ? new List<double>(bl) : new List<double>();
            if (Math.Abs(d) < 1e-9 || L < 2)
            {
                return new CutGrowResult(origPts, origBl, 0);
            }
            bool anyCut = false;
            if (cut != null)
            {
                for (int i = 0; i < cut.Count; i++)
                {
                    if (cut[i])
                    {
                        anyCut = true;
                        break;
                    }
                }
            }
            if (!anyCut)
            {
                return new CutGrowResult(origPts, origBl, 0);
            }

            // Keyhole bridge guard
            for (int aIdx = 0; aIdx < L; aIdx++)
            {
                for (int bIdx = aIdx + 2; bIdx < L; bIdx++)
                {
                    if (aIdx == 0 && bIdx == L - 1)
                    {
                        continue;
                    }
                    if (AcutGeometry.Dist(pts[aIdx], pts[bIdx]) <= 1e-6)
                    {
                        return new CutGrowResult(origPts, origBl, 0);
                    }
                }
            }

            double origArea = AcutGeometry.AreaExact(pts, bl);
            bool ccw = AcutGeometry.SignedArea(pts, bl) > 0.0;
            CutOffsetCurve[] curves = new CutOffsetCurve[L];
            CutPoint[] nrmStart = new CutPoint[L];
            CutPoint[] nrmEnd = new CutPoint[L];

            for (int i = 0; i < L; i++)
            {
                CutPoint p = pts[i];
                CutPoint q = pts[(i + 1) % L];
                double b = i < bl.Count ? bl[i] : 0.0;
                double dd = AcutGeometry.Dist(p, q);
                if (dd < 1e-12)
                {
                    nrmStart[i] = new CutPoint(0.0, 0.0);
                    nrmEnd[i] = new CutPoint(0.0, 0.0);
                    curves[i] = CutOffsetCurve.Line(p, q);
                    continue;
                }
                CutPoint tStart = CurvesAndHits.TangStart(p, q, b);
                CutPoint tEnd = CurvesAndHits.TangEnd(p, q, b);
                CutPoint n0 = ccw ? new CutPoint(tStart.Y, -tStart.X) : new CutPoint(-tStart.Y, tStart.X);
                CutPoint n1 = ccw ? new CutPoint(tEnd.Y, -tEnd.X) : new CutPoint(-tEnd.Y, tEnd.X);
                nrmStart[i] = n0;
                nrmEnd[i] = n1;
                if (Math.Abs(b) >= 1e-12)
                {
                    CutArcParams ap = AcutGeometry.ArcParams(p, q, b);
                    if (ap != null)
                    {
                        if (cut[i])
                        {
                            double rSgn = (ap.Sweep > 0.0 ? 1.0 : -1.0) * (ccw ? 1.0 : -1.0);
                            double rNew = ap.Radius + rSgn * d;
                            if (rNew <= 1e-6)
                            {
                                return new CutGrowResult(origPts, origBl, 1);
                            }
                            CutPoint refPt = new CutPoint(p.X + n0.X * d, p.Y + n0.Y * d);
                            curves[i] = CutOffsetCurve.Circle(ap.Center, rNew, true, refPt);
                        }
                        else
                        {
                            curves[i] = CutOffsetCurve.Circle(ap.Center, ap.Radius, true, p);
                        }
                        continue;
                    }
                }
                if (cut[i])
                {
                    curves[i] = CutOffsetCurve.Line(
                        new CutPoint(p.X + n0.X * d, p.Y + n0.Y * d),
                        new CutPoint(q.X + n0.X * d, q.Y + n0.Y * d));
                }
                else
                {
                    curves[i] = CutOffsetCurve.Line(p, q);
                }
            }

            double absD = Math.Abs(d);
            List<CutPoint> Q = new List<CutPoint>(L);
            for (int i = 0; i < L; i++)
            {
                Q.Add(new CutPoint(0.0, 0.0));
            }
            int bad = 0;
            bool[] offCircle = new bool[L];
            for (int i = 0; i < L; i++)
            {
                int j = (i - 1 + L) % L;
                bool aCut = cut[j];
                bool bCut = cut[i];
                CutPoint nj = nrmEnd[j];
                CutPoint ni = nrmStart[i];
                CutPoint h;
                if (aCut && bCut)
                {
                    if (Math.Abs(nj.X * ni.X + nj.Y * ni.Y - 1.0) < 1e-6)
                    {
                        h = new CutPoint(pts[i].X + nj.X * d, pts[i].Y + nj.Y * d);
                    }
                    else
                    {
                        CutPoint? hit = IntersectOffsetCurves(curves[j], curves[i], pts[i]);
                        if (!hit.HasValue || AcutGeometry.Dist(hit.Value, pts[i]) > 20.0 * absD)
                        {
                            double bx = nj.X + ni.X;
                            double by = nj.Y + ni.Y;
                            double blen = AcutGeometry.Hypot(bx, by);
                            double nx;
                            double ny;
                            if (blen > 1e-12)
                            {
                                nx = bx / blen;
                                ny = by / blen;
                            }
                            else
                            {
                                nx = nj.X;
                                ny = nj.Y;
                            }
                            h = new CutPoint(pts[i].X + nx * d, pts[i].Y + ny * d);
                            bad += 1;
                        }
                        else
                        {
                            h = hit.Value;
                        }
                    }
                }
                else if (aCut && !bCut)
                {
                    CutPoint? hit = IntersectOffsetCurves(curves[j], curves[i], pts[i]);
                    if (!hit.HasValue || AcutGeometry.Dist(hit.Value, pts[i]) > 50.0 * absD)
                    {
                        h = new CutPoint(pts[i].X + nj.X * d, pts[i].Y + nj.Y * d);
                        if (curves[i].IsCircle)
                        {
                            offCircle[i] = true;
                        }
                        bad += 1;
                    }
                    else
                    {
                        h = hit.Value;
                    }
                }
                else if (bCut && !aCut)
                {
                    CutPoint? hit = IntersectOffsetCurves(curves[j], curves[i], pts[i]);
                    if (!hit.HasValue || AcutGeometry.Dist(hit.Value, pts[i]) > 50.0 * absD)
                    {
                        h = new CutPoint(pts[i].X + ni.X * d, pts[i].Y + ni.Y * d);
                        if (curves[j].IsCircle)
                        {
                            offCircle[j] = true;
                        }
                        bad += 1;
                    }
                    else
                    {
                        h = hit.Value;
                    }
                }
                else
                {
                    h = pts[i];
                }
                Q[i] = h;
            }

            List<double> B2 = new List<double>(bl);
            for (int i = 0; i < L; i++)
            {
                if (Math.Abs(bl[i]) < 1e-12)
                {
                    continue;
                }
                if (offCircle[i] && !cut[i])
                {
                    continue;
                }
                int nxt = (i + 1) % L;
                if (AcutGeometry.Dist(Q[i], pts[i]) < 1e-9 && AcutGeometry.Dist(Q[nxt], pts[nxt]) < 1e-9)
                {
                    continue;
                }
                CutArcParams ap = AcutGeometry.ArcParams(pts[i], pts[nxt], bl[i]);
                if (ap == null)
                {
                    continue;
                }
                CutPoint c = ap.Center;
                double theta = ap.Sweep;
                double a1Old = Math.Atan2(pts[i].Y - c.Y, pts[i].X - c.X);
                double a2Old = Math.Atan2(pts[nxt].Y - c.Y, pts[nxt].X - c.X);
                double a1New = Math.Atan2(Q[i].Y - c.Y, Q[i].X - c.X);
                double a2New = Math.Atan2(Q[nxt].Y - c.Y, Q[nxt].X - c.X);
                double dt = theta + (AngDiff(a2New, a2Old) - AngDiff(a1New, a1Old));
                if ((dt * theta <= 0.0) || Math.Abs(dt) <= 1e-12 || Math.Abs(dt) >= Math.PI * 1.999)
                {
                    B2[i] = 0.0;
                    bad += 1;
                }
                else
                {
                    B2[i] = Math.Tan(dt / 4.0);
                }
            }

            double newSigned = AcutGeometry.SignedArea(Q, B2);
            double newArea = Math.Abs(newSigned);
            if (origArea > 1e-6)
            {
                bool areaInvalid;
                if (d > 0.0)
                {
                    areaInvalid = newArea < origArea * 0.85 || ((newSigned > 0.0) != ccw);
                }
                else
                {
                    areaInvalid = newArea <= 1e-6 || newArea >= origArea * 1.05 || ((newSigned > 0.0) != ccw);
                }
                if (areaInvalid || OutlineCrossings(Q, B2, 4) > 0)
                {
                    return new CutGrowResult(origPts, origBl, bad + 1);
                }
            }
            return new CutGrowResult(Q, B2, bad);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:248-255 (_resample_path)
        public static List<CutPoint> ResamplePath(IList<CutPoint> path, int n)
        {
            double total = 0.0;
            for (int i = 0; i < path.Count - 1; i++)
            {
                total += AcutGeometry.Dist(path[i], path[i + 1]);
            }
            if (total < 1e-12 || n < 2)
            {
                int cnt = Math.Max(1, n);
                List<CutPoint> flat = new List<CutPoint>(cnt);
                for (int i = 0; i < cnt; i++)
                {
                    flat.Add(path[0]);
                }
                return flat;
            }
            List<CutPoint> res = new List<CutPoint>(n);
            for (int k = 0; k < n; k++)
            {
                res.Add(PathAt(path, total * k / (double)(n - 1)));
            }
            return res;
        }

        public static List<CutPoint> ResamplePath(IList<CutPoint> path)
        {
            return ResamplePath(path, 9);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:258-273 (_same_path)
        public static bool SamePath(IList<CutPoint> pa, IList<CutPoint> pb, double tol)
        {
            if (pa == null || pb == null || pa.Count < 2 || pb.Count < 2)
            {
                return false;
            }
            List<CutPoint> sa = ResamplePath(pa, 9);
            List<CutPoint> sb = ResamplePath(pb, 9);
            int len = sa.Count < sb.Count ? sa.Count : sb.Count;
            for (int rev = 0; rev < 2; rev++)
            {
                bool ok = true;
                for (int i = 0; i < len; i++)
                {
                    CutPoint y = rev == 0 ? sb[i] : sb[sb.Count - 1 - i];
                    if (AcutGeometry.Dist(sa[i], y) > tol)
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool SamePath(IList<CutPoint> pa, IList<CutPoint> pb)
        {
            return SamePath(pa, pb, 0.01);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:276-313 (_dedupe_ties)
        public static CutDedupeResult DedupeTies(IList<CutTie> ties, double tol)
        {
            List<CutTie> keep = new List<CutTie>();
            int drop = 0;
            for (int i = 0; i < ties.Count; i++)
            {
                CutTie t = ties[i];
                CutPoint p = t.P0;
                CutPoint q = t.P1;
                double tbul = t.Bulge;
                IList<CutPoint> tpath = (t.Path != null && t.Path.Count > 0)
                    ? (IList<CutPoint>)t.Path
                    : new CutPoint[] { p, q };
                bool dup = false;
                for (int j = 0; j < keep.Count; j++)
                {
                    CutTie s = keep[j];
                    CutPoint sp = s.P0;
                    CutPoint sq = s.P1;
                    bool sameEnds =
                        (AcutGeometry.Dist(p, sp) < tol && AcutGeometry.Dist(q, sq) < tol) ||
                        (AcutGeometry.Dist(p, sq) < tol && AcutGeometry.Dist(q, sp) < tol);
                    if (!sameEnds)
                    {
                        continue;
                    }
                    double sbul = s.Bulge;
                    if (Math.Abs(tbul) >= 1e-12 || Math.Abs(sbul) >= 1e-12)
                    {
                        CutPoint mt = AcutGeometry.ArcPointAt(p, q, tbul, 0.5);
                        CutPoint ms = AcutGeometry.ArcPointAt(sp, sq, sbul, 0.5);
                        if (AcutGeometry.Dist(mt, ms) <= tol)
                        {
                            dup = true;
                            break;
                        }
                        continue;
                    }
                    IList<CutPoint> spath = (s.Path != null && s.Path.Count > 0)
                        ? (IList<CutPoint>)s.Path
                        : new CutPoint[] { sp, sq };
                    if (SamePath(tpath, spath, tol))
                    {
                        dup = true;
                        break;
                    }
                }
                if (dup)
                {
                    drop += 1;
                }
                else
                {
                    keep.Add(t);
                }
            }
            return new CutDedupeResult(keep, drop);
        }

        public static CutDedupeResult DedupeTies(IList<CutTie> ties)
        {
            return DedupeTies(ties, 0.01);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:316-334 (_shared_ends)
        public static List<CutSharedEnd> SharedEnds(IList<CutTie> ties, double tol)
        {
            int count = ties.Count * 2;
            int[] idxArr = new int[count];
            CutPoint[] ptArr = new CutPoint[count];
            for (int k = 0; k < ties.Count; k++)
            {
                idxArr[2 * k] = k;
                ptArr[2 * k] = ties[k].P0;
                idxArr[2 * k + 1] = k;
                ptArr[2 * k + 1] = ties[k].P1;
            }
            List<CutSharedEnd> outList = new List<CutSharedEnd>();
            for (int a = 0; a < count; a++)
            {
                for (int b = a + 1; b < count; b++)
                {
                    if (idxArr[a] == idxArr[b])
                    {
                        continue;
                    }
                    if (AcutGeometry.Dist(ptArr[a], ptArr[b]) < tol)
                    {
                        outList.Add(new CutSharedEnd(idxArr[a], ptArr[a], idxArr[b], ptArr[b]));
                    }
                }
            }
            return outList;
        }

        public static List<CutSharedEnd> SharedEnds(IList<CutTie> ties)
        {
            return SharedEnds(ties, 0.01);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:337-347 (_arc_poly)
        public static List<CutPoint> ArcPoly(CutPoint p, CutPoint q, double b, int depth)
        {
            if (depth <= 0 || Math.Abs(b) < 1e-12)
            {
                List<CutPoint> seg = new List<CutPoint>(2);
                seg.Add(p);
                seg.Add(q);
                return seg;
            }
            CutPoint m = CurvesAndHits.ArcMid(p, q, b);
            double hb = b / (1.0 + Math.Sqrt(1.0 + b * b));
            List<CutPoint> left = ArcPoly(p, m, hb, depth - 1);
            List<CutPoint> right = ArcPoly(m, q, hb, depth - 1);
            if (left.Count > 0)
            {
                left.RemoveAt(left.Count - 1);
            }
            left.AddRange(right);
            return left;
        }

        public static List<CutPoint> ArcPoly(CutPoint p, CutPoint q, double b)
        {
            return ArcPoly(p, q, b, 2);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:350-365 (_arc_poly_tol)
        public static List<CutPoint> ArcPolyTol(CutPoint p, CutPoint q, double b, double tol, int depth)
        {
            if (depth <= 0 || Math.Abs(b) < 1e-12)
            {
                List<CutPoint> seg = new List<CutPoint>(2);
                seg.Add(p);
                seg.Add(q);
                return seg;
            }
            CutPoint m = CurvesAndHits.ArcMid(p, q, b);
            CutPoint chordMid = new CutPoint((p.X + q.X) / 2.0, (p.Y + q.Y) / 2.0);
            if (AcutGeometry.Dist(m, chordMid) <= tol)
            {
                List<CutPoint> seg = new List<CutPoint>(2);
                seg.Add(p);
                seg.Add(q);
                return seg;
            }
            double hb = b / (1.0 + Math.Sqrt(1.0 + b * b));
            List<CutPoint> left = ArcPolyTol(p, m, hb, tol, depth - 1);
            List<CutPoint> right = ArcPolyTol(m, q, hb, tol, depth - 1);
            if (left.Count > 0)
            {
                left.RemoveAt(left.Count - 1);
            }
            left.AddRange(right);
            return left;
        }

        public static List<CutPoint> ArcPolyTol(CutPoint p, CutPoint q, double b)
        {
            return ArcPolyTol(p, q, b, 0.02, 10);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:368-400 (path_from_polyline)
        public static List<CutPoint> PathFromPolyline(IList<CutPoint> pts, IList<double> bul, bool closed)
        {
            if (closed)
            {
                return new List<CutPoint>();
            }
            if (pts == null || pts.Count < 2)
            {
                return new List<CutPoint>();
            }
            List<CutPoint> outPts = new List<CutPoint>();
            outPts.Add(pts[0]);
            for (int i = 0; i < pts.Count - 1; i++)
            {
                CutPoint p = pts[i];
                CutPoint q = pts[i + 1];
                if (AcutGeometry.Dist(p, q) < 1e-12)
                {
                    continue;
                }
                double b = (bul != null && i < bul.Count) ? bul[i] : 0.0;
                List<CutPoint> seg;
                if (Math.Abs(b) < 1e-12)
                {
                    seg = new List<CutPoint>(2);
                    seg.Add(p);
                    seg.Add(q);
                }
                else
                {
                    seg = ArcPolyTol(p, q, b);
                }
                if (AcutGeometry.Dist(outPts[outPts.Count - 1], seg[0]) > 1e-9)
                {
                    outPts.Add(seg[0]);
                }
                for (int j = 1; j < seg.Count; j++)
                {
                    outPts.Add(seg[j]);
                }
            }
            List<CutPoint> clean = new List<CutPoint>(outPts.Count);
            for (int i = 0; i < outPts.Count; i++)
            {
                CutPoint p = outPts[i];
                if (clean.Count == 0 || AcutGeometry.Dist(clean[clean.Count - 1], p) > 1e-9)
                {
                    clean.Add(p);
                }
            }
            return clean;
        }

        public static List<CutPoint> PathFromPolyline(IList<CutPoint> pts, IList<double> bul)
        {
            return PathFromPolyline(pts, bul, false);
        }

        // V2 Source: src/core/cut/offset_and_paths.py:403-439 (_outline_crossings)
        public static int OutlineCrossings(IList<CutPoint> V, IList<double> B, int depth)
        {
            // Parameter depth is kept for 1:1 V2 signature compatibility.
            if (depth < 0)
            {
                return 0;
            }
            int n = V != null ? V.Count : 0;
            if (n < 2)
            {
                return 0;
            }
            List<CrossingEdge> edges = new List<CrossingEdge>(n);
            for (int i = 0; i < n; i++)
            {
                CutPoint p1 = V[i];
                CutPoint p2 = V[(i + 1) % n];
                double bi = B[i];
                if (AcutGeometry.Dist(p1, p2) <= 1e-9 && Math.Abs(bi) < 1e-12)
                {
                    continue;
                }
                CutBBox bb = AcutGeometry.SegBboxExact(p1, p2, bi);
                edges.Add(new CrossingEdge(bb.MinX, bb.MaxX, bb.MinY, bb.MaxY, i, p1, p2, bi));
            }
            if (edges.Count < 2)
            {
                return 0;
            }
            edges.Sort(CompareCrossingEdgeByX0);
            int cnt = 0;
            int m = edges.Count;
            for (int a = 0; a < m; a++)
            {
                CrossingEdge ea = edges[a];
                for (int c = a + 1; c < m; c++)
                {
                    CrossingEdge eb = edges[c];
                    if (eb.Ax0 > ea.Ax1 + 1e-5)
                    {
                        break;
                    }
                    if (eb.Ay0 > ea.Ay1 + 1e-5 || ea.Ay0 > eb.Ay1 + 1e-5)
                    {
                        continue;
                    }
                    int diffMod = AcutGeometry.PosModInt(ea.Index - eb.Index, n);
                    bool adj = diffMod == 1 || diffMod == n - 1;
                    List<CutHit> hits = AcutGeometry.ArcArcHits(ea.P1, ea.P2, ea.Bulge, eb.P1, eb.P2, eb.Bulge, 1e-6);
                    for (int h = 0; h < hits.Count; h++)
                    {
                        double ta = hits[h].T;
                        double ub = hits[h].U;
                        bool taEnd = ta <= 1e-5 || ta >= 1.0 - 1e-5;
                        bool ubEnd = ub <= 1e-5 || ub >= 1.0 - 1e-5;
                        if (adj && taEnd && ubEnd)
                        {
                            continue;
                        }
                        if (taEnd && ubEnd)
                        {
                            continue;
                        }
                        cnt += 1;
                    }
                }
            }
            return cnt;
        }

        public static int OutlineCrossings(IList<CutPoint> V, IList<double> B)
        {
            return OutlineCrossings(V, B, 4);
        }
    }
}
