using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Contracts;

namespace PureCS.Core.Dimension
{
    public sealed class DimensionPoint
    {
        public double X;
        public double Y;

        public DimensionPoint()
        {
        }

        public DimensionPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class DimensionBBox
    {
        public double Left;
        public double Bottom;
        public double Right;
        public double Top;

        public DimensionBBox()
        {
        }

        public DimensionBBox(double left, double bottom, double right, double top)
        {
            Left = left;
            Bottom = bottom;
            Right = right;
            Top = top;
        }
    }

    public sealed class DimensionContour
    {
        public string Handle;
        public string EntityType;
        public string Layer;
        public object Color;
        public object EffectiveColor;
        public bool Closed;
        public object[] Ll;
        public object[] Ur;
        public object Radius;
        public object[] P10;

        public DimensionContour()
        {
            Handle = "";
            EntityType = "";
            Layer = "";
        }
    }

    public sealed class DimensionCutLine
    {
        public string H;
        public string Type;
        public object Eff;
        public bool Closed;
        public List<object[]> Pts;
        public List<object> Bul;

        public DimensionCutLine()
        {
            H = "";
            Type = "";
            Pts = new List<object[]>();
            Bul = new List<object>();
        }
    }

    public sealed class DimensionReference
    {
        public string Handle;
        public object Eff;

        public DimensionReference()
        {
            Handle = "";
        }

        public DimensionReference(string handle, object eff)
        {
            Handle = handle ?? "";
            Eff = eff;
        }
    }

    public sealed class DimensionOptions
    {
        public object Offset;
        public object Decimals;
        public object RowTolerance;
        public object Color;
        public object TextHeight;
        public object ArrowSize;
        public object ExtensionOffset;
        public object ExtensionLength;
        public object TextGap;
        public string DimensionLayer;
    }

    public sealed class DimensionStyle
    {
        public int Color;
        public int Decimals;
        public double TextHeight;
        public double ArrowSize;
        public double ExtensionOffset;
        public double ExtensionLength;
        public double TextGap;
    }

    public sealed class DimensionEntry
    {
        public string Kind;
        public string Text;
        public string DisplayText;
        public DimensionPoint P1;
        public DimensionPoint P2;
        public bool HasLeader;
        public double Leader;
        public DimensionPoint Location;
        public DimensionPoint TextLocation;
        public bool HasTextClearance;
        public double TextClearance;
        public bool HasRotation;
        public double Rotation;
    }

    public sealed class DimensionPlanItem
    {
        public string Handle;
        public string Kind;
        public DimensionPoint Center;
        public bool HasRadius;
        public double Radius;
        public bool HasDiameter;
        public double Diameter;
        public DimensionBBox BBox;
        public double Offset;
        public double Width;
        public double Height;
        public List<DimensionEntry> Dimensions;
        public bool HasCutCount;
        public int CutCount;
        public string DimensionMode;

        public DimensionPlanItem()
        {
            Handle = "";
            Kind = "";
            Dimensions = new List<DimensionEntry>();
        }
    }

    public sealed class DimensionSkippedItem
    {
        public string Handle;
        public string Reason;

        public DimensionSkippedItem(string handle, string reason)
        {
            Handle = handle ?? "";
            Reason = reason ?? "";
        }
    }

    public sealed class DimensionPlan
    {
        public List<DimensionPlanItem> Items;
        public List<string> SelectedHandles;
        public List<int> BaselineColors;
        public int MatchedCount;
        public bool HasSegmentedCount;
        public int SegmentedCount;
        public bool HasFallbackCount;
        public int FallbackCount;
        public List<DimensionSkippedItem> Skipped;
        public List<string> Problems;
        public string Layer;
        public DimensionStyle Style;
        public string Mode;
        public bool HasCutReference;
        public string CutReference;
        public bool HasCutAxis;
        public string CutAxis;

        public DimensionPlan()
        {
            Items = new List<DimensionPlanItem>();
            SelectedHandles = new List<string>();
            BaselineColors = new List<int>();
            Skipped = new List<DimensionSkippedItem>();
            Problems = new List<string>();
            Layer = DimensionCore.DIMENSION_LAYER;
            Mode = "plain";
        }
    }

    /// <summary>
    /// Pure-math 1:1 port of V2 src/dimension_core.py.
    /// Zero AutoCAD dependency; C# 2.0 / .NET 2.0 compatible.
    /// </summary>
    public static partial class DimensionCore
    {
        // V2 Source: src/dimension_core.py:16-29 (constants)
        public const string DIMENSION_LAYER = Defaults.DIMENSION_DEFAULT_LAYER;
        public const double MIN_SIZE = 1.0e-7;
        public const double DEFAULT_OFFSET = 10.0;
        public const double DEFAULT_OFFSET_MAX = 1000.0;
        public const int DEFAULT_DECIMALS = 0;
        public const int MAX_DECIMALS = 3;
        public const double DEFAULT_ROW_TOLERANCE = 0.02;
        public const double DEFAULT_TEXT_HEIGHT = 100.0;
        public const double DEFAULT_ARROW_SIZE = 2.5;
        public const double DEFAULT_EXTENSION_OFFSET = 1.5;
        public const double DEFAULT_EXTENSION_LENGTH = 3.0;
        public const double DEFAULT_TEXT_GAP = 1.5;
        public const int DEFAULT_COLOR = 1;
        public const double CUT_TOLERANCE = 1.0e-4;

        private sealed class CircleGeometryResult
        {
            public DimensionPoint Center;
            public double Radius;

            public CircleGeometryResult(DimensionPoint center, double radius)
            {
                Center = center;
                Radius = radius;
            }
        }

        private sealed class ItemXIndex
        {
            public List<DimensionPlanItem> SortedItems;
            public List<double> X0s;
            public List<double> X1Pre;
        }

        private sealed class HorizontalRow
        {
            public DimensionBBox Anchor;
            public double Baseline;
            public List<DimensionPlanItem> Items;

            public HorizontalRow(DimensionBBox anchor, double baseline)
            {
                Anchor = anchor;
                Baseline = baseline;
                Items = new List<DimensionPlanItem>();
            }
        }

        private sealed class IndexedItem
        {
            public int Index;
            public DimensionPlanItem Item;

            public IndexedItem(int index, DimensionPlanItem item)
            {
                Index = index;
                Item = item;
            }
        }

        // V2 Source: src/dimension_core.py:32-52 (_rounded_text)
        public static string RoundedText(double value)
        {
            return RoundedText((object)value, DEFAULT_DECIMALS);
        }

        // V2 Source: src/dimension_core.py:32-52 (_rounded_text)
        public static string RoundedText(double value, int decimals)
        {
            return RoundedText((object)value, (object)decimals);
        }

        // V2 Source: src/dimension_core.py:32-52 (_rounded_text)
        public static string RoundedText(object value, object decimalsObj)
        {
            int decimals;
            if (!TryPyInt(decimalsObj, out decimals))
            {
                return "";
            }
            if (decimals < 0 || decimals > MAX_DECIMALS)
            {
                return "";
            }

            decimal number;
            if (!TryToDecimal(value, out number))
            {
                return "";
            }

            decimal rounded = Math.Round(number, decimals, MidpointRounding.AwayFromZero);
            if (rounded == 0m)
            {
                rounded = 0m;
            }
            if (decimals == 0)
            {
                if (rounded < (decimal)long.MinValue || rounded > (decimal)long.MaxValue)
                {
                    return rounded.ToString("0", CultureInfo.InvariantCulture);
                }
                return ((long)rounded).ToString(CultureInfo.InvariantCulture);
            }
            return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);
        }

        // V2 Source: src/dimension_core.py:55-62 (_number)
        public static double? Number(object value)
        {
            return Number(value, null);
        }

        // V2 Source: src/dimension_core.py:55-62 (_number)
        public static double? Number(object value, double? defaultValue)
        {
            double parsed;
            if (!TryPyFloat(value, out parsed))
            {
                return defaultValue;
            }
            if (!IsFinite(parsed))
            {
                return defaultValue;
            }
            return parsed;
        }

        // V2 Source: src/dimension_core.py:65-75 (_box)
        private static DimensionBBox Box(DimensionContour row)
        {
            object[] raw = AlignBBoxOf(row);
            if (raw == null)
            {
                return null;
            }
            double? left = Number(raw[0], null);
            double? bottom = Number(raw[1], null);
            double? right = Number(raw[2], null);
            double? top = Number(raw[3], null);
            if (!left.HasValue || !bottom.HasValue || !right.HasValue || !top.HasValue)
            {
                return null;
            }
            if (right.Value <= left.Value || top.Value <= bottom.Value)
            {
                return null;
            }
            return new DimensionBBox(left.Value, bottom.Value, right.Value, top.Value);
        }

        // V2 Source: src/dimension_core.py:78-98 (_circle_geometry)
        private static CircleGeometryResult CircleGeometry(DimensionContour row, DimensionBBox box)
        {
            double? parsedRadius = Number(row.Radius, null);
            double radius;
            if (!parsedRadius.HasValue || parsedRadius.Value <= MIN_SIZE)
            {
                radius = Math.Min(box.Right - box.Left, box.Top - box.Bottom) / 2.0;
            }
            else
            {
                radius = parsedRadius.Value;
            }
            DimensionPoint boxCenter = new DimensionPoint(
                (box.Left + box.Right) / 2.0,
                (box.Bottom + box.Top) / 2.0);
            DimensionPoint center = boxCenter;
            if (row.P10 != null && row.P10.Length >= 2)
            {
                double? cx = Number(row.P10[0], null);
                double? cy = Number(row.P10[1], null);
                if (cx.HasValue && cy.HasValue &&
                    Hypot(cx.Value - boxCenter.X, cy.Value - boxCenter.Y) <=
                        Math.Max(1.0e-3, radius * 0.05))
                {
                    center = new DimensionPoint(cx.Value, cy.Value);
                }
            }
            if (radius <= MIN_SIZE)
            {
                return null;
            }
            return new CircleGeometryResult(center, radius);
        }

        // V2 Source: src/dimension_core.py:101-105 (_offset_for)
        private static double OffsetFor(DimensionBBox box, DimensionOptions options)
        {
            object rawOffset = options != null ? options.Offset : null;
            double? configured = Number(rawOffset, DEFAULT_OFFSET);
            double val = (!configured.HasValue || configured.Value <= 0.0)
                ? DEFAULT_OFFSET
                : configured.Value;
            return Math.Min(val, DEFAULT_OFFSET_MAX);
        }

        // V2 Source: src/dimension_core.py:108-112 (_decimals)
        private static int Decimals(DimensionOptions options)
        {
            object raw = options != null ? options.Decimals : null;
            double? value = Number(raw, DEFAULT_DECIMALS);
            if (!value.HasValue ||
                value.Value < 0.0 ||
                value.Value > (double)MAX_DECIMALS ||
                Math.Truncate(value.Value) != value.Value)
            {
                return DEFAULT_DECIMALS;
            }
            return (int)value.Value;
        }

        // V2 Source: src/dimension_core.py:115-145 (_style)
        public static DimensionStyle ResolveStyle(DimensionOptions options)
        {
            DimensionOptions opts = options != null ? options : new DimensionOptions();
            double? colorNum = Number(opts.Color, DEFAULT_COLOR);
            int color;
            if (!colorNum.HasValue ||
                colorNum.Value < 1.0 ||
                colorNum.Value > 255.0 ||
                Math.Truncate(colorNum.Value) != colorNum.Value)
            {
                color = DEFAULT_COLOR;
            }
            else
            {
                color = (int)colorNum.Value;
            }

            double? textHeightNum = Number(opts.TextHeight, DEFAULT_TEXT_HEIGHT);
            double textHeight = (!textHeightNum.HasValue || textHeightNum.Value <= 0.0)
                ? DEFAULT_TEXT_HEIGHT
                : textHeightNum.Value;

            double? arrowSizeNum = Number(opts.ArrowSize, DEFAULT_ARROW_SIZE);
            double arrowSize = (!arrowSizeNum.HasValue || arrowSizeNum.Value <= 0.0)
                ? DEFAULT_ARROW_SIZE
                : arrowSizeNum.Value;

            double? extOffsetNum = Number(opts.ExtensionOffset, DEFAULT_EXTENSION_OFFSET);
            double extOffset = (!extOffsetNum.HasValue || extOffsetNum.Value <= 0.0)
                ? DEFAULT_EXTENSION_OFFSET
                : extOffsetNum.Value;

            double? extLengthNum = Number(opts.ExtensionLength, DEFAULT_EXTENSION_LENGTH);
            double extLength = (!extLengthNum.HasValue || extLengthNum.Value <= 0.0)
                ? DEFAULT_EXTENSION_LENGTH
                : extLengthNum.Value;

            double? textGapNum = Number(opts.TextGap, DEFAULT_TEXT_GAP);
            double textGap = (!textGapNum.HasValue || textGapNum.Value <= 0.0)
                ? DEFAULT_TEXT_GAP
                : textGapNum.Value;

            DimensionStyle style = new DimensionStyle();
            style.Color = color;
            style.Decimals = Decimals(opts);
            style.TextHeight = Math.Max(textHeight, MIN_SIZE);
            style.ArrowSize = Math.Max(arrowSize, MIN_SIZE);
            style.ExtensionOffset = Math.Max(extOffset, MIN_SIZE);
            style.ExtensionLength = Math.Max(extLength, MIN_SIZE);
            style.TextGap = Math.Max(textGap, MIN_SIZE);
            return style;
        }

        // V2 Source: src/dimension_core.py:148-156 (_same_row)
        private static bool SameRow(DimensionBBox bounds, DimensionBBox anchor, double tolerance)
        {
            double scale = Math.Max(
                Math.Max(bounds.Top - bounds.Bottom, anchor.Top - anchor.Bottom),
                1.0);
            double limit = Math.Max(MIN_SIZE, scale * tolerance);
            if (bounds.Top < anchor.Bottom || anchor.Top < bounds.Bottom)
            {
                return false;
            }
            return Math.Abs(bounds.Top - anchor.Top) <= limit ||
                   Math.Abs(bounds.Bottom - anchor.Bottom) <= limit;
        }

        // V2 Source: src/dimension_core.py:159-171 (_build_x_index)
        private static ItemXIndex BuildXIndex(IList<DimensionPlanItem> items)
        {
            List<IndexedItem> indexed = new List<IndexedItem>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                indexed.Add(new IndexedItem(i, items[i]));
            }
            indexed.Sort(delegate(IndexedItem a, IndexedItem b)
            {
                int cmp = a.Item.BBox.Left.CompareTo(b.Item.BBox.Left);
                if (cmp != 0)
                {
                    return cmp;
                }
                return a.Index.CompareTo(b.Index);
            });

            ItemXIndex result = new ItemXIndex();
            result.SortedItems = new List<DimensionPlanItem>(indexed.Count);
            result.X0s = new List<double>(indexed.Count);
            result.X1Pre = new List<double>(indexed.Count);
            double curMax = double.NegativeInfinity;
            for (int i = 0; i < indexed.Count; i++)
            {
                DimensionPlanItem it = indexed[i].Item;
                DimensionBBox bb = it.BBox;
                result.SortedItems.Add(it);
                result.X0s.Add(bb.Left);
                if (bb.Right > curMax)
                {
                    curMax = bb.Right;
                }
                result.X1Pre.Add(curMax);
            }
            return result;
        }

        // V2 Source: src/dimension_core.py:174-205 (_corridor_blocked)
        private static bool CorridorBlocked(
            DimensionPlanItem item,
            double baseline,
            IList<DimensionPlanItem> allItems,
            ItemXIndex xIndex)
        {
            double il = item.BBox.Left;
            double ir = item.BBox.Right;
            double it = item.BBox.Top;
            if (baseline <= it + MIN_SIZE)
            {
                return false;
            }
            if (xIndex != null)
            {
                int hi = BisectLeft(xIndex.X0s, ir - MIN_SIZE, 0, xIndex.X0s.Count);
                if (hi <= 0 || xIndex.X1Pre[hi - 1] <= il + MIN_SIZE)
                {
                    return false;
                }
                int lo = BisectRight(xIndex.X1Pre, il + MIN_SIZE, 0, hi);
                for (int idx = lo; idx < hi; idx++)
                {
                    DimensionPlanItem other = xIndex.SortedItems[idx];
                    if (object.ReferenceEquals(other, item))
                    {
                        continue;
                    }
                    double ol = other.BBox.Left;
                    double ob = other.BBox.Bottom;
                    double oright = other.BBox.Right;
                    double ot = other.BBox.Top;
                    if (ot <= it + MIN_SIZE || ob >= baseline - MIN_SIZE)
                    {
                        continue;
                    }
                    if (oright <= il + MIN_SIZE || ol >= ir - MIN_SIZE)
                    {
                        continue;
                    }
                    return true;
                }
                return false;
            }
            for (int i = 0; i < allItems.Count; i++)
            {
                DimensionPlanItem other = allItems[i];
                if (object.ReferenceEquals(other, item))
                {
                    continue;
                }
                double ol = other.BBox.Left;
                double ob = other.BBox.Bottom;
                double oright = other.BBox.Right;
                double ot = other.BBox.Top;
                if (ot <= it + MIN_SIZE || ob >= baseline - MIN_SIZE)
                {
                    continue;
                }
                if (oright <= il + MIN_SIZE || ol >= ir - MIN_SIZE)
                {
                    continue;
                }
                return true;
            }
            return false;
        }

        // V2 Source: src/dimension_core.py:208-265 (_align_horizontal_dimensions)
        private static void AlignHorizontalDimensions(
            IList<DimensionPlanItem> items,
            DimensionOptions options)
        {
            object rawTol = options != null ? options.RowTolerance : null;
            double? tolNum = Number(rawTol, DEFAULT_ROW_TOLERANCE);
            double tolerance = (!tolNum.HasValue || tolNum.Value < 0.0)
                ? DEFAULT_ROW_TOLERANCE
                : tolNum.Value;

            List<IndexedItem> horizIndexed = new List<IndexedItem>();
            for (int i = 0; i < items.Count; i++)
            {
                DimensionPlanItem item = items[i];
                bool hasHorizontal = false;
                if (item.Dimensions != null)
                {
                    for (int j = 0; j < item.Dimensions.Count; j++)
                    {
                        if (item.Dimensions[j].Kind == "horizontal")
                        {
                            hasHorizontal = true;
                            break;
                        }
                    }
                }
                if (hasHorizontal)
                {
                    horizIndexed.Add(new IndexedItem(i, item));
                }
            }

            ItemXIndex xIndex = BuildXIndex(items);
            List<HorizontalRow> rows = new List<HorizontalRow>();
            List<HorizontalRow> active = new List<HorizontalRow>();

            horizIndexed.Sort(delegate(IndexedItem a, IndexedItem b)
            {
                int cmp = (-a.Item.BBox.Top).CompareTo(-b.Item.BBox.Top);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = a.Item.BBox.Left.CompareTo(b.Item.BBox.Left);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = string.CompareOrdinal(a.Item.Handle, b.Item.Handle);
                if (cmp != 0)
                {
                    return cmp;
                }
                return a.Index.CompareTo(b.Index);
            });

            for (int idx = 0; idx < horizIndexed.Count; idx++)
            {
                DimensionPlanItem item = horizIndexed[idx].Item;
                double itop = item.BBox.Top;

                List<HorizontalRow> nextActive = new List<HorizontalRow>(active.Count);
                for (int i = 0; i < active.Count; i++)
                {
                    if (active[i].Anchor.Bottom <= itop)
                    {
                        nextActive.Add(active[i]);
                    }
                }
                active = nextActive;

                HorizontalRow row = null;
                for (int i = 0; i < active.Count; i++)
                {
                    HorizontalRow candidate = active[i];
                    if (!SameRow(item.BBox, candidate.Anchor, tolerance))
                    {
                        continue;
                    }
                    double candBase = Math.Max(candidate.Baseline, itop + item.Offset);
                    if (CorridorBlocked(item, candBase, items, xIndex))
                    {
                        continue;
                    }
                    if (candBase > candidate.Baseline + MIN_SIZE)
                    {
                        bool prevBlocked = false;
                        for (int j = 0; j < candidate.Items.Count; j++)
                        {
                            if (CorridorBlocked(candidate.Items[j], candBase, items, xIndex))
                            {
                                prevBlocked = true;
                                break;
                            }
                        }
                        if (prevBlocked)
                        {
                            continue;
                        }
                    }
                    row = candidate;
                    break;
                }

                if (row == null)
                {
                    row = new HorizontalRow(item.BBox, itop + item.Offset);
                    rows.Add(row);
                    active.Add(row);
                }
                else
                {
                    double candBase = itop + item.Offset;
                    if (candBase > row.Baseline)
                    {
                        row.Baseline = candBase;
                    }
                }
                row.Items.Add(item);
            }

            for (int r = 0; r < rows.Count; r++)
            {
                HorizontalRow row = rows[r];
                double baseline = row.Baseline;
                for (int i = 0; i < row.Items.Count; i++)
                {
                    DimensionPlanItem item = row.Items[i];
                    for (int d = 0; d < item.Dimensions.Count; d++)
                    {
                        DimensionEntry dim = item.Dimensions[d];
                        if (dim.Kind == "horizontal")
                        {
                            double midX = (dim.P1.X + dim.P2.X) / 2.0;
                            dim.Location = new DimensionPoint(midX, baseline);
                            dim.TextLocation = new DimensionPoint(midX, baseline + dim.TextClearance);
                        }
                    }
                }
            }
        }

        // V2 Source: src/dimension_core.py:268-271 (_text_clearance)
        private static double TextClearance(DimensionStyle style)
        {
            return Math.Max(style.TextHeight * 1.6,
                style.TextGap + style.TextHeight * 0.75);
        }

        // V2 Source: src/dimension_core.py:274-354 (_item)
        private static DimensionPlanItem BuildItem(
            DimensionContour row,
            DimensionOptions options,
            DimensionStyle style,
            out string problem)
        {
            problem = null;
            DimensionBBox box = Box(row);
            if (box == null)
            {
                problem = "包围盒无效";
                return null;
            }
            double width = box.Right - box.Left;
            double height = box.Top - box.Bottom;
            if (width <= MIN_SIZE || height <= MIN_SIZE)
            {
                problem = "包围盒退化";
                return null;
            }
            string handle = NormalizeHandle(row.Handle);
            if (handle.Length == 0)
            {
                problem = "缺少句柄";
                return null;
            }
            string etype = row.EntityType ?? "";
            if (etype != "AcDbPolyline" && etype != "AcDbCircle")
            {
                problem = "对象类型不是闭合多段线或圆";
                return null;
            }
            double offset = OffsetFor(box, options);
            if (style == null)
            {
                style = ResolveStyle(options);
            }
            int decimals = style.Decimals;
            double tc = TextClearance(style);

            if (etype == "AcDbCircle")
            {
                CircleGeometryResult geometry = CircleGeometry(row, box);
                if (geometry == null)
                {
                    problem = "圆的半径无效";
                    return null;
                }
                DimensionPlanItem circleItem = new DimensionPlanItem();
                circleItem.Handle = handle;
                circleItem.Kind = "circle";
                circleItem.Center = geometry.Center;
                circleItem.HasRadius = true;
                circleItem.Radius = geometry.Radius;
                circleItem.HasDiameter = true;
                circleItem.Diameter = geometry.Radius * 2.0;
                circleItem.BBox = box;
                circleItem.Offset = offset;
                circleItem.Width = width;
                circleItem.Height = height;

                DimensionEntry d = new DimensionEntry();
                d.Kind = "diameter";
                d.Text = "直径";
                d.DisplayText = RoundedText(geometry.Radius * 2.0, decimals);
                d.P1 = new DimensionPoint(geometry.Center.X - geometry.Radius, geometry.Center.Y);
                d.P2 = new DimensionPoint(geometry.Center.X + geometry.Radius, geometry.Center.Y);
                d.HasLeader = true;
                d.Leader = Math.Max(geometry.Radius * 1.2, offset);
                circleItem.Dimensions.Add(d);
                return circleItem;
            }

            DimensionPlanItem rectItem = new DimensionPlanItem();
            rectItem.Handle = handle;
            rectItem.Kind = "rectangle";
            rectItem.BBox = box;
            rectItem.Offset = offset;
            rectItem.Width = width;
            rectItem.Height = height;
            rectItem.Center = new DimensionPoint(
                (box.Left + box.Right) / 2.0,
                (box.Bottom + box.Top) / 2.0);

            DimensionEntry horiz = new DimensionEntry();
            horiz.Kind = "horizontal";
            horiz.Text = "长";
            horiz.DisplayText = RoundedText(width, decimals);
            horiz.P1 = new DimensionPoint(box.Left, box.Top);
            horiz.P2 = new DimensionPoint(box.Right, box.Top);
            horiz.Location = new DimensionPoint((box.Left + box.Right) / 2.0, box.Top + offset);
            horiz.TextLocation = new DimensionPoint((box.Left + box.Right) / 2.0, box.Top + offset + tc);
            horiz.HasTextClearance = true;
            horiz.TextClearance = tc;
            horiz.HasRotation = true;
            horiz.Rotation = 0.0;

            DimensionEntry vert = new DimensionEntry();
            vert.Kind = "vertical";
            vert.Text = "宽";
            vert.DisplayText = RoundedText(height, decimals);
            vert.P1 = new DimensionPoint(box.Left, box.Bottom);
            vert.P2 = new DimensionPoint(box.Left, box.Top);
            vert.Location = new DimensionPoint(box.Left - offset, (box.Bottom + box.Top) / 2.0);
            vert.TextLocation = new DimensionPoint(box.Left - offset - tc, (box.Bottom + box.Top) / 2.0);
            vert.HasTextClearance = true;
            vert.TextClearance = tc;
            vert.HasRotation = true;
            vert.Rotation = Math.PI / 2.0;

            rectItem.Dimensions.Add(horiz);
            rectItem.Dimensions.Add(vert);
            return rectItem;
        }

        // V2 Source: src/dimension_core.py:357-420 (build_plan)
        public static DimensionPlan BuildPlan(
            IList<DimensionContour> contours,
            IList<string> selectedHandles,
            IList<int> baselineColors,
            DimensionOptions options)
        {
            DimensionOptions opts = options != null ? options : new DimensionOptions();
            string dimLayer = NormalizeLayer(opts.DimensionLayer, DIMENSION_LAYER);

            Dictionary<string, bool> selectedSet = CollectSelectedHandles(selectedHandles);
            Dictionary<int, bool> colorSet = CollectColors(baselineColors);

            if (selectedSet.Count > 0 && colorSet.Count == 0)
            {
                if (contours != null)
                {
                    for (int i = 0; i < contours.Count; i++)
                    {
                        DimensionContour row = contours[i];
                        if (row == null)
                        {
                            continue;
                        }
                        string h = NormalizeHandle(row.Handle);
                        if (selectedSet.ContainsKey(h))
                        {
                            colorSet[EffectiveColor(row)] = true;
                        }
                    }
                }
                if (colorSet.Count == 0)
                {
                    DimensionPlan emptyPlan = new DimensionPlan();
                    emptyPlan.SelectedHandles = SortedKeys(selectedSet);
                    emptyPlan.BaselineColors = new List<int>();
                    emptyPlan.MatchedCount = 0;
                    emptyPlan.Problems.Add("未能从所选对象中识别到有效基准颜色，请重新选择闭合图形");
                    emptyPlan.Layer = dimLayer;
                    emptyPlan.Style = ResolveStyle(opts);
                    emptyPlan.Mode = "plain";
                    return emptyPlan;
                }
            }

            DimensionStyle planStyle = ResolveStyle(opts);
            Dictionary<string, bool> skipLayers = new Dictionary<string, bool>(StringComparer.Ordinal);
            skipLayers[DIMENSION_LAYER.ToUpperInvariant()] = true;
            skipLayers[dimLayer.ToUpperInvariant()] = true;

            List<DimensionPlanItem> candidates = new List<DimensionPlanItem>();
            List<DimensionSkippedItem> skipped = new List<DimensionSkippedItem>();

            if (contours != null)
            {
                for (int i = 0; i < contours.Count; i++)
                {
                    DimensionContour row = contours[i];
                    if (row == null)
                    {
                        continue;
                    }
                    string handle = NormalizeHandle(row.Handle);
                    if (handle.Length == 0)
                    {
                        continue;
                    }
                    string layerKey = (row.Layer ?? "").Trim().ToUpperInvariant();
                    if (skipLayers.ContainsKey(layerKey))
                    {
                        continue;
                    }
                    if (!row.Closed)
                    {
                        skipped.Add(new DimensionSkippedItem(handle, "不是闭合轮廓"));
                        continue;
                    }
                    if (colorSet.Count > 0 && !colorSet.ContainsKey(EffectiveColor(row)))
                    {
                        continue;
                    }
                    string etype = row.EntityType ?? "";
                    if (etype != "AcDbPolyline" && etype != "AcDbCircle")
                    {
                        skipped.Add(new DimensionSkippedItem(handle, "对象类型不是闭合多段线或圆"));
                        continue;
                    }
                    string problem;
                    DimensionPlanItem item = BuildItem(row, opts, planStyle, out problem);
                    if (item != null)
                    {
                        candidates.Add(item);
                    }
                    else
                    {
                        skipped.Add(new DimensionSkippedItem(handle, problem));
                    }
                }
            }

            StableSortByCenter(candidates);
            AlignHorizontalDimensions(candidates, opts);

            DimensionPlan plan = new DimensionPlan();
            plan.Items = candidates;
            plan.SelectedHandles = SortedKeys(selectedSet);
            plan.BaselineColors = SortedInts(colorSet);
            plan.MatchedCount = candidates.Count;
            plan.Skipped = skipped;
            if (candidates.Count == 0)
            {
                plan.Problems.Add("没有找到可标注的同色闭合图形");
            }
            plan.Layer = dimLayer;
            plan.Style = planStyle;
            plan.Mode = "plain";
            return plan;
        }

        // Local 1:1 mirror of align_core.bbox_of
        // V2 Source: src/core/align/labels_and_probe.py:762-765 (bbox_of)
        private static object[] AlignBBoxOf(DimensionContour row)
        {
            if (row == null || row.Ll == null || row.Ll.Length < 2 || row.Ur == null || row.Ur.Length < 2)
            {
                return null;
            }
            return new object[] { row.Ll[0], row.Ll[1], row.Ur[0], row.Ur[1] };
        }

        // Local 1:1 mirror of align_core.effective_color
        // V2 Source: src/core/align/labels_and_probe.py:348-353 (effective_color)
        private static int EffectiveColor(DimensionContour row)
        {
            object value = row.EffectiveColor;
            if (value == null)
            {
                value = row.Color;
            }
            return AlignParseInt(value, 7);
        }

        // Local 1:1 mirror of align_core.parse_int
        // V2 Source: src/core/align/labels_and_probe.py:342-345 (parse_int)
        private static int AlignParseInt(object value, int defaultValue)
        {
            if (value == null)
            {
                return defaultValue;
            }
            string text = value as string;
            if (text != null && text.Length == 0)
            {
                return defaultValue;
            }
            double d;
            if (!TryPyFloat(value, out d) || !IsFinite(d))
            {
                return defaultValue;
            }
            return (int)d;
        }

        private static string NormalizeHandle(string handle)
        {
            return (handle ?? "").Trim().ToUpperInvariant();
        }

        private static string NormalizeLayer(string layer, string fallback)
        {
            string trimmed = (layer ?? "").Trim();
            return trimmed.Length > 0 ? trimmed : fallback;
        }

        private static Dictionary<string, bool> CollectSelectedHandles(IList<string> selectedHandles)
        {
            Dictionary<string, bool> set = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (selectedHandles != null)
            {
                for (int i = 0; i < selectedHandles.Count; i++)
                {
                    string h = NormalizeHandle(selectedHandles[i]);
                    if (h.Length > 0)
                    {
                        set[h] = true;
                    }
                }
            }
            return set;
        }

        private static Dictionary<int, bool> CollectColors(IList<int> baselineColors)
        {
            Dictionary<int, bool> set = new Dictionary<int, bool>();
            if (baselineColors != null)
            {
                for (int i = 0; i < baselineColors.Count; i++)
                {
                    set[baselineColors[i]] = true;
                }
            }
            return set;
        }

        private static List<string> SortedKeys(Dictionary<string, bool> dict)
        {
            List<string> keys = new List<string>(dict.Keys);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        private static List<int> SortedInts(Dictionary<int, bool> dict)
        {
            List<int> keys = new List<int>(dict.Keys);
            keys.Sort();
            return keys;
        }

        private static void StableSortByCenter(List<DimensionPlanItem> candidates)
        {
            List<IndexedItem> indexed = new List<IndexedItem>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                indexed.Add(new IndexedItem(i, candidates[i]));
            }
            indexed.Sort(delegate(IndexedItem a, IndexedItem b)
            {
                int cmp = (-a.Item.Center.Y).CompareTo(-b.Item.Center.Y);
                if (cmp != 0) return cmp;
                cmp = a.Item.Center.X.CompareTo(b.Item.Center.X);
                if (cmp != 0) return cmp;
                cmp = string.CompareOrdinal(a.Item.Handle, b.Item.Handle);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });
            candidates.Clear();
            for (int i = 0; i < indexed.Count; i++)
            {
                candidates.Add(indexed[i].Item);
            }
        }

        private static int BisectLeft(IList<double> list, double x, int lo, int hi)
        {
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (list[mid] < x)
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

        private static int BisectRight(IList<double> list, double x, int lo, int hi)
        {
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (x < list[mid])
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

        private static double Hypot(double dx, double dy)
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

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
