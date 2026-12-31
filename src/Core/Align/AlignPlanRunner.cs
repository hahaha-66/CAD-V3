using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Contracts;

namespace PureCS.Core.Align
{
    public static class AlignPlanRunner
    {
        private static AlignOptions CloneOptions(AlignOptions source)
        {
            AlignOptions copy = new AlignOptions();
            if (source == null)
            {
                return copy;
            }
            copy.AlignLayer = source.AlignLayer;
            copy.BaselineColors = source.BaselineColors == null
                ? new List<int>()
                : new List<int>(source.BaselineColors);
            copy.SelectedHandles = source.SelectedHandles == null
                ? new List<string>()
                : new List<string>(source.SelectedHandles);
            copy.MinArea = source.MinArea;
            copy.MinContourSize = source.MinContourSize;
            copy.MaxLabelGap = source.MaxLabelGap;
            copy.JoinTol = source.JoinTol;
            copy.FrameArea = source.FrameArea;
            copy.LayoutPianFeatures = source.LayoutPianFeatures;
            copy.CleanLayer = source.CleanLayer;
            copy.HorizontalResultLayers =
                source.HorizontalResultLayers == null
                ? new List<string>()
                : new List<string>(
                    source.HorizontalResultLayers);
            copy.LabelFilter = new KeyValueMap();
            if (source.LabelFilter != null)
            {
                foreach (KeyValuePair<string, object> pair
                    in source.LabelFilter)
                {
                    copy.LabelFilter[pair.Key] = pair.Value;
                }
            }
            copy.MarginX = source.MarginX;
            copy.MarginY = source.MarginY;
            copy.LabelHeight = source.LabelHeight;
            copy.LabelGap = source.LabelGap;
            copy.RowGap = source.RowGap;
            copy.LabelColGap = source.LabelColGap;
            copy.DestX = source.DestX;
            copy.DestY = source.DestY;
            copy.OffsetX = source.OffsetX;
            copy.AlignBottomOffset = source.AlignBottomOffset;
            copy.AlignTopOffset = source.AlignTopOffset;
            copy.AlignRightOffset = source.AlignRightOffset;
            copy.AlignLeftOffset = source.AlignLeftOffset;
            copy.ExpandLabelQuantity =
                source.ExpandLabelQuantity;
            copy.MaxLabelQuantity = source.MaxLabelQuantity;
            copy.AlignQuantityUnits = source.AlignQuantityUnits;
            copy.AlignUnlabeledMode = source.AlignUnlabeledMode;
            copy.AlignAutoLabelColor = source.AlignAutoLabelColor;
            copy.AlignAutoLabelPrefix = source.AlignAutoLabelPrefix;
            copy.ExtraExistingLabels = source.ExtraExistingLabels == null
                ? null
                : new List<string>(source.ExtraExistingLabels);
            return copy;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            for (int index = 0; index < values.Length; index++)
            {
                if (!string.IsNullOrEmpty(values[index]))
                {
                    return values[index];
                }
            }
            return "";
        }

        private static List<string> SortedKeys(
            Dictionary<string, bool> set)
        {
            List<string> result = new List<string>(set.Keys);
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        private static bool IsPromoteReason(string reason)
        {
            return reason == "\u9644\u8fd1\u6ca1\u6709\u4ea7\u54c1\u7f16\u53f7" ||
                reason == "\u4e0d\u662f\u4ea7\u54c1\u8f6e\u5ed3\u6837\u5f0f";
        }

        private static AlignGroup CloneGroup(AlignGroup source)
        {
            AlignGroup copy = new AlignGroup();
            copy.Anchor = source.Anchor;
            copy.BBox = source.BBox;
            copy.Label = source.Label;
            copy.MappingDistance = source.MappingDistance;
            copy.Members = source.Members == null
                ? new List<ScanContour>()
                : new List<ScanContour>(source.Members);
            copy.Text = source.Text;
            copy.OrderKey = source.OrderKey;
            copy.Unlabeled = source.Unlabeled;
            copy.AutoLabel = source.AutoLabel;
            copy.AutoLabelColor = source.AutoLabelColor;
            copy.AutoLabelLayer = source.AutoLabelLayer;
            return copy;
        }

        private static KeyValueMap MakeFaultDetail(
            string code,
            string label,
            string detail,
            string fix,
            List<string> handles,
            string layer)
        {
            KeyValueMap fault = new KeyValueMap();
            fault["code"] = code;
            fault["label"] = label;
            fault["detail"] = detail;
            fault["fix"] = fix;
            fault["handles"] = handles;
            fault["layer"] = layer;
            return fault;
        }

        // V2 Source: src/align_cad.py:406-623 (plan_from_scan)
        public static AlignPlan PlanFromScan(
            ScanData scan,
            AlignOptions sourceOptions)
        {
            AlignOptions options = CloneOptions(sourceOptions);
            string alignLayer = (options.AlignLayer ?? "").Trim();
            if (alignLayer.Length == 0)
            {
                alignLayer = LabelsAndProbe.ALIGN_LAYER;
            }
            string alignLayerUp =
                alignLayer.ToUpperInvariant();
            options.AlignLayer = alignLayer;

            Dictionary<string, bool> excludedUpper =
                new Dictionary<string, bool>();
            string cleanValue = options.CleanLayer;
            string cleanText;
            if (cleanValue == null || cleanValue.Length == 0)
            {
                cleanText = Defaults.CLEAN_DEFAULT_LAYER.Trim();
            }
            else
            {
                cleanText = cleanValue.Trim();
            }
            if (cleanText.Length > 0)
            {
                excludedUpper[cleanText.ToUpperInvariant()] = true;
            }
            if (excludedUpper.Count > 0 &&
                string.IsNullOrEmpty(options.CleanLayer))
            {
                string preferred =
                    Defaults.CLEAN_DEFAULT_LAYER.Trim();
                if (preferred.Length > 0 &&
                    excludedUpper.ContainsKey(
                        preferred.ToUpperInvariant()))
                {
                    options.CleanLayer = preferred;
                }
                else
                {
                    List<string> keys = SortedKeys(excludedUpper);
                    options.CleanLayer = keys[0];
                }
            }
            string unlabeledMode =
                LayoutAndValidate.NormalizeUnlabeledMode(
                    options.AlignUnlabeledMode);
            int autoLabelColor =
                LayoutAndValidate.NormalizeAutoLabelColor(
                    options.AlignAutoLabelColor);
            string autoLabelPrefix =
                LayoutAndValidate.NormalizeAutoLabelPrefix(
                    options.AlignAutoLabelPrefix);
            options.AlignUnlabeledMode = unlabeledMode;
            options.AlignAutoLabelColor = autoLabelColor;
            options.AlignAutoLabelPrefix = autoLabelPrefix;

            AlignPlan plan = Grouping.BuildGroups(
                scan.Texts,
                scan.Contours,
                scan.VerticesMap,
                options);

            Dictionary<string, bool> selectedHandles =
                new Dictionary<string, bool>();
            if (options.SelectedHandles != null)
            {
                for (int index = 0;
                    index < options.SelectedHandles.Count;
                    index++)
                {
                    string raw = options.SelectedHandles[index];
                    if (raw == null || raw.Trim().Length == 0)
                    {
                        continue;
                    }
                    selectedHandles[
                        raw.Trim().ToUpperInvariant()] = true;
                }
            }
            Dictionary<int, bool> baselineColorSet =
                new Dictionary<int, bool>();
            if (options.BaselineColors != null)
            {
                for (int index = 0;
                    index < options.BaselineColors.Count;
                    index++)
                {
                    baselineColorSet[
                        options.BaselineColors[index]] = true;
                }
            }
            if (selectedHandles.Count > 0)
            {
                Dictionary<string, ScanContour> contoursByHandle =
                    new Dictionary<string, ScanContour>();
                for (int index = 0;
                    index < scan.Contours.Count;
                    index++)
                {
                    ScanContour row = scan.Contours[index];
                    contoursByHandle[
                        row.Handle.ToUpperInvariant()] = row;
                }
                if (baselineColorSet.Count == 0)
                {
                    foreach (KeyValuePair<string, bool> pair
                        in selectedHandles)
                    {
                        ScanContour row;
                        if (contoursByHandle.TryGetValue(
                            pair.Key, out row))
                        {
                            baselineColorSet[
                                LabelsAndProbe.EffectiveColor(
                                    row)] = true;
                        }
                    }
                }
                Dictionary<string, bool> matchedHandles =
                    new Dictionary<string, bool>();
                for (int index = 0;
                    index < scan.Contours.Count;
                    index++)
                {
                    ScanContour row = scan.Contours[index];
                    string layerUp = (row.Layer ?? "")
                        .Trim().ToUpperInvariant();
                    if (row.Closed &&
                        layerUp != alignLayerUp &&
                        !excludedUpper.ContainsKey(layerUp) &&
                        baselineColorSet.ContainsKey(
                            LabelsAndProbe.EffectiveColor(row)))
                    {
                        matchedHandles[
                            row.Handle.ToUpperInvariant()] = true;
                    }
                }
                List<string> selectedList =
                    SortedKeys(selectedHandles);
                List<string> matchedList =
                    SortedKeys(matchedHandles);
                List<int> baselineList =
                    new List<int>(baselineColorSet.Keys);
                baselineList.Sort();
                FilterPlanSelection(
                    plan,
                    scan.Contours,
                    matchedList,
                    selectedList,
                    "color",
                    baselineList,
                    matchedHandles.Count);
            }

            List<ScanContour> unlabeledCandidates =
                new List<ScanContour>(
                    plan.UnassignedShapes ?? new List<ScanContour>());
            List<AlignShapeReason> remainingIgnored =
                new List<AlignShapeReason>();
            bool promoteProductStyle =
                selectedHandles.Count > 0;
            for (int index = 0;
                index < plan.IgnoredShapes.Count;
                index++)
            {
                AlignShapeReason item =
                    plan.IgnoredShapes[index];
                string reason = item == null
                    ? null
                    : item.Reason;
                bool promote = reason ==
                    "\u9644\u8fd1\u6ca1\u6709\u4ea7\u54c1\u7f16\u53f7" ||
                    (promoteProductStyle &&
                     reason ==
                     "\u4e0d\u662f\u4ea7\u54c1\u8f6e\u5ed3\u6837\u5f0f");
                if (promote && item != null &&
                    item.Shape != null)
                {
                    unlabeledCandidates.Add(item.Shape);
                }
                else
                {
                    remainingIgnored.Add(item);
                }
            }

            List<string> existingLabels = AlignBatchSafety.CollectExistingLabels(
                scan, plan.Groups, options);
            bool autoNumberEnabled =
                unlabeledMode !=
                LabelsAndProbe.UNLABELED_MODE_KEEP;
            List<AlignGroup> unlabeledGroups =
                new List<AlignGroup>();
            if (unlabeledCandidates.Count > 0)
            {
                unlabeledGroups =
                    LayoutAndValidate.BuildUnlabeledGroups(
                        unlabeledCandidates,
                        scan.VerticesMap,
                        autoNumberEnabled,
                        existingLabels,
                        autoLabelColor,
                        alignLayer,
                        autoLabelPrefix);
                if (unlabeledGroups.Count > 0)
                {
                    plan.Groups.AddRange(unlabeledGroups);
                    plan.UnassignedShapes.Clear();
                    plan.IgnoredShapes = remainingIgnored;
                }
            }
            plan.UnlabeledGroupCount = unlabeledGroups.Count;
            plan.AutoLabeledCount = autoNumberEnabled
                ? unlabeledGroups.Count
                : 0;
            plan.AlignUnlabeledMode = unlabeledMode;
            plan.AlignAutoLabelColor = autoLabelColor;
            plan.AlignAutoLabelPrefix = autoLabelPrefix;

            List<AlignRow> allRows = new List<AlignRow>();
            for (int index = 0;
                index < scan.Texts.Count;
                index++)
            {
                allRows.Add(scan.Texts[index]);
            }
            for (int index = 0;
                index < scan.Contours.Count;
                index++)
            {
                allRows.Add(scan.Contours[index]);
            }
            for (int index = 0;
                index < scan.Blocks.Count;
                index++)
            {
                allRows.Add(scan.Blocks[index]);
            }
            List<AlignRow> layoutRows = selectedHandles.Count > 0 ? new List<AlignRow>() : allRows;
            if (selectedHandles.Count > 0)
            {
                for (int index = 0; index < allRows.Count; index++)
                {
                    if ((allRows[index].Layer ?? "").Trim().ToUpperInvariant() != alignLayerUp)
                    {
                        layoutRows.Add(allRows[index]);
                    }
                }
            }
            AlignLayout layout =
                LayoutAndValidate.MakeHorizontalLayout(
                    plan.Groups,
                    layoutRows,
                    scan.VerticesMap,
                    options);
            List<string> problems =
                LayoutAndValidate.ValidateHorizontalLayout(
                    layout);

            List<AlignRow> existingAlign = new List<AlignRow>();
            for (int index = 0;
                index < allRows.Count;
                index++)
            {
                AlignRow row = allRows[index];
                if ((row.Layer ?? "").Trim()
                    .ToUpperInvariant() == alignLayerUp)
                {
                    existingAlign.Add(row);
                }
            }
            Dictionary<string, bool> plannedHandles =
                new Dictionary<string, bool>();
            for (int groupIndex = 0;
                groupIndex < plan.Groups.Count;
                groupIndex++)
            {
                AlignGroup group = plan.Groups[groupIndex];
                for (int memberIndex = 0;
                    memberIndex < group.Members.Count;
                    memberIndex++)
                {
                    string handle =
                        group.Members[memberIndex].Handle;
                    if (!string.IsNullOrEmpty(handle))
                    {
                        plannedHandles[
                            handle.ToUpperInvariant()] = true;
                    }
                }
            }
            List<string> missingVertices =
                new List<string>();
            for (int index = 0;
                index < scan.Contours.Count;
                index++)
            {
                ScanContour row = scan.Contours[index];
                if (row.Closed &&
                    plannedHandles.ContainsKey(
                        row.Handle.ToUpperInvariant()) &&
                    !scan.VerticesMap.ContainsKey(row.Handle))
                {
                    missingVertices.Add(row.Handle);
                }
            }
            if (missingVertices.Count > 0)
            {
                problems.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "\u9876\u70b9\u6570\u636e\u7f3a\u5931 {0} \u4e2a\u95ed\u5408\u8f6e\u5ed3\uff08\u4f8b\u5982 {1}\uff09",
                    missingVertices.Count,
                    string.Join(
                        ", ",
                        missingVertices.GetRange(
                            0,
                            Math.Min(8, missingVertices.Count))
                            .ToArray())));
            }
            List<KeyValueMap> faultDetails =
                new List<KeyValueMap>();
            if (missingVertices.Count > 0)
            {
                for (int index = 0;
                    index < Math.Min(30, missingVertices.Count);
                    index++)
                {
                    string handle = missingVertices[index];
                    List<string> handles = new List<string>();
                    handles.Add(handle);
                    faultDetails.Add(MakeFaultDetail(
                        "E-ALN-110",
                        "\u8f6e\u5ed3 " + handle,
                        "\u9876\u70b9\u6570\u636e\u7f3a\u5931\uff0c\u65e0\u6cd5\u8ba1\u7b97\u51e0\u4f55\u65b9\u5411\u4e0e\u5305\u56f4\u76d2",
                        "\u5728 AutoCAD \u4e2d\u68c0\u67e5\u8be5\u8f6e\u5ed3\u662f\u5426\u635f\u574f\u6216\u81ea\u4ea4\uff0c\u5fc5\u8981\u65f6\u91cd\u65b0\u751f\u6210\u95ed\u5408\u591a\u6bb5\u7ebf",
                        handles,
                        ""));
                }
            }
            if (selectedHandles.Count == 0 && existingAlign.Count > 0)
            {
                problems.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "\u56fe\u7eb8\u5df2\u5305\u542b {0} \u4e2a\u201c{1}\u201d\u5bf9\u8c61\uff0c\u4e3a\u907f\u514d\u91cd\u590d\u79fb\u52a8\uff0c\u672c\u6b21\u4e0d\u6267\u884c",
                    existingAlign.Count,
                    alignLayer));
                List<string> allHandles =
                    new List<string>();
                for (int index = 0;
                    index < existingAlign.Count;
                    index++)
                {
                    if (!string.IsNullOrEmpty(
                        existingAlign[index].Handle))
                    {
                        allHandles.Add(
                            existingAlign[index].Handle);
                    }
                }
                List<string> sampleHandles =
                    new List<string>();
                for (int index = 0;
                    index < Math.Min(8, allHandles.Count);
                    index++)
                {
                    sampleHandles.Add(allHandles[index]);
                }
                string sampleText = sampleHandles.Count > 0
                    ? string.Join(", ", sampleHandles.ToArray())
                    : "-";
                List<string> detailHandles =
                    new List<string>();
                for (int index = 0;
                    index < Math.Min(50, allHandles.Count);
                    index++)
                {
                    detailHandles.Add(allHandles[index]);
                }
                faultDetails.Add(MakeFaultDetail(
                    "E-ALN-108",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "\u8f93\u51fa\u5c42\u201c{0}\u201d\u65e7\u5bf9\u8c61\uff08{1} \u4e2a\uff09",
                        alignLayer,
                        existingAlign.Count),
                    "\u5df2\u6709\u5bf9\u8c61\u53e5\u67c4\u793a\u4f8b\uff1a" +
                        sampleText,
                    "\u5b9a\u4f4d\u5e76\u6e05\u7406\u65e7\u5bf9\u8c61\uff0c\u6216\u5728\u8bbe\u7f6e\u4e2d\u6539\u7528\u65b0\u7684\u6c34\u5e73\u5bf9\u9f50\u8f93\u51fa\u56fe\u5c42\u540d",
                    detailHandles,
                    alignLayer));
            }
            else if (plan.Groups.Count == 0)
            {
                problems.Add(
                    "\u6ca1\u6709\u627e\u5230\u53ef\u5bf9\u9f50\u7684\u95ed\u5408\u56fe\u5f62");
            }

            if (selectedHandles.Count == 0 &&
                plan.SkippedTexts.Count > 0 &&
                existingAlign.Count == 0)
            {
                problems.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "\u6709 {0} \u4e2a\u7f16\u53f7\u6ca1\u6709\u5173\u8054\u5230\u95ed\u5408\u8f6e\u5ed3",
                    plan.SkippedTexts.Count));
                for (int index = 0;
                    index < Math.Min(30, plan.SkippedTexts.Count);
                    index++)
                {
                    AlignTextReason skipped =
                        plan.SkippedTexts[index];
                    ScanText row = skipped == null
                        ? null
                        : skipped.Text;
                    string handle = row == null
                        ? ""
                        : (row.Handle ?? "")
                            .Trim().ToUpperInvariant();
                    string label = row == null
                        ? "\u5b64\u7acb\u7f16\u53f7"
                        : FirstNonEmpty(
                            LabelsAndProbe.RowLabel(row),
                            row.Raw,
                            row.Text,
                            "\u5b64\u7acb\u7f16\u53f7");
                    string reason = skipped == null ||
                        string.IsNullOrEmpty(skipped.Reason)
                        ? "\u9644\u8fd1\u672a\u627e\u5230\u53ef\u5173\u8054\u7684\u95ed\u5408\u8f6e\u5ed3"
                        : skipped.Reason;
                    List<string> handles = new List<string>();
                    if (handle.Length > 0)
                    {
                        handles.Add(handle);
                    }
                    faultDetails.Add(MakeFaultDetail(
                        "E-ALN-109",
                        "\u7f16\u53f7 " + label,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}\uff08\u53e5\u67c4 {1}\uff09",
                            reason,
                            handle.Length > 0 ? handle : "-"),
                        "\u786e\u8ba4\u8be5\u7f16\u53f7\u65c1\u5b58\u5728\u540c\u8272\u95ed\u5408\u8f6e\u5ed3\uff0c\u6216\u5254\u9664\u591a\u4f59\u8bf4\u660e\u6587\u5b57",
                        handles,
                        row == null ? "" : (row.Layer ?? "")));
                }
            }

            if (selectedHandles.Count > 0)
            {
                for (int index = 0;
                    index < plan.SelectionRejected.Count;
                    index++)
                {
                    string item =
                        plan.SelectionRejected[index];
                    problems.Add(item);
                    List<string> rejectedHandles =
                        new List<string>();
                    int colon = item.IndexOf(
                        "\uff1a",
                        StringComparison.Ordinal);
                    if (colon >= 0)
                    {
                        string[] parts = item.Substring(
                            colon + 1).Split(',');
                        for (int partIndex = 0;
                            partIndex < parts.Length;
                            partIndex++)
                        {
                            string token =
                                parts[partIndex].Trim()
                                    .ToUpperInvariant();
                            if (token.Length > 0)
                            {
                                rejectedHandles.Add(token);
                            }
                        }
                    }
                    List<string> limitedHandles =
                        new List<string>();
                    for (int handleIndex = 0;
                        handleIndex < Math.Min(
                            30,
                            rejectedHandles.Count);
                        handleIndex++)
                    {
                        limitedHandles.Add(
                            rejectedHandles[handleIndex]);
                    }
                    string code = item.IndexOf(
                        "\u4ea7\u54c1\u7f16\u53f7",
                        StringComparison.Ordinal) >= 0
                        ? "E-ALN-109"
                        : "E-ALN-110";
                    faultDetails.Add(MakeFaultDetail(
                        code,
                        "\u9009\u62e9\u6821\u9a8c\u5f02\u5e38",
                        item,
                        "\u68c0\u67e5\u6240\u9009\u56fe\u5f62\u662f\u5426\u95ed\u5408\u3001\u662f\u5426\u4e3a\u8f85\u52a9\u5916\u6846\u6216\u662f\u5426\u5173\u8054\u4ea7\u54c1\u7f16\u53f7",
                        limitedHandles,
                        ""));
                }
            }

            if (scan.Errors != null && scan.Errors.Count > 0)
            {
                List<string[]> relevantErrors =
                    new List<string[]>();
                for (int index = 0;
                    index < scan.Errors.Count;
                    index++)
                {
                    string[] error = scan.Errors[index];
                    bool relevant =
                        plannedHandles.Count == 0 ||
                        (error != null &&
                         error.Length > 1 &&
                         AlignValueHelpers.StripUpper(
                             error[1]) != "" &&
                         plannedHandles.ContainsKey(
                             AlignValueHelpers.StripUpper(
                                 error[1])));
                    if (relevant)
                    {
                        relevantErrors.Add(error);
                    }
                }
                List<string[]> errorsToReport =
                    relevantErrors.Count > 0
                    ? relevantErrors
                    : (selectedHandles.Count == 0
                        ? new List<string[]>(scan.Errors)
                        : new List<string[]>());
                if (errorsToReport.Count > 0)
                {
                    problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "\u626b\u63cf CAD \u5bf9\u8c61\u65f6\u51fa\u73b0 {0} \u4e2a\u9519\u8bef",
                        errorsToReport.Count));
                    for (int index = 0;
                        index < Math.Min(30, errorsToReport.Count);
                        index++)
                    {
                        string[] error = errorsToReport[index];
                        string kind = "ERROR";
                        string handle = "";
                        string message;
                        if (error != null && error.Length > 0)
                        {
                            kind = AlignValueHelpers.PyString(
                                error[0]);
                            if (error.Length > 1)
                            {
                                handle = (error[1] ?? "")
                                    .Trim().ToUpperInvariant();
                            }
                            if (error.Length > 2)
                            {
                                message =
                                    AlignValueHelpers.PyString(
                                        error[2]);
                            }
                            else
                            {
                                List<string> items =
                                    new List<string>();
                                for (int errorIndex = 0;
                                    errorIndex < error.Length;
                                    errorIndex++)
                                {
                                    items.Add(
                                        AlignValueHelpers.PyString(
                                            error[errorIndex]));
                                }
                                message = string.Join(
                                    " ", items.ToArray());
                            }
                        }
                        else
                        {
                            message =
                                AlignValueHelpers.PyString(error);
                        }
                        List<string> handles =
                            new List<string>();
                        if (handle.Length > 0)
                        {
                            handles.Add(handle);
                        }
                        faultDetails.Add(MakeFaultDetail(
                            "E-ALN-110",
                            kind + " " +
                                (handle.Length > 0
                                    ? handle
                                    : "\u5f02\u5e38\u5bf9\u8c61"),
                            message,
                            "\u5b9a\u4f4d\u8be5\u5bf9\u8c61\u68c0\u67e5\u56fe\u5143\u5b8c\u6574\u6027\uff0c\u6216\u5728 AutoCAD \u4e2d\u8fd0\u884c AUDIT \u4fee\u590d",
                            handles,
                            ""));
                    }
                }
            }

            plan.AlignLayer = alignLayer;
            plan.VerticesTotal = scan.VerticesMap.Count;
            plan.Layout = layout;
            plan.Problems = problems;
            plan.FaultDetails = faultDetails;
            return plan;
        }

        // V2 Source: src/align_cad.py:626-756 (_filter_plan_selection)
        private static void FilterPlanSelection(
            AlignPlan plan,
            IList<ScanContour> contours,
            IList<string> targetHandles,
            IList<string> selectedHandlesInput,
            string selectionMode,
            IList<int> baselineColorsInput,
            int? matchedTotal)
        {
            Dictionary<string, bool> targetSet =
                new Dictionary<string, bool>();
            if (targetHandles != null)
            {
                for (int index = 0;
                    index < targetHandles.Count;
                    index++)
                {
                    string raw = targetHandles[index];
                    if (raw != null && raw.Trim().Length > 0)
                    {
                        targetSet[
                            raw.Trim().ToUpperInvariant()] = true;
                    }
                }
            }
            Dictionary<string, bool> selectedSet =
                new Dictionary<string, bool>();
            IList<string> selectedSource =
                selectedHandlesInput != null &&
                selectedHandlesInput.Count > 0
                ? selectedHandlesInput
                : targetHandles;
            if (selectedSource != null)
            {
                for (int index = 0;
                    index < selectedSource.Count;
                    index++)
                {
                    string raw = selectedSource[index];
                    if (raw != null && raw.Trim().Length > 0)
                    {
                        selectedSet[
                            raw.Trim().ToUpperInvariant()] = true;
                    }
                }
            }
            Dictionary<int, bool> baselineSet =
                new Dictionary<int, bool>();
            if (baselineColorsInput != null)
            {
                for (int index = 0;
                    index < baselineColorsInput.Count;
                    index++)
                {
                    baselineSet[baselineColorsInput[index]] = true;
                }
            }
            Dictionary<string, ScanContour> contoursByHandle =
                new Dictionary<string, ScanContour>();
            for (int index = 0;
                index < contours.Count;
                index++)
            {
                ScanContour row = contours[index];
                contoursByHandle[
                    row.Handle.ToUpperInvariant()] = row;
            }

            List<AlignGroup> selectedGroups =
                new List<AlignGroup>();
            Dictionary<string, bool> matched =
                new Dictionary<string, bool>();
            for (int groupIndex = 0;
                groupIndex < plan.Groups.Count;
                groupIndex++)
            {
                AlignGroup original = plan.Groups[groupIndex];
                List<ScanContour> members =
                    new List<ScanContour>();
                for (int memberIndex = 0;
                    memberIndex < original.Members.Count;
                    memberIndex++)
                {
                    ScanContour member =
                        original.Members[memberIndex];
                    if (targetSet.ContainsKey(
                        member.Handle.ToUpperInvariant()))
                    {
                        members.Add(member);
                    }
                }
                if (members.Count == 0)
                {
                    continue;
                }
                AlignGroup group = CloneGroup(original);
                group.Members = members;
                for (int memberIndex = 0;
                    memberIndex < members.Count;
                    memberIndex++)
                {
                    matched[members[memberIndex].Handle
                        .ToUpperInvariant()] = true;
                }
                ScanContour anchor = original.Anchor;
                if (anchor == null ||
                    !targetSet.ContainsKey(
                        anchor.Handle.ToUpperInvariant()))
                {
                    anchor = members[0];
                    double bestArea =
                        AlignValueHelpers.NumberOrZero(
                            anchor.Area);
                    for (int memberIndex = 1;
                        memberIndex < members.Count;
                        memberIndex++)
                    {
                        double area =
                            AlignValueHelpers.NumberOrZero(
                                members[memberIndex].Area);
                        if (area > bestArea)
                        {
                            bestArea = area;
                            anchor = members[memberIndex];
                        }
                    }
                }
                group.Anchor = anchor;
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
                group.BBox =
                    LabelsAndProbe.BBoxUnion(memberBoxes);
                group.OrderKey =
                    DeviationAndRotation.LabelOrderKeyFor(
                        group.Text, anchor);
                selectedGroups.Add(group);
            }
            AlignCollection.StableSort(
                selectedGroups,
                delegate(AlignGroup first, AlignGroup second)
                {
                    return AlignOrderKeys.Compare(
                        first.OrderKey,
                        second.OrderKey);
                });

            List<ScanContour> frames =
                new List<ScanContour>();
            for (int index = 0;
                index < plan.Frames.Count;
                index++)
            {
                ScanContour row = plan.Frames[index];
                if (targetSet.ContainsKey(
                    row.Handle.ToUpperInvariant()))
                {
                    frames.Add(row);
                }
            }
            List<AlignShapeReason> ignored =
                new List<AlignShapeReason>();
            for (int index = 0;
                index < plan.IgnoredShapes.Count;
                index++)
            {
                AlignShapeReason item =
                    plan.IgnoredShapes[index];
                if (item != null && item.Shape != null &&
                    targetSet.ContainsKey(
                        item.Shape.Handle.ToUpperInvariant()))
                {
                    ignored.Add(item);
                }
            }
            List<ScanContour> unassigned =
                new List<ScanContour>();
            for (int index = 0;
                index < plan.UnassignedShapes.Count;
                index++)
            {
                ScanContour row = plan.UnassignedShapes[index];
                if (targetSet.ContainsKey(
                    row.Handle.ToUpperInvariant()))
                {
                    unassigned.Add(row);
                }
            }
            List<AlignShapeReason> skippedShapes =
                new List<AlignShapeReason>();
            for (int index = 0;
                index < plan.SkippedShapes.Count;
                index++)
            {
                AlignShapeReason item =
                    plan.SkippedShapes[index];
                if (item != null && item.Shape != null &&
                    targetSet.ContainsKey(
                        item.Shape.Handle.ToUpperInvariant()))
                {
                    skippedShapes.Add(item);
                }
            }
            for (int index = 0; index < ignored.Count; index++)
            {
                matched[ignored[index].Shape.Handle
                    .ToUpperInvariant()] = true;
            }
            for (int index = 0; index < unassigned.Count; index++)
            {
                matched[unassigned[index].Handle
                    .ToUpperInvariant()] = true;
            }
            for (int index = 0; index < frames.Count; index++)
            {
                matched[frames[index].Handle
                    .ToUpperInvariant()] = true;
            }
            for (int index = 0;
                index < skippedShapes.Count;
                index++)
            {
                matched[skippedShapes[index].Shape.Handle
                    .ToUpperInvariant()] = true;
            }
            foreach (KeyValuePair<string, bool> pair in targetSet)
            {
                if (contoursByHandle.ContainsKey(pair.Key))
                {
                    matched[pair.Key] = true;
                }
            }

            List<string> rejected = new List<string>();
            Dictionary<string, bool> missing =
                new Dictionary<string, bool>();
            foreach (KeyValuePair<string, bool> pair
                in selectedSet)
            {
                if (!contoursByHandle.ContainsKey(pair.Key))
                {
                    missing[pair.Key] = true;
                }
            }
            if (missing.Count > 0 &&
                selectionMode == "color")
            {
                int intersection = 0;
                foreach (KeyValuePair<string, bool> pair
                    in selectedSet)
                {
                    if (contoursByHandle.ContainsKey(pair.Key))
                    {
                        intersection++;
                    }
                }
                if (intersection > 0)
                {
                    Dictionary<string, bool> visible =
                        new Dictionary<string, bool>();
                    foreach (KeyValuePair<string, bool> pair
                        in selectedSet)
                    {
                        if (contoursByHandle.ContainsKey(pair.Key))
                        {
                            visible[pair.Key] = true;
                        }
                    }
                    selectedSet = visible;
                    missing.Clear();
                }
            }
            if (missing.Count > 0)
            {
                List<string> missingKeys = SortedKeys(missing);
                rejected.Add(
                    "\u9009\u4e2d\u7684\u5bf9\u8c61\u4e0d\u662f\u95ed\u5408\u591a\u6bb5\u7ebf\u6216\u5706\uff1a" +
                    string.Join(
                        ", ",
                        missingKeys.GetRange(
                            0,
                            Math.Min(12, missingKeys.Count))
                            .ToArray()));
            }
            List<ScanContour> openContours =
                new List<ScanContour>();
            List<string> selectedKeys =
                SortedKeys(selectedSet);
            for (int index = 0;
                index < selectedKeys.Count;
                index++)
            {
                string handle = selectedKeys[index];
                ScanContour row;
                if (contoursByHandle.TryGetValue(
                    handle, out row) && !row.Closed)
                {
                    openContours.Add(row);
                }
            }
            for (int index = 0;
                index < openContours.Count;
                index++)
            {
                matched[openContours[index].Handle
                    .ToUpperInvariant()] = true;
            }
            if (openContours.Count > 0)
            {
                List<string> handles = new List<string>();
                for (int index = 0;
                    index < Math.Min(12, openContours.Count);
                    index++)
                {
                    handles.Add(openContours[index].Handle);
                }
                rejected.Add(
                    "\u9009\u4e2d\u7684\u591a\u6bb5\u7ebf\u6ca1\u6709\u95ed\u5408\uff1a" +
                    string.Join(", ", handles.ToArray()));
            }
            if (frames.Count > 0 &&
                selectionMode != "color")
            {
                List<string> selectedFrames =
                    new List<string>();
                for (int index = 0;
                    index < frames.Count;
                    index++)
                {
                    string handle =
                        frames[index].Handle.ToUpperInvariant();
                    if (selectedSet.ContainsKey(handle))
                    {
                        selectedFrames.Add(frames[index].Handle);
                    }
                }
                if (selectedFrames.Count > 0)
                {
                    List<string> limited =
                        new List<string>();
                    for (int index = 0;
                        index < Math.Min(
                            12, selectedFrames.Count);
                        index++)
                    {
                        limited.Add(selectedFrames[index]);
                    }
                    rejected.Add(
                        "\u9009\u4e2d\u7684\u5bf9\u8c61\u662f\u5916\u6846\uff0c\u4e0d\u80fd\u4f5c\u4e3a\u4ea7\u54c1\u5bf9\u9f50\uff1a" +
                        string.Join(", ", limited.ToArray()));
                }
            }
            if (ignored.Count > 0 &&
                selectionMode != "color")
            {
                List<string> selectedIgnored =
                    new List<string>();
                for (int index = 0;
                    index < ignored.Count;
                    index++)
                {
                    ScanContour shape =
                        ignored[index].Shape;
                    if (selectedSet.ContainsKey(
                        shape.Handle.ToUpperInvariant()))
                    {
                        selectedIgnored.Add(shape.Handle);
                    }
                }
                if (selectedIgnored.Count > 0)
                {
                    List<string> limited =
                        new List<string>();
                    for (int index = 0;
                        index < Math.Min(
                            12, selectedIgnored.Count);
                        index++)
                    {
                        limited.Add(selectedIgnored[index]);
                    }
                    rejected.Add(
                        "\u9009\u4e2d\u7684\u5bf9\u8c61\u88ab\u8bc6\u522b\u4e3a\u8f85\u52a9\u8f6e\u5ed3\uff1a" +
                        string.Join(", ", limited.ToArray()));
                }
            }
            bool hasFarUnlabeled = false;
            for (int index = 0;
                index < ignored.Count;
                index++)
            {
                if (IsPromoteReason(ignored[index].Reason))
                {
                    hasFarUnlabeled = true;
                    break;
                }
            }
            if (targetSet.Count == 0)
            {
                rejected.Add(
                    "\u5168\u56fe\u6ca1\u6709\u4e0e\u9009\u4e2d\u5bf9\u8c61\u540c\u8272\u7684\u95ed\u5408\u591a\u6bb5\u7ebf\u6216\u5706");
            }
            if (selectedGroups.Count == 0 &&
                unassigned.Count == 0 &&
                !hasFarUnlabeled)
            {
                rejected.Add(
                    "\u540c\u8272\u56fe\u5f62\u6ca1\u6709\u5173\u8054\u5230\u4ea7\u54c1\u7f16\u53f7");
            }

            plan.Groups = selectedGroups;
            plan.Frames = frames;
            plan.IgnoredShapes = ignored;
            plan.UnassignedShapes = unassigned;
            plan.SkippedShapes = skippedShapes;
            plan.SkippedTexts = new List<AlignTextReason>();
            plan.LabelsTotal = selectedGroups.Count;
            plan.PiecesTotal = matchedTotal.HasValue
                ? matchedTotal.Value
                : matched.Count;
            plan.SelectionMode = selectionMode;
            plan.SelectedTotal = selectedSet.Count;
            plan.SelectedHandles = SortedKeys(selectedSet);
            plan.BaselineHandles =
                new List<string>(plan.SelectedHandles);
            List<int> baselineColors =
                new List<int>(baselineSet.Keys);
            baselineColors.Sort();
            plan.BaselineColors = baselineColors;
            plan.MatchedTotal = matchedTotal.HasValue
                ? matchedTotal.Value
                : matched.Count;
            plan.SelectionRejected = rejected;
        }
    }
}
