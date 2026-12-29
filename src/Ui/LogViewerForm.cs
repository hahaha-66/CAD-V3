using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    /// <summary>
    /// Standalone run-log viewer window (non-blocking thread-safe append, level filter,
    /// in-log search, exception navigation, zoom 8-16pt, copy, two-step clear, export).
    /// Mirrored 1:1 from V2 src/gui_log_window.py.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class LogViewerForm : Form
    {
        public const int LOG_FONT_MIN = 8;
        public const int LOG_FONT_MAX = 16;
        public const int LOG_FONT_DEFAULT = 11;

        private const string LEVEL_ALL = "all";
        private const string LEVEL_NORMAL = "normal";
        private const string LEVEL_WARNING = "warning";
        private const string LEVEL_DANGER = "danger";

        private readonly object _queueLock = new object();
        private readonly Queue<string> _pendingLines = new Queue<string>();
        private readonly List<string> _history = new List<string>();
        private readonly List<int> _searchHits = new List<int>();
        private readonly Timer _flushTimer;
        private readonly Timer _clearConfirmTimer;

        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private readonly float _dpiScale;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private string _activeLevel = LEVEL_ALL;
        private int _logFontPt = LOG_FONT_DEFAULT;
        private int _searchHitIndex = -1;
        private bool _clearArmed = false;
        private bool _allowClose = false;

        private Panel _cardContainer;
        private Panel _headBar;
        private Label _headTitle;
        private Label _headHint;
        private Panel _headDivider;
        private Panel _toolBar;
        private Panel _topToolRow;
        private Panel _searchRow;
        private Dictionary<string, Button> _levelButtons;
        private Button _zoomOutBtn;
        private Label _zoomLbl;
        private Button _zoomInBtn;
        private Button _copyLastBtn;
        private Button _copyAllBtn;
        private Button _exportBtn;
        private Button _clearBtn;
        private Button _closeBtn;
        private Label _searchLbl;
        private TextBox _searchBox;
        private Label _searchCountLbl;
        private Button _clearSearchBtn;
        private Button _prevErrBtn;
        private Button _nextErrBtn;
        private RichTextBox _logBox;
        private Panel _detailPanel;
        private Label _detailTitle;
        private Label _detailText;
        private Panel _statusBar;
        private Label _statusLeft;
        private Label _statusRight;

        public event EventHandler ExportRequested;

        public LogViewerForm(string productTitle)
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _levelButtons = new Dictionary<string, Button>(StringComparer.Ordinal);

            Text = string.IsNullOrEmpty(productTitle) ? "运行日志" : ("运行日志 — " + productTitle);
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            ShowInTaskbar = true;
            Win32WindowHelper.FitToWorkArea(this, null, 860, 540, 740, 440);
            Win32WindowHelper.EnableDoubleBuffer(this);

            _flushTimer = new Timer();
            _flushTimer.Interval = 80;
            _flushTimer.Tick += OnFlushTimerTick;

            _clearConfirmTimer = new Timer();
            _clearConfirmTimer.Interval = 3000;
            _clearConfirmTimer.Tick += OnClearConfirmTimeout;

            BuildLayout();
            ApplyTheme(_pal);
            AppendHintLine("就绪。任务可独立运行；只新增副本，不自动保存图纸。");

            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public int LineCount
        {
            get { return _history.Count; }
        }

        public string[] GetHistorySnapshot()
        {
            return _history.ToArray();
        }

        public string ActiveLevelFilter
        {
            get { return _activeLevel; }
        }

        public void AllowRealClose()
        {
            _allowClose = true;
        }

        /// <summary>
        /// Thread-safe non-blocking append of a single log line.
        /// </summary>
        public void AppendLine(string line)
        {
            lock (_queueLock)
            {
                _pendingLines.Enqueue(line ?? "");
            }
            EnsureFlushTimerRunning();
        }

        /// <summary>
        /// Thread-safe non-blocking append of multiple log lines.
        /// </summary>
        public void AppendLines(IEnumerable<string> lines)
        {
            if (lines == null) return;
            lock (_queueLock)
            {
                foreach (string ln in lines)
                {
                    _pendingLines.Enqueue(ln ?? "");
                }
            }
            EnsureFlushTimerRunning();
        }

        private void EnsureFlushTimerRunning()
        {
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                if (!_flushTimer.Enabled)
                {
                    _flushTimer.Start();
                }
            });
        }

        public void FlushPendingNow()
        {
            List<string> batch = null;
            lock (_queueLock)
            {
                if (_pendingLines.Count > 0)
                {
                    batch = new List<string>(_pendingLines.Count);
                    while (_pendingLines.Count > 0)
                    {
                        batch.Add(_pendingLines.Dequeue());
                    }
                }
            }
            if (batch == null || batch.Count == 0)
            {
                if (_flushTimer.Enabled) _flushTimer.Stop();
                return;
            }

            _history.AddRange(batch);
            if (_history.Count > ThemePalette.MAX_LOG_LINES)
            {
                int removeCount = _history.Count - ThemePalette.MAX_LOG_LINES;
                _history.RemoveRange(0, removeCount);
                RerenderAll();
                return;
            }

            bool filtering = (_activeLevel != LEVEL_ALL);
            for (int i = 0; i < batch.Count; i++)
            {
                string line = batch[i];
                if (filtering && !LineMatchesLevel(line, _activeLevel))
                {
                    continue;
                }
                InsertColoredLine(line);
            }
            if (_logBox.Visible)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
            UpdateCountLabel();
        }

        public void ClearLog()
        {
            lock (_queueLock)
            {
                _pendingLines.Clear();
            }
            _history.Clear();
            _searchHits.Clear();
            _searchHitIndex = -1;
            _logBox.Clear();
            AppendHintLine("日志已清空。");
            UpdateCountLabel();
        }

        public void SetLevelFilter(string level)
        {
            string norm = LEVEL_ALL;
            if (level == LEVEL_NORMAL || level == LEVEL_WARNING || level == LEVEL_DANGER)
            {
                norm = level;
            }
            if (_activeLevel != norm)
            {
                _activeLevel = norm;
                SyncLevelButtons();
                RerenderAll();
            }
        }

        public string GetLastTaskLog()
        {
            int startIdx = 0;
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                if (_history[i].StartsWith("===== ["))
                {
                    startIdx = i;
                    break;
                }
            }
            StringBuilder sb = new StringBuilder();
            for (int i = startIdx; i < _history.Count; i++)
            {
                sb.AppendLine(_history[i]);
            }
            return sb.ToString();
        }

        public void ShowAndFocus(Form owner, bool jumpToLastError)
        {
            FlushPendingNow();
            Win32WindowHelper.PresentSmooth(this, owner, !Visible, _pal.IsDark);
            if (jumpToLastError)
            {
                GotoLastDanger();
            }
            else if (_logBox.TextLength > 0)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }

        private void BuildLayout()
        {
            Padding = new Padding(S(10));

            _cardContainer = new Panel();
            _cardContainer.Dock = DockStyle.Fill;
            _cardContainer.Padding = new Padding(1);
            Win32WindowHelper.EnableDoubleBuffer(_cardContainer);

            // Header bar
            _headBar = new Panel();
            _headBar.Dock = DockStyle.Top;
            _headBar.Height = S(36);
            _headBar.Padding = new Padding(S(12), 0, S(12), 0);

            _headTitle = new Label();
            _headTitle.Dock = DockStyle.Left;
            _headTitle.Width = S(260);
            _headTitle.Text = "运行日志（轮廓切割 / 精雕通用）";
            _headTitle.TextAlign = ContentAlignment.MiddleLeft;

            _headHint = new Label();
            _headHint.Dock = DockStyle.Fill;
            _headHint.Text = "实时追加 · 复制与导出保留完整原文";
            _headHint.TextAlign = ContentAlignment.MiddleRight;

            _headBar.Controls.Add(_headHint);
            _headBar.Controls.Add(_headTitle);

            _headDivider = new Panel();
            _headDivider.Dock = DockStyle.Top;
            _headDivider.Height = 1;

            // Toolbar
            _toolBar = new Panel();
            _toolBar.Dock = DockStyle.Top;
            _toolBar.Height = S(68);
            _toolBar.Padding = new Padding(S(10), S(6), S(10), S(4));

            _topToolRow = new Panel();
            _topToolRow.Dock = DockStyle.Top;
            _topToolRow.Height = S(28);

            string[] levels = new string[] { LEVEL_ALL, LEVEL_NORMAL, LEVEL_WARNING, LEVEL_DANGER };
            string[] levelNames = new string[] { "全部", "正常", "警告", "异常" };
            int lx = 0;
            for (int i = 0; i < levels.Length; i++)
            {
                string lk = levels[i];
                Button lb = MakeFlatButton(levelNames[i], 48, 25);
                lb.Location = new Point(S(lx), S(1));
                lb.Click += delegate { SetLevelFilter(lk); };
                _levelButtons[lk] = lb;
                _topToolRow.Controls.Add(lb);
                lx += 52;
            }

            // Right-side toolbar actions using FlowLayoutPanel (RightToLeft)
            FlowLayoutPanel rightActions = new FlowLayoutPanel();
            rightActions.Dock = DockStyle.Right;
            rightActions.AutoSize = true;
            rightActions.FlowDirection = FlowDirection.RightToLeft;
            rightActions.WrapContents = false;
            rightActions.Margin = new Padding(0);
            rightActions.Padding = new Padding(0);

            _closeBtn = MakeFlatButton("关闭", 52, 25);
            _closeBtn.Click += delegate { Hide(); };
            _clearBtn = MakeFlatButton("清空日志", 74, 25);
            _clearBtn.Click += OnClearButtonClick;
            _exportBtn = MakeFlatButton("导出日志", 74, 25);
            _exportBtn.Click += OnExportClick;
            _copyAllBtn = MakeFlatButton("复制全部", 70, 25);
            _copyAllBtn.Click += OnCopyAllClick;
            _copyLastBtn = MakeFlatButton("复制本次", 70, 25);
            _copyLastBtn.Click += OnCopyLastClick;
            _zoomInBtn = MakeFlatButton("A+", 34, 25);
            _zoomInBtn.Click += delegate { SetLogFontSize(_logFontPt + 1); };
            _zoomLbl = new Label();
            _zoomLbl.Width = S(34);
            _zoomLbl.Height = S(25);
            _zoomLbl.TextAlign = ContentAlignment.MiddleCenter;
            _zoomLbl.Text = _logFontPt + "号";
            _zoomOutBtn = MakeFlatButton("A-", 34, 25);
            _zoomOutBtn.Click += delegate { SetLogFontSize(_logFontPt - 1); };

            rightActions.Controls.Add(_closeBtn);
            rightActions.Controls.Add(_clearBtn);
            rightActions.Controls.Add(_exportBtn);
            rightActions.Controls.Add(_copyAllBtn);
            rightActions.Controls.Add(_copyLastBtn);
            rightActions.Controls.Add(_zoomInBtn);
            rightActions.Controls.Add(_zoomLbl);
            rightActions.Controls.Add(_zoomOutBtn);
            _topToolRow.Controls.Add(rightActions);

            // Search row
            _searchRow = new Panel();
            _searchRow.Dock = DockStyle.Bottom;
            _searchRow.Height = S(28);

            _searchLbl = new Label();
            _searchLbl.Dock = DockStyle.Left;
            _searchLbl.Width = S(44);
            _searchLbl.Text = "搜索：";
            _searchLbl.TextAlign = ContentAlignment.MiddleLeft;

            _searchBox = new TextBox();
            _searchBox.Dock = DockStyle.Fill;
            _searchBox.BorderStyle = BorderStyle.FixedSingle;
            _searchBox.TextChanged += delegate { RunSearch(); };
            _searchBox.KeyDown += OnSearchKeyDown;

            Panel searchRight = new Panel();
            searchRight.Dock = DockStyle.Right;
            searchRight.Width = S(280);

            _searchCountLbl = new Label();
            _searchCountLbl.Location = new Point(S(4), S(2));
            _searchCountLbl.Size = new Size(S(92), S(22));
            _searchCountLbl.TextAlign = ContentAlignment.MiddleLeft;
            _searchCountLbl.Text = "共 0 条";

            _clearSearchBtn = MakeFlatButton("清空", 46, 23);
            _clearSearchBtn.Location = new Point(S(98), S(1));
            _clearSearchBtn.Click += delegate
            {
                _searchBox.Text = "";
                _searchBox.Focus();
            };

            _prevErrBtn = MakeFlatButton("上一异常", 66, 23);
            _prevErrBtn.Location = new Point(S(148), S(1));
            _prevErrBtn.Click += delegate { GotoDanger(-1); };

            _nextErrBtn = MakeFlatButton("下一异常", 66, 23);
            _nextErrBtn.Location = new Point(S(216), S(1));
            _nextErrBtn.Click += delegate { GotoDanger(1); };

            searchRight.Controls.Add(_searchCountLbl);
            searchRight.Controls.Add(_clearSearchBtn);
            searchRight.Controls.Add(_prevErrBtn);
            searchRight.Controls.Add(_nextErrBtn);

            _searchRow.Controls.Add(_searchBox);
            _searchRow.Controls.Add(_searchLbl);
            _searchRow.Controls.Add(searchRight);

            _toolBar.Controls.Add(_searchRow);
            _toolBar.Controls.Add(_topToolRow);

            // Status bar (bottom)
            _statusBar = new Panel();
            _statusBar.Dock = DockStyle.Bottom;
            _statusBar.Height = S(26);
            _statusBar.Padding = new Padding(S(12), 0, S(12), 0);

            _statusLeft = new Label();
            _statusLeft.Dock = DockStyle.Left;
            _statusLeft.Width = S(340);
            _statusLeft.Text = "按天轮转 · 独立窗口 · 任务首页不嵌入日志";
            _statusLeft.TextAlign = ContentAlignment.MiddleLeft;

            _statusRight = new Label();
            _statusRight.Dock = DockStyle.Fill;
            _statusRight.Text = "不写图纸 · 可复制导出";
            _statusRight.TextAlign = ContentAlignment.MiddleRight;

            _statusBar.Controls.Add(_statusRight);
            _statusBar.Controls.Add(_statusLeft);

            // Selected record detail strip
            _detailPanel = new Panel();
            _detailPanel.Dock = DockStyle.Bottom;
            _detailPanel.Height = S(40);
            _detailPanel.Padding = new Padding(S(12), S(4), S(12), S(4));

            _detailTitle = new Label();
            _detailTitle.Dock = DockStyle.Left;
            _detailTitle.Width = S(68);
            _detailTitle.Text = "选中记录";
            _detailTitle.TextAlign = ContentAlignment.MiddleLeft;

            _detailText = new Label();
            _detailText.Dock = DockStyle.Fill;
            _detailText.Text = "选择一条日志查看完整内容；日志保持原样，不解析、不改写。";
            _detailText.TextAlign = ContentAlignment.MiddleLeft;
            _detailText.AutoEllipsis = true;

            _detailPanel.Controls.Add(_detailText);
            _detailPanel.Controls.Add(_detailTitle);

            // Main log box
            Panel logHolder = new Panel();
            logHolder.Dock = DockStyle.Fill;
            logHolder.Padding = new Padding(S(10), S(4), S(10), S(6));

            _logBox = new RichTextBox();
            _logBox.Dock = DockStyle.Fill;
            _logBox.ReadOnly = true;
            _logBox.BorderStyle = BorderStyle.FixedSingle;
            _logBox.WordWrap = true;
            _logBox.HideSelection = false;
            _logBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            _logBox.SelectionChanged += delegate { SyncDetailStrip(); };
            logHolder.Controls.Add(_logBox);

            // Dock order: Fill first, then Bottom/Top
            _cardContainer.Controls.Add(logHolder);
            _cardContainer.Controls.Add(_detailPanel);
            _cardContainer.Controls.Add(_statusBar);
            _cardContainer.Controls.Add(_toolBar);
            _cardContainer.Controls.Add(_headDivider);
            _cardContainer.Controls.Add(_headBar);

            Controls.Add(_cardContainer);
        }

        private Button MakeFlatButton(string text, int width, int height)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Size = new Size(S(width), S(height));
            btn.Margin = new Padding(S(4), S(1), 0, S(1));
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        public static string ClassifyLogTag(string line)
        {
            string text = line ?? "";
            if (text.StartsWith("===== ["))
            {
                if (text.Contains("返回码 0") || text.Contains("成功")) return "success";
                if (text.Contains("返回码 2") || text.Contains("停止")) return "danger";
                if (text.Contains("返回码 1") || text.Contains("返回码 3") || text.Contains("取消")) return "warning";
                return "header";
            }
            string upper = text.ToUpperInvariant();
            if (text.Contains("!!") || text.Contains("Traceback") || text.Contains("Error:") ||
                upper.Contains("[ERROR]") || upper.Contains("[ERR]") ||
                text.Contains("失败") || text.Contains("错误"))
            {
                return "danger";
            }
            if (text.Contains("跳过") || text.Contains("警告") || text.Contains("取消") ||
                upper.Contains("[WARN]") || upper.Contains("[WARNING]") ||
                upper.Contains("WARN:") || upper.Contains("WARNING:"))
            {
                return "warning";
            }
            if (text.Contains("完成") || text.Contains("成功") || text.Contains("已保存"))
            {
                return "success";
            }
            return "normal";
        }

        private static bool LineMatchesLevel(string line, string level)
        {
            if (level == LEVEL_ALL) return true;
            string tag = ClassifyLogTag(line);
            if (level == LEVEL_DANGER) return tag == "danger";
            if (level == LEVEL_WARNING) return tag == "warning";
            if (level == LEVEL_NORMAL) return tag != "danger" && tag != "warning";
            return true;
        }

        private Color ColorForTag(string tag)
        {
            if (tag == "danger") return _pal.Danger;
            if (tag == "warning") return _pal.Warning;
            if (tag == "success") return _pal.Success;
            if (tag == "header") return _pal.Accent;
            if (tag == "hint") return _pal.Hint;
            return _pal.LogFg;
        }

        private void AppendHintLine(string text)
        {
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.SelectionColor = _pal.Hint;
            _logBox.AppendText(text + Environment.NewLine);
            _logBox.SelectionColor = _pal.LogFg;
        }

        private void InsertColoredLine(string line)
        {
            string tag = ClassifyLogTag(line);
            Color fg = ColorForTag(tag);
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.SelectionColor = fg;
            _logBox.AppendText(line + Environment.NewLine);
            _logBox.SelectionColor = _pal.LogFg;
        }

        private void RerenderAll()
        {
            using (Win32WindowHelper.FreezeRedraw(_logBox))
            {
                _logBox.Clear();
                int shown = 0;
                for (int i = 0; i < _history.Count; i++)
                {
                    string ln = _history[i];
                    if (LineMatchesLevel(ln, _activeLevel))
                    {
                        InsertColoredLine(ln);
                        shown++;
                    }
                }
                if (shown == 0)
                {
                    string emptyHint = _activeLevel == LEVEL_ALL
                        ? "就绪。任务可独立运行；只新增副本，不自动保存图纸。"
                        : "当前筛选级别下没有匹配日志。";
                    AppendHintLine(emptyHint);
                }
            }
            RunSearch();
            if (_logBox.TextLength > 0)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }

        private void RunSearch()
        {
            _searchHits.Clear();
            _searchHitIndex = -1;
            string query = (_searchBox.Text ?? "").Trim();
            if (query.Length == 0)
            {
                UpdateCountLabel();
                return;
            }
            string full = _logBox.Text;
            int idx = 0;
            while (idx < full.Length && _searchHits.Count < 2000)
            {
                int found = full.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                _searchHits.Add(found);
                idx = found + query.Length;
            }
            UpdateCountLabel();
        }

        private void GotoNextSearchHit()
        {
            string query = (_searchBox.Text ?? "").Trim();
            if (query.Length == 0) return;
            if (_searchHits.Count == 0) RunSearch();
            if (_searchHits.Count == 0) return;
            _searchHitIndex = (_searchHitIndex + 1) % _searchHits.Count;
            int pos = _searchHits[_searchHitIndex];
            _logBox.Select(pos, query.Length);
            _logBox.ScrollToCaret();
            UpdateCountLabel();
        }

        private void GotoDanger(int direction)
        {
            string[] lines = _logBox.Lines;
            if (lines.Length == 0) return;
            int curLine = _logBox.GetLineFromCharIndex(_logBox.SelectionStart);
            int targetLine = -1;

            if (direction >= 0)
            {
                for (int i = curLine + 1; i < lines.Length; i++)
                {
                    if (ClassifyLogTag(lines[i]) == "danger") { targetLine = i; break; }
                }
                if (targetLine < 0)
                {
                    for (int i = 0; i <= curLine && i < lines.Length; i++)
                    {
                        if (ClassifyLogTag(lines[i]) == "danger") { targetLine = i; break; }
                    }
                }
            }
            else
            {
                for (int i = curLine - 1; i >= 0; i--)
                {
                    if (ClassifyLogTag(lines[i]) == "danger") { targetLine = i; break; }
                }
                if (targetLine < 0)
                {
                    for (int i = lines.Length - 1; i >= curLine && i >= 0; i--)
                    {
                        if (ClassifyLogTag(lines[i]) == "danger") { targetLine = i; break; }
                    }
                }
            }
            if (targetLine >= 0)
            {
                int start = _logBox.GetFirstCharIndexFromLine(targetLine);
                if (start >= 0)
                {
                    _logBox.Select(start, lines[targetLine].Length);
                    _logBox.ScrollToCaret();
                    _logBox.Focus();
                }
            }
        }

        private void GotoLastDanger()
        {
            string[] lines = _logBox.Lines;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                if (ClassifyLogTag(lines[i]) == "danger")
                {
                    int start = _logBox.GetFirstCharIndexFromLine(i);
                    if (start >= 0)
                    {
                        _logBox.Select(start, lines[i].Length);
                        _logBox.ScrollToCaret();
                    }
                    return;
                }
            }
            if (_logBox.TextLength > 0)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }

        private void UpdateCountLabel()
        {
            string query = (_searchBox.Text ?? "").Trim();
            if (query.Length == 0)
            {
                int total = 0;
                for (int i = 0; i < _history.Count; i++)
                {
                    if (LineMatchesLevel(_history[i], _activeLevel)) total++;
                }
                _searchCountLbl.Text = "共 " + total + " 条";
                _searchCountLbl.ForeColor = _pal.Muted;
                return;
            }
            if (_searchHits.Count == 0)
            {
                _searchCountLbl.Text = "0 处命中";
                _searchCountLbl.ForeColor = _pal.Warning;
            }
            else if (_searchHitIndex >= 0 && _searchHitIndex < _searchHits.Count)
            {
                _searchCountLbl.Text = (_searchHitIndex + 1) + "/" + _searchHits.Count + " 处命中";
                _searchCountLbl.ForeColor = _pal.Accent;
            }
            else
            {
                _searchCountLbl.Text = _searchHits.Count + " 处命中";
                _searchCountLbl.ForeColor = _pal.Muted;
            }
        }

        private void SyncDetailStrip()
        {
            string sel = (_logBox.SelectedText ?? "").Trim();
            if (sel.Length == 0)
            {
                _detailText.Text = "选择一条日志查看完整内容；日志保持原样，不解析、不改写。";
                return;
            }
            string[] lines = sel.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 1)
            {
                _detailText.Text = lines[0];
            }
            else if (lines.Length > 1)
            {
                _detailText.Text = lines[0] + "  (+" + (lines.Length - 1) + " 行)";
            }
        }

        private void SetLogFontSize(int newPt)
        {
            int clamped = newPt;
            if (clamped < LOG_FONT_MIN) clamped = LOG_FONT_MIN;
            if (clamped > LOG_FONT_MAX) clamped = LOG_FONT_MAX;
            _logFontPt = clamped;
            // Shared cached font is owned by ThemePalette; never Dispose() it.
            _logBox.Font = ThemePalette.CreateSizedFont(_logFontPt, FontStyle.Regular);
            _zoomLbl.Text = _logFontPt + "号";
            _zoomOutBtn.Enabled = (_logFontPt > LOG_FONT_MIN);
            _zoomInBtn.Enabled = (_logFontPt < LOG_FONT_MAX);
        }

        private void OnFlushTimerTick(object sender, EventArgs e)
        {
            FlushPendingNow();
        }

        private void OnClearButtonClick(object sender, EventArgs e)
        {
            if (_clearArmed)
            {
                ResetClearConfirm();
                ClearLog();
                return;
            }
            _clearArmed = true;
            _clearBtn.Text = "确认清空?";
            _clearBtn.BackColor = _pal.DangerSoft;
            _clearBtn.ForeColor = _pal.Danger;
            _clearBtn.FlatAppearance.BorderColor = _pal.DangerBorder;
            _clearConfirmTimer.Stop();
            _clearConfirmTimer.Start();
        }

        private void OnClearConfirmTimeout(object sender, EventArgs e)
        {
            ResetClearConfirm();
        }

        private void ResetClearConfirm()
        {
            _clearConfirmTimer.Stop();
            _clearArmed = false;
            _clearBtn.Text = "清空日志";
            StyleNeutralButton(_clearBtn, _pal.Muted);
        }

        private void OnCopyAllClick(object sender, EventArgs e)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _history.Count; i++)
            {
                sb.AppendLine(_history[i]);
            }
            CopyTextSafe(sb.ToString(), "已复制全部日志");
        }

        private void OnCopyLastClick(object sender, EventArgs e)
        {
            CopyTextSafe(GetLastTaskLog(), "已复制最近一次任务日志");
        }

        private void CopyTextSafe(string text, string okHint)
        {
            if (string.IsNullOrEmpty(text))
            {
                _statusLeft.Text = "当前没有可复制的日志";
                return;
            }
            try
            {
                Clipboard.SetText(text);
                _statusLeft.Text = okHint;
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                Trace.TraceWarning("LogViewerForm clipboard error: " + ex.Message);
                _statusLeft.Text = "剪贴板忙，请重试";
            }
        }

        private void OnExportClick(object sender, EventArgs e)
        {
            EventHandler handler = ExportRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出运行日志（纯文本，不含 DWG 图纸）";
                dlg.Filter = "日志文件 (*.log)|*.log|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dlg.DefaultExt = "log";
                dlg.FileName = "CAD插件_运行日志_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < _history.Count; i++)
                    {
                        sb.AppendLine(_history[i]);
                    }
                    File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                    _statusLeft.Text = "日志已导出：" + Path.GetFileName(dlg.FileName);
                }
                catch (IOException ex)
                {
                    Trace.TraceWarning("Log export failed: " + ex.Message);
                    MessageBox.Show(this, ChineseErrorFormatter.Format("导出失败：", ex), "导出日志", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch (UnauthorizedAccessException ex)
                {
                    Trace.TraceWarning("Log export access denied: " + ex.Message);
                    MessageBox.Show(this, ChineseErrorFormatter.Format("无写入权限：", ex), "导出日志", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                GotoNextSearchHit();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.F)
            {
                e.SuppressKeyPress = true;
                _searchBox.Focus();
                _searchBox.SelectAll();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                if (_searchBox.Text.Length > 0)
                {
                    _searchBox.Text = "";
                }
                else
                {
                    Hide();
                }
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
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
                    BackColor = _pal.Bg;
                    _cardContainer.BackColor = _pal.CardBorder;
                    _headBar.BackColor = _pal.HeadBg;
                    _headTitle.ForeColor = _pal.BrandBlue;
                    _headHint.ForeColor = _pal.Hint;
                    _headDivider.BackColor = _pal.Divider;

                    _toolBar.BackColor = _pal.CardBg;
                    _topToolRow.BackColor = _pal.CardBg;
                    _searchRow.BackColor = _pal.CardBg;
                    _searchLbl.ForeColor = _pal.Muted;
                    _searchBox.BackColor = _pal.InputBg;
                    _searchBox.ForeColor = _pal.InputFg;
                    _searchCountLbl.ForeColor = _pal.Muted;
                    _zoomLbl.ForeColor = _pal.Muted;

                    _logBox.BackColor = _pal.LogBg;
                    _logBox.ForeColor = _pal.LogFg;
                    _logBox.Parent.BackColor = _pal.CardBg;

                    _detailPanel.BackColor = _pal.CardBg;
                    _detailTitle.ForeColor = _pal.BrandBlue;
                    _detailText.ForeColor = _pal.Text;

                    _statusBar.BackColor = _pal.HeadBg;
                    _statusLeft.ForeColor = _pal.Muted;
                    _statusRight.ForeColor = _pal.BrandBlue;

                    StyleNeutralButton(_closeBtn, _pal.TextSecondary);
                    if (!_clearArmed) StyleNeutralButton(_clearBtn, _pal.Muted);
                    StyleNeutralButton(_copyAllBtn, _pal.Text);
                    StyleNeutralButton(_copyLastBtn, _pal.Text);
                    StyleNeutralButton(_zoomInBtn, _pal.TextSecondary);
                    StyleNeutralButton(_zoomOutBtn, _pal.TextSecondary);
                    StyleNeutralButton(_clearSearchBtn, _pal.TextSecondary);
                    StyleNeutralButton(_prevErrBtn, _pal.TextSecondary);
                    StyleNeutralButton(_nextErrBtn, _pal.TextSecondary);

                    _exportBtn.BackColor = _pal.BrandBlueSoft;
                    _exportBtn.ForeColor = _pal.BrandBlue;
                    _exportBtn.FlatAppearance.BorderColor = _pal.BrandBlueBorder;
                    _exportBtn.FlatAppearance.MouseOverBackColor = _pal.SurfaceHover;

                    SyncLevelButtons();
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

        private void StyleNeutralButton(Button btn, Color fg)
        {
            btn.BackColor = _pal.IsDark ? _pal.SurfaceAlt : _pal.CardBg;
            btn.ForeColor = fg;
            btn.FlatAppearance.BorderColor = _pal.BorderStrong;
            btn.FlatAppearance.MouseOverBackColor = _pal.SurfaceHover;
        }

        private void SyncLevelButtons()
        {
            foreach (KeyValuePair<string, Button> kv in _levelButtons)
            {
                bool active = (kv.Key == _activeLevel);
                Button btn = kv.Value;
                if (!active)
                {
                    StyleNeutralButton(btn, _pal.TextSecondary);
                }
                else if (kv.Key == LEVEL_DANGER)
                {
                    btn.BackColor = _pal.DangerSoft;
                    btn.ForeColor = _pal.Danger;
                    btn.FlatAppearance.BorderColor = _pal.DangerBorder;
                }
                else if (kv.Key == LEVEL_WARNING)
                {
                    btn.BackColor = _pal.WarningSoft;
                    btn.ForeColor = _pal.Warning;
                    btn.FlatAppearance.BorderColor = _pal.WarningBorder;
                }
                else if (kv.Key == LEVEL_NORMAL)
                {
                    btn.BackColor = _pal.SuccessSoft;
                    btn.ForeColor = _pal.Success;
                    btn.FlatAppearance.BorderColor = _pal.SuccessBorder;
                }
                else
                {
                    btn.BackColor = _pal.Accent;
                    btn.ForeColor = _pal.BadgeOnAccentFg;
                    btn.FlatAppearance.BorderColor = _pal.Accent;
                }
            }
        }

        public void RefreshFonts()
        {
            if (IsDisposed) return;
            _lastAppliedFontScale = ThemePalette.ActiveFontScale;
            _headTitle.Font = ThemePalette.CreateFont("section", 10.5f, FontStyle.Bold, null);
            _headHint.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _searchLbl.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
            _searchBox.Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
            _searchCountLbl.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _zoomLbl.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _detailTitle.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
            _detailText.Font = ThemePalette.CreateFont("body", 9.2f, FontStyle.Regular, null);
            _statusLeft.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            _statusRight.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);

            Font btnFont = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            Font boldBtnFont = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
            _closeBtn.Font = btnFont;
            _clearBtn.Font = btnFont;
            _copyAllBtn.Font = btnFont;
            _copyLastBtn.Font = btnFont;
            _exportBtn.Font = boldBtnFont;
            _zoomInBtn.Font = boldBtnFont;
            _zoomOutBtn.Font = boldBtnFont;
            _clearSearchBtn.Font = btnFont;
            _prevErrBtn.Font = btnFont;
            _nextErrBtn.Font = btnFont;
            foreach (KeyValuePair<string, Button> kv in _levelButtons)
            {
                kv.Value.Font = (kv.Key == _activeLevel) ? boldBtnFont : btnFont;
            }
            SetLogFontSize(_logFontPt);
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
                if (_flushTimer != null)
                {
                    _flushTimer.Stop();
                    _flushTimer.Tick -= OnFlushTimerTick;
                    _flushTimer.Dispose();
                }
                if (_clearConfirmTimer != null)
                {
                    _clearConfirmTimer.Stop();
                    _clearConfirmTimer.Tick -= OnClearConfirmTimeout;
                    _clearConfirmTimer.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
