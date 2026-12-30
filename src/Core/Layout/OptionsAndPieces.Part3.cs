using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class OptionsAndPieces
    {
        private static readonly double[] TILT_DIRECTIONS =
            new double[] { -1.0, 1.0 };

        // V2 Source: src/core/layout/options_and_pieces.py:461-466 (_rotated_size)
        public static BBox? _rotated_size(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double angle)
        {
            return DeviationAndRotation.RotatedBBox(
                members, vertices, center, angle);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:469-476 (_bend_score_at)
        public static double _bend_score_at(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double angle)
        {
            List<List<Point2D>> pointSets =
                SpatialAndGeometry.MemberPointSets(members, vertices);
            List<List<Point2D>> rotatedSets =
                new List<List<Point2D>>();
            for (int index = 0; index < pointSets.Count; index++)
            {
                List<Point2D> rotated = new List<Point2D>();
                for (int pointIndex = 0;
                    pointIndex < pointSets[index].Count;
                    pointIndex++)
                {
                    rotated.Add(DeviationAndRotation.RotatePoint(
                        pointSets[index][pointIndex], center, angle));
                }
                rotatedSets.Add(rotated);
            }
            return DeviationAndRotation.CurveBendScore(rotatedSets);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:479-556 (_tilted_fit)
        public static FitRotationResult _tilted_fit(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double baseAngle,
            double innerW,
            double innerH)
        {
            int maxDeg = innerW > innerH + EPS
                ? 89
                : (int)Math.Round(
                    TILT_LIMIT * 180.0 / Math.PI,
                    MidpointRounding.ToEven);
            FitRotationResult bestAnyFit;
            return _tilted_fit_range(
                members,
                vertices,
                center,
                baseAngle,
                innerW,
                innerH,
                1,
                maxDeg,
                false,
                out bestAnyFit);
        }

        private static FitRotationResult _tilted_fit_range(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double baseAngle,
            double innerW,
            double innerH,
            int minDeg,
            int maxDeg,
            bool requireLeftFacing,
            out FitRotationResult bestAnyFit)
        {
            List<RotationCheck> checkedValues =
                new List<RotationCheck>();
            bestAnyFit = null;
            for (int stepIndex = minDeg; stepIndex <= maxDeg; stepIndex++)
            {
                double offset = stepIndex * TILT_STEP;
                for (int directionIndex = 0;
                    directionIndex < TILT_DIRECTIONS.Length;
                    directionIndex++)
                {
                    double angle = baseAngle +
                        TILT_DIRECTIONS[directionIndex] * offset;
                    BBox? box = _rotated_size(
                        members, vertices, center, angle);
                    if (!box.HasValue)
                    {
                        continue;
                    }
                    Size2D size = _box_size(box.Value);
                    double width = size.Width;
                    double height = size.Height;
                    bool fits = width <= innerW + EPS &&
                        height <= innerH + EPS &&
                        width > EPS &&
                        height > EPS;
                    string reason = "倾斜 " +
                        Math.Round(
                            offset * 180.0 / Math.PI,
                            0,
                            MidpointRounding.ToEven)
                        .ToString("0", CultureInfo.InvariantCulture) +
                        "° 适配板高";
                    RotationCheck entry = new RotationCheck();
                    entry.Angle = angle;
                    entry.Reason = reason;
                    entry.Box = box.Value;
                    entry.Width = width;
                    entry.Height = height;
                    entry.Fits = fits;
                    checkedValues.Add(entry);
                    if (!fits)
                    {
                        continue;
                    }
                    double score = _bend_score_at(
                        members, vertices, center, angle);
                    entry.BendScore = score;
                    if (score > DeviationAndRotation.ARC_BEND_EPS)
                    {
                        double flippedAngle = angle + Math.PI;
                        BBox? flippedBox = _rotated_size(
                            members, vertices, center, flippedAngle);
                        if (flippedBox.HasValue)
                        {
                            Size2D flippedSize =
                                _box_size(flippedBox.Value);
                            double fw = flippedSize.Width;
                            double fh = flippedSize.Height;
                            if (fw <= innerW + EPS &&
                                fh <= innerH + EPS &&
                                fw > EPS &&
                                fh > EPS)
                            {
                                double fScore = _bend_score_at(
                                    members,
                                    vertices,
                                    center,
                                    flippedAngle);
                                if (fScore <=
                                    DeviationAndRotation.ARC_BEND_EPS)
                                {
                                    FitRotationResult flippedResult =
                                        new FitRotationResult();
                                    flippedResult.Angle = flippedAngle;
                                    flippedResult.Reason =
                                        "翻转180°后倾斜 " +
                                        Math.Round(
                                            offset * 180.0 / Math.PI,
                                            0,
                                            MidpointRounding.ToEven)
                                        .ToString(
                                            "0",
                                            CultureInfo.InvariantCulture) +
                                        "° 适配板高";
                                    flippedResult.Box = flippedBox;
                                    flippedResult.Width = fw;
                                    flippedResult.Height = fh;
                                    flippedResult.BendScore = fScore;
                                    flippedResult.Checked =
                                        checkedValues;
                                    return flippedResult;
                                }
                            }
                        }
                    }
                    FitRotationResult fitEntry =
                        new FitRotationResult();
                    fitEntry.Angle = angle;
                    fitEntry.Reason = reason;
                    fitEntry.Box = box;
                    fitEntry.Width = width;
                    fitEntry.Height = height;
                    fitEntry.BendScore = score;
                    fitEntry.Checked = checkedValues;
                    if (bestAnyFit == null)
                    {
                        bestAnyFit = fitEntry;
                    }
                    if (score >
                        DeviationAndRotation.ARC_BEND_EPS)
                    {
                        continue;
                    }
                    return fitEntry;
                }
            }
            if (!requireLeftFacing && bestAnyFit != null)
            {
                return bestAnyFit;
            }
            FitRotationResult none = new FitRotationResult();
            none.Angle = null;
            none.Reason = "最小倾角也无法在保持左凸时放入板材内区";
            none.Box = null;
            none.Width = 0.0;
            none.Height = 0.0;
            none.BendScore = 0.0;
            none.Checked = checkedValues;
            return none;
        }

        private static void AppendChecked(
            List<RotationCheck> target,
            List<RotationCheck> source)
        {
            if (source == null)
            {
                return;
            }
            for (int index = 0; index < source.Count; index++)
            {
                target.Add(source[index]);
            }
        }

        private static FitRotationResult TryFixedAngle(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            Point2D center,
            double angle,
            string reason,
            double innerW,
            double innerH,
            double? longAngle,
            double bendScore,
            Dictionary<string, bool> seen,
            List<RotationCheck> checkedValues)
        {
            double normalized = AlignMath.PyMod(
                angle + Math.PI,
                2.0 * Math.PI) - Math.PI;
            double keyValue = Math.Round(
                normalized, 9, MidpointRounding.ToEven);
            string key = keyValue.ToString(
                "R", CultureInfo.InvariantCulture);
            if (seen.ContainsKey(key))
            {
                return null;
            }
            seen[key] = true;
            BBox? box = _rotated_size(
                members, vertices, center, angle);
            if (!box.HasValue)
            {
                return null;
            }
            Size2D size = _box_size(box.Value);
            double width = size.Width;
            double height = size.Height;
            bool fits = width <= innerW + EPS &&
                height <= innerH + EPS &&
                width > EPS &&
                height > EPS;
            RotationCheck entry = new RotationCheck();
            entry.Angle = angle;
            entry.Reason = reason;
            entry.Box = box.Value;
            entry.Width = width;
            entry.Height = height;
            entry.Fits = fits;
            checkedValues.Add(entry);
            if (!fits)
            {
                return null;
            }
            FitRotationResult result = new FitRotationResult();
            result.Angle = angle;
            result.Reason = reason;
            result.Box = box;
            result.Width = width;
            result.Height = height;
            result.LongAngle = longAngle;
            result.BendScore = bendScore;
            result.Checked = checkedValues;
            return result;
        }

        private static FitRotationResult WrapTiltFitResult(
            FitRotationResult fit,
            double? longAngle,
            List<RotationCheck> checkedValues)
        {
            FitRotationResult result = new FitRotationResult();
            result.Angle = fit.Angle;
            result.Reason = fit.Reason;
            result.Box = fit.Box;
            result.Width = fit.Width;
            result.Height = fit.Height;
            result.LongAngle = longAngle;
            result.BendScore = fit.BendScore;
            result.Checked = new List<RotationCheck>(checkedValues);
            return result;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:559-633 (_fit_rotation)
        public static FitRotationResult _fit_rotation(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices,
            BBox componentBox,
            double innerW,
            double innerH)
        {
            Point2D center = _box_center(componentBox);
            double baseAngle = 0.0;
            double? longAngle = null;
            double bendScore = 0.0;
            try
            {
                LeftFacingRotationResult result =
                    DeviationAndRotation.LeftFacingRotation(
                        members, vertices);
                baseAngle = result.Angle;
                longAngle = result.LongAngle;
                bendScore = result.Score;
            }
            catch (ArgumentException)
            {
                baseAngle = 0.0;
                longAngle = null;
                bendScore = 0.0;
            }
            catch (InvalidOperationException)
            {
                baseAngle = 0.0;
                longAngle = null;
                bendScore = 0.0;
            }
            catch (ArithmeticException)
            {
                baseAngle = 0.0;
                longAngle = null;
                bendScore = 0.0;
            }
            catch (KeyNotFoundException)
            {
                baseAngle = 0.0;
                longAngle = null;
                bendScore = 0.0;
            }
            catch (IndexOutOfRangeException)
            {
                baseAngle = 0.0;
                longAngle = null;
                bendScore = 0.0;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>();
            List<RotationCheck> checkedValues =
                new List<RotationCheck>();

            // 顺位 1：竖直朝左放入即返回
            FitRotationResult vertical = TryFixedAngle(
                members,
                vertices,
                center,
                baseAngle,
                "竖直，长边垂直于 X 轴",
                innerW,
                innerH,
                longAngle,
                bendScore,
                seen,
                checkedValues);
            if (vertical != null)
            {
                return vertical;
            }

            // 顺位 2：1°~45° 倾斜保左凸优先
            int lowMaxDeg = (int)Math.Round(
                TILT_LIMIT * 180.0 / Math.PI,
                MidpointRounding.ToEven);
            FitRotationResult bestLowTiltAny;
            FitRotationResult tiltedLow = _tilted_fit_range(
                members,
                vertices,
                center,
                baseAngle,
                innerW,
                innerH,
                1,
                lowMaxDeg,
                true,
                out bestLowTiltAny);
            AppendChecked(checkedValues, tiltedLow.Checked);
            if (tiltedLow.Angle.HasValue)
            {
                return WrapTiltFitResult(
                    tiltedLow, longAngle, checkedValues);
            }

            // 顺位 3：顺时针旋转 90° 横放兜底（凸起统一朝上，不尝试逆时针 +90°）
            FitRotationResult cw90 = TryFixedAngle(
                members,
                vertices,
                center,
                baseAngle - Math.PI / 2.0,
                "顺时针旋转 90° 适配板宽（凸起朝上）",
                innerW,
                innerH,
                longAngle,
                bendScore,
                seen,
                checkedValues);
            if (cw90 != null)
            {
                return cw90;
            }

            // 顺位 4：宽大于高时，尝试 46°~89° 大角度倾斜兜底
            FitRotationResult bestHighTiltAny = null;
            if (innerW > innerH + EPS && lowMaxDeg < 89)
            {
                FitRotationResult tiltedHigh = _tilted_fit_range(
                    members,
                    vertices,
                    center,
                    baseAngle,
                    innerW,
                    innerH,
                    lowMaxDeg + 1,
                    89,
                    true,
                    out bestHighTiltAny);
                AppendChecked(checkedValues, tiltedHigh.Checked);
                if (tiltedHigh.Angle.HasValue)
                {
                    return WrapTiltFitResult(
                        tiltedHigh, longAngle, checkedValues);
                }
            }

            // 顺位 5：无左凸解时回退已记录的可放倾斜解
            if (bestLowTiltAny != null)
            {
                return WrapTiltFitResult(
                    bestLowTiltAny, longAngle, checkedValues);
            }
            if (bestHighTiltAny != null)
            {
                return WrapTiltFitResult(
                    bestHighTiltAny, longAngle, checkedValues);
            }

            FitRotationResult none = new FitRotationResult();
            none.Angle = null;
            none.Reason = "竖直、倾斜 1°~45°、顺时针旋转 90° 及大角度倾斜都放不进板材内区";
            none.Box = null;
            none.Width = 0.0;
            none.Height = 0.0;
            none.LongAngle = longAngle;
            none.BendScore = bendScore;
            none.Checked = checkedValues;
            return none;
        }

        private static Dictionary<string, bool> NormalizeHandleSet(
            IList<string> handles)
        {
            Dictionary<string, bool> result =
                new Dictionary<string, bool>();
            if (handles != null)
            {
                for (int index = 0; index < handles.Count; index++)
                {
                    string handle = (handles[index] ?? "")
                        .Trim().ToUpperInvariant();
                    if (handle.Length > 0)
                    {
                        result[handle] = true;
                    }
                }
            }
            return result;
        }

        private static List<string> SortedKeys(
            Dictionary<string, bool> values)
        {
            List<string> result = new List<string>();
            foreach (string key in values.Keys)
            {
                result.Add(key);
            }
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:602-744 (collect_selected_pieces)
        public static LayoutCollected collect_selected_pieces(
            IList<AlignGroup> groups,
            IList<string> selectedHandles,
            Dictionary<string, List<Point2D>> vertices,
            double? innerW,
            double? innerH,
            double defaultLabelHeight,
            object features)
        {
            double effectiveInnerW = innerW.HasValue
                ? innerW.Value
                : BOARD_W - LEFT_MARGIN - RIGHT_MARGIN;
            double effectiveInnerH = innerH.HasValue
                ? innerH.Value
                : BOARD_H - BOTTOM_MARGIN - TOP_MARGIN;
            Dictionary<string, bool> selected =
                NormalizeHandleSet(selectedHandles);
            Dictionary<string, bool> covered =
                new Dictionary<string, bool>();
            LayoutCollected collected = new LayoutCollected();
            if (groups != null)
            {
                for (int groupIndex = 0;
                    groupIndex < groups.Count;
                    groupIndex++)
                {
                    AlignGroup group = groups[groupIndex];
                    List<GroupComponent> components =
                        DeviationAndRotation.SplitGroupComponents(
                            group, vertices);
                    for (int componentIndex = 0;
                        componentIndex < components.Count;
                        componentIndex++)
                    {
                        GroupComponent component =
                            components[componentIndex];
                        Dictionary<string, bool> handles =
                            new Dictionary<string, bool>();
                        for (int memberIndex = 0;
                            memberIndex < component.Members.Count;
                            memberIndex++)
                        {
                            string handle = (component.Members[memberIndex].Handle ?? "")
                                .Trim().ToUpperInvariant();
                            handles[handle] = true;
                        }
                        Dictionary<string, bool> hits =
                            new Dictionary<string, bool>();
                        foreach (string handle in handles.Keys)
                        {
                            if (selected.ContainsKey(handle))
                            {
                                hits[handle] = true;
                            }
                        }
                        if (hits.Count == 0)
                        {
                            continue;
                        }
                        foreach (string handle in hits.Keys)
                        {
                            covered[handle] = true;
                        }
                        List<ScanContour> members =
                            new List<ScanContour>();
                        for (int memberIndex = 0;
                            memberIndex < component.Members.Count;
                            memberIndex++)
                        {
                            members.Add(component.Members[memberIndex]);
                        }
                        BBox? componentBox = component.BBox;
                        if (!componentBox.HasValue)
                        {
                            List<BBox?> memberBoxes =
                                new List<BBox?>();
                            for (int memberIndex = 0;
                                memberIndex < members.Count;
                                memberIndex++)
                            {
                                memberBoxes.Add(
                                    LabelsAndProbe.BBoxOf(
                                        members[memberIndex]));
                            }
                            componentBox =
                                LabelsAndProbe.BBoxUnion(memberBoxes);
                        }
                        if (!componentBox.HasValue)
                        {
                            LayoutRejection rejection =
                                new LayoutRejection();
                            rejection.Label = group.Label;
                            rejection.Reason = "切件没有有效包围盒";
                            rejection.Handles = SortedKeys(hits);
                            collected.Rejected.Add(rejection);
                            continue;
                        }
                        ScanText labelText = group.Text;
                        ScanTextPart2 syntheticText =
                            labelText as ScanTextPart2;
                        if (labelText == null ||
                            ((labelText.Handle ?? "").Trim().Length == 0 &&
                             (syntheticText == null ||
                              !syntheticText.Synthetic)))
                        {
                            LayoutRejection rejection =
                                new LayoutRejection();
                            rejection.Label = group.Label;
                            rejection.Reason =
                                "选中切件没有可复制的编号";
                            rejection.Handles = SortedKeys(hits);
                            collected.Rejected.Add(rejection);
                            continue;
                        }
                        FitRotationResult fit = _fit_rotation(
                            members,
                            vertices,
                            componentBox.Value,
                            effectiveInnerW,
                            effectiveInnerH);
                        LabelMetrics labelMetrics = _label_metrics(
                            group,
                            defaultLabelHeight,
                            null);
                        if (!fit.Angle.HasValue)
                        {
                            double width0;
                            double height0;
                            if (fit.Checked != null &&
                                fit.Checked.Count > 0)
                            {
                                width0 = fit.Checked[0].Width;
                                height0 = fit.Checked[0].Height;
                            }
                            else
                            {
                                width0 = Math.Max(
                                    0.0,
                                    componentBox.Value.X1 -
                                    componentBox.Value.X0);
                                height0 = Math.Max(
                                    0.0,
                                    componentBox.Value.Y1 -
                                    componentBox.Value.Y0);
                            }
                            LayoutRejection rejection =
                                new LayoutRejection();
                            rejection.Label = group.Label;
                            rejection.Reason =
                                "尺寸超出板材内区，无法排入";
                            rejection.Handles = SortedKeys(hits);
                            rejection.Members = members;
                            rejection.ComponentBox =
                                componentBox.Value;
                            rejection.Size =
                                new Size2D(width0, height0);
                            rejection.InnerSize = new Size2D(
                                effectiveInnerW,
                                effectiveInnerH);
                            rejection.Oversized = true;
                            rejection.Details.Add(
                                "图形 " +
                                width0.ToString(
                                    "0.0",
                                    CultureInfo.InvariantCulture) +
                                "×" +
                                height0.ToString(
                                    "0.0",
                                    CultureInfo.InvariantCulture) +
                                " mm，超过当前板材内区 " +
                                effectiveInnerW.ToString(
                                    "0",
                                    CultureInfo.InvariantCulture) +
                                "×" +
                                effectiveInnerH.ToString(
                                    "0",
                                    CultureInfo.InvariantCulture) +
                                " mm");
                            collected.Rejected.Add(rejection);
                            continue;
                        }
                        double width = fit.Width;
                        double height = fit.Height;
                        double labelHeight = labelMetrics.Height;
                        double labelWidth = labelMetrics.Width;
                        double slotW = width;
                        double slotH = height;
                        if (labelWidth > effectiveInnerW + EPS)
                        {
                            double scale = Math.Max(
                                0.05,
                                (effectiveInnerW * 0.90) /
                                Math.Max(labelWidth, 1.0));
                            labelWidth *= scale;
                            labelHeight = Math.Max(
                                8.0,
                                labelHeight * scale);
                        }
                        if (slotW > effectiveInnerW + EPS ||
                            slotH > effectiveInnerH + EPS)
                        {
                            LayoutRejection rejection =
                                new LayoutRejection();
                            rejection.Label = group.Label;
                            rejection.Reason =
                                "尺寸超出板材内区，无法排入";
                            rejection.Handles = SortedKeys(hits);
                            rejection.Members = members;
                            rejection.ComponentBox =
                                componentBox.Value;
                            rejection.Size =
                                new Size2D(width, height);
                            rejection.InnerSize = new Size2D(
                                effectiveInnerW,
                                effectiveInnerH);
                            rejection.Oversized = true;
                            rejection.Details.Add(
                                "图形 " +
                                width.ToString(
                                    "0.0",
                                    CultureInfo.InvariantCulture) +
                                "×" +
                                height.ToString(
                                    "0.0",
                                    CultureInfo.InvariantCulture) +
                                " mm，超过当前板材内区 " +
                                effectiveInnerW.ToString(
                                    "0",
                                    CultureInfo.InvariantCulture) +
                                "×" +
                                effectiveInnerH.ToString(
                                    "0",
                                    CultureInfo.InvariantCulture) +
                                " mm");
                            collected.Rejected.Add(rejection);
                            continue;
                        }
                        Point2D rotatedCenter =
                            _box_center(fit.Box.Value);
                        LayoutPiece piece = new LayoutPiecePart2();
                        piece.Group = group;
                        piece.Label = _recover_pian_label(
                            group, features);
                        piece.Members = members;
                        piece.ComponentIndex = componentIndex;
                        piece.ComponentCount = components.Count;
                        piece.ComponentBox = componentBox.Value;
                        piece.SourceLeft = componentBox.Value.X0;
                        piece.SourceTop = componentBox.Value.Y1;
                        piece.RotationPoint =
                            _box_center(componentBox.Value);
                        piece.RotationAngle = fit.Angle.Value;
                        piece.RotationAngleDeg =
                            fit.Angle.Value * 180.0 / Math.PI;
                        piece.RotationReason = fit.Reason;
                        piece.RotatedBBox = fit.Box.Value;
                        piece.RotatedCenter = rotatedCenter;
                        piece.Width = width;
                        piece.Height = height;
                        piece.LabelWidth = labelWidth;
                        piece.LabelHeight = labelHeight;
                        piece.SlotWidth = slotW;
                        piece.SlotHeight = slotH;
                        piece.ArcBendBefore = fit.BendScore;
                        piece.SelectedHandles = SortedKeys(hits);
                        collected.Pieces.Add(piece);
                    }
                }
            }
            Dictionary<string, bool> missing =
                new Dictionary<string, bool>();
            foreach (string handle in selected.Keys)
            {
                if (!covered.ContainsKey(handle))
                {
                    missing[handle] = true;
                }
            }
            collected.SelectedTotal = selected.Count;
            collected.CoveredHandles = SortedKeys(covered);
            collected.MissingHandles = SortedKeys(missing);
            return collected;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:602-744 (collect_selected_pieces defaults)
        public static LayoutCollected collect_selected_pieces(
            IList<AlignGroup> groups,
            IList<string> selectedHandles,
            Dictionary<string, List<Point2D>> vertices)
        {
            return collect_selected_pieces(
                groups,
                selectedHandles,
                vertices,
                null,
                null,
                DEFAULT_LABEL_HEIGHT,
                null);
        }
    }
}
