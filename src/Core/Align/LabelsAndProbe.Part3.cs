using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    public static partial class LabelsAndProbe
    {
        // V2 Source: src/core/align/labels_and_probe.py:780-791 (_is_valid_box)
        private static bool _is_valid_box(BBox? box, double coordinateLimit)
        {
            if (!box.HasValue)
            {
                return false;
            }
            double[] values = new double[] {
                box.Value.X0, box.Value.Y0, box.Value.X1, box.Value.Y1
            };
            for (int index = 0; index < values.Length; index++)
            {
                double value = values[index];
                if (double.IsNaN(value) || double.IsInfinity(value) ||
                    Math.Abs(value) >= coordinateLimit)
                {
                    return false;
                }
            }
            return box.Value.X1 >= box.Value.X0 - 1.0e-6 &&
                box.Value.Y1 >= box.Value.Y0 - 1.0e-6;
        }

        // V2 Source: src/core/align/labels_and_probe.py:794-825 (robust_anchor_box)
        public static BBox? RobustAnchorBox(IList<BBox?> boxes, double outlierMinDist)
        {
            List<BBox> valid = new List<BBox>();
            if (boxes != null)
            {
                for (int index = 0; index < boxes.Count; index++)
                {
                    if (_is_valid_box(boxes[index], 1.0e9))
                    {
                        valid.Add(boxes[index].Value);
                    }
                }
            }
            if (valid.Count == 0)
            {
                return BBoxUnion(boxes);
            }
            if (valid.Count >= 4)
            {
                List<double> centersX = new List<double>();
                List<double> centersY = new List<double>();
                for (int index = 0; index < valid.Count; index++)
                {
                    centersX.Add((valid[index].X0 + valid[index].X1) * 0.5);
                    centersY.Add((valid[index].Y0 + valid[index].Y1) * 0.5);
                }
                centersX.Sort();
                centersY.Sort();
                int count = valid.Count;
                double medianX = centersX[count / 2];
                double medianY = centersY[count / 2];
                double iqrX = centersX[(3 * count) / 4] - centersX[count / 4];
                double iqrY = centersY[(3 * count) / 4] - centersY[count / 4];
                double reachX = Math.Max(iqrX * 6.0, outlierMinDist);
                double reachY = Math.Max(iqrY * 6.0, outlierMinDist);
                List<BBox?> inliers = new List<BBox?>();
                for (int index = 0; index < valid.Count; index++)
                {
                    double centerX = (valid[index].X0 + valid[index].X1) * 0.5;
                    double centerY = (valid[index].Y0 + valid[index].Y1) * 0.5;
                    if (Math.Abs(centerX - medianX) <= reachX &&
                        Math.Abs(centerY - medianY) <= reachY)
                    {
                        inliers.Add(valid[index]);
                    }
                }
                if (inliers.Count >= Math.Max(3, (int)Math.Ceiling(count * 0.75)))
                {
                    return BBoxUnion(inliers);
                }
            }
            List<BBox?> validNullable = new List<BBox?>();
            for (int index = 0; index < valid.Count; index++)
            {
                validNullable.Add(valid[index]);
            }
            return BBoxUnion(validNullable);
        }

        // V2 Source: src/core/align/labels_and_probe.py:794-825 (robust_anchor_box)
        public static BBox? RobustAnchorBox(IList<BBox?> boxes)
        {
            return RobustAnchorBox(boxes, 50000.0);
        }

        // V2 Source: src/core/align/labels_and_probe.py:828-842 (_group_anchor_boxes)
        public static List<BBox?> GroupAnchorBoxes(IList<AlignGroup> groups)
        {
            List<BBox?> boxes = new List<BBox?>();
            if (groups == null)
            {
                return boxes;
            }
            for (int index = 0; index < groups.Count; index++)
            {
                AlignGroup group = groups[index];
                if (group == null)
                {
                    continue;
                }
                if (group.Members != null)
                {
                    for (int memberIndex = 0; memberIndex < group.Members.Count; memberIndex++)
                    {
                        BBox? box = BBoxOf(group.Members[memberIndex]);
                        if (box.HasValue)
                        {
                            boxes.Add(box);
                        }
                    }
                }
                if (group.Text != null)
                {
                    BBox? textBox = _text_visual_bbox(group.Text);
                    if (textBox.HasValue)
                    {
                        boxes.Add(textBox);
                    }
                }
            }
            return boxes;
        }

        // V2 Source: src/core/align/labels_and_probe.py:845-846 (bbox_center)
        public static Point2D BBoxCenter(BBox box)
        {
            return new Point2D(
                (box.X0 + box.X1) / 2.0,
                (box.Y0 + box.Y1) / 2.0);
        }

        // V2 Source: src/core/align/labels_and_probe.py:849-850 (bbox_size)
        public static Size2D BBoxSize(BBox box)
        {
            return new Size2D(box.X1 - box.X0, box.Y1 - box.Y0);
        }

        // V2 Source: src/core/align/labels_and_probe.py:853-857 (shape_style)
        public static ShapeStyle ShapeStyle(AlignRow shape)
        {
            if (shape == null)
            {
                return new ShapeStyle(null, null, null);
            }
            return new ShapeStyle(shape.EType, shape.Layer, shape.Color);
        }

        // V2 Source: src/core/align/labels_and_probe.py:762-765 (bbox_of)
        public static BBox? BBoxOf(AlignRow row)
        {
            if (row == null || !row.LL.HasValue || !row.UR.HasValue)
            {
                return null;
            }
            return new BBox(
                row.LL.Value.X,
                row.LL.Value.Y,
                row.UR.Value.X,
                row.UR.Value.Y);
        }

        // V2 Source: src/core/align/labels_and_probe.py:768-776 (bbox_union)
        public static BBox? BBoxUnion(IEnumerable<BBox?> boxes)
        {
            if (boxes == null)
            {
                return null;
            }
            bool found = false;
            double x0 = 0.0;
            double y0 = 0.0;
            double x1 = 0.0;
            double y1 = 0.0;
            foreach (BBox? candidate in boxes)
            {
                if (!candidate.HasValue)
                {
                    continue;
                }
                BBox box = candidate.Value;
                if (!found)
                {
                    x0 = box.X0;
                    y0 = box.Y0;
                    x1 = box.X1;
                    y1 = box.Y1;
                    found = true;
                }
                else
                {
                    if (box.X0 < x0) x0 = box.X0;
                    if (box.Y0 < y0) y0 = box.Y0;
                    if (box.X1 > x1) x1 = box.X1;
                    if (box.Y1 > y1) y1 = box.Y1;
                }
            }
            return found ? (BBox?)new BBox(x0, y0, x1, y1) : null;
        }
    }
}
