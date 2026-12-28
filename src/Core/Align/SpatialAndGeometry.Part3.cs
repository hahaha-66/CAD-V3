using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public static partial class SpatialAndGeometry
    {
        // V2 Source: src/core/align/spatial_and_geometry.py:781-782 (_MEMBER_POINTS_CACHE)
        private const int _MEMBER_POINTS_CACHE_MAX = 4096;

        // V2 Source: src/core/align/spatial_and_geometry.py:781-782 (_MEMBER_POINTS_CACHE)
        private static readonly Dictionary<MemberPointsCacheKey, List<Point2D>> _MEMBER_POINTS_CACHE =
            new Dictionary<MemberPointsCacheKey, List<Point2D>>();
        private static readonly object _MEMBER_POINTS_CACHE_LOCK = new object();

        private sealed class MemberPointsCacheKey : IEquatable<MemberPointsCacheKey>
        {
            public string EType;
            public bool HasP10;
            public Point2D P10;
            public double? Radius;
            public BBox? Box;
            public double SagKey;
            public List<Point2D> RawPoints;
            public List<double> Bulges;
            public bool IsCircle;

            public bool Equals(MemberPointsCacheKey other)
            {
                if (other == null)
                {
                    return false;
                }
                if (!string.Equals(EType, other.EType, StringComparison.Ordinal))
                {
                    return false;
                }
                if (IsCircle != other.IsCircle)
                {
                    return false;
                }
                if (SagKey != other.SagKey)
                {
                    return false;
                }
                if (!NullableBoxEquals(Box, other.Box))
                {
                    return false;
                }
                if (IsCircle)
                {
                    if (HasP10 != other.HasP10)
                    {
                        return false;
                    }
                    if (HasP10 && (P10.X != other.P10.X || P10.Y != other.P10.Y))
                    {
                        return false;
                    }
                    return NullableDoubleEquals(Radius, other.Radius);
                }
                if (!PointListEquals(RawPoints, other.RawPoints))
                {
                    return false;
                }
                return DoubleListEquals(Bulges, other.Bulges);
            }

            public override bool Equals(object obj)
            {
                return Equals(obj as MemberPointsCacheKey);
            }

            public override int GetHashCode()
            {
                int hash = EType == null ? 0 : EType.GetHashCode();
                hash = hash * 397 ^ (IsCircle ? 1 : 0);
                hash = hash * 397 ^ SagKey.GetHashCode();
                hash = hash * 397 ^ (Box.HasValue ? Box.Value.GetHashCode() : 0);
                if (IsCircle)
                {
                    hash = hash * 397 ^ (HasP10 ? 1 : 0);
                    if (HasP10)
                    {
                        hash = hash * 397 ^ P10.X.GetHashCode();
                        hash = hash * 397 ^ P10.Y.GetHashCode();
                    }
                    hash = hash * 397 ^ (Radius.HasValue ? Radius.Value.GetHashCode() : 0);
                }
                else
                {
                    if (RawPoints != null)
                    {
                        for (int index = 0; index < RawPoints.Count; index++)
                        {
                            hash = hash * 397 ^ RawPoints[index].X.GetHashCode();
                            hash = hash * 397 ^ RawPoints[index].Y.GetHashCode();
                        }
                    }
                    if (Bulges != null)
                    {
                        for (int index = 0; index < Bulges.Count; index++)
                        {
                            hash = hash * 397 ^ Bulges[index].GetHashCode();
                        }
                    }
                }
                return hash;
            }
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        private static bool NullableDoubleEquals(double? first, double? second)
        {
            if (!first.HasValue || !second.HasValue)
            {
                return first.HasValue == second.HasValue;
            }
            return first.Value == second.Value;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        private static bool NullableBoxEquals(BBox? first, BBox? second)
        {
            if (!first.HasValue || !second.HasValue)
            {
                return first.HasValue == second.HasValue;
            }
            return first.Value.X0 == second.Value.X0 &&
                first.Value.Y0 == second.Value.Y0 &&
                first.Value.X1 == second.Value.X1 &&
                first.Value.Y1 == second.Value.Y1;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        private static bool PointListEquals(List<Point2D> first, List<Point2D> second)
        {
            if (first == null || second == null)
            {
                return first == second;
            }
            if (first.Count != second.Count)
            {
                return false;
            }
            for (int index = 0; index < first.Count; index++)
            {
                if (first[index].X != second[index].X || first[index].Y != second[index].Y)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        private static bool DoubleListEquals(List<double> first, List<double> second)
        {
            if (first == null || second == null)
            {
                return first == second;
            }
            if (first.Count != second.Count)
            {
                return false;
            }
            for (int index = 0; index < first.Count; index++)
            {
                if (first[index] != second[index])
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:722-732 (_adaptive_arc_steps)
        public static int AdaptiveArcSteps(
            double radius,
            double sweepAbs,
            double maxSag,
            int minSteps,
            int maxSteps)
        {
            if (sweepAbs <= 1.0e-9)
            {
                return 1;
            }
            if (radius <= maxSag)
            {
                double smallRatio = Math.Ceiling(sweepAbs / (Math.PI / 4.0));
                return Math.Max(minSteps, Math.Min(maxSteps, (int)smallRatio));
            }
            double cosVal = Math.Max(-1.0, Math.Min(1.0, 1.0 - maxSag / radius));
            double maxAng = 2.0 * Math.Acos(cosVal);
            if (maxAng <= 1.0e-6)
            {
                return maxSteps;
            }
            double steps = Math.Ceiling(sweepAbs / maxAng);
            return Math.Max(minSteps, Math.Min(maxSteps, (int)steps));
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:722-732 (_adaptive_arc_steps)
        public static int AdaptiveArcSteps(double radius, double sweepAbs)
        {
            return AdaptiveArcSteps(radius, sweepAbs, 0.1, 4, 256);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:735-765 (_bulge_segment_points)
        public static List<Point2D> _bulge_segment_points(
            Point2D start,
            Point2D end,
            double bulge,
            double maxSag)
        {
            List<Point2D> result = new List<Point2D>();
            if (Math.Abs(bulge) < 1.0e-10)
            {
                result.Add(start);
                return result;
            }
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double chord = AlignMath.Hypot(dx, dy);
            if (chord <= 1.0e-12)
            {
                result.Add(start);
                return result;
            }
            if (chord * Math.Abs(bulge) * 0.5 <= maxSag * 0.1)
            {
                result.Add(start);
                return result;
            }
            double theta = 4.0 * Math.Atan(bulge);
            double nx = -dy / chord;
            double ny = dx / chord;
            double offset = chord * (1.0 - bulge * bulge) / (4.0 * bulge);
            double radiusAbs = AlignMath.Hypot(chord * 0.5, offset);
            double middleX = (start.X + end.X) / 2.0;
            double middleY = (start.Y + end.Y) / 2.0;
            double centerX = middleX + nx * offset;
            double centerY = middleY + ny * offset;
            double startAngle = Math.Atan2(start.Y - centerY, start.X - centerX);
            int steps = AdaptiveArcSteps(radiusAbs, Math.Abs(theta), maxSag, 4, 256);
            for (int step = 0; step < steps; step++)
            {
                double angle = startAngle + theta * step / (double)steps;
                result.Add(new Point2D(
                    centerX + radiusAbs * Math.Cos(angle),
                    centerY + radiusAbs * Math.Sin(angle)));
            }
            return result;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:735-765 (_bulge_segment_points)
        public static List<Point2D> _bulge_segment_points(
            Point2D start,
            Point2D end,
            double bulge)
        {
            return _bulge_segment_points(start, end, bulge, 0.1);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:768-778 (_polyline_points)
        public static List<Point2D> _polyline_points(
            IList<Point2D> points,
            IList<double> bulges,
            double maxSag)
        {
            List<Point2D> result = new List<Point2D>();
            if (points == null || points.Count < 2)
            {
                if (points != null)
                {
                    for (int index = 0; index < points.Count; index++)
                    {
                        result.Add(points[index]);
                    }
                }
                return result;
            }
            int count = points.Count;
            for (int index = 0; index < count; index++)
            {
                Point2D start = points[index];
                Point2D end = points[(index + 1) % count];
                double bulge = bulges != null && index < bulges.Count
                    ? bulges[index]
                    : 0.0;
                result.AddRange(_bulge_segment_points(start, end, bulge, maxSag));
            }
            return result;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:768-778 (_polyline_points)
        public static List<Point2D> _polyline_points(
            IList<Point2D> points,
            IList<double> bulges)
        {
            return _polyline_points(points, bulges, 0.1);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:785-795 (_lookup_vertices)
        public static List<Point2D> LookupVertices(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            if (vertices == null || vertices.Count == 0 || member == null)
            {
                return null;
            }
            string handle = member.Handle;
            if (handle == null)
            {
                return null;
            }
            List<Point2D> rawPoints;
            if (vertices.TryGetValue(handle, out rawPoints) && rawPoints != null)
            {
                return rawPoints;
            }
            string fallback = handle.Trim().ToUpperInvariant();
            if (vertices.TryGetValue(fallback, out rawPoints) && rawPoints != null)
            {
                return rawPoints;
            }
            return null;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:785-795 (_lookup_vertices)
        public static List<Point2D> _lookup_vertices(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            return LookupVertices(member, vertices);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:798-815 (_member_points_cache_key)
        private static MemberPointsCacheKey _member_points_cache_key(
            ScanContour member,
            List<Point2D> rawPoints,
            double sagKey)
        {
            MemberPointsCacheKey key = new MemberPointsCacheKey();
            string etype = member.EType ?? "";
            key.EType = etype;
            key.Box = LabelsAndProbe.BBoxOf(member);
            key.SagKey = sagKey;
            if (etype == "AcDbCircle")
            {
                key.IsCircle = true;
                if (member.P10.HasValue)
                {
                    key.HasP10 = true;
                    key.P10 = member.P10.Value;
                }
                key.Radius = member.Radius;
                return key;
            }
            key.IsCircle = false;
            key.RawPoints = rawPoints != null
                ? new List<Point2D>(rawPoints)
                : new List<Point2D>();
            key.Bulges = member.Bulges != null
                ? new List<double>(member.Bulges)
                : new List<double>();
            return key;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        public static List<Point2D> MemberPoints(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices,
            double maxSag)
        {
            List<Point2D> rawPoints = LookupVertices(member, vertices);
            if (member.EType == "AcDbPolyline" && rawPoints != null && rawPoints.Count > 0)
            {
                List<double> rawBulges = member.Bulges;
                bool hasBulge = false;
                if (rawBulges != null)
                {
                    for (int index = 0; index < rawBulges.Count; index++)
                    {
                        if (Math.Abs(rawBulges[index]) > 1.0e-10)
                        {
                            hasBulge = true;
                            break;
                        }
                    }
                }
                if (!hasBulge && rawPoints.Count >= 3)
                {
                    return new List<Point2D>(rawPoints);
                }
            }
            double sagValue = (maxSag == 0.0) ? 0.1 : maxSag;
            double sagKey = AlignMath.RoundToEven(sagValue, 4);
            MemberPointsCacheKey cacheKey = _member_points_cache_key(member, rawPoints, sagKey);
            List<Point2D> cached;
            lock (_MEMBER_POINTS_CACHE_LOCK)
            {
                if (_MEMBER_POINTS_CACHE.TryGetValue(cacheKey, out cached))
                {
                    return new List<Point2D>(cached);
                }
            }
            List<Point2D> points = rawPoints != null
                ? new List<Point2D>(rawPoints)
                : new List<Point2D>();
            if (member.EType == "AcDbCircle")
            {
                Point2D? center = member.P10;
                double? radius = member.Radius;
                if (center.HasValue && radius.HasValue && radius.Value != 0.0)
                {
                    int steps = AdaptiveArcSteps(
                        Math.Abs(radius.Value),
                        2.0 * Math.PI,
                        maxSag,
                        32,
                        256);
                    points = new List<Point2D>();
                    for (int index = 0; index < steps; index++)
                    {
                        double angle = 2.0 * Math.PI * index / (double)steps;
                        points.Add(new Point2D(
                            center.Value.X + radius.Value * Math.Cos(angle),
                            center.Value.Y + radius.Value * Math.Sin(angle)));
                    }
                }
            }
            else if (member.EType == "AcDbPolyline" &&
                points.Count >= 2 &&
                member.Bulges != null &&
                member.Bulges.Count >= points.Count)
            {
                points = _polyline_points(points, member.Bulges, maxSag);
            }
            BBox? box = LabelsAndProbe.BBoxOf(member);
            if (points.Count < 3 && box.HasValue)
            {
                points = new List<Point2D>();
                points.Add(new Point2D(box.Value.X0, box.Value.Y0));
                points.Add(new Point2D(box.Value.X1, box.Value.Y0));
                points.Add(new Point2D(box.Value.X1, box.Value.Y1));
                points.Add(new Point2D(box.Value.X0, box.Value.Y1));
            }
            lock (_MEMBER_POINTS_CACHE_LOCK)
            {
                if (_MEMBER_POINTS_CACHE.Count >= _MEMBER_POINTS_CACHE_MAX)
                {
                    _MEMBER_POINTS_CACHE.Clear();
                }
                _MEMBER_POINTS_CACHE[cacheKey] = points;
            }
            return new List<Point2D>(points);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        public static List<Point2D> _member_points(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices,
            double maxSag)
        {
            return MemberPoints(member, vertices, maxSag);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:818-856 (_member_points)
        public static List<Point2D> _member_points(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            return MemberPoints(member, vertices, 0.1);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:859-865 (member_point_sets)
        public static List<List<Point2D>> MemberPointSets(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            double maxSag)
        {
            List<List<Point2D>> result = new List<List<Point2D>>();
            if (members == null)
            {
                return result;
            }
            for (int index = 0; index < members.Count; index++)
            {
                List<Point2D> points = MemberPoints(members[index], vertices, maxSag);
                if (points != null && points.Count > 0)
                {
                    result.Add(points);
                }
            }
            return result;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:859-865 (member_point_sets)
        public static List<List<Point2D>> member_point_sets(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            return MemberPointSets(members, vertices, 0.1);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:859-865 (member_point_sets)
        public static List<List<Point2D>> MemberPointSets(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            return MemberPointSets(members, vertices, 0.1);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:868-872 (raw_member_points)
        public static List<Point2D> RawMemberPoints(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            if (member.EType == "AcDbCircle")
            {
                return new List<Point2D>();
            }
            List<Point2D> rawPoints = LookupVertices(member, vertices);
            return rawPoints != null
                ? new List<Point2D>(rawPoints)
                : new List<Point2D>();
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:868-872 (raw_member_points)
        public static List<Point2D> raw_member_points(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            return RawMemberPoints(member, vertices);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:875-888 (member_geometry_center)
        public static Point2D? MemberGeometryCenter(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            if (member.EType == "AcDbCircle" && member.P10.HasValue)
            {
                return member.P10.Value;
            }
            List<Point2D> points = RawMemberPoints(member, vertices);
            if (points != null && points.Count > 0)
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
            BBox? box = LabelsAndProbe.BBoxOf(member);
            if (box.HasValue)
            {
                return LabelsAndProbe.BBoxCenter(box.Value);
            }
            return null;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:875-888 (member_geometry_center)
        public static Point2D? member_geometry_center(
            ScanContour member,
            Dictionary<string, List<Point2D>> vertices)
        {
            return MemberGeometryCenter(member, vertices);
        }
    }
}
