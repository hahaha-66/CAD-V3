using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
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

        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private readonly List<string> _choices = new List<string>();
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        private struct BarVisualState
        {
            public bool TriggerEnabled;
            public bool TriggerPaused;
            public bool DirectClickActive;
            public string TriggerKey;
            public string SelectedTemplate;
            public string ChoicesSig;
            public bool Collapsed;

            public bool EqualsState(BarVisualState other)
            {
                return TriggerEnabled == other.TriggerEnabled
                    && TriggerPaused == other.TriggerPaused
                    && DirectClickActive == other.DirectClickActive
                    && Collapsed == other.Collapsed
                    && string.Equals(TriggerKey ?? "", other.TriggerKey ?? "", StringComparison.Ordinal)
                    && string.Equals(SelectedTemplate ?? "", other.SelectedTemplate ?? "", StringComparison.Ordinal)
                    && string.Equals(ChoicesSig ?? "", other.ChoicesSig ?? "", StringComparison.Ordinal);
            }
        }

        private bool _collapsed = false;
        private bool _themeDirty;
        private bool _triggerEnabled = true;
        private bool _triggerPaused = false;
        private bool _directClickActive = false;
        private string _triggerKey = StartpointClick.DEFAULT_TRIGGER_KEY;
        private string _selectedTemplate = "";
        private bool _suppressComboEvent = false;
        private bool _dragging = false;
        private bool _gripHovered = false;
        private Point _dragStartScreen = Point.Empty;
        private Point _dragStartWindow = Point.Empty;
        private int? _savedX = null;
        private int? _savedY = null;
        private Color _statusDotColor = Color.Empty;
        private Color _statusBarBg = Color.Empty;
        private Color _statusBarBorder = Color.Empty;
        private Color _chipBg = Color.Empty;
        private Color _chipBorder = Color.Empty;
        private Color _chipFg = Color.Empty;
        private string _statusBarText = "就绪";
        private string _triggerChipText = "Alt+左键";
        private Font _keyCapFont;
        private string _lastChoiceTip = null;
        private string _lastDirectBtnTip = null;
        private BarVisualState _lastAppliedState;
        private bool _hasAppliedState = false;
        private int _visualApplyCount = 0;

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
            CommitVisualState(CaptureCurrentState(), false);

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
        public int VisualApplyCount { get { return _visualApplyCount; } }

        private static string BuildChoicesSig(IList<string> choices)
        {
            if (choices == null || choices.Count == 0) return "";
            StringBuilder sb = new StringBuilder(choices.Count * 16);
            for (int i = 0; i < choices.Count; i++)
            {
                if (i > 0) sb.Append('\x1F');
                sb.Append(choices[i] ?? "");
            }
            return sb.ToString();
        }

        private BarVisualState CaptureCurrentState()
        {
            BarVisualState st = new BarVisualState();
            st.TriggerEnabled = _triggerEnabled;
            st.TriggerPaused = _triggerPaused;
            st.DirectClickActive = _directClickActive;
            st.TriggerKey = _triggerKey ?? "";
            st.SelectedTemplate = _selectedTemplate ?? "";
            st.ChoicesSig = BuildChoicesSig(_choices);
            st.Collapsed = _collapsed;
            return st;
        }

        private void CommitVisualState(BarVisualState st, bool countAsApply)
        {
            _lastAppliedState = st;
            _hasAppliedState = true;
            if (countAsApply) _visualApplyCount++;
        }

        private void BuildLayout()
        {
            Padding = new Padding(S(2), S(3), S(2), S(2));

            int cardW = S(GetTierCardWidth());
            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = S(GetTierCollapsedHeight() - 6);
            _headerPanel.Cursor = Cursors.SizeAll;
            _headerPanel.Paint += OnHeaderPanelPaint;
            Win32WindowHelper.EnableDoubleBuffer(_headerPanel);

            _gripIcon = new Panel();
            _gripIcon.SetBounds(S(4), S(4), S(16), S(21));
            _gripIcon.Cursor = Cursors.SizeAll;
            _gripIcon.MouseEnter += delegate { if (!_gripHovered) { _gripHovered = true; _gripIcon.Invalidate(); } };
            _gripIcon.MouseLeave += delegate { if (_gripHovered) { _gripHovered = false; _gripIcon.Invalidate(); } };
            _gripIcon.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(_pal.HeadBg);
                Color gripBg = _pal.HeadBg;
                Color gripFg = _pal.Muted;
                if (_gripHovered)
                {
                    UiDrawHelper.ConfigureHighQuality(g);
                    gripBg = _pal.CardHover;
                    gripFg = _pal.Text;
                    UiDrawHelper.FillRoundedRect(g, gripBg, new Rectangle(0, S(1), Math.Max(1, _gripIcon.Width - 1), Math.Max(1, _gripIcon.Height - S(3))), S(4));
                }
                VectorIcons.DrawUiIcon(
                    g, "grip", _gripIcon.Width * 0.5f, _gripIcon.Height * 0.5f,
                    12.0f * _dpiScale, gripFg, gripBg, Color.Empty);
            };
            _toolTip.SetToolTip(_gripIcon, "按住拖动位置（松开自动贴边）");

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
            _collapsedBadgeLabel.Paint += OnCollapsedBadgePaint;
            Win32WindowHelper.EnableDoubleBuffer(_collapsedBadgeLabel);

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
            _statusLabel.Width = S(60);
            _statusLabel.Text = "就绪";
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Visible = false;
            _statusLabel.Cursor = Cursors.SizeAll;

            _triggerLabel = new Label();
            _triggerLabel.Dock = DockStyle.Fill;
            _triggerLabel.Text = "Alt+左键";
            _triggerLabel.TextAlign = ContentAlignment.MiddleRight;
            _triggerLabel.Visible = false;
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

        private static void DrawCapsuleBadge(Graphics g, Rectangle bounds, string text, Font font, Color bg, Color border, Color fg)
        {
            int radius = Math.Max(2, bounds.Height / 2);
            Rectangle drawRect = new Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 1));
            UiDrawHelper.FillRoundedRect(g, bg, drawRect, radius);
            UiDrawHelper.DrawRoundedRect(g, border, drawRect, radius, 1.0f);
            TextRenderer.DrawText(g, text, font, bounds, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private void OnHeaderPanelPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (!_collapsed)
            {
                using (Pen divPen = new Pen(_pal.Divider, 1.0f))
                    g.DrawLine(divPen, 0, Math.Max(0, _headerPanel.Height - 1), _headerPanel.Width - 1, Math.Max(0, _headerPanel.Height - 1));
                return;
            }
            SmoothingMode oldS = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                Color dotColor = _statusDotColor.IsEmpty ? _pal.Success : _statusDotColor;
                int dotD = S(6);
                using (SolidBrush db = new SolidBrush(dotColor))
                    g.FillEllipse(db, S(22), (_headerPanel.Height - dotD) / 2, dotD, dotD);
            }
            finally { g.SmoothingMode = oldS; }
        }

        private void OnCollapsedBadgePaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.HeadBg);
            string badgeTxt = (_collapsedBadgeLabel.Text ?? "").Trim();
            if (badgeTxt.Length == 0 || _collapsedBadgeLabel.Width <= S(8) || _collapsedBadgeLabel.Height <= S(8)) return;
            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Size txtSz = TextRenderer.MeasureText(g, badgeTxt, _collapsedBadgeLabel.Font, new Size(_collapsedBadgeLabel.Width, _collapsedBadgeLabel.Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int pillW = Math.Min(Math.Max(S(16), _collapsedBadgeLabel.Width - 1), Math.Max(S(24), txtSz.Width + S(12)));
                int pillH = Math.Min(Math.Max(S(14), _collapsedBadgeLabel.Height - S(4)), Math.Max(S(16), txtSz.Height + S(4)));
                Rectangle pillRect = new Rectangle(Math.Max(0, _collapsedBadgeLabel.Width - 1 - pillW), (_collapsedBadgeLabel.Height - pillH) / 2, pillW, pillH);
                DrawCapsuleBadge(g, pillRect, badgeTxt, _collapsedBadgeLabel.Font, _pal.QChipBg, _pal.QChipBorder, _pal.QChipFg);
            }
            finally { g.SmoothingMode = oldS; g.PixelOffsetMode = oldP; g.TextRenderingHint = oldT; }
        }

        private void OnStatusBarPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color statusBg = !_statusBarBg.IsEmpty ? _statusBarBg : _pal.SurfaceAlt;
            Color statusBd = !_statusBarBorder.IsEmpty ? _statusBarBorder : _pal.CardBorder;
            Color dotColor = _statusDotColor.IsEmpty ? _pal.Success : _statusDotColor;
            Color chipBg = !_chipBg.IsEmpty ? _chipBg : _pal.QChipBg;
            Color chipBd = !_chipBorder.IsEmpty ? _chipBorder : _pal.QChipBorder;
            Color chipFg = !_chipFg.IsEmpty ? _chipFg : _pal.QChipFg;

            g.Clear(_pal.Bg);
            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Rectangle r = new Rectangle(0, 0, Math.Max(1, _statusBar.Width - 1), Math.Max(1, _statusBar.Height - 1));
                int statusRadius = Math.Max(2, (_statusBar.Height - 2) / 2);
                UiDrawHelper.FillRoundedRect(g, statusBg, r, statusRadius);
                UiDrawHelper.DrawRoundedRect(g, statusBd, r, statusRadius, 1.0f);

                int dotD = S(6);
                int dotX = S(8);
                using (SolidBrush db = new SolidBrush(dotColor))
                    g.FillEllipse(db, dotX, (_statusBar.Height - dotD) / 2, dotD, dotD);

                TextFormatFlags mFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                string stTxt = _statusBarText ?? "";
                int stX = dotX + dotD + S(5);
                Size stSz = TextRenderer.MeasureText(g, stTxt, _statusLabel.Font, new Size(200, _statusBar.Height), mFlags);
                int stRightLimit = _statusBar.Width - S(8);
                string capTxt = _triggerChipText ?? "";
                if (capTxt.Length > 0)
                {
                    Font capFont = _keyCapFont != null ? _keyCapFont : _triggerLabel.Font;
                    Size capSz = TextRenderer.MeasureText(g, capTxt, capFont, new Size(200, _statusBar.Height), mFlags);
                    int capW = capSz.Width + S(12);
                    int capH = Math.Min(Math.Max(S(14), _statusBar.Height - S(6)), Math.Max(S(16), capSz.Height + S(4)));
                    int leftLimit = stX + Math.Min(stSz.Width, S(56)) + S(6);
                    int rightEdge = _statusBar.Width - S(4);
                    if (rightEdge - leftLimit >= capW)
                    {
                        Rectangle capRect = new Rectangle(rightEdge - capW, (_statusBar.Height - capH) / 2, capW, capH);
                        DrawCapsuleBadge(g, capRect, capTxt, capFont, chipBg, chipBd, chipFg);
                        stRightLimit = capRect.X - S(4);
                    }
                }
                if (stTxt.Length > 0 && stRightLimit > stX + S(8))
                    TextRenderer.DrawText(g, stTxt, _statusLabel.Font, new Rectangle(stX, 0, stRightLimit - stX, _statusBar.Height), dotColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
            finally { g.SmoothingMode = oldS; g.PixelOffsetMode = oldP; g.TextRenderingHint = oldT; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush headBr = new SolidBrush(_pal.HeadBg))
                g.FillRectangle(headBr, ClientRectangle);
            if (!_collapsed && _headerPanel != null && Height > _headerPanel.Bottom)
            {
                using (SolidBrush bodyBr = new SolidBrush(_pal.Bg))
                    g.FillRectangle(bodyBr, 0, _headerPanel.Bottom, Width, Height - _headerPanel.Bottom);
                if (Width > 2)
                {
                    using (Pen divPen = new Pen(_pal.Divider, 1.0f))
                        g.DrawLine(divPen, 1, Math.Max(1, _headerPanel.Bottom - 1), Width - 2, Math.Max(1, _headerPanel.Bottom - 1));
                }
            }
            if (Width <= 1 || Height <= 1) return;

            SmoothingMode oldS = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.Default;
            try
            {
                Color accentBar = Color.Empty;
                if (IsVisualDirectActive())
                {
                    accentBar = _pal.BrandBlue;
                }
                else if (_triggerEnabled && _triggerPaused)
                {
                    accentBar = _pal.Warning;
                }

                if (!accentBar.IsEmpty)
                {
                    using (SolidBrush accBr = new SolidBrush(accentBar))
                    {
                        g.FillRectangle(accBr, 1, 1, Math.Max(0, Width - 2), S(2));
                    }
                }

                using (Pen borderPen = new Pen(_pal.BorderStrong, 1.0f))
                {
                    g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
                }
            }
            finally
            {
                g.SmoothingMode = oldS;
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
                Win32WindowHelper.MoveTopMostNoActivate(this, clamped.X, clamped.Y);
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
            LayoutHeaderControls();
            Height = collapsed ? S(GetTierCollapsedHeight()) : S(GetTierExpandedHeight());
            Location = ClampToWorkArea(Location.X, Location.Y, GetWorkArea());
            _headerPanel.Invalidate();
            Invalidate();
            CommitVisualState(CaptureCurrentState(), true);
            EventHandler h = CollapsedChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void LayoutHeaderControls()
        {
            int targetW = S(GetTierCardWidth());
            int hdrH = _headerPanel.Height;
            _gripIcon.SetBounds(S(4), (hdrH - S(21)) / 2, S(16), S(21));
            _closeBtn.SetBounds(targetW - S(29), (hdrH - S(22)) / 2, S(22), S(22));
            _collapseBtn.SetBounds(targetW - S(53), (hdrH - S(22)) / 2, S(22), S(22));
            if (_collapsed)
            {
                int titleW = S((ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE) ? 74 : ((ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_STANDARD) ? 60 : 66));
                _titleLabel.SetBounds(S(31), 0, titleW, hdrH);
                int badgeX = _titleLabel.Right + S(4);
                _collapsedBadgeLabel.SetBounds(badgeX, 0, Math.Max(S(24), _collapseBtn.Left - badgeX - S(4)), hdrH);
                _collapsedBadgeLabel.Invalidate();
            }
            else
            {
                _titleLabel.SetBounds(S(22), 0, S(78), hdrH);
                _collapsedBadgeLabel.SetBounds(S(100), 0, Math.Max(S(32), _collapseBtn.Left - S(104)), hdrH);
            }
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
            string nextSig = BuildChoicesSig(nextChoices);

            BarVisualState nextState = CaptureCurrentState();
            nextState.ChoicesSig = nextSig;
            nextState.SelectedTemplate = nextSelected;
            if (_hasAppliedState && _lastAppliedState.EqualsState(nextState) && _templateCombo.SelectedIndex == nextIdx)
            {
                return;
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
            CommitVisualState(CaptureCurrentState(), true);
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
            CommitVisualState(CaptureCurrentState(), true);
        }

        private void UpdateChoiceToolTips()
        {
            if (_toolTip == null) return;
            string fullTip = string.IsNullOrEmpty(_selectedTemplate) ? "暂无模板" : _selectedTemplate;
            if (!string.Equals(_lastChoiceTip, fullTip, StringComparison.Ordinal))
            {
                _lastChoiceTip = fullTip;
                _toolTip.SetToolTip(_templateCombo, fullTip);
                _toolTip.SetToolTip(_collapsedBadgeLabel, fullTip);
            }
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
            CommitVisualState(CaptureCurrentState(), true);
            RaiseTemplateSelected();
            return true;
        }

        public void SetTriggerStatus(bool enabled, bool paused, string triggerKey)
        {
            bool normPaused = enabled && paused;
            string cleanKey = (triggerKey ?? "").Trim();
            string normKey = string.IsNullOrEmpty(cleanKey) ? StartpointClick.DEFAULT_TRIGGER_KEY : cleanKey;

            BarVisualState nextState = CaptureCurrentState();
            nextState.TriggerEnabled = enabled;
            nextState.TriggerPaused = normPaused;
            nextState.TriggerKey = normKey;
            if (_hasAppliedState && _lastAppliedState.EqualsState(nextState))
            {
                return;
            }

            _triggerEnabled = enabled;
            _triggerPaused = normPaused;
            _triggerKey = normKey;
            UpdateDirectClickButtonState();
            UpdateTriggerVisuals();
            CommitVisualState(nextState, true);
        }

        public void SetDirectClickMode(bool active)
        {
            BarVisualState nextState = CaptureCurrentState();
            nextState.DirectClickActive = active;
            if (_hasAppliedState && _lastAppliedState.EqualsState(nextState))
            {
                return;
            }

            _directClickActive = active;
            UpdateDirectClickButtonState();
            UpdateTriggerVisuals();
            CommitVisualState(nextState, true);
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
                string nextTip = active
                    ? "左键直点已开启：单击精雕画布即可设起点生成刀路（Esc 或切离精雕自动关闭）"
                    : "开启后在精雕画布直接左键单击即可设起点生成刀路，无需按住触发键";
                if (!string.Equals(_lastDirectBtnTip, nextTip, StringComparison.Ordinal))
                {
                    _lastDirectBtnTip = nextTip;
                    _toolTip.SetToolTip(_directClickBtn, nextTip);
                }
            }
            _directClickBtn.Invalidate();
        }

        private void UpdateTriggerVisuals()
        {
            if (!_triggerEnabled)
            {
                _statusBarText = "未开启"; _statusDotColor = _pal.Muted; _triggerChipText = "仅手动";
                _statusBarBg = _pal.SurfaceAlt; _statusBarBorder = _pal.CardBorder;
                _chipBg = _pal.NumBg; _chipBorder = _pal.NumBorder; _chipFg = _pal.Muted;
            }
            else if (_triggerPaused)
            {
                _statusBarText = "已暂停"; _statusDotColor = _pal.Warning; _triggerChipText = _triggerKey + "+左键";
                _statusBarBg = _pal.IsDark ? _pal.SurfaceAlt : _pal.WarningSoft; _statusBarBorder = _pal.WarningBorder;
                _chipBg = _pal.NumBg; _chipBorder = _pal.NumBorder; _chipFg = _pal.Muted;
            }
            else if (IsVisualDirectActive())
            {
                _statusBarText = "直点中"; _statusDotColor = _pal.BrandBlue; _triggerChipText = "左键直点";
                _statusBarBg = _pal.BrandBlueSoft; _statusBarBorder = _pal.BrandBlueBorder;
                _chipBg = _pal.QChipHoverBg; _chipBorder = _pal.BrandBlue; _chipFg = _pal.BrandBlue;
            }
            else
            {
                _statusBarText = "就绪"; _statusDotColor = _pal.Success; _triggerChipText = _triggerKey + "+左键";
                _statusBarBg = _pal.SurfaceAlt; _statusBarBorder = _pal.CardBorder;
                _chipBg = _pal.QChipBg; _chipBorder = _pal.QChipBorder; _chipFg = _pal.QChipFg;
            }

            _statusBar.BackColor = _pal.Bg;
            _statusLabel.BackColor = _statusBarBg; _statusLabel.Text = _statusBarText; _statusLabel.ForeColor = _statusDotColor;
            _triggerLabel.BackColor = _statusBarBg; _triggerLabel.Text = _triggerChipText; _triggerLabel.ForeColor = _statusDotColor;
            _headerPanel.Invalidate();
            _collapsedBadgeLabel.Invalidate();
            _statusBar.Invalidate();
            Invalidate();
        }

        private void OnComboSelectedChanged(object sender, EventArgs e)
        {
            if (_suppressComboEvent || _templateCombo.SelectedItem == null) return;
            _selectedTemplate = Convert.ToString(_templateCombo.SelectedItem);
            SyncChoiceControlStates();
            CommitVisualState(CaptureCurrentState(), true);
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
            _themeDirty = false;
            _pal = palette != null ? palette : ThemePalette.Current;

            BackColor = _pal.HeadBg;
            int targetW = S(GetTierCardWidth());
            if (Width != targetW) Width = targetW;
            _headerPanel.BackColor = _pal.HeadBg;
            _headerPanel.Height = S(GetTierCollapsedHeight() - 6);
            _gripIcon.BackColor = _pal.HeadBg;
            _gripIcon.Invalidate();

            string sMode = ThemePalette.ActiveFontScale;
            float basePt = (sMode == ThemePalette.FONT_SCALE_XLARGE) ? 10.2f
                : ((sMode == ThemePalette.FONT_SCALE_STANDARD) ? 8.6f : 9.4f);

            LayoutHeaderControls();

            _titleLabel.BackColor = _pal.HeadBg;
            _titleLabel.ForeColor = _pal.Text;
            _titleLabel.Font = ThemePalette.CreateSizedFont(basePt + 0.2f, FontStyle.Bold);
            _collapsedBadgeLabel.BackColor = _pal.HeadBg;
            _collapsedBadgeLabel.ForeColor = _pal.QChipFg;
            _collapsedBadgeLabel.Font = ThemePalette.CreateSizedFont(Math.Max(7.8f, basePt - 0.8f), FontStyle.Bold);

            _collapseBtn.ApplyTheme(_pal);
            _closeBtn.Font = ThemePalette.CreateSizedFont(basePt + 0.6f, FontStyle.Bold);
            _closeBtn.ApplyTheme(_pal);

            _bodyPanel.BackColor = _pal.Bg;
            _selectorRow.BackColor = _pal.Bg;
            _statusBar.BackColor = _pal.Bg;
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
            _keyCapFont = ThemePalette.CreateSizedFont(Math.Max(7.8f, basePt - 0.8f), FontStyle.Bold);
            UpdateTriggerVisuals();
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
            }
            base.Dispose(disposing);
        }
    }
}
