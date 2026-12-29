using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private Dictionary<string, object> _inlineSettings = SettingsSchema.DefaultGuiSettings();
        private string _expandedTaskId = null;
        private Panel _inlinePanel;
        private bool _inlineHasBottomDivider = true;
        private Label _inlineErrorLabel;

        // Inset / Cut controls (no preset buttons)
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
            FocusInlinePrimaryInput();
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
            if (_runningTaskId == null && IsHandleCreated && Visible)
            {
                if (CanFocus)
                {
                    Focus();
                }
                else
                {
                    Form host = FindForm();
                    if (host != null && !host.IsDisposed && host.CanFocus) host.Focus();
                }
            }
        }

        private void FocusInlinePrimaryInput()
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed || !_inlinePanel.Visible) return;
            if (!IsHandleCreated || !Visible) return;
            if (_inlineCustomBox != null && !_inlineCustomBox.IsDisposed && _inlineCustomBox.CanFocus)
            {
                _inlineCustomBox.Focus();
                _inlineCustomBox.SelectAll();
            }
            else if (_inlineMatCombo != null && !_inlineMatCombo.IsDisposed && _inlineMatCombo.CanFocus)
            {
                _inlineMatCombo.Focus();
            }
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
            _inlinePanel = new Panel();
            _inlinePanel.BackColor = _pal.RailBg;
            _inlinePanel.Visible = false;
            _inlinePanel.Paint += OnInlinePanelPaint;
            _inlinePanel.Resize += delegate { LayoutInlineEditorControls(); };
            _inlinePanel.MouseWheel += OnChildMouseWheel;
            Win32WindowHelper.EnableDoubleBuffer(_inlinePanel);
            if (_coreGroupCard != null && !_coreGroupCard.IsDisposed)
            {
                _coreGroupCard.Controls.Add(_inlinePanel);
            }
            else
            {
                _scrollHost.Controls.Add(_inlinePanel);
            }
        }

        private void OnInlinePanelPaint(object sender, PaintEventArgs e)
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed) return;
            Graphics g = e.Graphics;
            using (SolidBrush br = new SolidBrush(_pal.RailBg))
            {
                g.FillRectangle(br, _inlinePanel.ClientRectangle);
            }
            using (Pen pen = new Pen(_pal.Divider, 1.0f))
            {
                g.DrawLine(pen, 0, 0, _inlinePanel.Width - 1, 0);
                if (_inlineHasBottomDivider && _inlinePanel.Height > 1)
                {
                    g.DrawLine(pen, 0, _inlinePanel.Height - 1, _inlinePanel.Width - 1, _inlinePanel.Height - 1);
                }
            }
            int barW = Math.Max(2, S(3));
            int barPadY = S(6);
            int barH = _inlinePanel.Height - barPadY * 2;
            if (barH > 4)
            {
                Rectangle barRect = new Rectangle(S(2), barPadY, barW, barH);
                SmoothingMode oldSmooth = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                try
                {
                    UiDrawHelper.FillRoundedRect(g, _pal.BrandBlue, barRect, 1);
                }
                finally
                {
                    g.SmoothingMode = oldSmooth;
                }
            }
        }

        private void ClearInlinePanelControls()
        {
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
            // Returned Font objects are owned by ThemePalette's process-wide cache; do not Dispose them.
            _inlineBtnFont = ThemePalette.CreateFont("small", FontStyle.Bold);
            _inlineLblFont = ThemePalette.CreateFont("small", FontStyle.Regular);
            _inlineErrFont = ThemePalette.CreateFont("small", FontStyle.Regular);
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
                    string capturedTask = taskId;
                    string fieldText = (taskId == "inset") ? "内缩距离" : "切割留量";
                    _inlineCustomLabel = MakeInlineLabel(fieldText, lblFont);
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
                _inlineErrorLabel.BackColor = _pal.RailBg;
                _inlineErrorLabel.TextAlign = ContentAlignment.MiddleLeft;
                _inlineErrorLabel.AutoEllipsis = true;
                _inlineErrorLabel.Visible = false;
                _inlinePanel.Controls.Add(_inlineErrorLabel);

                ApplyInlinePanelTheme();
                WireInlineWheelHandlers(_inlinePanel);
                PopulateInlineEditorValues(taskId);
                LayoutInlineEditorControls();
            }
            finally
            {
                _inlinePanel.ResumeLayout(false);
            }
        }

        private void WireInlineWheelHandlers(Control parent)
        {
            if (parent == null || parent.IsDisposed) return;
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control child = parent.Controls[i];
                if (child is ComboBox) continue;
                child.MouseWheel += OnChildMouseWheel;
                if (child.HasChildren)
                {
                    WireInlineWheelHandlers(child);
                }
            }
        }

        private bool ShouldSkipWheelForCombo(object sender)
        {
            if (sender is ComboBox && ((ComboBox)sender).DroppedDown) return true;
            if (IsAnyInlineComboDroppedDown()) return true;
            Control active = ActiveControl;
            while (active is ContainerControl)
            {
                ContainerControl cc = (ContainerControl)active;
                if (cc.ActiveControl == null) break;
                active = cc.ActiveControl;
            }
            if (active is ComboBox && ((ComboBox)active).DroppedDown) return true;
            return false;
        }

        private bool IsAnyInlineComboDroppedDown()
        {
            if (_inlineMatCombo != null && !_inlineMatCombo.IsDisposed && _inlineMatCombo.DroppedDown) return true;
            if (_inlineQtyCombo != null && !_inlineQtyCombo.IsDisposed && _inlineQtyCombo.DroppedDown) return true;
            if (_inlineCusCombo != null && !_inlineCusCombo.IsDisposed && _inlineCusCombo.DroppedDown) return true;
            return false;
        }

        private Label MakeInlineLabel(string text, Font font)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = font;
            lbl.ForeColor = _pal.TextSecondary;
            lbl.BackColor = _pal.RailBg;
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.AutoEllipsis = true;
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
            int padY = S(8);
            int gap = S(6);
            int errH = (_inlineErrorLabel != null && _inlineErrorLabel.Visible) ? S(22) : 0;
            if (_expandedTaskId == "layout")
            {
                int rowH = S(GetTierPx(28, 30, 34));
                int btnH = S(GetTierPx(28, 30, 34));
                return padY * 2 + rowH * 3 + gap * 3 + btnH + (errH > 0 ? errH + S(4) : 0);
            }
            int customH = S(GetTierPx(28, 30, 34));
            return padY * 2 + customH + (errH > 0 ? errH + S(4) : 0);
        }

        private void LayoutInlineEditorControls()
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed || string.IsNullOrEmpty(_expandedTaskId)) return;
            int w = _inlinePanel.ClientSize.Width;
            if (w < S(120)) return;
            int padX = S(10);
            int padY = S(8);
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

                int btnH = S(GetTierPx(28, 30, 34));
                int saveW = Math.Max(S(84), (innerW - gap) * 6 / 10);
                int closeW = innerW - gap - saveW;
                _inlineLayoutSaveBtn.SetBounds(padX, y, saveW, btnH);
                _inlineCollapseBtn.SetBounds(padX + saveW + gap, y, closeW, btnH);
                y += btnH;
            }
            else if (_inlineCustomHost != null)
            {
                int customH = S(GetTierPx(28, 30, 34));
                int lblW = S(GetTierPx(56, 60, 68));
                int okW = S(GetTierPx(50, 54, 60));
                int boxW = Math.Max(S(64), innerW - lblW - okW - gap * 2);
                _inlineCustomLabel.SetBounds(padX, y, lblW, customH);
                _inlineCustomHost.SetBounds(padX + lblW + gap, y, boxW, customH);
                _inlineConfirmBtn.SetBounds(padX + lblW + gap + boxW + gap, y, okW, customH);
                y += customH;
            }

            if (_inlineErrorLabel != null && _inlineErrorLabel.Visible)
            {
                _inlineErrorLabel.SetBounds(padX, y + S(4), innerW, S(22));
            }
        }

        private void ApplyInlinePanelTheme()
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed) return;
            _inlinePanel.BackColor = _pal.RailBg;
            _inlinePanel.Invalidate();
            if (_inlineCustomLabel != null)
            {
                _inlineCustomLabel.BackColor = _pal.RailBg;
                _inlineCustomLabel.ForeColor = _pal.TextSecondary;
            }
            if (_inlineCustomHost != null) _inlineCustomHost.ApplyTheme(_pal);
            if (_inlineConfirmBtn != null) _inlineConfirmBtn.ApplyTheme(_pal);
            if (_inlineMatLabel != null) { _inlineMatLabel.BackColor = _pal.RailBg; _inlineMatLabel.ForeColor = _pal.TextSecondary; }
            if (_inlineQtyLabel != null) { _inlineQtyLabel.BackColor = _pal.RailBg; _inlineQtyLabel.ForeColor = _pal.TextSecondary; }
            if (_inlineCusLabel != null) { _inlineCusLabel.BackColor = _pal.RailBg; _inlineCusLabel.ForeColor = _pal.TextSecondary; }
            if (_inlineMatCombo != null) _inlineMatCombo.ApplyTheme(_pal);
            if (_inlineQtyCombo != null) _inlineQtyCombo.ApplyTheme(_pal);
            if (_inlineCusCombo != null) _inlineCusCombo.ApplyTheme(_pal);
            if (_inlineLayoutSaveBtn != null) _inlineLayoutSaveBtn.ApplyTheme(_pal);
            if (_inlineCollapseBtn != null) _inlineCollapseBtn.ApplyTheme(_pal);
            if (_inlineErrorLabel != null)
            {
                _inlineErrorLabel.BackColor = _pal.RailBg;
                _inlineErrorLabel.ForeColor = _pal.Danger;
            }
        }

        private void ScrollExpandedIntoView()
        {
            if (_inlinePanel == null || _inlinePanel.IsDisposed || !_inlinePanel.Visible) return;
            ScrollRangeIntoView(_inlinePanel.Parent, _inlinePanel.Top, _inlinePanel.Top + _inlinePanel.Height);
        }

        private void ScrollRowIntoView(string taskId)
        {
            TaskRowControl row;
            if (string.IsNullOrEmpty(taskId) || !_rowsById.TryGetValue(taskId, out row)) return;
            ScrollRangeIntoView(row.Parent, row.Top, row.Top + row.Height);
        }

        private void ScrollRangeIntoView(Control parentCard, int topInCard, int bottomInCard)
        {
            if (_scrollHost == null || _scrollHost.IsDisposed || parentCard == null || _maxScrollY <= 0) return;
            int topInHost = parentCard.Top + topInCard;
            int bottomInHost = parentCard.Top + bottomInCard;
            int viewH = _scrollHost.ClientSize.Height;
            int padY = S(OUTER_PAD_Y);
            int targetOffset = _scrollOffsetY;
            if (bottomInHost + padY > viewH)
            {
                targetOffset += (bottomInHost + padY - viewH);
            }
            else if (topInHost - padY < 0)
            {
                targetOffset += (topInHost - padY);
            }
            if (targetOffset < 0) targetOffset = 0;
            if (targetOffset > _maxScrollY) targetOffset = _maxScrollY;
            if (targetOffset != _scrollOffsetY)
            {
                _scrollOffsetY = targetOffset;
                RelayoutRows();
                _scrollHost.Invalidate();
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
