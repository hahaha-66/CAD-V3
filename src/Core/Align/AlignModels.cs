using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Align
{
    internal static class AlignMath
    {
        internal static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static bool TryParseDouble(string text, out double value)
        {
            value = 0.0;
            if (text == null)
            {
                return false;
            }
            string trimmed = text.Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }
            string lower = trimmed.ToLowerInvariant();
            if (lower == "nan" || lower == "+nan" || lower == "-nan")
            {
                value = double.NaN;
                return true;
            }
            if (lower == "inf" || lower == "+inf" ||
                lower == "infinity" || lower == "+infinity")
            {
                value = double.PositiveInfinity;
                return true;
            }
            if (lower == "-inf" || lower == "-infinity")
            {
                value = double.NegativeInfinity;
                return true;
            }
            return double.TryParse(
                trimmed,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
        }

        internal static double ParseDouble(string text)
        {
            double value;
            if (!TryParseDouble(text, out value))
            {
                throw new FormatException("Invalid floating-point value: " + (text ?? "<null>"));
            }
            return value;
        }

        internal static double Hypot(double x, double y)
        {
            return Math.Sqrt(x * x + y * y);
        }

        internal static double PyMod(double value, double divisor)
        {
            double result = value % divisor;
            if (result != 0.0 && ((result < 0.0) != (divisor < 0.0)))
            {
                result += divisor;
            }
            return result;
        }

        internal static double RoundToEven(double value, int digits)
        {
            return Math.Round(value, digits, MidpointRounding.ToEven);
        }

        internal static string FormatDouble(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static string PyString(string value)
        {
            return value == null ? "None" : value;
        }
    }

    internal static class AlignCollection
    {
        internal static void StableSort<T>(List<T> items, Comparison<T> comparison)
        {
            if (items == null || items.Count < 2)
            {
                return;
            }
            T[] buffer = new T[items.Count];
            StableSortSegment(items, buffer, 0, items.Count, comparison);
        }

        private static void StableSortSegment<T>(
            List<T> items,
            T[] buffer,
            int low,
            int high,
            Comparison<T> comparison)
        {
            if (high - low < 2)
            {
                return;
            }
            int middle = low + (high - low) / 2;
            StableSortSegment(items, buffer, low, middle, comparison);
            StableSortSegment(items, buffer, middle, high, comparison);
            int left = low;
            int right = middle;
            int output = low;
            while (left < middle && right < high)
            {
                if (comparison(items[left], items[right]) <= 0)
                {
                    buffer[output++] = items[left++];
                }
                else
                {
                    buffer[output++] = items[right++];
                }
            }
            while (left < middle)
            {
                buffer[output++] = items[left++];
            }
            while (right < high)
            {
                buffer[output++] = items[right++];
            }
            for (int index = low; index < high; index++)
            {
                items[index] = buffer[index];
            }
        }
    }

    public struct Point2D : IEquatable<Point2D>
    {
        public double X;
        public double Y;

        public Point2D(double x, double y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(Point2D other)
        {
            return X == other.X && Y == other.Y;
        }

        public override bool Equals(object obj)
        {
            return obj is Point2D && Equals((Point2D)obj);
        }

        public override int GetHashCode()
        {
            return X.GetHashCode() * 397 ^ Y.GetHashCode();
        }

        public override string ToString()
        {
            return "(" + AlignMath.FormatDouble(X) + ", " +
                AlignMath.FormatDouble(Y) + ")";
        }
    }

    public struct BBox
    {
        public double X0;
        public double Y0;
        public double X1;
        public double Y1;

        public BBox(double x0, double y0, double x1, double y1)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
        }

        public double Width
        {
            get { return X1 - X0; }
        }

        public double Height
        {
            get { return Y1 - Y0; }
        }

        public Point2D MinPoint
        {
            get { return new Point2D(X0, Y0); }
        }

        public Point2D MaxPoint
        {
            get { return new Point2D(X1, Y1); }
        }

        public override string ToString()
        {
            return "(" + AlignMath.FormatDouble(X0) + ", " +
                AlignMath.FormatDouble(Y0) + ", " +
                AlignMath.FormatDouble(X1) + ", " +
                AlignMath.FormatDouble(Y1) + ")";
        }
    }

    public struct Size2D
    {
        public double Width;
        public double Height;

        public Size2D(double width, double height)
        {
            Width = width;
            Height = height;
        }
    }

    public struct GridCell : IEquatable<GridCell>
    {
        public long Column;
        public long Row;

        public GridCell(long column, long row)
        {
            Column = column;
            Row = row;
        }

        public bool Equals(GridCell other)
        {
            return Column == other.Column && Row == other.Row;
        }

        public override bool Equals(object obj)
        {
            return obj is GridCell && Equals((GridCell)obj);
        }

        public override int GetHashCode()
        {
            return Column.GetHashCode() * 397 ^ Row.GetHashCode();
        }
    }

    public struct ShapeStyle : IEquatable<ShapeStyle>
    {
        public string EType;
        public string Layer;
        public int? Color;

        public ShapeStyle(string etype, string layer, int? color)
        {
            EType = etype;
            Layer = layer;
            Color = color;
        }

        public bool Equals(ShapeStyle other)
        {
            return string.Equals(EType, other.EType, StringComparison.Ordinal) &&
                string.Equals(Layer, other.Layer, StringComparison.Ordinal) &&
                Color == other.Color;
        }

        public override bool Equals(object obj)
        {
            return obj is ShapeStyle && Equals((ShapeStyle)obj);
        }

        public override int GetHashCode()
        {
            int hash = EType == null ? 0 : EType.GetHashCode();
            hash = hash * 397 ^ (Layer == null ? 0 : Layer.GetHashCode());
            hash = hash * 397 ^ (Color.HasValue ? Color.Value : 0);
            return hash;
        }
    }

    /// <summary>
    /// Key/value bridge for optional or variable-shaped golden fields. The core
    /// alignment algorithms operate on the concrete models below instead.
    /// </summary>
    public class KeyValueMap : Dictionary<string, object>
    {
        public KeyValueMap()
            : base()
        {
        }

        public object GetValue(string key)
        {
            object value;
            return TryGetValue(key, out value) ? value : null;
        }

        public string GetString(string key, string defaultValue)
        {
            object value = GetValue(key);
            return value == null ? defaultValue : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public int GetInt(string key, int defaultValue)
        {
            object value = GetValue(key);
            if (value == null)
            {
                return defaultValue;
            }
            if (value is int)
            {
                return (int)value;
            }
            if (value is long)
            {
                return Convert.ToInt32((long)value, CultureInfo.InvariantCulture);
            }
            double parsed;
            return AlignMath.TryParseDouble(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed)
                ? (int)parsed
                : defaultValue;
        }

        public double GetDouble(string key, double defaultValue)
        {
            object value = GetValue(key);
            if (value == null)
            {
                return defaultValue;
            }
            if (value is double)
            {
                return (double)value;
            }
            if (value is float)
            {
                return (float)value;
            }
            double parsed;
            return AlignMath.TryParseDouble(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed)
                ? parsed
                : defaultValue;
        }

        public bool HasValue(string key)
        {
            return ContainsKey(key) && this[key] != null;
        }
    }

    public class AlignRow
    {
        public string Handle;
        public string EType;
        public string Layer;
        public int? Color;
        public int? EffectiveColor;
        public Point2D? LL;
        public Point2D? UR;
    }

    public class ScanText : AlignRow
    {
        public string Raw;
        public string Label;
        public string Text;
        public Point2D? Insert;
        public Point2D? RawInsert;
        public Point2D? AlignPoint;
        public Point2D? DirVec;
        public double? Rotation;
        public double? Height;
        public double? Width;
        public double? ActualWidth;
        public double? ActualHeight;
        public int? Attachment;
        public Point2D? RawLL;
        public Point2D? RawUR;
    }

    public partial class ScanContour : AlignRow
    {
        public int Flags;
        public bool Closed;
        public double? Area;
        public double? Length;
        public double? Radius;
        public Point2D? P10;
        public List<double> Bulges;

        public ScanContour()
        {
            Bulges = new List<double>();
        }
    }

    public class ScanBlock : AlignRow
    {
        public Point2D? Insert;
    }

    public class ScanData
    {
        public List<ScanBlock> Blocks;
        public List<ScanContour> Contours;
        public List<string[]> Errors;
        public List<ScanText> Texts;
        public Dictionary<string, List<Point2D>> VerticesMap;

        public ScanData()
        {
            Blocks = new List<ScanBlock>();
            Contours = new List<ScanContour>();
            Errors = new List<string[]>();
            Texts = new List<ScanText>();
            VerticesMap = new Dictionary<string, List<Point2D>>();
        }
    }

    public class AlignSelectionInfo
    {
        public Dictionary<string, int> ByColorCounts;
        public int EligibleClosedCount;
        public int PickedColor;
        public int SelectedCount;

        public AlignSelectionInfo()
        {
            ByColorCounts = new Dictionary<string, int>();
        }
    }

    public partial class AlignOptions
    {
        public string AlignLayer;
        public List<int> BaselineColors;
        public List<string> SelectedHandles;

        public AlignOptions()
        {
            BaselineColors = new List<int>();
            SelectedHandles = new List<string>();
        }
    }

    public class AlignInput
    {
        public string Schema;
        public string Dwg;
        public string Mode;
        public string AlignLayer;
        public List<string> ExcludedLayers;
        public AlignSelectionInfo Selection;
        public AlignOptions Options;
        public ScanData Scan;

        public AlignInput()
        {
            ExcludedLayers = new List<string>();
        }
    }

    public class ProbeLoadResult
    {
        public List<ScanText> Texts;
        public List<ScanContour> Contours;
        public List<ScanBlock> Blocks;
        public Dictionary<string, List<Point2D>> Vertices;
        public List<string[]> Errors;

        public ProbeLoadResult()
        {
            Texts = new List<ScanText>();
            Contours = new List<ScanContour>();
            Blocks = new List<ScanBlock>();
            Vertices = new Dictionary<string, List<Point2D>>();
            Errors = new List<string[]>();
        }
    }

    public class GeometryDeviationResult
    {
        public bool Deformed;
        public double MaxDeviation;
        public double Score;
        public List<string> Reasons;
        public string Detail;

        public GeometryDeviationResult()
        {
            Reasons = new List<string>();
            Detail = "";
        }
    }

    public class CopyMatchCost
    {
        public double Cost;
        public GeometryDeviationResult Deviation;
    }

    public class CopyHandleMatch
    {
        public ScanContour Member;
        public ScanContour Copy;
        public string CopyHandle;
        public GeometryDeviationResult Deviation;
    }

    public class VerticalRotationResult
    {
        public double Angle;
        public double? LongAngle;

        public VerticalRotationResult(double angle, double? longAngle)
        {
            Angle = angle;
            LongAngle = longAngle;
        }
    }

    public class LeftFacingRotationResult
    {
        public double Angle;
        public double? LongAngle;
        public double Score;

        public LeftFacingRotationResult(double angle, double? longAngle, double score)
        {
            Angle = angle;
            LongAngle = longAngle;
            Score = score;
        }
    }

    public struct MinimumAreaRectangleResult
    {
        public double LongAxisAngle;
        public double LongSide;
        public double ShortSide;

        public MinimumAreaRectangleResult(double longAxisAngle, double longSide, double shortSide)
        {
            LongAxisAngle = longAxisAngle;
            LongSide = longSide;
            ShortSide = shortSide;
        }
    }

    public struct SeriesMaxDifference
    {
        public double Difference;
        public int Index;

        public SeriesMaxDifference(double difference, int index)
        {
            Difference = difference;
            Index = index;
        }
    }

    public class GroupComponent
    {
        public List<ScanContour> Members;
        public BBox? BBox;

        public GroupComponent()
        {
            Members = new List<ScanContour>();
        }
    }

    public class NaturalToken
    {
        public int Kind;
        public long Number;
        public string Text;

        public static NaturalToken Numeric(long number)
        {
            NaturalToken token = new NaturalToken();
            token.Kind = 0;
            token.Number = number;
            return token;
        }

        public static NaturalToken Textual(string text)
        {
            NaturalToken token = new NaturalToken();
            token.Kind = 1;
            token.Text = text;
            return token;
        }
    }

    public class NaturalLabelKey : IComparable<NaturalLabelKey>, IEquatable<NaturalLabelKey>
    {
        public List<NaturalToken> Tokens;
        public string Text;

        public NaturalLabelKey(List<NaturalToken> tokens, string text)
        {
            Tokens = tokens;
            Text = text;
        }

        public int CompareTo(NaturalLabelKey other)
        {
            if (other == null)
            {
                return 1;
            }
            int count = Math.Min(Tokens.Count, other.Tokens.Count);
            for (int index = 0; index < count; index++)
            {
                NaturalToken first = Tokens[index];
                NaturalToken second = other.Tokens[index];
                int kindCompare = first.Kind.CompareTo(second.Kind);
                if (kindCompare != 0)
                {
                    return kindCompare;
                }
                if (first.Kind == 0)
                {
                    int numberCompare = first.Number.CompareTo(second.Number);
                    if (numberCompare != 0)
                    {
                        return numberCompare;
                    }
                }
                else
                {
                    int textCompare = string.CompareOrdinal(first.Text, second.Text);
                    if (textCompare != 0)
                    {
                        return textCompare;
                    }
                }
            }
            if (Tokens.Count != other.Tokens.Count)
            {
                return Tokens.Count.CompareTo(other.Tokens.Count);
            }
            return string.CompareOrdinal(Text, other.Text);
        }

        public bool Equals(NaturalLabelKey other)
        {
            return other != null && CompareTo(other) == 0;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as NaturalLabelKey);
        }

        public override int GetHashCode()
        {
            int hash = 17;
            for (int index = 0; index < Tokens.Count; index++)
            {
                NaturalToken token = Tokens[index];
                hash = hash * 397 ^ token.Kind;
                hash = hash * 397 ^ (token.Kind == 0
                    ? token.Number.GetHashCode()
                    : (token.Text == null ? 0 : token.Text.GetHashCode()));
            }
            hash = hash * 397 ^ (Text == null ? 0 : Text.GetHashCode());
            return hash;
        }

        public string TokenSignature()
        {
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            for (int index = 0; index < Tokens.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append('|');
                }
                NaturalToken token = Tokens[index];
                if (token.Kind == 0)
                {
                    builder.Append("N:");
                    builder.Append(token.Number.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    builder.Append("S:");
                    builder.Append(token.Text ?? "");
                }
            }
            return builder.ToString();
        }
    }

    public class LabelOrderKey : IComparable<LabelOrderKey>, IEquatable<LabelOrderKey>
    {
        public NaturalLabelKey Code;
        public double NegCenterY;
        public double CenterX;
        public string Handle;

        public LabelOrderKey(NaturalLabelKey code, double negCenterY, double centerX, string handle)
        {
            Code = code;
            NegCenterY = negCenterY;
            CenterX = centerX;
            Handle = handle;
        }

        public int CompareTo(LabelOrderKey other)
        {
            if (other == null)
            {
                return 1;
            }
            int compare = Code.CompareTo(other.Code);
            if (compare != 0)
            {
                return compare;
            }
            compare = NegCenterY.CompareTo(other.NegCenterY);
            if (compare != 0)
            {
                return compare;
            }
            compare = CenterX.CompareTo(other.CenterX);
            if (compare != 0)
            {
                return compare;
            }
            return string.CompareOrdinal(Handle, other.Handle);
        }

        public bool Equals(LabelOrderKey other)
        {
            return other != null && CompareTo(other) == 0;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as LabelOrderKey);
        }

        public override int GetHashCode()
        {
            int hash = Code.GetHashCode();
            hash = hash * 397 ^ NegCenterY.GetHashCode();
            hash = hash * 397 ^ CenterX.GetHashCode();
            hash = hash * 397 ^ (Handle == null ? 0 : Handle.GetHashCode());
            return hash;
        }
    }

    public class HorizontalResultPairKey : IComparable<HorizontalResultPairKey>, IEquatable<HorizontalResultPairKey>
    {
        public double CenterDistance;
        public double XGap;
        public double RoundedYDistance;
        public double NegativeArea;
        public string ShapeHandle;

        public HorizontalResultPairKey(
            double centerDistance,
            double xGap,
            double roundedYDistance,
            double negativeArea,
            string shapeHandle)
        {
            CenterDistance = centerDistance;
            XGap = xGap;
            RoundedYDistance = roundedYDistance;
            NegativeArea = negativeArea;
            ShapeHandle = shapeHandle;
        }

        public int CompareTo(HorizontalResultPairKey other)
        {
            if (other == null)
            {
                return 1;
            }
            int compare = CenterDistance.CompareTo(other.CenterDistance);
            if (compare != 0)
            {
                return compare;
            }
            compare = XGap.CompareTo(other.XGap);
            if (compare != 0)
            {
                return compare;
            }
            compare = RoundedYDistance.CompareTo(other.RoundedYDistance);
            if (compare != 0)
            {
                return compare;
            }
            compare = NegativeArea.CompareTo(other.NegativeArea);
            if (compare != 0)
            {
                return compare;
            }
            return string.CompareOrdinal(ShapeHandle, other.ShapeHandle);
        }

        public bool Equals(HorizontalResultPairKey other)
        {
            return other != null && CompareTo(other) == 0;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as HorizontalResultPairKey);
        }

        public override int GetHashCode()
        {
            int hash = CenterDistance.GetHashCode();
            hash = hash * 397 ^ XGap.GetHashCode();
            hash = hash * 397 ^ RoundedYDistance.GetHashCode();
            hash = hash * 397 ^ NegativeArea.GetHashCode();
            hash = hash * 397 ^ (ShapeHandle == null ? 0 : ShapeHandle.GetHashCode());
            return hash;
        }
    }

    public class HorizontalPair
    {
        public double CenterDistance;
        public double YDistanceRounded;
        public string TextHandle;
        public string ShapeHandle;
        public ScanText Text;
        public ScanContour Shape;
    }

    public class HorizontalResultPairs
    {
        public List<HorizontalPair> Pairs;
        public Dictionary<string, bool> UsedTexts;
        public Dictionary<string, bool> UsedShapes;

        public HorizontalResultPairs()
        {
            Pairs = new List<HorizontalPair>();
            UsedTexts = new Dictionary<string, bool>();
            UsedShapes = new Dictionary<string, bool>();
        }
    }

    public partial class AlignGroup
    {
        public ScanContour Anchor;
        public BBox? BBox;
        public string Label;
        public double? MappingDistance;
        public List<ScanContour> Members;
        public ScanText Text;
        public object OrderKey;

        public AlignGroup()
        {
            Members = new List<ScanContour>();
        }
    }

    public partial class AlignLayoutItem
    {
        public int Order;
        public AlignGroup Group;
        public bool HasLabel;
        public bool AutoLabel;
        public int? AutoLabelColor;
        public string AutoLabelLayer;
        public Point2D? OrigLabelTarget;
        public string Label;
        public List<ScanContour> Members;
        public List<string> CopyHandles;
        public int ComponentIndex;
        public int ComponentCount;
        public int QuantityIndex;
        public int QuantityCount;
        public Point2D? RotationPoint;
        public double? RotationAngle;
        public double? RotationAngleDeg;
        public double? ArcBendBefore;
        public double? ShapeDx;
        public double? ShapeDy;
        public double? Width;
        public double? Height;
        public BBox? ShapeTarget;
        public Point2D? LabelTarget;
        public bool LabelCopy;
        public double? LabelBoxHeight;
        public double? LabelWidth;
        public double? LabelTextHeight;
        public double? ShapeCenterX;

        public AlignLayoutItem()
        {
            Members = new List<ScanContour>();
            CopyHandles = new List<string>();
        }
    }

    public partial class AlignLayout
    {
        public int ArcFlippedCount;
        public int ArcPieceCount;
        public int AutoLabelCount;
        public double DestX;
        public double DestY;
        public BBox? DrawingBox;
        public double FinalRight;
        public List<AlignLayoutItem> Items;
        public double LabelColGap;
        public int LabelCopyCount;
        public double LabelGap;
        public double LabelLineY;
        public double LabelTextHeight;
        public double MaxHeight;
        public double MaxWidth;
        public int PieceCount;
        public int QuantityExpandedCount;
        public double RowGap;
        public double StartX;

        public AlignLayout()
        {
            Items = new List<AlignLayoutItem>();
        }
    }

    public class AlignPlan
    {
        public int AlignAutoLabelColor;
        public string AlignAutoLabelPrefix;
        public string AlignLayer;
        public string AlignUnlabeledMode;
        public int AutoLabeledCount;
        public List<int> BaselineColors;
        public List<string> BaselineHandles;
        public List<KeyValueMap> FaultDetails;
        public List<ScanContour> Frames;
        public List<AlignGroup> Groups;
        public List<AlignShapeReason> IgnoredShapes;
        public KeyValueMap LabelFilter;
        public int LabelsTotal;
        public AlignLayout Layout;
        public int MatchedTotal;
        public int PiecesTotal;
        public List<string> Problems;
        public List<string> SelectedHandles;
        public int SelectedTotal;
        public string SelectionMode;
        public List<string> SelectionRejected;
        public List<AlignShapeReason> SkippedShapes;
        public List<AlignTextReason> SkippedTexts;
        public List<ScanContour> UnassignedShapes;
        public int UnlabeledGroupCount;
        public int VerticesTotal;

        public AlignPlan()
        {
            BaselineColors = new List<int>();
            BaselineHandles = new List<string>();
            FaultDetails = new List<KeyValueMap>();
            Frames = new List<ScanContour>();
            Groups = new List<AlignGroup>();
            IgnoredShapes = new List<AlignShapeReason>();
            LabelFilter = new KeyValueMap();
            Problems = new List<string>();
            SelectedHandles = new List<string>();
            SelectionRejected = new List<string>();
            SkippedShapes = new List<AlignShapeReason>();
            SkippedTexts = new List<AlignTextReason>();
            UnassignedShapes = new List<ScanContour>();
        }
    }

    public class AlignOutput
    {
        public string Schema;
        public string Dwg;
        public string Mode;
        public string AlignLayer;
        public AlignPlan Plan;
    }
}
