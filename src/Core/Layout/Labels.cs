using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public sealed class BoardFooterLine
    {
        public string Kind;
        public string Text;
        public double X;
        public double Y;
        public double Height;
        public double MaxWidth;
        public int Color;

        // V2 Source: src/core/layout/labels.py:941-949 (_build_board_footer_lines result)
        public BoardFooterLine(
            string kind,
            string text,
            double x,
            double y,
            double height,
            double maxWidth,
            int color)
        {
            Kind = kind;
            Text = text;
            X = x;
            Y = y;
            Height = height;
            MaxWidth = maxWidth;
            Color = color;
        }
    }

    public static partial class Labels
    {
        // V2 Source: src/core/layout/options_and_pieces.py:26-26 (LABEL_GAP)
        public const double LABEL_GAP = 15.0;
        // V2 Source: src/core/layout/options_and_pieces.py:95-95 (PROFILE_STEP)
        public const double PROFILE_STEP = 1.5;
        // V2 Source: src/core/layout/options_and_pieces.py:131-131 (EPS)
        public const double EPS = 1.0e-6;
        // V2 Source: src/core/layout/profile_and_frontier.py:490-490 (_LABEL_WINDOW_CACHE_LIMIT)
        public const int _LABEL_WINDOW_CACHE_LIMIT = 256;

        // V2 Source: src/core/layout/labels.py:901-913 (dict .get optional field lookup)
        private static object _optional_field(object target, string name)
        {
            if (target == null)
            {
                return null;
            }
            FieldInfo field = target.GetType().GetField(name);
            return field == null ? null : field.GetValue(target);
        }

        // V2 Source: src/core/layout/labels.py:901-901 (item.get("_pian_expanded") lookup)
        private static bool _optional_bool(object target, string name)
        {
            object value = _optional_field(target, name);
            return value is bool && (bool)value;
        }

        // V2 Source: src/core/layout/labels.py:901-904 (item.get optional string lookup)
        private static string _optional_string(object target, string name)
        {
            object value = _optional_field(target, name);
            return value as string;
        }

        // V2 Source: src/core/layout/labels.py:913-913 (board.get("repeat_count") lookup)
        private static int _optional_int(object target, string name)
        {
            object value = _optional_field(target, name);
            return value is int ? (int)value : 0;
        }

        private static readonly Dictionary<object, int> _WINDOW_IDENTITY_IDS =
            new Dictionary<object, int>(ReferenceIdentityComparer.Instance);
        private static int _NEXT_WINDOW_IDENTITY_ID = 1;

        public static void ClearWindowIdentityCache()
        {
            _WINDOW_IDENTITY_IDS.Clear();
            _NEXT_WINDOW_IDENTITY_ID = 1;
        }

        private sealed class ReferenceIdentityComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceIdentityComparer Instance =
                new ReferenceIdentityComparer();

            // V2 Source: src/core/layout/labels.py:447-451 (object identity cache key)
            public new bool Equals(object first, object second)
            {
                return object.ReferenceEquals(first, second);
            }

            // V2 Source: src/core/layout/labels.py:447-451 (object identity cache key)
            public int GetHashCode(object value)
            {
                return value == null
                    ? 0
                    : RuntimeHelpers.GetHashCode(value);
            }
        }

        private sealed class BandMap
        {
            public IList<List<Span2D>> Sequence;
            public Dictionary<int, List<Span2D>> Mapping;
            public bool IsTuple;

            // V2 Source: src/core/layout/labels.py:166-173 (_band_map_row container)
            public bool IsSequence
            {
                get { return Sequence != null; }
            }

            // V2 Source: src/core/layout/labels.py:447-451 (band_map identity)
            public object Identity
            {
                get { return IsSequence ? (object)Sequence : (object)Mapping; }
            }

            // V2 Source: src/core/layout/labels.py:176-219 (_window_x_intersection container)
            public bool IsEmpty
            {
                get
                {
                    if (IsSequence)
                    {
                        return Sequence.Count == 0;
                    }
                    return Mapping == null || Mapping.Count == 0;
                }
            }

            // V2 Source: src/core/layout/labels.py:683-688 (profile spans tuple)
            public static BandMap FromSequence(
                IList<List<Span2D>> sequence,
                bool isTuple)
            {
                BandMap result = new BandMap();
                result.Sequence = sequence;
                result.IsTuple = isTuple;
                return result;
            }

            // V2 Source: src/core/layout/labels.py:81-163 (_piece_band_intervals dictionary)
            public static BandMap FromMapping(
                Dictionary<int, List<Span2D>> mapping)
            {
                BandMap result = new BandMap();
                result.Mapping = mapping;
                result.IsTuple = false;
                return result;
            }
        }

        private struct FullWindowCacheKey : IEquatable<FullWindowCacheKey>
        {
            public int KBands;
            public int Stride;
            public double Step;
            public bool HasLower;
            public double Lower;
            public int UpperState;

            // V2 Source: src/core/layout/labels.py:278-281 (full window cache key)
            public bool Equals(FullWindowCacheKey other)
            {
                return KBands == other.KBands &&
                    Stride == other.Stride &&
                    Step == other.Step &&
                    HasLower == other.HasLower &&
                    (!HasLower || Lower == other.Lower) &&
                    UpperState == other.UpperState;
            }

            // V2 Source: src/core/layout/labels.py:278-281 (full window cache key)
            public override bool Equals(object obj)
            {
                return obj is FullWindowCacheKey &&
                    Equals((FullWindowCacheKey)obj);
            }

            // V2 Source: src/core/layout/labels.py:278-281 (full window cache key)
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = KBands;
                    hash = hash * 397 ^ Stride;
                    hash = hash * 397 ^ Step.GetHashCode();
                    hash = hash * 397 ^ (HasLower ? 1 : 0);
                    if (HasLower)
                    {
                        hash = hash * 397 ^ Lower.GetHashCode();
                    }
                    hash = hash * 397 ^ UpperState;
                    return hash;
                }
            }
        }

        private sealed class WindowRow
        {
            public double LocalCy;
            public double SpanLo;
            public double SpanHi;

            // V2 Source: src/core/layout/labels.py:348-422 (full window row)
            public WindowRow(double localCy, double spanLo, double spanHi)
            {
                LocalCy = localCy;
                SpanLo = spanLo;
                SpanHi = spanHi;
            }
        }

        private sealed class LabelBandPrecomp
        {
            public double[] OrderedLo;
            public double[] OrderedHi;
            public bool[] MultiFlags;
            public List<Span2D>[] BandRows;
            public int[] Indices;
            public double MaxBandWidth;
            public int[] MultiPositions;
            public Dictionary<FullWindowCacheKey, List<WindowRow>> FullWindowCache;
        }

        private sealed class LabelWindowCacheEntry
        {
            public LabelBandPrecomp Precomp;
            public object BandMapIdentity;
            public double LocalX;
            public double LocalY;
            public double UsableW;
            public double UsableH;
        }

        private sealed class SearchPosition
        {
            public double X;
            public double Y;

            // V2 Source: src/core/layout/labels.py:742-744 (_search_orientation result)
            public SearchPosition(double x, double y)
            {
                X = x;
                Y = y;
            }
        }

        private sealed class FitCandidate
        {
            public double Score;
            public double CX;
            public double CY;
            public double UsableW;
            public double UsableH;

            // V2 Source: src/core/layout/labels.py:545-579 (window candidate tuple)
            public FitCandidate(
                double score,
                double cx,
                double cy,
                double usableW,
                double usableH)
            {
                Score = score;
                CX = cx;
                CY = cy;
                UsableW = usableW;
                UsableH = usableH;
            }
        }

        // V2 Source: src/core/layout/labels.py:26-76 (_intersect_x_intervals)
        public static List<Span2D> _intersect_x_intervals(
            IList<Span2D> intervalsA,
            IList<Span2D> intervalsB)
        {
            int la = intervalsA == null ? 0 : intervalsA.Count;
            int lb = intervalsB == null ? 0 : intervalsB.Count;
            List<Span2D> output = new List<Span2D>();
            if (la == 0 || lb == 0)
            {
                return output;
            }
            if (la == 1)
            {
                double a0 = intervalsA[0].Start;
                double a1 = intervalsA[0].End;
                for (int index = 0; index < lb; index++)
                {
                    double b0 = intervalsB[index].Start;
                    double b1 = intervalsB[index].End;
                    double lo = a0 > b0 ? a0 : b0;
                    double hi = a1 < b1 ? a1 : b1;
                    if (hi > lo + EPS)
                    {
                        output.Add(new Span2D(lo, hi));
                    }
                    if (b1 >= a1)
                    {
                        break;
                    }
                }
                return output;
            }
            if (lb == 1)
            {
                double b0 = intervalsB[0].Start;
                double b1 = intervalsB[0].End;
                for (int index = 0; index < la; index++)
                {
                    double a0 = intervalsA[index].Start;
                    double a1 = intervalsA[index].End;
                    double lo = a0 > b0 ? a0 : b0;
                    double hi = a1 < b1 ? a1 : b1;
                    if (hi > lo + EPS)
                    {
                        output.Add(new Span2D(lo, hi));
                    }
                    if (a1 >= b1)
                    {
                        break;
                    }
                }
                return output;
            }
            int i = 0;
            int j = 0;
            double curA0 = intervalsA[0].Start;
            double curA1 = intervalsA[0].End;
            double curB0 = intervalsB[0].Start;
            double curB1 = intervalsB[0].End;
            while (true)
            {
                double lo = curA0 > curB0 ? curA0 : curB0;
                double hi = curA1 < curB1 ? curA1 : curB1;
                if (hi > lo + EPS)
                {
                    output.Add(new Span2D(lo, hi));
                }
                if (curA1 < curB1)
                {
                    i++;
                    if (i == la)
                    {
                        break;
                    }
                    curA0 = intervalsA[i].Start;
                    curA1 = intervalsA[i].End;
                }
                else
                {
                    j++;
                    if (j == lb)
                    {
                        break;
                    }
                    curB0 = intervalsB[j].Start;
                    curB1 = intervalsB[j].End;
                }
            }
            return output;
        }

        // V2 Source: src/core/layout/labels.py:79-163 (_piece_band_intervals)
        public static void _piece_band_intervals(
            BoardItem item,
            out Dictionary<int, List<Span2D>> bandMap,
            out List<int> indices,
            out double step)
        {
            BandMap mapped = _piece_band_intervals_core(
                item, null, out indices, out step);
            bandMap = mapped.Mapping;
        }

        // V2 Source: src/core/layout/labels.py:79-163 (_piece_band_intervals)
        private static BandMap _piece_band_intervals_core(
            BoardItem item,
            IList<List<Point2D>> polygons,
            out List<int> indices,
            out double step)
        {
            PieceProfile profile = item == null ? null : item.Profile;
            step = profile != null && profile.Step != 0.0
                ? profile.Step
                : PROFILE_STEP;
            Dictionary<int, List<Span2D>> mapping =
                new Dictionary<int, List<Span2D>>();
            if (profile != null &&
                profile.BandsMulti != null &&
                profile.BandsMulti.Count > 0)
            {
                bool ready = true;
                for (int bandPos = 0;
                     bandPos < profile.BandsMulti.Count;
                     bandPos++)
                {
                    BandMulti band = profile.BandsMulti[bandPos];
                    List<Span2D> segs = band.Segments;
                    double? lastHi = null;
                    if (segs != null)
                    {
                        for (int segPos = 0; segPos < segs.Count; segPos++)
                        {
                            double lo = segs[segPos].Start;
                            double hi = segs[segPos].End;
                            if (hi <= lo + EPS)
                            {
                                continue;
                            }
                            if (lastHi.HasValue && lo < lastHi.Value)
                            {
                                ready = false;
                                break;
                            }
                            lastHi = hi;
                        }
                    }
                    if (!ready)
                    {
                        break;
                    }
                }
                if (ready)
                {
                    for (int bandPos = 0;
                         bandPos < profile.BandsMulti.Count;
                         bandPos++)
                    {
                        BandMulti band = profile.BandsMulti[bandPos];
                        List<Span2D> valid = new List<Span2D>();
                        if (band.Segments != null)
                        {
                            for (int segPos = 0;
                                 segPos < band.Segments.Count;
                                 segPos++)
                            {
                                Span2D seg = band.Segments[segPos];
                                if (seg.End > seg.Start + EPS)
                                {
                                    valid.Add(new Span2D(seg.Start, seg.End));
                                }
                            }
                        }
                        if (valid.Count > 0)
                        {
                            mapping[band.Index] = valid;
                        }
                    }
                }
                else
                {
                    for (int bandPos = 0;
                         bandPos < profile.BandsMulti.Count;
                         bandPos++)
                    {
                        BandMulti band = profile.BandsMulti[bandPos];
                        List<Span2D> valid = new List<Span2D>();
                        if (band.Segments != null)
                        {
                            for (int segPos = 0;
                                 segPos < band.Segments.Count;
                                 segPos++)
                            {
                                Span2D seg = band.Segments[segPos];
                                if (seg.End > seg.Start + EPS)
                                {
                                    valid.Add(new Span2D(seg.Start, seg.End));
                                }
                            }
                        }
                        if (valid.Count > 0)
                        {
                            valid.Sort(delegate(Span2D first, Span2D second)
                            {
                                int compare = first.Start.CompareTo(second.Start);
                                if (compare != 0)
                                {
                                    return compare;
                                }
                                return first.End.CompareTo(second.End);
                            });
                            mapping[band.Index] = valid;
                        }
                    }
                }
            }
            if (mapping.Count == 0 &&
                profile != null &&
                profile.BandsFull != null &&
                profile.BandsFull.Count > 0)
            {
                for (int bandPos = 0;
                     bandPos < profile.BandsFull.Count;
                     bandPos++)
                {
                    BandFull band = profile.BandsFull[bandPos];
                    if (band.Right > band.Left + EPS)
                    {
                        List<Span2D> row = new List<Span2D>();
                        row.Add(new Span2D(band.Left, band.Right));
                        mapping[band.Index] = row;
                    }
                }
            }
            if (mapping.Count == 0 && item != null)
            {
                BBox shape = item.ShapeTarget;
                if (polygons != null && polygons.Count > 0)
                {
                    double sy0 = shape.Y0;
                    double sy1 = shape.Y1;
                    double ph = Math.Max(1.0, sy1 - sy0);
                    int count = Math.Max(1, (int)Math.Ceiling(ph / step));
                    bool hasPoint = false;
                    double ox = 0.0;
                    double oy = 0.0;
                    for (int polyPos = 0; polyPos < polygons.Count; polyPos++)
                    {
                        List<Point2D> poly = polygons[polyPos];
                        if (poly == null)
                        {
                            continue;
                        }
                        for (int pointPos = 0;
                             pointPos < poly.Count;
                             pointPos++)
                        {
                            Point2D point = poly[pointPos];
                            if (!hasPoint)
                            {
                                ox = point.X;
                                oy = point.Y;
                                hasPoint = true;
                            }
                            else
                            {
                                if (point.X < ox)
                                {
                                    ox = point.X;
                                }
                                if (point.Y < oy)
                                {
                                    oy = point.Y;
                                }
                            }
                        }
                    }
                    if (hasPoint)
                    {
                        for (int band = 0; band < count; band++)
                        {
                            double yLocal = oy + (band + 0.5) * step;
                            List<double> xsHit = new List<double>();
                            for (int polyPos = 0;
                                 polyPos < polygons.Count;
                                 polyPos++)
                            {
                                List<Point2D> poly = polygons[polyPos];
                                if (poly == null || poly.Count < 3)
                                {
                                    continue;
                                }
                                int pointCount = poly.Count;
                                for (int pointPos = 0;
                                     pointPos < pointCount;
                                     pointPos++)
                                {
                                    Point2D first = poly[pointPos];
                                    Point2D second =
                                        poly[(pointPos + 1) % pointCount];
                                    if ((first.Y <= yLocal &&
                                         yLocal < second.Y) ||
                                        (second.Y <= yLocal &&
                                         yLocal < first.Y))
                                    {
                                        double t = (yLocal - first.Y) /
                                            (second.Y - first.Y);
                                        xsHit.Add(
                                            first.X +
                                            t * (second.X - first.X) - ox);
                                    }
                                }
                            }
                            if (xsHit.Count >= 2)
                            {
                                xsHit.Sort();
                                List<Span2D> segs = new List<Span2D>();
                                for (int hit = 0;
                                     hit < xsHit.Count - 1;
                                     hit += 2)
                                {
                                    double lo = xsHit[hit];
                                    double hi = xsHit[hit + 1];
                                    if (hi > lo + EPS)
                                    {
                                        segs.Add(new Span2D(lo, hi));
                                    }
                                }
                                if (segs.Count > 0)
                                {
                                    mapping[band] = segs;
                                }
                            }
                        }
                    }
                }
                if (mapping.Count == 0)
                {
                    double pw = Math.Max(1.0, shape.X1 - shape.X0);
                    double ph = Math.Max(1.0, shape.Y1 - shape.Y0);
                    int count = Math.Max(1, (int)Math.Ceiling(ph / step));
                    for (int band = 0; band < count; band++)
                    {
                        List<Span2D> row = new List<Span2D>();
                        row.Add(new Span2D(0.0, pw));
                        mapping[band] = row;
                    }
                }
            }
            indices = new List<int>(mapping.Keys);
            indices.Sort();
            return BandMap.FromMapping(mapping);
        }

        // V2 Source: src/core/layout/labels.py:166-173 (_band_map_row)
        private static List<Span2D> _band_map_row(BandMap bandMap, int bandIndex)
        {
            if (bandMap == null)
            {
                return null;
            }
            if (bandMap.IsSequence)
            {
                if (bandIndex < 0 || bandIndex >= bandMap.Sequence.Count)
                {
                    return null;
                }
                return bandMap.Sequence[bandIndex];
            }
            List<Span2D> row;
            if (bandMap.Mapping != null &&
                bandMap.Mapping.TryGetValue(bandIndex, out row))
            {
                return row;
            }
            return null;
        }

        // V2 Source: src/core/layout/labels.py:176-219 (_window_x_intersection)
        private static List<Span2D> _window_x_intersection(
            BandMap bandMap,
            int bStart,
            int k_bands)
        {
            double baseLo = -1.0e30;
            double baseHi = 1.0e30;
            List<List<Span2D>> multiRows = new List<List<Span2D>>();
            for (int j = 0; j < k_bands; j++)
            {
                int bandIndex = bStart + j;
                List<Span2D> segs = _band_map_row(bandMap, bandIndex);
                if (segs == null || segs.Count == 0)
                {
                    return new List<Span2D>();
                }
                double rowLo = segs[0].Start;
                double rowHi = segs[segs.Count - 1].End;
                if (rowLo > baseLo)
                {
                    baseLo = rowLo;
                }
                if (rowHi < baseHi)
                {
                    baseHi = rowHi;
                }
                if (baseHi <= baseLo + EPS)
                {
                    return new List<Span2D>();
                }
                if (segs.Count > 1)
                {
                    multiRows.Add(segs);
                }
            }
            List<Span2D> current = new List<Span2D>();
            current.Add(new Span2D(baseLo, baseHi));
            for (int rowPos = 0; rowPos < multiRows.Count; rowPos++)
            {
                List<Span2D> row = multiRows[rowPos];
                if (current.Count == 1)
                {
                    double a0 = current[0].Start;
                    double a1 = current[0].End;
                    List<Span2D> next = new List<Span2D>();
                    for (int segPos = 0; segPos < row.Count; segPos++)
                    {
                        double b0 = row[segPos].Start;
                        double b1 = row[segPos].End;
                        double lo = a0 > b0 ? a0 : b0;
                        double hi = a1 < b1 ? a1 : b1;
                        if (hi > lo + EPS)
                        {
                            next.Add(new Span2D(lo, hi));
                        }
                        if (b1 >= a1)
                        {
                            break;
                        }
                    }
                    current = next;
                }
                else
                {
                    current = _intersect_x_intervals(current, row);
                }
                if (current.Count == 0)
                {
                    return current;
                }
            }
            return current;
        }

        // V2 Source: src/core/layout/labels.py:222-262 (_label_band_precomp)
        private static LabelBandPrecomp _label_band_precomp(
            BandMap bandMap,
            IList<int> indices,
            double? maxBandWidth)
        {
            List<double> orderedLo = new List<double>();
            List<double> orderedHi = new List<double>();
            List<bool> multiFlags = new List<bool>();
            List<List<Span2D>> bandRows = new List<List<Span2D>>();
            double maximum;
            bool scanWidths;
            if (!maxBandWidth.HasValue)
            {
                maximum = 0.0;
                scanWidths = true;
            }
            else
            {
                maximum = maxBandWidth.Value;
                scanWidths = false;
            }
            int count = indices == null ? 0 : indices.Count;
            for (int pos = 0; pos < count; pos++)
            {
                int bandIndex = indices[pos];
                List<Span2D> segs = _band_map_row(bandMap, bandIndex);
                if (segs == null || segs.Count == 0)
                {
                    return null;
                }
                List<Span2D> row = new List<Span2D>(segs);
                bandRows.Add(row);
                orderedLo.Add(row[0].Start);
                orderedHi.Add(row[row.Count - 1].End);
                if (scanWidths)
                {
                    for (int segPos = 0; segPos < row.Count; segPos++)
                    {
                        double widthSeg = row[segPos].End - row[segPos].Start;
                        if (widthSeg > maximum)
                        {
                            maximum = widthSeg;
                        }
                    }
                }
                multiFlags.Add(row.Count > 1);
            }
            LabelBandPrecomp result = new LabelBandPrecomp();
            result.OrderedLo = orderedLo.ToArray();
            result.OrderedHi = orderedHi.ToArray();
            result.MultiFlags = multiFlags.ToArray();
            result.BandRows = bandRows.ToArray();
            result.Indices = new int[count];
            for (int pos = 0; pos < count; pos++)
            {
                result.Indices[pos] = indices[pos];
            }
            result.MaxBandWidth = maximum;
            List<int> multiPositions = new List<int>();
            for (int pos = 0; pos < multiFlags.Count; pos++)
            {
                if (multiFlags[pos])
                {
                    multiPositions.Add(pos);
                }
            }
            result.MultiPositions = multiPositions.ToArray();
            result.FullWindowCache =
                new Dictionary<FullWindowCacheKey, List<WindowRow>>();
            return result;
        }

        // V2 Source: bisect.bisect_left (standard library helper)
        private static int _bisect_left(int[] values, int target)
        {
            int lo = 0;
            int hi = values.Length;
            while (lo < hi)
            {
                int middle = (lo + hi) / 2;
                if (values[middle] < target)
                {
                    lo = middle + 1;
                }
                else
                {
                    hi = middle;
                }
            }
            return lo;
        }

        // V2 Source: bisect.bisect_right (standard library helper)
        private static int _bisect_right(int[] values, int target)
        {
            int lo = 0;
            int hi = values.Length;
            while (lo < hi)
            {
                int middle = (lo + hi) / 2;
                if (target < values[middle])
                {
                    hi = middle;
                }
                else
                {
                    lo = middle + 1;
                }
            }
            return lo;
        }

        // V2 Source: src/core/layout/labels.py:368-384 (row identity/equality)
        private static bool _rows_equal(
            List<Span2D> first,
            List<Span2D> second)
        {
            if (object.ReferenceEquals(first, second))
            {
                return true;
            }
            if (first == null || second == null ||
                first.Count != second.Count)
            {
                return false;
            }
            for (int index = 0; index < first.Count; index++)
            {
                if (first[index].Start != second[index].Start ||
                    first[index].End != second[index].End)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/layout/labels.py:269-425 (_label_full_window_rows)
        private static List<WindowRow> _label_full_window_rows(
            LabelBandPrecomp precomp,
            int k_bands,
            int stride,
            double step,
            double? lowerLimitLocal,
            bool? upper)
        {
            if (precomp == null)
            {
                return null;
            }
            if (precomp.FullWindowCache == null)
            {
                precomp.FullWindowCache =
                    new Dictionary<FullWindowCacheKey, List<WindowRow>>();
            }
            FullWindowCacheKey cacheKey = new FullWindowCacheKey();
            cacheKey.KBands = k_bands;
            cacheKey.Stride = stride;
            cacheKey.Step = step;
            cacheKey.HasLower = lowerLimitLocal.HasValue;
            cacheKey.Lower = lowerLimitLocal.HasValue
                ? lowerLimitLocal.Value
                : 0.0;
            cacheKey.UpperState = !upper.HasValue
                ? 0
                : (upper.Value ? 2 : 1);
            List<WindowRow> cached;
            if (precomp.FullWindowCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }
            int[] indices = precomp.Indices;
            if (indices == null)
            {
                return null;
            }
            double[] orderedLo = precomp.OrderedLo;
            double[] orderedHi = precomp.OrderedHi;
            bool[] multiFlags = precomp.MultiFlags;
            List<Span2D>[] bandRows = precomp.BandRows;
            int[] multiPositions = precomp.MultiPositions;
            if (multiPositions == null)
            {
                List<int> computed = new List<int>();
                for (int pos = 0; pos < multiFlags.Length; pos++)
                {
                    if (multiFlags[pos])
                    {
                        computed.Add(pos);
                    }
                }
                multiPositions = computed.ToArray();
            }
            int n = indices.Length;
            List<WindowRow> rows = new List<WindowRow>();
            if (k_bands <= n)
            {
                LinkedList<int> dqLo = new LinkedList<int>();
                LinkedList<int> dqHi = new LinkedList<int>();
                bool hasAnyMulti = multiPositions.Length > 0;
                List<List<Span2D>> frontAccs = new List<List<Span2D>>();
                List<List<Span2D>> backRows = new List<List<Span2D>>();
                List<Span2D> backAcc = null;
                int qL = 0;
                int qR = 0;
                List<Span2D> prevFt = null;
                List<Span2D> prevBa = null;
                List<Span2D> prevMi = new List<Span2D>();
                for (int pos = 0; pos < n; pos++)
                {
                    double loV = orderedLo[pos];
                    while (dqLo.Last != null &&
                           orderedLo[dqLo.Last.Value] <= loV)
                    {
                        dqLo.RemoveLast();
                    }
                    dqLo.AddLast(pos);
                    double hiV = orderedHi[pos];
                    while (dqHi.Last != null &&
                           orderedHi[dqHi.Last.Value] >= hiV)
                    {
                        dqHi.RemoveLast();
                    }
                    dqHi.AddLast(pos);
                    int start = pos - k_bands + 1;
                    if (start < 0)
                    {
                        continue;
                    }
                    if (dqLo.First.Value < start)
                    {
                        dqLo.RemoveFirst();
                    }
                    if (dqHi.First.Value < start)
                    {
                        dqHi.RemoveFirst();
                    }
                    if (start % stride != 0)
                    {
                        continue;
                    }
                    int bStart = indices[start];
                    int bEnd = indices[pos];
                    if (bEnd - bStart != k_bands - 1)
                    {
                        continue;
                    }
                    double localCy =
                        ((bStart + bEnd + 1) * 0.5) * step;
                    if (upper.HasValue &&
                        !upper.Value &&
                        lowerLimitLocal.HasValue &&
                        localCy > lowerLimitLocal.Value)
                    {
                        break;
                    }
                    if (upper.HasValue &&
                        upper.Value &&
                        lowerLimitLocal.HasValue &&
                        localCy <= lowerLimitLocal.Value)
                    {
                        continue;
                    }
                    double spanLo = orderedLo[dqLo.First.Value];
                    double spanHi = orderedHi[dqHi.First.Value];
                    if (spanHi <= spanLo + EPS)
                    {
                        continue;
                    }
                    if (!hasAnyMulti)
                    {
                        rows.Add(new WindowRow(localCy, spanLo, spanHi));
                        continue;
                    }
                    int multiLeft = _bisect_left(multiPositions, start);
                    int multiRight = _bisect_right(multiPositions, pos);
                    if (multiLeft == multiRight)
                    {
                        rows.Add(new WindowRow(localCy, spanLo, spanHi));
                        continue;
                    }
                    if (multiLeft >= qR)
                    {
                        frontAccs.Clear();
                        backRows.Clear();
                        backAcc = null;
                        qL = multiLeft;
                        qR = multiLeft;
                    }
                    while (qR < multiRight)
                    {
                        List<Span2D> row =
                            bandRows[multiPositions[qR]];
                        if (backRows.Count == 0)
                        {
                            backRows.Add(row);
                            backAcc = row;
                        }
                        else
                        {
                            List<Span2D> prevB =
                                backRows[backRows.Count - 1];
                            if (object.ReferenceEquals(row, prevB) ||
                                _rows_equal(row, prevB))
                            {
                                backRows.Add(prevB);
                            }
                            else
                            {
                                backRows.Add(row);
                                backAcc = backAcc != null &&
                                    backAcc.Count > 0
                                    ? _intersect_x_intervals(backAcc, row)
                                    : new List<Span2D>();
                            }
                        }
                        qR++;
                    }
                    while (qL < multiLeft)
                    {
                        if (frontAccs.Count == 0)
                        {
                            List<Span2D> acc =
                                backRows[backRows.Count - 1];
                            backRows.RemoveAt(backRows.Count - 1);
                            List<Span2D> prevF = acc;
                            frontAccs.Add(acc);
                            while (backRows.Count > 0)
                            {
                                List<Span2D> row =
                                    backRows[backRows.Count - 1];
                                backRows.RemoveAt(backRows.Count - 1);
                                if (!object.ReferenceEquals(row, prevF) &&
                                    !_rows_equal(row, prevF))
                                {
                                    acc = acc.Count > 0
                                        ? _intersect_x_intervals(acc, row)
                                        : new List<Span2D>();
                                    prevF = row;
                                }
                                frontAccs.Add(acc);
                            }
                            backAcc = null;
                        }
                        frontAccs.RemoveAt(frontAccs.Count - 1);
                        qL++;
                    }
                    List<Span2D> multiInter;
                    if (frontAccs.Count > 0 && backAcc != null)
                    {
                        List<Span2D> fTop =
                            frontAccs[frontAccs.Count - 1];
                        if (object.ReferenceEquals(fTop, prevFt) &&
                            object.ReferenceEquals(backAcc, prevBa))
                        {
                            multiInter = prevMi;
                        }
                        else if (fTop.Count == 0 || backAcc.Count == 0)
                        {
                            multiInter = new List<Span2D>();
                            prevFt = fTop;
                            prevBa = backAcc;
                            prevMi = multiInter;
                        }
                        else
                        {
                            multiInter =
                                _intersect_x_intervals(fTop, backAcc);
                            prevFt = fTop;
                            prevBa = backAcc;
                            prevMi = multiInter;
                        }
                    }
                    else if (frontAccs.Count > 0)
                    {
                        multiInter = frontAccs[frontAccs.Count - 1];
                    }
                    else
                    {
                        multiInter = backAcc;
                    }
                    if (multiInter == null || multiInter.Count == 0)
                    {
                        continue;
                    }
                    double bestLo = 0.0;
                    double bestHi = 0.0;
                    double widest = -1.0;
                    for (int interPos = 0;
                         interPos < multiInter.Count;
                         interPos++)
                    {
                        double b0 = multiInter[interPos].Start;
                        double b1 = multiInter[interPos].End;
                        double lo = spanLo > b0 ? spanLo : b0;
                        double hi = spanHi < b1 ? spanHi : b1;
                        double width = hi - lo;
                        if (width > EPS && width > widest)
                        {
                            widest = width;
                            bestLo = lo;
                            bestHi = hi;
                        }
                        if (b1 >= spanHi)
                        {
                            break;
                        }
                    }
                    if (widest > EPS)
                    {
                        rows.Add(new WindowRow(localCy, bestLo, bestHi));
                    }
                }
            }
            precomp.FullWindowCache[cacheKey] = rows;
            return rows;
        }
    }
}
