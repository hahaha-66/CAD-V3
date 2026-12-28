using System;
using System.Collections.Generic;

namespace PureCS.Core.Layout
{
    public static partial class PlacementAndDilation
    {

        // V2 Source: src/core/layout/placement_and_dilation.py:847-1047 (_mark_board)
        public static List<BandChange> _mark_board(
            BoardState board,
            LayoutPiece piece,
            double x,
            int baseBand)
        {
            PieceProfile profile = piece.Profile;
            List<double?> left = profile.Left;
            List<double?> right = profile.Right;
            bool hasMulti =
                profile.HasMulti &&
                profile.Spans != null &&
                profile.Spans.Count > 0;
            List<double> occupancy = board.Occupancy;
            List<double> frontier = board.Frontier;
            List<List<Span2D>> forbidden = board.Forbidden;
            IList<KernelBand> kernel = board.Kernel ??
                new List<KernelBand>();
            int count = left.Count;
            int occLen = occupancy.Count;
            int endIdx = Math.Min(count, occLen - baseBand);
            if (endIdx <= 0)
            {
                return new List<BandChange>();
            }
            List<BandChange> changed =
                (forbidden == null || endIdx != count)
                    ? new List<BandChange>()
                    : null;
            bool changedAny = false;
            int minBand = occLen;
            int maxBand = -1;
            for (int index = 0; index < endIdx; index++)
            {
                if (!left[index].HasValue)
                {
                    continue;
                }
                int band = baseBand + index;
                double segRight = x + right[index].Value;
                if (segRight > occupancy[band])
                {
                    occupancy[band] = segRight;
                    changedAny = true;
                    if (changed != null)
                    {
                        changed.Add(new BandChange(
                            band, segRight));
                    }
                }
                if (band < minBand)
                {
                    minBand = band;
                }
                if (band > maxBand)
                {
                    maxBand = band;
                }
            }

            int? dirtyLo = null;
            int? dirtyHi = null;
            List<int> dirtyRows = new List<int>();
            int? localMinIdx = null;
            List<double?> frontierRight = null;
            List<List<Span2D>> localSpans = null;
            List<double?> localLo = null;
            List<double?> localHi = null;
            int localCount = 0;
            if (forbidden != null && minBand <= maxBand)
            {
                double boardStep = board.Step.HasValue
                    ? board.Step.Value
                    : profile.Step;
                if (hasMulti)
                {
                    DilationResult dilation =
                        _profile_dilation_cache(
                            profile, kernel, boardStep, true);
                    localMinIdx = dilation.LocalMinIdx;
                    localSpans = dilation.LocalSpans;
                    frontierRight = dilation.LocalRightMax;
                    localCount = localSpans.Count;
                }
                else
                {
                    DilationResult dilation =
                        _profile_dilation_cache(
                            profile, kernel, boardStep, false);
                    localMinIdx = dilation.LocalMinIdx;
                    localLo = dilation.LocalLo;
                    localHi = dilation.LocalHi;
                    frontierRight = dilation.LocalHi;
                    localCount = localLo.Count;
                }
                int tLo = Math.Max(
                    0, baseBand + localMinIdx.Value);
                int tHi = Math.Min(
                    occLen - 1,
                    baseBand + localMinIdx.Value + localCount - 1);
                Dictionary<int, bool> stepBandSet =
                    board.StepBandSet;
                bool stepBandAdded = false;
                if (tLo <= tHi)
                {
                    dirtyLo = tLo;
                    dirtyHi = tHi;
                    if (stepBandSet != null)
                    {
                        if (!stepBandSet.ContainsKey(tLo))
                        {
                            stepBandSet[tLo] = true;
                            stepBandAdded = true;
                        }
                        int afterHi = tHi + 1;
                        if (afterHi < occLen &&
                            !stepBandSet.ContainsKey(afterHi))
                        {
                            stepBandSet[afterHi] = true;
                            stepBandAdded = true;
                        }
                        List<int> stepEdges = profile.StepEdges;
                        if (stepEdges != null)
                        {
                            for (int edgeIndex = 0;
                                 edgeIndex < stepEdges.Count;
                                 edgeIndex++)
                            {
                                int sbIdx =
                                    baseBand + stepEdges[edgeIndex];
                                if (sbIdx >= 0 && sbIdx < occLen &&
                                    !stepBandSet.ContainsKey(sbIdx))
                                {
                                    stepBandSet[sbIdx] = true;
                                    stepBandAdded = true;
                                }
                            }
                        }
                    }
                }
                if (hasMulti)
                {
                    if (stepBandSet != null && localCount > 1)
                    {
                        int prevLen = localSpans[0].Count;
                        int origin =
                            baseBand + localMinIdx.Value;
                        for (int pos = 1; pos < localCount; pos++)
                        {
                            int curLen = localSpans[pos].Count;
                            if (curLen != prevLen)
                            {
                                int sbIdx = origin + pos;
                                if (sbIdx >= 0 && sbIdx < occLen &&
                                    !stepBandSet.ContainsKey(sbIdx))
                                {
                                    stepBandSet[sbIdx] = true;
                                    stepBandAdded = true;
                                }
                                prevLen = curLen;
                            }
                        }
                    }
                    for (int target = tLo; target <= tHi; target++)
                    {
                        List<Span2D> localRow = localSpans[
                            target - baseBand - localMinIdx.Value];
                        if (localRow == null || localRow.Count == 0)
                        {
                            continue;
                        }
                        List<Span2D> row = forbidden[target];
                        if (localRow.Count == 1)
                        {
                            double low = localRow[0].Start;
                            double high = localRow[0].End;
                            double start = low + x;
                            double end = high + x;
                            if (row.Count == 0)
                            {
                                row.Add(new Span2D(start, end));
                                dirtyRows.Add(target);
                            }
                            else
                            {
                                Span2D lastSpan =
                                    row[row.Count - 1];
                                if (start > lastSpan.End +
                                    ProfileAndFrontier.EPS)
                                {
                                    row.Add(new Span2D(start, end));
                                    dirtyRows.Add(target);
                                }
                                else if (start >= lastSpan.Start)
                                {
                                    if (end > lastSpan.End)
                                    {
                                        row[row.Count - 1] =
                                            new Span2D(
                                                lastSpan.Start, end);
                                        dirtyRows.Add(target);
                                    }
                                }
                                else if (
                                    ProfileAndFrontier._add_forbidden_interval(
                                        row, start, end))
                                {
                                    dirtyRows.Add(target);
                                }
                            }
                            continue;
                        }
                        List<Span2D> shifted =
                            new List<Span2D>();
                        for (int segIndex = 0;
                             segIndex < localRow.Count;
                             segIndex++)
                        {
                            shifted.Add(new Span2D(
                                localRow[segIndex].Start + x,
                                localRow[segIndex].End + x));
                        }
                        if (row.Count == 0)
                        {
                            for (int segIndex = 0;
                                 segIndex < shifted.Count;
                                 segIndex++)
                            {
                                row.Add(shifted[segIndex]);
                            }
                            dirtyRows.Add(target);
                            continue;
                        }
                        List<Span2D> batch = new List<Span2D>();
                        for (int segIndex = 0;
                             segIndex < shifted.Count;
                             segIndex++)
                        {
                            batch.Add(shifted[segIndex]);
                        }
                        for (int segIndex = 0;
                             segIndex < row.Count;
                             segIndex++)
                        {
                            batch.Add(row[segIndex]);
                        }
                        batch.Sort(CompareSpans);
                        List<Span2D> merged = new List<Span2D>();
                        double cs = batch[0].Start;
                        double ce = batch[0].End;
                        for (int index = 1;
                             index < batch.Count;
                             index++)
                        {
                            double segStart = batch[index].Start;
                            double segEnd = batch[index].End;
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
                        bool same = row.Count == merged.Count;
                        if (same)
                        {
                            for (int index = 0;
                                 index < row.Count;
                                 index++)
                            {
                                if (!row[index].Equals(merged[index]))
                                {
                                    same = false;
                                    break;
                                }
                            }
                        }
                        if (!same)
                        {
                            row.Clear();
                            for (int index = 0;
                                 index < merged.Count;
                                 index++)
                            {
                                row.Add(merged[index]);
                            }
                            dirtyRows.Add(target);
                        }
                    }
                }
                else
                {
                    for (int target = tLo; target <= tHi; target++)
                    {
                        int pos =
                            target - baseBand - localMinIdx.Value;
                        if (localLo[pos].HasValue)
                        {
                            List<Span2D> row = forbidden[target];
                            double start = localLo[pos].Value + x;
                            double end = localHi[pos].Value + x;
                            if (row.Count == 0)
                            {
                                row.Add(new Span2D(start, end));
                                dirtyRows.Add(target);
                            }
                            else
                            {
                                Span2D lastSpan =
                                    row[row.Count - 1];
                                if (start > lastSpan.End +
                                    ProfileAndFrontier.EPS)
                                {
                                    row.Add(new Span2D(start, end));
                                    dirtyRows.Add(target);
                                }
                                else if (start >= lastSpan.Start)
                                {
                                    if (end > lastSpan.End)
                                    {
                                        row[row.Count - 1] =
                                            new Span2D(
                                                lastSpan.Start, end);
                                        dirtyRows.Add(target);
                                    }
                                }
                                else if (
                                    ProfileAndFrontier._add_forbidden_interval(
                                        row, start, end))
                                {
                                    dirtyRows.Add(target);
                                }
                            }
                        }
                    }
                }
                if (stepBandAdded)
                {
                    board.StepBands = null;
                }
            }

            int? minFrontierBand = board.MinFrontierBand;
            bool minFrontierDirty = !minFrontierBand.HasValue;
            if (changedAny)
            {
                int fLen = frontier.Count;
                if (endIdx == count &&
                    forbidden != null &&
                    frontierRight != null)
                {
                    int offset =
                        baseBand + localMinIdx.Value;
                    int p0 = offset < 0 ? -offset : 0;
                    int p1 = frontierRight.Count;
                    if (offset + p1 > fLen)
                    {
                        p1 = fLen - offset;
                    }
                    for (int pos = p0; pos < p1; pos++)
                    {
                        double? rh = frontierRight[pos];
                        if (rh.HasValue)
                        {
                            int target = offset + pos;
                            double candidate = rh.Value + x;
                            if (candidate > frontier[target])
                            {
                                frontier[target] = candidate;
                                if (minFrontierBand.HasValue &&
                                    target ==
                                    minFrontierBand.Value)
                                {
                                    minFrontierDirty = true;
                                }
                            }
                        }
                    }
                }
                else if (changed != null)
                {
                    for (int kernelIndex = 0;
                         kernelIndex < kernel.Count;
                         kernelIndex++)
                    {
                        int offset = kernel[kernelIndex].Offset;
                        double required =
                            kernel[kernelIndex].Required;
                        for (int changeIndex = 0;
                             changeIndex < changed.Count;
                             changeIndex++)
                        {
                            int band = changed[changeIndex].Band;
                            double value = changed[changeIndex].Right;
                            int target = band - offset;
                            if (target >= 0 && target < fLen)
                            {
                                double candidate =
                                    value + required;
                                if (candidate > frontier[target])
                                {
                                    frontier[target] = candidate;
                                    if (minFrontierBand.HasValue &&
                                        target ==
                                        minFrontierBand.Value)
                                    {
                                        minFrontierDirty = true;
                                    }
                                }
                            }
                        }
                    }
                }
                if (minFrontierDirty)
                {
                    double minValue = frontier[0];
                    int minIndex = 0;
                    for (int index = 1;
                         index < frontier.Count;
                         index++)
                    {
                        if (frontier[index] < minValue)
                        {
                            minValue = frontier[index];
                            minIndex = index;
                        }
                    }
                    board.MinFrontier = minValue;
                    board.MinFrontierBand = minIndex;
                }
            }

            if (profile.IsNonrect || hasMulti)
            {
                board.HasNonrect = true;
            }
            double usedRight = x + piece.Width;
            if (usedRight > (board.LiveUsedWidth ?? 0.0))
            {
                board.LiveUsedWidth = usedRight;
            }
            ProfileAndFrontier._update_board_free_stats(
                board, dirtyLo, dirtyHi, dirtyRows);
            board.StateVersion = (board.StateVersion ?? 0) + 1;
            board.MinLegalCache = new MinLegalCache();
            return changed;
        }
    }
}
