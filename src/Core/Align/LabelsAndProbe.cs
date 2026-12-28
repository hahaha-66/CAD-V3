using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PureCS.Core.Align
{
    public static partial class LabelsAndProbe
    {
        // V2 Source: src/core/align/labels_and_probe.py:16-16 (ALIGN_LAYER)
        public const string ALIGN_LAYER = PureCS.Contracts.Defaults.ALIGN_DEFAULT_LAYER;
        // V2 Source: src/core/align/labels_and_probe.py:17-17 (ALIGN_PREPROCESS_LAYER)
        public const string ALIGN_PREPROCESS_LAYER = "水平对齐前处理图层";
        // V2 Source: src/core/align/labels_and_probe.py:18-18 (LEGACY_ALIGN_LAYER)
        public const string LEGACY_ALIGN_LAYER = "对齐图层";
        // V2 Source: src/core/align/labels_and_probe.py:19-19 (UNLABELED_MODE_AUTO)
        public const string UNLABELED_MODE_AUTO = "auto_number";
        // V2 Source: src/core/align/labels_and_probe.py:20-20 (UNLABELED_MODE_KEEP)
        public const string UNLABELED_MODE_KEEP = "keep_unlabeled";
        // V2 Source: src/core/align/labels_and_probe.py:21-24 (UNLABELED_MODES)
        public static readonly string[] UNLABELED_MODES = new string[] {
            UNLABELED_MODE_AUTO,
            UNLABELED_MODE_KEEP
        };
        // V2 Source: src/core/align/labels_and_probe.py:25-25 (AUTO_LABEL_DEFAULT_COLOR)
        public const int AUTO_LABEL_DEFAULT_COLOR = PureCS.Contracts.Defaults.ALIGN_AUTO_LABEL_DEFAULT_COLOR;
        // V2 Source: src/core/align/labels_and_probe.py:26-26 (AUTO_LABEL_PREFIX)
        public const string AUTO_LABEL_PREFIX = "BH";
        // V2 Source: src/core/align/labels_and_probe.py:27-27 (LABEL_RE)
        private static readonly Regex LABEL_RE =
            new Regex(@"^[A-Za-z]\d{1,3}$", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:28-29 (LABEL_QUANTITY_RE)
        private static readonly Regex LABEL_QUANTITY_RE =
            new Regex("[-－_—]+\\s*(\\d+)\\s*(?:GE|个)\\s*$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:30-31 (PRODUCT_NUMBER_RE)
        private static readonly Regex PRODUCT_NUMBER_RE =
            new Regex("^[A-Za-z0-9\\u3400-\\u9fff][A-Za-z0-9\\u3400-\\u9fff._/#()-]{0,23}$",
                RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:32-33 (NON_LABEL_UNIT_RE)
        private static readonly Regex NON_LABEL_UNIT_RE =
            new Regex(@"^(?:\d+(?:\.\d+)?(?:mm|cm|m|pcs|sets?)|[Rr]\d+\.\d+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:34-34 (DEFAULT_COPY_FEATURES)
        public static readonly string[] DEFAULT_COPY_FEATURES = new string[] { "P" };
        // V2 Source: src/core/align/labels_and_probe.py:35-35 (COPY_FEATURE_SPLIT_RE)
        private static readonly Regex COPY_FEATURE_SPLIT_RE =
            new Regex("[,，;；\\s/|]+", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:36-41 (PRODUCT_TITLE_TERMS)
        public static readonly string[] PRODUCT_TITLE_TERMS = new string[] {
            "尺寸", "亚克力", "亚格力", "透明", "空心", "实心", "圆", "板",
            "加工", "数量", "厚", "直径", "长", "宽", "套", "单位", "比例",
            "材料", "材质", "规格", "型号", "颜色", "激光", "切割", "折弯",
            "焊接", "打孔", "线型灯", "铝材"
        };
        // V2 Source: src/core/align/labels_and_probe.py:42-42 (FORMAT_RE)
        private static readonly Regex FORMAT_RE =
            new Regex(@"\\[^;{}]*;", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:43-43 (HANDLE_RE)
        private static readonly Regex HANDLE_RE =
            new Regex(@"^[0-9A-Fa-f]+$", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:44-44 (_MTEXT_PARA_FMT_RE)
        private static readonly Regex _MTEXT_PARA_FMT_RE =
            new Regex(@"\\p[^;{}]*;", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:45-45 (_ACAD_UNDERLINE_RE)
        private static readonly Regex _ACAD_UNDERLINE_RE =
            new Regex(@"%%[uUoO]", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:46-46 (_MTEXT_STYLE_FLAG_RE)
        private static readonly Regex _MTEXT_STYLE_FLAG_RE =
            new Regex(@"\\[LlOoKk]", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:47-47 (_MTEXT_CTRL_RE)
        private static readonly Regex _MTEXT_CTRL_RE =
            new Regex(@"\\[A-Za-z][^;]*;", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:48-48 (_MULTI_SPACE_RE)
        private static readonly Regex _MULTI_SPACE_RE =
            new Regex(@"\s+", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:49-49 (_LINE_BREAK_SEARCH_RE)
        private static readonly Regex _LINE_BREAK_SEARCH_RE =
            new Regex(@"\\P|\r|\n", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:50-50 (_LINE_BREAK_SPLIT_RE)
        private static readonly Regex _LINE_BREAK_SPLIT_RE =
            new Regex(@"\\P|\r?\n", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:51-51 (_HAS_DIGIT_RE)
        private static readonly Regex _HAS_DIGIT_RE =
            new Regex(@"\d", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:52-52 (_NATURAL_TOKEN_RE)
        internal static readonly Regex _NATURAL_TOKEN_RE =
            new Regex(@"\d+|[^\d\-_./#\s()]+", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:53-53 (_PURE_DIGIT_RE)
        private static readonly Regex _PURE_DIGIT_RE =
            new Regex(@"^\d+$", RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:54-54 (SPATIAL_GRID_MAX_CELLS)
        public const int SPATIAL_GRID_MAX_CELLS = 256;
        // V2 Source: src/core/align/labels_and_probe.py:55-55 (HORIZONTAL_LABEL_WIDTH_FACTOR)
        public const double HORIZONTAL_LABEL_WIDTH_FACTOR = 0.72;
        // V2 Source: src/core/align/labels_and_probe.py:56-56 (HORIZONTAL_LABEL_PADDING_FACTOR)
        public const double HORIZONTAL_LABEL_PADDING_FACTOR = 0.20;
        // V2 Source: src/core/align/labels_and_probe.py:57-57 (HORIZONTAL_LABEL_SAFETY_FACTOR)
        public const double HORIZONTAL_LABEL_SAFETY_FACTOR = 1.15;

        // V2 Source: src/core/align/labels_and_probe.py:103-106 (_COPY_FEATURE_REGEX_CACHE)
        private static readonly Dictionary<string, CopyFeaturePattern[]> _COPY_FEATURE_REGEX_CACHE =
            new Dictionary<string, CopyFeaturePattern[]>();
        // V2 Source: src/core/align/labels_and_probe.py:104-104 (_QUANTITY_UNIT_REGEX_CACHE)
        private static readonly Dictionary<string, Regex> _QUANTITY_UNIT_REGEX_CACHE =
            new Dictionary<string, Regex>();
        private static readonly object _REGEX_CACHE_LOCK = new object();
        // V2 Source: src/core/align/labels_and_probe.py:105-106 (_DEFAULT_QTY_SUFFIX_RE)
        private static readonly Regex _DEFAULT_QTY_SUFFIX_RE =
            new Regex("[-－_—]+\\s*(\\d+)\\s*(?:GE|个|套|件|PCS)\\s*$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        // V2 Source: src/core/align/labels_and_probe.py:202-202 (DEFAULT_QUANTITY_UNITS)
        public static readonly string[] DEFAULT_QUANTITY_UNITS = new string[] { "GE", "个" };

        private sealed class CopyFeaturePattern
        {
            public string Feature;
            public Regex Pattern;

            public CopyFeaturePattern(string feature, Regex pattern)
            {
                Feature = feature;
                Pattern = pattern;
            }
        }

        public sealed class CopyFeatureSuffix
        {
            public int Count;
            public Match Match;
            public string Feature;

            public CopyFeatureSuffix(int count, Match match, string feature)
            {
                Count = count;
                Match = match;
                Feature = feature;
            }
        }

        // V2 Source: src/core/align/labels_and_probe.py:60-77 (clean_label)
        public static string CleanLabel(string raw)
        {
            string value = raw ?? "";
            // Strip lowercase MTEXT paragraph formatting codes (\pt200;, \pxi...;, \pql;)
            // BEFORE replacing uppercase \P (paragraph break), otherwise \pt200; turns
            // into " t200;" and destroys real labels like W2 / Q6.
            value = _MTEXT_PARA_FMT_RE.Replace(value, " ");
            // Replace uppercase MTEXT paragraph breaks (\P) BEFORE stripping \...;
            // control codes so A1\P{\fSimSun;note} cannot be swallowed as one code.
            value = value.Replace("\\P", " ");
            value = value.Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ");
            value = value.Replace("\\~", " ");
            value = _ACAD_UNDERLINE_RE.Replace(value, "");
            value = _MTEXT_STYLE_FLAG_RE.Replace(value, "");
            value = FORMAT_RE.Replace(value, "");
            value = value.Replace("{", "").Replace("}", "");
            value = _MTEXT_CTRL_RE.Replace(value, "");
            value = _MULTI_SPACE_RE.Replace(value, " ");
            return value.Trim();
        }

        // V2 Source: src/core/align/labels_and_probe.py:80-100 (normalize_copy_features)
        public static string[] NormalizeCopyFeatures(object raw)
        {
            List<string> tokens = new List<string>();
            if (raw == null)
            {
                for (int index = 0; index < DEFAULT_COPY_FEATURES.Length; index++)
                {
                    tokens.Add(DEFAULT_COPY_FEATURES[index]);
                }
            }
            else if (raw is string)
            {
                AddSplitTokens(tokens, (string)raw);
            }
            else if (raw is IEnumerable)
            {
                foreach (object item in (IEnumerable)raw)
                {
                    string text = item == null ? "" : Convert.ToString(item, CultureInfo.InvariantCulture);
                    AddSplitTokens(tokens, text);
                }
            }
            else
            {
                string text = Convert.ToString(raw, CultureInfo.InvariantCulture);
                AddSplitTokens(tokens, text);
            }

            List<string> output = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            for (int index = 0; index < tokens.Count; index++)
            {
                string value = tokens[index].Trim();
                if (value.Length == 0)
                {
                    continue;
                }
                string key = value.ToLowerInvariant();
                if (!seen.ContainsKey(key))
                {
                    seen[key] = true;
                    output.Add(value);
                }
            }
            return output.ToArray();
        }

        // V2 Source: src/core/align/labels_and_probe.py:80-100 (normalize_copy_features)
        private static void AddSplitTokens(List<string> tokens, string text)
        {
            string[] parts = COPY_FEATURE_SPLIT_RE.Split(text ?? "");
            for (int index = 0; index < parts.Length; index++)
            {
                tokens.Add(parts[index]);
            }
        }

        // V2 Source: src/core/align/labels_and_probe.py:80-100 (normalize_copy_features)
        private static string BuildCacheKey(string[] values)
        {
            StringBuilder builder = new StringBuilder();
            for (int index = 0; index < values.Length; index++)
            {
                if (index > 0)
                {
                    builder.Append('\u001f');
                }
                builder.Append(values[index].Length.ToString(CultureInfo.InvariantCulture));
                builder.Append(':');
                builder.Append(values[index]);
            }
            return builder.ToString();
        }

        private const int MAX_COPY_QUANTITY = 500;

        private static string NormalizeAsciiDigits(string digits)
        {
            if (string.IsNullOrEmpty(digits)) return "";
            StringBuilder sb = null;
            for (int i = 0; i < digits.Length; i++)
            {
                char ch = digits[i];
                if (ch >= '0' && ch <= '9') { if (sb != null) sb.Append(ch); continue; }
                int dv = CharUnicodeInfo.GetDecimalDigitValue(ch);
                if (sb == null) sb = new StringBuilder(digits, 0, i, digits.Length);
                sb.Append((dv >= 0 && dv <= 9) ? (char)('0' + dv) : ch);
            }
            return sb == null ? digits : sb.ToString();
        }

        // V2 Source: src/core/align/labels_and_probe.py:109-138 (_copy_feature_suffix)
        public static CopyFeatureSuffix _copy_feature_suffix(string label, object features)
        {
            string text = (label ?? "").Trim();
            if (text.Length == 0)
            {
                return null;
            }
            string[] configured = NormalizeCopyFeatures(features);
            if (configured.Length == 0)
            {
                return null;
            }
            string cacheKey = BuildCacheKey(configured);
            CopyFeaturePattern[] compiled;
            lock (_REGEX_CACHE_LOCK) { if (!_COPY_FEATURE_REGEX_CACHE.TryGetValue(cacheKey, out compiled))
            {
                List<string> ordered = new List<string>();
                for (int index = 0; index < configured.Length; index++)
                {
                    ordered.Add(configured[index]);
                }
                AlignCollection.StableSort(ordered, delegate(string first, string second)
                {
                    int lengthCompare = second.Length.CompareTo(first.Length);
                    if (lengthCompare != 0)
                    {
                        return lengthCompare;
                    }
                    return string.CompareOrdinal(first.ToLowerInvariant(), second.ToLowerInvariant());
                });
                compiled = new CopyFeaturePattern[ordered.Count];
                for (int index = 0; index < ordered.Count; index++)
                {
                    string feature = ordered[index];
                    Regex regex = new Regex(
                        "\\s*[-－_—]+\\s*(\\d+)\\s*(" +
                        Regex.Escape(feature) + ")\\s*$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    compiled[index] = new CopyFeaturePattern(feature, regex);
                }
                if (_COPY_FEATURE_REGEX_CACHE.Count > 64)
                {
                    _COPY_FEATURE_REGEX_CACHE.Clear();
                }
                _COPY_FEATURE_REGEX_CACHE[cacheKey] = compiled;
            } }
            for (int index = 0; index < compiled.Length; index++)
            {
                Match match = compiled[index].Pattern.Match(text);
                if (!match.Success)
                {
                    continue;
                }
                string digits = NormalizeAsciiDigits(match.Groups[1].Value);
                int count;
                if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out count))
                {
                    bool positive = false;
                    for (int di = 0; di < digits.Length; di++)
                    {
                        if (digits[di] >= '1' && digits[di] <= '9') { positive = true; break; }
                    }
                    if (!positive) return null;
                    return new CopyFeatureSuffix(MAX_COPY_QUANTITY, match, compiled[index].Feature);
                }
                if (count < 1) return null;
                return new CopyFeatureSuffix(count, match, compiled[index].Feature);
            }
            return null;
        }

        // V2 Source: src/core/align/labels_and_probe.py:141-167 (_is_non_label_text)
        private static bool _is_non_label_text(string value, object features, object units)
        {
            if (string.IsNullOrEmpty(value))
            {
                return true;
            }
            if (_copy_feature_suffix(value, features) != null)
            {
                return false;
            }
            if (NON_LABEL_UNIT_RE.IsMatch(value))
            {
                return true;
            }
            string checkValue = value;
            Match qtyMatch = _DEFAULT_QTY_SUFFIX_RE.Match(value);
            if (!qtyMatch.Success && units != null)
            {
                string[] unitList = NormalizeQuantityUnits(units);
                if (unitList.Length > 0)
                {
                    Regex regex = QuantityUnitsRegexFor(unitList);
                    qtyMatch = regex.Match(value);
                }
            }
            if (qtyMatch.Success && qtyMatch.Index > 0)
            {
                checkValue = value.Substring(0, qtyMatch.Index).Trim();
                if (checkValue.Length == 0)
                {
                    return true;
                }
            }
            for (int index = 0; index < PRODUCT_TITLE_TERMS.Length; index++)
            {
                if (checkValue.IndexOf(PRODUCT_TITLE_TERMS[index], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/core/align/labels_and_probe.py:170-180 (_label_candidates)
        private static List<string> _label_candidates(string raw)
        {
            string full = CleanLabel(raw);
            List<string> candidates = new List<string>();
            if (full.Length > 0)
            {
                candidates.Add(full);
            }
            if (!string.IsNullOrEmpty(raw) && _LINE_BREAK_SEARCH_RE.IsMatch(raw))
            {
                string[] parts = _LINE_BREAK_SPLIT_RE.Split(raw);
                for (int index = 0; index < parts.Length; index++)
                {
                    string part = CleanLabel(parts[index]);
                    if (part.Length > 0 && !candidates.Contains(part))
                    {
                        candidates.Add(part);
                    }
                }
            }
            return candidates;
        }

        // V2 Source: src/core/align/labels_and_probe.py:183-191 (extract_label)
        public static string ExtractLabel(string raw, object features)
        {
            List<string> candidates = _label_candidates(raw);
            for (int index = 0; index < candidates.Count; index++)
            {
                string value = candidates[index];
                if (_is_non_label_text(value, features, null))
                {
                    continue;
                }
                if (LABEL_RE.IsMatch(value) ||
                    (value.Length <= 20 &&
                     PRODUCT_NUMBER_RE.IsMatch(value) &&
                     _HAS_DIGIT_RE.IsMatch(value)))
                {
                    return value;
                }
            }
            return null;
        }

        // V2 Source: src/core/align/labels_and_probe.py:183-191 (extract_label)
        public static string ExtractLabel(string raw)
        {
            return ExtractLabel(raw, null);
        }

        // V2 Source: src/core/align/labels_and_probe.py:194-199 (extract_any_label)
        public static string ExtractAnyLabel(string raw)
        {
            string value = CleanLabel(raw);
            return value.Length > 0 ? value : null;
        }

        // V2 Source: src/core/align/labels_and_probe.py:205-224 (normalize_quantity_units)
        public static string[] NormalizeQuantityUnits(object raw)
        {
            List<string> tokens = new List<string>();
            if (raw == null)
            {
                for (int index = 0; index < DEFAULT_QUANTITY_UNITS.Length; index++)
                {
                    tokens.Add(DEFAULT_QUANTITY_UNITS[index]);
                }
            }
            else if (raw is string)
            {
                AddSplitTokens(tokens, (string)raw);
            }
            else if (raw is IEnumerable)
            {
                foreach (object item in (IEnumerable)raw)
                {
                    tokens.Add(item == null ? "" : Convert.ToString(item, CultureInfo.InvariantCulture));
                }
            }
            else
            {
                AddSplitTokens(tokens, Convert.ToString(raw, CultureInfo.InvariantCulture));
            }

            List<string> output = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            for (int index = 0; index < tokens.Count; index++)
            {
                string value = tokens[index].Trim();
                if (value.Length == 0)
                {
                    continue;
                }
                string key = value.ToUpperInvariant();
                if (!seen.ContainsKey(key))
                {
                    seen[key] = true;
                    output.Add(value);
                }
            }
            return output.ToArray();
        }

        // V2 Source: src/core/align/labels_and_probe.py:205-224 (normalize_quantity_units)
        private static Regex QuantityUnitsRegexFor(string[] unitList)
        {
            string cacheKey = BuildCacheKey(unitList);
            Regex regex;
            lock (_REGEX_CACHE_LOCK) { if (!_QUANTITY_UNIT_REGEX_CACHE.TryGetValue(cacheKey, out regex))
            {
                List<string> ordered = new List<string>();
                for (int index = 0; index < unitList.Length; index++)
                {
                    ordered.Add(unitList[index]);
                }
                AlignCollection.StableSort(ordered, delegate(string first, string second)
                {
                    return second.Length.CompareTo(first.Length);
                });
                StringBuilder alternatives = new StringBuilder();
                for (int index = 0; index < ordered.Count; index++)
                {
                    if (index > 0)
                    {
                        alternatives.Append('|');
                    }
                    alternatives.Append(Regex.Escape(ordered[index]));
                }
                regex = new Regex(
                    "[-－_—]+\\s*(\\d+)\\s*(?:" + alternatives.ToString() + ")\\s*$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (_QUANTITY_UNIT_REGEX_CACHE.Count > 64)
                {
                    _QUANTITY_UNIT_REGEX_CACHE.Clear();
                }
                _QUANTITY_UNIT_REGEX_CACHE[cacheKey] = regex;
            } }
            return regex;
        }

        // V2 Source: src/core/align/labels_and_probe.py:227-228 (format_quantity_units)
        public static string FormatQuantityUnits(object units)
        {
            return string.Join(",", NormalizeQuantityUnits(units));
        }

        // V2 Source: src/core/align/labels_and_probe.py:231-266 (parse_label_quantity)
        public static int ParseLabelQuantity(string label, int? maxQuantity, object units)
        {
            string value = CleanLabel(label);
            if (value.Length == 0)
            {
                return 1;
            }
            Regex regex;
            if (units == null)
            {
                regex = LABEL_QUANTITY_RE;
            }
            else
            {
                string[] unitList = NormalizeQuantityUnits(units);
                if (unitList.Length == 0)
                {
                    return 1;
                }
                regex = QuantityUnitsRegexFor(unitList);
            }
            Match match = regex.Match(value);
            if (!match.Success)
            {
                return 1;
            }
            string digits = NormalizeAsciiDigits(match.Groups[1].Value);
            int quantity;
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out quantity))
            {
                bool positive = false;
                for (int di = 0; di < digits.Length; di++)
                {
                    if (digits[di] >= '1' && digits[di] <= '9') { positive = true; break; }
                }
                if (!positive) return 1;
                if (maxQuantity.HasValue && maxQuantity.Value != 0) return maxQuantity.Value;
                return MAX_COPY_QUANTITY;
            }
            if (quantity < 1) return 1;
            if (maxQuantity.HasValue && maxQuantity.Value != 0 && quantity > maxQuantity.Value)
                return maxQuantity.Value;
            return quantity;
        }

        // V2 Source: src/core/align/labels_and_probe.py:231-266 (parse_label_quantity)
        public static int ParseLabelQuantity(string label)
        {
            return ParseLabelQuantity(label, 500, null);
        }

        // V2 Source: src/core/align/labels_and_probe.py:231-266 (parse_label_quantity)
        public static int ParseLabelQuantity(string label, int maxQuantity)
        {
            return ParseLabelQuantity(label, maxQuantity, null);
        }

        // V2 Source: src/core/align/labels_and_probe.py:269-276 (row_label)
        public static string RowLabel(ScanText row)
        {
            if (row == null)
            {
                return null;
            }
            string raw = !string.IsNullOrEmpty(row.Raw) ? row.Raw : row.Text;
            if (!string.IsNullOrEmpty(raw))
            {
                return ExtractAnyLabel(raw);
            }
            return row.Label;
        }

        // V2 Source: src/core/align/labels_and_probe.py:279-303 (uniform_label_text_height)
        public static double UniformLabelTextHeight(IList<AlignGroup> groups, double defaultLabelHeight)
        {
            List<double> heights = new List<double>();
            if (groups != null)
            {
                for (int index = 0; index < groups.Count; index++)
                {
                    AlignGroup group = groups[index];
                    if (group == null)
                    {
                        continue;
                    }
                    ScanText text = group.Text;
                    double? height = text == null ? null : text.Height;
                    if (!height.HasValue || height.Value <= 0.0)
                    {
                        BBox? box = text == null ? null : BBoxOf(text);
                        if (box.HasValue)
                        {
                            height = box.Value.Y1 - box.Value.Y0;
                        }
                    }
                    if (height.HasValue && height.Value > 0.0)
                    {
                        heights.Add(height.Value);
                    }
                }
            }
            if (heights.Count == 0)
            {
                return 0.0;
            }
            if (heights.Count >= 2)
            {
                heights.Sort();
                double median = heights[heights.Count / 2];
                List<double> filtered = new List<double>();
                for (int index = 0; index < heights.Count; index++)
                {
                    double value = heights[index];
                    if (!(value < median * 0.25 && value < 15.0))
                    {
                        filtered.Add(value);
                    }
                }
                if (filtered.Count > 0)
                {
                    double minimum = filtered[0];
                    for (int index = 1; index < filtered.Count; index++)
                    {
                        if (filtered[index] < minimum)
                        {
                            minimum = filtered[index];
                        }
                    }
                    return minimum;
                }
            }
            double result = heights[0];
            for (int index = 1; index < heights.Count; index++)
            {
                if (heights[index] < result)
                {
                    result = heights[index];
                }
            }
            return result;
        }

        // V2 Source: src/core/align/labels_and_probe.py:279-303 (uniform_label_text_height)
        public static double UniformLabelTextHeight(IList<AlignGroup> groups)
        {
            return UniformLabelTextHeight(groups, 160.0);
        }

        // V2 Source: src/core/align/labels_and_probe.py:306-315 (is_product_number)
        public static bool IsProductNumber(string raw, object features)
        {
            List<string> candidates = _label_candidates(raw);
            for (int index = 0; index < candidates.Count; index++)
            {
                string value = candidates[index];
                if (_is_non_label_text(value, features, null))
                {
                    continue;
                }
                if (value.Length <= 20 &&
                    PRODUCT_NUMBER_RE.IsMatch(value) &&
                    (_HAS_DIGIT_RE.IsMatch(value) || value.Length <= 8))
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/core/align/labels_and_probe.py:318-321 (is_compact_label)
        public static bool IsCompactLabel(string raw)
        {
            string value = CleanLabel(raw);
            return value.Length > 0 &&
                value.Length <= 24 &&
                PRODUCT_NUMBER_RE.IsMatch(value);
        }

        // V2 Source: src/core/align/labels_and_probe.py:324-333 (parse_point)
        public static Point2D? ParsePoint(string value)
        {
            if (string.IsNullOrEmpty(value) || value == ",")
            {
                return null;
            }
            string[] fields = value.Split(',');
            if (fields.Length < 2 || fields[0].Length == 0 || fields[1].Length == 0)
            {
                return null;
            }
            double x;
            double y;
            if (!AlignMath.TryParseDouble(fields[0], out x) ||
                !AlignMath.TryParseDouble(fields[1], out y))
            {
                return null;
            }
            return new Point2D(x, y);
        }

        // V2 Source: src/core/align/labels_and_probe.py:336-339 (parse_number)
        public static double? ParseNumber(string value)
        {
            if (value == null || value.Length == 0)
            {
                return null;
            }
            return AlignMath.ParseDouble(value);
        }

        // V2 Source: src/core/align/labels_and_probe.py:342-345 (parse_int)
        public static int ParseInt(string value, int defaultValue)
        {
            if (value == null || value.Length == 0)
            {
                return defaultValue;
            }
            double parsed = AlignMath.ParseDouble(value);
            if (double.IsNaN(parsed) || double.IsInfinity(parsed) ||
                parsed > int.MaxValue || parsed < int.MinValue)
            {
                throw new OverflowException("Integer value out of range: " + value);
            }
            return (int)parsed;
        }

        // V2 Source: src/core/align/labels_and_probe.py:342-345 (parse_int)
        public static int ParseInt(string value)
        {
            return ParseInt(value, 0);
        }

        // V2 Source: src/core/align/labels_and_probe.py:348-353 (effective_color)
        public static int EffectiveColor(AlignRow row)
        {
            int? value = row.EffectiveColor;
            if (!value.HasValue)
            {
                value = row.Color;
            }
            return value.HasValue ? value.Value : 7;
        }

        // V2 Source: src/core/align/labels_and_probe.py:374-392 (_estimate_text_glyph_size)
        private static double? FiniteOrNone(double? value)
        {
            if (!value.HasValue || !AlignMath.IsFinite(value.Value))
            {
                return null;
            }
            return value;
        }

        // V2 Source: src/core/align/labels_and_probe.py:359-366 (_point_bad)
        private static bool _point_bad(string value)
        {
            if (value == null || value.Length == 0 || value == ",")
            {
                return false;
            }
            Point2D? point = ParsePoint(value);
            if (!point.HasValue)
            {
                return true;
            }
            return !(AlignMath.IsFinite(point.Value.X) &&
                AlignMath.IsFinite(point.Value.Y));
        }

        // V2 Source: src/core/align/labels_and_probe.py:369-371 (_is_mtext_type)
        private static bool _is_mtext_type(string etype)
        {
            string text = (etype ?? "").Trim().ToLowerInvariant();
            return text == "acdbmtext" || text == "mtext";
        }

        // V2 Source: src/core/align/labels_and_probe.py:374-392 (_estimate_text_glyph_size)
        private static int CountOccurrences(string text, string needle)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(needle))
            {
                return 0;
            }
            int count = 0;
            int start = 0;
            while (true)
            {
                int index = text.IndexOf(needle, start, StringComparison.Ordinal);
                if (index < 0)
                {
                    return count;
                }
                count++;
                start = index + needle.Length;
            }
        }

        // V2 Source: src/core/align/labels_and_probe.py:374-392 (_estimate_text_glyph_size)
        private static Size2D _estimate_text_glyph_size(string label, string raw, double? height)
        {
            double? finiteHeight = FiniteOrNone(height);
            double h = !finiteHeight.HasValue || finiteHeight.Value <= 0.0
                ? 100.0
                : finiteHeight.Value;
            string text = !string.IsNullOrEmpty(raw)
                ? CleanLabel(raw)
                : (label ?? "").Trim();
            if (text.Length == 0)
            {
                text = "A1";
            }
            string rawText = raw ?? "";
            int numLines = Math.Max(1, CountOccurrences(rawText, "\\P") + 1);
            double units = 0.0;
            for (int index = 0; index < text.Length; index++)
            {
                if ((int)text[index] > 127)
                {
                    units += 1.05;
                }
                else
                {
                    units += 0.72;
                }
            }
            double estimatedWidth = Math.Max(h * 0.8, (units / (double)numLines) * h);
            double estimatedHeight = Math.Max(h, numLines * h * 1.35);
            return new Size2D(estimatedWidth, estimatedHeight);
        }

        // V2 Source: src/core/align/labels_and_probe.py:395-441 (_mtext_glyph_box)
        private static BBox? _mtext_glyph_box(
            Point2D? p10,
            double? actualWidth,
            double? actualHeight,
            int? attachment,
            double? rotation,
            Point2D? dirVector)
        {
            if (!p10.HasValue || !actualWidth.HasValue || !actualHeight.HasValue)
            {
                return null;
            }
            double w = actualWidth.Value;
            double h = actualHeight.Value;
            if (!AlignMath.IsFinite(w) || !AlignMath.IsFinite(h) || w <= 0.0 || h <= 0.0)
            {
                return null;
            }
            int att = attachment.HasValue ? attachment.Value : 1;
            if (att < 1 || att > 9)
            {
                att = 1;
            }
            int col = (att - 1) % 3;
            int rowIndex = (att - 1) / 3;
            double lx0;
            double lx1;
            if (col == 0)
            {
                lx0 = 0.0;
                lx1 = w;
            }
            else if (col == 1)
            {
                lx0 = -0.5 * w;
                lx1 = 0.5 * w;
            }
            else
            {
                lx0 = -w;
                lx1 = 0.0;
            }
            double ly0;
            double ly1;
            if (rowIndex == 0)
            {
                ly0 = -h;
                ly1 = 0.0;
            }
            else if (rowIndex == 1)
            {
                ly0 = -0.5 * h;
                ly1 = 0.5 * h;
            }
            else
            {
                ly0 = 0.0;
                ly1 = h;
            }
            double theta = 0.0;
            if (dirVector.HasValue &&
                AlignMath.Hypot(dirVector.Value.X, dirVector.Value.Y) > 1.0e-6)
            {
                theta = Math.Atan2(dirVector.Value.Y, dirVector.Value.X);
            }
            else if (rotation.HasValue)
            {
                double? rotValue = FiniteOrNone(rotation);
                if (rotValue.HasValue)
                {
                    theta = rotValue.Value;
                }
            }
            double cosT = Math.Cos(theta);
            double sinT = Math.Sin(theta);
            double px = p10.Value.X;
            double py = p10.Value.Y;
            double[] xs = new double[4];
            double[] ys = new double[4];
            double[] localX = new double[] { lx0, lx1, lx0, lx1 };
            double[] localY = new double[] { ly0, ly0, ly1, ly1 };
            for (int index = 0; index < 4; index++)
            {
                double lx = localX[index];
                double ly = localY[index];
                xs[index] = px + lx * cosT - ly * sinT;
                ys[index] = py + lx * sinT + ly * cosT;
            }
            double x0 = xs[0];
            double y0 = ys[0];
            double x1 = xs[0];
            double y1 = ys[0];
            for (int index = 1; index < 4; index++)
            {
                if (xs[index] < x0) x0 = xs[index];
                if (ys[index] < y0) y0 = ys[index];
                if (xs[index] > x1) x1 = xs[index];
                if (ys[index] > y1) y1 = ys[index];
            }
            return new BBox(x0, y0, x1, y1);
        }

        // V2 Source: src/core/align/labels_and_probe.py:444-466 (_is_inflated_mtext_box)
        private static bool _is_inflated_mtext_box(
            BBox? box,
            Point2D? p10,
            double? width41,
            double? height,
            string label,
            string raw)
        {
            if (!box.HasValue)
            {
                return false;
            }
            double bw = box.Value.X1 - box.Value.X0;
            double bh = box.Value.Y1 - box.Value.Y0;
            Size2D estimated = _estimate_text_glyph_size(label, raw, height);
            double? finiteHeight = FiniteOrNone(height);
            double hRef = finiteHeight.HasValue && finiteHeight.Value > 0.0
                ? finiteHeight.Value
                : estimated.Height;
            double? w41 = FiniteOrNone(width41);
            if (w41.HasValue &&
                w41.Value > Math.Max(estimated.Width * 2.2, hRef * 5.0))
            {
                if (bw >= w41.Value * 0.80 || bh >= w41.Value * 0.80)
                {
                    return true;
                }
            }
            if (bw > Math.Max(Math.Max(estimated.Width * 3.5, hRef * 10.0), 1500.0))
            {
                return true;
            }
            if (bh > Math.Max(Math.Max(estimated.Height * 3.5, hRef * 6.0), 1500.0))
            {
                return true;
            }
            if (p10.HasValue)
            {
                double cx = (box.Value.X0 + box.Value.X1) * 0.5;
                double cy = (box.Value.Y0 + box.Value.Y1) * 0.5;
                if (AlignMath.Hypot(cx - p10.Value.X, cy - p10.Value.Y) >
                    Math.Max(Math.Max(estimated.Width, estimated.Height), hRef * 4.0) * 2.0)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/core/align/labels_and_probe.py:469-481 (_valid_align_point)
        private static Point2D? _valid_align_point(ScanText row)
        {
            if (row == null || _is_mtext_type(row.EType))
            {
                return null;
            }
            Point2D? alignPoint = row.AlignPoint;
            if (!alignPoint.HasValue)
            {
                return null;
            }
            Point2D? rawInsert = row.RawInsert.HasValue ? row.RawInsert : row.Insert;
            if (Math.Abs(alignPoint.Value.X) <= 1.0e-6 &&
                Math.Abs(alignPoint.Value.Y) <= 1.0e-6 &&
                rawInsert.HasValue &&
                AlignMath.Hypot(rawInsert.Value.X, rawInsert.Value.Y) > 1.0)
            {
                return null;
            }
            return alignPoint;
        }

        // V2 Source: src/core/align/labels_and_probe.py:484-532 (_text_visual_bbox)
        internal static BBox? _text_visual_bbox(ScanText row)
        {
            if (row == null)
            {
                return null;
            }
            BBox? box = BBoxOf(row);
            Point2D? p10 = row.RawInsert.HasValue ? row.RawInsert : row.Insert;
            if (_is_mtext_type(row.EType))
            {
                double? actualWidth = FiniteOrNone(row.ActualWidth);
                double? actualHeight = FiniteOrNone(row.ActualHeight);
                if (p10.HasValue &&
                    actualWidth.HasValue && actualWidth.Value > 0.0 &&
                    actualHeight.HasValue && actualHeight.Value > 0.0)
                {
                    BBox? glyphBox = _mtext_glyph_box(
                        p10,
                        actualWidth,
                        actualHeight,
                        row.Attachment,
                        row.Rotation,
                        row.DirVec);
                    if (glyphBox.HasValue)
                    {
                        return glyphBox;
                    }
                }
                if (box.HasValue && !_is_inflated_mtext_box(
                    box,
                    p10,
                    row.Width,
                    row.Height,
                    row.Label,
                    row.Raw))
                {
                    return box;
                }
                if (p10.HasValue)
                {
                    Size2D estimated = _estimate_text_glyph_size(
                        row.Label, row.Raw, row.Height);
                    BBox? glyphBox = _mtext_glyph_box(
                        p10,
                        estimated.Width,
                        estimated.Height,
                        row.Attachment,
                        row.Rotation,
                        row.DirVec);
                    if (glyphBox.HasValue)
                    {
                        return glyphBox;
                    }
                }
                return box;
            }
            if (box.HasValue)
            {
                Point2D? basePoint = _valid_align_point(row);
                if (!basePoint.HasValue)
                {
                    basePoint = p10;
                }
                if (basePoint.HasValue)
                {
                    Size2D estimated = _estimate_text_glyph_size(
                        row.Label, row.Raw, row.Height);
                    double spanLimit = Math.Max(Math.Max(estimated.Width, estimated.Height), 200.0) * 6.0;
                    double bw = box.Value.X1 - box.Value.X0;
                    double bh = box.Value.Y1 - box.Value.Y0;
                    double cx = (box.Value.X0 + box.Value.X1) * 0.5;
                    double cy = (box.Value.Y0 + box.Value.Y1) * 0.5;
                    if (Math.Max(bw, bh) > spanLimit &&
                        AlignMath.Hypot(cx - basePoint.Value.X, cy - basePoint.Value.Y) > spanLimit)
                    {
                        return null;
                    }
                }
                return box;
            }
            return null;
        }

        // V2 Source: src/core/align/labels_and_probe.py:535-568 (_text_anchor)
        public static Point2D? TextAnchor(ScanText row)
        {
            if (row == null)
            {
                return null;
            }
            if (_is_mtext_type(row.EType))
            {
                Point2D? p10 = row.RawInsert.HasValue ? row.RawInsert : row.Insert;
                double? actualWidth = FiniteOrNone(row.ActualWidth);
                double? actualHeight = FiniteOrNone(row.ActualHeight);
                if (p10.HasValue &&
                    actualWidth.HasValue && actualWidth.Value > 0.0 &&
                    actualHeight.HasValue && actualHeight.Value > 0.0)
                {
                    BBox? glyphBox = _mtext_glyph_box(
                        p10,
                        actualWidth,
                        actualHeight,
                        row.Attachment,
                        row.Rotation,
                        row.DirVec);
                    if (glyphBox.HasValue)
                    {
                        return BBoxCenter(glyphBox.Value);
                    }
                }
                BBox? box = BBoxOf(row);
                if (box.HasValue && !_is_inflated_mtext_box(
                    box,
                    p10,
                    row.Width,
                    row.Height,
                    row.Label,
                    row.Raw))
                {
                    return BBoxCenter(box.Value);
                }
                if (p10.HasValue)
                {
                    return p10;
                }
                return box.HasValue ? (Point2D?)BBoxCenter(box.Value) : null;
            }
            BBox? visualBox = _text_visual_bbox(row);
            if (visualBox.HasValue)
            {
                return BBoxCenter(visualBox.Value);
            }
            Point2D? validAlign = _valid_align_point(row);
            if (validAlign.HasValue)
            {
                return validAlign;
            }
            if (row.RawInsert.HasValue)
            {
                return row.RawInsert;
            }
            return row.Insert;
        }

    }
}
