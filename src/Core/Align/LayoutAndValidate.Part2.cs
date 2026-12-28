using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PureCS.Core.Align
{
    public static partial class LayoutAndValidate
    {
        private sealed class HorizontalPiece
        {
            public AlignGroup Group;
            public bool HasLabel;
            public bool AutoLabel;
            public int? AutoLabelColor;
            public string AutoLabelLayer;
            public Point2D? OrigLabelTarget;
            public int ComponentIndex;
            public int ComponentCount;
            public int QuantityIndex;
            public int QuantityCount;
            public List<ScanContour> Members;
            public Point2D RotationPoint;
            public double RotationAngle;
            public double RotationAngleDeg;
            public double ArcBendBefore;
            public BBox RotatedBBox;
            public double Width;
            public double Height;
            public double LabelWidth;
            public double LabelHeight;
            public double LabelTextHeight;
        }

        private sealed class MemberOwner
        {
            public AlignGroup Group;
            public int ComponentIndex;

            public MemberOwner(AlignGroup group, int componentIndex)
            {
                Group = group;
                ComponentIndex = componentIndex;
            }
        }

        private static bool MemberOwnerEquals(
            MemberOwner first,
            MemberOwner second)
        {
            if (first == null || second == null)
            {
                return first == second;
            }
            return object.ReferenceEquals(first.Group, second.Group) &&
                first.ComponentIndex == second.ComponentIndex;
        }

        // V2 Source: src/core/align/layout_and_validate.py:419-698 (make_horizontal_layout)
        public static AlignLayout MakeHorizontalLayout(
            IList<AlignGroup> groups,
            IList<AlignRow> allRows,
            Dictionary<string, List<Point2D>> vertices,
            AlignOptions options)
        {
            if (options == null)
            {
                options = new AlignOptions();
            }
            double marginY;
            if (options.MarginY.HasValue)
            {
                marginY = options.MarginY.Value;
            }
            else
            {
                double bottomOffset = options.AlignBottomOffset.HasValue
                    ? options.AlignBottomOffset.Value
                    : 1500.0;
                double topOffset = options.AlignTopOffset.HasValue
                    ? options.AlignTopOffset.Value
                    : 0.0;
                marginY = bottomOffset - topOffset;
            }
            double offsetX;
            if (options.OffsetX.HasValue)
            {
                offsetX = options.OffsetX.Value;
            }
            else
            {
                double rightOffset = options.AlignRightOffset.HasValue
                    ? options.AlignRightOffset.Value
                    : 0.0;
                double leftOffset = options.AlignLeftOffset.HasValue
                    ? options.AlignLeftOffset.Value
                    : 0.0;
                offsetX = rightOffset - leftOffset;
            }
            double labelGap = options.LabelGap.HasValue
                ? options.LabelGap.Value
                : 180.0;
            double rowGap = options.RowGap.HasValue
                ? options.RowGap.Value
                : 320.0;
            double labelColGap = options.LabelColGap.HasValue
                ? options.LabelColGap.Value
                : 35.0;
            double defaultLabelHeight = options.LabelHeight.HasValue
                ? options.LabelHeight.Value
                : 160.0;
            double? destY = options.DestY;
            double? destX = options.DestX;

            List<AlignGroup> sortedGroups = new List<AlignGroup>();
            if (groups != null)
            {
                for (int index = 0; index < groups.Count; index++)
                {
                    sortedGroups.Add(groups[index]);
                }
            }
            double labelTextHeight =
                LabelsAndProbe.UniformLabelTextHeight(
                    sortedGroups, defaultLabelHeight);

            List<BBox?> boxes = new List<BBox?>();
            if (allRows != null)
            {
                for (int index = 0; index < allRows.Count; index++)
                {
                    BBox? box = LabelsAndProbe.BBoxOf(allRows[index]);
                    if (box.HasValue)
                    {
                        boxes.Add(box);
                    }
                }
            }
            List<BBox?> anchorBoxes =
                LabelsAndProbe.GroupAnchorBoxes(sortedGroups);
            BBox? drawingBox = LabelsAndProbe.RobustAnchorBox(
                anchorBoxes.Count > 0 ? anchorBoxes : boxes);
            if (!drawingBox.HasValue)
            {
                throw new InvalidOperationException(
                    "drawing has no usable bounding boxes");
            }

            AlignCollection.StableSort(
                sortedGroups,
                delegate(AlignGroup first, AlignGroup second)
                {
                    int firstKey = GroupIsUnlabeled(first) ? 1 : 0;
                    int secondKey = GroupIsUnlabeled(second) ? 1 : 0;
                    return firstKey.CompareTo(secondKey);
                });

            bool hasAnyAutoLabel = false;
            for (int index = 0;
                index < sortedGroups.Count;
                index++)
            {
                AlignGroup group = sortedGroups[index];
                if (group != null && group.AutoLabel)
                {
                    hasAnyAutoLabel = true;
                    break;
                }
            }
            if (labelTextHeight <= 0.0 && hasAnyAutoLabel)
            {
                List<double> dimensions = new List<double>();
                for (int index = 0;
                    index < sortedGroups.Count;
                    index++)
                {
                    AlignGroup group = sortedGroups[index];
                    BBox? groupBox = group == null
                        ? (BBox?)null
                        : group.BBox;
                    if (groupBox.HasValue)
                    {
                        Size2D size =
                            LabelsAndProbe.BBoxSize(groupBox.Value);
                        double dimension = Math.Max(
                            size.Width, size.Height);
                        if (dimension > 0.0)
                        {
                            dimensions.Add(dimension);
                        }
                    }
                }
                if (dimensions.Count > 0)
                {
                    dimensions.Sort();
                    double median =
                        dimensions[dimensions.Count / 2];
                    labelTextHeight = AlignMath.RoundToEven(
                        Math.Max(
                            12.0,
                            Math.Min(
                                defaultLabelHeight,
                                median * 0.10)),
                        1);
                }
                else
                {
                    labelTextHeight = defaultLabelHeight;
                }
            }

            bool expandLabelQuantity =
                options.ExpandLabelQuantity;
            int maxLabelQuantity = options.MaxLabelQuantity.HasValue
                ? options.MaxLabelQuantity.Value
                : 500;
            object quantityUnits = options.AlignQuantityUnits;

            List<HorizontalPiece> pieces =
                new List<HorizontalPiece>();
            int arcPieceCount = 0;
            int arcFlippedCount = 0;
            int autoLabelCount = 0;
            for (int groupIndex = 0;
                groupIndex < sortedGroups.Count;
                groupIndex++)
            {
                AlignGroup group = sortedGroups[groupIndex];
                List<GroupComponent> components =
                    DeviationAndRotation.SplitGroupComponents(
                        group, vertices);
                bool isOrigLabeled = !GroupIsUnlabeled(group);
                bool isAutoLabeled = group != null &&
                    group.AutoLabel &&
                    !string.IsNullOrEmpty(group.Label);
                bool hasLabel = isOrigLabeled || isAutoLabeled;
                string labelText = hasLabel
                    ? (group.Label ?? "")
                    : "";
                int quantity = expandLabelQuantity &&
                    isOrigLabeled
                    ? LabelsAndProbe.ParseLabelQuantity(
                        labelText,
                        maxLabelQuantity,
                        quantityUnits)
                    : 1;
                for (int componentIndex = 0;
                    componentIndex < components.Count;
                    componentIndex++)
                {
                    GroupComponent component =
                        components[componentIndex];
                    BBox componentBox = component.BBox.Value;
                    Point2D center =
                        LabelsAndProbe.BBoxCenter(componentBox);
                    LeftFacingRotationResult rotation =
                        DeviationAndRotation.LeftFacingRotation(
                            component.Members, vertices);
                    BBox? rotatedValue =
                        DeviationAndRotation.RotatedBBox(
                            component.Members,
                            vertices,
                            center,
                            rotation.Angle);
                    BBox rotated = rotatedValue.HasValue
                        ? rotatedValue.Value
                        : componentBox;
                    Size2D rotatedSize =
                        LabelsAndProbe.BBoxSize(rotated);
                    ScanText text = group == null
                        ? null
                        : group.Text;
                    double sourceLabelHeight = text == null
                        ? defaultLabelHeight
                        : AlignValueHelpers.NonZeroOr(
                            text.Height,
                            defaultLabelHeight);
                    double labelHeight =
                        AlignValueHelpers.NonZeroOr(
                            labelTextHeight,
                            sourceLabelHeight);
                    double labelWidth = hasLabel
                        ? EstimateLabelWidth(
                            labelText,
                            labelHeight,
                            text)
                        : 0.0;
                    if (isAutoLabeled)
                    {
                        autoLabelCount++;
                    }
                    bool isArcPiece = Math.Abs(
                        rotation.Score) >
                        DeviationAndRotation.ARC_BEND_EPS;
                    bool isArcFlipped = rotation.Score >
                        DeviationAndRotation.ARC_BEND_EPS;
                    for (int quantityIndex = 0;
                        quantityIndex < quantity;
                        quantityIndex++)
                    {
                        if (isArcPiece)
                        {
                            arcPieceCount++;
                            if (isArcFlipped)
                            {
                                arcFlippedCount++;
                            }
                        }
                        HorizontalPiece piece =
                            new HorizontalPiece();
                        piece.Group = group;
                        piece.HasLabel = hasLabel;
                        piece.AutoLabel = isAutoLabeled;
                        piece.AutoLabelColor = isAutoLabeled
                            ? (int?)NormalizeAutoLabelColor(
                                group.AutoLabelColor)
                            : (int?)null;
                        piece.AutoLabelLayer = isAutoLabeled
                            ? (string.IsNullOrEmpty(
                                group.AutoLabelLayer)
                                ? "0"
                                : group.AutoLabelLayer)
                            : "";
                        piece.OrigLabelTarget = null;
                        piece.ComponentIndex = componentIndex;
                        piece.ComponentCount = components.Count;
                        piece.QuantityIndex = quantityIndex;
                        piece.QuantityCount = quantity;
                        piece.Members = component.Members;
                        piece.RotationPoint = center;
                        piece.RotationAngle = rotation.Angle;
                        piece.RotationAngleDeg =
                            rotation.Angle * 180.0 / Math.PI;
                        piece.ArcBendBefore = rotation.Score;
                        piece.RotatedBBox = rotated;
                        piece.Width = rotatedSize.Width;
                        piece.Height = rotatedSize.Height;
                        piece.LabelWidth = labelWidth;
                        piece.LabelHeight = labelHeight;
                        piece.LabelTextHeight = labelTextHeight;
                        pieces.Add(piece);
                    }
                }
            }

            if (pieces.Count == 0)
            {
                AlignLayout emptyLayout = new AlignLayout();
                emptyLayout.Items = new List<AlignLayoutItem>();
                emptyLayout.DestX = drawingBox.Value.X0;
                emptyLayout.DestY = drawingBox.Value.Y1;
                emptyLayout.DrawingBox = drawingBox;
                emptyLayout.FinalRight = drawingBox.Value.X0;
                emptyLayout.MaxWidth = 0.0;
                emptyLayout.MaxHeight = 0.0;
                emptyLayout.PieceCount = 0;
                emptyLayout.LabelCopyCount = 0;
                emptyLayout.AutoLabelCount = 0;
                emptyLayout.QuantityExpandedCount = 0;
                emptyLayout.LabelLineY = drawingBox.Value.Y0;
                emptyLayout.ArcPieceCount = 0;
                emptyLayout.ArcFlippedCount = 0;
                emptyLayout.LabelTextHeight = 0.0;
                emptyLayout.Kind = AlignLayoutKind.Horizontal;
                return emptyLayout;
            }

            double maxHeight = pieces[0].Height;
            for (int index = 1; index < pieces.Count; index++)
            {
                if (pieces[index].Height > maxHeight)
                {
                    maxHeight = pieces[index].Height;
                }
            }
            if (!destY.HasValue)
            {
                destY = drawingBox.Value.Y0 - marginY -
                    maxHeight / 2.0;
            }
            double labelLineY = destY.Value -
                maxHeight / 2.0 - labelGap;
            double cursorX = !destX.HasValue
                ? drawingBox.Value.X0 + offsetX
                : destX.Value;
            double startX = cursorX;
            double? firstCenter = null;
            List<AlignLayoutItem> layoutItems =
                new List<AlignLayoutItem>();
            int labelCopyCount = 0;
            int quantityExpandedCount = 0;

            for (int index = 0;
                index < pieces.Count;
                index++)
            {
                HorizontalPiece piece = pieces[index];
                int order = index + 1;
                bool hasLabel = piece.HasLabel;
                ScanText text = hasLabel &&
                    piece.Group != null
                    ? piece.Group.Text
                    : null;
                double targetLeft = cursorX;
                double targetBottom = destY.Value -
                    piece.Height / 2.0;
                BBox targetBox = new BBox(
                    targetLeft,
                    targetBottom,
                    targetLeft + piece.Width,
                    targetBottom + piece.Height);
                double shapeCenterX =
                    (targetBox.X0 + targetBox.X1) / 2.0;
                if (!firstCenter.HasValue)
                {
                    firstCenter = shapeCenterX;
                }
                Point2D rotatedCenter =
                    LabelsAndProbe.BBoxCenter(
                        piece.RotatedBBox);
                double shapeDx =
                    shapeCenterX - rotatedCenter.X;
                double shapeDy =
                    destY.Value - rotatedCenter.Y;

                double sourceLabelHeight = text == null
                    ? defaultLabelHeight
                    : AlignValueHelpers.NonZeroOr(
                        text.Height,
                        defaultLabelHeight);
                double labelHeight =
                    AlignValueHelpers.NonZeroOr(
                        piece.LabelTextHeight,
                        sourceLabelHeight);
                double labelBoxHeight = Math.Max(
                    defaultLabelHeight,
                    labelHeight * 1.5);
                BBox? textVisualBox = text != null
                    ? LabelsAndProbe._text_visual_bbox(text)
                    : (BBox?)null;
                if (textVisualBox.HasValue)
                {
                    double textBoxHeight =
                        textVisualBox.Value.Y1 -
                        textVisualBox.Value.Y0;
                    if (textBoxHeight > 0.0 &&
                        textBoxHeight <= labelHeight * 4.0)
                    {
                        labelBoxHeight = Math.Max(
                            labelBoxHeight,
                            textBoxHeight);
                    }
                }
                Point2D labelTarget = new Point2D(
                    shapeCenterX,
                    labelLineY);
                bool isAutoLabeled = piece.AutoLabel;
                int quantityIndex =
                    piece.QuantityIndex;
                int quantityCount =
                    piece.QuantityCount == 0
                    ? 1
                    : piece.QuantityCount;
                bool isLabelCopy = hasLabel &&
                    !isAutoLabeled &&
                    (piece.ComponentIndex > 0 ||
                     quantityIndex > 0);
                if (isLabelCopy)
                {
                    labelCopyCount++;
                }
                if (quantityIndex > 0)
                {
                    quantityExpandedCount++;
                }
                AlignLayoutItem item =
                    new AlignLayoutItem();
                item.Order = order;
                item.Group = piece.Group;
                item.HasLabel = hasLabel;
                item.AutoLabel = isAutoLabeled;
                item.AutoLabelColor =
                    piece.AutoLabelColor;
                item.AutoLabelLayer =
                    piece.AutoLabelLayer ?? "";
                item.OrigLabelTarget =
                    piece.OrigLabelTarget;
                item.Label = hasLabel &&
                    piece.Group != null
                    ? piece.Group.Label
                    : "";
                item.Members = piece.Members;
                item.ComponentIndex =
                    piece.ComponentIndex;
                item.ComponentCount =
                    piece.ComponentCount;
                item.QuantityIndex = quantityIndex;
                item.QuantityCount = quantityCount;
                item.RotationPoint =
                    piece.RotationPoint;
                item.RotationAngle =
                    piece.RotationAngle;
                item.RotationAngleDeg =
                    piece.RotationAngleDeg;
                item.ArcBendBefore =
                    piece.ArcBendBefore;
                item.ShapeDx = shapeDx;
                item.ShapeDy = shapeDy;
                item.ShapeTarget = targetBox;
                item.LabelTarget = labelTarget;
                item.LabelCopy = isLabelCopy;
                item.LabelBoxHeight = labelBoxHeight;
                item.LabelWidth = hasLabel
                    ? piece.LabelWidth
                    : 0.0;
                item.LabelTextHeight =
                    piece.LabelTextHeight;
                item.ShapeCenterX = shapeCenterX;
                layoutItems.Add(item);

                double nextLabelWidth = 0.0;
                double nextPieceWidth = 0.0;
                if (order < pieces.Count)
                {
                    nextLabelWidth =
                        pieces[order].LabelWidth;
                    nextPieceWidth =
                        pieces[order].Width;
                }
                double shapePitch =
                    piece.Width + rowGap;
                double currentLabelWidth = hasLabel
                    ? piece.LabelWidth
                    : 0.0;
                double labelPitch;
                if (currentLabelWidth > 0.0 &&
                    nextLabelWidth > 0.0)
                {
                    labelPitch =
                        (currentLabelWidth +
                         nextLabelWidth) / 2.0 +
                        labelColGap +
                        (piece.Width -
                         nextPieceWidth) / 2.0;
                }
                else
                {
                    labelPitch = 0.0;
                }
                cursorX += Math.Max(
                    shapePitch, labelPitch);
            }

            double maxWidth = pieces[0].Width;
            for (int index = 1; index < pieces.Count; index++)
            {
                if (pieces[index].Width > maxWidth)
                {
                    maxWidth = pieces[index].Width;
                }
            }
            AlignLayout layout = new AlignLayout();
            layout.Items = layoutItems;
            layout.DestX = firstCenter.Value;
            layout.DestY = destY.Value;
            layout.StartX = startX;
            layout.DrawingBox = drawingBox;
            layout.FinalRight =
                layoutItems[layoutItems.Count - 1]
                    .ShapeTarget.Value.X1;
            layout.MaxWidth = maxWidth;
            layout.MaxHeight = maxHeight;
            layout.PieceCount = pieces.Count;
            layout.LabelCopyCount = labelCopyCount;
            layout.AutoLabelCount = autoLabelCount;
            layout.QuantityExpandedCount =
                quantityExpandedCount;
            layout.LabelGap = labelGap;
            layout.LabelLineY = labelLineY;
            layout.RowGap = rowGap;
            layout.LabelColGap = labelColGap;
            layout.ArcPieceCount = arcPieceCount;
            layout.ArcFlippedCount = arcFlippedCount;
            layout.LabelTextHeight = labelTextHeight;
            layout.Kind = AlignLayoutKind.Horizontal;
            return layout;
        }

        // V2 Source: src/core/align/layout_and_validate.py:701-726 (validate_layout)
        public static List<string> ValidateLayout(AlignLayout layout)
        {
            List<string> problems = new List<string>();
            if (layout == null || layout.Items == null)
            {
                return problems;
            }
            for (int index = 0;
                index < layout.Items.Count;
                index++)
            {
                AlignLayoutItem item = layout.Items[index];
                BBox box = item.ShapeTarget.Value;
                if (box.X1 <= box.X0 || box.Y1 <= box.Y0)
                {
                    problems.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "order {0} has invalid target bbox",
                            item.Order));
                }
                if (index > 0)
                {
                    BBox previous =
                        layout.Items[index - 1]
                            .ShapeTarget.Value;
                    if (box.Y1 > previous.Y0 + 1.0e-6)
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "order {0} overlaps previous product vertically",
                                item.Order));
                    }
                }
                if (Math.Abs(
                    (box.X0 + box.X1) / 2.0 -
                    layout.DestX) > 1.0e-6)
                {
                    problems.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "order {0} is not centered",
                            item.Order));
                }
                if (item.LabelTarget.HasValue &&
                    item.LabelTarget.Value.Y >= box.Y0)
                {
                    problems.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "order {0} label is not below product",
                            item.Order));
                }
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>();
            for (int index = 0;
                index < layout.Items.Count;
                index++)
            {
                AlignLayoutItem item = layout.Items[index];
                if (item.Group == null ||
                    item.Group.Members == null)
                {
                    continue;
                }
                for (int memberIndex = 0;
                    memberIndex < item.Group.Members.Count;
                    memberIndex++)
                {
                    string handle =
                        item.Group.Members[memberIndex].Handle;
                    if (seen.ContainsKey(handle))
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "shape {0} appears in multiple groups",
                                handle));
                    }
                    seen[handle] = true;
                }
            }
            return problems;
        }

        // V2 Source: src/core/align/layout_and_validate.py:729-789 (validate_horizontal_layout)
        public static List<string> ValidateHorizontalLayout(
            AlignLayout layout)
        {
            List<string> problems = new List<string>();
            if (layout == null || layout.Items == null)
            {
                return problems;
            }
            for (int index = 0;
                index < layout.Items.Count;
                index++)
            {
                AlignLayoutItem item = layout.Items[index];
                BBox box = item.ShapeTarget.Value;
                double width = box.X1 - box.X0;
                double height = box.Y1 - box.Y0;
                if (width <= 0.0 || height <= 0.0)
                {
                    problems.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "order {0} has invalid target bbox",
                            item.Order));
                }
                if (width > height * 1.02 + 0.5)
                {
                    problems.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "order {0} long side is not vertical ({1:F3} x {2:F3})",
                            item.Order,
                            width,
                            height));
                }
                double centerY =
                    (box.Y0 + box.Y1) / 2.0;
                if (Math.Abs(
                    centerY - layout.DestY) > 1.0)
                {
                    problems.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "order {0} is not horizontally aligned",
                            item.Order));
                }
                if (index > 0)
                {
                    AlignLayoutItem previousItem =
                        layout.Items[index - 1];
                    BBox previous =
                        previousItem.ShapeTarget.Value;
                    if (box.X0 <
                        previous.X1 - 1.0e-6)
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "order {0} overlaps previous piece horizontally",
                                item.Order));
                    }
                    double previousLabelWidth =
                        AlignValueHelpers.NumberOrZero(
                            previousItem.LabelWidth);
                    double currentLabelWidth =
                        AlignValueHelpers.NumberOrZero(
                            item.LabelWidth);
                    if (previousLabelWidth > 0.0 &&
                        currentLabelWidth > 0.0)
                    {
                        double previousRight =
                            previousItem.LabelTarget.Value.X +
                            previousLabelWidth / 2.0;
                        double currentLeft =
                            item.LabelTarget.Value.X -
                            currentLabelWidth / 2.0;
                        if (currentLeft <
                            previousRight - 1.0e-6)
                        {
                            problems.Add(
                                string.Format(
                                    CultureInfo.InvariantCulture,
                                    "order {0} label overlaps previous label ({1:F3} < {2:F3})",
                                    item.Order,
                                    currentLeft,
                                    previousRight));
                        }
                    }
                }
                if (item.HasLabel)
                {
                    Point2D labelBox =
                        item.LabelTarget.Value;
                    if (labelBox.Y >= box.Y0)
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "order {0} label is not below piece",
                                item.Order));
                    }
                    if (labelBox.X <
                        (box.X0 + box.X1) / 2.0 - 1.0e-6)
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "order {0} label is left of piece center",
                                item.Order));
                    }
                    if (Math.Abs(
                        labelBox.Y -
                        layout.LabelLineY) > 1.0e-6)
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "order {0} label is not on the common line",
                                item.Order));
                    }
                }
            }

            Dictionary<string, bool> seenSlots =
                new Dictionary<string, bool>();
            Dictionary<string, MemberOwner> handleOwner =
                new Dictionary<string, MemberOwner>();
            for (int index = 0;
                index < layout.Items.Count;
                index++)
            {
                AlignLayoutItem item = layout.Items[index];
                MemberOwner owner = new MemberOwner(
                    item.Group,
                    item.ComponentIndex);
                int quantityIndex = item.QuantityIndex;
                if (item.Members == null)
                {
                    continue;
                }
                for (int memberIndex = 0;
                    memberIndex < item.Members.Count;
                    memberIndex++)
                {
                    string handle =
                        item.Members[memberIndex].Handle;
                    MemberOwner previousOwner;
                    bool hasPreviousOwner =
                        handleOwner.TryGetValue(
                            handle,
                            out previousOwner);
                    string slotKey = handle + "\0" +
                        quantityIndex.ToString(
                            CultureInfo.InvariantCulture);
                    if ((hasPreviousOwner &&
                         !MemberOwnerEquals(
                             previousOwner, owner)) ||
                        seenSlots.ContainsKey(slotKey))
                    {
                        problems.Add(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "shape {0} appears in multiple pieces",
                                handle));
                    }
                    handleOwner[handle] = owner;
                    seenSlots[slotKey] = true;
                }
            }
            return problems;
        }

        // V2 Source: src/core/align/layout_and_validate.py:792-815 (write_plan)
        public static void WritePlan(
            string path,
            AlignPlan plan,
            AlignLayout layout)
        {
            UTF8Encoding encoding = new UTF8Encoding(false);
            FileStream stream = new FileStream(
                path,
                FileMode.Create,
                FileAccess.Write);
            try
            {
                List<string> lines = new List<string>();
                lines.Add("# AutoCut alignment plan");
                lines.Add(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "# groups={0} labels={1} pieces={2} frames={3} ignored={4} unassigned={5}",
                        plan.Groups.Count,
                        plan.LabelsTotal,
                        plan.PiecesTotal,
                        plan.Frames.Count,
                        plan.IgnoredShapes == null
                            ? 0
                            : plan.IgnoredShapes.Count,
                        plan.UnassignedShapes == null
                            ? 0
                            : plan.UnassignedShapes.Count));
                lines.Add(
                    "order\tlabel\tcopied\tshapes\tshape_handles\tdest_x\tdest_y");
                for (int index = 0;
                    index < layout.Items.Count;
                    index++)
                {
                    AlignLayoutItem item =
                        layout.Items[index];
                    BBox target =
                        item.ShapeTarget.Value;
                    List<string> handles =
                        new List<string>();
                    for (int memberIndex = 0;
                        memberIndex < item.Members.Count;
                        memberIndex++)
                    {
                        handles.Add(
                            item.Members[memberIndex].Handle ??
                            "");
                    }
                    lines.Add(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}\t{1}\t{2}\t{3}\t{4}\t{5:F6}\t{6:F6}",
                            item.Order,
                            item.Label ?? "",
                            item.LabelCopy ? "1" : "0",
                            item.Members.Count,
                            string.Join(",", handles.ToArray()),
                            (target.X0 + target.X1) / 2.0,
                            target.Y1));
                }
                byte[] payload = encoding.GetBytes(
                    string.Join("\r\n", lines.ToArray()) +
                    "\r\n");
                stream.Write(payload, 0, payload.Length);
            }
            finally
            {
                stream.Close();
            }
        }
    }
}
