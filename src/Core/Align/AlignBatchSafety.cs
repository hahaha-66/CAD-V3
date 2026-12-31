using System;
using System.Collections.Generic;

namespace PureCS.Core.Align
{
    /// <summary>
    /// Pure geometry and handle/label helpers keeping Task04Align batch-safe when
    /// run repeatedly against a non-empty horizontal-align output layer.
    /// Zero AutoCAD dependency; C# 2.0 compatible.
    /// </summary>
    public static class AlignBatchSafety
    {
        public static Dictionary<string, bool> FilterNewLayerHandles(
            IList<string> actualLayerHandles,
            IDictionary<string, bool> preExistingHandles)
        {
            Dictionary<string, bool> result =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (actualLayerHandles == null)
            {
                return result;
            }
            Dictionary<string, bool> normPre = null;
            if (preExistingHandles != null && preExistingHandles.Count > 0)
            {
                normPre = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, bool> kv in preExistingHandles)
                {
                    string nk = (kv.Key ?? "").Trim().ToUpperInvariant();
                    if (nk.Length > 0)
                    {
                        normPre[nk] = true;
                    }
                }
            }
            for (int index = 0; index < actualLayerHandles.Count; index++)
            {
                string raw = actualLayerHandles[index];
                string norm = (raw ?? "").Trim().ToUpperInvariant();
                if (norm.Length == 0)
                {
                    continue;
                }
                if (normPre != null && normPre.ContainsKey(norm))
                {
                    continue;
                }
                result[norm] = true;
            }
            return result;
        }

        public static List<string> CollectExistingLabels(
            ScanData scan,
            IList<AlignGroup> groups,
            AlignOptions options)
        {
            List<string> existingLabels = new List<string>();
            Dictionary<string, bool> seenUpper =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (scan != null && scan.Texts != null)
            {
                for (int index = 0; index < scan.Texts.Count; index++)
                {
                    AddUniqueLabel(
                        existingLabels,
                        seenUpper,
                        LabelsAndProbe.RowLabel(scan.Texts[index]));
                }
            }
            if (groups != null)
            {
                for (int index = 0; index < groups.Count; index++)
                {
                    AlignGroup group = groups[index];
                    if (group != null)
                    {
                        AddUniqueLabel(existingLabels, seenUpper, group.Label);
                    }
                }
            }
            if (options != null && options.ExtraExistingLabels != null)
            {
                for (int index = 0; index < options.ExtraExistingLabels.Count; index++)
                {
                    string cleaned = LabelsAndProbe.CleanLabel(
                        options.ExtraExistingLabels[index]);
                    AddUniqueLabel(existingLabels, seenUpper, cleaned);
                }
            }
            return existingLabels;
        }

        public static BBox? ComputePlannedLayoutBox(AlignLayout layout)
        {
            if (layout == null || layout.Items == null || layout.Items.Count == 0)
            {
                return null;
            }
            bool hasAny = false;
            double x0 = 0.0;
            double y0 = 0.0;
            double x1 = 0.0;
            double y1 = 0.0;
            for (int index = 0; index < layout.Items.Count; index++)
            {
                AlignLayoutItem item = layout.Items[index];
                if (item == null || !item.ShapeTarget.HasValue)
                {
                    continue;
                }
                BBox box = item.ShapeTarget.Value;
                if (!hasAny)
                {
                    x0 = box.X0;
                    y0 = box.Y0;
                    x1 = box.X1;
                    y1 = box.Y1;
                    hasAny = true;
                }
                else
                {
                    if (box.X0 < x0) { x0 = box.X0; }
                    if (box.Y0 < y0) { y0 = box.Y0; }
                    if (box.X1 > x1) { x1 = box.X1; }
                    if (box.Y1 > y1) { y1 = box.Y1; }
                }
            }
            if (!hasAny)
            {
                return null;
            }
            double labelReserve = Math.Max(layout.LabelTextHeight, 50.0) * 1.3;
            double labelBottom = layout.LabelLineY - labelReserve;
            if (IsSafeFinite(layout.LabelLineY) && labelBottom < y0)
            {
                y0 = labelBottom;
            }
            if (IsSafeFinite(layout.DestY))
            {
                if (layout.DestY < y0) { y0 = layout.DestY; }
                if (layout.DestY > y1) { y1 = layout.DestY; }
            }
            return new BBox(x0, y0, x1, y1);
        }

        public static double ComputeAvoidanceShiftY(
            BBox? existingAlignBox,
            AlignLayout layout,
            double safetyMargin)
        {
            if (!existingAlignBox.HasValue || layout == null)
            {
                return 0.0;
            }
            BBox? plannedBox = ComputePlannedLayoutBox(layout);
            if (!plannedBox.HasValue)
            {
                return 0.0;
            }
            double defaultMargin = layout.LabelGap > 0.0 ? layout.LabelGap : 180.0;
            double margin = safetyMargin > 0.0
                ? safetyMargin
                : Math.Max(150.0, defaultMargin);
            if (!LayoutAndValidate.BoxesIntersect(
                plannedBox, existingAlignBox, margin * 0.5))
            {
                return 0.0;
            }
            double targetTop = existingAlignBox.Value.Y0 - margin;
            double deltaY = targetTop - plannedBox.Value.Y1;
            if (deltaY >= 0.0)
            {
                return 0.0;
            }
            return deltaY;
        }

        public static void ShiftLayoutVertically(
            AlignLayout layout,
            double deltaY)
        {
            if (layout == null || Math.Abs(deltaY) <= 1.0e-9)
            {
                return;
            }
            layout.DestY += deltaY;
            layout.LabelLineY += deltaY;
            if (IsSafeFinite(layout.FinalBottom))
            {
                layout.FinalBottom += deltaY;
            }
            if (layout.Items == null)
            {
                return;
            }
            for (int index = 0; index < layout.Items.Count; index++)
            {
                AlignLayoutItem item = layout.Items[index];
                if (item == null)
                {
                    continue;
                }
                if (item.ShapeDy.HasValue)
                {
                    item.ShapeDy = item.ShapeDy.Value + deltaY;
                }
                if (item.ShapeTarget.HasValue)
                {
                    BBox b = item.ShapeTarget.Value;
                    item.ShapeTarget = new BBox(b.X0, b.Y0 + deltaY, b.X1, b.Y1 + deltaY);
                }
                if (item.LabelTarget.HasValue)
                {
                    Point2D p = item.LabelTarget.Value;
                    item.LabelTarget = new Point2D(p.X, p.Y + deltaY);
                }
                if (item.OrigLabelTarget.HasValue)
                {
                    Point2D op = item.OrigLabelTarget.Value;
                    item.OrigLabelTarget = new Point2D(op.X, op.Y + deltaY);
                }
            }
        }

        private static void AddUniqueLabel(
            List<string> target,
            Dictionary<string, bool> seenUpper,
            string label)
        {
            if (string.IsNullOrEmpty(label))
            {
                return;
            }
            if (seenUpper.ContainsKey(label))
            {
                return;
            }
            seenUpper[label] = true;
            target.Add(label);
        }

        private static bool IsSafeFinite(double value)
        {
            return !double.IsNaN(value) &&
                !double.IsInfinity(value) &&
                value > -1.0e100 &&
                value < 1.0e100;
        }
    }
}
