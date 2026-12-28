using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class ProfileAndFrontier
    {
        // V2 Source: src/core/layout/options_and_pieces.py:95-131 (layout constants)
        public const double PROFILE_STEP = 1.5;
        public const double PROFILE_SAFETY = 0.75;
        public const int PROFILE_TRIALS = 16;
        public const double EPS = 1.0e-6;

        // V2 Source: src/core/layout/profile_and_frontier.py:480-491 (caches and limits)
        public static readonly Dictionary<KernelCacheKey, List<KernelBand>> _KERNEL_CACHE =
            new Dictionary<KernelCacheKey, List<KernelBand>>();
        public static readonly Dictionary<KernelSignature, List<KernelWorkItem>> _KERNEL_WORK_CACHE =
            new Dictionary<KernelSignature, List<KernelWorkItem>>();
        public static readonly object _KERNEL_WORK_CACHE_LOCK = new object();
        public const int _KERNEL_WORK_CACHE_LIMIT = 512;
        public static readonly Dictionary<BaseCandidateKey, List<int>> _BASE_CANDIDATE_CACHE =
            new Dictionary<BaseCandidateKey, List<int>>();
        private static readonly object _BASE_CANDIDATE_CACHE_LOCK = new object();
        public const int _BASE_CANDIDATE_CACHE_LIMIT = 512;
        public static readonly OrderedCache<GlobalDilationKey, GlobalDilationEntry> _GLOBAL_DILATION_CACHE =
            new OrderedCache<GlobalDilationKey, GlobalDilationEntry>();
        public static readonly OrderedCache<ProfileCacheKey, PieceProfile> _PIECE_PROFILE_CACHE =
            new OrderedCache<ProfileCacheKey, PieceProfile>();
        public static readonly OrderedCache<ProfileSourceCacheKey, ProfileSourceCacheEntry> _PIECE_PROFILE_SOURCE_CACHE =
            new OrderedCache<ProfileSourceCacheKey, ProfileSourceCacheEntry>();
        public static readonly OrderedCache<string, object> _LABEL_WINDOW_CACHE =
            new OrderedCache<string, object>();
        public static readonly object _MIN_LEGAL_CACHE_MISS = new object();
        public const int _DILATION_CACHE_LIMIT = 256;
        public const int _PIECE_PROFILE_CACHE_LIMIT = 384;
        public const int _LABEL_WINDOW_CACHE_LIMIT = 256;
        public const int _PROFILE_SUBCACHE_LIMIT = 4;

        // V2 Source: src/core/layout/profile_and_frontier.py:19-27 (_profile_clearance)
        public static double _profile_clearance(
            double pieceGap,
            double extraSafety)
        {
            double gap = pieceGap == 0.0 ? 0.0 : pieceGap;
            double extraValue = extraSafety == 0.0 ? 0.0 : extraSafety;
            double extra = Math.Max(0.0, extraValue);
            if (gap <= EPS && extra <= EPS)
            {
                return 0.0;
            }
            if (gap <= EPS)
            {
                return extra;
            }
            return gap + Math.Min(PROFILE_SAFETY, gap) + extra;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:19-27 (_profile_clearance)
        public static double _profile_clearance(double pieceGap)
        {
            return _profile_clearance(pieceGap, 0.0);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans)
        public static List<Span2D> _merge_x_spans(
            IList<Span2D> rawSpans,
            double tol,
            bool orderedPairs)
        {
            List<Span2D> result = new List<Span2D>();
            if (rawSpans == null || rawSpans.Count == 0)
            {
                return result;
            }
            if (rawSpans.Count == 1)
            {
                double a = rawSpans[0].Start;
                double b = rawSpans[0].End;
                if (b >= a)
                {
                    result.Add(new Span2D(a, b));
                }
                else
                {
                    result.Add(new Span2D(b, a));
                }
                return result;
            }
            if (rawSpans.Count == 2)
            {
                double a0 = rawSpans[0].Start;
                double a1 = rawSpans[0].End;
                double b0 = rawSpans[1].Start;
                double b1 = rawSpans[1].End;
                Span2D first = a0 <= a1
                    ? new Span2D(a0, a1)
                    : new Span2D(a1, a0);
                Span2D second = b0 <= b1
                    ? new Span2D(b0, b1)
                    : new Span2D(b1, b0);
                if (first.Start > second.Start ||
                    (first.Start == second.Start && first.End > second.End))
                {
                    Span2D swap = first;
                    first = second;
                    second = swap;
                }
                if (second.Start <= first.End + tol)
                {
                    result.Add(new Span2D(
                        first.Start,
                        Math.Max(first.End, second.End)));
                }
                else
                {
                    result.Add(first);
                    result.Add(second);
                }
                return result;
            }
            List<Span2D> ordered = new List<Span2D>();
            for (int index = 0; index < rawSpans.Count; index++)
            {
                Span2D span = rawSpans[index];
                if (!orderedPairs && span.Start > span.End)
                {
                    double swap = span.Start;
                    span.Start = span.End;
                    span.End = swap;
                }
                ordered.Add(span);
            }
            AlignCollection.StableSort(ordered,
                delegate(Span2D first, Span2D second)
                {
                    int compare = first.Start.CompareTo(second.Start);
                    if (compare != 0)
                    {
                        return compare;
                    }
                    return first.End.CompareTo(second.End);
                });
            result.Add(ordered[0]);
            for (int index = 1; index < ordered.Count; index++)
            {
                Span2D span = ordered[index];
                Span2D previous = result[result.Count - 1];
                if (span.Start <= previous.End + tol)
                {
                    if (span.End > previous.End)
                    {
                        result[result.Count - 1] =
                            new Span2D(previous.Start, span.End);
                    }
                }
                else
                {
                    result.Add(span);
                }
            }
            return result;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans)
        public static List<Span2D> _merge_x_spans(IList<Span2D> rawSpans)
        {
            return _merge_x_spans(rawSpans, 1.0e-6, false);
        }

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

        // V2 Source: src/core/layout/profile_and_frontier.py:386-388 (probe band tail equality)
        private static bool BandLeftEquals(BandLeft first, BandLeft second)
        {
            return first.Index == second.Index && first.Left == second.Left;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:389-391 (probe full band tail equality)
        private static bool BandFullEquals(BandFull first, BandFull second)
        {
            return first.Index == second.Index &&
                first.Left == second.Left &&
                first.Right == second.Right;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:364-366 (probe multi-fast tail equality)
        private static bool BandMultiFastEquals(
            BandMultiFast first,
            BandMultiFast second)
        {
            if (first.Index != second.Index ||
                first.Widest != second.Widest ||
                first.IsSingle != second.IsSingle ||
                first.Lo != second.Lo ||
                first.Hi != second.Hi ||
                first.Segments.Count != second.Segments.Count)
            {
                return false;
            }
            for (int index = 0; index < first.Segments.Count; index++)
            {
                if (!first.Segments[index].Equals(second.Segments[index]))
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:99-104 (_piece_profile source identity)
        private static bool PointSetsReferenceEqual(
            List<List<Point2D>> held,
            List<List<Point2D>> current)
        {
            if (held.Count != current.Count)
            {
                return false;
            }
            for (int index = 0; index < held.Count; index++)
            {
                if (!object.ReferenceEquals(held[index], current[index]))
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:62-455 (_piece_profile)
        public static PieceProfile _piece_profile(
            LayoutPiece piece,
            Dictionary<string, List<Point2D>> vertices,
            double step,
            bool forceBBox)
        {
            BBox box = piece.RotatedBBox;
            double width = Math.Max(0.0, box.X1 - box.X0);
            double boxHeight = Math.Max(0.0, box.Y1 - box.Y0);
            double invStep = 1.0 / step;
            double cosine = Math.Cos(piece.RotationAngle);
            double sine = Math.Sin(piece.RotationAngle);
            double pivotX = piece.RotationPoint.X;
            double pivotY = piece.RotationPoint.Y;
            List<List<Point2D>> pointSets = new List<List<Point2D>>();
            List<List<Point2D>> loops = new List<List<Point2D>>();
            ProfileSourceCacheKey sourceKey = null;
            if (!forceBBox)
            {
                try
                {
                    pointSets = SpatialAndGeometry.MemberPointSets(
                        piece.Members, vertices, 0.15);
                }
                catch (ArgumentException)
                {
                    pointSets.Clear();
                }
                catch (KeyNotFoundException)
                {
                    pointSets.Clear();
                }
                catch (IndexOutOfRangeException)
                {
                    pointSets.Clear();
                }
                catch (ArithmeticException)
                {
                    pointSets.Clear();
                }
                catch (InvalidOperationException)
                {
                    pointSets.Clear();
                }
                List<PointSetIdentity> pointIdentities =
                    new List<PointSetIdentity>();
                for (int index = 0; index < pointSets.Count; index++)
                {
                    pointIdentities.Add(new PointSetIdentity(
                        pointSets[index], pointSets[index].Count));
                }
                sourceKey = new ProfileSourceCacheKey();
                sourceKey.PointSets = pointIdentities;
                sourceKey.RotationAngle = piece.RotationAngle;
                sourceKey.PivotX = pivotX;
                sourceKey.PivotY = pivotY;
                sourceKey.Box = box;
                sourceKey.Step = step;
                sourceKey.ForceBBox = forceBBox;
                ProfileSourceCacheEntry sourceCached;
                if (_PIECE_PROFILE_SOURCE_CACHE.TryGetValue(
                        sourceKey, out sourceCached))
                {
                    if (PointSetsReferenceEqual(
                            sourceCached.HeldPoints, pointSets))
                    {
                        _PIECE_PROFILE_SOURCE_CACHE.MoveToEnd(sourceKey);
                        return sourceCached.Profile.ShallowCopy();
                    }
                }
                for (int setIndex = 0; setIndex < pointSets.Count; setIndex++)
                {
                    List<Point2D> pointSet = pointSets[setIndex];
                    if (pointSet.Count < 2)
                    {
                        continue;
                    }
                    double boxX = box.X0;
                    double boxY = box.Y0;
                    List<Point2D> loop = new List<Point2D>(pointSet.Count);
                    for (int pointIndex = 0;
                         pointIndex < pointSet.Count;
                         pointIndex++)
                    {
                        Point2D point = pointSet[pointIndex];
                        double x = pivotX +
                            (point.X - pivotX) * cosine -
                            (point.Y - pivotY) * sine - boxX;
                        double y = pivotY +
                            (point.X - pivotX) * sine +
                            (point.Y - pivotY) * cosine - boxY;
                        loop.Add(new Point2D(x, y));
                    }
                    loops.Add(loop);
                }
            }
            if (loops.Count == 0)
            {
                List<Point2D> fallback = new List<Point2D>();
                fallback.Add(new Point2D(0.0, 0.0));
                fallback.Add(new Point2D(width, 0.0));
                fallback.Add(new Point2D(width, boxHeight));
                fallback.Add(new Point2D(0.0, boxHeight));
                loops.Add(fallback);
            }
            ProfileCacheKey cacheKey =
                new ProfileCacheKey(loops, step, forceBBox);
            PieceProfile cachedProfile;
            if (_PIECE_PROFILE_CACHE.TryGetValue(cacheKey, out cachedProfile))
            {
                _PIECE_PROFILE_CACHE.MoveToEnd(cacheKey);
                return cachedProfile.ShallowCopy();
            }

            double height = 0.0;
            for (int loopIndex = 0; loopIndex < loops.Count; loopIndex++)
            {
                List<Point2D> loop = loops[loopIndex];
                for (int pointIndex = 0;
                     pointIndex < loop.Count;
                     pointIndex++)
                {
                    double py = loop[pointIndex].Y;
                    if (py > height)
                    {
                        height = py;
                    }
                }
            }
            if (height <= 0.0)
            {
                height = boxHeight;
            }
            int count = (int)Math.Ceiling(height * invStep) + 2;
            List<List<double>> crossings = new List<List<double>>(count);
            List<List<Span2D>> envSpans = new List<List<Span2D>>(count);
            for (int index = 0; index < count; index++)
            {
                crossings.Add(new List<double>());
                envSpans.Add(new List<Span2D>());
            }
            double halfStep = 0.5 * step;
            int maxBandIdx = count - 1;

            for (int loopIndex = 0; loopIndex < loops.Count; loopIndex++)
            {
                List<Point2D> loop = loops[loopIndex];
                int total = loop.Count;
                if (total < 2)
                {
                    continue;
                }
                Point2D prev = loop[total - 1];
                double x1 = prev.X;
                double y1 = prev.Y;
                for (int index = 0; index < total; index++)
                {
                    Point2D end = loop[index];
                    double x2 = end.X;
                    double y2 = end.Y;
                    double dy = y1 - y2;
                    if (dy < 1.0e-12 && dy > -1.0e-12)
                    {
                        int b = (int)Math.Floor(y1 * invStep + 1.0e-9);
                        if (b >= 0 && b < count)
                        {
                            if (x1 < x2)
                            {
                                envSpans[b].Add(new Span2D(x1, x2));
                            }
                            else
                            {
                                envSpans[b].Add(new Span2D(x2, x1));
                            }
                        }
                        x1 = x2;
                        y1 = y2;
                        continue;
                    }
                    double low;
                    double high;
                    double lowX;
                    double highX;
                    if (y1 < y2)
                    {
                        low = y1;
                        high = y2;
                        lowX = x1;
                        highX = x2;
                    }
                    else
                    {
                        low = y2;
                        high = y1;
                        lowX = x2;
                        highX = x1;
                    }
                    x1 = x2;
                    y1 = y2;
                    double dyInv = 1.0 / (high - low);
                    double dxSeg = highX - lowX;
                    double stepDx = dxSeg * (step * dyInv);
                    double halfStepDx = 0.5 * stepDx;
                    int envStart = (int)Math.Floor(low * invStep);
                    if (envStart < 0)
                    {
                        envStart = 0;
                    }
                    int envEnd = (int)Math.Floor(high * invStep);
                    if (envEnd > maxBandIdx)
                    {
                        envEnd = maxBandIdx;
                    }
                    double bandY = envStart * step;
                    double xAtBand =
                        lowX + dxSeg * ((bandY - low) * dyInv);
                    if (envStart == envEnd)
                    {
                        double nextY = bandY + step;
                        double ya = low >= bandY ? low : bandY;
                        double yb = high <= nextY ? high : nextY;
                        if (yb >= ya)
                        {
                            double xa = ya == low ? lowX : xAtBand;
                            double xb = yb == high
                                ? highX
                                : (xAtBand + stepDx);
                            envSpans[envStart].Add(xa <= xb
                                ? new Span2D(xa, xb)
                                : new Span2D(xb, xa));
                        }
                        double yMid = bandY + halfStep;
                        if (low <= yMid && yMid < high)
                        {
                            crossings[envStart].Add(
                                xAtBand + halfStepDx);
                        }
                    }
                    else
                    {
                        double nextY = bandY + step;
                        double xAtNext = xAtBand + stepDx;
                        double ya = low >= bandY ? low : bandY;
                        double yb = high <= nextY ? high : nextY;
                        if (yb >= ya)
                        {
                            double xa = ya == low ? lowX : xAtBand;
                            double xb = yb == high
                                ? highX
                                : xAtNext;
                            envSpans[envStart].Add(xa <= xb
                                ? new Span2D(xa, xb)
                                : new Span2D(xb, xa));
                        }
                        double yMid = bandY + halfStep;
                        if (low <= yMid && yMid < high)
                        {
                            crossings[envStart].Add(
                                xAtBand + halfStepDx);
                        }

                        double xCur = xAtNext;
                        if (stepDx >= 0.0)
                        {
                            for (int pos = envStart + 1;
                                 pos < envEnd;
                                 pos++)
                            {
                                double xNext = xCur + stepDx;
                                envSpans[pos].Add(
                                    new Span2D(xCur, xNext));
                                crossings[pos].Add(
                                    xCur + halfStepDx);
                                xCur = xNext;
                            }
                        }
                        else
                        {
                            for (int pos = envStart + 1;
                                 pos < envEnd;
                                 pos++)
                            {
                                double xNext = xCur + stepDx;
                                envSpans[pos].Add(
                                    new Span2D(xNext, xCur));
                                crossings[pos].Add(
                                    xCur + halfStepDx);
                                xCur = xNext;
                            }
                        }

                        bandY = envEnd * step;
                        nextY = bandY + step;
                        ya = low >= bandY ? low : bandY;
                        yb = high <= nextY ? high : nextY;
                        if (yb >= ya)
                        {
                            double xa = ya == low ? lowX : xCur;
                            double xb = yb == high
                                ? highX
                                : (xCur + stepDx);
                            envSpans[envEnd].Add(xa <= xb
                                ? new Span2D(xa, xb)
                                : new Span2D(xb, xa));
                        }
                        yMid = bandY + halfStep;
                        if (low <= yMid && yMid < high)
                        {
                            crossings[envEnd].Add(
                                xCur + halfStepDx);
                        }
                    }
                    int vb = (int)Math.Floor(low * invStep + 1.0e-9);
                    if (vb >= 0 && vb < count)
                    {
                        envSpans[vb].Add(new Span2D(lowX, lowX));
                    }
                    vb = (int)Math.Floor(high * invStep + 1.0e-9);
                    if (vb >= 0 && vb < count)
                    {
                        envSpans[vb].Add(new Span2D(highX, highX));
                    }
                }
            }

            List<List<Span2D>> spans =
                new List<List<Span2D>>(count);
            List<double?> left = new List<double?>(count);
            List<double?> right = new List<double?>(count);
            for (int index = 0; index < count; index++)
            {
                spans.Add(new List<Span2D>());
                left.Add(null);
                right.Add(null);
            }
            bool hasMulti = false;
            for (int band = 0; band < count; band++)
            {
                List<double> xs = crossings[band];
                List<Span2D> envRow = envSpans[band];
                if (xs.Count == 0 && envRow.Count == 0)
                {
                    continue;
                }
                List<Span2D> merged = null;
                if (xs.Count == 2 && envRow.Count == 1)
                {
                    double lo = xs[0] <= xs[1] ? xs[0] : xs[1];
                    double hi = xs[0] <= xs[1] ? xs[1] : xs[0];
                    Span2D envSpan = envRow[0];
                    if (envSpan.End + 1.0e-4 >= lo &&
                        envSpan.Start - 1.0e-4 <= hi)
                    {
                        if (envSpan.Start < lo)
                        {
                            lo = envSpan.Start;
                        }
                        if (envSpan.End > hi)
                        {
                            hi = envSpan.End;
                        }
                        merged = new List<Span2D>();
                        merged.Add(new Span2D(lo, hi));
                    }
                }
                else if (xs.Count == 2)
                {
                    double lo = xs[0] <= xs[1] ? xs[0] : xs[1];
                    double hi = xs[0] <= xs[1] ? xs[1] : xs[0];
                    bool overlaps = true;
                    for (int spanIndex = 0;
                         spanIndex < envRow.Count;
                         spanIndex++)
                    {
                        Span2D envSpan = envRow[spanIndex];
                        if (envSpan.End + 1.0e-4 < lo ||
                            envSpan.Start - 1.0e-4 > hi)
                        {
                            overlaps = false;
                            break;
                        }
                        if (envSpan.Start < lo)
                        {
                            lo = envSpan.Start;
                        }
                        if (envSpan.End > hi)
                        {
                            hi = envSpan.End;
                        }
                    }
                    if (overlaps)
                    {
                        merged = new List<Span2D>();
                        merged.Add(new Span2D(lo, hi));
                    }
                }
                else if (xs.Count == 0 && envRow.Count == 1)
                {
                    merged = new List<Span2D>();
                    merged.Add(envRow[0]);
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
                        if ((xs.Count & 1) != 0)
                        {
                            double lastX = xs[xs.Count - 1];
                            raw.Add(new Span2D(lastX, lastX));
                        }
                    }
                    if (raw.Count == 0)
                    {
                        continue;
                    }
                    merged = _merge_x_spans(raw, 1.0e-4, true);
                }
                if (merged == null || merged.Count == 0)
                {
                    continue;
                }
                spans[band] = merged;
                left[band] = merged[0].Start;
                right[band] = merged[merged.Count - 1].End;
                if (merged.Count >= 2)
                {
                    hasMulti = true;
                }
            }

            List<int> activeIndices = new List<int>();
            for (int index = 0; index < left.Count; index++)
            {
                if (left[index].HasValue)
                {
                    activeIndices.Add(index);
                }
            }
            List<BandLeft> bands = new List<BandLeft>();
            for (int index = 0; index < activeIndices.Count; index++)
            {
                int bandIndex = activeIndices[index];
                bands.Add(new BandLeft(
                    bandIndex, left[bandIndex].Value));
            }
            if (bands.Count == 0)
            {
                int lastFallback = Math.Max(
                    0,
                    Math.Min(
                        count - 1,
                        (int)Math.Ceiling(boxHeight / step)));
                for (int band = 0; band <= lastFallback; band++)
                {
                    left[band] = 0.0;
                    right[band] = width;
                    List<Span2D> fallbackSpan = new List<Span2D>();
                    fallbackSpan.Add(new Span2D(0.0, width));
                    spans[band] = fallbackSpan;
                }
                for (int band = 0; band <= lastFallback; band++)
                {
                    bands.Add(new BandLeft(band, 0.0));
                }
            }
            List<BandFull> bandsFull = new List<BandFull>();
            for (int index = 0; index < left.Count; index++)
            {
                if (left[index].HasValue)
                {
                    bandsFull.Add(new BandFull(
                        index, left[index].Value, right[index].Value));
                }
            }
            List<BandMulti> bandsMulti = new List<BandMulti>();
            for (int index = 0; index < spans.Count; index++)
            {
                if (spans[index].Count > 0)
                {
                    bandsMulti.Add(new BandMulti(index, spans[index]));
                }
            }
            List<BandMultiFast> bandsMultiFast = null;
            List<BandMultiFast> probeMultiFast = null;
            MinLegalRows minRowsFull = null;
            MinLegalRows minRowsProbe = null;
            double maxBandThickness = 0.0;
            double profileArea = 0.0;
            if (hasMulti)
            {
                bandsMultiFast = new List<BandMultiFast>();
                List<int> minIndices = new List<int>();
                List<double> minWidths = new List<double>();
                List<bool> minSingles = new List<bool>();
                List<double> minLos = new List<double>();
                List<double> minHis = new List<double>();
                List<List<Span2D>> minRows =
                    new List<List<Span2D>>();
                for (int multiIndex = 0;
                     multiIndex < bandsMulti.Count;
                     multiIndex++)
                {
                    BandMulti bandMulti = bandsMulti[multiIndex];
                    List<Span2D> segs = bandMulti.Segments;
                    double widest = 0.0;
                    double rowThick = 0.0;
                    for (int segIndex = 0;
                         segIndex < segs.Count;
                         segIndex++)
                    {
                        double widthSeg = segs[segIndex].End -
                            segs[segIndex].Start;
                        if (widthSeg > 0.0)
                        {
                            rowThick += widthSeg;
                            if (widthSeg > maxBandThickness)
                            {
                                maxBandThickness = widthSeg;
                            }
                        }
                        if (widthSeg > widest)
                        {
                            widest = widthSeg;
                        }
                    }
                    Span2D first = segs[0];
                    Span2D last = segs[segs.Count - 1];
                    bool isSingle = segs.Count == 1;
                    List<Span2D> segsCopy = new List<Span2D>(segs);
                    bandsMultiFast.Add(new BandMultiFast(
                        bandMulti.Index,
                        widest,
                        isSingle,
                        first.Start,
                        last.End,
                        segsCopy));
                    minIndices.Add(bandMulti.Index);
                    minWidths.Add(widest);
                    minSingles.Add(isSingle);
                    minLos.Add(first.Start);
                    minHis.Add(last.End);
                    minRows.Add(segsCopy);
                    profileArea += rowThick;
                }
                probeMultiFast = SliceEvery8(bandsMultiFast);
                if (bandsMultiFast.Count > 0 &&
                    !BandMultiFastEquals(
                        probeMultiFast[probeMultiFast.Count - 1],
                        bandsMultiFast[bandsMultiFast.Count - 1]))
                {
                    probeMultiFast.Add(
                        bandsMultiFast[bandsMultiFast.Count - 1]);
                }
                minRowsFull = new MinLegalRows(
                    minIndices,
                    minWidths,
                    minSingles,
                    minLos,
                    minHis,
                    minRows);
                List<int> probeIndices = new List<int>();
                List<double> probeWidths = new List<double>();
                List<bool> probeSingles = new List<bool>();
                List<double> probeLos = new List<double>();
                List<double> probeHis = new List<double>();
                List<List<Span2D>> probeRows =
                    new List<List<Span2D>>();
                for (int index = 0; index < probeMultiFast.Count; index++)
                {
                    BandMultiFast row = probeMultiFast[index];
                    probeIndices.Add(row.Index);
                    probeWidths.Add(row.Widest);
                    probeSingles.Add(row.IsSingle);
                    probeLos.Add(row.Lo);
                    probeHis.Add(row.Hi);
                    probeRows.Add(row.Segments);
                }
                minRowsProbe = new MinLegalRows(
                    probeIndices,
                    probeWidths,
                    probeSingles,
                    probeLos,
                    probeHis,
                    probeRows);
            }
            else
            {
                for (int index = 0; index < bandsFull.Count; index++)
                {
                    double widthSeg = bandsFull[index].Right -
                        bandsFull[index].Left;
                    if (widthSeg > 0.0)
                    {
                        profileArea += widthSeg;
                        if (widthSeg > maxBandThickness)
                        {
                            maxBandThickness = widthSeg;
                        }
                    }
                }
            }
            List<BandLeft> probeBands = SliceEvery8(bands);
            if (bands.Count > 0 &&
                !BandLeftEquals(
                    probeBands[probeBands.Count - 1],
                    bands[bands.Count - 1]))
            {
                probeBands.Add(bands[bands.Count - 1]);
            }
            List<BandFull> probeFull = SliceEvery8(bandsFull);
            if (bandsFull.Count > 0 &&
                !BandFullEquals(
                    probeFull[probeFull.Count - 1],
                    bandsFull[bandsFull.Count - 1]))
            {
                probeFull.Add(bandsFull[bandsFull.Count - 1]);
            }
            List<BandMulti> probeMulti = SliceEvery8(bandsMulti);
            if (bandsMulti.Count > 0 &&
                !BandMultiEquals(
                    probeMulti[probeMulti.Count - 1],
                    bandsMulti[bandsMulti.Count - 1]))
            {
                probeMulti.Add(bandsMulti[bandsMulti.Count - 1]);
            }
            profileArea *= step;
            bool isNonrect = hasMulti;
            if (!isNonrect && bandsFull.Count > 0)
            {
                double lo0 = bandsFull[0].Left;
                double hi0 = bandsFull[0].Right;
                for (int index = 0; index < bandsFull.Count; index++)
                {
                    if (Math.Abs(bandsFull[index].Left - lo0) > 1.0 ||
                        Math.Abs(bandsFull[index].Right - hi0) > 1.0)
                    {
                        isNonrect = true;
                        break;
                    }
                }
            }
            List<int> stepEdges = new List<int>();
            if (bandsFull.Count > 1)
            {
                int lastEdge = -4;
                int prevIdx = bandsFull[0].Index;
                double prevLo = bandsFull[0].Left;
                double prevHi = bandsFull[0].Right;
                for (int index = 1; index < bandsFull.Count; index++)
                {
                    int bIdx = bandsFull[index].Index;
                    double bLo = bandsFull[index].Left;
                    double bHi = bandsFull[index].Right;
                    if (bIdx - prevIdx > 1 ||
                        Math.Abs(bLo - prevLo) > 5.0 ||
                        Math.Abs(bHi - prevHi) > 5.0)
                    {
                        if (bIdx - lastEdge >= 3)
                        {
                            stepEdges.Add(bIdx);
                            lastEdge = bIdx;
                        }
                    }
                    prevIdx = bIdx;
                    prevLo = bLo;
                    prevHi = bHi;
                }
            }
            PieceProfile profile = new PieceProfile();
            profile.Left = left;
            profile.Right = right;
            profile.Spans = spans;
            profile.HasMulti = hasMulti;
            profile.Step = step;
            profile.Bands = bands;
            profile.BandsFull = bandsFull;
            profile.BandsMulti = bandsMulti;
            profile.ProbeBands = probeBands;
            profile.ProbeFull = probeFull;
            profile.ProbeMulti = probeMulti;
            profile.BandsMultiFast = bandsMultiFast;
            profile.ProbeMultiFast = probeMultiFast;
            profile.MinLegalRowsFull = minRowsFull;
            profile.MinLegalRowsProbe = minRowsProbe;
            profile.LastBand = bands.Count > 0
                ? bands[bands.Count - 1].Index
                : -1;
            profile.MaxBandThickness = maxBandThickness;
            profile.ProfileArea = profileArea;
            profile.IsNonrect = isNonrect;
            profile.StepEdges = stepEdges;
            profile.LabelPrecompBox = new List<object>();
            profile.LabelPrecompBox.Add(null);
            profile.LabelIndices = new List<int>(activeIndices);
            profile.LocalDilationCache =
                new OrderedCache<DilationCacheKey, DilationResult>();
            profile.BandDenseCache =
                new OrderedCache<object, object>();
            profile.DilationGeometryKey =
                new GeometryKey(left, right, spans);
            _PIECE_PROFILE_CACHE.Set(cacheKey, profile);
            _PIECE_PROFILE_CACHE.MoveToEnd(cacheKey);
            while (_PIECE_PROFILE_CACHE.Count > _PIECE_PROFILE_CACHE_LIMIT)
            {
                ProfileCacheKey evictedKey;
                PieceProfile evictedProfile;
                _PIECE_PROFILE_CACHE.PopOldest(
                    out evictedKey, out evictedProfile);
            }
            if (!forceBBox)
            {
                ProfileSourceCacheEntry sourceEntry =
                    new ProfileSourceCacheEntry();
                sourceEntry.HeldPoints = pointSets;
                sourceEntry.Profile = profile;
                _PIECE_PROFILE_SOURCE_CACHE.Set(sourceKey, sourceEntry);
                _PIECE_PROFILE_SOURCE_CACHE.MoveToEnd(sourceKey);
                while (_PIECE_PROFILE_SOURCE_CACHE.Count >
                    _PIECE_PROFILE_CACHE_LIMIT)
                {
                    ProfileSourceCacheKey evictedSourceKey;
                    ProfileSourceCacheEntry evictedSourceEntry;
                    _PIECE_PROFILE_SOURCE_CACHE.PopOldest(
                        out evictedSourceKey,
                        out evictedSourceEntry);
                }
            }
            return profile.ShallowCopy();
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:392-394 (probe multi tail equality)
        private static bool BandMultiEquals(BandMulti first, BandMulti second)
        {
            if (first.Index != second.Index ||
                first.Segments.Count != second.Segments.Count)
            {
                return false;
            }
            for (int index = 0; index < first.Segments.Count; index++)
            {
                if (!first.Segments[index].Equals(second.Segments[index]))
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:62-455 (_piece_profile)
        public static PieceProfile _piece_profile(
            LayoutPiece piece,
            Dictionary<string, List<Point2D>> vertices)
        {
            return _piece_profile(piece, vertices, PROFILE_STEP, false);
        }

        private static List<int> StoreBaseCandidateCache(
            BaseCandidateKey key,
            List<int> result)
        {
            lock (_BASE_CANDIDATE_CACHE_LOCK)
            {
                if (_BASE_CANDIDATE_CACHE.Count >=
                    _BASE_CANDIDATE_CACHE_LIMIT)
                {
                    _BASE_CANDIDATE_CACHE.Clear();
                }
                _BASE_CANDIDATE_CACHE[key] = result;
            }
            return new List<int>(result);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:458-477 (_base_candidates)
        public static List<int> _base_candidates(int maxBase, int trials)
        {
            BaseCandidateKey key = new BaseCandidateKey(maxBase, trials);
            List<int> cached;
            lock (_BASE_CANDIDATE_CACHE_LOCK)
            {
                if (_BASE_CANDIDATE_CACHE.TryGetValue(key, out cached))
                {
                    return new List<int>(cached);
                }
            }
            List<int> result = new List<int>();
            if (maxBase <= 0)
            {
                result.Add(0);
                return StoreBaseCandidateCache(key, result);
            }
            if (maxBase <= trials)
            {
                for (int index = 0; index <= maxBase; index++)
                {
                    result.Add(index);
                }
                return StoreBaseCandidateCache(key, result);
            }
            Dictionary<int, bool> values = new Dictionary<int, bool>();
            values[0] = true;
            values[maxBase] = true;
            for (int index = 1; index < trials; index++)
            {
                int rounded = (int)Math.Round(
                    (double)(maxBase * index) / (double)trials,
                    MidpointRounding.ToEven);
                values[rounded] = true;
            }
            List<int> sorted = new List<int>(values.Keys);
            sorted.Sort();
            return StoreBaseCandidateCache(key, sorted);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:458-477 (_base_candidates)
        public static List<int> _base_candidates(int maxBase)
        {
            return _base_candidates(maxBase, PROFILE_TRIALS);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded)
        public static void _cache_put_bounded<TKey, TValue>(
            OrderedCache<TKey, TValue> cache,
            TKey key,
            TValue value)
        {
            _cache_put_bounded(cache, key, value, _PROFILE_SUBCACHE_LIMIT);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded)
        public static void _cache_put_bounded<TKey, TValue>(
            OrderedCache<TKey, TValue> cache,
            TKey key,
            TValue value,
            int limit)
        {
            cache.Set(key, value);
            cache.MoveToEnd(key);
            while (cache.Count > limit)
            {
                TKey evictedKey;
                TValue evictedValue;
                cache.PopOldest(out evictedKey, out evictedValue);
            }
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded)
        public static void _cache_put_bounded<TKey, TValue>(
            Dictionary<TKey, TValue> cache,
            TKey key,
            TValue value)
        {
            _cache_put_bounded(cache, key, value, _PROFILE_SUBCACHE_LIMIT);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded)
        public static void _cache_put_bounded<TKey, TValue>(
            Dictionary<TKey, TValue> cache,
            TKey key,
            TValue value,
            int limit)
        {
            cache[key] = value;
            while (cache.Count > limit)
            {
                List<TKey> keys = new List<TKey>(cache.Keys);
                TKey evictKey = keys[0];
                string evictText = Convert.ToString(
                    evictKey, CultureInfo.InvariantCulture);
                if (evictText == null)
                {
                    evictText = "";
                }
                for (int index = 1; index < keys.Count; index++)
                {
                    string text = Convert.ToString(
                        keys[index], CultureInfo.InvariantCulture);
                    if (text == null)
                    {
                        text = "";
                    }
                    if (string.CompareOrdinal(text, evictText) < 0)
                    {
                        evictKey = keys[index];
                        evictText = text;
                    }
                }
                cache.Remove(evictKey);
            }
        }
    }
}
