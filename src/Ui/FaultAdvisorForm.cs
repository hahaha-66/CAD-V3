using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public sealed class FaultAdviceItem
    {
        public string Label;
        public string Detail;
        public string Fix;
        public List<string> Handles;

        public FaultAdviceItem(string label, string detail, string fix, IEnumerable<string> handles)
        {
            Label = label ?? "";
            Detail = detail ?? "";
            Fix = fix ?? "";
            Handles = new List<string>();
            if (handles != null)
            {
                foreach (string h in handles)
                {
                    if (!string.IsNullOrEmpty(h))
                    {
                        Handles.Add(h);
                    }
                }
            }
        }
    }

    public sealed class FaultAdvice
    {
        public string Title = "任务异常排查";
        public string Severity = "warning";
        public string ErrorCode = "";
        public string DrawingName = "";
        public string TaskName = "";
        public string Reason = "任务未成功完成";
        public string TechnicalDetail = "";
        public List<string> Steps = new List<string>();
        public List<FaultAdviceItem> Items = new List<FaultAdviceItem>();
        public string PrimaryActionLabel = "";
    }

    public sealed class LocateHandlesEventArgs : EventArgs
    {
        public readonly FaultAdviceItem Item;
        public readonly string[] Handles;

        public LocateHandlesEventArgs(FaultAdviceItem item, string[] handles)
        {
            Item = item;
            Handles = handles != null ? handles : new string[0];
        }
    }

    /// <summary>
    /// Resizable fault advisor & CAD entity-handle locator dialog.
    /// Default TopMost = false with optional per-dialog pin toggle button.
    /// Mirrored 1:1 from V2 src/ui/widgets/fault_advisor.py.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class FaultAdvisorForm : Form
    {
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private readonly float _dpiScale;
        private FaultAdvice _advice;
        private bool _pinned = false;
        private bool _techExpanded = false;
        private bool _themeDirty;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        private Panel _severityBar;
        private Panel _headerPanel;
        private Label _titleLabel;
        private Label _codeBadge;
        private RoundedButton _pinButton;
        private Panel _ctxStrip;
        private Label _ctxLabel;
        private Label _safeLabel;
        private Panel _ctxDivider;
        private Panel _bodyPanel;
        private SurfaceCard _reasonBox;
        private Label _reasonIcon;
        private Label _reasonText;
        private Label _itemsHeader;
        private SurfaceCard _itemsOuter;
        private FlowLayoutPanel _itemsFlow;
        private Label _stepsHeader;
        private SurfaceCard _stepsCard;
        private Panel _techWrap;
        private RoundedButton _techToggleBtn;
        private SurfaceCard _techPanel;
        private TextBox _techTextBox;
        private Panel _footerDivider;
        private Panel _footerBar;
        private RoundedButton _primaryBtn;
        private RoundedButton _retryBtn;
        private RoundedButton _closeBtn;

        public event EventHandler<LocateHandlesEventArgs> LocateHandlesRequested;
        public event EventHandler RetryRequested;
        public event EventHandler PrimaryActionRequested;

        public FaultAdvisorForm(FaultAdvice advice)
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _advice = advice != null ? advice : new FaultAdvice();

            Text = string.IsNullOrEmpty(_advice.Title) ? "异常排查" : _advice.Title;
            AppIconHelper.Apply(this);
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            TopMost = false;
            ShowInTaskbar = true;
            Win32WindowHelper.FitToWorkArea(this, null, 820, _advice.Items.Count > 0 ? 640 : 480, 620, 420);
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildLayout();
            PopulateContent();
            ApplyTheme(_pal);

            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public bool IsPinned
        {
            get { return _pinned; }
        }

        public FaultAdvice Advice
        {
            get { return _advice; }
        }

        public void SetAdvice(FaultAdvice advice)
        {
            _advice = advice != null ? advice : new FaultAdvice();
            Text = string.IsNullOrEmpty(_advice.Title) ? "异常排查" : _advice.Title;
            PopulateContent();
            ApplyTheme(_pal);
        }

        private void BuildLayout()
        {
            // 1. Top 2px severity bar (T3 hairline)
            _severityBar = new Panel();
            _severityBar.Dock = DockStyle.Top;
            _severityBar.Height = Math.Max(2, S(2));

            // 2. Header row
            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = S(46);
            _headerPanel.Padding = new Padding(S(16), S(8), S(16), S(8));

            _pinButton = new RoundedButton();
            _pinButton.Dock = DockStyle.Right;
            _pinButton.Width = S(72);
            _pinButton.CornerRadius = 6;
            _pinButton.Variant = UiButtonVariant.Secondary;
            _pinButton.Text = "置顶";
            _pinButton.Click += delegate { TogglePin(); };

            Panel pinSpacer = new Panel();
            pinSpacer.Dock = DockStyle.Right;
            pinSpacer.Width = S(8);

            _codeBadge = new Label();
            _codeBadge.Dock = DockStyle.Right;
            _codeBadge.AutoSize = false;
            _codeBadge.Width = S(148);
            _codeBadge.TextAlign = ContentAlignment.MiddleCenter;
            _codeBadge.Visible = false;
            _codeBadge.Paint += OnCodeBadgePaint;

            _titleLabel = new Label();
            _titleLabel.Dock = DockStyle.Fill;
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _titleLabel.AutoEllipsis = true;

            _headerPanel.Controls.Add(_titleLabel);
            _headerPanel.Controls.Add(_codeBadge);
            _headerPanel.Controls.Add(pinSpacer);
            _headerPanel.Controls.Add(_pinButton);

            // 3. Context strip (subtle RailBg band, separated cleanly from body by 1px divider)
            _ctxStrip = new Panel();
            _ctxStrip.Dock = DockStyle.Top;
            _ctxStrip.Height = S(28);
            _ctxStrip.Padding = new Padding(S(16), 0, S(16), 0);

            _ctxLabel = new Label();
            _ctxLabel.Dock = DockStyle.Fill;
            _ctxLabel.TextAlign = ContentAlignment.MiddleLeft;
            _ctxLabel.AutoEllipsis = true;

            _safeLabel = new Label();
            _safeLabel.Dock = DockStyle.Right;
            _safeLabel.Width = S(175);
            _safeLabel.Text = "● 原图安全 · 未自动保存";
            _safeLabel.TextAlign = ContentAlignment.MiddleRight;

            _ctxStrip.Controls.Add(_ctxLabel);
            _ctxStrip.Controls.Add(_safeLabel);

            _ctxDivider = new Panel();
            _ctxDivider.Dock = DockStyle.Top;
            _ctxDivider.Height = 1;

            // 4. Footer action bar (docked bottom before body so shrink never clips buttons)
            _footerBar = new Panel();
            _footerBar.Dock = DockStyle.Bottom;
            _footerBar.Height = S(48);
            _footerBar.Padding = new Padding(S(16), S(8), S(16), S(8));

            _primaryBtn = new RoundedButton();
            _primaryBtn.Dock = DockStyle.Left;
            _primaryBtn.Width = S(112);
            _primaryBtn.CornerRadius = 7;
            _primaryBtn.Variant = UiButtonVariant.Soft;
            _primaryBtn.Visible = false;
            _primaryBtn.Click += delegate
            {
                EventHandler h = PrimaryActionRequested;
                if (h != null) h(this, EventArgs.Empty);
            };

            Panel fSpacer1 = new Panel();
            fSpacer1.Dock = DockStyle.Left;
            fSpacer1.Width = S(8);

            _retryBtn = new RoundedButton();
            _retryBtn.Dock = DockStyle.Left;
            _retryBtn.Width = S(148);
            _retryBtn.CornerRadius = 7;
            _retryBtn.Variant = UiButtonVariant.Primary;
            _retryBtn.Text = "我已改好，立即重试";
            _retryBtn.Click += delegate
            {
                EventHandler h = RetryRequested;
                if (h != null) h(this, EventArgs.Empty);
                Close();
            };

            _closeBtn = new RoundedButton();
            _closeBtn.Dock = DockStyle.Right;
            _closeBtn.Width = S(96);
            _closeBtn.CornerRadius = 7;
            _closeBtn.Variant = UiButtonVariant.Secondary;
            _closeBtn.Text = "我知道了";
            _closeBtn.Click += delegate { Close(); };

            _footerBar.Controls.Add(_retryBtn);
            _footerBar.Controls.Add(fSpacer1);
            _footerBar.Controls.Add(_primaryBtn);
            _footerBar.Controls.Add(_closeBtn);

            _footerDivider = new Panel();
            _footerDivider.Dock = DockStyle.Bottom;
            _footerDivider.Height = 1;

            // 5. Body container
            _bodyPanel = new Panel();
            _bodyPanel.Dock = DockStyle.Fill;
            _bodyPanel.Padding = new Padding(S(16), S(10), S(16), S(10));

            // 5a. Reason banner card
            _reasonBox = new SurfaceCard();
            _reasonBox.Dock = DockStyle.Top;
            _reasonBox.Height = S(56);
            _reasonBox.ShowShadow = false;
            _reasonBox.CornerRadius = S(8);
            _reasonBox.Padding = new Padding(S(12), S(6), S(10), S(6));

            _reasonIcon = new Label();
            _reasonIcon.Dock = DockStyle.Left;
            _reasonIcon.Width = S(30);
            _reasonIcon.TextAlign = ContentAlignment.MiddleCenter;
            _reasonIcon.Paint += OnReasonIconPaint;

            _reasonText = new Label();
            _reasonText.Dock = DockStyle.Fill;
            _reasonText.TextAlign = ContentAlignment.MiddleLeft;
            _reasonText.Padding = new Padding(S(4), S(2), S(6), S(2));

            _reasonBox.Controls.Add(_reasonText);
            _reasonBox.Controls.Add(_reasonIcon);

            // 5b. Items list (fills available space when items exist)
            _itemsHeader = new Label();
            _itemsHeader.Dock = DockStyle.Top;
            _itemsHeader.Height = S(28);
            _itemsHeader.TextAlign = ContentAlignment.BottomLeft;
            _itemsHeader.Padding = new Padding(0, S(6), 0, S(2));

            _itemsOuter = new SurfaceCard();
            _itemsOuter.Dock = DockStyle.Fill;
            _itemsOuter.ShowShadow = false;
            _itemsOuter.CornerRadius = S(8);
            _itemsOuter.Padding = new Padding(S(8), S(8), S(6), S(8));

            _itemsFlow = new FlowLayoutPanel();
            _itemsFlow.Dock = DockStyle.Fill;
            _itemsFlow.FlowDirection = FlowDirection.TopDown;
            _itemsFlow.WrapContents = false;
            _itemsFlow.AutoScroll = true;
            _itemsFlow.Resize += delegate { SyncItemRowWidths(); };
            Win32WindowHelper.EnableDoubleBuffer(_itemsFlow);
            _itemsOuter.Controls.Add(_itemsFlow);

            // 5c. Troubleshooting steps card (bottom docked so items scroll smoothly)
            _stepsHeader = new Label();
            _stepsHeader.Dock = DockStyle.Bottom;
            _stepsHeader.Height = S(26);
            _stepsHeader.Text = "自助排查步骤";
            _stepsHeader.TextAlign = ContentAlignment.BottomLeft;

            _stepsCard = new SurfaceCard();
            _stepsCard.Dock = DockStyle.Bottom;
            _stepsCard.ShowShadow = false;
            _stepsCard.CornerRadius = S(8);
            _stepsCard.AutoSize = true;
            _stepsCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _stepsCard.Padding = new Padding(S(12), S(8), S(12), S(8));

            // 5d. Collapsible technical details
            _techWrap = new Panel();
            _techWrap.Dock = DockStyle.Bottom;
            _techWrap.AutoSize = true;
            _techWrap.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _techWrap.Padding = new Padding(0, S(6), 0, 0);

            _techToggleBtn = new RoundedButton();
            _techToggleBtn.Dock = DockStyle.Top;
            _techToggleBtn.Height = S(26);
            _techToggleBtn.CornerRadius = 6;
            _techToggleBtn.Variant = UiButtonVariant.Ghost;
            _techToggleBtn.IconName = "chevron_right";
            _techToggleBtn.IconSize = 11;
            _techToggleBtn.Text = "展开技术详情";
            _techToggleBtn.Click += delegate { ToggleTechPanel(); };

            _techPanel = new SurfaceCard();
            _techPanel.Dock = DockStyle.Top;
            _techPanel.ShowShadow = false;
            _techPanel.CornerRadius = S(8);
            _techPanel.UseMutedSurface = true;
            _techPanel.Height = S(90);
            _techPanel.Padding = new Padding(S(8), S(6), S(8), S(6));
            _techPanel.Visible = false;

            _techTextBox = new TextBox();
            _techTextBox.Dock = DockStyle.Fill;
            _techTextBox.Multiline = true;
            _techTextBox.ReadOnly = true;
            _techTextBox.BorderStyle = BorderStyle.None;
            _techTextBox.ScrollBars = ScrollBars.Vertical;
            _techPanel.Controls.Add(_techTextBox);

            _techWrap.Controls.Add(_techPanel);
            _techWrap.Controls.Add(_techToggleBtn);

            _bodyPanel.Controls.Add(_itemsOuter);
            _bodyPanel.Controls.Add(_itemsHeader);
            _bodyPanel.Controls.Add(_reasonBox);
            _bodyPanel.Controls.Add(_stepsCard);
            _bodyPanel.Controls.Add(_stepsHeader);
            _bodyPanel.Controls.Add(_techWrap);

            // Dock order on Form
            Controls.Add(_bodyPanel);
            Controls.Add(_footerDivider);
            Controls.Add(_footerBar);
            Controls.Add(_ctxDivider);
            Controls.Add(_ctxStrip);
            Controls.Add(_headerPanel);
            Controls.Add(_severityBar);
        }

        private void PopulateContent()
        {
            _titleLabel.Text = string.IsNullOrEmpty(_advice.Title) ? "异常排查" : _advice.Title;

            if (!string.IsNullOrEmpty(_advice.ErrorCode))
            {
                _codeBadge.Text = _advice.ErrorCode;
                _codeBadge.Visible = true;
                SyncCodeBadgeWidth();
                _codeBadge.Invalidate();
            }
            else
            {
                _codeBadge.Visible = false;
            }

            List<string> ctxParts = new List<string>();
            if (!string.IsNullOrEmpty(_advice.DrawingName)) ctxParts.Add("图纸：" + _advice.DrawingName);
            if (!string.IsNullOrEmpty(_advice.TaskName)) ctxParts.Add("任务：" + _advice.TaskName);
            _ctxLabel.Text = ctxParts.Count > 0 ? string.Join("  ·  ", ctxParts.ToArray()) : "任务异常排查";

            _reasonText.Text = string.IsNullOrEmpty(_advice.Reason) ? "任务未成功完成" : _advice.Reason;
            _reasonIcon.Text = "";
            _reasonIcon.Invalidate();

            if (!string.IsNullOrEmpty(_advice.PrimaryActionLabel))
            {
                _primaryBtn.Text = _advice.PrimaryActionLabel;
                _primaryBtn.Visible = true;
            }
            else
            {
                _primaryBtn.Visible = false;
            }

            // Items list
            Win32WindowHelper.ClearAndDisposeChildren(_itemsFlow);
            bool hasItems = _advice.Items != null && _advice.Items.Count > 0;
            _itemsHeader.Visible = hasItems;
            _itemsOuter.Visible = hasItems;
            if (hasItems)
            {
                _itemsHeader.Text = "异常项清单（" + _advice.Items.Count + " 项）";
                for (int i = 0; i < _advice.Items.Count; i++)
                {
                    _itemsFlow.Controls.Add(BuildItemRow(_advice.Items[i], i));
                }
                SyncItemRowWidths();
            }

            // Steps card
            Win32WindowHelper.ClearAndDisposeChildren(_stepsCard);
            bool hasSteps = _advice.Steps != null && _advice.Steps.Count > 0;
            _stepsHeader.Visible = hasSteps;
            _stepsCard.Visible = hasSteps;
            if (hasSteps)
            {
                TableLayoutPanel tbl = new TableLayoutPanel();
                tbl.Dock = DockStyle.Fill;
                tbl.AutoSize = true;
                tbl.ColumnCount = 2;
                tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26.0f * _dpiScale));
                tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                for (int i = 0; i < _advice.Steps.Count; i++)
                {
                    Label num = new Label();
                    num.Text = (i + 1) + ".";
                    num.AutoSize = true;
                    num.Margin = new Padding(0, S(3), S(2), S(3));
                    num.Tag = "step_num";

                    Label txt = new Label();
                    txt.Text = _advice.Steps[i];
                    txt.AutoSize = true;
                    txt.MaximumSize = new Size(Math.Max(S(280), Width - S(100)), 0);
                    txt.Margin = new Padding(0, S(3), S(4), S(3));
                    txt.Tag = "step_txt";

                    tbl.Controls.Add(num, 0, i);
                    tbl.Controls.Add(txt, 1, i);
                }
                _stepsCard.Controls.Add(tbl);
            }

            // Technical details
            bool hasTech = !string.IsNullOrEmpty(_advice.TechnicalDetail);
            _techWrap.Visible = hasTech;
            _techTextBox.Text = _advice.TechnicalDetail ?? "";
            _techExpanded = false;
            _techPanel.Visible = false;
            _techToggleBtn.IconName = "chevron_right";
            _techToggleBtn.Text = "展开技术详情";
        }

        private Panel BuildItemRow(FaultAdviceItem item, int index)
        {
            SurfaceCard row = new SurfaceCard();
            row.Height = S(54);
            row.ShowShadow = false;
            row.CornerRadius = 7;
            row.UseMutedSurface = true;
            row.AccentStripeColor = ResolveSeverityColor(_pal);
            row.Margin = new Padding(0, 0, 0, S(5));
            row.Padding = new Padding(S(12), S(6), S(10), S(6));
            row.Tag = "item_row";

            RoundedButton locBtn = null;
            if (item.Handles != null && item.Handles.Count > 0)
            {
                FaultAdviceItem captured = item;
                locBtn = new RoundedButton();
                locBtn.Dock = DockStyle.Right;
                locBtn.Width = S(96);
                locBtn.CornerRadius = 6;
                locBtn.Variant = UiButtonVariant.Soft;
                locBtn.IconName = "crosshair";
                locBtn.IconSize = 12;
                locBtn.Text = "CAD定位";
                locBtn.Tag = "loc_btn";
                locBtn.Click += delegate
                {
                    EventHandler<LocateHandlesEventArgs> handler = LocateHandlesRequested;
                    if (handler != null)
                    {
                        handler(this, new LocateHandlesEventArgs(captured, captured.Handles.ToArray()));
                    }
                };
            }

            Panel textCol = new Panel();
            textCol.Dock = DockStyle.Fill;
            if (locBtn != null)
            {
                textCol.Padding = new Padding(0, 0, S(8), 0);
            }

            Label lbl = new Label();
            lbl.Dock = DockStyle.Top;
            lbl.Height = S(20);
            lbl.Text = string.IsNullOrEmpty(item.Label) ? ("问题项 " + (index + 1)) : item.Label;
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.AutoEllipsis = true;
            lbl.Tag = "item_lbl";

            string sub = "";
            if (!string.IsNullOrEmpty(item.Detail) && !string.IsNullOrEmpty(item.Fix))
            {
                sub = item.Detail + " → " + item.Fix;
            }
            else if (!string.IsNullOrEmpty(item.Detail))
            {
                sub = item.Detail;
            }
            else if (!string.IsNullOrEmpty(item.Fix))
            {
                sub = item.Fix;
            }

            Label subLbl = new Label();
            subLbl.Dock = DockStyle.Fill;
            subLbl.Text = sub;
            subLbl.TextAlign = ContentAlignment.MiddleLeft;
            subLbl.AutoEllipsis = true;
            subLbl.Tag = "item_sub";

            textCol.Controls.Add(subLbl);
            textCol.Controls.Add(lbl);
            // Dock order: Fill first, Right second so locBtn reserves right edge without overlapping textCol.
            row.Controls.Add(textCol);
            if (locBtn != null)
            {
                row.Controls.Add(locBtn);
            }
            return row;
        }

        private void SyncItemRowWidths()
        {
            int targetW = Math.Max(200, _itemsFlow.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
            for (int i = 0; i < _itemsFlow.Controls.Count; i++)
            {
                Control c = _itemsFlow.Controls[i];
                if (c.Width != targetW)
                {
                    c.Width = targetW;
                }
            }
        }

        private void TogglePin()
        {
            _pinned = !_pinned;
            TopMost = _pinned;
            SyncPinVisual();
        }

        private void ToggleTechPanel()
        {
            _techExpanded = !_techExpanded;
            _techPanel.Visible = _techExpanded;
            _techToggleBtn.IconName = _techExpanded ? "chevron_down" : "chevron_right";
            _techToggleBtn.Text = _techExpanded ? "收起技术详情" : "展开技术详情";
            _techToggleBtn.Invalidate();
        }

        private bool IsDangerSeverity()
        {
            return (_advice.Severity ?? "").Trim().ToLowerInvariant() == "danger";
        }

        private bool IsInfoSeverity()
        {
            string s = (_advice.Severity ?? "").Trim().ToLowerInvariant();
            return s == "info" || s == "accent";
        }

        private Color ResolveSeverityColor(ThemePalette pal)
        {
            return IsDangerSeverity() ? pal.Danger : (IsInfoSeverity() ? pal.Accent : pal.Warning);
        }

        private Color ResolveSeveritySoftColor(ThemePalette pal)
        {
            return IsDangerSeverity() ? pal.DangerSoft : (IsInfoSeverity() ? pal.InfoSoft : pal.WarningSoft);
        }

        private Color ResolveSeverityBorderColor(ThemePalette pal)
        {
            return IsDangerSeverity() ? pal.DangerBorder : (IsInfoSeverity() ? pal.InfoBorder : pal.WarningBorder);
        }

        private void SyncCodeBadgeWidth()
        {
            if (string.IsNullOrEmpty(_codeBadge.Text))
            {
                return;
            }
            Font f = _codeBadge.Font != null ? _codeBadge.Font : ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            Size sz = TextRenderer.MeasureText(_codeBadge.Text, f, new Size(280, 40), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int targetW = Math.Max(S(88), Math.Min(S(240), sz.Width + S(20)));
            if (_codeBadge.Width != targetW)
            {
                _codeBadge.Width = targetW;
            }
        }

        private void OnCodeBadgePaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            using (SolidBrush bgBr = new SolidBrush(pal.Bg))
            {
                g.FillRectangle(bgBr, _codeBadge.ClientRectangle);
            }
            if (!_codeBadge.Visible || string.IsNullOrEmpty(_codeBadge.Text))
            {
                return;
            }

            Color sevBar = ResolveSeverityColor(pal);
            Color sevSoft = ResolveSeveritySoftColor(pal);
            Color sevBorder = ResolveSeverityBorderColor(pal);

            int badgeH = Math.Min(_codeBadge.Height - S(2), Math.Max(S(20), _codeBadge.Font.Height + S(6)));
            int badgeY = Math.Max(0, (_codeBadge.Height - badgeH) / 2);
            Rectangle badgeRect = new Rectangle(0, badgeY, Math.Max(2, _codeBadge.Width - 1), Math.Max(2, badgeH - 1));
            int radius = Math.Min(S(6), badgeRect.Height / 2);

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                UiDrawHelper.FillRoundedRect(g, sevSoft, badgeRect, radius);
                UiDrawHelper.DrawRoundedRect(g, sevBorder, badgeRect, radius, 1.0f);
            }
            finally
            {
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }

            Rectangle textRect = new Rectangle(badgeRect.X + S(6), badgeRect.Y, Math.Max(4, badgeRect.Width - S(12)), badgeRect.Height);
            TextRenderer.DrawText(
                g,
                _codeBadge.Text,
                _codeBadge.Font,
                textRect,
                sevBar,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void OnReasonIconPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            using (SolidBrush bgBr = new SolidBrush(pal.CardBg))
            {
                g.FillRectangle(bgBr, _reasonIcon.ClientRectangle);
            }

            Rectangle bounds = _reasonIcon.ClientRectangle;
            float size = Math.Min(bounds.Width, bounds.Height) - S(4);
            if (size < 12.0f)
            {
                return;
            }

            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            RectangleF circle = new RectangleF(cx - size * 0.5f, cy - size * 0.5f, size, size);

            Color soft = ResolveSeveritySoftColor(pal);
            Color border = ResolveSeverityBorderColor(pal);
            Color accent = ResolveSeverityColor(pal);

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                using (SolidBrush fillBr = new SolidBrush(soft))
                using (Pen ringPen = new Pen(border, 1.2f))
                {
                    g.FillEllipse(fillBr, circle);
                    g.DrawEllipse(ringPen, circle);
                }

                float stroke = Math.Max(1.8f, size * 0.085f);
                using (Pen pen = new Pen(accent, stroke))
                using (SolidBrush dotBr = new SolidBrush(accent))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;

                    if (IsDangerSeverity())
                    {
                        float d = size * 0.17f;
                        g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                        g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
                    }
                    else if (IsInfoSeverity())
                    {
                        float idot = Math.Max(2.4f, stroke * 1.15f);
                        g.FillEllipse(dotBr, cx - idot * 0.5f, cy - size * 0.24f, idot, idot);
                        g.DrawLine(pen, cx, cy - size * 0.05f, cx, cy + size * 0.22f);
                    }
                    else
                    {
                        float dot = Math.Max(2.4f, stroke * 1.15f);
                        g.DrawLine(pen, cx, cy - size * 0.22f, cx, cy + size * 0.06f);
                        g.FillEllipse(dotBr, cx - dot * 0.5f, cy + size * 0.18f, dot, dot);
                    }
                }
            }
            finally
            {
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
        }

        private void SyncPinVisual()
        {
            _pinButton.Text = _pinned ? "已置顶" : "置顶";
            _pinButton.Variant = _pinned ? UiButtonVariant.Soft : UiButtonVariant.Secondary;
            _pinButton.ApplyTheme(_pal);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                Close();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                if (ActiveControl is ButtonBase)
                {
                    return;
                }
                e.SuppressKeyPress = true;
                Close();
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _themeDirty = false;
            _pal = palette != null ? palette : ThemePalette.Current;
            string curFontScale = ThemePalette.ActiveFontScale;
            bool fontChanged = (_lastAppliedFontScale == null || _lastAppliedFontScale != curFontScale);

            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    Color sevBar = ResolveSeverityColor(_pal);

                    BackColor = _pal.Bg;
                    _severityBar.BackColor = sevBar;
                    _headerPanel.BackColor = _pal.Bg;
                    _titleLabel.ForeColor = _pal.Text;
                    _codeBadge.BackColor = _pal.Bg;
                    _codeBadge.ForeColor = sevBar;
                    _codeBadge.Invalidate();

                    _ctxStrip.BackColor = _pal.RailBg;
                    _ctxLabel.ForeColor = _pal.TextSecondary;
                    _safeLabel.ForeColor = _pal.Success;
                    _ctxDivider.BackColor = _pal.Divider;

                    _bodyPanel.BackColor = _pal.Bg;
                    _reasonBox.BackColorOverride = _pal.CardBg;
                    _reasonBox.AccentStripeColor = sevBar;
                    _reasonBox.BorderColorOverride = Color.Empty;
                    _reasonBox.ApplyTheme(_pal);
                    _reasonIcon.BackColor = _pal.CardBg;
                    _reasonIcon.ForeColor = sevBar;
                    _reasonIcon.Invalidate();
                    _reasonText.BackColor = _pal.CardBg;
                    _reasonText.ForeColor = _pal.Text;

                    _itemsHeader.ForeColor = _pal.PanelFg;
                    _itemsOuter.ApplyTheme(_pal);
                    _itemsFlow.BackColor = _pal.CardBg;

                    ApplyItemRowTheme(_itemsFlow);

                    _stepsHeader.ForeColor = _pal.PanelFg;
                    _stepsCard.ApplyTheme(_pal);
                    ApplyStepTheme(_stepsCard);

                    _techWrap.BackColor = _pal.Bg;
                    _techToggleBtn.Variant = UiButtonVariant.Ghost;
                    _techToggleBtn.ApplyTheme(_pal);
                    _techPanel.ApplyTheme(_pal);
                    _techTextBox.BackColor = _pal.SurfaceAlt;
                    _techTextBox.ForeColor = _pal.TextSecondary;

                    _footerDivider.BackColor = _pal.Divider;
                    _footerBar.BackColor = _pal.RailBg;

                    _primaryBtn.Variant = UiButtonVariant.Soft;
                    _primaryBtn.ApplyTheme(_pal);

                    _retryBtn.Variant = UiButtonVariant.Primary;
                    _retryBtn.ApplyTheme(_pal);

                    _closeBtn.Variant = UiButtonVariant.Secondary;
                    _closeBtn.ApplyTheme(_pal);

                    SyncPinVisual();
                    if (fontChanged)
                    {
                        RefreshFonts();
                    }
                    Win32WindowHelper.ApplyTitleBarTheme(this, _pal.IsDark);
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void ApplyItemRowTheme(Control root)
        {
            Color sevBar = ResolveSeverityColor(_pal);
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "item_row" && c is SurfaceCard)
                {
                    SurfaceCard card = (SurfaceCard)c;
                    card.AccentStripeColor = sevBar;
                    card.ApplyTheme(_pal);
                }
                else if (tag == "item_lbl") c.ForeColor = _pal.Text;
                else if (tag == "item_sub") c.ForeColor = _pal.TextSecondary;
                else if (tag == "loc_btn" && c is RoundedButton) ((RoundedButton)c).ApplyTheme(_pal);
                if (c.HasChildren) ApplyItemRowTheme(c);
            }
        }

        private void ApplyStepTheme(Control root)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "step_num") c.ForeColor = _pal.Accent;
                else if (tag == "step_txt") c.ForeColor = _pal.Text;
                if (c.HasChildren) ApplyStepTheme(c);
            }
        }

        public void RefreshFonts()
        {
            if (IsDisposed) return;
            _lastAppliedFontScale = ThemePalette.ActiveFontScale;
            _titleLabel.Font = ThemePalette.CreateFont("dialog_title", 12.0f, FontStyle.Bold, null);
            _codeBadge.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            _pinButton.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            _ctxLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _safeLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            _reasonIcon.Font = ThemePalette.CreateFont("dialog_title", 12.0f, FontStyle.Bold, null);
            _reasonText.Font = ThemePalette.CreateFont("section", 10.5f, FontStyle.Bold, null);
            _itemsHeader.Font = ThemePalette.CreateFont("section", 10.0f, FontStyle.Bold, null);
            _stepsHeader.Font = ThemePalette.CreateFont("section", 10.0f, FontStyle.Bold, null);
            _techToggleBtn.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
            _techTextBox.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            _primaryBtn.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Bold, null);
            _retryBtn.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Bold, null);
            _closeBtn.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Bold, null);

            Font itemTitleFont = ThemePalette.CreateFont("body", 9.2f, FontStyle.Bold, null);
            Font itemSubFont = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            ApplyFontsByTag(_itemsFlow, itemTitleFont, itemSubFont);
            ApplyFontsByTag(_stepsCard, itemTitleFont, itemSubFont);
            SyncCodeBadgeWidth();
            _codeBadge.Invalidate();
            _reasonIcon.Invalidate();
        }

        private static void ApplyFontsByTag(Control root, Font boldFont, Font normalFont)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "item_lbl" || tag == "step_num" || tag == "loc_btn") c.Font = boldFont;
                else if (tag == "item_sub" || tag == "step_txt") c.Font = normalFont;
                if (c.HasChildren) ApplyFontsByTag(c, boldFont, normalFont);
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
            Win32WindowHelper.PostUiSafe(this, delegate { RefreshFonts(); });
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
    }
}
