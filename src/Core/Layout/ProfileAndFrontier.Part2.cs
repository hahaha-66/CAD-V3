using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class ProfileAndFrontier
    {
        public sealed class KernelCacheKey : IEquatable<KernelCacheKey>
        {
            public double Gap;
            public double Step;

            // V2 Source: src/core/layout/profile_and_frontier.py:515-545 (_gap_kernel cache key)
            public KernelCacheKey(double gap, double step)
            {
                Gap = gap;
                Step = step;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:515-545 (_gap_kernel cache lookup)
            public bool Equals(KernelCacheKey other)
            {
                return other != null && Gap == other.Gap && Step == other.Step;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:515-545 (_gap_kernel cache lookup)
            public override bool Equals(object obj)
            {
                return Equals(obj as KernelCacheKey);
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:515-545 (_gap_kernel cache lookup)
            public override int GetHashCode()
            {
                return LayoutNumeric.HashDouble(Gap) * 397 ^
                    LayoutNumeric.HashDouble(Step);
            }
        }

        public sealed class BaseCandidateKey : IEquatable<BaseCandidateKey>
        {
            public int MaxBase;
            public int Trials;

            // V2 Source: src/core/layout/profile_and_frontier.py:458-477 (_base_candidates cache key)
            public BaseCandidateKey(int maxBase, int trials)
            {
                MaxBase = maxBase;
                Trials = trials;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:458-477 (_base_candidates cache lookup)
            public bool Equals(BaseCandidateKey other)
            {
                return other != null &&
                    MaxBase == other.MaxBase &&
                    Trials == other.Trials;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:458-477 (_base_candidates cache lookup)
            public override bool Equals(object obj)
            {
                return Equals(obj as BaseCandidateKey);
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:458-477 (_base_candidates cache lookup)
            public override int GetHashCode()
            {
                return MaxBase * 397 ^ Trials;
            }
        }

        public sealed class ProfileCacheKey : IEquatable<ProfileCacheKey>
        {
            public List<List<Point2D>> Loops;
            public double Step;
            public bool ForceBBox;

            // V2 Source: src/core/layout/profile_and_frontier.py:124-125 (_piece_profile cache key)
            public ProfileCacheKey(
                List<List<Point2D>> loops,
                double step,
                bool forceBBox)
            {
                Loops = loops;
                Step = step;
                ForceBBox = forceBBox;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:124-125 (_piece_profile cache lookup)
            public bool Equals(ProfileCacheKey other)
            {
                if (other == null ||
                    ForceBBox != other.ForceBBox ||
                    Step != other.Step ||
                    Loops.Count != other.Loops.Count)
                {
                    return false;
                }
                for (int loopIndex = 0; loopIndex < Loops.Count; loopIndex++)
                {
                    List<Point2D> first = Loops[loopIndex];
                    List<Point2D> second = other.Loops[loopIndex];
                    if (first.Count != second.Count)
                    {
                        return false;
                    }
                    for (int pointIndex = 0; pointIndex < first.Count; pointIndex++)
                    {
                        if (first[pointIndex].X != second[pointIndex].X ||
                            first[pointIndex].Y != second[pointIndex].Y)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:124-125 (_piece_profile cache lookup)
            public override bool Equals(object obj)
            {
                return Equals(obj as ProfileCacheKey);
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:124-125 (_piece_profile cache lookup)
            public override int GetHashCode()
            {
                int hash = 17;
                for (int loopIndex = 0; loopIndex < Loops.Count; loopIndex++)
                {
                    List<Point2D> loop = Loops[loopIndex];
                    hash = hash * 397 ^ loop.Count;
                    for (int pointIndex = 0; pointIndex < loop.Count; pointIndex++)
                    {
                        hash = hash * 397 ^ loop[pointIndex].GetHashCode();
                    }
                }
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Step);
                hash = hash * 397 ^ (ForceBBox ? 1 : 0);
                return hash;
            }
        }

        public struct PointSetIdentity : IEquatable<PointSetIdentity>
        {
            public object PointsRef;
            public int Count;

            // V2 Source: src/core/layout/profile_and_frontier.py:92-104 (_piece_profile source identity)
            public PointSetIdentity(object pointsRef, int count)
            {
                PointsRef = pointsRef;
                Count = count;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:92-104 (_piece_profile source identity)
            public bool Equals(PointSetIdentity other)
            {
                return object.ReferenceEquals(PointsRef, other.PointsRef) &&
                    Count == other.Count;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:92-104 (_piece_profile source identity)
            public override bool Equals(object obj)
            {
                return obj is PointSetIdentity &&
                    Equals((PointSetIdentity)obj);
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:92-104 (_piece_profile source identity)
            public override int GetHashCode()
            {
                return RuntimeHelpers.GetHashCode(PointsRef) * 397 ^ Count;
            }
        }

        public sealed class ProfileSourceCacheKey : IEquatable<ProfileSourceCacheKey>
        {
            public List<PointSetIdentity> PointSets;
            public double RotationAngle;
            public double PivotX;
            public double PivotY;
            public BBox Box;
            public double Step;
            public bool ForceBBox;

            // V2 Source: src/core/layout/profile_and_frontier.py:92-107 (_piece_profile source cache lookup)
            public bool Equals(ProfileSourceCacheKey other)
            {
                if (other == null ||
                    PointSets.Count != other.PointSets.Count ||
                    RotationAngle != other.RotationAngle ||
                    PivotX != other.PivotX ||
                    PivotY != other.PivotY ||
                    Box.X0 != other.Box.X0 ||
                    Box.Y0 != other.Box.Y0 ||
                    Box.X1 != other.Box.X1 ||
                    Box.Y1 != other.Box.Y1 ||
                    Step != other.Step ||
                    ForceBBox != other.ForceBBox)
                {
                    return false;
                }
                for (int index = 0; index < PointSets.Count; index++)
                {
                    if (!PointSets[index].Equals(other.PointSets[index]))
                    {
                        return false;
                    }
                }
                return true;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:92-107 (_piece_profile source cache lookup)
            public override bool Equals(object obj)
            {
                return Equals(obj as ProfileSourceCacheKey);
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:92-107 (_piece_profile source cache lookup)
            public override int GetHashCode()
            {
                int hash = 17;
                for (int index = 0; index < PointSets.Count; index++)
                {
                    hash = hash * 397 ^ PointSets[index].GetHashCode();
                }
                hash = hash * 397 ^ LayoutNumeric.HashDouble(RotationAngle);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(PivotX);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(PivotY);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Box.X0);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Box.Y0);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Box.X1);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Box.Y1);
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Step);
                hash = hash * 397 ^ (ForceBBox ? 1 : 0);
                return hash;
            }
        }

        public sealed class ProfileSourceCacheEntry
        {
            public List<List<Point2D>> HeldPoints;
            public PieceProfile Profile;
        }

        public sealed class GlobalDilationKey : IEquatable<GlobalDilationKey>
        {
            public object GeometryIdentity;
            public KernelSignature Kernel;
            public double Step;
            public bool HasMulti;

            // V2 Source: src/core/layout/placement_and_dilation.py:678-680 (_profile_dilation_cache global key)
            public GlobalDilationKey(
                object geometryIdentity,
                KernelSignature kernel,
                double step,
                bool hasMulti)
            {
                GeometryIdentity = geometryIdentity;
                Kernel = kernel;
                Step = step;
                HasMulti = hasMulti;
            }

            // V2 Source: src/core/layout/placement_and_dilation.py:678-680 (_profile_dilation_cache global key)
            public bool Equals(GlobalDilationKey other)
            {
                return other != null &&
                    object.ReferenceEquals(GeometryIdentity, other.GeometryIdentity) &&
                    Step == other.Step &&
                    HasMulti == other.HasMulti &&
                    Kernel.Equals(other.Kernel);
            }

            // V2 Source: src/core/layout/placement_and_dilation.py:678-680 (_profile_dilation_cache global key)
            public override bool Equals(object obj)
            {
                return Equals(obj as GlobalDilationKey);
            }

            // V2 Source: src/core/layout/placement_and_dilation.py:678-680 (_profile_dilation_cache global key)
            public override int GetHashCode()
            {
                int hash = RuntimeHelpers.GetHashCode(GeometryIdentity);
                hash = hash * 397 ^ Kernel.GetHashCode();
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Step);
                hash = hash * 397 ^ (HasMulti ? 1 : 0);
                return hash;
            }
        }

        public sealed class GlobalDilationEntry
        {
            public DilationResult Result;
            public GeometryKey HeldGeometryKey;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:515-544 (_gap_kernel)
        public static List<KernelBand> _gap_kernel(double gap, double step)
        {
            gap = Math.Max(0.0, gap);
            double keyGap = Math.Round(gap, 6);
            double keyStep = Math.Round(step, 6);
            KernelCacheKey key = new KernelCacheKey(keyGap, keyStep);
            List<KernelBand> found;
            if (_KERNEL_CACHE.TryGetValue(key, out found))
            {
                return found;
            }
            List<KernelBand> kernel = new List<KernelBand>();
            if (gap <= 1.0e-9)
            {
                kernel.Add(new KernelBand(0, 0.0));
                _KERNEL_CACHE[key] = kernel;
                return kernel;
            }
            int bands = (int)Math.Ceiling(gap / step) + 1;
            for (int offset = -bands; offset <= bands; offset++)
            {
                double vertical;
                if (offset == 0)
                {
                    vertical = 0.0;
                }
                else if (gap >= step)
                {
                    vertical = Math.Max(
                        0.0, (Math.Abs(offset) - 0.5) * step);
                }
                else
                {
                    vertical = Math.Max(
                        0.0, (Math.Abs(offset) - 1.0) * step);
                }
                if (vertical >= gap && offset != 0)
                {
                    continue;
                }
                kernel.Add(new KernelBand(
                    offset,
                    Math.Sqrt(Math.Max(
                        0.0, gap * gap - vertical * vertical))));
            }
            _KERNEL_CACHE[key] = kernel;
            return kernel;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:547-570 (_build_frontier)
        public static List<double> _build_frontier(
            IList<double> occupancy,
            IList<KernelBand> kernel)
        {
            int count = occupancy.Count;
            List<double> frontier = new List<double>(count);
            for (int index = 0; index < count; index++)
            {
                frontier.Add(-1.0e30);
            }
            for (int kernelIndex = 0;
                 kernelIndex < kernel.Count;
                 kernelIndex++)
            {
                int offset = kernel[kernelIndex].Offset;
                double required = kernel[kernelIndex].Required;
                if (offset >= 0)
                {
                    int span = count - offset;
                    for (int band = 0; band < span; band++)
                    {
                        double value =
                            occupancy[band + offset] + required;
                        if (value > frontier[band])
                        {
                            frontier[band] = value;
                        }
                    }
                }
                else
                {
                    int start = -offset;
                    for (int band = start; band < count; band++)
                    {
                        double value =
                            occupancy[band - start] + required;
                        if (value > frontier[band])
                        {
                            frontier[band] = value;
                        }
                    }
                }
            }
            return frontier;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:573-601 (_add_forbidden_interval bisect)
        private static int BisectLeftSpan(
            IList<Span2D> intervals,
            double start,
            double end)
        {
            int lo = 0;
            int hi = intervals.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                Span2D span = intervals[mid];
                bool less = span.Start < start ||
                    (span.Start == start && span.End < end);
                if (less)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:773-775 (_min_legal_x_multi bisect)
        private static int BisectLeftForbidden(
            IList<Span2D> row,
            double upper)
        {
            int lo = 0;
            int hi = row.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                Span2D span = row[mid];
                bool less = span.Start < upper ||
                    (span.Start == upper && span.End < -1.0e30);
                if (less)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:573-602 (_add_forbidden_interval)
        public static bool _add_forbidden_interval(
            List<Span2D> intervals,
            double start,
            double end)
        {
            if (start >= end - EPS)
            {
                return false;
            }
            if (intervals.Count == 0 ||
                start > intervals[intervals.Count - 1].End + EPS)
            {
                intervals.Add(new Span2D(start, end));
                return true;
            }
            int pos = BisectLeftSpan(intervals, start, end);
            int left = pos;
            while (left > 0 &&
                   intervals[left - 1].End >= start - EPS)
            {
                left--;
                double oldLo = intervals[left].Start;
                double oldHi = intervals[left].End;
                if (oldLo < start)
                {
                    start = oldLo;
                }
                if (oldHi > end)
                {
                    end = oldHi;
                }
            }
            int right = pos;
            while (right < intervals.Count &&
                   intervals[right].Start <= end + EPS)
            {
                double oldLo = intervals[right].Start;
                double oldHi = intervals[right].End;
                if (oldLo < start)
                {
                    start = oldLo;
                }
                if (oldHi > end)
                {
                    end = oldHi;
                }
                right++;
            }
            Span2D merged = new Span2D(start, end);
            if (right - left == 1 && intervals[left].Equals(merged))
            {
                return false;
            }
            intervals.RemoveRange(left, right - left);
            intervals.Insert(left, merged);
            return true;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:605-628 (_extract_step_bands)
        public static List<int> _extract_step_bands(
            IList<double> frontier,
            IList<List<Span2D>> forbidden,
            int minSpacing,
            int maxSteps)
        {
            List<int> raw = new List<int>();
            int lastAdded = -minSpacing - 1;
            for (int band = 1; band < frontier.Count; band++)
            {
                bool isStep =
                    Math.Abs(frontier[band] - frontier[band - 1]) > 5.0;
                if (!isStep && forbidden != null)
                {
                    List<Span2D> curF = forbidden[band];
                    List<Span2D> prevF = forbidden[band - 1];
                    int curLen = curF == null ? 0 : curF.Count;
                    int prevLen = prevF == null ? 0 : prevF.Count;
                    if (curLen != prevLen)
                    {
                        isStep = true;
                    }
                    else if (curLen > 0 &&
                        (Math.Abs(curF[0].Start - prevF[0].Start) > 5.0 ||
                         Math.Abs(curF[0].End - prevF[0].End) > 5.0))
                    {
                        isStep = true;
                    }
                }
                if (isStep && band - lastAdded >= minSpacing)
                {
                    raw.Add(band);
                    lastAdded = band;
                }
            }
            if (raw.Count > maxSteps)
            {
                int stride = Math.Max(
                    1, (raw.Count + maxSteps - 1) / maxSteps);
                List<int> thinned = new List<int>();
                for (int index = 0; index < raw.Count; index += stride)
                {
                    thinned.Add(raw[index]);
                }
                if (thinned[thinned.Count - 1] != raw[raw.Count - 1])
                {
                    thinned.Add(raw[raw.Count - 1]);
                }
                return thinned;
            }
            return raw;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:605-628 (_extract_step_bands)
        public static List<int> _extract_step_bands(
            IList<double> frontier,
            IList<List<Span2D>> forbidden)
        {
            return _extract_step_bands(frontier, forbidden, 10, 36);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:605-628 (_extract_step_bands)
        public static List<int> _extract_step_bands(IList<double> frontier)
        {
            return _extract_step_bands(frontier, null, 10, 36);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:631-644 (_critical_base_candidates)
        public static List<int> _critical_base_candidates(
            int maxBase,
            IList<double> frontier,
            int lastBand,
            IList<List<Span2D>> forbidden,
            IList<int> stepBands)
        {
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            List<int> bases = _base_candidates(maxBase);
            for (int index = 0; index < bases.Count; index++)
            {
                seen[bases[index]] = true;
            }
            if (stepBands == null)
            {
                stepBands = _extract_step_bands(frontier, forbidden);
            }
            for (int index = 0; index < stepBands.Count; index++)
            {
                int band = stepBands[index];
                if (band >= 0 && band <= maxBase)
                {
                    seen[band] = true;
                }
                if (lastBand >= 0)
                {
                    int aligned = band - lastBand;
                    if (aligned >= 0 && aligned <= maxBase)
                    {
                        seen[aligned] = true;
                    }
                }
            }
            List<int> result = new List<int>(seen.Keys);
            result.Sort();
            return result;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:631-644 (_critical_base_candidates)
        public static List<int> _critical_base_candidates(
            int maxBase,
            IList<double> frontier,
            int lastBand,
            IList<List<Span2D>> forbidden)
        {
            return _critical_base_candidates(
                maxBase, frontier, lastBand, forbidden, null);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:631-644 (_critical_base_candidates)
        public static List<int> _critical_base_candidates(
            int maxBase,
            IList<double> frontier,
            int lastBand)
        {
            return _critical_base_candidates(
                maxBase, frontier, lastBand, null, null);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:854-917 (_min_legal_x)
        public static double _min_legal_x(
            int baseBand,
            IList<BandFull> bandList,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit,
            IList<double> bandMaxFree)
        {
            int n = bandList.Count;
            if (n == 0)
            {
                return minX;
            }
            double eps = EPS;
            if (bandMaxFree != null)
            {
                for (int index = 0; index < bandList.Count; index++)
                {
                    BandFull entry = bandList[index];
                    int target = baseBand + entry.Index;
                    double free = bandMaxFree[target];
                    if (free + eps < (entry.Right - entry.Left))
                    {
                        return limit + 1.0;
                    }
                }
            }
            double x = minX;
            int idx = 0;
            int checkedCount = 0;
            while (checkedCount < n)
            {
                BandFull entry = bandList[idx];
                int index = entry.Index;
                double low = entry.Left;
                double high = entry.Right;
                List<Span2D> row = forbidden[baseBand + index];
                bool bumped = false;
                if (row != null && row.Count > 0)
                {
                    Span2D r0 = row[0];
                    Span2D rLast = row[row.Count - 1];
                    if (row.Count == 1)
                    {
                        double f0 = r0.Start;
                        double f1 = r0.End;
                        if (x + high > f0 + eps &&
                            x + low < f1 - eps)
                        {
                            x = f1 - low;
                            if (x > limit)
                            {
                                return x;
                            }
                            bumped = true;
                        }
                    }
                    else if (x + high <= r0.Start + eps ||
                        x + low >= rLast.End - eps)
                    {
                    }
                    else if (row.Count <= 8)
                    {
                        double xh = x + high;
                        double xl = x + low;
                        for (int pos = 0; pos < row.Count; pos++)
                        {
                            double f0 = row[pos].Start;
                            double f1 = row[pos].End;
                            if (xh <= f0 + eps)
                            {
                                break;
                            }
                            if (xl < f1 - eps)
                            {
                                x = f1 - low;
                                if (x > limit)
                                {
                                    return x;
                                }
                                bumped = true;
                                xh = x + high;
                                xl = x + low;
                            }
                        }
                    }
                    else
                    {
                        while (true)
                        {
                            double upper = x + high - eps;
                            int pos = BisectLeftForbidden(row, upper);
                            if (pos == 0)
                            {
                                break;
                            }
                            double f0 = row[pos - 1].Start;
                            double f1 = row[pos - 1].End;
                            if (f0 >= upper || x + low >= f1 - eps)
                            {
                                break;
                            }
                            x = f1 - low;
                            if (x > limit)
                            {
                                return x;
                            }
                            bumped = true;
                        }
                    }
                }
                if (bumped)
                {
                    checkedCount = 1;
                }
                else
                {
                    checkedCount++;
                }
                idx++;
                if (idx == n)
                {
                    idx = 0;
                }
            }
            return x;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:854-917 (_min_legal_x)
        public static double _min_legal_x(
            int baseBand,
            IList<BandFull> bandList,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit)
        {
            return _min_legal_x(
                baseBand, bandList, forbidden, minX, limit, null);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:920-945 (_row_free_metrics)
        public static void _row_free_metrics(
            IList<Span2D> row,
            double innerW,
            out double best,
            out double freeLen,
            out bool hasPocket)
        {
            if (row == null || row.Count == 0)
            {
                best = innerW;
                freeLen = innerW;
                hasPocket = false;
                return;
            }
            hasPocket = row.Count >= 2 || row[0].Start > 1.0;
            double cur = 0.0;
            double bestGap = 0.0;
            double freeTotal = 0.0;
            for (int index = 0; index < row.Count; index++)
            {
                double f0 = row[index].Start;
                double f1 = row[index].End;
                if (f1 <= cur)
                {
                    continue;
                }
                if (f0 >= innerW)
                {
                    break;
                }
                if (f0 > cur)
                {
                    double gap = f0 - cur;
                    freeTotal += gap;
                    if (gap > bestGap)
                    {
                        bestGap = gap;
                    }
                }
                if (f1 > cur)
                {
                    cur = f1;
                }
            }
            if (innerW > cur)
            {
                double gap = innerW - cur;
                freeTotal += gap;
                if (gap > bestGap)
                {
                    bestGap = gap;
                }
            }
            best = bestGap;
            freeLen = freeTotal;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:948-1084 (_update_board_free_stats)
        public static void _update_board_free_stats(BoardState board)
        {
            _update_board_free_stats(board, null, null, null);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:948-1084 (_update_board_free_stats)
        public static void _update_board_free_stats(
            BoardState board,
            int? dirtyLo,
            int? dirtyHi,
            IList<int> dirtyRows)
        {
            if (board.StepBandSet == null)
            {
                board.StepBands = null;
            }
            List<List<Span2D>> forbidden = board.Forbidden;
            if (forbidden == null || !board.InnerW.HasValue)
            {
                return;
            }
            double innerW = board.InnerW.Value;
            double step = board.Step.HasValue
                ? board.Step.Value
                : PROFILE_STEP;
            int nBands = forbidden.Count;
            List<double> bandMaxFree = board.BandMaxFree;
            List<double> bandFreeLen = board.BandFreeLen;
            List<bool> bandHasPocket = board.BandHasPocket;
            if (dirtyLo.HasValue && dirtyHi.HasValue &&
                bandMaxFree != null &&
                bandMaxFree.Count == nBands &&
                bandFreeLen != null &&
                bandFreeLen.Count == nBands &&
                bandHasPocket != null &&
                bandHasPocket.Count == nBands)
            {
                IList<int> rowsToUpdate = dirtyRows;
                if (rowsToUpdate == null)
                {
                    int lo = dirtyLo.Value < 0 ? 0 : dirtyLo.Value;
                    int hi = dirtyHi.Value >= nBands
                        ? nBands - 1
                        : dirtyHi.Value;
                    List<int> range = new List<int>();
                    for (int band = lo; band <= hi; band++)
                    {
                        range.Add(band);
                    }
                    rowsToUpdate = range;
                }
                double prevMax = board.MaxFreeSpan.HasValue
                    ? board.MaxFreeSpan.Value
                    : innerW;
                double totalFreeLen = board.TotalFreeLen.HasValue
                    ? board.TotalFreeLen.Value
                    : 0.0;
                int pocketCount = board.PocketBandCount.HasValue
                    ? board.PocketBandCount.Value
                    : 0;
                double eps = EPS;
                bool needRemax = false;
                for (int rowIndex = 0;
                     rowIndex < rowsToUpdate.Count;
                     rowIndex++)
                {
                    int bIdx = rowsToUpdate[rowIndex];
                    List<Span2D> row = forbidden[bIdx];
                    double bBest;
                    double bFree;
                    bool rowPocket;
                    if (row == null || row.Count == 0)
                    {
                        bBest = innerW;
                        bFree = innerW;
                        rowPocket = false;
                    }
                    else if (row.Count == 1)
                    {
                        double f0 = row[0].Start;
                        double f1 = row[0].End;
                        rowPocket = f0 > 1.0;
                        if (f1 <= 0.0 || f0 >= innerW)
                        {
                            bBest = innerW;
                            bFree = innerW;
                        }
                        else
                        {
                            bBest = f0 > 0.0 ? f0 : 0.0;
                            bFree = bBest;
                            if (innerW > f1)
                            {
                                double gap = innerW - f1;
                                bFree += gap;
                                if (gap > bBest)
                                {
                                    bBest = gap;
                                }
                            }
                        }
                    }
                    else if (row.Count == 2)
                    {
                        rowPocket = true;
                        double a0 = row[0].Start;
                        double a1 = row[0].End;
                        double b0 = row[1].Start;
                        double b1 = row[1].End;
                        double cur = 0.0;
                        double best = 0.0;
                        double free = 0.0;
                        if (a1 > 0.0 && a0 < innerW)
                        {
                            if (a0 > 0.0)
                            {
                                free = a0;
                                best = a0;
                            }
                            cur = a1;
                        }
                        if (b1 > cur && b0 < innerW)
                        {
                            if (b0 > cur)
                            {
                                double gap = b0 - cur;
                                free += gap;
                                if (gap > best)
                                {
                                    best = gap;
                                }
                            }
                            cur = b1;
                        }
                        if (innerW > cur)
                        {
                            double gap = innerW - cur;
                            free += gap;
                            if (gap > best)
                            {
                                best = gap;
                            }
                        }
                        bBest = best;
                        bFree = free;
                    }
                    else
                    {
                        _row_free_metrics(
                            row,
                            innerW,
                            out bBest,
                            out bFree,
                            out rowPocket);
                    }
                    double oldBest = bandMaxFree[bIdx];
                    if (oldBest >= prevMax - eps && bBest < oldBest)
                    {
                        needRemax = true;
                    }
                    bandMaxFree[bIdx] = bBest;
                    totalFreeLen += (bFree - bandFreeLen[bIdx]);
                    bandFreeLen[bIdx] = bFree;
                    if (rowPocket != bandHasPocket[bIdx])
                    {
                        bandHasPocket[bIdx] = rowPocket;
                        pocketCount += rowPocket ? 1 : -1;
                    }
                }
                if (totalFreeLen < 0.0)
                {
                    totalFreeLen = 0.0;
                }
                board.TotalFreeLen = totalFreeLen;
                board.FreeArea = totalFreeLen * step;
                board.PocketBandCount = pocketCount;
                board.HasPockets = pocketCount > 0;
                if (needRemax)
                {
                    double maxValue = 0.0;
                    for (int index = 0;
                         index < bandMaxFree.Count;
                         index++)
                    {
                        if (index == 0 ||
                            bandMaxFree[index] > maxValue)
                        {
                            maxValue = bandMaxFree[index];
                        }
                    }
                    board.MaxFreeSpan = bandMaxFree.Count > 0
                        ? maxValue
                        : 0.0;
                }
                return;
            }

            double maxFree = 0.0;
            double total = 0.0;
            int pocketCnt = 0;
            List<double> newBandMax = new List<double>();
            List<double> newBandFree = new List<double>();
            List<bool> newBandPocket = new List<bool>();
            for (int bIdx = 0; bIdx < nBands; bIdx++)
            {
                List<Span2D> row = forbidden[bIdx];
                double bBest;
                double bFree;
                bool rowPocket;
                if (row == null || row.Count == 0)
                {
                    bBest = innerW;
                    bFree = innerW;
                    rowPocket = false;
                }
                else if (row.Count == 1)
                {
                    double f0 = row[0].Start;
                    double f1 = row[0].End;
                    rowPocket = f0 > 1.0;
                    bBest = 0.0;
                    bFree = 0.0;
                    double cur = 0.0;
                    if (f1 <= cur || f0 >= innerW)
                    {
                        bBest = innerW;
                        bFree = innerW;
                    }
                    else
                    {
                        if (f0 > cur)
                        {
                            bFree = f0 - cur;
                            bBest = bFree;
                        }
                        if (f1 > cur)
                        {
                            cur = f1;
                        }
                        if (innerW > cur)
                        {
                            double gap = innerW - cur;
                            bFree += gap;
                            if (gap > bBest)
                            {
                                bBest = gap;
                            }
                        }
                    }
                }
                else
                {
                    _row_free_metrics(
                        row,
                        innerW,
                        out bBest,
                        out bFree,
                        out rowPocket);
                }
                newBandMax.Add(bBest);
                newBandFree.Add(bFree);
                newBandPocket.Add(rowPocket);
                total += bFree;
                if (rowPocket)
                {
                    pocketCnt++;
                }
                if (bBest > maxFree)
                {
                    maxFree = bBest;
                }
            }
            board.MaxFreeSpan = maxFree;
            board.TotalFreeLen = total;
            board.FreeArea = total * step;
            board.BandMaxFree = newBandMax;
            board.BandFreeLen = newBandFree;
            board.BandHasPocket = newBandPocket;
            board.PocketBandCount = pocketCnt;
            board.HasPockets = pocketCnt > 0;
        }
    }
}
