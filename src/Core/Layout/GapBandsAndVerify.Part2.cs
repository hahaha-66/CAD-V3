using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class GapBandsAndVerify
    {
        private sealed class PreverifyEntry
        {
            public int OrderIndex;
            public string Label;
            public BBox ShapeTarget;
            public BoardItem Item;
            public List<List<Point2D>> Loops;
            public IBandMap BandMap;
            public BandMap LazyBandMap;

            public PreverifyEntry(
                int orderIndex,
                string label,
                BBox shapeTarget,
                BoardItem item,
                List<List<Point2D>> loops,
                IBandMap bandMap)
            {
                OrderIndex = orderIndex;
                Label = label;
                ShapeTarget = shapeTarget;
                Item = item;
                Loops = loops;
                BandMap = bandMap;
                LazyBandMap = null;
            }
        }

        private static bool _profileKeyFieldsResolved = false;
        private static Type _cachedProfileKeyType = null;
        private static FieldInfo _cachedProfileKeyStepField = null;
        private static FieldInfo _cachedProfileKeyUseBBoxField = null;

        private static bool SpansEqual(IList<Span2D> first, IList<Span2D> second)
        {
            if (object.ReferenceEquals(first, second))
            {
                return true;
            }
            if (first == null || second == null || first.Count != second.Count)
            {
                return false;
            }
            for (int i = 0; i < first.Count; i++)
            {
                if (!first[i].Equals(second[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsProfileKeyExact(BoardItem item, double step)
        {
            if (item == null || item.ProfileKey == null)
            {
                return false;
            }
            if (LayoutPart2.GetProfileKeyIsBBox(item))
            {
                return false;
            }
            GapBandProfileKey directKey = item.ProfileKey as GapBandProfileKey;
            if (directKey != null)
            {
                return directKey.Step == step && !directKey.UseBBox;
            }
            object pk = item.ProfileKey;
            Type pkType = pk.GetType();
            if (!_profileKeyFieldsResolved || pkType != _cachedProfileKeyType)
            {
                if (pkType.Name == "ProfileKeyValue")
                {
                    _cachedProfileKeyType = pkType;
                    _cachedProfileKeyStepField = pkType.GetField(
                        "Step", BindingFlags.Public | BindingFlags.Instance);
                    _cachedProfileKeyUseBBoxField = pkType.GetField(
                        "UseBBox", BindingFlags.Public | BindingFlags.Instance);
                    _profileKeyFieldsResolved = true;
                }
            }
            if (_profileKeyFieldsResolved &&
                pkType == _cachedProfileKeyType &&
                _cachedProfileKeyStepField != null &&
                _cachedProfileKeyUseBBoxField != null)
            {
                double keyStep = (double)_cachedProfileKeyStepField.GetValue(pk);
                bool keyUseBBox =
                    (bool)_cachedProfileKeyUseBBoxField.GetValue(pk);
                return keyStep == step && !keyUseBBox;
            }
            return false;
        }

        private static int ComparePreverifyEntries(
            PreverifyEntry a,
            PreverifyEntry b)
        {
            int cmp = a.ShapeTarget.X0.CompareTo(b.ShapeTarget.X0);
            if (cmp != 0)
            {
                return cmp;
            }
            return a.OrderIndex.CompareTo(b.OrderIndex);
        }

        // V2 Source: src/cancel_state.py:24-25 (requested)
        private static bool CancelRequested()
        {
            return LayoutCancelBridge.IsCancelRequested();
        }

        private static LayoutOptions CloneLayoutOptions(LayoutOptions source)
        {
            if (source == null)
            {
                return new LayoutOptions();
            }
            LayoutOptionsPart2 typedSource = source as LayoutOptionsPart2;
            LayoutOptions copy = typedSource != null
                ? (LayoutOptions)new LayoutOptionsPart2()
                : new LayoutOptions();
            copy.AlignLayer = source.AlignLayer;
            copy.BoardGap = source.BoardGap;
            copy.BoardH = source.BoardH;
            copy.BoardOffsetX = source.BoardOffsetX;
            copy.BoardW = source.BoardW;
            copy.BottomMargin = source.BottomMargin;
            copy.Customer = source.Customer;
            copy.EdgeMargin = source.EdgeMargin;
            copy.FrameLayer = source.FrameLayer;
            copy.InnerH = source.InnerH;
            copy.InnerW = source.InnerW;
            copy.LabelColGap = source.LabelColGap;
            copy.LabelGap = source.LabelGap;
            copy.LabelRowGap = source.LabelRowGap;
            copy.LayoutLayer = source.LayoutLayer;
            copy.LayoutPianFeatures = source.LayoutPianFeatures != null
                ? new List<string>(source.LayoutPianFeatures)
                : new List<string>();
            copy.LeftMargin = source.LeftMargin;
            copy.Material = source.Material;
            copy.PackMode = source.PackMode;
            copy.PieceGap = source.PieceGap;
            copy.Quantity = source.Quantity;
            copy.RightMargin = source.RightMargin;
            copy.TopMargin = source.TopMargin;
            copy.ExtraSafetyMm = source.ExtraSafetyMm;
            copy.ForceBboxEnvelope = source.ForceBboxEnvelope;
            copy.ForceBboxLabels = source.ForceBboxLabels != null
                ? new List<string>(source.ForceBboxLabels)
                : new List<string>();
            copy.AllowPartialSkipRejected = source.AllowPartialSkipRejected;
            copy.ForceSyntheticLabels = source.ForceSyntheticLabels;
            copy.SelectedTextHandles = source.SelectedTextHandles != null
                ? new List<string>(source.SelectedTextHandles)
                : new List<string>();
            copy.CleanLayer = source.CleanLayer;
            copy.RestrictToSourceLayers = source.RestrictToSourceLayers;
            copy.AutoLabelFallback = source.AutoLabelFallback;
            if (typedSource != null)
            {
                ((LayoutOptionsPart2)copy).AllowCopyFastReplicate =
                    typedSource.AllowCopyFastReplicate;
            }
            return copy;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:491-634 (_global_bands_min_gap)
        public static double? _global_bands_min_gap(
            IBandMap first,
            IBandMap second,
            double step,
            double searchGap)
        {
            return _global_bands_min_gap(first, second, step, searchGap, null);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:491-634 (_global_bands_min_gap)
        public static double? _global_bands_min_gap(
            IBandMap first,
            IBandMap second,
            double step,
            double searchGap,
            double? stopBelow)
        {
            if (first == null || !first.IsNonEmpty ||
                second == null || !second.IsNonEmpty ||
                step <= 0.0)
            {
                return null;
            }
            int maxOffset = (int)Math.Ceiling(searchGap / step) + 1;
            DenseBandCache ca = _band_map_dense_cache(first, maxOffset);
            DenseBandCache cb = _band_map_dense_cache(second, maxOffset);
            int minA = ca.MinBand;
            int maxA = ca.MaxBand;
            int denseMinA = ca.DenseMin;
            double[] aLo = ca.LoArr;
            double[] aHi = ca.HiArr;
            bool[] aSingle = ca.SingleArr;
            List<Span2D>[] aSpans = ca.SpansArr;
            int[] aMultiPrefix = ca.MultiPrefix;

            int minB = cb.MinBand;
            int maxB = cb.MaxBand;
            int denseMinB = cb.DenseMin;
            double[] bLo = cb.LoArr;
            double[] bHi = cb.HiArr;
            bool[] bSingle = cb.SingleArr;
            List<Span2D>[] bSpans = cb.SpansArr;
            int[] bMultiPrefix = cb.MultiPrefix;

            double xShift = second.X0 - first.X0;
            bool hasWorstSq = false;
            double worstSq = 0.0;
            bool hasMinPruned = false;
            double minPruned = 0.0;
            bool hasStop = stopBelow.HasValue;
            double stopValue = 0.0;
            double stopBelowSq = 0.0;
            if (hasStop)
            {
                stopValue = stopBelow.Value > 0.0 ? stopBelow.Value : 0.0;
                stopBelowSq = stopValue * stopValue;
            }
            bool fastMode =
                _GLOBAL_GAP_FAST_MODE ||
                (hasStop && (first.Count > 100 || second.Count > 100));
            fastMode = fastMode && hasStop;

            int[] zeroOffset = new int[] { 0 };
            int[] pairOffsets = new int[2];
            for (int distance = 0; distance <= maxOffset; distance++)
            {
                double dStep = (double)distance * step;
                double vGapSq = dStep * dStep;
                int[] offsets;
                if (distance == 0)
                {
                    offsets = zeroOffset;
                }
                else
                {
                    if (hasWorstSq && vGapSq >= worstSq)
                    {
                        break;
                    }
                    if (fastMode && hasStop && vGapSq >= stopBelowSq)
                    {
                        if (!hasMinPruned || stopValue < minPruned)
                        {
                            minPruned = stopValue;
                            hasMinPruned = true;
                        }
                        break;
                    }
                    pairOffsets[0] = -distance;
                    pairOffsets[1] = distance;
                    offsets = pairOffsets;
                }
                for (int oi = 0; oi < offsets.Length; oi++)
                {
                    int d = offsets[oi];
                    int aStart = minA >= (minB - d) ? minA : (minB - d);
                    int aEnd = maxA <= (maxB - d) ? maxA : (maxB - d);
                    if (aStart > aEnd)
                    {
                        continue;
                    }
                    bool coarsePrune = false;
                    Span2D? coarseAb = _band_block_envelope(first, aStart, aEnd);
                    Span2D? coarseBa =
                        _band_block_envelope(second, aStart + d, aEnd + d);
                    if (coarseAb.HasValue && coarseBa.HasValue)
                    {
                        double c1 =
                            coarseBa.Value.Start + xShift - coarseAb.Value.End;
                        double c2 =
                            coarseAb.Value.Start - coarseBa.Value.End - xShift;
                        double coarseGap = c1 > c2 ? c1 : c2;
                        if (coarseGap < 0.0)
                        {
                            coarseGap = 0.0;
                        }
                        double coarseSq = coarseGap * coarseGap + vGapSq;
                        if ((fastMode && hasStop && coarseSq >= stopBelowSq) ||
                            (hasWorstSq && coarseSq >= worstSq))
                        {
                            if (fastMode && hasStop &&
                                coarseSq >= stopBelowSq &&
                                (!hasMinPruned || stopValue < minPruned))
                            {
                                minPruned = stopValue;
                                hasMinPruned = true;
                            }
                            coarsePrune = true;
                        }
                    }
                    if (coarsePrune)
                    {
                        continue;
                    }
                    int a0 = aStart - denseMinA;
                    int a1 = aEnd - denseMinA + 1;
                    int b0 = aStart + d - denseMinB;
                    int b1 = aEnd + d - denseMinB + 1;
                    int sliceLen = a1 - a0;
                    double minDiffAb = double.PositiveInfinity;
                    for (int k = 0; k < sliceLen; k++)
                    {
                        double diff = bLo[b0 + k] - aHi[a0 + k];
                        if (diff < minDiffAb)
                        {
                            minDiffAb = diff;
                        }
                    }
                    double gAb = minDiffAb + xShift;
                    bool multiA = aMultiPrefix[a1] != aMultiPrefix[a0];
                    bool multiB = bMultiPrefix[b1] != bMultiPrefix[b0];
                    double lower;
                    bool needsExact;
                    if (gAb > 0.0 && gAb < 1.0e29)
                    {
                        lower = gAb;
                        needsExact = multiA || multiB;
                    }
                    else
                    {
                        double minDiffBa = double.PositiveInfinity;
                        for (int k = 0; k < sliceLen; k++)
                        {
                            double diff = aLo[a0 + k] - bHi[b0 + k];
                            if (diff < minDiffBa)
                            {
                                minDiffBa = diff;
                            }
                        }
                        double gBa = minDiffBa - xShift;
                        if (gBa > 0.0 && gBa < 1.0e29)
                        {
                            lower = gBa;
                            needsExact = multiA || multiB;
                        }
                        else if (gAb >= 1.0e29 && gBa >= 1.0e29)
                        {
                            continue;
                        }
                        else
                        {
                            lower = 0.0;
                            needsExact = true;
                        }
                    }
                    double lowerSq = lower * lower + vGapSq;
                    if (hasWorstSq && lowerSq >= worstSq)
                    {
                        continue;
                    }
                    if (fastMode && needsExact && hasStop &&
                        lowerSq >= stopBelowSq)
                    {
                        if (!hasMinPruned || stopValue < minPruned)
                        {
                            minPruned = stopValue;
                            hasMinPruned = true;
                        }
                        continue;
                    }
                    if (!needsExact)
                    {
                        worstSq = lowerSq;
                        hasWorstSq = true;
                        if (worstSq == 0.0)
                        {
                            return 0.0;
                        }
                        if (hasStop && worstSq < stopBelowSq)
                        {
                            return Math.Sqrt(worstSq);
                        }
                        continue;
                    }

                    int aPos = a0;
                    int bPos = b0;
                    List<Span2D> prevA = null;
                    List<Span2D> prevB = null;
                    double prevH = 0.0;
                    for (int rowOffset = 0; rowOffset < sliceLen; rowOffset++)
                    {
                        List<Span2D> rowA = aSpans[aPos];
                        List<Span2D> rowB = bSpans[bPos];
                        int curA = aPos;
                        int curB = bPos;
                        aPos++;
                        bPos++;
                        if (rowA == null || rowB == null)
                        {
                            continue;
                        }
                        double aRowLo = aLo[curA];
                        double aRowHi = aHi[curA];
                        double bRowLo = bLo[curB];
                        double bRowHi = bHi[curB];
                        double e1 = bRowLo + xShift - aRowHi;
                        double e2 = aRowLo - bRowHi - xShift;
                        double envelope = e1 > e2 ? e1 : e2;
                        if (envelope < 0.0)
                        {
                            envelope = 0.0;
                        }
                        double envelopeSq = envelope * envelope + vGapSq;
                        if (hasWorstSq && envelopeSq >= worstSq)
                        {
                            continue;
                        }
                        if (fastMode && hasStop && envelopeSq >= stopBelowSq)
                        {
                            if (!hasMinPruned || stopValue < minPruned)
                            {
                                minPruned = stopValue;
                                hasMinPruned = true;
                            }
                            continue;
                        }
                        double hGap;
                        if (aSingle[curA] && bSingle[curB])
                        {
                            hGap = envelope;
                        }
                        else if ((object.ReferenceEquals(rowA, prevA) &&
                                  object.ReferenceEquals(rowB, prevB)) ||
                                 (SpansEqual(rowA, prevA) &&
                                  SpansEqual(rowB, prevB)))
                        {
                            hGap = prevH;
                        }
                        else
                        {
                            hGap = _spans_min_h_gap(rowA, rowB, xShift);
                            prevA = rowA;
                            prevB = rowB;
                            prevH = hGap;
                        }
                        double candidate = hGap * hGap + vGapSq;
                        if (!hasWorstSq || candidate < worstSq)
                        {
                            worstSq = candidate;
                            hasWorstSq = true;
                            if (worstSq == 0.0)
                            {
                                return 0.0;
                            }
                            if (hasStop && worstSq < stopBelowSq)
                            {
                                return Math.Sqrt(worstSq);
                            }
                        }
                    }
                }
            }
            if (!hasWorstSq)
            {
                return hasMinPruned ? (double?)minPruned : null;
            }
            double result = Math.Sqrt(worstSq);
            if (hasMinPruned && minPruned < result)
            {
                return minPruned;
            }
            return result;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:637-652 (_bands_interior_overlap)
        public static bool _bands_interior_overlap(
            BandMap firstBands,
            BandMap secondBands)
        {
            return _bands_interior_overlap(firstBands, secondBands, 0.5);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:637-652 (_bands_interior_overlap)
        public static bool _bands_interior_overlap(
            BandMap firstBands,
            BandMap secondBands,
            double tol)
        {
            if (firstBands == null || !firstBands.IsNonEmpty ||
                secondBands == null || !secondBands.IsNonEmpty)
            {
                return false;
            }
            if (firstBands.Count > secondBands.Count)
            {
                BandMap tmp = firstBands;
                firstBands = secondBands;
                secondBands = tmp;
            }
            foreach (KeyValuePair<int, List<Span2D>> kv in firstBands)
            {
                List<Span2D> rowB;
                if (!secondBands.TryGetValue(kv.Key, out rowB) ||
                    rowB == null || rowB.Count == 0)
                {
                    continue;
                }
                List<Span2D> rowA = kv.Value;
                if (rowA == null || rowA.Count == 0)
                {
                    continue;
                }
                for (int ia = 0; ia < rowA.Count; ia++)
                {
                    double a0 = rowA[ia].Start;
                    double a1 = rowA[ia].End;
                    for (int ib = 0; ib < rowB.Count; ib++)
                    {
                        double b0 = rowB[ib].Start;
                        double b1 = rowB[ib].End;
                        if (a0 < b1 - tol && b0 < a1 - tol)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:637-652 (_bands_interior_overlap)
        public static bool _bands_interior_overlap(
            IDictionary<int, double[]> firstBands,
            IDictionary<int, double[]> secondBands)
        {
            return _bands_interior_overlap(firstBands, secondBands, 0.5);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:637-652 (_bands_interior_overlap)
        public static bool _bands_interior_overlap(
            IDictionary<int, double[]> firstBands,
            IDictionary<int, double[]> secondBands,
            double tol)
        {
            if (firstBands == null || firstBands.Count == 0 ||
                secondBands == null || secondBands.Count == 0)
            {
                return false;
            }
            if (firstBands.Count > secondBands.Count)
            {
                IDictionary<int, double[]> tmp = firstBands;
                firstBands = secondBands;
                secondBands = tmp;
            }
            foreach (KeyValuePair<int, double[]> kv in firstBands)
            {
                double[] rowB;
                if (!secondBands.TryGetValue(kv.Key, out rowB) ||
                    rowB == null || rowB.Length < 2)
                {
                    continue;
                }
                double[] rowA = kv.Value;
                if (rowA == null || rowA.Length < 2)
                {
                    continue;
                }
                if (rowA[0] < rowB[1] - tol && rowB[0] < rowA[1] - tol)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:655-685 (_profile_interior_overlap)
        public static bool _profile_interior_overlap(
            BoardItem first,
            BoardItem second)
        {
            return _profile_interior_overlap(first, second, 0.5);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:655-685 (_profile_interior_overlap)
        public static bool _profile_interior_overlap(
            BoardItem first,
            BoardItem second,
            double tol)
        {
            if (first == null || second == null)
            {
                return false;
            }
            PieceProfile fp = first.Profile;
            PieceProfile sp = second.Profile;
            if (fp == null || sp == null)
            {
                return false;
            }
            List<List<Span2D>> fSpans = fp.Spans;
            List<List<Span2D>> sSpans = sp.Spans;
            if (fSpans == null || fSpans.Count == 0 ||
                sSpans == null || sSpans.Count == 0)
            {
                return false;
            }
            int fb = first.ProfileBase.HasValue ? first.ProfileBase.Value : 0;
            int sb = second.ProfileBase.HasValue ? second.ProfileBase.Value : 0;
            double fx = first.ShapeTarget.X0;
            double sx = second.ShapeTarget.X0;
            int loIdx = fb > sb ? fb : sb;
            int fEnd = fb + fSpans.Count - 1;
            int sEnd = sb + sSpans.Count - 1;
            int hiIdx = fEnd < sEnd ? fEnd : sEnd;
            for (int rowIdx = loIdx; rowIdx <= hiIdx; rowIdx++)
            {
                List<Span2D> ra = fSpans[rowIdx - fb];
                List<Span2D> rb = sSpans[rowIdx - sb];
                if (ra == null || ra.Count == 0 || rb == null || rb.Count == 0)
                {
                    continue;
                }
                for (int ia = 0; ia < ra.Count; ia++)
                {
                    double ga0 = fx + ra[ia].Start;
                    double ga1 = fx + ra[ia].End;
                    for (int ib = 0; ib < rb.Count; ib++)
                    {
                        double gb0 = sx + rb[ib].Start;
                        double gb1 = sx + rb[ib].End;
                        if (ga0 < gb1 - tol && gb0 < ga1 - tol)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:688-719 (gap_check_thresholds)
        public static GapCheckThresholds gap_check_thresholds(double pieceGap)
        {
            return gap_check_thresholds(pieceGap, "preverify");
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:688-719 (gap_check_thresholds)
        public static GapCheckThresholds gap_check_thresholds(
            double? pieceGap,
            string mode)
        {
            double rawGap = pieceGap.HasValue ? pieceGap.Value : 0.0;
            return gap_check_thresholds(rawGap, mode);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:688-719 (gap_check_thresholds)
        public static GapCheckThresholds gap_check_thresholds(
            double pieceGap,
            string mode)
        {
            double effGap = pieceGap > 0.0 ? pieceGap : 0.0;
            bool zeroGapMode = effGap <= OptionsAndPieces.EPS;
            double overlapTol = 0.5;
            if (zeroGapMode)
            {
                return new GapCheckThresholds(true, overlapTol, overlapTol);
            }
            double threshold;
            if (mode == "validate")
            {
                threshold = Math.Max(0.0, effGap - 0.05);
            }
            else if (mode == "cad_verify")
            {
                double allow = Math.Min(0.6, effGap * 0.5);
                threshold = Math.Max(0.0, effGap - allow);
            }
            else
            {
                threshold = Math.Max(0.0, effGap - 0.15);
            }
            return new GapCheckThresholds(false, threshold, overlapTol);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:722-880 (_global_band_preverify)
        public static List<GapViolation> _global_band_preverify(
            IList<BoardState> boards,
            double pieceGap,
            Dictionary<string, List<Point2D>> vertices)
        {
            return _global_band_preverify(
                boards, pieceGap, vertices, OptionsAndPieces.PROFILE_STEP);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:722-880 (_global_band_preverify)
        public static List<GapViolation> _global_band_preverify(
            IList<BoardState> boards,
            double pieceGap,
            Dictionary<string, List<Point2D>> vertices,
            double step)
        {
            List<GapViolation> violations = new List<GapViolation>();
            GapCheckThresholds th =
                gap_check_thresholds(pieceGap, "preverify");
            bool checkOverlapOnly = th.ZeroGapMode;
            double threshold = th.Threshold;
            double overlapTol = th.OverlapTol;
            if (boards == null)
            {
                return violations;
            }
            for (int bi = 0; bi < boards.Count; bi++)
            {
                BoardState board = boards[bi];
                if (board == null || board.Items == null ||
                    board.Items.Count < 2)
                {
                    continue;
                }
                List<BoardItem> bItems = board.Items;
                List<PreverifyEntry> sampled =
                    new List<PreverifyEntry>(bItems.Count);
                bool profileFast = HasBox(board.InnerBox);
                if (profileFast)
                {
                    double innerBottom = board.InnerBox.Y0;
                    for (int ii = 0; ii < bItems.Count; ii++)
                    {
                        BoardItem it = bItems[ii];
                        PieceProfile profile = it != null ? it.Profile : null;
                        int? baseBand = it != null ? it.ProfileBase : null;
                        bool hasShape = it != null && HasBox(it.ShapeTarget);
                        if (!IsProfileKeyExact(it, step) ||
                            !baseBand.HasValue ||
                            !hasShape ||
                            profile == null ||
                            profile.Spans == null ||
                            profile.Spans.Count == 0 ||
                            Math.Abs(
                                it.ShapeTarget.Y0 -
                                (innerBottom + (double)baseBand.Value * step))
                                > 1.0e-9)
                        {
                            profileFast = false;
                            break;
                        }
                    }
                }
                if (profileFast)
                {
                    for (int ii = 0; ii < bItems.Count; ii++)
                    {
                        BoardItem it = bItems[ii];
                        PieceProfile profile = it.Profile;
                        BBox shape = it.ShapeTarget;
                        int baseBand = it.ProfileBase.Value;
                        double x0 = shape.X0;
                        ProfileBandMap bands =
                            new ProfileBandMap(profile, baseBand, x0);
                        sampled.Add(new PreverifyEntry(
                            ii,
                            it.Label ?? "",
                            shape,
                            it,
                            null,
                            bands));
                    }
                    List<PreverifyEntry> ordered =
                        new List<PreverifyEntry>(sampled.Count);
                    for (int si = 0; si < sampled.Count; si++)
                    {
                        PreverifyEntry e = sampled[si];
                        if (HasBox(e.ShapeTarget) &&
                            e.BandMap != null && e.BandMap.IsNonEmpty)
                        {
                            ordered.Add(e);
                        }
                    }
                    ordered.Sort(ComparePreverifyEntries);
                    int n = ordered.Count;
                    double thresholdSq = threshold * threshold;
                    for (int i = 0; i < n; i++)
                    {
                        PreverifyEntry entryA = ordered[i];
                        string la = entryA.Label;
                        BBox ba = entryA.ShapeTarget;
                        double ba0 = ba.X0;
                        double ba1 = ba.Y0;
                        double ba2 = ba.X1;
                        double ba3 = ba.Y1;
                        BoardItem ea2 = entryA.Item;
                        IBandMap ea3 = entryA.BandMap;
                        for (int j = i + 1; j < n; j++)
                        {
                            PreverifyEntry entryB = ordered[j];
                            string lb = entryB.Label;
                            BBox bb = entryB.ShapeTarget;
                            double bb0 = bb.X0;
                            if (bb0 - ba2 >= threshold)
                            {
                                break;
                            }
                            double bb1 = bb.Y0;
                            double bb2 = bb.X1;
                            double bb3 = bb.Y1;
                            double dyBox = ba1 > bb3
                                ? (ba1 - bb3)
                                : (bb1 > ba3 ? (bb1 - ba3) : 0.0);
                            if (dyBox >= threshold)
                            {
                                continue;
                            }
                            double dxBox = ba0 > bb2
                                ? (ba0 - bb2)
                                : (bb0 - ba2 > 0.0 ? (bb0 - ba2) : 0.0);
                            if (dxBox * dxBox + dyBox * dyBox >= thresholdSq)
                            {
                                continue;
                            }
                            if (checkOverlapOnly)
                            {
                                if (_profile_interior_overlap(
                                    ea2, entryB.Item, overlapTol))
                                {
                                    violations.Add(new GapViolation(
                                        board.Index, la, lb, 0.0));
                                }
                                continue;
                            }
                            bool oldFastMode = _GLOBAL_GAP_FAST_MODE;
                            _GLOBAL_GAP_FAST_MODE = true;
                            double? g;
                            try
                            {
                                g = _global_bands_min_gap(
                                    ea3, entryB.BandMap, step, pieceGap,
                                    threshold);
                            }
                            finally
                            {
                                _GLOBAL_GAP_FAST_MODE = oldFastMode;
                            }
                            if (g.HasValue && g.Value < threshold)
                            {
                                violations.Add(new GapViolation(
                                    board.Index, la, lb, g.Value));
                            }
                        }
                    }
                    continue;
                }
                for (int ii = 0; ii < bItems.Count; ii++)
                {
                    BoardItem it = bItems[ii];
                    List<List<Point2D>> psets =
                        BuildFallbackPointSets(it, vertices);
                    Point2D rotPt = it.RotationPoint;
                    double rotAng = it.RotationAngle;
                    double rotX = rotPt.X;
                    double rotY = rotPt.Y;
                    double cosine = Math.Cos(rotAng);
                    double sine = Math.Sin(rotAng);
                    double dx = it.ShapeDx;
                    double dy = it.ShapeDy;
                    List<List<Point2D>> loops =
                        new List<List<Point2D>>(psets.Count);
                    for (int psi = 0; psi < psets.Count; psi++)
                    {
                        List<Point2D> ps = psets[psi];
                        if (ps == null || ps.Count < 2)
                        {
                            continue;
                        }
                        List<Point2D> moved = new List<Point2D>(ps.Count);
                        for (int pi = 0; pi < ps.Count; pi++)
                        {
                            double px = ps[pi].X - rotX;
                            double py = ps[pi].Y - rotY;
                            moved.Add(new Point2D(
                                rotX + px * cosine - py * sine + dx,
                                rotY + px * sine + py * cosine + dy));
                        }
                        loops.Add(moved);
                    }
                    sampled.Add(new PreverifyEntry(
                        ii,
                        it.Label ?? "",
                        it.ShapeTarget,
                        it,
                        loops,
                        null));
                }
                List<PreverifyEntry> fallbackOrdered =
                    new List<PreverifyEntry>(sampled.Count);
                for (int si = 0; si < sampled.Count; si++)
                {
                    PreverifyEntry e = sampled[si];
                    if (HasBox(e.ShapeTarget) &&
                        e.Loops != null && e.Loops.Count > 0)
                    {
                        fallbackOrdered.Add(e);
                    }
                }
                fallbackOrdered.Sort(ComparePreverifyEntries);
                int fn = fallbackOrdered.Count;
                for (int i = 0; i < fn; i++)
                {
                    PreverifyEntry entryA = fallbackOrdered[i];
                    string la = entryA.Label;
                    BBox ba = entryA.ShapeTarget;
                    for (int j = i + 1; j < fn; j++)
                    {
                        PreverifyEntry entryB = fallbackOrdered[j];
                        string lb = entryB.Label;
                        BBox bb = entryB.ShapeTarget;
                        if (bb.X0 - ba.X1 >= threshold)
                        {
                            break;
                        }
                        double dy1 = ba.Y0 - bb.Y1;
                        double dy2 = bb.Y0 - ba.Y1;
                        double dyBox = dy1 > dy2 ? dy1 : dy2;
                        if (dyBox < 0.0)
                        {
                            dyBox = 0.0;
                        }
                        if (dyBox >= threshold)
                        {
                            continue;
                        }
                        if (entryA.LazyBandMap == null)
                        {
                            entryA.LazyBandMap =
                                _global_outline_bands_multi(entryA.Loops, step);
                        }
                        if (entryB.LazyBandMap == null)
                        {
                            entryB.LazyBandMap =
                                _global_outline_bands_multi(entryB.Loops, step);
                        }
                        bool oldFastMode = _GLOBAL_GAP_FAST_MODE;
                        _GLOBAL_GAP_FAST_MODE = true;
                        double? g;
                        try
                        {
                            g = _global_bands_min_gap(
                                entryA.LazyBandMap, entryB.LazyBandMap,
                                step, pieceGap, threshold);
                        }
                        finally
                        {
                            _GLOBAL_GAP_FAST_MODE = oldFastMode;
                        }
                        if (checkOverlapOnly)
                        {
                            if (_bands_interior_overlap(
                                entryA.LazyBandMap, entryB.LazyBandMap))
                            {
                                violations.Add(new GapViolation(
                                    board.Index, la, lb, 0.0));
                            }
                            continue;
                        }
                        if (g.HasValue && g.Value < threshold)
                        {
                            violations.Add(new GapViolation(
                                board.Index, la, lb, g.Value));
                        }
                    }
                }
            }
            return violations;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:815-820 (_global_band_preverify fallback)
        private static List<List<Point2D>> BuildFallbackPointSets(
            BoardItem item,
            Dictionary<string, List<Point2D>> vertices)
        {
            try
            {
                return SpatialAndGeometry.MemberPointSets(
                    item.Members, vertices, 0.1);
            }
            catch (ArgumentException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
            catch (FormatException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
            catch (InvalidCastException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
            catch (DivideByZeroException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
            catch (KeyNotFoundException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
            catch (IndexOutOfRangeException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
            catch (ArithmeticException ex)
            {
                Trace.WriteLine("GapBandsAndVerify.BuildFallbackPointSets: " + ex.Message);
                return new List<List<Point2D>>();
            }
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:883-952 (_pack_with_preverify_heal)
        public static PreverifyHealResult _pack_with_preverify_heal(
            IList<LayoutPiece> pieces,
            BBox drawingBox,
            LayoutOptions options,
            Dictionary<string, List<Point2D>> vertices)
        {
            return _pack_with_preverify_heal(
                pieces, drawingBox, options, vertices, null, false);
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:883-952 (_pack_with_preverify_heal)
        public static PreverifyHealResult _pack_with_preverify_heal(
            IList<LayoutPiece> pieces,
            BBox drawingBox,
            LayoutOptions options,
            Dictionary<string, List<Point2D>> vertices,
            LayoutProgressCallback progressCb,
            bool returnPreverifyClean)
        {
            List<string> healedNotes = new List<string>();
            LayoutOptions curOpts = CloneLayoutOptions(options);
            PackBoardsResult trial = PackingStrategy._pack_boards(
                pieces, drawingBox, curOpts, vertices, progressCb, true);
            bool labelsDeferred = true;
            List<BoardState> boards = trial.Boards;
            List<BoardItem> items = trial.Items;
            double pieceGap = curOpts.PieceGap;
            List<GapViolation> violations =
                _global_band_preverify(boards, pieceGap, vertices);
            if (violations.Count == 0)
            {
                if (labelsDeferred)
                {
                    for (int i = 0; i < boards.Count; i++)
                    {
                        LayoutPart2.SetFooterLineObjects(
                            boards[i], Labels._place_board_labels(boards[i], curOpts));
                    }
                }
                bool clean = returnPreverifyClean
                    ? (pieceGap > OptionsAndPieces.EPS)
                    : false;
                return new PreverifyHealResult(
                    boards, items, healedNotes, clean);
            }

            double baseExtra = curOpts.ExtraSafetyMm;
            Dictionary<string, bool> offendingSet =
                new Dictionary<string, bool>();
            List<string> offendingLabels = new List<string>();
            for (int vi = 0; vi < violations.Count; vi++)
            {
                GapViolation v = violations[vi];
                if (!string.IsNullOrEmpty(v.LabelA) &&
                    !offendingSet.ContainsKey(v.LabelA))
                {
                    offendingSet[v.LabelA] = true;
                    offendingLabels.Add(v.LabelA);
                }
                if (!string.IsNullOrEmpty(v.LabelB) &&
                    !offendingSet.ContainsKey(v.LabelB))
                {
                    offendingSet[v.LabelB] = true;
                    offendingLabels.Add(v.LabelB);
                }
            }

            string[] stageLabels = new string[]
            {
                "安全余量 +1.5mm",
                "安全余量 +3.0mm + 局部外接矩形包络",
                "全批保守外接矩形包络"
            };
            double[] stageExtras = new double[]
            {
                baseExtra + 1.5,
                baseExtra + 3.0,
                baseExtra + 1.5
            };

            for (int si = 0; si < stageLabels.Length; si++)
            {
                if (CancelRequested())
                {
                    break;
                }
                LayoutOptions trialOpts = CloneLayoutOptions(curOpts);
                trialOpts.ExtraSafetyMm = stageExtras[si];
                if (si == 1)
                {
                    trialOpts.ForceBboxLabels =
                        new List<string>(offendingLabels);
                }
                else if (si == 2)
                {
                    trialOpts.ForceBboxEnvelope = true;
                }
                PackBoardsResult tResult = PackingStrategy._pack_boards(
                    pieces, drawingBox, trialOpts, vertices, progressCb, true);
                bool tLabelsDeferred = true;
                List<GapViolation> tViol =
                    _global_band_preverify(tResult.Boards, pieceGap, vertices);
                if (tViol.Count < violations.Count)
                {
                    boards = tResult.Boards;
                    items = tResult.Items;
                    violations = tViol;
                    labelsDeferred = tLabelsDeferred;
                    healedNotes.Add(
                        "内存预检自动自愈（" + stageLabels[si] +
                        "）：剩余间距告警 " +
                        violations.Count.ToString(CultureInfo.InvariantCulture) +
                        " 处");
                }
                if (violations.Count == 0)
                {
                    break;
                }
            }
            if (labelsDeferred)
            {
                for (int i = 0; i < boards.Count; i++)
                {
                    LayoutPart2.SetFooterLineObjects(
                        boards[i], Labels._place_board_labels(boards[i], curOpts));
                }
            }
            bool finalClean = returnPreverifyClean
                ? (pieceGap > OptionsAndPieces.EPS && violations.Count == 0)
                : false;
            return new PreverifyHealResult(
                boards, items, healedNotes, finalClean);
        }
    }
}
