using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed partial class SettingsForm
    {
        private const int GRID_PAD_X = 16;
        private const int GRID_NUM_W = 108;
        private const int GRID_STD_W = 220;
        private const int GRID_ROW_H = 30;
        private const int GRID_ROW_STEP = 40;
        private const int CARD_BODY_Y = 12;
        private const int CARD_BOTTOM_PAD = 12;
        private const int GROUP_TITLE_H = 20;
        private const int GROUP_TITLE_GAP = 4;
        private const int GROUP_TITLE_OFFSET = 24;
        private const int CARD_GAP_Y = 14;

        private readonly Dictionary<Control, Label> _groupTitles = new Dictionary<Control, Label>();
        private readonly Dictionary<Control, Control> _groupRightControls = new Dictionary<Control, Control>();
        private readonly Dictionary<string, ModernTextBoxHost> _settingInputs = new Dictionary<string, ModernTextBoxHost>(StringComparer.Ordinal);
        private ModernTextBoxHost _activeErrorHost;

        private static int GetGridLabelW()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 138;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 108;
            return 120;
        }

        private static int GetGridCtrlX()
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return 158;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return 128;
            return 140;
        }

        private float _dpiScale = 1.0f;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private int L(int physicalPx) { return _dpiScale > 0.0f ? (int)Math.Ceiling(physicalPx / _dpiScale) : physicalPx; }

        private int GetPageContentWidth(Panel host)
        {
            int raw = 0;
            if (host != null && host.IsHandleCreated && host.ClientSize.Width > S(300))
            {
                raw = host.ClientSize.Width;
            }
            else if (_pageStackPanel != null && _pageStackPanel.ClientSize.Width > S(300))
            {
                raw = _pageStackPanel.ClientSize.Width - _pageStackPanel.Padding.Horizontal;
            }
            if (raw <= S(300))
            {
                raw = S(720);
            }
            int logical = (int)Math.Floor((raw - S(24)) / _dpiScale);
            return Math.Max(440, logical);
        }

        private void UpdateAutosaveLabelWidth()
        {
            if (_autosaveLabel == null || _autosaveLabel.IsDisposed) return;
            Size sz = TextRenderer.MeasureText(_autosaveLabel.Text ?? "", _autosaveLabel.Font);
            int pillW = Math.Max(S(98), sz.Width + S(28));
            if (_autosaveWrap != null && !_autosaveWrap.IsDisposed)
            {
                _autosaveWrap.Width = pillW + S(4);
                PositionAutosavePill();
            }
        }

        private int MeasurePresetButtonWidth(string text, int minWidth)
        {
            Font f = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            Size sz = TextRenderer.MeasureText(text ?? "", f);
            int logicalMeasured = (int)Math.Ceiling((sz.Width + S(22)) / _dpiScale);
            return Math.Max(minWidth, logicalMeasured);
        }

        private static ModernTextBoxHost FindTextHost(TextBox tb)
        {
            return tb != null ? (tb.Parent as ModernTextBoxHost) : null;
        }

        private void RegisterSettingInput(string key, TextBox tb)
        {
            if (string.IsNullOrEmpty(key) || tb == null) return;
            ModernTextBoxHost host = FindTextHost(tb);
            if (host != null)
            {
                _settingInputs[key] = host;
            }
        }

        private void ClearAllInputErrors()
        {
            if (_activeErrorHost != null && !_activeErrorHost.IsDisposed)
            {
                _activeErrorHost.HasError = false;
            }
            _activeErrorHost = null;
            foreach (KeyValuePair<string, ModernTextBoxHost> kv in _settingInputs)
            {
                if (kv.Value != null && !kv.Value.IsDisposed && kv.Value.HasError)
                {
                    kv.Value.HasError = false;
                }
            }
        }

        private void HighlightErrorInput(string controlKey, bool scrollAndFocus)
        {
            if (string.IsNullOrEmpty(controlKey)) return;
            ModernTextBoxHost host;
            if (!_settingInputs.TryGetValue(controlKey, out host) || host == null || host.IsDisposed) return;
            host.HasError = true;
            _activeErrorHost = host;
            if (scrollAndFocus && _currentPageIndex >= 0 && _currentPageIndex < _pageHosts.Count)
            {
                Panel page = _pageHosts[_currentPageIndex];
                if (page != null && !page.IsDisposed && IsDescendantOf(host, page))
                {
                    page.ScrollControlIntoView(host);
                    if (host.Enabled && host.InnerTextBox.CanFocus)
                    {
                        host.InnerTextBox.Focus();
                        host.InnerTextBox.SelectAll();
                    }
                }
            }
        }

        private void PositionGroupBelow(SurfaceCard card, int prevBottomPx, int gapLogical)
        {
            if (card == null || card.IsDisposed) return;
            Label title;
            int top = prevBottomPx + S(gapLogical);
            if (_groupTitles.TryGetValue(card, out title) && title != null && !title.IsDisposed)
            {
                title.Top = top;
                card.Top = title.Bottom + S(GROUP_TITLE_GAP);
                Control rightCtrl;
                if (_groupRightControls.TryGetValue(card, out rightCtrl) && rightCtrl != null && !rightCtrl.IsDisposed)
                {
                    rightCtrl.Top = title.Top + (title.Height - rightCtrl.Height) / 2;
                }
            }
            else
            {
                card.Top = top;
            }
        }

        private void RecordPageGridMetrics(Panel host, int labelW, int ctrlX)
        {
            if (host == null) return;
            _pageBuiltLabelW[host] = labelW;
            _pageBuiltCtrlX[host] = ctrlX;
        }

        private void ShiftPageGridMetrics(Panel host)
        {
            if (host == null) return;
            int oldCtrlX;
            if (!_pageBuiltCtrlX.TryGetValue(host, out oldCtrlX)) return;
            int oldLabelW;
            if (!_pageBuiltLabelW.TryGetValue(host, out oldLabelW)) oldLabelW = GetGridLabelW();
            int newCtrlX = GetGridCtrlX();
            int newLabelW = GetGridLabelW();
            if (oldCtrlX == newCtrlX && oldLabelW == newLabelW) return;

            int delta = S(newCtrlX - oldCtrlX);
            int padX = S(GRID_PAD_X);
            int oldLblPx = S(oldLabelW);
            int newLblPx = S(newLabelW);
            int oldCtrlPx = S(oldCtrlX);
            for (int i = 0; i < host.Controls.Count; i++)
            {
                SurfaceCard card = host.Controls[i] as SurfaceCard;
                if (card == null || (card.Tag as string) != "group_box") continue;
                for (int j = 0; j < card.Controls.Count; j++)
                {
                    Control c = card.Controls[j];
                    string tag = c.Tag as string;
                    if (tag == "title" || tag == "divider" || tag == "card_header_right" ||
                        tag == "rounded_list_host" || tag == "note_info" || tag == "note_warn") continue;
                    if (c is Label && c.Left == padX && Math.Abs(c.Width - oldLblPx) <= 2)
                    {
                        c.Width = newLblPx;
                    }
                    else if (c.Left >= oldCtrlPx - 2 && (c.Anchor & AnchorStyles.Right) == 0)
                    {
                        c.Left += delta;
                        if (c.Left + c.Width > card.Width - padX && (c is Label || c is ModernRadioButton))
                        {
                            c.Width = Math.Max(S(60), card.Width - padX - c.Left);
                        }
                    }
                }
            }
            _pageBuiltCtrlX[host] = newCtrlX;
            _pageBuiltLabelW[host] = newLabelW;
        }

        private void LayoutPageControls(Panel host)
        {
            if (host == null || host.IsDisposed || host.Controls.Count == 0) return;
            if (host.ClientSize.Width < S(200)) return;
            ShiftPageGridMetrics(host);
            int availW = Math.Max(S(420), host.ClientSize.Width - S(14));

            int headerDelta = 0;
            Control headerRef = null;
            for (int i = 0; i < host.Controls.Count; i++)
            {
                Control sec = host.Controls[i];
                string tag = sec.Tag as string;
                if (tag == "card_header")
                {
                    headerRef = sec;
                    int oldH = sec.Height;
                    sec.Left = S(4);
                    sec.Width = availW;
                    Control badgeRef = null;
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        if ((sec.Controls[j].Tag as string) == "header_badge") badgeRef = sec.Controls[j];
                    }
                    int rightReserve = S(12);
                    if (badgeRef != null)
                    {
                        badgeRef.Left = Math.Max(S(200), availW - badgeRef.Width - S(2));
                        rightReserve = badgeRef.Width + S(14);
                    }
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        Control child = sec.Controls[j];
                        string cTag = child.Tag as string;
                        if (cTag == "title")
                        {
                            child.Width = Math.Max(S(140), availW - S(12) - rightReserve);
                        }
                        else if (cTag == "muted")
                        {
                            int dw = Math.Max(S(140), availW - S(14));
                            child.Width = dw;
                            Size ds = TextRenderer.MeasureText(
                                child.Text ?? "", child.Font,
                                new Size(dw, int.MaxValue),
                                TextFormatFlags.WordBreak);
                            child.Height = Math.Max(S(20), ds.Height + S(2));
                            sec.Height = Math.Max(S(48), child.Top + child.Height + S(4));
                        }
                    }
                    headerDelta = sec.Height - oldH;
                }
                else if (tag == "group_box")
                {
                    sec.Left = S(4);
                    sec.Width = availW;
                    Label extTitle;
                    if (_groupTitles.TryGetValue(sec, out extTitle) && extTitle != null && !extTitle.IsDisposed)
                    {
                        extTitle.Left = S(6);
                        int titleRightLimit = S(4) + availW - S(4);
                        Control rightCtrl;
                        if (_groupRightControls.TryGetValue(sec, out rightCtrl) && rightCtrl != null && !rightCtrl.IsDisposed)
                        {
                            rightCtrl.Left = Math.Max(S(200), S(4) + availW - rightCtrl.Width - S(2));
                            titleRightLimit = rightCtrl.Left - S(8);
                        }
                        extTitle.Width = Math.Max(S(120), titleRightLimit - extTitle.Left);
                    }
                    for (int j = 0; j < sec.Controls.Count; j++)
                    {
                        Control child = sec.Controls[j];
                        string cTag = child.Tag as string;
                        if (cTag == "divider")
                        {
                            child.Width = Math.Max(S(120), availW - S(GRID_PAD_X * 2));
                        }
                        else if (cTag == "note_info" || cTag == "note_warn")
                        {
                            int nw = Math.Max(S(240), availW - S(GRID_PAD_X * 2));
                            child.Width = nw;
                            AdjustNoteHeight(child, nw);
                        }
                    }
                }
                else if (tag == "note_info" || tag == "note_warn")
                {
                    sec.Left = S(4);
                    sec.Width = availW;
                    AdjustNoteHeight(sec, availW);
                }
            }
            if (headerRef != null && headerDelta != 0)
            {
                for (int i = 0; i < host.Controls.Count; i++)
                {
                    Control sibling = host.Controls[i];
                    if (sibling != headerRef && sibling.Top > headerRef.Top)
                    {
                        sibling.Top += headerDelta;
                    }
                }
            }
            MethodInvoker relayout;
            if (_pageRelayouts.TryGetValue(host, out relayout) && relayout != null)
            {
                relayout();
            }
        }

        private void AdjustNoteHeight(Control notePanel, int width)
        {
            for (int i = 0; i < notePanel.Controls.Count; i++)
            {
                Label lbl = notePanel.Controls[i] as Label;
                if (lbl == null) continue;
                int lw = Math.Max(S(100), width - lbl.Padding.Horizontal - S(8));
                Size ms = TextRenderer.MeasureText(
                    lbl.Text ?? "", lbl.Font,
                    new Size(lw, int.MaxValue),
                    TextFormatFlags.WordBreak);
                int needH = ms.Height + lbl.Padding.Vertical + S(6);
                if (needH > notePanel.Height)
                {
                    notePanel.Height = needH;
                }
            }
        }

        private Panel CreatePageHeader(Control parent, string title, string description, int y)
        {
            return CreatePageHeaderWithBadge(parent, title, description, null, y);
        }

        private Panel CreatePageHeaderWithBadge(Control parent, string title, string description, string badgeText, int y)
        {
            int w = S(GetPageContentWidth(parent as Panel));
            Panel p = new Panel();
            p.Tag = "card_header";
            p.Anchor = AnchorStyles.Top | AnchorStyles.Left;

            Panel bar = new Panel();
            bar.Tag = "accent_bar";
            bar.SetBounds(0, S(4), S(3), S(18));

            Label tLbl = new Label();
            tLbl.Text = title;
            tLbl.Tag = "title";
            tLbl.SetBounds(S(10), 0, Math.Max(S(140), w - S(16)), S(24));
            tLbl.Font = ThemePalette.CreateFont("dialog_card_title", 11.2f, FontStyle.Bold, null);

            p.Controls.Add(bar);
            p.Controls.Add(tLbl);

            if (!string.IsNullOrEmpty(badgeText))
            {
                PillPanel badge = new PillPanel();
                badge.Tag = "header_badge";
                badge.CornerRadius = S(10);
                badge.Palette = _pal;
                Font bf = ThemePalette.CreateFont("small", 8.0f, FontStyle.Bold, null);
                Size bs = TextRenderer.MeasureText(badgeText, bf);
                int bw = bs.Width + S(18);
                int bh = S(22);
                badge.SetBounds(Math.Max(S(200), w - bw - S(2)), S(2), bw, bh);
                Label bLbl = new Label();
                bLbl.Tag = "header_badge_text";
                bLbl.Text = badgeText;
                bLbl.Font = bf;
                bLbl.Dock = DockStyle.Fill;
                bLbl.TextAlign = ContentAlignment.MiddleCenter;
                badge.Controls.Add(bLbl);
                p.Controls.Add(badge);
            }

            Label dLbl = new Label();
            dLbl.Text = description;
            dLbl.Tag = "muted";
            int dw = Math.Max(S(140), w - S(14));
            dLbl.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
            Size ds = TextRenderer.MeasureText(description ?? "", dLbl.Font, new Size(dw, int.MaxValue), TextFormatFlags.WordBreak);
            int dh = Math.Max(S(19), ds.Height + S(2));
            dLbl.SetBounds(S(10), S(24), dw, dh);

            p.SetBounds(S(4), S(y), w, Math.Max(S(48), S(24) + dh + S(4)));
            p.Controls.Add(dLbl);
            parent.Controls.Add(p);
            return p;
        }

        private SurfaceCard CreateGroupPanel(Control parent, string title, int x, int y, int width, int height)
        {
            int pw = S(width);
            Label lbl = new Label();
            lbl.Text = title;
            lbl.Tag = "group_title";
            lbl.SetBounds(S(x + 2), S(y), Math.Max(S(120), pw - S(4)), S(GROUP_TITLE_H));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Bold, null);
            parent.Controls.Add(lbl);

            SurfaceCard outer = new SurfaceCard();
            outer.Tag = "group_box";
            outer.CornerRadius = S(8);
            outer.ShowShadow = false;
            outer.SetBounds(S(x), S(y + GROUP_TITLE_OFFSET), pw, S(height));
            outer.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            parent.Controls.Add(outer);

            _groupTitles[outer] = lbl;
            return outer;
        }

        private Panel CreateInnerDivider(Control parent, int x, int y, int width)
        {
            Panel div = new Panel();
            div.Tag = "divider";
            div.SetBounds(S(x), S(y), Math.Max(S(120), S(width)), 1);
            parent.Controls.Add(div);
            return div;
        }

        private SurfaceCard CreateNoteBanner(Control parent, string text, bool isWarning, int y, int height)
        {
            int w = S(GetPageContentWidth(parent as Panel));
            SurfaceCard box = new SurfaceCard();
            box.Tag = isWarning ? "note_warn" : "note_info";
            box.CornerRadius = S(6);
            box.ShowShadow = false;
            box.SetBounds(S(4), S(y), w, S(height));
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            box.AccentStripeColor = isWarning ? _pal.Warning : _pal.Accent;

            Label lbl = new Label();
            lbl.Text = text;
            lbl.Tag = isWarning ? "note_warn_text" : "note_info_text";
            lbl.Dock = DockStyle.Fill;
            lbl.Padding = new Padding(S(13), S(6), S(10), S(6));
            lbl.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);

            box.Controls.Add(lbl);
            AdjustNoteHeight(box, w);
            parent.Controls.Add(box);
            return box;
        }

        private Label AddLabel(Control parent, string text, int x, int y, int w, int h, string tag)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Tag = tag;
            lbl.SetBounds(S(x), S(y), S(w), S(h));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            parent.Controls.Add(lbl);
            return lbl;
        }

        private TextBox AddTextBox(Control parent, string text, int x, int y, int w)
        {
            return AddNumericBox(parent, text, x, y, w, "");
        }

        private TextBox AddNumericBox(Control parent, string text, int x, int y, int w, string unit)
        {
            ModernTextBoxHost host = new ModernTextBoxHost();
            host.Tag = "modern_text_host";
            host.CornerRadius = S(6);
            host.Padding = new Padding(S(8), S(5), S(unit.Length > 0 ? 7 : 8), S(5));
            host.SetBounds(S(x), S(y), S(w), S(GRID_ROW_H));
            host.UnitText = unit ?? "";
            host.InnerTextBox.Text = text ?? "";
            host.InnerTextBox.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            ModernTextBoxHost hostRef = host;
            host.InnerTextBox.TextChanged += delegate
            {
                if (hostRef.HasError)
                {
                    hostRef.HasError = false;
                    if (_activeErrorHost == hostRef) _activeErrorHost = null;
                }
                ScheduleAutoSave(false);
            };
            if (host.Controls.Count > 1 && host.Controls[1] is Label)
            {
                host.Controls[1].Font = ThemePalette.CreateFont("small", 8.2f, FontStyle.Regular, null);
            }
            parent.Controls.Add(host);
            return host.InnerTextBox;
        }

        private ModernComboBox AddCombo(Control parent, IList items, string selected, int x, int y, int w, bool readOnly)
        {
            ModernComboBox cb = new ModernComboBox();
            cb.DropDownStyle = readOnly ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
            cb.ItemHeight = S(22);
            cb.SetBounds(S(x), S(y), S(w), S(GRID_ROW_H));
            cb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++) cb.Items.Add(items[i]);
            }
            if (!string.IsNullOrEmpty(selected) && cb.Items.Contains(selected))
            {
                cb.SelectedItem = selected;
            }
            else if (!readOnly)
            {
                cb.Text = selected ?? "";
            }
            else if (cb.Items.Count > 0)
            {
                cb.SelectedIndex = 0;
            }
            cb.SelectedIndexChanged += delegate { ScheduleAutoSave(true); };
            parent.Controls.Add(cb);
            return cb;
        }

        private ModernComboBox AddColorComboWithSwatch(Control parent, StringIntPair[] pairs, string selected, int x, int y, int w)
        {
            List<string> labels = new List<string>(pairs.Length);
            for (int i = 0; i < pairs.Length; i++) labels.Add(pairs[i].Label);
            ModernComboBox cb = AddCombo(parent, labels, selected, x, y, w, true);

            PillPanel swatch = new PillPanel();
            swatch.Tag = "aci_swatch";
            swatch.CornerRadius = S(5);
            swatch.Palette = _pal;
            swatch.SetBounds(S(x + w + 8), S(y + 3), S(28), S(24));

            Label st = new Label();
            st.Tag = "aci_swatch_text";
            st.Dock = DockStyle.Fill;
            st.TextAlign = ContentAlignment.MiddleCenter;
            st.Font = ThemePalette.CreateSizedFont(7.5f, FontStyle.Bold);
            swatch.Controls.Add(st);
            parent.Controls.Add(swatch);

            ColorSwatchBinding binding = new ColorSwatchBinding();
            binding.Combo = cb;
            binding.Swatch = swatch;
            binding.SwatchText = st;
            _swatches.Add(binding);

            cb.SelectedIndexChanged += delegate { UpdateSwatch(binding); };
            UpdateSwatch(binding);
            return cb;
        }

        private ModernCheckBox AddCheckBox(Control parent, string text, bool isChecked, int x, int y, int w, int h)
        {
            ModernCheckBox cb = new ModernCheckBox();
            cb.ToggleStyle = true;
            cb.Text = text;
            cb.Checked = isChecked;
            cb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            int cbX = S(x);
            int cbW = S(w);
            Size track = ModernCheckBox.GetToggleTrackSize(ThemePalette.ActiveFontScale);
            Size txtSz = TextRenderer.MeasureText(
                text ?? "",
                cb.Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int needW = 2 + track.Width + 8 + txtSz.Width + 6;
            if (cbW < needW)
            {
                int maxAvail = (parent != null && parent.Width > cbX + S(GRID_PAD_X))
                    ? (parent.Width - cbX - S(GRID_PAD_X))
                    : needW;
                cbW = Math.Max(cbW, Math.Min(needW, maxAvail));
            }
            cb.SetBounds(cbX, S(y), cbW, S(h));
            cb.CheckedChanged += delegate { ScheduleAutoSave(true); };
            parent.Controls.Add(cb);
            return cb;
        }

        private void EnsureNavEmptyLabel()
        {
            if (_navScrollPanel == null || _navScrollPanel.IsDisposed) return;
            if (_navEmptyLabel != null && !_navEmptyLabel.IsDisposed) return;
            _navEmptyLabel = new Label();
            _navEmptyLabel.Text = "未找到匹配的设置项\n按 Esc 清空搜索";
            _navEmptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            _navEmptyLabel.AutoEllipsis = false;
            _navEmptyLabel.Visible = false;
            ApplyNavEmptyLabelTheme(_pal);
            _navScrollPanel.Controls.Add(_navEmptyLabel);
            PositionNavEmptyLabel();
        }

        private void ApplyNavEmptyLabelTheme(ThemePalette pal)
        {
            if (_navEmptyLabel == null || _navEmptyLabel.IsDisposed) return;
            ThemePalette p = pal != null ? pal : ThemePalette.Current;
            _navEmptyLabel.BackColor = p.RailBg;
            _navEmptyLabel.ForeColor = p.Muted;
            _navEmptyLabel.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
        }

        private void PositionNavEmptyLabel()
        {
            if (_navEmptyLabel == null || _navEmptyLabel.IsDisposed || _navScrollPanel == null || _navScrollPanel.IsDisposed) return;
            int availW = _navScrollPanel.ClientSize.Width > S(40)
                ? _navScrollPanel.ClientSize.Width
                : (_navContainer != null ? _navContainer.Width - _navContainer.Padding.Horizontal : S(188));
            int w = Math.Max(S(136), availW - S(8));
            _navEmptyLabel.SetBounds(S(4), S(20), w, S(64));
        }

        private void UpdateNavEmptyState(string trimmedLowerQuery)
        {
            int visiblePages = 0;
            for (int i = 0; i < _navEntries.Count; i++)
            {
                if (!_navEntries[i].IsGroup && _navEntries[i].FilteredVisible)
                {
                    visiblePages++;
                }
            }
            bool showEmpty = (!string.IsNullOrEmpty(trimmedLowerQuery) && visiblePages == 0);
            if (showEmpty)
            {
                EnsureNavEmptyLabel();
                if (_navEmptyLabel != null && !_navEmptyLabel.IsDisposed)
                {
                    PositionNavEmptyLabel();
                    _navEmptyLabel.Visible = true;
                    _navEmptyLabel.BringToFront();
                }
            }
            else if (_navEmptyLabel != null && !_navEmptyLabel.IsDisposed)
            {
                _navEmptyLabel.Visible = false;
            }
        }

        private void StepVisibleNavPage(int delta)
        {
            if (delta == 0) return;
            List<int> visiblePageIndices = new List<int>();
            for (int i = 0; i < _navEntries.Count; i++)
            {
                NavEntry entry = _navEntries[i];
                if (entry.PageIndex >= 0 && entry.FilteredVisible)
                {
                    visiblePageIndices.Add(entry.PageIndex);
                }
            }
            if (visiblePageIndices.Count == 0) return;
            int pos = visiblePageIndices.IndexOf(_currentPageIndex);
            int targetPos;
            if (pos < 0)
            {
                targetPos = delta > 0 ? 0 : (visiblePageIndices.Count - 1);
            }
            else
            {
                targetPos = pos + (delta > 0 ? 1 : -1);
                if (targetPos < 0) targetPos = 0;
                if (targetPos >= visiblePageIndices.Count) targetPos = visiblePageIndices.Count - 1;
            }
            int nextPage = visiblePageIndices[targetPos];
            if (nextPage != _currentPageIndex)
            {
                SelectPage(nextPage);
            }
        }

        private void HandleFormKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                ComboBox openCombo = FindDroppedDownCombo(this);
                if (openCombo != null)
                {
                    openCombo.DroppedDown = false;
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    return;
                }
                if (_navSearchBox != null && !_navSearchBox.IsDisposed && _navSearchBox.Focused && _navSearchBox.Text.Length > 0)
                {
                    _navSearchBox.Text = "";
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    return;
                }
                e.SuppressKeyPress = true;
                SaveAndClose();
            }
            else if (e.Control && e.KeyCode == Keys.F)
            {
                if (_navSearchBox != null && !_navSearchBox.IsDisposed)
                {
                    _navSearchBox.Focus();
                    _navSearchBox.SelectAll();
                }
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
            else if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                StepVisibleNavPage(e.KeyCode == Keys.Down ? 1 : -1);
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
            else if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0))
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                SelectPage(0);
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                string err;
                ApplyAndSave(out err);
            }
        }

        private ModernRadioButton AddRadio(Control parent, string text, string tagKey, bool isChecked, int x, int y, int w, int h)
        {
            ModernRadioButton rb = new ModernRadioButton();
            rb.Text = text;
            rb.Tag = tagKey;
            rb.Checked = isChecked;
            rb.SetBounds(S(x), S(y), S(w), S(h));
            rb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
            rb.CheckedChanged += delegate { if (rb.Checked) ScheduleAutoSave(true); };
            parent.Controls.Add(rb);
            return rb;
        }

        private RoundedButton AddPresetButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return AddVariantButton(parent, text, UiButtonVariant.Soft, "preset_btn", x, y, w, h, onClick);
        }

        private RoundedButton AddSecondaryButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return AddVariantButton(parent, text, UiButtonVariant.Secondary, "secondary_btn", x, y, w, h, onClick);
        }

        private RoundedButton AddGhostButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return AddVariantButton(parent, text, UiButtonVariant.Ghost, "ghost_btn", x, y, w, h, onClick);
        }

        private RoundedButton AddVariantButton(Control parent, string text, UiButtonVariant variant, string tag, int x, int y, int w, int h, EventHandler onClick)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Tag = tag;
            btn.Variant = variant;
            btn.CornerRadius = S(6);
            btn.SetBounds(S(x), S(y), S(w), S(h));
            btn.Font = ThemePalette.CreateFont("small", 8.5f, variant == UiButtonVariant.Ghost ? FontStyle.Regular : FontStyle.Bold, null);
            if (onClick != null) btn.Click += onClick;
            parent.Controls.Add(btn);
            return btn;
        }

        private RoundedButton MakeActionButton(string text, bool primary, int width)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Width = S(width);
            btn.Variant = primary ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            btn.CornerRadius = S(7);
            btn.Font = ThemePalette.CreateFont("small", 9.0f, primary ? FontStyle.Bold : FontStyle.Regular, null);
            return btn;
        }

        private void StyleActionButton(RoundedButton btn, bool primary)
        {
            if (btn == null || btn.IsDisposed) return;
            btn.Variant = primary ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            btn.ApplyTheme(_pal);
        }

        private void RefreshAllSwatches()
        {
            for (int i = 0; i < _swatches.Count; i++) UpdateSwatch(_swatches[i]);
        }

        private void RefreshSwatchesForPage(int pageIndex)
        {
            if (pageIndex < 0 || pageIndex >= _pageHosts.Count) return;
            Control host = _pageHosts[pageIndex];
            for (int i = 0; i < _swatches.Count; i++)
            {
                if (IsDescendantOf(_swatches[i].Swatch, host))
                {
                    UpdateSwatch(_swatches[i]);
                }
            }
        }

        private static bool IsDescendantOf(Control child, Control ancestor)
        {
            Control cur = child;
            while (cur != null)
            {
                if (cur == ancestor) return true;
                cur = cur.Parent;
            }
            return false;
        }

        private static void UpdateSwatch(ColorSwatchBinding b)
        {
            string label = b.Combo.Text ?? "";
            Color bg = Color.FromArgb(200, 200, 200);
            string txt = "";
            if (label.IndexOf("ACI 250", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(51, 65, 85);
            else if (label.IndexOf("ACI 30", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(249, 115, 22);
            else if (label.IndexOf("ACI 1", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(239, 68, 68);
            else if (label.IndexOf("ACI 2", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(234, 179, 8);
            else if (label.IndexOf("ACI 3", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(34, 197, 94);
            else if (label.IndexOf("ACI 4", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(6, 182, 212);
            else if (label.IndexOf("ACI 5", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(59, 130, 246);
            else if (label.IndexOf("ACI 6", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(217, 70, 239);
            else if (label.IndexOf("ACI 7", StringComparison.Ordinal) >= 0) bg = Color.White;
            else if (label.IndexOf("ACI 8", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(100, 116, 139);
            else if (label.IndexOf("ACI 9", StringComparison.Ordinal) >= 0) bg = Color.FromArgb(148, 163, 184);
            else if (label.IndexOf("保持原色", StringComparison.Ordinal) >= 0)
            {
                bg = ThemePalette.Current.SurfaceAlt;
                txt = "原";
            }
            double lum = 0.2126 * bg.R + 0.7152 * bg.G + 0.0722 * bg.B;
            b.Swatch.FillColorOverride = bg;
            b.Swatch.BorderColorOverride = lum > 220.0 ? ThemePalette.Current.BorderStrong : Color.Empty;
            b.Swatch.BackColor = bg;
            b.SwatchText.BackColor = bg;
            b.SwatchText.ForeColor = lum > 150.0 ? Color.FromArgb(31, 41, 55) : Color.White;
            b.SwatchText.Text = txt;
            b.Swatch.Invalidate();
        }

        private void ApplyThemeToContainer(Control root, ThemePalette pal)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                string tag = c.Tag as string;
                if (tag == "aci_swatch" || tag == "aci_swatch_text") continue;
                if (tag == "group_box" && c is SurfaceCard)
                {
                    SurfaceCard gc = (SurfaceCard)c;
                    gc.ShowShadow = false;
                    gc.BorderColorOverride = pal.CardBorder;
                    gc.ApplyTheme(pal);
                }
                else if (tag == "rounded_list_host" && c is SurfaceCard)
                {
                    SurfaceCard lh = (SurfaceCard)c;
                    lh.BorderColorOverride = pal.CardBorder;
                    lh.ApplyTheme(pal);
                }
                else if (tag == "header_badge" && c is PillPanel)
                {
                    PillPanel bp = (PillPanel)c;
                    bp.Palette = pal;
                    bp.FillColorOverride = pal.AccentSoft;
                    bp.BorderColorOverride = pal.InfoBorder;
                    bp.BackColor = pal.AccentSoft;
                    bp.Invalidate();
                }
                else if (tag == "header_badge_text")
                {
                    c.BackColor = pal.AccentSoft;
                    c.ForeColor = pal.InfoFg;
                }
                else if (tag == "card_header")
                {
                    c.BackColor = pal.Bg;
                }
                else if (tag == "accent_bar")
                {
                    c.BackColor = pal.Accent;
                }
                else if (tag == "warn_bar")
                {
                    c.BackColor = pal.Warning;
                }
                else if (tag == "divider")
                {
                    c.BackColor = pal.Divider;
                }
                else if ((tag == "note_warn" || tag == "note_info") && c is SurfaceCard)
                {
                    SurfaceCard nc = (SurfaceCard)c;
                    bool warn = (tag == "note_warn");
                    nc.BackColor = warn ? pal.WarningSoft : pal.InfoSoft;
                    nc.BorderColorOverride = warn ? pal.WarningBorder : pal.InfoBorder;
                    nc.AccentStripeColor = warn ? pal.Warning : pal.Accent;
                    nc.Invalidate();
                }
                else if (tag == "note_warn_text" || tag == "note_info_text")
                {
                    bool warn = (tag == "note_warn_text");
                    c.BackColor = warn ? pal.WarningSoft : pal.InfoSoft;
                    c.ForeColor = pal.Text;
                }
                else if (c is ModernTextBoxHost)
                {
                    ((ModernTextBoxHost)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is ModernComboBox)
                {
                    ((ModernComboBox)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is ModernCheckBox)
                {
                    ((ModernCheckBox)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is ModernRadioButton)
                {
                    ((ModernRadioButton)c).ApplyTheme(pal);
                    continue;
                }
                else if (c is RoundedButton)
                {
                    RoundedButton rb = (RoundedButton)c;
                    if (tag == "active_seg_btn") rb.Variant = UiButtonVariant.Primary;
                    else if (tag == "preset_btn") rb.Variant = UiButtonVariant.Soft;
                    else if (tag == "ghost_btn" || tag == "card_header_right" || tag == "group_right_btn") rb.Variant = UiButtonVariant.Ghost;
                    else if (tag == "secondary_btn") rb.Variant = UiButtonVariant.Secondary;
                    rb.ApplyTheme(pal);
                    continue;
                }
                else if (tag == "group_title")
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.Muted;
                }
                else if (tag == "title")
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.Text;
                }
                else if (tag == "muted")
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.Muted;
                }
                else if (c is TextBox || c is ListBox)
                {
                    c.BackColor = pal.InputBg;
                    c.ForeColor = pal.InputFg;
                    c.Invalidate();
                }
                else if (c is Label)
                {
                    c.BackColor = root.BackColor;
                    c.ForeColor = pal.TextSecondary;
                }

                if (c.HasChildren && !(c is ComboBox))
                {
                    ApplyThemeToContainer(c, pal);
                }
            }
        }

        private static void CopyTaskKeys(Dictionary<string, object> src, Dictionary<string, object> dst, string tabKey)
        {
            string[] keys = GetTabSettingKeys(tabKey);
            for (int i = 0; i < keys.Length; i++)
            {
                if (src.ContainsKey(keys[i]))
                {
                    dst[keys[i]] = CloneValue(src[keys[i]]);
                }
            }
        }

        private static string[] GetTabSettingKeys(string tabKey)
        {
            if (tabKey == "bh") return new string[] { "bh_closed_color", "bh_scope" };
            if (tabKey == "inset") return new string[] { "inset_dist", "inset_color", "inset_layer", "inset_scope" };
            if (tabKey == "cut") return new string[] { "cut_over_mm", "cut_layer" };
            if (tabKey == "align")
            {
                return new string[]
                {
                    "align_layer", "align_unlabeled_mode", "align_auto_label_color",
                    "align_auto_label_prefix", "align_expand_quantity", "align_quantity_units",
                    "align_top_offset", "align_bottom_offset", "align_left_offset", "align_right_offset",
                };
            }
            if (tabKey == "layout")
            {
                return new string[]
                {
                    "layout_layer", "frame_layer", "layout_pack_mode", "layout_pian_features",
                    "layout_customer", "layout_material", "layout_quantity",
                    "layout_customers_list", "layout_materials_list", "layout_quantities_list",
                    "board_w", "board_h", "left_margin", "right_margin", "top_margin", "bottom_margin",
                    "piece_gap", "label_gap", "label_col_gap", "label_row_gap", "board_gap", "board_offset_x",
                };
            }
            if (tabKey == "dimension")
            {
                return new string[]
                {
                    "dimension_layer", "dimension_color", "dimension_text_height",
                    "dimension_decimals", "dimension_offset", "dimension_mode",
                };
            }
            if (tabKey == "overlap") return new string[] { "overlap_confirm" };
            if (tabKey == "clean_impurity")
            {
                return new string[]
                {
                    "clean_layer", "clean_scope", "clean_color",
                    "clean_prompt_delete", "clean_impurity_hotkey",
                };
            }
            return new string[0];
        }

        public static Dictionary<string, object> CloneSettingsDict(Dictionary<string, object> src)
        {
            Dictionary<string, object> copy = new Dictionary<string, object>(StringComparer.Ordinal);
            if (src == null) return copy;
            foreach (KeyValuePair<string, object> kv in src)
            {
                copy[kv.Key] = CloneValue(kv.Value);
            }
            return copy;
        }

        private static object CloneValue(object val)
        {
            if (val is List<object>)
            {
                List<object> srcList = (List<object>)val;
                List<object> dstList = new List<object>(srcList.Count);
                for (int i = 0; i < srcList.Count; i++) dstList.Add(srcList[i]);
                return dstList;
            }
            if (val is List<string>)
            {
                return new List<string>((List<string>)val);
            }
            if (val is string[])
            {
                return ((string[])val).Clone();
            }
            if (val is Dictionary<string, object>)
            {
                return CloneSettingsDict((Dictionary<string, object>)val);
            }
            if (val is Dictionary<string, int>)
            {
                return new Dictionary<string, int>((Dictionary<string, int>)val, StringComparer.Ordinal);
            }
            return val;
        }

        private static void EnsureDefaultKeys(Dictionary<string, object> target)
        {
            Dictionary<string, object> defaults = SettingsSchema.DefaultGuiSettings();
            foreach (KeyValuePair<string, object> kv in defaults)
            {
                if (!target.ContainsKey(kv.Key) || target[kv.Key] == null)
                {
                    target[kv.Key] = CloneValue(kv.Value);
                }
            }
            if (!target.ContainsKey("ui_theme")) target["ui_theme"] = ThemePalette.ActiveMode;
            if (!target.ContainsKey("ui_font_scale")) target["ui_font_scale"] = ThemePalette.ActiveFontScale;
            if (!target.ContainsKey("jdpaint_click_enabled")) target["jdpaint_click_enabled"] = true;
            if (!target.ContainsKey("jdpaint_trigger_key")) target["jdpaint_trigger_key"] = "Alt";
            if (!target.ContainsKey("jdpaint_exe_path")) target["jdpaint_exe_path"] = "";
            if (!target.ContainsKey("jdpaint_tool_library_path")) target["jdpaint_tool_library_path"] = "";
            if (!target.ContainsKey("jdpaint_method_library_path")) target["jdpaint_method_library_path"] = "";
            if (!target.ContainsKey("jdpaint_selected_method")) target["jdpaint_selected_method"] = "";
        }

        private string GetStr(string key, string fallback)
        {
            object raw;
            if (_workingSettings.TryGetValue(key, out raw) && raw != null)
            {
                return Convert.ToString(raw, CultureInfo.InvariantCulture);
            }
            return fallback;
        }

        private bool GetBool(string key, bool fallback)
        {
            object raw;
            if (_workingSettings.TryGetValue(key, out raw) && raw != null)
            {
                if (raw is bool) return (bool)raw;
                string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
                if (s == "true" || s == "1" || s == "yes") return true;
                if (s == "false" || s == "0" || s == "no") return false;
            }
            return fallback;
        }
    }
}
