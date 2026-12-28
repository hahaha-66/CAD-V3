using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public static partial class SpatialAndGeometry
    {
        internal sealed class Segment2
        {
            public Point2D P0;
            public Point2D P1;

            public Segment2(Point2D p0, Point2D p1)
            {
                P0 = p0;
                P1 = p1;
            }
        }

        private sealed class SegmentBoundsEntry
        {
            public double SX0;
            public double SX1;
            public double SY0;
            public double SY1;
            public Point2D P0;
            public Point2D P1;
        }

        private sealed class OutEdge
        {
            public double X0;
            public double X1;
            public double Y0;
            public double Y1;
            public Point2D P0;
            public Point2D P1;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:281-283 (point_in_bbox)
        public static bool PointInBBox(Point2D point, BBox? box, double pad)
        {
            return box.HasValue &&
                box.Value.X0 - pad <= point.X && point.X <= box.Value.X1 + pad &&
                box.Value.Y0 - pad <= point.Y && point.Y <= box.Value.Y1 + pad;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:281-283 (point_in_bbox)
        public static bool PointInBBox(Point2D point, BBox? box)
        {
            return PointInBBox(point, box, 0.0);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:286-290 (bbox_contains)
        public static bool BBoxContains(BBox? outer, BBox? inner, double pad)
        {
            return outer.HasValue && inner.HasValue &&
                outer.Value.X0 - pad <= inner.Value.X0 &&
                outer.Value.Y0 - pad <= inner.Value.Y0 &&
                outer.Value.X1 + pad >= inner.Value.X1 &&
                outer.Value.Y1 + pad >= inner.Value.Y1;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:286-290 (bbox_contains)
        public static bool BBoxContains(BBox? outer, BBox? inner)
        {
            return BBoxContains(outer, inner, 1.0e-6);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:293-296 (point_box_distance)
        public static double PointBoxDistance(Point2D point, BBox box)
        {
            double dx = Math.Max(Math.Max(box.X0 - point.X, 0.0), point.X - box.X1);
            double dy = Math.Max(Math.Max(box.Y0 - point.Y, 0.0), point.Y - box.Y1);
            return AlignMath.Hypot(dx, dy);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:299-302 (box_box_distance)
        public static double BoxBoxDistance(BBox first, BBox second)
        {
            double dx = Math.Max(Math.Max(first.X0 - second.X1, 0.0), second.X0 - first.X1);
            double dy = Math.Max(Math.Max(first.Y0 - second.Y1, 0.0), second.Y0 - first.Y1);
            return AlignMath.Hypot(dx, dy);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:305-315 (point_segment_distance)
        public static double PointSegmentDistance(Point2D point, Point2D start, Point2D end)
        {
            double px = point.X;
            double py = point.Y;
            double x1 = start.X;
            double y1 = start.Y;
            double x2 = end.X;
            double y2 = end.Y;
            double dx = x2 - x1;
            double dy = y2 - y1;
            if (dx == 0.0 && dy == 0.0)
            {
                return AlignMath.Hypot(px - x1, py - y1);
            }
            double ratio = ((px - x1) * dx + (py - y1) * dy) / (dx * dx + dy * dy);
            ratio = Math.Max(0.0, Math.Min(1.0, ratio));
            return AlignMath.Hypot(
                px - (x1 + ratio * dx),
                py - (y1 + ratio * dy));
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:318-333 (point_in_polygon)
        public static bool PointInPolygon(Point2D point, IList<Point2D> points)
        {
            if (points == null || points.Count < 3)
            {
                return false;
            }
            double x = point.X;
            double y = point.Y;
            bool inside = false;
            int j = points.Count - 1;
            for (int i = 0; i < points.Count; i++)
            {
                double xi = points[i].X;
                double yi = points[i].Y;
                double xj = points[j].X;
                double yj = points[j].Y;
                bool cross = (yi > y) != (yj > y);
                if (cross)
                {
                    double xAt = (xj - xi) * (y - yi) / (yj - yi) + xi;
                    if (x < xAt)
                    {
                        inside = !inside;
                    }
                }
                j = i;
            }
            return inside;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:336-348 (polygon_edge_distance)
        public static double? PolygonEdgeDistance(Point2D point, IList<Point2D> points)
        {
            if (points == null || points.Count == 0)
            {
                return null;
            }
            if (points.Count == 1)
            {
                return AlignMath.Hypot(point.X - points[0].X, point.Y - points[0].Y);
            }
            double? best = null;
            for (int index = 0; index < points.Count; index++)
            {
                Point2D start = points[index];
                Point2D end = points[(index + 1) % points.Count];
                double distance = PointSegmentDistance(point, start, end);
                if (!best.HasValue || distance < best.Value)
                {
                    best = distance;
                }
            }
            return best;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:351-377 (_seg_strictly_crosses)
        private static bool _seg_strictly_crosses(
            Point2D a0,
            Point2D a1,
            Point2D b0,
            Point2D b1,
            double eps)
        {
            double ax0;
            double ax1;
            if (a0.X <= a1.X)
            {
                ax0 = a0.X;
                ax1 = a1.X;
            }
            else
            {
                ax0 = a1.X;
                ax1 = a0.X;
            }
            double bx0;
            double bx1;
            if (b0.X <= b1.X)
            {
                bx0 = b0.X;
                bx1 = b1.X;
            }
            else
            {
                bx0 = b1.X;
                bx1 = b0.X;
            }
            if (ax1 < bx0 - 1.0e-6 || bx1 < ax0 - 1.0e-6)
            {
                return false;
            }
            double ay0;
            double ay1;
            if (a0.Y <= a1.Y)
            {
                ay0 = a0.Y;
                ay1 = a1.Y;
            }
            else
            {
                ay0 = a1.Y;
                ay1 = a0.Y;
            }
            double by0;
            double by1;
            if (b0.Y <= b1.Y)
            {
                by0 = b0.Y;
                by1 = b1.Y;
            }
            else
            {
                by0 = b1.Y;
                by1 = b0.Y;
            }
            if (ay1 < by0 - 1.0e-6 || by1 < ay0 - 1.0e-6)
            {
                return false;
            }
            double rx = a1.X - a0.X;
            double ry = a1.Y - a0.Y;
            double sx = b1.X - b0.X;
            double sy = b1.Y - b0.Y;
            double la = AlignMath.Hypot(rx, ry);
            double lb = AlignMath.Hypot(sx, sy);
            if (la <= 1.0e-12 || lb <= 1.0e-12)
            {
                return false;
            }
            double den = rx * sy - ry * sx;
            if (Math.Abs(den) <= 1.0e-12 * la * lb)
            {
                return false;
            }
            double dx = b0.X - a0.X;
            double dy = b0.Y - a0.Y;
            double ta = (dx * sy - dy * sx) / den;
            double ub = (dx * ry - dy * rx) / den;
            if (!(0.0 < ta && ta < 1.0 && 0.0 < ub && ub < 1.0))
            {
                return false;
            }
            if (Math.Min(ta, 1.0 - ta) * la <= eps ||
                Math.Min(ub, 1.0 - ub) * lb <= eps)
            {
                return false;
            }
            return true;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:351-377 (_seg_strictly_crosses)
        private static bool SegStrictlyCrosses(
            Point2D a0,
            Point2D a1,
            Point2D b0,
            Point2D b1)
        {
            return _seg_strictly_crosses(a0, a1, b0, b1, 1.0e-2);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:380-454 (shape_contains)
        public static bool ShapeContains(
            ScanContour outer,
            ScanContour inner,
            Dictionary<string, List<Point2D>> vertices)
        {
            BBox? outerBox = LabelsAndProbe.BBoxOf(outer);
            BBox? innerBox = LabelsAndProbe.BBoxOf(inner);
            if (!outerBox.HasValue || !innerBox.HasValue)
            {
                return false;
            }
            if (!BBoxContains(outerBox, innerBox))
            {
                return false;
            }
            List<Point2D> outerPoints = _member_points(outer, vertices);
            List<Point2D> innerPoints = _member_points(inner, vertices);
            if (outerPoints != null && outerPoints.Count >= 3)
            {
                if (innerPoints != null && innerPoints.Count > 0)
                {
                    int innerCount = innerPoints.Count;
                    int step = innerCount <= 16 ? 1 : Math.Max(1, innerCount / 16);
                    List<Point2D> samples = new List<Point2D>();
                    for (int index = 0; index < innerCount; index += step)
                    {
                        Point2D p0 = innerPoints[index];
                        Point2D p1 = innerPoints[(index + 1) % innerCount];
                        samples.Add(p0);
                        samples.Add(new Point2D(
                            (p0.X + p1.X) * 0.5,
                            (p0.Y + p1.Y) * 0.5));
                    }
                    for (int index = 0; index < samples.Count; index++)
                    {
                        Point2D point = samples[index];
                        if (!PointInPolygon(point, outerPoints))
                        {
                            double? edgeDistance = PolygonEdgeDistance(point, outerPoints);
                            if (!edgeDistance.HasValue || edgeDistance.Value > 1.0e-2)
                            {
                                return false;
                            }
                        }
                    }
                    int outerCount = outerPoints.Count;
                    double ib0 = innerBox.Value.X0;
                    double ib1 = innerBox.Value.Y0;
                    double ib2 = innerBox.Value.X1;
                    double ib3 = innerBox.Value.Y1;
                    List<Segment2> candidateOuter = new List<Segment2>();
                    for (int index = 0; index < outerCount; index++)
                    {
                        Point2D op0 = outerPoints[index];
                        Point2D op1 = outerPoints[(index + 1) % outerCount];
                        double ox0 = op0.X < op1.X ? op0.X : op1.X;
                        double ox1 = op1.X < op0.X ? op1.X : op0.X;
                        if (ox1 < ib0 - 1.0e-6 || ox0 > ib2 + 1.0e-6)
                        {
                            continue;
                        }
                        double oy0 = op0.Y < op1.Y ? op0.Y : op1.Y;
                        double oy1 = op1.Y < op0.Y ? op1.Y : op0.Y;
                        if (oy1 < ib1 - 1.0e-6 || oy0 > ib3 + 1.0e-6)
                        {
                            continue;
                        }
                        candidateOuter.Add(new Segment2(op0, op1));
                    }
                    if (candidateOuter.Count > 0)
                    {
                        List<OutEdge> outEdges = new List<OutEdge>();
                        for (int index = 0; index < candidateOuter.Count; index++)
                        {
                            Point2D op0 = candidateOuter[index].P0;
                            Point2D op1 = candidateOuter[index].P1;
                            OutEdge edge = new OutEdge();
                            if (op0.X <= op1.X)
                            {
                                edge.X0 = op0.X;
                                edge.X1 = op1.X;
                            }
                            else
                            {
                                edge.X0 = op1.X;
                                edge.X1 = op0.X;
                            }
                            if (op0.Y <= op1.Y)
                            {
                                edge.Y0 = op0.Y;
                                edge.Y1 = op1.Y;
                            }
                            else
                            {
                                edge.Y0 = op1.Y;
                                edge.Y1 = op0.Y;
                            }
                            edge.P0 = op0;
                            edge.P1 = op1;
                            outEdges.Add(edge);
                        }
                        AlignCollection.StableSort(outEdges, delegate(OutEdge first, OutEdge second)
                        {
                            return first.X0.CompareTo(second.X0);
                        });
                        List<double> oeX0s = new List<double>();
                        List<double> oeX1Prefix = new List<double>();
                        bool hasRunning = false;
                        double runningX1 = 0.0;
                        for (int index = 0; index < outEdges.Count; index++)
                        {
                            OutEdge edge = outEdges[index];
                            oeX0s.Add(edge.X0);
                            if (!hasRunning || edge.X1 > runningX1)
                            {
                                runningX1 = edge.X1;
                                hasRunning = true;
                            }
                            oeX1Prefix.Add(runningX1);
                        }
                        for (int innerIndex = 0; innerIndex < innerCount; innerIndex++)
                        {
                            Point2D ip0 = innerPoints[innerIndex];
                            Point2D ip1 = innerPoints[(innerIndex + 1) % innerCount];
                            double ix0;
                            double ix1;
                            if (ip0.X <= ip1.X)
                            {
                                ix0 = ip0.X;
                                ix1 = ip1.X;
                            }
                            else
                            {
                                ix0 = ip1.X;
                                ix1 = ip0.X;
                            }
                            double iy0;
                            double iy1;
                            if (ip0.Y <= ip1.Y)
                            {
                                iy0 = ip0.Y;
                                iy1 = ip1.Y;
                            }
                            else
                            {
                                iy0 = ip1.Y;
                                iy1 = ip0.Y;
                            }
                            int highEdge = BisectRight(oeX0s, ix1 + 1.0e-6);
                            if (highEdge <= 0 ||
                                oeX1Prefix[highEdge - 1] < ix0 - 1.0e-6)
                            {
                                continue;
                            }
                            int lowEdge = BisectLeft(
                                oeX1Prefix, ix0 - 1.0e-6, 0, highEdge);
                            for (int edgeIndex = lowEdge; edgeIndex < highEdge; edgeIndex++)
                            {
                                OutEdge edge = outEdges[edgeIndex];
                                if (edge.X1 < ix0 - 1.0e-6 ||
                                    edge.Y1 < iy0 - 1.0e-6 ||
                                    edge.Y0 > iy1 + 1.0e-6)
                                {
                                    continue;
                                }
                                if (_seg_strictly_crosses(
                                    ip0, ip1, edge.P0, edge.P1, 1.0e-2))
                                {
                                    return false;
                                }
                            }
                        }
                    }
                    return true;
                }
                Point2D center = LabelsAndProbe.BBoxCenter(innerBox.Value);
                return PointInPolygon(center, outerPoints);
            }
            return true;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:457-475 (_point_segment_dist_sq)
        private static double _point_segment_dist_sq(Point2D point, Point2D start, Point2D end)
        {
            double px = point.X;
            double py = point.Y;
            double x1 = start.X;
            double y1 = start.Y;
            double x2 = end.X;
            double y2 = end.Y;
            double dx = x2 - x1;
            double dy = y2 - y1;
            double denom = dx * dx + dy * dy;
            if (denom == 0.0)
            {
                double ex = px - x1;
                double ey = py - y1;
                return ex * ex + ey * ey;
            }
            double ratio = ((px - x1) * dx + (py - y1) * dy) / denom;
            if (ratio < 0.0)
            {
                ratio = 0.0;
            }
            else if (ratio > 1.0)
            {
                ratio = 1.0;
            }
            double ex2 = px - (x1 + ratio * dx);
            double ey2 = py - (y1 + ratio * dy);
            return ex2 * ex2 + ey2 * ey2;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:478-537 (_min_points_to_segments_sq)
        private static double _min_points_to_segments_sq(
            IList<Point2D> points,
            IList<Segment2> segments,
            double bestSq)
        {
            int segmentCount = segments == null ? 0 : segments.Count;
            if (points == null || points.Count == 0 || segmentCount == 0)
            {
                return bestSq;
            }
            List<SegmentBoundsEntry> entries = new List<SegmentBoundsEntry>();
            for (int index = 0; index < segmentCount; index++)
            {
                Point2D p0 = segments[index].P0;
                Point2D p1 = segments[index].P1;
                double x0 = p0.X;
                double y0 = p0.Y;
                double x1 = p1.X;
                double y1 = p1.Y;
                SegmentBoundsEntry entry = new SegmentBoundsEntry();
                entry.SX0 = x0 < x1 ? x0 : x1;
                entry.SX1 = x0 < x1 ? x1 : x0;
                entry.SY0 = y0 < y1 ? y0 : y1;
                entry.SY1 = y0 < y1 ? y1 : y0;
                entry.P0 = p0;
                entry.P1 = p1;
                entries.Add(entry);
            }
            AlignCollection.StableSort(entries, delegate(
                SegmentBoundsEntry first,
                SegmentBoundsEntry second)
            {
                return first.SX0.CompareTo(second.SX0);
            });
            List<double> x0s = new List<double>();
            List<double> x1Prefix = new List<double>();
            double currentMax = double.NegativeInfinity;
            for (int index = 0; index < entries.Count; index++)
            {
                SegmentBoundsEntry entry = entries[index];
                x0s.Add(entry.SX0);
                if (entry.SX1 > currentMax)
                {
                    currentMax = entry.SX1;
                }
                x1Prefix.Add(currentMax);
            }
            double infinity = double.PositiveInfinity;
            double best = bestSq < infinity ? Math.Sqrt(bestSq) : infinity;
            for (int pointIndex = 0; pointIndex < points.Count; pointIndex++)
            {
                Point2D point = points[pointIndex];
                double px = point.X;
                double py = point.Y;
                if (best == infinity)
                {
                    int middle = BisectLeft(x0s, px);
                    if (middle < segmentCount)
                    {
                        SegmentBoundsEntry entry = entries[middle];
                        bestSq = _point_segment_dist_sq(point, entry.P0, entry.P1);
                        best = Math.Sqrt(bestSq);
                        if (best <= 1.0e-9)
                        {
                            return bestSq;
                        }
                    }
                    if (middle > 0)
                    {
                        SegmentBoundsEntry entry = entries[middle - 1];
                        double distanceSq = _point_segment_dist_sq(point, entry.P0, entry.P1);
                        if (distanceSq < bestSq)
                        {
                            bestSq = distanceSq;
                            best = Math.Sqrt(bestSq);
                            if (best <= 1.0e-9)
                            {
                                return bestSq;
                            }
                        }
                    }
                }
                double pad = best + 1.0e-12;
                int high = BisectRight(x0s, px + pad);
                if (high <= 0 || x1Prefix[high - 1] < px - pad)
                {
                    continue;
                }
                int low = BisectLeft(x1Prefix, px - pad, 0, high);
                for (int index = low; index < high; index++)
                {
                    SegmentBoundsEntry entry = entries[index];
                    if (entry.SX0 > px + pad)
                    {
                        break;
                    }
                    if (entry.SX1 < px - pad ||
                        entry.SY0 > py + pad ||
                        entry.SY1 < py - pad)
                    {
                        continue;
                    }
                    double distanceSq = _point_segment_dist_sq(point, entry.P0, entry.P1);
                    if (distanceSq < bestSq)
                    {
                        bestSq = distanceSq;
                        best = Math.Sqrt(bestSq);
                        pad = best + 1.0e-12;
                        if (best <= 1.0e-9)
                        {
                            return bestSq;
                        }
                    }
                }
            }
            return bestSq;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:540-585 (_min_poly_edge_distance)
        private static double MinCoordinate(IList<Point2D> points, bool useX)
        {
            double value = useX ? points[0].X : points[0].Y;
            for (int index = 1; index < points.Count; index++)
            {
                double current = useX ? points[index].X : points[index].Y;
                if (current < value)
                {
                    value = current;
                }
            }
            return value;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:540-585 (_min_poly_edge_distance)
        private static double MaxCoordinate(IList<Point2D> points, bool useX)
        {
            double value = useX ? points[0].X : points[0].Y;
            for (int index = 1; index < points.Count; index++)
            {
                double current = useX ? points[index].X : points[index].Y;
                if (current > value)
                {
                    value = current;
                }
            }
            return value;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:540-585 (_min_poly_edge_distance)
        private static double _min_poly_edge_distance(
            IList<Point2D> pointsA,
            IList<Point2D> pointsB,
            double? maxDist)
        {
            int countA = pointsA == null ? 0 : pointsA.Count;
            int countB = pointsB == null ? 0 : pointsB.Count;
            if (countA == 0 || countB == 0)
            {
                return double.PositiveInfinity;
            }
            IList<Point2D> filteredA;
            IList<Point2D> filteredB;
            List<Segment2> segmentsA = new List<Segment2>();
            List<Segment2> segmentsB = new List<Segment2>();
            if (maxDist.HasValue)
            {
                double distance = maxDist.Value;
                double ax0 = MinCoordinate(pointsA, true) - distance;
                double ay0 = MinCoordinate(pointsA, false) - distance;
                double ax1 = MaxCoordinate(pointsA, true) + distance;
                double ay1 = MaxCoordinate(pointsA, false) + distance;
                double bx0 = MinCoordinate(pointsB, true) - distance;
                double by0 = MinCoordinate(pointsB, false) - distance;
                double bx1 = MaxCoordinate(pointsB, true) + distance;
                double by1 = MaxCoordinate(pointsB, false) + distance;
                List<Point2D> listA = new List<Point2D>();
                for (int index = 0; index < countA; index++)
                {
                    Point2D point = pointsA[index];
                    if (bx0 <= point.X && point.X <= bx1 &&
                        by0 <= point.Y && point.Y <= by1)
                    {
                        listA.Add(point);
                    }
                }
                List<Point2D> listB = new List<Point2D>();
                for (int index = 0; index < countB; index++)
                {
                    Point2D point = pointsB[index];
                    if (ax0 <= point.X && point.X <= ax1 &&
                        ay0 <= point.Y && point.Y <= ay1)
                    {
                        listB.Add(point);
                    }
                }
                filteredA = listA;
                filteredB = listB;
                for (int index = 0; index < countA; index++)
                {
                    Point2D p0 = pointsA[index];
                    Point2D p1 = pointsA[(index + 1) % countA];
                    if (Math.Max(p0.X, p1.X) >= bx0 &&
                        Math.Min(p0.X, p1.X) <= bx1 &&
                        Math.Max(p0.Y, p1.Y) >= by0 &&
                        Math.Min(p0.Y, p1.Y) <= by1)
                    {
                        segmentsA.Add(new Segment2(p0, p1));
                    }
                }
                for (int index = 0; index < countB; index++)
                {
                    Point2D p0 = pointsB[index];
                    Point2D p1 = pointsB[(index + 1) % countB];
                    if (Math.Max(p0.X, p1.X) >= ax0 &&
                        Math.Min(p0.X, p1.X) <= ax1 &&
                        Math.Max(p0.Y, p1.Y) >= ay0 &&
                        Math.Min(p0.Y, p1.Y) <= ay1)
                    {
                        segmentsB.Add(new Segment2(p0, p1));
                    }
                }
            }
            else
            {
                filteredA = pointsA;
                filteredB = pointsB;
                for (int index = 0; index < countA; index++)
                {
                    segmentsA.Add(new Segment2(
                        pointsA[index],
                        pointsA[(index + 1) % countA]));
                }
                for (int index = 0; index < countB; index++)
                {
                    segmentsB.Add(new Segment2(
                        pointsB[index],
                        pointsB[(index + 1) % countB]));
                }
            }
            double bestSq = double.PositiveInfinity;
            bestSq = _min_points_to_segments_sq(filteredA, segmentsB, bestSq);
            if (bestSq <= 1.0e-18)
            {
                return Math.Sqrt(bestSq);
            }
            bestSq = _min_points_to_segments_sq(filteredB, segmentsA, bestSq);
            if (bestSq == double.PositiveInfinity)
            {
                return bestSq;
            }
            return Math.Sqrt(bestSq);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:588-597 (min_vertex_distance)
        public static double MinVertexDistance(
            ScanContour first,
            ScanContour second,
            Dictionary<string, List<Point2D>> vertices,
            double? maxDist)
        {
            List<Point2D> pointsA = _member_points(first, vertices);
            List<Point2D> pointsB = _member_points(second, vertices);
            if (pointsA.Count == 0 || pointsB.Count == 0)
            {
                BBox? boxA = LabelsAndProbe.BBoxOf(first);
                BBox? boxB = LabelsAndProbe.BBoxOf(second);
                if (!boxA.HasValue || !boxB.HasValue)
                {
                    return double.PositiveInfinity;
                }
                return BoxBoxDistance(boxA.Value, boxB.Value);
            }
            return _min_poly_edge_distance(pointsA, pointsB, maxDist);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:588-597 (min_vertex_distance)
        public static double MinVertexDistance(
            ScanContour first,
            ScanContour second,
            Dictionary<string, List<Point2D>> vertices)
        {
            return MinVertexDistance(first, second, vertices, null);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:600-620 (_convex_hull)
        private static double Cross(Point2D origin, Point2D first, Point2D second)
        {
            return (first.X - origin.X) * (second.Y - origin.Y) -
                (first.Y - origin.Y) * (second.X - origin.X);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:600-620 (_convex_hull)
        public static List<Point2D> ConvexHull(IList<Point2D> points)
        {
            List<Point2D> rounded = new List<Point2D>();
            Dictionary<Point2D, bool> seen = new Dictionary<Point2D, bool>();
            if (points != null)
            {
                for (int index = 0; index < points.Count; index++)
                {
                    Point2D point = new Point2D(
                        AlignMath.RoundToEven(points[index].X, 9),
                        AlignMath.RoundToEven(points[index].Y, 9));
                    if (!seen.ContainsKey(point))
                    {
                        seen[point] = true;
                        rounded.Add(point);
                    }
                }
            }
            AlignCollection.StableSort(rounded, delegate(Point2D first, Point2D second)
            {
                int compare = first.X.CompareTo(second.X);
                if (compare != 0)
                {
                    return compare;
                }
                return first.Y.CompareTo(second.Y);
            });
            if (rounded.Count <= 1)
            {
                return rounded;
            }
            List<Point2D> lower = new List<Point2D>();
            for (int index = 0; index < rounded.Count; index++)
            {
                Point2D point = rounded[index];
                while (lower.Count >= 2 &&
                    Cross(lower[lower.Count - 2], lower[lower.Count - 1], point) <= 0)
                {
                    lower.RemoveAt(lower.Count - 1);
                }
                lower.Add(point);
            }
            List<Point2D> upper = new List<Point2D>();
            for (int index = rounded.Count - 1; index >= 0; index--)
            {
                Point2D point = rounded[index];
                while (upper.Count >= 2 &&
                    Cross(upper[upper.Count - 2], upper[upper.Count - 1], point) <= 0)
                {
                    upper.RemoveAt(upper.Count - 1);
                }
                upper.Add(point);
            }
            List<Point2D> hull = new List<Point2D>();
            for (int index = 0; index < lower.Count - 1; index++)
            {
                hull.Add(lower[index]);
            }
            for (int index = 0; index < upper.Count - 1; index++)
            {
                hull.Add(upper[index]);
            }
            return hull;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:623-719 (minimum_area_rectangle)
        public static MinimumAreaRectangleResult MinimumAreaRectangle(IList<Point2D> points)
        {
            List<Point2D> hull = ConvexHull(points);
            int count = hull.Count;
            if (count < 3)
            {
                if (count == 0)
                {
                    return new MinimumAreaRectangleResult(0.0, 0.0, 0.0);
                }
                double minX = hull[0].X;
                double maxX = hull[0].X;
                double minY = hull[0].Y;
                double maxY = hull[0].Y;
                for (int index = 1; index < count; index++)
                {
                    if (hull[index].X < minX) minX = hull[index].X;
                    if (hull[index].X > maxX) maxX = hull[index].X;
                    if (hull[index].Y < minY) minY = hull[index].Y;
                    if (hull[index].Y > maxY) maxY = hull[index].Y;
                }
                double width = maxX - minX;
                double height = maxY - minY;
                double angle = width >= height ? 0.0 : Math.PI / 2.0;
                return new MinimumAreaRectangleResult(
                    angle,
                    Math.Max(width, height),
                    Math.Min(width, height));
            }

            double originX = hull[0].X;
            double originY = hull[0].Y;
            List<Point2D> shifted = new List<Point2D>();
            double minX2 = 0.0;
            double maxX2 = 0.0;
            double minY2 = 0.0;
            double maxY2 = 0.0;
            for (int index = 0; index < count; index++)
            {
                Point2D point = new Point2D(
                    hull[index].X - originX,
                    hull[index].Y - originY);
                shifted.Add(point);
                if (index == 0)
                {
                    minX2 = maxX2 = point.X;
                    minY2 = maxY2 = point.Y;
                }
                else
                {
                    if (point.X < minX2) minX2 = point.X;
                    if (point.X > maxX2) maxX2 = point.X;
                    if (point.Y < minY2) minY2 = point.Y;
                    if (point.Y > maxY2) maxY2 = point.Y;
                }
            }
            double span = Math.Max(maxX2 - minX2, maxY2 - minY2);
            double lengthTolerance = Math.Max(1.0e-15, 1.0e-12 * span);
            double dotTolerance = Math.Max(1.0e-15, 1.0e-12 * span);
            double areaTolerance = Math.Max(1.0e-18, 1.0e-9 * span * span);

            int rightIndex = 1 % count;
            int topIndex = 1 % count;
            int leftIndex = 1 % count;
            bool firstValid = true;
            bool hasBest = false;
            double bestArea = 0.0;
            double bestLongAngle = 0.0;
            double bestLongSide = 0.0;
            double bestShortSide = 0.0;

            for (int index = 0; index < count; index++)
            {
                Point2D p0 = shifted[index];
                Point2D p1 = shifted[(index + 1) % count];
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                double length = AlignMath.Hypot(dx, dy);
                if (length <= lengthTolerance)
                {
                    continue;
                }
                double ux = dx / length;
                double uy = dy / length;
                double vx = -uy;
                double vy = ux;

                double currentRight = shifted[rightIndex].X * ux + shifted[rightIndex].Y * uy;
                while (true)
                {
                    int next = (rightIndex + 1) % count;
                    double value = shifted[next].X * ux + shifted[next].Y * uy;
                    if (value > currentRight + dotTolerance)
                    {
                        rightIndex = next;
                        currentRight = value;
                    }
                    else
                    {
                        break;
                    }
                }

                if (firstValid)
                {
                    topIndex = rightIndex;
                }
                double currentTop = shifted[topIndex].X * vx + shifted[topIndex].Y * vy;
                while (true)
                {
                    int next = (topIndex + 1) % count;
                    double value = shifted[next].X * vx + shifted[next].Y * vy;
                    if (value > currentTop + dotTolerance)
                    {
                        topIndex = next;
                        currentTop = value;
                    }
                    else
                    {
                        break;
                    }
                }

                if (firstValid)
                {
                    leftIndex = topIndex;
                    firstValid = false;
                }
                double currentLeft = shifted[leftIndex].X * ux + shifted[leftIndex].Y * uy;
                while (true)
                {
                    int next = (leftIndex + 1) % count;
                    double value = shifted[next].X * ux + shifted[next].Y * uy;
                    if (value < currentLeft - dotTolerance)
                    {
                        leftIndex = next;
                        currentLeft = value;
                    }
                    else
                    {
                        break;
                    }
                }

                double baseV = p0.X * vx + p0.Y * vy;
                double width = currentRight - currentLeft;
                double height = currentTop - baseV;
                if (width < 0.0)
                {
                    width = 0.0;
                }
                if (height < 0.0)
                {
                    height = 0.0;
                }
                double area = width * height;
                if (!hasBest || area < bestArea - areaTolerance)
                {
                    double angle = AlignMath.PyMod(Math.Atan2(dy, dx), Math.PI);
                    double longAngle = width >= height
                        ? angle
                        : AlignMath.PyMod(angle + Math.PI / 2.0, Math.PI);
                    bestArea = area;
                    bestLongAngle = longAngle;
                    bestLongSide = Math.Max(width, height);
                    bestShortSide = Math.Min(width, height);
                    hasBest = true;
                }
            }
            if (!hasBest)
            {
                return new MinimumAreaRectangleResult(0.0, 0.0, 0.0);
            }
            return new MinimumAreaRectangleResult(
                bestLongAngle,
                bestLongSide,
                bestShortSide);
        }
    }
}
