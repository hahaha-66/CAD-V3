using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Contracts;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class OptionsAndPieces
    {
        // V2 Source: src/core/layout/options_and_pieces.py:18-131 (layout constants)
        public const double BOARD_W = 1220.0;
        public const double BOARD_H = 2400.0;
        public const double LEFT_MARGIN = 15.0;
        public const double RIGHT_MARGIN = 15.0;
        public const double TOP_MARGIN = 40.0;
        public const double BOTTOM_MARGIN = 7.0;
        public const double EDGE_MARGIN = LEFT_MARGIN;
        public const double PIECE_GAP = 15.0;
        public const double LABEL_GAP = 15.0;
        public const double LABEL_COL_GAP = 35.0;
        public const double LABEL_ROW_GAP = 15.0;
        public const double BOARD_GAP = 600.0;
        public const double BOARD_OFFSET_X = 1500.0;
        public const string PACK_MODE_TAIL_REORDER = "tail_reorder";
        public const string PACK_MODE_COMPACT = "compact";
        public const string PACK_MODE_BOX_SELECT_ORDER = "box_select_order";
        public const string PACK_MODE_LABEL_ORDER_NO_TAIL = "label_order_no_tail";
        public const string DEFAULT_PACK_MODE = PACK_MODE_BOX_SELECT_ORDER;
        public const double PROFILE_STEP = 1.5;
        public const int COMPACT_LOOKAHEAD_BOARDS = 2;
        public const double PROFILE_SAFETY = 0.75;
        public const int PROFILE_TRIALS = 16;
        public const double TILT_STEP = Math.PI / 180.0;
        public const double TILT_LIMIT = Math.PI / 4.0;
        public const double DEFAULT_LABEL_HEIGHT = 160.0;
        public const double MIN_LABEL_WIDTH = 80.0;
        public const double GLYPH_WIDTH_FACTOR = 0.72;
        public const double LABEL_PADDING_FACTOR = 0.20;
        public const double LABEL_WIDTH_SAFETY_FACTOR = 1.20;
        public const double SCAN_WIDTH_MIN_FACTOR = 0.35;
        public const double SCAN_WIDTH_MAX_FACTOR = 1.60;
        public const double EPS = 1.0e-6;

        public static readonly string[] PACK_MODES_KEYS = new string[]
        {
            PACK_MODE_BOX_SELECT_ORDER,
            PACK_MODE_TAIL_REORDER,
            PACK_MODE_COMPACT
        };

        public static readonly string[] PACK_MODES_LABELS = new string[]
        {
            "按编号顺序排版（默认，尾板不自动拼合）",
            "板尾智能重排（按原图顺序，板尾自动拼合）",
            "紧凑优先（全局优先填补空腔，省板材）"
        };

        public static readonly string[] VALID_PACK_MODES = new string[]
        {
            PACK_MODE_BOX_SELECT_ORDER,
            PACK_MODE_TAIL_REORDER,
            PACK_MODE_COMPACT
        };

        public static readonly string[] MARGIN_KEYS = new string[]
        {
            "left_margin",
            "right_margin",
            "top_margin",
            "bottom_margin"
        };

        public static readonly string[] DEFAULT_KEYS = new string[]
        {
            "board_w",
            "board_h",
            "left_margin",
            "right_margin",
            "top_margin",
            "bottom_margin",
            "piece_gap",
            "label_gap",
            "label_col_gap",
            "label_row_gap",
            "board_gap",
            "board_offset_x"
        };

        public static readonly Dictionary<string, double> DEFAULTS =
            BuildDefaults();

        public static readonly Dictionary<string, string> PARAM_NAMES =
            BuildParamNames();

        public const string LAYOUT_LAYER = Defaults.LAYOUT_DEFAULT_LAYER;
        public const string FRAME_LAYER = Defaults.FRAME_DEFAULT_LAYER;
        public const string LEGACY_LAYOUT_LAYER = "排版层";

        public static readonly string[] RESULT_LAYERS = new string[]
        {
            LabelsAndProbe.ALIGN_LAYER,
            LabelsAndProbe.LEGACY_ALIGN_LAYER,
            LAYOUT_LAYER,
            LEGACY_LAYOUT_LAYER
        };

        private static Dictionary<string, double> BuildDefaults()
        {
            Dictionary<string, double> values = new Dictionary<string, double>();
            values["board_w"] = BOARD_W;
            values["board_h"] = BOARD_H;
            values["left_margin"] = LEFT_MARGIN;
            values["right_margin"] = RIGHT_MARGIN;
            values["top_margin"] = TOP_MARGIN;
            values["bottom_margin"] = BOTTOM_MARGIN;
            values["piece_gap"] = PIECE_GAP;
            values["label_gap"] = LABEL_GAP;
            values["label_col_gap"] = LABEL_COL_GAP;
            values["label_row_gap"] = LABEL_ROW_GAP;
            values["board_gap"] = BOARD_GAP;
            values["board_offset_x"] = BOARD_OFFSET_X;
            return values;
        }

        private static Dictionary<string, string> BuildParamNames()
        {
            Dictionary<string, string> values = new Dictionary<string, string>();
            values["board_w"] = "板宽";
            values["board_h"] = "板高";
            values["left_margin"] = "左距离";
            values["right_margin"] = "右距离";
            values["top_margin"] = "上距离";
            values["bottom_margin"] = "下距离";
            values["piece_gap"] = "件间距";
            values["label_gap"] = "编号间距";
            values["label_col_gap"] = "编号列距";
            values["label_row_gap"] = "编号行距";
            values["board_gap"] = "板间距";
            values["board_offset_x"] = "板起点偏移（选中右侧）";
            return values;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:145-150 (_as_float)
        public static double _as_float(object value, double defaultValue)
        {
            try
            {
                if (value == null)
                {
                    return defaultValue;
                }
                if (value is double)
                {
                    return (double)value;
                }
                if (value is float)
                {
                    return (float)value;
                }
                if (value is int)
                {
                    return (int)value;
                }
                if (value is long)
                {
                    return (long)value;
                }
                return double.Parse(
                    Convert.ToString(value, CultureInfo.InvariantCulture),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return defaultValue;
            }
            catch (InvalidCastException)
            {
                return defaultValue;
            }
            catch (OverflowException)
            {
                return defaultValue;
            }
        }

        // V2 Source: src/core/layout/options_and_pieces.py:145-150 (_as_float default)
        public static double _as_float(object value)
        {
            return _as_float(value, 0.0);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:153-154 (_box_size)
        public static Size2D _box_size(BBox box)
        {
            return new Size2D(box.X1 - box.X0, box.Y1 - box.Y0);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:157-158 (_box_center)
        public static Point2D _box_center(BBox box)
        {
            return new Point2D(
                (box.X0 + box.X1) / 2.0,
                (box.Y0 + box.Y1) / 2.0);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:161-165 (_box_inside)
        public static bool _box_inside(BBox inner, BBox outer)
        {
            return inner.X0 >= outer.X0 - EPS &&
                inner.Y0 >= outer.Y0 - EPS &&
                inner.X1 <= outer.X1 + EPS &&
                inner.Y1 <= outer.Y1 + EPS;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:168-172 (_boxes_overlap)
        public static bool _boxes_overlap(BBox first, BBox second)
        {
            return !(first.X1 <= second.X0 + EPS ||
                second.X1 <= first.X0 + EPS ||
                first.Y1 <= second.Y0 + EPS ||
                second.Y1 <= first.Y0 + EPS);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:175-179 (_axis_gap)
        public static Size2D _axis_gap(BBox first, BBox second)
        {
            double dx = Math.Max(
                Math.Max(first.X0 - second.X1, second.X0 - first.X1),
                0.0);
            double dy = Math.Max(
                Math.Max(first.Y0 - second.Y1, second.Y0 - first.Y1),
                0.0);
            return new Size2D(dx, dy);
        }

        private static bool HasKey(IDictionary<string, object> data, string key)
        {
            return data != null && data.ContainsKey(key);
        }

        private static object GetValue(
            IDictionary<string, object> data,
            string key)
        {
            object value;
            if (data != null && data.TryGetValue(key, out value))
            {
                return value;
            }
            return null;
        }

        private static string PyText(object value)
        {
            if (value == null)
            {
                return "";
            }
            if (value is string)
            {
                return (string)value;
            }
            if (value is bool)
            {
                return (bool)value ? "True" : "False";
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static bool PyTruthy(object value)
        {
            if (value == null)
            {
                return false;
            }
            if (value is bool)
            {
                return (bool)value;
            }
            if (value is string)
            {
                return ((string)value).Length > 0;
            }
            if (value is int)
            {
                return (int)value != 0;
            }
            if (value is long)
            {
                return (long)value != 0;
            }
            if (value is double)
            {
                return (double)value != 0.0;
            }
            if (value is float)
            {
                return (float)value != 0.0;
            }
            if (value is IDictionary<string, object>)
            {
                return ((IDictionary<string, object>)value).Count > 0;
            }
            if (value is System.Collections.ICollection)
            {
                return ((System.Collections.ICollection)value).Count > 0;
            }
            return true;
        }

        private static bool IsBlankString(object value)
        {
            return value is string && ((string)value).Trim().Length == 0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) &&
                !double.IsInfinity(value);
        }

        private static string ParamDisplayName(string key)
        {
            string name;
            if (key != null && PARAM_NAMES.TryGetValue(key, out name))
            {
                return name;
            }
            return key ?? "";
        }

        private static double ParseOptionNumber(object raw, string key)
        {
            try
            {
                if (raw is double)
                {
                    return (double)raw;
                }
                if (raw is float)
                {
                    return (float)raw;
                }
                if (raw is int)
                {
                    return (int)raw;
                }
                if (raw is long)
                {
                    return (long)raw;
                }
                return double.Parse(
                    Convert.ToString(raw, CultureInfo.InvariantCulture),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                throw new ArgumentException(
                    "排版参数“" + ParamDisplayName(key) +
                    "”不是有效数字：" + PyText(raw));
            }
            catch (OverflowException)
            {
                throw new ArgumentException(
                    "排版参数“" + ParamDisplayName(key) +
                    "”不是有效数字：" + PyText(raw));
            }
        }

        // V2 Source: src/core/layout/options_and_pieces.py:170-286 (normalize_options)
        public static LayoutOptions normalize_options(
            IDictionary<string, object> options)
        {
            IDictionary<string, object> source = options ??
                new Dictionary<string, object>();
            Dictionary<string, double> values =
                new Dictionary<string, double>();
            double? legacyEdge = null;
            bool marginMissing = false;
            for (int index = 0; index < MARGIN_KEYS.Length; index++)
            {
                if (!source.ContainsKey(MARGIN_KEYS[index]))
                {
                    marginMissing = true;
                    break;
                }
            }
            if (marginMissing && source.ContainsKey("edge_margin"))
            {
                object rawEdge = source["edge_margin"];
                if (rawEdge != null && !IsBlankString(rawEdge))
                {
                    double parsedEdge;
                    try
                    {
                        parsedEdge = ParseOptionNumber(rawEdge, "旧边距");
                    }
                    catch (ArgumentException)
                    {
                        throw new ArgumentException(
                            "排版参数“旧边距”不是有效数字：" +
                            PyText(rawEdge));
                    }
                    if (!IsFinite(parsedEdge))
                    {
                        throw new ArgumentException(
                            "排版参数“旧边距”不是有效数字：" +
                            PyText(rawEdge));
                    }
                    if (parsedEdge < 0.0)
                    {
                        throw new ArgumentException("旧边距不能为负数");
                    }
                    legacyEdge = parsedEdge;
                }
            }
            for (int index = 0; index < DEFAULT_KEYS.Length; index++)
            {
                string key = DEFAULT_KEYS[index];
                object raw;
                bool isMargin = false;
                for (int marginIndex = 0;
                    marginIndex < MARGIN_KEYS.Length;
                    marginIndex++)
                {
                    if (MARGIN_KEYS[marginIndex] == key)
                    {
                        isMargin = true;
                        break;
                    }
                }
                if (isMargin && !source.ContainsKey(key) &&
                    legacyEdge.HasValue)
                {
                    raw = legacyEdge.Value;
                }
                else
                {
                    raw = source.ContainsKey(key)
                        ? source[key]
                        : DEFAULTS[key];
                }
                if (raw == null || IsBlankString(raw))
                {
                    raw = DEFAULTS[key];
                }
                double value = ParseOptionNumber(raw, key);
                if (!IsFinite(value))
                {
                    throw new ArgumentException(
                        "排版参数“" + ParamDisplayName(key) +
                        "”不是有效数字：" + PyText(raw));
                }
                values[key] = value;
            }
            if (values["board_w"] < 100.0 ||
                values["board_h"] < 100.0)
            {
                throw new ArgumentException(
                    "板材尺寸太小：宽、高都必须不小于 100 mm");
            }
            for (int index = 0; index < MARGIN_KEYS.Length; index++)
            {
                if (values[MARGIN_KEYS[index]] < 0.0)
                {
                    throw new ArgumentException(
                        PARAM_NAMES[MARGIN_KEYS[index]] + "不能为负数");
                }
            }
            if (values["piece_gap"] < 0.0)
            {
                throw new ArgumentException("件间距不能为负数");
            }
            if (values["label_gap"] < 0.0)
            {
                throw new ArgumentException("编号间距不能为负数");
            }
            if (values["label_col_gap"] < 0.0)
            {
                throw new ArgumentException("编号列距不能为负数");
            }
            if (values["label_row_gap"] < 0.0)
            {
                throw new ArgumentException("编号行距不能为负数");
            }
            if (values["board_gap"] < 0.0)
            {
                throw new ArgumentException("板间距不能为负数");
            }
            if (values["board_offset_x"] < 0.0)
            {
                throw new ArgumentException(
                    "板起点偏移（选中右侧）不能为负数");
            }
            double innerW = values["board_w"] -
                values["left_margin"] - values["right_margin"];
            double innerH = values["board_h"] -
                values["bottom_margin"] - values["top_margin"];
            if (innerW < 20.0 || innerH < 20.0)
            {
                throw new ArgumentException(
                    "板材内区太小：板宽 " +
                    values["board_w"].ToString("0.0", CultureInfo.InvariantCulture) +
                    "、板高 " +
                    values["board_h"].ToString("0.0", CultureInfo.InvariantCulture) +
                    "、左 " +
                    values["left_margin"].ToString("0.0", CultureInfo.InvariantCulture) +
                    "、右 " +
                    values["right_margin"].ToString("0.0", CultureInfo.InvariantCulture) +
                    "、上 " +
                    values["top_margin"].ToString("0.0", CultureInfo.InvariantCulture) +
                    "、下 " +
                    values["bottom_margin"].ToString("0.0", CultureInfo.InvariantCulture) +
                    " mm");
            }
            LayoutOptions result = new LayoutOptionsPart2();
            result.BoardW = values["board_w"];
            result.BoardH = values["board_h"];
            result.LeftMargin = values["left_margin"];
            result.RightMargin = values["right_margin"];
            result.TopMargin = values["top_margin"];
            result.BottomMargin = values["bottom_margin"];
            result.PieceGap = values["piece_gap"];
            result.LabelGap = values["label_gap"];
            result.LabelColGap = values["label_col_gap"];
            result.LabelRowGap = values["label_row_gap"];
            result.BoardGap = values["board_gap"];
            result.BoardOffsetX = values["board_offset_x"];
            result.InnerW = innerW;
            result.InnerH = innerH;
            result.EdgeMargin = legacyEdge.HasValue
                ? legacyEdge.Value
                : values["left_margin"];
            object rawMode = GetValue(source, "pack_mode");
            string packMode;
            if (rawMode == null || IsBlankString(rawMode))
            {
                packMode = DEFAULT_PACK_MODE;
            }
            else
            {
                packMode = PyText(rawMode).Trim().ToLowerInvariant();
            }
            if (packMode == PACK_MODE_LABEL_ORDER_NO_TAIL)
            {
                packMode = PACK_MODE_BOX_SELECT_ORDER;
            }
            bool validMode = false;
            for (int index = 0; index < VALID_PACK_MODES.Length; index++)
            {
                if (VALID_PACK_MODES[index] == packMode)
                {
                    validMode = true;
                    break;
                }
            }
            if (!validMode)
            {
                throw new ArgumentException(
                    "排版模式无效：" + PyText(rawMode));
            }
            result.PackMode = packMode;
            object rawFeatures = GetValue(source, "layout_pian_features");
            string[] features =
                LabelsAndProbe.NormalizeCopyFeatures(rawFeatures);
            result.LayoutPianFeatures = new List<string>();
            for (int index = 0; index < features.Length; index++)
            {
                result.LayoutPianFeatures.Add(features[index]);
            }
            string layoutLayer = PyText(
                GetValue(source, "layout_layer")).Trim();
            result.LayoutLayer = layoutLayer.Length == 0
                ? LAYOUT_LAYER
                : layoutLayer;
            string frameLayer = PyText(
                GetValue(source, "frame_layer")).Trim();
            result.FrameLayer = frameLayer.Length == 0
                ? FRAME_LAYER
                : frameLayer;
            string alignLayer = PyText(
                GetValue(source, "align_layer")).Trim();
            result.AlignLayer = alignLayer.Length == 0
                ? LabelsAndProbe.ALIGN_LAYER
                : alignLayer;
            object rawCustomer = GetValue(source, "customer");
            if (rawCustomer == null)
            {
                rawCustomer = GetValue(source, "layout_customer");
            }
            object rawMaterial = GetValue(source, "material");
            if (rawMaterial == null)
            {
                rawMaterial = GetValue(source, "layout_material");
            }
            object rawQuantity = GetValue(source, "quantity");
            if (rawQuantity == null)
            {
                rawQuantity = GetValue(source, "layout_quantity");
            }
            result.Customer = PyText(rawCustomer)
                .Replace("\r", " ").Replace("\n", " ").Trim();
            result.Material = PyText(rawMaterial)
                .Replace("\r", " ").Replace("\n", " ").Trim();
            result.Quantity = PyText(rawQuantity)
                .Replace("\r", " ").Replace("\n", " ").Trim();
            if (source.ContainsKey("restrict_to_source_layers"))
            {
                result.RestrictToSourceLayers =
                    PyTruthy(source["restrict_to_source_layers"]);
            }
            CopyExtendedOption(source, "extra_safety_mm", result);
            CopyExtendedOption(source, "force_bbox_envelope", result);
            CopyExtendedOption(source, "force_bbox_labels", result);
            CopyExtendedOption(source, "allow_partial_skip_rejected", result);
            CopyExtendedOption(source, "force_synthetic_labels", result);
            CopyExtendedOption(source, "selected_text_handles", result);
            CopyExtendedOption(source, "clean_layer", result);
            CopyExtendedOption(source, "auto_label_fallback", result);
            CopyExtendedOption(source, "_allow_copy_fast_replicate", result);
            return result;
        }

        private static void CopyExtendedOption(
            IDictionary<string, object> source,
            string key,
            LayoutOptions result)
        {
            if (!source.ContainsKey(key))
            {
                return;
            }
            object value = source[key];
            if (key == "extra_safety_mm")
            {
                result.ExtraSafetyMm = _as_float(value, 0.0);
            }
            else if (key == "force_bbox_envelope")
            {
                result.ForceBboxEnvelope = PyTruthy(value);
            }
            else if (key == "force_bbox_labels")
            {
                result.ForceBboxLabels = ReadStringList(value);
            }
            else if (key == "allow_partial_skip_rejected")
            {
                result.AllowPartialSkipRejected = PyTruthy(value);
            }
            else if (key == "force_synthetic_labels")
            {
                result.ForceSyntheticLabels = PyTruthy(value);
            }
            else if (key == "selected_text_handles")
            {
                result.SelectedTextHandles = ReadStringList(value);
            }
            else if (key == "clean_layer")
            {
                result.CleanLayer = PyText(value);
            }
            else if (key == "auto_label_fallback")
            {
                result.AutoLabelFallback = PyTruthy(value);
            }
            else if (key == "_allow_copy_fast_replicate")
            {
                LayoutPart2.SetAllowCopyFastReplicate(
                    result, PyTruthy(value));
            }
        }

        private static List<string> ReadStringList(object value)
        {
            List<string> result = new List<string>();
            if (value == null)
            {
                return result;
            }
            if (value is string)
            {
                result.Add((string)value);
                return result;
            }
            System.Collections.IEnumerable enumerable =
                value as System.Collections.IEnumerable;
            if (enumerable != null)
            {
                foreach (object item in enumerable)
                {
                    result.Add(PyText(item));
                }
            }
            return result;
        }

        // V2 Source: src/core/layout/options_and_pieces.py:289-318 (layout_params)
        public static LayoutOptions layout_params(
            IDictionary<string, object> layout)
        {
            IDictionary<string, object> source = layout ??
                new Dictionary<string, object>();
            object paramsValue = GetValue(source, "params");
            IDictionary<string, object> paramsMap =
                paramsValue as IDictionary<string, object>;
            if (paramsMap != null && paramsMap.Count > 0)
            {
                return normalize_options(paramsMap);
            }
            Dictionary<string, object> options =
                new Dictionary<string, object>();
            options["board_w"] = source.ContainsKey("board_width")
                ? source["board_width"]
                : DEFAULTS["board_w"];
            options["board_h"] = source.ContainsKey("board_height")
                ? source["board_height"]
                : DEFAULTS["board_h"];
            object legacyEdge = GetValue(source, "edge_margin");
            for (int index = 0; index < MARGIN_KEYS.Length; index++)
            {
                string key = MARGIN_KEYS[index];
                object fallback = legacyEdge != null
                    ? legacyEdge
                    : (object)DEFAULTS[key];
                options[key] = source.ContainsKey(key)
                    ? source[key]
                    : fallback;
            }
            string[] extraKeys = new string[]
            {
                "piece_gap",
                "label_gap",
                "label_col_gap",
                "label_row_gap",
                "board_gap",
                "board_offset_x"
            };
            for (int index = 0; index < extraKeys.Length; index++)
            {
                string key = extraKeys[index];
                options[key] = source.ContainsKey(key)
                    ? source[key]
                    : (object)DEFAULTS[key];
            }
            if (legacyEdge != null)
            {
                options["edge_margin"] = legacyEdge;
            }
            if (GetValue(source, "pack_mode") != null)
            {
                options["pack_mode"] = source["pack_mode"];
            }
            if (source.ContainsKey("layout_pian_features"))
            {
                options["layout_pian_features"] =
                    source["layout_pian_features"];
            }
            string[] layerKeys = new string[]
            {
                "layout_layer",
                "frame_layer",
                "align_layer"
            };
            for (int index = 0; index < layerKeys.Length; index++)
            {
                string key = layerKeys[index];
                if (PyTruthy(GetValue(source, key)))
                {
                    options[key] = source[key];
                }
            }
            return normalize_options(options);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:321-390 (_label_metrics)
        public static LabelMetrics _label_metrics(
            AlignGroup group,
            double defaultHeight,
            double? textHeightOverride)
        {
            ScanText text = group == null ? null : group.Text;
            string label = group == null || group.Label == null
                ? ""
                : group.Label;
            double sourceHeight = text == null
                ? defaultHeight
                : _as_float(text.Height, defaultHeight);
            if (sourceHeight <= 0.0)
            {
                sourceHeight = defaultHeight;
            }
            double textHeight = textHeightOverride.HasValue
                ? _as_float(textHeightOverride.Value, 0.0)
                : 0.0;
            if (textHeight <= 0.0)
            {
                textHeight = sourceHeight;
            }
            if (textHeight <= 0.0)
            {
                textHeight = defaultHeight;
            }
            double boxHeight = 0.0;
            double boxWidth = 0.0;
            if (text != null &&
                text.LL.HasValue &&
                text.UR.HasValue)
            {
                boxWidth = Math.Abs(
                    text.UR.Value.X - text.LL.Value.X);
                boxHeight = Math.Abs(
                    text.UR.Value.Y - text.LL.Value.Y);
                double rotation = text.Rotation.HasValue
                    ? _as_float(text.Rotation.Value, 0.0)
                    : 0.0;
                if (Math.Abs(Math.Sin(rotation)) > 0.707106781)
                {
                    double swap = boxWidth;
                    boxWidth = boxHeight;
                    boxHeight = swap;
                }
            }
            if (textHeightOverride.HasValue && sourceHeight > 0.0)
            {
                double scale = textHeight / sourceHeight;
                boxWidth *= scale;
                boxHeight *= scale;
            }
            int characters = Math.Max(1, label.Length);
            double estimate = Math.Max(
                MIN_LABEL_WIDTH,
                textHeight * (characters * GLYPH_WIDTH_FACTOR +
                    LABEL_PADDING_FACTOR));
            double minimumScan = Math.Max(
                MIN_LABEL_WIDTH,
                textHeight * SCAN_WIDTH_MIN_FACTOR);
            double maximumScan = estimate * SCAN_WIDTH_MAX_FACTOR;
            double width;
            if (boxWidth >= minimumScan && boxWidth <= maximumScan)
            {
                width = Math.Max(boxWidth, estimate);
            }
            else
            {
                width = estimate;
            }
            width *= LABEL_WIDTH_SAFETY_FACTOR;
            double plausibleBoxHeight = 0.0;
            if (boxHeight > 0.0 && boxHeight <= textHeight * 4.0)
            {
                plausibleBoxHeight = boxHeight;
            }
            double height = Math.Max(
                defaultHeight,
                Math.Max(textHeight * 1.5, plausibleBoxHeight));
            width = Math.Max(MIN_LABEL_WIDTH, width);
            return new LabelMetrics(height, width, textHeight);
        }

        // V2 Source: src/core/layout/options_and_pieces.py:393-458 (uniform_label_text_height)
        public static double uniform_label_text_height(
            IList<LayoutPiece> pieces)
        {
            List<double> heights = new List<double>();
            double pieceMaxDim = 0.0;
            List<double> pieceShorts = new List<double>();
            if (pieces != null)
            {
                for (int index = 0; index < pieces.Count; index++)
                {
                    LayoutPiece piece = pieces[index];
                    AlignGroup group = piece.Group;
                    ScanText text = group == null ? null : group.Text;
                    double height = text == null
                        ? 0.0
                        : _as_float(text.Height, 0.0);
                    if (height <= 0.0 && text != null)
                    {
                        BBox? box = LabelsAndProbe.BBoxOf(text);
                        if (box.HasValue)
                        {
                            height = box.Value.Y1 - box.Value.Y0;
                        }
                    }
                    if (height > 0.0)
                    {
                        heights.Add(height);
                    }
                    double pieceWidth = _as_float(piece.Width, 0.0);
                    double pieceHeight = _as_float(piece.Height, 0.0);
                    if (pieceWidth <= 0.0 || pieceHeight <= 0.0)
                    {
                        BBox? box = null;
                        if (piece.ComponentBox.Width > 0.0 ||
                            piece.ComponentBox.Height > 0.0)
                        {
                            box = piece.ComponentBox;
                        }
                        else if (group != null)
                        {
                            box = group.BBox;
                        }
                        if (box.HasValue)
                        {
                            pieceWidth = Math.Abs(
                                box.Value.X1 - box.Value.X0);
                            pieceHeight = Math.Abs(
                                box.Value.Y1 - box.Value.Y0);
                        }
                    }
                    if (pieceWidth > 0.0 && pieceHeight > 0.0)
                    {
                        double maxValue;
                        double minValue;
                        if (pieceWidth >= pieceHeight)
                        {
                            maxValue = pieceWidth;
                            minValue = pieceHeight;
                        }
                        else
                        {
                            maxValue = pieceHeight;
                            minValue = pieceWidth;
                        }
                        if (maxValue > pieceMaxDim)
                        {
                            pieceMaxDim = maxValue;
                        }
                        pieceShorts.Add(minValue);
                    }
                }
            }
            if (heights.Count == 0)
            {
                return 0.0;
            }
            heights.Sort();
            double result;
            if (heights.Count >= 2)
            {
                double median = heights[heights.Count / 2];
                double cutoff = median * 0.25;
                if (cutoff > 15.0)
                {
                    cutoff = 15.0;
                }
                List<double> filtered = new List<double>();
                for (int index = 0; index < heights.Count; index++)
                {
                    if (heights[index] >= cutoff)
                    {
                        filtered.Add(heights[index]);
                    }
                }
                result = filtered.Count > 0
                    ? filtered[0]
                    : heights[0];
            }
            else
            {
                result = heights[0];
            }
            if (pieceMaxDim >= 200.0 && result < 15.0)
            {
                double medianPieceShort;
                if (pieceShorts.Count > 0)
                {
                    pieceShorts.Sort();
                    medianPieceShort =
                        pieceShorts[pieceShorts.Count / 2];
                }
                else
                {
                    medianPieceShort = pieceMaxDim;
                }
                double floorHeight = medianPieceShort * 0.15;
                if (floorHeight < 15.0)
                {
                    floorHeight = 15.0;
                }
                else if (floorHeight > 25.0)
                {
                    floorHeight = 25.0;
                }
                if (result < floorHeight)
                {
                    result = floorHeight;
                }
            }
            return result;
        }

    }
}
