using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public sealed partial class SettingsForm
    {
        private static readonly string[] JDPAINT_TRIGGER_KEYS = new string[]
        {
            "Alt", "Ctrl", "Shift", "Space", "CapsLock", "Tab",
            "F1", "F2", "F3", "F4", "F5", "F6",
            "F7", "F8", "F9", "F10", "F11", "F12",
            "A", "B", "C", "D", "E", "F", "G", "H", "I", "J",
            "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T",
            "U", "V", "W", "X", "Y", "Z",
            "0", "1", "2", "3", "4", "5", "6", "7", "8", "9",
        };

        // Page 9: 3.1 JDPaint Hotkey & Exec path
        private ModernCheckBox _jdClickEnabledCheck;
        private ModernComboBox _jdTriggerKeyCombo;
        private RoundedButton _jdCaptureKeyBtn;
        private TextBox _jdExePathBox;
        private Label _jdHotkeyStatusLabel;
        private bool _capturingJdKey = false;

        // Page 10: 3.2 Tool Library
        private Label _jdToolSummaryLabel;
        private TextBox _jdToolPathBox;
        private ListBox _jdToolListBox;

        // Page 11: 3.3 Method Template Library
        private Label _jdMethodSummaryLabel;
        private TextBox _jdMethodPathBox;
        private ListBox _jdMethodListBox;
        private string _jdSelectedMethod = "";

        public void SetJdpaintToolLibraryInfo(string path, string summary, IList<string> items)
        {
            if (!string.IsNullOrEmpty(path))
            {
                _workingSettings["jdpaint_tool_library_path"] = path;
            }
            if (!_pageBuilt[10]) return;
            _jdToolPathBox.Text = path ?? "";
            _jdToolSummaryLabel.Text = summary ?? "尚未检测到刀具库文件";
            _jdToolListBox.Items.Clear();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    _jdToolListBox.Items.Add(items[i]);
                }
            }
        }

        public void SetJdpaintMethodLibraryInfo(string path, string summary, IList<string> items, string selectedMethod)
        {
            if (!string.IsNullOrEmpty(path))
            {
                _workingSettings["jdpaint_method_library_path"] = path;
            }
            if (selectedMethod != null)
            {
                _jdSelectedMethod = selectedMethod;
                _workingSettings["jdpaint_selected_method"] = selectedMethod;
            }
            if (!_pageBuilt[11]) return;
            _jdMethodPathBox.Text = path ?? "";
            _jdMethodSummaryLabel.Text = summary ?? "尚未检测到模板库文件";
            _jdMethodListBox.Items.Clear();
            int selIdx = -1;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    _jdMethodListBox.Items.Add(items[i]);
                    if (!string.IsNullOrEmpty(_jdSelectedMethod) && items[i] == _jdSelectedMethod)
                    {
                        selIdx = i;
                    }
                }
            }
            if (selIdx >= 0) _jdMethodListBox.SelectedIndex = selIdx;
        }

        // ==================== Page 9: 3.1 设起点并生成刀路 ====================
        private void BuildPageJdpaintHotkey(Panel host)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "3.1 设起点并生成刀路（精雕）",
                "配置精雕 5.21 同色刀路的触发键 + 左键设起点出刀路参数与执行程序路径。",
                2);

            SurfaceCard g1 = CreateGroupPanel(host, "一、触发键 + 左键：设起点并生成刀路", 4, 58, w, 142);
            _jdClickEnabledCheck = AddCheckBox(
                g1, "开启“触发键 + 左键”设起点并生成刀路（默认开启）",
                GetBool("jdpaint_click_enabled", true),
                GRID_PAD_X, CARD_BODY_Y, Math.Max(300, w - 36), 24);

            AddLabel(g1, "触发键", GRID_PAD_X, CARD_BODY_Y + 32, lw, GRID_ROW_H, null);
            _jdTriggerKeyCombo = AddCombo(
                g1, JDPAINT_TRIGGER_KEYS,
                GetStr("jdpaint_trigger_key", "Alt"),
                cx, CARD_BODY_Y + 32, GRID_NUM_W + 12, true);
            int jdCapW = MeasurePresetButtonWidth("按任意键录入", 112);
            _jdCaptureKeyBtn = AddPresetButton(g1, "按任意键录入", cx + GRID_NUM_W + 20, CARD_BODY_Y + 33, jdCapW, 27, delegate
            {
                _capturingJdKey = !_capturingJdKey;
                _jdCaptureKeyBtn.Text = _capturingJdKey ? "请按下键..." : "按任意键录入";
                if (_capturingJdKey) _jdTriggerKeyCombo.Focus();
            });
            _jdTriggerKeyCombo.KeyDown += OnJdTriggerKeyCapture;
            Label hkHint = AddLabel(g1, "配合左键点边线 / 节点", L(_jdCaptureKeyBtn.Right) + 10, CARD_BODY_Y + 32, 160, GRID_ROW_H, "muted");

            _jdHotkeyStatusLabel = AddLabel(
                g1, "当前配置：按住 " + GetStr("jdpaint_trigger_key", "Alt") + " + 左键设起点并串联单刀路。",
                GRID_PAD_X, CARD_BODY_Y + 68, Math.Max(240, w - 36), 22, "muted");
            _jdTriggerKeyCombo.SelectedIndexChanged += delegate
            {
                _jdHotkeyStatusLabel.Text = "当前配置：按住 " + _jdTriggerKeyCombo.Text + " + 左键设起点并串联单刀路。";
            };

            SurfaceCard g2 = CreateGroupPanel(host, "二、精雕程序路径（可选）", 4, 210, w, 92);
            AddLabel(g2, "程序路径", GRID_PAD_X, CARD_BODY_Y, lw, GRID_ROW_H, null);
            _jdExePathBox = AddTextBox(g2, GetStr("jdpaint_exe_path", ""), cx, CARD_BODY_Y, Math.Max(180, w - cx - 110));
            ModernTextBoxHost exeHost = FindTextHost(_jdExePathBox);
            int browseW = MeasurePresetButtonWidth("浏览…", 78);
            RoundedButton exeBrowseBtn = AddSecondaryButton(g2, "浏览…", Math.Max(300, w - browseW - GRID_PAD_X), CARD_BODY_Y + 1, browseW, 27, delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "选择精雕 5.21 主程序";
                    ofd.Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        _jdExePathBox.Text = ofd.FileName;
                        MarkDirty();
                    }
                }
            });

            SurfaceCard warn = CreateNoteBanner(
                host,
                "在精雕绘图区按住触发键（默认 Alt）+ 左键点图形边线或节点即可出单刀路；请确认精雕模板起刀点设为“轮廓起点”。",
                true, 312, 48);

            _pageRelayouts[host] = delegate
            {
                int cw = Math.Max(420, L(g1.Width));
                int gcx = GetGridCtrlX();
                hkHint.Visible = (cw >= L(_jdCaptureKeyBtn.Right) + 148);
                _jdHotkeyStatusLabel.Width = S(Math.Max(220, cw - GRID_PAD_X * 2));
                int bx = cw - GRID_PAD_X - browseW;
                exeBrowseBtn.SetBounds(S(bx), S(CARD_BODY_Y + 1), S(browseW), S(27));
                if (exeHost != null)
                {
                    exeHost.SetBounds(S(gcx), S(CARD_BODY_Y), S(Math.Max(140, bx - 8 - gcx)), S(GRID_ROW_H));
                }
                g2.Top = g1.Bottom + S(CARD_GAP_Y);
                warn.Top = g2.Bottom + S(CARD_GAP_Y);
            };
        }

        private void OnJdTriggerKeyCapture(object sender, KeyEventArgs e)
        {
            if (!_capturingJdKey) return;
            e.SuppressKeyPress = true;
            e.Handled = true;
            string mapped = MapKeyToTriggerName(e.KeyCode);
            if (!string.IsNullOrEmpty(mapped))
            {
                if (!_jdTriggerKeyCombo.Items.Contains(mapped))
                {
                    _jdTriggerKeyCombo.Items.Add(mapped);
                }
                _jdTriggerKeyCombo.SelectedItem = mapped;
                MarkDirty();
            }
            _capturingJdKey = false;
            _jdCaptureKeyBtn.Text = "按任意键录入";
        }

        private static string MapKeyToTriggerName(Keys key)
        {
            if (key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu) return "Alt";
            if (key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey) return "Ctrl";
            if (key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey) return "Shift";
            if (key == Keys.Space) return "Space";
            if (key == Keys.Capital) return "CapsLock";
            if (key == Keys.Tab) return "Tab";
            if (key >= Keys.F1 && key <= Keys.F12) return key.ToString();
            if (key >= Keys.A && key <= Keys.Z) return key.ToString();
            if (key >= Keys.D0 && key <= Keys.D9) return ((int)(key - Keys.D0)).ToString();
            return "";
        }

        private void SyncPageJdpaintHotkey()
        {
            _jdClickEnabledCheck.Checked = GetBool("jdpaint_click_enabled", true);
            string tk = GetStr("jdpaint_trigger_key", "Alt");
            if (_jdTriggerKeyCombo.Items.Contains(tk)) _jdTriggerKeyCombo.SelectedItem = tk;
            _jdExePathBox.Text = GetStr("jdpaint_exe_path", "");
            _jdHotkeyStatusLabel.Text = "当前配置：按住 " + _jdTriggerKeyCombo.Text + " + 左键设起点并串联单刀路。";
        }

        private void CollectPageJdpaintHotkey(Dictionary<string, object> dst)
        {
            dst["jdpaint_click_enabled"] = _jdClickEnabledCheck.Checked;
            dst["jdpaint_trigger_key"] = string.IsNullOrEmpty(_jdTriggerKeyCombo.Text) ? "Alt" : _jdTriggerKeyCombo.Text;
            dst["jdpaint_exe_path"] = _jdExePathBox.Text.Trim();
        }

        private void BuildJdpaintFileLibraryPage(
            Panel host,
            string title,
            string headerDesc,
            string group1Title,
            string defaultSummary,
            string pathSettingKey,
            string helpBtnText,
            MethodInvoker onRedetect,
            MethodInvoker onChoose,
            string helpBody,
            string helpTitle,
            string group2Title,
            string footerHint,
            out Label summaryLabel,
            out TextBox pathBox,
            out ListBox listBox)
        {
            int lw = GetGridLabelW();
            int cx = GetGridCtrlX();
            RecordPageGridMetrics(host, lw, cx);
            int w = GetPageContentWidth(host);
            CreatePageHeader(host, title, headerDesc, 2);

            SurfaceCard g1 = CreateGroupPanel(host, group1Title, 4, 58, w, 114);
            int helpW = MeasurePresetButtonWidth(helpBtnText, 116);
            RoundedButton helpBtn = AddGhostButton(g1, helpBtnText, w - helpW - 12, 6, helpW, 24, delegate
            {
                MessageBox.Show(this, helpBody, helpTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            helpBtn.Tag = "card_header_right";
            Control g1Title = null;
            for (int ti = 0; ti < g1.Controls.Count; ti++)
            {
                if ((g1.Controls[ti].Tag as string) == "title") { g1Title = g1.Controls[ti]; break; }
            }
            if (g1Title != null)
            {
                g1Title.Width = Math.Max(S(120), helpBtn.Left - g1Title.Left - S(8));
            }

            summaryLabel = AddLabel(g1, defaultSummary, GRID_PAD_X, 40, Math.Max(280, w - 36), 22, "muted");
            AddLabel(g1, "文件路径", GRID_PAD_X, 68, lw, GRID_ROW_H, null);
            pathBox = AddTextBox(g1, GetStr(pathSettingKey, ""), cx, 68, Math.Max(160, w - 310));
            ModernTextBoxHost pathHost = FindTextHost(pathBox);

            int browseW = MeasurePresetButtonWidth("浏览…", 72);
            int redetectW = MeasurePresetButtonWidth("重新检测", 86);
            RoundedButton browseBtn = AddSecondaryButton(g1, "浏览…", w - GRID_PAD_X - redetectW - 6 - browseW, 69, browseW, 27, delegate
            {
                if (onChoose != null) onChoose();
            });
            RoundedButton redetectBtn = AddPresetButton(g1, "重新检测", w - GRID_PAD_X - redetectW, 69, redetectW, 27, delegate
            {
                if (onRedetect != null) onRedetect();
            });

            SurfaceCard g2 = CreateGroupPanel(host, group2Title, 4, 182, w, 286);
            SurfaceCard listHost = new SurfaceCard();
            listHost.Tag = "rounded_list_host";
            listHost.CornerRadius = S(6);
            listHost.ShowShadow = false;
            listHost.Padding = new Padding(S(2));
            listHost.SetBounds(S(GRID_PAD_X), S(CARD_BODY_Y), Math.Max(S(300), S(w - GRID_PAD_X * 2)), S(204));

            listBox = new ListBox();
            listBox.BorderStyle = BorderStyle.None;
            listBox.IntegralHeight = false;
            listBox.Dock = DockStyle.Fill;
            listBox.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            listHost.Controls.Add(listBox);
            g2.Controls.Add(listHost);

            Label footLbl = AddLabel(g2, footerHint, GRID_PAD_X, 252, Math.Max(280, w - 36), 22, "muted");

            Label sumRef = summaryLabel;
            _pageRelayouts[host] = delegate
            {
                int cw = Math.Max(420, L(g1.Width));
                int curHelpW = MeasurePresetButtonWidth(helpBtnText, 116);
                helpBtn.SetBounds(g1.Width - S(curHelpW) - S(12), S(6), S(curHelpW), S(24));
                if (g1Title != null)
                {
                    g1Title.Width = Math.Max(S(120), helpBtn.Left - g1Title.Left - S(8));
                }
                sumRef.Width = S(Math.Max(200, cw - GRID_PAD_X * 2));
                int rx = cw - GRID_PAD_X - redetectW;
                int bx = rx - 6 - browseW;
                redetectBtn.SetBounds(S(rx), S(69), S(redetectW), S(27));
                browseBtn.SetBounds(S(bx), S(69), S(browseW), S(27));
                if (pathHost != null)
                {
                    int gcx = GetGridCtrlX();
                    pathHost.SetBounds(S(gcx), S(68), S(Math.Max(140, bx - 8 - gcx)), S(GRID_ROW_H));
                }
                g2.Top = g1.Bottom + S(CARD_GAP_Y);
                int availPageH = host.ClientSize.Height > S(200) ? L(host.ClientSize.Height) : 480;
                int g2H = Math.Max(250, availPageH - L(g2.Top) - 18);
                g2.Height = S(g2H);
                int listH = Math.Max(172, g2H - CARD_BODY_Y - 34);
                listHost.SetBounds(S(GRID_PAD_X), S(CARD_BODY_Y), S(Math.Max(260, cw - GRID_PAD_X * 2)), S(listH));
                footLbl.SetBounds(S(GRID_PAD_X), S(CARD_BODY_Y + listH + 6), S(Math.Max(220, cw - GRID_PAD_X * 2)), S(22));
            };
        }

        // ==================== Page 10: 3.2 真实刀具库 ====================
        private void BuildPageJdpaintLibrary(Panel host)
        {
            BuildJdpaintFileLibraryPage(
                host,
                "3.2 真实刀具库（ToolLib.tst）",
                "精雕刀具库文件保存真实刀具分类与规格；优先使用手动指定路径及最新 VirtualStore 副本。",
                "一、当前刀具库状态与路径",
                "等待检测或手动指定 ToolLib.tst",
                "jdpaint_tool_library_path",
                "如何找到刀具库？",
                delegate
                {
                    EventHandler h = JdpaintRedetectLibraryRequested;
                    if (h != null) h(this, EventArgs.Empty);
                },
                delegate { ChooseJdpaintToolLibrary(); },
                "常见位置：JDPaint 5.21 Ultimate\\tool\\ToolLib.tst\n" +
                "若系统开启了 UAC 文件虚拟化，最新文件通常在：\n" +
                "%LOCALAPPDATA%\\VirtualStore\\Program Files (x86)\\JDPaint 5.21 Ultimate\\tool\\ToolLib.tst",
                "如何找到 ToolLib.tst",
                "二、已加载刀具清单",
                "未加载时点击“浏览…”手动选择 ToolLib.tst，选择成功后会自动记住路径。",
                out _jdToolSummaryLabel,
                out _jdToolPathBox,
                out _jdToolListBox);
        }

        private void ChooseJdpaintToolLibrary()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择精雕刀具库文件 ToolLib.tst";
                ofd.Filter = "精雕刀具库 (*.tst)|*.tst|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _jdToolPathBox.Text = ofd.FileName;
                    _workingSettings["jdpaint_tool_library_path"] = ofd.FileName;
                    MarkDirty();
                    EventHandler h = JdpaintChooseLibraryRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }

        private void SyncPageJdpaintLibrary()
        {
            _jdToolPathBox.Text = GetStr("jdpaint_tool_library_path", "");
        }

        private void CollectPageJdpaintLibrary(Dictionary<string, object> dst)
        {
            dst["jdpaint_tool_library_path"] = _jdToolPathBox.Text.Trim();
        }

        // ==================== Page 11: 3.3 精雕模板库 ====================
        private void BuildPageJdpaintMethod(Panel host)
        {
            BuildJdpaintFileLibraryPage(
                host,
                "3.3 精雕模板库（Method.mth）",
                "精雕原生模板文件保存路径工艺模板；自动解析进刀、转速、深度等参数，点选列表设为当前模板。",
                "一、当前模板库状态与路径",
                "等待检测或手动指定 Method.mth",
                "jdpaint_method_library_path",
                "如何找到模板文件？",
                delegate
                {
                    EventHandler h = JdpaintRedetectMethodRequested;
                    if (h != null) h(this, EventArgs.Empty);
                },
                delegate { ChooseJdpaintMethodLibrary(); },
                "常见位置：JDPaint 5.21 Ultimate\\tool\\Method.mth\n" +
                "若系统开启了 UAC 文件虚拟化，最新文件通常在：\n" +
                "%LOCALAPPDATA%\\VirtualStore\\Program Files (x86)\\JDPaint 5.21 Ultimate\\tool\\Method.mth",
                "如何找到 Method.mth",
                "二、已加载精雕模板清单（点选设为当前）",
                "点选列表项即可切换当前默认精雕模板并即时生效；支持手动指定或自动回落 VirtualStore。",
                out _jdMethodSummaryLabel,
                out _jdMethodPathBox,
                out _jdMethodListBox);
            _jdMethodListBox.SelectedIndexChanged += delegate
            {
                if (_jdMethodListBox.SelectedItem != null)
                {
                    _jdSelectedMethod = Convert.ToString(_jdMethodListBox.SelectedItem);
                    _workingSettings["jdpaint_selected_method"] = _jdSelectedMethod;
                    MarkDirty();
                }
            };
        }

        private void ChooseJdpaintMethodLibrary()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择精雕模板库文件 Method.mth";
                ofd.Filter = "精雕模板库 (*.mth)|*.mth|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _jdMethodPathBox.Text = ofd.FileName;
                    _workingSettings["jdpaint_method_library_path"] = ofd.FileName;
                    MarkDirty();
                    EventHandler h = JdpaintChooseMethodRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }

        private void SyncPageJdpaintMethod()
        {
            _jdMethodPathBox.Text = GetStr("jdpaint_method_library_path", "");
            _jdSelectedMethod = GetStr("jdpaint_selected_method", "");
        }

        private void CollectPageJdpaintMethod(Dictionary<string, object> dst)
        {
            dst["jdpaint_method_library_path"] = _jdMethodPathBox.Text.Trim();
            dst["jdpaint_selected_method"] = _jdSelectedMethod;
        }
    }
}
