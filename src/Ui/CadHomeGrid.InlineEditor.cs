using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed class InlineParamsSavedEventArgs : EventArgs
    {
        public readonly string TaskId;
        public readonly Dictionary<string, object> UpdatedValues;

        public InlineParamsSavedEventArgs(string taskId, Dictionary<string, object> updatedValues)
        {
            TaskId = taskId ?? "";
            UpdatedValues = updatedValues != null
                ? new Dictionary<string, object>(updatedValues, StringComparer.Ordinal)
                : new Dictionary<string, object>(StringComparer.Ordinal);
        }
    }

    public sealed partial class CadHomeGrid
    {
        private static readonly string[] INSET_PRESETS = new string[] { "0.5", "0.8", "1.0", "1.2", "1.5", "2.0" };
        private static readonly string[] CUT_PRESETS = new string[] { "0", "0.3", "0.5", "0.8", "1.0", "1.5" };

        private Dictionary<string, object> _inlineSettings = SettingsSchema.DefaultGuiSettings();
        private string _expandedTaskId = null;
        private SurfaceCard _inlinePanel;
        private Label _inlineErrorLabel;

        // Inset / Cut controls
        private readonly List<RoundedButton> _inlinePresetBtns = new List<RoundedButton>();
        private Label _inlineCustomLabel;
        private ModernTextBoxHost _inlineCustomHost;
        private TextBox _inlineCustomBox;
        private RoundedButton _inlineConfirmBtn;

        // Layout controls (material / quantity / customer ONLY)
        private Label _inlineMatLabel;
        private ModernComboBox _inlineMatCombo;
        private Label _inlineQtyLabel;
        private ModernComboBox _inlineQtyCombo;
        private Label _inlineCusLabel;
        private ModernComboBox _inlineCusCombo;
        private RoundedButton _inlineLayoutSaveBtn;
        private RoundedButton _inlineCollapseBtn;
        private string _inlineFontScaleCache = null;
        private Font _inlineBtnFont = null;
        private Font _inlineLblFont = null;
        private Font _inlineErrFont = null;

        public event EventHandler<InlineParamsSavedEventArgs> InlineParamsSaved;

        public string ExpandedInlineTaskId
        {
            get { return _expandedTaskId; }
        }

        public static bool IsInlineEditableTask(string taskId)
        {
            return taskId == "inset" || taskId == "cut" || taskId == "layout";
        }

        public void SyncInlineEditorSettings(Dictionary<string, object> settings)
        {
            if (settings == null) return;
            _inlineSettings = new Dictionary<string, object>(settings, StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(_expandedTaskId) && _inlinePanel != null && !_inlinePanel.IsDisposed)
            {
                PopulateInlineEditorValues(_expandedTaskId);
                UpdatePresetHighlights(_expandedTaskId);
            }
        }

        public void ExpandInlineEditor(string taskKey)
        {
            if (_runningTaskId != null) return;
            if (!IsInlineEditableTask(taskKey))
            {
                CollapseInlineEditor();
                return;
            }
            _expandedTaskId = taskKey;
            EnsureInlinePanelBuilt();
            RebuildInlineEditorContent(taskKey);
            _inlinePanel.Visible = true;
            UpdateRowExpandedStates();
            RelayoutRows();
            ScrollExpandedIntoView();
        }

        public void ToggleInlineEditor(string taskKey)
        {
            if (!IsInlineEditableTask(taskKey)) return;
            if (_expandedTaskId == taskKey)
            {
                CollapseInlineEditor();
            }
            else
            {
                ExpandInlineEditor(taskKey);
            }
        }

        public void CollapseInlineEditor()
        {
            if (_expandedTaskId == null && (_inlinePanel == null || !_inlinePanel.Visible)) return;
            _expandedTaskId = null;
            if (_inlinePanel != null && !_inlinePanel.IsDisposed)
            {
                _inlinePanel.Visible = false;
            }
            UpdateRowExpandedStates();
            RelayoutRows();
        }

        public bool TryCommitCurrentInlineEditor(out string errorMessage)
        {
            errorMessage = "";
            if (string.IsNullOrEmpty(_expandedTaskId)) return false;
            return CommitInlineValues(_expandedTaskId, out errorMessage);
        }

        private void EnsureInlinePanelBuilt()
        {
            if (_inlinePanel != null && !_inlinePanel.IsDisposed) return;
            _inlinePanel = new SurfaceCard();
            _inlinePanel.CornerRadius = S(8);
            _inlinePanel.ShowShadow = false;
            _inlinePanel.Visible = false;
            _inlinePanel.Resize += delegate { LayoutInlineEditorControls(); };
            _inlinePanel.ApplyTheme(_pal);
            _scrollHost.Controls.Add(_inlinePanel);
        }

        private void ClearInlinePanelControls()
        {
            _inlinePresetBtns.Clear();
            _inlineCustomLabel = null;
            _inlineCustomHost = null;
            _inlineCustomBox = null;
            _inlineConfirmBtn = null;
            _inlineMatLabel = null;
            _inlineMatCombo = null;
            _inlineQtyLabel = null;
            _inlineQtyCombo = null;
            _inlineCusLabel = null;
            _inlineCusCombo = null;
            _inlineLayoutSaveBtn = null;
            _inlineCollapseBtn = null;
            _inlineErrorLabel = null;
            Win32WindowHelper.ClearAndDisposeChildren(_inlinePanel);
        }

        private void EnsureInlineFonts()
        {
            string scale = ThemePalette.ActiveFontScale;
            if (_inlineFontScaleCache == scale && _inlineBtnFont != null && _inlineLblFont != null && _inlineErrFont != null)
            {
                return;
            }
            _inlineFontScaleCache = scale;
            float bodyPt = (scale == ThemePalette.FONT_SCALE_XLARGE) ? 10.2f
                : ((scale == ThemePalette.FONT_SCALE_LARGE) ? 9.4f : 8.8f);
            // Returned Font objects are owned by ThemePalette's process-wide cache; do not Dispose them.
            _inlineBtnFont = ThemePalette.CreateSizedFont(bodyPt, FontStyle.Bold);
            _inlineLblFont = ThemePalette.CreateSizedFont(bodyPt, FontStyle.Regular);
            _inlineErrFont = ThemePalette.CreateSizedFont(Math.Max(8.2f, bodyPt - 0.6f), FontStyle.Regular);
        }

        private void ClearInlineFontRefs()
        {
            _inlineFontScaleCache = null;
            _inlineBtnFont = null;
            _inlineLblFont = null;
            _inlineErrFont = null;
        }

        private void RebuildInlineEditorContent(string taskId)
        {
            _inlinePanel.SuspendLayout();
            try
            {
                ClearInlinePanelControls();
                EnsureInlineFonts();
                Font btnFont = _inlineBtnFont;
                Font lblFont = _inlineLblFont;
                Font errFont = _inlineErrFont;

                if (taskId == "layout")
                {
                    _inlineMatLabel = MakeInlineLabel("材质", lblFont);
                    _inlineMatCombo = MakeInlineMetaCombo(lblFont);
                    _inlineQtyLabel = MakeInlineLabel("数量", lblFont);
                    _inlineQtyCombo = MakeInlineMetaCombo(lblFont);
                    _inlineCusLabel = MakeInlineLabel("客户", lblFont);
                    _inlineCusCombo = MakeInlineMetaCombo(lblFont);

                    _inlineLayoutSaveBtn = new RoundedButton();
                    _inlineLayoutSaveBtn.Text = "保存";
                    _inlineLayoutSaveBtn.Variant = UiButtonVariant.Primary;
                    _inlineLayoutSaveBtn.CornerRadius = S(6);
                    _inlineLayoutSaveBtn.Font = btnFont;
                    _inlineLayoutSaveBtn.Click += delegate { HandleInlineCommit("layout"); };

                    _inlineCollapseBtn = new RoundedButton();
                    _inlineCollapseBtn.Text = "收起";
                    _inlineCollapseBtn.Variant = UiButtonVariant.Secondary;
                    _inlineCollapseBtn.CornerRadius = S(6);
                    _inlineCollapseBtn.Font = lblFont;
                    _inlineCollapseBtn.Click += delegate { CollapseInlineEditor(); };

                    _inlinePanel.Controls.AddRange(new Control[] {
                        _inlineMatLabel, _inlineMatCombo,
                        _inlineQtyLabel, _inlineQtyCombo,
                        _inlineCusLabel, _inlineCusCombo,
                        _inlineLayoutSaveBtn, _inlineCollapseBtn
                    });
                }
                else
                {
                    string[] presets = (taskId == "inset") ? INSET_PRESETS : CUT_PRESETS;
                    string capturedTask = taskId;
                    for (int i = 0; i < presets.Length; i++)
                    {
                        string val = presets[i];
                        RoundedButton btn = new RoundedButton();
                        btn.Text = val;
                        btn.Tag = val;
                        btn.Variant = UiButtonVariant.Secondary;
                        btn.CornerRadius = S(6);
                        btn.Font = btnFont;
                        btn.Click += delegate { OnInlinePresetClick(capturedTask, val); };
                        _inlinePresetBtns.Add(btn);
                        _inlinePanel.Controls.Add(btn);
                    }

                    _inlineCustomLabel = MakeInlineLabel("自定义", lblFont);
                    _inlineCustomHost = new ModernTextBoxHost();
                    _inlineCustomHost.CornerRadius = S(6);
                    _inlineCustomHost.UnitText = "mm";
                    _inlineCustomHost.Font = lblFont;
                    _inlineCustomBox = _inlineCustomHost.InnerTextBox;
                    _inlineCustomBox.Font = btnFont;
                    _inlineCustomBox.KeyDown += delegate(object s, KeyEventArgs e)
                    {
                        if (e.KeyCode == Keys.Enter)
                        {
                            e.SuppressKeyPress = true;
                            HandleInlineCommit(capturedTask);
                        }
                        else if (e.KeyCode == Keys.Escape)
                        {
                            e.SuppressKeyPress = true;
                            CollapseInlineEditor();
                        }
                    };

                    _inlineConfirmBtn = new RoundedButton();
                    _inlineConfirmBtn.Text = "确定";
                    _inlineConfirmBtn.Variant = UiButtonVariant.Primary;
                    _inlineConfirmBtn.CornerRadius = S(6);
                    _inlineConfirmBtn.Font = btnFont;
                    _inlineConfirmBtn.Click += delegate { HandleInlineCommit(capturedTask); };

                    _inlinePanel.Controls.Add(_inlineCustomLabel);
                    _inlinePanel.Controls.Add(_inlineCustomHost);
                    _inlinePanel.Controls.Add(_inlineConfirmBtn);
                }

                _inlineErrorLabel = new Label();
                _inlineErrorLabel.Font = errFont;
                _inlineErrorLabel.ForeColor = _pal.Danger;
                _inlineErrorLabel.TextAlign = ContentAlignment.MiddleLeft;
                _inlineErrorLabel.AutoEllipsis = true;
                _inlineErrorLabel.Visible = false;
                _inlinePanel.Controls.Add(_inlineErrorLabel);

                ApplyInlinePanelTheme();
                PopulateInlineEditorValues(taskId);
                UpdatePresetHighlights(taskId);
                LayoutInlineEditorControls();
            }
            finally
            {
                _inlinePanel.ResumeLayout(false);
            }
        }

        private Label MakeInlineLabel(string text, Font font)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = font;
            lbl.ForeColor = _pal.Text;
            lbl.BackColor = _pal.CardBg;
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            return lbl;
        }

        private ModernComboBox MakeInlineMetaCombo(Font font)
        {
            ModernComboBox cb = new ModernComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDown;
            cb.ItemHeight = S(GetTierPx(22, 24, 26));
            cb.Font = font;
            cb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (cb.DroppedDown) return;
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    HandleInlineCommit("layout");
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    CollapseInlineEditor();
                }
            };
            return cb;
        }

        private void PopulateInlineEditorValues(string taskId)
        {
            if (taskId == "inset" && _inlineCustomBox != null)
            {
                _inlineCustomBox.Text = GetInlineStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM);
                ShowInlineError("");
            }
            else if (taskId == "cut" && _inlineCustomBox != null)
            {
                _inlineCustomBox.Text = GetInlineStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM);
                ShowInlineError("");
            }
            else if (taskId == "layout" && _inlineMatCombo != null)
            {
                FillMetaCombo(_inlineMatCombo, "layout_materials_list", "layout_material");
                FillMetaCombo(_inlineQtyCombo, "layout_quantities_list", "layout_quantity");
                FillMetaCombo(_inlineCusCombo, "layout_customers_list", "layout_customer");
                ShowInlineError("");
            }
        }

        private void FillMetaCombo(ModernComboBox cb, string listKey, string valKey)
        {
            cb.Items.Clear();
            cb.Items.Add(SettingsSchema.LAYOUT_META_NONE_LABEL);
            object rawList;
            if (_inlineSettings != null && _inlineSettings.TryGetValue(listKey, out rawList) && rawList is System.Collections.IList)
            {
                System.Collections.IList list = (System.Collections.IList)rawList;
                for (int i = 0; i < list.Count; i++)
                {
                    string v = SettingsSchema.NormalizeLayoutMetaValue(list[i]);
                    if (v.Length > 0 && !cb.Items.Contains(v))
                    {
                        cb.Items.Add(v);
                    }
                }
            }
            string cur = SettingsSchema.NormalizeLayoutMetaValue(GetInlineStr(valKey, ""));
            cb.Text = cur.Length > 0 ? cur : SettingsSchema.LAYOUT_META_NONE_LABEL;
        }

        private void UpdatePresetHighlights(string taskId)
        {
            if (_inlinePresetBtns.Count == 0) return;
            string currentRaw = (taskId == "inset")
                ? GetInlineStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM)
                : GetInlineStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM);
            double currentVal;
            bool hasNum = double.TryParse(currentRaw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out currentVal);

            for (int i = 0; i < _inlinePresetBtns.Count; i++)
            {
                RoundedButton btn = _inlinePresetBtns[i];
                string tagStr = btn.Tag as string;
                double presetVal;
                bool match = false;
                if (hasNum && tagStr != null && double.TryParse(tagStr, NumberStyles.Float, CultureInfo.InvariantCulture, out presetVal))
                {
                    match = Math.Abs(currentVal - presetVal) < 0.0001;
                }
                else
                {
                    match = string.Equals(currentRaw.Trim(), (tagStr ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
                }
                btn.Variant = match ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
                btn.ApplyTheme(_pal);
            }
        }

        private void OnInlinePresetClick(string taskId, string valueStr)
        {
            if (_inlineCustomBox != null) _inlineCustomBox.Text = valueStr;
            HandleInlineCommit(taskId);
        }

        private void HandleInlineCommit(string taskId)
        {
            string err;
            CommitInlineValues(taskId, out err);
        }

        private bool CommitInlineValues(string taskId, out string errorMessage)
        {
            Dictionary<string, object> updated = new Dictionary<string, object>(StringComparer.Ordinal);
            errorMessage = "";

            if (taskId == "inset")
            {
                try
                {
                    string raw = _inlineCustomBox != null ? _inlineCustomBox.Text : "";
                    double val = SettingsSchema.NormalizeInsetMm(raw);
                    string formatted = val.ToString("0.####", CultureInfo.InvariantCulture);
                    updated["inset_dist"] = formatted;
                    if (_inlineCustomBox != null) _inlineCustomBox.Text = formatted;
                }
                catch (ArgumentException ex)
                {
                    errorMessage = ChineseErrorFormatter.Format("", ex);
                    ShowInlineError(errorMessage);
                    return false;
                }
            }
            else if (taskId == "cut")
            {
                try
                {
                    string raw = _inlineCustomBox != null ? _inlineCustomBox.Text : "";
                    double val = SettingsSchema.NormalizeCutOverMm(raw);
                    string formatted = val.ToString("G", CultureInfo.InvariantCulture);
                    updated["cut_over_mm"] = formatted;
                    if (_inlineCustomBox != null) _inlineCustomBox.Text = formatted;
                }
                catch (ArgumentException ex)
                {
                    errorMessage = ChineseErrorFormatter.Format("", ex);
                    ShowInlineError(errorMessage);
                    return false;
                }
            }
            else if (taskId == "layout")
            {
                updated["layout_material"] = SettingsSchema.NormalizeLayoutMetaValue(_inlineMatCombo != null ? _inlineMatCombo.Text : "");
                updated["layout_quantity"] = SettingsSchema.NormalizeLayoutMetaValue(_inlineQtyCombo != null ? _inlineQtyCombo.Text : "");
                updated["layout_customer"] = SettingsSchema.NormalizeLayoutMetaValue(_inlineCusCombo != null ? _inlineCusCombo.Text : "");
            }
            else
            {
                return false;
            }

            foreach (KeyValuePair<string, object> kv in updated)
            {
                _inlineSettings[kv.Key] = kv.Value;
            }
            ShowInlineError("");
            UpdatePresetHighlights(taskId);
            EventHandler<InlineParamsSavedEventArgs> h = InlineParamsSaved;
            if (h != null) h(this, new InlineParamsSavedEventArgs(taskId, updated));
            return true;
        }

        private void ShowInlineError(string msg)
        {
            if (_inlineErrorLabel == null || _inlineErrorLabel.IsDisposed) return;
            bool show = !string.IsNullOrEmpty(msg);
            bool changed = (_inlineErrorLabel.Visible != show);
            _inlineErrorLabel.Text = msg ?? "";
            _inlineErrorLabel.Visible = show;
            if (changed) RelayoutRows();
        }

        private int MeasureInlineEditorHeight()
        {
            if (string.IsNullOrEmpty(_expandedTaskId)) return 0;
            int padY = S(10);
            int gap = S(6);
            int errH = (_inlineErrorLabel != null && _inlineErrorLabel.Visible) ? S(22) : 0;
            if (_expandedTaskId == "layout")
            {
                int rowH = S(GetTierPx(28, 30, 34));
                int btnH = S(GetTierPx(30, 32, 36));
                return padY * 2 + rowH * 3 + gap * 3 + btnH + (errH > 0 ? errH + S(4) : 0);
            }
            int presetH = S(GetTierPx(30, 32, 36));
            int customH = S(GetTierPx(30, 32, 36));
            return padY * 2 + presetH * 2 + gap * 2 + customH + (errH > 0 ? errH + S(4) : 0);
        }

        private void LayoutInlineEditorControls()
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed || string.IsNullOrEmpty(_expandedTaskId)) return;
            int w = _inlinePanel.ClientSize.Width;
            if (w < S(120)) return;
            int padX = S(10);
            int padY = S(10);
            int gap = S(6);
            int innerW = w - padX * 2;
            int y = padY;

            if (_expandedTaskId == "layout" && _inlineMatCombo != null)
            {
                int lblW = S(GetTierPx(42, 46, 52));
                int rowH = S(GetTierPx(28, 30, 34));
                int cbW = Math.Max(S(80), innerW - lblW - S(4));

                _inlineMatLabel.SetBounds(padX, y, lblW, rowH);
                _inlineMatCombo.SetBounds(padX + lblW + S(4), y, cbW, rowH);
                y += rowH + gap;

                _inlineQtyLabel.SetBounds(padX, y, lblW, rowH);
                _inlineQtyCombo.SetBounds(padX + lblW + S(4), y, cbW, rowH);
                y += rowH + gap;

                _inlineCusLabel.SetBounds(padX, y, lblW, rowH);
                _inlineCusCombo.SetBounds(padX + lblW + S(4), y, cbW, rowH);
                y += rowH + gap;

                int btnH = S(GetTierPx(30, 32, 36));
                int saveW = Math.Max(S(84), (innerW - gap) * 6 / 10);
                int closeW = innerW - gap - saveW;
                _inlineLayoutSaveBtn.SetBounds(padX, y, saveW, btnH);
                _inlineCollapseBtn.SetBounds(padX + saveW + gap, y, closeW, btnH);
                y += btnH;
            }
            else if (_inlinePresetBtns.Count == 6 && _inlineCustomHost != null)
            {
                int cols = 3;
                int btnW = (innerW - gap * (cols - 1)) / cols;
                int btnH = S(GetTierPx(30, 32, 36));
                for (int i = 0; i < _inlinePresetBtns.Count; i++)
                {
                    int r = i / cols;
                    int c = i % cols;
                    int bw = (c == cols - 1) ? (innerW - (btnW + gap) * (cols - 1)) : btnW;
                    _inlinePresetBtns[i].SetBounds(padX + c * (btnW + gap), y + r * (btnH + gap), bw, btnH);
                }
                y += btnH * 2 + gap * 2;

                int customH = S(GetTierPx(30, 32, 36));
                int lblW = S(GetTierPx(46, 50, 56));
                int okW = S(GetTierPx(54, 58, 66));
                int boxW = Math.Max(S(64), innerW - lblW - okW - gap * 2);
                _inlineCustomLabel.SetBounds(padX, y, lblW, customH);
                _inlineCustomHost.SetBounds(padX + lblW + gap, y, boxW, customH);
                _inlineConfirmBtn.SetBounds(padX + lblW + gap + boxW + gap, y, okW, customH);
                y += customH;
            }

            if (_inlineErrorLabel != null && _inlineErrorLabel.Visible)
            {
                _inlineErrorLabel.SetBounds(padX, y + S(4), innerW, S(20));
            }
        }

        private void ApplyInlinePanelTheme()
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed) return;
            _inlinePanel.ApplyTheme(_pal);
            for (int i = 0; i < _inlinePresetBtns.Count; i++)
            {
                _inlinePresetBtns[i].ApplyTheme(_pal);
            }
            if (_inlineCustomLabel != null)
            {
                _inlineCustomLabel.BackColor = _pal.CardBg;
                _inlineCustomLabel.ForeColor = _pal.Text;
            }
            if (_inlineCustomHost != null) _inlineCustomHost.ApplyTheme(_pal);
            if (_inlineConfirmBtn != null) _inlineConfirmBtn.ApplyTheme(_pal);
            if (_inlineMatLabel != null) { _inlineMatLabel.BackColor = _pal.CardBg; _inlineMatLabel.ForeColor = _pal.Text; }
            if (_inlineQtyLabel != null) { _inlineQtyLabel.BackColor = _pal.CardBg; _inlineQtyLabel.ForeColor = _pal.Text; }
            if (_inlineCusLabel != null) { _inlineCusLabel.BackColor = _pal.CardBg; _inlineCusLabel.ForeColor = _pal.Text; }
            if (_inlineMatCombo != null) _inlineMatCombo.ApplyTheme(_pal);
            if (_inlineQtyCombo != null) _inlineQtyCombo.ApplyTheme(_pal);
            if (_inlineCusCombo != null) _inlineCusCombo.ApplyTheme(_pal);
            if (_inlineLayoutSaveBtn != null) _inlineLayoutSaveBtn.ApplyTheme(_pal);
            if (_inlineCollapseBtn != null) _inlineCollapseBtn.ApplyTheme(_pal);
            if (_inlineErrorLabel != null)
            {
                _inlineErrorLabel.BackColor = _pal.CardBg;
                _inlineErrorLabel.ForeColor = _pal.Danger;
            }
            if (!string.IsNullOrEmpty(_expandedTaskId))
            {
                UpdatePresetHighlights(_expandedTaskId);
            }
        }

        private void ScrollExpandedIntoView()
        {
            if (_scrollHost == null || _inlinePanel == null || !_inlinePanel.Visible) return;
            try
            {
                _scrollHost.ScrollControlIntoView(_inlinePanel);
            }
            catch (ArgumentException ex)
            {
                System.Diagnostics.Trace.TraceInformation("ScrollExpandedIntoView skipped: " + ex.Message);
            }
        }

        private string GetInlineStr(string key, string fallback)
        {
            object raw;
            if (_inlineSettings != null && _inlineSettings.TryGetValue(key, out raw) && raw != null)
            {
                return Convert.ToString(raw, CultureInfo.InvariantCulture);
            }
            return fallback;
        }
    }
}
