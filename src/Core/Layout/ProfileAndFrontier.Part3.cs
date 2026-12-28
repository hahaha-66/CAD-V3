using System;
using System.Collections.Generic;

namespace PureCS.Core.Layout
{
    public static partial class ProfileAndFrontier
    {
        // V2 Source: src/core/layout/profile_and_frontier.py:656-685 (_min_legal_x_multi prepared rows)
        private static List<BandMultiFast> RowsFromMinLegalRows(
            MinLegalRows rows)
        {
            List<BandMultiFast> result = new List<BandMultiFast>();
            if (rows == null)
            {
                return result;
            }
            for (int index = 0; index < rows.Count; index++)
            {
                List<Span2D> segments = rows.Rows[index];
                result.Add(new BandMultiFast(
                    rows.Indices[index],
                    rows.Widths[index],
                    rows.Singles[index],
                    rows.Los[index],
                    rows.His[index],
                    segments));
            }
            return result;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:659-662 (_min_legal_x_multi prepared rows)
        private static List<BandMultiFast> RowsFromFastRows(
            IList<BandMultiFast> rows)
        {
            List<BandMultiFast> result = new List<BandMultiFast>();
            if (rows == null)
            {
                return result;
            }
            for (int index = 0; index < rows.Count; index++)
            {
                result.Add(rows[index]);
            }
            return result;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:663-685 (_min_legal_x_multi prepared rows)
        private static List<BandMultiFast> RowsFromBandsMulti(
            IList<BandMulti> bandsMulti)
        {
            List<BandMultiFast> result = new List<BandMultiFast>();
            if (bandsMulti == null)
            {
                return result;
            }
            for (int entryIndex = 0;
                 entryIndex < bandsMulti.Count;
                 entryIndex++)
            {
                BandMulti entry = bandsMulti[entryIndex];
                List<Span2D> segs = entry.Segments;
                double widest = 0.0;
                for (int segIndex = 0; segIndex < segs.Count; segIndex++)
                {
                    double width = segs[segIndex].End - segs[segIndex].Start;
                    if (width > widest)
                    {
                        widest = width;
                    }
                }
                Span2D first = segs[0];
                Span2D last = segs[segs.Count - 1];
                bool isSingle = segs.Count == 1;
                result.Add(new BandMultiFast(
                    entry.Index,
                    widest,
                    isSingle,
                    first.Start,
                    last.End,
                    segs));
            }
            return result;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-853 (_min_legal_x_multi implementation)
        private static double _min_legal_x_multi_impl(
            int baseBand,
            object rowsIdentity,
            List<BandMultiFast> rows,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit,
            IList<double> bandMaxFree,
            MinLegalCache cache,
            MinLegalCacheKey cacheKey,
            bool hasActiveCached,
            MinLegalActiveEntry activeCached)
        {
            int bandMaxFreeLen =
                bandMaxFree != null ? bandMaxFree.Count : 0;
            List<ActiveMinLegalRow> activeEntries;
            bool rowsValid = true;
            if (hasActiveCached)
            {
                activeEntries = activeCached.ActiveEntries;
            }
            else
            {
                activeEntries = new List<ActiveMinLegalRow>();
                for (int rowIndex = 0;
                     rowIndex < rows.Count;
                     rowIndex++)
                {
                    BandMultiFast rowData = rows[rowIndex];
                    int index = rowData.Index;
                    double widest = rowData.Widest;
                    bool isSingle = rowData.IsSingle;
                    double lo0 = rowData.Lo;
                    double hi0 = rowData.Hi;
                    List<Span2D> segs = rowData.Segments;
                    if (bandMaxFree != null)
                    {
                        int target = baseBand + index;
                        if (target < 0 || target >= bandMaxFreeLen)
                        {
                            rowsValid = false;
                            break;
                        }
                        if (widest > bandMaxFree[target] + EPS)
                        {
                            rowsValid = false;
                            break;
                        }
                    }
                    List<Span2D> row = forbidden[baseBand + index];
                    if (row != null && row.Count > 0)
                    {
                        activeEntries.Add(new ActiveMinLegalRow(
                            index,
                            widest,
                            isSingle,
                            lo0,
                            hi0,
                            segs,
                            row));
                    }
                }
                if (cache != null)
                {
                    MinLegalActiveEntry entry = new MinLegalActiveEntry();
                    entry.RowsValid = rowsValid;
                    entry.ActiveEntries = activeEntries;
                    cache.SetActive(rowsIdentity, baseBand, entry);
                }
                if (!rowsValid)
                {
                    double failedResult = limit + 1.0;
                    if (cache != null && cacheKey != null)
                    {
                        cache.SetResult(cacheKey, failedResult);
                    }
                    return failedResult;
                }
            }

            int n = activeEntries.Count;
            bool storeCache = cache != null && cacheKey != null;
            if (n == 0)
            {
                if (storeCache)
                {
                    cache.SetResult(cacheKey, minX);
                }
                return minX;
            }
            double eps = EPS;
            double x = minX;
            int idx = 0;
            int checkedCount = 0;
            while (checkedCount < n)
            {
                ActiveMinLegalRow entry = activeEntries[idx];
                int index = entry.Index;
                bool isSingle = entry.IsSingle;
                double lo0 = entry.Lo0;
                double hi0 = entry.Hi0;
                List<Span2D> segs = entry.Segments;
                List<Span2D> row = entry.Row;
                bool bumped = false;
                int rLen = row.Count;
                if (isSingle)
                {
                    if (rLen == 1)
                    {
                        double f0 = row[0].Start;
                        double f1 = row[0].End;
                        if (x + hi0 > f0 + eps &&
                            x + lo0 < f1 - eps)
                        {
                            x = f1 - lo0;
                            if (x > limit)
                            {
                                if (storeCache)
                                {
                                    cache.SetResult(cacheKey, x);
                                }
                                return x;
                            }
                            bumped = true;
                        }
                    }
                    else if (x + hi0 <= row[0].Start + eps ||
                        x + lo0 >= row[row.Count - 1].End - eps)
                    {
                    }
                    else if (rLen <= 8)
                    {
                        for (int pos = 0; pos < row.Count; pos++)
                        {
                            double f0 = row[pos].Start;
                            double f1 = row[pos].End;
                            if (x + hi0 <= f0 + eps)
                            {
                                break;
                            }
                            if (x + lo0 < f1 - eps)
                            {
                                x = f1 - lo0;
                                if (x > limit)
                                {
                                    if (storeCache)
                                    {
                                        cache.SetResult(cacheKey, x);
                                    }
                                    return x;
                                }
                                bumped = true;
                            }
                        }
                    }
                    else
                    {
                        while (true)
                        {
                            double upper = x + hi0 - eps;
                            int pos = BisectLeftForbidden(row, upper);
                            if (pos == 0)
                            {
                                break;
                            }
                            double f0 = row[pos - 1].Start;
                            double f1 = row[pos - 1].End;
                            if (f0 >= upper || x + lo0 >= f1 - eps)
                            {
                                break;
                            }
                            x = f1 - lo0;
                            if (x > limit)
                            {
                                if (storeCache)
                                {
                                    cache.SetResult(cacheKey, x);
                                }
                                return x;
                            }
                            bumped = true;
                        }
                    }
                }
                else
                {
                    if (x + hi0 <= row[0].Start + eps ||
                        x + lo0 >= row[row.Count - 1].End - eps)
                    {
                    }
                    else if (rLen == 1 && segs.Count == 2)
                    {
                        double f0 = row[0].Start;
                        double f1 = row[0].End;
                        double f0e = f0 + eps;
                        double f1e = f1 - eps;
                        double l0 = segs[0].Start;
                        double h0 = segs[0].End;
                        if (x + h0 > f0e && x + l0 < f1e)
                        {
                            x = f1 - l0;
                            if (x > limit)
                            {
                                if (storeCache)
                                {
                                    cache.SetResult(cacheKey, x);
                                }
                                return x;
                            }
                            bumped = true;
                        }
                        double l1 = segs[1].Start;
                        double h1 = segs[1].End;
                        if (x + h1 > f0e && x + l1 < f1e)
                        {
                            x = f1 - l1;
                            if (x > limit)
                            {
                                if (storeCache)
                                {
                                    cache.SetResult(cacheKey, x);
                                }
                                return x;
                            }
                            bumped = true;
                        }
                    }
                    else if (segs.Count * rLen <= 16)
                    {
                        for (int segIndex = 0;
                             segIndex < segs.Count;
                             segIndex++)
                        {
                            double low = segs[segIndex].Start;
                            double high = segs[segIndex].End;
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
                                        if (storeCache)
                                        {
                                            cache.SetResult(cacheKey, x);
                                        }
                                        return x;
                                    }
                                    bumped = true;
                                    xh = x + high;
                                    xl = x + low;
                                }
                            }
                        }
                    }
                    else
                    {
                        for (int segIndex = 0;
                             segIndex < segs.Count;
                             segIndex++)
                        {
                            double low = segs[segIndex].Start;
                            double high = segs[segIndex].End;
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
                                    if (storeCache)
                                    {
                                        cache.SetResult(cacheKey, x);
                                    }
                                    return x;
                                }
                                bumped = true;
                            }
                        }
                    }
                }
                if (bumped)
                {
                    checkedCount = isSingle ? 1 : 0;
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
            if (storeCache)
            {
                cache.SetResult(cacheKey, x);
            }
            return x;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-851 (_min_legal_x_multi)
        public static double _min_legal_x_multi(
            int baseBand,
            MinLegalRows bandsMulti,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit,
            IList<double> bandMaxFree,
            MinLegalCache cache,
            MinLegalCacheKey cacheKey)
        {
            if (bandsMulti == null || bandsMulti.Count == 0)
            {
                return minX;
            }
            MinLegalActiveEntry activeCached = null;
            bool hasActiveCached = false;
            if (cache != null)
            {
                double cached;
                if (cacheKey != null &&
                    cache.TryGetResult(cacheKey, out cached))
                {
                    return cached;
                }
                hasActiveCached = cache.TryGetActive(
                    bandsMulti, baseBand, out activeCached);
                if (hasActiveCached && !activeCached.RowsValid)
                {
                    double failedResult = limit + 1.0;
                    if (cacheKey != null)
                    {
                        cache.SetResult(cacheKey, failedResult);
                    }
                    return failedResult;
                }
            }
            List<BandMultiFast> rows = hasActiveCached
                ? null
                : RowsFromMinLegalRows(bandsMulti);
            return _min_legal_x_multi_impl(
                baseBand,
                bandsMulti,
                rows,
                forbidden,
                minX,
                limit,
                bandMaxFree,
                cache,
                cacheKey,
                hasActiveCached,
                activeCached);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-851 (_min_legal_x_multi)
        public static double _min_legal_x_multi(
            int baseBand,
            IList<BandMultiFast> bandsMulti,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit,
            IList<double> bandMaxFree,
            MinLegalCache cache,
            MinLegalCacheKey cacheKey)
        {
            if (bandsMulti == null || bandsMulti.Count == 0)
            {
                return minX;
            }
            MinLegalActiveEntry activeCached = null;
            bool hasActiveCached = false;
            if (cache != null)
            {
                double cached;
                if (cacheKey != null &&
                    cache.TryGetResult(cacheKey, out cached))
                {
                    return cached;
                }
                hasActiveCached = cache.TryGetActive(
                    bandsMulti, baseBand, out activeCached);
                if (hasActiveCached && !activeCached.RowsValid)
                {
                    double failedResult = limit + 1.0;
                    if (cacheKey != null)
                    {
                        cache.SetResult(cacheKey, failedResult);
                    }
                    return failedResult;
                }
            }
            List<BandMultiFast> rows = hasActiveCached
                ? null
                : RowsFromFastRows(bandsMulti);
            return _min_legal_x_multi_impl(
                baseBand,
                bandsMulti,
                rows,
                forbidden,
                minX,
                limit,
                bandMaxFree,
                cache,
                cacheKey,
                hasActiveCached,
                activeCached);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-851 (_min_legal_x_multi)
        public static double _min_legal_x_multi(
            int baseBand,
            IList<BandMulti> bandsMulti,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit,
            IList<double> bandMaxFree,
            MinLegalCache cache,
            MinLegalCacheKey cacheKey)
        {
            if (bandsMulti == null || bandsMulti.Count == 0)
            {
                return minX;
            }
            MinLegalActiveEntry activeCached = null;
            bool hasActiveCached = false;
            if (cache != null)
            {
                double cached;
                if (cacheKey != null &&
                    cache.TryGetResult(cacheKey, out cached))
                {
                    return cached;
                }
                hasActiveCached = cache.TryGetActive(
                    bandsMulti, baseBand, out activeCached);
                if (hasActiveCached && !activeCached.RowsValid)
                {
                    double failedResult = limit + 1.0;
                    if (cacheKey != null)
                    {
                        cache.SetResult(cacheKey, failedResult);
                    }
                    return failedResult;
                }
            }
            List<BandMultiFast> rows = hasActiveCached
                ? null
                : RowsFromBandsMulti(bandsMulti);
            return _min_legal_x_multi_impl(
                baseBand,
                bandsMulti,
                rows,
                forbidden,
                minX,
                limit,
                bandMaxFree,
                cache,
                cacheKey,
                hasActiveCached,
                activeCached);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-851 (_min_legal_x_multi)
        public static double _min_legal_x_multi(
            int baseBand,
            MinLegalRows bandsMulti,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit)
        {
            return _min_legal_x_multi(
                baseBand,
                bandsMulti,
                forbidden,
                minX,
                limit,
                null,
                null,
                null);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-851 (_min_legal_x_multi)
        public static double _min_legal_x_multi(
            int baseBand,
            IList<BandMultiFast> bandsMulti,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit)
        {
            return _min_legal_x_multi(
                baseBand,
                bandsMulti,
                forbidden,
                minX,
                limit,
                null,
                null,
                null);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-851 (_min_legal_x_multi)
        public static double _min_legal_x_multi(
            int baseBand,
            IList<BandMulti> bandsMulti,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit)
        {
            return _min_legal_x_multi(
                baseBand,
                bandsMulti,
                forbidden,
                minX,
                limit,
                null,
                null,
                null);
        }
    }
}
