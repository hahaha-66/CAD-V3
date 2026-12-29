using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed partial class SettingsForm
    {
        private const int GRID_PAD_X = 16;
        private const int GRID_NUM_W = 108;
        private const int GRID_STD_W = 220;
        private const int GRID_ROW_H = 29;
        private const int GRID_ROW_STEP = 36;
        private const int CARD_DIVIDER_Y = 33;
        private const int CARD_BODY_Y = 42;
        private const int CARD_GAP_Y = 10;

        private static int GetGridLabelW()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 138;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 108;
            return 120;
        }

        private static int GetGridCtrlX()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 158;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 128;
            return 140;
        }

        private float _dpiScale = 1.0f;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private int L(int physicalPx) { return _dpiScale > 0.0f ? (int)Math.Ceiling(physicalPx / _dpiScale) : physicalPx; }

        // Page 0: General
        private ModernComboBox _pickHlModeCombo;
        private ModernComboBox _pickHlColorCombo;
        private Label _pickHlHintLabel;
        private RoundedButton _fontStdBtn;
        private RoundedButton _fontLargeBtn;
        private RoundedButton _fontXLargeBtn;
        private RoundedButton _themeLightBtn;
        private RoundedButton _themeDarkBtn;

        // Page 1: Task 1 BH
        private ModernComboBox _bhScopeCombo;
        private ModernComboBox _bhColorCombo;

        // Page 2: Task 2 Inset
        private ModernRadioButton _insetScopeRadio;
        private TextBox _insetDistBox;
        private ModernComboBox _insetColorCombo;
        private TextBox _insetLayerBox;

        // Page 3: Task 3 Cut
        private TextBox _cutOverBox;
        private TextBox _cutLayerBox;

        // Page 4: Task 4 Align
        private readonly Dictionary<string, TextBox> _alignParamBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private TextBox _alignLayerBox;
        private readonly List<ModernRadioButton> _alignUnlabeledRadios = new List<ModernRadioButton>();
        private ModernComboBox _alignAutoColorCombo;
        private TextBox _alignAutoPrefixBox;
        private ModernCheckBox _alignExpandQtyCheck;
        private TextBox _alignQtyUnitsBox;

        // ==================== Page 0: 1 通用设置 ====================
        private void BuildPageGeneral(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "1 通用设置",
                "选图反馈、界面字号与主题对轮廓切割与精雕全部窗口即时生效。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "1.1 选图反馈与临时变色", 4, 58, w, 122);
            AddLabel(g1, "选图反馈", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            List<string> hlModes = new List<string>();
            for (int i = 0; i < SettingsSchema.PICK_HIGHLIGHT_MODES.Length; i++)
            {
                hlModes.Add(SettingsSchema.PICK_HIGHLIGHT_MODES[i].Label);
            }
            _pickHlModeCombo = AddCombo(
                g1, hlModes,
                SettingsSchema.PickHighlightModeLabel(GetStr("pick_highlight_mode", SettingsSchema.PICK_HIGHLIGHT_DEFAULT_MODE)),
                cx, CARD_BODY_Y, GRID_STD_W, true);
            _pickHlModeCombo.SelectedIndexChanged += delegate { SyncPickHighlightColorEnabled(); };
            _pickHlHintLabel = AddLabel(g1, "默认虚线高亮保留原色，Esc 自动还原", cx + GRID_STD_W + 12, CARD_BODY_Y, 260, GRID_ROW_H, "muted");

            AddLabel(g1, "临时变色", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _pickHlColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.PICK_HIGHLIGHT_COLORS,
                SettingsSchema.NormalizePickHighlightColorLabel(GetStr("pick_highlight_color", "")),
                cx, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);
            SyncPickHighlightColorEnabled();

            SurfaceCard g2 = CreateGroupPanel(host, "1.2 界面字号", 4, 190, w, 86);
            AddLabel(g2, "字号档位", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _fontStdBtn = AddPresetButton(g2, "标准", cx, CARD_BODY_Y, MeasurePresetButtonWidth("标准", 72), GRID_ROW_H, delegate
            {
                SetFontScaleOption(ThemePalette.FONT_SCALE_STANDARD);
            });
            _fontLargeBtn = AddPresetButton(g2, "舒适大字", L(_fontStdBtn.Right) + 8, CARD_BODY_Y, MeasurePresetButtonWidth("舒适大字", 88), GRID_ROW_H, delegate
            {
                SetFontScaleOption(ThemePalette.FONT_SCALE_LARGE);
            });
            _fontXLargeBtn = AddPresetButton(g2, "超大护眼", L(_fontLargeBtn.Right) + 8, CARD_BODY_Y, MeasurePresetButtonWidth("超大护眼", 88), GRID_ROW_H, delegate
            {
                SetFontScaleOption(ThemePalette.FONT_SCALE_XLARGE);
            });
            AddLabel(g2, "轮廓切割与精雕联动 · 即时生效", L(_fontXLargeBtn.Right) + 12, CARD_BODY_Y, 210, GRID_ROW_H, "muted");

            SurfaceCard g3 = CreateGroupPanel(host, "1.3 界面主题", 4, 286, w, 86);
            AddLabel(g3, "外观主题", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _themeLightBtn = AddPresetButton(g3, "浅色工程", cx, CARD_BODY_Y, MeasurePresetButtonWidth("浅色工程", 92), GRID_ROW_H, delegate
            {
                SetThemeOption(ThemePalette.MODE_LIGHT);
            });
            _themeDarkBtn = AddPresetButton(g3, "深色护眼", L(_themeLightBtn.Right) + 8, CARD_BODY_Y, MeasurePresetButtonWidth("深色护眼", 92), GRID_ROW_H, delegate
            {
                SetThemeOption(ThemePalette.MODE_DARK);
            });
            AddLabel(g3, "全程序统一浅色 / 深色 · 即时生效", L(_themeDarkBtn.Right) + 12, CARD_BODY_Y, 220, GRID_ROW_H, "muted");

            SyncGeneralSegButtons();
            _pageRelayouts[host] = delegate
            {
                int cw = L(g1.Width);
                if (_pickHlHintLabel != null)
                {
                    _pickHlHintLabel.Visible = (cw >= GetGridCtrlX() + GRID_STD_W + 170);
                }
            };
        }

        private void SyncPickHighlightColorEnabled()
        {
            if (_pickHlModeCombo == null || _pickHlColorCombo == null) return;
            string key = SettingsSchema.NormalizePickHighlightMode(_pickHlModeCombo.Text);
            _pickHlColorCombo.Enabled = (key == SettingsSchema.PICK_HIGHLIGHT_MODE_DASH_COLOR);
            _pickHlColorCombo.Invalidate();
        }

        private void SetFontScaleOption(string scaleMode)
        {
            string norm = ThemePalette.NormalizeFontScale(scaleMode);
            _workingSettings["ui_font_scale"] = norm;
            ThemePalette.SetActiveFontScale(norm);
            SyncGeneralSegButtons();
            ScheduleAutoSave(true);
        }

        private void SetThemeOption(string mode)
        {
            string norm = ThemePalette.NormalizeMode(mode);
            if (string.Equals(norm, ThemePalette.ActiveMode, StringComparison.OrdinalIgnoreCase)) return;
            _workingSettings["ui_theme"] = norm;
            ThemePalette.SetActiveMode(norm);
            SyncGeneralSegButtons();
            ScheduleAutoSave(false);
        }

        private void SyncGeneralSegButtons()
        {
            if (_fontStdBtn == null || _fontLargeBtn == null || _fontXLargeBtn == null) return;
            string curFont = ThemePalette.NormalizeFontScale(GetStr("ui_font_scale", ThemePalette.ActiveFontScale));
            _fontStdBtn.Tag = (curFont == ThemePalette.FONT_SCALE_STANDARD) ? "active_seg_btn" : "preset_btn";
            _fontLargeBtn.Tag = (curFont == ThemePalette.FONT_SCALE_LARGE) ? "active_seg_btn" : "preset_btn";
            _fontXLargeBtn.Tag = (curFont == ThemePalette.FONT_SCALE_XLARGE) ? "active_seg_btn" : "preset_btn";
            string curTheme = ThemePalette.NormalizeMode(GetStr("ui_theme", ThemePalette.ActiveMode));
            _themeLightBtn.Tag = (curTheme == ThemePalette.MODE_LIGHT) ? "active_seg_btn" : "preset_btn";
            _themeDarkBtn.Tag = (curTheme == ThemePalette.MODE_DARK) ? "active_seg_btn" : "preset_btn";
            StyleSegButton(_fontStdBtn, _pal);
            StyleSegButton(_fontLargeBtn, _pal);
            StyleSegButton(_fontXLargeBtn, _pal);
            StyleSegButton(_themeLightBtn, _pal);
            StyleSegButton(_themeDarkBtn, _pal);
        }

        private static void StyleSegButton(RoundedButton btn, ThemePalette pal)
        {
            if (btn == null || btn.IsDisposed || pal == null) return;
            btn.Variant = ((btn.Tag as string) == "active_seg_btn")
                ? UiButtonVariant.Primary
                : UiButtonVariant.Soft;
            btn.ApplyTheme(pal);
        }

        private void SyncPageGeneral()
        {
            _pickHlModeCombo.SelectedItem = SettingsSchema.PickHighlightModeLabel(
                GetStr("pick_highlight_mode", SettingsSchema.PICK_HIGHLIGHT_DEFAULT_MODE));
            _pickHlColorCombo.SelectedItem = SettingsSchema.NormalizePickHighlightColorLabel(
                GetStr("pick_highlight_color", ""));
            SyncPickHighlightColorEnabled();
            SyncGeneralSegButtons();
        }

        private void CollectPageGeneral(Dictionary<string, object> dst)
        {
            dst["pick_highlight_mode"] = SettingsSchema.NormalizePickHighlightMode(_pickHlModeCombo.Text);
            dst["pick_highlight_color"] = SettingsSchema.NormalizePickHighlightColorLabel(_pickHlColorCombo.Text);
            dst["ui_font_scale"] = ThemePalette.NormalizeFontScale(GetStr("ui_font_scale", ThemePalette.ActiveFontScale));
            dst["ui_theme"] = ThemePalette.NormalizeMode(GetStr("ui_theme", ThemePalette.ActiveMode));
        }

        // ==================== Page 1: 2.1 闭合多段线 ====================
        private void BuildPageBh(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeaderWithBadge(
                host,
                "2.1 闭合多段线（任务 1）",
                "先点选颜色基准，再框选处理区域（每步回车/空格确认）。",
                "模糊距离 8 mm · 自动保凸度清洗",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、闭合颜色与范围", 4, 62, w, 146);
            AddLabel(g1, "处理范围", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _bhScopeCombo = AddCombo(
                g1,
                new string[] { SettingsSchema.BH_SCOPE_COLOR_LABEL },
                SettingsSchema.BH_SCOPE_COLOR_LABEL,
                cx, CARD_BODY_Y, GRID_STD_W + 40, true);
            _bhScopeCombo.Enabled = false;

            AddLabel(g1, "闭合后颜色", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _bhColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.BH_COLORS,
                GetStr("bh_closed_color", SettingsSchema.BH_LABEL_BY_COLOR[SettingsSchema.BH_DEFAULT_COLOR]),
                cx, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);

            AddLabel(g1, "自动执行 Z 轴归零、样条/椭圆转换与多阶段 PEDIT 合并。", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, Math.Max(260, w - 36), 24, "muted");
        }

        private void SyncPageBh()
        {
            _bhScopeCombo.SelectedItem = SettingsSchema.BH_SCOPE_COLOR_LABEL;
            string col = GetStr("bh_closed_color", SettingsSchema.BH_LABEL_BY_COLOR[SettingsSchema.BH_DEFAULT_COLOR]);
            if (!SettingsSchema.BH_COLOR_BY_LABEL.ContainsKey(col))
            {
                col = SettingsSchema.BH_LABEL_BY_COLOR[SettingsSchema.BH_DEFAULT_COLOR];
            }
            _bhColorCombo.SelectedItem = col;
        }

        private void CollectPageBh(Dictionary<string, object> dst)
        {
            dst["bh_scope"] = SettingsSchema.NormalizeBhScope(_bhScopeCombo.Text);
            dst["bh_closed_color"] = _bhColorCombo.Text;
        }

        // ==================== Page 2: 2.2 图形内缩 ====================
        private void BuildPageInset(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeaderWithBadge(
                host,
                "2.2 图形内缩（任务 2）",
                "先点选颜色基准，再手动框选范围（细笔画自动预跳过）。",
                "范围：同色闭合图形",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、内缩尺寸与输出样式", 4, 62, w, 212);
            AddLabel(g1, "内缩量", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _insetDistBox = AddNumericBox(g1, GetStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM), cx, CARD_BODY_Y, GRID_NUM_W, "mm");
            AddLabel(g1, "须大于 0", cx + GRID_NUM_W + 10, CARD_BODY_Y, 80, GRID_ROW_H, "muted");

            AddLabel(g1, "常用值", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, "muted");
            string[] presets = new string[] { "2.0", "2.5", "3.0", "3.5", "4.0" };
            int px = cx;
            for (int i = 0; i < presets.Length; i++)
            {
                string v = presets[i];
                int bw = MeasurePresetButtonWidth(v, 54);
                AddPresetButton(g1, v, px, CARD_BODY_Y + GRID_ROW_STEP + 1, bw, 26, delegate
                {
                    _insetDistBox.Text = v;
                });
                px += bw + 6;
            }

            AddLabel(g1, "内缩后颜色", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, GRID_ROW_H, null);
            _insetColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.DIMENSION_COLORS,
                GetStr("inset_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.INSET_DEFAULT_COLOR]),
                cx, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_STD_W);

            AddLabel(g1, "输出图层名", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 3, lw, GRID_ROW_H, null);
            _insetLayerBox = AddTextBox(g1, GetStr("inset_layer", SettingsSchema.INSET_DEFAULT_LAYER), cx, CARD_BODY_Y + GRID_ROW_STEP * 3, GRID_STD_W);

            AddLabel(g1, "处理范围", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 4, lw, 24, "muted");
            _insetScopeRadio = AddRadio(
                g1, SettingsSchema.INSET_SCOPES[0].Label, SettingsSchema.INSET_SCOPE_SELECTED,
                true, cx, CARD_BODY_Y + GRID_ROW_STEP * 4, Math.Max(220, w - cx - 20), 24);
            _insetScopeRadio.Enabled = false;
        }

        private void SyncPageInset()
        {
            _insetScopeRadio.Checked = true;
            _insetDistBox.Text = GetStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM);
            string col = GetStr("inset_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.INSET_DEFAULT_COLOR]);
            if (!SettingsSchema.DIMENSION_COLOR_BY_LABEL.ContainsKey(col))
            {
                col = SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.INSET_DEFAULT_COLOR];
            }
            _insetColorCombo.SelectedItem = col;
            _insetLayerBox.Text = GetStr("inset_layer", SettingsSchema.INSET_DEFAULT_LAYER);
        }

        private void CollectPageInset(Dictionary<string, object> dst)
        {
            dst["inset_scope"] = SettingsSchema.INSET_SCOPE_SELECTED;
            dst["inset_dist"] = _insetDistBox.Text.Trim();
            dst["inset_color"] = _insetColorCombo.Text;
            dst["inset_layer"] = _insetLayerBox.Text.Trim();
        }

        // ==================== Page 3: 2.3 手动切割 ====================
        private void BuildPageCut(Panel host)
        {
            int lw = GetGridLabelW();
            int ctrlX = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, ctrlX);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.3 手动选图切割（任务 3）",
                "先点选颜色基准与参考切割线，再手动框选目标区域并回车确认执行。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、切割留量与输出图层", 4, 58, w, 184);
            AddLabel(g1, "切割留量", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _cutOverBox = AddNumericBox(g1, GetStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM), ctrlX, CARD_BODY_Y, GRID_NUM_W, "mm");
            AddLabel(g1, "支持正数 / 负数 / 小数 / 0", ctrlX + GRID_NUM_W + 10, CARD_BODY_Y, 200, GRID_ROW_H, "muted");

            AddLabel(g1, "常用留量", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, "muted");
            string[] presets = new string[] { "0", "1.5", "3", "5" };
            int cx = ctrlX;
            for (int i = 0; i < presets.Length; i++)
            {
                string v = presets[i];
                string cap = v + " mm";
                int bw = MeasurePresetButtonWidth(cap, 66);
                AddPresetButton(g1, cap, cx, CARD_BODY_Y + GRID_ROW_STEP + 1, bw, 26, delegate
                {
                    _cutOverBox.Text = v;
                });
                cx += bw + 6;
            }

            AddLabel(g1, "输出图层名", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, GRID_ROW_H, null);
            _cutLayerBox = AddTextBox(g1, GetStr("cut_layer", SettingsSchema.CUT_DEFAULT_LAYER), ctrlX, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_STD_W);

            AddLabel(g1, "支持弧线 ARC 切割与多连通重构；包在单个 Undo 组内支持 Ctrl+Z 撤销，不自动保存图纸。", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 3, Math.Max(280, w - 36), 24, "muted");
        }

        private void SyncPageCut()
        {
            _cutOverBox.Text = GetStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM);
            _cutLayerBox.Text = GetStr("cut_layer", SettingsSchema.CUT_DEFAULT_LAYER);
        }

        private void CollectPageCut(Dictionary<string, object> dst)
        {
            dst["cut_over_mm"] = _cutOverBox.Text.Trim();
            dst["cut_layer"] = _cutLayerBox.Text.Trim();
        }

        // ==================== Page 4: 2.4 水平对齐 ====================
        private void BuildPageAlign(Panel host)
        {
            int lw = GetGridLabelW();
            int ctrlX = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, ctrlX);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.4 水平对齐（任务 4）",
                "先点选颜色基准与参考编号，再框选目标区域输出白色水平对齐副本。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、位置偏移与输出图层", 4, 58, w, 152);
            _alignParamBoxes.Clear();
            Label[] alignLabels = new Label[SettingsSchema.ALIGN_PARAMS.Length];
            ModernTextBoxHost[] alignHosts = new ModernTextBoxHost[SettingsSchema.ALIGN_PARAMS.Length];
            string[] shortLabels = new string[] { "上距离", "下距离", "左距离", "右距离" };
            for (int i = 0; i < SettingsSchema.ALIGN_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.ALIGN_PARAMS[i];
                string disp = i < shortLabels.Length ? shortLabels[i] : sp.Label;
                alignLabels[i] = AddLabel(g1, disp, GRID_PAD_X, CARD_BODY_Y, 64, GRID_ROW_H, null);
                TextBox tb = AddNumericBox(g1, GetStr(sp.Key, sp.DefaultValue), GRID_PAD_X + 68, CARD_BODY_Y, 84, "mm");
                alignHosts[i] = FindTextHost(tb);
                _alignParamBoxes[sp.Key] = tb;
            }
            Label layerLbl = AddLabel(g1, "输出图层名", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, GRID_ROW_H, null);
            _alignLayerBox = AddTextBox(g1, GetStr("align_layer", SettingsSchema.ALIGN_DEFAULT_LAYER), ctrlX, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_STD_W);
            ModernTextBoxHost alignLayerHost = FindTextHost(_alignLayerBox);

            SurfaceCard g2 = CreateGroupPanel(host, "二、无编号自动补号", 4, 220, w, 156);
            AddLabel(g2, "无编号模式", GRID_PAD_X, CARD_BODY_Y, lw, 24, null);
            string curUnlabeled = SettingsSchema.NormalizeAlignUnlabeledMode(
                GetStr("align_unlabeled_mode", SettingsSchema.ALIGN_UNLABELED_MODE_AUTO));
            _alignUnlabeledRadios.Clear();
            for (int i = 0; i < SettingsSchema.ALIGN_UNLABELED_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.ALIGN_UNLABELED_MODES[i];
                ModernRadioButton rb = AddRadio(g2, sp.Label, sp.Key, sp.Key == curUnlabeled, ctrlX + i * 196, CARD_BODY_Y, 190, 24);
                _alignUnlabeledRadios.Add(rb);
            }

            AddLabel(g2, "自动编号颜色", GRID_PAD_X, CARD_BODY_Y + 34, lw, GRID_ROW_H, null);
            _alignAutoColorCombo = AddColorComboWithSwatch(
                g2, SettingsSchema.ALIGN_AUTO_LABEL_COLORS,
                SettingsSchema.NormalizeAlignAutoLabelColorLabel(GetStr("align_auto_label_color", "")),
                ctrlX, CARD_BODY_Y + 34, GRID_STD_W);

            AddLabel(g2, "编号规则前缀", GRID_PAD_X, CARD_BODY_Y + 34 + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _alignAutoPrefixBox = AddTextBox(
                g2, GetStr("align_auto_label_prefix", SettingsSchema.ALIGN_AUTO_LABEL_DEFAULT_PREFIX),
                ctrlX, CARD_BODY_Y + 34 + GRID_ROW_STEP, GRID_NUM_W);
            AddLabel(g2, "如 BH -> BH1、BH2（仅写入对齐图层）", ctrlX + GRID_NUM_W + 10, CARD_BODY_Y + 34 + GRID_ROW_STEP, 300, GRID_ROW_H, "muted");

            SurfaceCard g3 = CreateGroupPanel(host, "三、数量后缀自动复制", 4, 386, w, 114);
            _alignExpandQtyCheck = AddCheckBox(
                g3, "按编号末尾自动复制（如 4-4GE、A1-3个，默认关闭）",
                GetBool("align_expand_quantity", false),
                GRID_PAD_X, CARD_BODY_Y, Math.Max(300, w - 36), 24);
            AddLabel(g3, "数量后缀单位", GRID_PAD_X, CARD_BODY_Y + 32, lw, GRID_ROW_H, null);
            _alignQtyUnitsBox = AddTextBox(
                g3, GetStr("align_quantity_units", SettingsSchema.ALIGN_QUANTITY_DEFAULT_UNITS),
                ctrlX, CARD_BODY_Y + 32, GRID_STD_W);
            AddLabel(g3, "如 GE,个,件,套", ctrlX + GRID_STD_W + 10, CARD_BODY_Y + 32, 140, GRID_ROW_H, "muted");

            _pageRelayouts[host] = delegate
            {
                int glw = GetGridLabelW();
                int gcx = GetGridCtrlX();
                int cw = Math.Max(420, L(g1.Width));
                int innerW = cw - GRID_PAD_X * 2;
                int layerY;
                if (innerW >= 620)
                {
                    int colW = (innerW - 12 * 3) / 4;
                    int slw = (ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE) ? 62 : 54;
                    for (int i = 0; i < alignLabels.Length; i++)
                    {
                        int x = GRID_PAD_X + i * (colW + 12);
                        alignLabels[i].SetBounds(S(x), S(CARD_BODY_Y), S(slw), S(GRID_ROW_H));
                        alignHosts[i].SetBounds(S(x + slw + 4), S(CARD_BODY_Y), S(Math.Max(78, colW - slw - 4)), S(GRID_ROW_H));
                    }
                    layerY = CARD_BODY_Y + GRID_ROW_STEP + 2;
                }
                else
                {
                    int colW = (innerW - 20) / 2;
                    for (int i = 0; i < alignLabels.Length; i++)
                    {
                        int col = i % 2;
                        int row = i / 2;
                        int x = GRID_PAD_X + col * (colW + 20);
                        int y = CARD_BODY_Y + row * GRID_ROW_STEP;
                        alignLabels[i].SetBounds(S(x), S(y), S(glw), S(GRID_ROW_H));
                        alignHosts[i].SetBounds(S(x + glw + 4), S(y), S(Math.Max(88, Math.Min(132, colW - glw - 4))), S(GRID_ROW_H));
                    }
                    layerY = CARD_BODY_Y + GRID_ROW_STEP * 2 + 2;
                }
                layerLbl.SetBounds(S(GRID_PAD_X), S(layerY), S(glw), S(GRID_ROW_H));
                if (alignLayerHost != null) alignLayerHost.SetBounds(S(gcx), S(layerY), S(GRID_STD_W), S(GRID_ROW_H));
                g1.Height = S(layerY + GRID_ROW_H + 14);
                g2.Top = g1.Bottom + S(CARD_GAP_Y);
                g3.Top = g2.Bottom + S(CARD_GAP_Y);
                _alignExpandQtyCheck.Width = S(Math.Max(260, innerW));
            };
        }

        private void SyncPageAlign()
        {
            for (int i = 0; i < SettingsSchema.ALIGN_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.ALIGN_PARAMS[i];
                TextBox tb;
                if (_alignParamBoxes.TryGetValue(sp.Key, out tb))
                {
                    tb.Text = GetStr(sp.Key, sp.DefaultValue);
                }
            }
            _alignLayerBox.Text = GetStr("align_layer", SettingsSchema.ALIGN_DEFAULT_LAYER);
            string curUnlabeled = SettingsSchema.NormalizeAlignUnlabeledMode(
                GetStr("align_unlabeled_mode", SettingsSchema.ALIGN_UNLABELED_MODE_AUTO));
            for (int i = 0; i < _alignUnlabeledRadios.Count; i++)
            {
                _alignUnlabeledRadios[i].Checked = ((_alignUnlabeledRadios[i].Tag as string) == curUnlabeled);
            }
            _alignAutoColorCombo.SelectedItem = SettingsSchema.NormalizeAlignAutoLabelColorLabel(
                GetStr("align_auto_label_color", ""));
            _alignAutoPrefixBox.Text = GetStr("align_auto_label_prefix", SettingsSchema.ALIGN_AUTO_LABEL_DEFAULT_PREFIX);
            _alignExpandQtyCheck.Checked = GetBool("align_expand_quantity", false);
            _alignQtyUnitsBox.Text = GetStr("align_quantity_units", SettingsSchema.ALIGN_QUANTITY_DEFAULT_UNITS);
        }

        private void CollectPageAlign(Dictionary<string, object> dst)
        {
            foreach (KeyValuePair<string, TextBox> kv in _alignParamBoxes)
            {
                dst[kv.Key] = kv.Value.Text.Trim();
            }
            dst["align_layer"] = _alignLayerBox.Text.Trim();
            for (int i = 0; i < _alignUnlabeledRadios.Count; i++)
            {
                if (_alignUnlabeledRadios[i].Checked)
                {
                    dst["align_unlabeled_mode"] = _alignUnlabeledRadios[i].Tag as string;
                    break;
                }
            }
            dst["align_auto_label_color"] = _alignAutoColorCombo.Text;
            dst["align_auto_label_prefix"] = _alignAutoPrefixBox.Text.Trim();
            dst["align_expand_quantity"] = _alignExpandQtyCheck.Checked;
            dst["align_quantity_units"] = _alignQtyUnitsBox.Text.Trim();
        }

        // ---- Shared section & modern control helpers for partial files ----

        private int GetPageContentWidth(Panel host)
        {
            int raw = 0;
            if (host != null && host.IsHandleCreated && host.ClientSize.Width > S(300))
            {
                raw = host.ClientSize.Width;
            }
            else if (_pageStackPanel != null && _pageStackPanel.ClientSize.Width > S(300))
            {
                raw = _pageStackPanel.ClientSize.Width - _pageStackPanel.Padding.Horizontal;
            }
            if (raw <= S(300))
            {
                raw = S(720);
            }
            int logical = (int)Math.Floor((raw - S(24)) / _dpiScale);
            return Math.Max(440, logical);
        }

        private void UpdateAutosaveLabelWidth()
        {
            if (_autosaveLabel == null || _autosaveLabel.IsDisposed) return;
            Size sz = TextRenderer.MeasureText(_autosaveLabel.Text ?? "", _autosaveLabel.Font);
            int pillW = Math.Max(S(98), sz.Width + S(28));
            if (_autosaveWrap != null && !_autosaveWrap.IsDisposed)
            {
                _autosaveWrap.Width = pillW + S(4);
                PositionAutosavePill();
            }
        }

        private int MeasurePresetButtonWidth(string text, int minWidth)
        {
            Font f = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            Size sz = TextRenderer.MeasureText(text ?? "", f);
            int logicalMeasured = (int)Math.Ceiling((sz.Width + S(22)) / _dpiScale);
            return Math.Max(minWidth, logicalMeasured);
        }

        private static ModernTextBoxHost FindTextHost(TextBox tb)
        {
            return tb != null ? (tb.Parent as ModernTextBoxHost) : null;
        }

        private void RecordPageGridMetrics(Panel host, int labelW, int ctrlX)
        {
            if (host == null) return;
            _pageBuiltLabelW[host] = labelW;
            _pageBuiltCtrlX[host] = ctrlX;
        }

        private void ShiftPageGridMetrics(Panel host)
        {
            if (host == null) return;
            int oldCtrlX;
            if (!_pageBuiltCtrlX.TryGetValue(host, out oldCtrlX)) return;
            int oldLabelW;
            if (!_pageBuiltLabelW.TryGetValue(host, out oldLabelW)) oldLabelW = GetGridLabelW();
            int newCtrlX = GetGridCtrlX();
            int newLabelW = GetGridLabelW();
            if (oldCtrlX == newCtrlX && oldLabelW == newLabelW) return;

            int delta = S(newCtrlX - oldCtrlX);
            int padX = S(GRID_PAD_X);
            int oldLblPx = S(oldLabelW);
            int newLblPx = S(newLabelW);
            int oldCtrlPx = S(oldCtrlX);
            for (int i = 0; i < host.Controls.Count; i++)
            {
                SurfaceCard card = host.Controls[i] as SurfaceCard;
                if (card == null || (card.Tag as string) != "group_box") continue;
                for (int j = 0; j < card.Controls.Count; j++)
                {
                    Control c = card.Controls[j];
                    string tag = c.Tag as string;
                    if (tag == "title" || tag == "divider" || tag == "card_header_right" ||
                        tag == "rounded_list_host" || tag == "note_info" || tag == "note_warn") continue;
                    if (c is Label && c.Left == padX && Math.Abs(c.Width - oldLblPx) <= 2)
                    {
                        c.Width = newLblPx;
                    }
                    else if (c.Left >= oldCtrlPx - 2 && (c.Anchor & AnchorStyles.Right) == 0)
                    {
                        c.Left += delta;
                        if (c.Left + c.Width > card.Width - padX && (c is Label || c is ModernRadioButton))
                        {
                            c.Width = Math.Max(S(60), card.Width - padX - c.Left);
                        }
                    }
                }
            }
            _pageBuiltCtrlX[host] = newCtrlX;
            _pageBuiltLabelW[host] = newLabelW;
        }

        private void LayoutPageControls(Panel host)
        {
            if (host == null || host.IsDisposed || host.Controls.Count == 0) return;
            if (host.ClientSize.Width < S(200)) return;
            ShiftPageGridMetrics(host);
            int availW = Math.Max(S(420), host.ClientSize.Width - S(14));

            int headerDelta = 0;
            Control headerRef = null;
            for (int i = 0; i < host.Controls.Count; i++)
            {
                Control sec = host.Controls[i];
                string tag = sec.Tag as string;
                if (tag == "card_header")
                {
                    headerRef = sec;
                    int oldH = sec.Height;
                    sec.Left = S(4);
                    sec.Width = availW;
                    Control badgeRef = null;
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        if ((sec.Controls[j].Tag as string) == "header_badge") badgeRef = sec.Controls[j];
                    }
                    int rightReserve = S(12);
                    if (badgeRef != null)
                    {
                        badgeRef.Left = Math.Max(S(200), availW - badgeRef.Width - S(2));
                        rightReserve = badgeRef.Width + S(14);
                    }
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        Control child = sec.Controls[j];
                        string cTag = child.Tag as string;
                        if (cTag == "title")
                        {
                            child.Width = Math.Max(S(140), availW - S(12) - rightReserve);
                        }
                        else if (cTag == "muted")
                        {
                            int dw = Math.Max(S(140), availW - S(14));
                            child.Width = dw;
                            Size ds = TextRenderer.MeasureText(
                                child.Text ?? "", child.Font,
                                new Size(dw, int.MaxValue),
                                TextFormatFlags.WordBreak);
                            child.Height = Math.Max(S(20), ds.Height + S(2));
                            sec.Height = Math.Max(S(48), child.Top + child.Height + S(4));
                        }
                    }
                    headerDelta = sec.Height - oldH;
                }
                else if (tag == "group_box")
                {
                    sec.Left = S(4);
                    sec.Width = availW;
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        Control child = sec.Controls[j];
                        string cTag = child.Tag as string;
                        if (cTag == "title")
                        {
                            child.Width = Math.Max(S(120), availW - S(36));
                        }
                        else if (cTag == "card_header_right")
                        {
                            child.Left = Math.Max(S(180), availW - child.Width - S(12));
                        }
                        else if (cTag == "divider")
                        {
                            child.Width = Math.Max(S(120), availW - S(GRID_PAD_X * 2));
                        }
                        else if (cTag == "note_info" || cTag == "note_warn")
                        {
                            int nw = Math.Max(S(240), availW - S(GRID_PAD_X * 2));
                            child.Width = nw;
                            AdjustNoteHeight(child, nw);
                        }
                    }
                }
                else if (tag == "note_info" || tag == "note_warn")
                {
                    sec.Left = S(4);
                    sec.Width = availW;
                    AdjustNoteHeight(sec, availW);
                }
            }
            if (headerRef != null && headerDelta != 0)
            {
                for (int i = 0; i < host.Controls.Count; i++)
                {
                    Control sibling = host.Controls[i];
                    if (sibling != headerRef && sibling.Top > headerRef.Top)
                    {
                        sibling.Top += headerDelta;
                    }
                }
            }
            MethodInvoker relayout;
            if (_pageRelayouts.TryGetValue(host, out relayout) && relayout != null)
            {
                relayout();
            }
        }

        private void AdjustNoteHeight(Control notePanel, int width)
        {
            for (int i = 0; i < notePanel.Controls.Count; i++)
            {
                Label lbl = notePanel.Controls[i] as Label;
                if (lbl == null) continue;
                int lw = Math.Max(S(100), width - lbl.Padding.Horizontal - S(8));
                Size ms = TextRenderer.MeasureText(
                    lbl.Text ?? "", lbl.Font,
                    new Size(lw, int.MaxValue),
                    TextFormatFlags.WordBreak);
                int needH = ms.Height + lbl.Padding.Vertical + S(6);
                if (needH > notePanel.Height)
                {
                    notePanel.Height = needH;
                }
            }
        }

        private Panel CreatePageHeader(Control parent, string title, string description, int y)
        {
            return CreatePageHeaderWithBadge(parent, title, description, null, y);
        }

        private Panel CreatePageHeaderWithBadge(Control parent, string title, string description, string badgeText, int y)
        {
            int w = S(GetPageContentWidth(parent as Panel));
            Panel p = new Panel();
            p.Tag = "card_header";
            p.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            Panel bar = new Panel();
            bar.Tag = "accent_bar";
            bar.SetBounds(0, S(4), S(3), S(18));

            Label tLbl = new Label();
            tLbl.Text = title;
            tLbl.Tag = "title";
            tLbl.SetBounds(S(10), 0, Math.Max(S(140), w - S(16)), S(24));
            tLbl.Font = ThemePalette.CreateFont("dialog_card_title", 11.2f, FontStyle.Bold, null);

            p.Controls.Add(bar);
            p.Controls.Add(tLbl);

            if (!string.IsNullOrEmpty(badgeText))
            {
                PillPanel badge = new PillPanel();
                badge.Tag = "header_badge";
                badge.CornerRadius = S(10);
                badge.Palette = _pal;
                Font bf = ThemePalette.CreateFont("small", 8.0f, FontStyle.Bold, null);
                Size bs = TextRenderer.MeasureText(badgeText, bf);
                int bw = bs.Width + S(18);
                int bh = S(22);
                badge.SetBounds(Math.Max(S(200), w - bw - S(2)), S(2), bw, bh);
                Label bLbl = new Label();
                bLbl.Tag = "header_badge_text";
                bLbl.Text = badgeText;
                bLbl.Font = bf;
                bLbl.Dock = DockStyle.Fill;
                bLbl.TextAlign = ContentAlignment.MiddleCenter;
                badge.Controls.Add(bLbl);
                p.Controls.Add(badge);
            }

            Label dLbl = new Label();
            dLbl.Text = description;
            dLbl.Tag = "muted";
            int dw = Math.Max(S(140), w - S(14));
            dLbl.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
            Size ds = TextRenderer.MeasureText(description ?? "", dLbl.Font, new Size(dw, int.MaxValue), TextFormatFlags.WordBreak);
            int dh = Math.Max(S(19), ds.Height + S(2));
            dLbl.SetBounds(S(10), S(24), dw, dh);

            p.SetBounds(S(4), S(y), w, Math.Max(S(48), S(24) + dh + S(4)));
            p.Controls.Add(dLbl);
            parent.Controls.Add(p);
            return p;
        }

        private SurfaceCard CreateGroupPanel(Control parent, string title, int x, int y, int width, int height)
        {
            int pw = S(width);
            SurfaceCard outer = new SurfaceCard();
            outer.Tag = "group_box";
            outer.CornerRadius = S(8);
            outer.ShowShadow = true;
            outer.SetBounds(S(x), S(y), pw, S(height));
            outer.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            Label lbl = new Label();
            lbl.Text = title;
            lbl.Tag = "title";
            lbl.SetBounds(S(GRID_PAD_X), S(8), Math.Max(S(120), pw - S(36)), S(20));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.Font = ThemePalette.CreateFont("small", 9.2f, FontStyle.Bold, null);

            Panel div = new Panel();
            div.Tag = "divider";
            div.SetBounds(S(GRID_PAD_X), S(CARD_DIVIDER_Y), Math.Max(S(120), pw - S(GRID_PAD_X * 2)), 1);

            outer.Controls.Add(lbl);
            outer.Controls.Add(div);
            parent.Controls.Add(outer);
            return outer;
        }

        private SurfaceCard CreateNoteBanner(Control parent, string text, bool isWarning, int y, int height)
        {
            int w = S(GetPageContentWidth(parent as Panel));
            SurfaceCard box = new SurfaceCard();
            box.Tag = isWarning ? "note_warn" : "note_info";
            box.CornerRadius = S(6);
            box.ShowShadow = false;
            box.SetBounds(S(4), S(y), w, S(height));
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            box.AccentStripeColor = isWarning ? _pal.Warning : _pal.Accent;

            Label lbl = new Label();
            lbl.Text = text;
            lbl.Tag = isWarning ? "note_warn_text" : "note_info_text";
            lbl.Dock = DockStyle.Fill;
            lbl.Padding = new Padding(S(13), S(6), S(10), S(6));
            lbl.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);

            box.Controls.Add(lbl);
            AdjustNoteHeight(box, w);
            parent.Controls.Add(box);
            return box;
        }

        private Label AddLabel(Control parent, string text, int x, int y, int w, int h, string tag)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Tag = tag;
            lbl.SetBounds(S(x), S(y), S(w), S(h));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            parent.Controls.Add(lbl);
            return lbl;
        }

        private TextBox AddTextBox(Control parent, string text, int x, int y, int w)
        {
            return AddNumericBox(parent, text, x, y, w, "");
        }

        private TextBox AddNumericBox(Control parent, string text, int x, int y, int w, string unit)
        {
            ModernTextBoxHost host = new ModernTextBoxHost();
            host.Tag = "modern_text_host";
            host.CornerRadius = S(6);
            host.Padding = new Padding(S(8), S(5), S(unit.Length > 0 ? 7 : 8), S(5));
            host.SetBounds(S(x), S(y), S(w), S(GRID_ROW_H));
            host.UnitText = unit ?? "";
            host.InnerTextBox.Text = text ?? "";
            host.InnerTextBox.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            host.InnerTextBox.TextChanged += delegate { ScheduleAutoSave(false); };
            if (host.Controls.Count > 1 && host.Controls[1] is Label)
            {
                host.Controls[1].Font = ThemePalette.CreateFont("small", 8.2f, FontStyle.Regular, null);
            }
            parent.Controls.Add(host);
            return host.InnerTextBox;
        }

        private ModernComboBox AddCombo(Control parent, IList items, string selected, int x, int y, int w, bool readOnly)
        {
            ModernComboBox cb = new ModernComboBox();
            cb.DropDownStyle = readOnly ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
            cb.ItemHeight = S(22);
            cb.SetBounds(S(x), S(y), S(w), S(GRID_ROW_H));
            cb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++) cb.Items.Add(items[i]);
            }
            if (!string.IsNullOrEmpty(selected) && cb.Items.Contains(selected))
            {
                cb.SelectedItem = selected;
            }
            else if (!readOnly)
            {
                cb.Text = selected ?? "";
            }
            else if (cb.Items.Count > 0)
            {
                cb.SelectedIndex = 0;
            }
            cb.SelectedIndexChanged += delegate { ScheduleAutoSave(true); };
            parent.Controls.Add(cb);
            return cb;
        }

        private ModernComboBox AddColorComboWithSwatch(Control parent, StringIntPair[] pairs, string selected, int x, int y, int w)
        {
            List<string> labels = new List<string>(pairs.Length);
            for (int i = 0; i < pairs.Length; i++) labels.Add(pairs[i].Label);
            ModernComboBox cb = AddCombo(parent, labels, selected, x, y, w, true);

            PillPanel swatch = new PillPanel();
            swatch.Tag = "aci_swatch";
            swatch.CornerRadius = S(5);
            swatch.Palette = _pal;
            swatch.SetBounds(S(x + w + 8), S(y + 2), S(28), S(24));

            Label st = new Label();
            st.Tag = "aci_swatch_text";
            st.Dock = DockStyle.Fill;
            st.TextAlign = ContentAlignment.MiddleCenter;
            st.Font = ThemePalette.CreateSizedFont(7.5f, FontStyle.Bold);
            swatch.Controls.Add(st);
            parent.Controls.Add(swatch);

            ColorSwatchBinding binding = new ColorSwatchBinding();
            binding.Combo = cb;
            binding.Swatch = swatch;
            binding.SwatchText = st;
            _swatches.Add(binding);

            cb.SelectedIndexChanged += delegate { UpdateSwatch(binding); };
            UpdateSwatch(binding);
            return cb;
        }

        private ModernCheckBox AddCheckBox(Control parent, string text, bool isChecked, int x, int y, int w, int h)
        {
            ModernCheckBox cb = new ModernCheckBox();
            cb.Text = text;
            cb.Checked = isChecked;
            cb.SetBounds(S(x), S(y), S(w), S(h));
            cb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            cb.CheckedChanged += delegate { ScheduleAutoSave(true); };
            parent.Controls.Add(cb);
            return cb;
        }

        private ModernRadioButton AddRadio(Control parent, string text, string tagKey, bool isChecked, int x, int y, int w, int h)
        {
            ModernRadioButton rb = new ModernRadioButton();
            rb.Text = text;
            rb.Tag = tagKey;
            rb.Checked = isChecked;
            rb.SetBounds(S(x), S(y), S(w), S(h));
            rb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            rb.CheckedChanged += delegate { if (rb.Checked) ScheduleAutoSave(true); };
            parent.Controls.Add(rb);
            return rb;
        }

        private RoundedButton AddPresetButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return AddVariantButton(parent, text, UiButtonVariant.Soft, "preset_btn", x, y, w, h, onClick);
        }

        private RoundedButton AddSecondaryButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return AddVariantButton(parent, text, UiButtonVariant.Secondary, "secondary_btn", x, y, w, h, onClick);
        }

        private RoundedButton AddGhostButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return AddVariantButton(parent, text, UiButtonVariant.Ghost, "ghost_btn", x, y, w, h, onClick);
        }

        private RoundedButton AddVariantButton(Control parent, string text, UiButtonVariant variant, string tag, int x, int y, int w, int h, EventHandler onClick)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Tag = tag;
            btn.Variant = variant;
            btn.CornerRadius = S(6);
            btn.SetBounds(S(x), S(y), S(w), S(h));
            btn.Font = ThemePalette.CreateFont("small", 8.5f, variant == UiButtonVariant.Ghost ? FontStyle.Regular : FontStyle.Bold, null);
            if (onClick != null) btn.Click += onClick;
            parent.Controls.Add(btn);
            return btn;
        }

        private RoundedButton MakeActionButton(string text, bool primary, int width)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Width = S(width);
            btn.Variant = primary ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            btn.CornerRadius = S(7);
            btn.Font = ThemePalette.CreateFont("small", 9.0f, primary ? FontStyle.Bold : FontStyle.Regular, null);
            return btn;
        }

        private void StyleActionButton(RoundedButton btn, bool primary)
        {
            if (btn == null || btn.IsDisposed) return;
            btn.Variant = primary ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            btn.ApplyTheme(_pal);
        }

        private void RefreshAllSwatches()
        {
            for (int i = 0; i < _swatches.Count; i++) UpdateSwatch(_swatches[i]);
        }

        private static void UpdateSwatch(ColorSwatchBinding b)
        {
            string label = b.Combo.Text ?? "";
            Color bg = Color.FromArgb(200, 200, 200);
            string txt = "";
            if (label.IndexOf("ACI 250", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(51, 65, 85);
            else if (label.IndexOf("ACI 30", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(249, 115, 22);
            else if (label.IndexOf("ACI 1", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(239, 68, 68);
            else if (label.IndexOf("ACI 2", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(234, 179, 8);
            else if (label.IndexOf("ACI 3", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(34, 197, 94);
            else if (label.IndexOf("ACI 4", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(6, 182, 212);
            else if (label.IndexOf("ACI 5", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(59, 130, 246);
            else if (label.IndexOf("ACI 6", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(217, 70, 239);
            else if (label.IndexOf("ACI 7", StringComparison.Ordinal) >= 0) bg = Color.White;
            else if (label.IndexOf("ACI 8", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(100, 116, 139);
            else if (label.IndexOf("ACI 9", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(148, 163, 184);
            else if (label.IndexOf("保持原色", StringComparison.Ordinal) >= 0)
            {
                bg = ThemePalette.Current.SurfaceAlt;
                txt = "原";
            }
            double lum = 0.2126 * bg.R + 0.7152 * bg.G + 0.0722 * bg.B;
            b.Swatch.FillColorOverride = bg;
            b.Swatch.BorderColorOverride = lum > 220.0 ? ThemePalette.Current.BorderStrong : Color.Empty;
            b.Swatch.BackColor = bg;
            b.SwatchText.BackColor = bg;
            b.SwatchText.ForeColor = lum > 150.0 ? Color.FromArgb(31, 41, 55) : Color.White;
            b.SwatchText.Text = txt;
            b.Swatch.Invalidate();
        }

        private void ApplyThemeToContainer(Control root, ThemePalette pal)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "aci_swatch" || tag == "aci_swatch_text") continue;
                if (tag == "group_box" && c is SurfaceCard)
                {
                    ((SurfaceCard)c).ApplyTheme(pal);
                }
                else if (tag == "rounded_list_host" && c is SurfaceCard)
                {
                    SurfaceCard lh = (SurfaceCard)c;
                    lh.BorderColorOverride = pal.CardBorder;
                    lh.ApplyTheme(pal);
                }
                else if (tag == "header_badge" && c is PillPanel)
                {
                    PillPanel bp = (PillPanel)c;
                    bp.Palette = pal;
                    bp.FillColorOverride = pal.AccentSoft;
                    bp.BorderColorOverride = pal.InfoBorder;
                    bp.BackColor = pal.AccentSoft;
                    bp.Invalidate();
                }
                else if (tag == "header_badge_text")
                {
                    c.BackColor = pal.AccentSoft;
                    c.ForeColor = pal.InfoFg;
                }
                else if (tag == "card_header")
                {
                    c.BackColor = pal.Bg;
                }
                else if (tag == "accent_bar")
                {
                    c.BackColor = pal.Accent;
                }
                else if (tag == "warn_bar")
                {
                    c.BackColor = pal.Warning;
                }
                else if (tag == "divider")
                {
                    c.BackColor = pal.Divider;
                }
                else if ((tag == "note_warn" || tag == "note_info") && c is SurfaceCard)
                {
                    SurfaceCard nc = (SurfaceCard)c;
                    bool warn = (tag == "note_warn");
                    nc.BackColor = warn ? pal.WarningSoft : pal.InfoSoft;
                    nc.BorderColorOverride = warn ? pal.WarningBorder : pal.InfoBorder;
                    nc.AccentStripeColor = warn ? pal.Warning : pal.Accent;
                    nc.Invalidate();
                }
                else if (tag == "note_warn_text" || tag == "note_info_text")
                {
                    bool warn = (tag == "note_warn_text");
                    c.BackColor = warn ? pal.WarningSoft : pal.InfoSoft;
                    c.ForeColor = pal.Text;
                }
                else if (c is ModernTextBoxHost)
                {
                    ((ModernTextBoxHost)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is ModernComboBox)
                {
                    ((ModernComboBox)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is ModernCheckBox)
                {
                    ((ModernCheckBox)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is ModernRadioButton)
                {
                    ((ModernRadioButton)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is RoundedButton)
                {
                    RoundedButton rb = (RoundedButton)c;
                    if (tag == "active_seg_btn") rb.Variant = UiButtonVariant.Primary;
                    else if (tag == "preset_btn") rb.Variant = UiButtonVariant.Soft;
                    else if (tag == "ghost_btn" || tag == "card_header_right") rb.Variant = UiButtonVariant.Ghost;
                    else if (tag == "secondary_btn") rb.Variant = UiButtonVariant.Secondary;
                    rb.ApplyTheme(pal);
                    continue;
                }
                else if (tag == "title")
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.Text;
                }
                else if (tag == "muted")
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.Muted;
                }
                else if (c is TextBox || c is ListBox)
                {
                    c.BackColor = pal.InputBg;
                    c.ForeColor = pal.InputFg;
                }
                else if (c is Label)
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.TextSecondary;
                }

                if (c.HasChildren && !(c is ComboBox))
                {
                    ApplyThemeToContainer(c, pal);
                }
            }
        }
    }
}
