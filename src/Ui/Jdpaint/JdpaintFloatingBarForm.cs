using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    /// Uses ModernComboBox + RoundedButton + rounded GDI+ frame aligned with dual-theme palette.
    /// Uses WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW + WS_EX_TOPMOST so clicking or showing it
    /// never steals focus from JDPaint 5.21.
    /// Compatible with Windows XP SP3 and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class JdpaintFloatingBarForm : Form
    {
        public const int CARD_WIDTH = 256;
        public const int EXPANDED_HEIGHT = 160;
        public const int COLLAPSED_HEIGHT = 40;
        public const int BODY_PAD_X = 10;
        public const int BODY_PAD_Y = 8;
        public const int SNAP_EDGE_THRESHOLD = 16;

        public static int GetTierCardWidth()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 286;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 230;
            return 256;
        }

        public static int GetTierExpandedHeight()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 176;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 148;
            return 160;
        }

        public static int GetTierCollapsedHeight()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 44;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 36;
            return 40;
        }

        private const int CORNER_RADIUS = 9;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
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
        private bool _directClickActive = false;
        private string _triggerKey = StartpointClick.DEFAULT_TRIGGER_KEY;
        private string _selectedTemplate = "";
        private bool _suppressComboEvent = false;
        private bool _dragging = false;
        private Point _dragStartScreen = Point.Empty;
        private Point _dragStartWindow = Point.Empty;
        private int? _savedX = null;
        private int? _savedY = null;
        private Color _statusDotColor = Color.Green;
        private Color _statusBarBg = Color.Empty;
        private int _lastRegionWidth = -1;
        private int _lastRegionHeight = -1;
        private int _lastRegionRadius = -1;

        private Panel _headerPanel;
        private Panel _gripIcon;
        private Label _titleLabel;
        private Label _collapsedBadgeLabel;
        private RoundedButton _collapseBtn;
        private RoundedButton _closeBtn;

        private Panel _bodyPanel;
        private Panel _selectorRow;
        private RoundedButton _prevBtn;
        private ModernComboBox _templateCombo;
        private RoundedButton _nextBtn;
        private RoundedButton _directClickBtn;
        private Panel _statusBar;
        private Label _statusLabel;
        private Label _triggerLabel;
        private ToolTip _toolTip;

        public event EventHandler<JdpaintTemplateSelectedEventArgs> TemplateSelected;
        public event EventHandler DirectClickToggleRequested;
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
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = false;
            Size = new Size(S(GetTierCardWidth()), S(GetTierExpandedHeight()));
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 380;
            _toolTip.ReshowDelay = 160;

            BuildLayout();
            ApplyTheme(_pal);
            UpdateTriggerVisuals();
            UpdateRoundedRegion();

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

        public bool IsCollapsed { get { return _collapsed; } }
        public string SelectedTemplate { get { return _selectedTemplate; } }
        public List<string> Choices { get { return new List<string>(_choices); } }
        public bool TriggerEnabled { get { return _triggerEnabled; } }
        public bool TriggerPaused { get { return _triggerPaused; } }
        public bool DirectClickActive { get { return _directClickActive; } }
        public bool IsTemplateDropDownOpen
        {
            get { return _templateCombo != null && !_templateCombo.IsDisposed && _templateCombo.IsHandleCreated && _templateCombo.DroppedDown; }
        }
        public string TriggerKey { get { return _triggerKey; } }
        public int? SavedX { get { return _savedX; } }
        public int? SavedY { get { return _savedY; } }

        private void BuildLayout()
        {
            Padding = new Padding(S(2), S(3), S(2), S(2));

            int cardW = S(GetTierCardWidth());
            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = S(GetTierCollapsedHeight() - 6);
            _headerPanel.Cursor = Cursors.SizeAll;
            Win32WindowHelper.EnableDoubleBuffer(_headerPanel);

            _gripIcon = new Panel();
            _gripIcon.SetBounds(S(4), S(4), S(16), S(21));
            _gripIcon.Cursor = Cursors.SizeAll;
            _gripIcon.Paint += delegate(object s, PaintEventArgs e)
            {
                VectorIcons.DrawUiIcon(
                    e.Graphics, "grip", _gripIcon.Width * 0.5f, _gripIcon.Height * 0.5f,
                    12.0f * _dpiScale, _pal.Muted, _pal.CardBg, Color.Empty);
            };

            _titleLabel = new Label();
            _titleLabel.Text = "精雕模板";
            _titleLabel.SetBounds(S(22), S(4), S(68), S(21));
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _titleLabel.Cursor = Cursors.SizeAll;

            _collapsedBadgeLabel = new Label();
            _collapsedBadgeLabel.SetBounds(S(90), S(5), S(68), S(19));
            _collapsedBadgeLabel.TextAlign = ContentAlignment.MiddleRight;
            _collapsedBadgeLabel.AutoEllipsis = true;
            _collapsedBadgeLabel.Visible = false;
            _collapsedBadgeLabel.Cursor = Cursors.SizeAll;

            _closeBtn = new RoundedButton();
            _closeBtn.Text = "×";
            _closeBtn.Variant = UiButtonVariant.Ghost;
            _closeBtn.CornerRadius = S(5);
            _closeBtn.SetBounds(cardW - S(29), S(4), S(22), S(21));
            _closeBtn.Click += delegate { HandleCloseRequested(); };
            _closeBtn.MouseEnter += delegate { _closeBtn.Variant = UiButtonVariant.Danger; };
            _closeBtn.MouseLeave += delegate { _closeBtn.Variant = UiButtonVariant.Ghost; };

            _collapseBtn = new RoundedButton();
            _collapseBtn.Text = "";
            _collapseBtn.IconName = "chevron_down";
            _collapseBtn.IconSize = S(10);
            _collapseBtn.Variant = UiButtonVariant.Ghost;
            _collapseBtn.CornerRadius = S(5);
            _collapseBtn.SetBounds(cardW - S(53), S(4), S(22), S(21));
            _collapseBtn.Click += delegate { SetCollapsed(!_collapsed); };

            _headerPanel.Controls.Add(_gripIcon);
            _headerPanel.Controls.Add(_titleLabel);
            _headerPanel.Controls.Add(_collapsedBadgeLabel);
            _headerPanel.Controls.Add(_collapseBtn);
            _headerPanel.Controls.Add(_closeBtn);

            _bodyPanel = new Panel();
            _bodyPanel.Dock = DockStyle.Fill;
            Win32WindowHelper.EnableDoubleBuffer(_bodyPanel);

            int padX = S(BODY_PAD_X);
            int stepW = S(24);
            int contentW = cardW - S(4) - padX * 2;

            _selectorRow = new Panel();
            _selectorRow.SetBounds(padX, S(6), contentW, S(28));

            _prevBtn = new RoundedButton();
            _prevBtn.Text = "";
            _prevBtn.IconName = "chevron_left";
            _prevBtn.IconSize = S(11);
            _prevBtn.Variant = UiButtonVariant.Secondary;
            _prevBtn.CornerRadius = S(6);
            _prevBtn.SetBounds(0, 0, stepW, S(28));
            _prevBtn.Click += delegate { StepChoice(-1); };

            _nextBtn = new RoundedButton();
            _nextBtn.Text = "";
            _nextBtn.IconName = "chevron_right";
            _nextBtn.IconSize = S(11);
            _nextBtn.Variant = UiButtonVariant.Secondary;
            _nextBtn.CornerRadius = S(6);
            _nextBtn.SetBounds(contentW - stepW, 0, stepW, S(28));
            _nextBtn.Click += delegate { StepChoice(1); };

            _templateCombo = new ModernComboBox();
            _templateCombo.IntegralHeight = false;
            _templateCombo.MaxDropDownItems = 10;
            _templateCombo.ItemHeight = S(22);
            _templateCombo.SelectedIndexChanged += OnComboSelectedChanged;

            _selectorRow.Controls.Add(_prevBtn);
            _selectorRow.Controls.Add(_templateCombo);
            _selectorRow.Controls.Add(_nextBtn);

            _directClickBtn = new RoundedButton();
            _directClickBtn.Text = FormatDirectClickOffText();
            _directClickBtn.Variant = UiButtonVariant.Secondary;
            _directClickBtn.CornerRadius = S(6);
            _directClickBtn.SetBounds(padX, S(40), contentW, S(28));
            _directClickBtn.Click += delegate { RaiseDirectClickToggleRequested(); };

            _statusBar = new Panel();
            _statusBar.SetBounds(padX, S(74), contentW, S(24));
            _statusBar.Padding = new Padding(S(16), 0, S(8), 0);
            _statusBar.Cursor = Cursors.SizeAll;
            _statusBar.Paint += OnStatusBarPaint;
            Win32WindowHelper.EnableDoubleBuffer(_statusBar);

            _statusLabel = new Label();
            _statusLabel.Dock = DockStyle.Left;
            _statusLabel.Width = S(76);
            _statusLabel.Text = "就绪";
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
            _bodyPanel.Controls.Add(_directClickBtn);
            _bodyPanel.Controls.Add(_statusBar);

            Controls.Add(_bodyPanel);
            Controls.Add(_headerPanel);

            AttachDragHandlers(this);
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
            _gripIcon.MouseWheel += OnBarMouseWheel;
            _titleLabel.MouseWheel += OnBarMouseWheel;
            _collapsedBadgeLabel.MouseWheel += OnBarMouseWheel;
            _statusBar.MouseWheel += OnBarMouseWheel;
            _statusLabel.MouseWheel += OnBarMouseWheel;
            _triggerLabel.MouseWheel += OnBarMouseWheel;
            _selectorRow.MouseWheel += OnBarMouseWheel;
        }

        private void OnStatusBarPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color statusBg = !_statusBarBg.IsEmpty
                ? _statusBarBg
                : (_pal.IsDark ? _pal.SurfaceAlt : _pal.AccentSoft);
            g.Clear(_pal.CardBg);
            UiDrawHelper.ConfigureHighQuality(g);
            Rectangle r = new Rectangle(0, 0, Math.Max(1, _statusBar.Width - 1), Math.Max(1, _statusBar.Height - 1));
            UiDrawHelper.FillRoundedRect(g, statusBg, r, S(6));
            int dotD = S(6);
            int dotX = S(7);
            int dotY = (_statusBar.Height - dotD) / 2;
            using (SolidBrush db = new SolidBrush(_statusDotColor))
            {
                g.FillEllipse(db, dotX, dotY, dotD, dotD);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.CardBg);
            UiDrawHelper.ConfigureHighQuality(g);
            int r = S(CORNER_RADIUS);
            Rectangle outer = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

            // Clip top 3px accent strip neatly inside the rounded form silhouette
            Region oldClip = g.Clip;
            using (GraphicsPath cardPath = UiDrawHelper.CreateRoundedRectPath(outer, r))
            {
                g.SetClip(cardPath);
                using (SolidBrush accBr = new SolidBrush(_pal.Accent))
                {
                    g.FillRectangle(accBr, 0, 0, Width, S(3));
                }
                g.Clip = oldClip;
                using (Pen borderPen = new Pen(_pal.BorderStrong, 1.0f))
                {
                    g.DrawPath(borderPen, cardPath);
                }
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRoundedRegion();
        }

        private void UpdateRoundedRegion()
        {
            if (Width <= 2 || Height <= 2) return;
            int radius = S(CORNER_RADIUS);
            if (Region != null &&
                Width == _lastRegionWidth &&
                Height == _lastRegionHeight &&
                radius == _lastRegionRadius)
            {
                return;
            }
            using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(new Rectangle(0, 0, Width, Height), radius))
            {
                Region next = new Region(path);
                Region prev = Region;
                Region = next;
                _lastRegionWidth = Width;
                _lastRegionHeight = Height;
                _lastRegionRadius = radius;
                if (prev != null) prev.Dispose();
            }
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
            Location = ClampToWorkArea(nx, ny, GetWorkArea());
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
            if (Math.Abs(x - workArea.Left) <= threshold) sx = workArea.Left;
            else if (Math.Abs((workArea.Right - width) - x) <= threshold) sx = workArea.Right - width;
            if (Math.Abs(y - workArea.Top) <= threshold) sy = workArea.Top;
            else if (Math.Abs((workArea.Bottom - height) - y) <= threshold) sy = workArea.Bottom - height;
            return new Point(sx, sy);
        }

        public Point ClampToWorkArea(int x, int y, Rectangle workArea)
        {
            int maxX = Math.Max(workArea.Left, workArea.Right - Width);
            int maxY = Math.Max(workArea.Top, workArea.Bottom - Height);
            return new Point(
                Math.Max(workArea.Left, Math.Min(x, maxX)),
                Math.Max(workArea.Top, Math.Min(y, maxY)));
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
            if (!Visible) Show();
            if (IsHandleCreated)
            {
                SetWindowPos(
                    Handle, HWND_TOPMOST, clamped.X, clamped.Y, Width, Height,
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
            _collapseBtn.IconName = collapsed ? "chevron_right" : "chevron_down";
            Height = collapsed ? S(GetTierCollapsedHeight()) : S(GetTierExpandedHeight());
            UpdateRoundedRegion();
            Location = ClampToWorkArea(Location.X, Location.Y, GetWorkArea());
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
            List<string> nextChoices = new List<string>();
            if (labels != null)
            {
                for (int i = 0; i < labels.Count; i++)
                {
                    string text = (labels[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(text) && !nextChoices.Contains(text))
                    {
                        nextChoices.Add(text);
                    }
                }
            }

            string want = (selectedTemplate ?? _selectedTemplate ?? "").Trim();
            int nextIdx = nextChoices.IndexOf(want);
            if (nextIdx < 0 && nextChoices.Count > 0) nextIdx = 0;
            string nextSelected = nextIdx >= 0 ? nextChoices[nextIdx] : "";

            if (nextChoices.Count == _choices.Count &&
                string.Equals(nextSelected, _selectedTemplate ?? "", StringComparison.Ordinal) &&
                _templateCombo.SelectedIndex == nextIdx)
            {
                bool same = true;
                for (int i = 0; i < nextChoices.Count; i++)
                {
                    if (!string.Equals(nextChoices[i], _choices[i], StringComparison.Ordinal))
                    {
                        same = false;
                        break;
                    }
                }
                if (same)
                {
                    return;
                }
            }

            _choices.Clear();
            for (int i = 0; i < nextChoices.Count; i++)
            {
                _choices.Add(nextChoices[i]);
            }

            _suppressComboEvent = true;
            try
            {
                _templateCombo.Items.Clear();
                for (int i = 0; i < _choices.Count; i++) _templateCombo.Items.Add(_choices[i]);
                if (nextIdx >= 0)
                {
                    _templateCombo.SelectedIndex = nextIdx;
                    _selectedTemplate = _choices[nextIdx];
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
            SyncChoiceControlStates();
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
            SyncChoiceControlStates();
        }

        private void UpdateChoiceToolTips()
        {
            if (_toolTip == null) return;
            string fullTip = string.IsNullOrEmpty(_selectedTemplate) ? "暂无模板" : _selectedTemplate;
            _toolTip.SetToolTip(_templateCombo, fullTip);
            _toolTip.SetToolTip(_collapsedBadgeLabel, fullTip);
        }

        private void SyncChoiceControlStates()
        {
            _collapsedBadgeLabel.Text = ShortenBadge(_selectedTemplate);
            UpdateChoiceToolTips();
            bool canStep = _choices.Count > 1;
            _prevBtn.Enabled = canStep;
            _nextBtn.Enabled = canStep;
            UpdateDirectClickButtonState();
            UpdateTriggerVisuals();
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
            UpdateChoiceToolTips();
            RaiseTemplateSelected();
            return true;
        }

        public void SetTriggerStatus(bool enabled, bool paused, string triggerKey)
        {
            _triggerEnabled = enabled;
            _triggerPaused = enabled && paused;
            string cleanKey = (triggerKey ?? "").Trim();
            _triggerKey = string.IsNullOrEmpty(cleanKey) ? StartpointClick.DEFAULT_TRIGGER_KEY : cleanKey;
            UpdateDirectClickButtonState();
            UpdateTriggerVisuals();
        }

        public void SetDirectClickMode(bool active)
        {
            _directClickActive = active;
            UpdateDirectClickButtonState();
            UpdateTriggerVisuals();
        }

        private bool IsVisualDirectActive()
        {
            return _directClickActive && _triggerEnabled && !_triggerPaused && !string.IsNullOrEmpty(_selectedTemplate);
        }

        private string FormatDirectClickOffText()
        {
            string key = string.IsNullOrEmpty(_triggerKey) ? StartpointClick.DEFAULT_TRIGGER_KEY : _triggerKey;
            return "开启左键直点 (免" + key + ")";
        }

        private void UpdateDirectClickButtonState()
        {
            if (_directClickBtn == null || _directClickBtn.IsDisposed) return;
            bool canUse = !string.IsNullOrEmpty(_selectedTemplate) && _triggerEnabled && !_triggerPaused;
            bool active = IsVisualDirectActive();
            _directClickBtn.Enabled = canUse;
            _directClickBtn.Text = active ? "直点中 · 点此关闭 (Esc)" : FormatDirectClickOffText();
            _directClickBtn.Variant = active ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            if (_toolTip != null)
            {
                _toolTip.SetToolTip(
                    _directClickBtn,
                    active
                        ? "左键直点已开启：单击精雕画布即可设起点生成刀路（Esc 或切离精雕自动关闭）"
                        : "开启后在精雕画布直接左键单击即可设起点生成刀路，无需按住触发键");
            }
            _directClickBtn.Invalidate();
        }

        private void UpdateTriggerVisuals()
        {
            string statusText;
            Color statusFg;
            string triggerText;
            Color statusBg;
            Color triggerFg;
            if (!_triggerEnabled)
            {
                statusText = "未开启";
                statusFg = _pal.Muted;
                triggerText = "仅手动";
                statusBg = _pal.IsDark ? _pal.SurfaceAlt : _pal.AccentSoft;
                triggerFg = _pal.IsDark ? _pal.Text : _pal.Accent;
            }
            else if (_triggerPaused)
            {
                statusText = "已暂停";
                statusFg = _pal.Warning;
                triggerText = _triggerKey + "+左键";
                statusBg = _pal.IsDark ? _pal.SurfaceAlt : _pal.AccentSoft;
                triggerFg = _pal.IsDark ? _pal.Text : _pal.Accent;
            }
            else if (IsVisualDirectActive())
            {
                statusText = "直点中";
                statusFg = _pal.Accent;
                triggerText = "左键直点";
                statusBg = _pal.AccentSoft;
                triggerFg = _pal.Accent;
            }
            else
            {
                statusText = "就绪";
                statusFg = _pal.Success;
                triggerText = _triggerKey + "+左键";
                statusBg = _pal.IsDark ? _pal.SurfaceAlt : _pal.AccentSoft;
                triggerFg = _pal.IsDark ? _pal.Text : _pal.Accent;
            }

            _statusDotColor = statusFg;
            _statusBarBg = statusBg;
            _statusBar.BackColor = _pal.CardBg;
            _statusLabel.BackColor = statusBg;
            _statusLabel.Text = statusText;
            _statusLabel.ForeColor = statusFg;
            _triggerLabel.BackColor = statusBg;
            _triggerLabel.Text = triggerText;
            _triggerLabel.ForeColor = triggerFg;
            _statusBar.Invalidate();
        }

        private void OnComboSelectedChanged(object sender, EventArgs e)
        {
            if (_suppressComboEvent || _templateCombo.SelectedItem == null) return;
            _selectedTemplate = Convert.ToString(_templateCombo.SelectedItem);
            SyncChoiceControlStates();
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

        private void RaiseDirectClickToggleRequested()
        {
            EventHandler h = DirectClickToggleRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void HandleCloseRequested()
        {
            EventHandler h = CloseRequested;
            if (h != null) h(this, EventArgs.Empty);
            else Hide();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;

            BackColor = _pal.CardBg;
            int targetW = S(GetTierCardWidth());
            if (Width != targetW) Width = targetW;
            _headerPanel.BackColor = _pal.CardBg;
            _headerPanel.Height = S(GetTierCollapsedHeight() - 6);
            _gripIcon.BackColor = _pal.CardBg;
            _gripIcon.Invalidate();

            string sMode = ThemePalette.ActiveFontScale;
            float basePt = (sMode == ThemePalette.FONT_SCALE_XLARGE) ? 10.2f
                : ((sMode == ThemePalette.FONT_SCALE_STANDARD) ? 8.6f : 9.4f);

            int hdrH = _headerPanel.Height;
            _gripIcon.SetBounds(S(4), (hdrH - S(21)) / 2, S(16), S(21));
            _closeBtn.SetBounds(targetW - S(29), (hdrH - S(22)) / 2, S(22), S(22));
            _collapseBtn.SetBounds(targetW - S(53), (hdrH - S(22)) / 2, S(22), S(22));
            _titleLabel.SetBounds(S(22), 0, S(78), hdrH);
            _collapsedBadgeLabel.SetBounds(S(100), 0, Math.Max(S(32), _collapseBtn.Left - S(104)), hdrH);

            _titleLabel.BackColor = _pal.CardBg;
            _titleLabel.ForeColor = _pal.Text;
            _titleLabel.Font = ThemePalette.CreateSizedFont(basePt + 0.2f, FontStyle.Bold);
            _collapsedBadgeLabel.BackColor = _pal.CardBg;
            _collapsedBadgeLabel.ForeColor = _pal.Accent;
            _collapsedBadgeLabel.Font = ThemePalette.CreateSizedFont(basePt - 0.6f, FontStyle.Regular);

            _collapseBtn.ApplyTheme(_pal);
            _closeBtn.Font = ThemePalette.CreateSizedFont(basePt + 0.6f, FontStyle.Bold);
            _closeBtn.ApplyTheme(_pal);

            _bodyPanel.BackColor = _pal.CardBg;
            _selectorRow.BackColor = _pal.CardBg;
            _templateCombo.Font = ThemePalette.CreateSizedFont(basePt, FontStyle.Regular);
            _templateCombo.ItemHeight = S((sMode == ThemePalette.FONT_SCALE_XLARGE) ? 26 : 22);
            _templateCombo.ApplyTheme(_pal);
            LayoutBodyRows();

            _prevBtn.ApplyTheme(_pal);
            _nextBtn.ApplyTheme(_pal);

            _directClickBtn.Font = ThemePalette.CreateSizedFont(basePt, FontStyle.Bold);
            UpdateDirectClickButtonState();
            _directClickBtn.ApplyTheme(_pal);

            _statusLabel.Font = ThemePalette.CreateSizedFont(basePt - 0.4f, FontStyle.Regular);
            _triggerLabel.Font = ThemePalette.CreateSizedFont(basePt - 0.4f, FontStyle.Bold);
            UpdateTriggerVisuals();
            UpdateRoundedRegion();
            Invalidate();
        }

        private void LayoutBodyRows()
        {
            string sMode = ThemePalette.ActiveFontScale;
            int padX = S(BODY_PAD_X);
            int stepW = S((sMode == ThemePalette.FONT_SCALE_XLARGE) ? 28 : 26);
            int contentW = S(GetTierCardWidth()) - S(4) - padX * 2;
            int rowH = S((sMode == ThemePalette.FONT_SCALE_XLARGE) ? 34 : ((sMode == ThemePalette.FONT_SCALE_STANDARD) ? 28 : 31));
            int rowTop = S(6);
            int gap = S(7);

            _selectorRow.SetBounds(padX, rowTop, contentW, rowH);
            _prevBtn.SetBounds(0, 0, stepW, rowH);
            _nextBtn.SetBounds(contentW - stepW, 0, stepW, rowH);
            int comboW = Math.Max(S(60), contentW - (stepW + S(4)) * 2);
            _templateCombo.ItemHeight = Math.Max(S(16), rowH - S(6));
            _templateCombo.SetBounds(stepW + S(4), 0, comboW, rowH);
            int cbH = _templateCombo.Height;
            _templateCombo.Top = Math.Max(0, (rowH - cbH) / 2);

            int applyTop = rowTop + rowH + gap;
            int applyH = S((sMode == ThemePalette.FONT_SCALE_XLARGE) ? 34 : ((sMode == ThemePalette.FONT_SCALE_STANDARD) ? 28 : 31));
            _directClickBtn.SetBounds(padX, applyTop, contentW, applyH);

            int statusTop = applyTop + applyH + gap;
            int statusH = S((sMode == ThemePalette.FONT_SCALE_XLARGE) ? 28 : ((sMode == ThemePalette.FONT_SCALE_STANDARD) ? 24 : 26));
            _statusBar.SetBounds(padX, statusTop, contentW, statusH);

            if (!_collapsed)
            {
                Height = S(GetTierExpandedHeight());
            }
            else
            {
                Height = S(GetTierCollapsedHeight());
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(_pal); });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
                if (_toolTip != null)
                {
                    _toolTip.Dispose();
                    _toolTip = null;
                }
                if (Region != null)
                {
                    Region r = Region;
                    Region = null;
                    _lastRegionWidth = -1;
                    _lastRegionHeight = -1;
                    _lastRegionRadius = -1;
                    r.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
