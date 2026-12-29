using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed partial class MainForm
    {
        private Win32WindowHelper.HostWindowRectProvider _cadRectProvider;
        private string _windowDockMode = SettingsSchema.DEFAULT_UI_WINDOW_DOCK;
        private bool _isUiSmoke = false;
        private bool _minimizedByJdpaint = false;
        private bool _connPillCompact = false;

        public string WindowDockMode
        {
            get { return _windowDockMode; }
        }

        public void SetUiSmokeMode(bool isUiSmoke)
        {
            _isUiSmoke = isUiSmoke;
        }

        public void SetCadWindowRectProvider(Win32WindowHelper.HostWindowRectProvider provider)
        {
            _cadRectProvider = provider;
        }

        private void InitDockAndFocus()
        {
            SyncWindowDockFromSettings();
            if (_tabBar != null && !_tabBar.IsDisposed) _tabBar.Paint += OnTabBarDividerPaint;
            Resize += OnDockFormResize;
            Shown += OnDockFormShown;
        }

        private void DetachDockAndFocusEvents()
        {
            if (_tabBar != null && !_tabBar.IsDisposed) _tabBar.Paint -= OnTabBarDividerPaint;
            Resize -= OnDockFormResize;
            Shown -= OnDockFormShown;
        }

        private void OnTabBarDividerPaint(object sender, PaintEventArgs e)
        {
            if (_tabBar == null || _tabBar.IsDisposed || _tabBar.Height <= 2) return;
            using (Pen pen = new Pen(_pal.Divider, 1.0f))
            {
                e.Graphics.DrawLine(pen, 0, _tabBar.Height - 1, _tabBar.Width - 1, _tabBar.Height - 1);
            }
        }

        private static Control GetDeepActiveControl(ContainerControl root)
        {
            Control cur = root != null ? root.ActiveControl : null;
            while (cur is ContainerControl)
            {
                ContainerControl cc = (ContainerControl)cur;
                if (cc.ActiveControl == null) break;
                cur = cc.ActiveControl;
            }
            return cur;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys keyCode = keyData & Keys.KeyCode;
            bool hasModifiers = (keyData & (Keys.Control | Keys.Alt | Keys.Shift)) != Keys.None;

            if (_activePage == PAGE_CUT && _cadHomeGrid != null && !_cadHomeGrid.IsDisposed)
            {
                Control activeLeaf = GetDeepActiveControl(this);
                bool inTextBox = activeLeaf is TextBoxBase;
                ComboBox activeCombo = activeLeaf as ComboBox;
                bool inCombo = activeCombo != null;
                bool comboDropped = activeCombo != null && activeCombo.DroppedDown;

                if (keyCode == Keys.Escape && !hasModifiers)
                {
                    if (comboDropped)
                    {
                        return base.ProcessCmdKey(ref msg, keyData);
                    }
                    if (_cadHomeGrid.HasExpandedInlineEditor)
                    {
                        _cadHomeGrid.CollapseInlineEditor();
                        return true;
                    }
                    if (_busy)
                    {
                        RaiseCancelRequested();
                        return true;
                    }
                    if (_cadHomeGrid.SelectedIndex >= 0)
                    {
                        _cadHomeGrid.ClearSelection();
                        return true;
                    }
                }

                if (inTextBox || inCombo)
                {
                    return base.ProcessCmdKey(ref msg, keyData);
                }

                if (!_busy && !hasModifiers)
                {
                    if (keyCode == Keys.Down)
                    {
                        _cadHomeGrid.MoveSelection(1);
                        return true;
                    }
                    if (keyCode == Keys.Up)
                    {
                        _cadHomeGrid.MoveSelection(-1);
                        return true;
                    }
                    bool inButton = activeLeaf is ButtonBase;
                    if (!inButton && keyCode == Keys.Enter && _cadHomeGrid.SelectedIndex >= 0)
                    {
                        _cadHomeGrid.TriggerSelectedTask();
                        return true;
                    }
                    if (!inButton &&
                        (keyCode == Keys.Space || keyCode == Keys.Right) &&
                        _cadHomeGrid.SelectedIndex >= 0 &&
                        CadHomeGrid.IsInlineEditableTask(_cadHomeGrid.SelectedTaskId))
                    {
                        _cadHomeGrid.ToggleSelectedInlineEditor();
                        return true;
                    }
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SyncWindowDockFromSettings()
        {
            string raw = GetSettingStr("ui_window_dock", SettingsSchema.DEFAULT_UI_WINDOW_DOCK);
            _windowDockMode = SettingsSchema.NormalizeWindowDock(raw);
            if (_settings != null)
            {
                _settings["ui_window_dock"] = _windowDockMode;
            }
        }

        public void ApplyWindowDock(string dockMode, bool saveSettings)
        {
            string normalized = SettingsSchema.NormalizeWindowDock(dockMode);
            _windowDockMode = normalized;
            if (_settings != null)
            {
                _settings["ui_window_dock"] = normalized;
            }
            UpdateDockButtonVisuals();
            if (saveSettings && _settingsService != null && _settings != null)
            {
                if (!_settingsService.Save(_settings))
                {
                    SetStatus("停靠位置已切换，但写入磁盘失败。", STATUS_WARNING);
                }
            }
            if (WindowState == FormWindowState.Normal && !_isUiSmoke)
            {
                RepositionToDock();
            }
        }

        public void RepositionToDock()
        {
            if (IsDisposed) return;
            Rectangle anchor = Rectangle.Empty;
            bool hasAnchor = false;
            Win32WindowHelper.HostWindowRectProvider provider = _cadRectProvider;
            if (provider != null)
            {
                try
                {
                    hasAnchor = provider(out anchor);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("RepositionToDock CAD rect provider failed: " + ex.Message);
                    hasAnchor = false;
                    anchor = Rectangle.Empty;
                }
            }
            Win32WindowHelper.ApplyDockPosition(this, _windowDockMode, anchor, hasAnchor);
        }

        public void ReturnToFrontAfterCadTask()
        {
            if (IsDisposed || _isUiSmoke || _minimizedByJdpaint) return;
            if (IsHandleCreated && InvokeRequired)
            {
                Win32WindowHelper.PostUiSafe(this, delegate { ReturnToFrontAfterCadTask(); });
                return;
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            RepositionToDock();
            Win32WindowHelper.BringWindowToFrontSafe(this);
        }

        public void OnJdpaintWindowPresenceChanged(bool opened)
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                Win32WindowHelper.PostUiSafe(this, delegate { OnJdpaintWindowPresenceChanged(opened); });
                return;
            }
            if (opened)
            {
                if (!_isUiSmoke && Visible && WindowState != FormWindowState.Minimized)
                {
                    _minimizedByJdpaint = true;
                    WindowState = FormWindowState.Minimized;
                }
                return;
            }

            if (_minimizedByJdpaint)
            {
                _minimizedByJdpaint = false;
                if (!_isUiSmoke)
                {
                    if (WindowState == FormWindowState.Minimized)
                    {
                        WindowState = FormWindowState.Normal;
                    }
                    RepositionToDock();
                    Win32WindowHelper.BringWindowToFrontSafe(this);
                }
            }
        }

        private void OnDockFormShown(object sender, EventArgs e)
        {
            if (!_isUiSmoke && WindowState == FormWindowState.Normal)
            {
                RepositionToDock();
            }
        }

        private void OnDockFormResize(object sender, EventArgs e)
        {
            if (WindowState != FormWindowState.Minimized && _minimizedByJdpaint)
            {
                _minimizedByJdpaint = false;
            }
        }

        private void LayoutHeaderBar()
        {
            if (_headerBar == null || _headerBar.IsDisposed) return;
            int h = S(GetTierPx(40, 44, 48));
            if (_headerBar.Height != h) _headerBar.Height = h;
            int w = _headerBar.ClientSize.Width;
            int padX = S(8);
            int btnH = S(GetTierPx(26, 28, 30));
            int btnY = (h - btnH) / 2;
            int themeW = S(GetTierPx(28, 30, 34));

            int slotPad = S(2);
            int segGap = S(2);
            int segW = S(GetTierPx(24, 26, 29));
            int segH = Math.Max(S(18), btnH - slotPad * 2);
            int slotW = segW * 3 + segGap * 2 + slotPad * 2;

            int themeX = w - padX - themeW;
            _themeToggleBtn.SetBounds(themeX, btnY, themeW, btnH);

            int slotX = themeX - S(6) - slotW;
            _dockSlot.SetBounds(slotX, btnY, slotW, btnH);
            _dockLeftBtn.SetBounds(slotPad, slotPad, segW, segH);
            _dockCenterBtn.SetBounds(slotPad + segW + segGap, slotPad, segW, segH);
            _dockRightBtn.SetBounds(slotPad + (segW + segGap) * 2, slotPad, segW, segH);

            int dotSz = S(20);
            _connDotPanel.SetBounds(padX, (h - dotSz) / 2, dotSz, dotSz);
            int maxLeftRight = slotX - S(6);
            int titleX = _connDotPanel.Right + S(6);
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Font titleFont = _titleLabel.Font != null ? _titleLabel.Font : Font;
            Size titleSz = TextRenderer.MeasureText(_titleLabel.Text ?? "", titleFont, new Size(int.MaxValue, h), measureFlags);
            int naturalTitleW = titleSz.Width + S(2);

            string pillText = _cadConnected ? "已连接" : "未连接";
            Font pillFont = ThemePalette.CreateFont("small", FontStyle.Bold);
            Size pillTxtSz = TextRenderer.MeasureText(pillText, pillFont, new Size(int.MaxValue, h), measureFlags);
            int pillFullW = pillTxtSz.Width + S(22);
            int pillH = S(GetTierPx(20, 22, 24));
            int pillY = (h - pillH) / 2;
            int pillGap = S(6);
            int availAfterTitle = maxLeftRight - (titleX + naturalTitleW + pillGap);

            if (availAfterTitle >= pillFullW)
            {
                _titleLabel.SetBounds(titleX, 0, naturalTitleW, h);
                _connPillCompact = false;
                _connPillPanel.Visible = true;
                _connPillPanel.SetBounds(titleX + naturalTitleW + pillGap, pillY, pillFullW, pillH);
                _connPillPanel.Invalidate();
            }
            else if (availAfterTitle >= S(14))
            {
                _titleLabel.SetBounds(titleX, 0, naturalTitleW, h);
                _connPillCompact = true;
                _connPillPanel.Visible = true;
                _connPillPanel.SetBounds(titleX + naturalTitleW + pillGap, pillY, S(14), pillH);
                _connPillPanel.Invalidate();
            }
            else
            {
                _connPillCompact = false;
                _connPillPanel.Visible = false;
                _titleLabel.SetBounds(titleX, 0, Math.Max(S(44), maxLeftRight - titleX), h);
            }
        }

        private void LayoutTabBar()
        {
            if (_tabBar == null || _tabBar.IsDisposed) return;
            int h = S(GetTierPx(40, 44, 48));
            if (_tabBar.Height != h) _tabBar.Height = h;
            int padX = S(8);
            int padY = S(4);
            int slotW = Math.Max(S(120), _tabBar.ClientSize.Width - padX * 2);
            int slotH = Math.Max(S(26), h - padY * 2);
            _tabSlot.SetBounds(padX, padY, slotW, slotH);

            int innerPad = S(3);
            int gap = S(3);
            int btnH = Math.Max(S(20), slotH - innerPad * 2);
            int halfW = Math.Max(S(56), (slotW - innerPad * 2 - gap) / 2);
            int iconSz = S(GetTierPx(12, 13, 14));
            _tabCutBtn.IconSize = iconSz;
            _tabJdpaintBtn.IconSize = iconSz;
            _tabCutBtn.SetBounds(innerPad, innerPad, halfW, btnH);
            _tabJdpaintBtn.SetBounds(innerPad + halfW + gap, innerPad, slotW - innerPad * 2 - gap - halfW, btnH);
        }

        private void LayoutBottomBar()
        {
            if (_bottomBar == null || _bottomBar.IsDisposed) return;
            int h = S(GetTierPx(40, 44, 48));
            if (_bottomBar.Height != h) _bottomBar.Height = h;
            int w = _bottomBar.ClientSize.Width;
            int padX = S(8);
            int btnH = S(GetTierPx(26, 28, 30));
            int btnY = (h - btnH) / 2;
            int gap = S(4);

            if (_busy)
            {
                _settingsBtn.Visible = false;
                _logBtn.Visible = false;
                _advisorBtn.Visible = false;
                _cancelBtn.Visible = true;
                int cancelW = S(GetTierPx(86, 94, 102));
                _cancelBtn.SetBounds(w - padX - cancelW, btnY, cancelW, btnH);
                _bottomStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
                _bottomStatusLabel.SetBounds(padX, 0, Math.Max(S(60), w - padX * 2 - cancelW - gap), h);
            }
            else
            {
                _settingsBtn.Visible = true;
                _logBtn.Visible = true;
                _advisorBtn.Visible = true;
                _cancelBtn.Visible = false;
                int bw = S(GetTierPx(50, 55, 62));
                int iconSz = S(GetTierPx(11, 12, 13));
                _settingsBtn.IconSize = iconSz;
                _logBtn.IconSize = iconSz;
                _advisorBtn.IconSize = iconSz;
                _settingsBtn.SetBounds(padX, btnY, bw, btnH);
                _logBtn.SetBounds(_settingsBtn.Right + gap, btnY, bw, btnH);
                _advisorBtn.SetBounds(_logBtn.Right + gap, btnY, bw, btnH);
                int leftEdge = _advisorBtn.Right + S(6);
                _bottomStatusLabel.TextAlign = ContentAlignment.MiddleRight;
                _bottomStatusLabel.SetBounds(leftEdge, 0, Math.Max(S(40), w - padX - leftEdge), h);
            }
        }

        private void OnSegSlotPaint(object sender, PaintEventArgs e)
        {
            Panel slot = sender as Panel;
            if (slot == null || slot.Width <= 2 || slot.Height <= 2) return;
            Graphics g = e.Graphics;
            Color outerBg = (slot.Parent != null && !slot.Parent.BackColor.IsEmpty && slot.Parent.BackColor.A == 255)
                ? slot.Parent.BackColor
                : _pal.HeadBg;
            using (SolidBrush outerBr = new SolidBrush(outerBg))
            {
                g.FillRectangle(outerBr, slot.ClientRectangle);
            }
            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                int rad = (sender == _tabSlot) ? S(8) : S(6);
                Rectangle rect = new Rectangle(0, 0, slot.Width - 1, slot.Height - 1);
                Color slotBorder = UiDrawHelper.MixColor(_pal.SegBorder, _pal.BorderStrong, _pal.IsDark ? 0.45f : 0.35f);
                UiDrawHelper.FillRoundedRect(g, _pal.SegBg, rect, rad);
                if (rect.Width > rad * 2 + 4)
                {
                    Color topHi = UiDrawHelper.MixColor(_pal.SegBg, _pal.IsDark ? Color.White : Color.Black, _pal.IsDark ? 0.05f : 0.03f);
                    using (Pen hiPen = new Pen(topHi, 1.0f))
                    {
                        g.DrawLine(hiPen, rect.X + rad, rect.Y + 1, rect.Right - rad, rect.Y + 1);
                    }
                }
                UiDrawHelper.DrawRoundedRect(g, slotBorder, rect, rad, 1.0f);
            }
            finally
            {
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }

        private void OnConnDotPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.HeadBg);
            int w = _connDotPanel.Width;
            int h = _connDotPanel.Height;
            if (w <= 2 || h <= 2) return;

            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Rectangle box = new Rectangle(0, 0, w - 1, h - 1);
                UiDrawHelper.FillRoundedRect(g, _pal.BrandBlue, box, S(5));

                float inset = Math.Max(3.0f, w * 0.24f);
                float sq = Math.Max(5.0f, w - inset * 2.0f - 2.0f);
                using (Pen whitePen = new Pen(Color.White, 1.3f))
                using (Pen softPen = new Pen(Color.FromArgb(185, 255, 255, 255), 1.1f))
                {
                    g.DrawRectangle(softPen, inset, inset, sq, sq);
                    g.DrawRectangle(whitePen, inset + 2.0f, inset + 2.0f, sq, sq);
                }
            }
            finally
            {
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }

        private void OnConnPillPaint(object sender, PaintEventArgs e)
        {
            if (_connPillPanel == null || _connPillPanel.IsDisposed) return;
            Graphics g = e.Graphics;
            g.Clear(_pal.HeadBg);
            int w = _connPillPanel.Width;
            int h = _connPillPanel.Height;
            if (w <= 4 || h <= 4) return;

            Color dotColor;
            Color pillBg;
            Color pillBorder;
            Color pillFg;
            if (_cadConnected)
            {
                if (_pal.IsDark)
                {
                    pillBg = Color.FromArgb(13, 43, 34);
                    pillBorder = Color.FromArgb(20, 83, 45);
                    pillFg = Color.FromArgb(52, 211, 153);
                    dotColor = Color.FromArgb(52, 211, 153);
                }
                else
                {
                    pillBg = Color.FromArgb(236, 253, 245);
                    pillBorder = Color.FromArgb(167, 243, 208);
                    pillFg = Color.FromArgb(4, 120, 87);
                    dotColor = Color.FromArgb(16, 185, 129);
                }
            }
            else
            {
                if (_pal.IsDark)
                {
                    pillBg = Color.FromArgb(30, 38, 52);
                    pillBorder = Color.FromArgb(51, 65, 85);
                    pillFg = Color.FromArgb(148, 163, 184);
                    dotColor = Color.FromArgb(100, 116, 139);
                }
                else
                {
                    pillBg = Color.FromArgb(241, 245, 249);
                    pillBorder = Color.FromArgb(203, 213, 225);
                    pillFg = Color.FromArgb(100, 116, 139);
                    dotColor = Color.FromArgb(148, 163, 184);
                }
            }

            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                if (_connPillCompact)
                {
                    int d = S(8);
                    int dx = (w - d) / 2;
                    int dy = (h - d) / 2;
                    using (SolidBrush dotBr = new SolidBrush(dotColor))
                    {
                        g.FillEllipse(dotBr, dx, dy, d, d);
                    }
                    return;
                }

                Rectangle rect = new Rectangle(0, 0, w - 1, h - 1);
                int rad = rect.Height / 2;
                UiDrawHelper.FillRoundedRect(g, pillBg, rect, rad);
                UiDrawHelper.DrawRoundedRect(g, pillBorder, rect, rad, 1.0f);

                int dotSz = S(6);
                int dotX = S(7);
                int dotY = (h - dotSz) / 2;
                using (SolidBrush dotBr = new SolidBrush(dotColor))
                {
                    g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                }

                string txt = _cadConnected ? "已连接" : "未连接";
                Font pillFont = ThemePalette.CreateFont("small", FontStyle.Bold);
                int textX = dotX + dotSz + S(4);
                Rectangle textRect = new Rectangle(textX, 0, Math.Max(4, w - textX - S(5)), h);
                TextFormatFlags flags = TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, txt, pillFont, textRect, pillFg, flags);
            }
            finally
            {
                g.TextRenderingHint = oldT;
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }

        private void UpdateDockButtonVisuals()
        {
            if (_dockLeftBtn == null) return;
            _dockLeftBtn.Variant = (_windowDockMode == "left") ? UiButtonVariant.SegActive : UiButtonVariant.SegInactive;
            _dockCenterBtn.Variant = (_windowDockMode == "center") ? UiButtonVariant.SegActive : UiButtonVariant.SegInactive;
            _dockRightBtn.Variant = (_windowDockMode == "right") ? UiButtonVariant.SegActive : UiButtonVariant.SegInactive;
            _dockLeftBtn.ApplyTheme(_pal);
            _dockCenterBtn.ApplyTheme(_pal);
            _dockRightBtn.ApplyTheme(_pal);
        }

        private void UpdateTabVisuals()
        {
            bool isCut = (_activePage == PAGE_CUT);
            _tabCutBtn.Variant = isCut ? UiButtonVariant.SegActive : UiButtonVariant.SegInactive;
            _tabJdpaintBtn.Variant = isCut ? UiButtonVariant.SegInactive : UiButtonVariant.SegActive;
            _tabCutBtn.ShowActiveUnderline = isCut;
            _tabJdpaintBtn.ShowActiveUnderline = !isCut;
            _tabCutBtn.ApplyTheme(_pal);
            _tabJdpaintBtn.ApplyTheme(_pal);
        }
    }
}
