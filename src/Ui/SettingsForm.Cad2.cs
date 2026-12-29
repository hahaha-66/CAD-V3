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
        private ModernComboBox _layoutMaterialCombo;
        private ModernComboBox _layoutQuantityCombo;
        private ModernComboBox _layoutCustomerCombo;
        private Label _layoutMetaCountLabel;
        private readonly Dictionary<string, TextBox> _layoutParamBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private readonly List<ModernRadioButton> _layoutPackRadios = new List<ModernRadioButton>();
        private TextBox _layoutPianFeaturesBox;
        private TextBox _layoutLayerBox;
        private TextBox _frameLayerBox;

        // Page 6: Task 6 Dimension
        private ModernComboBox _dimColorCombo;
        private TextBox _dimHeightBox;
        private ModernComboBox _dimDecimalsCombo;
        private TextBox _dimOffsetBox;
        private readonly List<ModernRadioButton> _dimModeRadios = new List<ModernRadioButton>();
        private TextBox _dimLayerBox;

        // Page 7: Task 7 Overlap
        private ModernCheckBox _overlapConfirmCheck;

        // Page 8: Task 8 Clean Impurity
        private TextBox _cleanLayerBox;
        private ModernComboBox _cleanColorCombo;
        private ModernCheckBox _cleanPromptDeleteCheck;
        private TextBox _cleanHotkeyBox;
        private RoundedButton _cleanHotkeyCaptureBtn;
        private RoundedButton _cleanHotkeyDisableBtn;
        private Label _cleanHotkeyStatusLbl;
        private string _cleanHotkeyStatusText = "● 未初始化";
        private string _cleanHotkeyStatusLevel = "muted";
        private bool _capturingCleanHotkey = false;

        // ==================== Page 5: 2.5 排版对齐 ====================
        private void BuildPageLayout(Panel host)
        {
            int glw = GetGridLabelW();
            int gcx = GetGridCtrlX();
            RecordPageGridMetrics(host, glw, gcx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.5 排版对齐（任务 5）",
                "手动框选要排版的图形区域并回车确认；编号置图形内下方，板框下方居中显示材质 / 数量 / 客户。",
                2);

            _layoutParamBoxes.Clear();

            // Group 1: Board specification + four margins
            SurfaceCard gBoardMargin = CreateGroupPanel(host, "1. 板材规格与四边留白（mm）", 4, 58, w, 180);
            Label presetLbl = AddLabel(gBoardMargin, "常用板材", GRID_PAD_X, CARD_BODY_Y, glw, 26, "muted");
            string[,] boardPresets = new string[,]
            {
                { "1220", "2400" }, { "1220", "1830" }, { "1220", "2440" },
                { "1500", "3000" }, { "2000", "3000" },
            };
            RoundedButton[] presetBtns = new RoundedButton[5];
            int[] presetWs = new int[5];
            for (int i = 0; i < 5; i++)
            {
                string bwText = boardPresets[i, 0];
                string bhText = boardPresets[i, 1];
                string cap = bwText + "×" + bhText;
                presetWs[i] = MeasurePresetButtonWidth(cap, 80);
                presetBtns[i] = AddPresetButton(gBoardMargin, cap, gcx + i * 86, CARD_BODY_Y, presetWs[i], 26, delegate
                {
                    SetLayoutParamText("board_w", bwText);
                    SetLayoutParamText("board_h", bhText);
                });
            }
            Label bwLbl = AddLabel(gBoardMargin, "板宽", GRID_PAD_X, CARD_BODY_Y + 38, glw, GRID_ROW_H, null);
            TextBox bwBox = AddNumericBox(gBoardMargin, GetStr("board_w", "1220"), gcx, CARD_BODY_Y + 38, GRID_NUM_W, "mm");
            Label bhLbl = AddLabel(gBoardMargin, "板高", 290, CARD_BODY_Y + 38, glw, GRID_ROW_H, null);
            TextBox bhBox = AddNumericBox(gBoardMargin, GetStr("board_h", "2400"), 390, CARD_BODY_Y + 38, GRID_NUM_W, "mm");
            _layoutParamBoxes["board_w"] = bwBox;
            _layoutParamBoxes["board_h"] = bhBox;
            RegisterSettingInput("board_w", bwBox);
            RegisterSettingInput("board_h", bhBox);

            Panel divMargin = CreateInnerDivider(gBoardMargin, GRID_PAD_X, CARD_BODY_Y + 80, Math.Max(200, w - GRID_PAD_X * 2));
            string[] mKeys = new string[] { "left_margin", "right_margin", "top_margin", "bottom_margin" };
            string[] mLbls = new string[] { "左距离", "右距离", "上距离", "下距离" };
            string[] mDefs = new string[] { "15", "15", "40", "7" };
            Label[] marginLabels = new Label[4];
            ModernTextBoxHost[] marginHosts = new ModernTextBoxHost[4];
            for (int i = 0; i < 4; i++)
            {
                marginLabels[i] = AddLabel(gBoardMargin, mLbls[i], GRID_PAD_X, CARD_BODY_Y + 92, 52, GRID_ROW_H, null);
                TextBox tb = AddNumericBox(gBoardMargin, GetStr(mKeys[i], mDefs[i]), GRID_PAD_X + 56, CARD_BODY_Y + 92, 82, "mm");
                marginHosts[i] = FindTextHost(tb);
                _layoutParamBoxes[mKeys[i]] = tb;
                RegisterSettingInput(mKeys[i], tb);
            }

            // Group 2: Gaps, strategies, copy features & output layers
            SurfaceCard gMode = CreateGroupPanel(host, "2. 排件间距、策略、复制特征与输出图层", 4, 260, w, 324);
            string[] gpKeys = new string[]
            {
                "piece_gap", "board_gap",
                "label_gap", "board_offset_x",
                "label_col_gap", "label_row_gap",
            };
            string[] gpLbls = new string[]
            {
                "件间距", "板间距",
                "编号间距", "板起点偏移",
                "编号列距", "编号行距",
            };
            string[] gpDefs = new string[] { "15", "600", "15", "1500", "35", "15" };
            Label[] gapLabels = new Label[6];
            ModernTextBoxHost[] gapHosts = new ModernTextBoxHost[6];
            for (int i = 0; i < 6; i++)
            {
                gapLabels[i] = AddLabel(gMode, gpLbls[i], GRID_PAD_X, CARD_BODY_Y, glw, GRID_ROW_H, null);
                TextBox tb = AddNumericBox(gMode, GetStr(gpKeys[i], gpDefs[i]), gcx, CARD_BODY_Y, GRID_NUM_W, "mm");
                gapHosts[i] = FindTextHost(tb);
                _layoutParamBoxes[gpKeys[i]] = tb;
                RegisterSettingInput(gpKeys[i], tb);
            }

            Panel divStrategy = CreateInnerDivider(gMode, GRID_PAD_X, CARD_BODY_Y + 124, Math.Max(200, w - GRID_PAD_X * 2));
            Label strategyLbl = AddLabel(gMode, "排版策略", GRID_PAD_X, CARD_BODY_Y + 136, glw, 26, null);
            string curPackMode = SettingsSchema.NormalizeLayoutPackMode(
                GetStr("layout_pack_mode", SettingsSchema.LAYOUT_PACK_MODE_DEFAULT));
            _layoutPackRadios.Clear();
            for (int i = 0; i < SettingsSchema.LAYOUT_PACK_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.LAYOUT_PACK_MODES[i];
                ModernRadioButton rb = AddRadio(
                    gMode, sp.Label, sp.Key, sp.Key == curPackMode,
                    gcx, CARD_BODY_Y + 136 + i * 26, Math.Max(280, w - gcx - 20), 24);
                _layoutPackRadios.Add(rb);
            }
            Label featLbl = AddLabel(gMode, "复制特征", GRID_PAD_X, CARD_BODY_Y + 220, glw, GRID_ROW_H, null);
            _layoutPianFeaturesBox = AddTextBox(
                gMode, GetStr("layout_pian_features", SettingsSchema.LAYOUT_PIAN_DEFAULT_FEATURES),
                gcx, CARD_BODY_Y + 220, GRID_NUM_W);
            Label featHint = AddLabel(gMode, "默认 P · 留空关闭（如 A1-4P 生成 4 份）", gcx + GRID_NUM_W + 10, CARD_BODY_Y + 220, 280, GRID_ROW_H, "muted");
            Label lyrLbl = AddLabel(gMode, "图形输出图层", GRID_PAD_X, CARD_BODY_Y + 260, glw, GRID_ROW_H, null);
            _layoutLayerBox = AddTextBox(gMode, GetStr("layout_layer", SettingsSchema.LAYOUT_DEFAULT_LAYER), gcx, CARD_BODY_Y + 260, 170);
            Label frmLbl = AddLabel(gMode, "板框输出图层", 310, CARD_BODY_Y + 260, glw, GRID_ROW_H, null);
            _frameLayerBox = AddTextBox(gMode, GetStr("frame_layer", SettingsSchema.FRAME_DEFAULT_LAYER), 410, CARD_BODY_Y + 260, 170);
            RegisterSettingInput("layout_layer", _layoutLayerBox);
            RegisterSettingInput("frame_layer", _frameLayerBox);

            // Group 3: Meta presets moved to bottom
            SurfaceCard gMeta = CreateGroupPanel(host, "3. 板下显示参数词库（材质 / 数量 / 客户）", 4, 608, w, CARD_BODY_Y + GRID_ROW_STEP * 3 + 28 + CARD_BOTTOM_PAD);
            int addBtnW = MeasurePresetButtonWidth("+ 添加", 68);
            int delBtnW = MeasurePresetButtonWidth("- 删除", 68);
            AddLabel(gMeta, "材质", GRID_PAD_X, CARD_BODY_Y, glw, GRID_ROW_H, null);
            _layoutMaterialCombo = AddCombo(gMeta, null, "", gcx, CARD_BODY_Y, GRID_STD_W, false);
            AddPresetButton(gMeta, "+ 添加", gcx + GRID_STD_W + 8, CARD_BODY_Y + 2, addBtnW, 26, delegate { AddLayoutMetaItem("material"); });
            AddSecondaryButton(gMeta, "- 删除", gcx + GRID_STD_W + 14 + addBtnW, CARD_BODY_Y + 2, delBtnW, 26, delegate { DeleteLayoutMetaItem("material"); });

            AddLabel(gMeta, "数量", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, glw, GRID_ROW_H, null);
            _layoutQuantityCombo = AddCombo(gMeta, null, "", gcx, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W, false);
            AddPresetButton(gMeta, "+ 添加", gcx + GRID_STD_W + 8, CARD_BODY_Y + GRID_ROW_STEP + 2, addBtnW, 26, delegate { AddLayoutMetaItem("quantity"); });
            AddSecondaryButton(gMeta, "- 删除", gcx + GRID_STD_W + 14 + addBtnW, CARD_BODY_Y + GRID_ROW_STEP + 2, delBtnW, 26, delegate { DeleteLayoutMetaItem("quantity"); });

            AddLabel(gMeta, "客户", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, glw, GRID_ROW_H, null);
            _layoutCustomerCombo = AddCombo(gMeta, null, "", gcx, CARD_BODY_Y + GRID_ROW_STEP * 2, GRID_STD_W, false);
            AddPresetButton(gMeta, "+ 添加", gcx + GRID_STD_W + 8, CARD_BODY_Y + GRID_ROW_STEP * 2 + 2, addBtnW, 26, delegate { AddLayoutMetaItem("customer"); });
            AddSecondaryButton(gMeta, "- 删除", gcx + GRID_STD_W + 14 + addBtnW, CARD_BODY_Y + GRID_ROW_STEP * 2 + 2, delBtnW, 26, delegate { DeleteLayoutMetaItem("customer"); });

            int resetMetaW = MeasurePresetButtonWidth("恢复默认词库", 112);
            AddSecondaryButton(gMeta, "恢复默认词库", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 3, resetMetaW, 26, delegate { RestoreLayoutMetaDefaults(); });
            _layoutMetaCountLabel = AddLabel(gMeta, "", GRID_PAD_X + resetMetaW + 12, CARD_BODY_Y + GRID_ROW_STEP * 3, Math.Max(180, w - resetMetaW - 50), 26, "muted");
            RefreshLayoutMetaCombos();

            ModernTextBoxHost bwHost = FindTextHost(bwBox);
            ModernTextBoxHost bhHost = FindTextHost(bhBox);
            ModernTextBoxHost featHost = FindTextHost(_layoutPianFeaturesBox);
            ModernTextBoxHost lyrHost = FindTextHost(_layoutLayerBox);
            ModernTextBoxHost frmHost = FindTextHost(_frameLayerBox);

            _pageRelayouts[host] = delegate
            {
                int lw = GetGridLabelW();
                int cx = GetGridCtrlX();
                int cw = Math.Max(420, L(gBoardMargin.Width));
                int innerW = cw - GRID_PAD_X * 2;
                int twoColGap = 24;
                int halfW = (innerW - twoColGap) / 2;
                int col2X = GRID_PAD_X + halfW + twoColGap;
                int boxW2 = Math.Max(92, halfW - (cx - GRID_PAD_X));
                int boxW2Right = Math.Max(92, (cw - GRID_PAD_X) - (col2X + lw + 4));

                // Group 1: Board presets + board W/H + divider + 4 margins
                presetLbl.SetBounds(S(GRID_PAD_X), S(CARD_BODY_Y), S(lw), S(26));
                int px = cx;
                int py = CARD_BODY_Y;
                for (int i = 0; i < 5; i++)
                {
                    if (i > 0 && px + presetWs[i] > cw - GRID_PAD_X)
                    {
                        px = cx;
                        py += 32;
                    }
                    presetBtns[i].SetBounds(S(px), S(py), S(presetWs[i]), S(26));
                    px += presetWs[i] + 6;
                }
                int bRowY = py + 36;
                bwLbl.SetBounds(S(GRID_PAD_X), S(bRowY), S(lw), S(GRID_ROW_H));
                if (bwHost != null) bwHost.SetBounds(S(cx), S(bRowY), S(boxW2), S(GRID_ROW_H));
                bhLbl.SetBounds(S(col2X), S(bRowY), S(lw), S(GRID_ROW_H));
                if (bhHost != null) bhHost.SetBounds(S(col2X + lw + 4), S(bRowY), S(boxW2Right), S(GRID_ROW_H));

                int div1Y = bRowY + GRID_ROW_H + 12;
                divMargin.SetBounds(S(GRID_PAD_X), S(div1Y), S(innerW), 1);
                int mStartY = div1Y + 12;
                if (innerW >= 580)
                {
                    int colW4 = (innerW - 12 * 3) / 4;
                    int lw4 = (ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE) ? 62 : 52;
                    for (int i = 0; i < 4; i++)
                    {
                        int x = GRID_PAD_X + i * (colW4 + 12);
                        marginLabels[i].SetBounds(S(x), S(mStartY), S(lw4), S(GRID_ROW_H));
                        int mw = (i == 3) ? (cw - GRID_PAD_X - (x + lw4 + 2)) : Math.Max(70, colW4 - lw4 - 2);
                        marginHosts[i].SetBounds(S(x + lw4 + 2), S(mStartY), S(Math.Max(70, mw)), S(GRID_ROW_H));
                    }
                    gBoardMargin.Height = S(mStartY + GRID_ROW_H + CARD_BOTTOM_PAD);
                }
                else
                {
                    for (int i = 0; i < 4; i++)
                    {
                        int col = i % 2;
                        int row = i / 2;
                        int x = col == 0 ? GRID_PAD_X : col2X;
                        int y = mStartY + row * GRID_ROW_STEP;
                        marginLabels[i].SetBounds(S(x), S(y), S(lw), S(GRID_ROW_H));
                        marginHosts[i].SetBounds(S(col == 0 ? cx : x + lw + 4), S(y), S(col == 0 ? boxW2 : boxW2Right), S(GRID_ROW_H));
                    }
                    gBoardMargin.Height = S(mStartY + GRID_ROW_STEP + GRID_ROW_H + CARD_BOTTOM_PAD);
                }

                // Group 2: 2x3 gaps + divider + strategies + copy feature + 2-col layers
                PositionGroupBelow(gMode, gBoardMargin.Bottom, CARD_GAP_Y);
                for (int i = 0; i < 6; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    int x = col == 0 ? GRID_PAD_X : col2X;
                    int y = CARD_BODY_Y + row * GRID_ROW_STEP;
                    gapLabels[i].SetBounds(S(x), S(y), S(lw), S(GRID_ROW_H));
                    gapHosts[i].SetBounds(S(col == 0 ? cx : x + lw + 4), S(y), S(col == 0 ? boxW2 : boxW2Right), S(GRID_ROW_H));
                }
                int div2Y = CARD_BODY_Y + GRID_ROW_STEP * 2 + GRID_ROW_H + 12;
                divStrategy.SetBounds(S(GRID_PAD_X), S(div2Y), S(innerW), 1);

                int stY = div2Y + 12;
                strategyLbl.SetBounds(S(GRID_PAD_X), S(stY), S(lw), S(26));
                for (int i = 0; i < _layoutPackRadios.Count; i++)
                {
                    _layoutPackRadios[i].SetBounds(S(cx), S(stY + i * 26), S(Math.Max(260, cw - cx - GRID_PAD_X)), S(24));
                }
                int featY = stY + _layoutPackRadios.Count * 26 + 8;
                featLbl.SetBounds(S(GRID_PAD_X), S(featY), S(lw), S(GRID_ROW_H));
                if (featHost != null) featHost.SetBounds(S(cx), S(featY), S(GRID_NUM_W), S(GRID_ROW_H));
                int hintX = cx + GRID_NUM_W + 10;
                int fAvail = cw - GRID_PAD_X - hintX;
                featHint.Visible = (fAvail >= 160);
                if (featHint.Visible) featHint.SetBounds(S(hintX), S(featY), S(Math.Min(300, fAvail)), S(GRID_ROW_H));

                int lyrY = featY + GRID_ROW_STEP;
                lyrLbl.SetBounds(S(GRID_PAD_X), S(lyrY), S(lw), S(GRID_ROW_H));
                if (lyrHost != null) lyrHost.SetBounds(S(cx), S(lyrY), S(boxW2), S(GRID_ROW_H));
                frmLbl.SetBounds(S(col2X), S(lyrY), S(lw), S(GRID_ROW_H));
                if (frmHost != null) frmHost.SetBounds(S(col2X + lw + 4), S(lyrY), S(boxW2Right), S(GRID_ROW_H));
                gMode.Height = S(lyrY + GRID_ROW_H + CARD_BOTTOM_PAD);

                // Group 3: Meta dict
                PositionGroupBelow(gMeta, gMode.Bottom, CARD_GAP_Y);
                _layoutMetaCountLabel.Width = Math.Max(S(140), gMeta.ClientSize.Width - _layoutMetaCountLabel.Left - S(GRID_PAD_X));
            };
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
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.6 一键标注尺寸（任务 6）",
                "先点选颜色基准（分段模式再点参考切割线），再手动框选处理区域并回车确认。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、标注样式与精度", 4, 58, w, CARD_BODY_Y + GRID_ROW_STEP * 4 + GRID_ROW_H + CARD_BOTTOM_PAD);
            AddLabel(g1, "标注颜色", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _dimColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.DIMENSION_COLORS,
                GetStr("dimension_color", SettingsSchema.DIMENSION_LABEL_BY_COLOR[SettingsSchema.DIMENSION_DEFAULT_COLOR]),
                cx, CARD_BODY_Y, GRID_STD_W);

            AddLabel(g1, "字体高度", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _dimHeightBox = AddNumericBox(g1, GetStr("dimension_text_height", SettingsSchema.DIMENSION_DEFAULT_TEXT_HEIGHT), cx, CARD_BODY_Y + GRID_ROW_STEP, GRID_NUM_W, "mm");
            RegisterSettingInput("dimension_text_height", _dimHeightBox);

            AddLabel(g1, "常用字高", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, lw, 26, "muted");
            string[] heights = new string[] { "50", "80", "100", "150", "200" };
            int hx = cx;
            for (int i = 0; i < heights.Length; i++)
            {
                string hv = heights[i];
                int bw = MeasurePresetButtonWidth(hv, 52);
                AddPresetButton(g1, hv, hx, CARD_BODY_Y + GRID_ROW_STEP * 2 + 2, bw, 26, delegate { _dimHeightBox.Text = hv; });
                hx += bw + 6;
            }

            AddLabel(g1, "小数位数", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 3, lw, GRID_ROW_H, null);
            _dimDecimalsCombo = AddCombo(
                g1, SettingsSchema.DIMENSION_DECIMALS,
                GetStr("dimension_decimals", SettingsSchema.DIMENSION_DEFAULT_DECIMALS),
                cx, CARD_BODY_Y + GRID_ROW_STEP * 3, GRID_NUM_W, true);

            AddLabel(g1, "标注距离", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 4, lw, GRID_ROW_H, null);
            _dimOffsetBox = AddNumericBox(g1, GetStr("dimension_offset", SettingsSchema.DIMENSION_DEFAULT_OFFSET_MM), cx, CARD_BODY_Y + GRID_ROW_STEP * 4, GRID_NUM_W, "mm");
            RegisterSettingInput("dimension_offset", _dimOffsetBox);
            Label offsetHint = AddLabel(g1, "图形边线到尺寸线距离", cx + GRID_NUM_W + 10, CARD_BODY_Y + GRID_ROW_STEP * 4, 220, GRID_ROW_H, "muted");

            SurfaceCard g2 = CreateGroupPanel(host, "二、标注方式与输出图层", 4, 290, w, CARD_BODY_Y + 60 + GRID_ROW_H + CARD_BOTTOM_PAD);
            AddLabel(g2, "标注方式", GRID_PAD_X, CARD_BODY_Y, lw, 26, null);
            string curMode = SettingsSchema.NormalizeDimensionMode(
                GetStr("dimension_mode", SettingsSchema.DIMENSION_MODE_CUTLINE));
            _dimModeRadios.Clear();
            for (int i = 0; i < SettingsSchema.DIMENSION_MODES.Length; i++)
            {
                StringPair sp = SettingsSchema.DIMENSION_MODES[i];
                ModernRadioButton rb = AddRadio(
                    g2, sp.Label, sp.Key, sp.Key == curMode,
                    cx, CARD_BODY_Y + i * 26, Math.Max(260, w - cx - 20), 24);
                _dimModeRadios.Add(rb);
            }
            AddLabel(g2, "输出图层名", GRID_PAD_X, CARD_BODY_Y + 60, lw, GRID_ROW_H, null);
            _dimLayerBox = AddTextBox(g2, GetStr("dimension_layer", SettingsSchema.DIMENSION_DEFAULT_LAYER), cx, CARD_BODY_Y + 60, GRID_STD_W);
            RegisterSettingInput("dimension_layer", _dimLayerBox);

            _pageRelayouts[host] = delegate
            {
                int cw = Math.Max(420, L(g1.Width));
                int ohAvail = cw - GRID_PAD_X - L(offsetHint.Left);
                offsetHint.Visible = (ohAvail >= 160);
                if (offsetHint.Visible) offsetHint.Width = S(Math.Min(240, ohAvail));
                PositionGroupBelow(g2, g1.Bottom, CARD_GAP_Y);
                for (int i = 0; i < _dimModeRadios.Count; i++)
                {
                    _dimModeRadios[i].Width = S(Math.Max(240, cw - GetGridCtrlX() - GRID_PAD_X));
                }
            };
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
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.7 删除重叠线/图形（任务 7）",
                "手动框选检查区域并回车确认；按几何轮廓 + 图层 + 显示颜色完全一致去重。",
                2);

            SurfaceCard gInfo = CreateGroupPanel(host, "一、去重规则与安全边界", 4, 58, w, CARD_BODY_Y + 58 + 26 + CARD_BOTTOM_PAD);
            AddLabel(gInfo, "适用对象", GRID_PAD_X, CARD_BODY_Y, lw, 24, "muted");
            Label objLbl = AddLabel(gInfo, "直线、圆、圆弧、多段线", cx, CARD_BODY_Y, Math.Max(260, w - cx - 20), 24, null);
            AddLabel(gInfo, "去重判定", GRID_PAD_X, CARD_BODY_Y + 29, lw, 24, "muted");
            Label ruleLbl = AddLabel(gInfo, "几何轮廓 + 图层 + 显示颜色一致才删重，默认不删被包含的独立轮廓", cx, CARD_BODY_Y + 29, Math.Max(260, w - cx - 20), 24, null);
            AddLabel(gInfo, "安全保护", GRID_PAD_X, CARD_BODY_Y + 58, lw, 24, "muted");
            Label safeLbl = AddLabel(gInfo, "自动跳过关闭、冻结、锁定与杂质隔离层；支持 Ctrl+Z 一步撤销", cx, CARD_BODY_Y + 58, Math.Max(260, w - cx - 20), 24, null);

            SurfaceCard gOpt = CreateGroupPanel(host, "二、执行交互设置", 4, 194, w, CARD_BODY_Y + 26 + CARD_BOTTOM_PAD);
            _overlapConfirmCheck = AddCheckBox(
                gOpt,
                "执行前弹出安全确认弹窗（建议开启，关闭后直接进入框选去重）",
                GetBool("overlap_confirm", true),
                GRID_PAD_X, CARD_BODY_Y, Math.Max(300, w - 36), 26);

            SurfaceCard warn = CreateNoteBanner(
                host,
                "删除重叠会直接改动当前图纸（不会自动保存），出错可按 Ctrl+Z 一步还原。",
                true, 286, 44);

            _pageRelayouts[host] = delegate
            {
                int cw = Math.Max(420, L(gInfo.Width));
                int gcx = GetGridCtrlX();
                int rhsW = S(Math.Max(220, cw - gcx - GRID_PAD_X));
                objLbl.Width = rhsW;
                ruleLbl.Width = rhsW;
                safeLbl.Width = rhsW;
                Size s1 = TextRenderer.MeasureText(ruleLbl.Text ?? "", ruleLbl.Font, new Size(rhsW, int.MaxValue), TextFormatFlags.WordBreak);
                ruleLbl.Height = Math.Max(S(24), s1.Height + S(2));
                safeLbl.Top = ruleLbl.Bottom + S(5);
                Size s2 = TextRenderer.MeasureText(safeLbl.Text ?? "", safeLbl.Font, new Size(rhsW, int.MaxValue), TextFormatFlags.WordBreak);
                safeLbl.Height = Math.Max(S(24), s2.Height + S(2));
                gInfo.Height = safeLbl.Bottom + S(CARD_BOTTOM_PAD);
                PositionGroupBelow(gOpt, gInfo.Bottom, CARD_GAP_Y);
                _overlapConfirmCheck.Width = S(Math.Max(260, cw - GRID_PAD_X * 2));
                warn.Top = gOpt.Bottom + S(CARD_GAP_Y);
            };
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
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "2.8 一键净图隔离（任务 8）",
                "先选特征样本并框选区域，左键自由增减选，回车保留已选于原图层，杂质变灰置底锁定。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、隔离图层与确认开关", 4, 58, w, CARD_BODY_Y + GRID_ROW_STEP * 2 + 26 + CARD_BOTTOM_PAD);
            AddLabel(g1, "隔离图层名", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _cleanLayerBox = AddTextBox(g1, GetStr("clean_layer", SettingsSchema.CLEAN_DEFAULT_LAYER), cx, CARD_BODY_Y, GRID_STD_W);
            RegisterSettingInput("clean_layer", _cleanLayerBox);

            AddLabel(g1, "隔离后颜色", GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP, lw, GRID_ROW_H, null);
            _cleanColorCombo = AddColorComboWithSwatch(
                g1, SettingsSchema.CLEAN_COLORS,
                SettingsSchema.NormalizeCleanColorLabel(GetStr("clean_color", "")),
                cx, CARD_BODY_Y + GRID_ROW_STEP, GRID_STD_W);

            _cleanPromptDeleteCheck = AddCheckBox(
                g1, "隔离完成后在 CAD 命令行询问是否删除杂质（默认开启）",
                GetBool("clean_prompt_delete", true),
                GRID_PAD_X, CARD_BODY_Y + GRID_ROW_STEP * 2, Math.Max(300, w - 36), 26);

            SurfaceCard g2 = CreateGroupPanel(host, "二、全局快捷键与误隔离恢复", 4, 212, w, CARD_BODY_Y + 64 + 28 + CARD_BOTTOM_PAD);
            AddLabel(g2, "全局快捷键", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _cleanHotkeyBox = AddTextBox(
                g2,
                SettingsSchema.NormalizeCleanImpurityHotkey(GetStr("clean_impurity_hotkey", SettingsSchema.CLEAN_IMPURITY_DEFAULT_HOTKEY)),
                cx, CARD_BODY_Y, GRID_NUM_W);
            _cleanHotkeyBox.KeyDown += OnCleanHotkeyBoxKeyDown;
            int capBtnW = MeasurePresetButtonWidth("录入快捷键", 92);
            _cleanHotkeyCaptureBtn = AddPresetButton(g2, "录入快捷键", cx + GRID_NUM_W + 8, CARD_BODY_Y + 2, capBtnW, 27, delegate
            {
                _capturingCleanHotkey = !_capturingCleanHotkey;
                _cleanHotkeyCaptureBtn.Text = _capturingCleanHotkey ? "请按键..." : "录入快捷键";
                if (_capturingCleanHotkey) _cleanHotkeyBox.Focus();
            });
            int disBtnW = MeasurePresetButtonWidth("停用", 56);
            _cleanHotkeyDisableBtn = AddSecondaryButton(g2, "停用", L(_cleanHotkeyCaptureBtn.Right) + 6, CARD_BODY_Y + 2, disBtnW, 27, delegate
            {
                _capturingCleanHotkey = false;
                if (_cleanHotkeyCaptureBtn != null) _cleanHotkeyCaptureBtn.Text = "录入快捷键";
                _cleanHotkeyBox.Text = "";
                ScheduleAutoSave(true);
            });
            Label defHint = AddLabel(g2, "默认 Alt+Q", L(_cleanHotkeyDisableBtn.Right) + 10, CARD_BODY_Y, 96, GRID_ROW_H, "muted");

            _cleanHotkeyStatusLbl = AddLabel(
                g2, _cleanHotkeyStatusText,
                cx, CARD_BODY_Y + 34, Math.Max(260, w - cx - 20), 22, "hotkey_status");
            _cleanHotkeyStatusLbl.AutoEllipsis = true;
            ApplyCleanHotkeyStatusVisuals();

            int restoreBtnW = MeasurePresetButtonWidth("手动选择恢复被隔离对象…", 214);
            AddSecondaryButton(g2, "手动选择恢复被隔离对象…", GRID_PAD_X, CARD_BODY_Y + 64, restoreBtnW, 28, delegate
            {
                EventHandler handler = RestoreImpurityRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            });
            Label restoreHint = AddLabel(g2, "存盘重开后也可还原原图层与原颜色", GRID_PAD_X + restoreBtnW + 12, CARD_BODY_Y + 66, 260, 24, "muted");

            SurfaceCard warn = CreateNoteBanner(
                host,
                "移入隔离图层的对象会变灰、放到底层并锁定，后续功能会自动跳过它们。",
                true, 360, 44);

            _pageRelayouts[host] = delegate
            {
                int cw = Math.Max(420, L(g2.Width));
                _cleanPromptDeleteCheck.Width = S(Math.Max(260, cw - GRID_PAD_X * 2));
                PositionGroupBelow(g2, g1.Bottom, CARD_GAP_Y);
                defHint.Visible = (cw >= L(_cleanHotkeyDisableBtn.Right) + 92);
                int availHintW = cw - GRID_PAD_X - L(restoreHint.Left);
                restoreHint.Visible = (availHintW >= 180);
                if (restoreHint.Visible) restoreHint.Width = S(Math.Max(180, Math.Min(280, availHintW)));
                _cleanHotkeyStatusLbl.Width = S(Math.Max(200, cw - GetGridCtrlX() - GRID_PAD_X));
                warn.Top = g2.Bottom + S(CARD_GAP_Y);
            };
        }

        private void ApplyCleanHotkeyStatusVisuals()
        {
            if (_cleanHotkeyStatusLbl == null || _cleanHotkeyStatusLbl.IsDisposed) return;
            _cleanHotkeyStatusLbl.Text = string.IsNullOrEmpty(_cleanHotkeyStatusText)
                ? "● 未初始化"
                : _cleanHotkeyStatusText;
            if (_cleanHotkeyStatusLevel == "ok") _cleanHotkeyStatusLbl.ForeColor = _pal.Success;
            else if (_cleanHotkeyStatusLevel == "danger") _cleanHotkeyStatusLbl.ForeColor = _pal.Danger;
            else _cleanHotkeyStatusLbl.ForeColor = _pal.Muted;
        }

        private static string MapCleanHotkeyKeyName(Keys keyCode)
        {
            if (keyCode >= Keys.D0 && keyCode <= Keys.D9) return ((int)(keyCode - Keys.D0)).ToString();
            if (keyCode >= Keys.NumPad0 && keyCode <= Keys.NumPad9) return ((int)(keyCode - Keys.NumPad0)).ToString();
            if (keyCode >= Keys.F1 && keyCode <= Keys.F12) return keyCode.ToString();
            if (keyCode >= Keys.A && keyCode <= Keys.Z) return keyCode.ToString();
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
