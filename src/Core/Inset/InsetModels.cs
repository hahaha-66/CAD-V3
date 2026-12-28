using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Contracts;

namespace PureCS.Core.Inset
{
    /// <summary>
    /// Shared data models, constants, and pure primitive math helpers for
    /// 1:1 port of V2 graphic inset (autoinset*.py).
    /// </summary>
    public static class InsetConstants
    {
        // V2 Source: src/autoinset_geometry.py:13
        public const double EPS_BOX = 1e-3;
        // V2 Source: src/autoinset_geometry.py:16 (NEST_RATIO = None)
        public const bool HAS_NEST_RATIO = false;
        // V2 Source: src/autoinset_geometry.py:19
        public const double FRAME_AREA = 1.0e8;
        // V2 Source: src/autoinset_geometry.py:21
        public const double PANEL_MAX_AREA = 6.5e6;
        // V2 Source: src/autoinset_geometry.py:22
        public const double FRAME_MIN_SPAN = 3200.0;
        // V2 Source: src/autoinset_geometry.py:23
        public const double PART_MIN_SPAN = 80.0;

        // V2 Source: src/autoinset_lisp.py:6-7
        public const string INSET_LAYER = Defaults.INSET_DEFAULT_LAYER;
        public const string CLEAN_LAYER = Defaults.CLEAN_DEFAULT_LAYER;

        // V2 Source: src/autoinset_lisp.py:9-11
        public const string SCOPE_SELECTED = "selected";
        public const string SCOPE_ALL_SAME_COLOR = "all_same_color";
        public const string SCOPE_DEFAULT = SCOPE_SELECTED;

        // V2 Source: src/autoinset_lisp.py:329 (EXPORT_LSP ellipse/spline sampling)
        public const int CURVE_EXPORT_SEGMENTS = 64;
        // V2 Source: src/autoinset_lisp.py:510,545,579 (APPLY_LSP ad:curve->lwpoly fallback)
        public const int CURVE_FALLBACK_SEGMENTS = 128;

        // V2 Source: src/autoinset_lisp.py:440 (ad:prep-wk tail dup tolerance)
        public const double PSEUDO_CLOSED_DIST_TOL = 0.1;
        public const double PSEUDO_CLOSED_BULGE_TOL = 1e-8;

        // V2 Source: src/autoinset_lisp.py:524 (ad:try-dir valid area threshold)
        public const double MIN_VALID_AREA = 1e-6;
    }

    public struct InsetPoint
    {
        public double X;
        public double Y;

        public InsetPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public struct InsetBox
    {
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;

        public InsetBox(double minX, double minY, double maxX, double maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }
    }

    public struct InsetColorToken
    {
        public int Color;
        public int TrueColor;

        public InsetColorToken(int color, int trueColor)
        {
            Color = color;
            TrueColor = trueColor > 0 ? trueColor : 0;
        }

        public bool SameAs(InsetColorToken other)
        {
            return Color == other.Color && TrueColor == other.TrueColor;
        }

        public string ToKeyString()
        {
            if (TrueColor > 0)
            {
                return Color.ToString(CultureInfo.InvariantCulture) + ":" + TrueColor.ToString(CultureInfo.InvariantCulture);
            }
            return Color.ToString(CultureInfo.InvariantCulture);
        }
    }

    public sealed class InsetArcParams
    {
        public double CenterX;
        public double CenterY;
        public double Radius;
        public double StartAngle;
        public double Sweep;

        public InsetArcParams(double cx, double cy, double r, double startAngle, double sweep)
        {
            CenterX = cx;
            CenterY = cy;
            Radius = r;
            StartAngle = startAngle;
            Sweep = sweep;
        }
    }

    public sealed class InsetEdge
    {
        public double X0;
        public double Y0;
        public double X1;
        public double Y1;
        public double Dx;
        public double Dy;
        public double SegLenSq;
        public double Bulge;
        public double Cx;
        public double Cy;
        public double R;
        public double RSq;

        public InsetEdge(
            double x0, double y0, double x1, double y1,
            double dx, double dy, double segLenSq,
            double bulge, double cx, double cy, double r, double rSq)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
            Dx = dx;
            Dy = dy;
            SegLenSq = segLenSq;
            Bulge = bulge;
            Cx = cx;
            Cy = cy;
            R = r;
            RSq = rSq;
        }
    }

    public sealed class InsetPrecomputedContour
    {
        // "C", "B", or "P"
        public string Kind;
        public double Cx;
        public double Cy;
        public double R;
        public InsetBox Bbox;
        public List<InsetEdge> Edges;

        public InsetPrecomputedContour(string kind, InsetBox bbox)
        {
            Kind = kind;
            Bbox = bbox;
            Edges = new List<InsetEdge>();
        }
    }

    public sealed class InsetObject
    {
        public string Handle;
        public int RawColor;
        public int EffColor;
        public int TrueColor;
        public string Type; // "C" or "P"
        public double Cx;
        public double Cy;
        public double R;
        public List<InsetPoint> Points;
        public List<double> Bulges;
        public bool HasBbox;
        public InsetBox Bbox;
        public double Area;
        public int LayFlag;
        public string Layer;
        public bool HasCenter;
        public InsetPoint Center;
        public int VertexCount;
        public bool IsFrame;
        public InsetPrecomputedContour PreContour;

        public InsetObject()
        {
            Handle = "";
            Type = "P";
            Layer = "";
        }
    }

    public struct InsetPieceItem
    {
        public int Index;
        public int Level;

        public InsetPieceItem(int index, int level)
        {
            Index = index;
            Level = level;
        }
    }

    public sealed class InsetAction
    {
        public string Act; // "R" or "O"
        public string Handle;
        public double Value;
        public InsetObject Obj;
        public int Want; // -1 shrink, 1 expand
        public int Level;
    }

    public sealed class InsetSkip
    {
        public InsetObject Obj;
        public string Reason;

        public InsetSkip(InsetObject obj, string reason)
        {
            Obj = obj;
            Reason = reason;
        }
    }

    public sealed class InsetPlanRowItem
    {
        public InsetObject Obj;
        public int Level;
        public string Tag;
        public string Note;

        public InsetPlanRowItem(InsetObject obj, int level, string tag, string note)
        {
            Obj = obj;
            Level = level;
            Tag = tag;
            Note = note;
        }
    }

    public sealed class InsetPlanRow
    {
        public int No;
        public InsetObject Head;
        public int Count;
        public List<InsetPlanRowItem> Items;

        public InsetPlanRow(int no, InsetObject head, int count)
        {
            No = no;
            Head = head;
            Count = count;
            Items = new List<InsetPlanRowItem>();
        }
    }

    public sealed class InsetPlanResult
    {
        public List<InsetAction> Actions;
        public List<InsetSkip> Skips;
        public List<InsetPlanRow> Rows;

        public InsetPlanResult()
        {
            Actions = new List<InsetAction>();
            Skips = new List<InsetSkip>();
            Rows = new List<InsetPlanRow>();
        }
    }

    public sealed class InsetCreatedItem
    {
        public string Handle;
        public double Area;

        public InsetCreatedItem(string handle, double area)
        {
            Handle = handle;
            Area = area;
        }
    }

    public sealed class InsetApplyOutput
    {
        public int Ok;
        public int Bad;
        public string Message;
        public Dictionary<string, List<InsetCreatedItem>> Items;

        public InsetApplyOutput()
        {
            Message = "";
            Items = new Dictionary<string, List<InsetCreatedItem>>(StringComparer.Ordinal);
        }
    }

    public sealed class InsetVerifyResult
    {
        public bool HasCount;
        public int NPass;
        public int NCheck;
        public List<string> Problems;

        public InsetVerifyResult()
        {
            Problems = new List<string>();
        }
    }

    public sealed class InsetRefObject
    {
        public string Handle;
        public int RawColor;
        public int EffColor;
        public int TrueColor;
        public string Type;
        public string Layer;

        public InsetRefObject()
        {
            Handle = "";
            Type = "";
            Layer = "";
        }
    }

    public sealed class InsetRefsAndScopeResult
    {
        public List<InsetRefObject> Refs;
        public Dictionary<string, bool> ScopeHandles;

        public InsetRefsAndScopeResult()
        {
            Refs = new List<InsetRefObject>();
            ScopeHandles = new Dictionary<string, bool>(StringComparer.Ordinal);
        }
    }

    public sealed class InsetFilterResult
    {
        public List<InsetObject> Keep;
        public int SkippedInset;
        public int SkippedClean;
        public List<InsetColorToken> NormTargets;

        public InsetFilterResult()
        {
            Keep = new List<InsetObject>();
            NormTargets = new List<InsetColorToken>();
        }
    }

    public sealed class InsetCleanResult
    {
        public List<InsetPoint> Points;
        public List<double> Bulges;

        public InsetCleanResult(List<InsetPoint> points, List<double> bulges)
        {
            Points = points;
            Bulges = bulges;
        }
    }

    public sealed class InsetOffsetDirectionResult
    {
        public bool Success;
        public double SelectedOffset;
        public double SelectedTotalArea;
        public int KeptCount;
        public int DroppedCount;
        public bool UsedFallbackDirection;
    }

    public static class InsetPrimitiveMath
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
        public static double Dist(InsetPoint p, InsetPoint q)
        {
            return Hypot(p.X - q.X, p.Y - q.Y);
        }

        // V2 Source: src/acut_geometry.py:15-30 (arc_params)
        public static InsetArcParams ArcParams(InsetPoint p0, InsetPoint p1, double bulge)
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
            return new InsetArcParams(cx, cy, radius, startAngle, theta);
        }

        // V2 Source: src/core/cut/curves_and_hits.py:226-236 (arc_mid)
        public static InsetPoint ArcMid(InsetPoint p0, InsetPoint p1, double b)
        {
            double x0 = p0.X;
            double y0 = p0.Y;
            double x1 = p1.X;
            double y1 = p1.Y;
            double dx = x1 - x0;
            double dy = y1 - y0;
            if (Math.Abs(dx) < 1e-12 && Math.Abs(dy) < 1e-12)
            {
                return new InsetPoint(x0, y0);
            }
            return new InsetPoint(
                0.5 * (x0 + x1) + 0.5 * b * dy,
                0.5 * (y0 + y1) - 0.5 * b * dx);
        }

        // V2 Source: src/acut_geometry.py:49-50 (area_exact)
        public static double AreaExact(List<InsetPoint> points, List<double> bulges)
        {
            return Math.Abs(SignedArea(points, bulges));
        }

        // V2 Source: src/acut_geometry.py:77-113 (signed_area)
        public static double SignedArea(List<InsetPoint> points, List<double> bulges)
        {
            int count = points == null ? 0 : points.Count;
            if (count < 2)
            {
                return 0.0;
            }
            int bCount = bulges == null ? 0 : bulges.Count;
            if (bCount != count)
            {
                throw new ArgumentException("bulges must contain one value per vertex");
            }

            double originX = points[0].X;
            double originY = points[0].Y;
            double twiceArea = 0.0;
            for (int i = 0; i < count; i++)
            {
                InsetPoint point = points[i];
                InsetPoint nextPoint = points[(i + 1) % count];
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
                    double ratio = theta * (1.0 / 12.0 + theta2 * (1.0 / 360.0 + theta2 / 10080.0));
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

        // V2 Source: src/acut_geometry.py:405-415 (finite_or_none)
        public static double? FiniteOrNone(string value)
        {
            if (value == null)
            {
                return null;
            }
            double number;
            if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            {
                return null;
            }
            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                return null;
            }
            return number;
        }

        // V2 Source: src/acut_geometry.py:405-415 (finite_or_none)
        public static double? FiniteOrNone(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return null;
            }
            return value;
        }

        // V2 Source: src/acut_geometry.py:433-461 (polyline_perimeter)
        public static double PolylinePerimeter(List<InsetPoint> pts, List<double> bulges, bool closed)
        {
            int count = pts == null ? 0 : pts.Count;
            if (count < 2)
            {
                return 0.0;
            }
            List<double> bul = new List<double>(count);
            int srcBul = bulges == null ? 0 : bulges.Count;
            for (int i = 0; i < count; i++)
            {
                bul.Add(i < srcBul ? bulges[i] : 0.0);
            }
            int nSeg = closed ? count : count - 1;
            double total = 0.0;
            for (int i = 0; i < nSeg; i++)
            {
                InsetPoint p0 = pts[i];
                InsetPoint p1 = pts[(i + 1) % count];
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

        // V2 Source: src/acut_geometry.py:464-518 (clean_polyline_vertices)
        public static InsetCleanResult CleanPolylineVertices(
            List<InsetPoint> pts, List<double> bulges, bool closed, double minSeg)
        {
            List<InsetPoint> origPts = pts == null ? new List<InsetPoint>() : new List<InsetPoint>(pts);
            int count = origPts.Count;
            List<double> origBul = new List<double>(count);
            int srcBul = bulges == null ? 0 : bulges.Count;
            for (int i = 0; i < count; i++)
            {
                origBul.Add(i < srcBul ? bulges[i] : 0.0);
            }
            if (count < 2)
            {
                return new InsetCleanResult(origPts, origBul);
            }

            int minVerts;
            if (closed)
            {
                bool hasArc = false;
                if (count == 2)
                {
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
                        return new InsetCleanResult(origPts, origBul);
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
                return new InsetCleanResult(origPts, origBul);
            }

            List<InsetPoint> outPts = new List<InsetPoint>();
            List<double> outBul = new List<double>();
            outPts.Add(origPts[0]);
            outBul.Add(origBul[0]);
            for (int i = 1; i < count; i++)
            {
                InsetPoint pPrev = outPts[outPts.Count - 1];
                double bPrev = outBul[outBul.Count - 1];
                InsetPoint pCur = origPts[i];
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

            return new InsetCleanResult(outPts, outBul);
        }
    }
}
