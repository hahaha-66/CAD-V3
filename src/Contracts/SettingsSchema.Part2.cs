using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PureCS.Contracts
{
    public static partial class SettingsSchema
    {
        // V2 Source: src/contracts/settings_schema.py:446-456 (normalize_layout_meta_value)
        public static string NormalizeLayoutMetaValue(object value)
        {
            if (value == null)
            {
                return "";
            }
            string text = FormatObjectString(value)
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Trim();
            for (int i = 0; i < _LAYOUT_META_NONE_ALIASES.Length; i++)
            {
                if (text == _LAYOUT_META_NONE_ALIASES[i])
                {
                    return "";
                }
            }
            return text;
        }

        // V2 Source: src/contracts/settings_schema.py:463-478 (normalize_layout_meta_counts)
        public static Dictionary<string, int> NormalizeLayoutMetaCounts(object raw)
        {
            Dictionary<string, int> output = new Dictionary<string, int>(StringComparer.Ordinal);
            IDictionary dict = raw as IDictionary;
            if (dict == null)
            {
                return output;
            }
            foreach (DictionaryEntry entry in dict)
            {
                string key = NormalizeLayoutMetaValue(entry.Key);
                if (key.Length == 0)
                {
                    continue;
                }
                int cnt;
                if (!TryParsePythonInt(entry.Value, out cnt))
                {
                    continue;
                }
                if (cnt > 0)
                {
                    output[key] = cnt;
                }
            }
            return output;
        }

        // V2 Source: src/contracts/settings_schema.py:481-487 (record_layout_meta_usage)
        public static Dictionary<string, int> RecordLayoutMetaUsage(object counts, object value)
        {
            Dictionary<string, int> output = NormalizeLayoutMetaCounts(counts);
            string key = NormalizeLayoutMetaValue(value);
            if (key.Length > 0)
            {
                int prev;
                output.TryGetValue(key, out prev);
                output[key] = prev + 1;
            }
            return output;
        }

        private sealed class SortRow
        {
            public readonly int PrefixRank;
            public readonly int NegFreq;
            public readonly int Index;
            public readonly string Value;

            public SortRow(int prefixRank, int negFreq, int index, string value)
            {
                PrefixRank = prefixRank;
                NegFreq = negFreq;
                Index = index;
                Value = value;
            }
        }

        private static int CompareSortRows(SortRow a, SortRow b)
        {
            int cmp = a.PrefixRank.CompareTo(b.PrefixRank);
            if (cmp != 0) return cmp;
            cmp = a.NegFreq.CompareTo(b.NegFreq);
            if (cmp != 0) return cmp;
            cmp = a.Index.CompareTo(b.Index);
            if (cmp != 0) return cmp;
            return StringComparer.Ordinal.Compare(a.Value, b.Value);
        }

        // V2 Source: src/contracts/settings_schema.py:490-508 (sort_layout_meta_options)
        public static List<string> SortLayoutMetaOptions(
            IList items,
            object counts,
            string query,
            bool includeNone)
        {
            List<string> cleanItems = NormalizeLayoutMetaList(items, null);
            Dictionary<string, int> freq = NormalizeLayoutMetaCounts(counts);
            string q = NormalizeLayoutMetaValue(query).ToLowerInvariant();
            if (q.Length > 0)
            {
                List<SortRow> matched = new List<SortRow>();
                for (int i = 0; i < cleanItems.Count; i++)
                {
                    string val = cleanItems[i];
                    string low = val.ToLowerInvariant();
                    if (low.IndexOf(q, StringComparison.Ordinal) >= 0)
                    {
                        int prefixRank = low.StartsWith(q, StringComparison.Ordinal) ? 0 : 1;
                        int count;
                        freq.TryGetValue(val, out count);
                        matched.Add(new SortRow(prefixRank, -count, i, val));
                    }
                }
                matched.Sort(CompareSortRows);
                List<string> result = new List<string>(matched.Count);
                for (int i = 0; i < matched.Count; i++)
                {
                    result.Add(matched[i].Value);
                }
                return result;
            }

            List<SortRow> ordered = new List<SortRow>(cleanItems.Count);
            for (int i = 0; i < cleanItems.Count; i++)
            {
                string val = cleanItems[i];
                int count;
                freq.TryGetValue(val, out count);
                ordered.Add(new SortRow(0, -count, i, val));
            }
            ordered.Sort(CompareSortRows);
            List<string> outList = new List<string>(ordered.Count + (includeNone ? 1 : 0));
            if (includeNone)
            {
                outList.Add(LAYOUT_META_NONE_LABEL);
            }
            for (int i = 0; i < ordered.Count; i++)
            {
                outList.Add(ordered[i].Value);
            }
            return outList;
        }

        // V2 Source: src/contracts/settings_schema.py:511-513 (merge_layout_meta_lists)
        public static List<string> MergeLayoutMetaLists(IList existing, IList incoming)
        {
            List<object> merged = new List<object>();
            if (existing != null)
            {
                for (int i = 0; i < existing.Count; i++) merged.Add(existing[i]);
            }
            if (incoming != null)
            {
                for (int i = 0; i < incoming.Count; i++) merged.Add(incoming[i]);
            }
            return NormalizeLayoutMetaList(merged, null);
        }

        // V2 Source: src/contracts/settings_schema.py:516-525 (normalize_layout_meta_list)
        public static List<string> NormalizeLayoutMetaList(IList items, IList fallback)
        {
            List<string> result = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    string val = NormalizeLayoutMetaValue(items[i]);
                    if (val.Length > 0 && !seen.ContainsKey(val))
                    {
                        seen[val] = true;
                        result.Add(val);
                    }
                }
            }
            if (result.Count == 0 && fallback != null)
            {
                for (int i = 0; i < fallback.Count; i++)
                {
                    string val = NormalizeLayoutMetaValue(fallback[i]);
                    if (val.Length > 0 && !seen.ContainsKey(val))
                    {
                        seen[val] = true;
                        result.Add(val);
                    }
                }
            }
            return result;
        }

        // V2 Source: src/contracts/settings_schema.py:531-536 (_strip_meta_item_prefix)
        private static string StripMetaItemPrefix(string line)
        {
            string text = NormalizeLayoutMetaValue(line);
            if (text.Length == 0)
            {
                return "";
            }
            string stripped = _META_INDEX_PREFIX_RE.Replace(text, "", 1).Trim();
            return stripped.Length > 0 ? stripped : text;
        }

        // V2 Source: src/contracts/settings_schema.py:539-586 (parse_layout_meta_txt)
        public static Dictionary<string, List<string>> ParseLayoutMetaTxt(string text)
        {
            List<string> customers = new List<string>();
            List<string> materials = new List<string>();
            List<string> quantities = new List<string>();

            Dictionary<string, List<string>> sections = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            sections["customers"] = customers;
            sections["materials"] = materials;
            sections["quantities"] = quantities;

            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.Ordinal);
            headers["客户"] = "customers";
            headers["材质"] = "materials";
            headers["数量"] = "quantities";

            string current = null;
            string source = text ?? "";
            using (StringReader reader = new StringReader(source))
            {
                string rawLine;
                while ((rawLine = reader.ReadLine()) != null)
                {
                    string line = NormalizeLayoutMetaValue(rawLine);
                    if (line.Length == 0)
                    {
                        continue;
                    }
                    string headerKey = line.TrimEnd(':', '：').Trim();
                    string nextSection;
                    if (headers.TryGetValue(headerKey, out nextSection))
                    {
                        current = nextSection;
                        continue;
                    }
                    if (current == null)
                    {
                        continue;
                    }
                    if (current == "quantities")
                    {
                        string cleaned = StripMetaItemPrefix(line);
                        Match mRange = _META_QTY_RANGE_RE.Match(cleaned);
                        if (!mRange.Success)
                        {
                            mRange = _META_QTY_RANGE_RE.Match(line);
                        }
                        if (mRange.Success)
                        {
                            int start;
                            int end;
                            if (int.TryParse(mRange.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out start) &&
                                int.TryParse(mRange.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out end) &&
                                start <= end && (end - start) <= 10000)
                            {
                                for (int num = start; num <= end; num++)
                                {
                                    quantities.Add(num.ToString(CultureInfo.InvariantCulture));
                                }
                                continue;
                            }
                        }
                        if (cleaned.Length > 0)
                        {
                            quantities.Add(cleaned);
                        }
                    }
                    else
                    {
                        string cleaned = StripMetaItemPrefix(line);
                        if (cleaned.Length > 0)
                        {
                            sections[current].Add(cleaned);
                        }
                    }
                }
            }

            Dictionary<string, List<string>> result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            result["customers"] = NormalizeLayoutMetaList(customers, null);
            result["materials"] = NormalizeLayoutMetaList(materials, null);
            result["quantities"] = NormalizeLayoutMetaList(quantities, null);
            return result;
        }

        // V2 Source: src/contracts/settings_schema.py:589-601 (_is_contiguous_int_range)
        private static bool IsContiguousIntRange(List<string> values, out int start, out int end)
        {
            start = 0;
            end = 0;
            if (values == null || values.Count < 10)
            {
                return false;
            }
            int first = 0;
            for (int i = 0; i < values.Count; i++)
            {
                string v = values[i];
                if (v == null || !_RE_DIGITS_ONLY.IsMatch(v))
                {
                    return false;
                }
                int num;
                if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out num))
                {
                    return false;
                }
                if (i == 0)
                {
                    first = num;
                }
                else if (num != first + i)
                {
                    return false;
                }
            }
            start = first;
            end = first + values.Count - 1;
            return true;
        }

        // V2 Source: src/contracts/settings_schema.py:604-624 (format_layout_meta_txt)
        public static string FormatLayoutMetaTxt(IList customers, IList materials, IList quantities)
        {
            List<string> cList = NormalizeLayoutMetaList(customers, null);
            List<string> mList = NormalizeLayoutMetaList(materials, null);
            List<string> qList = NormalizeLayoutMetaList(quantities, null);
            List<string> lines = new List<string>();
            lines.Add("客户");
            for (int i = 0; i < cList.Count; i++)
            {
                lines.Add((i + 1).ToString(CultureInfo.InvariantCulture) + "、" + cList[i]);
            }
            lines.Add("");
            lines.Add("材质");
            for (int i = 0; i < mList.Count; i++)
            {
                lines.Add((i + 1).ToString(CultureInfo.InvariantCulture) + "、" + mList[i]);
            }
            lines.Add("");
            lines.Add("数量");
            int rangeStart;
            int rangeEnd;
            if (IsContiguousIntRange(qList, out rangeStart, out rangeEnd))
            {
                lines.Add(rangeStart.ToString(CultureInfo.InvariantCulture) + "到" + rangeEnd.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                for (int i = 0; i < qList.Count; i++)
                {
                    lines.Add((i + 1).ToString(CultureInfo.InvariantCulture) + "、" + qList[i]);
                }
            }
            return string.Join("\n", lines.ToArray()) + "\n";
        }

        // V2 Source: src/contracts/settings_schema.py:627-643 (load_layout_meta_file)
        public static Dictionary<string, List<string>> LoadLayoutMetaFile(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            string text = DecodeMetaText(raw);
            Dictionary<string, List<string>> parsed = ParseLayoutMetaTxt(text);
            if (parsed["customers"].Count == 0 &&
                parsed["materials"].Count == 0 &&
                parsed["quantities"].Count == 0)
            {
                throw new ArgumentException("未在文件中识别到有效的“客户 / 材质 / 数量”分组数据，请检查文件格式。");
            }
            return parsed;
        }

        private static string DecodeMetaText(byte[] raw)
        {
            UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
            try
            {
                string decoded = strictUtf8.GetString(raw);
                if (decoded.Length > 0 && decoded[0] == '\uFEFF')
                {
                    decoded = decoded.Substring(1);
                }
                return decoded;
            }
            catch (DecoderFallbackException)
            {
                Trace.TraceInformation("SettingsSchema: layout meta file is not strict UTF-8, trying GB18030/GBK.");
            }

            int[] codePages = new int[] { 54936, 936 };
            for (int i = 0; i < codePages.Length; i++)
            {
                try
                {
                    Encoding enc = Encoding.GetEncoding(
                        codePages[i],
                        EncoderFallback.ExceptionFallback,
                        DecoderFallback.ExceptionFallback);
                    return enc.GetString(raw);
                }
                catch (DecoderFallbackException)
                {
                    Trace.TraceInformation("SettingsSchema: decode with codepage " + codePages[i] + " failed.");
                }
                catch (NotSupportedException ex)
                {
                    Trace.TraceWarning("SettingsSchema: codepage " + codePages[i] + " not supported: " + ex.Message);
                }
                catch (ArgumentException ex)
                {
                    Trace.TraceWarning("SettingsSchema: codepage " + codePages[i] + " unavailable: " + ex.Message);
                }
            }

            UTF8Encoding replaceUtf8 = new UTF8Encoding(false, false);
            return replaceUtf8.GetString(raw);
        }

        // V2 Source: src/contracts/settings_schema.py:646-672 (save_layout_meta_file)
        public static void SaveLayoutMetaFile(string path, IList customers, IList materials, IList quantities)
        {
            string content = FormatLayoutMetaTxt(customers, materials, quantities).Replace("\n", "\r\n");
            byte[] rawBytes = new UTF8Encoding(false).GetBytes(content);
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory))
            {
                directory = ".";
            }
            string tempPath = Path.Combine(directory, ".layout-meta-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool tempCreated = false;
            try
            {
                using (FileStream fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    tempCreated = true;
                    fs.Write(rawBytes, 0, rawBytes.Length);
                    fs.Flush();
                    if (!FlushFileBuffers(fs.SafeFileHandle))
                    {
                        int err = Marshal.GetLastWin32Error();
                        throw new IOException("FlushFileBuffers failed (Win32 error " + err.ToString(CultureInfo.InvariantCulture) + ").");
                    }
                }
                if (!MoveFileEx(tempPath, fullPath, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException("MoveFileEx failed (Win32 error " + err.ToString(CultureInfo.InvariantCulture) + ").");
                }
                tempPath = null;
            }
            finally
            {
                if (tempPath != null && tempCreated && File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceError("SettingsSchema: failed to delete temp meta file '" + tempPath + "': " + ex.Message);
                    }
                }
            }
        }

        public const string DEFAULT_UI_WINDOW_DOCK = "right";

        public static string NormalizeWindowDock(string value)
        {
            if (value == null)
            {
                return DEFAULT_UI_WINDOW_DOCK;
            }
            string text = value.Trim().ToLowerInvariant();
            if (text == "left" || text == "center" || text == "right")
            {
                return text;
            }
            return DEFAULT_UI_WINDOW_DOCK;
        }

        // V2 Source: src/contracts/settings_schema.py:675-727 (_default_gui_settings)
        public static Dictionary<string, object> DefaultGuiSettings()
        {
            Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);
            values["inset_dist"] = INSET_DEFAULT_MM;
            values["inset_color"] = DIMENSION_LABEL_BY_COLOR[INSET_DEFAULT_COLOR];
            values["inset_layer"] = INSET_DEFAULT_LAYER;
            values["inset_scope"] = INSET_SCOPE_DEFAULT;
            values["cut_over_mm"] = CUT_DEFAULT_OVER_MM;
            values["cut_layer"] = CUT_DEFAULT_LAYER;
            values["align_layer"] = ALIGN_DEFAULT_LAYER;
            values["align_unlabeled_mode"] = ALIGN_UNLABELED_MODE_AUTO;
            values["align_auto_label_color"] = ALIGN_AUTO_LABEL_LABEL_BY_COLOR[ALIGN_AUTO_LABEL_DEFAULT_COLOR];
            values["align_auto_label_prefix"] = ALIGN_AUTO_LABEL_DEFAULT_PREFIX;
            values["align_expand_quantity"] = false;
            values["align_quantity_units"] = ALIGN_QUANTITY_DEFAULT_UNITS;
            values["layout_layer"] = LAYOUT_DEFAULT_LAYER;
            values["frame_layer"] = FRAME_DEFAULT_LAYER;
            values["dimension_layer"] = DIMENSION_DEFAULT_LAYER;
            values["clean_layer"] = CLEAN_DEFAULT_LAYER;
            values["use_clean_output_layer"] = false;
            values["clean_output_layer"] = CLEAN_OUTPUT_DEFAULT_LAYER;
            values["clean_mode"] = CLEAN_MODE_HIDE;
            values["clean_scope"] = CLEAN_SCOPE_REGION;
            values["clean_color"] = CLEAN_LABEL_BY_COLOR[CLEAN_DEFAULT_COLOR];
            values["pick_highlight_mode"] = PICK_HIGHLIGHT_DEFAULT_MODE;
            values["pick_highlight_color"] = PICK_HIGHLIGHT_LABEL_BY_COLOR[PICK_HIGHLIGHT_DEFAULT_COLOR];
            values["bh_closed_color"] = BH_LABEL_BY_COLOR[BH_DEFAULT_COLOR];
            values["bh_scope"] = BH_SCOPE_COLOR_LABEL;
            values["dimension_color"] = DIMENSION_LABEL_BY_COLOR[DIMENSION_DEFAULT_COLOR];
            values["dimension_text_height"] = DIMENSION_DEFAULT_TEXT_HEIGHT;
            values["dimension_decimals"] = DIMENSION_DEFAULT_DECIMALS;
            values["dimension_offset"] = DIMENSION_DEFAULT_OFFSET_MM;
            values["dimension_mode"] = DIMENSION_MODE_CUTLINE;
            values["layout_pack_mode"] = LAYOUT_PACK_MODE_DEFAULT;
            values["layout_pian_features"] = LAYOUT_PIAN_DEFAULT_FEATURES;
            values["layout_customer"] = LAYOUT_DEFAULT_CUSTOMER;
            values["layout_material"] = LAYOUT_DEFAULT_MATERIAL;
            values["layout_quantity"] = LAYOUT_DEFAULT_QUANTITY;
            values["layout_customers_list"] = ToObjectList(LAYOUT_DEFAULT_CUSTOMERS);
            values["layout_materials_list"] = ToObjectList(LAYOUT_DEFAULT_MATERIALS);
            values["layout_quantities_list"] = ToObjectList(LAYOUT_DEFAULT_QUANTITIES);
            values["layout_customers_counts"] = new Dictionary<string, object>(StringComparer.Ordinal);
            values["layout_materials_counts"] = new Dictionary<string, object>(StringComparer.Ordinal);
            values["layout_quantities_counts"] = new Dictionary<string, object>(StringComparer.Ordinal);
            values["clean_impurity_hotkey"] = CLEAN_IMPURITY_DEFAULT_HOTKEY;
            values["clean_prompt_delete"] = true;
            values["overlap_confirm"] = true;
            values["align_label_mode"] = "manual";
            values["task_card_order"] = ToObjectList(DEFAULT_TASK_CARD_ORDER);
            values["ui_window_dock"] = DEFAULT_UI_WINDOW_DOCK;

            for (int i = 0; i < LAYOUT_PARAMS.Length; i++)
            {
                values[LAYOUT_PARAMS[i].Key] = LAYOUT_PARAMS[i].DefaultValue;
            }
            for (int i = 0; i < ALIGN_PARAMS.Length; i++)
            {
                values[ALIGN_PARAMS[i].Key] = ALIGN_PARAMS[i].DefaultValue;
            }
            return values;
        }

        private static List<object> ToObjectList(string[] items)
        {
            List<object> list = new List<object>(items.Length);
            for (int i = 0; i < items.Length; i++)
            {
                list.Add(items[i]);
            }
            return list;
        }

        // V2 Source: src/contracts/settings_schema.py:730-750 (normalize_layer_name)
        public static string NormalizeLayerName(object raw)
        {
            return NormalizeLayerName(raw, "", "图层名称");
        }

        // V2 Source: src/contracts/settings_schema.py:730-750 (normalize_layer_name)
        public static string NormalizeLayerName(object raw, string defaultValue, string fieldLabel)
        {
            string label = fieldLabel ?? "图层名称";
            string text = FormatObjectString(raw).Trim();
            if (text.Length == 0)
            {
                throw new ArgumentException(label + "不能为空。");
            }
            if (text.Length > 255)
            {
                throw new ArgumentException(label + "长度不能超过 255 个字符。");
            }
            List<string> bad = new List<string>();
            for (int i = 0; i < CAD_LAYER_FORBIDDEN_CHARS.Length; i++)
            {
                char ch = CAD_LAYER_FORBIDDEN_CHARS[i];
                if (text.IndexOf(ch) >= 0)
                {
                    bad.Add(new string(ch, 1));
                }
            }
            if (bad.Count > 0)
            {
                throw new ArgumentException(label + "包含 AutoCAD 不允许的字符（" + string.Join(" ", bad.ToArray()) + "）。");
            }
            return text;
        }

        // V2 Source: src/contracts/settings_schema.py:753-771 (normalize_cut_over_mm)
        public static double NormalizeCutOverMm(object raw)
        {
            string text = FormatObjectString(raw).Trim();
            if (text.Length == 0)
            {
                throw new ArgumentException("切割留量不能为空，请输入数值（默认 3，支持正数、负数、小数和 0）。");
            }
            double value;
            if (!TryParsePythonFloat(text, out value))
            {
                throw new ArgumentException("切割留量“" + text + "”不是有效数字，请输入数值（如 3、0.5、0、-1.5）。");
            }
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentException("切割留量必须是有限数值。");
            }
            return value;
        }

        // V2 Source: src/contracts/settings_schema.py:774-797 (normalize_inset_mm)
        public static double NormalizeInsetMm(object raw)
        {
            string text = FormatObjectString(raw).Trim();
            if (text.Length == 0)
            {
                throw new ArgumentException("内缩量不能为空。");
            }
            double value;
            if (!TryParsePythonFloat(text, out value))
            {
                throw new ArgumentException("内缩量必须是数字，例如 3 或 3.5。");
            }
            if (double.IsNaN(value))
            {
                throw new ArgumentException("内缩量不能是 NaN。");
            }
            if (double.IsInfinity(value))
            {
                throw new ArgumentException("内缩量不能是无穷大。");
            }
            if (value <= 0.0)
            {
                throw new ArgumentException("内缩量必须大于 0 mm。");
            }
            if (value > INSET_MAX_MM)
            {
                throw new ArgumentException("内缩量不能超过 " + INSET_MAX_MM.ToString("0", CultureInfo.InvariantCulture) + " mm。");
            }
            return value;
        }

        // V2 Source: src/contracts/settings_schema.py:800-813 (normalize_dimension_mode)
        public static string NormalizeDimensionMode(object mode)
        {
            string text = FormatObjectString(mode).Trim();
            if (DIMENSION_MODE_LABELS.ContainsKey(text))
            {
                return text;
            }
            string mapped;
            if (DIMENSION_MODE_BY_LABEL.TryGetValue(text, out mapped))
            {
                return mapped;
            }
            return DIMENSION_MODE_CUTLINE;
        }

        // V2 Source: src/contracts/settings_schema.py:825-830 (normalize_dimension_decimals)
        public static int NormalizeDimensionDecimals(object raw)
        {
            string text = FormatObjectString(raw).Trim();
            bool valid = false;
            for (int i = 0; i < DIMENSION_DECIMALS.Length; i++)
            {
                if (text == DIMENSION_DECIMALS[i])
                {
                    valid = true;
                    break;
                }
            }
            if (!valid)
            {
                throw new ArgumentException("小数位数只能选择 0、1、2 或 3 位。");
            }
            return int.Parse(text, CultureInfo.InvariantCulture);
        }

        // V2 Source: src/contracts/settings_schema.py:833-853 (normalize_dimension_offset_mm)
        public static double NormalizeDimensionOffsetMm(object raw)
        {
            string text = FormatObjectString(raw).Trim();
            if (text.Length == 0)
            {
                throw new ArgumentException("标注距离不能为空。");
            }
            double value;
            if (!TryParsePythonFloat(text, out value))
            {
                throw new ArgumentException("标注距离必须是数字，例如 10 或 12.5。");
            }
            if (double.IsNaN(value))
            {
                throw new ArgumentException("标注距离不能是 NaN。");
            }
            if (double.IsInfinity(value))
            {
                throw new ArgumentException("标注距离不能是无穷大。");
            }
            if (value <= 0.0)
            {
                throw new ArgumentException("标注距离必须大于 0 mm。");
            }
            if (value > DIMENSION_OFFSET_MAX_MM)
            {
                throw new ArgumentException("标注距离不能超过 " + DIMENSION_OFFSET_MAX_MM.ToString("0", CultureInfo.InvariantCulture) + " mm。");
            }
            return value;
        }

        // V2 Source: src/contracts/settings_schema.py:856-908 (normalize_dimension_options)
        public static Dictionary<string, object> NormalizeDimensionOptions(
            object color,
            object textHeight,
            object mode,
            object decimals,
            object offset)
        {
            string colorText = FormatObjectString(color).Trim();
            int colorValue;
            if (DIMENSION_COLOR_BY_LABEL.TryGetValue(colorText, out colorValue))
            {
                // matched label
            }
            else
            {
                double colorDouble;
                if (!TryParsePythonFloat(colorText, out colorDouble) || double.IsNaN(colorDouble) || double.IsInfinity(colorDouble))
                {
                    throw new ArgumentException("标注颜色必须选择标准颜色或输入 1-255 的 ACI 颜色号。");
                }
                colorValue = (int)Math.Truncate(colorDouble);
            }
            if (colorValue < 1 || colorValue > 255)
            {
                throw new ArgumentException("标注颜色的 ACI 颜色号必须在 1-255 之间。");
            }

            string heightText = FormatObjectString(textHeight).Trim();
            if (heightText.Length == 0)
            {
                throw new ArgumentException("字体高度不能为空。");
            }
            double heightValue;
            if (!TryParsePythonFloat(heightText, out heightValue))
            {
                throw new ArgumentException("字体高度必须是数字，例如 100 或 125。");
            }
            if (double.IsNaN(heightValue))
            {
                throw new ArgumentException("字体高度不能是 NaN。");
            }
            if (double.IsInfinity(heightValue))
            {
                throw new ArgumentException("字体高度不能是无穷大。");
            }
            if (heightValue < DIMENSION_TEXT_HEIGHT_MIN)
            {
                throw new ArgumentException("字体高度不能小于 " + DIMENSION_TEXT_HEIGHT_MIN.ToString("0.0", CultureInfo.InvariantCulture) + "。");
            }
            if (heightValue > DIMENSION_TEXT_HEIGHT_MAX)
            {
                throw new ArgumentException("字体高度不能超过 " + DIMENSION_TEXT_HEIGHT_MAX.ToString("0", CultureInfo.InvariantCulture) + "。");
            }

            object effDecimals = decimals != null ? decimals : DIMENSION_DEFAULT_DECIMALS;
            object effOffset = offset != null ? offset : DIMENSION_DEFAULT_OFFSET_MM;

            Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.Ordinal);
            result["color"] = colorValue;
            result["text_height"] = heightValue;
            result["mode"] = NormalizeDimensionMode(mode);
            result["decimals"] = NormalizeDimensionDecimals(effDecimals);
            result["offset"] = NormalizeDimensionOffsetMm(effOffset);
            return result;
        }

        // V2 Source: src/contracts/settings_schema.py:911-930 (normalize_align_options)
        public static Dictionary<string, object> NormalizeAlignOptions(IDictionary rawValues)
        {
            Dictionary<string, object> parsed = new Dictionary<string, object>(StringComparer.Ordinal);
            for (int i = 0; i < ALIGN_PARAMS.Length; i++)
            {
                SettingSpecTriple spec = ALIGN_PARAMS[i];
                object raw = spec.DefaultValue;
                if (rawValues != null && rawValues.Contains(spec.Key))
                {
                    raw = rawValues[spec.Key];
                }
                string rawStr = raw as string;
                if (raw == null || (rawStr != null && rawStr.Trim().Length == 0))
                {
                    raw = spec.DefaultValue;
                }
                double value;
                if (!TryParsePythonFloat(FormatObjectString(raw), out value) ||
                    double.IsNaN(value) || double.IsInfinity(value))
                {
                    throw new ArgumentException("水平对齐参数“" + spec.Label + "”不是有效数字：" + FormatObjectString(raw));
                }
                if (value < 0.0 || value > 100000.0)
                {
                    throw new ArgumentException("水平对齐参数“" + spec.Label + "”必须在 0 到 100000 mm 之间。");
                }
                parsed[spec.Key] = value;
            }
            parsed["label_mode"] = "manual";
            return parsed;
        }
    }
}
