using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Align
{
    public static partial class DeviationAndRotation
    {
        // V2 Source: src/core/align/deviation_and_rotation.py:541-541 (ARC_BEND_EPS)
        public const double ARC_BEND_EPS = 0.0005;
        // V2 Source: src/core/align/deviation_and_rotation.py:547-552 (geometry tolerances)
        public const double GEOM_ABS_TOL = 0.02;
        public const double GEOM_REL_TOL = 2.0e-5;
        public const double GEOM_MAX_TOL = 0.20;
        public const double GEOM_BULGE_TOL = 1.0e-5;
        public const double GEOM_AREA_REL_TOL = 2.0e-5;
        public const double GEOM_LENGTH_REL_TOL = 1.0e-5;

        private sealed class MatchPair
        {
            public int MemberIndex;
            public int CopyIndex;

            public MatchPair(int memberIndex, int copyIndex)
            {
                MemberIndex = memberIndex;
                CopyIndex = copyIndex;
            }
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:50-53 (_append_reason)
        private static string FormatFixed6(double value)
        {
            if (value == 0.0 && BitConverter.DoubleToInt64Bits(value) < 0)
            {
                return "-0.000000";
            }
            return value.ToString("F6", CultureInfo.InvariantCulture);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:29-35 (_geometry_tolerance)
        public static double GeometryTolerance(IList<Point2D> points)
        {
            if (points == null || points.Count == 0)
            {
                return GEOM_ABS_TOL;
            }
            double minX = points[0].X;
            double maxX = points[0].X;
            double minY = points[0].Y;
            double maxY = points[0].Y;
            for (int index = 1; index < points.Count; index++)
            {
                double x = points[index].X;
                double y = points[index].Y;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            double span = Math.Max(Math.Max(maxX - minX, maxY - minY), 1.0);
            return Math.Min(GEOM_MAX_TOL, Math.Max(GEOM_ABS_TOL, span * GEOM_REL_TOL));
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:29-35 (_geometry_tolerance)
        public static double _geometry_tolerance(IList<Point2D> points)
        {
            return GeometryTolerance(points);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:38-47 (_series_max_difference)
        public static SeriesMaxDifference SeriesMaxDifference(
            IList<double> first,
            IList<double> second)
        {
            int count = Math.Min(first == null ? 0 : first.Count, second == null ? 0 : second.Count);
            double best = 0.0;
            int index = 0;
            for (int position = 0; position < count; position++)
            {
                double difference = Math.Abs(first[position] - second[position]);
                if (difference > best)
                {
                    best = difference;
                    index = position;
                }
            }
            return new SeriesMaxDifference(best, index);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:38-47 (_series_max_difference)
        public static SeriesMaxDifference _series_max_difference(
            IList<double> first,
            IList<double> second)
        {
            return SeriesMaxDifference(first, second);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:50-53 (_append_reason)
        private static void AppendReason(
            List<string> reasons,
            string label,
            double actual,
            double expected,
            double deviation,
            double limit)
        {
            reasons.Add(
                label + " " + FormatFixed6(expected) + " -> " + FormatFixed6(actual) +
                "（偏差 " + FormatFixed6(deviation) + "，允许 " + FormatFixed6(limit) + "）");
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:50-53 (_append_reason)
        private static void _append_reason(
            List<string> reasons,
            string label,
            double actual,
            double expected,
            double deviation,
            double limit)
        {
            AppendReason(reasons, label, actual, expected, deviation, limit);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:140-145 (geometry_deviation)
        private static Point2D Centroid(IList<Point2D> points)
        {
            double sumX = 0.0;
            double sumY = 0.0;
            for (int index = 0; index < points.Count; index++)
            {
                sumX += points[index].X;
                sumY += points[index].Y;
            }
            double count = (double)points.Count;
            return new Point2D(sumX / count, sumY / count);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:56-236 (geometry_deviation)
        public static GeometryDeviationResult GeometryDeviation(
            ScanContour source,
            ScanContour aligned,
            IList<Point2D> sourcePoints,
            IList<Point2D> alignedPoints)
        {
            GeometryDeviationResult result = new GeometryDeviationResult();
            List<string> reasons = result.Reasons;
            double score = 0.0;
            double maxDeviation = 0.0;
            List<Point2D> sourceList = sourcePoints != null
                ? new List<Point2D>(sourcePoints)
                : new List<Point2D>();
            List<Point2D> alignedList = alignedPoints != null
                ? new List<Point2D>(alignedPoints)
                : new List<Point2D>();
            string sourceType = source.EType;
            string alignedType = aligned.EType;
            if (!string.Equals(sourceType, alignedType, StringComparison.Ordinal))
            {
                reasons.Add("轮廓类型 " + AlignMath.PyString(sourceType) + " -> " +
                    AlignMath.PyString(alignedType));
                result.Deformed = true;
                result.MaxDeviation = 0.0;
                result.Score = 1.0e9;
                result.Detail = string.Join("；", reasons.ToArray());
                return result;
            }

            if (sourceType != "AcDbCircle" && source.Closed != aligned.Closed)
            {
                reasons.Add("闭合状态 " + (source.Closed ? "闭合" : "未闭合") +
                    " -> " + (aligned.Closed ? "闭合" : "未闭合"));
                score = Math.Max(score, 1.0e5);
            }

            if (sourceType == "AcDbCircle")
            {
                double? sourceRadius = source.Radius;
                double? alignedRadius = aligned.Radius;
                if (!sourceRadius.HasValue || !alignedRadius.HasValue)
                {
                    reasons.Add("圆半径数据缺失");
                }
                else
                {
                    double limit = Math.Max(0.01, Math.Abs(sourceRadius.Value) * GEOM_LENGTH_REL_TOL);
                    double difference = Math.Abs(alignedRadius.Value - sourceRadius.Value);
                    maxDeviation = Math.Max(maxDeviation, difference);
                    score = Math.Max(score, limit != 0.0 ? difference / limit : difference);
                    if (difference > limit)
                    {
                        AppendReason(
                            reasons,
                            "圆半径",
                            alignedRadius.Value,
                            sourceRadius.Value,
                            difference,
                            limit);
                    }
                }
            }
            else
            {
                if (sourceList.Count != alignedList.Count)
                {
                    reasons.Add("顶点数 " + sourceList.Count.ToString(CultureInfo.InvariantCulture) +
                        " -> " + alignedList.Count.ToString(CultureInfo.InvariantCulture));
                    score = Math.Max(score, 1.0e6);
                }
                double tolerance = Math.Max(
                    GeometryTolerance(sourceList),
                    GeometryTolerance(alignedList));
                if (sourceList.Count >= 3 && alignedList.Count >= 3)
                {
                    bool closed = source.Closed || aligned.Closed;
                    int edgeCount = Math.Min(sourceList.Count, alignedList.Count);
                    List<double> sourceEdges = new List<double>();
                    List<double> alignedEdges = new List<double>();
                    for (int index = 0; index < edgeCount; index++)
                    {
                        if (!closed && index + 1 >= edgeCount)
                        {
                            continue;
                        }
                        int nextIndex = (index + 1) % edgeCount;
                        sourceEdges.Add(AlignMath.Hypot(
                            sourceList[nextIndex].X - sourceList[index].X,
                            sourceList[nextIndex].Y - sourceList[index].Y));
                        alignedEdges.Add(AlignMath.Hypot(
                            alignedList[nextIndex].X - alignedList[index].X,
                            alignedList[nextIndex].Y - alignedList[index].Y));
                    }
                    if (sourceEdges.Count > 0)
                    {
                        SeriesMaxDifference edgeDiff = SeriesMaxDifference(sourceEdges, alignedEdges);
                        maxDeviation = Math.Max(maxDeviation, edgeDiff.Difference);
                        score = Math.Max(score, edgeDiff.Difference / tolerance);
                        if (edgeDiff.Difference > tolerance)
                        {
                            AppendReason(
                                reasons,
                                "相邻顶点距离（第 " + (edgeDiff.Index + 1).ToString(CultureInfo.InvariantCulture) + " 段）",
                                alignedEdges[edgeDiff.Index],
                                sourceEdges[edgeDiff.Index],
                                edgeDiff.Difference,
                                tolerance);
                        }
                    }

                    Point2D sourceCenter = Centroid(sourceList);
                    Point2D alignedCenter = Centroid(alignedList);
                    List<double> sourceRadial = new List<double>();
                    List<double> alignedRadial = new List<double>();
                    for (int index = 0; index < sourceList.Count; index++)
                    {
                        sourceRadial.Add(AlignMath.Hypot(
                            sourceList[index].X - sourceCenter.X,
                            sourceList[index].Y - sourceCenter.Y));
                    }
                    for (int index = 0; index < alignedList.Count; index++)
                    {
                        alignedRadial.Add(AlignMath.Hypot(
                            alignedList[index].X - alignedCenter.X,
                            alignedList[index].Y - alignedCenter.Y));
                    }
                    SeriesMaxDifference radialDiff = SeriesMaxDifference(sourceRadial, alignedRadial);
                    maxDeviation = Math.Max(maxDeviation, radialDiff.Difference);
                    score = Math.Max(score, radialDiff.Difference / tolerance);
                    if (radialDiff.Difference > tolerance)
                    {
                        AppendReason(
                            reasons,
                            "轮廓形状变化（到中心距离）",
                            alignedRadial[radialDiff.Index],
                            sourceRadial[radialDiff.Index],
                            radialDiff.Difference,
                            tolerance);
                    }

                    List<double> sourceReference = new List<double>();
                    List<double> alignedReference = new List<double>();
                    for (int index = 0; index < sourceList.Count; index++)
                    {
                        sourceReference.Add(AlignMath.Hypot(
                            sourceList[index].X - sourceList[0].X,
                            sourceList[index].Y - sourceList[0].Y));
                    }
                    for (int index = 0; index < alignedList.Count; index++)
                    {
                        alignedReference.Add(AlignMath.Hypot(
                            alignedList[index].X - alignedList[0].X,
                            alignedList[index].Y - alignedList[0].Y));
                    }
                    SeriesMaxDifference referenceDiff = SeriesMaxDifference(
                        sourceReference,
                        alignedReference);
                    maxDeviation = Math.Max(maxDeviation, referenceDiff.Difference);
                    score = Math.Max(score, referenceDiff.Difference / tolerance);
                    if (referenceDiff.Difference > tolerance)
                    {
                        AppendReason(
                            reasons,
                            "轮廓形状变化（到首点距离）",
                            alignedReference[referenceDiff.Index],
                            sourceReference[referenceDiff.Index],
                            referenceDiff.Difference,
                            tolerance);
                    }
                }

                List<double> sourceBulges = source.Bulges != null
                    ? new List<double>(source.Bulges)
                    : new List<double>();
                List<double> alignedBulges = aligned.Bulges != null
                    ? new List<double>(aligned.Bulges)
                    : new List<double>();
                if (sourceBulges.Count > 0 || alignedBulges.Count > 0)
                {
                    if (sourceBulges.Count != alignedBulges.Count)
                    {
                        reasons.Add("凸度数量 " +
                            sourceBulges.Count.ToString(CultureInfo.InvariantCulture) +
                            " -> " + alignedBulges.Count.ToString(CultureInfo.InvariantCulture));
                        score = Math.Max(score, 1.0e5);
                    }
                    SeriesMaxDifference bulgeDiff = SeriesMaxDifference(
                        sourceBulges,
                        alignedBulges);
                    maxDeviation = Math.Max(maxDeviation, bulgeDiff.Difference);
                    score = Math.Max(score, bulgeDiff.Difference / GEOM_BULGE_TOL);
                    if (bulgeDiff.Difference > GEOM_BULGE_TOL)
                    {
                        reasons.Add(
                            "第 " + (bulgeDiff.Index + 1).ToString(CultureInfo.InvariantCulture) +
                            " 个凸度 " + FormatFixed6(sourceBulges[bulgeDiff.Index]) +
                            " -> " + FormatFixed6(alignedBulges[bulgeDiff.Index]) +
                            "（偏差 " + FormatFixed6(bulgeDiff.Difference) +
                            "，允许 " + FormatFixed6(GEOM_BULGE_TOL) + "）");
                    }
                }
            }

            double? sourceArea = source.Area;
            double? alignedArea = aligned.Area;
            if (sourceArea.HasValue && alignedArea.HasValue)
            {
                double limit = Math.Max(0.05, Math.Abs(sourceArea.Value) * GEOM_AREA_REL_TOL);
                double difference = Math.Abs(alignedArea.Value - sourceArea.Value);
                maxDeviation = Math.Max(maxDeviation, difference);
                score = Math.Max(score, limit != 0.0 ? difference / limit : difference);
                if (difference > limit)
                {
                    AppendReason(
                        reasons,
                        "面积",
                        alignedArea.Value,
                        sourceArea.Value,
                        difference,
                        limit);
                }
            }

            double? sourceLength = source.Length;
            double? alignedLength = aligned.Length;
            if (sourceLength.HasValue && alignedLength.HasValue)
            {
                double limit = Math.Max(0.02, Math.Abs(sourceLength.Value) * GEOM_LENGTH_REL_TOL);
                double difference = Math.Abs(alignedLength.Value - sourceLength.Value);
                maxDeviation = Math.Max(maxDeviation, difference);
                score = Math.Max(score, limit != 0.0 ? difference / limit : difference);
                if (difference > limit)
                {
                    AppendReason(
                        reasons,
                        "周长",
                        alignedLength.Value,
                        sourceLength.Value,
                        difference,
                        limit);
                }
            }

            result.Deformed = reasons.Count > 0;
            result.MaxDeviation = maxDeviation;
            result.Score = score;
            result.Detail = string.Join("；", reasons.ToArray());
            return result;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:56-236 (geometry_deviation)
        public static GeometryDeviationResult geometry_deviation(
            ScanContour source,
            ScanContour aligned,
            IList<Point2D> sourcePoints,
            IList<Point2D> alignedPoints)
        {
            return GeometryDeviation(source, aligned, sourcePoints, alignedPoints);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:240-250 (_expected_copy_center)
        private static Point2D? _expected_copy_center(
            AlignLayoutItem item,
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            Point2D? center = SpatialAndGeometry.MemberGeometryCenter(member, vertices);
            if (!center.HasValue)
            {
                return null;
            }
            Point2D rotated = center.Value;
            Point2D? point = item.RotationPoint;
            double angle = item.RotationAngle.HasValue ? item.RotationAngle.Value : 0.0;
            if (point.HasValue)
            {
                rotated = RotatePoint(rotated, point.Value, angle);
            }
            double dx = item.ShapeDx.HasValue ? item.ShapeDx.Value : 0.0;
            double dy = item.ShapeDy.HasValue ? item.ShapeDy.Value : 0.0;
            return new Point2D(rotated.X + dx, rotated.Y + dy);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:254-271 (_copy_match_cost)
        private static CopyMatchCost _copy_match_cost(
            AlignLayoutItem item,
            ScanContour member,
            ScanContour copy,
            Dictionary<string, ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<Point2D> sourcePoints = SpatialAndGeometry.RawMemberPoints(member, vertices);
            List<Point2D> copyPoints = SpatialAndGeometry.RawMemberPoints(copy, vertices);
            GeometryDeviationResult deviation = GeometryDeviation(
                member,
                copy,
                sourcePoints,
                copyPoints);
            double location = 0.0;
            Point2D? expected = _expected_copy_center(item, member, vertices);
            Point2D? actual = SpatialAndGeometry.MemberGeometryCenter(copy, vertices);
            if (expected.HasValue && actual.HasValue)
            {
                double width = item.Width.HasValue ? item.Width.Value : 0.0;
                double height = item.Height.HasValue ? item.Height.Value : 0.0;
                double span = Math.Max(Math.Max(width, height), 1.0);
                location = AlignMath.Hypot(
                    actual.Value.X - expected.Value.X,
                    actual.Value.Y - expected.Value.Y) / span;
            }
            CopyMatchCost cost = new CopyMatchCost();
            cost.Cost = deviation.Score + location * 40.0;
            cost.Deviation = deviation;
            return cost;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:275-339 (match_copy_handles)
        private static bool NextPermutation(int[] values)
        {
            int index = values.Length - 2;
            while (index >= 0 && values[index] >= values[index + 1])
            {
                index--;
            }
            if (index < 0)
            {
                return false;
            }
            int swapIndex = values.Length - 1;
            while (values[swapIndex] <= values[index])
            {
                swapIndex--;
            }
            int temp = values[index];
            values[index] = values[swapIndex];
            values[swapIndex] = temp;
            int left = index + 1;
            int right = values.Length - 1;
            while (left < right)
            {
                temp = values[left];
                values[left] = values[right];
                values[right] = temp;
                left++;
                right--;
            }
            return true;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:275-339 (match_copy_handles)
        public static List<CopyHandleMatch> MatchCopyHandles(
            AlignLayoutItem item,
            Dictionary<string, ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<CopyHandleMatch> result = new List<CopyHandleMatch>();
            List<ScanContour> members = item.Members != null
                ? new List<ScanContour>(item.Members)
                : new List<ScanContour>();
            List<ScanContour> copyRows = new List<ScanContour>();
            if (item.CopyHandles != null && contours != null)
            {
                for (int index = 0; index < item.CopyHandles.Count; index++)
                {
                    string handle = item.CopyHandles[index];
                    ScanContour row;
                    if (handle != null && contours.TryGetValue(handle, out row) && row != null)
                    {
                        copyRows.Add(row);
                    }
                }
            }
            int count = members.Count;
            int copies = copyRows.Count;
            if (count == 0 || copies == 0)
            {
                return result;
            }
            CopyMatchCost[][] costs = new CopyMatchCost[count][];
            for (int memberIndex = 0; memberIndex < count; memberIndex++)
            {
                costs[memberIndex] = new CopyMatchCost[copies];
                for (int copyIndex = 0; copyIndex < copies; copyIndex++)
                {
                    costs[memberIndex][copyIndex] = _copy_match_cost(
                        item,
                        members[memberIndex],
                        copyRows[copyIndex],
                        contours,
                        vertices);
                }
            }

            List<MatchPair> selected = new List<MatchPair>();
            if (count == copies && count <= 6)
            {
                int[] order = new int[copies];
                for (int index = 0; index < copies; index++)
                {
                    order[index] = index;
                }
                bool hasBest = false;
                double bestCost = 0.0;
                int[] bestOrder = null;
                do
                {
                    double total = 0.0;
                    for (int memberIndex = 0; memberIndex < order.Length; memberIndex++)
                    {
                        total += costs[memberIndex][order[memberIndex]].Cost;
                    }
                    if (!hasBest || total < bestCost)
                    {
                        hasBest = true;
                        bestCost = total;
                        bestOrder = new int[order.Length];
                        Array.Copy(order, bestOrder, order.Length);
                    }
                }
                while (NextPermutation(order));
                if (bestOrder != null)
                {
                    for (int memberIndex = 0; memberIndex < bestOrder.Length; memberIndex++)
                    {
                        selected.Add(new MatchPair(memberIndex, bestOrder[memberIndex]));
                    }
                }
            }
            else
            {
                List<MatchPair> candidates = new List<MatchPair>();
                for (int memberIndex = 0; memberIndex < count; memberIndex++)
                {
                    for (int copyIndex = 0; copyIndex < copies; copyIndex++)
                    {
                        candidates.Add(new MatchPair(memberIndex, copyIndex));
                    }
                }
                AlignCollection.StableSort(candidates, delegate(MatchPair first, MatchPair second)
                {
                    int compare = costs[first.MemberIndex][first.CopyIndex].Cost.CompareTo(
                        costs[second.MemberIndex][second.CopyIndex].Cost);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    compare = first.MemberIndex.CompareTo(second.MemberIndex);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    return first.CopyIndex.CompareTo(second.CopyIndex);
                });
                Dictionary<int, bool> usedMembers = new Dictionary<int, bool>();
                Dictionary<int, bool> usedCopies = new Dictionary<int, bool>();
                int target = Math.Min(count, copies);
                for (int index = 0; index < candidates.Count; index++)
                {
                    MatchPair candidate = candidates[index];
                    if (usedMembers.ContainsKey(candidate.MemberIndex) ||
                        usedCopies.ContainsKey(candidate.CopyIndex))
                    {
                        continue;
                    }
                    usedMembers[candidate.MemberIndex] = true;
                    usedCopies[candidate.CopyIndex] = true;
                    selected.Add(candidate);
                    if (selected.Count >= target)
                    {
                        break;
                    }
                }
            }

            for (int index = 0; index < selected.Count; index++)
            {
                MatchPair pair = selected[index];
                ScanContour copy = copyRows[pair.CopyIndex];
                CopyHandleMatch match = new CopyHandleMatch();
                match.Member = members[pair.MemberIndex];
                match.Copy = copy;
                match.CopyHandle = copy.Handle;
                match.Deviation = costs[pair.MemberIndex][pair.CopyIndex].Deviation;
                result.Add(match);
            }
            return result;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:275-339 (match_copy_handles)
        public static List<CopyHandleMatch> match_copy_handles(
            AlignLayoutItem item,
            Dictionary<string, ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices)
        {
            return MatchCopyHandles(item, contours, vertices);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:342-346 (component_points)
        public static List<Point2D> ComponentPoints(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<Point2D> points = new List<Point2D>();
            if (members == null)
            {
                return points;
            }
            for (int index = 0; index < members.Count; index++)
            {
                points.AddRange(SpatialAndGeometry._member_points(members[index], vertices));
            }
            return points;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:342-346 (component_points)
        public static List<Point2D> component_points(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            return ComponentPoints(members, vertices);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:349-374 (vertical_rotation)
        public static VerticalRotationResult VerticalRotation(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<Point2D> points = ComponentPoints(members, vertices);
            if (points.Count < 3)
            {
                return new VerticalRotationResult(0.0, null);
            }
            MinimumAreaRectangleResult rectangle =
                SpatialAndGeometry.MinimumAreaRectangle(points);
            double longAngle = rectangle.LongAxisAngle;
            double longSide = rectangle.LongSide;
            double shortSide = rectangle.ShortSide;
            if (longSide <= 0.0 || shortSide <= 0.0)
            {
                return new VerticalRotationResult(0.0, null);
            }
            if (longSide / shortSide < 1.02)
            {
                bool isCircle = members != null &&
                    members.Count == 1 &&
                    members[0].EType == "AcDbCircle";
                if (!isCircle)
                {
                    double minX = points[0].X;
                    double maxX = points[0].X;
                    double minY = points[0].Y;
                    double maxY = points[0].Y;
                    for (int index = 1; index < points.Count; index++)
                    {
                        if (points[index].X < minX) minX = points[index].X;
                        if (points[index].X > maxX) maxX = points[index].X;
                        if (points[index].Y < minY) minY = points[index].Y;
                        if (points[index].Y > maxY) maxY = points[index].Y;
                    }
                    double aabbArea = (maxX - minX) * (maxY - minY);
                    double mabbArea = longSide * shortSide;
                    if (mabbArea > 0.0 && aabbArea > 1.03 * mabbArea)
                    {
                        double d0 = AlignMath.PyMod(
                            0.0 - longAngle + Math.PI / 2.0,
                            Math.PI) - Math.PI / 2.0;
                        double d90 = AlignMath.PyMod(
                            Math.PI / 2.0 - longAngle + Math.PI / 2.0,
                            Math.PI) - Math.PI / 2.0;
                        double delta = Math.Abs(d0) <= Math.Abs(d90) ? d0 : d90;
                        if (Math.Abs(delta) > 1.0e-4)
                        {
                            return new VerticalRotationResult(delta, longAngle);
                        }
                    }
                }
                return new VerticalRotationResult(0.0, null);
            }
            double target = Math.PI / 2.0;
            double resultDelta = AlignMath.PyMod(
                target - longAngle + Math.PI / 2.0,
                Math.PI) - Math.PI / 2.0;
            return new VerticalRotationResult(resultDelta, longAngle);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:349-374 (vertical_rotation)
        public static VerticalRotationResult vertical_rotation(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            return VerticalRotation(members, vertices);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:377-384 (rotate_point)
        public static Point2D RotatePoint(Point2D point, Point2D center, double angle)
        {
            double cosine = Math.Cos(angle);
            double sine = Math.Sin(angle);
            double dx = point.X - center.X;
            double dy = point.Y - center.Y;
            return new Point2D(
                center.X + dx * cosine - dy * sine,
                center.Y + dx * sine + dy * cosine);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:377-384 (rotate_point)
        public static Point2D rotate_point(Point2D point, Point2D center, double angle)
        {
            return RotatePoint(point, center, angle);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:388-402 (rotate_points)
        public static List<Point2D> RotatePoints(
            IList<Point2D> points,
            Point2D pivot,
            double angle)
        {
            double cosine = Math.Cos(angle);
            double sine = Math.Sin(angle);
            double pivotX = pivot.X;
            double pivotY = pivot.Y;
            List<Point2D> moved = new List<Point2D>();
            if (points == null)
            {
                return moved;
            }
            for (int index = 0; index < points.Count; index++)
            {
                double dx = points[index].X - pivotX;
                double dy = points[index].Y - pivotY;
                moved.Add(new Point2D(
                    pivotX + dx * cosine - dy * sine,
                    pivotY + dx * sine + dy * cosine));
            }
            return moved;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:388-402 (rotate_points)
        public static List<Point2D> rotate_points(
            IList<Point2D> points,
            Point2D pivot,
            double angle)
        {
            return RotatePoints(points, pivot, angle);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:405-418 (rotated_bbox)
        public static BBox? RotatedBBox(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double angle)
        {
            List<BBox?> boxes = new List<BBox?>();
            if (members != null)
            {
                for (int index = 0; index < members.Count; index++)
                {
                    BBox? box = _member_rotated_bbox(members[index], vertices, center, angle);
                    if (box.HasValue)
                    {
                        boxes.Add(box.Value);
                    }
                }
            }
            return LabelsAndProbe.BBoxUnion(boxes);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:405-418 (rotated_bbox)
        public static BBox? rotated_bbox(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double angle)
        {
            return RotatedBBox(members, vertices, center, angle);
        }

        // V2 Source: src/acut_geometry.py:33-47 (arc_sweep_delta)
        private static double ArcSweepDelta(
            double ang,
            double startAngle,
            double sweep,
            double tol)
        {
            double twoPi = 2.0 * Math.PI;
            double d;
            if (sweep > 0.0)
            {
                d = AlignMath.PyMod(ang - startAngle, twoPi);
            }
            else
            {
                d = AlignMath.PyMod(startAngle - ang, twoPi);
            }
            if (d > twoPi - tol)
            {
                d -= twoPi;
            }
            return d;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:421-444 (_arc_rotated_bbox)
        public static BBox _arc_rotated_bbox(
            Point2D center,
            double radius,
            double startAngle,
            double sweep,
            Point2D pivot,
            double rotation)
        {
            Point2D arcCenter = RotatePoint(center, pivot, rotation);
            double start = startAngle + rotation;
            double absoluteRadius = Math.Abs(radius);
            List<double> angles = new List<double>();
            angles.Add(start);
            angles.Add(start + sweep);
            if (Math.Abs(sweep) > 1.0e-12)
            {
                double absSweep = Math.Abs(sweep);
                double[] cardinals = new double[] {
                    0.0, Math.PI / 2.0, Math.PI, 3.0 * Math.PI / 2.0
                };
                for (int index = 0; index < cardinals.Length; index++)
                {
                    double delta = ArcSweepDelta(cardinals[index], start, sweep, 1.0e-9);
                    if (delta >= -1.0e-9 && delta <= absSweep + 1.0e-9)
                    {
                        angles.Add(cardinals[index]);
                    }
                }
            }
            double minX = 0.0;
            double minY = 0.0;
            double maxX = 0.0;
            double maxY = 0.0;
            for (int index = 0; index < angles.Count; index++)
            {
                double x = arcCenter.X + absoluteRadius * Math.Cos(angles[index]);
                double y = arcCenter.Y + absoluteRadius * Math.Sin(angles[index]);
                if (index == 0)
                {
                    minX = maxX = x;
                    minY = maxY = y;
                }
                else
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            return new BBox(minX, minY, maxX, maxY);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:448-489 (_segment_rotated_bbox)
        private static BBox RotatedSegmentEndpointsBox(
            Point2D start,
            Point2D end,
            Point2D pivot,
            double rotation)
        {
            Point2D first = RotatePoint(start, pivot, rotation);
            Point2D second = RotatePoint(end, pivot, rotation);
            return new BBox(
                Math.Min(first.X, second.X),
                Math.Min(first.Y, second.Y),
                Math.Max(first.X, second.X),
                Math.Max(first.Y, second.Y));
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:448-489 (_segment_rotated_bbox)
        public static BBox _segment_rotated_bbox(
            Point2D start,
            Point2D end,
            double bulge,
            Point2D pivot,
            double rotation)
        {
            if (Math.Abs(bulge) < 1.0e-10)
            {
                return RotatedSegmentEndpointsBox(start, end, pivot, rotation);
            }
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double chord = AlignMath.Hypot(dx, dy);
            if (chord <= 1.0e-12)
            {
                Point2D point = RotatePoint(start, pivot, rotation);
                return new BBox(point.X, point.Y, point.X, point.Y);
            }
            double theta = 4.0 * Math.Atan(bulge);
            double half = theta / 2.0;
            double sine = Math.Sin(half);
            if (Math.Abs(sine) <= 1.0e-12)
            {
                return RotatedSegmentEndpointsBox(start, end, pivot, rotation);
            }
            double radius = chord / (2.0 * sine);
            double normalX = -dy / chord;
            double normalY = dx / chord;
            double middleX = (start.X + end.X) / 2.0;
            double middleY = (start.Y + end.Y) / 2.0;
            Point2D arcCenter = new Point2D(
                middleX + normalX * radius * Math.Cos(half),
                middleY + normalY * radius * Math.Cos(half));
            double startAngle = Math.Atan2(
                start.Y - arcCenter.Y,
                start.X - arcCenter.X);
            return _arc_rotated_bbox(
                arcCenter,
                radius,
                startAngle,
                theta,
                pivot,
                rotation);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:492-537 (_member_rotated_bbox)
        public static BBox? _member_rotated_bbox(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices,
            Point2D pivot,
            double rotation)
        {
            string etype = member.EType;
            if (etype == "AcDbCircle")
            {
                Point2D? center = member.P10;
                double? radius = member.Radius;
                if (center.HasValue && radius.HasValue && radius.Value != 0.0)
                {
                    Point2D rotated = RotatePoint(center.Value, pivot, rotation);
                    return new BBox(
                        rotated.X - radius.Value,
                        rotated.Y - radius.Value,
                        rotated.X + radius.Value,
                        rotated.Y + radius.Value);
                }
            }
            List<Point2D> points = SpatialAndGeometry.LookupVertices(member, vertices);
            if (points == null)
            {
                points = new List<Point2D>();
            }
            if (etype == "AcDbPolyline" && points.Count >= 2)
            {
                List<double> bulges = member.Bulges != null
                    ? new List<double>(member.Bulges)
                    : new List<double>();
                List<BBox?> boxes = new List<BBox?>();
                int count = points.Count;
                for (int index = 0; index < count; index++)
                {
                    double bulge = index < bulges.Count ? bulges[index] : 0.0;
                    boxes.Add(_segment_rotated_bbox(
                        points[index],
                        points[(index + 1) % count],
                        bulge,
                        pivot,
                        rotation));
                }
                return LabelsAndProbe.BBoxUnion(boxes);
            }
            if (points.Count > 0)
            {
                List<Point2D> rotatedPoints = RotatePoints(points, pivot, rotation);
                double minX = rotatedPoints[0].X;
                double maxX = rotatedPoints[0].X;
                double minY = rotatedPoints[0].Y;
                double maxY = rotatedPoints[0].Y;
                for (int index = 1; index < rotatedPoints.Count; index++)
                {
                    if (rotatedPoints[index].X < minX) minX = rotatedPoints[index].X;
                    if (rotatedPoints[index].X > maxX) maxX = rotatedPoints[index].X;
                    if (rotatedPoints[index].Y < minY) minY = rotatedPoints[index].Y;
                    if (rotatedPoints[index].Y > maxY) maxY = rotatedPoints[index].Y;
                }
                return new BBox(minX, minY, maxX, maxY);
            }
            BBox? box = LabelsAndProbe.BBoxOf(member);
            if (!box.HasValue)
            {
                return null;
            }
            Point2D[] corners = new Point2D[] {
                new Point2D(box.Value.X0, box.Value.Y0),
                new Point2D(box.Value.X1, box.Value.Y0),
                new Point2D(box.Value.X1, box.Value.Y1),
                new Point2D(box.Value.X0, box.Value.Y1)
            };
            List<Point2D> rotatedCorners = RotatePoints(corners, pivot, rotation);
            double cMinX = rotatedCorners[0].X;
            double cMaxX = rotatedCorners[0].X;
            double cMinY = rotatedCorners[0].Y;
            double cMaxY = rotatedCorners[0].Y;
            for (int index = 1; index < rotatedCorners.Count; index++)
            {
                if (rotatedCorners[index].X < cMinX) cMinX = rotatedCorners[index].X;
                if (rotatedCorners[index].X > cMaxX) cMaxX = rotatedCorners[index].X;
                if (rotatedCorners[index].Y < cMinY) cMinY = rotatedCorners[index].Y;
                if (rotatedCorners[index].Y > cMaxY) cMaxY = rotatedCorners[index].Y;
            }
            return new BBox(cMinX, cMinY, cMaxX, cMaxY);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:555-575 (_loop_intersections)
        public static List<double> LoopIntersections(IList<Point2D> points, double targetY)
        {
            List<double> intersections = new List<double>();
            if (points == null)
            {
                return intersections;
            }
            int count = points.Count;
            if (count < 2)
            {
                return intersections;
            }
            for (int index = 0; index < count; index++)
            {
                Point2D first = points[index];
                Point2D second = points[(index + 1) % count];
                double y1 = first.Y;
                double y2 = second.Y;
                if (Math.Abs(y2 - y1) <= 1.0e-12)
                {
                    if (Math.Abs(targetY - y1) <= 1.0e-9)
                    {
                        intersections.Add(first.X);
                        intersections.Add(second.X);
                    }
                    continue;
                }
                if ((y1 - targetY) * (y2 - targetY) > 0.0)
                {
                    continue;
                }
                double ratio = (targetY - y1) / (y2 - y1);
                if (ratio >= -1.0e-9 && ratio <= 1.0 + 1.0e-9)
                {
                    intersections.Add(first.X + ratio * (second.X - first.X));
                }
            }
            return intersections;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:555-575 (_loop_intersections)
        public static List<double> _loop_intersections(IList<Point2D> points, double targetY)
        {
            return LoopIntersections(points, targetY);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:578-615 (curve_bend_score)
        public static double CurveBendScore(IList<List<Point2D>> pointSets)
        {
            List<List<Point2D>> loops = new List<List<Point2D>>();
            if (pointSets != null)
            {
                for (int index = 0; index < pointSets.Count; index++)
                {
                    if (pointSets[index] != null && pointSets[index].Count >= 2)
                    {
                        loops.Add(new List<Point2D>(pointSets[index]));
                    }
                }
            }
            if (loops.Count == 0)
            {
                return 0.0;
            }
            double lowY = double.PositiveInfinity;
            double highY = double.NegativeInfinity;
            for (int loopIndex = 0; loopIndex < loops.Count; loopIndex++)
            {
                for (int pointIndex = 0; pointIndex < loops[loopIndex].Count; pointIndex++)
                {
                    double y = loops[loopIndex][pointIndex].Y;
                    if (y < lowY) lowY = y;
                    if (y > highY) highY = y;
                }
            }
            double height = highY - lowY;
            if (height <= 1.0e-9)
            {
                return 0.0;
            }
            double[] fractions = new double[] {
                0.15, 0.25, 0.35, 0.50, 0.65, 0.75, 0.85
            };
            double[] middles = new double[fractions.Length];
            bool[] present = new bool[fractions.Length];
            int presentCount = 0;
            for (int fractionIndex = 0; fractionIndex < fractions.Length; fractionIndex++)
            {
                double targetY = lowY + height * fractions[fractionIndex];
                List<double> intersections = new List<double>();
                for (int loopIndex = 0; loopIndex < loops.Count; loopIndex++)
                {
                    intersections.AddRange(_loop_intersections(loops[loopIndex], targetY));
                }
                if (intersections.Count < 2)
                {
                    continue;
                }
                double minIntersection = intersections[0];
                double maxIntersection = intersections[0];
                for (int index = 1; index < intersections.Count; index++)
                {
                    if (intersections[index] < minIntersection)
                    {
                        minIntersection = intersections[index];
                    }
                    if (intersections[index] > maxIntersection)
                    {
                        maxIntersection = intersections[index];
                    }
                }
                middles[fractionIndex] = (minIntersection + maxIntersection) / 2.0;
                present[fractionIndex] = true;
                presentCount++;
            }
            int middleIndex = 3;
            if (presentCount < 5 || !present[middleIndex])
            {
                return 0.0;
            }
            double middle = middles[middleIndex];
            int[] loIndices = new int[] { 0, 1, 2 };
            int[] hiIndices = new int[] { 6, 5, 4 };
            bool hasEnds = false;
            double ends = 0.0;
            for (int index = 0; index < 3; index++)
            {
                int lo = loIndices[index];
                int hi = hiIndices[index];
                if (present[lo] && present[hi])
                {
                    ends = (middles[lo] + middles[hi]) / 2.0;
                    hasEnds = true;
                    break;
                }
            }
            if (!hasEnds)
            {
                return 0.0;
            }
            return (middle - ends) / height;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:578-615 (curve_bend_score)
        public static double curve_bend_score(IList<List<Point2D>> pointSets)
        {
            return CurveBendScore(pointSets);
        }

    }
}
