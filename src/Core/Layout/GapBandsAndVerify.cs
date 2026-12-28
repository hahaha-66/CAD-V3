using System;
using System.Collections.Generic;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public sealed class GapCheckThresholds
    {
        public bool ZeroGapMode;
        public double Threshold;
        public double OverlapTol;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:688-719 (gap_check_thresholds)
        public GapCheckThresholds(
            bool zeroGapMode,
            double threshold,
            double overlapTol)
        {
            ZeroGapMode = zeroGapMode;
            Threshold = threshold;
            OverlapTol = overlapTol;
        }
    }

    public sealed class GapViolation
    {
        public int BoardIndex;
        public string LabelA;
        public string LabelB;
        public double Gap;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:722-880 (_global_band_preverify)
        public GapViolation(
            int boardIndex,
            string labelA,
            string labelB,
            double gap)
        {
            BoardIndex = boardIndex;
            LabelA = labelA ?? "";
            LabelB = labelB ?? "";
            Gap = gap;
        }
    }

    public sealed class PreverifyHealResult
    {
        public List<BoardState> Boards;
        public List<BoardItem> Items;
        public List<string> HealedNotes;
        public bool PreverifyClean;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:883-952 (_pack_with_preverify_heal)
        public PreverifyHealResult(
            List<BoardState> boards,
            List<BoardItem> items,
            List<string> healedNotes,
            bool preverifyClean)
        {
            Boards = boards ?? new List<BoardState>();
            Items = items ?? new List<BoardItem>();
            HealedNotes = healedNotes ?? new List<string>();
            PreverifyClean = preverifyClean;
        }
    }

    public sealed class GapBandProfileKey
    {
        public double Step;
        public bool UseBBox;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:739-747 (_profile_key)
        public GapBandProfileKey(double step, bool useBBox)
        {
            Step = step;
            UseBBox = useBBox;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:739-747 (_profile_key)
        public override bool Equals(object obj)
        {
            GapBandProfileKey other = obj as GapBandProfileKey;
            return other != null &&
                Step == other.Step &&
                UseBBox == other.UseBBox;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:739-747 (_profile_key)
        public override int GetHashCode()
        {
            return Step.GetHashCode() * 397 ^ (UseBBox ? 1 : 0);
        }
    }

    public sealed class BandBlockBounds
    {
        public int BlockSize;
        public int BlockOrigin;
        public double[] LoMin;
        public double[] HiMax;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:394-396 (_band_map_dense_cache)
        public BandBlockBounds(
            int blockSize,
            int blockOrigin,
            double[] loMin,
            double[] hiMax)
        {
            BlockSize = blockSize;
            BlockOrigin = blockOrigin;
            LoMin = loMin;
            HiMax = hiMax;
        }
    }

    public sealed class DenseBandCache
    {
        public int MinBand;
        public int MaxBand;
        public int DenseMin;
        public double[] LoArr;
        public double[] HiArr;
        public bool[] SingleArr;
        public List<Span2D>[] SpansArr;
        public int[] MultiPrefix;
        public bool HasMulti;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:406-409 (_band_map_dense_cache)
        public DenseBandCache(
            int minBand,
            int maxBand,
            int denseMin,
            double[] loArr,
            double[] hiArr,
            bool[] singleArr,
            List<Span2D>[] spansArr,
            int[] multiPrefix,
            bool hasMulti)
        {
            MinBand = minBand;
            MaxBand = maxBand;
            DenseMin = denseMin;
            LoArr = loArr;
            HiArr = hiArr;
            SingleArr = singleArr;
            SpansArr = spansArr;
            MultiPrefix = multiPrefix;
            HasMulti = hasMulti;
        }
    }

    internal sealed class SharedDenseBandCacheEntry
    {
        public int LocalMin;
        public int LocalMax;
        public int DenseMinLocal;
        public double[] LoArr;
        public double[] HiArr;
        public bool[] SingleArr;
        public List<Span2D>[] SpansArr;
        public int[] MultiPrefix;
        public bool HasMulti;
        public BandBlockBounds BlockBounds;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:397-402 (_band_map_dense_cache)
        public SharedDenseBandCacheEntry(
            int localMin,
            int localMax,
            int denseMinLocal,
            double[] loArr,
            double[] hiArr,
            bool[] singleArr,
            List<Span2D>[] spansArr,
            int[] multiPrefix,
            bool hasMulti,
            BandBlockBounds blockBounds)
        {
            LocalMin = localMin;
            LocalMax = localMax;
            DenseMinLocal = denseMinLocal;
            LoArr = loArr;
            HiArr = hiArr;
            SingleArr = singleArr;
            SpansArr = spansArr;
            MultiPrefix = multiPrefix;
            HasMulti = hasMulti;
            BlockBounds = blockBounds;
        }
    }

    public interface IBandMap
    {
        int Count { get; }
        bool IsNonEmpty { get; }
        double X0 { get; }
        int? DenseCacheKey { get; set; }
        DenseBandCache DenseCache { get; set; }
        BandBlockBounds DenseBlockBounds { get; set; }
        PieceProfile ProfileSource { get; }
    }

    // V2 Source: src/core/layout/gap_bands_and_verify.py:79-123 (_BandMap)
    public sealed class BandMap : IBandMap
    {
        private readonly Dictionary<int, List<Span2D>> _dict;
        internal object _flatCache;
        private int? _denseCacheKey;
        private DenseBandCache _denseCache;
        private BandBlockBounds _denseBlockBounds;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:82-86 (_BandMap.__init__)
        public BandMap()
        {
            _dict = new Dictionary<int, List<Span2D>>();
            _flatCache = null;
            _denseCacheKey = null;
            _denseCache = null;
            _denseBlockBounds = null;
        }

        public int Count
        {
            get { return _dict.Count; }
        }

        public bool IsNonEmpty
        {
            get { return _dict.Count > 0; }
        }

        public double X0
        {
            get { return 0.0; }
        }

        public int? DenseCacheKey
        {
            get { return _denseCacheKey; }
            set { _denseCacheKey = value; }
        }

        public DenseBandCache DenseCache
        {
            get { return _denseCache; }
            set { _denseCache = value; }
        }

        public BandBlockBounds DenseBlockBounds
        {
            get { return _denseBlockBounds; }
            set { _denseBlockBounds = value; }
        }

        public PieceProfile ProfileSource
        {
            get { return null; }
        }

        public Dictionary<int, List<Span2D>>.KeyCollection Keys
        {
            get { return _dict.Keys; }
        }

        public List<Span2D> this[int key]
        {
            get { return _dict[key]; }
            set
            {
                _dict[key] = value;
                InvalidateFlatCache();
            }
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:88-91 (_BandMap._invalidate_flat_cache)
        private void InvalidateFlatCache()
        {
            _flatCache = null;
            _denseCacheKey = null;
            _denseCache = null;
            _denseBlockBounds = null;
        }

        public bool ContainsKey(int key)
        {
            return _dict.ContainsKey(key);
        }

        public bool TryGetValue(int key, out List<Span2D> value)
        {
            return _dict.TryGetValue(key, out value);
        }

        public Dictionary<int, List<Span2D>>.Enumerator GetEnumerator()
        {
            return _dict.GetEnumerator();
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:93-95 (_BandMap.__setitem__)
        public void Set(int key, List<Span2D> value)
        {
            _dict[key] = value;
            InvalidateFlatCache();
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:97-99 (_BandMap.__delitem__)
        public bool Remove(int key)
        {
            bool removed = _dict.Remove(key);
            if (removed)
            {
                InvalidateFlatCache();
            }
            return removed;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:101-103 (_BandMap.clear)
        public void Clear()
        {
            _dict.Clear();
            InvalidateFlatCache();
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:105-108 (_BandMap.pop)
        public List<Span2D> Pop(int key)
        {
            List<Span2D> value;
            if (!_dict.TryGetValue(key, out value))
            {
                throw new KeyNotFoundException("Band key not found: " + key);
            }
            _dict.Remove(key);
            InvalidateFlatCache();
            return value;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:105-108 (_BandMap.pop)
        public List<Span2D> Pop(int key, List<Span2D> defaultValue)
        {
            List<Span2D> value;
            if (!_dict.TryGetValue(key, out value))
            {
                InvalidateFlatCache();
                return defaultValue;
            }
            _dict.Remove(key);
            InvalidateFlatCache();
            return value;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:110-113 (_BandMap.popitem)
        public KeyValuePair<int, List<Span2D>> PopItem()
        {
            Dictionary<int, List<Span2D>>.Enumerator e = _dict.GetEnumerator();
            if (!e.MoveNext())
            {
                throw new InvalidOperationException("BandMap is empty");
            }
            KeyValuePair<int, List<Span2D>> item = e.Current;
            _dict.Remove(item.Key);
            InvalidateFlatCache();
            return item;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:115-119 (_BandMap.setdefault)
        public List<Span2D> SetDefault(int key, List<Span2D> defaultValue)
        {
            List<Span2D> existing;
            if (_dict.TryGetValue(key, out existing))
            {
                return existing;
            }
            _dict[key] = defaultValue;
            InvalidateFlatCache();
            return defaultValue;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:121-123 (_BandMap.update)
        public void Update(IDictionary<int, List<Span2D>> other)
        {
            if (other != null)
            {
                foreach (KeyValuePair<int, List<Span2D>> kv in other)
                {
                    _dict[kv.Key] = kv.Value;
                }
            }
            InvalidateFlatCache();
        }
    }

    // V2 Source: src/core/layout/gap_bands_and_verify.py:126-146 (_ProfileBandMap)
    public sealed class ProfileBandMap : IBandMap
    {
        public readonly PieceProfile Profile;
        public readonly int Base;
        public readonly double X0Value;
        public readonly int MinBand;
        public readonly int MaxBand;
        private int? _denseCacheKey;
        private DenseBandCache _denseCache;
        private BandBlockBounds _denseBlockBounds;
        private readonly int _rowCount;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:129-138 (_ProfileBandMap.__init__)
        public ProfileBandMap(PieceProfile profile, int baseBand, double x0)
        {
            if (profile == null)
            {
                throw new ArgumentNullException("profile");
            }
            Profile = profile;
            Base = baseBand;
            X0Value = x0;
            List<BandLeft> bands = profile.Bands;
            if (bands != null && bands.Count > 0)
            {
                MinBand = Base + bands[0].Index;
                MaxBand = Base + bands[bands.Count - 1].Index;
                _rowCount = bands.Count;
            }
            else
            {
                MinBand = Base;
                MaxBand = Base;
                _rowCount = 0;
            }
            _denseCacheKey = null;
            _denseCache = null;
            _denseBlockBounds = null;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:140-141 (_ProfileBandMap.__len__)
        public int Count
        {
            get { return _rowCount; }
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:143-146 (_ProfileBandMap.__bool__)
        public bool IsNonEmpty
        {
            get { return _rowCount > 0; }
        }

        public double X0
        {
            get { return X0Value; }
        }

        public int? DenseCacheKey
        {
            get { return _denseCacheKey; }
            set { _denseCacheKey = value; }
        }

        public DenseBandCache DenseCache
        {
            get { return _denseCache; }
            set { _denseCache = value; }
        }

        public BandBlockBounds DenseBlockBounds
        {
            get { return _denseBlockBounds; }
            set { _denseBlockBounds = value; }
        }

        public PieceProfile ProfileSource
        {
            get { return Profile; }
        }
    }

    public static partial class GapBandsAndVerify
    {
        // V2 Source: src/core/layout/gap_bands_and_verify.py:28 (_GLOBAL_GAP_FAST_MODE)
        public static bool _GLOBAL_GAP_FAST_MODE = false;

        private const double INF = 1.0e30;
        private const double NINF = -1.0e30;
        private const int BLOCK_SIZE = 32;

        // V2 Source: src/core/layout/gap_bands_and_verify.py:356 (Python floor division //)
        private static int FloorDiv(int value, int divisor)
        {
            int q = value / divisor;
            int r = value % divisor;
            if (r != 0 && ((r < 0) != (divisor < 0)))
            {
                q--;
            }
            return q;
        }

        private static bool HasBox(BBox box)
        {
            return box.X0 != 0.0 || box.Y0 != 0.0 ||
                box.X1 != 0.0 || box.Y1 != 0.0;
        }

        // V2 Source: src/core/layout/gap_bands_and_verify.py:31-76 (_global_outline_bands)
        public static Dictionary<int, double[]> _global_outline_bands(
            IList<Point2D> points,
            double step)
        {
            Dictionary<int, double[]> bands =
                new Dictionary<int, double[]>();
            if (points == null)
            {
                return bands;
            }
            int count = points.Count;
            if (count < 2 || step <= 0.0)
            {
                return bands;
            }
            for (int idx = 0; idx < count; idx++)
            {
                Point2D p1 = points[idx];
                Point2D p2 = points[(idx + 1) % count];
                double x1 = p1.X;
                double y1 = p1.Y;
                double x2 = p2.X;
                double y2 = p2.Y;
                double loY = y1 < y2 ? y1 : y2;
                double hiY = y1 > y2 ? y1 : y2;
                int bStart = (int)Math.Floor(loY / step);
                int bEnd = (int)Math.Floor(hiY / step);
                if (bStart == bEnd || Math.Abs(y2 - y1) <= 1.0e-9)
                {
                    double lx = x1 < x2 ? x1 : x2;
                    double hx = x1 > x2 ? x1 : x2;
                    for (int b = bStart; b <= bEnd; b++)
                    {
                        double[] row;
                        if (!bands.TryGetValue(b, out row))
                        {
                            bands[b] = new double[] { lx, hx };
                        }
                        else
                        {
                            if (lx < row[0])
                            {
                                row[0] = lx;
                            }
                            if (hx > row[1])
                            {
                                row[1] = hx;
                            }
                        }
                    }
                    continue;
                }
                for (int b = bStart; b <= bEnd; b++)
                {
                    double ya = Math.Max(loY, b * step);
                    double yb = Math.Min(hiY, (b + 1) * step);
                    if (yb < ya)
                    {
                        continue;
                    }
                    double ta = (ya - y1) / (y2 - y1);
                    double tb = (yb - y1) / (y2 - y1);
                    double xa = x1 + (x2 - x1) * ta;
                    double xb = x1 + (x2 - x1) * tb;
                    double lx = xa < xb ? xa : xb;
                    double hx = xa > xb ? xa : xb;
                    double[] row;
                    if (!bands.TryGetValue(b, out row))
                    {
                        bands[b] = new double[] { lx, hx };
                    }
                    else
                    {
                        if (lx < row[0])
                        {
                            row[0] = lx;
                        }
                        if (hx > row[1])
                        {
                            row[1] = hx;
                        }
                    }
                }
            }
            return bands;
        }

    }
}
