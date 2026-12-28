using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using PureCS.Contracts;

namespace PureCS.Core.Align
{
    public static partial class Grouping
    {
        private static readonly Regex _PURE_DIGIT_RE =
            new Regex(@"^\d+$", RegexOptions.Compiled);

        internal delegate double MinVertexDistanceFunction(
            ScanContour first,
            ScanContour second,
            Dictionary<string, List<Point2D>> vertices,
            double? maxDist);

        internal static MinVertexDistanceFunction MinVertexDistanceOverride;

        internal static void SetMinVertexDistanceOverride(
            MinVertexDistanceFunction function)
        {
            MinVertexDistanceOverride = function;
        }

        internal sealed class GroupingContext
        {
            public List<ScanText> Labels;
            public List<AlignTextReason> SkippedTexts;
            public List<ScanContour> Candidates;
            public List<AlignShapeReason> IgnoredShapes;
            public List<AlignShapeReason> SkippedShapes;
            public int ClosedCandidatesTotal;
            public Dictionary<string, List<Point2D>> Vertices;
            public Dictionary<GridCell, List<ScanText>> LabelGrid;
            public Dictionary<GridCell, List<ScanContour>> CandGridBuckets;
            public SpatialAndGeometry.LargeGrid LargeCands;
            public double LabelGridSize;
            public Dictionary<string, List<Point2D>> PtsCache;
            public double DigitPenalty;
            public double MaxLabelGap;
            public double FrameArea;
            public double JoinTol;
            public List<string> HorizontalResultLayers;
            public KeyValueMap LabelFilter;

            public List<ScanContour> Frames;
            public List<ScanContour> OuterPieces;
            public Dictionary<string, List<ScanContour>> HolesByParent;
            public List<AlignGroup> Groups;
            public List<ScanContour> Extras;

            public GroupingContext()
            {
                Labels = new List<ScanText>();
                SkippedTexts = new List<AlignTextReason>();
                Candidates = new List<ScanContour>();
                IgnoredShapes = new List<AlignShapeReason>();
                SkippedShapes = new List<AlignShapeReason>();
                Vertices = new Dictionary<string, List<Point2D>>();
                LabelGrid = new Dictionary<GridCell, List<ScanText>>();
                CandGridBuckets = new Dictionary<GridCell, List<ScanContour>>();
                PtsCache = new Dictionary<string, List<Point2D>>();
                HorizontalResultLayers = new List<string>();
                LabelFilter = new KeyValueMap();
            }
        }

        private sealed class GroupGridRow
        {
            public int GIndex;
            public AlignGroup Group;
            public BBox Box;
        }

        private sealed class AttachmentChoice
        {
            public double Distance;
            public double LabelDistance;
            public NaturalLabelKey LabelKey;
            public int GIndex;
            public AlignGroup Group;
        }

        private sealed class SharedChoice
        {
            public double LabelDistance;
            public double MinBBoxDistance;
            public NaturalLabelKey LabelKey;
            public int GIndex;
            public AlignGroup Group;
        }

        private sealed class PendingAttachment
        {
            public AlignGroup Group;
            public ScanContour Shape;
        }

        // V2 Source: src/core/align/grouping.py:51-57 (_resolve_min_vertex_distance)
        private static MinVertexDistanceFunction ResolveMinVertexDistance()
        {
            if (MinVertexDistanceOverride != null)
            {
                return MinVertexDistanceOverride;
            }
            return new MinVertexDistanceFunction(DefaultMinVertexDistance);
        }

        private static double DefaultMinVertexDistance(
            ScanContour first,
            ScanContour second,
            Dictionary<string, List<Point2D>> vertices,
            double? maxDist)
        {
            return SpatialAndGeometry.MinVertexDistance(
                first, second, vertices, maxDist);
        }

        // V2 Source: src/core/align/grouping.py:60-101 (_shape_attachment_distance)
        private static double ShapeAttachmentDistance(
            ScanContour shape,
            AlignGroup group,
            Dictionary<string, List<Point2D>> vertices,
            double joinTol)
        {
            BBox? shapeBox = LabelsAndProbe.BBoxOf(shape);
            if (!shapeBox.HasValue)
            {
                return double.PositiveInfinity;
            }
            double best = double.PositiveInfinity;
            List<ScanContour> members = group.Members;
            if (members != null && members.Count >= 2)
            {
                ScanContour anchor = group.Anchor;
                string anchorHandle = anchor == null
                    ? ""
                    : AlignValueHelpers.UpperNoTrim(anchor.Handle);
                for (int index = 0; index < members.Count; index++)
                {
                    ScanContour member = members[index];
                    if (AlignValueHelpers.UpperNoTrim(
                            member == null ? null : member.Handle) == anchorHandle)
                    {
                        continue;
                    }
                    BBox? memberBox = LabelsAndProbe.BBoxOf(member);
                    if (memberBox.HasValue &&
                        SpatialAndGeometry.BBoxContains(memberBox, shapeBox) &&
                        SpatialAndGeometry.ShapeContains(member, shape, vertices))
                    {
                        return double.PositiveInfinity;
                    }
                }
            }
            if (members != null)
            {
                MinVertexDistanceFunction minVertex = ResolveMinVertexDistance();
                for (int index = 0; index < members.Count; index++)
                {
                    ScanContour member = members[index];
                    BBox? memberBox = LabelsAndProbe.BBoxOf(member);
                    if (!memberBox.HasValue)
                    {
                        continue;
                    }
                    if (SpatialAndGeometry.BBoxContains(memberBox, shapeBox) &&
                        SpatialAndGeometry.ShapeContains(member, shape, vertices))
                    {
                        return 0.0;
                    }
                    if (SpatialAndGeometry.BBoxContains(shapeBox, memberBox) &&
                        SpatialAndGeometry.ShapeContains(shape, member, vertices))
                    {
                        Point2D groupCenter =
                            LabelsAndProbe.BBoxCenter(memberBox.Value);
                        Point2D extraCenter =
                            LabelsAndProbe.BBoxCenter(shapeBox.Value);
                        Size2D size = LabelsAndProbe.BBoxSize(shapeBox.Value);
                        double tolerance =
                            Math.Max(size.Width, size.Height) * 0.20;
                        if (AlignMath.Hypot(
                                groupCenter.X - extraCenter.X,
                                groupCenter.Y - extraCenter.Y) <= tolerance)
                        {
                            return 0.0;
                        }
                    }
                    if (SpatialAndGeometry.BoxBoxDistance(
                            shapeBox.Value, memberBox.Value) > joinTol)
                    {
                        continue;
                    }
                    double gap = minVertex(
                        shape, member, vertices, (double?)joinTol);
                    if (gap <= joinTol && gap < best)
                    {
                        best = gap;
                    }
                }
            }
            return best;
        }

        // V2 Source: src/core/align/grouping.py:249-250 (_groups_is_pure_digit_label)
        private static bool IsPureDigitLabel(object textValue)
        {
            if (!AlignValueHelpers.PyTruthy(textValue))
            {
                return false;
            }
            string text = AlignValueHelpers.PyString(textValue).Trim();
            return _PURE_DIGIT_RE.Match(text).Success;
        }

        // V2 Source: src/core/align/grouping.py:253-383 (_groups_collect)
        private static GroupingContext GroupsCollect(
            IList<ScanText> texts,
            IList<ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices,
            AlignOptions options)
        {
            if (options == null)
            {
                options = new AlignOptions();
            }
            if (vertices == null)
            {
                vertices = new Dictionary<string, List<Point2D>>();
            }

            double minArea = options.MinArea;
            double minContourSize = options.MinContourSize;
            double maxLabelGap = options.MaxLabelGap;
            double joinTol = options.JoinTol;
            double frameArea = options.FrameArea;
            string[] copyFeatures =
                LabelsAndProbe.NormalizeCopyFeatures(options.LayoutPianFeatures);
            string alignLayer = (options.AlignLayer ?? "").Trim();
            if (alignLayer.Length == 0)
            {
                alignLayer = LabelsAndProbe.ALIGN_LAYER;
            }
            string alignLayerUp = AlignValueHelpers.StripUpper(alignLayer);
            string cleanRaw = options.CleanLayer;
            if (cleanRaw == null)
            {
                cleanRaw = Defaults.NormalizeLayerName(
                    Defaults.CLEAN_DEFAULT_LAYER);
            }
            string cleanLayerLow = AlignValueHelpers.StripLower(cleanRaw);
            List<string> horizontalResultLayers = new List<string>();
            if (options.HorizontalResultLayers != null)
            {
                for (int index = 0;
                    index < options.HorizontalResultLayers.Count;
                    index++)
                {
                    string layer = options.HorizontalResultLayers[index];
                    string stripped = (layer ?? "").Trim();
                    if (stripped.Length > 0)
                    {
                        horizontalResultLayers.Add(stripped);
                    }
                }
            }
            KeyValueMap labelFilter = options.LabelFilter ??
                new KeyValueMap();
            string filterHandle = AlignValueHelpers.StripUpper(
                AlignValueHelpers.PyOrEmptyString(
                    labelFilter.GetValue("handle")));
            string filterEType = (AlignValueHelpers.PyOrEmptyString(
                labelFilter.GetValue("etype"))).Trim();
            object filterColorValue = labelFilter.GetValue("effective_color");
            int? filterColor = null;
            if (filterColorValue != null)
            {
                int parsedColor;
                if (AlignValueHelpers.TryPyInt(
                    filterColorValue, out parsedColor))
                {
                    filterColor = parsedColor;
                }
            }
            bool allowAnyText = AlignValueHelpers.PyTruthy(
                labelFilter.GetValue("allow_any_text"));

            GroupingContext ctx = new GroupingContext();
            ctx.Vertices = vertices;
            ctx.MaxLabelGap = maxLabelGap;
            ctx.FrameArea = frameArea;
            ctx.JoinTol = joinTol;
            ctx.HorizontalResultLayers = horizontalResultLayers;
            ctx.LabelFilter = labelFilter;

            if (texts != null)
            {
                for (int index = 0; index < texts.Count; index++)
                {
                    ScanText text = texts[index];
                    string textLayer = text.Layer ?? "";
                    if (AlignValueHelpers.StripUpper(textLayer) ==
                        alignLayerUp)
                    {
                        continue;
                    }
                    if (cleanLayerLow.Length > 0 &&
                        AlignValueHelpers.StripLower(textLayer) ==
                        cleanLayerLow)
                    {
                        continue;
                    }
                    string rawLabel = !string.IsNullOrEmpty(text.Raw)
                        ? text.Raw
                        : text.Text;
                    string label = !string.IsNullOrEmpty(rawLabel)
                        ? LabelsAndProbe.ExtractLabel(rawLabel, copyFeatures)
                        : text.Label;
                    if (string.IsNullOrEmpty(label) &&
                        !string.IsNullOrEmpty(rawLabel) &&
                        !string.IsNullOrEmpty(text.Label) &&
                        rawLabel == text.Label &&
                        LabelsAndProbe.IsCompactLabel(text.Label) &&
                        !ContainsProductTitleTerm(text.Label))
                    {
                        label = text.Label;
                    }
                    if (string.IsNullOrEmpty(label) && allowAnyText &&
                        LabelsAndProbe.IsProductNumber(
                            rawLabel, copyFeatures))
                    {
                        label = LabelsAndProbe.ExtractAnyLabel(rawLabel);
                    }
                    if (!text.Insert.HasValue ||
                        string.IsNullOrEmpty(label))
                    {
                        continue;
                    }
                    if (labelFilter.Count > 0)
                    {
                        bool sameHandle =
                            filterHandle.Length > 0 &&
                            AlignValueHelpers.UpperNoTrim(text.Handle) ==
                            filterHandle;
                        bool sameType =
                            filterEType.Length == 0 ||
                            text.EType == filterEType;
                        bool sameColor =
                            !filterColor.HasValue ||
                            LabelsAndProbe.EffectiveColor(text) ==
                            filterColor.Value;
                        if (!sameHandle && !(sameType && sameColor))
                        {
                            continue;
                        }
                    }
                    if (label != text.Label)
                    {
                        text = CloneScanText(text);
                        text.Label = label;
                    }
                    ctx.Labels.Add(text);
                }
            }

            if (contours != null)
            {
                for (int index = 0; index < contours.Count; index++)
                {
                    ScanContour shape = contours[index];
                    string shapeLayer = shape.Layer ?? "";
                    if (AlignValueHelpers.StripUpper(shapeLayer) ==
                        alignLayerUp)
                    {
                        continue;
                    }
                    if (cleanLayerLow.Length > 0 &&
                        AlignValueHelpers.StripLower(shapeLayer) ==
                        cleanLayerLow)
                    {
                        continue;
                    }
                    BBox? shapeBox = LabelsAndProbe.BBoxOf(shape);
                    if (!shape.Closed || !shapeBox.HasValue)
                    {
                        continue;
                    }
                    double? areaValue = shape.Area;
                    if (!areaValue.HasValue || areaValue.Value <= minArea)
                    {
                        AlignShapeReason skipped = new AlignShapeReason();
                        skipped.Shape = shape;
                        skipped.Reason = string.Format(
                            CultureInfo.InvariantCulture,
                            "area {0:F6} <= {1:F6}",
                            AlignValueHelpers.NumberOrZero(areaValue),
                            minArea);
                        ctx.SkippedShapes.Add(skipped);
                        continue;
                    }
                    ctx.ClosedCandidatesTotal++;
                    Size2D size = LabelsAndProbe.BBoxSize(shapeBox.Value);
                    if (Math.Max(size.Width, size.Height) < minContourSize)
                    {
                        AlignShapeReason ignored = new AlignShapeReason();
                        ignored.Shape = shape;
                        ignored.Reason = string.Format(
                            CultureInfo.InvariantCulture,
                            "\u8f85\u52a9\u6807\u8bb0\u5c0f\u4e8e {0:F3}",
                            minContourSize);
                        ctx.IgnoredShapes.Add(ignored);
                        continue;
                    }
                    ctx.Candidates.Add(shape);
                }
            }

            double labelGridSize = Math.Max(maxLabelGap, 1.0);
            List<double> spans = new List<double>();
            for (int index = 0; index < ctx.Candidates.Count; index++)
            {
                BBox? box = LabelsAndProbe.BBoxOf(ctx.Candidates[index]);
                if (box.HasValue)
                {
                    Size2D size = LabelsAndProbe.BBoxSize(box.Value);
                    spans.Add(Math.Max(size.Width, size.Height));
                }
            }
            spans.Sort();
            double candGridSize = spans.Count > 0
                ? spans[spans.Count / 2]
                : 400.0;
            candGridSize = Math.Max(100.0, Math.Min(2000.0, candGridSize));
            ctx.LabelGrid = SpatialAndGeometry.BuildPointGrid(
                ctx.Labels, candGridSize);
            SpatialAndGeometry.BBoxGrid candGrid = SpatialAndGeometry.BuildBBoxGrid(
                ctx.Candidates, candGridSize);
            ctx.CandGridBuckets = candGrid.Buckets;
            ctx.LargeCands = candGrid.Large;
            ctx.LabelGridSize = candGridSize;
            for (int index = 0; index < ctx.Candidates.Count; index++)
            {
                ScanContour shape = ctx.Candidates[index];
                string shapeHandle =
                    AlignValueHelpers.UpperNoTrim(shape.Handle);
                ctx.PtsCache[shapeHandle] =
                    SpatialAndGeometry._member_points(shape, vertices);
            }

            object pickedValue = labelFilter.GetValue("picked_label");
            string pickedLabel = AlignValueHelpers.PyOrEmptyString(
                pickedValue);
            ctx.DigitPenalty = IsPureDigitLabel(pickedLabel) ? 0.0 : 250.0;
            return ctx;
        }

        private static bool ContainsProductTitleTerm(string label)
        {
            for (int index = 0;
                index < LabelsAndProbe.PRODUCT_TITLE_TERMS.Length;
                index++)
            {
                if (label.IndexOf(
                    LabelsAndProbe.PRODUCT_TITLE_TERMS[index],
                    StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static ScanText CloneScanText(ScanText source)
        {
            ScanText copy = new ScanText();
            copy.Handle = source.Handle;
            copy.EType = source.EType;
            copy.Layer = source.Layer;
            copy.Color = source.Color;
            copy.EffectiveColor = source.EffectiveColor;
            copy.LL = source.LL;
            copy.UR = source.UR;
            copy.Raw = source.Raw;
            copy.Label = source.Label;
            copy.Text = source.Text;
            copy.Insert = source.Insert;
            copy.RawInsert = source.RawInsert;
            copy.AlignPoint = source.AlignPoint;
            copy.DirVec = source.DirVec;
            copy.Rotation = source.Rotation;
            copy.Height = source.Height;
            copy.Width = source.Width;
            copy.ActualWidth = source.ActualWidth;
            copy.ActualHeight = source.ActualHeight;
            copy.Attachment = source.Attachment;
            copy.RawLL = source.RawLL;
            copy.RawUR = source.RawUR;
            return copy;
        }

        private static ScanContour CloneScanContour(ScanContour source)
        {
            ScanContour copy = new ScanContour();
            copy.Handle = source.Handle;
            copy.EType = source.EType;
            copy.Layer = source.Layer;
            copy.Color = source.Color;
            copy.EffectiveColor = source.EffectiveColor;
            copy.LL = source.LL;
            copy.UR = source.UR;
            copy.Flags = source.Flags;
            copy.Closed = source.Closed;
            copy.Area = source.Area;
            copy.Length = source.Length;
            copy.Radius = source.Radius;
            copy.P10 = source.P10;
            copy.Bulges = source.Bulges == null
                ? new List<double>()
                : new List<double>(source.Bulges);
            copy.FrameLabelCount = source.FrameLabelCount;
            return copy;
        }

        // V2 Source: src/core/align/grouping.py:943-947 (build_groups)
        public static AlignPlan BuildGroups(
            IList<ScanText> texts,
            IList<ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices,
            AlignOptions options)
        {
            GroupingContext ctx = GroupsCollect(
                texts, contours, vertices, options);
            GroupsClassifyAndMatch(ctx);
            return GroupsAttachAndSummarize(ctx);
        }
    }

    internal delegate BBox? AlignBoxLookup<T>(T row);

    internal static class AlignGridSupport
    {
        internal static void BuildBBoxGrid<T>(
            IList<T> rows,
            double cellSize,
            AlignBoxLookup<T> getBox,
            out Dictionary<GridCell, List<T>> buckets,
            out List<T> large)
        {
            buckets = new Dictionary<GridCell, List<T>>();
            large = new List<T>();
            if (rows == null)
            {
                return;
            }
            for (int index = 0; index < rows.Count; index++)
            {
                T row = rows[index];
                BBox? box = getBox(row);
                List<GridCell> cells =
                    SpatialAndGeometry.GridCells(box, cellSize);
                if (cells == null)
                {
                    large.Add(row);
                    continue;
                }
                for (int cellIndex = 0;
                    cellIndex < cells.Count;
                    cellIndex++)
                {
                    List<T> bucket;
                    if (!buckets.TryGetValue(
                        cells[cellIndex], out bucket))
                    {
                        bucket = new List<T>();
                        buckets[cells[cellIndex]] = bucket;
                    }
                    bucket.Add(row);
                }
            }
        }

        internal static List<T> QueryBBoxGrid<T>(
            Dictionary<GridCell, List<T>> buckets,
            List<T> large,
            IList<T> rows,
            BBox? box,
            double cellSize,
            AlignBoxLookup<T> getBox)
        {
            List<GridCell> cells =
                SpatialAndGeometry.GridCells(box, cellSize);
            if (cells == null)
            {
                List<T> fallback = new List<T>();
                if (rows != null)
                {
                    for (int index = 0; index < rows.Count; index++)
                    {
                        fallback.Add(rows[index]);
                    }
                }
                return fallback;
            }
            List<T> found = new List<T>();
            if (large != null && box.HasValue)
            {
                BBox query = box.Value;
                for (int index = 0; index < large.Count; index++)
                {
                    T row = large[index];
                    BBox? rowBox = getBox(row);
                    if (!rowBox.HasValue)
                    {
                        continue;
                    }
                    BBox value = rowBox.Value;
                    if (value.X1 < query.X0 || value.X0 > query.X1 ||
                        value.Y1 < query.Y0 || value.Y0 > query.Y1)
                    {
                        continue;
                    }
                    AddUniqueReference(found, row);
                }
            }
            for (int index = 0; index < cells.Count; index++)
            {
                List<T> bucket;
                if (!buckets.TryGetValue(cells[index], out bucket))
                {
                    continue;
                }
                for (int rowIndex = 0;
                    rowIndex < bucket.Count;
                    rowIndex++)
                {
                    AddUniqueReference(found, bucket[rowIndex]);
                }
            }
            return found;
        }

        private static void AddUniqueReference<T>(List<T> found, T row)
        {
            for (int index = 0; index < found.Count; index++)
            {
                if (object.ReferenceEquals(found[index], row))
                {
                    return;
                }
            }
            found.Add(row);
        }
    }
}
