using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed partial class SettingsForm
    {
        // Page 0: General Pick
        private ModernComboBox _pickHlModeCombo;
        private ModernComboBox _pickHlColorCombo;
        private Label _pickHlHintLabel;
        // Page 1: General Font
        private RoundedButton _fontStdBtn;
        private RoundedButton _fontLargeBtn;
        private RoundedButton _fontXLargeBtn;
        // Page 2: General Theme
        private RoundedButton _themeLightBtn;
        private RoundedButton _themeDarkBtn;

        // Page 3: Task 1 BH
        private ModernComboBox _bhScopeCombo;
        private ModernComboBox _bhColorCombo;

        // Page 4: Task 2 Inset
        private ModernRadioButton _insetScopeRadio;
        private TextBox _insetDistBox;
        private ModernComboBox _insetColorCombo;
        private TextBox _insetLayerBox;

        // Page 5: Task 3 Cut
        private TextBox _cutOverBox;
        private TextBox _cutLayerBox;

        // Page 6: Task 4 Align
        private readonly Dictionary<string, TextBox> _alignParamBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private TextBox _alignLayerBox;
        private readonly List<ModernRadioButton> _alignUnlabeledRadios = new List<ModernRadioButton>();
        private ModernComboBox _alignAutoColorCombo;
        private TextBox _alignAutoPrefixBox;
        private ModernCheckBox _alignExpandQtyCheck;
        private TextBox _alignQtyUnitsBox;

        // ==================== Page 0: 1.1 选图反馈 ====================
        private void BuildPageGeneralPick(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "1.1 选图反馈",
                "设置 CAD 点选对象时的反馈方式与临时变色，即时生效。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "1.1 选图反馈与临时变色", 4, 58, w, CARD_BODY_Y + GRID_ROW_STEP + GRID_ROW_H + CARD_BOTTOM_PAD);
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

            _pageRelayouts[host] = delegate
            {
                if (_pickHlHintLabel == null) return;
                int cw = L(g1.Width);
                int hx = GetGridCtrlX() + GRID_STD_W + 12;
                int avail = cw - GRID_PAD_X - hx;
                _pickHlHintLabel.Visible = (avail >= 200);
                if (_pickHlHintLabel.Visible) _pickHlHintLabel.Width = S(Math.Min(280, avail));
            };
        }

        // ==================== Page 1: 1.2 界面字号 ====================
        private void BuildPageGeneralFont(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "1.2 界面字号",
                "字号档位对轮廓切割与精雕全部窗口即时生效。",
                2);

            SurfaceCard g2 = CreateGroupPanel(host, "1.2 界面字号", 4, 58, w, CARD_BODY_Y + GRID_ROW_H + CARD_BOTTOM_PAD);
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
            Label fontHintLbl = AddLabel(g2, "轮廓切割与精雕联动 · 即时生效", L(_fontXLargeBtn.Right) + 12, CARD_BODY_Y, 230, GRID_ROW_H, "muted");

            SyncGeneralFontSegButtons();
            _pageRelayouts[host] = delegate
            {
                int cw = L(g2.Width);
                int fx = L(_fontXLargeBtn.Right) + 12;
                int fAvail = cw - GRID_PAD_X - fx;
                fontHintLbl.Visible = (fAvail >= 190);
                if (fontHintLbl.Visible) fontHintLbl.Width = S(Math.Min(260, fAvail));
            };
        }

        // ==================== Page 2: 1.3 界面主题 ====================
        private void BuildPageGeneralTheme(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "1.3 界面主题",
                "主题配色对轮廓切割与精雕全部窗口即时生效。",
                2);

            SurfaceCard g3 = CreateGroupPanel(host, "1.3 界面主题", 4, 58, w, CARD_BODY_Y + GRID_ROW_H + CARD_BOTTOM_PAD);
            AddLabel(g3, "外观主题", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _themeLightBtn = AddPresetButton(g3, "浅色工程", cx, CARD_BODY_Y, MeasurePresetButtonWidth("浅色工程", 92), GRID_ROW_H, delegate
            {
                SetThemeOption(ThemePalette.MODE_LIGHT);
            });
            _themeDarkBtn = AddPresetButton(g3, "深色护眼", L(_themeLightBtn.Right) + 8, CARD_BODY_Y, MeasurePresetButtonWidth("深色护眼", 92), GRID_ROW_H, delegate
            {
                SetThemeOption(ThemePalette.MODE_DARK);
            });
            Label themeHintLbl = AddLabel(g3, "全程序统一浅色 / 深色 · 即时生效", L(_themeDarkBtn.Right) + 12, CARD_BODY_Y, 240, GRID_ROW_H, "muted");

            SyncGeneralThemeSegButtons();
            _pageRelayouts[host] = delegate
            {
                int cw = L(g3.Width);
                int tx = L(_themeDarkBtn.Right) + 12;
                int tAvail = cw - GRID_PAD_X - tx;
                themeHintLbl.Visible = (tAvail >= 190);
                if (themeHintLbl.Visible) themeHintLbl.Width = S(Math.Min(260, tAvail));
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
            SyncGeneralFontSegButtons();
            ScheduleAutoSave(true);
        }

        private void SetThemeOption(string mode)
        {
            string norm = ThemePalette.NormalizeMode(mode);
            if (string.Equals(norm, ThemePalette.ActiveMode, StringComparison.OrdinalIgnoreCase)) return;
            _workingSettings["ui_theme"] = norm;
            ThemePalette.SetActiveMode(norm);
            SyncGeneralThemeSegButtons();
            ScheduleAutoSave(false);
        }

        private void SyncGeneralFontSegButtons()
        {
            if (_fontStdBtn == null || _fontLargeBtn == null || _fontXLargeBtn == null) return;
            string curFont = ThemePalette.NormalizeFontScale(GetStr("ui_font_scale", ThemePalette.ActiveFontScale));
            _fontStdBtn.Tag = (curFont == ThemePalette.FONT_SCALE_STANDARD) ? "active_seg_btn" : "preset_btn";
            _fontLargeBtn.Tag = (curFont == ThemePalette.FONT_SCALE_LARGE) ? "active_seg_btn" : "preset_btn";
            _fontXLargeBtn.Tag = (curFont == ThemePalette.FONT_SCALE_XLARGE) ? "active_seg_btn" : "preset_btn";
            StyleSegButton(_fontStdBtn, _pal);
            StyleSegButton(_fontLargeBtn, _pal);
            StyleSegButton(_fontXLargeBtn, _pal);
        }

        private void SyncGeneralThemeSegButtons()
        {
            if (_themeLightBtn == null || _themeDarkBtn == null) return;
            string curTheme = ThemePalette.NormalizeMode(GetStr("ui_theme", ThemePalette.ActiveMode));
            _themeLightBtn.Tag = (curTheme == ThemePalette.MODE_LIGHT) ? "active_seg_btn" : "preset_btn";
            _themeDarkBtn.Tag = (curTheme == ThemePalette.MODE_DARK) ? "active_seg_btn" : "preset_btn";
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

        private void SyncPageGeneralPick()
        {
            if (_pickHlModeCombo == null || _pickHlColorCombo == null) return;
            _pickHlModeCombo.SelectedItem = SettingsSchema.PickHighlightModeLabel(
                GetStr("pick_highlight_mode", SettingsSchema.PICK_HIGHLIGHT_DEFAULT_MODE));
            _pickHlColorCombo.SelectedItem = SettingsSchema.NormalizePickHighlightColorLabel(
                GetStr("pick_highlight_color", ""));
            SyncPickHighlightColorEnabled();
        }

        private void SyncPageGeneralFont()
        {
            SyncGeneralFontSegButtons();
        }

        private void SyncPageGeneralTheme()
        {
            SyncGeneralThemeSegButtons();
        }

        private void CollectPageGeneralPick(Dictionary<string, object> dst)
        {
            if (_pickHlModeCombo == null || _pickHlColorCombo == null) return;
            dst["pick_highlight_mode"] = SettingsSchema.NormalizePickHighlightMode(_pickHlModeCombo.Text);
            dst["pick_highlight_color"] = SettingsSchema.NormalizePickHighlightColorLabel(_pickHlColorCombo.Text);
        }

        private void CollectPageGeneralFont(Dictionary<string, object> dst)
        {
            dst["ui_font_scale"] = ThemePalette.NormalizeFontScale(GetStr("ui_font_scale", ThemePalette.ActiveFontScale));
        }

        private void CollectPageGeneralTheme(Dictionary<string, object> dst)
        {
            dst["ui_theme"] = ThemePalette.NormalizeMode(GetStr("ui_theme", ThemePalette.ActiveMode));
        }

        // ==================== Page 3: 2.1 闭合多段线 ====================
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
                "同色匹配 · 8mm 容差",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、闭合颜色与范围", 4, 62, w, CARD_BODY_Y + GRID_ROW_STEP * 2 + 24 + CARD_BOTTOM_PAD);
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

            Label bhNote = AddLabel(g1, "自动拍平线条、转换曲线并合并成闭合轮廓。", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, Math.Max(260, w - 36), 24, "muted");
            _pageRelayouts[host] = delegate
            {
                bhNote.Width = Math.Max(S(240), g1.Width - S(GRID_PAD_X * 2));
            };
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

        // ==================== Page 4: 2.2 图形内缩 ====================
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

            SurfaceCard g1 = CreateGroupPanel(host, "一、内缩尺寸与输出样式", 4, 62, w, CARD_BODY_Y + GRID_ROW_STEP * 3 + 26 + CARD_BOTTOM_PAD);
            AddLabel(g1, "内缩量", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _insetDistBox = AddNumericBox(g1, GetStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM), cx, CARD_BODY_Y, GRID_NUM_W, "mm");
            RegisterSettingInput("inset_dist", _insetDistBox);
            AddLabel(g1, "须大于 0", cx + GRID_NUM_W + 10, CARD_BODY_Y, 100, GRID_ROW_H, "muted");

            AddLabel(g1, "内缩后颜色", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _insetColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.DIMENSION_COLORS,
                GetStr("inset_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.INSET_DEFAULT_COLOR]),
                cx, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);

            AddLabel(g1, "输出图层名", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, GRID_ROW_H, null);
            _insetLayerBox = AddTextBox(g1, GetStr("inset_layer", SettingsSchema.INSET_DEFAULT_LAYER), cx, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_STD_W);
            RegisterSettingInput("inset_layer", _insetLayerBox);

            AddLabel(g1, "处理范围", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 3, lw, 26, "muted");
            _insetScopeRadio = AddRadio(
                g1, SettingsSchema.INSET_SCOPES[0].Label, SettingsSchema.INSET_SCOPE_SELECTED,
                true, cx, CARD_BODY_Y + GRID_ROW_STEP * 3, Math.Max(220, w - cx - 20), 26);
            _insetScopeRadio.Enabled = false;

            _pageRelayouts[host] = delegate
            {
                int cw = Math.Max(420, L(g1.Width));
                _insetScopeRadio.Width = S(Math.Max(220, cw - GetGridCtrlX() - GRID_PAD_X));
            };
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

        // ==================== Page 5: 2.3 手动切割 ====================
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

            SurfaceCard g1 = CreateGroupPanel(host, "一、切割留量与输出图层", 4, 58, w, CARD_BODY_Y + GRID_ROW_STEP * 2 + 28 + CARD_BOTTOM_PAD);
            AddLabel(g1, "切割留量", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _cutOverBox = AddNumericBox(g1, GetStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM), ctrlX, CARD_BODY_Y, GRID_NUM_W, "mm");
            RegisterSettingInput("cut_over_mm", _cutOverBox);
            AddLabel(g1, "支持正数 / 负数 / 小数 / 0", ctrlX + GRID_NUM_W + 10, CARD_BODY_Y, 220, GRID_ROW_H, "muted");

            AddLabel(g1, "输出图层名", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _cutLayerBox = AddTextBox(g1, GetStr("cut_layer", SettingsSchema.CUT_DEFAULT_LAYER), ctrlX, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);
            RegisterSettingInput("cut_layer", _cutLayerBox);

            Label cutNote = AddLabel(g1, "支持圆弧切割与自动补闭合；可用 Ctrl+Z 一步撤销，不会自动保存图纸。", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, Math.Max(280, w - 36), 24, "muted");
            _pageRelayouts[host] = delegate
            {
                int nw = Math.Max(S(240), g1.Width - S(GRID_PAD_X * 2));
                cutNote.Width = nw;
                Size ms = TextRenderer.MeasureText(cutNote.Text ?? "", cutNote.Font, new Size(nw, int.MaxValue), TextFormatFlags.WordBreak);
                cutNote.Height = Math.Max(S(24), ms.Height + S(4));
                g1.Height = cutNote.Bottom + S(CARD_BOTTOM_PAD);
            };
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

        // ==================== Page 6: 2.4 水平对齐 ====================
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

            SurfaceCard g1 = CreateGroupPanel(host, "一、位置偏移与输出图层", 4, 58, w, 138);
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
                RegisterSettingInput(sp.Key, tb);
            }
            Label layerLbl = AddLabel(g1, "输出图层名", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, GRID_ROW_H, null);
            _alignLayerBox = AddTextBox(g1, GetStr("align_layer", SettingsSchema.ALIGN_DEFAULT_LAYER), ctrlX, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_STD_W);
            RegisterSettingInput("align_layer", _alignLayerBox);
            ModernTextBoxHost alignLayerHost = FindTextHost(_alignLayerBox);

            SurfaceCard g2 = CreateGroupPanel(host, "二、无编号自动补号", 4, 210, w, CARD_BODY_Y + GRID_ROW_STEP * 2 + GRID_ROW_H + CARD_BOTTOM_PAD);
            AddLabel(g2, "无编号模式", GRID_PAD_X, CARD_BODY_Y, lw, 26, null);
            string curUnlabeled = SettingsSchema.NormalizeAlignUnlabeledMode(
                GetStr("align_unlabeled_mode", SettingsSchema.ALIGN_UNLABELED_MODE_AUTO));
            _alignUnlabeledRadios.Clear();
            for (int i = 0; i < SettingsSchema.ALIGN_UNLABELED_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.ALIGN_UNLABELED_MODES[i];
                ModernRadioButton rb = AddRadio(g2, sp.Label, sp.Key, sp.Key == curUnlabeled, ctrlX + i * 204, CARD_BODY_Y, 198, 26);
                _alignUnlabeledRadios.Add(rb);
            }

            AddLabel(g2, "自动编号颜色", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _alignAutoColorCombo = AddColorComboWithSwatch(
                g2, SettingsSchema.ALIGN_AUTO_LABEL_COLORS,
                SettingsSchema.NormalizeAlignAutoLabelColorLabel(GetStr("align_auto_label_color", "")),
                ctrlX, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);

            AddLabel(g2, "编号规则前缀", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, GRID_ROW_H, null);
            _alignAutoPrefixBox = AddTextBox(
                g2, GetStr("align_auto_label_prefix", SettingsSchema.ALIGN_AUTO_LABEL_DEFAULT_PREFIX),
                ctrlX, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_NUM_W);
            Label prefixHint = AddLabel(g2, "如 BH -> BH1、BH2（仅写入对齐图层）", ctrlX + GRID_NUM_W + 10, CARD_BODY_Y + GRID_ROW_STEP * 2, 290, GRID_ROW_H, "muted");

            SurfaceCard g3 = CreateGroupPanel(host, "三、数量后缀自动复制", 4, 376, w, CARD_BODY_Y + GRID_ROW_STEP + GRID_ROW_H + CARD_BOTTOM_PAD);
            _alignExpandQtyCheck = AddCheckBox(
                g3, "按编号末尾自动复制（如 4-4GE、A1-3个，默认关闭）",
                GetBool("align_expand_quantity", false),
                GRID_PAD_X, CARD_BODY_Y, Math.Max(300, w - 36), 26);
            AddLabel(g3, "数量后缀单位", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _alignQtyUnitsBox = AddTextBox(
                g3, GetStr("align_quantity_units", SettingsSchema.ALIGN_QUANTITY_DEFAULT_UNITS),
                ctrlX, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);
            Label unitsHint = AddLabel(g3, "如 GE,个,件,套", ctrlX + GRID_STD_W + 10, CARD_BODY_Y + GRID_ROW_STEP, 140, GRID_ROW_H, "muted");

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
                    layerY = CARD_BODY_Y + GRID_ROW_STEP;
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
                    layerY = CARD_BODY_Y + GRID_ROW_STEP * 2;
                }
                layerLbl.SetBounds(S(GRID_PAD_X), S(layerY), S(glw), S(GRID_ROW_H));
                if (alignLayerHost != null) alignLayerHost.SetBounds(S(gcx), S(layerY), S(GRID_STD_W), S(GRID_ROW_H));
                g1.Height = S(layerY + GRID_ROW_H + CARD_BOTTOM_PAD);

                PositionGroupBelow(g2, g1.Bottom, CARD_GAP_Y);
                int rAvail = (cw - GRID_PAD_X - gcx) / Math.Max(1, _alignUnlabeledRadios.Count);
                for (int i = 0; i < _alignUnlabeledRadios.Count; i++)
                {
                    int rw = Math.Max(170, Math.Min(210, rAvail - 6));
                    _alignUnlabeledRadios[i].SetBounds(S(gcx + i * (rw + 6)), S(CARD_BODY_Y), S(rw), S(26));
                }
                int phAvail = cw - GRID_PAD_X - L(prefixHint.Left);
                prefixHint.Visible = (phAvail >= 160);
                if (prefixHint.Visible) prefixHint.Width = S(Math.Min(300, phAvail));

                PositionGroupBelow(g3, g2.Bottom, CARD_GAP_Y);
                _alignExpandQtyCheck.Width = S(Math.Max(260, innerW));
                int uhAvail = cw - GRID_PAD_X - L(unitsHint.Left);
                unitsHint.Visible = (uhAvail >= 110);
                if (unitsHint.Visible) unitsHint.Width = S(Math.Min(160, uhAvail));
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
    }
}
