using System;
using System.Collections.Generic;

namespace PureCS.Core.Layout
{
    public static partial class PlacementAndDilation
    {
        private sealed class RankedSpot : IComparable<RankedSpot>
        {
            public double Need;
            public int Base;

            // V2 Source: src/core/layout/placement_and_dilation.py:36-296 (_place_on_board ranked candidates)
            public RankedSpot(double need, int baseBand)
            {
                Need = need;
                Base = baseBand;
            }

            // V2 Source: src/core/layout/placement_and_dilation.py:36-296 (_place_on_board candidate ordering)
            public int CompareTo(RankedSpot other)
            {
                int compare = Need.CompareTo(other.Need);
                if (compare != 0)
                {
                    return compare;
                }
                return Base.CompareTo(other.Base);
            }
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:364-392 (probe slice[::8])
        private static List<T> SliceEvery8<T>(IList<T> source)
        {
            List<T> result = new List<T>();
            if (source == null)
            {
                return result;
            }
            for (int index = 0; index < source.Count; index += 8)
            {
                result.Add(source[index]);
            }
            return result;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:364-392 (probe min-legal rows[::8])
        private static MinLegalRows SliceEvery8MinLegalRows(
            MinLegalRows source)
        {
            List<int> indices = new List<int>();
            List<double> widths = new List<double>();
            List<bool> singles = new List<bool>();
            List<double> los = new List<double>();
            List<double> his = new List<double>();
            List<List<Span2D>> rows = new List<List<Span2D>>();
            if (source != null)
            {
                for (int index = 0; index < source.Count; index += 8)
                {
                    indices.Add(source.Indices[index]);
                    widths.Add(source.Widths[index]);
                    singles.Add(source.Singles[index]);
                    los.Add(source.Los[index]);
                    his.Add(source.His[index]);
                    rows.Add(source.Rows[index]);
                }
            }
            return new MinLegalRows(
                indices, widths, singles, los, his, rows);
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:99-103 (probe tail equality)
        private static bool SameBandLeft(BandLeft first, BandLeft second)
        {
            return first.Index == second.Index && first.Left == second.Left;
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:128-130 (probe full tail equality)
        private static bool SameBandFull(BandFull first, BandFull second)
        {
            return first.Index == second.Index &&
                first.Left == second.Left &&
                first.Right == second.Right;
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:793-804 (span interval sort)
        private static int CompareSpans(Span2D first, Span2D second)
        {
            int compare = first.Start.CompareTo(second.Start);
            if (compare != 0)
            {
                return compare;
            }
            return first.End.CompareTo(second.End);
        }

        private static void MergeSpansInPlace(List<Span2D> spans)
        {
            int count = spans.Count;
            if (count <= 1)
            {
                return;
            }
            if (count == 2)
            {
                Span2D first = spans[0];
                Span2D second = spans[1];
                if (first.Start > second.Start ||
                    (first.Start == second.Start &&
                     first.End > second.End))
                {
                    spans[0] = second;
                    spans[1] = first;
                }
            }
            else
            {
                spans.Sort(CompareSpans);
            }
            double eps = ProfileAndFrontier.EPS;
            int write = 0;
            double currentLo = spans[0].Start;
            double currentHi = spans[0].End;
            for (int index = 1; index < count; index++)
            {
                double segLo = spans[index].Start;
                double segHi = spans[index].End;
                if (segLo <= currentHi + eps)
                {
                    if (segHi > currentHi)
                    {
                        currentHi = segHi;
                    }
                }
                else
                {
                    spans[write++] = new Span2D(currentLo, currentHi);
                    currentLo = segLo;
                    currentHi = segHi;
                }
            }
            spans[write++] = new Span2D(currentLo, currentHi);
            if (write < count)
            {
                spans.RemoveRange(write, count - write);
            }
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-853 (_min_legal_x_multi bridge)
        private static double CallMinLegalMulti(
            int baseBand,
            object rowsObject,
            IList<List<Span2D>> forbidden,
            double minX,
            double limit,
            IList<double> bandMaxFree,
            MinLegalCache cache,
            int stateVersion)
        {
            MinLegalCacheKey cacheKey = cache != null
                ? new MinLegalCacheKey(
                    rowsObject, baseBand, minX, limit, stateVersion)
                : null;
            MinLegalRows legalRows = rowsObject as MinLegalRows;
            if (legalRows != null)
            {
                return ProfileAndFrontier._min_legal_x_multi(
                    baseBand,
                    legalRows,
                    forbidden,
                    minX,
                    limit,
                    bandMaxFree,
                    cache,
                    cacheKey);
            }
            IList<BandMultiFast> fastRows =
                rowsObject as IList<BandMultiFast>;
            if (fastRows != null)
            {
                return ProfileAndFrontier._min_legal_x_multi(
                    baseBand,
                    fastRows,
                    forbidden,
                    minX,
                    limit,
                    bandMaxFree,
                    cache,
                    cacheKey);
            }
            IList<BandMulti> multiBands =
                rowsObject as IList<BandMulti>;
            if (multiBands != null)
            {
                return ProfileAndFrontier._min_legal_x_multi(
                    baseBand,
                    multiBands,
                    forbidden,
                    minX,
                    limit,
                    bandMaxFree,
                    cache,
                    cacheKey);
            }
            throw new ArgumentException("Unsupported bands_multi input");
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:36-294 (_place_on_board)
        public static PlacementSpot _place_on_board(
            BoardState board,
            LayoutPiece piece,
            LayoutOptions options,
            double minX)
        {
            return _place_on_board(board, piece, options, minX, false);
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:36-294 (_place_on_board)
        public static PlacementSpot _place_on_board(
            BoardState board,
            LayoutPiece piece,
            LayoutOptions options,
            double minX,
            bool enhancedSearch)
        {
            PieceProfile profile = piece.Profile;
            List<double?> left = profile.Left;
            int count = left.Count;
            double step = profile.Step;
            double width = piece.Width;
            double height = piece.Height;
            double innerW = options.InnerW;
            double innerH = options.InnerH;
            if (minX + width > innerW + ProfileAndFrontier.EPS)
            {
                return null;
            }
            int maxBase = (int)Math.Floor(
                (innerH - height + ProfileAndFrontier.EPS) / step);
            if (maxBase < 0)
            {
                return null;
            }
            List<double> frontier = board.Frontier;
            if (frontier == null)
            {
                List<KernelBand> kernel =
                    ProfileAndFrontier._gap_kernel(
                        ProfileAndFrontier._profile_clearance(
                            options.PieceGap,
                            options.ExtraSafetyMm),
                        step);
                board.Kernel = kernel;
                frontier = ProfileAndFrontier._build_frontier(
                    board.Occupancy, kernel);
                board.Frontier = frontier;
            }
            List<List<Span2D>> forbidden = board.Forbidden;
            bool useForbidden =
                forbidden != null &&
                ((board.HasPockets ?? true) || profile.HasMulti);
            if (useForbidden)
            {
                double? maxFreeSpan = board.MaxFreeSpan;
                if (maxFreeSpan.HasValue)
                {
                    double? pieceThick = profile.MaxBandThickness;
                    if (pieceThick.HasValue &&
                        pieceThick.Value > maxFreeSpan.Value +
                        ProfileAndFrontier.EPS)
                    {
                        return null;
                    }
                }
                double? freeArea = board.FreeArea;
                if (freeArea.HasValue)
                {
                    double? pieceArea = profile.ProfileArea;
                    if (pieceArea.HasValue &&
                        pieceArea.Value > freeArea.Value +
                        ProfileAndFrontier.EPS)
                    {
                        return null;
                    }
                }
            }
            else
            {
                double? minFrontier = board.MinFrontier;
                if (minFrontier.HasValue &&
                    minFrontier.Value + width >
                    innerW + ProfileAndFrontier.EPS)
                {
                    return null;
                }
            }

            List<BandLeft> bands = profile.Bands;
            if (bands == null)
            {
                bands = new List<BandLeft>();
                for (int index = 0; index < count; index++)
                {
                    if (left[index].HasValue)
                    {
                        bands.Add(new BandLeft(
                            index, left[index].Value));
                    }
                }
            }
            List<BandFull> bandsFullFb = null;
            if (bands.Count == 0)
            {
                int lastFb = Math.Max(
                    0,
                    Math.Min(
                        frontier.Count - 1,
                        (int)Math.Ceiling(height / step)));
                bands = new List<BandLeft>();
                bandsFullFb = new List<BandFull>();
                for (int idx = 0; idx <= lastFb; idx++)
                {
                    bands.Add(new BandLeft(idx, 0.0));
                    bandsFullFb.Add(new BandFull(idx, 0.0, width));
                }
            }
            double limit = innerW - width + ProfileAndFrontier.EPS;
            int lastBand = bands[bands.Count - 1].Index;
            List<BandLeft> probe = profile.ProbeBands;
            if (probe == null || probe.Count == 0)
            {
                probe = SliceEvery8(bands);
                if (probe.Count == 0 ||
                    !SameBandLeft(
                        probe[probe.Count - 1],
                        bands[bands.Count - 1]))
                {
                    probe.Add(bands[bands.Count - 1]);
                }
            }

            IList<double> bandMaxFree = useForbidden
                ? (IList<double>)board.BandMaxFree
                : null;
            MinLegalCache minLegalCache = board.MinLegalCache;
            if (minLegalCache == null)
            {
                minLegalCache = new MinLegalCache();
                board.MinLegalCache = minLegalCache;
            }
            int stateVersion = board.StateVersion ?? 0;
            bool useMulti =
                useForbidden &&
                profile.HasMulti &&
                profile.BandsMulti != null &&
                profile.BandsMulti.Count > 0;
            object bandsMulti = null;
            object probeMulti = null;
            List<BandFull> bandsFull = null;
            List<BandFull> probeFull = null;
            if (useMulti)
            {
                bandsMulti = profile.MinLegalRowsFull;
                probeMulti = profile.MinLegalRowsProbe;
                if (bandsMulti == null)
                {
                    if (profile.BandsMultiFast != null &&
                        profile.BandsMultiFast.Count > 0)
                    {
                        bandsMulti = profile.BandsMultiFast;
                    }
                    else
                    {
                        bandsMulti = profile.BandsMulti;
                    }
                }
                if (probeMulti == null)
                {
                    if (profile.ProbeMultiFast != null)
                    {
                        probeMulti = profile.ProbeMultiFast;
                    }
                    else
                    {
                        MinLegalRows fullRows =
                            bandsMulti as MinLegalRows;
                        if (fullRows != null)
                        {
                            probeMulti =
                                SliceEvery8MinLegalRows(fullRows);
                            profile.MinLegalRowsProbe =
                                (MinLegalRows)probeMulti;
                        }
                        else
                        {
                            List<BandMultiFast> fastRows =
                                bandsMulti as List<BandMultiFast>;
                            if (fastRows != null)
                            {
                                probeMulti =
                                    SliceEvery8(fastRows);
                                profile.ProbeMultiFast =
                                    (List<BandMultiFast>)probeMulti;
                            }
                            else
                            {
                                List<BandMulti> plainRows =
                                    bandsMulti as List<BandMulti>;
                                probeMulti =
                                    SliceEvery8(plainRows);
                                profile.ProbeMulti =
                                    (List<BandMulti>)probeMulti;
                            }
                        }
                    }
                }
            }
            else if (useForbidden)
            {
                List<double?> right = profile.Right;
                bandsFull = bandsFullFb != null
                    ? bandsFullFb
                    : profile.BandsFull;
                if (bandsFull == null || bandsFull.Count == 0)
                {
                    bandsFull = new List<BandFull>();
                    for (int index = 0; index < count; index++)
                    {
                        if (left[index].HasValue)
                        {
                            bandsFull.Add(new BandFull(
                                index,
                                left[index].Value,
                                right[index].Value));
                        }
                    }
                }
                probeFull = bandsFullFb == null
                    ? profile.ProbeFull
                    : null;
                if (probeFull == null || probeFull.Count == 0)
                {
                    probeFull = SliceEvery8(bandsFull);
                    if (probeFull.Count == 0 ||
                        !SameBandFull(
                            probeFull[probeFull.Count - 1],
                            bandsFull[bandsFull.Count - 1]))
                    {
                        probeFull.Add(bandsFull[bandsFull.Count - 1]);
                    }
                }
            }

            if (board.StepBands == null)
            {
                Dictionary<int, bool> stepBandSet =
                    board.StepBandSet;
                if (stepBandSet != null)
                {
                    List<int> sorted = new List<int>(stepBandSet.Keys);
                    sorted.Sort();
                    if (sorted.Count > 64)
                    {
                        int stride = Math.Max(
                            1, (sorted.Count + 63) / 64);
                        List<int> thinned = new List<int>();
                        int lastKept = -4;
                        for (int index = 0;
                             index < sorted.Count;
                             index += stride)
                        {
                            int val = sorted[index];
                            if (val - lastKept >= 3)
                            {
                                thinned.Add(val);
                                lastKept = val;
                            }
                        }
                        if (thinned.Count == 0 ||
                            thinned[thinned.Count - 1] !=
                            sorted[sorted.Count - 1])
                        {
                            thinned.Add(sorted[sorted.Count - 1]);
                        }
                        sorted = thinned;
                    }
                    board.StepBands = sorted;
                }
                else
                {
                    board.StepBands =
                        ProfileAndFrontier._extract_step_bands(
                            frontier,
                            useForbidden ? forbidden : null);
                }
            }
            List<int> candidates =
                ProfileAndFrontier._critical_base_candidates(
                    maxBase,
                    frontier,
                    lastBand,
                    useForbidden ? forbidden : null,
                    board.StepBands);
            List<RankedSpot> ranked = new List<RankedSpot>();
            for (int candidateIndex = 0;
                 candidateIndex < candidates.Count;
                 candidateIndex++)
            {
                int baseBand = candidates[candidateIndex];
                if (baseBand + lastBand >= frontier.Count)
                {
                    continue;
                }
                double need;
                if (useMulti)
                {
                    need = CallMinLegalMulti(
                        baseBand,
                        probeMulti,
                        forbidden,
                        minX,
                        limit,
                        bandMaxFree,
                        minLegalCache,
                        stateVersion);
                }
                else if (useForbidden)
                {
                    need = ProfileAndFrontier._min_legal_x(
                        baseBand,
                        probeFull,
                        forbidden,
                        minX,
                        limit,
                        bandMaxFree);
                }
                else
                {
                    need = minX;
                    for (int index = 0; index < probe.Count; index++)
                    {
                        BandLeft probeBand = probe[index];
                        double candidate =
                            frontier[baseBand + probeBand.Index] -
                            probeBand.Left;
                        if (candidate > need)
                        {
                            need = candidate;
                            if (need > limit)
                            {
                                break;
                            }
                        }
                    }
                }
                if (need <= limit)
                {
                    ranked.Add(new RankedSpot(need, baseBand));
                    if (need <= minX + ProfileAndFrontier.EPS)
                    {
                        double fullNeed;
                        if (useMulti)
                        {
                            fullNeed = CallMinLegalMulti(
                                baseBand,
                                bandsMulti,
                                forbidden,
                                need,
                                minX + ProfileAndFrontier.EPS,
                                bandMaxFree,
                                minLegalCache,
                                stateVersion);
                        }
                        else if (useForbidden)
                        {
                            fullNeed = ProfileAndFrontier._min_legal_x(
                                baseBand,
                                bandsFull,
                                forbidden,
                                need,
                                minX + ProfileAndFrontier.EPS,
                                bandMaxFree);
                        }
                        else
                        {
                            fullNeed = need;
                            for (int index = 0;
                                 index < bands.Count;
                                 index++)
                            {
                                BandLeft band = bands[index];
                                double candidate =
                                    frontier[baseBand + band.Index] -
                                    band.Left;
                                if (candidate > fullNeed)
                                {
                                    fullNeed = candidate;
                                    if (fullNeed >
                                        minX + ProfileAndFrontier.EPS)
                                    {
                                        break;
                                    }
                                }
                            }
                        }
                        if (fullNeed <=
                            minX + ProfileAndFrontier.EPS)
                        {
                            return new PlacementSpot(
                                fullNeed, baseBand);
                        }
                    }
                }
            }
            ranked.Sort();

            PlacementSpot best = null;
            for (int rankedIndex = 0;
                 rankedIndex < ranked.Count;
                 rankedIndex++)
            {
                RankedSpot lowerBound = ranked[rankedIndex];
                if (best != null &&
                    (lowerBound.Need >=
                        best.X - ProfileAndFrontier.EPS ||
                     best.X <= minX + ProfileAndFrontier.EPS))
                {
                    break;
                }
                double rowLimit = best != null
                    ? best.X - ProfileAndFrontier.EPS
                    : limit;
                double need;
                if (useMulti)
                {
                    need = CallMinLegalMulti(
                        lowerBound.Base,
                        bandsMulti,
                        forbidden,
                        lowerBound.Need,
                        rowLimit,
                        bandMaxFree,
                        minLegalCache,
                        stateVersion);
                }
                else if (useForbidden)
                {
                    need = ProfileAndFrontier._min_legal_x(
                        lowerBound.Base,
                        bandsFull,
                        forbidden,
                        lowerBound.Need,
                        rowLimit,
                        bandMaxFree);
                }
                else
                {
                    need = lowerBound.Need;
                    for (int index = 0; index < bands.Count; index++)
                    {
                        BandLeft band = bands[index];
                        double candidate =
                            frontier[lowerBound.Base + band.Index] -
                            band.Left;
                        if (candidate > need)
                        {
                            need = candidate;
                            if (need > rowLimit)
                            {
                                break;
                            }
                        }
                    }
                }
                if (need > rowLimit)
                {
                    continue;
                }
                best = new PlacementSpot(need, lowerBound.Base);
            }

            if (enhancedSearch && best != null && maxBase > 0 &&
                (best.X > minX + ProfileAndFrontier.EPS ||
                 profile.IsNonrect || profile.HasMulti ||
                 board.HasNonrect || (board.HasPockets ?? false)))
            {
                Dictionary<int, bool> triedBases = new Dictionary<int, bool>();
                for (int index = 0; index < candidates.Count; index++)
                {
                    triedBases[candidates[index]] = true;
                }
                List<int> seedBases = new List<int>();
                seedBases.Add(best.BaseBand);
                for (int ri = 0; ri < ranked.Count && seedBases.Count < 3; ri++)
                {
                    int rb = ranked[ri].Base;
                    if (rb != best.BaseBand && !seedBases.Contains(rb))
                    {
                        seedBases.Add(rb);
                    }
                }
                best = CompactLayoutHeuristics.RefineBestPlacement(
                    board, piece, options, minX, maxBase, seedBases, best, triedBases,
                    delegate(int rbase, double maxAllowedX, out double needX)
                    {
                        needX = 0.0;
                        if (rbase < 0 || rbase > maxBase || rbase + lastBand >= frontier.Count)
                        {
                            return false;
                        }
                        double rowLimit = maxAllowedX < limit ? maxAllowedX : limit;
                        if (rowLimit < minX) return false;
                        if (useMulti)
                        {
                            double pneed = CallMinLegalMulti(
                                rbase, probeMulti, forbidden, minX, rowLimit,
                                bandMaxFree, minLegalCache, stateVersion);
                            if (pneed > rowLimit) return false;
                            needX = CallMinLegalMulti(
                                rbase, bandsMulti, forbidden, pneed, rowLimit,
                                bandMaxFree, minLegalCache, stateVersion);
                        }
                        else if (useForbidden)
                        {
                            double pneed = ProfileAndFrontier._min_legal_x(
                                rbase, probeFull, forbidden, minX, rowLimit, bandMaxFree);
                            if (pneed > rowLimit) return false;
                            needX = ProfileAndFrontier._min_legal_x(
                                rbase, bandsFull, forbidden, pneed, rowLimit, bandMaxFree);
                        }
                        else
                        {
                            double pneed = minX;
                            for (int index = 0; index < probe.Count; index++)
                            {
                                BandLeft band = probe[index];
                                double candidate = frontier[rbase + band.Index] - band.Left;
                                if (candidate > pneed)
                                {
                                    pneed = candidate;
                                    if (pneed > rowLimit) return false;
                                }
                            }
                            needX = pneed;
                            for (int index = 0; index < bands.Count; index++)
                            {
                                BandLeft band = bands[index];
                                double candidate = frontier[rbase + band.Index] - band.Left;
                                if (candidate > needX)
                                {
                                    needX = candidate;
                                    if (needX > rowLimit) return false;
                                }
                            }
                        }
                        return needX <= rowLimit;
                    });
            }
            else if (!enhancedSearch &&
                best != null &&
                best.X > minX + ProfileAndFrontier.EPS &&
                (profile.IsNonrect ||
                 profile.HasMulti ||
                 board.HasNonrect))
            {
                Dictionary<int, bool> triedBases =
                    new Dictionary<int, bool>();
                for (int index = 0; index < candidates.Count; index++)
                {
                    triedBases[candidates[index]] = true;
                }
                int bestBase = best.BaseBand;
                int[] deltas = new int[] { -4, -1, 1, 4 };
                for (int deltaIndex = 0;
                     deltaIndex < deltas.Length;
                     deltaIndex++)
                {
                    int rbase = bestBase + deltas[deltaIndex];
                    if (rbase < 0 || rbase > maxBase ||
                        triedBases.ContainsKey(rbase))
                    {
                        continue;
                    }
                    if (rbase + lastBand >= frontier.Count)
                    {
                        continue;
                    }
                    double rowLimit =
                        best.X - ProfileAndFrontier.EPS;
                    if (rowLimit < minX)
                    {
                        break;
                    }
                    double need;
                    if (useMulti)
                    {
                        double pneed = CallMinLegalMulti(
                            rbase,
                            probeMulti,
                            forbidden,
                            minX,
                            rowLimit,
                            bandMaxFree,
                            minLegalCache,
                            stateVersion);
                        if (pneed > rowLimit)
                        {
                            continue;
                        }
                        need = CallMinLegalMulti(
                            rbase,
                            bandsMulti,
                            forbidden,
                            pneed,
                            rowLimit,
                            bandMaxFree,
                            minLegalCache,
                            stateVersion);
                    }
                    else if (useForbidden)
                    {
                        double pneed =
                            ProfileAndFrontier._min_legal_x(
                                rbase,
                                probeFull,
                                forbidden,
                                minX,
                                rowLimit,
                                bandMaxFree);
                        if (pneed > rowLimit)
                        {
                            continue;
                        }
                        need = ProfileAndFrontier._min_legal_x(
                            rbase,
                            bandsFull,
                            forbidden,
                            pneed,
                            rowLimit,
                            bandMaxFree);
                    }
                    else
                    {
                        double pneed = minX;
                        for (int index = 0;
                             index < probe.Count;
                             index++)
                        {
                            BandLeft band = probe[index];
                            double candidate =
                                frontier[rbase + band.Index] -
                                band.Left;
                            if (candidate > pneed)
                            {
                                pneed = candidate;
                                if (pneed > rowLimit)
                                {
                                    break;
                                }
                            }
                        }
                        if (pneed > rowLimit)
                        {
                            continue;
                        }
                        need = pneed;
                        for (int index = 0;
                             index < bands.Count;
                             index++)
                        {
                            BandLeft band = bands[index];
                            double candidate =
                                frontier[rbase + band.Index] -
                                band.Left;
                            if (candidate > need)
                            {
                                need = candidate;
                                if (need > rowLimit)
                                {
                                    break;
                                }
                            }
                        }
                    }
                    if (need <= rowLimit)
                    {
                        best = new PlacementSpot(need, rbase);
                    }
                }
            }
            return best;
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:297-328 (_dilation_kernel_work)
        public static List<KernelWorkItem> _dilation_kernel_work(
            IList<KernelBand> kernel)
        {
            KernelSignature cacheKey = new KernelSignature(kernel);
            List<KernelWorkItem> cached;
            lock (ProfileAndFrontier._KERNEL_WORK_CACHE_LOCK)
            {
                if (ProfileAndFrontier._KERNEL_WORK_CACHE.TryGetValue(
                        cacheKey, out cached))
                {
                    return new List<KernelWorkItem>(cached);
                }
            }
            double? zeroRequired = null;
            Dictionary<int, double?[]> sides =
                new Dictionary<int, double?[]>();
            for (int index = 0; index < kernel.Count; index++)
            {
                int offset = kernel[index].Offset;
                double required = kernel[index].Required;
                if (offset == 0)
                {
                    if (!zeroRequired.HasValue ||
                        required > zeroRequired.Value)
                    {
                        zeroRequired = required;
                    }
                    continue;
                }
                int distance = Math.Abs(offset);
                double?[] pair;
                if (!sides.TryGetValue(distance, out pair))
                {
                    pair = new double?[2];
                    sides[distance] = pair;
                }
                int side = offset > 0 ? 0 : 1;
                if (!pair[side].HasValue ||
                    required > pair[side].Value)
                {
                    pair[side] = required;
                }
            }
            List<int> distances = new List<int>(sides.Keys);
            distances.Sort();
            List<KernelWorkItem> work = new List<KernelWorkItem>();
            if (zeroRequired.HasValue)
            {
                work.Add(new KernelWorkItem(
                    0, zeroRequired, null));
            }
            for (int index = 0; index < distances.Count; index++)
            {
                int distance = distances[index];
                double?[] pair = sides[distance];
                work.Add(new KernelWorkItem(
                    distance, pair[0], pair[1]));
            }
            lock (ProfileAndFrontier._KERNEL_WORK_CACHE_LOCK)
            {
                if (ProfileAndFrontier._KERNEL_WORK_CACHE.Count >=
                    ProfileAndFrontier._KERNEL_WORK_CACHE_LIMIT)
                {
                    ProfileAndFrontier._KERNEL_WORK_CACHE.Clear();
                }
                ProfileAndFrontier._KERNEL_WORK_CACHE[cacheKey] = work;
            }
            return new List<KernelWorkItem>(work);
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:331-371 (_symmetric_concave_dilation_plan)
        public static ConcaveDilationPlan _symmetric_concave_dilation_plan(
            IList<KernelBand> kernel,
            IList<KernelWorkItem> work)
        {
            Dictionary<int, double> byDistance =
                new Dictionary<int, double>();
            for (int index = 0; index < kernel.Count; index++)
            {
                double required = kernel[index].Required;
                if (double.IsNaN(required))
                {
                    return null;
                }
                int distance = Math.Abs(kernel[index].Offset);
                double found;
                if (!byDistance.TryGetValue(distance, out found))
                {
                    byDistance[distance] = required;
                }
                else if (required > found)
                {
                    byDistance[distance] = required;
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
            if (byDistance.Count != kPad + 1)
            {
                return null;
            }
            for (int distance = 0; distance <= kPad; distance++)
            {
                if (!byDistance.ContainsKey(distance))
                {
                    return null;
                }
            }
            for (int index = 0; index < work.Count; index++)
            {
                KernelWorkItem item = work[index];
                if (!item.RequiredPositive.HasValue)
                {
                    return null;
                }
                if (item.Distance != 0 &&
                    !item.RequiredNegative.HasValue)
                {
                    return null;
                }
                double reqPos = item.RequiredPositive.Value;
                if (!item.RequiredNegative.HasValue ||
                    reqPos != item.RequiredNegative.Value)
                {
                    if (item.Distance != 0)
                    {
                        return null;
                    }
                }
                double found;
                if (!byDistance.TryGetValue(item.Distance, out found) ||
                    found != reqPos)
                {
                    return null;
                }
            }
            double r0 = byDistance[0];
            double previous = r0;
            List<DilationStep> stepTable = new List<DilationStep>();
            double? previousDrop = null;
            for (int distance = 1; distance <= kPad; distance++)
            {
                double required = byDistance[distance];
                double drop = previous - required;
                if (drop < 0.0)
                {
                    return null;
                }
                if (previousDrop.HasValue &&
                    drop < previousDrop.Value)
                {
                    return null;
                }
                stepTable.Add(new DilationStep(
                    distance, required, drop));
                previousDrop = drop;
                previous = required;
            }
            return new ConcaveDilationPlan(r0, stepTable);
        }

    }
}
