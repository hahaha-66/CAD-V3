using System;
using System.Collections.Generic;

namespace PureCS.Core.Overlap
{
    public static partial class OverlapCore
    {
        // V2 Source: src/overlap_cleanup_core.py:708-935 (_find_subsumed_handles)
        private static List<SubsumedEntry> FindSubsumedHandles(List<GroupRecord> keptRecords, double tol)
        {
            const double angCell = 1.0e-3;
            const double radCell = 1.0e-2;

            Dictionary<StyleKey, List<GroupRecord>> byStyle = new Dictionary<StyleKey, List<GroupRecord>>();
            List<StyleKey> styleOrder = new List<StyleKey>();
            for (int i = 0; i < keptRecords.Count; i++)
            {
                GroupRecord rec = keptRecords[i];
                StyleKey skey = new StyleKey(rec.Layer.ToUpperInvariant(), rec.Color, rec.TrueColor);
                List<GroupRecord> list;
                if (!byStyle.TryGetValue(skey, out list))
                {
                    list = new List<GroupRecord>();
                    byStyle[skey] = list;
                    styleOrder.Add(skey);
                }
                list.Add(rec);
            }

            List<SubsumedEntry> subsumed = new List<SubsumedEntry>();
            for (int sIdx = 0; sIdx < styleOrder.Count; sIdx++)
            {
                List<GroupRecord> recs = byStyle[styleOrder[sIdx]];
                if (recs.Count < 2)
                {
                    continue;
                }
                double ox = recs[0].Geom.AnchorX;
                double oy = recs[0].Geom.AnchorY;

                // 1) Linear subsumption
                int nAngBins = Math.Max(1, (int)Math.Ceiling(Math.PI / angCell));
                Dictionary<int, List<SegItem>> angleBins = new Dictionary<int, List<SegItem>>();
                List<SegItem> standaloneSegs = new List<SegItem>();
                for (int rIdx = 0; rIdx < recs.Count; rIdx++)
                {
                    GroupRecord rec = recs[rIdx];
                    GeomRecord g = rec.Geom;
                    string h = rec.Keep;
                    string kind = g.Kind;
                    if (string.Equals(kind, "SEG", StringComparison.Ordinal))
                    {
                        OverlapPoint p0 = g.SegP0;
                        OverlapPoint p1 = g.SegP1;
                        double theta;
                        double dp;
                        double t0;
                        double t1;
                        if (!LineCanonParams(p0, p1, true, ox, oy, out theta, out dp, out t0, out t1))
                        {
                            continue;
                        }
                        OverlapPoint sp0 = new OverlapPoint(p0.X - ox, p0.Y - oy);
                        OverlapPoint sp1 = new OverlapPoint(p1.X - ox, p1.Y - oy);
                        SegItem item = new SegItem();
                        item.Theta = theta;
                        item.T0 = t0;
                        item.T1 = t1;
                        item.SegLen = t1 - t0;
                        item.Prio = 0;
                        item.Handle = h;
                        item.Rec = rec;
                        item.P0 = sp0;
                        item.P1 = sp1;
                        item.X0 = sp0.X <= sp1.X ? sp0.X : sp1.X;
                        item.X1 = sp0.X <= sp1.X ? sp1.X : sp0.X;
                        item.Y0 = sp0.Y <= sp1.Y ? sp0.Y : sp1.Y;
                        item.Y1 = sp0.Y <= sp1.Y ? sp1.Y : sp0.Y;
                        standaloneSegs.Add(item);
                        int aq = PyMod((int)Math.Floor(theta / angCell), nAngBins);
                        List<SegItem> bin;
                        if (!angleBins.TryGetValue(aq, out bin))
                        {
                            bin = new List<SegItem>();
                            angleBins[aq] = bin;
                        }
                        bin.Add(item);
                    }
                    else if (string.Equals(kind, "POLY", StringComparison.Ordinal))
                    {
                        List<OverlapVertexPair> pairs = g.Pairs;
                        int m = pairs.Count;
                        int segCnt = g.Closed ? m : m - 1;
                        for (int i = 0; i < segCnt; i++)
                        {
                            OverlapPoint p0 = pairs[i].Point;
                            double b0 = pairs[i].Bulge;
                            OverlapPoint p1 = pairs[(i + 1) % m].Point;
                            if (!IsStraightBulge(p0, p1, b0, tol))
                            {
                                continue;
                            }
                            double theta;
                            double dp;
                            double t0;
                            double t1;
                            if (!LineCanonParams(p0, p1, true, ox, oy, out theta, out dp, out t0, out t1))
                            {
                                continue;
                            }
                            OverlapPoint cp0 = new OverlapPoint(p0.X - ox, p0.Y - oy);
                            OverlapPoint cp1 = new OverlapPoint(p1.X - ox, p1.Y - oy);
                            SegItem item = new SegItem();
                            item.Theta = theta;
                            item.T0 = t0;
                            item.T1 = t1;
                            item.SegLen = t1 - t0;
                            item.Prio = 1;
                            item.Handle = h;
                            item.Rec = rec;
                            item.P0 = cp0;
                            item.P1 = cp1;
                            item.X0 = cp0.X <= cp1.X ? cp0.X : cp1.X;
                            item.X1 = cp0.X <= cp1.X ? cp1.X : cp0.X;
                            item.Y0 = cp0.Y <= cp1.Y ? cp0.Y : cp1.Y;
                            item.Y1 = cp0.Y <= cp1.Y ? cp1.Y : cp0.Y;
                            int aq = PyMod((int)Math.Floor(theta / angCell), nAngBins);
                            List<SegItem> bin;
                            if (!angleBins.TryGetValue(aq, out bin))
                            {
                                bin = new List<SegItem>();
                                angleBins[aq] = bin;
                            }
                            bin.Add(item);
                        }
                    }
                }

                if (standaloneSegs.Count > 0)
                {
                    Dictionary<int, List<SegItem>> saByBin = new Dictionary<int, List<SegItem>>();
                    List<int> saBinOrder = new List<int>();
                    for (int i = 0; i < standaloneSegs.Count; i++)
                    {
                        SegItem sitem = standaloneSegs[i];
                        int aq = PyMod((int)Math.Floor(sitem.Theta / angCell), nAngBins);
                        List<SegItem> list;
                        if (!saByBin.TryGetValue(aq, out list))
                        {
                            list = new List<SegItem>();
                            saByBin[aq] = list;
                            saBinOrder.Add(aq);
                        }
                        list.Add(sitem);
                    }
                    for (int bi = 0; bi < saBinOrder.Count; bi++)
                    {
                        int aq = saBinOrder[bi];
                        List<SegItem> sList = saByBin[aq];
                        double binTheta = (aq + 0.5) * angCell;
                        bool useX = Math.Abs(Math.Cos(binTheta)) >= Math.Abs(Math.Sin(binTheta));
                        List<SegItem> cands = new List<SegItem>();
                        for (int da = -1; da <= 1; da++)
                        {
                            int nb = PyMod(aq + da, nAngBins);
                            List<SegItem> nbList;
                            if (angleBins.TryGetValue(nb, out nbList))
                            {
                                cands.AddRange(nbList);
                            }
                        }
                        if (cands.Count < 2)
                        {
                            continue;
                        }
                        if (useX)
                        {
                            cands.Sort(delegate(SegItem a, SegItem b) { return a.X0.CompareTo(b.X0); });
                            sList.Sort(delegate(SegItem a, SegItem b)
                            {
                                int c = a.X0.CompareTo(b.X0);
                                return c != 0 ? c : CompareHandleOrder(a.Handle, b.Handle);
                            });
                        }
                        else
                        {
                            cands.Sort(delegate(SegItem a, SegItem b) { return a.Y0.CompareTo(b.Y0); });
                            sList.Sort(delegate(SegItem a, SegItem b)
                            {
                                int c = a.Y0.CompareTo(b.Y0);
                                return c != 0 ? c : CompareHandleOrder(a.Handle, b.Handle);
                            });
                        }
                        SegMinHeap activeHeap = new SegMinHeap();
                        int cPos = 0;
                        int cLen = cands.Count;
                        double pad = tol * 2.0;
                        for (int si = 0; si < sList.Count; si++)
                        {
                            SegItem sitem = sList[si];
                            double slo = (useX ? sitem.X0 : sitem.Y0) - pad;
                            double shi = (useX ? sitem.X1 : sitem.Y1) + pad;
                            while (cPos < cLen && (useX ? cands[cPos].X0 : cands[cPos].Y0) <= shi)
                            {
                                SegItem cand = cands[cPos];
                                cPos++;
                                double cHi = useX ? cand.X1 : cand.Y1;
                                if (cHi >= slo)
                                {
                                    activeHeap.Push(cHi, cand);
                                }
                            }
                            while (activeHeap.Count > 0 && activeHeap.PeekKey() < slo)
                            {
                                activeHeap.Pop();
                            }
                            if (activeHeap.Count == 0)
                            {
                                continue;
                            }
                            double theta = sitem.Theta;
                            double t0 = sitem.T0;
                            double t1 = sitem.T1;
                            double segLen = sitem.SegLen;
                            string h = sitem.Handle;
                            double ct = Math.Cos(theta);
                            double st = Math.Sin(theta);
                            List<Interval> coverIntervals = new List<Interval>();
                            int heapCount = activeHeap.Count;
                            for (int hi = 0; hi < heapCount; hi++)
                            {
                                SegItem cand = activeHeap.GetItem(hi);
                                if (string.Equals(cand.Handle, h, StringComparison.Ordinal))
                                {
                                    continue;
                                }
                                if (cand.Prio == 0 && cand.SegLen <= segLen + tol)
                                {
                                    continue;
                                }
                                double rawDth = Math.Abs(cand.Theta - theta);
                                double dth = rawDth > Math.PI * 0.5 ? (Math.PI - rawDth) : rawDth;
                                if (dth > 1.0e-4)
                                {
                                    continue;
                                }
                                if (ShorterSegPerpDist(sitem.P0, sitem.P1, segLen, cand.P0, cand.P1, cand.SegLen) > tol * 2.0)
                                {
                                    continue;
                                }
                                double pt0 = cand.P0.X * ct + cand.P0.Y * st;
                                double pt1 = cand.P1.X * ct + cand.P1.Y * st;
                                if (pt0 > pt1)
                                {
                                    double tmp = pt0;
                                    pt0 = pt1;
                                    pt1 = tmp;
                                }
                                if (pt1 < t0 - tol || pt0 > t1 + tol)
                                {
                                    continue;
                                }
                                coverIntervals.Add(new Interval(pt0, pt1));
                            }
                            if (coverIntervals.Count > 0)
                            {
                                List<Interval> merged = MergeIntervals(coverIntervals, tol * 2.0);
                                if (IntervalCovered(merged, t0, t1, tol * 2.0))
                                {
                                    subsumed.Add(new SubsumedEntry(
                                        h,
                                        sitem.Rec,
                                        "\u88ab\u540c\u8272\u540c\u5c42\u7ebf\u6bb5\u6216\u8f6e\u5ed3\u5b8c\u5168\u8986\u76d6"));
                                }
                            }
                        }
                    }
                }

                // 2) Circular / Arc subsumption
                double twoPi = 2.0 * Math.PI;
                Dictionary<CircleBucketKey, List<CircItem>> circBuckets = new Dictionary<CircleBucketKey, List<CircItem>>();
                List<CircItem> standaloneArcs = new List<CircItem>();
                for (int rIdx = 0; rIdx < recs.Count; rIdx++)
                {
                    GroupRecord rec = recs[rIdx];
                    GeomRecord g = rec.Geom;
                    string h = rec.Keep;
                    string kind = g.Kind;
                    if (string.Equals(kind, "CIRC", StringComparison.Ordinal))
                    {
                        double cx = g.Cx;
                        double cy = g.Cy;
                        double r = g.Diam * 0.5;
                        CircleBucketKey keyC = new CircleBucketKey(
                            FloorToLong(cx / radCell),
                            FloorToLong(cy / radCell),
                            FloorToLong(r / radCell));
                        CircItem item = new CircItem();
                        item.Cx = cx;
                        item.Cy = cy;
                        item.R = r;
                        item.A0 = 0.0;
                        item.Sweep = twoPi;
                        item.Prio = 1;
                        item.Handle = h;
                        item.Rec = rec;
                        List<CircItem> cb;
                        if (!circBuckets.TryGetValue(keyC, out cb))
                        {
                            cb = new List<CircItem>();
                            circBuckets[keyC] = cb;
                        }
                        cb.Add(item);
                    }
                    else if (string.Equals(kind, "ARC", StringComparison.Ordinal))
                    {
                        OverlapPoint p0 = g.Pairs[0].Point;
                        double b0 = g.Pairs[0].Bulge;
                        OverlapPoint p1 = g.Pairs[1].Point;
                        double cx;
                        double cy;
                        double r;
                        double sweep;
                        if (!ArcCircleParams(p0, p1, b0, out cx, out cy, out r, out sweep))
                        {
                            continue;
                        }
                        double a0 = PyMod(Math.Atan2(p0.Y - cy, p0.X - cx), twoPi);
                        if (sweep < 0.0)
                        {
                            a0 = PyMod(a0 + sweep, twoPi);
                            sweep = -sweep;
                        }
                        CircItem item = new CircItem();
                        item.Cx = cx;
                        item.Cy = cy;
                        item.R = r;
                        item.A0 = a0;
                        item.Sweep = sweep;
                        item.Prio = 0;
                        item.Handle = h;
                        item.Rec = rec;
                        standaloneArcs.Add(item);
                        CircleBucketKey keyC = new CircleBucketKey(
                            FloorToLong(cx / radCell),
                            FloorToLong(cy / radCell),
                            FloorToLong(r / radCell));
                        List<CircItem> cb;
                        if (!circBuckets.TryGetValue(keyC, out cb))
                        {
                            cb = new List<CircItem>();
                            circBuckets[keyC] = cb;
                        }
                        cb.Add(item);
                    }
                    else if (string.Equals(kind, "POLY", StringComparison.Ordinal))
                    {
                        List<OverlapVertexPair> pairs = g.Pairs;
                        int m = pairs.Count;
                        int segCnt = g.Closed ? m : m - 1;
                        for (int i = 0; i < segCnt; i++)
                        {
                            OverlapPoint p0 = pairs[i].Point;
                            double b0 = pairs[i].Bulge;
                            if (Math.Abs(b0) <= BULGE_TOLERANCE)
                            {
                                continue;
                            }
                            OverlapPoint p1 = pairs[(i + 1) % m].Point;
                            double cx;
                            double cy;
                            double r;
                            double sweep;
                            if (!ArcCircleParams(p0, p1, b0, out cx, out cy, out r, out sweep))
                            {
                                continue;
                            }
                            double a0 = PyMod(Math.Atan2(p0.Y - cy, p0.X - cx), twoPi);
                            if (sweep < 0.0)
                            {
                                a0 = PyMod(a0 + sweep, twoPi);
                                sweep = -sweep;
                            }
                            CircItem item = new CircItem();
                            item.Cx = cx;
                            item.Cy = cy;
                            item.R = r;
                            item.A0 = a0;
                            item.Sweep = sweep;
                            item.Prio = 1;
                            item.Handle = h;
                            item.Rec = rec;
                            CircleBucketKey keyC = new CircleBucketKey(
                                FloorToLong(cx / radCell),
                                FloorToLong(cy / radCell),
                                FloorToLong(r / radCell));
                            List<CircItem> cb;
                            if (!circBuckets.TryGetValue(keyC, out cb))
                            {
                                cb = new List<CircItem>();
                                circBuckets[keyC] = cb;
                            }
                            cb.Add(item);
                        }
                    }
                }

                foreach (List<CircItem> bucket in circBuckets.Values)
                {
                    bucket.Sort(delegate(CircItem a, CircItem b) { return (a.Cx - a.R).CompareTo(b.Cx - b.R); });
                }

                if (standaloneArcs.Count > 0)
                {
                    for (int ai = 0; ai < standaloneArcs.Count; ai++)
                    {
                        CircItem arc = standaloneArcs[ai];
                        double cx = arc.Cx;
                        double cy = arc.Cy;
                        double r = arc.R;
                        double a0 = arc.A0;
                        double sweep = arc.Sweep;
                        string h = arc.Handle;
                        double angTol = Math.Min(1.0e-3, (tol * 2.0) / Math.Max(r, 1.0e-6));
                        long bx = FloorToLong(cx / radCell);
                        long by = FloorToLong(cy / radCell);
                        long br = FloorToLong(r / radCell);
                        List<Interval> intervals = new List<Interval>();
                        double sweepHi = cx - r + 4.0 * tol;
                        for (long dx = -1; dx <= 1; dx++)
                        {
                            for (long dy = -1; dy <= 1; dy++)
                            {
                                for (long dr = -1; dr <= 1; dr++)
                                {
                                    List<CircItem> cands;
                                    if (!circBuckets.TryGetValue(new CircleBucketKey(bx + dx, by + dy, br + dr), out cands))
                                    {
                                        continue;
                                    }
                                    for (int ci = 0; ci < cands.Count; ci++)
                                    {
                                        CircItem cand = cands[ci];
                                        if (cand.Cx - cand.R > sweepHi)
                                        {
                                            break;
                                        }
                                        if (string.Equals(cand.Handle, h, StringComparison.Ordinal))
                                        {
                                            continue;
                                        }
                                        if (cand.Prio == 0 && cand.Sweep <= sweep + angTol)
                                        {
                                            continue;
                                        }
                                        if (Math.Abs(cand.Cx - cx) > tol * 2.0
                                            || Math.Abs(cand.Cy - cy) > tol * 2.0
                                            || Math.Abs(cand.R - r) > tol * 2.0)
                                        {
                                            continue;
                                        }
                                        if (cand.Sweep >= twoPi - angTol)
                                        {
                                            intervals.Add(new Interval(0.0, twoPi * 2.0));
                                            continue;
                                        }
                                        double relS = PyMod(cand.A0 - a0, twoPi);
                                        intervals.Add(new Interval(relS, relS + cand.Sweep));
                                        intervals.Add(new Interval(relS - twoPi, relS - twoPi + cand.Sweep));
                                    }
                                }
                            }
                        }
                        if (intervals.Count > 0)
                        {
                            List<Interval> merged = MergeIntervals(intervals, angTol);
                            if (IntervalCovered(merged, 0.0, sweep, angTol))
                            {
                                subsumed.Add(new SubsumedEntry(
                                    h,
                                    arc.Rec,
                                    "\u88ab\u540c\u8272\u540c\u5c42\u5706\u6216\u5706\u5f27\u8f6e\u5ed3\u5b8c\u5168\u8986\u76d6"));
                            }
                        }
                    }
                }
            }
            return subsumed;
        }

        // V2 Source: src/overlap_cleanup_core.py:938-951 (_geom_size_bucket)
        private static long GeomSizeBucket(GeomRecord geom)
        {
            double size;
            string kind = geom.Kind;
            if (string.Equals(kind, "CIRC", StringComparison.Ordinal))
            {
                size = geom.Diam;
            }
            else if (string.Equals(kind, "SEG", StringComparison.Ordinal))
            {
                size = Hypot(geom.SegP1.X - geom.SegP0.X, geom.SegP1.Y - geom.SegP0.Y);
            }
            else if (string.Equals(kind, "ARC", StringComparison.Ordinal))
            {
                OverlapPoint p0 = geom.Pairs[0].Point;
                OverlapPoint p1 = geom.Pairs[1].Point;
                size = Hypot(p1.X - p0.X, p1.Y - p0.Y);
            }
            else
            {
                if (geom.HasBbox)
                {
                    size = (geom.MaxX - geom.MinX) + (geom.MaxY - geom.MinY);
                }
                else
                {
                    size = geom.HasPerim ? geom.Perim : 0.0;
                }
            }
            return FloorToLong(size / COARSE_CELL);
        }

        private static void InsertSweepSorted(List<SweepEntry> list, SweepEntry entry)
        {
            int lo = 0;
            int hi = list.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                SweepEntry m = list[mid];
                int cmp = m.MinX.CompareTo(entry.MinX);
                if (cmp == 0)
                {
                    cmp = m.GroupIndex.CompareTo(entry.GroupIndex);
                }
                if (cmp <= 0)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            list.Insert(lo, entry);
        }

        private static int ExtractColor(OverlapEntity entity)
        {
            if (entity.HasEff)
            {
                return entity.Eff.HasValue ? entity.Eff.Value : 7;
            }
            if (entity.HasColor)
            {
                if (!entity.Color.HasValue || entity.Color.Value == 0)
                {
                    return 7;
                }
                return entity.Color.Value;
            }
            if (entity.Color.HasValue && entity.Color.Value != 0)
            {
                return entity.Color.Value;
            }
            return 7;
        }

        // V2 Source: src/overlap_cleanup_core.py:954-1097 (build_plan)
        // Redline default: remove_subsumed = false
        public static OverlapPlan BuildPlan(IList<OverlapEntity> entities)
        {
            return BuildPlan(entities, null, false, null);
        }

        public static OverlapPlan BuildPlan(IList<OverlapEntity> entities, string cleanLayer)
        {
            return BuildPlan(entities, cleanLayer, false, null);
        }

        public static OverlapPlan BuildPlan(IList<OverlapEntity> entities, string cleanLayer, bool removeSubsumed)
        {
            return BuildPlan(entities, cleanLayer, removeSubsumed, null);
        }

        public static OverlapPlan BuildPlan(
            IList<OverlapEntity> entities,
            string cleanLayer,
            bool removeSubsumed,
            OverlapCancelCheck cancelCheck)
        {
            string skipLayer = (cleanLayer ?? "").Trim().ToLowerInvariant();
            Dictionary<BucketKey, List<SweepEntry>> buckets = new Dictionary<BucketKey, List<SweepEntry>>();
            List<GroupRecord> groupRecords = new List<GroupRecord>();
            List<OverlapSkippedItem> skipped = new List<OverlapSkippedItem>();
            int scannedCount = 0;

            if (entities != null)
            {
                for (int idx = 0; idx < entities.Count; idx++)
                {
                    if ((idx & 255) == 0 && cancelCheck != null)
                    {
                        cancelCheck("\u5220\u9664\u91cd\u53e0\u8ba1\u7b97\u5df2\u4e2d\u65ad");
                    }
                    OverlapEntity entity = entities[idx];
                    if (IsBlockEntity(entity))
                    {
                        continue;
                    }
                    string handle = NormalizeHandle(entity.Handle);
                    if (handle.Length == 0)
                    {
                        continue;
                    }
                    string layer = (entity.Layer ?? "").Trim();
                    if (skipLayer.Length > 0 && string.Equals(layer.ToLowerInvariant(), skipLayer, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    scannedCount++;
                    string kind = (entity.Type ?? "").Trim().ToUpperInvariant();
                    if (!IsSupportedType(kind))
                    {
                        skipped.Add(new OverlapSkippedItem(handle, "\u4e0d\u652f\u6301\u7684\u56fe\u5143\u7c7b\u578b"));
                        continue;
                    }
                    GeomRecord geom = BuildGeomRecord(entity);
                    if (geom == null)
                    {
                        skipped.Add(new OverlapSkippedItem(handle, "\u51e0\u4f55\u65e0\u6548\u6216\u9000\u5316"));
                        continue;
                    }
                    int color = ExtractColor(entity);
                    int tc = ExtractTrueColor(entity);
                    long gx = FloorToLong(geom.AnchorX / COARSE_CELL);
                    long gy = FloorToLong(geom.AnchorY / COARSE_CELL);
                    long gs = GeomSizeBucket(geom);
                    string layerUpper = layer.ToUpperInvariant();
                    int closedFlag = geom.Closed ? 1 : 0;
                    double sweepMinX;
                    double sweepMaxX;
                    GeomSweepBounds(geom, out sweepMinX, out sweepMaxX);

                    int matchedGroup = -1;
                    double sweepHi = sweepMaxX + TOLERANCE;
                    for (long ds = -1; ds <= 1 && matchedGroup < 0; ds++)
                    {
                        for (long dx = -1; dx <= 1 && matchedGroup < 0; dx++)
                        {
                            for (long dy = -1; dy <= 1; dy++)
                            {
                                BucketKey probe = new BucketKey(
                                    geom.Kind, layerUpper, color, tc, closedFlag, geom.N,
                                    gs + ds, gx + dx, gy + dy);
                                List<SweepEntry> cands;
                                if (!buckets.TryGetValue(probe, out cands))
                                {
                                    continue;
                                }
                                for (int ci = 0; ci < cands.Count; ci++)
                                {
                                    SweepEntry cand = cands[ci];
                                    if (cand.MinX > sweepHi)
                                    {
                                        break;
                                    }
                                    if (GeomsEqual(groupRecords[cand.GroupIndex].Geom, geom, TOLERANCE, BULGE_TOLERANCE))
                                    {
                                        matchedGroup = cand.GroupIndex;
                                        break;
                                    }
                                }
                                if (matchedGroup >= 0)
                                {
                                    break;
                                }
                            }
                        }
                    }

                    if (matchedGroup < 0)
                    {
                        int gidx = groupRecords.Count;
                        GroupRecord rec = new GroupRecord();
                        rec.Signature = new OverlapSignature(geom.Kind, layerUpper, color, tc, closedFlag, geom.N);
                        rec.Type = kind;
                        rec.Layer = layer;
                        rec.Color = color;
                        rec.TrueColor = tc;
                        rec.Geom = geom;
                        rec.Handles = new List<string>();
                        rec.Handles.Add(handle);
                        rec.HandleTypes = new Dictionary<string, string>(StringComparer.Ordinal);
                        rec.HandleTypes[handle] = kind;
                        groupRecords.Add(rec);
                        BucketKey bkey = new BucketKey(
                            geom.Kind, layerUpper, color, tc, closedFlag, geom.N,
                            gs, gx, gy);
                        List<SweepEntry> bucketList;
                        if (!buckets.TryGetValue(bkey, out bucketList))
                        {
                            bucketList = new List<SweepEntry>();
                            buckets[bkey] = bucketList;
                        }
                        InsertSweepSorted(bucketList, new SweepEntry(sweepMinX, gidx));
                    }
                    else
                    {
                        groupRecords[matchedGroup].Handles.Add(handle);
                        groupRecords[matchedGroup].HandleTypes[handle] = kind;
                    }
                }
            }

            List<OverlapPlanItem> items = new List<OverlapPlanItem>();
            List<string> deleteHandles = new List<string>();
            List<GroupRecord> keptRecords = new List<GroupRecord>();

            for (int gi = 0; gi < groupRecords.Count; gi++)
            {
                GroupRecord rec = groupRecords[gi];
                Dictionary<string, bool> uniqueMap = new Dictionary<string, bool>(StringComparer.Ordinal);
                List<string> unique = new List<string>();
                for (int hi = 0; hi < rec.Handles.Count; hi++)
                {
                    string h = rec.Handles[hi];
                    if (!uniqueMap.ContainsKey(h))
                    {
                        uniqueMap[h] = true;
                        unique.Add(h);
                    }
                }
                unique.Sort(CompareHandleOrder);
                string keep = unique[0];
                string keepType;
                if (!rec.HandleTypes.TryGetValue(keep, out keepType))
                {
                    keepType = rec.Type;
                }
                rec.Keep = keep;
                rec.Type = keepType;
                keptRecords.Add(rec);
                if (unique.Count < 2)
                {
                    continue;
                }
                List<string> remove = unique.GetRange(1, unique.Count - 1);
                deleteHandles.AddRange(remove);
                OverlapPlanItem item = new OverlapPlanItem();
                item.Signature = rec.Signature;
                item.Type = keepType;
                item.Layer = rec.Layer;
                item.Color = rec.Color;
                item.TrueColor = rec.TrueColor;
                item.Keep = keep;
                item.Delete = remove;
                item.Count = unique.Count;
                item.Subsumed = false;
                item.Reason = "";
                items.Add(item);
            }

            int subsumedCount = 0;
            if (removeSubsumed && keptRecords.Count >= 2)
            {
                Dictionary<string, bool> deleteSet = new Dictionary<string, bool>(StringComparer.Ordinal);
                for (int i = 0; i < deleteHandles.Count; i++)
                {
                    deleteSet[deleteHandles[i]] = true;
                }
                List<SubsumedEntry> subsumedList = FindSubsumedHandles(keptRecords, 1.0e-4);
                for (int i = 0; i < subsumedList.Count; i++)
                {
                    SubsumedEntry se = subsumedList[i];
                    if (deleteSet.ContainsKey(se.Handle))
                    {
                        continue;
                    }
                    deleteSet[se.Handle] = true;
                    deleteHandles.Add(se.Handle);
                    subsumedCount++;
                    OverlapPlanItem item = new OverlapPlanItem();
                    item.Signature = se.Rec.Signature;
                    item.Type = se.Rec.Type;
                    item.Layer = se.Rec.Layer;
                    item.Color = se.Rec.Color;
                    item.TrueColor = se.Rec.TrueColor;
                    item.Keep = "(\u88ab\u8986\u76d6)";
                    item.Delete = new List<string>(new string[] { se.Handle });
                    item.Count = 1;
                    item.Subsumed = true;
                    item.Reason = se.Reason;
                    items.Add(item);
                }
            }

            Dictionary<OverlapPlanItem, int> itemOrder =
                new Dictionary<OverlapPlanItem, int>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                itemOrder[items[i]] = i;
            }
            items.Sort(delegate(OverlapPlanItem a, OverlapPlanItem b)
            {
                int c = string.CompareOrdinal(a.Type, b.Type);
                if (c != 0)
                {
                    return c;
                }
                c = string.CompareOrdinal(a.Layer, b.Layer);
                if (c != 0)
                {
                    return c;
                }
                string ka = NormalizeHandle(a.Keep).Length > 0 ? HandleOrderKey(a.Keep) : "0";
                string kb = NormalizeHandle(b.Keep).Length > 0 ? HandleOrderKey(b.Keep) : "0";
                if (ka.Length != kb.Length)
                {
                    return ka.Length < kb.Length ? -1 : 1;
                }
                c = string.CompareOrdinal(ka, kb);
                if (c != 0)
                {
                    return c;
                }
                return itemOrder[a].CompareTo(itemOrder[b]);
            });
            deleteHandles.Sort(CompareHandleOrder);

            OverlapPlan plan = new OverlapPlan();
            plan.Items = items;
            plan.DeleteHandles = deleteHandles;
            plan.GroupCount = items.Count;
            plan.DeleteCount = deleteHandles.Count;
            plan.SubsumedCount = subsumedCount;
            plan.ScannedCount = scannedCount;
            plan.Skipped = skipped;
            plan.Problems = new List<string>();
            return plan;
        }

        // V2 Source: src/overlap_cleanup_core.py:1100-1114 (validate_plan)
        public static List<string> ValidatePlan(OverlapPlan plan)
        {
            List<string> problems = new List<string>();
            if (plan == null)
            {
                return problems;
            }
            if (plan.Problems != null)
            {
                problems.AddRange(plan.Problems);
            }
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (plan.DeleteHandles != null)
            {
                for (int i = 0; i < plan.DeleteHandles.Count; i++)
                {
                    string handle = plan.DeleteHandles[i];
                    if (seen.ContainsKey(handle))
                    {
                        problems.Add("\u5f85\u5220\u9664\u53e5\u67c4\u91cd\u590d\uff1a" + handle);
                    }
                    seen[handle] = true;
                    if (NormalizeHandle(handle).Length == 0)
                    {
                        problems.Add("\u975e\u6cd5\u7684\u5f85\u5220\u9664\u53e5\u67c4\uff08\u53ef\u80fd\u4e3a\u5757\u5185\u56fe\u5143\uff09\uff1a" + handle);
                    }
                }
            }
            if (plan.Items != null)
            {
                for (int i = 0; i < plan.Items.Count; i++)
                {
                    OverlapPlanItem item = plan.Items[i];
                    if (item == null || item.Delete == null)
                    {
                        continue;
                    }
                    for (int di = 0; di < item.Delete.Count; di++)
                    {
                        if (string.Equals(item.Delete[di], item.Keep, StringComparison.Ordinal))
                        {
                            problems.Add("\u4fdd\u7559\u53e5\u67c4\u540c\u65f6\u51fa\u73b0\u5728\u5220\u9664\u5217\u8868\uff1a" + item.Keep);
                            break;
                        }
                    }
                }
            }
            plan.Problems = problems;
            return problems;
        }
    }
}
