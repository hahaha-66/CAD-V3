using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    /// <summary>
    /// Event arguments emitted when QuickParamDialog saves updated task parameters.
    /// </summary>
    public sealed class QuickParamSavedEventArgs : EventArgs
    {
        public readonly string TaskId;
        public readonly Dictionary<string, object> UpdatedValues;

        public QuickParamSavedEventArgs(string taskId, Dictionary<string, object> updatedValues)
        {
            TaskId = taskId ?? "";
            UpdatedValues = updatedValues != null
                ? new Dictionary<string, object>(updatedValues, StringComparer.Ordinal)
                : new Dictionary<string, object>(StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Anchored quick-parameter popover dialog for task cards 2 (inset), 3 (cut), and 5 (layout).
    /// Allows immediate editing, preset picking, validation, and saving without opening full settings.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class QuickParamDialog : Form
    {
        private readonly string _taskId;
        private readonly Dictionary<string, object> _sourceSettings;
        private readonly Rectangle _anchorScreenBounds;
        private readonly float _dpiScale;
        private ThemePalette _pal;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        private Panel _innerPanel;
        private Label _titleLabel;
        private Label _errorLabel;
        private RoundedButton _okButton;
        private RoundedButton _cancelButton;

        // Inset / Cut controls
        private ModernTextBoxHost _singleValueHost;
        private TextBox _singleValueBox;
        private readonly List<RoundedButton> _presetButtons = new List<RoundedButton>();

        // Layout controls (material / quantity / customer only)
        private ModernComboBox _customerCombo;
        private ModernComboBox _materialCombo;
        private ModernComboBox _quantityCombo;

        private bool _readyForDeactivate = false;
        private bool _isClosing = false;
        private bool _dismissedByDeactivate = false;
        private bool _themeDirty;

        private Dictionary<string, object> _appliedValues = new Dictionary<string, object>(StringComparer.Ordinal);

        public event EventHandler<QuickParamSavedEventArgs> ParamsSaved;

        public QuickParamDialog(
            string taskId,
            Dictionary<string, object> settings,
            Rectangle anchorScreenBounds)
        {
            _taskId = NormalizeTaskId(taskId);
            _sourceSettings = settings != null
                ? new Dictionary<string, object>(settings, StringComparer.Ordinal)
                : SettingsSchema.DefaultGuiSettings();
            _anchorScreenBounds = anchorScreenBounds;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _pal = ThemePalette.Current;

            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildUi();
            ApplyTheme(_pal);
            PositionNearAnchor();

            KeyDown += OnDialogKeyDown;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
        }

        public string TaskId
        {
            get { return _taskId; }
        }

        public Dictionary<string, object> AppliedValues
        {
            get { return new Dictionary<string, object>(_appliedValues, StringComparer.Ordinal); }
        }

        public bool DismissedByDeactivate
        {
            get { return _dismissedByDeactivate; }
        }

        public bool ReadyForDeactivate
        {
            get { return _readyForDeactivate; }
        }

        private static string NormalizeTaskId(string taskId)
        {
            string key = (taskId ?? "").Trim().ToLowerInvariant();
            if (key == "inset" || key == "cut" || key == "layout")
            {
                return key;
            }
            return "inset";
        }

        private string GetSettingString(string key, string fallback)
        {
            object raw;
            if (_sourceSettings.TryGetValue(key, out raw) && raw != null)
            {
                return Convert.ToString(raw, CultureInfo.InvariantCulture);
            }
            return fallback;
        }

        private void BuildUi()
        {
            Padding = new Padding(S(2));
            _innerPanel = new Panel();
            _innerPanel.Dock = DockStyle.Fill;
            Win32WindowHelper.EnableDoubleBuffer(_innerPanel);
            Controls.Add(_innerPanel);

            if (_taskId == "layout")
            {
                BuildLayoutEditor();
                ClientSize = new Size(S(344), S(214));
            }
            else
            {
                int singleW = BuildSingleValueEditor();
                ClientSize = new Size(singleW, S(196));
            }
        }

        private int BuildSingleValueEditor()
        {
            bool isInset = (_taskId == "inset");
            string titleText = isInset ? "内缩距离（mm，> 0）" : "切割留量（mm，正/负/0）";
            string[] presets = isInset
                ? new string[] { "0.5", "0.8", "1.0", "1.2", "1.5", "2.0" }
                : new string[] { "0", "0.3", "0.5", "0.8", "1.0", "1.5" };
            string currentVal = isInset
                ? GetSettingString("inset_dist", SettingsSchema.INSET_DEFAULT_MM)
                : GetSettingString("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM);

            Label customLbl = new Label();
            customLbl.Text = "自定义：";
            customLbl.TextAlign = ContentAlignment.MiddleLeft;
            customLbl.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            int customW = Math.Max(S(72), TextRenderer.MeasureText(customLbl.Text, customLbl.Font).Width + S(4));
            customLbl.SetBounds(S(14), S(116), customW, S(30));

            int singleX = S(14) + customW + S(4);
            int singleW = S(104);
            int okX = singleX + singleW + S(6);
            int okW = S(54);
            int cancelX = okX + okW + S(6);
            int cancelW = S(54);
            int contentRight = Math.Max(S(314), cancelX + cancelW);
            int contentW = contentRight - S(14);

            _titleLabel = new Label();
            _titleLabel.SetBounds(S(14), S(10), contentW, S(22));
            _titleLabel.Text = titleText;
            _titleLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _innerPanel.Controls.Add(_titleLabel);

            _presetButtons.Clear();
            int cols = 3;
            int gapX = S(6);
            int gapY = S(6);
            int btnW = (contentW - gapX * (cols - 1)) / cols;
            int btnH = S(30);
            for (int i = 0; i < presets.Length; i++)
            {
                string pval = presets[i];
                RoundedButton btn = new RoundedButton();
                btn.Text = pval + " mm";
                btn.Tag = pval;
                btn.CornerRadius = S(6);
                btn.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
                int c = i % cols;
                int r = i / cols;
                btn.SetBounds(S(14) + c * (btnW + gapX), S(38) + r * (btnH + gapY), btnW, btnH);
                btn.Click += OnPresetButtonClick;
                _presetButtons.Add(btn);
                _innerPanel.Controls.Add(btn);
            }

            _innerPanel.Controls.Add(customLbl);

            _singleValueHost = new ModernTextBoxHost();
            _singleValueHost.CornerRadius = S(6);
            _singleValueHost.UnitText = "mm";
            _singleValueHost.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _singleValueHost.SetBounds(singleX, S(116), singleW, S(30));
            _singleValueBox = _singleValueHost.InnerTextBox;
            _singleValueBox.Text = currentVal;
            _singleValueBox.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
            _singleValueBox.SelectAll();
            _innerPanel.Controls.Add(_singleValueHost);

            _okButton = new RoundedButton();
            _okButton.Text = "确定";
            _okButton.Variant = UiButtonVariant.Primary;
            _okButton.CornerRadius = S(6);
            _okButton.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
            _okButton.SetBounds(okX, S(116), okW, S(30));
            _okButton.Click += delegate { CommitAndClose(); };
            _innerPanel.Controls.Add(_okButton);

            _cancelButton = new RoundedButton();
            _cancelButton.Text = "取消";
            _cancelButton.Variant = UiButtonVariant.Secondary;
            _cancelButton.CornerRadius = S(6);
            _cancelButton.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            _cancelButton.SetBounds(cancelX, S(116), cancelW, S(30));
            _cancelButton.Click += delegate { CancelAndClose(); };
            _innerPanel.Controls.Add(_cancelButton);

            _errorLabel = new Label();
            _errorLabel.SetBounds(S(14), S(152), contentW, S(32));
            _errorLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _errorLabel.Visible = false;
            _innerPanel.Controls.Add(_errorLabel);

            return contentRight + S(18);
        }

        private void BuildLayoutEditor()
        {
            _titleLabel = new Label();
            _titleLabel.SetBounds(S(14), S(10), S(312), S(22));
            _titleLabel.Text = "排版对齐快捷选项（材质 / 数量 / 客户）";
            _titleLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _innerPanel.Controls.Add(_titleLabel);

            int y = 40;

            _innerPanel.Controls.Add(MakeSmallLabel("材质：", 14, y, 50, 28));
            _materialCombo = MakeMetaCombo("layout_materials_list", "layout_material", 66, y, 260);
            _innerPanel.Controls.Add(_materialCombo);
            y += 36;

            _innerPanel.Controls.Add(MakeSmallLabel("数量：", 14, y, 50, 28));
            _quantityCombo = MakeMetaCombo("layout_quantities_list", "layout_quantity", 66, y, 260);
            _innerPanel.Controls.Add(_quantityCombo);
            y += 36;

            _innerPanel.Controls.Add(MakeSmallLabel("客户：", 14, y, 50, 28));
            _customerCombo = MakeMetaCombo("layout_customers_list", "layout_customer", 66, y, 260);
            _innerPanel.Controls.Add(_customerCombo);
            y += 34;

            _errorLabel = new Label();
            _errorLabel.SetBounds(S(14), S(y), S(312), S(18));
            _errorLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _errorLabel.Visible = false;
            _innerPanel.Controls.Add(_errorLabel);
            y += 22;

            _okButton = new RoundedButton();
            _okButton.Text = "确定并保存";
            _okButton.Variant = UiButtonVariant.Primary;
            _okButton.CornerRadius = S(6);
            _okButton.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
            _okButton.SetBounds(S(154), S(y), S(100), S(30));
            _okButton.Click += delegate { CommitAndClose(); };
            _innerPanel.Controls.Add(_okButton);

            _cancelButton = new RoundedButton();
            _cancelButton.Text = "取消";
            _cancelButton.Variant = UiButtonVariant.Secondary;
            _cancelButton.CornerRadius = S(6);
            _cancelButton.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            _cancelButton.SetBounds(S(262), S(y), S(64), S(30));
            _cancelButton.Click += delegate { CancelAndClose(); };
            _innerPanel.Controls.Add(_cancelButton);
        }

        private Label MakeSmallLabel(string text, int x, int y, int w, int h)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.SetBounds(S(x), S(y), S(w), S(h));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            return lbl;
        }

        private ModernComboBox MakeMetaCombo(string listKey, string valueKey, int x, int y, int w)
        {
            ModernComboBox cb = new ModernComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDown;
            cb.ItemHeight = S(22);
            cb.SetBounds(S(x), S(y), S(w), S(28));
            cb.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            cb.Items.Add(SettingsSchema.LAYOUT_META_NONE_LABEL);
            object rawList;
            if (_sourceSettings.TryGetValue(listKey, out rawList) && rawList is System.Collections.IList)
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
            string cur = SettingsSchema.NormalizeLayoutMetaValue(GetSettingString(valueKey, ""));
            cb.Text = cur.Length > 0 ? cur : SettingsSchema.LAYOUT_META_NONE_LABEL;
            return cb;
        }

        private void OnPresetButtonClick(object sender, EventArgs e)
        {
            RoundedButton btn = sender as RoundedButton;
            if (btn == null || _singleValueBox == null) return;
            string pval = btn.Tag as string;
            if (string.IsNullOrEmpty(pval)) return;
            _singleValueBox.Text = pval;
            CommitAndClose();
        }

        private bool IsAnyComboDroppedDown()
        {
            if (_materialCombo != null && _materialCombo.DroppedDown) return true;
            if (_quantityCombo != null && _quantityCombo.DroppedDown) return true;
            if (_customerCombo != null && _customerCombo.DroppedDown) return true;
            return false;
        }

        private void OnDialogKeyDown(object sender, KeyEventArgs e)
        {
            if (IsAnyComboDroppedDown()) return;
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CancelAndClose();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                CommitAndClose();
            }
        }

        /// <summary>
        /// Validates input values without closing the dialog. Useful for offscreen verification.
        /// </summary>
        public bool TryValidateAndBuildValues(out Dictionary<string, object> result, out string errorMessage)
        {
            result = new Dictionary<string, object>(StringComparer.Ordinal);
            errorMessage = "";

            if (_taskId == "inset")
            {
                try
                {
                    double val = SettingsSchema.NormalizeInsetMm(_singleValueBox.Text);
                    result["inset_dist"] = val.ToString("0.####", CultureInfo.InvariantCulture);
                    return true;
                }
                catch (ArgumentException ex)
                {
                    errorMessage = ChineseErrorFormatter.Format("", ex);
                    return false;
                }
            }

            if (_taskId == "cut")
            {
                try
                {
                    double val = SettingsSchema.NormalizeCutOverMm(_singleValueBox.Text);
                    result["cut_over_mm"] = val.ToString("G", CultureInfo.InvariantCulture);
                    return true;
                }
                catch (ArgumentException ex)
                {
                    errorMessage = ChineseErrorFormatter.Format("", ex);
                    return false;
                }
            }

            // Layout quick options: only material / quantity / customer
            result["layout_material"] = SettingsSchema.NormalizeLayoutMetaValue(_materialCombo.Text);
            result["layout_quantity"] = SettingsSchema.NormalizeLayoutMetaValue(_quantityCombo.Text);
            result["layout_customer"] = SettingsSchema.NormalizeLayoutMetaValue(_customerCombo.Text);
            return true;
        }

        private void ShowError(string msg)
        {
            _errorLabel.Text = msg ?? "";
            _errorLabel.Visible = !string.IsNullOrEmpty(msg);
        }

        public bool CommitAndClose()
        {
            if (_isClosing) return false;
            Dictionary<string, object> updated;
            string error;
            if (!TryValidateAndBuildValues(out updated, out error))
            {
                ShowError(error);
                if (_singleValueBox != null)
                {
                    _singleValueBox.Focus();
                    _singleValueBox.SelectAll();
                }
                return false;
            }
            _isClosing = true;
            ShowError("");
            _appliedValues = updated;
            EventHandler<QuickParamSavedEventArgs> handler = ParamsSaved;
            if (handler != null)
            {
                handler(this, new QuickParamSavedEventArgs(_taskId, updated));
            }
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        public void DismissOnOutsideClick()
        {
            if (_isClosing) return;
            _dismissedByDeactivate = true;
            CancelAndClose();
        }

        private void CancelAndClose()
        {
            if (_isClosing) return;
            _isClosing = true;
            DialogResult = DialogResult.Cancel;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _readyForDeactivate = true;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_readyForDeactivate && !_isClosing && !IsAnyComboDroppedDown())
            {
                DismissOnOutsideClick();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _isClosing = true;
            base.OnFormClosing(e);
        }

        private void PositionNearAnchor()
        {
            Rectangle wa = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1024, 728);
            if (!_anchorScreenBounds.IsEmpty)
            {
                Screen scr = Screen.FromRectangle(_anchorScreenBounds);
                if (scr != null) wa = scr.WorkingArea;
            }

            int x;
            int y;
            if (!_anchorScreenBounds.IsEmpty)
            {
                x = _anchorScreenBounds.Left + (_anchorScreenBounds.Width - Width) / 2;
                y = _anchorScreenBounds.Top - Height - 6;
                if (y < wa.Top)
                {
                    y = _anchorScreenBounds.Bottom + 6;
                }
            }
            else
            {
                x = wa.Left + (wa.Width - Width) / 2;
                y = wa.Top + (wa.Height - Height) / 2;
            }

            if (x + Width > wa.Right) x = wa.Right - Width - 4;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height - 4;
            if (x < wa.Left) x = wa.Left + 4;
            if (y < wa.Top) y = wa.Top + 4;
            Location = new Point(x, y);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _themeDirty = false;
            _pal = palette != null ? palette : ThemePalette.Current;
            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    BackColor = _pal.CardBg;
                    _innerPanel.BackColor = _pal.CardBg;
                    if (_titleLabel != null)
                    {
                        _titleLabel.BackColor = _pal.CardBg;
                        _titleLabel.ForeColor = _pal.Text;
                    }
                    if (_errorLabel != null)
                    {
                        _errorLabel.BackColor = _pal.CardBg;
                        _errorLabel.ForeColor = _pal.Danger;
                    }

                    ApplyChildColors(_innerPanel);
                    if (_singleValueHost != null) _singleValueHost.ApplyTheme(_pal);

                    string curSingle = _singleValueBox != null ? (_singleValueBox.Text ?? "").Trim() : "";
                    for (int i = 0; i < _presetButtons.Count; i++)
                    {
                        RoundedButton b = _presetButtons[i];
                        bool isCur = ((b.Tag as string) == curSingle);
                        b.Variant = isCur ? UiButtonVariant.Soft : UiButtonVariant.Secondary;
                        b.ApplyTheme(_pal);
                    }
                    if (_okButton != null)
                    {
                        _okButton.Variant = UiButtonVariant.Primary;
                        _okButton.ApplyTheme(_pal);
                    }
                    if (_cancelButton != null)
                    {
                        _cancelButton.Variant = UiButtonVariant.Secondary;
                        _cancelButton.ApplyTheme(_pal);
                    }
                    Invalidate();
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void ApplyChildColors(Control parent)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                if (c is Label && c != _errorLabel && c != _titleLabel)
                {
                    c.BackColor = _pal.CardBg;
                    c.ForeColor = _pal.TextSecondary;
                }
                else if (c is ModernComboBox)
                {
                    ((ModernComboBox)c).ApplyTheme(_pal);
                }
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _themeDirty && !IsDisposed)
            {
                _themeDirty = false;
                ApplyTheme(ThemePalette.Current);
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (!IsHandleCreated)
            {
                _themeDirty = true;
                return;
            }
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                if (!Visible || !IsHandleCreated)
                {
                    _themeDirty = true;
                    return;
                }
                ApplyTheme(ThemePalette.Current);
            });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                using (SolidBrush bg = new SolidBrush(_pal.Bg))
                {
                    g.FillRectangle(bg, ClientRectangle);
                }
                Rectangle frame = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                UiDrawHelper.FillRoundedRect(g, _pal.CardBg, frame, S(9));
                UiDrawHelper.DrawRoundedRect(g, _pal.BorderStrong, frame, S(9), 1.0f);
            }
            finally
            {
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
            }
            base.Dispose(disposing);
        }
    }
}
