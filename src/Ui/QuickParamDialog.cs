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

        private Panel _cardBorderPanel;
        private Panel _innerPanel;
        private Label _titleLabel;
        private Label _errorLabel;
        private Button _okButton;
        private Button _cancelButton;

        // Inset / Cut controls
        private TextBox _singleValueBox;
        private readonly List<Button> _presetButtons = new List<Button>();

        // Layout controls (material / quantity / customer only)
        private ComboBox _customerCombo;
        private ComboBox _materialCombo;
        private ComboBox _quantityCombo;

        private bool _readyForDeactivate = false;
        private bool _isClosing = false;
        private bool _dismissedByDeactivate = false;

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
            _cardBorderPanel = new Panel();
            _cardBorderPanel.Dock = DockStyle.Fill;
            _cardBorderPanel.Padding = new Padding(1);
            Win32WindowHelper.EnableDoubleBuffer(_cardBorderPanel);

            _innerPanel = new Panel();
            _innerPanel.Dock = DockStyle.Fill;
            _innerPanel.Padding = new Padding(S(12), S(10), S(12), S(10));
            Win32WindowHelper.EnableDoubleBuffer(_innerPanel);

            _cardBorderPanel.Controls.Add(_innerPanel);
            Controls.Add(_cardBorderPanel);

            if (_taskId == "layout")
            {
                BuildLayoutEditor();
                ClientSize = new Size(S(336), S(204));
            }
            else
            {
                BuildSingleValueEditor();
                ClientSize = new Size(S(304), S(186));
            }
        }

        private void BuildSingleValueEditor()
        {
            bool isInset = (_taskId == "inset");
            string titleText = isInset ? "内缩距离（mm，> 0）" : "切割留量（mm，正/负/0）";
            string[] presets = isInset
                ? new string[] { "0.5", "0.8", "1.0", "1.2", "1.5", "2.0" }
                : new string[] { "0", "0.3", "0.5", "0.8", "1.0", "1.5" };
            string currentVal = isInset
                ? GetSettingString("inset_dist", SettingsSchema.INSET_DEFAULT_MM)
                : GetSettingString("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM);

            _titleLabel = new Label();
            _titleLabel.SetBounds(S(12), S(10), S(278), S(22));
            _titleLabel.Text = titleText;
            _titleLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _innerPanel.Controls.Add(_titleLabel);

            _presetButtons.Clear();
            int cols = 3;
            int btnW = S(88);
            int btnH = S(28);
            int gapX = S(6);
            int gapY = S(6);
            for (int i = 0; i < presets.Length; i++)
            {
                string pval = presets[i];
                Button btn = new Button();
                btn.Text = pval + " mm";
                btn.Tag = pval;
                btn.FlatStyle = FlatStyle.Flat;
                btn.FlatAppearance.BorderSize = 1;
                btn.Cursor = Cursors.Hand;
                btn.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
                int c = i % cols;
                int r = i / cols;
                btn.SetBounds(S(12) + c * (btnW + gapX), S(38) + r * (btnH + gapY), btnW, btnH);
                btn.Click += OnPresetButtonClick;
                _presetButtons.Add(btn);
                _innerPanel.Controls.Add(btn);
            }

            Label customLbl = new Label();
            customLbl.Text = "自定义：";
            customLbl.SetBounds(S(12), S(112), S(62), S(26));
            customLbl.TextAlign = ContentAlignment.MiddleLeft;
            customLbl.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            _innerPanel.Controls.Add(customLbl);

            _singleValueBox = new TextBox();
            _singleValueBox.Text = currentVal;
            _singleValueBox.SetBounds(S(74), S(113), S(98), S(24));
            _singleValueBox.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
            _singleValueBox.SelectAll();
            _innerPanel.Controls.Add(_singleValueBox);

            _okButton = new Button();
            _okButton.Text = "确定";
            _okButton.FlatStyle = FlatStyle.Flat;
            _okButton.FlatAppearance.BorderSize = 0;
            _okButton.Cursor = Cursors.Hand;
            _okButton.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _okButton.SetBounds(S(180), S(112), S(52), S(26));
            _okButton.Click += delegate { CommitAndClose(); };
            _innerPanel.Controls.Add(_okButton);

            _cancelButton = new Button();
            _cancelButton.Text = "取消";
            _cancelButton.FlatStyle = FlatStyle.Flat;
            _cancelButton.FlatAppearance.BorderSize = 1;
            _cancelButton.Cursor = Cursors.Hand;
            _cancelButton.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            _cancelButton.SetBounds(S(238), S(112), S(52), S(26));
            _cancelButton.Click += delegate { CancelAndClose(); };
            _innerPanel.Controls.Add(_cancelButton);

            _errorLabel = new Label();
            _errorLabel.SetBounds(S(12), S(144), S(278), S(34));
            _errorLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _errorLabel.Visible = false;
            _innerPanel.Controls.Add(_errorLabel);
        }

        private void BuildLayoutEditor()
        {
            _titleLabel = new Label();
            _titleLabel.SetBounds(S(12), S(10), S(310), S(22));
            _titleLabel.Text = "排版对齐快捷选项（材质 / 数量 / 客户）";
            _titleLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _innerPanel.Controls.Add(_titleLabel);

            int y = 40;

            _innerPanel.Controls.Add(MakeSmallLabel("材质：", 12, y, 50, 24));
            _materialCombo = MakeMetaCombo("layout_materials_list", "layout_material", 64, y + 1, 258);
            _innerPanel.Controls.Add(_materialCombo);
            y += 34;

            _innerPanel.Controls.Add(MakeSmallLabel("数量：", 12, y, 50, 24));
            _quantityCombo = MakeMetaCombo("layout_quantities_list", "layout_quantity", 64, y + 1, 258);
            _innerPanel.Controls.Add(_quantityCombo);
            y += 34;

            _innerPanel.Controls.Add(MakeSmallLabel("客户：", 12, y, 50, 24));
            _customerCombo = MakeMetaCombo("layout_customers_list", "layout_customer", 64, y + 1, 258);
            _innerPanel.Controls.Add(_customerCombo);
            y += 32;

            _errorLabel = new Label();
            _errorLabel.SetBounds(S(12), S(y), S(310), S(20));
            _errorLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _errorLabel.Visible = false;
            _innerPanel.Controls.Add(_errorLabel);
            y += 22;

            _okButton = new Button();
            _okButton.Text = "确定并保存";
            _okButton.FlatStyle = FlatStyle.Flat;
            _okButton.FlatAppearance.BorderSize = 0;
            _okButton.Cursor = Cursors.Hand;
            _okButton.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _okButton.SetBounds(S(152), S(y), S(98), S(30));
            _okButton.Click += delegate { CommitAndClose(); };
            _innerPanel.Controls.Add(_okButton);

            _cancelButton = new Button();
            _cancelButton.Text = "取消";
            _cancelButton.FlatStyle = FlatStyle.Flat;
            _cancelButton.FlatAppearance.BorderSize = 1;
            _cancelButton.Cursor = Cursors.Hand;
            _cancelButton.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            _cancelButton.SetBounds(S(258), S(y), S(64), S(30));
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

        private ComboBox MakeMetaCombo(string listKey, string valueKey, int x, int y, int w)
        {
            ComboBox cb = new ComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDown;
            cb.SetBounds(S(x), S(y), S(w), S(23));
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
            Button btn = sender as Button;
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
            _pal = palette != null ? palette : ThemePalette.Current;
            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    BackColor = _pal.CardBg;
                    _cardBorderPanel.BackColor = _pal.CardHoverBorder;
                    _innerPanel.BackColor = _pal.CardBg;
                    if (_titleLabel != null) _titleLabel.ForeColor = _pal.Text;
                    if (_errorLabel != null) _errorLabel.ForeColor = _pal.Danger;

                    ApplyChildColors(_innerPanel);

                    string curSingle = _singleValueBox != null ? (_singleValueBox.Text ?? "").Trim() : "";
                    for (int i = 0; i < _presetButtons.Count; i++)
                    {
                        Button b = _presetButtons[i];
                        bool isCur = ((b.Tag as string) == curSingle);
                        b.BackColor = isCur ? _pal.EditPillBg : _pal.QChipBg;
                        b.ForeColor = isCur ? _pal.EditPillFg : _pal.QChipFg;
                        b.FlatAppearance.BorderColor = isCur ? _pal.EditPillBg : _pal.QChipBorder;
                    }
                    if (_okButton != null)
                    {
                        _okButton.BackColor = _pal.EditPillBg;
                        _okButton.ForeColor = _pal.EditPillFg;
                    }
                    if (_cancelButton != null)
                    {
                        _cancelButton.BackColor = _pal.SurfaceAlt;
                        _cancelButton.ForeColor = _pal.TextSecondary;
                        _cancelButton.FlatAppearance.BorderColor = _pal.CardBorder;
                    }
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
                else if (c is TextBox || c is ComboBox)
                {
                    c.BackColor = _pal.InputBg;
                    c.ForeColor = _pal.InputFg;
                }
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (GraphicsPath path = VectorIcons.CreateRoundedRectPath(
                new RectangleF(0.5f, 0.5f, Width - 1.0f, Height - 1.0f), 4.0f * _dpiScale))
            using (Pen pen = new Pen(_pal.CardHoverBorder, 1.0f))
            {
                e.Graphics.DrawPath(pen, path);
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
