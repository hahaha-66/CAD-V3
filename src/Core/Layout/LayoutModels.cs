using System;
using System.Collections.Generic;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    internal static class LayoutNumeric
    {
        // V2 Source: src/core/layout/profile_and_frontier.py:480-503 + placement_and_dilation.py:657-844 (cache key numeric semantics)
        internal static int HashDouble(double value)
        {
            if (value == 0.0)
            {
                value = 0.0;
            }
            return value.GetHashCode();
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:480-503 + placement_and_dilation.py:657-844 (cache key numeric semantics)
        internal static bool SameDouble(double first, double second)
        {
            return first == second;
        }
    }

    public struct Span2D : IEquatable<Span2D>
    {
        public double Start;
        public double End;

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans span pair)
        public Span2D(double start, double end)
        {
            Start = start;
            End = end;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans span pair)
        public bool Equals(Span2D other)
        {
            return Start == other.Start && End == other.End;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans span pair)
        public override bool Equals(object obj)
        {
            return obj is Span2D && Equals((Span2D)obj);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans span pair)
        public override int GetHashCode()
        {
            return LayoutNumeric.HashDouble(Start) * 397 ^
                LayoutNumeric.HashDouble(End);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:30-59 (_merge_x_spans span pair)
        public override string ToString()
        {
            return "(" + AlignMath.FormatDouble(Start) + ", " +
                AlignMath.FormatDouble(End) + ")";
        }
    }

    public struct KernelBand
    {
        public int Offset;
        public double Required;

        // V2 Source: src/core/layout/profile_and_frontier.py:515-544 (_gap_kernel pair)
        public KernelBand(int offset, double required)
        {
            Offset = offset;
            Required = required;
        }
    }

    public struct KernelWorkItem
    {
        public int Distance;
        public double? RequiredPositive;
        public double? RequiredNegative;

        // V2 Source: src/core/layout/placement_and_dilation.py:297-329 (_dilation_kernel_work item)
        public KernelWorkItem(
            int distance,
            double? requiredPositive,
            double? requiredNegative)
        {
            Distance = distance;
            RequiredPositive = requiredPositive;
            RequiredNegative = requiredNegative;
        }
    }

    public struct DilationStep
    {
        public int Distance;
        public double Required;
        public double Drop;

        // V2 Source: src/core/layout/placement_and_dilation.py:331-373 (_symmetric_concave_dilation_plan step)
        public DilationStep(int distance, double required, double drop)
        {
            Distance = distance;
            Required = required;
            Drop = drop;
        }
    }

    public sealed class ConcaveDilationPlan
    {
        public double R0;
        public List<DilationStep> StepTable;

        // V2 Source: src/core/layout/placement_and_dilation.py:331-373 (_symmetric_concave_dilation_plan result)
        public ConcaveDilationPlan(double r0, List<DilationStep> stepTable)
        {
            R0 = r0;
            StepTable = stepTable;
        }
    }

    public sealed class DilationResult
    {
        public int KPad;
        public int LocalMinIdx;
        public bool IsMulti;
        public List<double?> LocalLo;
        public List<double?> LocalHi;
        public List<List<Span2D>> LocalSpans;
        public List<double?> LocalRightMax;

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache result)
        public DilationResult()
        {
            LocalLo = new List<double?>();
            LocalHi = new List<double?>();
            LocalSpans = new List<List<Span2D>>();
            LocalRightMax = new List<double?>();
        }
    }

    public sealed class GeometryKey
    {
        public List<double?> Left;
        public List<double?> Right;
        public List<List<Span2D>> Spans;

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache geometry key)
        public GeometryKey(
            List<double?> left,
            List<double?> right,
            List<List<Span2D>> spans)
        {
            Left = left;
            Right = right;
            Spans = spans;
        }
    }

    public sealed class KernelSignature : IEquatable<KernelSignature>
    {
        public List<int> Offsets;
        public List<double> Required;

        // V2 Source: src/core/layout/placement_and_dilation.py:505-654 (_profile_dilation_slope_cache kernel signature)
        public KernelSignature(IList<KernelBand> kernel)
        {
            Offsets = new List<int>();
            Required = new List<double>();
            if (kernel != null)
            {
                for (int index = 0; index < kernel.Count; index++)
                {
                    Offsets.Add(kernel[index].Offset);
                    Required.Add(kernel[index].Required);
                }
            }
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:505-654 (_profile_dilation_slope_cache kernel signature)
        public bool Equals(KernelSignature other)
        {
            if (other == null || Offsets.Count != other.Offsets.Count)
            {
                return false;
            }
            for (int index = 0; index < Offsets.Count; index++)
            {
                if (Offsets[index] != other.Offsets[index] ||
                    Required[index] != other.Required[index])
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:505-654 (_profile_dilation_slope_cache kernel signature)
        public override bool Equals(object obj)
        {
            return Equals(obj as KernelSignature);
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:505-654 (_profile_dilation_slope_cache kernel signature)
        public override int GetHashCode()
        {
            int hash = 17;
            for (int index = 0; index < Offsets.Count; index++)
            {
                hash = hash * 397 ^ Offsets[index].GetHashCode();
                hash = hash * 397 ^ LayoutNumeric.HashDouble(Required[index]);
            }
            return hash;
        }
    }

    public sealed class DilationCacheKey : IEquatable<DilationCacheKey>
    {
        public KernelSignature Kernel;
        public double Step;
        public bool HasMulti;

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache key)
        public DilationCacheKey(
            KernelSignature kernel,
            double step,
            bool hasMulti)
        {
            Kernel = kernel;
            Step = step;
            HasMulti = hasMulti;
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache key)
        public bool Equals(DilationCacheKey other)
        {
            return other != null &&
                HasMulti == other.HasMulti &&
                Step == other.Step &&
                Kernel.Equals(other.Kernel);
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache key)
        public override bool Equals(object obj)
        {
            return Equals(obj as DilationCacheKey);
        }

        // V2 Source: src/core/layout/placement_and_dilation.py:657-844 (_profile_dilation_cache key)
        public override int GetHashCode()
        {
            int hash = Kernel.GetHashCode();
            hash = hash * 397 ^ LayoutNumeric.HashDouble(Step);
            hash = hash * 397 ^ (HasMulti ? 1 : 0);
            return hash;
        }
    }

    public sealed class OrderedCache<TKey, TValue>
    {
        private sealed class Entry
        {
            public TKey Key;
            public TValue Value;

            // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded cache entry)
            public Entry(TKey key, TValue value)
            {
                Key = key;
                Value = value;
            }
        }

        private readonly Dictionary<TKey, LinkedListNode<Entry>> _nodes;
        private readonly LinkedList<Entry> _order;

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded LRU cache)
        public OrderedCache()
        {
            _nodes = new Dictionary<TKey, LinkedListNode<Entry>>();
            _order = new LinkedList<Entry>();
        }

        public int Count
        {
            get { return _nodes.Count; }
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded lookup)
        public bool ContainsKey(TKey key)
        {
            return _nodes.ContainsKey(key);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded lookup)
        public bool TryGetValue(TKey key, out TValue value)
        {
            LinkedListNode<Entry> node;
            if (_nodes.TryGetValue(key, out node))
            {
                value = node.Value.Value;
                return true;
            }
            value = default(TValue);
            return false;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded insertion)
        public void Set(TKey key, TValue value)
        {
            LinkedListNode<Entry> node;
            if (_nodes.TryGetValue(key, out node))
            {
                node.Value.Value = value;
                MoveToEnd(key);
                return;
            }
            Entry entry = new Entry(key, value);
            node = new LinkedListNode<Entry>(entry);
            _order.AddLast(node);
            _nodes[key] = node;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded move_to_end)
        public void MoveToEnd(TKey key)
        {
            LinkedListNode<Entry> node;
            if (!_nodes.TryGetValue(key, out node))
            {
                return;
            }
            if (!object.ReferenceEquals(node, _order.Last))
            {
                _order.Remove(node);
                _order.AddLast(node);
            }
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded popitem)
        public bool PopOldest(out TKey key, out TValue value)
        {
            if (_order.First == null)
            {
                key = default(TKey);
                value = default(TValue);
                return false;
            }
            LinkedListNode<Entry> node = _order.First;
            key = node.Value.Key;
            value = node.Value.Value;
            _order.RemoveFirst();
            _nodes.Remove(key);
            return true;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:494-503 (_cache_put_bounded cache reset)
        public void Clear()
        {
            _nodes.Clear();
            _order.Clear();
        }
    }

    public class LayoutOptions
    {
        public string AlignLayer;
        public double BoardGap;
        public double BoardH;
        public double BoardOffsetX;
        public double BoardW;
        public double BottomMargin;
        public string Customer;
        public double EdgeMargin;
        public string FrameLayer;
        public double InnerH;
        public double InnerW;
        public double LabelColGap;
        public double LabelGap;
        public double LabelRowGap;
        public string LayoutLayer;
        public List<string> LayoutPianFeatures;
        public double LeftMargin;
        public string Material;
        public string PackMode;
        public double PieceGap;
        public string Quantity;
        public double RightMargin;
        public double TopMargin;
        public double ExtraSafetyMm;
        public bool ForceBboxEnvelope;
        public List<string> ForceBboxLabels;
        public bool AllowPartialSkipRejected;
        public bool ForceSyntheticLabels;
        public List<string> SelectedTextHandles;
        public string CleanLayer;
        public bool RestrictToSourceLayers;
        public bool AutoLabelFallback;

        // V2 Source: src/core/layout/options_and_pieces.py:170-286 (normalize_options defaults)
        public LayoutOptions()
        {
            AlignLayer = "";
            BoardGap = 600.0;
            BoardH = 2400.0;
            BoardOffsetX = 1500.0;
            BoardW = 1220.0;
            BottomMargin = 7.0;
            Customer = "";
            EdgeMargin = 15.0;
            FrameLayer = "";
            InnerH = 2353.0;
            InnerW = 1190.0;
            LabelColGap = 35.0;
            LabelGap = 15.0;
            LabelRowGap = 15.0;
            LayoutLayer = "";
            LayoutPianFeatures = new List<string>();
            LeftMargin = 15.0;
            Material = "";
            PackMode = "box_select_order";
            PieceGap = 15.0;
            Quantity = "";
            RightMargin = 15.0;
            TopMargin = 40.0;
            ForceBboxLabels = new List<string>();
            SelectedTextHandles = new List<string>();
            CleanLayer = "";
            AutoLabelFallback = true;
        }
    }

    public class LayoutSelectionInfo
    {
        public int SelectedCount;
        public int TotalFound;
        public bool AllowBoardScale;
        public bool RequireZeroSkip;
    }

    public class LayoutInput
    {
        public string Schema;
        public string Dwg;
        public string Mode;
        public string SourceLayer;
        public LayoutSelectionInfo Selection;
        public ScanData Scan;
        public List<string> SelectedHandles;
        public LayoutOptions Options;

        // V2 Source: src/core/layout/orchestrate_and_validate.py:115-137 (layout input options)
        public LayoutInput()
        {
            SelectedHandles = new List<string>();
        }
    }

    public class LayoutPiece
    {
        public AlignGroup Group;
        public string Label;
        public List<ScanContour> Members;
        public int ComponentIndex;
        public int ComponentCount;
        public BBox ComponentBox;
        public double SourceLeft;
        public double SourceTop;
        public Point2D RotationPoint;
        public double RotationAngle;
        public double RotationAngleDeg;
        public string RotationReason;
        public BBox RotatedBBox;
        public Point2D RotatedCenter;
        public double Width;
        public double Height;
        public double LabelWidth;
        public double LabelHeight;
        public double SlotWidth;
        public double SlotHeight;
        public double ArcBendBefore;
        public List<string> SelectedHandles;
        public PieceProfile Profile;
        public object ProfileKey;
        public int? Plate;
        public int Row;
        public BBox SlotBox;
        public BBox ShapeTarget;
        public double ShapeDx;
        public double ShapeDy;
        public int? ProfileBase;
        public int? Order;
        public BBox? LabelBox;
        public bool? LabelInsidePiece;
        public double? LabelRotation;
        public Point2D? LabelTarget;
        public double? LabelTextHeight;

        // V2 Source: src/core/layout/options_and_pieces.py:602-744 (collect_selected_pieces piece)
        public LayoutPiece()
        {
            Members = new List<ScanContour>();
            SelectedHandles = new List<string>();
            Row = 1;
            Label = "";
            RotationReason = "";
        }
    }

    public class BoardItem : LayoutPiece
    {
    }

    public struct BandLeft
    {
        public int Index;
        public double Left;

        // V2 Source: src/core/layout/placement_and_dilation.py:86-104 (_place_on_board left bands)
        public BandLeft(int index, double left)
        {
            Index = index;
            Left = left;
        }
    }

    public struct BandFull
    {
        public int Index;
        public double Left;
        public double Right;

        // V2 Source: src/core/layout/placement_and_dilation.py:121-127 (_place_on_board full bands)
        public BandFull(int index, double left, double right)
        {
            Index = index;
            Left = left;
            Right = right;
        }
    }

    public sealed class PlacementSpot
    {
        public double X;
        public int BaseBand;

        // V2 Source: src/core/layout/placement_and_dilation.py:36-37 (_place_on_board x/base result)
        public PlacementSpot(double x, int baseBand)
        {
            X = x;
            BaseBand = baseBand;
        }
    }

    public sealed class BandChange
    {
        public int Band;
        public double Right;

        // V2 Source: src/core/layout/placement_and_dilation.py:847-878 (_mark_board changed bands)
        public BandChange(int band, double right)
        {
            Band = band;
            Right = right;
        }
    }

    public sealed class BandMulti
    {
        public int Index;
        public List<Span2D> Segments;

        // V2 Source: src/core/layout/profile_and_frontier.py:663-678 (_min_legal_x_multi rows)
        public BandMulti(int index, List<Span2D> segments)
        {
            Index = index;
            Segments = segments;
        }
    }

    public sealed class BandMultiFast
    {
        public int Index;
        public double Widest;
        public bool IsSingle;
        public double Lo;
        public double Hi;
        public List<Span2D> Segments;

        // V2 Source: src/core/layout/profile_and_frontier.py:663-685 (_min_legal_x_multi prepared rows)
        public BandMultiFast(
            int index,
            double widest,
            bool isSingle,
            double lo,
            double hi,
            List<Span2D> segments)
        {
            Index = index;
            Widest = widest;
            IsSingle = isSingle;
            Lo = lo;
            Hi = hi;
            Segments = segments;
        }
    }

    public sealed class MinLegalRow
    {
        public int Index;
        public double Widest;
        public bool IsSingle;
        public double Lo;
        public double Hi;
        public List<Span2D> Segments;

        // V2 Source: src/core/layout/profile_and_frontier.py:506-512 (_MinLegalRows row fields)
        public MinLegalRow(
            int index,
            double widest,
            bool isSingle,
            double lo,
            double hi,
            List<Span2D> segments)
        {
            Index = index;
            Widest = widest;
            IsSingle = isSingle;
            Lo = lo;
            Hi = hi;
            Segments = segments;
        }
    }

    public sealed class MinLegalRows
    {
        public List<int> Indices;
        public List<double> Widths;
        public List<bool> Singles;
        public List<double> Los;
        public List<double> His;
        public List<List<Span2D>> Rows;

        // V2 Source: src/core/layout/profile_and_frontier.py:506-512 (_MinLegalRows container)
        public MinLegalRows()
        {
            Indices = new List<int>();
            Widths = new List<double>();
            Singles = new List<bool>();
            Los = new List<double>();
            His = new List<double>();
            Rows = new List<List<Span2D>>();
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:506-512 (_MinLegalRows container)
        public MinLegalRows(
            List<int> indices,
            List<double> widths,
            List<bool> singles,
            List<double> los,
            List<double> his,
            List<List<Span2D>> rows)
        {
            Indices = indices;
            Widths = widths;
            Singles = singles;
            Los = los;
            His = his;
            Rows = rows;
        }

        public int Count
        {
            get { return Indices.Count; }
        }
    }

    public sealed class ActiveMinLegalRow
    {
        public int Index;
        public double Widest;
        public bool IsSingle;
        public double Lo0;
        public double Hi0;
        public List<Span2D> Segments;
        public List<Span2D> Row;

        // V2 Source: src/core/layout/profile_and_frontier.py:689-725 (_min_legal_x_multi active rows)
        public ActiveMinLegalRow(
            int index,
            double widest,
            bool isSingle,
            double lo0,
            double hi0,
            List<Span2D> segments,
            List<Span2D> row)
        {
            Index = index;
            Widest = widest;
            IsSingle = isSingle;
            Lo0 = lo0;
            Hi0 = hi0;
            Segments = segments;
            Row = row;
        }
    }

    public sealed class MinLegalActiveEntry
    {
        public bool RowsValid;
        public List<ActiveMinLegalRow> ActiveEntries;
    }

    public sealed class MinLegalCacheKey : IEquatable<MinLegalCacheKey>
    {
        public object RowsIdentity;
        public int BaseBand;
        public double MinX;
        public double Limit;
        public int StateVersion;

        // V2 Source: src/core/layout/profile_and_frontier.py:647-701 (_min_legal_x_multi cache key)
        public MinLegalCacheKey(
            object rowsIdentity,
            int baseBand,
            double minX,
            double limit,
            int stateVersion)
        {
            RowsIdentity = rowsIdentity;
            BaseBand = baseBand;
            MinX = minX;
            Limit = limit;
            StateVersion = stateVersion;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-701 (_min_legal_x_multi cache lookup)
        public bool Equals(MinLegalCacheKey other)
        {
            return other != null &&
                object.ReferenceEquals(RowsIdentity, other.RowsIdentity) &&
                BaseBand == other.BaseBand &&
                MinX == other.MinX &&
                Limit == other.Limit &&
                StateVersion == other.StateVersion;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-701 (_min_legal_x_multi cache lookup)
        public override bool Equals(object obj)
        {
            return Equals(obj as MinLegalCacheKey);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:647-701 (_min_legal_x_multi cache lookup)
        public override int GetHashCode()
        {
            int hash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(RowsIdentity);
            hash = hash * 397 ^ BaseBand;
            hash = hash * 397 ^ LayoutNumeric.HashDouble(MinX);
            hash = hash * 397 ^ LayoutNumeric.HashDouble(Limit);
            hash = hash * 397 ^ StateVersion;
            return hash;
        }
    }

    public sealed class MinLegalCache
    {
        private sealed class ActiveKey : IEquatable<ActiveKey>
        {
            public object RowsIdentity;
            public int BaseBand;

            // V2 Source: src/core/layout/profile_and_frontier.py:689-695 (_min_legal_x_multi active key)
            public bool Equals(ActiveKey other)
            {
                return other != null &&
                    object.ReferenceEquals(RowsIdentity, other.RowsIdentity) &&
                    BaseBand == other.BaseBand;
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:689-695 (_min_legal_x_multi active key)
            public override bool Equals(object obj)
            {
                return Equals(obj as ActiveKey);
            }

            // V2 Source: src/core/layout/profile_and_frontier.py:689-695 (_min_legal_x_multi active key)
            public override int GetHashCode()
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(RowsIdentity) *
                    397 ^ BaseBand;
            }
        }

        private readonly Dictionary<MinLegalCacheKey, double> _results;
        private readonly Dictionary<ActiveKey, MinLegalActiveEntry> _active;

        // V2 Source: src/core/layout/profile_and_frontier.py:652-727 (_min_legal_x_multi cache dictionaries)
        public MinLegalCache()
        {
            _results = new Dictionary<MinLegalCacheKey, double>();
            _active = new Dictionary<ActiveKey, MinLegalActiveEntry>();
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:652-655 (_min_legal_x_multi result cache get)
        public bool TryGetResult(MinLegalCacheKey key, out double value)
        {
            return _results.TryGetValue(key, out value);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:699-700 (_min_legal_x_multi result cache set)
        public void SetResult(MinLegalCacheKey key, double value)
        {
            _results[key] = value;
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:689-695 (_min_legal_x_multi active cache get)
        public bool TryGetActive(
            object rowsIdentity,
            int baseBand,
            out MinLegalActiveEntry entry)
        {
            ActiveKey key = new ActiveKey();
            key.RowsIdentity = rowsIdentity;
            key.BaseBand = baseBand;
            return _active.TryGetValue(key, out entry);
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:726-727 (_min_legal_x_multi active cache set)
        public void SetActive(
            object rowsIdentity,
            int baseBand,
            MinLegalActiveEntry entry)
        {
            ActiveKey key = new ActiveKey();
            key.RowsIdentity = rowsIdentity;
            key.BaseBand = baseBand;
            _active[key] = entry;
        }
    }

    public class PieceProfile
    {
        public List<double?> Left;
        public List<double?> Right;
        public List<List<Span2D>> Spans;
        public bool HasMulti;
        public double Step;
        public List<BandLeft> Bands;
        public List<BandFull> BandsFull;
        public List<BandMulti> BandsMulti;
        public List<BandLeft> ProbeBands;
        public List<BandFull> ProbeFull;
        public List<BandMulti> ProbeMulti;
        public List<BandMultiFast> BandsMultiFast;
        public List<BandMultiFast> ProbeMultiFast;
        public MinLegalRows MinLegalRowsFull;
        public MinLegalRows MinLegalRowsProbe;
        public int LastBand;
        public double? MaxBandThickness;
        public double? ProfileArea;
        public bool IsNonrect;
        public List<int> StepEdges;
        public List<object> LabelPrecompBox;
        public List<int> LabelIndices;
        public OrderedCache<DilationCacheKey, DilationResult> LocalDilationCache;
        public OrderedCache<object, object> BandDenseCache;
        public GeometryKey DilationGeometryKey;

        // V2 Source: src/core/layout/profile_and_frontier.py:62-457 (_piece_profile result fields)
        public PieceProfile()
        {
            Left = new List<double?>();
            Right = new List<double?>();
            Spans = new List<List<Span2D>>();
            Bands = new List<BandLeft>();
            BandsFull = new List<BandFull>();
            BandsMulti = new List<BandMulti>();
            ProbeBands = new List<BandLeft>();
            ProbeFull = new List<BandFull>();
            ProbeMulti = new List<BandMulti>();
            StepEdges = new List<int>();
            LabelPrecompBox = new List<object>();
            LabelIndices = new List<int>();
            LocalDilationCache =
                new OrderedCache<DilationCacheKey, DilationResult>();
            BandDenseCache = new OrderedCache<object, object>();
        }

        // V2 Source: src/core/layout/profile_and_frontier.py:62-457 (_piece_profile cached snapshot)
        public PieceProfile ShallowCopy()
        {
            return (PieceProfile)MemberwiseClone();
        }
    }

    public class BoardState
    {
        public int Index;
        public BBox Box;
        public BBox InnerBox;
        public string FrameLabel;
        public List<BoardItem> Items;
        public List<double> Occupancy;
        public List<List<Span2D>> Forbidden;
        public List<KernelBand> Kernel;
        public double? PieceGap;
        public int Row;
        public string PianSourceKey;
        public Dictionary<string, bool> FailedHandles;
        public double? InnerW;
        public double? Step;
        public List<int> StepBands;
        public Dictionary<int, bool> StepBandSet;
        public Dictionary<string, bool> FailedGeomSigs;
        public bool HasNonrect;
        public int? StateVersion;
        public MinLegalCache MinLegalCache;
        public double? MaxFreeSpan;
        public double? TotalFreeLen;
        public double? FreeArea;
        public double? LiveUsedWidth;
        public bool? HasPockets;
        public int? PocketBandCount;
        public List<double> BandMaxFree;
        public List<double> BandFreeLen;
        public List<bool> BandHasPocket;
        public List<double> Frontier;
        public double? MinFrontier;
        public int? MinFrontierBand;
        public double? Fill;
        public List<string> FooterLines;
        public object Leftover;
        public double? NextPieceHeight;
        public string NextPieceLabel;
        public double? NextPieceWidth;
        public int? RemainingCount;
        public double? RemainingMinWidth;
        public string Strategy;
        public double? UsedWidth;

        // V2 Source: src/core/layout/placement_and_dilation.py:36-154 (_place_on_board board state)
        public BoardState()
        {
            Items = new List<BoardItem>();
            Occupancy = new List<double>();
            Kernel = new List<KernelBand>();
            FailedHandles = new Dictionary<string, bool>();
            FailedGeomSigs = new Dictionary<string, bool>();
            BandMaxFree = new List<double>();
            BandFreeLen = new List<double>();
            BandHasPocket = new List<bool>();
            StepBands = new List<int>();
            StepBandSet = new Dictionary<int, bool>();
            MinLegalCache = new MinLegalCache();
            FooterLines = new List<string>();
            Row = 1;
            FrameLabel = "";
            Strategy = "";
            NextPieceLabel = "";
        }
    }

    public class LayoutCollected
    {
        public List<string> CoveredHandles;
        public List<string> MissingHandles;
        public List<LayoutPiece> Pieces;
        public List<object> Rejected;
        public int SelectedTotal;
        public int SyntheticLabelCount;

        // V2 Source: src/core/layout/options_and_pieces.py:602-744 (collect_selected_pieces result)
        public LayoutCollected()
        {
            CoveredHandles = new List<string>();
            MissingHandles = new List<string>();
            Pieces = new List<LayoutPiece>();
            Rejected = new List<object>();
        }
    }

    public class LayoutResult
    {
        public List<string> AutoHealed;
        public int BoardCount;
        public double BoardHeight;
        public double BoardWidth;
        public List<BoardState> Boards;
        public double BottomMargin;
        public LayoutCollected Collected;
        public BBox DrawingBox;
        public double EdgeMargin;
        public List<string> EmbeddedFilteredHandles;
        public List<string> ExpandedHandles;
        public string FrameLayer;
        public List<BoardItem> Items;
        public double LabelColGap;
        public double LabelGap;
        public double LabelRowGap;
        public double? LabelTextHeight;
        public string LayoutLayer;
        public double LeftMargin;
        public LayoutOptions Params;
        public bool PianExpanded;
        public int PieceCount;
        public double PieceGap;
        public List<string> Problems;
        public double RightMargin;
        public int SelectedTotal;
        public List<string> SkippedExceptions;
        public double TopMargin;

        // V2 Source: src/core/layout/orchestrate_and_validate.py:379-447 (_layout_selected_impl result)
        public LayoutResult()
        {
            AutoHealed = new List<string>();
            Boards = new List<BoardState>();
            EmbeddedFilteredHandles = new List<string>();
            ExpandedHandles = new List<string>();
            Items = new List<BoardItem>();
            Problems = new List<string>();
            SkippedExceptions = new List<string>();
            FrameLayer = "";
            LayoutLayer = "";
        }
    }

    public delegate bool LayoutCancelChecker();

    public static class LayoutCancelBridge
    {
        public static volatile LayoutCancelChecker Checker;

        public static bool IsCancelRequested()
        {
            LayoutCancelChecker checker = Checker;
            if (checker == null)
            {
                return false;
            }
            try
            {
                return checker();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "LayoutCancelBridge checker failed: " + ex.Message);
                return false;
            }
        }
    }

    public class LayoutOutput
    {
        public string Schema;
        public string Dwg;
        public string Mode;
        public string SourceLayer;
        public LayoutResult Layout;
    }
}
