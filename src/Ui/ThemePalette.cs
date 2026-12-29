using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace PureCS.Ui
{
    /// <summary>
    /// Implemented by controls that participate in strongly-typed theme updates without reflection.
    /// </summary>
    public interface IThemeAwareControl
    {
        void ApplyTheme(ThemePalette palette);
    }

    /// <summary>
    /// Dual-theme semantic color palette and shared font-scale presets.
    /// Cool Slate Studio (Light) / Deep Graphite Studio (Dark) four-layer elevation.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class ThemePalette
    {
        public const string MODE_LIGHT = "light";
        public const string MODE_DARK = "dark";

        public const string FONT_SCALE_STANDARD = "standard";
        public const string FONT_SCALE_LARGE = "large";
        public const string FONT_SCALE_XLARGE = "xlarge";
        public const string DEFAULT_FONT_SCALE = FONT_SCALE_LARGE;

        public const int MAX_LOG_LINES = 3000;
        public const int MIN_TAB_CONTENT_WIDTH = 620;
        public const int SETTINGS_WIN_DEFAULT_W = 1020;
        public const int SETTINGS_WIN_DEFAULT_H = 640;
        public const int SETTINGS_WIN_MIN_W = 900;
        public const int SETTINGS_WIN_MIN_H = 540;

        private static readonly string[] FONT_FALLBACK_CHAIN = new string[]
        {
            "Microsoft YaHei UI",
            "Microsoft YaHei",
            "SimHei",
            "SimSun",
        };

        private static readonly object _sync = new object();
        private static readonly object _fontCacheLock = new object();
        private static readonly Dictionary<string, Font> _fontCache = new Dictionary<string, Font>(StringComparer.Ordinal);
        private static string _activeMode = MODE_LIGHT;
        private static string _activeFontScale = DEFAULT_FONT_SCALE;
        private static string _cachedFontFamily = null;
        private static readonly Dictionary<string, Dictionary<string, float>> _fontPresets;

        public static readonly ThemePalette Light;
        public static readonly ThemePalette Dark;

        public readonly string Mode;
        public readonly bool IsDark;

        public readonly Color Bg;
        public readonly Color HeadBg;
        public readonly Color RailBg;
        public readonly Color RailHover;
        public readonly Color RailActBg;
        public readonly Color RailActBorder;
        public readonly Color RailActFg;
        public readonly Color HeadBadgeBg;
        public readonly Color HeadBadgeFg;
        public readonly Color HeadFg;
        public readonly Color HeadMuted;

        public readonly Color CardBg;
        public readonly Color CardHover;
        public readonly Color CardPress;
        public readonly Color CardBorder;
        public readonly Color CardHoverBorder;
        public readonly Color CardPressBorder;
        public readonly Color CardShadow;
        public readonly Color CardBevel;
        public readonly Color BorderStrong;
        public readonly Color Divider;
        public readonly Color SurfaceAlt;
        public readonly Color SurfaceHover;

        public readonly Color Accent;
        public readonly Color AccentDark;
        public readonly Color AccentSoft;
        public readonly Color BrandBlue;
        public readonly Color BrandBlueSoft;
        public readonly Color BrandBlueBorder;
        public readonly Color AuxAccent;
        public readonly Color AuxSoft;

        public readonly Color RunningBorder;
        public readonly Color RunningSoft;
        public readonly Color RunningFg;

        public readonly Color Text;
        public readonly Color TextSecondary;
        public readonly Color Muted;
        public readonly Color Hint;
        public readonly Color PanelFg;

        public readonly Color LogBg;
        public readonly Color LogFg;
        public readonly Color StatusBg;
        public readonly Color StatusFg;
        public readonly Color StatusBorder;

        public readonly Color Success;
        public readonly Color SuccessSoft;
        public readonly Color SuccessBorder;
        public readonly Color Warning;
        public readonly Color WarningSoft;
        public readonly Color WarningBorder;
        public readonly Color Danger;
        public readonly Color DangerSoft;
        public readonly Color DangerBorder;
        public readonly Color InfoSoft;
        public readonly Color InfoFg;
        public readonly Color InfoBorder;

        public readonly Color InputBg;
        public readonly Color InputFg;
        public readonly Color BtnFg;
        public readonly Color GearFg;
        public readonly Color GearHoverBg;
        public readonly Color GearHoverFg;

        public readonly Color LogoBg;
        public readonly Color LogoOutline;
        public readonly Color LogoDot;

        public readonly Color SegBg;
        public readonly Color SegBorder;
        public readonly Color SegActiveBg;
        public readonly Color SegActiveFg;

        public readonly Color NumBg;
        public readonly Color NumFg;
        public readonly Color NumBorder;

        public readonly Color QChipBg;
        public readonly Color QChipBorder;
        public readonly Color QChipFg;
        public readonly Color QChipHoverBg;
        public readonly Color QChipHoverBorder;

        public readonly Color EditPillBg;
        public readonly Color EditPillFg;
        public readonly Color BadgeOnAccentFg;

        public readonly Color StatusSuccessBg;
        public readonly Color StatusWarningBg;
        public readonly Color StatusDangerBg;
        public readonly Color StatusRunningBg;

        public readonly Color FocusRing;
        public readonly Color FocusRingSoft;
        public readonly Color KeyCapBg;
        public readonly Color KeyCapBorder;
        public readonly Color KeyCapFg;
        public readonly Color ToggleOffBg;
        public readonly Color ToggleOffBorder;
        public readonly Color ToggleKnob;

        private readonly Dictionary<string, Color> _byKey;

        /// <summary>
        /// Raised after the active theme mode changes via SetActiveMode.
        /// </summary>
        public static event EventHandler ThemeChanged;

        /// <summary>
        /// Raised after the active font scale changes via SetActiveFontScale.
        /// </summary>
        public static event EventHandler FontScaleChanged;

        static ThemePalette()
        {
            _fontPresets = new Dictionary<string, Dictionary<string, float>>(StringComparer.Ordinal);

            Dictionary<string, float> std = new Dictionary<string, float>(StringComparer.Ordinal);
            std["card_title"] = 11.5f;
            std["card_chip"] = 8.5f;
            std["card_arrow"] = 8.2f;
            std["card_badge"] = 8.8f;
            std["header_title"] = 12.0f;
            std["header_seg"] = 9.2f;
            std["body"] = 9.5f;
            std["small"] = 8.5f;
            std["section"] = 10.2f;
            std["dialog_title"] = 12.5f;
            std["dialog_card_title"] = 10.8f;
            std["hero_title"] = 12.5f;
            std["delta"] = 0.0f;
            _fontPresets[FONT_SCALE_STANDARD] = std;

            Dictionary<string, float> large = new Dictionary<string, float>(StringComparer.Ordinal);
            large["card_title"] = 12.5f;
            large["card_chip"] = 9.2f;
            large["card_arrow"] = 8.5f;
            large["card_badge"] = 9.5f;
            large["header_title"] = 13.0f;
            large["header_seg"] = 10.0f;
            large["body"] = 10.2f;
            large["small"] = 9.0f;
            large["section"] = 11.0f;
            large["dialog_title"] = 13.5f;
            large["dialog_card_title"] = 11.5f;
            large["hero_title"] = 13.5f;
            large["delta"] = 0.8f;
            _fontPresets[FONT_SCALE_LARGE] = large;

            Dictionary<string, float> xlarge = new Dictionary<string, float>(StringComparer.Ordinal);
            xlarge["card_title"] = 14.0f;
            xlarge["card_chip"] = 10.0f;
            xlarge["card_arrow"] = 9.0f;
            xlarge["card_badge"] = 10.2f;
            xlarge["header_title"] = 14.2f;
            xlarge["header_seg"] = 10.8f;
            xlarge["body"] = 11.2f;
            xlarge["small"] = 9.8f;
            xlarge["section"] = 12.0f;
            xlarge["dialog_title"] = 14.8f;
            xlarge["dialog_card_title"] = 12.6f;
            xlarge["hero_title"] = 14.8f;
            xlarge["delta"] = 1.6f;
            _fontPresets[FONT_SCALE_XLARGE] = xlarge;

            Light = BuildLight();
            Dark = BuildDark();
        }

        private ThemePalette(string mode, Dictionary<string, Color> map)
        {
            Mode = mode;
            IsDark = (mode == MODE_DARK);
            _byKey = map;

            Bg = map["bg"];
            HeadBg = map["head_bg"];
            RailBg = map["rail_bg"];
            RailHover = map["rail_hover"];
            RailActBg = map["rail_act_bg"];
            RailActBorder = map["rail_act_border"];
            RailActFg = map["rail_act_fg"];
            HeadBadgeBg = map["head_badge_bg"];
            HeadBadgeFg = map["head_badge_fg"];
            HeadFg = map["head_fg"];
            HeadMuted = map["head_muted"];

            CardBg = map["card_bg"];
            CardHover = map["card_hover"];
            CardPress = map["card_press"];
            CardBorder = map["card_border"];
            CardHoverBorder = map["card_hover_border"];
            CardPressBorder = map["card_press_border"];
            CardShadow = map["card_shadow"];
            CardBevel = map["card_bevel"];
            BorderStrong = map["border_strong"];
            Divider = map["divider"];
            SurfaceAlt = map["surface_alt"];
            SurfaceHover = map["surface_hover"];

            Accent = map["accent"];
            AccentDark = map["accent_dark"];
            AccentSoft = map["accent_soft"];
            BrandBlue = map["brand_blue"];
            BrandBlueSoft = map["brand_blue_soft"];
            BrandBlueBorder = map["brand_blue_border"];
            AuxAccent = map["aux_accent"];
            AuxSoft = map["aux_soft"];

            RunningBorder = map["running_border"];
            RunningSoft = map["running_soft"];
            RunningFg = map["running_fg"];

            Text = map["text"];
            TextSecondary = map["text_secondary"];
            Muted = map["muted"];
            Hint = map["hint"];
            PanelFg = map["panel_fg"];

            LogBg = map["log_bg"];
            LogFg = map["log_fg"];
            StatusBg = map["status_bg"];
            StatusFg = map["status_fg"];
            StatusBorder = map["status_border"];

            Success = map["success"];
            SuccessSoft = map["success_soft"];
            SuccessBorder = map["success_border"];
            Warning = map["warning"];
            WarningSoft = map["warning_soft"];
            WarningBorder = map["warning_border"];
            Danger = map["danger"];
            DangerSoft = map["danger_soft"];
            DangerBorder = map["danger_border"];
            InfoSoft = map["info_soft"];
            InfoFg = map["info_fg"];
            InfoBorder = map["info_border"];

            InputBg = map["input_bg"];
            InputFg = map["input_fg"];
            BtnFg = map["btn_fg"];
            GearFg = map["gear_fg"];
            GearHoverBg = map["gear_hover_bg"];
            GearHoverFg = map["gear_hover_fg"];

            LogoBg = map["logo_bg"];
            LogoOutline = map["logo_outline"];
            LogoDot = map["logo_dot"];

            SegBg = map["seg_bg"];
            SegBorder = map["seg_border"];
            SegActiveBg = map["seg_active_bg"];
            SegActiveFg = map["seg_active_fg"];

            NumBg = map["num_bg"];
            NumFg = map["num_fg"];
            NumBorder = map["num_border"];

            QChipBg = map["qchip_bg"];
            QChipBorder = map["qchip_border"];
            QChipFg = map["qchip_fg"];
            QChipHoverBg = map["qchip_hover_bg"];
            QChipHoverBorder = map["qchip_hover_border"];

            EditPillBg = map["edit_pill_bg"];
            EditPillFg = map["edit_pill_fg"];
            BadgeOnAccentFg = map["badge_on_accent_fg"];

            StatusSuccessBg = map["status_success_bg"];
            StatusWarningBg = map["status_warning_bg"];
            StatusDangerBg = map["status_danger_bg"];
            StatusRunningBg = map["status_running_bg"];

            FocusRing = map["focus_ring"];
            FocusRingSoft = map["focus_ring_soft"];
            KeyCapBg = map["keycap_bg"];
            KeyCapBorder = map["keycap_border"];
            KeyCapFg = map["keycap_fg"];
            ToggleOffBg = map["toggle_off_bg"];
            ToggleOffBorder = map["toggle_off_border"];
            ToggleKnob = map["toggle_knob"];
        }

        private static Color Hex(string value)
        {
            return ColorTranslator.FromHtml(value);
        }

        private static ThemePalette BuildLight()
        {
            // Cool Slate Studio light theme (92 semantic keys: 84 base + 8 focus/keycap/toggle)
            Dictionary<string, Color> m = new Dictionary<string, Color>(StringComparer.Ordinal);
            m["bg"] = Hex("#EAEFF6");
            m["head_bg"] = Hex("#FFFFFF");
            m["rail_bg"] = Hex("#FFFFFF");
            m["rail_hover"] = Hex("#F1F5F9");
            m["rail_act_bg"] = Hex("#E6EDF7");
            m["rail_act_border"] = Hex("#CBD5E1");
            m["rail_act_fg"] = Hex("#0F172A");
            m["head_badge_bg"] = Hex("#EDF1F7");
            m["head_badge_fg"] = Hex("#334155");
            m["head_fg"] = Hex("#0F172A");
            m["head_muted"] = Hex("#475569");
            m["card_bg"] = Hex("#FFFFFF");
            m["card_hover"] = Hex("#F5F9FF");
            m["card_press"] = Hex("#E8F0FC");
            m["card_border"] = Hex("#CFD9E8");
            m["card_hover_border"] = Hex("#60A5FA");
            m["card_press_border"] = Hex("#3B82F6");
            m["card_shadow"] = Hex("#BFCDE0");
            m["card_bevel"] = Hex("#FFFFFF");
            m["border_strong"] = Hex("#C2CEE0");
            m["divider"] = Hex("#DCE3EE");
            m["surface_alt"] = Hex("#F8FAFC");
            m["surface_hover"] = Hex("#E5ECF5");
            m["accent"] = Hex("#0F172A");
            m["accent_dark"] = Hex("#1E293B");
            m["accent_soft"] = Hex("#EFF6FF");
            m["brand_blue"] = Hex("#2563EB");
            m["brand_blue_soft"] = Hex("#EFF6FF");
            m["brand_blue_border"] = Hex("#BFDBFE");
            m["aux_accent"] = Hex("#0F766E");
            m["aux_soft"] = Hex("#EBF7F5");
            m["running_border"] = Hex("#D97706");
            m["running_soft"] = Hex("#FFFBEB");
            m["running_fg"] = Hex("#B45309");
            m["text"] = Hex("#0F172A");
            m["text_secondary"] = Hex("#334155");
            m["muted"] = Hex("#475569");
            m["hint"] = Hex("#526071");
            m["panel_fg"] = Hex("#0F172A");
            m["log_bg"] = Hex("#F8FAFC");
            m["log_fg"] = Hex("#0F172A");
            m["status_bg"] = Hex("#F8FAFC");
            m["status_fg"] = Hex("#334155");
            m["status_border"] = Hex("#DCE3EE");
            m["success"] = Hex("#15803D");
            m["success_soft"] = Hex("#ECFDF5");
            m["success_border"] = Hex("#A7F3D0");
            m["warning"] = Hex("#B45309");
            m["warning_soft"] = Hex("#FFFBEB");
            m["warning_border"] = Hex("#FDE68A");
            m["danger"] = Hex("#B91C1C");
            m["danger_soft"] = Hex("#FEF2F2");
            m["danger_border"] = Hex("#FECACA");
            m["info_soft"] = Hex("#EFF6FF");
            m["info_fg"] = Hex("#1D4ED8");
            m["info_border"] = Hex("#BFDBFE");
            m["input_bg"] = Hex("#FFFFFF");
            m["input_fg"] = Hex("#0F172A");
            m["btn_fg"] = Hex("#0F172A");
            m["gear_fg"] = Hex("#64748B");
            m["gear_hover_bg"] = Hex("#E0ECFF");
            m["gear_hover_fg"] = Hex("#1D4ED8");
            m["logo_bg"] = Hex("#0F172A");
            m["logo_outline"] = Hex("#1E293B");
            m["logo_dot"] = Hex("#FFFFFF");
            m["seg_bg"] = Hex("#EDF1F7");
            m["seg_border"] = Hex("#D8E1EC");
            m["seg_active_bg"] = Hex("#FFFFFF");
            m["seg_active_fg"] = Hex("#1D4ED8");
            m["num_bg"] = Hex("#EDF1F7");
            m["num_fg"] = Hex("#475569");
            m["num_border"] = Hex("#CFD9E8");
            m["qchip_bg"] = Hex("#EFF6FF");
            m["qchip_border"] = Hex("#93C5FD");
            m["qchip_fg"] = Hex("#1D4ED8");
            m["qchip_hover_bg"] = Hex("#DBEAFE");
            m["qchip_hover_border"] = Hex("#3B82F6");
            m["edit_pill_bg"] = Hex("#EFF6FF");
            m["edit_pill_fg"] = Hex("#1D4ED8");
            m["badge_on_accent_fg"] = Hex("#FFFFFF");
            m["status_success_bg"] = Hex("#15803D");
            m["status_warning_bg"] = Hex("#B45309");
            m["status_danger_bg"] = Hex("#B91C1C");
            m["status_running_bg"] = Hex("#D97706");
            m["focus_ring"] = Hex("#2563EB");
            m["focus_ring_soft"] = Color.FromArgb(56, 37, 99, 235);
            m["keycap_bg"] = Hex("#EEF2F7");
            m["keycap_border"] = Hex("#CBD5E1");
            m["keycap_fg"] = Hex("#1E293B");
            m["toggle_off_bg"] = Hex("#CBD5E1");
            m["toggle_off_border"] = Hex("#94A3B8");
            m["toggle_knob"] = Hex("#FFFFFF");
            return new ThemePalette(MODE_LIGHT, m);
        }

        private static ThemePalette BuildDark()
        {
            // Deep Graphite Studio dark theme (92 semantic keys: 84 base + 8 focus/keycap/toggle)
            Dictionary<string, Color> m = new Dictionary<string, Color>(StringComparer.Ordinal);
            m["bg"] = Hex("#0C1017");
            m["head_bg"] = Hex("#151B24");
            m["rail_bg"] = Hex("#141921");
            m["rail_hover"] = Hex("#1C2432");
            m["rail_act_bg"] = Hex("#202B3C");
            m["rail_act_border"] = Hex("#334561");
            m["rail_act_fg"] = Hex("#F1F5F9");
            m["head_badge_bg"] = Hex("#1E2634");
            m["head_badge_fg"] = Hex("#CBD5E1");
            m["head_fg"] = Hex("#F1F5F9");
            m["head_muted"] = Hex("#94A3B8");
            m["card_bg"] = Hex("#1B2330");
            m["card_hover"] = Hex("#222F45");
            m["card_press"] = Hex("#161D28");
            m["card_border"] = Hex("#2C384B");
            m["card_hover_border"] = Hex("#4E86E4");
            m["card_press_border"] = Hex("#60A5FA");
            m["card_shadow"] = Hex("#080B10");
            m["card_bevel"] = Hex("#253042");
            m["border_strong"] = Hex("#354359");
            m["divider"] = Hex("#263142");
            m["surface_alt"] = Hex("#1C2432");
            m["surface_hover"] = Hex("#232E40");
            m["accent"] = Hex("#F1F5F9");
            m["accent_dark"] = Hex("#CBD5E1");
            m["accent_soft"] = Hex("#172846");
            m["brand_blue"] = Hex("#60A5FA");
            m["brand_blue_soft"] = Hex("#172846");
            m["brand_blue_border"] = Hex("#325996");
            m["aux_accent"] = Hex("#2DD4BF");
            m["aux_soft"] = Hex("#102928");
            m["running_border"] = Hex("#F59E0B");
            m["running_soft"] = Hex("#2A2110");
            m["running_fg"] = Hex("#FBBF24");
            m["text"] = Hex("#F1F5F9");
            m["text_secondary"] = Hex("#CBD5E1");
            m["muted"] = Hex("#94A3B8");
            m["hint"] = Hex("#94A3B8");
            m["panel_fg"] = Hex("#F1F5F9");
            m["log_bg"] = Hex("#0C1017");
            m["log_fg"] = Hex("#E2E8F0");
            m["status_bg"] = Hex("#141921");
            m["status_fg"] = Hex("#CBD5E1");
            m["status_border"] = Hex("#263142");
            m["success"] = Hex("#34D399");
            m["success_soft"] = Hex("#0D2B22");
            m["success_border"] = Hex("#14532D");
            m["warning"] = Hex("#FBBF24");
            m["warning_soft"] = Hex("#2A2110");
            m["warning_border"] = Hex("#574118");
            m["danger"] = Hex("#F87171");
            m["danger_soft"] = Hex("#2B1518");
            m["danger_border"] = Hex("#5E252C");
            m["info_soft"] = Hex("#172846");
            m["info_fg"] = Hex("#93C5FD");
            m["info_border"] = Hex("#325996");
            m["input_bg"] = Hex("#0E131B");
            m["input_fg"] = Hex("#F1F5F9");
            m["btn_fg"] = Hex("#F1F5F9");
            m["gear_fg"] = Hex("#94A3B8");
            m["gear_hover_bg"] = Hex("#1D3254");
            m["gear_hover_fg"] = Hex("#93C5FD");
            m["logo_bg"] = Hex("#F1F5F9");
            m["logo_outline"] = Hex("#CBD5E1");
            m["logo_dot"] = Hex("#0C1017");
            m["seg_bg"] = Hex("#0E131B");
            m["seg_border"] = Hex("#263142");
            m["seg_active_bg"] = Hex("#202B3C");
            m["seg_active_fg"] = Hex("#60A5FA");
            m["num_bg"] = Hex("#18202D");
            m["num_fg"] = Hex("#94A3B8");
            m["num_border"] = Hex("#2C384B");
            m["qchip_bg"] = Hex("#172846");
            m["qchip_border"] = Hex("#325996");
            m["qchip_fg"] = Hex("#93C5FD");
            m["qchip_hover_bg"] = Hex("#1E3866");
            m["qchip_hover_border"] = Hex("#60A5FA");
            m["edit_pill_bg"] = Hex("#172846");
            m["edit_pill_fg"] = Hex("#93C5FD");
            m["badge_on_accent_fg"] = Hex("#0C1017");
            m["status_success_bg"] = Hex("#34D399");
            m["status_warning_bg"] = Hex("#FBBF24");
            m["status_danger_bg"] = Hex("#F87171");
            m["status_running_bg"] = Hex("#F59E0B");
            m["focus_ring"] = Hex("#60A5FA");
            m["focus_ring_soft"] = Color.FromArgb(72, 96, 165, 250);
            m["keycap_bg"] = Hex("#232D3E");
            m["keycap_border"] = Hex("#354359");
            m["keycap_fg"] = Hex("#E2E8F0");
            m["toggle_off_bg"] = Hex("#334155");
            m["toggle_off_border"] = Hex("#475569");
            m["toggle_knob"] = Hex("#F1F5F9");
            return new ThemePalette(MODE_DARK, m);
        }

        public static string NormalizeMode(string mode)
        {
            string val = (mode ?? "").Trim().ToLowerInvariant();
            if (val == "dark" || val == "night" || val == "护眼深色" ||
                val == "深色" || val == "夜间" || val == "夜间模式")
            {
                return MODE_DARK;
            }
            return MODE_LIGHT;
        }

        public static string NormalizeFontScale(string mode)
        {
            string val = (mode ?? "").Trim().ToLowerInvariant();
            if (val == "standard" || val == "normal" || val == "std" ||
                val == "标准" || val == "默认小字")
            {
                return FONT_SCALE_STANDARD;
            }
            if (val == "large" || val == "big" || val == "comfort" ||
                val == "大字" || val == "舒适大字")
            {
                return FONT_SCALE_LARGE;
            }
            if (val == "xlarge" || val == "xl" || val == "huge" ||
                val == "eye" || val == "超大" || val == "超大护眼")
            {
                return FONT_SCALE_XLARGE;
            }
            return DEFAULT_FONT_SCALE;
        }

        public static string ActiveMode
        {
            get
            {
                lock (_sync)
                {
                    return _activeMode;
                }
            }
        }

        public static ThemePalette Current
        {
            get
            {
                lock (_sync)
                {
                    return _activeMode == MODE_DARK ? Dark : Light;
                }
            }
        }

        public static string ActiveFontScale
        {
            get
            {
                lock (_sync)
                {
                    return _activeFontScale;
                }
            }
        }

        public static ThemePalette GetPalette(string mode)
        {
            return NormalizeMode(mode) == MODE_DARK ? Dark : Light;
        }

        public static ThemePalette SetActiveMode(string mode)
        {
            string norm = NormalizeMode(mode);
            bool changed = false;
            ThemePalette pal;
            lock (_sync)
            {
                if (_activeMode != norm)
                {
                    _activeMode = norm;
                    changed = true;
                }
                pal = _activeMode == MODE_DARK ? Dark : Light;
            }
            if (changed)
            {
                EventHandler handler = ThemeChanged;
                if (handler != null)
                {
                    handler(null, EventArgs.Empty);
                }
            }
            return pal;
        }

        public static ThemePalette ToggleMode()
        {
            string next = (ActiveMode == MODE_DARK) ? MODE_LIGHT : MODE_DARK;
            return SetActiveMode(next);
        }

        public static string SetActiveFontScale(string mode)
        {
            string norm = NormalizeFontScale(mode);
            bool changed = false;
            lock (_sync)
            {
                if (_activeFontScale != norm)
                {
                    _activeFontScale = norm;
                    changed = true;
                }
            }
            if (changed)
            {
                EventHandler handler = FontScaleChanged;
                if (handler != null)
                {
                    handler(null, EventArgs.Empty);
                }
            }
            return norm;
        }

        public Color GetColor(string key)
        {
            Color c;
            if (key != null && _byKey.TryGetValue(key, out c))
            {
                return c;
            }
            return Text;
        }

        public bool HasKey(string key)
        {
            return key != null && _byKey.ContainsKey(key);
        }

        public int KeyCount
        {
            get { return _byKey.Count; }
        }

        public string[] Keys
        {
            get
            {
                string[] arr = new string[_byKey.Count];
                _byKey.Keys.CopyTo(arr, 0);
                return arr;
            }
        }

        public static string ResolveUiFontFamily()
        {
            lock (_sync)
            {
                if (_cachedFontFamily != null)
                {
                    return _cachedFontFamily;
                }
                string chosen = "SimSun";
                try
                {
                    FontFamily[] installed = FontFamily.Families;
                    Dictionary<string, bool> names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < installed.Length; i++)
                    {
                        names[installed[i].Name] = true;
                    }
                    for (int i = 0; i < FONT_FALLBACK_CHAIN.Length; i++)
                    {
                        if (names.ContainsKey(FONT_FALLBACK_CHAIN[i]))
                        {
                            chosen = FONT_FALLBACK_CHAIN[i];
                            break;
                        }
                    }
                }
                catch (ArgumentException ex)
                {
                    System.Diagnostics.Trace.TraceWarning("Font enumeration failed: " + ex.Message);
                    chosen = "SimSun";
                }
                catch (System.Runtime.InteropServices.ExternalException ex)
                {
                    System.Diagnostics.Trace.TraceWarning("Font enumeration GDI error: " + ex.Message);
                    chosen = "SimSun";
                }
                _cachedFontFamily = chosen;
                return chosen;
            }
        }

        public static float GetFontSizePt(string role)
        {
            return GetFontSizePt(role, 9.5f, null);
        }

        public static float GetFontSizePt(string role, float fallbackBasePt, string scaleMode)
        {
            string key = scaleMode == null ? ActiveFontScale : NormalizeFontScale(scaleMode);
            Dictionary<string, float> preset;
            if (!_fontPresets.TryGetValue(key, out preset))
            {
                preset = _fontPresets[DEFAULT_FONT_SCALE];
            }
            if (role != null)
            {
                float val;
                if (preset.TryGetValue(role, out val))
                {
                    return val;
                }
            }
            float delta = 0.0f;
            preset.TryGetValue("delta", out delta);
            float size = fallbackBasePt + delta;
            return size < 8.0f ? 8.0f : size;
        }

        private static Font GetOrCreateCachedFont(string familyName, float sizePt, FontStyle style, string callerName)
        {
            string sizeKey = sizePt.ToString("0.###", CultureInfo.InvariantCulture);
            string styleKey = ((int)style).ToString(CultureInfo.InvariantCulture);
            string key = familyName + "|" + sizeKey + "|" + styleKey;

            lock (_fontCacheLock)
            {
                Font cached;
                if (_fontCache.TryGetValue(key, out cached))
                {
                    return cached;
                }

                Font created;
                try
                {
                    created = new Font(familyName, sizePt, style, GraphicsUnit.Point);
                }
                catch (ArgumentException ex)
                {
                    System.Diagnostics.Trace.TraceWarning(callerName + " fallback to SimSun: " + ex.Message);
                    string fallbackKey = "SimSun|" + sizeKey + "|" + styleKey;
                    if (_fontCache.TryGetValue(fallbackKey, out cached))
                    {
                        _fontCache[key] = cached;
                        return cached;
                    }
                    created = new Font("SimSun", sizePt, style, GraphicsUnit.Point);
                    _fontCache[fallbackKey] = created;
                }

                _fontCache[key] = created;
                return created;
            }
        }

        public static Font CreateFont(string role, FontStyle style)
        {
            return CreateFont(role, 9.5f, style, null);
        }

        public static Font CreateFont(string role, float fallbackBasePt, FontStyle style, string scaleMode)
        {
            string family = ResolveUiFontFamily();
            float pt = GetFontSizePt(role, fallbackBasePt, scaleMode);
            return GetOrCreateCachedFont(family, pt, style, "CreateFont");
        }

        public static Font CreateSizedFont(float pt, FontStyle style)
        {
            string family = ResolveUiFontFamily();
            float safePt = pt < 7.5f ? 7.5f : pt;
            return GetOrCreateCachedFont(family, safePt, style, "CreateSizedFont");
        }

        private static double ChannelToLinear(int channel)
        {
            double s = channel / 255.0;
            if (s <= 0.03928)
            {
                return s / 12.92;
            }
            return Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        public static double RelativeLuminance(Color c)
        {
            return 0.2126 * ChannelToLinear(c.R) +
                   0.7152 * ChannelToLinear(c.G) +
                   0.0722 * ChannelToLinear(c.B);
        }

        public static double ContrastRatio(Color a, Color b)
        {
            double la = RelativeLuminance(a);
            double lb = RelativeLuminance(b);
            double lighter = la >= lb ? la : lb;
            double darker = la >= lb ? lb : la;
            return (lighter + 0.05) / (darker + 0.05);
        }

        public static Color Blend(Color bg, Color fg, float fgRatio)
        {
            if (fgRatio <= 0.0f) return bg;
            if (fgRatio >= 1.0f) return fg;
            int r = (int)Math.Round(bg.R + (fg.R - bg.R) * fgRatio);
            int g = (int)Math.Round(bg.G + (fg.G - bg.G) * fgRatio);
            int b = (int)Math.Round(bg.B + (fg.B - bg.B) * fgRatio);
            if (r < 0) r = 0; if (r > 255) r = 255;
            if (g < 0) g = 0; if (g > 255) g = 255;
            if (b < 0) b = 0; if (b > 255) b = 255;
            return Color.FromArgb(r, g, b);
        }
    }
}
