using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class PackingStrategy
    {
        // V2 Source: src/core/layout/packing_strategy.py:482-498 (initial ordering)
        private static int CompareStrictInitial(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RealLabelRank(first).CompareTo(
                RealLabelRank(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = NaturalLabel(first).CompareTo(
                NaturalLabel(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = Math.Round(
                first.SourceLeft, 3).CompareTo(
                    Math.Round(second.SourceLeft, 3));
            if (compare != 0)
            {
                return compare;
            }
            compare = Math.Round(
                second.SourceTop, 3).CompareTo(
                    Math.Round(first.SourceTop, 3));
            if (compare != 0)
            {
                return compare;
            }
            return string.CompareOrdinal(
                FirstHandle(first), FirstHandle(second));
        }

        // V2 Source: src/core/layout/packing_strategy.py:491-498 (initial ordering)
        private static int CompareNormalInitial(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RealLabelRank(first).CompareTo(
                RealLabelRank(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = Math.Round(
                first.SourceLeft, 3).CompareTo(
                    Math.Round(second.SourceLeft, 3));
            if (compare != 0)
            {
                return compare;
            }
            compare = Math.Round(
                second.SourceTop, 3).CompareTo(
                    Math.Round(first.SourceTop, 3));
            if (compare != 0)
            {
                return compare;
            }
            compare = NaturalLabel(first).CompareTo(
                NaturalLabel(second));
            if (compare != 0)
            {
                return compare;
            }
            return string.CompareOrdinal(
                FirstHandle(first), FirstHandle(second));
        }

        // V2 Source: src/core/layout/packing_strategy.py:522-528 (sort_height_area)
        private static int CompareHeightArea(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RealLabelRank(first).CompareTo(
                RealLabelRank(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Height, second.Height, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                ProfileAreaValue(first),
                ProfileAreaValue(second),
                0);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Width, second.Width, 1);
            if (compare != 0)
            {
                return compare;
            }
            return NaturalLabel(first).CompareTo(
                NaturalLabel(second));
        }

        // V2 Source: src/core/layout/packing_strategy.py:529-535 (sort_area_width)
        private static int CompareAreaWidth(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RealLabelRank(first).CompareTo(
                RealLabelRank(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                ProfileAreaValue(first),
                ProfileAreaValue(second),
                0);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Width, second.Width, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Height, second.Height, 1);
            if (compare != 0)
            {
                return compare;
            }
            return NaturalLabel(first).CompareTo(
                NaturalLabel(second));
        }

        // V2 Source: src/core/layout/packing_strategy.py:536-542 (sort_width_height)
        private static int CompareWidthHeight(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RealLabelRank(first).CompareTo(
                RealLabelRank(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Width, second.Width, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Height, second.Height, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                ProfileAreaValue(first),
                ProfileAreaValue(second),
                0);
            if (compare != 0)
            {
                return compare;
            }
            return NaturalLabel(first).CompareTo(
                NaturalLabel(second));
        }

        // V2 Source: src/core/layout/packing_strategy.py:543-552 (sort_shape_cluster)
        private static int CompareShapeCluster(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RealLabelRank(first).CompareTo(
                RealLabelRank(second));
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                Math.Max(first.Width, first.Height) / 50.0,
                Math.Max(second.Width, second.Height) / 50.0,
                0);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                Math.Min(first.Width, first.Height) / 30.0,
                Math.Min(second.Width, second.Height) / 30.0,
                0);
            if (compare != 0)
            {
                return compare;
            }
            double firstRect = Math.Max(
                first.Width * first.Height, 1.0);
            double secondRect = Math.Max(
                second.Width * second.Height, 1.0);
            compare = DescRounded(
                ProfileAreaValue(first) / firstRect,
                ProfileAreaValue(second) / secondRect,
                1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Height, second.Height, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(first.Width, second.Width, 1);
            if (compare != 0)
            {
                return compare;
            }
            return NaturalLabel(first).CompareTo(
                NaturalLabel(second));
        }

        // V2 Source: src/core/layout/packing_strategy.py:648-658 (tail_orders)
        private static int CompareTailHeightArea(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = DescRounded(
                first.Height, second.Height, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                ProfileAreaValue(first),
                ProfileAreaValue(second),
                0);
            if (compare != 0)
            {
                return compare;
            }
            return DescRounded(
                first.Width, second.Width, 1);
        }

        // V2 Source: src/core/layout/packing_strategy.py:652-654 (tail_orders)
        private static int CompareTailAreaWidth(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = DescRounded(
                ProfileAreaValue(first),
                ProfileAreaValue(second),
                0);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                first.Width, second.Width, 1);
            if (compare != 0)
            {
                return compare;
            }
            return DescRounded(
                first.Height, second.Height, 1);
        }

        // V2 Source: src/core/layout/packing_strategy.py:655-657 (tail_orders)
        private static int CompareTailWidthHeight(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = DescRounded(
                first.Width, second.Width, 1);
            if (compare != 0)
            {
                return compare;
            }
            compare = DescRounded(
                first.Height, second.Height, 1);
            if (compare != 0)
            {
                return compare;
            }
            return DescRounded(
                ProfileAreaValue(first),
                ProfileAreaValue(second),
                0);
        }

        // V2 Source: src/core/layout/packing_strategy.py:723-724 (synthetic row ordering)
        private static int CompareSyntheticRow(
            ScanContour first,
            ScanContour second)
        {
            double firstArea = first.Area.HasValue
                ? first.Area.Value
                : 0.0;
            double secondArea = second.Area.HasValue
                ? second.Area.Value
                : 0.0;
            int compare = secondArea.CompareTo(firstArea);
            if (compare != 0)
            {
                return compare;
            }
            return string.CompareOrdinal(
                (first.Handle ?? "").Trim().ToUpperInvariant(),
                (second.Handle ?? "").Trim().ToUpperInvariant());
        }

        // V2 Source: src/core/layout/packing_strategy.py:71 (sorted)
        private static List<LayoutPiece> StableSortPieces(
            IList<LayoutPiece> pieces,
            Comparison<LayoutPiece> comparison)
        {
            if (pieces == null)
            {
                return new List<LayoutPiece>();
            }
            List<SortEntry<LayoutPiece>> entries =
                new List<SortEntry<LayoutPiece>>();
            for (int index = 0; index < pieces.Count; index++)
            {
                entries.Add(new SortEntry<LayoutPiece>(
                    pieces[index], index));
            }
            entries.Sort(delegate(
                SortEntry<LayoutPiece> first,
                SortEntry<LayoutPiece> second)
            {
                int compare = comparison(
                    first.Value, second.Value);
                if (compare != 0)
                {
                    return compare;
                }
                return first.Index.CompareTo(second.Index);
            });
            List<LayoutPiece> result =
                new List<LayoutPiece>(entries.Count);
            for (int index = 0; index < entries.Count; index++)
            {
                result.Add(entries[index].Value);
            }
            return result;
        }

        // V2 Source: src/core/layout/packing_strategy.py:722-724 (sorted rows)
        private static List<T> StableSort<T>(
            IList<T> items,
            Comparison<T> comparison)
        {
            List<SortEntry<T>> entries =
                new List<SortEntry<T>>();
            if (items != null)
            {
                for (int index = 0; index < items.Count; index++)
                {
                    entries.Add(new SortEntry<T>(
                        items[index], index));
                }
            }
            entries.Sort(delegate(
                SortEntry<T> first,
                SortEntry<T> second)
            {
                int compare = comparison(
                    first.Value, second.Value);
                if (compare != 0)
                {
                    return compare;
                }
                return first.Index.CompareTo(second.Index);
            });
            List<T> result = new List<T>(entries.Count);
            for (int index = 0; index < entries.Count; index++)
            {
                result.Add(entries[index].Value);
            }
            return result;
        }

        // V2 Source: src/core/layout/packing_strategy.py:579-585 (order_sig)
        private static string OrderSignature(
            IList<LayoutPiece> pieces,
            LayoutOptions options)
        {
            StringBuilder builder = new StringBuilder();
            for (int index = 0; index < pieces.Count; index++)
            {
                LayoutPiece piece = pieces[index];
                string geom =
                    PackingBoard._piece_geom_signature(piece) ?? "";
                string source =
                    PackingBoard._piece_pian_source_key(
                        piece, options) ?? "";
                builder.Append(geom.Length.ToString(
                    CultureInfo.InvariantCulture));
                builder.Append(':');
                builder.Append(geom);
                builder.Append('|');
                builder.Append(source.Length.ToString(
                    CultureInfo.InvariantCulture));
                builder.Append(':');
                builder.Append(source);
                builder.Append('\n');
            }
            return builder.ToString();
        }

        // V2 Source: src/core/layout/packing_strategy.py:485-497 (real label sort key)
        private static int RealLabelRank(LayoutPiece piece)
        {
            return _piece_has_real_label(piece) ? 0 : 1;
        }

        // V2 Source: src/core/layout/packing_strategy.py:486-497 (natural label key)
        private static NaturalLabelKey NaturalLabel(LayoutPiece piece)
        {
            return DeviationAndRotation.NaturalLabelKeyFor(
                piece.Label ?? "");
        }

        // V2 Source: src/core/layout/packing_strategy.py:489-498 (members[0] handle)
        private static string FirstHandle(LayoutPiece piece)
        {
            if (piece.Members == null ||
                piece.Members.Count == 0)
            {
                return "";
            }
            return piece.Members[0].Handle ?? "";
        }

        // V2 Source: src/core/layout/packing_strategy.py:522-551 (rounded descending)
        private static int DescRounded(
            double first,
            double second,
            int digits)
        {
            return Math.Round(second, digits).CompareTo(
                Math.Round(first, digits));
        }

        // V2 Source: src/core/layout/packing_strategy.py:525-540 (profile area)
        private static double ProfileAreaValue(LayoutPiece piece)
        {
            return ProfileArea(piece);
        }

        // V2 Source: src/core/layout/packing_strategy.py:570-573 (lookahead)
        private static int LookaheadBoards()
        {
            object raw = OptionsAndPieces._facade_attr(
                "COMPACT_LOOKAHEAD_BOARDS",
                OptionsAndPieces.COMPACT_LOOKAHEAD_BOARDS);
            if (raw == null)
            {
                return 0;
            }
            return Convert.ToInt32(
                raw, CultureInfo.InvariantCulture);
        }

        // V2 Source: src/core/layout/packing_strategy.py:480 (time.time)
        private static double NowSeconds()
        {
            return (double)DateTime.UtcNow.Ticks /
                (double)TimeSpan.TicksPerSecond;
        }
    }
}
