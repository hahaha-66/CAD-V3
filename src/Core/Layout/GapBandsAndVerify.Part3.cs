using System;
using System.Collections.Generic;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class GapBandsAndVerify
    {
        // V2 Source: src/core/layout/gap_bands_and_verify.py:149-293 (_global_outline_bands_multi)
        public static BandMap _global_outline_bands_multi(
            IList<List<Point2D>> loopSets,
            double step)
        {
            BandMap bands = new BandMap();
            if (loopSets == null || loopSets.Count == 0 || step <= 0.0)
            {
                return bands;
            }
            bool hasBand = false;
            int minBand = 0;
            int maxBand = 0;
            for (int li = 0; li < loopSets.Count; li++)
            {
                List<Point2D> points = loopSets[li];
                if (points == null || points.Count < 2)
                {
                    continue;
                }
                for (int pi = 0; pi < points.Count; pi++)
                {
                    double yValue = points[pi].Y;
                    int band = (int)Math.Floor(yValue / step);
                    if (!hasBand || band < minBand)
                    {
                        minBand = band;
                    }
                    if (!hasBand || band > maxBand)
                    {
                        maxBand = band;
                    }
                    hasBand = true;
                    if (Math.Abs(yValue - band * step) <= 1.0e-9)
                    {
                        if (band - 1 < minBand)
                        {
                            minBand = band - 1;
                        }
                        if (band - 1 > maxBand)
                        {
                            maxBand = band - 1;
                        }
                    }
                }
            }
            if (!hasBand)
            {
                return bands;
            }
            int bandCount = maxBand - minBand + 1;
            List<double>[] crossings = new List<double>[bandCount];
            List<Span2D>[] envSpans = new List<Span2D>[bandCount];
            for (int i = 0; i < bandCount; i++)
            {
                crossings[i] = new List<double>();
                envSpans[i] = new List<Span2D>();
            }
            for (int li = 0; li < loopSets.Count; li++)
            {
                List<Point2D> points = loopSets[li];
                if (points == null)
                {
                    continue;
                }
                int count = points.Count;
                if (count < 2)
                {
                    continue;
                }
                for (int idx = 0; idx < count; idx++)
                {
                    Point2D p1 = points[idx];
                    Point2D p2 = points[(idx + 1) % count];
                    double x1 = p1.X;
                    double y1 = p1.Y;
                    double x2 = p2.X;
                    double y2 = p2.Y;
                    if (Math.Abs(y2 - y1) <= 1.0e-12)
                    {
                        double lx = x1 <= x2 ? x1 : x2;
                        double hx = x1 <= x2 ? x2 : x1;
                        int b = (int)Math.Floor(y1 / step);
                        envSpans[b - minBand].Add(new Span2D(lx, hx));
                        if (Math.Abs(y1 - b * step) <= 1.0e-9)
                        {
                            envSpans[b - 1 - minBand].Add(new Span2D(lx, hx));
                        }
                        continue;
                    }
                    double lowY;
                    double highY;
                    double lowX;
                    double highX;
                    if (y1 < y2)
                    {
                        lowY = y1;
                        highY = y2;
                        lowX = x1;
                        highX = x2;
                    }
                    else
                    {
                        lowY = y2;
                        highY = y1;
                        lowX = x2;
                        highX = x1;
                    }
                    int bStart = (int)Math.Floor(lowY / step);
                    int bEnd = (int)Math.Floor(highY / step);
                    double dyInv = 1.0 / (highY - lowY);
                    double dxSeg = highX - lowX;
                    double stepDx = dxSeg * (step * dyInv);
                    double halfStepDx = 0.5 * stepDx;
                    if (bStart == bEnd)
                    {
                        int b = bStart;
                        double bandY = bStart * step;
                        double xAtBand = lowX + dxSeg * ((bandY - lowY) * dyInv);
                        double nextY = (b + 1) * step;
                        double xAtNext = xAtBand + stepDx;
                        double ya = lowY >= bandY ? lowY : bandY;
                        double yb = highY <= nextY ? highY : nextY;
                        if (yb >= ya)
                        {
                            double xa = ya == lowY ? lowX : xAtBand;
                            double xb = yb == highY ? highX : xAtNext;
                            envSpans[b - minBand].Add(
                                xa <= xb
                                    ? new Span2D(xa, xb)
                                    : new Span2D(xb, xa));
                        }
                        double yMid = bandY + 0.5 * step;
                        if (lowY <= yMid && yMid < highY)
                        {
                            crossings[b - minBand].Add(xAtBand + 0.5 * stepDx);
                        }
                    }
                    else
                    {
                        int b = bStart;
                        double bandY = b * step;
                        double xAtBand = lowX + dxSeg * ((bandY - lowY) * dyInv);
                        double nextY = (b + 1) * step;
                        double xAtNext = xAtBand + stepDx;
                        double ya = lowY >= bandY ? lowY : bandY;
                        double yb = highY <= nextY ? highY : nextY;
                        if (yb >= ya)
                        {
                            double xa = ya == lowY ? lowX : xAtBand;
                            double xb = yb == highY ? highX : xAtNext;
                            envSpans[b - minBand].Add(
                                xa <= xb
                                    ? new Span2D(xa, xb)
                                    : new Span2D(xb, xa));
                        }
                        double yMid = bandY + 0.5 * step;
                        if (lowY <= yMid && yMid < highY)
                        {
                            crossings[b - minBand].Add(xAtBand + halfStepDx);
                        }

                        double xCur = xAtNext;
                        if (stepDx >= 0.0)
                        {
                            for (b = bStart + 1; b < bEnd; b++)
                            {
                                double xNext = xCur + stepDx;
                                envSpans[b - minBand].Add(new Span2D(xCur, xNext));
                                crossings[b - minBand].Add(xCur + halfStepDx);
                                xCur = xNext;
                            }
                        }
                        else
                        {
                            for (b = bStart + 1; b < bEnd; b++)
                            {
                                double xNext = xCur + stepDx;
                                envSpans[b - minBand].Add(new Span2D(xNext, xCur));
                                crossings[b - minBand].Add(xCur + halfStepDx);
                                xCur = xNext;
                            }
                        }

                        b = bEnd;
                        bandY = b * step;
                        xAtBand = xCur;
                        nextY = (b + 1) * step;
                        xAtNext = xAtBand + stepDx;
                        ya = lowY >= bandY ? lowY : bandY;
                        yb = highY <= nextY ? highY : nextY;
                        if (yb >= ya)
                        {
                            double xa = ya == lowY ? lowX : xAtBand;
                            double xb = yb == highY ? highX : xAtNext;
                            envSpans[b - minBand].Add(
                                xa <= xb
                                    ? new Span2D(xa, xb)
                                    : new Span2D(xb, xa));
                        }
                        yMid = bandY + 0.5 * step;
                        if (lowY <= yMid && yMid < highY)
                        {
                            crossings[b - minBand].Add(xAtBand + halfStepDx);
                        }
                    }
                }
            }
            for (int pos = 0; pos < bandCount; pos++)
            {
                List<double> xs = crossings[pos];
                List<Span2D> envRow = envSpans[pos];
                List<Span2D> merged = null;
                if (xs.Count == 2)
                {
                    double lo = xs[0] <= xs[1] ? xs[0] : xs[1];
                    double hi = xs[0] <= xs[1] ? xs[1] : xs[0];
                    bool overlaps = true;
                    for (int ei = 0; ei < envRow.Count; ei++)
                    {
                        double es = envRow[ei].Start;
                        double ee = envRow[ei].End;
                        if (ee + 1.0e-4 < lo || es - 1.0e-4 > hi)
                        {
                            overlaps = false;
                            break;
                        }
                        if (es < lo)
                        {
                            lo = es;
                        }
                        if (ee > hi)
                        {
                            hi = ee;
                        }
                    }
                    if (overlaps)
                    {
                        merged = new List<Span2D>(1);
                        merged.Add(new Span2D(lo, hi));
                    }
                }
                if (merged == null)
                {
                    List<Span2D> raw = new List<Span2D>(envRow);
                    if (xs.Count >= 2)
                    {
                        xs.Sort();
                        int nX = xs.Count - (xs.Count & 1);
                        for (int k = 0; k < nX; k += 2)
                        {
                            raw.Add(new Span2D(xs[k], xs[k + 1]));
                        }
                    }
                    merged = ProfileAndFrontier._merge_x_spans(
                        raw, 1.0e-4, true);
                }
                if (merged != null && merged.Count > 0)
                {
                    bands.Set(pos + minBand, merged);
                }
            }
            return bands;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:296-322 (_spans_min_h_gap)
        public static double _spans_min_h_gap(
            IList<Span2D> sa,
            IList<Span2D> sb)
        {
            return _spans_min_h_gap(sa, sb, 0.0);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:296-322 (_spans_min_h_gap)
        public static double _spans_min_h_gap(
            IList<Span2D> sa,
            IList<Span2D> sb,
            double xShift)
        {
            int na = sa.Count;
            int nb = sb.Count;
            if (na == 1 && nb == 1)
            {
                double a0 = sa[0].Start;
                double a1 = sa[0].End;
                double b0 = sb[0].Start + xShift;
                double b1 = sb[0].End + xShift;
                double g1 = a0 - b1;
                double g2 = b0 - a1;
                double m = g1 > g2 ? g1 : g2;
                return m > 0.0 ? m : 0.0;
            }
            int ia = 0;
            int ib = 0;
            bool hasBest = false;
            double best = 0.0;
            while (ia < na && ib < nb)
            {
                double a0 = sa[ia].Start;
                double a1 = sa[ia].End;
                double b0 = sb[ib].Start + xShift;
                double b1 = sb[ib].End + xShift;
                if (a1 < b0)
                {
                    double g = b0 - a1;
                    if (!hasBest || g < best)
                    {
                        best = g;
                        hasBest = true;
                    }
                    ia++;
                }
                else if (b1 < a0)
                {
                    double g = a0 - b1;
                    if (!hasBest || g < best)
                    {
                        best = g;
                        hasBest = true;
                    }
                    ib++;
                }
                else
                {
                    return 0.0;
                }
            }
            return hasBest ? best : 0.0;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:325-465 (_band_map_dense_cache)
        public static DenseBandCache _band_map_dense_cache(
            IBandMap bandMap,
            int maxOffset)
        {
            if (bandMap == null)
            {
                throw new ArgumentNullException("bandMap");
            }
            int cacheKey = maxOffset;
            if (bandMap.DenseCache != null &&
                bandMap.DenseCacheKey.HasValue &&
                bandMap.DenseCacheKey.Value == cacheKey)
            {
                return bandMap.DenseCache;
            }
            PieceProfile profileSource = bandMap.ProfileSource;
            if (profileSource != null)
            {
                ProfileBandMap pbm = (ProfileBandMap)bandMap;
                int baseBand = pbm.Base;
                OrderedCache<object, object> sharedCache =
                    profileSource.BandDenseCache;
                if (sharedCache == null)
                {
                    sharedCache = new OrderedCache<object, object>();
                    profileSource.BandDenseCache = sharedCache;
                }
                object boxedKey = cacheKey;
                object rawEntry;
                SharedDenseBandCacheEntry sharedEntry = null;
                if (sharedCache.TryGetValue(boxedKey, out rawEntry))
                {
                    sharedEntry = rawEntry as SharedDenseBandCacheEntry;
                }
                if (sharedEntry == null)
                {
                    int localMin = pbm.MinBand - baseBand;
                    int localMax = pbm.MaxBand - baseBand;
                    int denseMinLocal = localMin - cacheKey;
                    int denseMaxLocal = localMax + cacheKey;
                    int denseCount = denseMaxLocal - denseMinLocal + 1;
                    List<Span2D>[] spansArr = new List<Span2D>[denseCount];
                    double[] loArr = new double[denseCount];
                    double[] hiArr = new double[denseCount];
                    bool[] singleArr = new bool[denseCount];
                    bool[] multiArr = new bool[denseCount];
                    for (int i = 0; i < denseCount; i++)
                    {
                        loArr[i] = INF;
                        hiArr[i] = NINF;
                    }
                    bool hasMulti = false;
                    int localBlockOrigin =
                        FloorDiv(localMin, BLOCK_SIZE) * BLOCK_SIZE;
                    int blockCount =
                        FloorDiv(localMax - localBlockOrigin, BLOCK_SIZE) + 1;
                    double[] blockLoMin = new double[blockCount];
                    double[] blockHiMax = new double[blockCount];
                    for (int i = 0; i < blockCount; i++)
                    {
                        blockLoMin[i] = INF;
                        blockHiMax[i] = NINF;
                    }
                    List<List<Span2D>> rawSpans = profileSource.Spans;
                    if (rawSpans != null)
                    {
                        for (int index = 0; index < rawSpans.Count; index++)
                        {
                            List<Span2D> row = rawSpans[index];
                            if (row == null || row.Count == 0)
                            {
                                continue;
                            }
                            int pos = index - denseMinLocal;
                            spansArr[pos] = row;
                            double rLo = row[0].Start;
                            double rHi = row[row.Count - 1].End;
                            loArr[pos] = rLo;
                            hiArr[pos] = rHi;
                            if (row.Count == 1)
                            {
                                singleArr[pos] = true;
                            }
                            else
                            {
                                hasMulti = true;
                                multiArr[pos] = true;
                            }
                            int block = FloorDiv(
                                index - localBlockOrigin, BLOCK_SIZE);
                            if (rLo < blockLoMin[block])
                            {
                                blockLoMin[block] = rLo;
                            }
                            if (rHi > blockHiMax[block])
                            {
                                blockHiMax[block] = rHi;
                            }
                        }
                    }
                    int[] multiPrefix = new int[denseCount + 1];
                    if (hasMulti)
                    {
                        int prefixTotal = 0;
                        for (int i = 0; i < denseCount; i++)
                        {
                            if (multiArr[i])
                            {
                                prefixTotal++;
                            }
                            multiPrefix[i + 1] = prefixTotal;
                        }
                    }
                    BandBlockBounds blockBounds = new BandBlockBounds(
                        BLOCK_SIZE, localBlockOrigin, blockLoMin, blockHiMax);
                    sharedEntry = new SharedDenseBandCacheEntry(
                        localMin, localMax, denseMinLocal, loArr, hiArr,
                        singleArr, spansArr, multiPrefix, hasMulti,
                        blockBounds);
                    ProfileAndFrontier._cache_put_bounded(
                        sharedCache,
                        boxedKey,
                        (object)sharedEntry,
                        ProfileAndFrontier._PROFILE_SUBCACHE_LIMIT);
                }
                DenseBandCache cachedProfile = new DenseBandCache(
                    baseBand + sharedEntry.LocalMin,
                    baseBand + sharedEntry.LocalMax,
                    baseBand + sharedEntry.DenseMinLocal,
                    sharedEntry.LoArr,
                    sharedEntry.HiArr,
                    sharedEntry.SingleArr,
                    sharedEntry.SpansArr,
                    sharedEntry.MultiPrefix,
                    sharedEntry.HasMulti);
                pbm.DenseCacheKey = cacheKey;
                pbm.DenseCache = cachedProfile;
                pbm.DenseBlockBounds = sharedEntry.BlockBounds;
                return cachedProfile;
            }
            BandMap bm = (BandMap)bandMap;
            if (bm.Count == 0)
            {
                throw new ArgumentException("bandMap is empty", "bandMap");
            }
            bool hasMinMax = false;
            int minBand = 0;
            int maxBand = 0;
            foreach (int key in bm.Keys)
            {
                if (!hasMinMax || key < minBand)
                {
                    minBand = key;
                }
                if (!hasMinMax || key > maxBand)
                {
                    maxBand = key;
                }
                hasMinMax = true;
            }
            int denseMin = minBand - cacheKey;
            int denseMax = maxBand + cacheKey;
            int count = denseMax - denseMin + 1;
            List<Span2D>[] spansArrMap = new List<Span2D>[count];
            double[] loArrMap = new double[count];
            double[] hiArrMap = new double[count];
            bool[] singleArrMap = new bool[count];
            bool[] multiArrMap = new bool[count];
            for (int i = 0; i < count; i++)
            {
                loArrMap[i] = INF;
                hiArrMap[i] = NINF;
            }
            bool hasMultiMap = false;
            int blockOrigin = FloorDiv(minBand, BLOCK_SIZE) * BLOCK_SIZE;
            int mapBlockCount =
                FloorDiv(maxBand - blockOrigin, BLOCK_SIZE) + 1;
            double[] mapBlockLoMin = new double[mapBlockCount];
            double[] mapBlockHiMax = new double[mapBlockCount];
            for (int i = 0; i < mapBlockCount; i++)
            {
                mapBlockLoMin[i] = INF;
                mapBlockHiMax[i] = NINF;
            }
            foreach (KeyValuePair<int, List<Span2D>> kv in bm)
            {
                List<Span2D> row = kv.Value;
                if (row == null || row.Count == 0)
                {
                    continue;
                }
                List<Span2D> spans = new List<Span2D>(row.Count);
                for (int si = 0; si < row.Count; si++)
                {
                    spans.Add(row[si]);
                }
                if (spans.Count == 0)
                {
                    continue;
                }
                int band = kv.Key;
                int pos = band - denseMin;
                spansArrMap[pos] = spans;
                loArrMap[pos] = spans[0].Start;
                hiArrMap[pos] = spans[spans.Count - 1].End;
                singleArrMap[pos] = spans.Count == 1;
                if (spans.Count > 1)
                {
                    hasMultiMap = true;
                    multiArrMap[pos] = true;
                }
                int block = FloorDiv(band - blockOrigin, BLOCK_SIZE);
                if (spans[0].Start < mapBlockLoMin[block])
                {
                    mapBlockLoMin[block] = spans[0].Start;
                }
                if (spans[spans.Count - 1].End > mapBlockHiMax[block])
                {
                    mapBlockHiMax[block] = spans[spans.Count - 1].End;
                }
            }
            int[] mapMultiPrefix = new int[count + 1];
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                if (multiArrMap[i])
                {
                    total++;
                }
                mapMultiPrefix[i + 1] = total;
            }
            DenseBandCache cached = new DenseBandCache(
                minBand, maxBand, denseMin, loArrMap, hiArrMap,
                singleArrMap, spansArrMap, mapMultiPrefix, hasMultiMap);
            bm.DenseCacheKey = cacheKey;
            bm.DenseCache = cached;
            bm.DenseBlockBounds = new BandBlockBounds(
                BLOCK_SIZE, blockOrigin, mapBlockLoMin, mapBlockHiMax);
            return cached;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:468-488 (_band_block_envelope)
        public static Span2D? _band_block_envelope(
            IBandMap bandMap,
            int start,
            int end)
        {
            if (bandMap == null)
            {
                return null;
            }
            BandBlockBounds bounds = bandMap.DenseBlockBounds;
            if (bounds == null || start > end)
            {
                return null;
            }
            int blockSize = bounds.BlockSize;
            int blockOrigin = bounds.BlockOrigin;
            double[] loMin = bounds.LoMin;
            double[] hiMax = bounds.HiMax;
            if (bandMap.ProfileSource != null)
            {
                ProfileBandMap pbm = (ProfileBandMap)bandMap;
                start -= pbm.Base;
                end -= pbm.Base;
            }
            int firstBlock = FloorDiv(start - blockOrigin, blockSize);
            int lastBlock = FloorDiv(end - blockOrigin, blockSize);
            if (firstBlock < 0)
            {
                firstBlock = 0;
            }
            if (lastBlock >= loMin.Length)
            {
                lastBlock = loMin.Length - 1;
            }
            if (firstBlock > lastBlock)
            {
                return null;
            }
            double lo = loMin[firstBlock];
            double hi = hiMax[firstBlock];
            for (int b = firstBlock + 1; b <= lastBlock; b++)
            {
                if (loMin[b] < lo)
                {
                    lo = loMin[b];
                }
                if (hiMax[b] > hi)
                {
                    hi = hiMax[b];
                }
            }
            if (lo >= INF || hi <= NINF)
            {
                return null;
            }
            return new Span2D(lo, hi);
        }
    }
}
