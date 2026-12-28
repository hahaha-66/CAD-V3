using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Overlap
{
    public delegate void OverlapCancelCheck(string message);

    public sealed class OverlapPoint
    {
        public double X;
        public double Y;

        public OverlapPoint()
        {
        }

        public OverlapPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class OverlapVertexPair
    {
        public OverlapPoint Point;
        public double Bulge;

        public OverlapVertexPair()
        {
        }

        public OverlapVertexPair(OverlapPoint point, double bulge)
        {
            Point = point;
            Bulge = bulge;
        }
    }

    public sealed class OverlapEntity
    {
        public string Handle;
        public string Type;
        public string Layer;
        public bool HasEff;
        public int? Eff;
        public bool HasColor;
        public int? Color;
        public int? TrueColor;
        public int? TrueColorAlt;
        public bool Closed;
        public bool InBlock;
        public bool HasInvalidPoint;
        public List<OverlapPoint> Points;
        public List<double> Bulges;

        public OverlapEntity()
        {
            Handle = "";
            Type = "";
            Layer = "";
            Color = 7;
            Points = new List<OverlapPoint>();
            Bulges = new List<double>();
        }
    }

    public sealed class OverlapSignature
    {
        public string Kind;
        public string LayerUpper;
        public int Color;
        public int TrueColor;
        public int ClosedFlag;
        public int N;

        public OverlapSignature(string kind, string layerUpper, int color, int trueColor, int closedFlag, int n)
        {
            Kind = kind;
            LayerUpper = layerUpper;
            Color = color;
            TrueColor = trueColor;
            ClosedFlag = closedFlag;
            N = n;
        }
    }

    public sealed class OverlapPlanItem
    {
        public OverlapSignature Signature;
        public string Type;
        public string Layer;
        public int Color;
        public int TrueColor;
        public string Keep;
        public List<string> Delete;
        public int Count;
        public bool Subsumed;
        public string Reason;

        public OverlapPlanItem()
        {
            Type = "";
            Layer = "";
            Keep = "";
            Delete = new List<string>();
            Reason = "";
        }
    }

    public sealed class OverlapSkippedItem
    {
        public string Handle;
        public string Reason;

        public OverlapSkippedItem(string handle, string reason)
        {
            Handle = handle;
            Reason = reason;
        }
    }

    public sealed class OverlapPlan
    {
        public List<OverlapPlanItem> Items;
        public List<string> DeleteHandles;
        public int GroupCount;
        public int DeleteCount;
        public int SubsumedCount;
        public int ScannedCount;
        public List<OverlapSkippedItem> Skipped;
        public List<string> Problems;

        public OverlapPlan()
        {
            Items = new List<OverlapPlanItem>();
            DeleteHandles = new List<string>();
            Skipped = new List<OverlapSkippedItem>();
            Problems = new List<string>();
        }
    }

    /// <summary>
    /// Strict 1:1 pure-math port of V2 src/overlap_cleanup_core.py.
    /// Zero AutoCAD / COM / UI dependencies.
    /// </summary>
    public static partial class OverlapCore
    {
        // V2 Source: src/overlap_cleanup_core.py:21-24 (constants)
        public const double TOLERANCE = 1.0e-5;
        public const double BULGE_TOLERANCE = 1.0e-5;
        public const double COARSE_CELL = 1.0e-2;
        public static readonly string[] SUPPORTED_TYPES = new string[]
        {
            "LINE", "CIRCLE", "ARC", "LWPOLYLINE"
        };

        private static bool IsSupportedType(string kind)
        {
            for (int i = 0; i < SUPPORTED_TYPES.Length; i++)
            {
                if (string.Equals(SUPPORTED_TYPES[i], kind, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double Hypot(double x, double y)
        {
            double ax = Math.Abs(x);
            double ay = Math.Abs(y);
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
                double t = ax;
                ax = ay;
                ay = t;
            }
            if (ax == 0.0)
            {
                return 0.0;
            }
            double r = ay / ax;
            return ax * Math.Sqrt(1.0 + r * r);
        }

        private static int PyMod(int a, int b)
        {
            int r = a % b;
            if (r < 0)
            {
                r += b;
            }
            return r;
        }

        private static double PyMod(double a, double b)
        {
            double r = a % b;
            if (r < 0.0)
            {
                r += b;
                if (r >= b)
                {
                    r = 0.0;
                }
            }
            return r;
        }

        private static long FloorToLong(double value)
        {
            return (long)Math.Floor(value);
        }

        // V2 Source: src/acut_geometry.py:15-30 (arc_params)
        private static bool ArcParams(
            OverlapPoint p0,
            OverlapPoint p1,
            double bulge,
            out double cx,
            out double cy,
            out double radius,
            out double startAngle,
            out double sweep)
        {
            cx = 0.0;
            cy = 0.0;
            radius = 0.0;
            startAngle = 0.0;
            sweep = 0.0;
            if (Math.Abs(bulge) < 1.0e-14)
            {
                return false;
            }
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double chord = Hypot(dx, dy);
            if (chord < 1.0e-12)
            {
                return false;
            }
            double ux = dx / chord;
            double uy = dy / chord;
            double offset = chord * (1.0 - bulge * bulge) / (4.0 * bulge);
            radius = Hypot(chord * 0.5, offset);
            double mx = (p0.X + p1.X) * 0.5;
            double my = (p0.Y + p1.Y) * 0.5;
            cx = mx - uy * offset;
            cy = my + ux * offset;
            startAngle = Math.Atan2(p0.Y - cy, p0.X - cx);
            sweep = 4.0 * Math.Atan(bulge);
            return true;
        }

        // V2 Source: src/acut_geometry.py:116-141 (arc_point_at)
        internal static OverlapPoint ArcPointAt(OverlapPoint p0, OverlapPoint p1, double bulge, double t)
        {
            if (t <= 0.0)
            {
                return new OverlapPoint(p0.X, p0.Y);
            }
            if (t >= 1.0)
            {
                return new OverlapPoint(p1.X, p1.Y);
            }
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            if (Math.Abs(bulge) < 1.0e-12)
            {
                return new OverlapPoint(p0.X + t * dx, p0.Y + t * dy);
            }
            if (Math.Abs(bulge) < 1.0e-5)
            {
                double chord = Hypot(dx, dy);
                if (chord < 1.0e-12)
                {
                    return new OverlapPoint(p0.X, p0.Y);
                }
                double theta = 4.0 * Math.Atan(bulge);
                double den = Math.Sin(0.5 * theta);
                if (Math.Abs(den) <= 1.0e-15)
                {
                    return new OverlapPoint(p0.X + t * dx, p0.Y + t * dy);
                }
                double k = (Math.Sin(0.5 * t * theta) * Math.Sin(0.5 * (1.0 - t) * theta)) / den;
                return new OverlapPoint(p0.X + t * dx + k * dy, p0.Y + t * dy - k * dx);
            }
            double cx;
            double cy;
            double r;
            double a0;
            double th;
            if (!ArcParams(p0, p1, bulge, out cx, out cy, out r, out a0, out th))
            {
                return new OverlapPoint(p0.X + t * dx, p0.Y + t * dy);
            }
            double ang = a0 + th * t;
            return new OverlapPoint(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang));
        }

        // V2 Source: src/overlap_cleanup_core.py:27-35 (_is_block_entity)
        internal static bool IsBlockEntity(OverlapEntity entity)
        {
            if (entity == null)
            {
                return true;
            }
            if (entity.InBlock)
            {
                return true;
            }
            string rawH = (entity.Handle ?? "").Trim().ToUpperInvariant();
            if (rawH.StartsWith("BLK_", StringComparison.Ordinal))
            {
                return true;
            }
            return false;
        }

        // V2 Source: src/overlap_cleanup_core.py:38-44 (_handle)
        internal static string NormalizeHandle(string value)
        {
            string s = (value ?? "").Trim().ToUpperInvariant();
            if (s.Length == 0)
            {
                return "";
            }
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                bool ok = (ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'F');
                if (!ok)
                {
                    return "";
                }
            }
            return s;
        }

        // V2 Source: src/overlap_cleanup_core.py:47-51 (_handle_order)
        internal static ulong HandleOrder(string value)
        {
            string s = (value ?? "").Trim().ToUpperInvariant();
            ulong parsed;
            if (ulong.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return 0UL;
        }

        private static string HandleOrderKey(string value)
        {
            string s = (value ?? "").Trim().ToUpperInvariant();
            if (s.Length == 0)
            {
                return "0";
            }
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                bool ok = (ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'F');
                if (!ok)
                {
                    return "0";
                }
            }
            int start = 0;
            while (start < s.Length - 1 && s[start] == '0')
            {
                start++;
            }
            return s.Substring(start);
        }

        private static int CompareHandleOrder(string a, string b)
        {
            string ka = HandleOrderKey(a);
            string kb = HandleOrderKey(b);
            if (ka.Length != kb.Length)
            {
                return ka.Length < kb.Length ? -1 : 1;
            }
            return string.CompareOrdinal(ka, kb);
        }

        // V2 Source: src/overlap_cleanup_core.py:54-62 (_true_color)
        internal static int ExtractTrueColor(OverlapEntity entity)
        {
            if (entity == null)
            {
                return 0;
            }
            int tc = 0;
            if (entity.TrueColor.HasValue)
            {
                tc = entity.TrueColor.Value;
            }
            else if (entity.TrueColorAlt.HasValue)
            {
                tc = entity.TrueColorAlt.Value;
            }
            return tc > 0 ? tc : 0;
        }

        // V2 Source: src/overlap_cleanup_core.py:65-78 (_float_points)
        internal static List<OverlapPoint> FloatPoints(OverlapEntity entity)
        {
            List<OverlapPoint> points = new List<OverlapPoint>();
            if (entity == null || entity.HasInvalidPoint || entity.Points == null)
            {
                return points;
            }
            for (int i = 0; i < entity.Points.Count; i++)
            {
                OverlapPoint pt = entity.Points[i];
                if (pt == null)
                {
                    continue;
                }
                if (!(IsFinite(pt.X) && IsFinite(pt.Y)))
                {
                    return new List<OverlapPoint>();
                }
                points.Add(new OverlapPoint(pt.X, pt.Y));
            }
            return points;
        }

        // V2 Source: src/overlap_cleanup_core.py:81-98 (_float_bulges)
        internal static List<double> FloatBulges(OverlapEntity entity, int count, bool closed)
        {
            List<double> values = new List<double>(count);
            List<double> raw = (entity != null && entity.Bulges != null) ? entity.Bulges : null;
            for (int i = 0; i < count; i++)
            {
                double bulge = 0.0;
                if (raw != null && i < raw.Count)
                {
                    double candidate = raw[i];
                    if (IsFinite(candidate))
                    {
                        bulge = candidate;
                    }
                }
                if (Math.Abs(bulge) <= 1.0e-12)
                {
                    bulge = 0.0;
                }
                values.Add(bulge);
            }
            if (!closed && values.Count > 0)
            {
                values[values.Count - 1] = 0.0;
            }
            return values;
        }

        // V2 Source: src/overlap_cleanup_core.py:101-103 (_vertex_pairs)
        internal static List<OverlapVertexPair> VertexPairs(List<OverlapPoint> points, List<double> bulges)
        {
            List<OverlapVertexPair> pairs = new List<OverlapVertexPair>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                pairs.Add(new OverlapVertexPair(points[i], bulges[i]));
            }
            return pairs;
        }

        // V2 Source: src/overlap_cleanup_core.py:106-130 (_reverse)
        internal static List<OverlapVertexPair> ReversePairs(List<OverlapVertexPair> pairs, bool closed)
        {
            int count = pairs.Count;
            if (count < 2)
            {
                return new List<OverlapVertexPair>(pairs);
            }
            List<OverlapPoint> reversedPoints = new List<OverlapPoint>(count);
            for (int i = count - 1; i >= 0; i--)
            {
                reversedPoints.Add(pairs[i].Point);
            }
            List<OverlapVertexPair> result = new List<OverlapVertexPair>(count);
            if (closed)
            {
                for (int i = 0; i < count; i++)
                {
                    int source = PyMod(count - i - 2, count);
                    double bulge = pairs[source].Bulge;
                    result.Add(new OverlapVertexPair(
                        reversedPoints[i],
                        bulge != 0.0 ? -bulge : 0.0));
                }
            }
            else
            {
                int segments = count - 1;
                for (int i = 0; i < count; i++)
                {
                    if (i < segments)
                    {
                        int source = segments - i - 1;
                        double bulge = pairs[source].Bulge;
                        result.Add(new OverlapVertexPair(
                            reversedPoints[i],
                            bulge != 0.0 ? -bulge : 0.0));
                    }
                    else
                    {
                        result.Add(new OverlapVertexPair(reversedPoints[i], 0.0));
                    }
                }
            }
            return result;
        }

        // V2 Source: src/overlap_cleanup_core.py:133-141 (_is_straight_bulge)
        internal static bool IsStraightBulge(OverlapPoint p0, OverlapPoint p1, double bulge, double tol)
        {
            double ab = Math.Abs(bulge);
            if (ab <= 1.0e-9)
            {
                return true;
            }
            double chord = Hypot(p1.X - p0.X, p1.Y - p0.Y);
            if (chord <= 1.0e-12)
            {
                return true;
            }
            return (0.5 * chord * ab) <= tol;
        }

        internal static bool IsStraightBulge(OverlapPoint p0, OverlapPoint p1, double bulge)
        {
            return IsStraightBulge(p0, p1, bulge, TOLERANCE);
        }

        // V2 Source: src/overlap_cleanup_core.py:144-162 (_arc_circle_params)
        internal static bool ArcCircleParams(
            OverlapPoint p0,
            OverlapPoint p1,
            double bulge,
            out double cx,
            out double cy,
            out double r,
            out double sweep)
        {
            cx = 0.0;
            cy = 0.0;
            r = 0.0;
            sweep = 0.0;
            if (Math.Abs(bulge) <= 1.0e-12)
            {
                return false;
            }
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double chord = Hypot(dx, dy);
            if (chord <= 1.0e-12)
            {
                return false;
            }
            double ab = Math.Abs(bulge);
            double k = (1.0 - bulge * bulge) / (4.0 * bulge);
            cx = 0.5 * (p0.X + p1.X) - k * dy;
            cy = 0.5 * (p0.Y + p1.Y) + k * dx;
            r = chord * (1.0 + bulge * bulge) / (4.0 * ab);
            if (r <= 1.0e-12)
            {
                return false;
            }
            sweep = 4.0 * Math.Atan(bulge);
            return true;
        }

        // V2 Source: src/overlap_cleanup_core.py:165-171 (_signed_perp)
        internal static double SignedPerp(OverlapPoint pt, OverlapPoint p0, OverlapPoint p1)
        {
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double ld = Hypot(dx, dy);
            if (ld <= 1.0e-12)
            {
                return 0.0;
            }
            return ((pt.X - p0.X) * dy - (pt.Y - p0.Y) * dx) / ld;
        }

        // V2 Source: src/overlap_cleanup_core.py:174-223 (_can_merge_mid_vertex)
        internal static bool CanMergeMidVertex(
            OverlapPoint pPrev,
            double bPrev,
            OverlapPoint pCur,
            double bCur,
            OverlapPoint pNext,
            double tol,
            double btol,
            OverlapPoint[] extPts,
            out double newBulge,
            out OverlapPoint[] newExtPts)
        {
            newBulge = 0.0;
            newExtPts = null;
            if (IsStraightBulge(pPrev, pCur, bPrev, tol)
                && IsStraightBulge(pCur, pNext, bCur, tol))
            {
                double vx1 = pCur.X - pPrev.X;
                double vy1 = pCur.Y - pPrev.Y;
                double vx2 = pNext.X - pCur.X;
                double vy2 = pNext.Y - pCur.Y;
                double l1 = Hypot(vx1, vy1);
                double l2 = Hypot(vx2, vy2);
                if (l1 > tol && l2 > tol && (vx1 * vx2 + vy1 * vy2) > 0.0)
                {
                    double dx = pNext.X - pPrev.X;
                    double dy = pNext.Y - pPrev.Y;
                    double ld = Hypot(dx, dy);
                    if (ld > tol)
                    {
                        List<OverlapPoint> checkPts = new List<OverlapPoint>();
                        checkPts.Add(pCur);
                        if (extPts != null)
                        {
                            for (int i = 0; i < extPts.Length; i++)
                            {
                                checkPts.Add(extPts[i]);
                            }
                        }
                        double minD = 0.0;
                        double maxD = 0.0;
                        OverlapPoint minPt = pCur;
                        OverlapPoint maxPt = pCur;
                        for (int i = 0; i < checkPts.Count; i++)
                        {
                            OverlapPoint cp = checkPts[i];
                            double d = ((cp.X - pPrev.X) * dy - (cp.Y - pPrev.Y) * dx) / ld;
                            if (Math.Abs(d) > tol)
                            {
                                return false;
                            }
                            if (d < minD)
                            {
                                minD = d;
                                minPt = cp;
                            }
                            if (d > maxD)
                            {
                                maxD = d;
                                maxPt = cp;
                            }
                        }
                        newBulge = 0.0;
                        if (!object.ReferenceEquals(minPt, maxPt))
                        {
                            newExtPts = new OverlapPoint[] { minPt, maxPt };
                        }
                        else
                        {
                            newExtPts = new OverlapPoint[] { minPt };
                        }
                        return true;
                    }
                }
            }
            else if (!IsStraightBulge(pPrev, pCur, bPrev, tol)
                     && !IsStraightBulge(pCur, pNext, bCur, tol)
                     && (bPrev * bCur > 0.0))
            {
                double cx1;
                double cy1;
                double r1;
                double sw1;
                double cx2;
                double cy2;
                double r2;
                double sw2;
                if (ArcCircleParams(pPrev, pCur, bPrev, out cx1, out cy1, out r1, out sw1)
                    && ArcCircleParams(pCur, pNext, bCur, out cx2, out cy2, out r2, out sw2))
                {
                    double totSw = sw1 + sw2;
                    double cTol = Math.Max(tol * 5.0, 1.0e-7 * Math.Max(r1, r2));
                    if (Hypot(cx1 - cx2, cy1 - cy2) <= cTol
                        && Math.Abs(r1 - r2) <= cTol
                        && Math.Abs(totSw) < 2.0 * Math.PI - 1.0e-4)
                    {
                        newBulge = Math.Tan(totSw * 0.25);
                        newExtPts = null;
                        return true;
                    }
                }
            }
            return false;
        }

        // V2 Source: src/overlap_cleanup_core.py:226-267 (_closed_poly_as_circle)
        internal static bool ClosedPolyAsCircle(
            List<OverlapPoint> pts,
            List<double> buls,
            double tol,
            double btol,
            out double outCx,
            out double outCy,
            out double outDiam)
        {
            outCx = 0.0;
            outCy = 0.0;
            outDiam = 0.0;
            int m = pts.Count;
            if (m < 2 || buls.Count < m)
            {
                return false;
            }
            double b0 = buls[0];
            if (Math.Abs(b0) <= btol)
            {
                return false;
            }
            for (int i = 1; i < m; i++)
            {
                if (Math.Abs(buls[i]) <= btol || buls[i] * b0 <= 0.0)
                {
                    return false;
                }
            }
            bool hasRef = false;
            double refCx = 0.0;
            double refCy = 0.0;
            double refR = 0.0;
            double sumW = 0.0;
            double accCx = 0.0;
            double accCy = 0.0;
            double accR = 0.0;
            double totSw = 0.0;
            for (int i = 0; i < m; i++)
            {
                double cx;
                double cy;
                double r;
                double sw;
                if (!ArcCircleParams(pts[i], pts[(i + 1) % m], buls[i], out cx, out cy, out r, out sw))
                {
                    return false;
                }
                if (!hasRef)
                {
                    hasRef = true;
                    refCx = cx;
                    refCy = cy;
                    refR = r;
                }
                else
                {
                    double cTol = Math.Max(tol * 5.0, 1.0e-7 * Math.Max(refR, r));
                    if (Hypot(cx - refCx, cy - refCy) > cTol || Math.Abs(r - refR) > cTol)
                    {
                        return false;
                    }
                }
                double w = Math.Abs(sw);
                totSw += sw;
                sumW += w;
                accCx += cx * w;
                accCy += cy * w;
                accR += r * w;
            }
            if (Math.Abs(Math.Abs(totSw) - 2.0 * Math.PI) > 1.0e-3 || sumW <= 1.0e-9)
            {
                return false;
            }
            double finalCx = accCx / sumW;
            double finalCy = accCy / sumW;
            double diam = 2.0 * (accR / sumW);
            if (diam <= 1.0e-6)
            {
                return false;
            }
            outCx = finalCx;
            outCy = finalCy;
            outDiam = diam;
            return true;
        }

        private static OverlapPoint[] CombineExt(OverlapPoint[] a, OverlapPoint[] b)
        {
            if (a == null && b == null)
            {
                return null;
            }
            int lenA = a != null ? a.Length : 0;
            int lenB = b != null ? b.Length : 0;
            if (lenA == 0 && lenB == 0)
            {
                return null;
            }
            OverlapPoint[] res = new OverlapPoint[lenA + lenB];
            if (lenA > 0)
            {
                Array.Copy(a, 0, res, 0, lenA);
            }
            if (lenB > 0)
            {
                Array.Copy(b, 0, res, lenA, lenB);
            }
            return res;
        }

        // V2 Source: src/overlap_cleanup_core.py:270-371 (_normalize_poly_pairs)
        internal static void NormalizePolyPairs(
            List<OverlapPoint> pts,
            List<double> buls,
            bool closed,
            double tol,
            double btol,
            out List<OverlapPoint> outPts,
            out List<double> outBuls)
        {
            int n = pts.Count;
            if (n < 2)
            {
                outPts = new List<OverlapPoint>();
                outBuls = new List<double>();
                return;
            }
            // 1. Drop consecutive zero-length hops regardless of stale bulge on duplicate verts.
            List<OverlapPoint> pOut = new List<OverlapPoint>();
            List<double> bOut = new List<double>();
            pOut.Add(pts[0]);
            bOut.Add(buls[0]);
            for (int i = 1; i < n; i++)
            {
                OverlapPoint prevP = pOut[pOut.Count - 1];
                double prevB = bOut[bOut.Count - 1];
                OverlapPoint curP = pts[i];
                double curB = buls[i];
                double dd = Hypot(curP.X - prevP.X, curP.Y - prevP.Y);
                if (dd <= 1.0e-12 || (dd <= tol && 0.5 * dd * Math.Abs(prevB) <= tol))
                {
                    bOut[bOut.Count - 1] = curB;
                }
                else
                {
                    pOut.Add(curP);
                    bOut.Add(curB);
                }
            }
            if (closed && pOut.Count >= 2)
            {
                while (pOut.Count >= 2)
                {
                    OverlapPoint lastP = pOut[pOut.Count - 1];
                    OverlapPoint firstP = pOut[0];
                    double ddEnd = Hypot(lastP.X - firstP.X, lastP.Y - firstP.Y);
                    if (ddEnd <= 1.0e-12 || (ddEnd <= tol && 0.5 * ddEnd * Math.Abs(bOut[bOut.Count - 1]) <= tol))
                    {
                        pOut.RemoveAt(pOut.Count - 1);
                        bOut.RemoveAt(bOut.Count - 1);
                    }
                    else
                    {
                        break;
                    }
                }
            }
            if (!closed && bOut.Count > 0)
            {
                bOut[bOut.Count - 1] = 0.0;
            }
            if (pOut.Count < 3)
            {
                outPts = pOut;
                outBuls = bOut;
                return;
            }

            // 2. Drift-free single-pass stack merge tracking absorbed extrema per edge: O(V)
            List<OverlapPoint> sp = new List<OverlapPoint>();
            List<double> sb = new List<double>();
            List<OverlapPoint[]> sext = new List<OverlapPoint[]>();
            sp.Add(pOut[0]);
            sb.Add(bOut[0]);
            sext.Add(null);
            for (int i = 1; i < pOut.Count; i++)
            {
                OverlapPoint pNext = pOut[i];
                double bNext = bOut[i];
                while (sp.Count >= 2)
                {
                    int last = sp.Count - 1;
                    OverlapPoint[] combinedExt = CombineExt(sext[last - 1], sext[last]);
                    double newB;
                    OverlapPoint[] newExt;
                    if (CanMergeMidVertex(sp[last - 1], sb[last - 1], sp[last], sb[last], pNext, tol, btol, combinedExt, out newB, out newExt))
                    {
                        sp.RemoveAt(last);
                        sb.RemoveAt(last);
                        sext.RemoveAt(last);
                        sb[sp.Count - 1] = newB;
                        sext[sp.Count - 1] = newExt;
                    }
                    else
                    {
                        break;
                    }
                }
                sp.Add(pNext);
                sb.Add(bNext);
                sext.Add(null);
            }

            // 3. For closed polylines, resolve wrap-around seam at ends in O(V) without RemoveAt(0)
            int head = 0;
            if (closed)
            {
                bool seamChanged = true;
                while (seamChanged && (sp.Count - head) >= 3)
                {
                    seamChanged = false;
                    while ((sp.Count - head) >= 3)
                    {
                        int last = sp.Count - 1;
                        OverlapPoint[] combinedExt = CombineExt(sext[last - 1], sext[last]);
                        double newB;
                        OverlapPoint[] newExt;
                        if (CanMergeMidVertex(sp[last - 1], sb[last - 1], sp[last], sb[last], sp[head], tol, btol, combinedExt, out newB, out newExt))
                        {
                            sp.RemoveAt(last);
                            sb.RemoveAt(last);
                            sext.RemoveAt(last);
                            sb[sp.Count - 1] = newB;
                            sext[sp.Count - 1] = newExt;
                            seamChanged = true;
                        }
                        else
                        {
                            break;
                        }
                    }
                    while ((sp.Count - head) >= 3)
                    {
                        int last = sp.Count - 1;
                        OverlapPoint[] combinedExt = CombineExt(sext[last], sext[head]);
                        double newB;
                        OverlapPoint[] newExt;
                        if (CanMergeMidVertex(sp[last], sb[last], sp[head], sb[head], sp[head + 1], tol, btol, combinedExt, out newB, out newExt))
                        {
                            sb[last] = newB;
                            sext[last] = newExt;
                            head++;
                            seamChanged = true;
                        }
                        else
                        {
                            break;
                        }
                    }
                }
            }

            if (head > 0)
            {
                sp = sp.GetRange(head, sp.Count - head);
                sb = sb.GetRange(head, sb.Count - head);
            }
            if (!closed && sb.Count > 0)
            {
                sb[sb.Count - 1] = 0.0;
            }
            outPts = sp;
            outBuls = sb;
        }

    }
}
