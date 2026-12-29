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
        private float _dpiScale = 1.0f;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private int L(int physicalPx) { return _dpiScale > 0.0f ? (int)Math.Ceiling(physicalPx / _dpiScale) : physicalPx; }

        // Page 0: General
        private ComboBox _pickHlModeCombo;
        private ComboBox _pickHlColorCombo;
        private Button _fontStdBtn;
        private Button _fontLargeBtn;
        private Button _fontXLargeBtn;
        private Button _themeLightBtn;
        private Button _themeDarkBtn;

        // Page 1: Task 1 BH
        private ComboBox _bhScopeCombo;
        private ComboBox _bhColorCombo;

        // Page 2: Task 2 Inset
        private RadioButton _insetScopeRadio;
        private TextBox _insetDistBox;
        private ComboBox _insetColorCombo;
        private TextBox _insetLayerBox;

        // Page 3: Task 3 Cut
        private TextBox _cutOverBox;
        private TextBox _cutLayerBox;

        // Page 4: Task 4 Align
        private readonly Dictionary<string, TextBox> _alignParamBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private TextBox _alignLayerBox;
        private readonly List<RadioButton> _alignUnlabeledRadios = new List<RadioButton>();
        private ComboBox _alignAutoColorCombo;
        private TextBox _alignAutoPrefixBox;
        private CheckBox _alignExpandQtyCheck;
        private TextBox _alignQtyUnitsBox;

        // ==================== Page 0: 1 通用设置 ====================
        private void BuildPageGeneral(Panel host)
        {
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "1 通用设置",
                "选图反馈、界面字号与主题对全部任务统一生效。",
                4);

            Panel g1 = CreateGroupPanel(host, "1.1 选图反馈与临时变色", 4, 66, w, 108);
            AddLabel(g1, "选图反馈", 14, 40, 100, 24, null);
            List<string> hlModes = new List<string>();
            for (int i = 0; i < SettingsSchema.PICK_HIGHLIGHT_MODES.Length; i++)
            {
                hlModes.Add(SettingsSchema.PICK_HIGHLIGHT_MODES[i].Label);
            }
            _pickHlModeCombo = AddCombo(
                g1, hlModes,
                SettingsSchema.PickHighlightModeLabel(GetStr("pick_highlight_mode", SettingsSchema.PICK_HIGHLIGHT_DEFAULT_MODE)),
                120, 40, 210, true);
            _pickHlModeCombo.SelectedIndexChanged += delegate { SyncPickHighlightColorEnabled(); };

            AddLabel(g1, "临时变色", 14, 72, 100, 24, null);
            _pickHlColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.PICK_HIGHLIGHT_COLORS,
                SettingsSchema.NormalizePickHighlightColorLabel(GetStr("pick_highlight_color", "")),
                120, 72, 210);
            SyncPickHighlightColorEnabled();

            Panel g2 = CreateGroupPanel(host, "1.2 界面字号（轮廓切割与精雕联动）", 4, 184, w, 82);
            AddLabel(g2, "字号档位", 14, 42, 100, 26, null);
            _fontStdBtn = AddPresetButton(g2, "标准", 120, 42, MeasurePresetButtonWidth("标准", 68), 28, delegate
            {
                SetFontScaleOption(ThemePalette.FONT_SCALE_STANDARD);
            });
            _fontLargeBtn = AddPresetButton(g2, "舒适大字", L(_fontStdBtn.Right) + 6, 42, MeasurePresetButtonWidth("舒适大字", 82), 28, delegate
            {
                SetFontScaleOption(ThemePalette.FONT_SCALE_LARGE);
            });
            _fontXLargeBtn = AddPresetButton(g2, "超大护眼", L(_fontLargeBtn.Right) + 6, 42, MeasurePresetButtonWidth("超大护眼", 82), 28, delegate
            {
                SetFontScaleOption(ThemePalette.FONT_SCALE_XLARGE);
            });
            AddLabel(g2, "即时生效", L(_fontXLargeBtn.Right) + 8, 42, 72, 26, "muted");

            Panel g3 = CreateGroupPanel(host, "1.3 界面主题（全程序统一浅色 / 深色）", 4, 276, w, 82);
            AddLabel(g3, "外观主题", 14, 42, 100, 26, null);
            _themeLightBtn = AddPresetButton(g3, "浅色工程", 120, 42, MeasurePresetButtonWidth("浅色工程", 90), 28, delegate
            {
                SetThemeOption(ThemePalette.MODE_LIGHT);
            });
            _themeDarkBtn = AddPresetButton(g3, "深色护眼", L(_themeLightBtn.Right) + 8, 42, MeasurePresetButtonWidth("深色护眼", 90), 28, delegate
            {
                SetThemeOption(ThemePalette.MODE_DARK);
            });
            AddLabel(g3, "即时生效", L(_themeDarkBtn.Right) + 12, 42, 100, 26, "muted");

            SyncGeneralSegButtons();

            CreateNoteBanner(
                host,
                "选图反馈默认使用 AutoCAD 原生虚线高亮，保留对象原色零撞色；如切换为“虚线 + 临时变色”，结束或按 Esc 后自动还原。主题与字号统一收口于本页，立即对轮廓切割、精雕与设置窗口生效。",
                false, 370, 58);
        }

        private void SyncPickHighlightColorEnabled()
        {
            if (_pickHlModeCombo == null || _pickHlColorCombo == null) return;
            string key = SettingsSchema.NormalizePickHighlightMode(_pickHlModeCombo.Text);
            _pickHlColorCombo.Enabled = (key == SettingsSchema.PICK_HIGHLIGHT_MODE_DASH_COLOR);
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

        private static void StyleSegButton(Button btn, ThemePalette pal)
        {
            if (btn == null || btn.IsDisposed || pal == null) return;
            if ((btn.Tag as string) == "active_seg_btn")
            {
                btn.BackColor = pal.Accent;
                btn.ForeColor = pal.BadgeOnAccentFg;
                btn.FlatAppearance.BorderColor = pal.Accent;
            }
            else
            {
                btn.BackColor = pal.AccentSoft;
                btn.ForeColor = pal.InfoFg;
                btn.FlatAppearance.BorderColor = pal.InfoBorder;
            }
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
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.1 闭合多段线（任务 1）",
                "先点选基准图形确定颜色（回车/空格确认），再手动框选处理区域（只处理框选区域），每步选图均须回车/空格确认执行（模糊距离 8 mm）。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、合并范围与颜色", 4, 66, w, 110);
            AddLabel(g1, "处理范围", 14, 40, 100, 24, null);
            _bhScopeCombo = AddCombo(
                g1,
                new string[] { SettingsSchema.BH_SCOPE_COLOR_LABEL },
                SettingsSchema.BH_SCOPE_COLOR_LABEL,
                120, 40, 260, true);

            AddLabel(g1, "闭合后颜色", 14, 72, 100, 24, null);
            _bhColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.BH_COLORS,
                GetStr("bh_closed_color", SettingsSchema.BH_LABEL_BY_COLOR[SettingsSchema.BH_DEFAULT_COLOR]),
                120, 72, 220);

            CreateNoteBanner(
                host,
                "闭合后默认改为绿色（ACI 3）以便核对，也可选“保持原色”；自动执行保凸度多段线清洗、Z 轴归零、样条/椭圆转换与多阶段 PEDIT 合并。",
                true, 188, 52);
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
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.2 图形内缩（任务 2）",
                "先点选基准图形取颜色（回车/空格确认），再手动框选处理范围（仅内缩范围内同色闭合图形，细笔画自动预跳过）。",
                4);

            Panel g0 = CreateGroupPanel(host, "一、内缩范围", 4, 66, w, 74);
            AddLabel(g0, "处理范围", 14, 38, 100, 24, null);
            _insetScopeRadio = AddRadio(
                g0, SettingsSchema.INSET_SCOPES[0].Label, SettingsSchema.INSET_SCOPE_SELECTED,
                true, 120, 38, Math.Max(220, w - 140), 24);

            Panel g1 = CreateGroupPanel(host, "二、内缩尺寸（mm）", 4, 150, w, 108);
            AddLabel(g1, "内缩量", 14, 40, 100, 24, null);
            _insetDistBox = AddTextBox(g1, GetStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM), 120, 40, 110);
            AddLabel(g1, "mm（> 0）", 236, 40, 110, 24, "muted");

            AddLabel(g1, "常用值：", 14, 72, 100, 24, "muted");
            string[] presets = new string[] { "2.0", "2.5", "3.0", "3.5", "4.0" };
            int px = 120;
            for (int i = 0; i < presets.Length; i++)
            {
                string v = presets[i];
                int bw = MeasurePresetButtonWidth(v, 54);
                AddPresetButton(g1, v, px, 72, bw, 25, delegate
                {
                    _insetDistBox.Text = v;
                });
                px += bw + 6;
            }

            Panel g2 = CreateGroupPanel(host, "三、输出样式与图层", 4, 268, w, 108);
            AddLabel(g2, "内缩后颜色", 14, 40, 100, 24, null);
            _insetColorCombo = AddColorComboWithSwatch(
                g2, SettingsSchema.DIMENSION_COLORS,
                GetStr("inset_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.INSET_DEFAULT_COLOR]),
                120, 40, 210);

            AddLabel(g2, "输出图层名", 14, 72, 100, 24, null);
            _insetLayerBox = AddTextBox(g2, GetStr("inset_layer", SettingsSchema.INSET_DEFAULT_LAYER), 120, 72, 210);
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
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.3 手动选图切割（任务 3）",
                "先点选颜色基准，再点选参考切割线，最后手动框选目标区域（只处理框选区域），每步选图均须回车/空格确认执行。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、切割留量与输出图层", 4, 66, w, 144);
            AddLabel(g1, "切割留量", 14, 40, 100, 24, null);
            _cutOverBox = AddTextBox(g1, GetStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM), 120, 40, 110);
            AddLabel(g1, "mm（支持正数 / 负数 / 小数 / 0）", 236, 40, 240, 24, "muted");

            AddLabel(g1, "常用留量：", 14, 72, 100, 24, "muted");
            string[] presets = new string[] { "0", "1.5", "3", "5" };
            int cx = 120;
            for (int i = 0; i < presets.Length; i++)
            {
                string v = presets[i];
                string cap = v + " mm";
                int bw = MeasurePresetButtonWidth(cap, 68);
                AddPresetButton(g1, cap, cx, 72, bw, 25, delegate
                {
                    _cutOverBox.Text = v;
                });
                cx += bw + 6;
            }

            AddLabel(g1, "输出图层名", 14, 106, 100, 24, null);
            _cutLayerBox = AddTextBox(g1, GetStr("cut_layer", SettingsSchema.CUT_DEFAULT_LAYER), 120, 106, 220);

            CreateNoteBanner(
                host,
                "整次多块切割包在 Undo 组内支持 Ctrl+Z 一步撤销；支持弧线 ARC 切割与多连通平面图重构，不自动保存图纸。",
                false, 222, 48);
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
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.4 水平对齐（任务 4）",
                "先点选颜色基准与参考编号，再手动框选目标区域（只处理框选区域），输出白色水平对齐副本（自动补号仅写入对齐图层）。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、位置偏移与输出图层", 4, 66, w, 134);
            _alignParamBoxes.Clear();
            for (int i = 0; i < SettingsSchema.ALIGN_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.ALIGN_PARAMS[i];
                int col = i % 2;
                int row = i / 2;
                int bx = col == 0 ? 14 : Math.Max(272, w / 2 + 4);
                int by = 38 + row * 30;
                AddLabel(g1, sp.Label, bx, by, 128, 24, null);
                TextBox tb = AddTextBox(g1, GetStr(sp.Key, sp.DefaultValue), bx + 130, by, 76);
                AddLabel(g1, "mm", bx + 210, by, 40, 24, "muted");
                _alignParamBoxes[sp.Key] = tb;
            }
            AddLabel(g1, "输出图层名", 14, 100, 128, 24, null);
            _alignLayerBox = AddTextBox(g1, GetStr("align_layer", SettingsSchema.ALIGN_DEFAULT_LAYER), 144, 100, 180);

            Panel g2 = CreateGroupPanel(host, "二、无编号自动补号", 4, 210, w, 138);
            AddLabel(g2, "无编号模式", 14, 38, 104, 24, null);
            string curUnlabeled = SettingsSchema.NormalizeAlignUnlabeledMode(
                GetStr("align_unlabeled_mode", SettingsSchema.ALIGN_UNLABELED_MODE_AUTO));
            _alignUnlabeledRadios.Clear();
            for (int i = 0; i < SettingsSchema.ALIGN_UNLABELED_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.ALIGN_UNLABELED_MODES[i];
                RadioButton rb = AddRadio(g2, sp.Label, sp.Key, sp.Key == curUnlabeled, 124 + i * 192, 38, 188, 24);
                _alignUnlabeledRadios.Add(rb);
            }

            AddLabel(g2, "自动编号颜色", 14, 70, 104, 24, null);
            _alignAutoColorCombo = AddColorComboWithSwatch(
                g2, SettingsSchema.ALIGN_AUTO_LABEL_COLORS,
                SettingsSchema.NormalizeAlignAutoLabelColorLabel(GetStr("align_auto_label_color", "")),
                124, 70, 196);

            AddLabel(g2, "编号规则前缀", 14, 102, 104, 24, null);
            _alignAutoPrefixBox = AddTextBox(
                g2, GetStr("align_auto_label_prefix", SettingsSchema.ALIGN_AUTO_LABEL_DEFAULT_PREFIX),
                124, 102, 110);
            AddLabel(g2, "如 BH -> BH1、BH2", 242, 102, 180, 24, "muted");

            Panel g3 = CreateGroupPanel(host, "三、数量后缀自动复制", 4, 358, w, 104);
            _alignExpandQtyCheck = AddCheckBox(
                g3, "按编号末尾自动复制（如 4-4GE、A1-3个，默认关闭）",
                GetBool("align_expand_quantity", false),
                14, 38, Math.Max(300, w - 30), 24);
            AddLabel(g3, "数量后缀单位", 14, 68, 104, 24, null);
            _alignQtyUnitsBox = AddTextBox(
                g3, GetStr("align_quantity_units", SettingsSchema.ALIGN_QUANTITY_DEFAULT_UNITS),
                124, 68, 160);
            AddLabel(g3, "如 GE,个,件,套", 292, 68, 150, 24, "muted");

            CreateNoteBanner(
                host,
                "支持单行/多行文字与块属性编号（如 A1、C6-7、BH1、1#），自动补号仅写入水平对齐输出图层，不写回源图层。",
                false, 472, 46);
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

        // ---- Shared section & control helpers for partial files ----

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
            _autosaveLabel.Width = Math.Max(S(180), sz.Width + S(18));
        }

        private int MeasurePresetButtonWidth(string text, int minWidth)
        {
            Font f = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            Size sz = TextRenderer.MeasureText(text ?? "", f);
            int logicalMeasured = (int)Math.Ceiling((sz.Width + S(20)) / _dpiScale);
            return Math.Max(minWidth, logicalMeasured);
        }

        private void LayoutPageControls(Panel host)
        {
            if (host == null || host.IsDisposed || host.Controls.Count == 0) return;
            if (host.ClientSize.Width < S(200)) return;
            int availW = Math.Max(S(420), host.ClientSize.Width - S(24));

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
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        Control child = sec.Controls[j];
                        string cTag = child.Tag as string;
                        if (cTag == "title")
                        {
                            child.Width = Math.Max(S(120), availW - S(14));
                        }
                        else if (cTag == "muted")
                        {
                            int dw = Math.Max(S(120), availW - S(14));
                            child.Width = dw;
                            Size ds = TextRenderer.MeasureText(
                                child.Text ?? "", child.Font,
                                new Size(dw, int.MaxValue),
                                TextFormatFlags.WordBreak);
                            child.Height = Math.Max(S(22), ds.Height + S(4));
                            sec.Height = Math.Max(S(54), child.Top + child.Height + S(4));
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
                            child.Width = Math.Max(S(120), availW - S(30));
                        }
                        else if (cTag == "divider")
                        {
                            child.Width = Math.Max(S(120), availW - S(20));
                        }
                        else if (cTag == "note_info" || cTag == "note_warn")
                        {
                            int nw = Math.Max(S(240), availW - S(28));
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
        }

        private void AdjustNoteHeight(Control notePanel, int width)
        {
            for (int i = 0; i < notePanel.Controls.Count; i++)
            {
                Label lbl = notePanel.Controls[i] as Label;
                if (lbl == null) continue;
                int lw = Math.Max(S(100), width - S(3) - lbl.Padding.Horizontal);
                Size ms = TextRenderer.MeasureText(
                    lbl.Text ?? "", lbl.Font,
                    new Size(lw, int.MaxValue),
                    TextFormatFlags.WordBreak);
                int needH = ms.Height + lbl.Padding.Vertical + S(4);
                if (needH > notePanel.Height)
                {
                    notePanel.Height = needH;
                }
            }
        }

        private Panel CreatePageHeader(Control parent, string title, string description, int y)
        {
            int w = S(GetPageContentWidth(parent as Panel));
            Panel p = new Panel();
            p.Tag = "card_header";
            p.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            Panel bar = new Panel();
            bar.Tag = "accent_bar";
            bar.SetBounds(0, S(4), S(3), S(20));

            Label tLbl = new Label();
            tLbl.Text = title;
            tLbl.Tag = "title";
            tLbl.SetBounds(S(10), 0, Math.Max(S(120), w - S(14)), S(24));
            tLbl.Font = ThemePalette.CreateFont("dialog_card_title", 11.0f, FontStyle.Bold, null);

            Label dLbl = new Label();
            dLbl.Text = description;
            dLbl.Tag = "muted";
            int dw = Math.Max(S(120), w - S(14));
            dLbl.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            Size ds = TextRenderer.MeasureText(description ?? "", dLbl.Font, new Size(dw, int.MaxValue), TextFormatFlags.WordBreak);
            int dh = Math.Max(S(22), ds.Height + S(4));
            dLbl.SetBounds(S(10), S(26), dw, dh);

            p.SetBounds(S(4), S(y), w, Math.Max(S(54), S(26) + dh + S(4)));
            p.Controls.Add(bar);
            p.Controls.Add(tLbl);
            p.Controls.Add(dLbl);
            parent.Controls.Add(p);
            return p;
        }

        private Panel CreateGroupPanel(Control parent, string title, int x, int y, int width, int height)
        {
            int pw = S(width);
            Panel outer = new Panel();
            outer.Tag = "group_box";
            outer.SetBounds(S(x), S(y), pw, S(height));
            outer.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            outer.Padding = new Padding(S(12), S(8), S(12), S(8));

            Panel stripe = new Panel();
            stripe.Tag = "accent_bar";
            stripe.SetBounds(S(10), S(10), S(3), S(14));

            Label lbl = new Label();
            lbl.Text = title;
            lbl.Tag = "title";
            lbl.SetBounds(S(18), S(7), Math.Max(S(120), pw - S(30)), S(20));
            lbl.Font = ThemePalette.CreateFont("small", 9.2f, FontStyle.Bold, null);

            Panel div = new Panel();
            div.Tag = "divider";
            div.SetBounds(S(10), S(30), Math.Max(S(120), pw - S(20)), 1);

            outer.Controls.Add(stripe);
            outer.Controls.Add(lbl);
            outer.Controls.Add(div);
            parent.Controls.Add(outer);
            return outer;
        }

        private Panel CreateNoteBanner(Control parent, string text, bool isWarning, int y, int height)
        {
            int w = S(GetPageContentWidth(parent as Panel));
            Panel box = new Panel();
            box.Tag = isWarning ? "note_warn" : "note_info";
            box.SetBounds(S(4), S(y), w, S(height));
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            Panel bar = new Panel();
            bar.Tag = isWarning ? "warn_bar" : "accent_bar";
            bar.Dock = DockStyle.Left;
            bar.Width = S(3);

            Label lbl = new Label();
            lbl.Text = text;
            lbl.Tag = isWarning ? "note_warn_text" : "note_info_text";
            lbl.Dock = DockStyle.Fill;
            lbl.Padding = new Padding(S(10), S(6), S(8), S(6));
            lbl.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);

            box.Controls.Add(lbl);
            box.Controls.Add(bar);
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
            lbl.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            parent.Controls.Add(lbl);
            return lbl;
        }

        private TextBox AddTextBox(Control parent, string text, int x, int y, int w)
        {
            TextBox tb = new TextBox();
            tb.Text = text ?? "";
            tb.SetBounds(S(x), S(y), S(w), S(24));
            tb.Font = ThemePalette.CreateFont("small", 9.2f, FontStyle.Regular, null);
            tb.TextChanged += delegate { ScheduleAutoSave(false); };
            parent.Controls.Add(tb);
            return tb;
        }

        private ComboBox AddCombo(Control parent, IList items, string selected, int x, int y, int w, bool readOnly)
        {
            ComboBox cb = new ComboBox();
            cb.DropDownStyle = readOnly ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
            cb.SetBounds(S(x), S(y), S(w), S(24));
            cb.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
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

        private ComboBox AddColorComboWithSwatch(Control parent, StringIntPair[] pairs, string selected, int x, int y, int w)
        {
            List<string> labels = new List<string>(pairs.Length);
            for (int i = 0; i < pairs.Length; i++) labels.Add(pairs[i].Label);
            ComboBox cb = AddCombo(parent, labels, selected, x, y, w, true);

            Panel swatch = new Panel();
            swatch.Tag = "aci_swatch";
            swatch.SetBounds(S(x + w + 8), S(y + 1), S(28), S(22));
            swatch.BorderStyle = BorderStyle.FixedSingle;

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

        private CheckBox AddCheckBox(Control parent, string text, bool isChecked, int x, int y, int w, int h)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Checked = isChecked;
            cb.SetBounds(S(x), S(y), S(w), S(h));
            cb.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            cb.CheckedChanged += delegate { ScheduleAutoSave(true); };
            parent.Controls.Add(cb);
            return cb;
        }

        private RadioButton AddRadio(Control parent, string text, string tagKey, bool isChecked, int x, int y, int w, int h)
        {
            RadioButton rb = new RadioButton();
            rb.Text = text;
            rb.Tag = tagKey;
            rb.Checked = isChecked;
            rb.SetBounds(S(x), S(y), S(w), S(h));
            rb.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            rb.CheckedChanged += delegate { if (rb.Checked) ScheduleAutoSave(true); };
            parent.Controls.Add(rb);
            return rb;
        }

        private Button AddPresetButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Tag = "preset_btn";
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.Cursor = Cursors.Hand;
            btn.SetBounds(S(x), S(y), S(w), S(h));
            btn.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            if (onClick != null) btn.Click += onClick;
            parent.Controls.Add(btn);
            return btn;
        }

        private Button MakeActionButton(string text, bool primary, int width)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Width = S(width);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = primary ? 0 : 1;
            btn.Cursor = Cursors.Hand;
            btn.Font = ThemePalette.CreateFont("small", 9.0f, primary ? FontStyle.Bold : FontStyle.Regular, null);
            return btn;
        }

        private void StyleActionButton(Button btn, bool primary)
        {
            if (btn == null) return;
            if (primary)
            {
                btn.BackColor = _pal.Accent;
                btn.ForeColor = _pal.BadgeOnAccentFg;
                btn.FlatAppearance.BorderColor = _pal.Accent;
            }
            else
            {
                btn.BackColor = _pal.SurfaceAlt;
                btn.ForeColor = _pal.TextSecondary;
                btn.FlatAppearance.BorderColor = _pal.CardBorder;
            }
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
            b.Swatch.BackColor = bg;
            b.SwatchText.BackColor = bg;
            b.SwatchText.ForeColor = lum > 150.0 ? Color.FromArgb(31, 41, 55) : Color.White;
            b.SwatchText.Text = txt;
        }

        private void ApplyThemeToContainer(Control root, ThemePalette pal)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "aci_swatch" || tag == "aci_swatch_text")
                {
                    continue;
                }
                if (tag == "group_box")
                {
                    c.BackColor = pal.Bg;
                }
                else if (tag == "card_header")
                {
                    c.BackColor = pal.CardBg;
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
                else if (tag == "note_warn")
                {
                    c.BackColor = pal.WarningSoft;
                }
                else if (tag == "note_info")
                {
                    c.BackColor = pal.InfoSoft;
                }
                else if (tag == "note_warn_text")
                {
                    c.BackColor = pal.WarningSoft;
                    c.ForeColor = pal.Text;
                }
                else if (tag == "note_info_text")
                {
                    c.BackColor = pal.InfoSoft;
                    c.ForeColor = pal.Text;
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
                else if (tag == "preset_btn")
                {
                    Button btn = (Button)c;
                    btn.BackColor = pal.AccentSoft;
                    btn.ForeColor = pal.InfoFg;
                    btn.FlatAppearance.BorderColor = pal.InfoBorder;
                }
                else if (tag == "active_seg_btn")
                {
                    Button btn = (Button)c;
                    btn.BackColor = pal.Accent;
                    btn.ForeColor = pal.BadgeOnAccentFg;
                    btn.FlatAppearance.BorderColor = pal.Accent;
                }
                else if (c is TextBox || c is ComboBox || c is ListBox)
                {
                    c.BackColor = pal.InputBg;
                    c.ForeColor = pal.InputFg;
                }
                else if (c is CheckBox || c is RadioButton)
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.Text;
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
