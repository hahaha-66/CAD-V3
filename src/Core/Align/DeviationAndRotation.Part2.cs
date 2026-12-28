using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PureCS.Core.Align
{
    public static partial class DeviationAndRotation
    {
        // V2 Source: src/core/align/deviation_and_rotation.py:618-633 (left_facing_rotation)
        public static LeftFacingRotationResult LeftFacingRotation(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            VerticalRotationResult vertical = VerticalRotation(members, vertices);
            double angle = vertical.Angle;
            List<BBox?> boxes = new List<BBox?>();
            if (members != null)
            {
                for (int index = 0; index < members.Count; index++)
                {
                    boxes.Add(LabelsAndProbe.BBoxOf(members[index]));
                }
            }
            BBox? box = LabelsAndProbe.BBoxUnion(boxes);
            if (!box.HasValue)
            {
                return new LeftFacingRotationResult(angle, vertical.LongAngle, 0.0);
            }
            List<List<Point2D>> pointSets =
                SpatialAndGeometry.MemberPointSets(members, vertices);
            Point2D center = LabelsAndProbe.BBoxCenter(box.Value);
            List<List<Point2D>> rotatedSets = new List<List<Point2D>>();
            for (int setIndex = 0; setIndex < pointSets.Count; setIndex++)
            {
                List<Point2D> rotated = new List<Point2D>();
                for (int pointIndex = 0; pointIndex < pointSets[setIndex].Count; pointIndex++)
                {
                    rotated.Add(RotatePoint(pointSets[setIndex][pointIndex], center, angle));
                }
                rotatedSets.Add(rotated);
            }
            double score = CurveBendScore(rotatedSets);
            if (score > ARC_BEND_EPS)
            {
                angle += Math.PI;
            }
            return new LeftFacingRotationResult(angle, vertical.LongAngle, score);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:618-633 (left_facing_rotation)
        public static LeftFacingRotationResult left_facing_rotation(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            return LeftFacingRotation(members, vertices);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:636-704 (split_group_components)
        private static int FindRoot(int[] parent, int index)
        {
            while (parent[index] != index)
            {
                parent[index] = parent[parent[index]];
                index = parent[index];
            }
            return index;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:636-704 (split_group_components)
        private static void UnionRoots(int[] parent, int first, int second)
        {
            int firstRoot = FindRoot(parent, first);
            int secondRoot = FindRoot(parent, second);
            if (firstRoot != secondRoot)
            {
                parent[secondRoot] = firstRoot;
            }
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:636-704 (split_group_components)
        public static List<GroupComponent> SplitGroupComponents(
            AlignGroup group,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<ScanContour> members = group != null && group.Members != null
                ? new List<ScanContour>(group.Members)
                : new List<ScanContour>();
            List<BBox?> boxes = new List<BBox?>();
            int memberCount = members.Count;
            for (int index = 0; index < memberCount; index++)
            {
                boxes.Add(LabelsAndProbe.BBoxOf(members[index]));
            }
            int[] parent = new int[memberCount];
            for (int index = 0; index < memberCount; index++)
            {
                parent[index] = index;
            }
            bool hasDegenerateBox = false;
            for (int index = 0; index < memberCount; index++)
            {
                if (boxes[index].HasValue &&
                    (boxes[index].Value.X1 < boxes[index].Value.X0 - 1.0e-6 ||
                     boxes[index].Value.Y1 < boxes[index].Value.Y0 - 1.0e-6))
                {
                    hasDegenerateBox = true;
                    break;
                }
            }
            if (hasDegenerateBox)
            {
                for (int first = 0; first < memberCount; first++)
                {
                    for (int second = first + 1; second < memberCount; second++)
                    {
                        BBox? firstBox = boxes[first];
                        BBox? secondBox = boxes[second];
                        if (!firstBox.HasValue || !secondBox.HasValue ||
                            (!SpatialAndGeometry.BBoxContains(firstBox, secondBox) &&
                             !SpatialAndGeometry.BBoxContains(secondBox, firstBox)))
                        {
                            continue;
                        }
                        if (SpatialAndGeometry.ShapeContains(members[first], members[second], vertices) ||
                            SpatialAndGeometry.ShapeContains(members[second], members[first], vertices))
                        {
                            UnionRoots(parent, first, second);
                        }
                    }
                }
            }
            else
            {
                List<int> ordered = new List<int>();
                for (int index = 0; index < memberCount; index++)
                {
                    if (boxes[index].HasValue)
                    {
                        ordered.Add(index);
                    }
                }
                AlignCollection.StableSort(ordered, delegate(int first, int second)
                {
                    return boxes[first].Value.X0.CompareTo(boxes[second].Value.X0);
                });
                for (int position = 0; position < ordered.Count; position++)
                {
                    int first = ordered[position];
                    BBox firstBox = boxes[first].Value;
                    for (int secondPosition = position + 1; secondPosition < ordered.Count; secondPosition++)
                    {
                        int second = ordered[secondPosition];
                        BBox secondBox = boxes[second].Value;
                        if (secondBox.X0 > firstBox.X1 + 1.0e-6)
                        {
                            break;
                        }
                        if (!SpatialAndGeometry.BBoxContains(boxes[first], boxes[second]) &&
                            !SpatialAndGeometry.BBoxContains(boxes[second], boxes[first]))
                        {
                            continue;
                        }
                        if (SpatialAndGeometry.ShapeContains(members[first], members[second], vertices) ||
                            SpatialAndGeometry.ShapeContains(members[second], members[first], vertices))
                        {
                            UnionRoots(parent, first, second);
                        }
                    }
                }
            }

            Dictionary<int, List<ScanContour>> buckets =
                new Dictionary<int, List<ScanContour>>();
            List<int> rootOrder = new List<int>();
            for (int index = 0; index < memberCount; index++)
            {
                int root = FindRoot(parent, index);
                List<ScanContour> bucket;
                if (!buckets.TryGetValue(root, out bucket))
                {
                    bucket = new List<ScanContour>();
                    buckets[root] = bucket;
                    rootOrder.Add(root);
                }
                bucket.Add(members[index]);
            }
            List<GroupComponent> components = new List<GroupComponent>();
            for (int rootIndex = 0; rootIndex < rootOrder.Count; rootIndex++)
            {
                List<ScanContour> membersInComponent = buckets[rootOrder[rootIndex]];
                AlignCollection.StableSort(membersInComponent, delegate(ScanContour first, ScanContour second)
                {
                    return string.CompareOrdinal(first.Handle ?? "", second.Handle ?? "");
                });
                List<BBox?> componentBoxes = new List<BBox?>();
                for (int index = 0; index < membersInComponent.Count; index++)
                {
                    componentBoxes.Add(LabelsAndProbe.BBoxOf(membersInComponent[index]));
                }
                GroupComponent component = new GroupComponent();
                component.Members = membersInComponent;
                component.BBox = LabelsAndProbe.BBoxUnion(componentBoxes);
                components.Add(component);
            }
            AlignCollection.StableSort(components, delegate(GroupComponent first, GroupComponent second)
            {
                double firstY1 = first.BBox.HasValue ? first.BBox.Value.Y1 : 0.0;
                double secondY1 = second.BBox.HasValue ? second.BBox.Value.Y1 : 0.0;
                int compare = secondY1.CompareTo(firstY1);
                if (compare != 0)
                {
                    return compare;
                }
                double firstX0 = first.BBox.HasValue ? first.BBox.Value.X0 : 0.0;
                double secondX0 = second.BBox.HasValue ? second.BBox.Value.X0 : 0.0;
                compare = firstX0.CompareTo(secondX0);
                if (compare != 0)
                {
                    return compare;
                }
                string firstHandle = first.Members.Count > 0 ? (first.Members[0].Handle ?? "") : "";
                string secondHandle = second.Members.Count > 0 ? (second.Members[0].Handle ?? "") : "";
                return string.CompareOrdinal(firstHandle, secondHandle);
            });
            return components;
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:636-704 (split_group_components)
        public static List<GroupComponent> split_group_components(
            AlignGroup group,
            Dictionary<string, List<Point2D>> vertices)
        {
            return SplitGroupComponents(group, vertices);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:707-718 (natural_label_key)
        public static NaturalLabelKey NaturalLabelKeyFor(string label)
        {
            string text = LabelsAndProbe.CleanLabel(label);
            string upper = text.ToUpperInvariant();
            List<NaturalToken> tokens = new List<NaturalToken>();
            System.Text.RegularExpressions.MatchCollection matches =
                LabelsAndProbe._NATURAL_TOKEN_RE.Matches(upper);
            for (int index = 0; index < matches.Count; index++)
            {
                string part = matches[index].Value;
                bool isDigits = part.Length > 0;
                StringBuilder normDigits = null;
                for (int charIndex = 0; charIndex < part.Length; charIndex++)
                {
                    char ch = part[charIndex];
                    if (ch >= '0' && ch <= '9')
                    {
                        if (normDigits != null)
                        {
                            normDigits.Append(ch);
                        }
                        continue;
                    }
                    int digitValue = CharUnicodeInfo.GetDecimalDigitValue(ch);
                    if (digitValue >= 0 && digitValue <= 9)
                    {
                        if (normDigits == null)
                        {
                            normDigits = new StringBuilder(
                                part, 0, charIndex, part.Length);
                        }
                        normDigits.Append((char)('0' + digitValue));
                        continue;
                    }
                    isDigits = false;
                    break;
                }
                if (isDigits)
                {
                    string asciiDigits = normDigits != null
                        ? normDigits.ToString()
                        : part;
                    string trimmed = asciiDigits.TrimStart('0');
                    long parsed;
                    if (trimmed.Length == 0)
                    {
                        tokens.Add(NaturalToken.Numeric(0L));
                    }
                    else if (long.TryParse(
                        trimmed,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out parsed))
                    {
                        tokens.Add(NaturalToken.Numeric(parsed));
                    }
                    else
                    {
                        tokens.Add(NaturalToken.Textual(
                            "#" +
                            trimmed.Length.ToString(
                                "D10", CultureInfo.InvariantCulture) +
                            ":" + trimmed));
                    }
                }
                else
                {
                    tokens.Add(NaturalToken.Textual(part));
                }
            }
            if (tokens.Count == 0)
            {
                tokens.Add(NaturalToken.Textual(upper));
            }
            return new NaturalLabelKey(tokens, text);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:707-718 (natural_label_key)
        public static NaturalLabelKey NaturalLabelKeyValue(string label)
        {
            return NaturalLabelKeyFor(label);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:707-718 (natural_label_key)
        public static NaturalLabelKey natural_label_key(string label)
        {
            return NaturalLabelKeyFor(label);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:721-729 (_label_order_key)
        public static LabelOrderKey LabelOrderKeyFor(ScanText text, ScanContour shape)
        {
            NaturalLabelKey code = NaturalLabelKeyFor(text.Label);
            BBox? box = LabelsAndProbe.BBoxOf(shape);
            double negCenterY = 0.0;
            double centerX = 0.0;
            if (box.HasValue)
            {
                Point2D center = LabelsAndProbe.BBoxCenter(box.Value);
                negCenterY = -center.Y;
                centerX = center.X;
            }
            return new LabelOrderKey(code, negCenterY, centerX, text.Handle);
        }

        // V2 Source: src/core/align/deviation_and_rotation.py:721-729 (_label_order_key)
        public static LabelOrderKey _label_order_key(ScanText text, ScanContour shape)
        {
            return LabelOrderKeyFor(text, shape);
        }
    }
}
