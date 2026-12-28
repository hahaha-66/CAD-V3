using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using PureCS.Contracts;

namespace PureCS.Core.Impurity
{
    /// <summary>
    /// Constants, regexes, and data models for 1:1 port of V2 impurity cleanup core
    /// (src/impurity_cleanup_core*.py).
    /// </summary>
    public static class ImpurityConsts
    {
        // V2 Source: src/impurity_cleanup_core_consts.py:16-18
        public const string DEFAULT_CLEAN_LAYER = Defaults.CLEAN_DEFAULT_LAYER;
        public const string DEFAULT_CLEAN_OUTPUT_LAYER = Defaults.CLEAN_OUTPUT_DEFAULT_LAYER;
        public const string XDATA_APP_NAME = "CADPLUGIN_IC";

        // V2 Source: src/impurity_cleanup_core_consts.py:20-22
        public const string CLEAN_MODE_HIDE = "hide";
        public const string CLEAN_MODE_DELETE = "delete";
        public static readonly string[] VALID_CLEAN_MODES = new string[]
        {
            CLEAN_MODE_HIDE,
            CLEAN_MODE_DELETE
        };

        // V2 Source: src/impurity_cleanup_core_consts.py:24-25
        public const string CLEAN_SCOPE_REGION = "region";
        public static readonly string[] VALID_CLEAN_SCOPES = new string[]
        {
            CLEAN_SCOPE_REGION
        };

        // V2 Source: src/impurity_cleanup_core_consts.py:27-35
        public static readonly string[] DEFAULT_PROTECTED_LAYERS = new string[]
        {
            Defaults.INSET_DEFAULT_LAYER,
            Defaults.CUT_DEFAULT_LAYER,
            Defaults.ALIGN_DEFAULT_LAYER,
            "\u5bf9\u9f50\u56fe\u5c42",
            Defaults.LAYOUT_DEFAULT_LAYER,
            Defaults.FRAME_DEFAULT_LAYER,
            Defaults.DIMENSION_DEFAULT_LAYER
        };

        // V2 Source: src/impurity_cleanup_core_consts.py:37-48
        public static readonly Dictionary<string, bool> PROTECTED_DIMENSION_TYPES = MakeStringSet(new string[]
        {
            "DIMENSION",
            "ALIGNEDDIMENSION",
            "ROTATEDDIMENSION",
            "RADIALDIMENSION",
            "DIAMETRICDIMENSION",
            "ANGULAR2LINEDIMENSION",
            "ANGULAR3PTDIMENSION",
            "ORDINATEDIMENSION",
            "ARC_DIMENSION",
            "LARGE_RADIAL_DIMENSION"
        });

        // V2 Source: src/impurity_cleanup_core_consts.py:50-73
        public static readonly Dictionary<string, bool> ALWAYS_CLUTTER_TYPES = MakeStringSet(new string[]
        {
            "LEADER",
            "MLEADER",
            "TOLERANCE",
            "HATCH",
            "MPOLYGON",
            "SOLID",
            "TRACE",
            "3DFACE",
            "WIPEOUT",
            "POINT",
            "XLINE",
            "RAY",
            "VIEWPORT",
            "IMAGE",
            "RASTERIMAGE",
            "OLE2FRAME",
            "OLEFRAME",
            "TABLE",
            "ACAD_TABLE",
            "MLINE",
            "HELIX",
            "SHAPE"
        });

        // V2 Source: src/impurity_cleanup_core_consts.py:75
        public static readonly Dictionary<string, bool> TEXT_TYPES = MakeStringSet(new string[]
        {
            "TEXT", "MTEXT", "ATTDEF", "ATTRIB"
        });

        // V2 Source: src/impurity_cleanup_core_consts.py:76-79
        public static readonly Dictionary<string, bool> CURVE_TYPES = MakeStringSet(new string[]
        {
            "LWPOLYLINE", "POLYLINE", "2DPOLYLINE", "3DPOLYLINE",
            "CIRCLE", "ARC", "ELLIPSE", "SPLINE", "LINE"
        });

        // V2 Source: src/impurity_cleanup_core_consts.py:81-97
        public static readonly Regex MTEXT_CTRL_RE = new Regex(@"\\[fFcCHWQTApt][^;]*;", RegexOptions.Compiled);
        public static readonly Regex MTEXT_PARA_RE = new Regex(@"\\p[^;{}]*;", RegexOptions.Compiled);
        public static readonly Regex MTEXT_STACK_RE = new Regex(@"\\S([^;]*);", RegexOptions.Compiled);
        public static readonly Regex MTEXT_FLAG_RE = new Regex(@"\\[OoLlKk~]", RegexOptions.Compiled);
        public static readonly Regex PURE_MEASUREMENT_RE = new Regex(
            @"^[+-]?\d+(?:\.\d+)?(?:\s*(?:mm|MM|cm|m|°))?$",
            RegexOptions.Compiled);
        public static readonly Regex DIM_NUMERIC_RE = new Regex(
            @"^[+\-ØΦRr±]?\s*\d+(?:\.\d+)?(?:\s*[±+\-/]\s*\d+(?:\.\d+)?)?(?:\s*(?:mm|MM|cm|m|°))?$",
            RegexOptions.Compiled);
        public static readonly Regex DATE_LIKE_RE = new Regex(
            @"^\d{4}[-./]\d{1,2}[-./]\d{1,2}$",
            RegexOptions.Compiled);
        public static readonly Regex MULTI_DIM_SPEC_RE = new Regex(
            @"\d+(?:\.\d+)?\s*[*xX×]\s*\d+(?:\.\d+)?\s*[*xX×]\s*\d+",
            RegexOptions.Compiled);
        public static readonly Regex COMPACT_CODE_RE = new Regex(
            @"^(?=.*[A-Za-z0-9])[A-Za-z0-9#_\-\.\s]+(?:(?:\-|\*|×|x|X|\s+)\s*\d+\s*(?:个|片|GE|ge|PCS|pcs)?)?$",
            RegexOptions.Compiled);

        // V2 Source: src/impurity_cleanup_core_consts.py:98-105
        public static readonly string[] NON_LABEL_SPEC_TERMS = new string[]
        {
            "缩小", "开料", "发光", "扩散板", "亚克力", "亚格力",
            "喷漆", "尾数", "暗装", "明装", "空心", "实心",
            "直条", "回字", "圆角", "总功率", "外观尺寸", "数量",
            "单价", "元/", "厚", "高", "套", "料",
            "(分", "（分", "弧长", "直长", "说明", "备注", "注意",
            "之前做", "灯箱", "底板", "铝材"
        };

        // V2 Source: src/impurity_cleanup_core_consts.py:107
        public const int PURE_WHITE_TC = 16777215;

        // V2 Source: src/impurity_cleanup_core_consts.py:110-119
        public static readonly Dictionary<string, bool> STRUCTURAL_CLUTTER_REASONS = MakeStringSet(new string[]
        {
            "enclosing_frame",
            "micro_sliver",
            "outlined_glyph",
            "external_micro_circle",
            "micro_accessory_rect",
            "micro_accessory_text",
            "open_arrowhead",
            "open_non_cutline"
        });

        private static Dictionary<string, bool> MakeStringSet(string[] items)
        {
            Dictionary<string, bool> d = new Dictionary<string, bool>(items.Length, StringComparer.Ordinal);
            for (int i = 0; i < items.Length; i++)
            {
                d[items[i]] = true;
            }
            return d;
        }
    }

    public delegate bool ImpurityCancelCheck();

    public sealed class ImpurityCancelledException : Exception
    {
        public ImpurityCancelledException(string message) : base(message)
        {
        }
    }

    public struct ImpurityPoint
    {
        public double X;
        public double Y;

        public ImpurityPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public struct ImpurityBox
    {
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;

        public ImpurityBox(double minX, double minY, double maxX, double maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }
    }

    public struct ImpurityStyle : IComparable<ImpurityStyle>, IEquatable<ImpurityStyle>
    {
        public int Eff;
        public int Tc;

        public ImpurityStyle(int eff, int tc)
        {
            Eff = eff;
            Tc = tc;
        }

        public int CompareTo(ImpurityStyle other)
        {
            if (Eff != other.Eff)
            {
                return Eff < other.Eff ? -1 : 1;
            }
            if (Tc != other.Tc)
            {
                return Tc < other.Tc ? -1 : 1;
            }
            return 0;
        }

        public bool Equals(ImpurityStyle other)
        {
            return Eff == other.Eff && Tc == other.Tc;
        }

        public override bool Equals(object obj)
        {
            if (!(obj is ImpurityStyle))
            {
                return false;
            }
            return Equals((ImpurityStyle)obj);
        }

        public override int GetHashCode()
        {
            return (Eff * 397) ^ Tc;
        }

        public static bool operator ==(ImpurityStyle a, ImpurityStyle b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(ImpurityStyle a, ImpurityStyle b)
        {
            return !a.Equals(b);
        }

        public override string ToString()
        {
            return "(" + Eff.ToString(CultureInfo.InvariantCulture) + "," + Tc.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }

    public sealed class ImpurityArcParams
    {
        public double CenterX;
        public double CenterY;
        public double Radius;
        public double StartAngle;
        public double Sweep;

        public ImpurityArcParams(double cx, double cy, double r, double startAngle, double sweep)
        {
            CenterX = cx;
            CenterY = cy;
            Radius = r;
            StartAngle = startAngle;
            Sweep = sweep;
        }
    }

    public sealed class ImpurityRawEntity
    {
        public string Handle;
        public bool InBlock;
        public string Etype;
        public string Layer;
        public bool HasEff;
        public int Eff;
        public bool HasTc;
        public int Tc;
        public bool HasEffColor;
        public int EffColor;
        public bool HasTrueColor;
        public int TrueColor;
        public bool EffRawInvalid;
        public bool TcRawInvalid;
        public List<ImpurityPoint> Pts;
        public bool HasBulges;
        public List<double> Bulges;
        public bool HasCenter;
        public ImpurityPoint Center;
        public double Radius;
        public bool Closed;
        public bool HasBbox;
        public ImpurityBox Bbox;
        public bool HasNv;
        public int Nv;
        public bool HasArea;
        public double Area;
        public bool HasPerim;
        public double Perim;
        public bool HasStartPt;
        public ImpurityPoint StartPt;
        public bool HasEndPt;
        public ImpurityPoint EndPt;
        public string Text;
        public double TextHeight;
        public double Rotation;
        public string BlockName;
        public List<int> SubColors;
        public List<int> BlockColors;
        public bool SubColorsTruncated;
        public List<string> AttrTexts;
    }

    public sealed class ImpurityEntity
    {
        public string Handle;
        public string Etype;
        public string Family;
        public string Layer;
        public int Eff;
        public int Tc;
        public ImpurityStyle Style;
        public bool Closed;
        public List<ImpurityPoint> Pts;
        public List<double> Bulges;
        public bool HasCenter;
        public ImpurityPoint Center;
        public double Radius;
        public bool HasBbox;
        public ImpurityBox Bbox;
        public double W;
        public double HDim;
        public double MaxDim;
        public double MinDim;
        public int Nv;
        public double Area;
        public double Perim;
        public bool HasStartPt;
        public ImpurityPoint StartPt;
        public bool HasEndPt;
        public ImpurityPoint EndPt;
        public double Gap;
        public string RawText;
        public string CleanText;
        public double TextHeight;
        public double Rotation;
        public string BlockName;
        public List<int> SubColors;
        public List<int> BlockColors;
        public bool SubColorsTruncated;
        public List<string> AttrTexts;
        internal List<ImpurityPoint> DensePts;

        public ImpurityEntity()
        {
            Handle = "";
            Etype = "";
            Family = "";
            Layer = "0";
            Pts = new List<ImpurityPoint>();
            Bulges = new List<double>();
            RawText = "";
            CleanText = "";
            BlockName = "";
            SubColors = new List<int>();
            BlockColors = new List<int>();
            AttrTexts = new List<string>();
        }
    }

    public sealed class ImpuritySampleBenchmarks
    {
        public Dictionary<ImpurityStyle, bool> ClosedStyles;
        public Dictionary<ImpurityStyle, bool> OpenStyles;
        public Dictionary<ImpurityStyle, bool> TextStyles;
        public Dictionary<ImpurityStyle, bool> InsertStyles;
        public Dictionary<string, bool> InsertBlocks;
        public List<ImpurityTypeStyle> ExplicitClutterTypes;
        public Dictionary<ImpurityStyle, bool> PickedStyles;
        public List<double> PickedContourDims;
        public List<double> PickedOpenLens;
        public List<ImpurityEntity> PickedOpenEnts;
        public List<ImpurityPickedText> PickedTexts;
        public List<double> PickedTextHeights;
        public bool PickedSmallCircle;
        public bool PickedSmallRect;
        public double RefContourDim;
        public double MinLoopDim;

        public ImpuritySampleBenchmarks()
        {
            ClosedStyles = new Dictionary<ImpurityStyle, bool>();
            OpenStyles = new Dictionary<ImpurityStyle, bool>();
            TextStyles = new Dictionary<ImpurityStyle, bool>();
            InsertStyles = new Dictionary<ImpurityStyle, bool>();
            InsertBlocks = new Dictionary<string, bool>(StringComparer.Ordinal);
            ExplicitClutterTypes = new List<ImpurityTypeStyle>();
            PickedStyles = new Dictionary<ImpurityStyle, bool>();
            PickedContourDims = new List<double>();
            PickedOpenLens = new List<double>();
            PickedOpenEnts = new List<ImpurityEntity>();
            PickedTexts = new List<ImpurityPickedText>();
            PickedTextHeights = new List<double>();
        }
    }

    public struct ImpurityTypeStyle : IEquatable<ImpurityTypeStyle>
    {
        public string Etype;
        public ImpurityStyle Style;

        public ImpurityTypeStyle(string etype, ImpurityStyle style)
        {
            Etype = etype ?? "";
            Style = style;
        }

        public bool Equals(ImpurityTypeStyle other)
        {
            return string.Equals(Etype, other.Etype, StringComparison.Ordinal) && Style.Equals(other.Style);
        }

        public override bool Equals(object obj)
        {
            if (!(obj is ImpurityTypeStyle))
            {
                return false;
            }
            return Equals((ImpurityTypeStyle)obj);
        }

        public override int GetHashCode()
        {
            return (Etype.GetHashCode() * 397) ^ Style.GetHashCode();
        }
    }

    public struct ImpurityPickedText
    {
        public string RawText;
        public string CleanText;

        public ImpurityPickedText(string rawText, string cleanText)
        {
            RawText = rawText ?? "";
            CleanText = cleanText ?? "";
        }
    }

    public sealed class ImpurityCleanupOptions
    {
        public string CleanLayer;
        public bool UseCleanOutputLayer;
        public string CleanOutputLayer;
        public string CleanMode;
        public List<string> ProtectedLayers;
        public List<string> SampleHandles;
        public List<string> AutoMatchedHandles;
        public List<string> FeatureKeys;
        public ImpurityCancelCheck CancelCheck;
    }

    public sealed class ImpuritySampleSummary
    {
        public int PickedCount;
        public List<ImpurityStyle> ClosedStyles;
        public List<ImpurityStyle> OpenStyles;
        public List<ImpurityStyle> TextStyles;
        public double RefContourDim;

        public ImpuritySampleSummary()
        {
            ClosedStyles = new List<ImpurityStyle>();
            OpenStyles = new List<ImpurityStyle>();
            TextStyles = new List<ImpurityStyle>();
        }
    }

    public sealed class ImpurityCleanupPlan
    {
        public List<string> KeepHandles;
        public List<string> IsolateHandles;
        public Dictionary<string, string> IsolateReasons;
        public Dictionary<string, int> ReasonCounts;
        public string CleanLayer;
        public string CleanOutputLayer;
        public string CleanMode;
        public int AlreadyIsolated;
        public int ProtectedPluginCount;
        public List<int> ProtectedSampleColors;
        public List<string> AutoRevertedHandles;
        public ImpuritySampleSummary SampleSummary;
        public bool EmptySelection;

        public ImpurityCleanupPlan()
        {
            KeepHandles = new List<string>();
            IsolateHandles = new List<string>();
            IsolateReasons = new Dictionary<string, string>(StringComparer.Ordinal);
            ReasonCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            CleanLayer = ImpurityConsts.DEFAULT_CLEAN_LAYER;
            CleanOutputLayer = ImpurityConsts.DEFAULT_CLEAN_OUTPUT_LAYER;
            CleanMode = ImpurityConsts.CLEAN_MODE_HIDE;
            ProtectedSampleColors = new List<int>();
            AutoRevertedHandles = new List<string>();
            SampleSummary = new ImpuritySampleSummary();
        }
    }

    public sealed class ImpurityManualSampleSummary
    {
        public int PickedCount;
        public int PreservedCount;
        public bool ManualKeepOnly;
        public bool UseCleanOutputLayer;
        public int SampleCount;
        public int AutoMatchedCount;
        public List<string> FeatureKeys;
        public string MatchMode;

        public ImpurityManualSampleSummary()
        {
            FeatureKeys = new List<string>();
            MatchMode = "layer_color_type";
        }
    }

    public sealed class ImpurityManualKeepPlan
    {
        public List<string> KeepHandles;
        public List<string> MoveToOutputHandles;
        public List<string> PreservedHandles;
        public List<string> IsolateHandles;
        public Dictionary<string, string> IsolateReasons;
        public Dictionary<string, int> ReasonCounts;
        public string CleanLayer;
        public bool UseCleanOutputLayer;
        public string CleanOutputLayer;
        public string CleanMode;
        public int AlreadyIsolated;
        public List<string> AutoRevertedHandles;
        public ImpurityManualSampleSummary SampleSummary;

        public ImpurityManualKeepPlan()
        {
            KeepHandles = new List<string>();
            MoveToOutputHandles = new List<string>();
            PreservedHandles = new List<string>();
            IsolateHandles = new List<string>();
            IsolateReasons = new Dictionary<string, string>(StringComparer.Ordinal);
            ReasonCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            CleanLayer = ImpurityConsts.DEFAULT_CLEAN_LAYER;
            CleanOutputLayer = "";
            CleanMode = ImpurityConsts.CLEAN_MODE_HIDE;
            AutoRevertedHandles = new List<string>();
            SampleSummary = new ImpurityManualSampleSummary();
        }
    }

    public sealed class ImpurityFeatureMatchResult
    {
        public List<string> MatchedHandles;
        public List<string> FeatureKeys;

        public ImpurityFeatureMatchResult()
        {
            MatchedHandles = new List<string>();
            FeatureKeys = new List<string>();
        }
    }

    public sealed class ImpurityLoopInfo
    {
        public Dictionary<string, bool> KeptHandles;
        public List<ImpurityBox> LoopBboxes;

        public ImpurityLoopInfo()
        {
            KeptHandles = new Dictionary<string, bool>(StringComparer.Ordinal);
            LoopBboxes = new List<ImpurityBox>();
        }
    }

    public struct ImpuritySapEntry
    {
        public double X0;
        public double X1;
        public double Y0;
        public double Y1;
        public int Index;

        public ImpuritySapEntry(double x0, double x1, double y0, double y1, int index)
        {
            X0 = x0;
            X1 = x1;
            Y0 = y0;
            Y1 = y1;
            Index = index;
        }
    }

    public sealed class ImpuritySapIndex
    {
        public List<ImpuritySapEntry> Entries;
        public double[] X0s;
        public double[] X1Prefix;

        public ImpuritySapIndex()
        {
            Entries = new List<ImpuritySapEntry>();
            X0s = new double[0];
            X1Prefix = new double[0];
        }
    }

    public struct ImpurityGridKey : IEquatable<ImpurityGridKey>
    {
        public int Gx;
        public int Gy;

        public ImpurityGridKey(int gx, int gy)
        {
            Gx = gx;
            Gy = gy;
        }

        public bool Equals(ImpurityGridKey other)
        {
            return Gx == other.Gx && Gy == other.Gy;
        }

        public override bool Equals(object obj)
        {
            if (!(obj is ImpurityGridKey))
            {
                return false;
            }
            return Equals((ImpurityGridKey)obj);
        }

        public override int GetHashCode()
        {
            return (Gx * 73856093) ^ (Gy * 19349663);
        }
    }

    public sealed class ImpurityBboxGrid
    {
        public Dictionary<ImpurityGridKey, List<int>> Buckets;
        public List<int> Large;
        public List<int> ValidAll;
        public double CellSize;
        public ImpuritySapIndex LargeSap;
        public ImpuritySapIndex AllSap;

        public ImpurityBboxGrid()
        {
            Buckets = new Dictionary<ImpurityGridKey, List<int>>();
            Large = new List<int>();
            ValidAll = new List<int>();
            CellSize = 100.0;
        }
    }

    internal sealed class ImpurityClassifyContext
    {
        public string CleanLayer;
        public string CleanOutputLayer;
        public string CleanMode;
        public Dictionary<string, bool> PickedSet;
        public List<ImpurityEntity> NormList;
        public int AlreadyIsolated;
        public Dictionary<string, bool> ProtectedPluginHandles;
        public List<ImpurityEntity> PickedEnts;
        public Dictionary<ImpurityStyle, bool> ClosedStyles;
        public Dictionary<ImpurityStyle, bool> OpenStyles;
        public Dictionary<ImpurityStyle, bool> TextStyles;
        public Dictionary<ImpurityStyle, bool> InsertStyles;
        public Dictionary<string, bool> InsertBlocks;
        public List<ImpurityTypeStyle> ExplicitClutterTypes;
        public Dictionary<ImpurityStyle, bool> PickedStyles;
        public List<double> PickedOpenLens;
        public List<ImpurityEntity> PickedOpenEnts;
        public List<ImpurityPickedText> PickedTexts;
        public List<double> PickedTextHeights;
        public bool PickedSmallCircle;
        public bool PickedSmallRect;
        public double RefContourDim;
        public double MinLoopDim;
        public ImpurityCleanupPlan EmptyPlan;

        public Dictionary<string, string> IsolateReasons;
        public List<ImpurityEntity> KeptClosedEnts;
        public List<ImpurityBox> KeptClosedBboxes;
        public Dictionary<string, List<ImpurityEntity>> KeptHolesOf;
        public Dictionary<string, int> EffDepth;
        public Dictionary<ImpurityGridKey, List<ImpurityMicroEntry>> MicroGrid;
        public double GlyphCap;
        public ImpurityCleanupPlan Result;
    }

    internal struct ImpurityMicroEntry
    {
        public double Cx;
        public double Cy;
        public string Handle;

        public ImpurityMicroEntry(double cx, double cy, string handle)
        {
            Cx = cx;
            Cy = cy;
            Handle = handle;
        }
    }
}
