using System;
using System.Collections.Generic;
using System.Drawing;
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

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        private Panel _severityBar;
        private Panel _headerPanel;
        private Label _titleLabel;
        private Label _codeBadge;
        private Button _pinButton;
        private Panel _headerDivider;
        private Panel _ctxStrip;
        private Label _ctxLabel;
        private Label _safeLabel;
        private Panel _ctxDivider;
        private Panel _bodyPanel;
        private Panel _reasonBox;
        private Panel _reasonStripe;
        private Label _reasonIcon;
        private Label _reasonText;
        private Label _itemsHeader;
        private Panel _itemsOuter;
        private FlowLayoutPanel _itemsFlow;
        private Label _stepsHeader;
        private Panel _stepsCard;
        private Panel _techWrap;
        private Button _techToggleBtn;
        private Panel _techPanel;
        private TextBox _techTextBox;
        private Panel _footerDivider;
        private Panel _footerBar;
        private Button _primaryBtn;
        private Button _retryBtn;
        private Button _closeBtn;

        public event EventHandler<LocateHandlesEventArgs> LocateHandlesRequested;
        public event EventHandler RetryRequested;
        public event EventHandler PrimaryActionRequested;

        public FaultAdvisorForm(FaultAdvice advice)
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _advice = advice != null ? advice : new FaultAdvice();

            Text = string.IsNullOrEmpty(_advice.Title) ? "故障排查" : _advice.Title;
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
            Text = string.IsNullOrEmpty(_advice.Title) ? "故障排查" : _advice.Title;
            PopulateContent();
            ApplyTheme(_pal);
        }

        private void BuildLayout()
        {
            // 1. Top 4px severity bar
            _severityBar = new Panel();
            _severityBar.Dock = DockStyle.Top;
            _severityBar.Height = S(4);

            // 2. Header row
            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = S(46);
            _headerPanel.Padding = new Padding(S(16), S(8), S(16), S(8));

            _pinButton = new Button();
            _pinButton.Dock = DockStyle.Right;
            _pinButton.Width = S(72);
            _pinButton.Text = "置顶";
            _pinButton.FlatStyle = FlatStyle.Flat;
            _pinButton.FlatAppearance.BorderSize = 1;
            _pinButton.Cursor = Cursors.Hand;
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

            _titleLabel = new Label();
            _titleLabel.Dock = DockStyle.Fill;
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _titleLabel.AutoEllipsis = true;

            _headerPanel.Controls.Add(_titleLabel);
            _headerPanel.Controls.Add(_codeBadge);
            _headerPanel.Controls.Add(pinSpacer);
            _headerPanel.Controls.Add(_pinButton);

            _headerDivider = new Panel();
            _headerDivider.Dock = DockStyle.Top;
            _headerDivider.Height = 1;

            // 3. Context strip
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

            _primaryBtn = new Button();
            _primaryBtn.Dock = DockStyle.Left;
            _primaryBtn.Width = S(112);
            _primaryBtn.FlatStyle = FlatStyle.Flat;
            _primaryBtn.FlatAppearance.BorderSize = 1;
            _primaryBtn.Cursor = Cursors.Hand;
            _primaryBtn.Visible = false;
            _primaryBtn.Click += delegate
            {
                EventHandler h = PrimaryActionRequested;
                if (h != null) h(this, EventArgs.Empty);
            };

            Panel fSpacer1 = new Panel();
            fSpacer1.Dock = DockStyle.Left;
            fSpacer1.Width = S(8);

            _retryBtn = new Button();
            _retryBtn.Dock = DockStyle.Left;
            _retryBtn.Width = S(148);
            _retryBtn.Text = "我已改好，立即重试";
            _retryBtn.FlatStyle = FlatStyle.Flat;
            _retryBtn.FlatAppearance.BorderSize = 1;
            _retryBtn.Cursor = Cursors.Hand;
            _retryBtn.Click += delegate
            {
                EventHandler h = RetryRequested;
                if (h != null) h(this, EventArgs.Empty);
                Close();
            };

            _closeBtn = new Button();
            _closeBtn.Dock = DockStyle.Right;
            _closeBtn.Width = S(96);
            _closeBtn.Text = "我知道了";
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 1;
            _closeBtn.Cursor = Cursors.Hand;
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

            // 5a. Reason banner
            _reasonBox = new Panel();
            _reasonBox.Dock = DockStyle.Top;
            _reasonBox.Height = S(52);
            _reasonBox.Padding = new Padding(1);
            _reasonBox.Paint += delegate(object sender, PaintEventArgs pe)
            {
                Color bd = (_reasonBox.Tag is Color) ? (Color)_reasonBox.Tag : _pal.CardBorder;
                using (Pen pen = new Pen(bd, 1.0f))
                {
                    pe.Graphics.DrawRectangle(pen, 0, 0, _reasonBox.Width - 1, _reasonBox.Height - 1);
                }
            };

            _reasonStripe = new Panel();
            _reasonStripe.Dock = DockStyle.Left;
            _reasonStripe.Width = S(4);

            _reasonIcon = new Label();
            _reasonIcon.Dock = DockStyle.Left;
            _reasonIcon.Width = S(34);
            _reasonIcon.TextAlign = ContentAlignment.MiddleCenter;

            _reasonText = new Label();
            _reasonText.Dock = DockStyle.Fill;
            _reasonText.TextAlign = ContentAlignment.MiddleLeft;
            _reasonText.Padding = new Padding(S(4), S(4), S(10), S(4));

            _reasonBox.Controls.Add(_reasonText);
            _reasonBox.Controls.Add(_reasonIcon);
            _reasonBox.Controls.Add(_reasonStripe);

            // 5b. Items list (fills available space when items exist)
            _itemsHeader = new Label();
            _itemsHeader.Dock = DockStyle.Top;
            _itemsHeader.Height = S(28);
            _itemsHeader.TextAlign = ContentAlignment.BottomLeft;
            _itemsHeader.Padding = new Padding(0, S(6), 0, S(2));

            _itemsOuter = new Panel();
            _itemsOuter.Dock = DockStyle.Fill;
            _itemsOuter.Padding = new Padding(1);
            Win32WindowHelper.EnableDoubleBuffer(_itemsOuter);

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

            _stepsCard = new Panel();
            _stepsCard.Dock = DockStyle.Bottom;
            _stepsCard.AutoSize = true;
            _stepsCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _stepsCard.Padding = new Padding(S(10), S(6), S(10), S(6));

            // 5d. Collapsible technical details
            _techWrap = new Panel();
            _techWrap.Dock = DockStyle.Bottom;
            _techWrap.AutoSize = true;
            _techWrap.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _techWrap.Padding = new Padding(0, S(6), 0, 0);

            _techToggleBtn = new Button();
            _techToggleBtn.Dock = DockStyle.Top;
            _techToggleBtn.Height = S(26);
            _techToggleBtn.Text = "      展开技术详情";
            _techToggleBtn.TextAlign = ContentAlignment.MiddleLeft;
            _techToggleBtn.FlatStyle = FlatStyle.Flat;
            _techToggleBtn.FlatAppearance.BorderSize = 0;
            _techToggleBtn.Cursor = Cursors.Hand;
            _techToggleBtn.Click += delegate { ToggleTechPanel(); };
            _techToggleBtn.Paint += delegate(object sender, PaintEventArgs pe)
            {
                string key = _techExpanded ? "chevron_down" : "chevron_right";
                VectorIcons.DrawUiIcon(pe.Graphics, key, 10.0f * _dpiScale, _techToggleBtn.Height * 0.5f, 11.0f * _dpiScale, _pal.Muted, _pal.Bg, _pal.Muted);
            };

            _techPanel = new Panel();
            _techPanel.Dock = DockStyle.Top;
            _techPanel.Height = S(86);
            _techPanel.Padding = new Padding(1);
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
            Controls.Add(_headerDivider);
            Controls.Add(_headerPanel);
            Controls.Add(_severityBar);
        }

        private void PopulateContent()
        {
            _titleLabel.Text = string.IsNullOrEmpty(_advice.Title) ? "故障排查" : _advice.Title;

            if (!string.IsNullOrEmpty(_advice.ErrorCode))
            {
                _codeBadge.Text = _advice.ErrorCode;
                _codeBadge.Visible = true;
            }
            else
            {
                _codeBadge.Visible = false;
            }

            List<string> ctxParts = new List<string>();
            if (!string.IsNullOrEmpty(_advice.DrawingName)) ctxParts.Add("图纸：" + _advice.DrawingName);
            if (!string.IsNullOrEmpty(_advice.TaskName)) ctxParts.Add("任务：" + _advice.TaskName);
            _ctxLabel.Text = ctxParts.Count > 0 ? string.Join("  ·  ", ctxParts.ToArray()) : "任务异常诊断";

            _reasonText.Text = string.IsNullOrEmpty(_advice.Reason) ? "任务未成功完成" : _advice.Reason;
            _reasonIcon.Text = IsInfoSeverity() ? "i" : "!";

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
                _itemsHeader.Text = "出错点清单（" + _advice.Items.Count + " 项）";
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
            _techToggleBtn.Text = "      展开技术详情";
        }

        private Panel BuildItemRow(FaultAdviceItem item, int index)
        {
            Panel row = new Panel();
            row.Height = S(52);
            row.Margin = new Padding(0, 0, 0, 1);
            row.Padding = new Padding(S(10), S(6), S(10), S(6));
            row.Tag = "item_row";

            if (item.Handles != null && item.Handles.Count > 0)
            {
                FaultAdviceItem captured = item;
                Button locBtn = new Button();
                locBtn.Dock = DockStyle.Right;
                locBtn.Width = S(96);
                locBtn.Text = "     CAD定位";
                locBtn.TextAlign = ContentAlignment.MiddleCenter;
                locBtn.FlatStyle = FlatStyle.Flat;
                locBtn.FlatAppearance.BorderSize = 1;
                locBtn.Cursor = Cursors.Hand;
                locBtn.Tag = "loc_btn";
                locBtn.Paint += delegate(object sender, PaintEventArgs pe)
                {
                    VectorIcons.DrawUiIcon(pe.Graphics, "crosshair", 16.0f * _dpiScale, locBtn.Height * 0.5f, 12.0f * _dpiScale, _pal.BrandBlue, _pal.BrandBlueSoft, _pal.BrandBlue);
                };
                locBtn.Click += delegate
                {
                    EventHandler<LocateHandlesEventArgs> handler = LocateHandlesRequested;
                    if (handler != null)
                    {
                        handler(this, new LocateHandlesEventArgs(captured, captured.Handles.ToArray()));
                    }
                };
                row.Controls.Add(locBtn);
            }

            Panel textCol = new Panel();
            textCol.Dock = DockStyle.Fill;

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
            row.Controls.Add(textCol);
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
            _techToggleBtn.Text = _techExpanded ? "      收起技术详情" : "      展开技术详情";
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

        private void SyncPinVisual()
        {
            if (_pinned)
            {
                _pinButton.Text = "已置顶";
                _pinButton.BackColor = _pal.BrandBlueSoft;
                _pinButton.ForeColor = _pal.BrandBlue;
                _pinButton.FlatAppearance.BorderColor = _pal.BrandBlueBorder;
            }
            else
            {
                _pinButton.Text = "置顶";
                _pinButton.BackColor = _pal.SurfaceAlt;
                _pinButton.ForeColor = _pal.TextSecondary;
                _pinButton.FlatAppearance.BorderColor = _pal.CardBorder;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Close();
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;
            string curFontScale = ThemePalette.ActiveFontScale;
            bool fontChanged = (_lastAppliedFontScale == null || _lastAppliedFontScale != curFontScale);

            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    Color sevBar = IsDangerSeverity() ? _pal.Danger : (IsInfoSeverity() ? _pal.Accent : _pal.Warning);
                    Color sevSoft = IsDangerSeverity() ? _pal.DangerSoft : (IsInfoSeverity() ? _pal.InfoSoft : _pal.WarningSoft);
                    Color sevBorder = IsDangerSeverity() ? _pal.DangerBorder : (IsInfoSeverity() ? _pal.InfoBorder : _pal.WarningBorder);

                    BackColor = _pal.Bg;
                    _severityBar.BackColor = sevBar;
                    _headerPanel.BackColor = _pal.CardBg;
                    _titleLabel.ForeColor = _pal.Text;
                    _codeBadge.BackColor = sevSoft;
                    _codeBadge.ForeColor = sevBar;
                    _headerDivider.BackColor = _pal.Divider;

                    _ctxStrip.BackColor = _pal.StatusBg;
                    _ctxLabel.ForeColor = _pal.TextSecondary;
                    _safeLabel.ForeColor = _pal.Success;
                    _ctxDivider.BackColor = _pal.Divider;

                    _bodyPanel.BackColor = _pal.Bg;
                    _reasonBox.BackColor = sevSoft;
                    _reasonBox.Padding = new Padding(1);
                    _reasonBox.Tag = sevBorder;
                    _reasonStripe.BackColor = sevBar;
                    _reasonIcon.ForeColor = sevBar;
                    _reasonText.ForeColor = _pal.Text;

                    _itemsHeader.ForeColor = _pal.PanelFg;
                    _itemsOuter.BackColor = _pal.CardBorder;
                    _itemsFlow.BackColor = _pal.Divider;

                    ApplyItemRowTheme(_itemsFlow);

                    _stepsHeader.ForeColor = _pal.PanelFg;
                    _stepsCard.BackColor = _pal.CardBg;
                    ApplyStepTheme(_stepsCard);

                    _techWrap.BackColor = _pal.Bg;
                    _techToggleBtn.BackColor = _pal.Bg;
                    _techToggleBtn.ForeColor = _pal.Muted;
                    _techPanel.BackColor = _pal.CardBorder;
                    _techTextBox.BackColor = _pal.SurfaceAlt;
                    _techTextBox.ForeColor = _pal.TextSecondary;

                    _footerDivider.BackColor = _pal.Divider;
                    _footerBar.BackColor = _pal.HeadBg;

                    _primaryBtn.BackColor = _pal.Accent;
                    _primaryBtn.ForeColor = _pal.BadgeOnAccentFg;
                    _primaryBtn.FlatAppearance.BorderColor = _pal.Accent;

                    _retryBtn.BackColor = _pal.Success;
                    _retryBtn.ForeColor = _pal.BadgeOnAccentFg;
                    _retryBtn.FlatAppearance.BorderColor = _pal.SuccessBorder;

                    _closeBtn.BackColor = _primaryBtn.Visible ? _pal.SurfaceAlt : _pal.Accent;
                    _closeBtn.ForeColor = _primaryBtn.Visible ? _pal.TextSecondary : _pal.BadgeOnAccentFg;
                    _closeBtn.FlatAppearance.BorderColor = _primaryBtn.Visible ? _pal.CardBorder : _pal.Accent;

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
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "item_row") c.BackColor = _pal.CardBg;
                else if (tag == "item_lbl") c.ForeColor = _pal.Text;
                else if (tag == "item_sub") c.ForeColor = _pal.TextSecondary;
                else if (tag == "loc_btn")
                {
                    Button b = (Button)c;
                    b.BackColor = _pal.BrandBlueSoft;
                    b.ForeColor = _pal.BrandBlue;
                    b.FlatAppearance.BorderColor = _pal.BrandBlueBorder;
                }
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

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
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
