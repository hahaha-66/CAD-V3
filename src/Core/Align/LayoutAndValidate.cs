using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Align
{
    public static partial class LayoutAndValidate
    {
        // V2 Source: src/core/align/layout_and_validate.py:119-123 (normalize_unlabeled_mode)
        public static string NormalizeUnlabeledMode(string mode)
        {
            string key = (string.IsNullOrEmpty(mode)
                ? LabelsAndProbe.UNLABELED_MODE_AUTO
                : mode).Trim().ToLowerInvariant();
            for (int index = 0;
                index < LabelsAndProbe.UNLABELED_MODES.Length;
                index++)
            {
                if (key == LabelsAndProbe.UNLABELED_MODES[index])
                {
                    return key;
                }
            }
            return LabelsAndProbe.UNLABELED_MODE_AUTO;
        }

        // V2 Source: src/core/align/layout_and_validate.py:126-133 (normalize_auto_label_color)
        public static int NormalizeAutoLabelColor(object color)
        {
            if (color == null)
            {
                return LabelsAndProbe.AUTO_LABEL_DEFAULT_COLOR;
            }
            double numeric;
            if (color is bool)
            {
                numeric = (bool)color ? 1.0 : 0.0;
            }
            else if (color is int || color is long ||
                color is float || color is double ||
                color is decimal)
            {
                numeric = Convert.ToDouble(
                    color, CultureInfo.InvariantCulture);
            }
            else
            {
                string text = AlignValueHelpers.PyString(color).Trim();
                if (!AlignMath.TryParseDouble(text, out numeric))
                {
                    return LabelsAndProbe.AUTO_LABEL_DEFAULT_COLOR;
                }
            }
            if (double.IsNaN(numeric) || double.IsInfinity(numeric))
            {
                return LabelsAndProbe.AUTO_LABEL_DEFAULT_COLOR;
            }
            double truncated = Math.Truncate(numeric);
            if (truncated < 1.0 || truncated > 255.0)
            {
                return LabelsAndProbe.AUTO_LABEL_DEFAULT_COLOR;
            }
            return (int)truncated;
        }

        // V2 Source: src/core/align/layout_and_validate.py:136-145 (normalize_auto_label_prefix)
        public static string NormalizeAutoLabelPrefix(object prefix)
        {
            string text = prefix == null
                ? LabelsAndProbe.AUTO_LABEL_PREFIX
                : AlignValueHelpers.PyString(prefix);
            text = text.Trim();
            string[] bad = new string[] {
                "|", "\"", "\\", "\r", "\n", "\t"
            };
            for (int index = 0; index < bad.Length; index++)
            {
                text = text.Replace(bad[index], "");
            }
            text = text.Trim();
            if (text.Length == 0)
            {
                return LabelsAndProbe.AUTO_LABEL_PREFIX;
            }
            if (text.Length > 16)
            {
                text = text.Substring(0, 16);
            }
            return text;
        }

        // V2 Source: src/core/align/layout_and_validate.py:148-160 (_next_auto_label)
        public static string NextAutoLabel(
            Dictionary<string, bool> usedUpper,
            ref int counter,
            object prefix)
        {
            string rule = NormalizeAutoLabelPrefix(prefix);
            int index = counter;
            while (true)
            {
                string candidate;
                if (rule.IndexOf(
                    "{n}", StringComparison.Ordinal) >= 0)
                {
                    candidate = rule.Replace(
                        "{n}",
                        index.ToString(
                            CultureInfo.InvariantCulture));
                }
                else
                {
                    candidate = rule +
                        index.ToString(
                            CultureInfo.InvariantCulture);
                }
                index++;
                string key = candidate.ToUpperInvariant();
                if (!usedUpper.ContainsKey(key))
                {
                    usedUpper[key] = true;
                    counter = index;
                    return candidate;
                }
            }
        }

        // V2 Source: src/core/align/layout_and_validate.py:163-169 (_boxes_intersect)
        public static bool BoxesIntersect(
            BBox? first,
            BBox? second,
            double pad)
        {
            if (!first.HasValue || !second.HasValue)
            {
                return false;
            }
            BBox a = first.Value;
            BBox b = second.Value;
            return a.X1 + pad > b.X0 &&
                b.X1 + pad > a.X0 &&
                a.Y1 + pad > b.Y0 &&
                b.Y1 + pad > a.Y0;
        }

        // V2 Source: src/core/align/layout_and_validate.py:268-381 (build_unlabeled_groups)
        public static List<AlignGroup> BuildUnlabeledGroups(
            IList<ScanContour> shapes,
            Dictionary<string, List<Point2D>> vertices,
            bool autoNumber,
            IList<string> existingLabels,
            object autoLabelColor,
            string alignLayer,
            object autoLabelPrefix)
        {
            List<ScanContour> valid = new List<ScanContour>();
            if (shapes != null)
            {
                for (int index = 0; index < shapes.Count; index++)
                {
                    ScanContour row = shapes[index];
                    if (row == null || !row.Closed)
                    {
                        continue;
                    }
                    BBox? box = LabelsAndProbe.BBoxOf(row);
                    if (box.HasValue &&
                        (!row.Area.HasValue || row.Area.Value > 1.0))
                    {
                        valid.Add(row);
                    }
                }
            }
            if (valid.Count == 0)
            {
                return new List<AlignGroup>();
            }
            List<ScanContour> rows =
                new List<ScanContour>(valid);
            AlignCollection.StableSort(
                rows,
                delegate(ScanContour first, ScanContour second)
                {
                    double firstArea =
                        -AlignValueHelpers.NumberOrZero(first.Area);
                    double secondArea =
                        -AlignValueHelpers.NumberOrZero(second.Area);
                    int compare = firstArea.CompareTo(secondArea);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    return string.CompareOrdinal(
                        AlignValueHelpers.UpperNoTrim(first.Handle),
                        AlignValueHelpers.UpperNoTrim(second.Handle));
                });
            Dictionary<string, int> rowRank =
                new Dictionary<string, int>();
            for (int index = 0; index < rows.Count; index++)
            {
                rowRank[AlignValueHelpers.StripUpper(
                    rows[index].Handle)] = index;
            }
            List<double> spans = new List<double>();
            for (int index = 0; index < rows.Count; index++)
            {
                BBox? box = LabelsAndProbe.BBoxOf(rows[index]);
                if (box.HasValue)
                {
                    Size2D size =
                        LabelsAndProbe.BBoxSize(box.Value);
                    spans.Add(Math.Max(size.Width, size.Height));
                }
            }
            spans.Sort();
            double unlabeledCell = spans.Count > 0
                ? spans[spans.Count / 2]
                : 200.0;
            unlabeledCell = Math.Max(
                100.0, Math.Min(2000.0, unlabeledCell));
            SpatialAndGeometry.BBoxGrid unlabeledGrid =
                SpatialAndGeometry.BuildBBoxGrid(
                    rows, unlabeledCell);

            Dictionary<string, string> parentByHandle =
                new Dictionary<string, string>();
            List<string> parentOrder = new List<string>();
            for (int rowIndex = 0;
                rowIndex < rows.Count;
                rowIndex++)
            {
                ScanContour row = rows[rowIndex];
                string innerHandle =
                    AlignValueHelpers.StripUpper(row.Handle);
                BBox? rowBoxValue =
                    LabelsAndProbe.BBoxOf(row);
                double innerArea =
                    AlignValueHelpers.NumberOrZero(row.Area);
                if (!rowBoxValue.HasValue)
                {
                    continue;
                }
                List<ScanContour> candidates =
                    SpatialAndGeometry.QueryBBoxGrid(
                        unlabeledGrid.Buckets,
                        unlabeledGrid.Large,
                        rows,
                        rowBoxValue,
                        unlabeledCell);
                string bestParent = null;
                double? bestArea = null;
                for (int candidateIndex = 0;
                    candidateIndex < candidates.Count;
                    candidateIndex++)
                {
                    ScanContour outer =
                        candidates[candidateIndex];
                    string outerHandle =
                        AlignValueHelpers.StripUpper(outer.Handle);
                    if (outerHandle == innerHandle)
                    {
                        continue;
                    }
                    double outerArea =
                        AlignValueHelpers.NumberOrZero(outer.Area);
                    if (outerArea <= innerArea * 1.001)
                    {
                        continue;
                    }
                    BBox? outerBox =
                        LabelsAndProbe.BBoxOf(outer);
                    if (!outerBox.HasValue ||
                        !SpatialAndGeometry.BBoxContains(
                            outerBox, rowBoxValue))
                    {
                        continue;
                    }
                    if (bestArea.HasValue &&
                        outerArea >= bestArea.Value)
                    {
                        continue;
                    }
                    if (SpatialAndGeometry.ShapeContains(
                        outer, row, vertices))
                    {
                        bestParent = outerHandle;
                        bestArea = outerArea;
                    }
                }
                if (!string.IsNullOrEmpty(bestParent))
                {
                    if (!parentByHandle.ContainsKey(innerHandle))
                    {
                        parentOrder.Add(innerHandle);
                    }
                    parentByHandle[innerHandle] = bestParent;
                }
            }
            Dictionary<string, ScanContour> rowByHandle =
                new Dictionary<string, ScanContour>();
            for (int index = 0; index < rows.Count; index++)
            {
                rowByHandle[AlignValueHelpers.StripUpper(
                    rows[index].Handle)] = rows[index];
            }
            Dictionary<string, List<ScanContour>> holesByParent =
                new Dictionary<string, List<ScanContour>>();
            Dictionary<string, bool> holeSet =
                new Dictionary<string, bool>();
            for (int index = 0; index < parentOrder.Count; index++)
            {
                string innerHandle = parentOrder[index];
                string parentHandle =
                    parentByHandle[innerHandle];
                int depth = 0;
                string current = innerHandle;
                Dictionary<string, bool> seenChain =
                    new Dictionary<string, bool>();
                while (parentByHandle.ContainsKey(current) &&
                    !seenChain.ContainsKey(current))
                {
                    seenChain[current] = true;
                    current = parentByHandle[current];
                    depth++;
                }
                if (depth % 2 == 1)
                {
                    holeSet[innerHandle] = true;
                    List<ScanContour> holeList;
                    if (!holesByParent.TryGetValue(
                        parentHandle, out holeList))
                    {
                        holeList = new List<ScanContour>();
                        holesByParent[parentHandle] = holeList;
                    }
                    holeList.Add(rowByHandle[innerHandle]);
                }
            }

            List<RawUnlabeledGroup> rawGroups =
                new List<RawUnlabeledGroup>();
            for (int index = 0; index < rows.Count; index++)
            {
                ScanContour row = rows[index];
                string handle =
                    AlignValueHelpers.StripUpper(row.Handle);
                if (holeSet.ContainsKey(handle))
                {
                    continue;
                }
                List<ScanContour> members =
                    new List<ScanContour>();
                members.Add(row);
                List<ScanContour> holes;
                if (holesByParent.TryGetValue(
                    handle, out holes))
                {
                    members.AddRange(holes);
                }
                List<BBox?> memberBoxes = new List<BBox?>();
                for (int memberIndex = 0;
                    memberIndex < members.Count;
                    memberIndex++)
                {
                    memberBoxes.Add(LabelsAndProbe.BBoxOf(
                        members[memberIndex]));
                }
                BBox? memberBox =
                    LabelsAndProbe.BBoxUnion(memberBoxes);
                RawUnlabeledGroup raw = new RawUnlabeledGroup();
                raw.Left = memberBox.HasValue
                    ? AlignMath.RoundToEven(
                        memberBox.Value.X0, 3)
                    : 0.0;
                raw.NegTop = memberBox.HasValue
                    ? -AlignMath.RoundToEven(
                        memberBox.Value.Y1, 3)
                    : 0.0;
                raw.Handle = handle;
                raw.Members = members;
                raw.BBox = memberBox;
                rawGroups.Add(raw);
            }
            AlignCollection.StableSort(
                rawGroups,
                delegate(RawUnlabeledGroup first,
                    RawUnlabeledGroup second)
                {
                    int compare = first.Left.CompareTo(second.Left);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    compare = first.NegTop.CompareTo(second.NegTop);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    return string.CompareOrdinal(
                        first.Handle, second.Handle);
                });
            Dictionary<string, bool> usedUpper =
                new Dictionary<string, bool>();
            if (existingLabels != null)
            {
                for (int index = 0;
                    index < existingLabels.Count;
                    index++)
                {
                    string cleaned =
                        LabelsAndProbe.CleanLabel(
                            existingLabels[index]);
                    if (!string.IsNullOrEmpty(cleaned))
                    {
                        usedUpper[cleaned.ToUpperInvariant()] = true;
                    }
                }
            }
            int colorAci = NormalizeAutoLabelColor(autoLabelColor);
            string labelPrefix =
                NormalizeAutoLabelPrefix(autoLabelPrefix);
            string alignLayerText =
                (string.IsNullOrEmpty(alignLayer)
                    ? LabelsAndProbe.ALIGN_LAYER
                    : alignLayer).Trim();
            int counter = 1;
            List<AlignGroup> output = new List<AlignGroup>();
            for (int index = 0; index < rawGroups.Count; index++)
            {
                RawUnlabeledGroup raw = rawGroups[index];
                string labelValue = "";
                string originalLayer = "0";
                if (autoNumber)
                {
                    labelValue = NextAutoLabel(
                        usedUpper, ref counter, labelPrefix);
                    string rawLayer = (
                        raw.Members[0].Layer ?? "").Trim();
                    if (rawLayer.Length > 0 &&
                        rawLayer != alignLayerText)
                    {
                        originalLayer = rawLayer;
                    }
                }
                AlignGroup group = new AlignGroup();
                group.Label = labelValue;
                group.Text = null;
                group.Unlabeled = true;
                group.AutoLabel = autoNumber;
                group.AutoLabelColor = autoNumber
                    ? (int?)colorAci
                    : (int?)null;
                group.AutoLabelLayer = autoNumber
                    ? originalLayer
                    : "";
                group.Anchor = raw.Members[0];
                group.Members = raw.Members;
                group.BBox = raw.BBox;
                group.OrderKey = new UnlabeledOrderKey(
                    raw.Left, raw.NegTop, raw.Handle);
                group.MappingDistance = 0.0;
                output.Add(group);
            }
            return output;
        }

        private sealed class RawUnlabeledGroup
        {
            public double Left;
            public double NegTop;
            public string Handle;
            public List<ScanContour> Members;
            public BBox? BBox;
        }

        // V2 Source: src/core/align/layout_and_validate.py:384-392 (_group_is_unlabeled)
        public static bool GroupIsUnlabeled(AlignGroup group)
        {
            if (group == null)
            {
                return true;
            }
            if (group.Unlabeled)
            {
                return true;
            }
            ScanText text = group.Text;
            if (text == null ||
                (text.Handle ?? "").Trim().Length == 0)
            {
                return true;
            }
            return false;
        }

        // V2 Source: src/core/align/layout_and_validate.py:395-416 (_estimate_label_width)
        public static double EstimateLabelWidth(
            string labelText,
            double labelHeight,
            ScanText sourceText)
        {
            double charUnits = 0.0;
            string text = labelText ?? "";
            for (int index = 0; index < text.Length; index++)
            {
                char ch = text[index];
                if (ch > 127)
                {
                    charUnits += 1.05;
                }
                else if ("1Il|i!.,;:/-'` ".IndexOf(ch) >= 0)
                {
                    charUnits += 0.55;
                }
                else
                {
                    charUnits +=
                        LabelsAndProbe.HORIZONTAL_LABEL_WIDTH_FACTOR;
                }
            }
            double estimate = Math.Max(
                labelHeight * (charUnits +
                    LabelsAndProbe.HORIZONTAL_LABEL_PADDING_FACTOR),
                labelHeight) *
                LabelsAndProbe.HORIZONTAL_LABEL_SAFETY_FACTOR;
            if (sourceText != null && labelHeight > 0.0)
            {
                BBox? sourceBox =
                    LabelsAndProbe._text_visual_bbox(sourceText);
                double sourceHeight = AlignValueHelpers.NumberOrZero(
                    sourceText.Height);
                if (sourceBox.HasValue && sourceHeight > 0.0)
                {
                    double sourceWidth =
                        sourceBox.Value.X1 - sourceBox.Value.X0;
                    if (sourceWidth > 0.0)
                    {
                        double scaled =
                            sourceWidth *
                            (labelHeight / sourceHeight) * 1.05;
                        if (scaled <= estimate * 2.5)
                        {
                            estimate = Math.Max(
                                estimate, scaled);
                        }
                    }
                }
            }
            return estimate;
        }
    }
}
