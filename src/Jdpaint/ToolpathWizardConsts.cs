namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:1-54
    /// <summary>
    /// Constants for the JDPaint 5.21 contour-toolpath wizard control.
    /// </summary>
    public static class ToolpathWizardConsts
    {
        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:4-7
        public const string PAGE_CONTOUR = "设定加工范围";
        public const string PAGE_TOOL = "选择加工刀具";
        public const string PAGE_CUTTING = "设定切削用量";
        public const string PAGE_PATH = "加工路径参数";

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:9-12
        public const int WIZARD_NEXT_ID = 12324;
        public const int WIZARD_BACK_ID = 12323;
        public const int WIZARD_FINISH_ID = 12325;
        public const int WIZARD_CANCEL_ID = 2;

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:14-16
        public const int METHOD_TREE_ID = 8055;
        public const int TOOL_TREE_ID = 5048;
        public const int PARAMETER_TREE_ID = 5048;

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:18-22
        public const int RADIUS_COMPENSATION_ID = 8004;
        public const int SURFACE_HEIGHT_ID = 8007;
        public const int MACHINING_DEPTH_ID = 8008;
        public const int SIDE_ANGLE_ID = 8009;
        public const int ALLOWANCE_ID = 8012;

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:24-28
        public const int APPROACH_METHOD_ID = 8013;
        public const int MACHINING_PRECISION_ID = 8014;
        public const int CUTTING_DIRECTION_ID = 8015;
        public const int MACHINING_ORDER_ID = 8016;
        public const int SELECTED_TOOL_NAME_ID = 8178;

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:30-36
        public const int SPINDLE_SPEED_ID = 8012;
        public const int FEED_SPEED_ID = 8013;
        public const int CUT_DEPTH_ID = 8014;
        public const int SLOT_DEPTH_ID = 8015;
        public const int PATH_SPACING_ID = 8016;
        public const int RAMPING_ANGLE_ID = 8009;
        public const int RAMPING_MODE_ID = 8010;

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:38-48
        public const int PATH_RADIUS_COMPENSATION_ID = 1341;
        public const int APPROACH_STYLE_ID = 1072;
        public const int APPROACH_LINE_LENGTH_ID = 1194;
        public const int APPROACH_ARC_RADIUS_ID = 10999;
        public const int APPROACH_ARC_ANGLE_ID = 1233;
        public const int APPROACH_FAILURE_ID = 7013;
        public const int APPROACH_POSITION_ID = 1073;
        public const int DEFINE_COMPENSATION_ID = 1044;
        public const int COMPENSATION_VALUE_ID = 1277;
        public const int RETAIN_CURVE_HEIGHT_ID = 1118;
        public const int CUT_FROM_BOTTOM_ID = 7129;

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_consts.py:50-54
        public const double WIZARD_OPEN_TIMEOUT = 15.0;
        public const double PAGE_SWITCH_TIMEOUT = 20.0;
        public const double FINISH_TIMEOUT = 240.0;
        public const int FIELD_WRITE_ROUNDS = 3;
        public const int SESSION_ATTEMPTS = 3;
    }
}
