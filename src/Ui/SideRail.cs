using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public sealed class SideRailEventArgs : EventArgs
    {
        public readonly string Key;

        public SideRailEventArgs(string key)
        {
            Key = key ?? "";
        }
    }

    /// <summary>
    /// Plan-B left vertical navigation rail (102px wide, rounded capsule items).
    /// Top: 轮廓切割 / 精雕 page switchers.
    /// Bottom: 主题切换 / 排错 / 日志 / 设置 utility buttons.
    /// Single-HWND double-buffered owner-draw: zero hover bounce, zero flicker.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class SideRail : Control
    {
        public const int DEFAULT_WIDTH = 102;
        private const int PAD_X = 7;
        private const int TOP_PAD = 12;
        private const int BOT_PAD = 12;
        private const int PAGE_CARD_H = 72;
        private const int PAGE_GAP = 8;
        private const int UTIL_CARD_H = 34;
        private const int UTIL_GAP = 6;

        private sealed class RailItem
        {
            public string Key;
            public string Label;
            public string SubLabel;
            public string IconKey;
            public string Tooltip;
            public bool IsPage;
            public Rectangle Bounds;
        }

        private readonly List<RailItem> _items;
        private readonly ToolTip _toolTip;
        private ThemePalette _pal;
        private string _activePage = "cut";
        private string _hoveredKey = null;
        private string _pressedKey = null;
        private string _lastTooltipKey = null;
        private bool _showThemeToggle = true;
        private bool _showAdvisorButton = true;
        private bool _advisorHasAlert = false;
        private bool _busy = false;
        private Font _pageLabelFont;
        private Font _pageSubFont;
        private Font _utilFont;
        private float _dpiScale = 1.0f;

        private int S(int px)
        {
            return Win32WindowHelper.ScalePx(px, _dpiScale);
        }

        private float Sf(float px)
        {
            return px * _dpiScale;
        }

        public event EventHandler<SideRailEventArgs> PageSelected;
        public event EventHandler ThemeToggleRequested;
        public event EventHandler FaultAdvisorRequested;
        public event EventHandler LogRequested;
        public event EventHandler SettingsRequested;

        public SideRail()
        {
            _pal = ThemePalette.Current;
            _items = new List<RailItem>();
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 450;
            _toolTip.ReshowDelay = 200;

            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            DoubleBuffered = true;
            TabStop = true;
            Width = S(DEFAULT_WIDTH);
            MinimumSize = new Size(S(DEFAULT_WIDTH), S(280));
            Dock = DockStyle.Left;
            BackColor = _pal.RailBg;

            BuildItems();
            RebuildFonts();
            RecalcLayout();

            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public string ActivePage
        {
            get { return _activePage; }
            set
            {
                string next = string.IsNullOrEmpty(value) ? "cut" : value;
                if (_activePage != next)
                {
                    _activePage = next;
                    Invalidate();
                }
            }
        }

        public bool ShowThemeToggle
        {
            get { return _showThemeToggle; }
            set
            {
                if (_showThemeToggle != value)
                {
                    _showThemeToggle = value;
                    RecalcLayout();
                    Invalidate();
                }
            }
        }

        public bool ShowAdvisorButton
        {
            get { return _showAdvisorButton; }
            set
            {
                if (_showAdvisorButton != value)
                {
                    _showAdvisorButton = value;
                    RecalcLayout();
                    Invalidate();
                }
            }
        }

        public bool AdvisorHasAlert
        {
            get { return _advisorHasAlert; }
            set
            {
                if (_advisorHasAlert != value)
                {
                    _advisorHasAlert = value;
                    Invalidate();
                }
            }
        }

        public bool Busy
        {
            get { return _busy; }
            set
            {
                if (_busy != value)
                {
                    _busy = value;
                    Invalidate();
                }
            }
        }

        private void BuildItems()
        {
            _items.Clear();

            RailItem cutItem = new RailItem();
            cutItem.Key = "cut";
            cutItem.Label = "轮廓切割";
            cutItem.SubLabel = "8 项任务";
            cutItem.IconKey = "cut";
            cutItem.Tooltip = "切换到轮廓切割页（Ctrl+Tab 在 CAD / 精雕间切换）";
            cutItem.IsPage = true;
            _items.Add(cutItem);

            RailItem sameItem = new RailItem();
            sameItem.Key = "samecolor";
            sameItem.Label = "精雕";
            sameItem.SubLabel = "2 项任务";
            sameItem.IconKey = "samecolor";
            sameItem.Tooltip = "切换到精雕页（Ctrl+Tab 在 CAD / 精雕间切换）";
            sameItem.IsPage = true;
            _items.Add(sameItem);

            RailItem themeItem = new RailItem();
            themeItem.Key = "theme";
            themeItem.Label = "深色";
            themeItem.SubLabel = "";
            themeItem.IconKey = "theme_dark";
            themeItem.Tooltip = "切换浅色 / 深色界面主题";
            themeItem.IsPage = false;
            _items.Add(themeItem);

            RailItem advItem = new RailItem();
            advItem.Key = "advisor";
            advItem.Label = "排错";
            advItem.SubLabel = "";
            advItem.IconKey = "advisor";
            advItem.Tooltip = "查看最近一次任务的故障排查与定位建议";
            advItem.IsPage = false;
            _items.Add(advItem);

            RailItem logItem = new RailItem();
            logItem.Key = "log";
            logItem.Label = "日志";
            logItem.SubLabel = "";
            logItem.IconKey = "log";
            logItem.Tooltip = "打开独立运行日志窗口";
            logItem.IsPage = false;
            _items.Add(logItem);

            RailItem setItem = new RailItem();
            setItem.Key = "settings";
            setItem.Label = "设置";
            setItem.SubLabel = "";
            setItem.IconKey = "settings";
            setItem.Tooltip = "打开参数设置（Ctrl+,）";
            setItem.IsPage = false;
            _items.Add(setItem);

            SyncThemeItemLabel();
        }

        private void SyncThemeItemLabel()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Key == "theme")
                {
                    if (_pal.IsDark)
                    {
                        _items[i].Label = "浅色";
                        _items[i].IconKey = "theme_light";
                    }
                    else
                    {
                        _items[i].Label = "深色";
                        _items[i].IconKey = "theme_dark";
                    }
                    break;
                }
            }
        }

        private void DisposeFonts()
        {
            // Shared cached fonts are owned by ThemePalette; never Dispose() them.
            _pageLabelFont = null;
            _pageSubFont = null;
            _utilFont = null;
        }

        private void RebuildFonts()
        {
            DisposeFonts();
            _pageLabelFont = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            _pageSubFont = ThemePalette.CreateSizedFont(Math.Max(7.5f, ThemePalette.GetFontSizePt("small") - 1.0f), FontStyle.Regular);
            _utilFont = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
        }

        public void RefreshFonts()
        {
            if (IsDisposed) return;
            RebuildFonts();
            Invalidate();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;
            BackColor = _pal.RailBg;
            SyncThemeItemLabel();
            Invalidate();
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (FindForm() is MainForm) return;
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { RefreshFonts(); });
        }

        private bool IsItemVisible(RailItem item)
        {
            if (item.Key == "theme") return _showThemeToggle;
            if (item.Key == "advisor") return _showAdvisorButton;
            return true;
        }

        private void RecalcLayout()
        {
            int padX = S(PAD_X);
            int pageCardH = S(PAGE_CARD_H);
            int pageGap = S(PAGE_GAP);
            int utilCardH = S(UTIL_CARD_H);
            int utilGap = S(UTIL_GAP);
            int cardW = Math.Max(S(40), Width - 1 - padX * 2);
            int topY = S(TOP_PAD);

            for (int i = 0; i < _items.Count; i++)
            {
                RailItem item = _items[i];
                if (!item.IsPage) continue;
                item.Bounds = new Rectangle(padX, topY, cardW, pageCardH);
                topY += pageCardH + pageGap;
            }

            // Stack visible utility buttons from the bottom upward
            int botY = Height - S(BOT_PAD);
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                RailItem item = _items[i];
                if (item.IsPage) continue;
                if (!IsItemVisible(item))
                {
                    item.Bounds = Rectangle.Empty;
                    continue;
                }
                botY -= utilCardH;
                item.Bounds = new Rectangle(padX, botY, cardW, utilCardH);
                botY -= utilGap;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcLayout();
        }

        private RailItem HitTest(Point p)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                RailItem item = _items[i];
                if (!item.Bounds.IsEmpty && item.Bounds.Contains(p))
                {
                    return item;
                }
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            RailItem hit = HitTest(e.Location);
            string nextKey = hit != null ? hit.Key : null;
            if (nextKey != _hoveredKey)
            {
                _hoveredKey = nextKey;
                Cursor = (hit != null && !(_busy && hit.IsPage && hit.Key != _activePage))
                    ? Cursors.Hand
                    : Cursors.Default;
                Invalidate();
            }
            if (nextKey != _lastTooltipKey)
            {
                _lastTooltipKey = nextKey;
                _toolTip.SetToolTip(this, hit != null ? hit.Tooltip : "");
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoveredKey != null || _pressedKey != null)
            {
                _hoveredKey = null;
                _pressedKey = null;
                Cursor = Cursors.Default;
                Invalidate();
            }
            if (_lastTooltipKey != null)
            {
                _lastTooltipKey = null;
                _toolTip.SetToolTip(this, "");
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            RailItem hit = HitTest(e.Location);
            if (hit != null)
            {
                _pressedKey = hit.Key;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            string pressed = _pressedKey;
            _pressedKey = null;
            if (pressed == null) return;
            Invalidate();
            RailItem hit = HitTest(e.Location);
            if (hit != null && hit.Key == pressed)
            {
                ActivateItem(hit);
            }
        }

        private void ActivateItem(RailItem item)
        {
            if (item.IsPage)
            {
                if (_busy && item.Key != _activePage) return;
                _activePage = item.Key;
                Invalidate();
                EventHandler<SideRailEventArgs> handler = PageSelected;
                if (handler != null)
                {
                    handler(this, new SideRailEventArgs(item.Key));
                }
                return;
            }
            if (item.Key == "theme")
            {
                EventHandler handler = ThemeToggleRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
                else
                {
                    ThemePalette.ToggleMode();
                }
                return;
            }
            if (item.Key == "advisor")
            {
                EventHandler handler = FaultAdvisorRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
                return;
            }
            if (item.Key == "log")
            {
                EventHandler handler = LogRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
                return;
            }
            if (item.Key == "settings")
            {
                EventHandler handler = SettingsRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Up || code == Keys.Down)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Focused) return;
            if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;

            List<RailItem> pageItems = new List<RailItem>();
            int curIdx = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsPage && !_items[i].Bounds.IsEmpty)
                {
                    if (_items[i].Key == _activePage) curIdx = pageItems.Count;
                    pageItems.Add(_items[i]);
                }
            }
            if (pageItems.Count == 0) return;

            int nextIdx = curIdx < 0 ? 0 : curIdx + (e.KeyCode == Keys.Down ? 1 : -1);
            if (nextIdx < 0) nextIdx = 0;
            if (nextIdx >= pageItems.Count) nextIdx = pageItems.Count - 1;
            if (pageItems[nextIdx].Key != _activePage)
            {
                ActivateItem(pageItems[nextIdx]);
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal;

            using (SolidBrush bgBr = new SolidBrush(pal.RailBg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }

            // 1px right divider
            using (Pen divPen = new Pen(pal.Divider, 1.0f))
            {
                g.DrawLine(divPen, Width - 1, 0, Width - 1, Height);
            }

            SmoothingMode oldMode = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            TextRenderingHint oldTextHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            try
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    RailItem item = _items[i];
                    if (item.Bounds.IsEmpty) continue;
                    if (item.IsPage)
                    {
                        DrawPageCard(g, pal, item);
                    }
                    else
                    {
                        DrawUtilButton(g, pal, item);
                    }
                }
            }
            finally
            {
                g.TextRenderingHint = oldTextHint;
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldMode;
            }
        }

        private void DrawPageCard(Graphics g, ThemePalette pal, RailItem item)
        {
            bool active = (item.Key == _activePage);
            bool hovered = (item.Key == _hoveredKey) && !active;
            bool pressed = (item.Key == _pressedKey);
            Rectangle r = item.Bounds;

            Color fill = active
                ? pal.RailActBg
                : (pressed ? pal.CardPress : (hovered ? pal.RailHover : pal.RailBg));
            Color border = active
                ? pal.RailActBorder
                : (hovered ? pal.Divider : Color.Empty);
            Color fgMain = (active || hovered) ? pal.RailActFg : pal.TextSecondary;
            Color fgSub = active ? pal.RailActFg : pal.Muted;
            Color iconAccent = active ? pal.Accent : fgMain;

            Rectangle cardRect = new Rectangle(r.X, r.Y, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 2));
            int radius = S(10);
            if (active)
            {
                UiDrawHelper.DrawSoftCardShadow(g, cardRect, radius, pal.IsDark);
            }
            UiDrawHelper.FillRoundedRect(g, fill, cardRect, radius);
            if (!border.IsEmpty)
            {
                UiDrawHelper.DrawRoundedRect(g, border, cardRect, radius, 1.0f);
            }
            if (active)
            {
                int barW = Math.Max(3, S(3));
                int barH = Math.Max(S(16), cardRect.Height - S(28));
                Rectangle indRect = new Rectangle(cardRect.X + 1, cardRect.Y + (cardRect.Height - barH) / 2, barW, barH);
                UiDrawHelper.FillRoundedRect(g, pal.Accent, indRect, S(2));
                if (Focused && ShowFocusCues)
                {
                    UiDrawHelper.DrawFocusRing(g, cardRect, radius, pal);
                }
            }

            float cx = cardRect.X + cardRect.Width * 0.5f;
            VectorIcons.DrawUiIcon(g, item.IconKey, cx, cardRect.Y + Sf(19.0f), Sf(18.0f), fgMain, fill, iconAccent);

            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            Rectangle lblRect = new Rectangle(cardRect.X + S(4), cardRect.Y + S(31), cardRect.Width - S(8), S(18));
            TextRenderer.DrawText(g, item.Label, _pageLabelFont, lblRect, fgMain, flags);

            Rectangle subRect = new Rectangle(cardRect.X + S(4), cardRect.Y + S(49), cardRect.Width - S(8), S(15));
            TextRenderer.DrawText(g, item.SubLabel, _pageSubFont, subRect, fgSub, flags);
        }

        private void DrawUtilButton(Graphics g, ThemePalette pal, RailItem item)
        {
            bool hovered = (item.Key == _hoveredKey);
            bool pressed = (item.Key == _pressedKey);
            bool alert = (item.Key == "advisor" && _advisorHasAlert);
            Rectangle r = item.Bounds;

            Color fill = pressed ? pal.CardPress : (hovered ? pal.RailHover : (alert ? pal.WarningSoft : pal.RailBg));
            Color border = pressed ? pal.CardPressBorder : (hovered ? pal.RailActBorder : (alert ? pal.WarningBorder : pal.Divider));
            Color fg = hovered ? pal.RailActFg : (alert ? pal.Warning : pal.TextSecondary);

            Rectangle rect = new Rectangle(r.X, r.Y, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1));
            int radius = S(8);
            UiDrawHelper.FillRoundedRect(g, fill, rect, radius);
            UiDrawHelper.DrawRoundedRect(g, border, rect, radius, 1.0f);

            VectorIcons.DrawUiIcon(g, item.IconKey, rect.X + Sf(24.0f), rect.Y + rect.Height * 0.5f, Sf(14.0f), fg, fill, fg);

            Rectangle txtRect = new Rectangle(rect.X + S(37), rect.Y, Math.Max(4, rect.Width - S(41)), rect.Height);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, item.Label, _utilFont, txtRect, fg, flags);

            if (alert)
            {
                using (SolidBrush dotBr = new SolidBrush(pal.Danger))
                {
                    g.FillEllipse(dotBr, rect.Right - Sf(10.0f), rect.Y + Sf(6.0f), Sf(6.0f), Sf(6.0f));
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
                DisposeFonts();
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
