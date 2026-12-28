using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class OptionsAndPieces
    {
        private sealed class PianSuffixInfo
        {
            public int Count;
            public Match Match;
            public string Feature;

            public PianSuffixInfo(int count, Match match, string feature)
            {
                Count = count;
                Match = match;
                Feature = feature;
            }
        }

        // V2 Source: src/core/layout/options_and_pieces.py:747-755 (_layout_pian_features)
        public static string[] _layout_pian_features(object options)
        {
            object raw = null;
            LayoutOptions opts = options as LayoutOptions;
            IDictionary<string, object> map =
                options as IDictionary<string, object>;
            if (opts != null)
            {
                raw = opts.LayoutPianFeatures;
            }
            else if (map != null)
            {
                raw = GetValue(map, "layout_pian_features");
            }
            else if (options != null)
            {
                raw = options;
            }
            return LabelsAndProbe.NormalizeCopyFeatures(raw);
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

        private static PianSuffixInfo _copy_feature_suffix(
            string label,
            object features)
        {
            string text = (label ?? "").Trim();
            if (text.Length == 0)
            {
                return null;
            }
            string[] configured =
                LabelsAndProbe.NormalizeCopyFeatures(features);
            if (configured.Length == 0)
            {
                return null;
            }
            List<string> ordered = new List<string>();
            for (int index = 0; index < configured.Length; index++)
            {
                ordered.Add(configured[index]);
            }
            ordered.Sort(delegate(string first, string second)
            {
                int lengthCompare =
                    second.Length.CompareTo(first.Length);
                if (lengthCompare != 0)
                {
                    return lengthCompare;
                }
                return string.CompareOrdinal(
                    first.ToLowerInvariant(),
                    second.ToLowerInvariant());
            });
            for (int index = 0; index < ordered.Count; index++)
            {
                string feature = ordered[index];
                Regex regex = new Regex(
                    "\\s*[-－_—]+\\s*(\\d+)\\s*(" +
                    Regex.Escape(feature) + ")\\s*$",
                    RegexOptions.IgnoreCase |
                    RegexOptions.CultureInvariant);
                Match match = regex.Match(text);
                if (!match.Success)
                {
                    continue;
                }
                string digits = NormalizeAsciiDigits(match.Groups[1].Value);
                int count;
                if (!int.TryParse(
                    digits,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out count))
                {
                    bool positive = false;
                    for (int digitIndex = 0;
                        digitIndex < digits.Length;
                        digitIndex++)
                    {
                        if (digits[digitIndex] >= '1' &&
                            digits[digitIndex] <= '9')
                        {
                            positive = true;
                            break;
                        }
                    }
                    if (!positive)
                    {
                        return null;
                    }
                    return new PianSuffixInfo(
                        MAX_COPY_QUANTITY, match, feature);
                }
                if (count < 1)
                {
                    return null;
                }
                return new PianSuffixInfo(count, match, feature);
            }
            return null;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:758-761 (_parse_pian_count)
        public static int? _parse_pian_count(
            string label,
            object features)
        {
            PianSuffixInfo info =
                _copy_feature_suffix(label, features);
            return info == null ? (int?)null : (int?)info.Count;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:764-781 (_recover_pian_label)
        public static string _recover_pian_label(
            AlignGroup group,
            object features)
        {
            string label = group == null
                ? ""
                : PyText(group.Label).Trim();
            if (_parse_pian_count(label, features).HasValue)
            {
                return label;
            }
            ScanText text = group == null ? null : group.Text;
            string raw = "";
            if (text != null)
            {
                raw = PyText(
                    !string.IsNullOrEmpty(text.Raw)
                        ? text.Raw
                        : text.Text).Trim();
            }
            if (raw.Length == 0)
            {
                return label;
            }
            string cleaned = LabelsAndProbe.CleanLabel(raw).Trim();
            PianSuffixInfo info =
                _copy_feature_suffix(cleaned, features);
            if (info == null)
            {
                return label;
            }
            string prefix = cleaned.Substring(
                0, info.Match.Index).TrimEnd();
            string suffix = info.Match.Groups[2].Value;
            if (suffix.Length == 0)
            {
                suffix = info.Feature;
            }
            return prefix + "-" +
                info.Count.ToString(CultureInfo.InvariantCulture) +
                suffix;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:784-792 (_pian_source_key)
        public static string _pian_source_key(LayoutPiece piece)
        {
            Dictionary<string, bool> handles =
                new Dictionary<string, bool>();
            if (piece.Members != null)
            {
                for (int index = 0;
                    index < piece.Members.Count;
                    index++)
                {
                    string handle = (piece.Members[index].Handle ?? "")
                        .Trim().ToUpperInvariant();
                    if (handle.Length > 0)
                    {
                        handles[handle] = true;
                    }
                }
            }
            List<string> sorted = SortedKeys(handles);
            return PyText(piece.Label) + "|" +
                piece.ComponentIndex.ToString(
                    CultureInfo.InvariantCulture) + "|" +
                piece.ComponentCount.ToString(
                    CultureInfo.InvariantCulture) + "|" +
                string.Join(",", sorted.ToArray());
        }

        // V2 Source: src/core/layout/options_and_pieces.py:795-812 (_expand_pian_pieces)
        public static PianExpandResult _expand_pian_pieces(
            IList<LayoutPiece> pieces,
            object features)
        {
            PianExpandResult result = new PianExpandResult();
            Dictionary<string, bool> expandedHandles =
                new Dictionary<string, bool>();
            if (pieces == null)
            {
                return result;
            }
            for (int index = 0; index < pieces.Count; index++)
            {
                LayoutPiece piece = pieces[index];
                int? count = _parse_pian_count(
                    piece.Label, features);
                if (!count.HasValue)
                {
                    result.Pieces.Add(piece);
                    continue;
                }
                result.AnyExpanded = true;
                for (int memberIndex = 0;
                    memberIndex < piece.Members.Count;
                    memberIndex++)
                {
                    string handle = (piece.Members[memberIndex].Handle ?? "")
                        .Trim().ToUpperInvariant();
                    if (handle.Length > 0)
                    {
                        expandedHandles[handle] = true;
                    }
                }
                string sourceKey = _pian_source_key(piece);
                for (int copyIndex = 0;
                    copyIndex < count.Value;
                    copyIndex++)
                {
                    LayoutPiece copy =
                        LayoutPart2.ShallowCopyPiece(piece);
                    LayoutPart2.SetPianExpanded(copy, true);
                    LayoutPart2.SetPianSourceLabel(
                        copy, PyText(piece.Label));
                    LayoutPart2.SetPianSourceKey(
                        copy, sourceKey);
                    result.Pieces.Add(copy);
                }
            }
            result.ExpandedHandles = SortedKeys(expandedHandles);
            return result;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:815-827 (_facade_attr)
        public static object _facade_attr(string name, object defaultValue)
        {
            return defaultValue;
        }
    }
}
