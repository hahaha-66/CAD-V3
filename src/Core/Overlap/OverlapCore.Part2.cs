using System;
using System.Collections.Generic;

namespace PureCS.Core.Overlap
{
    public static partial class OverlapCore
    {
        internal sealed class GeomRecord
        {
            public string Kind;
            public string OrigType;
            public bool Closed;
            public int N;
            public double AnchorX;
            public double AnchorY;
            public OverlapPoint SegP0;
            public OverlapPoint SegP1;
            public double Cx;
            public double Cy;
            public double Diam;
            public bool HasBbox;
            public double MinX;
            public double MinY;
            public double MaxX;
            public double MaxY;
            public bool HasPerim;
            public double Perim;
            public List<OverlapVertexPair> Pairs;
            public List<OverlapVertexPair> RevPairs;
        }

        // V2 Source: src/overlap_cleanup_core.py:374-471 (_geom_record)
        internal static GeomRecord BuildGeomRecord(OverlapEntity entity)
        {
            string kind = (entity.Type ?? "").Trim().ToUpperInvariant();
            List<OverlapPoint> pts = FloatPoints(entity);
            if (string.Equals(kind, "LINE", StringComparison.Ordinal))
            {
                if (pts.Count != 2)
                {
                    return null;
                }
                if (Hypot(pts[1].X - pts[0].X, pts[1].Y - pts[0].Y) <= 1.0e-9)
                {
                    return null;
                }
                OverlapPoint p0 = pts[0];
                OverlapPoint p1 = pts[1];
                GeomRecord r = new GeomRecord();
                r.Kind = "SEG";
                r.OrigType = "LINE";
                r.Closed = false;
                r.N = 2;
                r.AnchorX = (p0.X + p1.X) * 0.5;
                r.AnchorY = (p0.Y + p1.Y) * 0.5;
                r.SegP0 = p0;
                r.SegP1 = p1;
                return r;
            }
            if (string.Equals(kind, "CIRCLE", StringComparison.Ordinal))
            {
                if (pts.Count != 2)
                {
                    return null;
                }
                double x1 = pts[0].X;
                double y1 = pts[0].Y;
                double x2 = pts[1].X;
                double y2 = pts[1].Y;
                double diam = Hypot(x2 - x1, y2 - y1);
                if (diam <= 1.0e-6)
                {
                    return null;
                }
                double cx = (x1 + x2) * 0.5;
                double cy = (y1 + y2) * 0.5;
                GeomRecord r = new GeomRecord();
                r.Kind = "CIRC";
                r.OrigType = "CIRCLE";
                r.Closed = true;
                r.N = 2;
                r.AnchorX = cx;
                r.AnchorY = cy;
                r.Cx = cx;
                r.Cy = cy;
                r.Diam = diam;
                return r;
            }
            if (string.Equals(kind, "ARC", StringComparison.Ordinal))
            {
                if (pts.Count != 2)
                {
                    return null;
                }
                List<double> buls = FloatBulges(entity, 2, false);
                if (Hypot(pts[1].X - pts[0].X, pts[1].Y - pts[0].Y) <= 1.0e-9
                    && Math.Abs(buls[0]) <= 1.0e-9)
                {
                    return null;
                }
                if (IsStraightBulge(pts[0], pts[1], buls[0], TOLERANCE))
                {
                    OverlapPoint p0 = pts[0];
                    OverlapPoint p1 = pts[1];
                    GeomRecord r = new GeomRecord();
                    r.Kind = "SEG";
                    r.OrigType = "ARC";
                    r.Closed = false;
                    r.N = 2;
                    r.AnchorX = (p0.X + p1.X) * 0.5;
                    r.AnchorY = (p0.Y + p1.Y) * 0.5;
                    r.SegP0 = p0;
                    r.SegP1 = p1;
                    return r;
                }
                List<OverlapVertexPair> pairs = VertexPairs(pts, buls);
                GeomRecord ar = new GeomRecord();
                ar.Kind = "ARC";
                ar.OrigType = "ARC";
                ar.Closed = false;
                ar.N = 2;
                ar.AnchorX = (pts[0].X + pts[1].X) * 0.5;
                ar.AnchorY = (pts[0].Y + pts[1].Y) * 0.5;
                ar.Pairs = pairs;
                ar.RevPairs = ReversePairs(pairs, false);
                return ar;
            }
            if (string.Equals(kind, "LWPOLYLINE", StringComparison.Ordinal))
            {
                if (pts.Count < 2)
                {
                    return null;
                }
                bool closed = entity.Closed;
                List<double> buls = FloatBulges(entity, pts.Count, closed);
                List<OverlapPoint> nPts;
                List<double> nBuls;
                NormalizePolyPairs(pts, buls, closed, TOLERANCE, BULGE_TOLERANCE, out nPts, out nBuls);
                if (nPts.Count < 2)
                {
                    return null;
                }
                if (nPts.Count == 2
                    && Hypot(nPts[1].X - nPts[0].X, nPts[1].Y - nPts[0].Y) <= 1.0e-9
                    && Math.Abs(nBuls[0]) <= 1.0e-9
                    && Math.Abs(nBuls[1]) <= 1.0e-9)
                {
                    return null;
                }
                // Cross-type canonicalization:
                // 1) Open 2-pt straight LWPOLYLINE == LINE ("SEG")
                if (!closed && nPts.Count == 2 && IsStraightBulge(nPts[0], nPts[1], nBuls[0], TOLERANCE))
                {
                    OverlapPoint p0 = nPts[0];
                    OverlapPoint p1 = nPts[1];
                    GeomRecord r = new GeomRecord();
                    r.Kind = "SEG";
                    r.OrigType = "LWPOLYLINE";
                    r.Closed = false;
                    r.N = 2;
                    r.AnchorX = (p0.X + p1.X) * 0.5;
                    r.AnchorY = (p0.Y + p1.Y) * 0.5;
                    r.SegP0 = p0;
                    r.SegP1 = p1;
                    return r;
                }
                // 2) Open 2-pt single-arc LWPOLYLINE == ARC ("ARC")
                if (!closed && nPts.Count == 2 && !IsStraightBulge(nPts[0], nPts[1], nBuls[0], TOLERANCE))
                {
                    OverlapPoint p0 = nPts[0];
                    OverlapPoint p1 = nPts[1];
                    List<double> arcBuls = new List<double>(2);
                    arcBuls.Add(nBuls[0]);
                    arcBuls.Add(0.0);
                    List<OverlapVertexPair> pairs = VertexPairs(nPts, arcBuls);
                    GeomRecord ar = new GeomRecord();
                    ar.Kind = "ARC";
                    ar.OrigType = "LWPOLYLINE";
                    ar.Closed = false;
                    ar.N = 2;
                    ar.AnchorX = (p0.X + p1.X) * 0.5;
                    ar.AnchorY = (p0.Y + p1.Y) * 0.5;
                    ar.Pairs = pairs;
                    ar.RevPairs = ReversePairs(pairs, false);
                    return ar;
                }
                // 3) Closed full-circle LWPOLYLINE == CIRCLE ("CIRC")
                if (closed)
                {
                    double ccx;
                    double ccy;
                    double cdiam;
                    if (ClosedPolyAsCircle(nPts, nBuls, TOLERANCE, BULGE_TOLERANCE, out ccx, out ccy, out cdiam))
                    {
                        GeomRecord cr = new GeomRecord();
                        cr.Kind = "CIRC";
                        cr.OrigType = "LWPOLYLINE";
                        cr.Closed = true;
                        cr.N = 2;
                        cr.AnchorX = ccx;
                        cr.AnchorY = ccy;
                        cr.Cx = ccx;
                        cr.Cy = ccy;
                        cr.Diam = cdiam;
                        return cr;
                    }
                }
                double minX = nPts[0].X;
                double maxX = nPts[0].X;
                double minY = nPts[0].Y;
                double maxY = nPts[0].Y;
                for (int i = 1; i < nPts.Count; i++)
                {
                    double px = nPts[i].X;
                    double py = nPts[i].Y;
                    if (px < minX) minX = px;
                    if (px > maxX) maxX = px;
                    if (py < minY) minY = py;
                    if (py > maxY) maxY = py;
                }
                double anchorX = (minX + maxX) * 0.5;
                double anchorY = (minY + maxY) * 0.5;
                int nCnt = nPts.Count;
                int segCnt = closed ? nCnt : (nCnt - 1);
                double perim = 0.0;
                for (int i = 0; i < segCnt; i++)
                {
                    OverlapPoint p0 = nPts[i];
                    OverlapPoint p1 = nPts[(i + 1) % nCnt];
                    perim += Hypot(p1.X - p0.X, p1.Y - p0.Y);
                }
                List<OverlapVertexPair> polyPairs = VertexPairs(nPts, nBuls);
                GeomRecord pr = new GeomRecord();
                pr.Kind = "POLY";
                pr.OrigType = "LWPOLYLINE";
                pr.Closed = closed;
                pr.N = nCnt;
                pr.AnchorX = anchorX;
                pr.AnchorY = anchorY;
                pr.HasBbox = true;
                pr.MinX = minX;
                pr.MinY = minY;
                pr.MaxX = maxX;
                pr.MaxY = maxY;
                pr.HasPerim = true;
                pr.Perim = perim;
                pr.Pairs = polyPairs;
                pr.RevPairs = ReversePairs(polyPairs, closed);
                return pr;
            }
            return null;
        }

        // V2 Source: src/overlap_cleanup_core.py:474-475 (_pt_close)
        internal static bool PtClose(OverlapPoint a, OverlapPoint b, double tol)
        {
            return Math.Abs(a.X - b.X) <= tol && Math.Abs(a.Y - b.Y) <= tol;
        }

        // V2 Source: src/overlap_cleanup_core.py:478-488 (_edge_bulge_match)
        internal static bool EdgeBulgeMatch(
            OverlapPoint p0,
            OverlapPoint p1,
            double ba,
            OverlapPoint q0,
            OverlapPoint q1,
            double bb,
            double tol,
            double btol)
        {
            if (Math.Abs(ba - bb) <= 1.0e-9)
            {
                return true;
            }
            if (IsStraightBulge(p0, p1, ba, tol) && IsStraightBulge(q0, q1, bb, tol))
            {
                return true;
            }
            if (ba * bb < 0.0 && !(IsStraightBulge(p0, p1, ba, tol) || IsStraightBulge(q0, q1, bb, tol)))
            {
                return false;
            }
            OverlapPoint ma = ArcPointAt(p0, p1, ba, 0.5);
            OverlapPoint mb = ArcPointAt(q0, q1, bb, 0.5);
            return Math.Abs(ma.X - mb.X) <= tol * 2.0 && Math.Abs(ma.Y - mb.Y) <= tol * 2.0;
        }

        // V2 Source: src/overlap_cleanup_core.py:491-543 (_pairs_match_rotated)
        internal static bool PairsMatchRotated(
            List<OverlapVertexPair> seqA,
            List<OverlapVertexPair> seqB,
            bool closed,
            double tol,
            double btol)
        {
            int n = seqA.Count;
            if (n != seqB.Count)
            {
                return false;
            }
            if (!closed)
            {
                for (int i = 0; i < n; i++)
                {
                    if (!PtClose(seqA[i].Point, seqB[i].Point, tol))
                    {
                        return false;
                    }
                    if (i < n - 1)
                    {
                        if (!EdgeBulgeMatch(
                            seqA[i].Point, seqA[i + 1].Point, seqA[i].Bulge,
                            seqB[i].Point, seqB[i + 1].Point, seqB[i].Bulge,
                            tol, btol))
                        {
                            return false;
                        }
                    }
                }
                return true;
            }
            // Pick the most distinctive vertex (farthest from centroid) as rotation anchor.
            double sumX = 0.0;
            double sumY = 0.0;
            for (int i = 0; i < n; i++)
            {
                sumX += seqA[i].Point.X;
                sumY += seqA[i].Point.Y;
            }
            double cx = sumX / (double)n;
            double cy = sumY / (double)n;
            int anchorIdx = 0;
            double bestD2 = (seqA[0].Point.X - cx) * (seqA[0].Point.X - cx)
                + (seqA[0].Point.Y - cy) * (seqA[0].Point.Y - cy);
            double bestAbsB = Math.Abs(seqA[0].Bulge);
            for (int idx = 1; idx < n; idx++)
            {
                double dx = seqA[idx].Point.X - cx;
                double dy = seqA[idx].Point.Y - cy;
                double d2 = dx * dx + dy * dy;
                double ab = Math.Abs(seqA[idx].Bulge);
                if (d2 > bestD2 || (d2 == bestD2 && ab > bestAbsB))
                {
                    anchorIdx = idx;
                    bestD2 = d2;
                    bestAbsB = ab;
                }
            }
            OverlapPoint targetPt = seqA[anchorIdx].Point;
            double targetB = seqA[anchorIdx].Bulge;
            OverlapPoint targetNxt = seqA[(anchorIdx + 1) % n].Point;
            for (int bIdx = 0; bIdx < n; bIdx++)
            {
                if (!PtClose(targetPt, seqB[bIdx].Point, tol))
                {
                    continue;
                }
                if (!PtClose(targetNxt, seqB[(bIdx + 1) % n].Point, tol))
                {
                    continue;
                }
                if (!EdgeBulgeMatch(
                    targetPt, targetNxt, targetB,
                    seqB[bIdx].Point, seqB[(bIdx + 1) % n].Point, seqB[bIdx].Bulge,
                    tol, btol))
                {
                    continue;
                }
                bool ok = true;
                for (int k = 1; k < n; k++)
                {
                    int ia = (anchorIdx + k) % n;
                    int ib = (bIdx + k) % n;
                    OverlapPoint pa = seqA[ia].Point;
                    double ba = seqA[ia].Bulge;
                    OverlapPoint pb = seqB[ib].Point;
                    double bb = seqB[ib].Bulge;
                    if (!PtClose(pa, pb, tol))
                    {
                        ok = false;
                        break;
                    }
                    OverlapPoint paN = seqA[(ia + 1) % n].Point;
                    OverlapPoint pbN = seqB[(ib + 1) % n].Point;
                    if (!EdgeBulgeMatch(pa, paN, ba, pb, pbN, bb, tol, btol))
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

        // V2 Source: src/overlap_cleanup_core.py:546-574 (_geoms_equal)
        internal static bool GeomsEqual(GeomRecord a, GeomRecord b, double tol, double btol)
        {
            if (!string.Equals(a.Kind, b.Kind, StringComparison.Ordinal)
                || a.Closed != b.Closed
                || a.N != b.N)
            {
                return false;
            }
            string kind = a.Kind;
            if (string.Equals(kind, "SEG", StringComparison.Ordinal))
            {
                OverlapPoint a0 = a.SegP0;
                OverlapPoint a1 = a.SegP1;
                OverlapPoint b0 = b.SegP0;
                OverlapPoint b1 = b.SegP1;
                return (PtClose(a0, b0, tol) && PtClose(a1, b1, tol))
                    || (PtClose(a0, b1, tol) && PtClose(a1, b0, tol));
            }
            if (string.Equals(kind, "CIRC", StringComparison.Ordinal))
            {
                return Math.Abs(a.Cx - b.Cx) <= tol
                    && Math.Abs(a.Cy - b.Cy) <= tol
                    && Math.Abs(a.Diam - b.Diam) <= tol * 2.0;
            }
            if (string.Equals(kind, "ARC", StringComparison.Ordinal)
                || string.Equals(kind, "POLY", StringComparison.Ordinal))
            {
                if (string.Equals(kind, "POLY", StringComparison.Ordinal))
                {
                    if (a.HasBbox && b.HasBbox)
                    {
                        if (Math.Abs(a.MinX - b.MinX) > tol
                            || Math.Abs(a.MinY - b.MinY) > tol
                            || Math.Abs(a.MaxX - b.MaxX) > tol
                            || Math.Abs(a.MaxY - b.MaxY) > tol)
                        {
                            return false;
                        }
                    }
                    if (a.HasPerim && b.HasPerim)
                    {
                        if (Math.Abs(a.Perim - b.Perim) > tol * 3.0 * Math.Max(1, a.N))
                        {
                            return false;
                        }
                    }
                }
                return PairsMatchRotated(a.Pairs, b.Pairs, a.Closed, tol, btol)
                    || PairsMatchRotated(a.Pairs, b.RevPairs, a.Closed, tol, btol);
            }
            return false;
        }

        // V2 Source: src/overlap_cleanup_core.py:577-637 (_geom_sweep_bounds)
        internal static void GeomSweepBounds(GeomRecord geom, out double outMinX, out double outMaxX)
        {
            string kind = geom.Kind;
            if (string.Equals(kind, "SEG", StringComparison.Ordinal))
            {
                OverlapPoint p0 = geom.SegP0;
                OverlapPoint p1 = geom.SegP1;
                if (p0.X <= p1.X)
                {
                    outMinX = p0.X;
                    outMaxX = p1.X;
                }
                else
                {
                    outMinX = p1.X;
                    outMaxX = p0.X;
                }
                return;
            }
            if (string.Equals(kind, "CIRC", StringComparison.Ordinal))
            {
                double radius = geom.Diam * 0.5;
                outMinX = geom.Cx - radius;
                outMaxX = geom.Cx + radius;
                return;
            }
            if (string.Equals(kind, "ARC", StringComparison.Ordinal))
            {
                List<OverlapVertexPair> pairs = geom.Pairs;
                if (pairs == null || pairs.Count < 2)
                {
                    outMinX = geom.AnchorX;
                    outMaxX = geom.AnchorX;
                    return;
                }
                OverlapPoint p0 = pairs[0].Point;
                double b0 = pairs[0].Bulge;
                OverlapPoint p1 = pairs[1].Point;
                double cx;
                double cy;
                double radius;
                double sweep;
                if (!ArcCircleParams(p0, p1, b0, out cx, out cy, out radius, out sweep))
                {
                    if (p0.X <= p1.X)
                    {
                        outMinX = p0.X;
                        outMaxX = p1.X;
                    }
                    else
                    {
                        outMinX = p1.X;
                        outMaxX = p0.X;
                    }
                    return;
                }
                outMinX = cx - radius;
                outMaxX = cx + radius;
                return;
            }
            List<OverlapVertexPair> polyPairs = geom.Pairs;
            if (polyPairs == null || polyPairs.Count == 0)
            {
                outMinX = geom.AnchorX;
                outMaxX = geom.AnchorX;
                return;
            }
            int m = polyPairs.Count;
            bool closed = geom.Closed;
            int segCnt = closed ? m : m - 1;
            bool hasMinMax = false;
            double minX = 0.0;
            double maxX = 0.0;
            for (int i = 0; i < segCnt; i++)
            {
                OverlapPoint p0 = polyPairs[i].Point;
                double b0 = polyPairs[i].Bulge;
                OverlapPoint p1 = polyPairs[(i + 1) % m].Point;
                double lo;
                double hi;
                if (p0.X <= p1.X)
                {
                    lo = p0.X;
                    hi = p1.X;
                }
                else
                {
                    lo = p1.X;
                    hi = p0.X;
                }
                if (Math.Abs(b0) > BULGE_TOLERANCE)
                {
                    double cx;
                    double cy;
                    double radius;
                    double sweep;
                    if (ArcCircleParams(p0, p1, b0, out cx, out cy, out radius, out sweep))
                    {
                        double arcLo = cx - radius;
                        double arcHi = cx + radius;
                        if (arcLo < lo) lo = arcLo;
                        if (arcHi > hi) hi = arcHi;
                    }
                }
                if (!hasMinMax || lo < minX) minX = lo;
                if (!hasMinMax || hi > maxX) maxX = hi;
                hasMinMax = true;
            }
            if (!hasMinMax)
            {
                outMinX = geom.AnchorX;
                outMaxX = geom.AnchorX;
                return;
            }
            outMinX = minX;
            outMaxX = maxX;
        }

        private struct StyleKey : IEquatable<StyleKey>
        {
            public readonly string LayerUpper;
            public readonly int Color;
            public readonly int TrueColor;

            public StyleKey(string layerUpper, int color, int trueColor)
            {
                LayerUpper = layerUpper;
                Color = color;
                TrueColor = trueColor;
            }

            public bool Equals(StyleKey other)
            {
                return Color == other.Color
                    && TrueColor == other.TrueColor
                    && string.Equals(LayerUpper, other.LayerUpper, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                if (!(obj is StyleKey))
                {
                    return false;
                }
                return Equals((StyleKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = LayerUpper != null ? StringComparer.Ordinal.GetHashCode(LayerUpper) : 0;
                    h = (h * 397) ^ Color;
                    h = (h * 397) ^ TrueColor;
                    return h;
                }
            }
        }

        private struct BucketKey : IEquatable<BucketKey>
        {
            public readonly string Kind;
            public readonly string LayerUpper;
            public readonly int Color;
            public readonly int TrueColor;
            public readonly int ClosedFlag;
            public readonly int N;
            public readonly long Gs;
            public readonly long Gx;
            public readonly long Gy;

            public BucketKey(
                string kind,
                string layerUpper,
                int color,
                int trueColor,
                int closedFlag,
                int n,
                long gs,
                long gx,
                long gy)
            {
                Kind = kind;
                LayerUpper = layerUpper;
                Color = color;
                TrueColor = trueColor;
                ClosedFlag = closedFlag;
                N = n;
                Gs = gs;
                Gx = gx;
                Gy = gy;
            }

            public bool Equals(BucketKey other)
            {
                return Color == other.Color
                    && TrueColor == other.TrueColor
                    && ClosedFlag == other.ClosedFlag
                    && N == other.N
                    && Gs == other.Gs
                    && Gx == other.Gx
                    && Gy == other.Gy
                    && string.Equals(Kind, other.Kind, StringComparison.Ordinal)
                    && string.Equals(LayerUpper, other.LayerUpper, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                if (!(obj is BucketKey))
                {
                    return false;
                }
                return Equals((BucketKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Kind != null ? StringComparer.Ordinal.GetHashCode(Kind) : 0;
                    h = (h * 397) ^ (LayerUpper != null ? StringComparer.Ordinal.GetHashCode(LayerUpper) : 0);
                    h = (h * 397) ^ Color;
                    h = (h * 397) ^ TrueColor;
                    h = (h * 397) ^ ClosedFlag;
                    h = (h * 397) ^ N;
                    h = (h * 397) ^ Gs.GetHashCode();
                    h = (h * 397) ^ Gx.GetHashCode();
                    h = (h * 397) ^ Gy.GetHashCode();
                    return h;
                }
            }
        }

        private struct CircleBucketKey : IEquatable<CircleBucketKey>
        {
            public readonly long Bx;
            public readonly long By;
            public readonly long Br;

            public CircleBucketKey(long bx, long by, long br)
            {
                Bx = bx;
                By = by;
                Br = br;
            }

            public bool Equals(CircleBucketKey other)
            {
                return Bx == other.Bx && By == other.By && Br == other.Br;
            }

            public override bool Equals(object obj)
            {
                if (!(obj is CircleBucketKey))
                {
                    return false;
                }
                return Equals((CircleBucketKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Bx.GetHashCode();
                    h = (h * 397) ^ By.GetHashCode();
                    h = (h * 397) ^ Br.GetHashCode();
                    return h;
                }
            }
        }

        private struct Interval
        {
            public double Start;
            public double End;

            public Interval(double start, double end)
            {
                Start = start;
                End = end;
            }
        }

        private struct SweepEntry
        {
            public double MinX;
            public int GroupIndex;

            public SweepEntry(double minX, int groupIndex)
            {
                MinX = minX;
                GroupIndex = groupIndex;
            }
        }

        private sealed class GroupRecord
        {
            public OverlapSignature Signature;
            public string Type;
            public string Layer;
            public int Color;
            public int TrueColor;
            public GeomRecord Geom;
            public List<string> Handles;
            public Dictionary<string, string> HandleTypes;
            public string Keep;
        }

        private sealed class SegItem
        {
            public double Theta;
            public double T0;
            public double T1;
            public double SegLen;
            public int Prio;
            public string Handle;
            public GroupRecord Rec;
            public OverlapPoint P0;
            public OverlapPoint P1;
            public double X0;
            public double X1;
            public double Y0;
            public double Y1;
        }

        private sealed class CircItem
        {
            public double Cx;
            public double Cy;
            public double R;
            public double A0;
            public double Sweep;
            public int Prio;
            public string Handle;
            public GroupRecord Rec;
        }

        private sealed class SubsumedEntry
        {
            public string Handle;
            public GroupRecord Rec;
            public string Reason;

            public SubsumedEntry(string handle, GroupRecord rec, string reason)
            {
                Handle = handle;
                Rec = rec;
                Reason = reason;
            }
        }

        private sealed class SegMinHeap
        {
            private readonly List<double> _keys;
            private readonly List<SegItem> _vals;

            public SegMinHeap()
            {
                _keys = new List<double>();
                _vals = new List<SegItem>();
            }

            public int Count
            {
                get { return _keys.Count; }
            }

            public double PeekKey()
            {
                return _keys[0];
            }

            public void Push(double key, SegItem val)
            {
                _keys.Add(key);
                _vals.Add(val);
                int i = _keys.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) >> 1;
                    if (_keys[parent] <= _keys[i])
                    {
                        break;
                    }
                    Swap(i, parent);
                    i = parent;
                }
            }

            public void Pop()
            {
                int last = _keys.Count - 1;
                if (last == 0)
                {
                    _keys.RemoveAt(0);
                    _vals.RemoveAt(0);
                    return;
                }
                _keys[0] = _keys[last];
                _vals[0] = _vals[last];
                _keys.RemoveAt(last);
                _vals.RemoveAt(last);
                int i = 0;
                int count = _keys.Count;
                while (true)
                {
                    int left = (i << 1) + 1;
                    int right = left + 1;
                    int smallest = i;
                    if (left < count && _keys[left] < _keys[smallest])
                    {
                        smallest = left;
                    }
                    if (right < count && _keys[right] < _keys[smallest])
                    {
                        smallest = right;
                    }
                    if (smallest == i)
                    {
                        break;
                    }
                    Swap(i, smallest);
                    i = smallest;
                }
            }

            public SegItem GetItem(int index)
            {
                return _vals[index];
            }

            private void Swap(int a, int b)
            {
                double tk = _keys[a];
                _keys[a] = _keys[b];
                _keys[b] = tk;
                SegItem tv = _vals[a];
                _vals[a] = _vals[b];
                _vals[b] = tv;
            }
        }

        private static int CompareIntervals(Interval a, Interval b)
        {
            int c = a.Start.CompareTo(b.Start);
            if (c != 0)
            {
                return c;
            }
            return a.End.CompareTo(b.End);
        }

        // V2 Source: src/overlap_cleanup_core.py:640-651 (_merge_intervals)
        private static List<Interval> MergeIntervals(List<Interval> intervals, double tol)
        {
            if (intervals == null || intervals.Count == 0)
            {
                return new List<Interval>();
            }
            List<Interval> ordered = new List<Interval>(intervals);
            ordered.Sort(CompareIntervals);
            List<Interval> merged = new List<Interval>();
            merged.Add(ordered[0]);
            for (int i = 1; i < ordered.Count; i++)
            {
                Interval cur = ordered[i];
                int last = merged.Count - 1;
                Interval top = merged[last];
                if (cur.Start <= top.End + tol)
                {
                    if (cur.End > top.End)
                    {
                        top.End = cur.End;
                        merged[last] = top;
                    }
                }
                else
                {
                    merged.Add(cur);
                }
            }
            return merged;
        }

        // V2 Source: src/overlap_cleanup_core.py:654-660 (_interval_covered)
        private static bool IntervalCovered(List<Interval> merged, double lo, double hi, double tol)
        {
            for (int i = 0; i < merged.Count; i++)
            {
                Interval iv = merged[i];
                if (iv.Start <= lo + tol && iv.End >= hi - tol)
                {
                    return true;
                }
                if (iv.Start > lo + tol)
                {
                    break;
                }
            }
            return false;
        }

        // V2 Source: src/overlap_cleanup_core.py:663-688 (_line_canon_params)
        private static bool LineCanonParams(
            OverlapPoint p0,
            OverlapPoint p1,
            bool hasOrigin,
            double ox,
            double oy,
            out double theta,
            out double dPerp,
            out double t0,
            out double t1)
        {
            theta = 0.0;
            dPerp = 0.0;
            t0 = 0.0;
            t1 = 0.0;
            double x0 = hasOrigin ? (p0.X - ox) : p0.X;
            double y0 = hasOrigin ? (p0.Y - oy) : p0.Y;
            double x1 = hasOrigin ? (p1.X - ox) : p1.X;
            double y1 = hasOrigin ? (p1.Y - oy) : p1.Y;
            double dx = x1 - x0;
            double dy = y1 - y0;
            double length = Hypot(dx, dy);
            if (length <= 1.0e-9)
            {
                return false;
            }
            theta = Math.Atan2(dy, dx);
            if (theta < 0.0)
            {
                theta += Math.PI;
            }
            if (theta >= Math.PI - 1.0e-9)
            {
                theta = 0.0;
            }
            double ct = Math.Cos(theta);
            double st = Math.Sin(theta);
            dPerp = -x0 * st + y0 * ct;
            t0 = x0 * ct + y0 * st;
            t1 = x1 * ct + y1 * st;
            if (t0 > t1)
            {
                double tmp = t0;
                t0 = t1;
                t1 = tmp;
            }
            return true;
        }

        // V2 Source: src/overlap_cleanup_core.py:691-705 (_shorter_seg_perp_dist)
        private static double ShorterSegPerpDist(
            OverlapPoint sp0,
            OverlapPoint sp1,
            double segLen,
            OverlapPoint cp0,
            OverlapPoint cp1,
            double clen)
        {
            OverlapPoint a0;
            OverlapPoint a1;
            OverlapPoint b0;
            OverlapPoint b1;
            double blen;
            if (segLen <= clen)
            {
                a0 = sp0;
                a1 = sp1;
                b0 = cp0;
                b1 = cp1;
                blen = clen;
            }
            else
            {
                a0 = cp0;
                a1 = cp1;
                b0 = sp0;
                b1 = sp1;
                blen = segLen;
            }
            if (blen <= 1.0e-12)
            {
                return double.PositiveInfinity;
            }
            double ux = (b1.X - b0.X) / blen;
            double uy = (b1.Y - b0.Y) / blen;
            double d0 = Math.Abs((a0.X - b0.X) * (-uy) + (a0.Y - b0.Y) * ux);
            double d1 = Math.Abs((a1.X - b0.X) * (-uy) + (a1.Y - b0.Y) * ux);
            return d0 >= d1 ? d0 : d1;
        }

    }
}
