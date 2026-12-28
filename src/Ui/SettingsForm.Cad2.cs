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
        // Page 5: Task 5 Layout
        private ComboBox _layoutMaterialCombo;
        private ComboBox _layoutQuantityCombo;
        private ComboBox _layoutCustomerCombo;
        private Label _layoutMetaCountLabel;
        private readonly Dictionary<string, TextBox> _layoutParamBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private readonly List<RadioButton> _layoutPackRadios = new List<RadioButton>();
        private TextBox _layoutPianFeaturesBox;
        private TextBox _layoutLayerBox;
        private TextBox _frameLayerBox;

        // Page 6: Task 6 Dimension
        private ComboBox _dimColorCombo;
        private TextBox _dimHeightBox;
        private ComboBox _dimDecimalsCombo;
        private TextBox _dimOffsetBox;
        private readonly List<RadioButton> _dimModeRadios = new List<RadioButton>();
        private TextBox _dimLayerBox;

        // Page 7: Task 7 Overlap
        private CheckBox _overlapConfirmCheck;

        // Page 8: Task 8 Clean Impurity
        private TextBox _cleanLayerBox;
        private ComboBox _cleanColorCombo;
        private CheckBox _cleanPromptDeleteCheck;
        private TextBox _cleanHotkeyBox;
        private Button _cleanHotkeyCaptureBtn;
        private Button _cleanHotkeyDisableBtn;
        private Label _cleanHotkeyStatusLbl;
        private string _cleanHotkeyStatusText = "● 未初始化";
        private string _cleanHotkeyStatusLevel = "muted";
        private bool _capturingCleanHotkey = false;

        // ==================== Page 5: 2.5 排版对齐 ====================
        private void BuildPageLayout(Panel host)
        {
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.5 排版对齐（任务 5）",
                "直接手动框选本次要排版的图形区域（只排框选对象），回车/空格确认执行；编号放在图形内部下方，板框下方居中显示材质/数量/客户。",
                4);

            // Group 1: Meta presets
            Panel g0 = CreateGroupPanel(host, "一、板下显示参数词库（材质 / 数量 / 客户）", 4, 66, w, 162);
            int addBtnW = MeasurePresetButtonWidth("+ 添加", 68);
            int delBtnW = MeasurePresetButtonWidth("- 删除", 68);
            AddLabel(g0, "材质", 14, 40, 56, 24, null);
            _layoutMaterialCombo = AddCombo(g0, null, "", 72, 40, 180, false);
            AddPresetButton(g0, "+ 添加", 260, 40, addBtnW, 25, delegate { AddLayoutMetaItem("material"); });
            AddPresetButton(g0, "- 删除", 260 + addBtnW + 6, 40, delBtnW, 25, delegate { DeleteLayoutMetaItem("material"); });

            AddLabel(g0, "数量", 14, 70, 56, 24, null);
            _layoutQuantityCombo = AddCombo(g0, null, "", 72, 70, 180, false);
            AddPresetButton(g0, "+ 添加", 260, 70, addBtnW, 25, delegate { AddLayoutMetaItem("quantity"); });
            AddPresetButton(g0, "- 删除", 260 + addBtnW + 6, 70, delBtnW, 25, delegate { DeleteLayoutMetaItem("quantity"); });

            AddLabel(g0, "客户", 14, 100, 56, 24, null);
            _layoutCustomerCombo = AddCombo(g0, null, "", 72, 100, 180, false);
            AddPresetButton(g0, "+ 添加", 260, 100, addBtnW, 25, delegate { AddLayoutMetaItem("customer"); });
            AddPresetButton(g0, "- 删除", 260 + addBtnW + 6, 100, delBtnW, 25, delegate { DeleteLayoutMetaItem("customer"); });

            int resetMetaW = MeasurePresetButtonWidth("恢复默认词库", 114);
            AddPresetButton(g0, "恢复默认词库", 14, 130, resetMetaW, 25, delegate { RestoreLayoutMetaDefaults(); });
            _layoutMetaCountLabel = AddLabel(g0, "", 14 + resetMetaW + 12, 130, Math.Max(180, w - resetMetaW - 44), 24, "muted");
            RefreshLayoutMetaCombos();

            // Group 2: Board dimensions & margins
            string[,] boardPresets = new string[,]
            {
                { "1220", "2400" }, { "1220", "1830" }, { "1220", "2440" },
                { "1500", "3000" }, { "2000", "3000" },
            };
            int presetStartX = 92;
            int px = presetStartX;
            int py = 38;
            int presetRows = 1;
            int[] presetXs = new int[5];
            int[] presetYs = new int[5];
            int[] presetWs = new int[5];
            for (int i = 0; i < 5; i++)
            {
                string cap = boardPresets[i, 0] + "×" + boardPresets[i, 1];
                int bw = MeasurePresetButtonWidth(cap, 92);
                if (i > 0 && px + bw > w - 14)
                {
                    px = presetStartX;
                    py += 30;
                    presetRows++;
                }
                presetXs[i] = px;
                presetYs[i] = py;
                presetWs[i] = bw;
                px += bw + 6;
            }
            int extraPresetH = (presetRows - 1) * 30;
            int g1Height = 252 + extraPresetH;
            Panel g1 = CreateGroupPanel(host, "二、板材尺寸与边距间距（mm）", 4, 238, w, g1Height);
            AddLabel(g1, "常用板材：", 14, 38, 76, 25, "muted");
            for (int i = 0; i < 5; i++)
            {
                string bwText = boardPresets[i, 0];
                string bhText = boardPresets[i, 1];
                AddPresetButton(g1, bwText + "×" + bhText, presetXs[i], presetYs[i], presetWs[i], 25, delegate
                {
                    SetLayoutParamText("board_w", bwText);
                    SetLayoutParamText("board_h", bhText);
                });
            }

            _layoutParamBoxes.Clear();
            int paramTop = 72 + extraPresetH;
            for (int i = 0; i < SettingsSchema.LAYOUT_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.LAYOUT_PARAMS[i];
                int col = i % 2;
                int row = i / 2;
                int bx = col == 0 ? 14 : Math.Max(238, w / 2 + 4);
                int by = paramTop + row * 28;
                AddLabel(g1, sp.Label, bx, by, 86, 23, null);
                TextBox tb = AddTextBox(g1, GetStr(sp.Key, sp.DefaultValue), bx + 88, by, 84);
                AddLabel(g1, "mm", bx + 176, by, 40, 23, "muted");
                _layoutParamBoxes[sp.Key] = tb;
            }

            // Group 3: 3 strategies, copy features & layers
            int g2Top = 238 + g1Height + 10;
            Panel g2 = CreateGroupPanel(host, "三、排版策略、复制特征与输出图层", 4, g2Top, w, 286);
            AddLabel(g2, "排版策略", 14, 38, 86, 22, null);
            string curPackMode = SettingsSchema.NormalizeLayoutPackMode(
                GetStr("layout_pack_mode", SettingsSchema.LAYOUT_PACK_MODE_DEFAULT));
            _layoutPackRadios.Clear();
            for (int i = 0; i < SettingsSchema.LAYOUT_PACK_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.LAYOUT_PACK_MODES[i];
                RadioButton rb = AddRadio(
                    g2, sp.Label, sp.Key, sp.Key == curPackMode,
                    104, 38 + i * 24, Math.Max(280, w - 120), 22);
                _layoutPackRadios.Add(rb);
            }

            AddLabel(g2, "复制特征", 14, 118, 86, 24, null);
            _layoutPianFeaturesBox = AddTextBox(
                g2, GetStr("layout_pian_features", SettingsSchema.LAYOUT_PIAN_DEFAULT_FEATURES),
                104, 118, 130);
            AddLabel(g2, "默认 P  ·  留空 = 关闭复制识别", 242, 118, 220, 24, "muted");

            string helpText =
                "标签末尾写成 -数字+特征（如 A1-4P 表示生成 4 份，A1-1FZ 表示单份独立图框，大小写不敏感）。\r\n" +
                "多个特征用 , ， ; ； 空格 / | 分隔；留空关闭识别，填回 P 恢复。带复制特征图形独立开框，100% 重合复制框自动合并显示重复套数。";
            Panel helpBox = CreateNoteBanner(g2, helpText, false, 148, 48);
            helpBox.Left = S(14);
            helpBox.Width = Math.Max(S(240), S(w - 28));
            AdjustNoteHeight(helpBox, helpBox.Width);

            int layerRowY = Math.Max(224, L(helpBox.Bottom) + 8);
            int g2H = Math.Max(286, layerRowY + 38);
            g2.Height = S(g2H);

            AddLabel(g2, "图形输出图层", 14, layerRowY, 96, 24, null);
            _layoutLayerBox = AddTextBox(g2, GetStr("layout_layer", SettingsSchema.LAYOUT_DEFAULT_LAYER), 114, layerRowY, 150);
            AddLabel(g2, "板框输出图层", 280, layerRowY, 96, 24, null);
            _frameLayerBox = AddTextBox(g2, GetStr("frame_layer", SettingsSchema.FRAME_DEFAULT_LAYER), 380, layerRowY, Math.Max(100, w - 398));

            CreateNoteBanner(
                host,
                "板下参数按“材质 -> 数量 -> 客户”白色居中显示（留空项不绘制）；全部 3 种策略严格遵循仅排框选图形原则，默认零漏件。",
                false, g2Top + g2H + 10, 46);
        }

        private void SetLayoutParamText(string key, string val)
        {
            TextBox tb;
            if (_layoutParamBoxes.TryGetValue(key, out tb))
            {
                tb.Text = val;
            }
        }

        private void GetMetaListKeys(string kind, out string listKey, out string valKey, out ComboBox combo, out string[] fallback)
        {
            if (kind == "material")
            {
                listKey = "layout_materials_list";
                valKey = "layout_material";
                combo = _layoutMaterialCombo;
                fallback = SettingsSchema.LAYOUT_DEFAULT_MATERIALS;
            }
            else if (kind == "quantity")
            {
                listKey = "layout_quantities_list";
                valKey = "layout_quantity";
                combo = _layoutQuantityCombo;
                fallback = SettingsSchema.LAYOUT_DEFAULT_QUANTITIES;
            }
            else
            {
                listKey = "layout_customers_list";
                valKey = "layout_customer";
                combo = _layoutCustomerCombo;
                fallback = SettingsSchema.LAYOUT_DEFAULT_CUSTOMERS;
            }
        }

        private List<string> ReadWorkingMetaList(string listKey, string[] fallback)
        {
            object raw;
            IList il = null;
            if (_workingSettings.TryGetValue(listKey, out raw))
            {
                il = raw as IList;
            }
            return SettingsSchema.NormalizeLayoutMetaList(il, fallback);
        }

        private void RefreshLayoutMetaCombos()
        {
            if (_layoutMaterialCombo == null) return;
            int mCnt = FillMetaCombo("material");
            int qCnt = FillMetaCombo("quantity");
            int cCnt = FillMetaCombo("customer");
            if (_layoutMetaCountLabel != null)
            {
                _layoutMetaCountLabel.Text = "材质 " + mCnt + " · 数量 " + qCnt + " · 客户 " + cCnt;
            }
        }

        private int FillMetaCombo(string kind)
        {
            string listKey;
            string valKey;
            ComboBox combo;
            string[] fallback;
            GetMetaListKeys(kind, out listKey, out valKey, out combo, out fallback);
            List<string> items = ReadWorkingMetaList(listKey, fallback);
            string cur = SettingsSchema.NormalizeLayoutMetaValue(GetStr(valKey, ""));
            combo.Items.Clear();
            combo.Items.Add(SettingsSchema.LAYOUT_META_NONE_LABEL);
            for (int i = 0; i < items.Count; i++) combo.Items.Add(items[i]);
            combo.Text = cur.Length > 0 ? cur : SettingsSchema.LAYOUT_META_NONE_LABEL;
            return items.Count;
        }

        private void AddLayoutMetaItem(string kind)
        {
            string listKey;
            string valKey;
            ComboBox combo;
            string[] fallback;
            GetMetaListKeys(kind, out listKey, out valKey, out combo, out fallback);
            string val = SettingsSchema.NormalizeLayoutMetaValue(combo.Text);
            if (val.Length == 0) return;
            List<string> items = ReadWorkingMetaList(listKey, fallback);
            if (!items.Contains(val))
            {
                items.Insert(0, val);
                _workingSettings[listKey] = items;
            }
            _workingSettings[valKey] = val;
            RefreshLayoutMetaCombos();
            MarkDirty();
        }

        private void DeleteLayoutMetaItem(string kind)
        {
            string listKey;
            string valKey;
            ComboBox combo;
            string[] fallback;
            GetMetaListKeys(kind, out listKey, out valKey, out combo, out fallback);
            string val = SettingsSchema.NormalizeLayoutMetaValue(combo.Text);
            if (val.Length == 0) return;
            List<string> items = ReadWorkingMetaList(listKey, fallback);
            items.Remove(val);
            _workingSettings[listKey] = items;
            _workingSettings[valKey] = "";
            RefreshLayoutMetaCombos();
            MarkDirty();
        }

        private void RestoreLayoutMetaDefaults()
        {
            _workingSettings["layout_materials_list"] = new List<string>(SettingsSchema.LAYOUT_DEFAULT_MATERIALS);
            _workingSettings["layout_quantities_list"] = new List<string>(SettingsSchema.LAYOUT_DEFAULT_QUANTITIES);
            _workingSettings["layout_customers_list"] = new List<string>(SettingsSchema.LAYOUT_DEFAULT_CUSTOMERS);
            RefreshLayoutMetaCombos();
            MarkDirty();
        }

        private void SyncPageLayout()
        {
            RefreshLayoutMetaCombos();
            for (int i = 0; i < SettingsSchema.LAYOUT_PARAMS.Length; i++)
            {
                SettingSpecTriple sp = SettingsSchema.LAYOUT_PARAMS[i];
                SetLayoutParamText(sp.Key, GetStr(sp.Key, sp.DefaultValue));
            }
            string curPack = SettingsSchema.NormalizeLayoutPackMode(
                GetStr("layout_pack_mode", SettingsSchema.LAYOUT_PACK_MODE_DEFAULT));
            for (int i = 0; i < _layoutPackRadios.Count; i++)
            {
                _layoutPackRadios[i].Checked = ((_layoutPackRadios[i].Tag as string) == curPack);
            }
            _layoutPianFeaturesBox.Text = GetStr("layout_pian_features", SettingsSchema.LAYOUT_PIAN_DEFAULT_FEATURES);
            _layoutLayerBox.Text = GetStr("layout_layer", SettingsSchema.LAYOUT_DEFAULT_LAYER);
            _frameLayerBox.Text = GetStr("frame_layer", SettingsSchema.FRAME_DEFAULT_LAYER);
        }

        private void CollectPageLayout(Dictionary<string, object> dst)
        {
            dst["layout_material"] = SettingsSchema.NormalizeLayoutMetaValue(_layoutMaterialCombo.Text);
            dst["layout_quantity"] = SettingsSchema.NormalizeLayoutMetaValue(_layoutQuantityCombo.Text);
            dst["layout_customer"] = SettingsSchema.NormalizeLayoutMetaValue(_layoutCustomerCombo.Text);
            foreach (KeyValuePair<string, TextBox> kv in _layoutParamBoxes)
            {
                dst[kv.Key] = kv.Value.Text.Trim();
            }
            for (int i = 0; i < _layoutPackRadios.Count; i++)
            {
                if (_layoutPackRadios[i].Checked)
                {
                    dst["layout_pack_mode"] = _layoutPackRadios[i].Tag as string;
                    break;
                }
            }
            dst["layout_pian_features"] = SettingsSchema.NormalizeLayoutPianFeatures(_layoutPianFeaturesBox.Text);
            dst["layout_layer"] = _layoutLayerBox.Text.Trim();
            dst["frame_layer"] = _frameLayerBox.Text.Trim();
        }

        // ==================== Page 6: 2.6 标注尺寸 ====================
        private void BuildPageDimension(Panel host)
        {
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.6 一键标注尺寸（任务 6）",
                "先点选颜色基准（分段模式再点选参考切割线），再手动框选处理区域（只处理框选区域），每步选图均须回车/空格确认执行。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、标注样式与精度", 4, 66, w, 198);
            AddLabel(g1, "标注颜色", 14, 40, 96, 24, null);
            _dimColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.DIMENSION_COLORS,
                GetStr("dimension_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.DIMENSION_DEFAULT_COLOR]),
                114, 40, 210);

            AddLabel(g1, "字体高度", 14, 72, 96, 24, null);
            _dimHeightBox = AddTextBox(g1, GetStr("dimension_text_height", SettingsSchema.DIMENSION_DEFAULT_TEXT_HEIGHT), 114, 72, 100);
            AddLabel(g1, "mm", 218, 72, 40, 24, "muted");

            AddLabel(g1, "常用字高：", 14, 102, 96, 24, "muted");
            string[] heights = new string[] { "50", "80", "100", "150", "200" };
            int hx = 114;
            for (int i = 0; i < heights.Length; i++)
            {
                string hv = heights[i];
                int bw = MeasurePresetButtonWidth(hv, 54);
                AddPresetButton(g1, hv, hx, 102, bw, 25, delegate { _dimHeightBox.Text = hv; });
                hx += bw + 6;
            }

            AddLabel(g1, "小数位数", 14, 134, 96, 24, null);
            _dimDecimalsCombo = AddCombo(
                g1, SettingsSchema.DIMENSION_DECIMALS,
                GetStr("dimension_decimals", SettingsSchema.DIMENSION_DEFAULT_DECIMALS),
                114, 134, 90, true);

            AddLabel(g1, "标注距离", 14, 166, 96, 24, null);
            _dimOffsetBox = AddTextBox(g1, GetStr("dimension_offset", SettingsSchema.DIMENSION_DEFAULT_OFFSET_MM), 114, 166, 100);
            AddLabel(g1, "mm（图形边线到尺寸线距离）", 218, 166, 240, 24, "muted");

            Panel g2 = CreateGroupPanel(host, "二、标注方式与输出图层", 4, 274, w, 130);
            AddLabel(g2, "标注方式", 14, 38, 96, 24, null);
            string curMode = SettingsSchema.NormalizeDimensionMode(
                GetStr("dimension_mode", SettingsSchema.DIMENSION_MODE_CUTLINE));
            _dimModeRadios.Clear();
            for (int i = 0; i < SettingsSchema.DIMENSION_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.DIMENSION_MODES[i];
                RadioButton rb = AddRadio(
                    g2, sp.Label, sp.Key, sp.Key == curMode,
                    114, 38 + i * 24, Math.Max(260, w - 130), 22);
                _dimModeRadios.Add(rb);
            }

            AddLabel(g2, "输出图层名", 14, 94, 96, 24, null);
            _dimLayerBox = AddTextBox(g2, GetStr("dimension_layer", SettingsSchema.DIMENSION_DEFAULT_LAYER), 114, 94, 210);
        }

        private void SyncPageDimension()
        {
            string col = GetStr("dimension_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.DIMENSION_DEFAULT_COLOR]);
            if (!SettingsSchema.DIMENSION_COLOR_BY_LABEL.ContainsKey(col))
            {
                col = SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.DIMENSION_DEFAULT_COLOR];
            }
            _dimColorCombo.SelectedItem = col;
            _dimHeightBox.Text = GetStr("dimension_text_height", SettingsSchema.DIMENSION_DEFAULT_TEXT_HEIGHT);
            _dimDecimalsCombo.SelectedItem = GetStr("dimension_decimals", SettingsSchema.DIMENSION_DEFAULT_DECIMALS);
            _dimOffsetBox.Text = GetStr("dimension_offset", SettingsSchema.DIMENSION_DEFAULT_OFFSET_MM);
            string curMode = SettingsSchema.NormalizeDimensionMode(
                GetStr("dimension_mode", SettingsSchema.DIMENSION_MODE_CUTLINE));
            for (int i = 0; i < _dimModeRadios.Count; i++)
            {
                _dimModeRadios[i].Checked = ((_dimModeRadios[i].Tag as string) == curMode);
            }
            _dimLayerBox.Text = GetStr("dimension_layer", SettingsSchema.DIMENSION_DEFAULT_LAYER);
        }

        private void CollectPageDimension(Dictionary<string, object> dst)
        {
            dst["dimension_color"] = _dimColorCombo.Text;
            dst["dimension_text_height"] = _dimHeightBox.Text.Trim();
            dst["dimension_decimals"] = _dimDecimalsCombo.Text;
            dst["dimension_offset"] = _dimOffsetBox.Text.Trim();
            for (int i = 0; i < _dimModeRadios.Count; i++)
            {
                if (_dimModeRadios[i].Checked)
                {
                    dst["dimension_mode"] = _dimModeRadios[i].Tag as string;
                    break;
                }
            }
            dst["dimension_layer"] = _dimLayerBox.Text.Trim();
        }

        // ==================== Page 7: 2.7 删除重叠 ====================
        private void BuildPageOverlap(Panel host)
        {
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.7 删除重叠线/图形（任务 7）",
                "直接手动框选检查区域（只处理框选区域），回车/空格确认执行；按几何轮廓 + 图层 + 显示颜色去重，仅保留 1 个。",
                4);

            Panel gInfo = CreateGroupPanel(host, "一、去重规则与安全边界", 4, 66, w, 136);
            AddLabel(gInfo, "适用对象：", 14, 38, 90, 24, "muted");
            AddLabel(gInfo, "LINE（直线）、CIRCLE（圆）、ARC（圆弧）、LWPOLYLINE（多段线）", 108, 38, Math.Max(320, w - 124), 24, null);
            AddLabel(gInfo, "去重判定：", 14, 68, 90, 24, "muted");
            AddLabel(gInfo, "几何轮廓 + 图层 + 显示颜色完全一致才删重，默认不删被包含的独立轮廓", 108, 68, Math.Max(320, w - 124), 24, null);
            AddLabel(gInfo, "安全保护：", 14, 98, 90, 24, "muted");
            AddLabel(gInfo, "自动跳过关闭、冻结、锁定与杂质隔离层；单 Undo 组支持 Ctrl+Z 撤销", 108, 98, Math.Max(320, w - 124), 24, null);

            Panel gOpt = CreateGroupPanel(host, "二、执行交互设置", 4, 212, w, 78);
            _overlapConfirmCheck = AddCheckBox(
                gOpt,
                "执行前弹出安全确认弹窗（建议开启，关闭后点击任务卡直接进入框选去重）",
                GetBool("overlap_confirm", true),
                14, 40, Math.Max(300, w - 28), 24);

            CreateNoteBanner(
                host,
                "执行后不自动保存图纸；操作包在单个 Undo 组内，可随时 Ctrl+Z 完整回退。",
                true, 300, 44);
        }

        private void SyncPageOverlap()
        {
            _overlapConfirmCheck.Checked = GetBool("overlap_confirm", true);
        }

        private void CollectPageOverlap(Dictionary<string, object> dst)
        {
            dst["overlap_confirm"] = _overlapConfirmCheck.Checked;
        }

        // ==================== Page 8: 2.8 净图隔离 ====================
        private void BuildPageCleanImpurity(Panel host)
        {
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.8 一键净图隔离（任务 8）",
                "先选特征样本（回车确认），再框选区域自动选出匹配图形，左键点击自由增减选，回车保留已选于原图层，杂质变灰置底锁定。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、隔离图层与确认开关", 4, 66, w, 138);
            AddLabel(g1, "隔离图层名", 14, 40, 100, 24, null);
            _cleanLayerBox = AddTextBox(g1, GetStr("clean_layer", SettingsSchema.CLEAN_DEFAULT_LAYER), 120, 40, 210);

            AddLabel(g1, "隔离后颜色", 14, 72, 100, 24, null);
            _cleanColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.CLEAN_COLORS,
                SettingsSchema.NormalizeCleanColorLabel(GetStr("clean_color", "")),
                120, 72, 210);

            _cleanPromptDeleteCheck = AddCheckBox(
                g1, "隔离完成后在 CAD 命令行询问是否删除杂质（默认开启）",
                GetBool("clean_prompt_delete", true),
                14, 104, Math.Max(300, w - 28), 24);

            Panel g2 = CreateGroupPanel(host, "二、全局快捷键与误隔离恢复", 4, 214, w, 138);
            AddLabel(g2, "全局快捷键", 14, 40, 100, 24, null);
            _cleanHotkeyBox = AddTextBox(
                g2,
                SettingsSchema.NormalizeCleanImpurityHotkey(GetStr("clean_impurity_hotkey", SettingsSchema.CLEAN_IMPURITY_DEFAULT_HOTKEY)),
                120, 40, 100);
            _cleanHotkeyBox.KeyDown += OnCleanHotkeyBoxKeyDown;
            int capBtnW = MeasurePresetButtonWidth("录入快捷键", 92);
            _cleanHotkeyCaptureBtn = AddPresetButton(g2, "录入快捷键", 228, 40, capBtnW, 25, delegate
            {
                _capturingCleanHotkey = !_capturingCleanHotkey;
                _cleanHotkeyCaptureBtn.Text = _capturingCleanHotkey ? "请按键..." : "录入快捷键";
                if (_capturingCleanHotkey) _cleanHotkeyBox.Focus();
            });
            int disBtnW = MeasurePresetButtonWidth("停用", 54);
            _cleanHotkeyDisableBtn = AddPresetButton(g2, "停用", L(_cleanHotkeyCaptureBtn.Right) + 6, 40, disBtnW, 25, delegate
            {
                _capturingCleanHotkey = false;
                if (_cleanHotkeyCaptureBtn != null) _cleanHotkeyCaptureBtn.Text = "录入快捷键";
                _cleanHotkeyBox.Text = "";
                ScheduleAutoSave(true);
            });
            AddLabel(g2, "默认 Alt+Q", L(_cleanHotkeyDisableBtn.Right) + 10, 40, 96, 24, "muted");

            _cleanHotkeyStatusLbl = AddLabel(
                g2,
                _cleanHotkeyStatusText,
                120, 69, Math.Max(260, w - 134), 22, "hotkey_status");
            _cleanHotkeyStatusLbl.AutoEllipsis = true;
            ApplyCleanHotkeyStatusVisuals();

            int restoreBtnW = MeasurePresetButtonWidth("手动选择恢复被隔离对象…", 216);
            AddPresetButton(g2, "手动选择恢复被隔离对象…", 14, 98, restoreBtnW, 28, delegate
            {
                EventHandler handler = RestoreImpurityRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            });
            string restoreHint = "存盘重开后也可还原原图层与原颜色";
            Font restoreHintFont = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            int restoreHintX = 14 + restoreBtnW + 10;
            int restoreHintAvail = w - restoreHintX - 14;
            int restoreHintNeed = (int)Math.Ceiling(TextRenderer.MeasureText(restoreHint, restoreHintFont).Width / _dpiScale) + 6;
            int g2H = 138;
            if (restoreHintAvail >= restoreHintNeed)
            {
                AddLabel(g2, restoreHint, restoreHintX, 100, restoreHintAvail, 24, "muted");
            }
            else
            {
                int wrapW = Math.Max(180, w - 28);
                int wrapH = (int)Math.Ceiling(TextRenderer.MeasureText(
                    restoreHint, restoreHintFont, new Size(S(wrapW), int.MaxValue), TextFormatFlags.WordBreak).Height / _dpiScale) + 4;
                int hintY = 132;
                AddLabel(g2, restoreHint, 14, hintY, wrapW, Math.Max(22, wrapH), "muted");
                g2H = Math.Max(138, hintY + Math.Max(22, wrapH) + 10);
            }
            g2.Height = S(g2H);

            CreateNoteBanner(
                host,
                "移入隔离图层（默认“" + SettingsSchema.CLEAN_DEFAULT_LAYER + "”）的杂质改为灰色、置底并锁定，任务 1～8 通过锁定层 + 隔离层名 + XDATA 三重防线自动跳过。",
                true, 214 + g2H + 10, 52);
        }

        private void ApplyCleanHotkeyStatusVisuals()
        {
            if (_cleanHotkeyStatusLbl == null || _cleanHotkeyStatusLbl.IsDisposed) return;
            _cleanHotkeyStatusLbl.Text = string.IsNullOrEmpty(_cleanHotkeyStatusText)
                ? "● 未初始化"
                : _cleanHotkeyStatusText;
            if (_cleanHotkeyStatusLevel == "ok")
            {
                _cleanHotkeyStatusLbl.ForeColor = _pal.Success;
            }
            else if (_cleanHotkeyStatusLevel == "danger")
            {
                _cleanHotkeyStatusLbl.ForeColor = _pal.Danger;
            }
            else
            {
                _cleanHotkeyStatusLbl.ForeColor = _pal.Muted;
            }
        }

        private static string MapCleanHotkeyKeyName(Keys keyCode)
        {
            if (keyCode >= Keys.D0 && keyCode <= Keys.D9)
            {
                return ((int)(keyCode - Keys.D0)).ToString();
            }
            if (keyCode >= Keys.NumPad0 && keyCode <= Keys.NumPad9)
            {
                return ((int)(keyCode - Keys.NumPad0)).ToString();
            }
            if (keyCode >= Keys.F1 && keyCode <= Keys.F12)
            {
                return keyCode.ToString();
            }
            if (keyCode >= Keys.A && keyCode <= Keys.Z)
            {
                return keyCode.ToString();
            }
            switch (keyCode)
            {
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemPipe: return "\\";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.Space: return "Space";
                case Keys.Tab: return "Tab";
                case Keys.Return: return "Enter";
                case Keys.Insert: return "Insert";
                case Keys.Home: return "Home";
                case Keys.End: return "End";
                case Keys.PageUp: return "PageUp";
                case Keys.PageDown: return "PageDown";
                case Keys.Pause: return "Pause";
                case Keys.Scroll: return "ScrollLock";
                case Keys.Add: return "小键盘+";
                case Keys.Subtract: return "小键盘-";
                case Keys.Multiply: return "小键盘*";
                case Keys.Divide: return "小键盘/";
                case Keys.Decimal: return ".";
                default: return keyCode.ToString();
            }
        }

        private void OnCleanHotkeyBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturingCleanHotkey) return;
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.LControlKey || e.KeyCode == Keys.RControlKey ||
                e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.LShiftKey || e.KeyCode == Keys.RShiftKey ||
                e.KeyCode == Keys.Menu || e.KeyCode == Keys.LMenu || e.KeyCode == Keys.RMenu ||
                e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin)
            {
                return;
            }
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode == Keys.Escape)
            {
                _capturingCleanHotkey = false;
                _cleanHotkeyCaptureBtn.Text = "录入快捷键";
                return;
            }
            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
            {
                _cleanHotkeyBox.Text = "";
                _capturingCleanHotkey = false;
                _cleanHotkeyCaptureBtn.Text = "录入快捷键";
                ScheduleAutoSave(true);
                return;
            }
            string keyName = MapCleanHotkeyKeyName(e.KeyCode);
            if (string.IsNullOrEmpty(keyName))
            {
                _capturingCleanHotkey = false;
                _cleanHotkeyCaptureBtn.Text = "录入快捷键";
                return;
            }
            List<string> parts = new List<string>();
            if (e.Control) parts.Add("Ctrl");
            if (e.Alt) parts.Add("Alt");
            if (e.Shift) parts.Add("Shift");
            parts.Add(keyName);
            _cleanHotkeyBox.Text = string.Join("+", parts.ToArray());
            _capturingCleanHotkey = false;
            _cleanHotkeyCaptureBtn.Text = "录入快捷键";
            ScheduleAutoSave(true);
        }

        private void SyncPageCleanImpurity()
        {
            _cleanLayerBox.Text = GetStr("clean_layer", SettingsSchema.CLEAN_DEFAULT_LAYER);
            _cleanColorCombo.SelectedItem = SettingsSchema.NormalizeCleanColorLabel(GetStr("clean_color", ""));
            _cleanPromptDeleteCheck.Checked = GetBool("clean_prompt_delete", true);
            _cleanHotkeyBox.Text = SettingsSchema.NormalizeCleanImpurityHotkey(
                GetStr("clean_impurity_hotkey", SettingsSchema.CLEAN_IMPURITY_DEFAULT_HOTKEY));
            ApplyCleanHotkeyStatusVisuals();
        }

        private void CollectPageCleanImpurity(Dictionary<string, object> dst)
        {
            dst["clean_scope"] = SettingsSchema.CLEAN_SCOPE_REGION;
            dst["clean_layer"] = _cleanLayerBox.Text.Trim();
            dst["clean_color"] = _cleanColorCombo.Text;
            dst["clean_prompt_delete"] = _cleanPromptDeleteCheck.Checked;
            dst["clean_impurity_hotkey"] = SettingsSchema.NormalizeCleanImpurityHotkey(_cleanHotkeyBox.Text);
        }
    }
}
