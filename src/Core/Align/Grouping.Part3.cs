using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public static partial class Grouping
    {
        private sealed class RankedShape
        {
            public double BoxDistance;
            public string Handle;
            public int ShapeIndex;
            public ScanContour Shape;
        }

        private sealed class MatchCandidate
        {
            public double Cost;
            public bool InPolygon;
            public int ShapeIndex;
            public double PointDistance;
        }

        // V2 Source: src/core/align/grouping.py:386-720 (_groups_classify_and_match)
        private static void GroupsClassifyAndMatch(GroupingContext ctx)
        {
            List<ScanText> labels = ctx.Labels;
            List<AlignTextReason> skippedTexts = ctx.SkippedTexts;
            List<ScanContour> candidates = ctx.Candidates;
            Dictionary<string, List<Point2D>> vertices = ctx.Vertices;
            Dictionary<GridCell, List<ScanText>> labelGrid =
                ctx.LabelGrid;
            Dictionary<GridCell, List<ScanContour>> candGrid =
                ctx.CandGridBuckets;
            SpatialAndGeometry.LargeGrid largeCands =
                ctx.LargeCands;
            double labelGridSize = ctx.LabelGridSize;
            Dictionary<string, List<Point2D>> ptsCache =
                ctx.PtsCache;
            double digitPenalty = ctx.DigitPenalty;
            double maxLabelGap = ctx.MaxLabelGap;
            double frameArea = ctx.FrameArea;
            List<string> horizontalResultLayers =
                ctx.HorizontalResultLayers;
            List<ScanContour> frames = new List<ScanContour>();
            List<ScanContour> pieces = new List<ScanContour>();

            for (int candidateIndex = 0;
                candidateIndex < candidates.Count;
                candidateIndex++)
            {
                ScanContour shape = candidates[candidateIndex];
                BBox? boxValue = LabelsAndProbe.BBoxOf(shape);
                BBox box = boxValue.Value;
                string shapeHandle =
                    AlignValueHelpers.UpperNoTrim(shape.Handle);
                List<Point2D> shapePoints;
                if (!ptsCache.TryGetValue(shapeHandle, out shapePoints) ||
                    shapePoints == null)
                {
                    shapePoints = new List<Point2D>();
                }
                List<ScanText> nearbyLabels =
                    SpatialAndGeometry.QueryPointGrid(
                        labelGrid, labels, (BBox?)boxValue,
                        labelGridSize);
                List<ScanText> inside = new List<ScanText>();
                for (int textIndex = 0;
                    textIndex < nearbyLabels.Count;
                    textIndex++)
                {
                    ScanText text = nearbyLabels[textIndex];
                    Point2D? point = LabelsAndProbe.TextAnchor(text);
                    if (!point.HasValue ||
                        !SpatialAndGeometry.PointInBBox(
                            point.Value, (BBox?)boxValue, 1.0e-6))
                    {
                        continue;
                    }
                    if (shapePoints.Count >= 3)
                    {
                        if (SpatialAndGeometry.PointInPolygon(
                            point.Value, shapePoints))
                        {
                            inside.Add(text);
                        }
                    }
                    else
                    {
                        inside.Add(text);
                    }
                }
                double area = AlignValueHelpers.NumberOrZero(
                    shape.Area);
                bool isFrame = false;
                if (inside.Count > 0 && area >= frameArea)
                {
                    isFrame = true;
                }
                else if (inside.Count >= 2 || area >= frameArea)
                {
                    int containedSubstantial = 0;
                    List<ScanContour> nearbyCandidates =
                        SpatialAndGeometry.QueryBBoxGrid(
                            candGrid, largeCands, candidates,
                            (BBox?)boxValue, labelGridSize);
                    for (int otherIndex = 0;
                        otherIndex < nearbyCandidates.Count;
                        otherIndex++)
                    {
                        ScanContour other =
                            nearbyCandidates[otherIndex];
                        if (object.ReferenceEquals(other, shape))
                        {
                            continue;
                        }
                        BBox? otherBox =
                            LabelsAndProbe.BBoxOf(other);
                        if (!otherBox.HasValue ||
                            !SpatialAndGeometry.BBoxContains(
                                (BBox?)boxValue, otherBox))
                        {
                            continue;
                        }
                        double otherArea =
                            AlignValueHelpers.NumberOrZero(other.Area);
                        if (otherArea >= area * 0.95)
                        {
                            continue;
                        }
                        Size2D otherSize =
                            LabelsAndProbe.BBoxSize(otherBox.Value);
                        if (Math.Max(
                                otherSize.Width, otherSize.Height) < 80.0 &&
                            otherArea < area * 0.01)
                        {
                            continue;
                        }
                        if (shapePoints.Count >= 3)
                        {
                            if (SpatialAndGeometry.ShapeContains(
                                shape, other, vertices))
                            {
                                containedSubstantial++;
                            }
                        }
                        else
                        {
                            containedSubstantial++;
                        }
                        if (containedSubstantial >= 2)
                        {
                            break;
                        }
                    }
                    if (containedSubstantial >= 2)
                    {
                        isFrame = true;
                    }
                }
                if (isFrame)
                {
                    ScanContour frame = CloneScanContour(shape);
                    frame.FrameLabelCount = inside.Count;
                    frames.Add(frame);
                }
                else
                {
                    pieces.Add(shape);
                }
            }

            Dictionary<string, string> pieceParent =
                new Dictionary<string, string>();
            List<string> pieceParentOrder = new List<string>();
            Dictionary<string, bool> holeHandles =
                new Dictionary<string, bool>();
            if (pieces.Count >= 2)
            {
                SpatialAndGeometry.BBoxGrid pieceGrid =
                    SpatialAndGeometry.BuildBBoxGrid(
                        pieces, labelGridSize);
                for (int innerIndex = 0;
                    innerIndex < pieces.Count;
                    innerIndex++)
                {
                    ScanContour inner = pieces[innerIndex];
                    string innerHandle =
                        AlignValueHelpers.UpperNoTrim(inner.Handle);
                    BBox? innerBoxValue =
                        LabelsAndProbe.BBoxOf(inner);
                    double innerArea = AlignValueHelpers.NumberOrZero(
                        inner.Area);
                    if (!innerBoxValue.HasValue ||
                        innerArea <= 0.0)
                    {
                        continue;
                    }
                    List<ScanContour> nearbyPieces =
                        SpatialAndGeometry.QueryBBoxGrid(
                            pieceGrid.Buckets,
                            pieceGrid.Large,
                            pieces,
                            innerBoxValue,
                            labelGridSize);
                    string bestParent = null;
                    double? bestParentArea = null;
                    for (int outerIndex = 0;
                        outerIndex < nearbyPieces.Count;
                        outerIndex++)
                    {
                        ScanContour outer =
                            nearbyPieces[outerIndex];
                        if (object.ReferenceEquals(outer, inner))
                        {
                            continue;
                        }
                        double outerArea =
                            AlignValueHelpers.NumberOrZero(outer.Area);
                        if (outerArea <= innerArea * 1.001)
                        {
                            continue;
                        }
                        BBox? outerBox =
                            LabelsAndProbe.BBoxOf(outer);
                        if (!outerBox.HasValue ||
                            !SpatialAndGeometry.BBoxContains(
                                outerBox, innerBoxValue))
                        {
                            continue;
                        }
                        if (bestParentArea.HasValue &&
                            outerArea >= bestParentArea.Value)
                        {
                            continue;
                        }
                        if (SpatialAndGeometry.ShapeContains(
                            outer, inner, vertices))
                        {
                            bestParent =
                                AlignValueHelpers.UpperNoTrim(
                                    outer.Handle);
                            bestParentArea = outerArea;
                        }
                    }
                    if (!string.IsNullOrEmpty(bestParent))
                    {
                        if (!pieceParent.ContainsKey(innerHandle))
                        {
                            pieceParentOrder.Add(innerHandle);
                        }
                        pieceParent[innerHandle] = bestParent;
                    }
                }
                for (int orderIndex = 0;
                    orderIndex < pieceParentOrder.Count;
                    orderIndex++)
                {
                    string innerHandle =
                        pieceParentOrder[orderIndex];
                    int depth = 0;
                    string current = innerHandle;
                    Dictionary<string, bool> visitedChain =
                        new Dictionary<string, bool>();
                    while (pieceParent.ContainsKey(current) &&
                        !visitedChain.ContainsKey(current))
                    {
                        visitedChain[current] = true;
                        current = pieceParent[current];
                        depth++;
                    }
                    if (depth % 2 == 1)
                    {
                        holeHandles[innerHandle] = true;
                    }
                }
            }

            List<ScanContour> outerPieces =
                new List<ScanContour>();
            for (int index = 0; index < pieces.Count; index++)
            {
                string handle =
                    AlignValueHelpers.UpperNoTrim(pieces[index].Handle);
                if (!holeHandles.ContainsKey(handle))
                {
                    outerPieces.Add(pieces[index]);
                }
            }
            Dictionary<string, List<ScanContour>> holesByParent =
                new Dictionary<string, List<ScanContour>>();
            for (int index = 0; index < pieces.Count; index++)
            {
                ScanContour shape = pieces[index];
                string handle =
                    AlignValueHelpers.UpperNoTrim(shape.Handle);
                if (!holeHandles.ContainsKey(handle))
                {
                    continue;
                }
                string parent;
                if (pieceParent.TryGetValue(handle, out parent) &&
                    !string.IsNullOrEmpty(parent))
                {
                    List<ScanContour> holeList;
                    if (!holesByParent.TryGetValue(
                        parent, out holeList))
                    {
                        holeList = new List<ScanContour>();
                        holesByParent[parent] = holeList;
                    }
                    holeList.Add(shape);
                }
            }

            HorizontalResultPairs horizontalPairs =
                SpatialAndGeometry.HorizontalResultPairs(
                    labels, outerPieces, horizontalResultLayers);
            Dictionary<string, bool> usedTexts =
                new Dictionary<string, bool>();
            Dictionary<string, bool> usedShapes =
                new Dictionary<string, bool>();
            List<AlignGroup> groups = new List<AlignGroup>();

            AlignCollection.StableSort(
                horizontalPairs.Pairs,
                delegate(HorizontalPair first, HorizontalPair second)
                {
                    int compare = first.CenterDistance.CompareTo(
                        second.CenterDistance);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    compare = first.YDistanceRounded.CompareTo(
                        second.YDistanceRounded);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    compare = string.CompareOrdinal(
                        first.TextHandle, second.TextHandle);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    return string.CompareOrdinal(
                        first.ShapeHandle, second.ShapeHandle);
                });
            for (int pairIndex = 0;
                pairIndex < horizontalPairs.Pairs.Count;
                pairIndex++)
            {
                HorizontalPair pair = horizontalPairs.Pairs[pairIndex];
                ScanText text = pair.Text;
                ScanContour shape = pair.Shape;
                string textHandle =
                    AlignValueHelpers.UpperNoTrim(text.Handle);
                string shapeHandle =
                    AlignValueHelpers.UpperNoTrim(shape.Handle);
                if (usedTexts.ContainsKey(textHandle) ||
                    usedShapes.ContainsKey(shapeHandle))
                {
                    continue;
                }
                usedTexts[textHandle] = true;
                usedShapes[shapeHandle] = true;
                List<ScanContour> members =
                    new List<ScanContour>();
                members.Add(shape);
                List<ScanContour> parentHoles;
                if (holesByParent.TryGetValue(
                    shapeHandle, out parentHoles))
                {
                    members.AddRange(parentHoles);
                }
                for (int memberIndex = 1;
                    memberIndex < members.Count;
                    memberIndex++)
                {
                    usedShapes[AlignValueHelpers.UpperNoTrim(
                        members[memberIndex].Handle)] = true;
                }
                AlignGroup group = new AlignGroup();
                group.Label = text.Label;
                group.Text = text;
                group.Anchor = shape;
                group.Members = members;
                group.MappingDistance = pair.CenterDistance;
                groups.Add(group);
            }

            List<ScanText> remainingLabels = new List<ScanText>();
            for (int index = 0; index < labels.Count; index++)
            {
                ScanText text = labels[index];
                string handle =
                    AlignValueHelpers.UpperNoTrim(text.Handle);
                if (!usedTexts.ContainsKey(handle) &&
                    LabelsAndProbe.TextAnchor(text).HasValue)
                {
                    remainingLabels.Add(text);
                }
            }
            List<ScanContour> remainingShapes =
                new List<ScanContour>();
            for (int index = 0; index < outerPieces.Count; index++)
            {
                ScanContour shape = outerPieces[index];
                string handle =
                    AlignValueHelpers.UpperNoTrim(shape.Handle);
                if (!usedShapes.ContainsKey(handle))
                {
                    remainingShapes.Add(shape);
                }
            }

            if (remainingLabels.Count > 0 &&
                remainingShapes.Count > 0)
            {
                double shapeGridSize = Math.Max(
                    100.0, Math.Min(2000.0, labelGridSize));
                SpatialAndGeometry.BBoxGrid shapeGrid =
                    SpatialAndGeometry.BuildBBoxGrid(
                        remainingShapes, shapeGridSize);
                Dictionary<string, int> shapeIndexByHandle =
                    new Dictionary<string, int>();
                for (int index = 0;
                    index < remainingShapes.Count;
                    index++)
                {
                    shapeIndexByHandle[AlignValueHelpers.UpperNoTrim(
                        remainingShapes[index].Handle)] = index;
                }
                Dictionary<int, List<int>> inByLabel =
                    new Dictionary<int, List<int>>();
                Dictionary<int, List<int>> inByShape =
                    new Dictionary<int, List<int>>();
                for (int labelIndex = 0;
                    labelIndex < remainingLabels.Count;
                    labelIndex++)
                {
                    ScanText text = remainingLabels[labelIndex];
                    if (IsPureDigitLabel(text.Label))
                    {
                        continue;
                    }
                    Point2D point =
                        LabelsAndProbe.TextAnchor(text).Value;
                    BBox queryBox = new BBox(
                        point.X - 1.0,
                        point.Y - 1.0,
                        point.X + 1.0,
                        point.Y + 1.0);
                    List<ScanContour> matchingShapes =
                        SpatialAndGeometry.QueryBBoxGrid(
                            shapeGrid.Buckets,
                            shapeGrid.Large,
                            remainingShapes,
                            (BBox?)queryBox,
                            shapeGridSize);
                    for (int shapeIndex = 0;
                        shapeIndex < matchingShapes.Count;
                        shapeIndex++)
                    {
                        ScanContour shape =
                            matchingShapes[shapeIndex];
                        string shapeHandle =
                            AlignValueHelpers.UpperNoTrim(
                                shape.Handle);
                        int indexedShape;
                        if (!shapeIndexByHandle.TryGetValue(
                            shapeHandle, out indexedShape))
                        {
                            continue;
                        }
                        BBox? box = LabelsAndProbe.BBoxOf(shape);
                        if (!box.HasValue ||
                            !SpatialAndGeometry.PointInBBox(
                                point, box, 1.0e-6))
                        {
                            continue;
                        }
                        List<Point2D> shapePoints;
                        if (!ptsCache.TryGetValue(
                                shapeHandle, out shapePoints) ||
                            shapePoints == null)
                        {
                            shapePoints = new List<Point2D>();
                        }
                        bool isInside = shapePoints.Count >= 3
                            ? SpatialAndGeometry.PointInPolygon(
                                point, shapePoints)
                            : true;
                        if (isInside)
                        {
                            List<int> labelList;
                            if (!inByLabel.TryGetValue(
                                labelIndex, out labelList))
                            {
                                labelList = new List<int>();
                                inByLabel[labelIndex] = labelList;
                            }
                            labelList.Add(indexedShape);
                            List<int> shapeList;
                            if (!inByShape.TryGetValue(
                                indexedShape, out shapeList))
                            {
                                shapeList = new List<int>();
                                inByShape[indexedShape] = shapeList;
                            }
                            shapeList.Add(labelIndex);
                        }
                    }
                }
                Dictionary<int, bool> lockedLabels =
                    new Dictionary<int, bool>();
                Dictionary<int, bool> lockedShapes =
                    new Dictionary<int, bool>();
                for (int labelIndex = 0;
                    labelIndex < remainingLabels.Count;
                    labelIndex++)
                {
                    List<int> shapeList;
                    if (!inByLabel.TryGetValue(
                        labelIndex, out shapeList) ||
                        shapeList.Count != 1)
                    {
                        continue;
                    }
                    int shapeIndex = shapeList[0];
                    List<int> labelList;
                    if (!inByShape.TryGetValue(
                        shapeIndex, out labelList) ||
                        labelList.Count != 1)
                    {
                        continue;
                    }
                    lockedLabels[labelIndex] = true;
                    lockedShapes[shapeIndex] = true;
                    ScanText text = remainingLabels[labelIndex];
                    ScanContour shape = remainingShapes[shapeIndex];
                    string textHandle =
                        AlignValueHelpers.UpperNoTrim(text.Handle);
                    string shapeHandle =
                        AlignValueHelpers.UpperNoTrim(shape.Handle);
                    usedTexts[textHandle] = true;
                    usedShapes[shapeHandle] = true;
                    List<ScanContour> members =
                        new List<ScanContour>();
                    members.Add(shape);
                    List<ScanContour> parentHoles;
                    if (holesByParent.TryGetValue(
                        shapeHandle, out parentHoles))
                    {
                        members.AddRange(parentHoles);
                    }
                    for (int memberIndex = 1;
                        memberIndex < members.Count;
                        memberIndex++)
                    {
                        usedShapes[AlignValueHelpers.UpperNoTrim(
                            members[memberIndex].Handle)] = true;
                    }
                    AlignGroup group = new AlignGroup();
                    group.Label = text.Label;
                    group.Text = text;
                    group.Anchor = shape;
                    group.Members = members;
                    group.MappingDistance = 0.0;
                    groups.Add(group);
                }
                List<ScanText> filteredLabels =
                    new List<ScanText>();
                for (int index = 0;
                    index < remainingLabels.Count;
                    index++)
                {
                    if (!lockedLabels.ContainsKey(index))
                    {
                        filteredLabels.Add(remainingLabels[index]);
                    }
                }
                remainingLabels = filteredLabels;
                List<ScanContour> filteredShapes =
                    new List<ScanContour>();
                for (int index = 0;
                    index < remainingShapes.Count;
                    index++)
                {
                    if (!lockedShapes.ContainsKey(index))
                    {
                        filteredShapes.Add(remainingShapes[index]);
                    }
                }
                remainingShapes = filteredShapes;
            }

            if (remainingLabels.Count > 0 &&
                remainingShapes.Count > 0)
            {
                double shapeGridSize = Math.Max(
                    100.0, Math.Min(2000.0, labelGridSize));
                SpatialAndGeometry.BBoxGrid shapeGrid =
                    SpatialAndGeometry.BuildBBoxGrid(
                        remainingShapes, shapeGridSize);
                Dictionary<string, int> shapeIndexByHandle =
                    new Dictionary<string, int>();
                for (int index = 0;
                    index < remainingShapes.Count;
                    index++)
                {
                    shapeIndexByHandle[AlignValueHelpers.UpperNoTrim(
                        remainingShapes[index].Handle)] = index;
                }
                List<MatchingEdge> bipartiteEdges =
                    new List<MatchingEdge>();
                Dictionary<long, double> rawDistanceMap =
                    new Dictionary<long, double>();
                int kLimit = 24;
                double sqrtDigitPenalty = digitPenalty > 0.0
                    ? Math.Sqrt(digitPenalty)
                    : 0.0;
                for (int labelIndex = 0;
                    labelIndex < remainingLabels.Count;
                    labelIndex++)
                {
                    ScanText text = remainingLabels[labelIndex];
                    Point2D point =
                        LabelsAndProbe.TextAnchor(text).Value;
                    double textPenalty =
                        IsPureDigitLabel(text.Label)
                        ? sqrtDigitPenalty
                        : 0.0;
                    BBox searchBox = new BBox(
                        point.X - maxLabelGap,
                        point.Y - maxLabelGap,
                        point.X + maxLabelGap,
                        point.Y + maxLabelGap);
                    List<ScanContour> nearbyShapes =
                        SpatialAndGeometry.QueryBBoxGrid(
                            shapeGrid.Buckets,
                            shapeGrid.Large,
                            remainingShapes,
                            (BBox?)searchBox,
                            shapeGridSize);
                    List<RankedShape> ranked =
                        new List<RankedShape>();
                    for (int shapeIndex = 0;
                        shapeIndex < nearbyShapes.Count;
                        shapeIndex++)
                    {
                        ScanContour shape =
                            nearbyShapes[shapeIndex];
                        string shapeHandle =
                            AlignValueHelpers.UpperNoTrim(
                                shape.Handle);
                        int indexedShape;
                        if (!shapeIndexByHandle.TryGetValue(
                            shapeHandle, out indexedShape))
                        {
                            continue;
                        }
                        BBox? box = LabelsAndProbe.BBoxOf(shape);
                        if (!box.HasValue)
                        {
                            continue;
                        }
                        double boxDistance =
                            SpatialAndGeometry.PointBoxDistance(
                                point, box.Value);
                        if (boxDistance > maxLabelGap)
                        {
                            continue;
                        }
                        RankedShape rankedShape = new RankedShape();
                        rankedShape.BoxDistance = boxDistance;
                        rankedShape.Handle = shapeHandle;
                        rankedShape.ShapeIndex = indexedShape;
                        rankedShape.Shape = shape;
                        ranked.Add(rankedShape);
                    }
                    AlignCollection.StableSort(
                        ranked,
                        delegate(RankedShape firstRanked,
                            RankedShape secondRanked)
                        {
                            int compare =
                                firstRanked.BoxDistance.CompareTo(
                                    secondRanked.BoxDistance);
                            if (compare != 0)
                            {
                                return compare;
                            }
                            return string.CompareOrdinal(
                                firstRanked.Handle,
                                secondRanked.Handle);
                        });
                    List<MatchCandidate> perLabel =
                        new List<MatchCandidate>();
                    List<double> topPointDistances =
                        new List<double>();
                    for (int rankedIndex = 0;
                        rankedIndex < ranked.Count;
                        rankedIndex++)
                    {
                        RankedShape rankedShape = ranked[rankedIndex];
                        if (topPointDistances.Count >= kLimit &&
                            rankedShape.BoxDistance >
                            topPointDistances[
                                topPointDistances.Count - 1] + 1.0e-6)
                        {
                            break;
                        }
                        List<Point2D> shapePoints;
                        if (!ptsCache.TryGetValue(
                                rankedShape.Handle,
                                out shapePoints) ||
                            shapePoints == null)
                        {
                            shapePoints = new List<Point2D>();
                        }
                        double pointDistance;
                        bool inPolygon;
                        if (shapePoints.Count >= 3)
                        {
                            if (rankedShape.BoxDistance <= 1.0e-6 &&
                                SpatialAndGeometry.PointInPolygon(
                                    point, shapePoints))
                            {
                                pointDistance = 0.0;
                                inPolygon = true;
                            }
                            else
                            {
                                double? edgeDistance =
                                    SpatialAndGeometry.PolygonEdgeDistance(
                                        point, shapePoints);
                                pointDistance = edgeDistance.HasValue
                                    ? edgeDistance.Value
                                    : double.PositiveInfinity;
                                inPolygon = false;
                            }
                        }
                        else
                        {
                            pointDistance =
                                rankedShape.BoxDistance;
                            inPolygon =
                                rankedShape.BoxDistance <= 1.0e-6;
                        }
                        if (pointDistance > maxLabelGap)
                        {
                            continue;
                        }
                        double shapeArea =
                            AlignValueHelpers.NumberOrZero(
                                rankedShape.Shape.Area);
                        double areaTie =
                            -Math.Min(1.0, shapeArea / 1.0e9) *
                            1.0e-3;
                        double cost =
                            Math.Sqrt(Math.Max(0.0, pointDistance)) +
                            textPenalty +
                            (inPolygon ? 0.0 : 0.5) +
                            areaTie;
                        MatchCandidate candidate =
                            new MatchCandidate();
                        candidate.Cost = cost;
                        candidate.InPolygon = inPolygon;
                        candidate.ShapeIndex =
                            rankedShape.ShapeIndex;
                        candidate.PointDistance = pointDistance;
                        perLabel.Add(candidate);
                        if (!inPolygon)
                        {
                            topPointDistances.Add(pointDistance);
                            topPointDistances.Sort();
                            if (topPointDistances.Count > kLimit)
                            {
                                topPointDistances.RemoveAt(
                                    topPointDistances.Count - 1);
                            }
                        }
                    }
                    AlignCollection.StableSort(
                        perLabel,
                        delegate(MatchCandidate firstCandidate,
                            MatchCandidate secondCandidate)
                        {
                            int firstGroup =
                                firstCandidate.InPolygon ? 0 : 1;
                            int secondGroup =
                                secondCandidate.InPolygon ? 0 : 1;
                            int compare =
                                firstGroup.CompareTo(secondGroup);
                            if (compare != 0)
                            {
                                return compare;
                            }
                            compare = firstCandidate.Cost.CompareTo(
                                secondCandidate.Cost);
                            if (compare != 0)
                            {
                                return compare;
                            }
                            return firstCandidate.ShapeIndex.CompareTo(
                                secondCandidate.ShapeIndex);
                        });
                    int emitted = 0;
                    for (int candidateIndex = 0;
                        candidateIndex < perLabel.Count;
                        candidateIndex++)
                    {
                        MatchCandidate candidate =
                            perLabel[candidateIndex];
                        if (!candidate.InPolygon &&
                            emitted >= kLimit)
                        {
                            break;
                        }
                        bipartiteEdges.Add(new MatchingEdge(
                            labelIndex,
                            candidate.ShapeIndex,
                            candidate.Cost));
                        rawDistanceMap[
                            MakeEdgeMapKey(
                                labelIndex,
                                candidate.ShapeIndex)] =
                            candidate.PointDistance;
                        if (!candidate.InPolygon)
                        {
                            emitted++;
                        }
                    }
                }

                List<MatchedEdge> matched =
                    SolveSparseMinCostMatching(
                        bipartiteEdges,
                        remainingLabels.Count,
                        remainingShapes.Count,
                        null);
                AlignCollection.StableSort(
                    matched,
                    delegate(MatchedEdge first, MatchedEdge second)
                    {
                        int compare = first.Cost.CompareTo(second.Cost);
                        if (compare != 0)
                        {
                            return compare;
                        }
                        compare = string.CompareOrdinal(
                            AlignValueHelpers.UpperNoTrim(
                                remainingLabels[first.Left].Handle),
                            AlignValueHelpers.UpperNoTrim(
                                remainingLabels[second.Left].Handle));
                        if (compare != 0)
                        {
                            return compare;
                        }
                        return string.CompareOrdinal(
                            AlignValueHelpers.UpperNoTrim(
                                remainingShapes[first.Right].Handle),
                            AlignValueHelpers.UpperNoTrim(
                                remainingShapes[second.Right].Handle));
                    });
                for (int matchIndex = 0;
                    matchIndex < matched.Count;
                    matchIndex++)
                {
                    MatchedEdge match = matched[matchIndex];
                    ScanText text = remainingLabels[match.Left];
                    ScanContour shape = remainingShapes[match.Right];
                    string textHandle =
                        AlignValueHelpers.UpperNoTrim(text.Handle);
                    string shapeHandle =
                        AlignValueHelpers.UpperNoTrim(shape.Handle);
                    usedTexts[textHandle] = true;
                    usedShapes[shapeHandle] = true;
                    List<ScanContour> members =
                        new List<ScanContour>();
                    members.Add(shape);
                    List<ScanContour> parentHoles;
                    if (holesByParent.TryGetValue(
                        shapeHandle, out parentHoles))
                    {
                        members.AddRange(parentHoles);
                    }
                    for (int memberIndex = 1;
                        memberIndex < members.Count;
                        memberIndex++)
                    {
                        usedShapes[AlignValueHelpers.UpperNoTrim(
                            members[memberIndex].Handle)] = true;
                    }
                    double mappingDistance;
                    if (!rawDistanceMap.TryGetValue(
                        MakeEdgeMapKey(match.Left, match.Right),
                        out mappingDistance))
                    {
                        mappingDistance = 0.0;
                    }
                    AlignGroup group = new AlignGroup();
                    group.Label = text.Label;
                    group.Text = text;
                    group.Anchor = shape;
                    group.Members = members;
                    group.MappingDistance = mappingDistance;
                    groups.Add(group);
                }
            }

            for (int index = 0; index < labels.Count; index++)
            {
                ScanText text = labels[index];
                string handle =
                    AlignValueHelpers.UpperNoTrim(text.Handle);
                if (!usedTexts.ContainsKey(handle))
                {
                    AlignTextReason skipped = new AlignTextReason();
                    skipped.Text = text;
                    skipped.Reason = "no nearby closed contour";
                    skippedTexts.Add(skipped);
                }
            }

            List<ScanContour> extras = new List<ScanContour>();
            for (int index = 0; index < pieces.Count; index++)
            {
                ScanContour shape = pieces[index];
                string handle =
                    AlignValueHelpers.UpperNoTrim(shape.Handle);
                if (!usedShapes.ContainsKey(handle))
                {
                    extras.Add(shape);
                }
            }
            ctx.Frames = frames;
            ctx.OuterPieces = outerPieces;
            ctx.HolesByParent = holesByParent;
            ctx.Groups = groups;
            ctx.Extras = extras;
            ctx.SkippedTexts = skippedTexts;
        }

        private static long MakeEdgeMapKey(int left, int right)
        {
            return ((long)left << 32) | (uint)right;
        }
    }
}
