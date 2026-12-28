using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class Labels
    {
        private sealed class OrientationCandidate
        {
            public bool Aligned;
            public double Scale;
            public double CX;
            public double CY;

            // V2 Source: src/core/layout/labels.py:706-744 (_search_orientation candidate)
            public OrientationCandidate(bool aligned, double scale, double cx, double cy)
            {
                Aligned = aligned;
                Scale = scale;
                CX = cx;
                CY = cy;
            }
        }

        // V2 Source: src/core/layout/labels.py:447-451 (object identity cache key)
        private static int _window_identity_id(object value)
        {
            if (value == null) return 0;
            int identity;
            if (_WINDOW_IDENTITY_IDS.TryGetValue(value, out identity)) return identity;
            identity = _NEXT_WINDOW_IDENTITY_ID;
            _NEXT_WINDOW_IDENTITY_ID++;
            _WINDOW_IDENTITY_IDS[value] = identity;
            return identity;
        }

        // V2 Source: src/core/layout/labels.py:447-449 (float cache key)
        private static string _format_cache_double(double value)
        {
            if (value == 0.0) value = 0.0;
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        // V2 Source: src/core/layout/labels.py:447-449 (window cache key)
        private static string _label_window_cache_key(
            LabelBandPrecomp precomp, BandMap bandMap, double shapeH, double step,
            double needW, double needH, double? prefLocal, double clearance)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append(_window_identity_id(precomp)).Append('|');
            builder.Append(_window_identity_id(bandMap.Identity));
            builder.Append('|').Append(_format_cache_double(shapeH));
            builder.Append('|').Append(_format_cache_double(step));
            builder.Append('|').Append(_format_cache_double(needW));
            builder.Append('|').Append(_format_cache_double(needH));
            builder.Append('|');
            if (prefLocal.HasValue)
                builder.Append('V').Append(_format_cache_double(prefLocal.Value));
            else
                builder.Append('N');
            builder.Append('|').Append(_format_cache_double(clearance));
            return builder.ToString();
        }

        // V2 Source: src/core/layout/labels.py:428-602 (_best_window_for_height)
        private static FitCandidate _best_window_for_height(
            BandMap bandMap, IList<int> indices, double step,
            double shapeX0, double shapeY0, double shapeH,
            double needW, double needH, double? preferredY,
            double clearance, LabelBandPrecomp precomp)
        {
            if (indices == null || indices.Count == 0) return null;
            string cacheKey = null;
            if (precomp != null && bandMap != null && bandMap.IsTuple)
            {
                double? prefLocal = preferredY.HasValue ?
                    (double?)(preferredY.Value - shapeY0) : null;
                cacheKey = _label_window_cache_key(
                    precomp, bandMap, shapeH, step, needW, needH,
                    prefLocal, clearance);
                object cachedObject;
                if (ProfileAndFrontier._LABEL_WINDOW_CACHE.TryGetValue(cacheKey, out cachedObject))
                {
                    LabelWindowCacheEntry cached = cachedObject as LabelWindowCacheEntry;
                    if (cached != null &&
                        object.ReferenceEquals(cached.Precomp, precomp) &&
                        object.ReferenceEquals(cached.BandMapIdentity, bandMap.Identity))
                    {
                        ProfileAndFrontier._LABEL_WINDOW_CACHE.MoveToEnd(cacheKey);
                        return new FitCandidate(
                            0.0, shapeX0 + cached.LocalX, shapeY0 + cached.LocalY,
                            cached.UsableW, cached.UsableH);
                    }
                }
            }
            double padX = Math.Max(clearance, Math.Min(needW * 0.12, 8.0));
            double padY = Math.Max(clearance, Math.Min(needH * 0.14, 8.0));
            double totalW = needW + 2.0 * padX;
            double totalH = needH + 2.0 * padY;
            int k_bands = Math.Max(1, (int)Math.Ceiling(totalH / step));
            int n = indices.Count;
            if (k_bands > n) return null;
            int stride = n <= 240 ? 1 : Math.Max(1, n / 200);
            double defaultPrefY = shapeY0 + Math.Min(shapeH * 0.16,
                Math.Max(totalH * 0.65, shapeH * 0.08));
            double lowerLimitY = shapeY0 + shapeH * 0.35;
            double prefY = preferredY.HasValue ? preferredY.Value : defaultPrefY;
            if (preferredY.HasValue && shapeY0 + totalH * 0.5 <= prefY &&
                prefY <= lowerLimitY)
            {
                double bCenter = (prefY - shapeY0) / step - 0.5;
                int bStart = (int)Math.Round(bCenter - (k_bands - 1) * 0.5);
                int[] deltas = new int[] { 0, -1, 1 };
                for (int deltaPos = 0; deltaPos < deltas.Length; deltaPos++)
                {
                    int bs = bStart + deltas[deltaPos];
                    List<Span2D> current = _window_x_intersection(bandMap, bs, k_bands);
                    if (current.Count > 0)
                    {
                        double spanLo = current[0].Start;
                        double spanHi = current[0].End;
                        double widest = spanHi - spanLo;
                        for (int segPos = 1; segPos < current.Count; segPos++)
                        {
                            double width = current[segPos].End - current[segPos].Start;
                            if (width > widest)
                            {
                                spanLo = current[segPos].Start;
                                spanHi = current[segPos].End;
                                widest = width;
                            }
                        }
                        double spanW = spanHi - spanLo;
                        double usableW = spanW - 2.0 * padX;
                        double alignedUsableH = k_bands * step - 2.0 * padY;
                        if (usableW >= needW * 0.98 && alignedUsableH >= needH * 0.96)
                        {
                            double winY0 = shapeY0 + bs * step;
                            double winY1 = shapeY0 + (bs + k_bands) * step;
                            double cyAligned = prefY;
                            if (cyAligned - needH * 0.5 >= winY0 + padY - EPS &&
                                cyAligned + needH * 0.5 <= winY1 - padY + EPS)
                            {
                                double cx = shapeX0 + (spanLo + spanHi) * 0.5;
                                if (cacheKey != null)
                                {
                                    LabelWindowCacheEntry entry = new LabelWindowCacheEntry();
                                    entry.Precomp = precomp;
                                    entry.BandMapIdentity = bandMap.Identity;
                                    entry.LocalX = cx - shapeX0;
                                    entry.LocalY = cyAligned - shapeY0;
                                    entry.UsableW = usableW;
                                    entry.UsableH = alignedUsableH;
                                    ProfileAndFrontier._LABEL_WINDOW_CACHE.Set(cacheKey, entry);
                                    ProfileAndFrontier._LABEL_WINDOW_CACHE.MoveToEnd(cacheKey);
                                    while (ProfileAndFrontier._LABEL_WINDOW_CACHE.Count > _LABEL_WINDOW_CACHE_LIMIT)
                                    {
                                        string evictedKey;
                                        object evictedValue;
                                        ProfileAndFrontier._LABEL_WINDOW_CACHE.PopOldest(
                                            out evictedKey, out evictedValue);
                                    }
                                }
                                return new FitCandidate(0.0, cx, cyAligned,
                                    usableW, alignedUsableH);
                            }
                        }
                    }
                }
            }
            FitCandidate bestLowerFit = null;
            FitCandidate bestUpperFit = null;
            FitCandidate bestLowerAny = null;
            FitCandidate bestAny = null;
            if (precomp == null) precomp = _label_band_precomp(bandMap, indices, null);
            if (precomp == null) return null;
            double lowerLimitLocal = lowerLimitY - shapeY0;
            double maxShapeH = Math.Max(shapeH, 1.0);
            double needWSafe = Math.Max(needW, EPS);
            double needHSafe = Math.Max(needH, EPS);
            double usableH = k_bands * step - 2.0 * padY;
            double fitW = needW * 0.98;
            double fitH = needH * 0.96;
            double halfNeedW = needW * 0.60;
            List<WindowRow> lowerRows = _label_full_window_rows(
                precomp, k_bands, stride, step, (double?)lowerLimitLocal,
                (bool?)false);
            if (lowerRows == null) return null;
            for (int rowPos = 0; rowPos < lowerRows.Count; rowPos++)
            {
                WindowRow row = lowerRows[rowPos];
                double usableW = (row.SpanHi - row.SpanLo) - 2.0 * padX;
                if (usableW <= EPS || usableH <= EPS) continue;
                double cy = shapeY0 + row.LocalCy;
                double cx = shapeX0 + (row.SpanLo + row.SpanHi) * 0.5;
                double yRatio = row.LocalCy / maxShapeH;
                if (usableW >= fitW && usableH >= fitH)
                {
                    double distPref = Math.Abs(cy - prefY) / maxShapeH;
                    if (bestLowerFit == null || distPref < bestLowerFit.Score)
                        bestLowerFit = new FitCandidate(distPref, cx, cy, usableW, usableH);
                }
                double fitRatio = Math.Min(usableW / needWSafe, usableH / needHSafe);
                double lowerBias = 1.0 - 0.55 * Math.Min(1.0, Math.Max(0.0, yRatio));
                double anyScore = fitRatio * lowerBias;
                if (bestLowerAny == null || anyScore > bestLowerAny.Score)
                    bestLowerAny = new FitCandidate(anyScore, cx, cy, usableW, usableH);
                if (bestAny == null || anyScore > bestAny.Score)
                    bestAny = new FitCandidate(anyScore, cx, cy, usableW, usableH);
            }
            if (bestLowerFit == null && (bestLowerAny == null || bestLowerAny.UsableW < halfNeedW))
            {
                List<WindowRow> upperRows = _label_full_window_rows(
                    precomp, k_bands, stride, step, (double?)lowerLimitLocal,
                    (bool?)true);
                if (upperRows == null) return null;
                for (int rowPos = 0; rowPos < upperRows.Count; rowPos++)
                {
                    WindowRow row = upperRows[rowPos];
                    double usableW = (row.SpanHi - row.SpanLo) - 2.0 * padX;
                    if (usableW <= EPS || usableH <= EPS) continue;
                    double cy = shapeY0 + row.LocalCy;
                    double cx = shapeX0 + (row.SpanLo + row.SpanHi) * 0.5;
                    double yRatio = row.LocalCy / maxShapeH;
                    if (usableW >= fitW && usableH >= fitH)
                    {
                        if (bestUpperFit == null || yRatio < bestUpperFit.Score)
                            bestUpperFit = new FitCandidate(yRatio, cx, cy, usableW, usableH);
                    }
                    double fitRatio = Math.Min(usableW / needWSafe, usableH / needHSafe);
                    double lowerBias = 1.0 - 0.55 * Math.Min(1.0, Math.Max(0.0, yRatio));
                    double anyScore = fitRatio * lowerBias;
                    if (bestAny == null || anyScore > bestAny.Score)
                        bestAny = new FitCandidate(anyScore, cx, cy, usableW, usableH);
                }
            }
            FitCandidate chosen;
            if (bestLowerFit != null) chosen = bestLowerFit;
            else if (bestLowerAny != null && bestLowerAny.UsableW >= needW * 0.60)
                chosen = bestLowerAny;
            else if (bestUpperFit != null) chosen = bestUpperFit;
            else if (bestLowerAny != null) chosen = bestLowerAny;
            else chosen = bestAny;
            if (chosen == null) return null;
            if (cacheKey != null)
            {
                LabelWindowCacheEntry entry = new LabelWindowCacheEntry();
                entry.Precomp = precomp;
                entry.BandMapIdentity = bandMap.Identity;
                entry.LocalX = chosen.CX - shapeX0;
                entry.LocalY = chosen.CY - shapeY0;
                entry.UsableW = chosen.UsableW;
                entry.UsableH = chosen.UsableH;
                ProfileAndFrontier._LABEL_WINDOW_CACHE.Set(cacheKey, entry);
                ProfileAndFrontier._LABEL_WINDOW_CACHE.MoveToEnd(cacheKey);
                while (ProfileAndFrontier._LABEL_WINDOW_CACHE.Count > _LABEL_WINDOW_CACHE_LIMIT)
                {
                    string evictedKey;
                    object evictedValue;
                    ProfileAndFrontier._LABEL_WINDOW_CACHE.PopOldest(
                        out evictedKey, out evictedValue);
                }
            }
            return new FitCandidate(0.0, chosen.CX, chosen.CY,
                chosen.UsableW, chosen.UsableH);
        }

        // V2 Source: src/core/layout/labels.py:605-615 (_estimate_text_width_units)
        public static double _estimate_text_width_units(string text)
        {
            string value = text ?? "";
            double units = 0.0;
            int index = 0;
            while (index < value.Length)
            {
                int codePoint;
                if (char.IsHighSurrogate(value[index]) &&
                    index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                {
                    codePoint = char.ConvertToUtf32(value, index);
                    index += 2;
                }
                else
                {
                    codePoint = value[index];
                    index++;
                }
                if (codePoint > 127) units += 1.05;
                else if (codePoint == ' ' || codePoint == '/' || codePoint == '-' ||
                         codePoint == '.' || codePoint == '1' || codePoint == 'I' ||
                         codePoint == 'i' || codePoint == 'l') units += 0.45;
                else units += 0.65;
            }
            return Math.Max(0.6, units);
        }

        // V2 Source: src/core/layout/labels.py:618-642 (_verify_label_box_clears_bands)
        private static bool _verify_label_box_clears_bands(
            BandMap bandMap, double step, double shapeX0, double shapeY0,
            double cx, double cy, double w, double h, double clearance)
        {
            if (bandMap == null || bandMap.IsEmpty) return true;
            double halfW = w * 0.5 + clearance;
            double halfH = h * 0.5 + clearance;
            double loX = (cx - shapeX0) - halfW;
            double hiX = (cx - shapeX0) + halfW;
            int b0 = (int)Math.Floor(((cy - halfH) - shapeY0) / step);
            int b1 = (int)Math.Floor(((cy + halfH) - shapeY0) / step);
            if (b0 < 0 || b1 < b0) return false;
            for (int band = b0; band <= b1; band++)
            {
                List<Span2D> segs = _band_map_row(bandMap, band);
                if (segs == null || segs.Count == 0) return false;
                bool covered = false;
                for (int segPos = 0; segPos < segs.Count; segPos++)
                {
                    if (segs[segPos].Start <= loX + EPS && segs[segPos].End >= hiX - EPS)
                    {
                        covered = true;
                        break;
                    }
                }
                if (!covered) return false;
            }
            return true;
        }

        // V2 Source: src/core/layout/labels.py:705-745 (_search_orientation)
        private static SearchPosition _search_orientation(
            double boxW, double boxH, BandMap bandMap, IList<int> indices,
            double step, double shapeX0, double shapeY0, double shapeH,
            double? preferredY, double clearance, LabelBandPrecomp bandMeta,
            double lowerLimitY, double maxBandWidth, out double scale)
        {
            OrientationCandidate bestLower = null;
            OrientationCandidate bestAny = null;
            double[] scales = new double[] {
                1.0, 0.80, 0.64, 0.50, 0.38, 0.28, 0.20, 0.14 };
            for (int scalePos = 0; scalePos < scales.Length; scalePos++)
            {
                double tryScale = scales[scalePos];
                double needW = Math.Max(3.0, boxW * tryScale);
                double needH = Math.Max(3.0, boxH * tryScale);
                double padX = Math.Max(clearance, Math.Min(needW * 0.12, 8.0));
                if (tryScale > 0.14 && maxBandWidth > 0.0)
                {
                    double maxPossibleUsableW = maxBandWidth - 2.0 * padX;
                    if (maxPossibleUsableW <= 0.0 ||
                        ((maxPossibleUsableW * 0.94) / boxW) < tryScale * 0.80)
                        continue;
                }
                FitCandidate cand = _best_window_for_height(
                    bandMap, indices, step, shapeX0, shapeY0, shapeH,
                    needW, needH, preferredY, clearance, bandMeta);
                if (cand == null) continue;
                double maxWScale = (cand.UsableW * 0.94) / boxW;
                double maxHScale = (cand.UsableH * 0.94) / boxH;
                double fitScale = Math.Max(0.10,
                    Math.Min(1.0, Math.Min(maxWScale, maxHScale)));
                if (fitScale < tryScale * 0.80 && tryScale > 0.14) continue;
                bool isLower = cand.CY <= lowerLimitY;
                bool aligned = preferredY.HasValue &&
                    Math.Abs(cand.CY - preferredY.Value) <= step * 1.5;
                if (isLower)
                {
                    bool replace = bestLower == null ||
                        (aligned && !bestLower.Aligned &&
                         fitScale >= bestLower.Scale * 0.55) ||
                        (aligned == bestLower.Aligned && fitScale > bestLower.Scale);
                    if (replace) bestLower =
                        new OrientationCandidate(aligned, fitScale, cand.CX, cand.CY);
                    if (cand.UsableW >= boxW * tryScale * 0.98 &&
                        cand.UsableH >= boxH * tryScale * 0.96) break;
                }
                if (bestAny == null || fitScale > bestAny.Scale)
                    bestAny = new OrientationCandidate(false, fitScale, cand.CX, cand.CY);
            }
            if (bestLower != null && (bestAny == null || bestLower.Scale >= 0.20))
            {
                scale = bestLower.Scale;
                return new SearchPosition(bestLower.CX, bestLower.CY);
            }
            if (bestAny != null)
            {
                scale = bestAny.Scale;
                return new SearchPosition(bestAny.CX, bestAny.CY);
            }
            scale = 0.0;
            return null;
        }

        // V2 Source: src/core/layout/labels.py:645-847 (_place_item_label_inside)
        public static void _place_item_label_inside(BoardItem item, double? preferred_y)
        {
            if (item == null) throw new ArgumentNullException("item");
            BBox shape = item.ShapeTarget;
            double x0 = shape.X0;
            double y0 = shape.Y0;
            double x1 = shape.X1;
            double y1 = shape.Y1;
            double shapeW = Math.Max(EPS, x1 - x0);
            double shapeH = Math.Max(EPS, y1 - y0);
            double origW = Math.Max(
                1.0,
                item.LabelWidth != 0.0 ? item.LabelWidth : 10.0);
            double origH = Math.Max(
                1.0,
                item.LabelHeight != 0.0 ? item.LabelHeight : 10.0);
            double origTh =
                item.LabelTextHeight.HasValue &&
                item.LabelTextHeight.Value != 0.0
                ? item.LabelTextHeight.Value
                : origH;
            if (origTh <= 0.0) origTh = origH;
            PieceProfile profile = item.Profile;
            List<object> precompBox =
                profile == null ? null : profile.LabelPrecompBox;
            LabelBandPrecomp precomp = null;
            if (precompBox != null && precompBox.Count > 0)
            {
                precomp = precompBox[0] as LabelBandPrecomp;
            }
            if (precomp == null &&
                profile != null &&
                profile.Spans != null &&
                profile.Spans.Count > 0)
            {
                IList<int> labelIndices = profile.LabelIndices;
                if (labelIndices == null)
                {
                    List<int> derived = new List<int>();
                    if (profile.Left != null)
                    {
                        for (int index = 0;
                             index < profile.Left.Count;
                             index++)
                        {
                            if (profile.Left[index].HasValue)
                            {
                                derived.Add(index);
                            }
                        }
                    }
                    labelIndices = derived;
                    profile.LabelIndices = derived;
                }
                if (labelIndices != null && labelIndices.Count > 0)
                {
                    BandMap spans =
                        BandMap.FromSequence(profile.Spans, true);
                    precomp = _label_band_precomp(
                        spans,
                        labelIndices,
                        profile.MaxBandThickness);
                    if (precompBox == null)
                    {
                        precompBox = new List<object>();
                        profile.LabelPrecompBox = precompBox;
                    }
                    if (precompBox.Count == 0)
                    {
                        precompBox.Add(precomp);
                    }
                    else
                    {
                        precompBox[0] = precomp;
                    }
                }
            }
            BandMap bandMap;
            IList<int> indices;
            double step;
            if (precomp != null &&
                profile != null &&
                profile.Spans != null &&
                profile.Spans.Count > 0)
            {
                bandMap = BandMap.FromSequence(profile.Spans, true);
                indices = precomp.Indices;
                step = profile.Step != 0.0
                    ? profile.Step
                    : PROFILE_STEP;
            }
            else
            {
                List<int> intervalIndices;
                bandMap = _piece_band_intervals_core(
                    item, null, out intervalIndices, out step);
                indices = intervalIndices;
            }
            double clearance = Math.Max(
                1.5,
                Math.Min(3.5, Math.Min(shapeW, shapeH) * 0.05));
            double lowerLimitY = y0 + shapeH * 0.35;
            LabelBandPrecomp bandMeta = precomp;
            if (bandMeta == null)
            {
                bandMeta = _label_band_precomp(bandMap, indices, null);
            }
            double maxBandWidth = bandMeta == null
                ? 0.0
                : bandMeta.MaxBandWidth;
            if (maxBandWidth <= 0.0)
            {
                if (bandMap.IsSequence)
                {
                    for (int rowPos = 0;
                         rowPos < bandMap.Sequence.Count;
                         rowPos++)
                    {
                        List<Span2D> segs = bandMap.Sequence[rowPos];
                        if (segs == null || segs.Count == 0)
                        {
                            continue;
                        }
                        for (int segPos = 0;
                             segPos < segs.Count;
                             segPos++)
                        {
                            double width =
                                segs[segPos].End - segs[segPos].Start;
                            if (width > maxBandWidth)
                            {
                                maxBandWidth = width;
                            }
                        }
                    }
                }
                else if (bandMap.Mapping != null)
                {
                    foreach (KeyValuePair<int, List<Span2D>> pair
                        in bandMap.Mapping)
                    {
                        List<Span2D> segs = pair.Value;
                        if (segs == null || segs.Count == 0)
                        {
                            continue;
                        }
                        for (int segPos = 0;
                             segPos < segs.Count;
                             segPos++)
                        {
                            double width =
                                segs[segPos].End - segs[segPos].Start;
                            if (width > maxBandWidth)
                            {
                                maxBandWidth = width;
                            }
                        }
                    }
                }
            }
            double hScale;
            SearchPosition hPos = _search_orientation(
                origW,
                origH,
                bandMap,
                indices,
                step,
                x0,
                y0,
                shapeH,
                preferred_y,
                clearance,
                bandMeta,
                lowerLimitY,
                maxBandWidth,
                out hScale);
            bool useVertical = false;
            SearchPosition chosenPos = hPos;
            double finalScale = hScale;
            if (shapeH > shapeW * 1.4 &&
                origW > origH * 1.05 &&
                hScale < 0.75)
            {
                double vScale;
                SearchPosition vPos = _search_orientation(
                    origH,
                    origW,
                    bandMap,
                    indices,
                    step,
                    x0,
                    y0,
                    shapeH,
                    preferred_y,
                    clearance,
                    bandMeta,
                    lowerLimitY,
                    maxBandWidth,
                    out vScale);
                if (vPos != null &&
                    (chosenPos == null || vScale > hScale * 1.18))
                {
                    useVertical = true;
                    chosenPos = vPos;
                    finalScale = vScale;
                }
            }
            double cx = 0.0;
            double cy = 0.0;
            if (chosenPos == null)
            {
                bool usedBestRow = false;
                if (indices != null && indices.Count > 0)
                {
                    List<int> lowIndices = new List<int>();
                    for (int index = 0; index < indices.Count; index++)
                    {
                        int bandIndex = indices[index];
                        if (y0 + (bandIndex + 0.5) * step <= lowerLimitY)
                        {
                            lowIndices.Add(bandIndex);
                        }
                    }
                    IList<int> pool = lowIndices.Count > 0
                        ? (IList<int>)lowIndices
                        : indices;
                    int bestBand = pool[0];
                    double bestWidth = -1.0;
                    for (int poolPos = 0;
                         poolPos < pool.Count;
                         poolPos++)
                    {
                        int bandIndex = pool[poolPos];
                        List<Span2D> row =
                            _band_map_row(bandMap, bandIndex);
                        if (row == null)
                        {
                            continue;
                        }
                        for (int segPos = 0;
                             segPos < row.Count;
                             segPos++)
                        {
                            double width =
                                row[segPos].End - row[segPos].Start;
                            if (width > bestWidth)
                            {
                                bestWidth = width;
                                bestBand = bandIndex;
                            }
                        }
                    }
                    List<Span2D> bestRow =
                        _band_map_row(bandMap, bestBand);
                    if (bestRow != null && bestRow.Count > 0)
                    {
                        usedBestRow = true;
                        double segLo = bestRow[0].Start;
                        double segHi = bestRow[0].End;
                        for (int segPos = 1;
                             segPos < bestRow.Count;
                             segPos++)
                        {
                            if (bestRow[segPos].End -
                                    bestRow[segPos].Start >
                                segHi - segLo)
                            {
                                segLo = bestRow[segPos].Start;
                                segHi = bestRow[segPos].End;
                            }
                        }
                        cx = x0 + (segLo + segHi) * 0.5;
                        cy = y0 + (bestBand + 0.5) * step;
                        double spanW = Math.Max(
                            1.0, (segHi - segLo) - 2.0 * clearance);
                        double spanH = Math.Max(
                            1.0,
                            Math.Min(
                                shapeH,
                                Math.Max(step, origH)) -
                            2.0 * clearance);
                        finalScale = Math.Max(
                            0.10,
                            Math.Min(
                                1.0,
                                Math.Min(
                                    (spanW * 0.85) / origW,
                                    (spanH * 0.85) / origH)));
                    }
                }
                if (!usedBestRow)
                {
                    cx = (x0 + x1) * 0.5;
                    cy = y0 + shapeH * 0.20;
                    double spanW =
                        Math.Max(1.0, shapeW - 2.0 * clearance);
                    double spanH =
                        Math.Max(1.0, shapeH - 2.0 * clearance);
                    finalScale = Math.Max(
                        0.10,
                        Math.Min(
                            1.0,
                            Math.Min(
                                (spanW * 0.85) / origW,
                                (spanH * 0.85) / origH)));
                }
            }
            else
            {
                cx = chosenPos.X;
                cy = chosenPos.Y;
            }
            double baseW;
            double baseH;
            double labelRot;
            if (useVertical)
            {
                baseW = origH;
                baseH = origW;
                labelRot = 90.0;
            }
            else
            {
                baseW = origW;
                baseH = origH;
                labelRot = 0.0;
            }
            double finalW = baseW * finalScale;
            double finalH = baseH * finalScale;
            if (!bandMap.IsEmpty &&
                !_verify_label_box_clears_bands(
                    bandMap,
                    step,
                    x0,
                    y0,
                    cx,
                    cy,
                    finalW,
                    finalH,
                    clearance))
            {
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    finalScale *= 0.86;
                    finalW = baseW * finalScale;
                    finalH = baseH * finalScale;
                    if (_verify_label_box_clears_bands(
                        bandMap,
                        step,
                        x0,
                        y0,
                        cx,
                        cy,
                        finalW,
                        finalH,
                        clearance))
                    {
                        break;
                    }
                }
                if (!_verify_label_box_clears_bands(
                    bandMap,
                    step,
                    x0,
                    y0,
                    cx,
                    cy,
                    finalW,
                    finalH,
                    Math.Min(1.0, clearance * 0.5)))
                {
                    finalW = Math.Max(
                        2.0, Math.Min(finalW, shapeW - 2.0));
                    finalH = Math.Max(
                        2.0, Math.Min(finalH, shapeH - 2.0));
                }
            }
            double finalTh = Math.Max(3.0, origTh * finalScale);
            double maxInnerW = Math.Max(0.5, shapeW - 1.0);
            double maxInnerH = Math.Max(0.5, shapeH - 1.0);
            if (finalW > maxInnerW)
            {
                finalW = maxInnerW;
            }
            if (finalH > maxInnerH)
            {
                finalH = maxInnerH;
            }
            double marginX = Math.Min(
                clearance,
                Math.Max(0.0, (shapeW - finalW) * 0.5));
            double marginY = Math.Min(
                clearance,
                Math.Max(0.0, (shapeH - finalH) * 0.5));
            double loCx = x0 + finalW * 0.5 + marginX;
            double hiCx = x1 - finalW * 0.5 - marginX;
            cx = loCx > hiCx
                ? (loCx + hiCx) * 0.5
                : Math.Max(loCx, Math.Min(hiCx, cx));
            double loCy = y0 + finalH * 0.5 + marginY;
            double hiCy = y1 - finalH * 0.5 - marginY;
            cy = loCy > hiCy
                ? (loCy + hiCy) * 0.5
                : Math.Max(loCy, Math.Min(hiCy, cy));
            item.LabelWidth = finalW;
            item.LabelHeight = finalH;
            item.LabelTextHeight = finalTh;
            item.LabelRotation = labelRot;
            item.LabelTarget = new Point2D(cx, cy + finalH * 0.5);
            item.LabelBox = new BBox(
                cx - finalW * 0.5,
                cy - finalH * 0.5,
                cx + finalW * 0.5,
                cy + finalH * 0.5);
            item.LabelInsidePiece = true;
        }

        // V2 Source: src/core/layout/labels.py:850-872 (_group_board_items_by_row)
        public static List<List<BoardItem>> _group_board_items_by_row(
            IList<BoardItem> items)
        {
            List<List<BoardItem>> rows = new List<List<BoardItem>>();
            if (items == null || items.Count == 0)
            {
                return rows;
            }
            List<BoardItem> ordered = new List<BoardItem>(items);
            AlignCollection.StableSort(
                ordered,
                delegate(BoardItem first, BoardItem second)
                {
                    return first.ShapeTarget.Y0.CompareTo(
                        second.ShapeTarget.Y0);
                });
            for (int itemPos = 0; itemPos < ordered.Count; itemPos++)
            {
                BoardItem item = ordered[itemPos];
                BBox shape = item.ShapeTarget;
                double y0 = shape.Y0;
                double h = Math.Max(1.0, shape.Y1 - y0);
                if (rows.Count == 0)
                {
                    List<BoardItem> firstRow = new List<BoardItem>();
                    firstRow.Add(item);
                    rows.Add(firstRow);
                    continue;
                }
                List<BoardItem> currentRow = rows[rows.Count - 1];
                double baseY0 = currentRow[0].ShapeTarget.Y0;
                double minRowH = double.MaxValue;
                for (int rowPos = 0;
                     rowPos < currentRow.Count;
                     rowPos++)
                {
                    BBox rowShape = currentRow[rowPos].ShapeTarget;
                    double rowH = Math.Max(
                        1.0, rowShape.Y1 - rowShape.Y0);
                    if (rowH < minRowH)
                    {
                        minRowH = rowH;
                    }
                }
                double rowTol = Math.Min(
                    180.0, Math.Min(minRowH, h) * 0.35);
                if (y0 - baseY0 <= rowTol)
                {
                    currentRow.Add(item);
                }
                else
                {
                    List<BoardItem> nextRow = new List<BoardItem>();
                    nextRow.Add(item);
                    rows.Add(nextRow);
                }
            }
            return rows;
        }

        // V2 Source: src/core/layout/labels.py:875-894 (_compute_row_baseline_y)
        public static double? _compute_row_baseline_y(
            IList<BoardItem> rowItems)
        {
            if (rowItems == null || rowItems.Count == 0)
            {
                return null;
            }
            List<double> y0s = new List<double>();
            List<double> hs = new List<double>();
            List<double> lhs = new List<double>();
            for (int index = 0; index < rowItems.Count; index++)
            {
                BoardItem item = rowItems[index];
                BBox shape = item.ShapeTarget;
                y0s.Add(shape.Y0);
                hs.Add(Math.Max(1.0, shape.Y1 - shape.Y0));
                double labelHeight = item.LabelHeight != 0.0
                    ? item.LabelHeight
                    : 40.0;
                lhs.Add(Math.Max(10.0, labelHeight));
            }
            y0s.Sort();
            int refIndex = (int)Math.Min(
                y0s.Count - 1,
                Math.Floor(y0s.Count * 0.75));
            double refY0 = y0s[refIndex];
            double minH = hs[0];
            for (int index = 1; index < hs.Count; index++)
            {
                if (hs[index] < minH)
                {
                    minH = hs[index];
                }
            }
            List<double> sortedLhs = new List<double>(lhs);
            sortedLhs.Sort();
            double medLh = sortedLhs[sortedLhs.Count / 2];
            double offsetY = Math.Max(
                medLh * 0.85 + 8.0,
                Math.Min(90.0, minH * 0.14));
            double maxAllowed = double.MaxValue;
            for (int index = 0; index < rowItems.Count; index++)
            {
                BBox shape = rowItems[index].ShapeTarget;
                double allowed = shape.Y0 +
                    Math.Max(1.0, shape.Y1 - shape.Y0) * 0.32;
                if (allowed < maxAllowed)
                {
                    maxAllowed = allowed;
                }
            }
            double targetY = refY0 + offsetY;
            if (targetY > maxAllowed)
            {
                targetY = Math.Max(y0s[0] + 15.0, maxAllowed);
            }
            return targetY;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:746-753 (_layout_pian_features)
        private static string[] _layout_pian_features(LayoutOptions options)
        {
            object raw = options == null
                ? null
                : (object)options.LayoutPianFeatures;
            return LabelsAndProbe.NormalizeCopyFeatures(raw);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:756-759 (_parse_pian_count)
        private static int? _parse_pian_count(
            string label,
            string[] features)
        {
            string text = (label ?? "").Trim();
            if (text.Length == 0)
            {
                return null;
            }
            string[] configured = features;
            if (configured == null)
            {
                configured =
                    LabelsAndProbe.NormalizeCopyFeatures(null);
            }
            if (configured.Length == 0)
            {
                return null;
            }
            List<string> ordered = new List<string>(configured);
            AlignCollection.StableSort(
                ordered,
                delegate(string first, string second)
                {
                    int lengthCompare =
                        second.Length.CompareTo(first.Length);
                    if (lengthCompare != 0)
                    {
                        return lengthCompare;
                    }
                    return string.CompareOrdinal(
                        first.ToLowerInvariant(),
                        second.ToLowerInvariant());
                });
            for (int index = 0; index < ordered.Count; index++)
            {
                string feature = ordered[index];
                Regex pattern = new Regex(
                    "\\s*[-－_—]+\\s*(\\d+)\\s*(" +
                    Regex.Escape(feature) + ")\\s*$",
                    RegexOptions.IgnoreCase |
                    RegexOptions.CultureInvariant);
                Match match = pattern.Match(text);
                if (!match.Success)
                {
                    continue;
                }
                int count;
                if (!int.TryParse(
                    match.Groups[1].Value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out count))
                {
                    bool positive = false;
                    string digits = match.Groups[1].Value;
                    for (int digitPos = 0;
                         digitPos < digits.Length;
                         digitPos++)
                    {
                        if (digits[digitPos] != '0')
                        {
                            positive = true;
                            break;
                        }
                    }
                    if (!positive)
                    {
                        return null;
                    }
                    return int.MaxValue;
                }
                if (count < 1)
                {
                    return null;
                }
                return count;
            }
            return null;
        }

        // V2 Source: src/core/layout/labels.py:897-908 (_board_has_pian_items)
        public static bool _board_has_pian_items(
            BoardState board,
            LayoutOptions options)
        {
            if (board == null) return false;
            string[] features = _layout_pian_features(options);
            if (board.Items != null)
            {
                for (int itemPos = 0; itemPos < board.Items.Count; itemPos++)
                {
                    BoardItem item = board.Items[itemPos];
                    if (_optional_bool(item, "PianExpanded")) return true;
                    if (!string.IsNullOrEmpty(
                        (_optional_string(item, "PianSourceKey") ?? "").Trim()))
                        return true;
                    if (_parse_pian_count(
                        _optional_string(item, "PianSourceLabel"),
                        features).HasValue) return true;
                    if (_parse_pian_count(item.Label, features).HasValue)
                        return true;
                }
            }
            return !string.IsNullOrEmpty(
                (board.PianSourceKey ?? "").Trim());
        }

        // V2 Source: src/core/layout/labels.py:911-951 (_build_board_footer_lines)
        public static List<BoardFooterLine> _build_board_footer_lines(
            BoardState board,
            LayoutOptions options)
        {
            return _build_board_footer_lines(
                board, options, _optional_int(board, "RepeatCount"));
        }

        // V2 Source: src/core/layout/labels.py:911-951 (_build_board_footer_lines)
        public static List<BoardFooterLine> _build_board_footer_lines(
            BoardState board,
            LayoutOptions options,
            int repeatCount)
        {
            if (board == null)
            {
                throw new ArgumentNullException("board");
            }
            bool hasCopy = _board_has_pian_items(board, options);
            string quantityText = options == null ||
                options.Quantity == null
                ? ""
                : options.Quantity.Trim();
            if (hasCopy)
            {
                quantityText = (repeatCount > 1
                    ? repeatCount
                    : 1).ToString(CultureInfo.InvariantCulture);
            }
            string[] kinds = new string[]
            {
                "material", "quantity", "customer"
            };
            string[] values = new string[]
            {
                options == null || options.Material == null
                    ? ""
                    : options.Material.Trim(),
                quantityText,
                options == null || options.Customer == null
                    ? ""
                    : options.Customer.Trim()
            };
            List<string> activeKinds = new List<string>();
            List<string> activeTexts = new List<string>();
            for (int index = 0; index < kinds.Length; index++)
            {
                if (!string.IsNullOrEmpty(values[index]))
                {
                    activeKinds.Add(kinds[index]);
                    activeTexts.Add(values[index]);
                }
            }
            if (hasCopy && repeatCount > 1)
            {
                activeKinds.Add("repeat");
                activeTexts.Add(
                    "重复: " +
                    repeatCount.ToString(CultureInfo.InvariantCulture) +
                    "套");
            }
            List<BoardFooterLine> lines = new List<BoardFooterLine>();
            if (activeKinds.Count == 0)
            {
                return lines;
            }
            BBox box = board.Box;
            double boardW = Math.Max(100.0, box.X1 - box.X0);
            double maxLineW = boardW * 0.92;
            double cx = (box.X0 + box.X1) / 2.0;
            double baseH = Math.Max(60.0, Math.Min(180.0, boardW * 0.11));
            double labelGap = options == null
                ? LABEL_GAP
                : options.LabelGap;
            double topGap = Math.Max(labelGap, baseH * 0.35);
            double y = box.Y0 - topGap;
            for (int index = 0; index < activeKinds.Count; index++)
            {
                string kind = activeKinds[index];
                string text = activeTexts[index];
                double estUnits = _estimate_text_width_units(text);
                double lineH = baseH;
                if (estUnits * lineH > maxLineW)
                {
                    lineH = Math.Max(24.0, maxLineW / estUnits);
                }
                lines.Add(new BoardFooterLine(
                    kind, text, cx, y, lineH, maxLineW, 7));
                y -= lineH + Math.Max(18.0, lineH * 0.35);
            }
            return lines;
        }

        // V2 Source: src/core/layout/labels.py:954-961 (_place_board_labels)
        public static List<BoardFooterLine> _place_board_labels(
            BoardState board,
            LayoutOptions options)
        {
            return _place_board_labels(
                board, options, _optional_int(board, "RepeatCount"));
        }

        // V2 Source: src/core/layout/labels.py:954-961 (_place_board_labels)
        public static List<BoardFooterLine> _place_board_labels(
            BoardState board,
            LayoutOptions options,
            int repeatCount)
        {
            if (board == null)
            {
                throw new ArgumentNullException("board");
            }
            List<List<BoardItem>> rows =
                _group_board_items_by_row(board.Items);
            for (int rowPos = 0; rowPos < rows.Count; rowPos++)
            {
                List<BoardItem> rowItems = rows[rowPos];
                double? rowY = _compute_row_baseline_y(rowItems);
                for (int itemPos = 0;
                     itemPos < rowItems.Count;
                     itemPos++)
                {
                    _place_item_label_inside(
                        rowItems[itemPos], rowY);
                }
            }
            List<BoardFooterLine> footerLines =
                _build_board_footer_lines(board, options, repeatCount);
            board.FooterLines = new List<string>();
            for (int index = 0; index < footerLines.Count; index++)
            {
                board.FooterLines.Add(footerLines[index].Text);
            }
            return footerLines;
        }
    }
}
