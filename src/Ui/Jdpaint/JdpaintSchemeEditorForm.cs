using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    /// <summary>
    /// JDPaint 5.21 4-page scheme editor, parameter verification & template sync dialog.
    /// Mirrored 1:1 from V2 scheme_template_mixin.py and jdpaint_template_sync.py preview.
    /// Preserves SchemeStore (schemes.json + .bak atomic backup & corruption isolation).
    /// Guards wizard sync through PathTemplateWizardOps.WizardBridge (decoupled from concrete wizard implementation).
    /// Compatible with Windows XP (800x600 safe) and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintSchemeEditorForm : Form
    {
        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private bool _allowRealClose = false;
        private bool _suppressSchemeCombo = false;
        private bool _suppressToolCombo = false;
        private volatile bool _syncInProgress = false;

        private Panel _topBar;
        private Label _pickLbl;
        private Label _nameLbl;
        private ModernComboBox _schemeCombo;
        private ModernTextBoxHost _schemeNameHost;
        private TextBox _schemeNameBox;
        private RoundedButton _newBtn;
        private RoundedButton _saveBtn;
        private RoundedButton _deleteBtn;
        private RoundedButton _defaultBtn;
        private RoundedButton _syncBtn;
        private SurfaceCard _statusBannerCard;
        private Label _statusBanner;
        private int _statusTone = 0; // 0=neutral, 1=success, 2=error
        private readonly List<SurfaceCard> _pageCards = new List<SurfaceCard>();

        private ModernTabControl _tabs;
        private TabPage _pageContour;
        private TabPage _pageTool;
        private TabPage _pageCutting;
        private TabPage _pagePath;
        private TabPage _pageVerify;

        // Page 1: Contour
        private SurfaceCard _contourCard;
        private ModernComboBox _radiusCompCombo;
        private TextBox _surfaceHeightBox;
        private TextBox _machiningDepthBox;
        private TextBox _sideAngleBox;
        private TextBox _allowanceBox;

        // Page 2: Tool
        private SurfaceCard _toolSelectCard;
        private SurfaceCard _toolStrategyCard;
        private ModernComboBox _toolGroupCombo;
        private ModernComboBox _toolNameCombo;
        private RoundedButton _applyToolDefaultsBtn;
        private Label _toolGeometryLabel;
        private ModernComboBox _approachMethodCombo;
        private TextBox _machiningPrecisionBox;
        private ModernComboBox _cuttingDirectionCombo;
        private ModernComboBox _machiningOrderCombo;

        // Page 3: Cutting
        private SurfaceCard _cuttingCard;
        private TextBox _spindleSpeedBox;
        private TextBox _feedSpeedBox;
        private TextBox _cutDepthBox;
        private TextBox _slotDepthBox;
        private TextBox _pathSpacingBox;
        private TextBox _rampingAngleBox;
        private ModernComboBox _rampingModeCombo;

        // Page 4: Path
        private SurfaceCard _pathCompCard;
        private SurfaceCard _pathApproachCard;
        private ModernComboBox _pathRadiusCompCombo;
        private ModernCheckBox _defineCompCheck;
        private TextBox _compValueBox;
        private ModernCheckBox _retainCurveHeightCheck;
        private ModernCheckBox _cutFromBottomCheck;
        private ModernComboBox _approachStyleCombo;
        private TextBox _approachLineLenBox;
        private TextBox _approachArcRadiusBox;
        private TextBox _approachArcAngleBox;
        private ModernComboBox _approachFailureCombo;
        private ModernComboBox _approachPositionCombo;

        // Page 5: Verify preview
        private Label _verifyTitleLabel;
        private Label _verifyNoteLabel;
        private SurfaceCard _verifyCard;
        private TextBox _verifyBox;

        private Panel _footerBar;
        private RoundedButton _closeBtn;

        public event EventHandler SchemesUpdated;

        public JdpaintSchemeEditorForm(JdpaintWorkspaceController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            _controller = controller;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _pal = ThemePalette.Current;

            Text = "精雕方案管理与 4 页参数核对";
            AppIconHelper.Apply(this);
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            KeyPreview = true;
            Win32WindowHelper.FitToWorkArea(this, null, 780, 560, 740, 500);
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildLayout();
            RefreshSchemeList("");
            LoadInitialFormScheme();
            RefreshVerifyPreview();
            ApplyTheme(_pal);

            _controller.SchemesChanged += OnControllerSchemesChanged;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public string CurrentSchemeName
        {
            get { return _schemeNameBox.Text.Trim(); }
        }

        public TabControl WizardTabs
        {
            get { return _tabs; }
        }

        public void AllowRealClose()
        {
            _allowRealClose = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.S))
            {
                OnSaveSchemeClicked(this, EventArgs.Empty);
                return true;
            }
            if (keyData == Keys.Escape)
            {
                if (HasDroppedDownCombo(this))
                {
                    return base.ProcessCmdKey(ref msg, keyData);
                }
                Close();
                return true;
            }
            if (_tabs != null && _tabs.TabPages.Count > 1)
            {
                if (keyData == (Keys.Control | Keys.Tab))
                {
                    _tabs.SelectedIndex = (_tabs.SelectedIndex + 1) % _tabs.TabPages.Count;
                    return true;
                }
                if (keyData == (Keys.Control | Keys.Shift | Keys.Tab))
                {
                    int count = _tabs.TabPages.Count;
                    _tabs.SelectedIndex = (_tabs.SelectedIndex - 1 + count) % count;
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static bool HasDroppedDownCombo(Control root)
        {
            if (root == null || root.IsDisposed) return false;
            ComboBox cb = root as ComboBox;
            if (cb != null && cb.DroppedDown) return true;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                if (HasDroppedDownCombo(root.Controls[i])) return true;
            }
            return false;
        }

        // ==================== Scheme Sync & Binding ====================
        public void RefreshSchemeList(string preferredName)
        {
            List<Scheme> list = _controller.Schemes;
            _suppressSchemeCombo = true;
            try
            {
                _schemeCombo.Items.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    _schemeCombo.Items.Add(list[i].Name);
                }
                string want = !string.IsNullOrEmpty(preferredName) ? preferredName : _controller.ActiveSchemeName;
                int idx = _schemeCombo.Items.IndexOf(want);
                if (idx < 0 && _schemeCombo.Items.Count > 0) idx = 0;
                if (idx >= 0) _schemeCombo.SelectedIndex = idx;
                _deleteBtn.Enabled = _schemeCombo.Items.Count > 0;
            }
            finally
            {
                _suppressSchemeCombo = false;
            }
            _statusBanner.Text = _controller.SchemeStatusText;
        }

        private void LoadInitialFormScheme()
        {
            Scheme active = _controller.FindScheme(_controller.ActiveSchemeName);
            if (active == null && _controller.Schemes.Count > 0)
            {
                active = _controller.Schemes[0];
            }
            if (active != null)
            {
                ApplySchemeToForm(active);
            }
            else
            {
                ApplySchemeToForm(JdpaintParameters.DefaultScheme("新模板"));
            }
        }

        public void ApplySchemeToForm(Scheme scheme)
        {
            if (scheme == null) return;
            _schemeNameBox.Text = scheme.Name;

            SetComboValue(_radiusCompCombo, scheme.Contour.RadiusCompensation);
            _surfaceHeightBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.SurfaceHeight);
            _machiningDepthBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.MachiningDepth);
            _sideAngleBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.SideAngle);
            _allowanceBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.Allowance);

            _suppressToolCombo = true;
            try
            {
                _toolGroupCombo.Text = scheme.Tool.GroupName;
                PopulateToolNamesForGroup(scheme.Tool.GroupName);
                _toolNameCombo.Text = scheme.Tool.ToolName;
            }
            finally
            {
                _suppressToolCombo = false;
            }
            SetComboValue(_approachMethodCombo, scheme.Tool.ApproachMethod);
            _machiningPrecisionBox.Text = JdpaintParameters.FormatNumber(scheme.Tool.MachiningPrecision);
            SetComboValue(_cuttingDirectionCombo, scheme.Tool.CuttingDirection);
            SetComboValue(_machiningOrderCombo, scheme.Tool.MachiningOrder);

            _spindleSpeedBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.SpindleSpeed);
            _feedSpeedBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.FeedSpeed);
            _cutDepthBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.CutDepth);
            _slotDepthBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.SlotDepth);
            _pathSpacingBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.PathSpacing);
            _rampingAngleBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.RampingAngle);
            SetComboValue(_rampingModeCombo, scheme.Cutting.RampingMode);

            SetComboValue(_pathRadiusCompCombo, scheme.Path.RadiusCompensation);
            _defineCompCheck.Checked = scheme.Path.DefineCompensation;
            _compValueBox.Text = JdpaintParameters.FormatNumber(scheme.Path.CompensationValue);
            _retainCurveHeightCheck.Checked = scheme.Path.RetainCurveHeight;
            _cutFromBottomCheck.Checked = scheme.Path.CutFromBottom;
            SetComboValue(_approachStyleCombo, scheme.Path.ApproachStyle);
            _approachLineLenBox.Text = JdpaintParameters.FormatNumber(scheme.Path.ApproachLineLength);
            _approachArcRadiusBox.Text = JdpaintParameters.FormatNumber(scheme.Path.ApproachArcRadius);
            _approachArcAngleBox.Text = JdpaintParameters.FormatNumber(scheme.Path.ApproachArcAngle);
            SetComboValue(_approachFailureCombo, scheme.Path.ApproachFailure);
            SetComboValue(_approachPositionCombo, scheme.Path.ApproachPosition);

            OnRadiusCompChanged();
            OnPathRadiusCompChanged();
            OnDefineCompChanged();
            OnApproachStyleChanged();
            UpdateToolGeometryDisplay();
            _deleteBtn.Enabled = (_controller.FindScheme(scheme.Name) != null);
        }

        public Scheme BuildSchemeFromForm(string overrideName)
        {
            string name = overrideName != null ? overrideName : _schemeNameBox.Text;
            string existingNative = "";
            Scheme existing = _controller.FindScheme(name.Trim());
            if (existing != null) existingNative = existing.NativeTemplate;

            return new Scheme(
                name,
                new ContourParameters(
                    _radiusCompCombo.Text,
                    _surfaceHeightBox.Text,
                    _machiningDepthBox.Text,
                    _sideAngleBox.Text,
                    _allowanceBox.Text),
                new ToolParameters(
                    _toolGroupCombo.Text,
                    _toolNameCombo.Text,
                    _approachMethodCombo.Text,
                    _machiningPrecisionBox.Text,
                    _cuttingDirectionCombo.Text,
                    _machiningOrderCombo.Text),
                new CuttingParameters(
                    _spindleSpeedBox.Text,
                    _feedSpeedBox.Text,
                    _cutDepthBox.Text,
                    _slotDepthBox.Text,
                    _pathSpacingBox.Text,
                    _rampingAngleBox.Text,
                    _rampingModeCombo.Text),
                new PathParameters(
                    _pathRadiusCompCombo.Text,
                    _defineCompCheck.Checked,
                    _compValueBox.Text,
                    _retainCurveHeightCheck.Checked,
                    _cutFromBottomCheck.Checked,
                    _approachStyleCombo.Text,
                    _approachLineLenBox.Text,
                    _approachArcRadiusBox.Text,
                    _approachArcAngleBox.Text,
                    _approachFailureCombo.Text,
                    _approachPositionCombo.Text),
                JdpaintParameters.EXECUTION_NATIVE,
                existingNative);
        }

        private void PopulateToolChoicesFromLibrary()
        {
            ToolLibrary lib = _controller.Library;
            if (lib == null) return;
            _suppressToolCombo = true;
            try
            {
                _toolGroupCombo.Items.Clear();
                List<string> groups = lib.GroupNames();
                for (int i = 0; i < groups.Count; i++) _toolGroupCombo.Items.Add(groups[i]);
            }
            finally
            {
                _suppressToolCombo = false;
            }
        }

        private void PopulateToolNamesForGroup(string groupName)
        {
            ToolLibrary lib = _controller.Library;
            _toolNameCombo.Items.Clear();
            if (lib == null) return;
            List<Tool> tools = lib.ToolsForGroup(groupName);
            for (int i = 0; i < tools.Count; i++) _toolNameCombo.Items.Add(tools[i].Name);
        }

        private void OnToolGroupChanged(object sender, EventArgs e)
        {
            if (_suppressToolCombo) return;
            _suppressToolCombo = true;
            try
            {
                PopulateToolNamesForGroup(_toolGroupCombo.Text);
                if (_toolNameCombo.Items.Count > 0) _toolNameCombo.SelectedIndex = 0;
            }
            finally
            {
                _suppressToolCombo = false;
            }
            UpdateToolGeometryDisplay();
        }

        private void OnToolChanged(object sender, EventArgs e)
        {
            if (_suppressToolCombo) return;
            UpdateToolGeometryDisplay();
        }

        private void UpdateToolGeometryDisplay()
        {
            ToolLibrary lib = _controller.Library;
            if (lib == null)
            {
                _toolGeometryLabel.Text = "真实刀具库尚未加载，可直接填写刀具组与刀具名称。";
                return;
            }
            try
            {
                Tool tool = lib.GetTool(_toolGroupCombo.Text.Trim(), _toolNameCombo.Text.Trim());
                KeyValuePair<string, string>[] vals = tool.DisplayValues();
                List<string> lines = new List<string>();
                for (int i = 0; i < vals.Length; i += 2)
                {
                    string line = vals[i].Key + "：" + vals[i].Value;
                    if (i + 1 < vals.Length) line += "    " + vals[i + 1].Key + "：" + vals[i + 1].Value;
                    lines.Add(line);
                }
                _toolGeometryLabel.Text = string.Join("\r\n", lines.ToArray());
            }
            catch (ToolLibraryError err)
            {
                _toolGeometryLabel.Text = FormatUserMessage(err, "无法读取当前刀具信息，请查看运行日志。");
            }
        }

        private void OnApplyToolDefaultsClicked(object sender, EventArgs e)
        {
            ToolLibrary lib = _controller.Library;
            if (lib == null)
            {
                SetBanner("真实刀具库尚未加载，无法填充默认转速/进给。", true);
                return;
            }
            try
            {
                Tool tool = lib.GetTool(_toolGroupCombo.Text.Trim(), _toolNameCombo.Text.Trim());
                _spindleSpeedBox.Text = JdpaintParameters.FormatNumber(tool.DefaultSpindleSpeed);
                _feedSpeedBox.Text = JdpaintParameters.FormatNumber(tool.DefaultFeedSpeed);
                SetBanner("已应用刀具默认主轴转速与进给速度。", false);
            }
            catch (ToolLibraryError err)
            {
                SetBanner(FormatUserMessage(err, "无法读取刀具默认参数，请查看运行日志。"), true);
            }
        }

        private void OnRadiusCompChanged()
        {
            bool closed = (_radiusCompCombo.Text == "关闭");
            SetInputEnabled(_sideAngleBox, !closed);
            SetInputEnabled(_allowanceBox, !closed);
            if (closed)
            {
                _sideAngleBox.Text = "0";
                _allowanceBox.Text = "0";
            }
        }

        private void OnPathRadiusCompChanged()
        {
            if (_pathRadiusCompCombo.Text == "关闭" && _defineCompCheck.Checked)
            {
                _defineCompCheck.Checked = false;
                OnDefineCompChanged();
            }
        }

        private void OnDefineCompChanged()
        {
            SetInputEnabled(_compValueBox, _defineCompCheck.Checked);
        }

        private void OnApproachStyleChanged()
        {
            string st = _approachStyleCombo.Text;
            SetInputEnabled(_approachLineLenBox, (st == "直线连接" || st == "直线相切"));
            SetInputEnabled(_approachArcRadiusBox, (st == "圆弧相切"));
            SetInputEnabled(_approachArcAngleBox, (st == "圆弧相切"));
            _approachFailureCombo.Enabled = (st != "关闭");
        }

        private void OnSchemeComboChanged(object sender, EventArgs e)
        {
            if (_suppressSchemeCombo || _schemeCombo.SelectedItem == null) return;
            string name = Convert.ToString(_schemeCombo.SelectedItem);
            Scheme s = _controller.FindScheme(name);
            if (s != null)
            {
                ApplySchemeToForm(s);
                _controller.SetActiveScheme(s.Name, true);
                RefreshVerifyPreview();
                SetBanner("已载入方案“" + s.Name + "”。", false);
            }
        }

        private void OnNewSchemeClicked(object sender, EventArgs e)
        {
            string suggested = SuggestNewName();
            try
            {
                Scheme s = BuildSchemeFromForm(suggested);
                _controller.SaveScheme(s);
                RefreshSchemeList(s.Name);
                ApplySchemeToForm(s);
                RefreshVerifyPreview();
                SetBanner("已新建方案“" + s.Name + "”（尚未写入精雕模板）。", false);
                RaiseSchemesUpdated();
            }
            catch (Exception ex)
            {
                SetBanner("新建失败：" + FormatUserMessage(ex, "发生未知系统异常，请查看运行日志。"), true);
            }
        }

        private void OnSaveSchemeClicked(object sender, EventArgs e)
        {
            try
            {
                Scheme s = BuildSchemeFromForm(null);
                _controller.SaveScheme(s);
                RefreshSchemeList(s.Name);
                _deleteBtn.Enabled = true;
                RefreshVerifyPreview();
                SetBanner("已保存方案“" + s.Name + "”。", false);
                RaiseSchemesUpdated();
            }
            catch (Exception ex)
            {
                SetBanner("保存失败：" + FormatUserMessage(ex, "发生未知系统异常，请查看运行日志。"), true);
            }
        }

        private void OnDeleteSchemeClicked(object sender, EventArgs e)
        {
            string name = _schemeNameBox.Text.Trim();
            if (_controller.FindScheme(name) == null)
            {
                SetBanner("没有找到可删除的方案“" + name + "”。", true);
                return;
            }
            if (!ThemedMessageDialog.Confirm(
                this,
                "确认删除方案",
                "确定删除插件方案“" + name + "”吗？\n\n仅删除插件内方案记录，不会删除精雕软件中的同名模板。",
                "删除方案",
                "取消",
                true))
            {
                return;
            }
            try
            {
                _controller.DeleteScheme(name);
                RefreshSchemeList("");
                LoadInitialFormScheme();
                RefreshVerifyPreview();
                SetBanner("已删除方案“" + name + "”。", false);
                RaiseSchemesUpdated();
            }
            catch (Exception ex)
            {
                SetBanner("删除失败：" + FormatUserMessage(ex, "发生未知系统异常，请查看运行日志。"), true);
            }
        }

        private void OnLoadDefaultClicked(object sender, EventArgs e)
        {
            string name = _schemeNameBox.Text.Trim();
            if (string.IsNullOrEmpty(name)) name = SuggestNewName();
            ApplySchemeToForm(JdpaintParameters.DefaultScheme(name));
            RefreshVerifyPreview();
            SetBanner("已载入默认 4 页参数（点击“保存”持久化）。", false);
        }

        private void OnSyncToJdpaintClicked(object sender, EventArgs e)
        {
            if (_syncInProgress)
            {
                return;
            }
            if (PathTemplateWizardOps.WizardBridge == null)
            {
                SetBanner("当前暂未连接精雕设置窗口，无法直接写入精雕模板。", true);
                _controller.EmitLog("同步到精雕模板已跳过：未连接精雕设置窗口。");
                return;
            }
            ToolLibrary library = _controller.Library;
            if (library == null)
            {
                SetBanner("尚未读取到精雕刀具库，无法写入精雕模板。", true);
                return;
            }
            Scheme scheme;
            try
            {
                scheme = BuildSchemeFromForm(null);
                SchemeStore.RequireExactTool(library, scheme);
            }
            catch (Exception ex)
            {
                SetBanner("同步校验失败：" + FormatUserMessage(ex, "方案参数校验出现异常，请检查输入项。"), true);
                return;
            }

            bool allowReplace = !string.IsNullOrEmpty(scheme.NativeTemplate) && scheme.NativeTemplate == scheme.Name;
            string targetName = scheme.Name;
            _syncInProgress = true;
            _syncBtn.Enabled = false;
            SetBanner("正在同步至精雕模板，请稍候...", false);
            _controller.EmitLog("开始后台同步方案至精雕模板：" + targetName);

            ThreadPool.QueueUserWorkItem(delegate
            {
                TemplateSaveResult res = null;
                Exception error = null;
                try
                {
                    WindowInfo w = Win32Input.FindMainWindow(0);
                    if (w == null || !Win32Defs.IsWindow(w.Main))
                    {
                        throw new TemplateError("未检测到 JDPaint 5.21 主窗口。");
                    }
                    res = PathTemplateWizardOps.SaveSchemeTemplate(
                        w, scheme, library, targetName,
                        delegate(string msg) { _controller.EmitLog(msg); },
                        30.0,
                        allowReplace);
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                PostUiSafe(delegate
                {
                    _syncInProgress = false;
                    if (_syncBtn != null && !_syncBtn.IsDisposed)
                    {
                        _syncBtn.Enabled = true;
                    }
                    if (error != null)
                    {
                        string msg = FormatUserMessage(error, "同步到精雕模板时发生系统异常，请查看运行日志。");
                        SetBanner("同步失败：" + msg, true);
                        Trace.TraceWarning("Sync to JDPaint template failed: " + error.Message);
                        _controller.EmitLog("同步到精雕模板失败：" + msg);
                    }
                    else if (res != null)
                    {
                        SetBanner("已同步至精雕模板：" + res.Template, false);
                        _controller.EmitLog("已同步至精雕模板：" + res.Template);
                    }
                    else
                    {
                        SetBanner("同步未返回结果，请查看运行日志。", true);
                    }
                });
            });
        }

        private string FormatUserMessage(Exception ex, string fallbackChinese)
        {
            if (ex == null) return fallbackChinese;
            string raw = (ex.Message ?? "").Trim();
            string formatted = PureCS.Contracts.ChineseErrorFormatter.FormatMessage("", raw);
            if (formatted == PureCS.Contracts.ChineseErrorFormatter.GENERIC_SYSTEM_ERROR)
            {
                Trace.TraceWarning(fallbackChinese + " (" + ex.GetType().Name + ": " + raw + ")");
                return fallbackChinese;
            }
            return formatted;
        }

        private void PostUiSafe(MethodInvoker action)
        {
            Win32WindowHelper.PostUiSafe(this, action);
        }

        public void RefreshVerifyPreview()
        {
            try
            {
                Scheme s = BuildSchemeFromForm(null);
                JdpaintTemplatePreviewSnapshot snap =
                    JdpaintWorkspaceController.BuildPreviewFromScheme(s, _controller.Library, s.Name);
                _verifyTitleLabel.Text = snap.Title;
                _verifyNoteLabel.Text = snap.Note;
                List<string> lines = new List<string>();
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    TemplateDetailGroup grp = snap.Groups[g];
                    lines.Add("[" + grp.Section + "]");
                    for (int r = 0; r < grp.Rows.Length; r++)
                    {
                        lines.Add("  " + grp.Rows[r].Key + "：" + grp.Rows[r].Value);
                    }
                    lines.Add("");
                }
                _verifyBox.Text = string.Join("\r\n", lines.ToArray());
            }
            catch (Exception ex)
            {
                string msg = FormatUserMessage(ex, "参数校验出现异常，请检查输入项。");
                _verifyTitleLabel.Text = "参数校验未通过";
                _verifyNoteLabel.Text = msg;
                _verifyBox.Text = "请修正以下参数错误后重新核对：\r\n" + msg;
            }
        }

        private string SuggestNewName()
        {
            List<Scheme> list = _controller.Schemes;
            string baseName = "新模板";
            if (!NameExists(list, baseName)) return baseName;
            for (int i = 2; i < 999; i++)
            {
                string cand = baseName + " " + i.ToString(CultureInfo.InvariantCulture);
                if (!NameExists(list, cand)) return cand;
            }
            return baseName + " " + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture);
        }

        private static bool NameExists(IList<Scheme> list, string name)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Name == name) return true;
            }
            return false;
        }

        private static void SetComboValue(ComboBox combo, string value)
        {
            if (combo == null || string.IsNullOrEmpty(value)) return;
            int idx = combo.Items.IndexOf(value);
            if (idx >= 0) combo.SelectedIndex = idx;
        }

        private void SetBanner(string text, bool isError)
        {
            _statusBanner.Text = text ?? "";
            _statusTone = isError ? 2 : 1;
            ApplyStatusBannerTone();
        }

        private void ApplyStatusBannerTone()
        {
            if (_statusBannerCard == null || _statusBannerCard.IsDisposed || _statusBanner == null || _statusBanner.IsDisposed)
            {
                return;
            }
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            if (_statusTone == 2)
            {
                _statusBannerCard.BackColorOverride = pal.DangerSoft;
                _statusBannerCard.BorderColorOverride = pal.DangerBorder;
                _statusBanner.ForeColor = pal.Danger;
            }
            else if (_statusTone == 1)
            {
                _statusBannerCard.BackColorOverride = pal.SuccessSoft;
                _statusBannerCard.BorderColorOverride = pal.SuccessBorder;
                _statusBanner.ForeColor = pal.Success;
            }
            else
            {
                _statusBannerCard.BackColorOverride = pal.SurfaceAlt;
                _statusBannerCard.BorderColorOverride = pal.CardBorder;
                _statusBanner.ForeColor = pal.Muted;
            }
            _statusBannerCard.ApplyTheme(pal);
            _statusBanner.BackColor = _statusBannerCard.BackColor;
        }

        private void RaiseSchemesUpdated()
        {
            EventHandler h = SchemesUpdated;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void OnControllerSchemesChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { RefreshSchemeList(""); });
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
                    _topBar.BackColor = _pal.HeadBg;
                    _footerBar.BackColor = _pal.StatusBg;
                    _tabs.ApplyTheme(_pal);

                    StyleChildControls(_topBar, fontChanged);
                    StyleChildControls(_footerBar, fontChanged);

                    TabPage[] pages = new TabPage[] { _pageContour, _pageTool, _pageCutting, _pagePath, _pageVerify };
                    for (int i = 0; i < pages.Length; i++)
                    {
                        pages[i].BackColor = _pal.CardBg;
                        StyleChildControls(pages[i], fontChanged);
                    }

                    for (int i = 0; i < _pageCards.Count; i++)
                    {
                        SurfaceCard card = _pageCards[i];
                        if (card != null && !card.IsDisposed)
                        {
                            card.ApplyTheme(_pal);
                        }
                    }

                    ApplyStatusBannerTone();
                    _verifyBox.BackColor = _pal.CardBg;
                    _verifyBox.ForeColor = _pal.LogFg;

                    if (fontChanged)
                    {
                        _lastAppliedFontScale = curFontScale;
                        _statusBanner.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
                        _tabs.Font = ThemePalette.CreateFont("body", 9.0f, FontStyle.Bold, null);
                        _verifyBox.Font = ThemePalette.CreateFont("body", 9.0f, FontStyle.Regular, null);
                        LayoutTopBar();
                    }
                    LayoutAllPageCards();
                    Win32WindowHelper.ApplyTitleBarTheme(this, _pal.IsDark);
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void StyleChildControls(Control container, bool fontChanged)
        {
            Font bodyFont = fontChanged ? ThemePalette.CreateFont("body", 9.0f, FontStyle.Regular, null) : null;
            Font titleFont = fontChanged ? ThemePalette.CreateFont("body", 10.0f, FontStyle.Bold, null) : null;
            Font sectionFont = fontChanged ? ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null) : null;
            Font btnFont = fontChanged ? ThemePalette.CreateFont("small", 8.6f, FontStyle.Bold, null) : null;

            for (int i = 0; i < container.Controls.Count; i++)
            {
                Control c = container.Controls[i];
                if (c == _statusBannerCard) continue;
                if (c is Label)
                {
                    if (c == _statusBanner) continue;
                    string tag = c.Tag as string;
                    if (tag == "muted") c.ForeColor = _pal.Muted;
                    else if (tag == "section") c.ForeColor = _pal.Accent;
                    else c.ForeColor = _pal.Text;
                    if (fontChanged)
                    {
                        if (tag == "title") c.Font = titleFont;
                        else if (tag == "section") c.Font = sectionFont;
                        else c.Font = bodyFont;
                    }
                }
                else if (c is RoundedButton)
                {
                    RoundedButton b = (RoundedButton)c;
                    b.ApplyTheme(_pal);
                    if (fontChanged) b.Font = btnFont;
                }
                else if (c is ModernTextBoxHost)
                {
                    ModernTextBoxHost host = (ModernTextBoxHost)c;
                    host.ApplyTheme(_pal);
                    if (fontChanged)
                    {
                        host.Font = bodyFont;
                        host.InnerTextBox.Font = bodyFont;
                    }
                }
                else if (c is ModernComboBox)
                {
                    ModernComboBox cb = (ModernComboBox)c;
                    cb.ApplyTheme(_pal);
                    if (fontChanged) cb.Font = bodyFont;
                }
                else if (c is ModernCheckBox)
                {
                    ModernCheckBox ck = (ModernCheckBox)c;
                    ck.ApplyTheme(_pal);
                    if (fontChanged) ck.Font = bodyFont;
                }
                else if (c is ModernRadioButton)
                {
                    ModernRadioButton rb = (ModernRadioButton)c;
                    rb.ApplyTheme(_pal);
                    if (fontChanged) rb.Font = bodyFont;
                }
                else if (c is SurfaceCard)
                {
                    SurfaceCard card = (SurfaceCard)c;
                    card.ApplyTheme(_pal);
                    StyleChildControls(card, fontChanged);
                }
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
                _controller.SchemesChanged -= OnControllerSchemesChanged;
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
            }
            base.Dispose(disposing);
        }
    }
}
