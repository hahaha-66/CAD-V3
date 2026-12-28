using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    public sealed class JdpaintTemplateSelectedEventArgs : EventArgs
    {
        public readonly string TemplateName;

        public JdpaintTemplateSelectedEventArgs(string templateName)
        {
            TemplateName = templateName ?? "";
        }
    }

    public sealed class JdpaintPositionEventArgs : EventArgs
    {
        public readonly int X;
        public readonly int Y;

        public JdpaintPositionEventArgs(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Compact vertical always-on-top no-focus-steal floating mini card for JDPaint template selection.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/floating_bar.py (837 lines).
    /// Uses WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW + WS_EX_TOPMOST so clicking or showing it
    /// never steals focus from JDPaint 5.21.
    /// Compatible with Windows XP SP3 and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class JdpaintFloatingBarForm : Form
    {
        public const int CARD_WIDTH = 215;
        public const int EXPANDED_HEIGHT = 140;
        public const int COLLAPSED_HEIGHT = 34;
        public const int BODY_PAD_X = 10;
        public const int BODY_PAD_Y = 8;
        public const int SNAP_EDGE_THRESHOLD = 16;

        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags);

        private readonly List<string> _choices = new List<string>();
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private bool _collapsed = false;
        private bool _triggerEnabled = true;
        private bool _triggerPaused = false;
        private string _triggerKey = StartpointClick.DEFAULT_TRIGGER_KEY;
        private string _selectedTemplate = "";
        private bool _suppressComboEvent = false;
        private bool _closeHovered = false;
        private bool _dragging = false;
        private Point _dragStartScreen = Point.Empty;
        private Point _dragStartWindow = Point.Empty;
        private int? _savedX = null;
        private int? _savedY = null;

        private readonly Color _closeHoverBg = ColorTranslator.FromHtml("#FEE2E2");
        private readonly Color _closeHoverFg = ColorTranslator.FromHtml("#DC2626");

        private Panel _accentStrip;
        private Panel _headerPanel;
        private Panel _gripIcon;
        private Label _titleLabel;
        private Label _collapsedBadgeLabel;
        private Panel _collapseBtn;
        private Label _closeBtn;

        private Panel _bodyPanel;
        private Panel _selectorRow;
        private MiniStepButton _prevBtn;
        private Panel _comboWrap;
        private ComboBox _templateCombo;
        private MiniStepButton _nextBtn;
        private Button _applyBtn;
        private Panel _statusBar;
        private Label _statusLabel;
        private Label _triggerLabel;

        public event EventHandler<JdpaintTemplateSelectedEventArgs> TemplateSelected;
        public event EventHandler<JdpaintTemplateSelectedEventArgs> ApplyTemplateRequested;
        public event EventHandler CloseRequested;
        public event EventHandler<JdpaintPositionEventArgs> PositionChanged;
        public event EventHandler CollapsedChanged;

        public JdpaintFloatingBarForm()
            : this(null, null)
        {
        }

        public JdpaintFloatingBarForm(int? savedX, int? savedY)
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _savedX = savedX;
            _savedY = savedY;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = false;
            Size = new Size(S(CARD_WIDTH), S(EXPANDED_HEIGHT));
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildLayout();
            ApplyTheme(_pal);
            UpdateTriggerVisuals();

            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
                return cp;
            }
        }

        public bool IsCollapsed
        {
            get { return _collapsed; }
        }

        public string SelectedTemplate
        {
            get { return _selectedTemplate; }
        }

        public List<string> Choices
        {
            get { return new List<string>(_choices); }
        }

        public bool TriggerEnabled
        {
            get { return _triggerEnabled; }
        }

        public bool TriggerPaused
        {
            get { return _triggerPaused; }
        }

        public string TriggerKey
        {
            get { return _triggerKey; }
        }

        public int? SavedX
        {
            get { return _savedX; }
        }

        public int? SavedY
        {
            get { return _savedY; }
        }

        private void BuildLayout()
        {
            Padding = new Padding(1);

            _accentStrip = new Panel();
            _accentStrip.Dock = DockStyle.Top;
            _accentStrip.Height = S(3);
            _accentStrip.Cursor = Cursors.SizeAll;

            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = S(29);
            _headerPanel.Padding = new Padding(S(6), S(3), S(4), S(2));
            _headerPanel.Cursor = Cursors.SizeAll;
            Win32WindowHelper.EnableDoubleBuffer(_headerPanel);

            int cardW = S(CARD_WIDTH);
            _gripIcon = new Panel();
            _gripIcon.SetBounds(S(6), S(4), S(18), S(22));
            _gripIcon.Cursor = Cursors.SizeAll;
            _gripIcon.Paint += delegate(object s, PaintEventArgs e)
            {
                VectorIcons.DrawUiIcon(e.Graphics, "grip", _gripIcon.Width * 0.5f, _gripIcon.Height * 0.5f, 13.0f * _dpiScale, _pal.Muted, _pal.CardBg, Color.Empty);
            };

            _titleLabel = new Label();
            _titleLabel.Text = "精雕模板";
            _titleLabel.SetBounds(S(26), S(4), S(68), S(22));
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _titleLabel.Cursor = Cursors.SizeAll;

            _collapsedBadgeLabel = new Label();
            _collapsedBadgeLabel.SetBounds(S(94), S(5), S(68), S(20));
            _collapsedBadgeLabel.TextAlign = ContentAlignment.MiddleRight;
            _collapsedBadgeLabel.AutoEllipsis = true;
            _collapsedBadgeLabel.Visible = false;
            _collapsedBadgeLabel.Cursor = Cursors.SizeAll;

            _closeBtn = new Label();
            _closeBtn.Text = "×";
            _closeBtn.SetBounds(cardW - S(28), S(4), S(22), S(21));
            _closeBtn.TextAlign = ContentAlignment.MiddleCenter;
            _closeBtn.Cursor = Cursors.Hand;
            _closeBtn.Click += delegate { HandleCloseRequested(); };
            _closeBtn.MouseEnter += delegate
            {
                _closeHovered = true;
                UpdateCloseButtonVisuals();
            };
            _closeBtn.MouseLeave += delegate
            {
                _closeHovered = false;
                UpdateCloseButtonVisuals();
            };

            _collapseBtn = new Panel();
            _collapseBtn.SetBounds(cardW - S(52), S(4), S(22), S(21));
            _collapseBtn.Cursor = Cursors.Hand;
            _collapseBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                string ico = _collapsed ? "chevron_right" : "chevron_down";
                VectorIcons.DrawUiIcon(e.Graphics, ico, _collapseBtn.Width * 0.5f, _collapseBtn.Height * 0.5f, 11.0f * _dpiScale, _pal.Muted, _pal.CardBg, Color.Empty);
            };
            _collapseBtn.Click += delegate { SetCollapsed(!_collapsed); };

            _headerPanel.Controls.Add(_gripIcon);
            _headerPanel.Controls.Add(_titleLabel);
            _headerPanel.Controls.Add(_collapsedBadgeLabel);
            _headerPanel.Controls.Add(_collapseBtn);
            _headerPanel.Controls.Add(_closeBtn);

            _bodyPanel = new Panel();
            _bodyPanel.Dock = DockStyle.Fill;
            _bodyPanel.Padding = new Padding(S(BODY_PAD_X), S(6), S(BODY_PAD_X), S(BODY_PAD_Y));
            Win32WindowHelper.EnableDoubleBuffer(_bodyPanel);

            int padX = S(BODY_PAD_X);
            int stepW = S(22);
            int contentW = cardW - 2 - padX * 2;

            _selectorRow = new Panel();
            _selectorRow.SetBounds(padX, S(6), contentW, S(30));

            _prevBtn = new MiniStepButton("chevron_left");
            _prevBtn.SetBounds(0, 0, stepW, S(30));
            _prevBtn.Click += delegate { StepChoice(-1); };

            _nextBtn = new MiniStepButton("chevron_right");
            _nextBtn.SetBounds(contentW - stepW, 0, stepW, S(30));
            _nextBtn.Click += delegate { StepChoice(1); };

            _comboWrap = new Panel();
            _comboWrap.SetBounds(stepW + S(3), 0, contentW - (stepW + S(3)) * 2, S(30));
            _comboWrap.Padding = new Padding(1);

            _templateCombo = new ComboBox();
            _templateCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _templateCombo.FlatStyle = FlatStyle.Flat;
            _templateCombo.IntegralHeight = false;
            _templateCombo.MaxDropDownItems = 10;
            _templateCombo.Location = new Point(1, 1);
            _templateCombo.Width = Math.Max(S(40), _comboWrap.Width - 2);
            _templateCombo.SelectedIndexChanged += OnComboSelectedChanged;

            _comboWrap.Controls.Add(_templateCombo);
            _selectorRow.Controls.Add(_prevBtn);
            _selectorRow.Controls.Add(_comboWrap);
            _selectorRow.Controls.Add(_nextBtn);

            _applyBtn = new Button();
            _applyBtn.Text = "一键应用至精雕";
            _applyBtn.SetBounds(padX, S(42), contentW, S(26));
            _applyBtn.FlatStyle = FlatStyle.Flat;
            _applyBtn.FlatAppearance.BorderSize = 1;
            _applyBtn.Cursor = Cursors.Hand;
            _applyBtn.Click += delegate { RaiseApplyRequested(); };

            _statusBar = new Panel();
            _statusBar.SetBounds(padX, S(74), contentW, S(24));
            _statusBar.Padding = new Padding(S(6), 0, S(6), 0);
            _statusBar.Cursor = Cursors.SizeAll;

            _statusLabel = new Label();
            _statusLabel.Dock = DockStyle.Left;
            _statusLabel.Width = S(92);
            _statusLabel.Text = "● 就绪";
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Cursor = Cursors.SizeAll;

            _triggerLabel = new Label();
            _triggerLabel.Dock = DockStyle.Fill;
            _triggerLabel.Text = "Alt+左键";
            _triggerLabel.TextAlign = ContentAlignment.MiddleRight;
            _triggerLabel.Cursor = Cursors.SizeAll;

            _statusBar.Controls.Add(_triggerLabel);
            _statusBar.Controls.Add(_statusLabel);

            _bodyPanel.Controls.Add(_selectorRow);
            _bodyPanel.Controls.Add(_applyBtn);
            _bodyPanel.Controls.Add(_statusBar);

            Controls.Add(_bodyPanel);
            Controls.Add(_headerPanel);
            Controls.Add(_accentStrip);

            AttachDragHandlers(_accentStrip);
            AttachDragHandlers(_headerPanel);
            AttachDragHandlers(_gripIcon);
            AttachDragHandlers(_titleLabel);
            AttachDragHandlers(_collapsedBadgeLabel);
            AttachDragHandlers(_bodyPanel);
            AttachDragHandlers(_statusBar);
            AttachDragHandlers(_statusLabel);
            AttachDragHandlers(_triggerLabel);

            MouseWheel += OnBarMouseWheel;
            _bodyPanel.MouseWheel += OnBarMouseWheel;
            _headerPanel.MouseWheel += OnBarMouseWheel;
            _statusBar.MouseWheel += OnBarMouseWheel;
            _statusLabel.MouseWheel += OnBarMouseWheel;
            _triggerLabel.MouseWheel += OnBarMouseWheel;
            _selectorRow.MouseWheel += OnBarMouseWheel;
        }

        private void AttachDragHandlers(Control ctrl)
        {
            ctrl.MouseDown += OnDragMouseDown;
            ctrl.MouseMove += OnDragMouseMove;
            ctrl.MouseUp += OnDragMouseUp;
        }

        private void OnDragMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragStartScreen = Cursor.Position;
            _dragStartWindow = Location;
        }

        private void OnDragMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point cur = Cursor.Position;
            int nx = _dragStartWindow.X + (cur.X - _dragStartScreen.X);
            int ny = _dragStartWindow.Y + (cur.Y - _dragStartScreen.Y);
            Point clamped = ClampToWorkArea(nx, ny, GetWorkArea());
            Location = clamped;
        }

        private void OnDragMouseUp(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            Rectangle wa = GetWorkArea();
            Point snapped = SnapToNearestEdge(Location.X, Location.Y, Width, Height, wa, SNAP_EDGE_THRESHOLD);
            Point finalPos = ClampToWorkArea(snapped.X, snapped.Y, wa);
            Location = finalPos;
            _savedX = finalPos.X;
            _savedY = finalPos.Y;
            EventHandler<JdpaintPositionEventArgs> h = PositionChanged;
            if (h != null) h(this, new JdpaintPositionEventArgs(finalPos.X, finalPos.Y));
        }

        public static Point SnapToNearestEdge(
            int x, int y, int width, int height, Rectangle workArea, int threshold)
        {
            int sx = x;
            int sy = y;
            if (Math.Abs(x - workArea.Left) <= threshold)
            {
                sx = workArea.Left;
            }
            else if (Math.Abs((workArea.Right - width) - x) <= threshold)
            {
                sx = workArea.Right - width;
            }
            if (Math.Abs(y - workArea.Top) <= threshold)
            {
                sy = workArea.Top;
            }
            else if (Math.Abs((workArea.Bottom - height) - y) <= threshold)
            {
                sy = workArea.Bottom - height;
            }
            return new Point(sx, sy);
        }

        public Point ClampToWorkArea(int x, int y, Rectangle workArea)
        {
            int maxX = Math.Max(workArea.Left, workArea.Right - Width);
            int maxY = Math.Max(workArea.Top, workArea.Bottom - Height);
            int cx = Math.Max(workArea.Left, Math.Min(x, maxX));
            int cy = Math.Max(workArea.Top, Math.Min(y, maxY));
            return new Point(cx, cy);
        }

        public Point ComputeDefaultPosition(Rectangle workArea)
        {
            return new Point(workArea.Right - Width - 16, workArea.Top + 96);
        }

        private Rectangle GetWorkArea()
        {
            return Win32WindowHelper.GetWorkArea(this);
        }

        public void ShowNoActivate()
        {
            if (IsDisposed) return;
            Rectangle wa;
            Point target;
            if (_savedX.HasValue && _savedY.HasValue)
            {
                target = new Point(_savedX.Value, _savedY.Value);
                Screen scr = Screen.FromPoint(target);
                wa = scr != null ? scr.WorkingArea : GetWorkArea();
            }
            else
            {
                wa = GetWorkArea();
                target = ComputeDefaultPosition(wa);
            }
            Point clamped = ClampToWorkArea(target.X, target.Y, wa);
            Location = clamped;
            if (!Visible)
            {
                Show();
            }
            if (IsHandleCreated)
            {
                SetWindowPos(
                    Handle,
                    HWND_TOPMOST,
                    clamped.X,
                    clamped.Y,
                    Width,
                    Height,
                    SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOSIZE);
            }
        }

        public void SetCollapsed(bool collapsed)
        {
            if (_collapsed == collapsed) return;
            _collapsed = collapsed;
            _bodyPanel.Visible = !collapsed;
            _collapsedBadgeLabel.Visible = collapsed;
            _collapsedBadgeLabel.Text = ShortenBadge(_selectedTemplate);
            Height = collapsed ? S(COLLAPSED_HEIGHT) : S(EXPANDED_HEIGHT);
            _collapseBtn.Invalidate();
            Rectangle wa = GetWorkArea();
            Location = ClampToWorkArea(Location.X, Location.Y, wa);
            EventHandler h = CollapsedChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static string ShortenBadge(string name)
        {
            string s = (name ?? "").Trim();
            if (s.Length <= 6) return s;
            return s.Substring(0, 5) + "…";
        }

        public void SetChoices(IList<string> labels, string selectedTemplate)
        {
            _choices.Clear();
            if (labels != null)
            {
                for (int i = 0; i < labels.Count; i++)
                {
                    string text = (labels[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(text) && !_choices.Contains(text))
                    {
                        _choices.Add(text);
                    }
                }
            }

            _suppressComboEvent = true;
            try
            {
                _templateCombo.Items.Clear();
                for (int i = 0; i < _choices.Count; i++)
                {
                    _templateCombo.Items.Add(_choices[i]);
                }
                string want = (selectedTemplate ?? _selectedTemplate ?? "").Trim();
                int idx = _choices.IndexOf(want);
                if (idx < 0 && _choices.Count > 0) idx = 0;
                if (idx >= 0)
                {
                    _templateCombo.SelectedIndex = idx;
                    _selectedTemplate = _choices[idx];
                }
                else
                {
                    _selectedTemplate = "";
                }
            }
            finally
            {
                _suppressComboEvent = false;
            }
            _collapsedBadgeLabel.Text = ShortenBadge(_selectedTemplate);
            bool canStep = _choices.Count > 1;
            _prevBtn.Enabled = canStep;
            _nextBtn.Enabled = canStep;
            _applyBtn.Enabled = !string.IsNullOrEmpty(_selectedTemplate);
        }

        public void SelectTemplate(string name)
        {
            string target = (name ?? "").Trim();
            int idx = _choices.IndexOf(target);
            _suppressComboEvent = true;
            try
            {
                if (idx >= 0)
                {
                    _templateCombo.SelectedIndex = idx;
                    _selectedTemplate = _choices[idx];
                }
                else if (!string.IsNullOrEmpty(target))
                {
                    _choices.Add(target);
                    _templateCombo.Items.Add(target);
                    _templateCombo.SelectedIndex = _choices.Count - 1;
                    _selectedTemplate = target;
                }
            }
            finally
            {
                _suppressComboEvent = false;
            }
            _collapsedBadgeLabel.Text = ShortenBadge(_selectedTemplate);
            _applyBtn.Enabled = !string.IsNullOrEmpty(_selectedTemplate);
            bool canStep = _choices.Count > 1;
            _prevBtn.Enabled = canStep;
            _nextBtn.Enabled = canStep;
        }

        public bool StepChoice(int delta)
        {
            if (_choices.Count <= 1) return false;
            int idx = _choices.IndexOf(_selectedTemplate);
            if (idx < 0) idx = 0;
            int next = (idx + delta) % _choices.Count;
            if (next < 0) next += _choices.Count;
            _suppressComboEvent = true;
            try
            {
                _templateCombo.SelectedIndex = next;
                _selectedTemplate = _choices[next];
            }
            finally
            {
                _suppressComboEvent = false;
            }
            _collapsedBadgeLabel.Text = ShortenBadge(_selectedTemplate);
            RaiseTemplateSelected();
            return true;
        }

        public void SetTriggerStatus(bool enabled, bool paused, string triggerKey)
        {
            _triggerEnabled = enabled;
            _triggerPaused = enabled && paused;
            string cleanKey = (triggerKey ?? "").Trim();
            _triggerKey = string.IsNullOrEmpty(cleanKey) ? StartpointClick.DEFAULT_TRIGGER_KEY : cleanKey;
            UpdateTriggerVisuals();
        }

        private void UpdateTriggerVisuals()
        {
            string statusText;
            Color statusFg;
            string triggerText;
            if (!_triggerEnabled)
            {
                statusText = "● 未开启";
                statusFg = ColorTranslator.FromHtml("#94A3B8");
                triggerText = "仅手动";
            }
            else if (_triggerPaused)
            {
                statusText = "● 已暂停";
                statusFg = ColorTranslator.FromHtml("#D97706");
                triggerText = _triggerKey + "+左键";
            }
            else
            {
                statusText = "● 就绪";
                statusFg = ColorTranslator.FromHtml("#16A34A");
                triggerText = _triggerKey + "+左键";
            }
            Color statusBg = _pal.IsDark ? _pal.SurfaceAlt : _pal.AccentSoft;
            Color triggerFg = _pal.IsDark ? _pal.Text : _pal.Accent;

            _statusBar.BackColor = statusBg;
            _statusLabel.BackColor = statusBg;
            _statusLabel.Text = statusText;
            _statusLabel.ForeColor = statusFg;
            _triggerLabel.BackColor = statusBg;
            _triggerLabel.Text = triggerText;
            _triggerLabel.ForeColor = triggerFg;
        }

        private void OnComboSelectedChanged(object sender, EventArgs e)
        {
            if (_suppressComboEvent) return;
            if (_templateCombo.SelectedItem == null) return;
            _selectedTemplate = Convert.ToString(_templateCombo.SelectedItem);
            _collapsedBadgeLabel.Text = ShortenBadge(_selectedTemplate);
            _applyBtn.Enabled = !string.IsNullOrEmpty(_selectedTemplate);
            RaiseTemplateSelected();
        }

        private void OnBarMouseWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            StepChoice(e.Delta > 0 ? -1 : 1);
        }

        private void RaiseTemplateSelected()
        {
            EventHandler<JdpaintTemplateSelectedEventArgs> h = TemplateSelected;
            if (h != null) h(this, new JdpaintTemplateSelectedEventArgs(_selectedTemplate));
        }

        private void RaiseApplyRequested()
        {
            if (string.IsNullOrEmpty(_selectedTemplate)) return;
            EventHandler<JdpaintTemplateSelectedEventArgs> h = ApplyTemplateRequested;
            if (h != null) h(this, new JdpaintTemplateSelectedEventArgs(_selectedTemplate));
        }

        private void HandleCloseRequested()
        {
            EventHandler h = CloseRequested;
            if (h != null)
            {
                h(this, EventArgs.Empty);
            }
            else
            {
                Hide();
            }
        }

        private void UpdateCloseButtonVisuals()
        {
            _closeBtn.BackColor = _closeHovered ? _closeHoverBg : _pal.CardBg;
            _closeBtn.ForeColor = _closeHovered ? _closeHoverFg : _pal.Muted;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;
            Color outerBorder = _pal.BorderStrong;
            Color comboBorder = _pal.IsDark ? _pal.BorderStrong : _pal.BrandBlueBorder;

            BackColor = outerBorder;
            _accentStrip.BackColor = _pal.Accent;
            _headerPanel.BackColor = _pal.CardBg;
            _gripIcon.BackColor = _pal.CardBg;
            _gripIcon.Invalidate();
            _titleLabel.BackColor = _pal.CardBg;
            _titleLabel.ForeColor = _pal.Text;
            _titleLabel.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
            _collapsedBadgeLabel.BackColor = _pal.CardBg;
            _collapsedBadgeLabel.ForeColor = _pal.Accent;
            _collapsedBadgeLabel.Font = ThemePalette.CreateFont("small", 8.2f, FontStyle.Regular, null);
            _collapseBtn.BackColor = _pal.CardBg;
            _collapseBtn.Invalidate();
            _closeBtn.Font = ThemePalette.CreateFont("small", 9.5f, FontStyle.Bold, null);
            UpdateCloseButtonVisuals();

            _bodyPanel.BackColor = _pal.CardBg;
            _selectorRow.BackColor = _pal.CardBg;
            _comboWrap.BackColor = comboBorder;
            _templateCombo.BackColor = _pal.CardBg;
            _templateCombo.ForeColor = _pal.Text;
            _templateCombo.Font = ThemePalette.CreateFont("body", 9.2f, FontStyle.Regular, null);
            LayoutBodyRows();

            _prevBtn.ApplyTheme(_pal, comboBorder);
            _nextBtn.ApplyTheme(_pal, comboBorder);

            _applyBtn.BackColor = _pal.BrandBlueSoft;
            _applyBtn.ForeColor = _pal.BrandBlue;
            _applyBtn.FlatAppearance.BorderColor = _pal.BrandBlueBorder;
            _applyBtn.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);

            _statusLabel.Font = ThemePalette.CreateFont("small", 8.3f, FontStyle.Regular, null);
            _triggerLabel.Font = ThemePalette.CreateFont("small", 8.3f, FontStyle.Bold, null);
            UpdateTriggerVisuals();
        }

        private void LayoutBodyRows()
        {
            int padX = S(BODY_PAD_X);
            int padY = S(BODY_PAD_Y);
            int stepW = S(22);
            int contentW = S(CARD_WIDTH) - 2 - padX * 2;
            int cbH = Math.Max(S(22), _templateCombo.PreferredHeight);
            int rowH = cbH + 2;
            int rowTop = S(6);
            int gap = S(6);

            _selectorRow.SetBounds(padX, rowTop, contentW, rowH);
            _prevBtn.SetBounds(0, 0, stepW, rowH);
            _nextBtn.SetBounds(contentW - stepW, 0, stepW, rowH);
            _comboWrap.SetBounds(stepW + S(3), 0, contentW - (stepW + S(3)) * 2, rowH);
            _templateCombo.Location = new Point(1, 1);
            _templateCombo.Width = Math.Max(S(40), _comboWrap.Width - 2);

            int applyTop = rowTop + rowH + gap;
            int applyH = S(26);
            _applyBtn.SetBounds(padX, applyTop, contentW, applyH);

            int statusTop = applyTop + applyH + gap;
            int statusH = S(24);
            _statusBar.SetBounds(padX, statusTop, contentW, statusH);

            if (!_collapsed)
            {
                int neededBodyH = statusTop + statusH + padY;
                int targetH = Math.Max(S(EXPANDED_HEIGHT), 2 + _accentStrip.Height + _headerPanel.Height + neededBodyH);
                if (Height != targetH) Height = targetH;
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(delegate { ApplyTheme(ThemePalette.Current); }));
                return;
            }
            ApplyTheme(ThemePalette.Current);
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(delegate { ApplyTheme(_pal); }));
                return;
            }
            ApplyTheme(_pal);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
            }
            base.Dispose(disposing);
        }

        private sealed class MiniStepButton : Control
        {
            private readonly string _iconKey;
            private ThemePalette _pal = ThemePalette.Current;
            private Color _border = Color.Gray;
            private bool _hovered = false;

            public MiniStepButton(string iconKey)
            {
                _iconKey = iconKey;
                Cursor = Cursors.Hand;
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer,
                    true);
                DoubleBuffered = true;
            }

            public void ApplyTheme(ThemePalette palette, Color border)
            {
                _pal = palette != null ? palette : ThemePalette.Current;
                _border = border;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hovered = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hovered = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnEnabledChanged(EventArgs e)
            {
                Cursor = Enabled ? Cursors.Hand : Cursors.Default;
                Invalidate();
                base.OnEnabledChanged(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Color bg = (_hovered && Enabled) ? _pal.AccentSoft : _pal.SurfaceAlt;
                Color fg = !Enabled ? _pal.Muted : (_hovered ? _pal.Accent : _pal.TextSecondary);
                using (SolidBrush br = new SolidBrush(bg))
                {
                    e.Graphics.FillRectangle(br, ClientRectangle);
                }
                using (Pen pen = new Pen(_border, 1.0f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
                float s = Win32WindowHelper.GetDpiScale(this);
                VectorIcons.DrawUiIcon(
                    e.Graphics, _iconKey, Width * 0.5f, Height * 0.5f, 11.0f * s, fg, bg, Color.Empty);
            }
        }
    }
}
