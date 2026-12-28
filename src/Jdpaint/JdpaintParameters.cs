using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PureCS.Jdpaint
{
    /// <summary>
    /// Validation error raised by JDPaint parameter models.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/parameters.py.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/parameters.py:9-10 (ParameterError)
    public class ParameterError : FormatException
    {
        public ParameterError(string message)
            : base(message)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:99-105 (RadiusCompensation)
    public static class RadiusCompensation
    {
        public static readonly string[] Values = new string[]
        {
            "关闭",
            "向外偏移",
            "向内偏移"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:108-113 (ApproachMethod)
    public static class ApproachMethod
    {
        public static readonly string[] Values = new string[]
        {
            "直线",
            "圆弧"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:116-121 (CuttingDirection)
    public static class CuttingDirection
    {
        public static readonly string[] Values = new string[]
        {
            "顺铣优先",
            "逆铣优先"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:124-129 (MachiningOrder)
    public static class MachiningOrder
    {
        public static readonly string[] Values = new string[]
        {
            "区域优先",
            "高度优先"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:132-139 (RampingMode)
    public static class RampingMode
    {
        public static readonly string[] Values = new string[]
        {
            "关闭",
            "直线连接",
            "直线相切",
            "圆弧相切"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:142-150 (ApproachStyle)
    public static class ApproachStyle
    {
        public static readonly string[] Values = new string[]
        {
            "关闭",
            "直线连接",
            "直线相切",
            "圆弧相切"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:153-160 (ApproachFailure)
    public static class ApproachFailure
    {
        public static readonly string[] Values = new string[]
        {
            "忽略进刀",
            "使用直线连接",
            "缩短进刀长度"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    // V2 Source: src/jdpaint_samecolor/parameters.py:163-173 (ApproachPosition)
    public static class ApproachPosition
    {
        public static readonly string[] Values = new string[]
        {
            "自动查找",
            "轮廓起点",
            "左下角",
            "左上角",
            "右下角",
            "右上角"
        };

        public static string Coerce(object value, string label)
        {
            return JdpaintParameters.Choice(value, Values, label);
        }
    }

    /// <summary>
    /// Controls on the JDPaint wizard page 1, 设定加工范围.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/parameters.py:181-225 (ContourParameters)
    public sealed class ContourParameters
    {
        private readonly string _radiusCompensation;
        private readonly double _surfaceHeight;
        private readonly double _machiningDepth;
        private readonly double _sideAngle;
        private readonly double _allowance;

        public string RadiusCompensation { get { return _radiusCompensation; } }
        public double SurfaceHeight { get { return _surfaceHeight; } }
        public double MachiningDepth { get { return _machiningDepth; } }
        public double SideAngle { get { return _sideAngle; } }
        public double Allowance { get { return _allowance; } }

        public ContourParameters()
            : this("向外偏移", 0.0, 25.0, 0.0, 0.0)
        {
        }

        public ContourParameters(
            object radiusCompensation,
            object surfaceHeight,
            object machiningDepth,
            object sideAngle,
            object allowance)
        {
            _radiusCompensation = PureCS.Jdpaint.RadiusCompensation.Coerce(
                radiusCompensation, "半径补偿");
            _surfaceHeight = JdpaintParameters.Number(
                surfaceHeight, "表面高度", -1000000.0, 1000000.0, true);
            _machiningDepth = JdpaintParameters.Number(
                machiningDepth, "加工深度", -1000000.0, 1000000.0, true);
            _sideAngle = JdpaintParameters.Number(
                sideAngle, "侧面角度", -89.999, 89.999, true);
            _allowance = JdpaintParameters.Number(
                allowance, "加工余量", 0.0, 1000000.0, true);
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:205-212 (ContourParameters.to_dict)
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["radius_compensation"] = RadiusCompensation;
            dict["surface_height"] = SurfaceHeight;
            dict["machining_depth"] = MachiningDepth;
            dict["side_angle"] = SideAngle;
            dict["allowance"] = Allowance;
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:214-225 (ContourParameters.from_dict)
        public static ContourParameters FromDict(object data)
        {
            Dictionary<string, object> dict = data as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ParameterError("轮廓切割参数格式不正确。");
            }
            return new ContourParameters(
                JdpaintParameters.GetOrNull(dict, "radius_compensation"),
                JdpaintParameters.GetOrNull(dict, "surface_height"),
                JdpaintParameters.GetOrNull(dict, "machining_depth"),
                JdpaintParameters.GetOrNull(dict, "side_angle"),
                JdpaintParameters.GetOrNull(dict, "allowance"));
        }
    }

    /// <summary>
    /// Tool choice and page 2 machining settings.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/parameters.py:228-281 (ToolParameters)
    public sealed class ToolParameters
    {
        private readonly string _groupName;
        private readonly string _toolName;
        private readonly string _approachMethod;
        private readonly double _machiningPrecision;
        private readonly string _cuttingDirection;
        private readonly string _machiningOrder;

        public string GroupName { get { return _groupName; } }
        public string ToolName { get { return _toolName; } }
        public string ApproachMethod { get { return _approachMethod; } }
        public double MachiningPrecision { get { return _machiningPrecision; } }
        public string CuttingDirection { get { return _cuttingDirection; } }
        public string MachiningOrder { get { return _machiningOrder; } }

        public ToolParameters(object groupName, object toolName)
            : this(groupName, toolName, "直线", 0.01, "逆铣优先", "区域优先")
        {
        }

        public ToolParameters(
            object groupName,
            object toolName,
            object approachMethod)
            : this(groupName, toolName, approachMethod, 0.01, "逆铣优先", "区域优先")
        {
        }

        public ToolParameters(
            object groupName,
            object toolName,
            object approachMethod,
            object machiningPrecision,
            object cuttingDirection,
            object machiningOrder)
        {
            _groupName = JdpaintParameters.CleanText(groupName, "刀具组");
            _toolName = JdpaintParameters.CleanText(toolName, "刀具");
            _approachMethod = PureCS.Jdpaint.ApproachMethod.Coerce(
                approachMethod, "逼近方式");
            _machiningPrecision = JdpaintParameters.Number(
                machiningPrecision, "加工精度", 0.0001, 1000.0, true);
            _cuttingDirection = PureCS.Jdpaint.CuttingDirection.Coerce(
                cuttingDirection, "走刀方向");
            _machiningOrder = PureCS.Jdpaint.MachiningOrder.Coerce(
                machiningOrder, "加工顺序");
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:259-267 (ToolParameters.to_dict)
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["group_name"] = GroupName;
            dict["tool_name"] = ToolName;
            dict["approach_method"] = ApproachMethod;
            dict["machining_precision"] = MachiningPrecision;
            dict["cutting_direction"] = CuttingDirection;
            dict["machining_order"] = MachiningOrder;
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:269-281 (ToolParameters.from_dict)
        public static ToolParameters FromDict(object data)
        {
            Dictionary<string, object> dict = data as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ParameterError("刀具参数格式不正确。");
            }
            return new ToolParameters(
                JdpaintParameters.GetOrNull(dict, "group_name"),
                JdpaintParameters.GetOrNull(dict, "tool_name"),
                JdpaintParameters.GetOrNull(dict, "approach_method"),
                JdpaintParameters.GetOrNull(dict, "machining_precision"),
                JdpaintParameters.GetOrNull(dict, "cutting_direction"),
                JdpaintParameters.GetOrNull(dict, "machining_order"));
        }
    }

    /// <summary>
    /// Controls on the JDPaint wizard page 3, 设定切削用量.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/parameters.py:284-337 (CuttingParameters)
    public sealed class CuttingParameters
    {
        private readonly int _spindleSpeed;
        private readonly double _feedSpeed;
        private readonly double _cutDepth;
        private readonly double _slotDepth;
        private readonly double _pathSpacing;
        private readonly double _rampingAngle;
        private readonly string _rampingMode;

        public int SpindleSpeed { get { return _spindleSpeed; } }
        public double FeedSpeed { get { return _feedSpeed; } }
        public double CutDepth { get { return _cutDepth; } }
        public double SlotDepth { get { return _slotDepth; } }
        public double PathSpacing { get { return _pathSpacing; } }
        public double RampingAngle { get { return _rampingAngle; } }
        public string RampingMode { get { return _rampingMode; } }

        public CuttingParameters()
            : this(16000, 6.0, 1.0, 0.0, 0.5, 0.5, "关闭")
        {
        }

        public CuttingParameters(
            object spindleSpeed,
            object feedSpeed,
            object cutDepth,
            object slotDepth,
            object pathSpacing,
            object rampingAngle,
            object rampingMode)
        {
            _spindleSpeed = JdpaintParameters.NumberInt(
                spindleSpeed, "主轴转速", 0.0, 200000.0, true);
            _feedSpeed = JdpaintParameters.Number(
                feedSpeed, "进给速度", 0.0, 100000.0, true);
            _cutDepth = JdpaintParameters.Number(
                cutDepth, "吃刀深度", 0.001, 100000.0, true);
            _slotDepth = JdpaintParameters.Number(
                slotDepth, "开槽深度", 0.0, 100000.0, true);
            _pathSpacing = JdpaintParameters.Number(
                pathSpacing, "路径间距", 0.001, 100000.0, true);
            _rampingAngle = JdpaintParameters.Number(
                rampingAngle, "下刀角度", 0.0, 90.0, true);
            _rampingMode = PureCS.Jdpaint.RampingMode.Coerce(
                rampingMode, "进刀方式");
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:313-322 (CuttingParameters.to_dict)
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["spindle_speed"] = (long)SpindleSpeed;
            dict["feed_speed"] = FeedSpeed;
            dict["cut_depth"] = CutDepth;
            dict["slot_depth"] = SlotDepth;
            dict["path_spacing"] = PathSpacing;
            dict["ramping_angle"] = RampingAngle;
            dict["ramping_mode"] = RampingMode;
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:324-337 (CuttingParameters.from_dict)
        public static CuttingParameters FromDict(object data)
        {
            Dictionary<string, object> dict = data as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ParameterError("切削用量参数格式不正确。");
            }
            return new CuttingParameters(
                JdpaintParameters.GetOrNull(dict, "spindle_speed"),
                JdpaintParameters.GetOrNull(dict, "feed_speed"),
                JdpaintParameters.GetOrNull(dict, "cut_depth"),
                JdpaintParameters.GetOrNull(dict, "slot_depth"),
                JdpaintParameters.GetOrNull(dict, "path_spacing"),
                JdpaintParameters.GetOrNull(dict, "ramping_angle"),
                JdpaintParameters.GetOrNull(dict, "ramping_mode"));
        }
    }

    /// <summary>
    /// Controls on the JDPaint wizard page 4, 加工路径参数.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/parameters.py:340-425 (PathParameters)
    public sealed class PathParameters
    {
        private readonly string _radiusCompensation;
        private readonly bool _defineCompensation;
        private readonly double _compensationValue;
        private readonly bool _retainCurveHeight;
        private readonly bool _cutFromBottom;
        private readonly string _approachStyle;
        private readonly double _approachLineLength;
        private readonly double _approachArcRadius;
        private readonly double _approachArcAngle;
        private readonly string _approachFailure;
        private readonly string _approachPosition;

        public string RadiusCompensation { get { return _radiusCompensation; } }
        public bool DefineCompensation { get { return _defineCompensation; } }
        public double CompensationValue { get { return _compensationValue; } }
        public bool RetainCurveHeight { get { return _retainCurveHeight; } }
        public bool CutFromBottom { get { return _cutFromBottom; } }
        public string ApproachStyle { get { return _approachStyle; } }
        public double ApproachLineLength { get { return _approachLineLength; } }
        public double ApproachArcRadius { get { return _approachArcRadius; } }
        public double ApproachArcAngle { get { return _approachArcAngle; } }
        public string ApproachFailure { get { return _approachFailure; } }
        public string ApproachPosition { get { return _approachPosition; } }

        public PathParameters()
            : this("向外偏移", false, 0.0, false, false, "关闭", 2.0, 3.0, 90.0, "缩短进刀长度", "左上角")
        {
        }

        public PathParameters(
            object radiusCompensation,
            object defineCompensation,
            object compensationValue,
            object retainCurveHeight,
            object cutFromBottom,
            object approachStyle,
            object approachLineLength,
            object approachArcRadius,
            object approachArcAngle,
            object approachFailure,
            object approachPosition)
        {
            _radiusCompensation = PureCS.Jdpaint.RadiusCompensation.Coerce(
                radiusCompensation, "路径半径补偿");
            _defineCompensation = JdpaintParameters.Boolean(
                defineCompensation, "定义补偿值");
            _compensationValue = JdpaintParameters.Number(
                compensationValue, "补偿值", -1000000.0, 1000000.0, true);
            _retainCurveHeight = JdpaintParameters.Boolean(
                retainCurveHeight, "保留曲线高度");
            _cutFromBottom = JdpaintParameters.Boolean(
                cutFromBottom, "从下向上切割");
            _approachStyle = PureCS.Jdpaint.ApproachStyle.Coerce(
                approachStyle, "进刀方式");
            _approachLineLength = JdpaintParameters.Number(
                approachLineLength, "直线长度", 0.0, 1000000.0, true);
            _approachArcRadius = JdpaintParameters.Number(
                approachArcRadius, "圆弧半径", 0.0, 1000000.0, true);
            _approachArcAngle = JdpaintParameters.Number(
                approachArcAngle, "圆弧角度", 0.0, 360.0, true);
            _approachFailure = PureCS.Jdpaint.ApproachFailure.Coerce(
                approachFailure, "计算失败时");
            _approachPosition = PureCS.Jdpaint.ApproachPosition.Coerce(
                approachPosition, "进刀位置");
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:390-403 (PathParameters.to_dict)
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["radius_compensation"] = RadiusCompensation;
            dict["define_compensation"] = DefineCompensation;
            dict["compensation_value"] = CompensationValue;
            dict["retain_curve_height"] = RetainCurveHeight;
            dict["cut_from_bottom"] = CutFromBottom;
            dict["approach_style"] = ApproachStyle;
            dict["approach_line_length"] = ApproachLineLength;
            dict["approach_arc_radius"] = ApproachArcRadius;
            dict["approach_arc_angle"] = ApproachArcAngle;
            dict["approach_failure"] = ApproachFailure;
            dict["approach_position"] = ApproachPosition;
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:405-425 (PathParameters.from_dict)
        public static PathParameters FromDict(object data)
        {
            Dictionary<string, object> dict = data as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ParameterError("加工路径参数格式不正确。");
            }
            return new PathParameters(
                JdpaintParameters.GetOrNull(dict, "radius_compensation"),
                JdpaintParameters.GetOrNull(dict, "define_compensation"),
                JdpaintParameters.GetOrNull(dict, "compensation_value"),
                JdpaintParameters.GetOrNull(dict, "retain_curve_height"),
                JdpaintParameters.GetOrNull(dict, "cut_from_bottom"),
                JdpaintParameters.GetOrDefault(dict, "approach_style", "关闭"),
                JdpaintParameters.GetOrDefault(dict, "approach_line_length", 2.0),
                JdpaintParameters.GetOrDefault(dict, "approach_arc_radius", 3.0),
                JdpaintParameters.GetOrDefault(dict, "approach_arc_angle", 90.0),
                JdpaintParameters.GetOrDefault(dict, "approach_failure", "缩短进刀长度"),
                JdpaintParameters.GetOrDefault(dict, "approach_position", "左上角"));
        }
    }

    /// <summary>
    /// Complete saved contour toolpath scheme.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/parameters.py:428-476 (Scheme)
    public sealed class Scheme
    {
        private readonly string _name;
        private readonly ContourParameters _contour;
        private readonly ToolParameters _tool;
        private readonly CuttingParameters _cutting;
        private readonly PathParameters _path;
        private readonly string _executionMode;
        private readonly string _nativeTemplate;

        public string Name { get { return _name; } }
        public ContourParameters Contour { get { return _contour; } }
        public ToolParameters Tool { get { return _tool; } }
        public CuttingParameters Cutting { get { return _cutting; } }
        public PathParameters Path { get { return _path; } }
        public string ExecutionMode { get { return _executionMode; } }
        public string NativeTemplate { get { return _nativeTemplate; } }

        public Scheme(
            object name,
            ContourParameters contour,
            ToolParameters tool,
            CuttingParameters cutting,
            PathParameters path)
            : this(name, contour, tool, cutting, path, JdpaintParameters.EXECUTION_WIZARD, "")
        {
        }

        public Scheme(
            object name,
            ContourParameters contour,
            ToolParameters tool,
            CuttingParameters cutting,
            PathParameters path,
            object executionMode,
            object nativeTemplate)
        {
            _name = JdpaintParameters.ValidateSchemeName(name);
            if (contour == null)
            {
                throw new ParameterError("轮廓切割参数对象无效。");
            }
            if (tool == null)
            {
                throw new ParameterError("刀具参数对象无效。");
            }
            if (cutting == null)
            {
                throw new ParameterError("切削用量参数对象无效。");
            }
            if (path == null)
            {
                throw new ParameterError("加工路径参数对象无效。");
            }
            _contour = contour;
            _tool = tool;
            _cutting = cutting;
            _path = path;
            _executionMode = JdpaintParameters.Choice(
                executionMode, JdpaintParameters.EXECUTION_MODES, "执行方式");
            _nativeTemplate = JdpaintParameters.ValidateNativeTemplate(nativeTemplate);
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:454-463 (Scheme.to_dict)
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["name"] = Name;
            dict["contour"] = Contour.ToDict();
            dict["tool"] = Tool.ToDict();
            dict["cutting"] = Cutting.ToDict();
            dict["path"] = Path.ToDict();
            dict["execution_mode"] = ExecutionMode;
            dict["native_template"] = NativeTemplate;
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:465-476 (Scheme.from_dict)
        public static Scheme FromDict(object data)
        {
            Dictionary<string, object> dict = data as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ParameterError("方案格式不正确。");
            }
            return new Scheme(
                JdpaintParameters.GetOrNull(dict, "name"),
                ContourParameters.FromDict(JdpaintParameters.GetOrNull(dict, "contour")),
                ToolParameters.FromDict(JdpaintParameters.GetOrNull(dict, "tool")),
                CuttingParameters.FromDict(JdpaintParameters.GetOrNull(dict, "cutting")),
                PathParameters.FromDict(JdpaintParameters.GetOrNull(dict, "path")),
                JdpaintParameters.GetOrDefault(dict, "execution_mode", JdpaintParameters.EXECUTION_WIZARD),
                JdpaintParameters.GetOrDefault(dict, "native_template", ""));
        }
    }

    /// <summary>
    /// Validation helpers and constants mirrored 1:1 from V2 src/jdpaint_samecolor/parameters.py.
    /// </summary>
    public static class JdpaintParameters
    {
        // V2 Source: src/jdpaint_samecolor/parameters.py:176-178
        public const string EXECUTION_WIZARD = "参数写入";
        public const string EXECUTION_NATIVE = "精雕原生模板";
        public static readonly string[] EXECUTION_MODES = new string[]
        {
            EXECUTION_WIZARD,
            EXECUTION_NATIVE
        };

        private static readonly Regex NumberRegex = new Regex(
            @"^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?\z",
            RegexOptions.Compiled);

        private static readonly Regex ForbiddenNameCharsRegex = new Regex(
            @"[\\/:*?""<>|]",
            RegexOptions.Compiled);

        // V2 Source: src/jdpaint_samecolor/parameters.py:13-22 (_clean_text)
        public static string CleanText(object value, string label)
        {
            if (value == null)
            {
                throw new ParameterError(label + "不能为空。");
            }
            string text = ConvertToPyText(value).Trim();
            if (text.Length == 0)
            {
                throw new ParameterError(label + "不能为空。");
            }
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < 32)
                {
                    throw new ParameterError(label + "包含非法控制字符。");
                }
            }
            return text;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:25-56 (_number)
        public static double Number(
            object value,
            string label,
            double? minimum,
            double? maximum,
            bool allowZero)
        {
            if (value == null)
            {
                throw new ParameterError(label + "不能为空。");
            }
            if (value is bool)
            {
                throw new ParameterError(label + "必须是数字。");
            }
            double number;
            if (TryGetNumericValue(value, out number))
            {
                // Already numeric.
            }
            else
            {
                string text = CleanText(value, label);
                if (!NumberRegex.IsMatch(text))
                {
                    throw new ParameterError(label + "必须是有效数字。");
                }
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                {
                    throw new ParameterError(label + "必须是有效数字。");
                }
            }
            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                throw new ParameterError(label + "不能是 NaN 或无穷大。");
            }
            if (minimum.HasValue && number < minimum.Value)
            {
                throw new ParameterError(label + "不能小于" + DisplayNumber(minimum.Value) + "。");
            }
            if (maximum.HasValue && number > maximum.Value)
            {
                throw new ParameterError(label + "不能大于" + DisplayNumber(maximum.Value) + "。");
            }
            if (!allowZero && Math.Abs(number) < 1e-12)
            {
                throw new ParameterError(label + "不能为0。");
            }
            return number;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:25-56 (_number, integer=True)
        public static int NumberInt(
            object value,
            string label,
            double? minimum,
            double? maximum,
            bool allowZero)
        {
            double number = Number(value, label, minimum, maximum, allowZero);
            double roundedDouble = Math.Round(number);
            if (Math.Abs(number - roundedDouble) > 1e-9)
            {
                throw new ParameterError(label + "必须是整数。");
            }
            return (int)roundedDouble;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:59-62 (_display_number)
        public static string DisplayNumber(double value)
        {
            double rounded = Math.Round(value);
            if (Math.Abs(value - rounded) < 1e-9)
            {
                return ((long)rounded).ToString(CultureInfo.InvariantCulture);
            }
            string formatted = value.ToString("0.00000000", CultureInfo.InvariantCulture);
            formatted = formatted.TrimEnd('0').TrimEnd('.');
            if (value < 0.0 && formatted == "0")
            {
                return "-0";
            }
            return formatted;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:65-66 (format_number)
        public static string FormatNumber(double value)
        {
            return DisplayNumber(value);
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:69-80 (_choice)
        public static string Choice(object value, string[] choices, string label)
        {
            string text = CleanText(value, label);
            string normalized = text.Replace(" ", "").ToLowerInvariant();
            List<string> matches = new List<string>();
            for (int i = 0; i < choices.Length; i++)
            {
                string choice = choices[i];
                if (choice.Replace(" ", "").ToLowerInvariant() == normalized)
                {
                    matches.Add(choice);
                }
            }
            if (matches.Count != 1)
            {
                throw new ParameterError(
                    label + "“" + text + "”不在支持范围内。可选值：" +
                    string.Join("、", choices) + "。");
            }
            return matches[0];
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:83-88 (_boolean)
        public static bool Boolean(object value, string label)
        {
            if (value is bool)
            {
                return (bool)value;
            }
            if (value != null && !(value is string))
            {
                double num;
                if (TryGetNumericValue(value, out num))
                {
                    if (num == 0.0)
                    {
                        return false;
                    }
                    if (num == 1.0)
                    {
                        return true;
                    }
                }
            }
            throw new ParameterError(label + "必须是是/否。");
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:479-488 (validate_native_template)
        public static string ValidateNativeTemplate(object value)
        {
            string text = (value == null ? "" : ConvertToPyText(value)).Trim();
            if (text.Length == 0)
            {
                return "";
            }
            if (text.Length > 80)
            {
                throw new ParameterError("精雕模板名称不能超过80个字符。");
            }
            if (ForbiddenNameCharsRegex.IsMatch(text))
            {
                throw new ParameterError("精雕模板名称不能包含 \\ / : * ? \" < > |。");
            }
            return text;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:491-500 (validate_scheme_name)
        public static string ValidateSchemeName(object value)
        {
            string name = CleanText(value, "模板名称");
            if (name.Length > 80)
            {
                throw new ParameterError("模板名称不能超过80个字符。");
            }
            if (ForbiddenNameCharsRegex.IsMatch(name))
            {
                throw new ParameterError("模板名称不能包含 \\ / : * ? \" < > |。");
            }
            if (name == "." || name == "..")
            {
                throw new ParameterError("模板名称无效。");
            }
            return name;
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:503-514 (default_scheme)
        public static Scheme DefaultScheme()
        {
            return DefaultScheme("默认轮廓切割");
        }

        // V2 Source: src/jdpaint_samecolor/parameters.py:503-514 (default_scheme)
        public static Scheme DefaultScheme(string name)
        {
            return new Scheme(
                name,
                new ContourParameters(),
                new ToolParameters("锥度平底刀", "[平底]JD-4.00", "圆弧"),
                new CuttingParameters(),
                new PathParameters());
        }

        internal static object GetOrNull(Dictionary<string, object> dict, string key)
        {
            object value;
            if (dict.TryGetValue(key, out value))
            {
                return value;
            }
            return null;
        }

        internal static object GetOrDefault(Dictionary<string, object> dict, string key, object defaultValue)
        {
            object value;
            if (dict.TryGetValue(key, out value))
            {
                return value;
            }
            return defaultValue;
        }

        internal static bool TryGetNumericValue(object value, out double number)
        {
            number = 0.0;
            if (value == null || value is bool)
            {
                return false;
            }
            if (value is sbyte) { number = (sbyte)value; return true; }
            if (value is byte) { number = (byte)value; return true; }
            if (value is short) { number = (short)value; return true; }
            if (value is ushort) { number = (ushort)value; return true; }
            if (value is int) { number = (int)value; return true; }
            if (value is uint) { number = (uint)value; return true; }
            if (value is long) { number = (long)value; return true; }
            if (value is ulong) { number = (ulong)value; return true; }
            if (value is float) { number = (float)value; return true; }
            if (value is double) { number = (double)value; return true; }
            if (value is decimal) { number = (double)(decimal)value; return true; }
            return false;
        }

        internal static string ConvertToPyText(object value)
        {
            if (value == null)
            {
                return "None";
            }
            if (value is string)
            {
                return (string)value;
            }
            if (value is bool)
            {
                return ((bool)value) ? "True" : "False";
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }
}
