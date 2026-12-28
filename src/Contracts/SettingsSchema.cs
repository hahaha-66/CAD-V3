using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace PureCS.Contracts
{
    /// <summary>
    /// Simple immutable pair for option label/value tuples.
    /// </summary>
    public sealed class StringIntPair
    {
        public readonly string Label;
        public readonly int Value;

        public StringIntPair(string label, int value)
        {
            Label = label;
            Value = value;
        }
    }

    /// <summary>
    /// Simple immutable pair for option key/label tuples.
    /// </summary>
    public sealed class StringPair
    {
        public readonly string Key;
        public readonly string Label;

        public StringPair(string key, string label)
        {
            Key = key;
            Label = label;
        }
    }

    /// <summary>
    /// Simple immutable triple for parameter/layer setting specs.
    /// </summary>
    public sealed class SettingSpecTriple
    {
        public readonly string Key;
        public readonly string Label;
        public readonly string DefaultValue;

        public SettingSpecTriple(string key, string label, string defaultValue)
        {
            Key = key;
            Label = label;
            DefaultValue = defaultValue;
        }
    }

    /// <summary>
    /// CAD GUI settings schema, constants, defaults, and validators.
    /// Mirrored 1:1 from V2 src/contracts/settings_schema.py.
    /// Compatible with C# 2.0 / .NET Framework 2.0.
    /// </summary>
    public static partial class SettingsSchema
    {
        private const int MOVEFILE_REPLACE_EXISTING = 0x1;
        private const int MOVEFILE_WRITE_THROUGH = 0x8;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool MoveFileEx(
            string lpExistingFileName,
            string lpNewFileName,
            int dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushFileBuffers(SafeFileHandle hFile);

        // V2 Source: src/contracts/settings_schema.py:15-16
        private static readonly Regex _RE_SPLIT_DELIM = new Regex(@"[,，;；\s/|]+", RegexOptions.Compiled);
        private static readonly Regex _RE_DIGITS_ONLY = new Regex(@"^\d+$", RegexOptions.Compiled);

        // V2 Source: src/contracts/settings_schema.py:19-46
        public const string INSET_DEFAULT_MM = "3.0";
        public const double INSET_MAX_MM = 1000.0;
        public const string INSET_SCOPE_SELECTED = "selected";
        public const string INSET_SCOPE_ALL_SAME_COLOR = "all_same_color";
        public const string INSET_SCOPE_DEFAULT = INSET_SCOPE_SELECTED;
        public static readonly StringPair[] INSET_SCOPES = new StringPair[]
        {
            new StringPair(INSET_SCOPE_SELECTED, "先选色再框选区域（统一模式）"),
        };
        public static readonly Dictionary<string, string> INSET_SCOPE_LABELS;
        public static readonly Dictionary<string, string> INSET_SCOPE_BY_LABEL;

        public const string CUT_DEFAULT_OVER_MM = "3";
        public const int INSET_DEFAULT_COLOR = Defaults.INSET_DEFAULT_COLOR;
        public const string INSET_DEFAULT_LAYER = Defaults.INSET_DEFAULT_LAYER;
        public const string CUT_DEFAULT_LAYER = Defaults.CUT_DEFAULT_LAYER;
        public const string ALIGN_DEFAULT_LAYER = Defaults.ALIGN_DEFAULT_LAYER;
        public const string LAYOUT_DEFAULT_LAYER = Defaults.LAYOUT_DEFAULT_LAYER;
        public const string FRAME_DEFAULT_LAYER = Defaults.FRAME_DEFAULT_LAYER;
        public const string DIMENSION_DEFAULT_LAYER = Defaults.DIMENSION_DEFAULT_LAYER;
        public const string CLEAN_DEFAULT_LAYER = Defaults.CLEAN_DEFAULT_LAYER;
        public const string CLEAN_OUTPUT_DEFAULT_LAYER = Defaults.CLEAN_OUTPUT_DEFAULT_LAYER;
        public const string LAYOUT_PIAN_DEFAULT_FEATURES = "P";
        public const string CAD_LAYER_FORBIDDEN_CHARS = Defaults.CAD_LAYER_FORBIDDEN_CHARS;

        // V2 Source: src/contracts/settings_schema.py:48-57
        public static readonly SettingSpecTriple[] LAYER_SETTING_SPECS = new SettingSpecTriple[]
        {
            new SettingSpecTriple("inset_layer", "任务 2 图形内缩输出图层名", INSET_DEFAULT_LAYER),
            new SettingSpecTriple("cut_layer", "任务 3 手动选图切割输出图层名", CUT_DEFAULT_LAYER),
            new SettingSpecTriple("align_layer", "任务 4 水平对齐输出图层名", ALIGN_DEFAULT_LAYER),
            new SettingSpecTriple("layout_layer", "任务 5 排版图形输出图层名", LAYOUT_DEFAULT_LAYER),
            new SettingSpecTriple("frame_layer", "任务 5 排版板框输出图层名", FRAME_DEFAULT_LAYER),
            new SettingSpecTriple("dimension_layer", "任务 6 一键标注尺寸输出图层名", DIMENSION_DEFAULT_LAYER),
            new SettingSpecTriple("clean_layer", "任务 8 杂质隔离图层名", CLEAN_DEFAULT_LAYER),
            new SettingSpecTriple("clean_output_layer", "任务 8 净图图层名", CLEAN_OUTPUT_DEFAULT_LAYER),
        };

        // V2 Source: src/contracts/settings_schema.py:59-80
        public const int DIMENSION_DEFAULT_COLOR = Defaults.DIMENSION_DEFAULT_COLOR;
        public const string DIMENSION_DEFAULT_TEXT_HEIGHT = "100";
        public const double DIMENSION_TEXT_HEIGHT_MIN = 0.1;
        public const double DIMENSION_TEXT_HEIGHT_MAX = 1000.0;
        public const string DIMENSION_DEFAULT_DECIMALS = "0";
        public static readonly string[] DIMENSION_DECIMALS = new string[] { "0", "1", "2", "3" };
        public const string DIMENSION_DEFAULT_OFFSET_MM = "10";
        public const double DIMENSION_OFFSET_MAX_MM = 1000.0;
        public static readonly StringIntPair[] DIMENSION_COLORS = new StringIntPair[]
        {
            new StringIntPair("红色（ACI 1）", 1),
            new StringIntPair("黄色（ACI 2）", 2),
            new StringIntPair("绿色（ACI 3）", 3),
            new StringIntPair("青色（ACI 4）", 4),
            new StringIntPair("蓝色（ACI 5）", 5),
            new StringIntPair("洋红（ACI 6）", 6),
            new StringIntPair("白色（ACI 7）", 7),
            new StringIntPair("橙色（ACI 30）", 30),
        };
        public static readonly Dictionary<string, int> DIMENSION_COLOR_BY_LABEL;
        public static readonly Dictionary<int, string> DIMENSION_LABEL_BY_COLOR;

        // V2 Source: src/contracts/settings_schema.py:82-96
        public const int BH_DEFAULT_COLOR = Defaults.BH_DEFAULT_COLOR;
        public static readonly StringIntPair[] BH_COLORS;
        public static readonly Dictionary<string, int> BH_COLOR_BY_LABEL;
        public static readonly Dictionary<int, string> BH_LABEL_BY_COLOR;

        public const string BH_SCOPE_ALL_LABEL = "模型空间全部图元";
        public const string BH_SCOPE_COLOR_LABEL = "先选色再框选区域（统一模式）";
        public static readonly Dictionary<string, string> BH_SCOPE_BY_LABEL;

        // V2 Source: src/contracts/settings_schema.py:111-128
        public const string DIMENSION_MODE_PLAIN = "plain";
        public const string DIMENSION_MODE_CUTLINE = "cutline";
        public static readonly StringPair[] DIMENSION_MODES = new StringPair[]
        {
            new StringPair(DIMENSION_MODE_PLAIN, "无切割尺寸标注（长/宽/直径）"),
            new StringPair(DIMENSION_MODE_CUTLINE, "切割线分段标注（手动选参考线）"),
        };
        public static readonly Dictionary<string, string> DIMENSION_MODE_LABELS;
        public static readonly Dictionary<string, string> DIMENSION_MODE_BY_LABEL;

        public const string LAYOUT_PACK_MODE_TAIL_REORDER = "tail_reorder";
        public const string LAYOUT_PACK_MODE_COMPACT = "compact";
        public const string LAYOUT_PACK_MODE_BOX_SELECT_ORDER = "box_select_order";
        public const string LAYOUT_PACK_MODE_DEFAULT = LAYOUT_PACK_MODE_BOX_SELECT_ORDER;
        public static readonly StringPair[] LAYOUT_PACK_MODES = new StringPair[]
        {
            new StringPair(LAYOUT_PACK_MODE_BOX_SELECT_ORDER, "按编号顺序排版（默认，尾板不自动拼合）"),
            new StringPair(LAYOUT_PACK_MODE_TAIL_REORDER, "板尾智能重排（按原图顺序，板尾自动拼合）"),
            new StringPair(LAYOUT_PACK_MODE_COMPACT, "紧凑优先（全局优先填补空腔，省板材）"),
        };
        public static readonly Dictionary<string, string> LAYOUT_PACK_MODE_LABELS;

        // V2 Source: src/contracts/settings_schema.py:130-152
        public const string CLEAN_MODE_HIDE = "hide";
        public const string CLEAN_MODE_DELETE = "delete";
        public static readonly StringPair[] CLEAN_MODES = new StringPair[]
        {
            new StringPair(CLEAN_MODE_HIDE, "移入隔离层变灰锁定（默认，不隐藏）"),
            new StringPair(CLEAN_MODE_DELETE, "直接删除（可 Ctrl+Z 撤销）"),
        };
        public static readonly Dictionary<string, string> CLEAN_MODE_LABELS;

        public const string CLEAN_SCOPE_REGION = "region";
        public static readonly StringPair[] CLEAN_SCOPES = new StringPair[]
        {
            new StringPair(CLEAN_SCOPE_REGION, "框选局部区域"),
        };
        public static readonly Dictionary<string, string> CLEAN_SCOPE_LABELS;

        public const int CLEAN_DEFAULT_COLOR = 8;
        public static readonly StringIntPair[] CLEAN_COLORS;
        public static readonly Dictionary<string, int> CLEAN_COLOR_BY_LABEL;
        public static readonly Dictionary<int, string> CLEAN_LABEL_BY_COLOR;

        // V2 Source: src/contracts/settings_schema.py:154-182
        public const int PICK_HIGHLIGHT_DEFAULT_COLOR = Defaults.PICK_HIGHLIGHT_DEFAULT_COLOR;
        public const string PICK_HIGHLIGHT_MODE_DASH = Defaults.PICK_HIGHLIGHT_MODE_DASH;
        public const string PICK_HIGHLIGHT_MODE_DASH_COLOR = Defaults.PICK_HIGHLIGHT_MODE_DASH_COLOR;
        public const string PICK_HIGHLIGHT_DEFAULT_MODE = Defaults.PICK_HIGHLIGHT_DEFAULT_MODE;
        public static readonly StringPair[] PICK_HIGHLIGHT_MODES = new StringPair[]
        {
            new StringPair(PICK_HIGHLIGHT_MODE_DASH, "原生虚线（默认）"),
            new StringPair(PICK_HIGHLIGHT_MODE_DASH_COLOR, "虚线 + 临时变色"),
        };
        public static readonly Dictionary<string, string> PICK_HIGHLIGHT_MODE_LABELS;
        public static readonly Dictionary<string, string> PICK_HIGHLIGHT_MODE_BY_LABEL;
        public static readonly StringIntPair[] PICK_HIGHLIGHT_COLORS = new StringIntPair[]
        {
            new StringIntPair("洋红（ACI 6，默认）", 6),
            new StringIntPair("黄色（ACI 2）", 2),
            new StringIntPair("青色（ACI 4）", 4),
            new StringIntPair("绿色（ACI 3）", 3),
            new StringIntPair("红色（ACI 1）", 1),
            new StringIntPair("蓝色（ACI 5）", 5),
            new StringIntPair("橙色（ACI 30）", 30),
            new StringIntPair("白色（ACI 7）", 7),
        };
        public static readonly Dictionary<string, int> PICK_HIGHLIGHT_COLOR_BY_LABEL;
        public static readonly Dictionary<int, string> PICK_HIGHLIGHT_LABEL_BY_COLOR;

        // V2 Source: src/contracts/settings_schema.py:221-234
        public const string ALIGN_UNLABELED_MODE_AUTO = "auto_number";
        public const string ALIGN_UNLABELED_MODE_KEEP = "keep_unlabeled";
        public static readonly StringPair[] ALIGN_UNLABELED_MODES = new StringPair[]
        {
            new StringPair(ALIGN_UNLABELED_MODE_AUTO, "自动补编号（默认）"),
            new StringPair(ALIGN_UNLABELED_MODE_KEEP, "不自动编号（排在末尾）"),
        };
        public static readonly Dictionary<string, string> ALIGN_UNLABELED_MODE_LABELS;
        public const int ALIGN_AUTO_LABEL_DEFAULT_COLOR = Defaults.ALIGN_AUTO_LABEL_DEFAULT_COLOR;
        public static readonly StringIntPair[] ALIGN_AUTO_LABEL_COLORS;
        public static readonly Dictionary<string, int> ALIGN_AUTO_LABEL_COLOR_BY_LABEL;
        public static readonly Dictionary<int, string> ALIGN_AUTO_LABEL_LABEL_BY_COLOR;
        public const string ALIGN_AUTO_LABEL_DEFAULT_PREFIX = "BH";
        public const string ALIGN_QUANTITY_DEFAULT_UNITS = "GE,个";

        // V2 Source: src/contracts/settings_schema.py:303-304
        public const string CLEAN_IMPURITY_DEFAULT_HOTKEY = Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY;
        public static readonly string[] CLEAN_IMPURITY_LEGACY_HOTKEYS = Defaults.CLEAN_IMPURITY_LEGACY_HOTKEYS;

        // V2 Source: src/contracts/settings_schema.py:368-371
        public static readonly string[] DEFAULT_TASK_CARD_ORDER = new string[]
        {
            "bh", "inset", "cut", "align", "layout",
            "dimension", "overlap", "clean_impurity",
        };

        // V2 Source: src/contracts/settings_schema.py:392-397
        public static readonly SettingSpecTriple[] ALIGN_PARAMS = new SettingSpecTriple[]
        {
            new SettingSpecTriple("align_top_offset", "上距离（向上偏移）", "0"),
            new SettingSpecTriple("align_bottom_offset", "下距离（向下偏移）", "1500"),
            new SettingSpecTriple("align_left_offset", "左距离（向左偏移）", "0"),
            new SettingSpecTriple("align_right_offset", "右距离（向右偏移）", "0"),
        };

        // V2 Source: src/contracts/settings_schema.py:399-412
        public static readonly SettingSpecTriple[] LAYOUT_PARAMS = new SettingSpecTriple[]
        {
            new SettingSpecTriple("board_w", "板宽", "1220"),
            new SettingSpecTriple("board_h", "板高", "2400"),
            new SettingSpecTriple("left_margin", "左距离", "15"),
            new SettingSpecTriple("right_margin", "右距离", "15"),
            new SettingSpecTriple("top_margin", "上距离", "40"),
            new SettingSpecTriple("bottom_margin", "下距离", "7"),
            new SettingSpecTriple("piece_gap", "件间距", "15"),
            new SettingSpecTriple("label_gap", "编号间距", "15"),
            new SettingSpecTriple("label_col_gap", "编号列距", "35"),
            new SettingSpecTriple("label_row_gap", "编号行距", "15"),
            new SettingSpecTriple("board_gap", "板间距", "600"),
            new SettingSpecTriple("board_offset_x", "板起点偏移", "1500"),
        };

        // V2 Source: src/contracts/settings_schema.py:415-429
        public static readonly string[] LAYOUT_DEFAULT_CUSTOMERS = new string[]
        {
            "川博", "公然", "创博", "众屹", "科凡", "线条", "叁叶", "山峰顶",
            "恒丰", "恒峰", "尚盟", "神州", "得胜", "德林", "同尚", "李斌",
            "李新", "覃福", "阿涛", "阿蒙", "世能", "伟顿", "双普", "锐普",
            "何帅", "国景", "锦祥", "旭升", "鸿建", "守信", "居尔美", "梁家明",
            "凌自然", "旺晶", "吕军", "亮群", "刘生", "中式", "湘妃", "暖暖",
            "雪天", "孙亮", "孙耀辉", "久诺", "楷圣", "亿莱", "赖生", "千锦",
            "杰铭", "风", "昊旗", "家亮", "刘鹏", "星发现", "喜捷", "DL",
            "瑞辉", "明利莱", "知了", "沪牌", "创禾", "又一佳", "工程", "邹生",
            "佳嘉", "逸禾", "台球灯", "光一美", "亮饰", "徐生", "KD", "陆达华",
            "向日葵", "盛开", "A亮", "韩仕", "恒新", "创鑫", "铂晶", "祥瑞昌",
            "雄冠", "企朗", "晧美", "钰晨", "彭生", "李启中", "锌创", "米洛斯",
            "闫生", "春江", "富赢", "中华", "李江", "黄伍", "魏生", "福运来",
            "傲帝", "七月", "金烨", "也亮", "英皇", "莫生", "应红", "鑫鹏",
        };

        // V2 Source: src/contracts/settings_schema.py:431-437
        public static readonly string[] LAYOUT_DEFAULT_MATERIALS = new string[]
        {
            "PP/1.8", "PP/1.4", "PP/1.2", "PP/1.0", "PP/0.9", "奶白2.5",
            "PC/1.4", "PC/1.2", "A/1.8", "A/1.4", "A/1.2", "A/1.0", "A/0.7",
            "285/1.2", "285/1.4", "透明1.0", "透明1.2", "光面1.2", "防眩光",
            "一体防眩光", "棱晶板", "格栅板", "红色板", "黄色板", "蓝色板",
            "绿色板", "玫红板", "橙色板",
        };

        // V2 Source: src/contracts/settings_schema.py:439-443
        public static readonly string[] LAYOUT_DEFAULT_QUANTITIES;
        public const string LAYOUT_DEFAULT_CUSTOMER = "";
        public const string LAYOUT_DEFAULT_MATERIAL = "";
        public const string LAYOUT_DEFAULT_QUANTITY = "1";

        // V2 Source: src/contracts/settings_schema.py:459-460
        public const string LAYOUT_META_NONE_LABEL = "（不显示）";
        private static readonly string[] _LAYOUT_META_NONE_ALIASES = new string[]
        {
            "", "（不显示）", "(不显示)",
        };

        // V2 Source: src/contracts/settings_schema.py:527-528
        private static readonly Regex _META_INDEX_PREFIX_RE =
            new Regex(@"^\s*\d+\s*[、.．,，:：)）]\s*", RegexOptions.Compiled);
        private static readonly Regex _META_QTY_RANGE_RE =
            new Regex(@"^\s*(\d+)\s*(?:到|至|~|-|—|～)\s*(\d+)\s*$", RegexOptions.Compiled);

        static SettingsSchema()
        {
            INSET_SCOPE_LABELS = BuildStringPairMap(INSET_SCOPES, false);
            INSET_SCOPE_BY_LABEL = BuildStringPairMap(INSET_SCOPES, true);
            INSET_SCOPE_BY_LABEL["按框选范围（默认）"] = INSET_SCOPE_SELECTED;
            INSET_SCOPE_BY_LABEL["按框选范围（默认，先选基准颜色再框选范围，未框选的不内缩）"] = INSET_SCOPE_SELECTED;
            INSET_SCOPE_BY_LABEL["整图同色匹配"] = INSET_SCOPE_SELECTED;
            INSET_SCOPE_BY_LABEL["整图同色匹配（点选基准图元，内缩全图同色）"] = INSET_SCOPE_SELECTED;

            DIMENSION_COLOR_BY_LABEL = BuildLabelToColorMap(DIMENSION_COLORS);
            DIMENSION_LABEL_BY_COLOR = BuildColorToLabelMap(DIMENSION_COLORS);

            BH_COLORS = ConcatColorPairs(
                DIMENSION_COLORS,
                new StringIntPair[] { new StringIntPair("保持原色（不改色）", 0) });
            BH_COLOR_BY_LABEL = BuildLabelToColorMap(BH_COLORS);
            BH_LABEL_BY_COLOR = BuildColorToLabelMap(BH_COLORS);

            BH_SCOPE_BY_LABEL = new Dictionary<string, string>(StringComparer.Ordinal);
            BH_SCOPE_BY_LABEL[BH_SCOPE_ALL_LABEL] = "selected_color";
            BH_SCOPE_BY_LABEL["模型空间全部图元（默认）"] = "selected_color";
            BH_SCOPE_BY_LABEL[BH_SCOPE_COLOR_LABEL] = "selected_color";
            BH_SCOPE_BY_LABEL["仅所选颜色（点选基准图元，默认）"] = "selected_color";
            BH_SCOPE_BY_LABEL["仅所选颜色（点选基准图元）"] = "selected_color";

            DIMENSION_MODE_LABELS = BuildStringPairMap(DIMENSION_MODES, false);
            DIMENSION_MODE_BY_LABEL = BuildStringPairMap(DIMENSION_MODES, true);

            LAYOUT_PACK_MODE_LABELS = BuildStringPairMap(LAYOUT_PACK_MODES, false);
            CLEAN_MODE_LABELS = BuildStringPairMap(CLEAN_MODES, false);
            CLEAN_SCOPE_LABELS = BuildStringPairMap(CLEAN_SCOPES, false);

            CLEAN_COLORS = ConcatColorPairs(
                new StringIntPair[]
                {
                    new StringIntPair("灰色（ACI 8）", 8),
                    new StringIntPair("深灰（ACI 250）", 250),
                    new StringIntPair("浅灰（ACI 9）", 9),
                },
                DIMENSION_COLORS);
            CLEAN_COLOR_BY_LABEL = BuildLabelToColorMap(CLEAN_COLORS);
            CLEAN_LABEL_BY_COLOR = BuildColorToLabelMap(CLEAN_COLORS);

            PICK_HIGHLIGHT_MODE_LABELS = BuildStringPairMap(PICK_HIGHLIGHT_MODES, false);
            PICK_HIGHLIGHT_MODE_BY_LABEL = BuildStringPairMap(PICK_HIGHLIGHT_MODES, true);
            PICK_HIGHLIGHT_MODE_BY_LABEL["原生虚线（默认，保留原色零撞色）"] = PICK_HIGHLIGHT_MODE_DASH;
            PICK_HIGHLIGHT_MODE_BY_LABEL["虚线 + 临时变色（自动防撞色）"] = PICK_HIGHLIGHT_MODE_DASH_COLOR;
            PICK_HIGHLIGHT_COLOR_BY_LABEL = BuildLabelToColorMap(PICK_HIGHLIGHT_COLORS);
            PICK_HIGHLIGHT_LABEL_BY_COLOR = BuildColorToLabelMap(PICK_HIGHLIGHT_COLORS);

            ALIGN_UNLABELED_MODE_LABELS = BuildStringPairMap(ALIGN_UNLABELED_MODES, false);
            ALIGN_AUTO_LABEL_COLORS = DIMENSION_COLORS;
            ALIGN_AUTO_LABEL_COLOR_BY_LABEL = BuildLabelToColorMap(ALIGN_AUTO_LABEL_COLORS);
            ALIGN_AUTO_LABEL_LABEL_BY_COLOR = BuildColorToLabelMap(ALIGN_AUTO_LABEL_COLORS);

            LAYOUT_DEFAULT_QUANTITIES = new string[100];
            for (int i = 0; i < 100; i++)
            {
                LAYOUT_DEFAULT_QUANTITIES[i] = (i + 1).ToString(CultureInfo.InvariantCulture);
            }
        }

        private static Dictionary<string, string> BuildStringPairMap(StringPair[] pairs, bool reverse)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < pairs.Length; i++)
            {
                if (reverse)
                {
                    map[pairs[i].Label] = pairs[i].Key;
                }
                else
                {
                    map[pairs[i].Key] = pairs[i].Label;
                }
            }
            return map;
        }

        private static Dictionary<string, int> BuildLabelToColorMap(StringIntPair[] pairs)
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < pairs.Length; i++)
            {
                map[pairs[i].Label] = pairs[i].Value;
            }
            return map;
        }

        private static Dictionary<int, string> BuildColorToLabelMap(StringIntPair[] pairs)
        {
            Dictionary<int, string> map = new Dictionary<int, string>();
            for (int i = 0; i < pairs.Length; i++)
            {
                map[pairs[i].Value] = pairs[i].Label;
            }
            return map;
        }

        private static StringIntPair[] ConcatColorPairs(StringIntPair[] first, StringIntPair[] second)
        {
            StringIntPair[] combined = new StringIntPair[first.Length + second.Length];
            Array.Copy(first, 0, combined, 0, first.Length);
            Array.Copy(second, 0, combined, first.Length, second.Length);
            return combined;
        }

        private static string FormatObjectString(object value)
        {
            if (value == null)
            {
                return "";
            }
            string s = value as string;
            if (s != null)
            {
                return s;
            }
            if (value is bool)
            {
                return ((bool)value) ? "True" : "False";
            }
            if (value is double)
            {
                return ((double)value).ToString("R", CultureInfo.InvariantCulture);
            }
            if (value is float)
            {
                return ((float)value).ToString("R", CultureInfo.InvariantCulture);
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static bool TryParsePythonInt(object raw, out int result)
        {
            result = 0;
            if (raw == null)
            {
                return false;
            }
            if (raw is bool)
            {
                result = ((bool)raw) ? 1 : 0;
                return true;
            }
            if (raw is int)
            {
                result = (int)raw;
                return true;
            }
            if (raw is long)
            {
                long lv = (long)raw;
                if (lv < int.MinValue || lv > int.MaxValue)
                {
                    return false;
                }
                result = (int)lv;
                return true;
            }
            if (raw is sbyte || raw is byte || raw is short || raw is ushort || raw is uint)
            {
                long lv = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
                if (lv < int.MinValue || lv > int.MaxValue)
                {
                    return false;
                }
                result = (int)lv;
                return true;
            }
            if (raw is double)
            {
                double dv = (double)raw;
                if (double.IsNaN(dv) || double.IsInfinity(dv))
                {
                    return false;
                }
                double trunc = Math.Truncate(dv);
                if (trunc < int.MinValue || trunc > int.MaxValue)
                {
                    return false;
                }
                result = (int)trunc;
                return true;
            }
            if (raw is float)
            {
                double dv = (double)(float)raw;
                if (double.IsNaN(dv) || double.IsInfinity(dv))
                {
                    return false;
                }
                double trunc = Math.Truncate(dv);
                if (trunc < int.MinValue || trunc > int.MaxValue)
                {
                    return false;
                }
                result = (int)trunc;
                return true;
            }
            string text = FormatObjectString(raw).Trim();
            if (text.Length == 0)
            {
                return false;
            }
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result);
        }

        private static bool TryParsePythonFloat(string text, out double value)
        {
            value = 0.0;
            if (text == null)
            {
                return false;
            }
            string trimmed = text.Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }
            string low = trimmed.ToLowerInvariant();
            if (low == "nan" || low == "+nan" || low == "-nan")
            {
                value = double.NaN;
                return true;
            }
            if (low == "inf" || low == "+inf" || low == "infinity" || low == "+infinity")
            {
                value = double.PositiveInfinity;
                return true;
            }
            if (low == "-inf" || low == "-infinity")
            {
                value = double.NegativeInfinity;
                return true;
            }
            try
            {
                value = double.Parse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture);
                return true;
            }
            catch (OverflowException)
            {
                value = trimmed[0] == '-' ? double.NegativeInfinity : double.PositiveInfinity;
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // V2 Source: src/contracts/settings_schema.py:99-102 (normalize_inset_scope)
        public static string NormalizeInsetScope(object scope)
        {
            return INSET_SCOPE_SELECTED;
        }

        // V2 Source: src/contracts/settings_schema.py:105-108 (normalize_bh_scope)
        public static string NormalizeBhScope(object raw)
        {
            return BH_SCOPE_COLOR_LABEL;
        }

        // V2 Source: src/contracts/settings_schema.py:185-196 (normalize_pick_highlight_color_label)
        public static string NormalizePickHighlightColorLabel(object value)
        {
            string strVal = value as string;
            if (strVal != null)
            {
                if (PICK_HIGHLIGHT_COLOR_BY_LABEL.ContainsKey(strVal))
                {
                    return strVal;
                }
                if (strVal == "黄色（ACI 2，默认）")
                {
                    return PICK_HIGHLIGHT_LABEL_BY_COLOR[2];
                }
            }
            int aci;
            if (TryParsePythonInt(value, out aci) && PICK_HIGHLIGHT_LABEL_BY_COLOR.ContainsKey(aci))
            {
                return PICK_HIGHLIGHT_LABEL_BY_COLOR[aci];
            }
            return PICK_HIGHLIGHT_LABEL_BY_COLOR[PICK_HIGHLIGHT_DEFAULT_COLOR];
        }

        // V2 Source: src/contracts/settings_schema.py:199-201 (pick_highlight_color_aci)
        public static int PickHighlightColorAci(object value)
        {
            string label = NormalizePickHighlightColorLabel(value);
            int aci;
            if (PICK_HIGHLIGHT_COLOR_BY_LABEL.TryGetValue(label, out aci))
            {
                return aci;
            }
            return PICK_HIGHLIGHT_DEFAULT_COLOR;
        }

        // V2 Source: src/contracts/settings_schema.py:204-212 (normalize_pick_highlight_mode)
        public static string NormalizePickHighlightMode(object value)
        {
            string strVal = value as string;
            if (strVal != null)
            {
                if (PICK_HIGHLIGHT_MODE_LABELS.ContainsKey(strVal))
                {
                    return strVal;
                }
                string mapped;
                if (PICK_HIGHLIGHT_MODE_BY_LABEL.TryGetValue(strVal, out mapped))
                {
                    return mapped;
                }
            }
            string key = FormatObjectString(value).Trim().ToLowerInvariant();
            if (key == PICK_HIGHLIGHT_MODE_DASH_COLOR)
            {
                return PICK_HIGHLIGHT_MODE_DASH_COLOR;
            }
            return PICK_HIGHLIGHT_DEFAULT_MODE;
        }

        // V2 Source: src/contracts/settings_schema.py:215-218 (pick_highlight_mode_label)
        public static string PickHighlightModeLabel(object value)
        {
            string key = NormalizePickHighlightMode(value);
            string label;
            if (PICK_HIGHLIGHT_MODE_LABELS.TryGetValue(key, out label))
            {
                return label;
            }
            return PICK_HIGHLIGHT_MODE_LABELS[PICK_HIGHLIGHT_DEFAULT_MODE];
        }

        // V2 Source: src/contracts/settings_schema.py:237-241 (normalize_align_unlabeled_mode)
        public static string NormalizeAlignUnlabeledMode(object mode)
        {
            string text = FormatObjectString(mode);
            if (text.Length == 0)
            {
                text = ALIGN_UNLABELED_MODE_AUTO;
            }
            string key = text.Trim().ToLowerInvariant();
            if (ALIGN_UNLABELED_MODE_LABELS.ContainsKey(key))
            {
                return key;
            }
            return ALIGN_UNLABELED_MODE_AUTO;
        }

        // V2 Source: src/contracts/settings_schema.py:244-254 (normalize_align_auto_label_color_label)
        public static string NormalizeAlignAutoLabelColorLabel(object value)
        {
            string text = FormatObjectString(value).Trim();
            if (ALIGN_AUTO_LABEL_COLOR_BY_LABEL.ContainsKey(text))
            {
                return text;
            }
            int num;
            if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out num) &&
                ALIGN_AUTO_LABEL_LABEL_BY_COLOR.ContainsKey(num))
            {
                return ALIGN_AUTO_LABEL_LABEL_BY_COLOR[num];
            }
            return ALIGN_AUTO_LABEL_LABEL_BY_COLOR[ALIGN_AUTO_LABEL_DEFAULT_COLOR];
        }

        private static string StripForbiddenInlineChars(string text)
        {
            return text
                .Replace("|", "")
                .Replace("\"", "")
                .Replace("\\", "")
                .Replace("\r", "")
                .Replace("\n", "")
                .Replace("\t", "");
        }

        // V2 Source: src/contracts/settings_schema.py:257-273 (normalize_align_quantity_units)
        public static string NormalizeAlignQuantityUnits(object raw)
        {
            if (raw == null)
            {
                return ALIGN_QUANTITY_DEFAULT_UNITS;
            }
            string text = StripForbiddenInlineChars(FormatObjectString(raw).Trim());
            string[] tokens = _RE_SPLIT_DELIM.Split(text);
            List<string> output = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < tokens.Length; i++)
            {
                string val = tokens[i].Trim();
                if (val.Length == 0)
                {
                    continue;
                }
                string key = val.ToUpperInvariant();
                if (!seen.ContainsKey(key))
                {
                    seen[key] = true;
                    output.Add(val);
                }
            }
            return string.Join(",", output.ToArray());
        }

        // V2 Source: src/contracts/settings_schema.py:276-287 (normalize_align_auto_label_prefix)
        public static string NormalizeAlignAutoLabelPrefix(object prefix)
        {
            string source = prefix != null
                ? FormatObjectString(prefix)
                : ALIGN_AUTO_LABEL_DEFAULT_PREFIX;
            string text = StripForbiddenInlineChars(source.Trim()).Trim();
            if (text.Length == 0)
            {
                return ALIGN_AUTO_LABEL_DEFAULT_PREFIX;
            }
            if (text.Length > 16)
            {
                return text.Substring(0, 16);
            }
            return text;
        }

        // V2 Source: src/contracts/settings_schema.py:290-300 (normalize_clean_color_label)
        public static string NormalizeCleanColorLabel(object value)
        {
            string text = FormatObjectString(value).Trim();
            if (CLEAN_COLOR_BY_LABEL.ContainsKey(text))
            {
                return text;
            }
            int num;
            if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out num) &&
                CLEAN_LABEL_BY_COLOR.ContainsKey(num))
            {
                return CLEAN_LABEL_BY_COLOR[num];
            }
            return CLEAN_LABEL_BY_COLOR[CLEAN_DEFAULT_COLOR];
        }

        // V2 Source: src/contracts/settings_schema.py:307-320 (normalize_clean_impurity_hotkey)
        public static string NormalizeCleanImpurityHotkey(object raw)
        {
            if (raw == null)
            {
                return CLEAN_IMPURITY_DEFAULT_HOTKEY;
            }
            string text = FormatObjectString(raw).Trim();
            StringBuilder compactBuilder = new StringBuilder(text.Length);
            string lowered = text.ToLowerInvariant();
            for (int i = 0; i < lowered.Length; i++)
            {
                if (!char.IsWhiteSpace(lowered[i]))
                {
                    compactBuilder.Append(lowered[i]);
                }
            }
            string compact = compactBuilder.ToString();
            for (int i = 0; i < CLEAN_IMPURITY_LEGACY_HOTKEYS.Length; i++)
            {
                if (compact == CLEAN_IMPURITY_LEGACY_HOTKEYS[i])
                {
                    return CLEAN_IMPURITY_DEFAULT_HOTKEY;
                }
            }
            return text;
        }

        // V2 Source: src/contracts/settings_schema.py:323-327 (normalize_clean_prompt_delete)
        public static bool NormalizeCleanPromptDelete(object raw)
        {
            if (raw == null)
            {
                return true;
            }
            if (raw is bool)
            {
                return (bool)raw;
            }
            string str = raw as string;
            if (str != null)
            {
                return str.Length > 0;
            }
            if (raw is sbyte || raw is byte || raw is short || raw is ushort ||
                raw is int || raw is uint || raw is long)
            {
                return Convert.ToInt64(raw, CultureInfo.InvariantCulture) != 0L;
            }
            if (raw is ulong)
            {
                return (ulong)raw != 0UL;
            }
            if (raw is double)
            {
                return ((double)raw) != 0.0;
            }
            if (raw is float)
            {
                return ((float)raw) != 0.0f;
            }
            ICollection coll = raw as ICollection;
            if (coll != null)
            {
                return coll.Count > 0;
            }
            return true;
        }

        // V2 Source: src/contracts/settings_schema.py:330-334 (normalize_clean_mode)
        public static string NormalizeCleanMode(object mode)
        {
            string raw = FormatObjectString(mode);
            if (raw.Length == 0)
            {
                raw = CLEAN_MODE_HIDE;
            }
            string key = raw.Trim().ToLowerInvariant();
            if (CLEAN_MODE_LABELS.ContainsKey(key))
            {
                return key;
            }
            return CLEAN_MODE_HIDE;
        }

        // V2 Source: src/contracts/settings_schema.py:337-341 (normalize_clean_scope)
        public static string NormalizeCleanScope(object scope)
        {
            string raw = FormatObjectString(scope);
            if (raw.Length == 0)
            {
                raw = CLEAN_SCOPE_REGION;
            }
            string key = raw.Trim().ToLowerInvariant();
            if (CLEAN_SCOPE_LABELS.ContainsKey(key))
            {
                return key;
            }
            return CLEAN_SCOPE_REGION;
        }

        // V2 Source: src/contracts/settings_schema.py:344-348 (normalize_layout_pack_mode)
        public static string NormalizeLayoutPackMode(object mode)
        {
            string raw = FormatObjectString(mode);
            if (raw.Length == 0)
            {
                raw = LAYOUT_PACK_MODE_DEFAULT;
            }
            string key = raw.Trim().ToLowerInvariant();
            if (LAYOUT_PACK_MODE_LABELS.ContainsKey(key))
            {
                return key;
            }
            return LAYOUT_PACK_MODE_DEFAULT;
        }

        // V2 Source: src/contracts/settings_schema.py:351-365 (normalize_layout_pian_features)
        public static string NormalizeLayoutPianFeatures(object raw)
        {
            List<string> tokens = new List<string>();
            if (raw == null)
            {
                tokens.Add(LAYOUT_PIAN_DEFAULT_FEATURES);
            }
            else if (!(raw is string) && !(raw is IDictionary) && (raw is IEnumerable))
            {
                foreach (object item in (IEnumerable)raw)
                {
                    string[] parts = _RE_SPLIT_DELIM.Split(FormatObjectString(item));
                    for (int i = 0; i < parts.Length; i++)
                    {
                        tokens.Add(parts[i]);
                    }
                }
            }
            else
            {
                string[] parts = _RE_SPLIT_DELIM.Split(FormatObjectString(raw));
                for (int i = 0; i < parts.Length; i++)
                {
                    tokens.Add(parts[i]);
                }
            }

            List<string> output = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < tokens.Count; i++)
            {
                string val = tokens[i].Trim();
                if (val.Length == 0)
                {
                    continue;
                }
                string key = val.ToLowerInvariant();
                if (!seen.ContainsKey(key))
                {
                    seen[key] = true;
                    output.Add(val);
                }
            }
            return string.Join(",", output.ToArray());
        }

        // V2 Source: src/contracts/settings_schema.py:374-389 (normalize_task_card_order)
        public static List<string> NormalizeTaskCardOrder(object raw)
        {
            Dictionary<string, bool> valid = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < DEFAULT_TASK_CARD_ORDER.Length; i++)
            {
                valid[DEFAULT_TASK_CARD_ORDER[i]] = true;
            }
            List<string> ordered = new List<string>(DEFAULT_TASK_CARD_ORDER.Length);
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            IList list = raw as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    string key = FormatObjectString(list[i]).Trim();
                    if (valid.ContainsKey(key) && !seen.ContainsKey(key))
                    {
                        seen[key] = true;
                        ordered.Add(key);
                    }
                }
            }
            for (int i = 0; i < DEFAULT_TASK_CARD_ORDER.Length; i++)
            {
                string key = DEFAULT_TASK_CARD_ORDER[i];
                if (!seen.ContainsKey(key))
                {
                    seen[key] = true;
                    ordered.Add(key);
                }
            }
            return ordered;
        }
    }
}
