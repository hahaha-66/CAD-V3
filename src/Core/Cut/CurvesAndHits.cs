using System;
using System.Collections.Generic;

namespace PureCS.Core.Cut
{
    public static class CurvesAndHits
    {
        // V2 Source: src/core/cut/curves_and_hits.py:15-15 (TIE_EXTEND_MM)
        public const double TIE_EXTEND_MM = 2.0;

        // V2 Source: src/core/cut/curves_and_hits.py:16-16 (ORIGIN_SHIFT_THRESHOLD)
        public const double ORIGIN_SHIFT_THRESHOLD = 1.0e5;

        private struct SplitPt
        {
            public double T;
            public CutPoint P;

            public SplitPt(double t, CutPoint p)
            {
                T = t;
                P = p;
            }
        }

        private static int CompareSplitPtByT(SplitPt a, SplitPt b)
        {
            return a.T.CompareTo(b.T);
        }

        private static int CompareChainHit(CutChainHit a, CutChainHit b)
        {
            int c = a.S.CompareTo(b.S);
            if (c != 0) return c;
            c = a.Point.X.CompareTo(b.Point.X);
            if (c != 0) return c;
            return a.Point.Y.CompareTo(b.Point.Y);
        }

        // V2 Source: src/core/cut/curves_and_hits.py:19-24 (bulge_frac)
        public static double BulgeFrac(double b, double f)
        {
            if (f <= 0.0)
            {
                return 0.0;
            }
            if (f >= 1.0)
            {
                return b;
            }
            return AcutGeometry.ArcSubBulge(b, 0.0, f);
        }

        // V2 Source: src/core/cut/curves_and_hits.py:27-55 (nearest_t)
        public static CutNearestResult NearestT(CutPoint p, CutPoint p0, CutPoint p1, double b)
        {
            if (Math.Abs(b) < 1e-12)
            {
                double vx = p1.X - p0.X;
                double vy = p1.Y - p0.Y;
                double l2 = vx * vx + vy * vy;
                if (l2 < 1e-18)
                {
                    return new CutNearestResult(0.0, AcutGeometry.Dist(p, p0));
                }
                double t = ((p.X - p0.X) * vx + (p.Y - p0.Y) * vy) / l2;
                t = Math.Min(1.0, Math.Max(0.0, t));
                return new CutNearestResult(t, AcutGeometry.Dist(p, new CutPoint(p0.X + t * vx, p0.Y + t * vy)));
            }
            CutArcParams ap = AcutGeometry.ArcParams(p0, p1, b);
            if (ap == null)
            {
                return new CutNearestResult(0.0, AcutGeometry.Dist(p, p0));
            }
            double cx = ap.Center.X;
            double cy = ap.Center.Y;
            double r = ap.Radius;
            double a0 = ap.StartAngle;
            double theta = ap.Sweep;
            double ang = Math.Atan2(p.Y - cy, p.X - cx);
            double absTh = Math.Abs(theta);
            double twoPi = 2.0 * Math.PI;
            double d = theta > 0.0
                ? AcutGeometry.PosMod(ang - a0, twoPi)
                : AcutGeometry.PosMod(a0 - ang, twoPi);
            if (d <= absTh)
            {
                double t = d / absTh;
                double qx = cx + r * Math.Cos(a0 + theta * t);
                double qy = cy + r * Math.Sin(a0 + theta * t);
                return new CutNearestResult(t, AcutGeometry.Dist(p, new CutPoint(qx, qy)));
            }
            // Point's angle falls outside the arc sweep: clamp to the nearer endpoint
            // (prevents wrap-around near a0 from jumping to t=1.0 / p1).
            double d0 = AcutGeometry.Dist(p, p0);
            double d1 = AcutGeometry.Dist(p, p1);
            if (d0 <= d1)
            {
                return new CutNearestResult(0.0, d0);
            }
            return new CutNearestResult(1.0, d1);
        }

        // V2 Source: src/core/cut/curves_and_hits.py:58-66 (tang_start)
        public static CutPoint TangStart(CutPoint p0, CutPoint p1, double b)
        {
            double d = AcutGeometry.Dist(p0, p1);
            CutArcParams ap = AcutGeometry.ArcParams(p0, p1, b);
            if (ap == null || d < 1e-12)
            {
                if (d > 1e-12)
                {
                    return new CutPoint((p1.X - p0.X) / d, (p1.Y - p0.Y) / d);
                }
                return new CutPoint(1.0, 0.0);
            }
            double a0 = ap.StartAngle;
            if (ap.Sweep > 0.0)
            {
                return new CutPoint(-Math.Sin(a0), Math.Cos(a0));
            }
            return new CutPoint(Math.Sin(a0), -Math.Cos(a0));
        }

        // V2 Source: src/core/cut/curves_and_hits.py:69-78 (tang_end)
        public static CutPoint TangEnd(CutPoint p0, CutPoint p1, double b)
        {
            double d = AcutGeometry.Dist(p0, p1);
            CutArcParams ap = AcutGeometry.ArcParams(p0, p1, b);
            if (ap == null || d < 1e-12)
            {
                if (d > 1e-12)
                {
                    return new CutPoint((p1.X - p0.X) / d, (p1.Y - p0.Y) / d);
                }
                return new CutPoint(1.0, 0.0);
            }
            double phi = ap.StartAngle + ap.Sweep;
            if (ap.Sweep > 0.0)
            {
                return new CutPoint(-Math.Sin(phi), Math.Cos(phi));
            }
            return new CutPoint(Math.Sin(phi), -Math.Cos(phi));
        }

        // V2 Source: src/core/cut/curves_and_hits.py:81-96 (seg_line_hits)
        public static List<double> SegLineHits(CutPoint p, CutPoint q, CutPoint a, CutPoint b2)
        {
            double rx = q.X - p.X;
            double ry = q.Y - p.Y;
            double sx = b2.X - a.X;
            double sy = b2.Y - a.Y;
            double la2 = rx * rx + ry * ry;
            double lb2 = sx * sx + sy * sy;
            if (la2 < 1e-24 || lb2 < 1e-24)
            {
                return new List<double>();
            }
            double den = rx * sy - ry * sx;
            if (Math.Abs(den) <= 1e-12 * Math.Sqrt(la2 * lb2))
            {
                return new List<double>();
            }
            double t = ((a.X - p.X) * sy - (a.Y - p.Y) * sx) / den;
            double u = ((a.X - p.X) * ry - (a.Y - p.Y) * rx) / den;
            if (-1e-9 <= t && t <= 1.0 + 1e-9 && -1e-9 <= u && u <= 1.0 + 1e-9)
            {
                List<double> res = new List<double>(1);
                res.Add(t);
                return res;
            }
            return new List<double>();
        }

        // V2 Source: src/core/cut/curves_and_hits.py:99-103 (seg_arc_hits)
        public static List<double> SegArcHits(CutPoint p, CutPoint q, CutPoint a, CutPoint b2, double bul)
        {
            if (Math.Abs(bul) < 1e-12)
            {
                return SegLineHits(p, q, a, b2);
            }
            List<CutHit> hits = AcutGeometry.LineArcHits(p, q, a, b2, bul);
            List<double> ts = new List<double>(hits.Count);
            for (int i = 0; i < hits.Count; i++)
            {
                ts.Add(hits[i].T);
            }
            return ts;
        }

        // V2 Source: src/core/cut/curves_and_hits.py:106-138 (tie_hits)
        public static List<CutPoint> TieHits(
            CutPoint tieP,
            CutPoint tieQ,
            IList<CutPoint> V,
            IList<double> B)
        {
            List<double> ts = new List<double>();
            int n = V.Count;
            double tx0 = tieP.X <= tieQ.X ? tieP.X : tieQ.X;
            double tx1 = tieP.X <= tieQ.X ? tieQ.X : tieP.X;
            double ty0 = tieP.Y <= tieQ.Y ? tieP.Y : tieQ.Y;
            double ty1 = tieP.Y <= tieQ.Y ? tieQ.Y : tieP.Y;
            for (int i = 0; i < n; i++)
            {
                CutPoint p0 = V[i];
                CutPoint p1 = V[(i + 1) % n];
                double bi = B[i];
                if (Math.Abs(bi) < 1e-12)
                {
                    double ex0 = p0.X <= p1.X ? p0.X : p1.X;
                    double ex1 = p0.X <= p1.X ? p1.X : p0.X;
                    double ey0 = p0.Y <= p1.Y ? p0.Y : p1.Y;
                    double ey1 = p0.Y <= p1.Y ? p1.Y : p0.Y;
                    if (ex0 > tx1 + 1e-5 || tx0 > ex1 + 1e-5 || ey0 > ty1 + 1e-5 || ty0 > ey1 + 1e-5)
                    {
                        continue;
                    }
                    List<CutHit> hits = AcutGeometry.SegSegHits(tieP, tieQ, p0, p1);
                    for (int h = 0; h < hits.Count; h++)
                    {
                        ts.Add(hits[h].T);
                    }
                }
                else
                {
                    CutBBox eb = AcutGeometry.SegBboxExact(p0, p1, bi);
                    if (eb.MinX > tx1 + 1e-5 || tx0 > eb.MaxX + 1e-5 || eb.MinY > ty1 + 1e-5 || ty0 > eb.MaxY + 1e-5)
                    {
                        continue;
                    }
                    List<CutHit> hits = AcutGeometry.LineArcHits(tieP, tieQ, p0, p1, bi);
                    for (int h = 0; h < hits.Count; h++)
                    {
                        ts.Add(hits[h].T);
                    }
                }
            }
            ts.Sort();
            List<double> merged = new List<double>();
            for (int i = 0; i < ts.Count; i++)
            {
                double t = ts[i];
                if (merged.Count > 0 && Math.Abs(t - merged[merged.Count - 1]) < 1e-9)
                {
                    continue;
                }
                merged.Add(t);
            }
            List<CutPoint> outPts = new List<CutPoint>(merged.Count);
            double dx = tieQ.X - tieP.X;
            double dy = tieQ.Y - tieP.Y;
            for (int i = 0; i < merged.Count; i++)
            {
                double t = merged[i];
                outPts.Add(new CutPoint(tieP.X + t * dx, tieP.Y + t * dy));
            }
            return outPts;
        }

        // V2 Source: src/core/cut/curves_and_hits.py:141-178 (chain_hits)
        public static List<CutChainHit> ChainHits(
            IList<CutPoint> chain,
            IList<CutPoint> V,
            IList<double> B)
        {
            List<CutChainHit> hits = new List<CutChainHit>();
            double acc = 0.0;
            int n = V.Count;
            CutBBox[] edgeBbs = new CutBBox[n];
            for (int k = 0; k < n; k++)
            {
                edgeBbs[k] = AcutGeometry.SegBboxExact(V[k], V[(k + 1) % n], B[k]);
            }
            for (int i = 0; i < chain.Count - 1; i++)
            {
                CutPoint p = chain[i];
                CutPoint q = chain[i + 1];
                double len = AcutGeometry.Dist(p, q);
                if (len < 1e-12)
                {
                    continue;
                }
                double px0 = p.X <= q.X ? p.X : q.X;
                double px1 = p.X <= q.X ? q.X : p.X;
                double py0 = p.Y <= q.Y ? p.Y : q.Y;
                double py1 = p.Y <= q.Y ? q.Y : p.Y;
                List<double> ts = new List<double>();
                for (int k = 0; k < n; k++)
                {
                    CutBBox eb = edgeBbs[k];
                    if (eb.MinX > px1 + 1e-5 || px0 > eb.MaxX + 1e-5 || eb.MinY > py1 + 1e-5 || py0 > eb.MaxY + 1e-5)
                    {
                        continue;
                    }
                    if (Math.Abs(B[k]) < 1e-12)
                    {
                        List<CutHit> segHits = AcutGeometry.SegSegHits(p, q, V[k], V[(k + 1) % n]);
                        for (int h = 0; h < segHits.Count; h++)
                        {
                            ts.Add(segHits[h].T);
                        }
                    }
                    else
                    {
                        List<CutHit> arcHits = AcutGeometry.LineArcHits(p, q, V[k], V[(k + 1) % n], B[k]);
                        for (int h = 0; h < arcHits.Count; h++)
                        {
                            ts.Add(arcHits[h].T);
                        }
                    }
                }
                ts.Sort();
                for (int j = 0; j < ts.Count; j++)
                {
                    double t = ts[j];
                    hits.Add(new CutChainHit(
                        acc + t * len,
                        new CutPoint(p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y))));
                }
                acc += len;
            }
            hits.Sort(CompareChainHit);
            List<CutChainHit> outList = new List<CutChainHit>();
            for (int i = 0; i < hits.Count; i++)
            {
                CutChainHit h = hits[i];
                if (outList.Count > 0 && Math.Abs(h.S - outList[outList.Count - 1].S) < 1e-6)
                {
                    continue;
                }
                outList.Add(h);
            }
            return outList;
        }

        // V2 Source: src/core/cut/curves_and_hits.py:181-212 (bbox_exact)
        public static CutBBox BboxExact(IList<CutPoint> V, IList<double> B)
        {
            if (V == null || V.Count == 0)
            {
                throw new ArgumentException("V must be non-empty");
            }
            int n = V.Count;
            double x0 = V[0].X;
            double x1 = V[0].X;
            double y0 = V[0].Y;
            double y1 = V[0].Y;
            for (int i = 0; i < n; i++)
            {
                CutPoint p = V[i];
                double bi = B[i];
                if (Math.Abs(bi) < 1e-12)
                {
                    if (p.X < x0) x0 = p.X;
                    if (p.X > x1) x1 = p.X;
                    if (p.Y < y0) y0 = p.Y;
                    if (p.Y > y1) y1 = p.Y;
                }
                else
                {
                    CutBBox eb = AcutGeometry.SegBboxExact(p, V[(i + 1) % n], bi);
                    if (eb.MinX < x0) x0 = eb.MinX;
                    if (eb.MaxX > x1) x1 = eb.MaxX;
                    if (eb.MinY < y0) y0 = eb.MinY;
                    if (eb.MaxY > y1) y1 = eb.MaxY;
                }
            }
            return new CutBBox(x0, y0, x1, y1);
        }

        // V2 Source: src/core/cut/curves_and_hits.py:215-223 (dist_to_outline)
        public static double DistToOutline(CutPoint p, IList<CutPoint> V, IList<double> B)
        {
            int n = V.Count;
            double best = 1e18;
            for (int i = 0; i < n; i++)
            {
                CutNearestResult nr = NearestT(p, V[i], V[(i + 1) % n], B[i]);
                if (nr.Dist < best)
                {
                    best = nr.Dist;
                }
            }
            return best;
        }

        // V2 Source: src/core/cut/curves_and_hits.py:226-236 (arc_mid)
        public static CutPoint ArcMid(CutPoint p0, CutPoint p1, double b)
        {
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            if (Math.Abs(dx) < 1e-12 && Math.Abs(dy) < 1e-12)
            {
                return new CutPoint(p0.X, p0.Y);
            }
            // Exact for all bulges (tiny, semicircle, and major |b| > 1):
            // sagitta = 0.5 * b * chord along right normal (dy, -dx)/chord.
            return new CutPoint(
                0.5 * (p0.X + p1.X) + 0.5 * b * dy,
                0.5 * (p0.Y + p1.Y) - 0.5 * b * dx);
        }

        // V2 Source: src/core/cut/curves_and_hits.py:241-317 (inside_poly)
        public static bool InsidePoly(CutPoint pt, IList<CutPoint> V, IList<double> B, int ns)
        {
            // Parameter ns is kept for 1:1 V2 signature compatibility.
            if (ns < 0)
            {
                return false;
            }
            if (V == null || B == null || V.Count == 0 || V.Count != B.Count)
            {
                return false;
            }
            double x = pt.X;
            double y = pt.Y;
            int crossings = 0;
            int count = V.Count;
            for (int i = 0; i < count; i++)
            {
                CutPoint p0 = V[i];
                CutPoint p1 = V[(i + 1) % count];
                double bulge = B[i];
                if (Math.Abs(bulge) <= 1e-12)
                {
                    if ((p0.Y <= y && y < p1.Y) || (p1.Y <= y && y < p0.Y))
                    {
                        double crossX = p0.X + (y - p0.Y) * (p1.X - p0.X) / (p1.Y - p0.Y);
                        if (crossX > x)
                        {
                            crossings += 1;
                        }
                    }
                    continue;
                }

                CutArcParams ap = AcutGeometry.ArcParams(p0, p1, bulge);
                if (ap == null)
                {
                    if ((p0.Y <= y && y < p1.Y) || (p1.Y <= y && y < p0.Y))
                    {
                        double crossX = p0.X + (y - p0.Y) * (p1.X - p0.X) / (p1.Y - p0.Y);
                        if (crossX > x)
                        {
                            crossings += 1;
                        }
                    }
                    continue;
                }
                double cx = ap.Center.X;
                double cy = ap.Center.Y;
                double radius = ap.Radius;
                double startAngle = ap.StartAngle;
                double sweep = ap.Sweep;
                double absSweep = Math.Abs(sweep);
                if (radius <= 0.0 || absSweep < 1e-14)
                {
                    continue;
                }
                if (y < cy - radius - 1e-9 || y > cy + radius + 1e-9)
                {
                    continue;
                }

                // Split arc at vertical extrema (angle = +pi/2 and -pi/2) into y-monotonic pieces
                List<SplitPt> splitPts = new List<SplitPt>(4);
                splitPts.Add(new SplitPt(0.0, p0));
                double dExtTop = AcutGeometry.ArcSweepDelta(0.5 * Math.PI, startAngle, sweep, 1e-11);
                if (1e-11 < dExtTop && dExtTop < absSweep - 1e-11)
                {
                    splitPts.Add(new SplitPt(dExtTop / absSweep, new CutPoint(cx, cy + radius)));
                }
                double dExtBot = AcutGeometry.ArcSweepDelta(-0.5 * Math.PI, startAngle, sweep, 1e-11);
                if (1e-11 < dExtBot && dExtBot < absSweep - 1e-11)
                {
                    splitPts.Add(new SplitPt(dExtBot / absSweep, new CutPoint(cx, cy - radius)));
                }
                splitPts.Add(new SplitPt(1.0, p1));
                splitPts.Sort(CompareSplitPtByT);

                // Precompute the two candidate circle angles for this y
                double sine = Math.Max(-1.0, Math.Min(1.0, (y - cy) / radius));
                double baseAng = Math.Asin(sine);
                double candAng1 = Math.PI - baseAng;

                for (int k = 0; k < splitPts.Count - 1; k++)
                {
                    double ta = splitPts[k].T;
                    CutPoint pa = splitPts[k].P;
                    double tb = splitPts[k + 1].T;
                    CutPoint pb = splitPts[k + 1].P;
                    if (tb - ta <= 1e-12)
                    {
                        continue;
                    }
                    double ya = pa.Y;
                    double yb = pb.Y;
                    if (!((ya <= y && y < yb) || (yb <= y && y < ya)))
                    {
                        continue;
                    }
                    double tMid = 0.5 * (ta + tb);
                    bool hasBestAng = false;
                    double bestAng = 0.0;
                    double bestErr = 1e9;
                    for (int a = 0; a < 2; a++)
                    {
                        double ang = a == 0 ? baseAng : candAng1;
                        double d = AcutGeometry.ArcSweepDelta(ang, startAngle, sweep, 1e-7);
                        double tVal = d / absSweep;
                        if (ta - 1e-6 <= tVal && tVal <= tb + 1e-6)
                        {
                            double err = Math.Abs(tVal - tMid);
                            if (err < bestErr)
                            {
                                bestErr = err;
                                bestAng = ang;
                                hasBestAng = true;
                            }
                        }
                    }
                    double crossX;
                    if (!hasBestAng)
                    {
                        crossX = pa.X + (y - ya) * (pb.X - pa.X) / (yb - ya);
                    }
                    else
                    {
                        crossX = cx + radius * Math.Cos(bestAng);
                    }
                    if (crossX > x)
                    {
                        crossings += 1;
                    }
                }
            }
            return (crossings % 2) == 1;
        }

        public static bool InsidePoly(CutPoint pt, IList<CutPoint> V, IList<double> B)
        {
            return InsidePoly(pt, V, B, 16);
        }
    }
}
