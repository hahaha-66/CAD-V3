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
        private CheckBox _jdClickEnabledCheck;
        private ComboBox _jdTriggerKeyCombo;
        private Button _jdCaptureKeyBtn;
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
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "3.1 设起点并生成刀路（精雕）",
                "配置精雕 5.21 同色刀路的触发键 + 左键设起点出刀路参数与执行程序路径。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、触发键 + 左键：设起点并生成刀路", 4, 66, w, 134);
            _jdClickEnabledCheck = AddCheckBox(
                g1, "开启“触发键 + 左键”设起点并生成刀路（默认开启）",
                GetBool("jdpaint_click_enabled", true),
                14, 38, Math.Max(300, w - 28), 24);

            AddLabel(g1, "触发键", 14, 70, 80, 24, null);
            _jdTriggerKeyCombo = AddCombo(
                g1, JDPAINT_TRIGGER_KEYS,
                GetStr("jdpaint_trigger_key", "Alt"),
                98, 70, 120, true);
            int jdCapW = MeasurePresetButtonWidth("按任意键录入", 114);
            _jdCaptureKeyBtn = AddPresetButton(g1, "按任意键录入", 226, 70, jdCapW, 25, delegate
            {
                _capturingJdKey = !_capturingJdKey;
                _jdCaptureKeyBtn.Text = _capturingJdKey ? "请按下键..." : "按任意键录入";
                if (_capturingJdKey) _jdTriggerKeyCombo.Focus();
            });
            _jdTriggerKeyCombo.KeyDown += OnJdTriggerKeyCapture;
            string hkHintText = "（配合鼠标左键点边线/节点）";
            Font hkHintFont = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            int hkHintX = L(_jdCaptureKeyBtn.Right) + 8;
            int hkHintAvail = w - hkHintX - 14;
            int hkHintNeed = (int)Math.Ceiling(TextRenderer.MeasureText(hkHintText, hkHintFont).Width / _dpiScale) + 6;
            int statusY = 102;
            if (hkHintAvail >= hkHintNeed)
            {
                AddLabel(g1, hkHintText, hkHintX, 70, hkHintAvail, 24, "muted");
            }
            else if (hkHintAvail >= 110)
            {
                int hw = hkHintAvail;
                int hh = (int)Math.Ceiling(TextRenderer.MeasureText(
                    hkHintText, hkHintFont, new Size(S(hw), int.MaxValue), TextFormatFlags.WordBreak).Height / _dpiScale) + 4;
                int hFinal = Math.Max(24, hh);
                AddLabel(g1, hkHintText, hkHintX, 70, hw, hFinal, "muted");
                statusY = Math.Max(102, 70 + hFinal + 6);
            }
            else
            {
                int hw = Math.Max(180, w - 28);
                int hh = (int)Math.Ceiling(TextRenderer.MeasureText(
                    hkHintText, hkHintFont, new Size(S(hw), int.MaxValue), TextFormatFlags.WordBreak).Height / _dpiScale) + 4;
                int hFinal = Math.Max(22, hh);
                AddLabel(g1, hkHintText, 14, 100, hw, hFinal, "muted");
                statusY = 100 + hFinal + 6;
            }
            int g1H = Math.Max(134, statusY + 30);
            g1.Height = S(g1H);

            _jdHotkeyStatusLabel = AddLabel(
                g1, "当前配置：按住 " + GetStr("jdpaint_trigger_key", "Alt") + " + 左键设起点并串联单刀路。",
                14, statusY, Math.Max(240, w - 28), 22, "muted");
            _jdTriggerKeyCombo.SelectedIndexChanged += delegate
            {
                _jdHotkeyStatusLabel.Text = "当前配置：按住 " + _jdTriggerKeyCombo.Text + " + 左键设起点并串联单刀路。";
            };

            int g2Top = 66 + g1H + 10;
            Panel g2 = CreateGroupPanel(host, "二、精雕程序路径（可选）", 4, g2Top, w, 92);
            AddLabel(g2, "程序路径", 14, 42, 80, 24, null);
            _jdExePathBox = AddTextBox(g2, GetStr("jdpaint_exe_path", ""), 98, 42, Math.Max(200, w - 210));
            AddPresetButton(g2, "浏览…", Math.Max(310, w - 104), 42, 84, 24, delegate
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

            CreateNoteBanner(
                host,
                "在精雕绘图区按住触发键（默认 Alt）+ 左键点图形边线或节点，即可设起点并生成单刀路；请确认精雕模板起刀点设为“轮廓起点”。",
                true, g2Top + 92 + 12, 52);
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

        // ==================== Page 10: 3.2 真实刀具库 ====================
        private void BuildPageJdpaintLibrary(Panel host)
        {
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "3.2 真实刀具库（ToolLib.tst）",
                "精雕刀具库文件 ToolLib.tst 保存真实刀具分类与规格；自动优先使用手动指定路径及最新的 VirtualStore 副本。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、当前刀具库状态与路径", 4, 66, w, 128);
            _jdToolSummaryLabel = AddLabel(
                g1, "等待检测或手动指定 ToolLib.tst",
                14, 38, Math.Max(300, w - 28), 22, "title");
            AddLabel(g1, "文件路径", 14, 66, 72, 24, null);
            _jdToolPathBox = AddTextBox(g1, GetStr("jdpaint_tool_library_path", ""), 90, 66, Math.Max(220, w - 110));

            int b1w = MeasurePresetButtonWidth("重新检测刀具库", 128);
            int b2w = MeasurePresetButtonWidth("手动选择 ToolLib.tst", 158);
            int b3w = MeasurePresetButtonWidth("如何找到刀具库？", 128);
            int maxRight = w - 14;
            int btnH = 25;
            int b1x = 14;
            int b1y = 96;
            int b2x = b1x + b1w + 8;
            int b2y = b1y;
            if (b2x + b2w > maxRight)
            {
                b2x = 14;
                b2y += btnH + 6;
            }
            int b3x = b2x + b2w + 8;
            int b3y = b2y;
            if (b3x + b3w > maxRight)
            {
                b3x = 14;
                b3y += btnH + 6;
            }
            int g1H = Math.Max(128, b3y + btnH + 10);
            g1.Height = S(g1H);

            AddPresetButton(g1, "重新检测刀具库", b1x, b1y, b1w, btnH, delegate
            {
                EventHandler h = JdpaintRedetectLibraryRequested;
                if (h != null) h(this, EventArgs.Empty);
            });
            AddPresetButton(g1, "手动选择 ToolLib.tst", b2x, b2y, b2w, btnH, delegate
            {
                ChooseJdpaintToolLibrary();
            });
            AddPresetButton(g1, "如何找到刀具库？", b3x, b3y, b3w, btnH, delegate
            {
                MessageBox.Show(
                    this,
                    "常见位置：JDPaint 5.21 Ultimate\\tool\\ToolLib.tst\n" +
                    "若系统开启了 UAC 文件虚拟化，最新文件通常在：\n" +
                    "%LOCALAPPDATA%\\VirtualStore\\Program Files (x86)\\JDPaint 5.21 Ultimate\\tool\\ToolLib.tst",
                    "如何找到 ToolLib.tst",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            });

            int g2Top = 66 + g1H + 10;
            Panel g2 = CreateGroupPanel(host, "二、已加载刀具清单", 4, g2Top, w, 198);
            _jdToolListBox = new ListBox();
            _jdToolListBox.SetBounds(S(14), S(38), Math.Max(S(320), S(w - 28)), S(148));
            _jdToolListBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _jdToolListBox.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            g2.Controls.Add(_jdToolListBox);

            CreateNoteBanner(
                host,
                "未加载时点击“手动选择 ToolLib.tst”，选择成功后会自动记住路径。",
                false, g2Top + 198 + 10, 42);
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
            int w = GetPageContentWidth(host);
            CreatePageHeader(
                host,
                "3.3 精雕模板库（Method.mth）",
                "精雕原生模板文件 Method.mth 保存路径工艺模板；自动解析进刀、转速、深度等参数，点选列表设为当前模板。",
                4);

            Panel g1 = CreateGroupPanel(host, "一、当前模板库状态与路径", 4, 66, w, 128);
            _jdMethodSummaryLabel = AddLabel(
                g1, "等待检测或手动指定 Method.mth",
                14, 38, Math.Max(300, w - 28), 22, "title");
            AddLabel(g1, "文件路径", 14, 66, 72, 24, null);
            _jdMethodPathBox = AddTextBox(g1, GetStr("jdpaint_method_library_path", ""), 90, 66, Math.Max(220, w - 110));

            int b1w = MeasurePresetButtonWidth("重新检测模板库", 128);
            int b2w = MeasurePresetButtonWidth("手动选择 Method.mth", 160);
            int b3w = MeasurePresetButtonWidth("如何找到模板文件？", 134);
            int maxRight = w - 14;
            int btnH = 25;
            int b1x = 14;
            int b1y = 96;
            int b2x = b1x + b1w + 8;
            int b2y = b1y;
            if (b2x + b2w > maxRight)
            {
                b2x = 14;
                b2y += btnH + 6;
            }
            int b3x = b2x + b2w + 8;
            int b3y = b2y;
            if (b3x + b3w > maxRight)
            {
                b3x = 14;
                b3y += btnH + 6;
            }
            int g1H = Math.Max(128, b3y + btnH + 10);
            g1.Height = S(g1H);

            AddPresetButton(g1, "重新检测模板库", b1x, b1y, b1w, btnH, delegate
            {
                EventHandler h = JdpaintRedetectMethodRequested;
                if (h != null) h(this, EventArgs.Empty);
            });
            AddPresetButton(g1, "手动选择 Method.mth", b2x, b2y, b2w, btnH, delegate
            {
                ChooseJdpaintMethodLibrary();
            });
            AddPresetButton(g1, "如何找到模板文件？", b3x, b3y, b3w, btnH, delegate
            {
                MessageBox.Show(
                    this,
                    "常见位置：JDPaint 5.21 Ultimate\\tool\\Method.mth\n" +
                    "若系统开启了 UAC 文件虚拟化，最新文件通常在：\n" +
                    "%LOCALAPPDATA%\\VirtualStore\\Program Files (x86)\\JDPaint 5.21 Ultimate\\tool\\Method.mth",
                    "如何找到 Method.mth",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            });

            int g2Top = 66 + g1H + 10;
            Panel g2 = CreateGroupPanel(host, "二、已加载精雕模板清单（点选设为当前）", 4, g2Top, w, 198);
            _jdMethodListBox = new ListBox();
            _jdMethodListBox.SetBounds(S(14), S(38), Math.Max(S(320), S(w - 28)), S(148));
            _jdMethodListBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _jdMethodListBox.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            _jdMethodListBox.SelectedIndexChanged += delegate
            {
                if (_jdMethodListBox.SelectedItem != null)
                {
                    _jdSelectedMethod = Convert.ToString(_jdMethodListBox.SelectedItem);
                    _workingSettings["jdpaint_selected_method"] = _jdSelectedMethod;
                    MarkDirty();
                }
            };
            g2.Controls.Add(_jdMethodListBox);

            CreateNoteBanner(
                host,
                "点选列表项即可切换当前默认精雕模板并即时生效；支持手动指定或自动回落 VirtualStore。",
                false, g2Top + 198 + 10, 42);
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
