using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task04Align
    {
        private sealed class DqVerifyLabelBox
        {
            public AlignLayoutItem Item;
            public BBox Box;
            public BBox VisibleBox;

            // V2 Source: src/align_cad_verify.py:221-274
            public DqVerifyLabelBox()
            {
            }
        }

        // V2 Source: src/align_cad_verify.py:24-343 (verify_plan)
        private static DqVerifyResult VerifyPlan(
            ScanData scan,
            AlignPlan plan,
            DqApplyResult applyResult,
            string alignLayerText)
        {
            return VerifyPlan(
                scan, plan, applyResult, alignLayerText, null);
        }

        private static DqVerifyResult VerifyPlan(
            ScanData scan,
            AlignPlan plan,
            DqApplyResult applyResult,
            string alignLayerText,
            IDictionary<string, bool> preExistingAlignHandles)
        {
            DqVerifyResult verify = new DqVerifyResult();
            if (scan == null || plan == null ||
                plan.Layout == null)
            {
                verify.Problems.Add(
                    "Verification input is incomplete.");
                return verify;
            }
            string alignLayer = NormalizeLayerName(
                alignLayerText,
                plan.AlignLayer);
            if (alignLayer.Length == 0)
            {
                alignLayer = Defaults.ALIGN_DEFAULT_LAYER;
            }
            string alignLayerUp =
                alignLayer.ToUpperInvariant();
            Dictionary<string, ScanContour> contours =
                BuildContourMap(scan.Contours);
            Dictionary<string, ScanText> texts =
                BuildTextMap(scan.Texts);
            Dictionary<int, DqApplyItemResult> applyItems =
                BuildApplyItemMap(applyResult);
            Dictionary<string, bool> expectedShapeHandles =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> expectedLabelHandles =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> sourceLabelHandles =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            Dictionary<int, BBox> alignedBoxes =
                new Dictionary<int, BBox>();
            Dictionary<int, bool> deformedByOrder =
                new Dictionary<int, bool>();
            List<DqVerifyLabelBox> actualLabelBoxes =
                new List<DqVerifyLabelBox>();
            double? previousRight = null;
            double labelGap =
                plan.Layout.LabelGap >= 0.0
                    ? plan.Layout.LabelGap : 180.0;

            for (int itemIndex = 0;
                itemIndex < plan.Layout.Items.Count; itemIndex++)
            {
                AlignLayoutItem item =
                    plan.Layout.Items[itemIndex];
                DqApplyItemResult applyItem;
                applyItems.TryGetValue(
                    item.Order, out applyItem);
                PrepareCopyHandles(item, applyItem);
                List<string> copyHandles =
                    item.CopyHandles ?? new List<string>();
                if (copyHandles.Count != item.Members.Count)
                {
                    verify.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} copy contour count mismatch " +
                        "(expected {1}, actual {2}).",
                        item.Label ?? "",
                        item.Members.Count,
                        copyHandles.Count));
                }

                List<CopyHandleMatch> matches =
                    DeviationAndRotation.MatchCopyHandles(
                        item, contours, scan.VerticesMap);
                Dictionary<string, CopyHandleMatch>
                    matchByHandle =
                        new Dictionary<string, CopyHandleMatch>(
                            StringComparer.OrdinalIgnoreCase);
                List<string> itemDeformedHandles =
                    new List<string>();
                for (int matchIndex = 0;
                    matchIndex < matches.Count; matchIndex++)
                {
                    CopyHandleMatch match = matches[matchIndex];
                    string copyHandle = (match.CopyHandle ?? "")
                        .Trim().ToUpperInvariant();
                    if (copyHandle.Length == 0 ||
                        matchByHandle.ContainsKey(copyHandle))
                    {
                        continue;
                    }
                    matchByHandle[copyHandle] = match;
                    if (match.Deviation == null ||
                        !match.Deviation.Deformed)
                    {
                        continue;
                    }
                    itemDeformedHandles.Add(copyHandle);
                    verify.DeformedHandles.Add(copyHandle);
                    DqDeformedDetail detail =
                        BuildDeformedDetail(
                            item, match, copyHandle);
                    verify.DeformedDetails.Add(detail);
                }
                if (matches.Count != item.Members.Count)
                {
                    verify.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} copy geometry matching is " +
                        "incomplete (expected {1}, actual {2}).",
                        item.Label ?? "",
                        item.Members.Count,
                        matches.Count));
                }
                deformedByOrder[item.Order] =
                    itemDeformedHandles.Count > 0;

                List<BBox> actualBoxes = new List<BBox>();
                for (int copyIndex = 0;
                    copyIndex < copyHandles.Count; copyIndex++)
                {
                    string handle = copyHandles[copyIndex];
                    ScanContour actual;
                    if (!contours.TryGetValue(
                        NormalizeHandle(handle), out actual))
                    {
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} copy contour is missing: {1}",
                            item.Label ?? "",
                            handle ?? ""));
                        continue;
                    }
                    verify.CheckedShapes++;
                    expectedShapeHandles[
                        NormalizeHandle(actual.Handle)] = true;
                    if (!LayerEquals(
                        actual.Layer, alignLayerUp))
                    {
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} copy contour is not on layer '{1}': {2}",
                            item.Label ?? "",
                            alignLayer,
                            actual.Handle ?? ""));
                    }
                    CopyHandleMatch matched;
                    matchByHandle.TryGetValue(
                        NormalizeHandle(actual.Handle),
                        out matched);
                    bool isDeformed =
                        matched != null &&
                        matched.Deviation != null &&
                        matched.Deviation.Deformed;
                    int rawColor = IntOr(
                        actual.Color, -1);
                    int visibleColor =
                        LabelsAndProbe.EffectiveColor(actual);
                    if (isDeformed)
                    {
                        if (rawColor == 1 &&
                            visibleColor == 1)
                        {
                            verify.CheckedRedShapes++;
                        }
                        else if (rawColor == 7 &&
                            visibleColor == 7)
                        {
                            verify.CheckedWhiteShapes++;
                        }
                        else
                        {
                            verify.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} deformed copy has an invalid " +
                                "color (must be white or red): {1}",
                                item.Label ?? "",
                                actual.Handle ?? ""));
                        }
                    }
                    else if (rawColor != 7 ||
                        visibleColor != 7)
                    {
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} aligned copy is not white: {1}",
                            item.Label ?? "",
                            actual.Handle ?? ""));
                    }
                    else
                    {
                        verify.CheckedWhiteShapes++;
                    }
                    BBox? actualBox =
                        LabelsAndProbe.BBoxOf(actual);
                    if (actualBox.HasValue)
                    {
                        actualBoxes.Add(actualBox.Value);
                    }
                }

                for (int memberIndex = 0;
                    memberIndex < item.Members.Count; memberIndex++)
                {
                    ScanContour member =
                        item.Members[memberIndex];
                    string memberHandle = NormalizeHandle(
                        member.Handle);
                    ScanContour original;
                    if (!contours.TryGetValue(
                        memberHandle, out original))
                    {
                        verify.Problems.Add(
                            "Original contour was removed: " +
                            (member.Handle ?? ""));
                        continue;
                    }
                    if (LayerEquals(
                        original.Layer, alignLayerUp))
                    {
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "Original contour was moved onto " +
                            "layer '{0}': {1}",
                            alignLayer,
                            original.Handle ?? ""));
                    }
                    if (IntOr(original.Color, -1) !=
                        IntOr(member.Color, -2))
                    {
                        verify.Problems.Add(
                            "Original contour color changed: " +
                            (member.Handle ?? ""));
                    }
                    BBox? originalBox =
                        LabelsAndProbe.BBoxOf(original);
                    BBox? expectedBox =
                        LabelsAndProbe.BBoxOf(member);
                    if (originalBox.HasValue &&
                        expectedBox.HasValue &&
                        BoxesDifferBy(
                            originalBox.Value,
                            expectedBox.Value,
                            1.0))
                    {
                        verify.Problems.Add(
                            "Original contour position changed: " +
                            (member.Handle ?? ""));
                    }
                }

                BBox? actualUnion =
                    UnionNullableBoxes(actualBoxes);
                if (actualUnion.HasValue)
                {
                    BBox actualBox = actualUnion.Value;
                    alignedBoxes[item.Order] = actualBox;
                    if (itemDeformedHandles.Count == 0)
                    {
                        Point2D center =
                            LabelsAndProbe.BBoxCenter(actualBox);
                        if (Math.Abs(
                            center.Y - plan.Layout.DestY) > 1.0)
                        {
                            verify.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} shape is not horizontally " +
                                "aligned (offset {1:0.###}).",
                                item.Label ?? "",
                                center.Y - plan.Layout.DestY));
                        }
                        Size2D size =
                            LabelsAndProbe.BBoxSize(actualBox);
                        if (size.Width >
                            size.Height * 1.02 + 0.5)
                        {
                            verify.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} long edge is not vertical " +
                                "({1:0.###} x {2:0.###}).",
                                item.Label ?? "",
                                size.Width,
                                size.Height));
                        }
                        if (item.ShapeTarget.HasValue)
                        {
                            double expectedLeft =
                                item.ShapeTarget.Value.X0;
                            if (Math.Abs(
                                actualBox.X0 - expectedLeft) > 1.5)
                            {
                                verify.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "{0} layout position is wrong " +
                                    "(X={1:0.###}, expected {2:0.###}).",
                                    item.Label ?? "",
                                    actualBox.X0,
                                    expectedLeft));
                            }
                        }
                        if (previousRight.HasValue &&
                            actualBox.X0 <
                            previousRight.Value - 1.5)
                        {
                            verify.Problems.Add(
                                (item.Label ?? "") +
                                " overlaps the previous shape.");
                        }
                        List<ScanContour> actualMembers =
                            new List<ScanContour>();
                        for (int copyIndex = 0;
                            copyIndex < copyHandles.Count;
                            copyIndex++)
                        {
                            ScanContour copy;
                            if (contours.TryGetValue(
                                NormalizeHandle(
                                    copyHandles[copyIndex]),
                                out copy))
                            {
                                actualMembers.Add(copy);
                            }
                        }
                        List<List<Point2D>> pointSets =
                            SpatialAndGeometry.MemberPointSets(
                                actualMembers,
                                scan.VerticesMap);
                        double bendScore =
                            DeviationAndRotation.CurveBendScore(
                                pointSets);
                        if (bendScore >
                            DeviationAndRotation.ARC_BEND_EPS * 2.0)
                        {
                            verify.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} arc bend is not facing left ({1:0.######}).",
                                item.Label ?? "",
                                bendScore));
                        }
                    }
                }
                else
                {
                    verify.Problems.Add(
                        (item.Label ?? "") +
                        " shape bounding box is invalid.");
                }

                if (itemDeformedHandles.Count > 0)
                {
                    if (item.ShapeTarget.HasValue)
                    {
                        previousRight =
                            item.ShapeTarget.Value.X1;
                    }
                    else if (actualUnion.HasValue)
                    {
                        previousRight =
                            actualUnion.Value.X1;
                    }
                }
                else if (actualUnion.HasValue)
                {
                    previousRight =
                        actualUnion.Value.X1;
                }

                if (item.Group != null &&
                    item.Group.Text != null &&
                    !string.IsNullOrEmpty(
                        item.Group.Text.Handle))
                {
                    sourceLabelHandles[
                        NormalizeHandle(
                            item.Group.Text.Handle)] = true;
                }
            }

            double labelLineY = plan.Layout.LabelLineY;
            if (alignedBoxes.Count == 0)
            {
                double minBottom = double.MaxValue;
                foreach (KeyValuePair<int, BBox> pair
                    in alignedBoxes)
                {
                    if (pair.Value.Y0 < minBottom)
                    {
                        minBottom = pair.Value.Y0;
                    }
                }
                if (minBottom != double.MaxValue)
                {
                    labelLineY = minBottom - labelGap;
                }
                verify.Problems.Add(
                    "No aligned cut piece can be verified.");
            }

            for (int itemIndex = 0;
                itemIndex < plan.Layout.Items.Count; itemIndex++)
            {
                AlignLayoutItem item =
                    plan.Layout.Items[itemIndex];
                DqApplyItemResult applyItem;
                applyItems.TryGetValue(
                    item.Order, out applyItem);
                bool isAuto = IsAutoLabel(item);
                if (!item.HasLabel &&
                    (item.Group == null ||
                     item.Group.Text == null ||
                     string.IsNullOrEmpty(
                         item.Group.Text.Handle)))
                {
                    continue;
                }
                string labelHandle = applyItem == null
                    ? "" : (applyItem.LabelHandle ?? "");
                labelHandle = labelHandle
                    .Trim().ToUpperInvariant();
                if (labelHandle.Length == 0)
                {
                    verify.Problems.Add(
                        (item.Label ?? "") +
                        " has no copied label.");
                    continue;
                }
                expectedLabelHandles[labelHandle] = true;
                ScanText text;
                if (!texts.TryGetValue(
                    labelHandle, out text))
                {
                    verify.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} copied label is missing: {1}",
                        item.Label ?? "",
                        labelHandle));
                    continue;
                }
                if (!LayerEquals(text.Layer, alignLayerUp))
                {
                    verify.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} copied label is not on layer '{1}'.",
                        item.Label ?? "",
                        alignLayer));
                }
                ScanText srcText =
                    item.Group == null
                        ? null : item.Group.Text;
                ScanText srcRow = null;
                if (!isAuto && srcText != null &&
                    !string.IsNullOrEmpty(srcText.Handle))
                {
                    texts.TryGetValue(
                        NormalizeHandle(srcText.Handle),
                        out srcRow);
                }
                if (!isAuto && srcRow != null)
                {
                    if (!string.Equals(
                        LabelsAndProbe.RowLabel(text),
                        LabelsAndProbe.RowLabel(srcRow),
                        StringComparison.Ordinal))
                    {
                        verify.Problems.Add(
                            (item.Label ?? "") +
                            " copied label content is wrong.");
                    }
                }
                else if (!string.Equals(
                    LabelsAndProbe.RowLabel(text),
                    item.Label ?? "",
                    StringComparison.Ordinal))
                {
                    verify.Problems.Add(
                        (item.Label ?? "") +
                        " copied label content is wrong.");
                }

                double targetHeight =
                    item.LabelTextHeight.HasValue
                        ? item.LabelTextHeight.Value
                        : plan.Layout.LabelTextHeight;
                double actualHeight =
                    text.Height.HasValue
                        ? text.Height.Value : 0.0;
                if (targetHeight > 0.0)
                {
                    double tolerance = Math.Max(
                        0.01, targetHeight * 0.001);
                    if (Math.Abs(
                        actualHeight - targetHeight) > tolerance)
                    {
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} copied label height {1:0.###} " +
                            "does not match planned {2:0.###} mm.",
                            item.Label ?? "",
                            actualHeight,
                            targetHeight));
                    }
                }

                if (isAuto)
                {
                    int expectedColor =
                        LayoutAndValidate.NormalizeAutoLabelColor(
                            item.AutoLabelColor);
                    if (IntOr(text.Color, -1) != expectedColor)
                    {
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} auto label color is wrong " +
                            "(expected ACI {1}).",
                            item.Label ?? "",
                            expectedColor));
                    }
                    else
                    {
                        verify.CheckedAutoLabels++;
                    }
                }
                else if (srcRow != null)
                {
                    int sourceRawColor =
                        IntOr(srcRow.Color, -2);
                    if (sourceRawColor == 0 ||
                        sourceRawColor == 256)
                    {
                        if (LabelsAndProbe.EffectiveColor(text) !=
                            LabelsAndProbe.EffectiveColor(srcRow))
                        {
                            verify.Problems.Add(
                                (item.Label ?? "") +
                                " copied label color changed.");
                        }
                    }
                    else if (IntOr(text.Color, -1) !=
                        sourceRawColor)
                    {
                        verify.Problems.Add(
                            (item.Label ?? "") +
                            " copied label color changed.");
                    }
                }

                BBox shapeBox;
                if (alignedBoxes.TryGetValue(
                    item.Order, out shapeBox))
                {
                    BBox? textBoxNullable =
                        LabelsAndProbe.BBoxOf(text);
                    if (textBoxNullable.HasValue)
                    {
                        BBox textBox =
                            textBoxNullable.Value;
                        double expectedCenterX =
                            LabelsAndProbe.BBoxCenter(
                                shapeBox).X;
                        bool positionBad = false;
                        bool deformed =
                            deformedByOrder.ContainsKey(
                                item.Order) &&
                            deformedByOrder[item.Order];
                        if (!deformed &&
                            Math.Abs(
                                LabelsAndProbe.BBoxCenter(
                                    textBox).X -
                                expectedCenterX) > 1.5)
                        {
                            verify.Problems.Add(
                                (item.Label ?? "") +
                                " label is not horizontally centered.");
                            positionBad = true;
                        }
                        if (Math.Abs(
                            textBox.Y1 - labelLineY) > 1.5)
                        {
                            verify.Problems.Add(
                                (item.Label ?? "") +
                                " label is not on the horizontal line.");
                            positionBad = true;
                        }
                        if (positionBad)
                        {
                            DqLabelMove move =
                                new DqLabelMove();
                            move.Handle = labelHandle;
                            move.TargetX = expectedCenterX;
                            move.TargetTopY = labelLineY;
                            verify.LabelPosMismatches.Add(move);
                        }
                        BBox? visible =
                            VisibleTextBox(
                                text, targetHeight);
                        DqVerifyLabelBox row =
                            new DqVerifyLabelBox();
                        row.Item = item;
                        row.Box = textBox;
                        row.VisibleBox = visible.HasValue
                            ? visible.Value : textBox;
                        actualLabelBoxes.Add(row);
                    }
                }
                verify.CheckedLabels++;
            }

            actualLabelBoxes.Sort(
                delegate(DqVerifyLabelBox first,
                    DqVerifyLabelBox second)
                {
                    int compare = first.VisibleBox.X0.CompareTo(
                        second.VisibleBox.X0);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    return first.VisibleBox.Y0.CompareTo(
                        second.VisibleBox.Y0);
                });
            for (int firstIndex = 0;
                firstIndex < actualLabelBoxes.Count;
                firstIndex++)
            {
                DqVerifyLabelBox first =
                    actualLabelBoxes[firstIndex];
                for (int secondIndex = firstIndex + 1;
                    secondIndex < actualLabelBoxes.Count;
                    secondIndex++)
                {
                    DqVerifyLabelBox second =
                        actualLabelBoxes[secondIndex];
                    if (second.VisibleBox.X0 >=
                        first.VisibleBox.X1 - 0.01)
                    {
                        break;
                    }
                    if (first.VisibleBox.X1 >
                            second.VisibleBox.X0 + 0.01 &&
                        second.VisibleBox.X1 >
                            first.VisibleBox.X0 + 0.01 &&
                        first.VisibleBox.Y1 >
                            second.VisibleBox.Y0 + 0.01 &&
                        second.VisibleBox.Y1 >
                            first.VisibleBox.Y0 + 0.01)
                    {
                        double overlapWidth =
                            Math.Min(
                                first.VisibleBox.X1,
                                second.VisibleBox.X1) -
                            Math.Max(
                                first.VisibleBox.X0,
                                second.VisibleBox.X0);
                        DqLabelOverlap overlap =
                            new DqLabelOverlap();
                        overlap.FirstOrder =
                            first.Item.Order;
                        overlap.SecondOrder =
                            second.Item.Order;
                        overlap.FirstLabel =
                            first.Item.Label ?? "";
                        overlap.SecondLabel =
                            second.Item.Label ?? "";
                        overlap.OverlapWidth =
                            overlapWidth;
                        verify.LabelOverlaps.Add(overlap);
                        verify.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}[#{1}] and {2}[#{3}] label " +
                            "text boxes overlap (increase label gap).",
                            first.Item.Label ?? "",
                            first.Item.Order,
                            second.Item.Label ?? "",
                            second.Item.Order));
                    }
                }
            }

            foreach (KeyValuePair<string, bool> pair
                in sourceLabelHandles)
            {
                ScanText original;
                if (!texts.TryGetValue(pair.Key,
                    out original))
                {
                    verify.Problems.Add(
                        "Original label was removed: " +
                        pair.Key);
                    continue;
                }
                if (LayerEquals(
                    original.Layer, alignLayerUp))
                {
                    verify.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Original label was moved onto " +
                        "layer '{0}': {1}",
                        alignLayer,
                        original.Handle ?? ""));
                }
            }

            List<string> rawShapeHandles = new List<string>();
            for (int index = 0;
                index < scan.Contours.Count; index++)
            {
                ScanContour row = scan.Contours[index];
                if (LayerEquals(
                    row.Layer, alignLayerUp))
                {
                    rawShapeHandles.Add(row.Handle);
                }
            }
            Dictionary<string, bool> actualAlignShapes =
                AlignBatchSafety.FilterNewLayerHandles(
                    rawShapeHandles, preExistingAlignHandles);
            if (!SameHandleSet(
                expectedShapeHandles,
                actualAlignShapes))
            {
                verify.Problems.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Layer '{0}' contour set mismatch " +
                    "(expected {1}, actual {2}).",
                    alignLayer,
                    expectedShapeHandles.Count,
                    actualAlignShapes.Count));
            }
            List<string> rawTextHandles = new List<string>();
            for (int index = 0;
                index < scan.Texts.Count; index++)
            {
                ScanText row = scan.Texts[index];
                if (LayerEquals(
                    row.Layer, alignLayerUp))
                {
                    rawTextHandles.Add(row.Handle);
                }
            }
            Dictionary<string, bool> actualAlignTexts =
                AlignBatchSafety.FilterNewLayerHandles(
                    rawTextHandles, preExistingAlignHandles);
            if (!SameHandleSet(
                expectedLabelHandles,
                actualAlignTexts))
            {
                verify.Problems.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Layer '{0}' label set mismatch " +
                    "(expected {1}, actual {2}).",
                    alignLayer,
                    expectedLabelHandles.Count,
                    actualAlignTexts.Count));
            }
            return verify;
        }

        // V2 Source: src/align_cad_verify.py:6-22 (_visible_text_box)
        private static BBox? VisibleTextBox(
            ScanText row,
            double targetHeight)
        {
            if (row == null)
            {
                return null;
            }
            BBox? box = LabelsAndProbe.BBoxOf(row);
            if (!box.HasValue)
            {
                return null;
            }
            double actualHeight =
                row.Height.HasValue ? row.Height.Value : 0.0;
            double height = Math.Max(
                actualHeight, targetHeight);
            if (height <= 0.0)
            {
                height = box.Value.Y1 - box.Value.Y0;
            }
            double visibleHeight =
                Math.Max(0.0, height * 1.20);
            double centerX =
                (box.Value.X0 + box.Value.X1) * 0.5;
            double halfWidth =
                (box.Value.X1 - box.Value.X0) * 0.5;
            return new BBox(
                centerX - halfWidth,
                box.Value.Y1 - visibleHeight,
                centerX + halfWidth,
                box.Value.Y1);
        }

        // V2 Source: src/align_cad_verify.py:57-79
        private static DqDeformedDetail BuildDeformedDetail(
            AlignLayoutItem item,
            CopyHandleMatch match,
            string copyHandle)
        {
            DqDeformedDetail detail =
                new DqDeformedDetail();
            detail.Order = item.Order;
            detail.Label = item.Label ?? "";
            detail.CopyHandle = copyHandle ?? "";
            detail.SourceHandle = match.Member == null
                ? "" : (match.Member.Handle ?? "");
            if (match.Deviation.Reasons != null)
            {
                detail.Reasons.AddRange(
                    match.Deviation.Reasons);
            }
            detail.Detail =
                string.IsNullOrEmpty(match.Deviation.Detail)
                    ? "Geometry mismatch"
                    : match.Deviation.Detail;
            detail.MaxDeviation =
                match.Deviation.MaxDeviation;
            return detail;
        }

        // V2 Source: src/align_cad_verify.py:24-343
        private static Dictionary<string, ScanContour>
            BuildContourMap(List<ScanContour> rows)
        {
            Dictionary<string, ScanContour> map =
                new Dictionary<string, ScanContour>(
                    StringComparer.OrdinalIgnoreCase);
            if (rows == null)
            {
                return map;
            }
            for (int index = 0; index < rows.Count; index++)
            {
                ScanContour row = rows[index];
                if (row != null)
                {
                    map[NormalizeHandle(row.Handle)] = row;
                }
            }
            return map;
        }

        // V2 Source: src/align_cad_verify.py:24-343
        private static Dictionary<string, ScanText>
            BuildTextMap(List<ScanText> rows)
        {
            Dictionary<string, ScanText> map =
                new Dictionary<string, ScanText>(
                    StringComparer.OrdinalIgnoreCase);
            if (rows == null)
            {
                return map;
            }
            for (int index = 0; index < rows.Count; index++)
            {
                ScanText row = rows[index];
                if (row != null)
                {
                    map[NormalizeHandle(row.Handle)] = row;
                }
            }
            return map;
        }

        // V2 Source: src/align_cad.py:849-935
        private static Dictionary<int, DqApplyItemResult>
            BuildApplyItemMap(DqApplyResult applyResult)
        {
            Dictionary<int, DqApplyItemResult> map =
                new Dictionary<int, DqApplyItemResult>();
            if (applyResult == null ||
                applyResult.Items == null)
            {
                return map;
            }
            for (int index = 0;
                index < applyResult.Items.Count; index++)
            {
                DqApplyItemResult item =
                    applyResult.Items[index];
                if (item != null)
                {
                    map[item.Order] = item;
                }
            }
            return map;
        }

        // V2 Source: src/align_cad.py:849-935
        private static void PrepareCopyHandles(
            AlignLayoutItem item,
            DqApplyItemResult applyItem)
        {
            if (item != null && applyItem != null &&
                (item.CopyHandles == null ||
                 item.CopyHandles.Count == 0) &&
                applyItem.CopyHandles != null &&
                applyItem.CopyHandles.Count > 0)
            {
                item.CopyHandles =
                    new List<string>(
                        applyItem.CopyHandles);
            }
        }

        // V2 Source: src/align_cad_verify.py:96-127
        private static bool BoxesDifferBy(
            BBox first,
            BBox second,
            double tolerance)
        {
            return Math.Abs(first.X0 - second.X0) > tolerance ||
                Math.Abs(first.Y0 - second.Y0) > tolerance ||
                Math.Abs(first.X1 - second.X1) > tolerance ||
                Math.Abs(first.Y1 - second.Y1) > tolerance;
        }

        // V2 Source: src/align_cad_verify.py:128-145
        private static BBox? UnionNullableBoxes(
            IList<BBox> boxes)
        {
            BBox? result = null;
            if (boxes == null)
            {
                return result;
            }
            for (int index = 0; index < boxes.Count; index++)
            {
                result = result.HasValue
                    ? UnionBoxes(result.Value, boxes[index])
                    : (BBox?)boxes[index];
            }
            return result;
        }

        // V2 Source: src/align_cad_verify.py:250-340
        private static bool SameHandleSet(
            Dictionary<string, bool> expected,
            Dictionary<string, bool> actual)
        {
            if (expected.Count != actual.Count)
            {
                return false;
            }
            foreach (KeyValuePair<string, bool> pair
                in expected)
            {
                if (!actual.ContainsKey(pair.Key))
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/align_cad_verify.py:42-64
        private static int IntOr(
            int? value,
            int fallback)
        {
            return value.HasValue ? value.Value : fallback;
        }

        // V2 Source: src/align_cad_verify.py:24-343
        private static string NormalizeHandle(string handle)
        {
            return (handle ?? "").Trim().ToUpperInvariant();
        }

        // V2 Source: src/align_cad_verify.py:42-64
        private static bool LayerEquals(
            string layer,
            string expectedUpper)
        {
            return string.Equals(
                (layer ?? "").Trim(),
                (expectedUpper ?? "").Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
