using System;
using System.Collections.Generic;

namespace PureCS.Core.Layout
{
    public static partial class PlacementAndDilation
    {
        // V2 Source: src/core/layout/placement_and_dilation.py:505-654 (_profile_dilation_slope_cache)
        public static DilationResult _profile_dilation_slope_cache(
            IList<int> active,
            IList<double?> left,
            IList<double?> right,
            IList<List<Span2D>> spans,
            int localMinIdx,
            int spanCount,
            IList<KernelWorkItem> work,
            int kPad,
            bool hasMulti)
        {
            List<KernelBand> pseudoKernel = new List<KernelBand>();
            for (int index = 0; index < work.Count; index++)
            {
                KernelWorkItem item = work[index];
                double required = item.RequiredPositive.HasValue
                    ? item.RequiredPositive.Value
                    : double.NaN;
                pseudoKernel.Add(new KernelBand(
                    item.Distance, required));
            }
            ConcaveDilationPlan plan =
                _symmetric_concave_dilation_plan(pseudoKernel, work);
            if (plan == null)
            {
                return null;
            }
            int sourceMin = int.MaxValue;
            int sourceMax = int.MinValue;
            for (int index = 0; index < active.Count; index++)
            {
                int activeIndex = active[index];
                if (activeIndex < sourceMin)
                {
                    sourceMin = activeIndex;
                }
                if (activeIndex > sourceMax)
                {
                    sourceMax = activeIndex;
                }
            }
            int sourceCount = sourceMax - sourceMin + 1;
            const double INF = 1.0e30;
            const double NINF = -1.0e30;
            List<double> sourceLeft = new List<double>(sourceCount);
            List<double> sourceRight = new List<double>(sourceCount);
            for (int index = sourceMin; index <= sourceMax; index++)
            {
                if (index < left.Count && left[index].HasValue)
                {
                    sourceLeft.Add(left[index].Value);
                }
                else
                {
                    sourceLeft.Add(INF);
                }
                if (index < right.Count && right[index].HasValue)
                {
                    sourceRight.Add(right[index].Value);
                }
                else
                {
                    sourceRight.Add(NINF);
                }
            }
            double r0 = plan.R0;
            List<double> rawLo;
            List<double> rawHi;
            _slope_pruned_envelopes(
                sourceLeft,
                sourceRight,
                kPad,
                plan.StepTable,
                r0,
                out rawLo,
                out rawHi);
            if (rawLo.Count != spanCount)
            {
                return null;
            }
            if (!hasMulti)
            {
                DilationResult simple = new DilationResult();
                simple.KPad = kPad;
                simple.LocalMinIdx = localMinIdx;
                simple.IsMulti = false;
                for (int index = 0; index < rawLo.Count; index++)
                {
                    simple.LocalLo.Add(
                        rawLo[index] == INF
                            ? (double?)null
                            : rawLo[index]);
                    simple.LocalHi.Add(
                        rawHi[index] == NINF
                            ? (double?)null
                            : rawHi[index]);
                }
                return simple;
            }

            bool[] complexPos = new bool[spanCount];
            int spansLen = spans == null ? 0 : spans.Count;
            bool[] badFlags = new bool[spansLen];
            List<int> badIndexes = new List<int>();
            int? previousIndex = null;
            for (int activeIndex = 0;
                 activeIndex < active.Count;
                 activeIndex++)
            {
                int index = active[activeIndex];
                List<Span2D> row =
                    index < spansLen ? spans[index] : null;
                int rowCount = row == null ? 0 : row.Count;
                if (rowCount != 1)
                {
                    if (index < badFlags.Length &&
                        !badFlags[index])
                    {
                        badFlags[index] = true;
                        badIndexes.Add(index);
                    }
                }
                if (previousIndex.HasValue)
                {
                    int prevIndex = previousIndex.Value;
                    List<Span2D> previousRow =
                        prevIndex < spansLen
                            ? spans[prevIndex]
                            : null;
                    int prevCount = previousRow == null
                        ? 0
                        : previousRow.Count;
                    bool disconnected =
                        index != prevIndex + 1;
                    if (prevCount > 0 && rowCount > 0)
                    {
                        disconnected = disconnected ||
                            (left[index].Value >
                                right[prevIndex].Value ||
                             right[index].Value <
                                left[prevIndex].Value);
                    }
                    if (disconnected)
                    {
                        int[] bad = new int[] {
                            prevIndex, index };
                        for (int badPos = 0;
                             badPos < bad.Length;
                             badPos++)
                        {
                            int badIndex = bad[badPos];
                            if (badIndex < badFlags.Length &&
                                !badFlags[badIndex])
                            {
                                badFlags[badIndex] = true;
                                badIndexes.Add(badIndex);
                            }
                        }
                    }
                }
                previousIndex = index;
            }
            for (int index = 0;
                 index < badIndexes.Count;
                 index++)
            {
                int badIndex = badIndexes[index];
                int center = badIndex - localMinIdx;
                int lowPos = Math.Max(0, center - kPad);
                int highPos = Math.Min(
                    spanCount - 1, center + kPad);
                for (int pos = lowPos; pos <= highPos; pos++)
                {
                    complexPos[pos] = true;
                }
            }

            double?[] requiredByDistance =
                new double?[kPad + 1];
            for (int index = 0; index < work.Count; index++)
            {
                KernelWorkItem item = work[index];
                if (item.Distance >= 0 &&
                    item.Distance <= kPad)
                {
                    requiredByDistance[item.Distance] =
                        item.RequiredPositive;
                }
            }
            List<List<Span2D>> localRows =
                new List<List<Span2D>>();
            List<double?> localRightMax =
                new List<double?>();
            for (int pos = 0; pos < spanCount; pos++)
            {
                if (rawLo[pos] == INF)
                {
                    localRows.Add(new List<Span2D>());
                    localRightMax.Add(null);
                }
                else
                {
                    List<Span2D> row = new List<Span2D>();
                    row.Add(new Span2D(rawLo[pos], rawHi[pos]));
                    localRows.Add(row);
                    localRightMax.Add(rawHi[pos]);
                }
            }
            for (int pos = 0; pos < spanCount; pos++)
            {
                if (!complexPos[pos])
                {
                    continue;
                }
                int target = localMinIdx + pos;
                List<Span2D> overflow = new List<Span2D>();
                int sourceStart = Math.Max(
                    sourceMin, target - kPad);
                int sourceEnd = Math.Min(
                    sourceMax, target + kPad);
                double runLo = INF;
                double runHi = NINF;
                bool runActive = false;
                for (int source = sourceStart;
                     source <= sourceEnd;
                     source++)
                {
                    List<Span2D> row =
                        source < spansLen ? spans[source] : null;
                    int rowCount = row == null ? 0 : row.Count;
                    if (rowCount == 0)
                    {
                        if (runActive)
                        {
                            overflow.Add(new Span2D(runLo, runHi));
                            runActive = false;
                        }
                        continue;
                    }
                    int distance = source - target;
                    if (distance < 0)
                    {
                        distance = -distance;
                    }
                    if (distance < 0 ||
                        distance >= requiredByDistance.Length ||
                        !requiredByDistance[distance].HasValue)
                    {
                        throw new InvalidOperationException(
                            "Missing dilation requirement");
                    }
                    double required =
                        requiredByDistance[distance].Value;
                    if (rowCount == 1 && !badFlags[source])
                    {
                        double segLo = row[0].Start;
                        double segHi = row[0].End;
                        double loValue = segLo - required;
                        double hiValue = segHi + required;
                        if (runActive)
                        {
                            if (loValue < runLo)
                            {
                                runLo = loValue;
                            }
                            if (hiValue > runHi)
                            {
                                runHi = hiValue;
                            }
                        }
                        else
                        {
                            runLo = loValue;
                            runHi = hiValue;
                            runActive = true;
                        }
                    }
                    else
                    {
                        if (runActive)
                        {
                            overflow.Add(new Span2D(runLo, runHi));
                            runActive = false;
                        }
                        for (int segIndex = 0;
                             segIndex < row.Count;
                             segIndex++)
                        {
                            overflow.Add(new Span2D(
                                row[segIndex].Start - required,
                                row[segIndex].End + required));
                        }
                    }
                }
                if (runActive)
                {
                    overflow.Add(new Span2D(runLo, runHi));
                }
                if (overflow.Count == 0)
                {
                    localRows[pos] = new List<Span2D>();
                    localRightMax[pos] = null;
                    continue;
                }
                if (overflow.Count == 2)
                {
                    Span2D first = overflow[0];
                    Span2D second = overflow[1];
                    if (first.Start > second.Start ||
                        (first.Start == second.Start &&
                         first.End > second.End))
                    {
                        overflow[0] = second;
                        overflow[1] = first;
                    }
                }
                else if (overflow.Count > 2)
                {
                    overflow.Sort(CompareSpans);
                }
                List<Span2D> merged = new List<Span2D>();
                double currentLo = overflow[0].Start;
                double currentHi = overflow[0].End;
                for (int index = 1;
                     index < overflow.Count;
                     index++)
                {
                    double segLo = overflow[index].Start;
                    double segHi = overflow[index].End;
                    if (segLo <= currentHi +
                        ProfileAndFrontier.EPS)
                    {
                        if (segHi > currentHi)
                        {
                            currentHi = segHi;
                        }
                    }
                    else
                    {
                        merged.Add(new Span2D(
                            currentLo, currentHi));
                        currentLo = segLo;
                        currentHi = segHi;
                    }
                }
                merged.Add(new Span2D(currentLo, currentHi));
                localRows[pos] = merged;
                localRightMax[pos] =
                    merged[merged.Count - 1].End;
            }
            DilationResult multi = new DilationResult();
            multi.KPad = kPad;
            multi.LocalMinIdx = localMinIdx;
            multi.IsMulti = true;
            multi.LocalSpans = localRows;
            multi.LocalRightMax = localRightMax;
            return multi;
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache)
        public static DilationResult _profile_dilation_cache(
            PieceProfile profile,
            IList<KernelBand> kernel,
            double step,
            bool hasMulti)
        {
            OrderedCache<DilationCacheKey, DilationResult> caches =
                profile.LocalDilationCache;
            if (caches == null)
            {
                caches =
                    new OrderedCache<DilationCacheKey, DilationResult>();
                profile.LocalDilationCache = caches;
            }
            KernelSignature kernelSig = new KernelSignature(kernel);
            DilationCacheKey cacheKey =
                new DilationCacheKey(kernelSig, step, hasMulti);
            DilationResult cached;
            if (caches.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            List<double?> left =
                profile.Left ?? new List<double?>();
            List<double?> right =
                profile.Right ?? new List<double?>();
            List<List<Span2D>> spans =
                profile.Spans ?? new List<List<Span2D>>();
            GeometryKey geometryKey = profile.DilationGeometryKey;
            if (geometryKey == null)
            {
                geometryKey = new GeometryKey(left, right, spans);
            }
            ProfileAndFrontier.GlobalDilationKey globalKey =
                new ProfileAndFrontier.GlobalDilationKey(
                geometryKey, kernelSig, step, hasMulti);
            ProfileAndFrontier.GlobalDilationEntry cachedEntry;
            if (ProfileAndFrontier._GLOBAL_DILATION_CACHE.TryGetValue(
                    globalKey, out cachedEntry))
            {
                cached = cachedEntry.Result;
                ProfileAndFrontier._GLOBAL_DILATION_CACHE.MoveToEnd(
                    globalKey);
                ProfileAndFrontier._cache_put_bounded(
                    caches, cacheKey, cached);
                return cached;
            }

            List<int> active = new List<int>();
            for (int index = 0; index < left.Count; index++)
            {
                if (left[index].HasValue)
                {
                    active.Add(index);
                }
            }
            int kPad = 0;
            for (int index = 0; index < kernel.Count; index++)
            {
                int distance = Math.Abs(kernel[index].Offset);
                if (distance > kPad)
                {
                    kPad = distance;
                }
            }
            if (active.Count == 0)
            {
                cached = new DilationResult();
                cached.KPad = kPad;
                cached.LocalMinIdx = 0;
                cached.IsMulti = hasMulti;
                ProfileAndFrontier._cache_put_bounded(
                    caches, cacheKey, cached);
                ProfileAndFrontier.GlobalDilationEntry emptyEntry =
                    new ProfileAndFrontier.GlobalDilationEntry();
                emptyEntry.Result = cached;
                emptyEntry.HeldGeometryKey = geometryKey;
                ProfileAndFrontier._GLOBAL_DILATION_CACHE.Set(
                    globalKey, emptyEntry);
                ProfileAndFrontier._GLOBAL_DILATION_CACHE.MoveToEnd(
                    globalKey);
                while (ProfileAndFrontier._GLOBAL_DILATION_CACHE.Count >
                    ProfileAndFrontier._DILATION_CACHE_LIMIT)
                {
                    ProfileAndFrontier.GlobalDilationKey evictedKey;
                    ProfileAndFrontier.GlobalDilationEntry evictedEntry;
                    ProfileAndFrontier._GLOBAL_DILATION_CACHE.PopOldest(
                        out evictedKey, out evictedEntry);
                }
                return cached;
            }

            int minActive = active[0];
            int maxActive = active[active.Count - 1];
            int localMinIdx = minActive - kPad;
            int localMaxIdx = maxActive + kPad;
            int spanCount = localMaxIdx - localMinIdx + 1;
            List<KernelWorkItem> work =
                _dilation_kernel_work(kernel);
            DilationResult slope =
                _profile_dilation_slope_cache(
                    active,
                    left,
                    right,
                    spans,
                    localMinIdx,
                    spanCount,
                    work,
                    kPad,
                    hasMulti);
            if (slope != null)
            {
                ProfileAndFrontier._cache_put_bounded(
                    caches, cacheKey, slope);
                ProfileAndFrontier.GlobalDilationEntry slopeEntry =
                    new ProfileAndFrontier.GlobalDilationEntry();
                slopeEntry.Result = slope;
                slopeEntry.HeldGeometryKey = geometryKey;
                ProfileAndFrontier._GLOBAL_DILATION_CACHE.Set(
                    globalKey, slopeEntry);
                ProfileAndFrontier._GLOBAL_DILATION_CACHE.MoveToEnd(
                    globalKey);
                while (ProfileAndFrontier._GLOBAL_DILATION_CACHE.Count >
                    ProfileAndFrontier._DILATION_CACHE_LIMIT)
                {
                    ProfileAndFrontier.GlobalDilationKey evictedKey;
                    ProfileAndFrontier.GlobalDilationEntry evictedEntry;
                    ProfileAndFrontier._GLOBAL_DILATION_CACHE.PopOldest(
                        out evictedKey, out evictedEntry);
                }
                return slope;
            }

            if (hasMulti)
            {
                const double INF = 1.0e30;
                const double NINF = -1.0e30;
                List<double> loArr = new List<double>();
                List<double> hiArr = new List<double>();
                List<List<Span2D>> overflow =
                    new List<List<Span2D>>();
                bool[] complexPos = new bool[spanCount];
                for (int index = 0; index < spanCount; index++)
                {
                    loArr.Add(INF);
                    hiArr.Add(NINF);
                    overflow.Add(null);
                }
                int spansLen = spans == null ? 0 : spans.Count;
                Dictionary<int, bool> badRows =
                    new Dictionary<int, bool>();
                int? prevIdx = null;
                for (int activeIndex = 0;
                     activeIndex < active.Count;
                     activeIndex++)
                {
                    int index = active[activeIndex];
                    List<Span2D> row =
                        index < spansLen ? spans[index] : null;
                    int rowCount = row == null ? 0 : row.Count;
                    if (rowCount != 1)
                    {
                        badRows[index] = true;
                    }
                    if (prevIdx.HasValue)
                    {
                        int prev = prevIdx.Value;
                        List<Span2D> prevRow =
                            prev < spansLen ? spans[prev] : null;
                        int prevCount = prevRow == null
                            ? 0
                            : prevRow.Count;
                        bool disconnected = index != prev + 1;
                        if (prevCount > 0 && rowCount > 0)
                        {
                            disconnected = disconnected ||
                                (left[index].Value >
                                    right[prev].Value ||
                                 right[index].Value <
                                    left[prev].Value);
                        }
                        if (disconnected)
                        {
                            badRows[prev] = true;
                            badRows[index] = true;
                        }
                    }
                    prevIdx = index;
                }
                foreach (int index in badRows.Keys)
                {
                    int center = index - localMinIdx;
                    int loPos = Math.Max(0, center - kPad);
                    int hiPos = Math.Min(
                        spanCount - 1, center + kPad);
                    for (int pos = loPos; pos <= hiPos; pos++)
                    {
                        complexPos[pos] = true;
                    }
                }
                for (int activeIndex = 0;
                     activeIndex < active.Count;
                     activeIndex++)
                {
                    int index = active[activeIndex];
                    List<Span2D> row =
                        index < spansLen ? spans[index] : null;
                    int rowCount = row == null ? 0 : row.Count;
                    double low = left[index].Value;
                    double high = right[index].Value;
                    for (int workIndex = 0;
                         workIndex < work.Count;
                         workIndex++)
                    {
                        KernelWorkItem item = work[workIndex];
                        if (item.RequiredPositive.HasValue)
                        {
                            double reqPos =
                                item.RequiredPositive.Value;
                            int pos = index - item.Distance -
                                localMinIdx;
                            if (pos >= 0 && pos < spanCount)
                            {
                                if (complexPos[pos])
                                {
                                    if (rowCount > 0)
                                    {
                                        List<Span2D> outRow =
                                            overflow[pos];
                                        if (outRow == null)
                                        {
                                            outRow =
                                                new List<Span2D>();
                                            overflow[pos] = outRow;
                                        }
                                        for (int segIndex = 0;
                                             segIndex < rowCount;
                                             segIndex++)
                                        {
                                            outRow.Add(new Span2D(
                                                row[segIndex].Start -
                                                    reqPos,
                                                row[segIndex].End +
                                                    reqPos));
                                        }
                                    }
                                }
                                else
                                {
                                    double a = low - reqPos;
                                    double b = high + reqPos;
                                    if (a < loArr[pos])
                                    {
                                        loArr[pos] = a;
                                    }
                                    if (b > hiArr[pos])
                                    {
                                        hiArr[pos] = b;
                                    }
                                }
                            }
                        }
                        if (item.RequiredNegative.HasValue)
                        {
                            double reqNeg =
                                item.RequiredNegative.Value;
                            int pos = index + item.Distance -
                                localMinIdx;
                            if (pos >= 0 && pos < spanCount)
                            {
                                if (complexPos[pos])
                                {
                                    if (rowCount > 0)
                                    {
                                        List<Span2D> outRow =
                                            overflow[pos];
                                        if (outRow == null)
                                        {
                                            outRow =
                                                new List<Span2D>();
                                            overflow[pos] = outRow;
                                        }
                                        for (int segIndex = 0;
                                             segIndex < rowCount;
                                             segIndex++)
                                        {
                                            outRow.Add(new Span2D(
                                                row[segIndex].Start -
                                                    reqNeg,
                                                row[segIndex].End +
                                                    reqNeg));
                                        }
                                    }
                                }
                                else
                                {
                                    double a = low - reqNeg;
                                    double b = high + reqNeg;
                                    if (a < loArr[pos])
                                    {
                                        loArr[pos] = a;
                                    }
                                    if (b > hiArr[pos])
                                    {
                                        hiArr[pos] = b;
                                    }
                                }
                            }
                        }
                    }
                }
                List<List<Span2D>> localRows =
                    new List<List<Span2D>>();
                for (int pos = 0; pos < spanCount; pos++)
                {
                    List<Span2D> ov = overflow[pos];
                    if (ov == null)
                    {
                        List<Span2D> row = new List<Span2D>();
                        if (loArr[pos] != INF)
                        {
                            row.Add(new Span2D(
                                loArr[pos], hiArr[pos]));
                        }
                        localRows.Add(row);
                        continue;
                    }
                    if (ov.Count == 0)
                    {
                        localRows.Add(new List<Span2D>());
                        continue;
                    }
                    ov.Sort(CompareSpans);
                    List<Span2D> merged = new List<Span2D>();
                    double cs = ov[0].Start;
                    double ce = ov[0].End;
                    for (int index = 1;
                         index < ov.Count;
                         index++)
                    {
                        double segStart = ov[index].Start;
                        double segEnd = ov[index].End;
                        if (segStart <=
                            ce + ProfileAndFrontier.EPS)
                        {
                            if (segEnd > ce)
                            {
                                ce = segEnd;
                            }
                        }
                        else
                        {
                            merged.Add(new Span2D(cs, ce));
                            cs = segStart;
                            ce = segEnd;
                        }
                    }
                    merged.Add(new Span2D(cs, ce));
                    localRows.Add(merged);
                }
                List<double?> localRightMax =
                    new List<double?>();
                for (int pos = 0; pos < localRows.Count; pos++)
                {
                    List<Span2D> row = localRows[pos];
                    localRightMax.Add(
                        row.Count > 0
                            ? (double?)row[row.Count - 1].End
                            : null);
                }
                cached = new DilationResult();
                cached.KPad = kPad;
                cached.LocalMinIdx = localMinIdx;
                cached.IsMulti = true;
                cached.LocalSpans = localRows;
                cached.LocalRightMax = localRightMax;
            }
            else
            {
                const double INF = 1.0e30;
                const double NINF = -1.0e30;
                List<double> rawLo = new List<double>();
                List<double> rawHi = new List<double>();
                for (int index = 0; index < spanCount; index++)
                {
                    rawLo.Add(INF);
                    rawHi.Add(NINF);
                }
                for (int activeIndex = 0;
                     activeIndex < active.Count;
                     activeIndex++)
                {
                    int index = active[activeIndex];
                    double low = left[index].Value;
                    double high = right[index].Value;
                    for (int workIndex = 0;
                         workIndex < work.Count;
                         workIndex++)
                    {
                        KernelWorkItem item = work[workIndex];
                        if (item.RequiredPositive.HasValue)
                        {
                            double reqPos =
                                item.RequiredPositive.Value;
                            int pos = index - item.Distance -
                                localMinIdx;
                            if (pos >= 0 && pos < spanCount)
                            {
                                double a = low - reqPos;
                                double b = high + reqPos;
                                if (a < rawLo[pos])
                                {
                                    rawLo[pos] = a;
                                }
                                if (b > rawHi[pos])
                                {
                                    rawHi[pos] = b;
                                }
                            }
                        }
                        if (item.RequiredNegative.HasValue)
                        {
                            double reqNeg =
                                item.RequiredNegative.Value;
                            int pos = index + item.Distance -
                                localMinIdx;
                            if (pos >= 0 && pos < spanCount)
                            {
                                double a = low - reqNeg;
                                double b = high + reqNeg;
                                if (a < rawLo[pos])
                                {
                                    rawLo[pos] = a;
                                }
                                if (b > rawHi[pos])
                                {
                                    rawHi[pos] = b;
                                }
                            }
                        }
                    }
                }
                cached = new DilationResult();
                cached.KPad = kPad;
                cached.LocalMinIdx = localMinIdx;
                cached.IsMulti = false;
                for (int pos = 0; pos < spanCount; pos++)
                {
                    cached.LocalLo.Add(
                        rawLo[pos] == INF
                            ? (double?)null
                            : rawLo[pos]);
                    cached.LocalHi.Add(
                        rawHi[pos] == NINF
                            ? (double?)null
                            : rawHi[pos]);
                }
            }
            caches.Set(cacheKey, cached);
            ProfileAndFrontier.GlobalDilationEntry finalEntry =
                new ProfileAndFrontier.GlobalDilationEntry();
            finalEntry.Result = cached;
            finalEntry.HeldGeometryKey = geometryKey;
            ProfileAndFrontier._GLOBAL_DILATION_CACHE.Set(
                globalKey, finalEntry);
            ProfileAndFrontier._GLOBAL_DILATION_CACHE.MoveToEnd(
                globalKey);
            while (ProfileAndFrontier._GLOBAL_DILATION_CACHE.Count >
                ProfileAndFrontier._DILATION_CACHE_LIMIT)
            {
                ProfileAndFrontier.GlobalDilationKey evictedKey;
                ProfileAndFrontier.GlobalDilationEntry evictedEntry;
                ProfileAndFrontier._GLOBAL_DILATION_CACHE.PopOldest(
                    out evictedKey, out evictedEntry);
            }
            return cached;
        }

    }
}
