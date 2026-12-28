namespace PureCS.Contracts
{
    /// <summary>
    /// Default CAD layer names, colors, hotkeys, and layer-name helpers.
    /// Mirrored 1:1 from V2 src/contracts/defaults.py.
    /// </summary>
    public static class Defaults
    {
        // V2 src/contracts/defaults.py:9
        public const string INSET_DEFAULT_LAYER = "内缩图形";
        // V2 src/contracts/defaults.py:10
        public const string CUT_DEFAULT_LAYER = "切割图层";
        // V2 src/contracts/defaults.py:11
        public const string ALIGN_DEFAULT_LAYER = "水平对齐图层";
        // V2 src/contracts/defaults.py:12
        public const string LAYOUT_DEFAULT_LAYER = "排版对齐图层";
        // V2 src/contracts/defaults.py:13
        public const string FRAME_DEFAULT_LAYER = "排版板框";
        // V2 src/contracts/defaults.py:14
        public const string DIMENSION_DEFAULT_LAYER = "尺寸标注层";
        // V2 src/contracts/defaults.py:15
        public const string CLEAN_DEFAULT_LAYER = "杂质隔离层";
        // V2 src/contracts/defaults.py:16
        public const string CLEAN_OUTPUT_DEFAULT_LAYER = "净图图层";

        // V2 src/contracts/defaults.py:18
        public const int BH_DEFAULT_COLOR = 3;
        // V2 src/contracts/defaults.py:19
        public const int INSET_DEFAULT_COLOR = 4;
        // V2 src/contracts/defaults.py:20
        public const int ALIGN_AUTO_LABEL_DEFAULT_COLOR = 30;
        // V2 src/contracts/defaults.py:21
        public const int DIMENSION_DEFAULT_COLOR = 2;
        // V2 src/contracts/defaults.py:22
        public const int CLEAN_DEFAULT_COLOR = 8;
        // V2 src/contracts/defaults.py:23
        public const int PICK_HIGHLIGHT_DEFAULT_COLOR = 6;
        // V2 src/contracts/defaults.py:24
        public const string PICK_HIGHLIGHT_MODE_DASH = "dash";
        // V2 src/contracts/defaults.py:25
        public const string PICK_HIGHLIGHT_MODE_DASH_COLOR = "dash_color";
        // V2 src/contracts/defaults.py:26
        public const string PICK_HIGHLIGHT_DEFAULT_MODE = PICK_HIGHLIGHT_MODE_DASH;

        // V2 src/contracts/defaults.py:28
        public const string CLEAN_IMPURITY_DEFAULT_HOTKEY = "Alt+Q";
        // V2 src/contracts/defaults.py:29
        public static readonly string[] CLEAN_IMPURITY_LEGACY_HOTKEYS = new string[] { "alt+0" };

        // V2 src/contracts/defaults.py:31
        public const string CAD_LAYER_FORBIDDEN_CHARS = @"<>/""\:;?*|,=`";

        /// <summary>
        /// V2 src/contracts/defaults.py:34-39
        /// </summary>
        public static string NormalizeLayerName(string name)
        {
            return NormalizeLayerName(name, "");
        }

        /// <summary>
        /// V2 src/contracts/defaults.py:34-39
        /// </summary>
        public static string NormalizeLayerName(string name, string defaultValue)
        {
            if (name == null)
            {
                return defaultValue ?? "";
            }
            string text = name.Trim();
            return text.Length > 0 ? text : (defaultValue ?? "");
        }

        /// <summary>
        /// V2 src/contracts/defaults.py:42-46
        /// </summary>
        public static bool IsSameLayer(string layerA, string layerB)
        {
            string a = (layerA ?? "").Trim().ToUpperInvariant();
            string b = (layerB ?? "").Trim().ToUpperInvariant();
            return a.Length > 0 && a == b;
        }
    }
}
