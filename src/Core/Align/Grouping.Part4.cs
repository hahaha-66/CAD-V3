using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public static partial class Grouping
    {
        // V2 Source: src/core/align/grouping.py:744-755 (_groups_attach_and_summarize._index_member)
        private static void IndexMemberForAttachment(
            Dictionary<GridCell, Dictionary<int, bool>> groupGrid,
            Dictionary<int, bool> largeGroups,
            int groupIndex,
            ScanContour member,
            double joinTol,
            double attachCell)
        {
            BBox? memberBoxValue = LabelsAndProbe.BBoxOf(member);
            if (!memberBoxValue.HasValue)
            {
                return;
            }
            BBox memberBox = memberBoxValue.Value;
            BBox expanded = new BBox(
                memberBox.X0 - joinTol,
                memberBox.Y0 - joinTol,
                memberBox.X1 + joinTol,
                memberBox.Y1 + joinTol);
            List<GridCell> cells =
                SpatialAndGeometry.GridCells(expanded, attachCell);
            if (cells == null)
            {
                largeGroups[groupIndex] = true;
            }
            else
            {
                for (int index = 0; index < cells.Count; index++)
                {
                    Dictionary<int, bool> bucket;
                    if (!groupGrid.TryGetValue(
                        cells[index], out bucket))
                    {
                        bucket = new Dictionary<int, bool>();
                        groupGrid[cells[index]] = bucket;
                    }
                    bucket[groupIndex] = true;
                }
            }
        }

        private static BBox? GetGroupGridRowBox(GroupGridRow row)
        {
            return row == null ? (BBox?)null : (BBox?)row.Box;
        }

        private static int CompareSharedChoices(
            SharedChoice first,
            SharedChoice second)
        {
            int compare = first.LabelDistance.CompareTo(
                second.LabelDistance);
            if (compare != 0)
            {
                return compare;
            }
            compare = first.MinBBoxDistance.CompareTo(
                second.MinBBoxDistance);
            if (compare != 0)
            {
                return compare;
            }
            return first.LabelKey.CompareTo(second.LabelKey);
        }

        // V2 Source: src/core/align/grouping.py:723-940 (_groups_attach_and_summarize)
        private static AlignPlan GroupsAttachAndSummarize(
            GroupingContext ctx)
        {
            List<ScanText> labels = ctx.Labels;
            List<AlignTextReason> skippedTexts = ctx.SkippedTexts;
            List<AlignShapeReason> ignoredShapes =
                ctx.IgnoredShapes;
            List<AlignShapeReason> skippedShapes =
                ctx.SkippedShapes;
            int closedCandidatesTotal =
                ctx.ClosedCandidatesTotal;
            Dictionary<string, List<Point2D>> vertices =
                ctx.Vertices;
            List<ScanContour> frames = ctx.Frames;
            List<AlignGroup> groups = ctx.Groups;
            List<ScanContour> extras = ctx.Extras;
            double labelGridSize = ctx.LabelGridSize;
            double maxLabelGap = ctx.MaxLabelGap;
            double joinTol = ctx.JoinTol;
            KeyValueMap labelFilter = ctx.LabelFilter;

            double attachCell = Math.Max(joinTol * 10.0, 200.0);
            Dictionary<GridCell, Dictionary<int, bool>> groupGrid =
                new Dictionary<GridCell, Dictionary<int, bool>>();
            Dictionary<int, bool> largeGroups =
                new Dictionary<int, bool>();

            for (int groupIndex = 0;
                groupIndex < groups.Count;
                groupIndex++)
            {
                AlignGroup group = groups[groupIndex];
                for (int memberIndex = 0;
                    memberIndex < group.Members.Count;
                    memberIndex++)
                {
                    IndexMemberForAttachment(
                        groupGrid,
                        largeGroups,
                        groupIndex,
                        group.Members[memberIndex],
                        joinTol,
                        attachCell);
                }
            }

            while (extras.Count > 0)
            {
                bool attached = false;
                List<ScanContour> remaining =
                    new List<ScanContour>();
                for (int shapeIndex = 0;
                    shapeIndex < extras.Count;
                    shapeIndex++)
                {
                    ScanContour shape = extras[shapeIndex];
                    BBox? shapeBox = LabelsAndProbe.BBoxOf(shape);
                    Dictionary<int, bool> candidateIndices =
                        new Dictionary<int, bool>();
                    foreach (KeyValuePair<int, bool> pair in largeGroups)
                    {
                        candidateIndices[pair.Key] = true;
                    }
                    if (shapeBox.HasValue)
                    {
                        List<GridCell> shapeCells =
                            SpatialAndGeometry.GridCells(
                                shapeBox.Value, attachCell);
                        if (shapeCells == null)
                        {
                            candidateIndices.Clear();
                            for (int index = 0;
                                index < groups.Count;
                                index++)
                            {
                                candidateIndices[index] = true;
                            }
                        }
                        else
                        {
                            for (int cellIndex = 0;
                                cellIndex < shapeCells.Count;
                                cellIndex++)
                            {
                                Dictionary<int, bool> bucket;
                                if (!groupGrid.TryGetValue(
                                    shapeCells[cellIndex],
                                    out bucket))
                                {
                                    continue;
                                }
                                foreach (KeyValuePair<int, bool> pair
                                    in bucket)
                                {
                                    candidateIndices[pair.Key] = true;
                                }
                            }
                        }
                    }
                    else
                    {
                        candidateIndices.Clear();
                        for (int index = 0;
                            index < groups.Count;
                            index++)
                        {
                            candidateIndices[index] = true;
                        }
                    }
                    List<int> sortedCandidates =
                        new List<int>(candidateIndices.Keys);
                    sortedCandidates.Sort();
                    List<AttachmentChoice> choices =
                        new List<AttachmentChoice>();
                    for (int candidateIndex = 0;
                        candidateIndex < sortedCandidates.Count;
                        candidateIndex++)
                    {
                        int groupIndex =
                            sortedCandidates[candidateIndex];
                        AlignGroup group = groups[groupIndex];
                        double distance = ShapeAttachmentDistance(
                            shape, group, vertices, joinTol);
                        if (distance <= joinTol)
                        {
                            Point2D? anchorPoint =
                                LabelsAndProbe.TextAnchor(group.Text);
                            if (!anchorPoint.HasValue &&
                                group.Text != null)
                            {
                                anchorPoint = group.Text.Insert;
                            }
                            if (!anchorPoint.HasValue ||
                                !shapeBox.HasValue)
                            {
                                throw new InvalidOperationException(
                                    "group label point or shape bbox is missing");
                            }
                            double labelDistance =
                                SpatialAndGeometry.PointBoxDistance(
                                    anchorPoint.Value,
                                    shapeBox.Value);
                            AttachmentChoice choice =
                                new AttachmentChoice();
                            choice.Distance = distance;
                            choice.LabelDistance = labelDistance;
                            choice.LabelKey =
                                DeviationAndRotation.NaturalLabelKeyFor(
                                    group.Label);
                            choice.GIndex = groupIndex;
                            choice.Group = group;
                            choices.Add(choice);
                        }
                    }
                    if (choices.Count == 0)
                    {
                        remaining.Add(shape);
                        continue;
                    }
                    AlignCollection.StableSort(
                        choices,
                        delegate(AttachmentChoice first,
                            AttachmentChoice second)
                        {
                            int compare = first.Distance.CompareTo(
                                second.Distance);
                            if (compare != 0)
                            {
                                return compare;
                            }
                            compare = first.LabelDistance.CompareTo(
                                second.LabelDistance);
                            if (compare != 0)
                            {
                                return compare;
                            }
                            return first.LabelKey.CompareTo(
                                second.LabelKey);
                        });
                    AttachmentChoice bestChoice = choices[0];
                    bestChoice.Group.Members.Add(shape);
                    IndexMemberForAttachment(
                        groupGrid,
                        largeGroups,
                        bestChoice.GIndex,
                        shape,
                        joinTol,
                        attachCell);
                    attached = true;
                }
                extras = remaining;
                if (!attached)
                {
                    break;
                }
            }

            Dictionary<ShapeStyle, bool> productStyles =
                new Dictionary<ShapeStyle, bool>();
            for (int groupIndex = 0;
                groupIndex < groups.Count;
                groupIndex++)
            {
                AlignGroup group = groups[groupIndex];
                for (int memberIndex = 0;
                    memberIndex < group.Members.Count;
                    memberIndex++)
                {
                    productStyles[LabelsAndProbe.ShapeStyle(
                        group.Members[memberIndex])] = true;
                }
            }

            if (extras.Count > 0 && groups.Count > 0)
            {
                List<ScanContour> sharedRemaining =
                    new List<ScanContour>();
                double sharedBBoxTol =
                    Math.Max(joinTol * 5.0, 150.0);
                List<List<BBox>> originalGroupBoxes =
                    new List<List<BBox>>();
                List<BBox?> originalAnchorBoxes =
                    new List<BBox?>();
                List<GroupGridRow> groupGridRows =
                    new List<GroupGridRow>();
                for (int groupIndex = 0;
                    groupIndex < groups.Count;
                    groupIndex++)
                {
                    AlignGroup group = groups[groupIndex];
                    List<BBox> memberBoxes = new List<BBox>();
                    List<BBox?> unionBoxes = new List<BBox?>();
                    for (int memberIndex = 0;
                        memberIndex < group.Members.Count;
                        memberIndex++)
                    {
                        BBox? memberBox =
                            LabelsAndProbe.BBoxOf(
                                group.Members[memberIndex]);
                        if (memberBox.HasValue)
                        {
                            memberBoxes.Add(memberBox.Value);
                            unionBoxes.Add(memberBox);
                        }
                    }
                    originalGroupBoxes.Add(memberBoxes);
                    originalAnchorBoxes.Add(
                        LabelsAndProbe.BBoxOf(group.Anchor));
                    BBox? unionBox =
                        LabelsAndProbe.BBoxUnion(unionBoxes);
                    if (unionBox.HasValue)
                    {
                        GroupGridRow row = new GroupGridRow();
                        row.GIndex = groupIndex;
                        row.Group = group;
                        row.Box = unionBox.Value;
                        groupGridRows.Add(row);
                    }
                }
                double sharedCell =
                    Math.Max(sharedBBoxTol, 100.0);
                Dictionary<GridCell, List<GroupGridRow>>
                    sharedBuckets;
                List<GroupGridRow> sharedLarge;
                AlignGridSupport.BuildBBoxGrid<GroupGridRow>(
                    groupGridRows,
                    sharedCell,
                    new AlignBoxLookup<GroupGridRow>(
                        GetGroupGridRowBox),
                    out sharedBuckets,
                    out sharedLarge);
                List<PendingAttachment> pendingAttach =
                    new List<PendingAttachment>();
                for (int shapeIndex = 0;
                    shapeIndex < extras.Count;
                    shapeIndex++)
                {
                    ScanContour shape = extras[shapeIndex];
                    BBox? shapeBox =
                        LabelsAndProbe.BBoxOf(shape);
                    if (!shapeBox.HasValue ||
                        !productStyles.ContainsKey(
                            LabelsAndProbe.ShapeStyle(shape)))
                    {
                        sharedRemaining.Add(shape);
                        continue;
                    }
                    BBox searchBox = new BBox(
                        shapeBox.Value.X0 - sharedBBoxTol,
                        shapeBox.Value.Y0 - sharedBBoxTol,
                        shapeBox.Value.X1 + sharedBBoxTol,
                        shapeBox.Value.Y1 + sharedBBoxTol);
                    List<GroupGridRow> nearbyGroups =
                        AlignGridSupport.QueryBBoxGrid<GroupGridRow>(
                            sharedBuckets,
                            sharedLarge,
                            groupGridRows,
                            (BBox?)searchBox,
                            sharedCell,
                            new AlignBoxLookup<GroupGridRow>(
                                GetGroupGridRowBox));
                    SharedChoice bestShared = null;
                    for (int nearbyIndex = 0;
                        nearbyIndex < nearbyGroups.Count;
                        nearbyIndex++)
                    {
                        GroupGridRow row =
                            nearbyGroups[nearbyIndex];
                        int groupIndex = row.GIndex;
                        AlignGroup group = row.Group;
                        ScanText groupText = group.Text;
                        Point2D? groupPoint = groupText == null
                            ? (Point2D?)null
                            : groupText.Insert;
                        if (!groupPoint.HasValue)
                        {
                            continue;
                        }
                        double groupMapDistance =
                            AlignValueHelpers.NumberOrZero(
                                group.MappingDistance);
                        BBox? anchorBox =
                            originalAnchorBoxes[groupIndex];
                        if (groupMapDistance <= 1.0e-6)
                        {
                            continue;
                        }
                        if (anchorBox.HasValue &&
                            SpatialAndGeometry.PointBoxDistance(
                                groupPoint.Value,
                                anchorBox.Value) <= 1.0e-6)
                        {
                            continue;
                        }
                        double groupLabelDistance =
                            SpatialAndGeometry.PointBoxDistance(
                                groupPoint.Value, shapeBox.Value);
                        if (groupLabelDistance > maxLabelGap)
                        {
                            continue;
                        }
                        List<BBox> memberBoxes =
                            originalGroupBoxes[groupIndex];
                        if (memberBoxes.Count == 0)
                        {
                            continue;
                        }
                        double minimumBBoxDistance =
                            double.PositiveInfinity;
                        for (int boxIndex = 0;
                            boxIndex < memberBoxes.Count;
                            boxIndex++)
                        {
                            double boxDistance =
                                SpatialAndGeometry.BoxBoxDistance(
                                    shapeBox.Value,
                                    memberBoxes[boxIndex]);
                            if (boxDistance < minimumBBoxDistance)
                            {
                                minimumBBoxDistance = boxDistance;
                            }
                        }
                        double labelReach =
                            Math.Max(groupMapDistance * 2.5, 120.0);
                        if (minimumBBoxDistance <= sharedBBoxTol &&
                            groupLabelDistance <= labelReach)
                        {
                            SharedChoice candidate =
                                new SharedChoice();
                            candidate.LabelDistance =
                                groupLabelDistance;
                            candidate.MinBBoxDistance =
                                minimumBBoxDistance;
                            candidate.LabelKey =
                                DeviationAndRotation.NaturalLabelKeyFor(
                                    group.Label);
                            candidate.GIndex = groupIndex;
                            candidate.Group = group;
                            if (bestShared == null ||
                                CompareSharedChoices(
                                    candidate, bestShared) < 0)
                            {
                                bestShared = candidate;
                            }
                        }
                    }
                    if (bestShared != null)
                    {
                        PendingAttachment pending =
                            new PendingAttachment();
                        pending.Group = bestShared.Group;
                        pending.Shape = shape;
                        pendingAttach.Add(pending);
                    }
                    else
                    {
                        sharedRemaining.Add(shape);
                    }
                }
                for (int index = 0;
                    index < pendingAttach.Count;
                    index++)
                {
                    pendingAttach[index].Group.Members.Add(
                        pendingAttach[index].Shape);
                }
                extras = sharedRemaining;
            }

            List<ScanContour> unassigned =
                new List<ScanContour>();
            Dictionary<GridCell, List<ScanText>>
                expandedLabelGrid = ctx.LabelGrid;
            for (int shapeIndex = 0;
                shapeIndex < extras.Count;
                shapeIndex++)
            {
                ScanContour shape = extras[shapeIndex];
                BBox? box = LabelsAndProbe.BBoxOf(shape);
                List<ScanText> nearbyLabels;
                if (box.HasValue)
                {
                    BBox searchBox = new BBox(
                        box.Value.X0 - maxLabelGap,
                        box.Value.Y0 - maxLabelGap,
                        box.Value.X1 + maxLabelGap,
                        box.Value.Y1 + maxLabelGap);
                    nearbyLabels =
                        SpatialAndGeometry.QueryPointGrid(
                            expandedLabelGrid,
                            labels,
                            (BBox?)searchBox,
                            labelGridSize);
                }
                else
                {
                    nearbyLabels = labels;
                }
                double labelDistance =
                    SpatialAndGeometry.NearestLabelDistance(
                        nearbyLabels, box);
                if (labelDistance > maxLabelGap)
                {
                    AlignShapeReason ignored =
                        new AlignShapeReason();
                    ignored.Shape = shape;
                    ignored.Reason =
                        "\u9644\u8fd1\u6ca1\u6709\u4ea7\u54c1\u7f16\u53f7";
                    ignoredShapes.Add(ignored);
                }
                else if (!productStyles.ContainsKey(
                    LabelsAndProbe.ShapeStyle(shape)))
                {
                    AlignShapeReason ignored =
                        new AlignShapeReason();
                    ignored.Shape = shape;
                    ignored.Reason =
                        "\u4e0d\u662f\u4ea7\u54c1\u8f6e\u5ed3\u6837\u5f0f";
                    ignoredShapes.Add(ignored);
                }
                else
                {
                    unassigned.Add(shape);
                }
            }

            for (int groupIndex = 0;
                groupIndex < groups.Count;
                groupIndex++)
            {
                AlignGroup group = groups[groupIndex];
                List<BBox?> memberBoxes = new List<BBox?>();
                for (int memberIndex = 0;
                    memberIndex < group.Members.Count;
                    memberIndex++)
                {
                    memberBoxes.Add(LabelsAndProbe.BBoxOf(
                        group.Members[memberIndex]));
                }
                group.BBox =
                    LabelsAndProbe.BBoxUnion(memberBoxes);
                group.OrderKey =
                    DeviationAndRotation.LabelOrderKeyFor(
                        group.Text, group.Anchor);
            }
            AlignCollection.StableSort(
                groups,
                delegate(AlignGroup first, AlignGroup second)
                {
                    return AlignOrderKeys.Compare(
                        first.OrderKey, second.OrderKey);
                });

            AlignPlan plan = new AlignPlan();
            plan.Groups = groups;
            plan.Frames = frames;
            plan.SkippedTexts = skippedTexts;
            plan.SkippedShapes = skippedShapes;
            plan.UnassignedShapes = unassigned;
            plan.IgnoredShapes = ignoredShapes;
            plan.LabelsTotal = labels.Count;
            foreach (KeyValuePair<string, object> pair in labelFilter)
            {
                plan.LabelFilter[pair.Key] = pair.Value;
            }
            plan.PiecesTotal = closedCandidatesTotal;
            return plan;
        }
    }
}
