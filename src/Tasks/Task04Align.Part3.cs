using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task04Align
    {
        private sealed class DqInteractivePick
        {
            public bool Canceled;
            public bool Success;
            public string Message;
            public List<int> BaselineColors;
            public string LabelHandle;
            public List<string> RegionHandles;

            // V2 Source: src/autocut_align.py:26-440 (3-step pick state)
            public DqInteractivePick()
            {
                Message = "";
                BaselineColors = new List<int>();
                LabelHandle = "";
                RegionHandles = new List<string>();
            }
        }

        // V2 Source: src/autocut_align.py:26-29 + 350-405 (3-step interactive selection)
        private static DqInteractivePick CollectInteractiveSelection(
            Document document,
            string cleanLayer,
            string alignLayer,
            List<string> excludedLayers)
        {
            DqInteractivePick result = new DqInteractivePick();
            Editor editor = document.Editor;
            if (editor == null)
            {
                result.Message = "【水平对齐】AutoCAD 编辑器不可用。";
                return result;
            }

            List<string> excludedWithAlign = BuildExcludedLayers(
                cleanLayer, excludedLayers);
            AddLayerCaseInsensitive(excludedWithAlign, alignLayer);
            SelectionFilter excludeWithAlignFilter =
                BuildExcludeLayerSelectionFilter(excludedWithAlign);

            // Step 1/3: pick color reference entities
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions colorOptions =
                CadSelectionGuard.CreateSelectionOptions(
                    "【水平对齐 第1步/共3步】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】下一步: ",
                    "请点选要取消的基准图形: ");
            PromptSelectionResult colorPick = excludeWithAlignFilter != null
                ? editor.GetSelection(colorOptions, excludeWithAlignFilter)
                : editor.GetSelection(colorOptions);
            if (colorPick.Status == PromptStatus.Cancel ||
                colorPick.Status == PromptStatus.None)
            {
                result.Canceled = true;
                result.Message = "【水平对齐】已取消，图纸未修改。";
                return result;
            }
            if (colorPick.Status != PromptStatus.OK ||
                colorPick.Value == null ||
                colorPick.Value.Count == 0)
            {
                result.Canceled = true;
                result.Message = "【水平对齐】已取消，图纸未修改。";
                return result;
            }
            List<int> baselineColors = ExtractBaselineColors(
                document.Database,
                colorPick.Value.GetObjectIds(),
                cleanLayer,
                alignLayer,
                excludedLayers);
            if (baselineColors.Count == 0)
            {
                result.Message =
                    "【水平对齐】未选到有效的基准图形颜色，图纸未修改。";
                return result;
            }
            result.BaselineColors = baselineColors;
            PluginLog.Info(
                "Task04Align: baseline effective colors = " +
                FormatColorList(baselineColors));

            // Step 2/3: pick one reference label (TEXT/MTEXT); warn and re-pick if multiple selected
            string pickedLabelHandle = "";
            string pickedLabelLayer = "";
            string pickedLabelType = "";
            int pickedLabelEffColor = 7;
            SelectionFilter labelFilter = BuildLabelSelectionFilter(cleanLayer);
            PromptSelectionOptions labelOptions =
                CadSelectionGuard.CreateSelectionOptions(
                    "【水平对齐 第2步/共3步】请点选一个参考编号文字（TEXT/MTEXT），选完按【回车/空格】确认，按 Esc 取消: ",
                    "请点选要取消的参考编号文字: ");
            while (true)
            {
                CadSelectionGuard.ClearImpliedSelection(editor);
                PromptSelectionResult labelPick =
                    editor.GetSelection(labelOptions, labelFilter);
                if (labelPick.Status == PromptStatus.Cancel ||
                    labelPick.Status == PromptStatus.None)
                {
                    result.Canceled = true;
                    result.Message = "【水平对齐】已取消，图纸未修改。";
                    return result;
                }
                if (labelPick.Status != PromptStatus.OK ||
                    labelPick.Value == null ||
                    labelPick.Value.Count == 0)
                {
                    result.Message =
                        "【水平对齐】未选择参考编号文字，图纸未修改。";
                    return result;
                }
                int validLabelCount;
                pickedLabelHandle = ExtractFirstValidLabel(
                    document.Database,
                    labelPick.Value.GetObjectIds(),
                    cleanLayer,
                    out pickedLabelLayer,
                    out pickedLabelType,
                    out pickedLabelEffColor,
                    out validLabelCount);
                if (validLabelCount == 0 || pickedLabelHandle.Length == 0)
                {
                    PluginLog.CadMessage(
                        editor,
                        "选中的对象不是有效的 TEXT/MTEXT 编号文字，请重新选择 1 个参考编号文字（按 Esc 取消）。");
                    continue;
                }
                if (validLabelCount > 1)
                {
                    PluginLog.CadMessage(
                        editor,
                        "检测到选中了多个编号文字（" +
                        validLabelCount.ToString(CultureInfo.InvariantCulture) +
                        " 个），请只选择 1 个参考编号文字并按回车确认。");
                    continue;
                }
                break;
            }
            result.LabelHandle = pickedLabelHandle;
            PluginLog.Info(
                "Task04Align: reference label handle=" + pickedLabelHandle +
                ", layer=" + pickedLabelLayer +
                ", type=" + pickedLabelType +
                ", effColor=" + pickedLabelEffColor.ToString(
                    CultureInfo.InvariantCulture));

            // Step 3/3: box-select target region (contours + labels)
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions regionOptions =
                CadSelectionGuard.CreateSelectionOptions(
                    "【水平对齐 第3步/共3步】请框选要水平对齐的图形区域（含编号文字），框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                    "请从区域中移除图形: ");
            PromptSelectionResult regionPick = excludeWithAlignFilter != null
                ? editor.GetSelection(regionOptions, excludeWithAlignFilter)
                : editor.GetSelection(regionOptions);
            if (regionPick.Status == PromptStatus.Cancel ||
                regionPick.Status == PromptStatus.None)
            {
                result.Canceled = true;
                result.Message = "【水平对齐】已取消，图纸未修改。";
                return result;
            }
            if (regionPick.Status != PromptStatus.OK ||
                regionPick.Value == null ||
                regionPick.Value.Count == 0)
            {
                result.Success = true;
                result.Message =
                    "【水平对齐】框选区域内没有有效图形，图纸未修改。";
                return result;
            }
            List<string> regionHandles = FilterSelectionIds(
                document.Database,
                regionPick.Value.GetObjectIds(),
                cleanLayer,
                alignLayer,
                excludedLayers);
            result.RegionHandles = regionHandles;
            result.Success = true;
            if (regionHandles.Count == 0)
            {
                result.Message =
                    "【水平对齐】框选区域内没有有效图形，图纸未修改。";
                return result;
            }
            PluginLog.CadRunning();
            PluginLog.Info(
                "Task04Align: picked region entity count = " +
                regionHandles.Count.ToString(CultureInfo.InvariantCulture));
            return result;
        }

        // V2 Source: src/autocut_sel_lisp.py:124-135 (extract deduplicated effective colors)
        private static List<int> ExtractBaselineColors(
            Database database,
            ObjectId[] objectIds,
            string cleanLayer,
            string alignLayer,
            List<string> excludedLayers)
        {
            List<int> colors = new List<int>();
            if (objectIds == null || objectIds.Length == 0)
            {
                return colors;
            }
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    excludedLayers);
                for (int index = 0;
                    index < objectIds.Length; index++)
                {
                    Entity entity = transaction.GetObject(
                        objectIds[index],
                        OpenMode.ForRead) as Entity;
                    if (entity == null ||
                        layerFilter.IsEntityBlocked(entity) ||
                        XDataIc.IsIsolated(entity))
                    {
                        continue;
                    }
                    if (string.Equals(
                        (entity.Layer ?? "").Trim(),
                        alignLayer,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    int effColor = ResolveEffectiveColor(
                        entity, layerFilter);
                    if (effColor >= 0 && !colors.Contains(effColor))
                    {
                        colors.Add(effColor);
                    }
                }
                transaction.Commit();
            }
            return colors;
        }

        // V2 Source: src/autocut_align.py:117-135 (extract first valid TEXT/MTEXT and count all valid labels)
        private static string ExtractFirstValidLabel(
            Database database,
            ObjectId[] objectIds,
            string cleanLayer,
            out string labelLayer,
            out string labelType,
            out int labelEffColor,
            out int validCount)
        {
            labelLayer = "";
            labelType = "";
            labelEffColor = 7;
            validCount = 0;
            if (objectIds == null || objectIds.Length == 0)
            {
                return "";
            }
            string pickedHandle = "";
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    null);
                for (int index = 0;
                    index < objectIds.Length; index++)
                {
                    Entity entity = transaction.GetObject(
                        objectIds[index],
                        OpenMode.ForRead) as Entity;
                    if (entity == null ||
                        layerFilter.IsEntityBlocked(entity) ||
                        XDataIc.IsIsolated(entity))
                    {
                        continue;
                    }
                    if (!(entity is DBText) && !(entity is MText))
                    {
                        continue;
                    }
                    string handle;
                    try
                    {
                        handle = entity.Handle.ToString()
                            .Trim().ToUpperInvariant();
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "Task04Align: unable to read label handle: " +
                            ex.Message);
                        continue;
                    }
                    if (handle.Length > 0 && !seen.ContainsKey(handle))
                    {
                        seen[handle] = true;
                        validCount++;
                        if (pickedHandle.Length == 0)
                        {
                            pickedHandle = handle;
                            labelLayer = (entity.Layer ?? "").Trim();
                            labelType = entity is MText
                                ? "AcDbMText"
                                : "AcDbText";
                            labelEffColor = ResolveEffectiveColor(
                                entity, layerFilter);
                        }
                    }
                }
                transaction.Commit();
            }
            return pickedHandle;
        }

        // V2 Source: src/autocut_align.py:92-104 + src/infra/cad/scanner.py:195-230
        private static int ResolveEffectiveColor(
            Entity entity,
            LayerFilter layerFilter)
        {
            if (entity == null)
            {
                return 7;
            }
            int rawColor = entity.ColorIndex;
            if (rawColor == 0)
            {
                return 7;
            }
            if (rawColor == 256)
            {
                LayerInfo info = layerFilter.GetLayerInfo(entity.Layer);
                return info.Aci > 0 ? info.Aci : 7;
            }
            return Math.Abs(rawColor);
        }

        // V2 Source: src/cad_runtime.py (lisp_ssget_exclude_layer_filter)
        private static SelectionFilter BuildExcludeLayerSelectionFilter(
            List<string> excludedLayers)
        {
            List<string> cleaned = CleanLayerList(excludedLayers);
            if (cleaned.Count == 0)
            {
                return null;
            }
            TypedValue[] values = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<NOT"),
                new TypedValue(
                    (int)DxfCode.LayerName,
                    string.Join(",", cleaned.ToArray())),
                new TypedValue((int)DxfCode.Operator, "NOT>")
            };
            return new SelectionFilter(values);
        }

        // V2 Source: src/autocut_align.py:118-139 (TEXT/MTEXT filter excluding cleanLayer)
        private static SelectionFilter BuildLabelSelectionFilter(
            string cleanLayer)
        {
            List<TypedValue> values = new List<TypedValue>();
            values.Add(new TypedValue(
                (int)DxfCode.Start, "TEXT,MTEXT"));
            string clean = (cleanLayer ?? "").Trim();
            if (clean.Length > 0)
            {
                values.Add(new TypedValue(
                    (int)DxfCode.Operator, "<NOT"));
                values.Add(new TypedValue(
                    (int)DxfCode.LayerName, clean));
                values.Add(new TypedValue(
                    (int)DxfCode.Operator, "NOT>"));
            }
            return new SelectionFilter(values.ToArray());
        }

        // V2 Source: src/autocut_align.py:183-249 (selection filtering)
        private static List<string> FilterSelectionIds(
            Database database,
            ObjectId[] objectIds,
            string cleanLayer,
            string alignLayer,
            List<string> excludedLayers)
        {
            List<string> handles = new List<string>();
            if (objectIds == null || objectIds.Length == 0)
            {
                return handles;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    excludedLayers);
                for (int index = 0;
                    index < objectIds.Length; index++)
                {
                    Entity entity = transaction.GetObject(
                        objectIds[index],
                        OpenMode.ForRead) as Entity;
                    if (entity == null ||
                        layerFilter.IsEntityBlocked(entity) ||
                        XDataIc.IsIsolated(entity))
                    {
                        continue;
                    }
                    if (string.Equals(
                        (entity.Layer ?? "").Trim(),
                        alignLayer,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    string handle;
                    try
                    {
                        handle = entity.Handle.ToString()
                            .Trim().ToUpperInvariant();
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "Task04Align: unable to read pick handle: " +
                            ex.Message);
                        continue;
                    }
                    if (handle.Length > 0 &&
                        !seen.ContainsKey(handle))
                    {
                        seen[handle] = true;
                        handles.Add(handle);
                    }
                }
                transaction.Commit();
            }
            return handles;
        }

        // V2 Source: src/autocut_align.py:413-473 (strict region filter for scan)
        private static void FilterScanToRegion(
            ScanData scan,
            Dictionary<string, bool> regionSet,
            string refLabelHandle,
            string cleanLayer,
            string alignLayer,
            List<string> excludedLayers)
        {
            if (scan == null || regionSet == null)
            {
                return;
            }
            Dictionary<string, bool> excludedUpper =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            string cleanTrim = (cleanLayer ?? "").Trim();
            if (cleanTrim.Length > 0)
            {
                excludedUpper[cleanTrim] = true;
            }
            if (excludedLayers != null)
            {
                for (int i = 0; i < excludedLayers.Count; i++)
                {
                    string l = (excludedLayers[i] ?? "").Trim();
                    if (l.Length > 0)
                    {
                        excludedUpper[l] = true;
                    }
                }
            }
            string refUpper = (refLabelHandle ?? "").Trim().ToUpperInvariant();

            if (scan.Texts != null)
            {
                List<ScanText> keptTexts = new List<ScanText>();
                for (int i = 0; i < scan.Texts.Count; i++)
                {
                    ScanText row = scan.Texts[i];
                    if (row == null)
                    {
                        continue;
                    }
                    string h = (row.Handle ?? "").Trim().ToUpperInvariant();
                    if (h.Length == 0)
                    {
                        continue;
                    }
                    bool inRegion = regionSet.ContainsKey(h);
                    bool isRefLabel = refUpper.Length > 0 &&
                        string.Equals(h, refUpper, StringComparison.OrdinalIgnoreCase);
                    if (inRegion || isRefLabel)
                    {
                        keptTexts.Add(row);
                    }
                }
                scan.Texts = keptTexts;
            }

            if (scan.Contours != null)
            {
                List<ScanContour> keptContours = new List<ScanContour>();
                for (int i = 0; i < scan.Contours.Count; i++)
                {
                    ScanContour row = scan.Contours[i];
                    if (row == null)
                    {
                        continue;
                    }
                    string h = (row.Handle ?? "").Trim().ToUpperInvariant();
                    if (h.Length == 0 || !regionSet.ContainsKey(h))
                    {
                        continue;
                    }
                    string layer = (row.Layer ?? "").Trim();
                    if (string.Equals(layer, alignLayer, StringComparison.OrdinalIgnoreCase) ||
                        excludedUpper.ContainsKey(layer))
                    {
                        continue;
                    }
                    keptContours.Add(row);
                }
                scan.Contours = keptContours;
            }
        }

        // V2 Source: src/autocut_align.py:251-260 + 380-405 (matching closed contours)
        private static List<string> CollectMatchingRegionContours(
            ScanData scan,
            Dictionary<string, bool> regionSet,
            List<int> baselineColors,
            string alignLayer,
            List<string> excludedLayers)
        {
            List<string> handles = new List<string>();
            if (scan == null || scan.Contours == null || regionSet == null)
            {
                return handles;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> excludedUpper =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            if (excludedLayers != null)
            {
                for (int i = 0; i < excludedLayers.Count; i++)
                {
                    string l = (excludedLayers[i] ?? "").Trim();
                    if (l.Length > 0)
                    {
                        excludedUpper[l] = true;
                    }
                }
            }
            bool filterByColor = baselineColors != null &&
                baselineColors.Count > 0;
            for (int i = 0; i < scan.Contours.Count; i++)
            {
                ScanContour row = scan.Contours[i];
                if (row == null || !row.Closed)
                {
                    continue;
                }
                if (!IsAlignContourType(row.EType))
                {
                    continue;
                }
                string h = (row.Handle ?? "").Trim().ToUpperInvariant();
                if (h.Length == 0 || !regionSet.ContainsKey(h) ||
                    seen.ContainsKey(h))
                {
                    continue;
                }
                string layer = (row.Layer ?? "").Trim();
                if (string.Equals(layer, alignLayer, StringComparison.OrdinalIgnoreCase) ||
                    excludedUpper.ContainsKey(layer))
                {
                    continue;
                }
                if (filterByColor)
                {
                    int eff = LabelsAndProbe.EffectiveColor(row);
                    if (!baselineColors.Contains(eff))
                    {
                        continue;
                    }
                }
                seen[h] = true;
                handles.Add(h);
            }
            return handles;
        }

        // V2 Source: src/autocut_align.py:251-260
        private static bool IsAlignContourType(string etype)
        {
            string t = (etype ?? "").Trim().ToUpperInvariant();
            return t == "ACDBPOLYLINE" ||
                t == "ACDBCIRCLE" ||
                t == "ACDB2DPOLYLINE" ||
                t == "LWPOLYLINE" ||
                t == "CIRCLE" ||
                t == "POLYLINE";
        }

        // V2 Source: src/autocut_align.py:283-889
        private static Dictionary<string, bool> BuildHandleSet(
            List<string> handles)
        {
            Dictionary<string, bool> map =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            if (handles == null)
            {
                return map;
            }
            for (int i = 0; i < handles.Count; i++)
            {
                string h = (handles[i] ?? "").Trim().ToUpperInvariant();
                if (h.Length > 0)
                {
                    map[h] = true;
                }
            }
            return map;
        }

        // V2 Source: src/autocut_align.py:283-889
        private static bool ContainsHandleIgnoreCase(
            List<string> handles,
            string target)
        {
            if (handles == null || string.IsNullOrEmpty(target))
            {
                return false;
            }
            for (int i = 0; i < handles.Count; i++)
            {
                if (string.Equals(
                    handles[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/autocut_align.py:283-889
        private static List<string> CleanLayerList(List<string> rawLayers)
        {
            List<string> result = new List<string>();
            if (rawLayers == null)
            {
                return result;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawLayers.Count; i++)
            {
                string layer = (rawLayers[i] ?? "").Trim();
                if (layer.Length > 0 && !seen.ContainsKey(layer))
                {
                    seen[layer] = true;
                    result.Add(layer);
                }
            }
            return result;
        }

        // V2 Source: src/autocut_align.py:34-41 (_color_text)
        private static string FormatColorList(List<int> colors)
        {
            if (colors == null || colors.Count == 0)
            {
                return "";
            }
            string[] parts = new string[colors.Count];
            for (int i = 0; i < colors.Count; i++)
            {
                parts[i] = colors[i].ToString(CultureInfo.InvariantCulture);
            }
            return string.Join(",", parts);
        }

        // V2 Source: src/autocut_align.py:224-248 (_label_filter_from_scan)
        private static KeyValueMap BuildLabelFilter(
            ScanData scan,
            string handle,
            out string problem)
        {
            problem = "";
            string normalized = (handle ?? "")
                .Trim().ToUpperInvariant();
            ScanText row = null;
            if (scan != null && scan.Texts != null)
            {
                for (int index = 0;
                    index < scan.Texts.Count; index++)
                {
                    ScanText candidate = scan.Texts[index];
                    if (candidate != null &&
                        string.Equals(
                            (candidate.Handle ?? "")
                                .Trim().ToUpperInvariant(),
                            normalized,
                            StringComparison.Ordinal))
                    {
                        row = candidate;
                        break;
                    }
                }
            }
            if (row == null)
            {
                problem =
                    "【水平对齐】选中的对象不在当前图纸扫描结果中，请重新选择编号文字。";
                return new KeyValueMap();
            }
            if (!string.Equals(row.EType, "AcDbText",
                    StringComparison.Ordinal) &&
                !string.Equals(row.EType, "AcDbMText",
                    StringComparison.Ordinal))
            {
                problem =
                    "【水平对齐】选中的对象不是 TEXT/MTEXT 编号文字。";
                return new KeyValueMap();
            }
            string raw = row.Raw;
            string label = raw != null && raw.Length > 0
                ? LabelsAndProbe.ExtractLabel(raw)
                : row.Label;
            if (string.IsNullOrEmpty(label) &&
                !string.IsNullOrEmpty(raw) &&
                LabelsAndProbe.IsProductNumber(raw, null))
            {
                label = LabelsAndProbe.ExtractAnyLabel(raw);
            }
            if (string.IsNullOrEmpty(label))
            {
                problem =
                    "【水平对齐】选中的对象是零件标题或说明文字，不是产品编号，请重新选择。";
                return new KeyValueMap();
            }
            KeyValueMap filter = new KeyValueMap();
            filter["handle"] = normalized;
            filter["etype"] = "";
            filter["effective_color"] =
                LabelsAndProbe.EffectiveColor(row);
            filter["allow_any_text"] = true;
            filter["picked_label"] = label;
            return filter;
        }

        // V2 Source: src/autocut_align.py:283-889 (plan item conversion)
        private static List<DqApplyItemResult> BuildPlannedItems(
            AlignLayout layout)
        {
            List<DqApplyItemResult> items =
                new List<DqApplyItemResult>();
            if (layout == null || layout.Items == null)
            {
                return items;
            }
            for (int index = 0;
                index < layout.Items.Count; index++)
            {
                AlignLayoutItem source = layout.Items[index];
                DqApplyItemResult row =
                    new DqApplyItemResult();
                row.Order = source.Order;
                row.Label = source.Label ?? "";
                row.HasLabel = source.HasLabel;
                row.AutoLabel = source.AutoLabel;
                row.ShapeCenterX =
                    source.ShapeCenterX.HasValue
                        ? source.ShapeCenterX.Value : 0.0;
                if (source.ShapeTarget.HasValue)
                {
                    BBox target = source.ShapeTarget.Value;
                    row.Left = target.X0;
                    row.Bottom = target.Y0;
                    row.Right = target.X1;
                    row.Top = target.Y1;
                }
                if (source.LabelTarget.HasValue)
                {
                    row.LabelX =
                        source.LabelTarget.Value.X;
                    row.LabelY =
                        source.LabelTarget.Value.Y;
                }
                for (int memberIndex = 0;
                    memberIndex < source.Members.Count;
                    memberIndex++)
                {
                    ScanContour member =
                        source.Members[memberIndex];
                    if (member != null &&
                        !string.IsNullOrEmpty(member.Handle))
                    {
                        row.SourceHandles.Add(member.Handle);
                        items.Add(row);
                        row = new DqApplyItemResult();
                        row.Order = source.Order;
                        row.Label = source.Label ?? "";
                        row.HasLabel = source.HasLabel;
                        row.AutoLabel = source.AutoLabel;
                        row.ShapeCenterX =
                            source.ShapeCenterX.HasValue
                                ? source.ShapeCenterX.Value : 0.0;
                        if (source.ShapeTarget.HasValue)
                        {
                            BBox target2 = source.ShapeTarget.Value;
                            row.Left = target2.X0;
                            row.Bottom = target2.Y0;
                            row.Right = target2.X1;
                            row.Top = target2.Y1;
                        }
                        if (source.LabelTarget.HasValue)
                        {
                            row.LabelX =
                                source.LabelTarget.Value.X;
                            row.LabelY =
                                source.LabelTarget.Value.Y;
                        }
                    }
                }
                if (row.Order == 0 &&
                    row.SourceHandles.Count == 0 &&
                    row.Label.Length == 0)
                {
                    row = new DqApplyItemResult();
                    row.Order = source.Order;
                    row.Label = source.Label ?? "";
                    row.HasLabel = source.HasLabel;
                    row.AutoLabel = source.AutoLabel;
                    row.ShapeCenterX =
                        source.ShapeCenterX.HasValue
                            ? source.ShapeCenterX.Value : 0.0;
                    if (source.ShapeTarget.HasValue)
                    {
                        BBox target3 = source.ShapeTarget.Value;
                        row.Left = target3.X0;
                        row.Bottom = target3.Y0;
                        row.Right = target3.X1;
                        row.Top = target3.Y1;
                    }
                    if (source.LabelTarget.HasValue)
                    {
                        row.LabelX =
                            source.LabelTarget.Value.X;
                        row.LabelY =
                            source.LabelTarget.Value.Y;
                    }
                    items.Add(row);
                }
                else if (row.SourceHandles.Count == 0)
                {
                    items.Add(row);
                }
            }
            return items;
        }

        // V2 Source: src/autocut_align.py:262-282 (_print_plan)
        private static int CountPlannedShapes(AlignLayout layout)
        {
            if (layout == null || layout.Items == null)
            {
                return 0;
            }
            int total = 0;
            for (int index = 0;
                index < layout.Items.Count; index++)
            {
                total += layout.Items[index].Members.Count;
            }
            return total;
        }

        // V2 Source: src/autocut_align.py:262-282 (_print_plan)
        private static int CountPlannedLabels(AlignLayout layout)
        {
            if (layout == null || layout.Items == null)
            {
                return 0;
            }
            int total = 0;
            for (int index = 0;
                index < layout.Items.Count; index++)
            {
                AlignLayoutItem item = layout.Items[index];
                if (item.HasLabel || IsAutoLabel(item))
                {
                    total++;
                }
            }
            return total;
        }

        // V2 Source: src/align_cad.py:406-623 (align options copy)
        private static AlignOptions CloneAlignOptions(
            AlignOptions source)
        {
            AlignOptions copy = new AlignOptions();
            if (source == null)
            {
                return copy;
            }
            copy.AlignLayer = source.AlignLayer;
            copy.BaselineColors = source.BaselineColors != null
                ? new List<int>(source.BaselineColors)
                : new List<int>();
            copy.SelectedHandles =
                source.SelectedHandles != null
                    ? new List<string>(
                        source.SelectedHandles)
                    : new List<string>();
            copy.MinArea = source.MinArea;
            copy.MinContourSize = source.MinContourSize;
            copy.MaxLabelGap = source.MaxLabelGap;
            copy.JoinTol = source.JoinTol;
            copy.FrameArea = source.FrameArea;
            copy.LayoutPianFeatures =
                source.LayoutPianFeatures;
            copy.CleanLayer = source.CleanLayer;
            copy.HorizontalResultLayers =
                source.HorizontalResultLayers != null
                    ? new List<string>(
                        source.HorizontalResultLayers)
                    : new List<string>();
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
            copy.AlignBottomOffset =
                source.AlignBottomOffset;
            copy.AlignTopOffset = source.AlignTopOffset;
            copy.AlignRightOffset =
                source.AlignRightOffset;
            copy.AlignLeftOffset =
                source.AlignLeftOffset;
            copy.ExpandLabelQuantity =
                source.ExpandLabelQuantity;
            copy.MaxLabelQuantity =
                source.MaxLabelQuantity;
            copy.AlignQuantityUnits =
                source.AlignQuantityUnits;
            copy.AlignUnlabeledMode =
                source.AlignUnlabeledMode;
            copy.AlignAutoLabelColor =
                source.AlignAutoLabelColor;
            copy.AlignAutoLabelPrefix =
                source.AlignAutoLabelPrefix;
            return copy;
        }

        // V2 Source: src/cad_runtime.py:373-405 (layer isolation)
        private static string ValidateLayerIsolation(
            string alignLayer,
            string cleanLayer,
            List<string> extraLayers)
        {
            if (string.Equals(
                alignLayer,
                cleanLayer,
                StringComparison.OrdinalIgnoreCase))
            {
                return "【水平对齐】输出图层不能与杂质隔离层相同。";
            }
            // V2 Source: src/autocut_align.py:329 — V2 includes align_layer in
            // excluded_layers during input scanning so previous outputs are not
            // re-selected as inputs. Do not reject that here.
            return "";
        }

        // V2 Source: src/cad_runtime.py:373-405 (excluded layers)
        private static List<string> BuildExcludedLayers(
            string cleanLayer,
            List<string> extraLayers)
        {
            List<string> layers = new List<string>();
            AddLayerCaseInsensitive(layers, cleanLayer);
            if (extraLayers != null)
            {
                for (int index = 0;
                    index < extraLayers.Count; index++)
                {
                    AddLayerCaseInsensitive(
                        layers, extraLayers[index]);
                }
            }
            return layers;
        }

        // V2 Source: src/autocut_align.py:283-889 (layer name)
        private static string NormalizeLayerName(
            string value,
            string fallback)
        {
            string text = (value ?? "").Trim();
            if (text.Length == 0)
            {
                text = (fallback ?? "").Trim();
            }
            return text;
        }

        // V2 Source: src/autocut_align.py:224-248 (label filter)
        private static bool IsAutoLabel(AlignLayoutItem item)
        {
            return item != null && item.AutoLabel &&
                !string.IsNullOrEmpty(item.Label);
        }

        // V2 Source: src/autocut_align.py:283-889 (handle cleanup)
        private static List<string> CleanHandles(
            List<string> rawHandles)
        {
            List<string> result = new List<string>();
            if (rawHandles == null)
            {
                return result;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            for (int index = 0;
                index < rawHandles.Count; index++)
            {
                string handle = (rawHandles[index] ?? "")
                    .Trim().ToUpperInvariant();
                if (handle.Length > 0 &&
                    !seen.ContainsKey(handle))
                {
                    seen[handle] = true;
                    result.Add(handle);
                }
            }
            return result;
        }

        // V2 Source: src/autocut_align.py:283-889 (baseline colors)
        private static List<int> CleanColors(
            List<int> rawColors)
        {
            List<int> result = new List<int>();
            if (rawColors == null)
            {
                return result;
            }
            for (int index = 0;
                index < rawColors.Count; index++)
            {
                int color = rawColors[index];
                if (color >= 0 && !result.Contains(color))
                {
                    result.Add(color);
                }
            }
            return result;
        }

        // V2 Source: src/autocut_align.py:249-260 (dedupe handle)
        private static void AddUniqueHandle(
            IList<string> handles,
            Dictionary<string, bool> seen,
            string rawHandle)
        {
            string handle = (rawHandle ?? "")
                .Trim().ToUpperInvariant();
            if (handle.Length == 0 ||
                seen.ContainsKey(handle))
            {
                return;
            }
            seen[handle] = true;
            handles.Add(handle);
        }

        // V2 Source: src/cad_runtime.py:373-405 (dedupe layer)
        private static void AddLayerCaseInsensitive(
            IList<string> layers,
            string rawLayer)
        {
            string layer = (rawLayer ?? "").Trim();
            if (layer.Length == 0)
            {
                return;
            }
            for (int index = 0; index < layers.Count; index++)
            {
                if (string.Equals(
                    layers[index],
                    layer,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            layers.Add(layer.ToUpperInvariant());
        }

        // V2 Source: src/autocut_align.py:283-889 (failure result)
        private static DqApplyResult Fail(
            DqApplyResult result,
            string message)
        {
            DqApplyResult target = result ??
                new DqApplyResult();
            target.Success = false;
            target.Applied = false;
            target.Message = message ?? "";
            if (!string.IsNullOrEmpty(target.Message))
            {
                target.Problems.Add(target.Message);
            }
            return target;
        }
    }
}
