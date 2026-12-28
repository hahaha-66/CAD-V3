using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class OptionsAndPieces
    {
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

        // V2 Source: src/core/layout/options_and_pieces.py:758-761 (_parse_pian_count)
        public static int? _parse_pian_count(
            string label,
            object features)
        {
            LabelsAndProbe.CopyFeatureSuffix info =
                LabelsAndProbe._copy_feature_suffix(label, features);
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
            LabelsAndProbe.CopyFeatureSuffix info =
                LabelsAndProbe._copy_feature_suffix(cleaned, features);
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
    }
}
