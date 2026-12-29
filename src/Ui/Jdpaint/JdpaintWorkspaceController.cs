using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    public delegate void UiInvokeDelegate(MethodInvoker action);

    public sealed class JdpaintTemplatePreviewSnapshot
    {
        public readonly string Mode;
        public readonly string Title;
        public readonly string Note;
        public readonly List<TemplateDetailGroup> Groups;

        public JdpaintTemplatePreviewSnapshot(
            string mode,
            string title,
            string note,
            List<TemplateDetailGroup> groups)
        {
            Mode = mode ?? JdpaintParameters.EXECUTION_NATIVE;
            Title = title ?? "";
            Note = note ?? "";
            Groups = groups ?? new List<TemplateDetailGroup>();
        }
    }

    public sealed class JdpaintRunStatusEventArgs : EventArgs
    {
        public readonly string Text;
        public readonly string Level;

        public JdpaintRunStatusEventArgs(string text, string level)
        {
            Text = text ?? "";
            Level = string.IsNullOrEmpty(level) ? "info" : level;
        }
    }

    public sealed class JdpaintConnectionEventArgs : EventArgs
    {
        public readonly bool Connected;
        public readonly string Title;
        public readonly int? SelectionCount;

        public JdpaintConnectionEventArgs(bool connected, string title, int? selectionCount)
        {
            Connected = connected;
            Title = title ?? "";
            SelectionCount = selectionCount;
        }
    }

    public sealed class JdpaintLogEventArgs : EventArgs
    {
        public readonly string Message;

        public JdpaintLogEventArgs(string message)
        {
            Message = message ?? "";
        }
    }

    public sealed class JdpaintBusyEventArgs : EventArgs
    {
        public readonly bool Busy;

        public JdpaintBusyEventArgs(bool busy)
        {
            Busy = busy;
        }
    }

    public sealed class JdpaintFaultAdviceEventArgs : EventArgs
    {
        public readonly FaultAdvice Advice;
        public readonly bool ShowDialog;

        public JdpaintFaultAdviceEventArgs(FaultAdvice advice, bool showDialog)
        {
            Advice = advice;
            ShowDialog = showDialog;
        }
    }

    /// <summary>
    /// Coordinates JDPaint 5.21 tool/method library sync, scheme storage,
    /// background worker execution, hotkey/Alt+click startpoint lifecycle,
    /// and floating bar state without blocking the UI thread.
    /// Integrates V2: jdpaint_template_sync.py, scheme_template_mixin.py,
    /// execution_mixin.py, hotkey_click_mixin.py, library_mixin.py.
    /// Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintWorkspaceController : IDisposable
    {
        public const string STATUS_INFO = "info";
        public const string STATUS_SUCCESS = "success";
        public const string STATUS_WARNING = "warning";
        public const string STATUS_DANGER = "danger";
        public const string STATUS_MUTED = "muted";

        private readonly object _stateLock = new object();
        private readonly object _mthCacheLock = new object();
        private readonly Dictionary<string, MthChoicesResult> _mthParseCache =
            new Dictionary<string, MthChoicesResult>(StringComparer.Ordinal);
        private const int MTH_PARSE_CACHE_MAX = 8;

        private readonly string _templateConfigPath;
        private SchemeStore _store;
        private TemplateConfig _config;
        private List<Scheme> _schemes = new List<Scheme>();
        private List<SchemeIssue> _storeIssues = new List<SchemeIssue>();
        private ToolLibrary _library;
        private string _libraryError = "";
        private string _methodSummary = "正在检测精雕模板库…";
        private string _methodStatusLevel = STATUS_INFO;
        private string _activeMthPath = "";
        private string _lastMthStampKey = "";

        private List<string> _nativeTemplateLabels = new List<string>();
        private string _selectedTemplate = "";
        private string _activeSchemeName = "";
        private string _schemeStatusText = "正在加载方案…";
        private string _runStatusText = "请先在精雕中点选/框选图形，再点击生成；或按住触发键 + 左键点击图形。";
        private string _runStatusLevel = STATUS_INFO;
        private string _lastTemplateConfigSig = "";

        private volatile bool _busy = false;
        private volatile bool _closing = false;
        private volatile bool _hotkeyPaused = false;
        private volatile bool _directClickMode = false;
        private long _directClickEnabledAtTicks = 0;
        private volatile bool _cancelRequested = false;
        private int _probeRunning = 0;
        private int _hotkeyPending = 0;
        private long _hotkeyLastTriggerTicks = 0;
        private long _clickLastTriggerTicks = 0;
        private string _lastRunOutcome = "ok";
        private string _lastWorkerSource = "card";
        private bool _connected = false;
        private string _windowTitle = "";
        private int? _selectionCount = null;
        private bool _disposed = false;

        private HotkeyManager _hotkeyManager;
        private StartPointClickMonitor _clickMonitor;
        private UiInvokeDelegate _uiInvoke;
        private bool _hasExternalUiInvoke = false;
        private int _uiThreadId = -1;
        private MainForm _attachedMainForm;
        private JdpaintTemplatePreviewSnapshot _lastPreview;

        public event EventHandler<JdpaintLogEventArgs> LogMessage;
        public event EventHandler<JdpaintRunStatusEventArgs> RunStatusChanged;
        public event EventHandler<JdpaintConnectionEventArgs> ConnectionStatusChanged;
        public event EventHandler<JdpaintBusyEventArgs> BusyChanged;
        public event EventHandler<JdpaintFaultAdviceEventArgs> FaultAdviceRaised;
        public event EventHandler TemplatesChanged;
        public event EventHandler SchemesChanged;
        public event EventHandler StateChanged;
        public event EventHandler PreviewUpdated;

        public JdpaintWorkspaceController()
            : this(null, null, null)
        {
        }

        public JdpaintWorkspaceController(
            string schemeStorePath,
            string templateConfigPath,
            UiInvokeDelegate uiInvoke)
        {
            ToolpathWizardBridge.Register();
            _store = new SchemeStore(schemeStorePath);
            _templateConfigPath = templateConfigPath;
            _uiInvoke = uiInvoke;
            _hasExternalUiInvoke = (uiInvoke != null);
            _config = PathTemplate.LoadConfig(_templateConfigPath);
            _config.FastMode = true;
            _lastTemplateConfigSig = ComputeConfigSignature(_config);
            _lastPreview = new JdpaintTemplatePreviewSnapshot(
                JdpaintParameters.EXECUTION_NATIVE,
                "尚未选择精雕模板",
                "请从首页“精雕模板”快捷菜单直接选择模板；列表为空时点“刷新模板”。",
                new List<TemplateDetailGroup>());
        }

        public SchemeStore Store { get { return _store; } }
        public TemplateConfig Config { get { return _config; } }
        public ToolLibrary Library { get { return _library; } }
        public string LibraryError { get { return _libraryError; } }
        public string MethodSummary { get { return _methodSummary; } }
        public string MethodStatusLevel { get { return _methodStatusLevel; } }
        public string ActiveMthPath { get { return _activeMthPath; } }
        public string SchemeStatusText { get { return _schemeStatusText; } }
        public string RunStatusText { get { return _runStatusText; } }
        public string RunStatusLevel { get { return _runStatusLevel; } }
        public string SelectedTemplate { get { return _selectedTemplate; } }
        public string ActiveSchemeName { get { return _activeSchemeName; } }
        public bool IsBusy { get { return _busy; } }
        public bool IsHotkeyPaused { get { return _hotkeyPaused; } }
        public bool IsDirectClickMode { get { return _directClickMode; } }
        public long DirectClickEnabledAtTicks { get { return _directClickEnabledAtTicks; } }
        public bool IsConnected { get { return _connected; } }
        public string WindowTitle { get { return _windowTitle; } }
        public int? SelectionCount { get { return _selectionCount; } }
        public string LastRunOutcome { get { return _lastRunOutcome; } }
        public JdpaintTemplatePreviewSnapshot LastPreview
        {
            get
            {
                JdpaintTemplatePreviewSnapshot snap = _lastPreview;
                if (snap == null)
                {
                    RebuildPreview();
                    snap = _lastPreview;
                }
                return snap;
            }
        }

        public List<Scheme> Schemes
        {
            get { return new List<Scheme>(_schemes); }
        }

        public List<SchemeIssue> StoreIssues
        {
            get { return new List<SchemeIssue>(_storeIssues); }
        }

        public List<string> NativeTemplateLabels
        {
            get { return new List<string>(_nativeTemplateLabels); }
        }

        public string EffectiveTriggerKey
        {
            get
            {
                string raw = _config != null ? _config.ClickStartpointKey : StartpointClick.DEFAULT_TRIGGER_KEY;
                return StartpointClick.NormalizeTriggerKey(raw);
            }
        }

        public bool ClickStartpointEnabled
        {
            get { return _config != null && _config.ClickStartpointEnabled; }
        }

        public bool FloatingBarEnabled
        {
            get { return _config != null && _config.FloatingBarEnabled; }
        }

        public void SetUiInvoker(UiInvokeDelegate uiInvoke)
        {
            _uiInvoke = uiInvoke;
            _hasExternalUiInvoke = (uiInvoke != null);
        }

        /// <summary>
        /// Wires log forwarding and settings-page library events to a MainForm shell.
        /// </summary>
        public void AttachMainForm(MainForm mainForm)
        {
            if (_attachedMainForm == mainForm) return;
            if (_attachedMainForm != null)
            {
                _attachedMainForm.JdpaintRedetectLibraryRequested -= OnMainRedetectLibrary;
                _attachedMainForm.JdpaintChooseLibraryRequested -= OnMainChooseLibrary;
                _attachedMainForm.JdpaintRedetectMethodRequested -= OnMainRedetectMethod;
                _attachedMainForm.JdpaintChooseMethodRequested -= OnMainChooseMethod;
            }
            _attachedMainForm = mainForm;
            if (!_hasExternalUiInvoke)
            {
                _uiInvoke = null;
            }
            if (_attachedMainForm != null)
            {
                _uiThreadId = Thread.CurrentThread.ManagedThreadId;
                if (!_hasExternalUiInvoke)
                {
                    MainForm targetForm = _attachedMainForm;
                    int capturedUiTid = _uiThreadId;
                    _uiInvoke = delegate(MethodInvoker action)
                    {
                        if (action == null) return;
                        if (targetForm == null || targetForm.IsDisposed)
                        {
                            Trace.TraceInformation("Jdpaint PostUi skipped: attached MainForm is disposed or null.");
                            return;
                        }
                        if (targetForm.IsHandleCreated)
                        {
                            if (targetForm.InvokeRequired)
                            {
                                try
                                {
                                    targetForm.BeginInvoke(action);
                                }
                                catch (ObjectDisposedException ex)
                                {
                                    Trace.TraceInformation("Jdpaint PostUi skipped disposed form: " + ex.Message);
                                }
                                catch (InvalidOperationException ex)
                                {
                                    Trace.TraceInformation("Jdpaint PostUi skipped invalid handle: " + ex.Message);
                                }
                            }
                            else
                            {
                                action();
                            }
                        }
                        else if (Thread.CurrentThread.ManagedThreadId == capturedUiTid)
                        {
                            action();
                        }
                        else
                        {
                            Trace.TraceWarning("Jdpaint PostUi dropped background callback before MainForm handle creation.");
                        }
                    };
                }
                _attachedMainForm.JdpaintRedetectLibraryRequested += OnMainRedetectLibrary;
                _attachedMainForm.JdpaintChooseLibraryRequested += OnMainChooseLibrary;
                _attachedMainForm.JdpaintRedetectMethodRequested += OnMainRedetectMethod;
                _attachedMainForm.JdpaintChooseMethodRequested += OnMainChooseMethod;
                PushLibraryInfoToSettingsForm();
            }
        }

        /// <summary>
        /// Loads offline resources (ToolLib.tst, schemes.json, Method.mth cache).
        /// Pass startMonitors=false during offline unit tests to skip Win32 global hooks.
        /// </summary>
        public void Initialize(bool startMonitors)
        {
            LoadToolLibrary(null);
            LoadSchemes();
            LoadCachedNativeTemplates();
            UpdateMethodStatus();
            InvalidateOrRebuildPreview();
            if (startMonitors)
            {
                ApplyClickStartpointSetting(false, false);
            }
            RaiseStateChanged();
        }

        private void OnMainRedetectLibrary(object sender, EventArgs e)
        {
            LoadToolLibrary(null);
            PushLibraryInfoToSettingsForm();
            RaiseStateChanged();
        }

        private void OnMainChooseLibrary(object sender, EventArgs e)
        {
            if (_attachedMainForm == null) return;
            Dictionary<string, object> snap = _attachedMainForm.GetCurrentSettingsSnapshot();
            object raw;
            if (snap.TryGetValue("jdpaint_tool_library_path", out raw) && raw != null)
            {
                string path = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
                if (!string.IsNullOrEmpty(path))
                {
                    SelectToolLibraryPath(path);
                    PushLibraryInfoToSettingsForm();
                }
            }
        }

        private void OnMainRedetectMethod(object sender, EventArgs e)
        {
            ClearMthParseCache();
            LoadCachedNativeTemplates();
            UpdateMethodStatus();
            InvalidateOrRebuildPreview();
            PushLibraryInfoToSettingsForm();
            RaiseStateChanged();
        }

        private void OnMainChooseMethod(object sender, EventArgs e)
        {
            if (_attachedMainForm == null) return;
            Dictionary<string, object> snap = _attachedMainForm.GetCurrentSettingsSnapshot();
            object raw;
            if (snap.TryGetValue("jdpaint_method_library_path", out raw) && raw != null)
            {
                string path = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
                if (!string.IsNullOrEmpty(path))
                {
                    SelectMethodLibraryPath(path);
                    PushLibraryInfoToSettingsForm();
                }
            }
        }

        public void PushLibraryInfoToSettingsForm()
        {
            if (_attachedMainForm == null || _attachedMainForm.IsDisposed) return;
            SettingsForm sf = _attachedMainForm.SettingsWindow;
            if (sf == null || sf.IsDisposed) return;
            if (sf.InvokeRequired)
            {
                if (!sf.IsHandleCreated)
                {
                    PostUi(delegate { PushLibraryInfoToSettingsForm(); });
                    return;
                }
                try
                {
                    sf.BeginInvoke(new MethodInvoker(delegate { PushLibraryInfoToSettingsForm(); }));
                }
                catch (ObjectDisposedException ex)
                {
                    Trace.TraceInformation("PushLibraryInfoToSettingsForm skipped disposed SettingsForm: " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    Trace.TraceInformation("PushLibraryInfoToSettingsForm skipped invalid handle: " + ex.Message);
                }
                return;
            }

            List<string> toolItems = new List<string>();
            string toolPath = "";
            string toolSummary;
            if (_library != null)
            {
                toolPath = _library.Path;
                toolSummary = string.Format(
                    CultureInfo.InvariantCulture,
                    "已加载真实刀具库：{0} 组 / {1} 把刀",
                    _library.Groups.Length,
                    _library.ToolCount);
                for (int g = 0; g < _library.Groups.Length; g++)
                {
                    ToolGroup grp = _library.Groups[g];
                    for (int t = 0; t < grp.Tools.Length; t++)
                    {
                        toolItems.Add(grp.Name + " / " + grp.Tools[t].Name);
                    }
                }
            }
            else
            {
                toolSummary = string.IsNullOrEmpty(_libraryError)
                    ? "尚未检测到 ToolLib.tst"
                    : ("未加载：" + _libraryError);
            }
            sf.SetJdpaintToolLibraryInfo(toolPath, toolSummary, toolItems);
            sf.SetJdpaintMethodLibraryInfo(_activeMthPath, _methodSummary, _nativeTemplateLabels, _selectedTemplate);
        }

        public void EmitLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            string stamped = string.Format(
                CultureInfo.InvariantCulture,
                "[{0:HH:mm:ss}] [精雕] {1}",
                DateTime.Now,
                line);
            EventHandler<JdpaintLogEventArgs> h = LogMessage;
            if (h != null) h(this, new JdpaintLogEventArgs(stamped));
            if (_attachedMainForm != null && !_attachedMainForm.IsDisposed)
            {
                PostUi(delegate
                {
                    if (_attachedMainForm != null && !_attachedMainForm.IsDisposed)
                    {
                        _attachedMainForm.AppendLog(stamped);
                    }
                });
            }
        }

        public void SetRunStatus(string text, string level)
        {
            _runStatusText = text ?? "";
            _runStatusLevel = string.IsNullOrEmpty(level) ? STATUS_INFO : level;
            EventHandler<JdpaintRunStatusEventArgs> h = RunStatusChanged;
            if (h != null) h(this, new JdpaintRunStatusEventArgs(_runStatusText, _runStatusLevel));
            if (_attachedMainForm != null && !_attachedMainForm.IsDisposed &&
                _attachedMainForm.ActivePage == MainForm.PAGE_SAMECOLOR)
            {
                string role = MapStatusRole(_runStatusLevel);
                string msg = _runStatusText;
                PostUi(delegate
                {
                    if (_attachedMainForm != null && !_attachedMainForm.IsDisposed)
                    {
                        _attachedMainForm.SetStatus(msg, role);
                    }
                });
            }
        }

        private static string MapStatusRole(string level)
        {
            if (level == STATUS_SUCCESS) return MainForm.STATUS_SUCCESS;
            if (level == STATUS_WARNING) return MainForm.STATUS_WARNING;
            if (level == STATUS_DANGER) return MainForm.STATUS_DANGER;
            return MainForm.STATUS_INFO;
        }

        private void SetBusy(bool busy)
        {
            if (_busy == busy) return;
            _busy = busy;
            EventHandler<JdpaintBusyEventArgs> h = BusyChanged;
            if (h != null) h(this, new JdpaintBusyEventArgs(busy));
            RaiseStateChanged();
        }

        private void PostUi(MethodInvoker action)
        {
            if (action == null) return;
            UiInvokeDelegate inv = _uiInvoke;
            if (inv != null)
            {
                inv(action);
            }
            else
            {
                action();
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseTemplatesChanged()
        {
            EventHandler h = TemplatesChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseSchemesChanged()
        {
            EventHandler h = SchemesChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaisePreviewUpdated()
        {
            EventHandler h = PreviewUpdated;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void InvalidateOrRebuildPreview()
        {
            if (PreviewUpdated != null) RebuildPreview();
            else _lastPreview = null;
        }

        // ==================== Schemes CRUD ====================
        public void LoadSchemes()
        {
            try
            {
                List<SchemeIssue> issues;
                List<Scheme> loaded = _store.Load(out issues);
                List<Scheme> filtered = new List<Scheme>();
                for (int i = 0; i < loaded.Count; i++)
                {
                    if (loaded[i].Name != "默认轮廓切割")
                    {
                        filtered.Add(loaded[i]);
                    }
                }
                _schemes = filtered;
                _storeIssues = issues ?? new List<SchemeIssue>();
            }
            catch (Exception error)
            {
                _schemes = new List<Scheme>();
                _storeIssues = new List<SchemeIssue>();
                _schemeStatusText = ChineseErrorFormatter.Format("方案加载失败：", error);
                Trace.TraceWarning("LoadSchemes failed: " + error.Message);
                EmitLog(_schemeStatusText);
                RaiseSchemesChanged();
                return;
            }

            if (_storeIssues.Count > 0)
            {
                _schemeStatusText = string.Format(
                    CultureInfo.InvariantCulture,
                    "已载入 {0} 个方案，另有 {1} 条损坏记录已保留。",
                    _schemes.Count,
                    _storeIssues.Count);
            }
            else if (_schemes.Count > 0)
            {
                _schemeStatusText = string.Format(
                    CultureInfo.InvariantCulture,
                    "已载入 {0} 个精雕方案。",
                    _schemes.Count);
            }
            else
            {
                _schemeStatusText = "尚无精雕方案，可直接保存当前参数为方案。";
            }

            string native = (_config.NativeTemplate ?? "").Trim();
            if (!string.IsNullOrEmpty(native))
            {
                SetSelectedTemplate(native, false);
            }
            else
            {
                string preferred = (_config.ActiveTemplate ?? "").Trim();
                if (!ContainsScheme(preferred) && _schemes.Count > 0)
                {
                    preferred = _schemes[0].Name;
                }
                SetActiveScheme(preferred, false);
            }
            RaiseSchemesChanged();
        }

        public Scheme SaveScheme(Scheme scheme)
        {
            if (scheme == null)
            {
                throw new SchemeStoreError("要保存的方案对象无效。");
            }
            if (scheme.Cutting.CutDepth > scheme.Contour.MachiningDepth)
            {
                throw new ParameterError(string.Format(
                    CultureInfo.InvariantCulture,
                    "切削用量的吃刀深度（{0} mm）不能大于轮廓切割的加工深度（{1} mm）。",
                    JdpaintParameters.FormatNumber(scheme.Cutting.CutDepth),
                    JdpaintParameters.FormatNumber(scheme.Contour.MachiningDepth)));
            }
            _schemes = _store.Save(scheme, _schemes);
            _activeSchemeName = scheme.Name;
            _schemeStatusText = "已保存方案“" + scheme.Name + "”。";
            EmitLog("保存精雕方案：" + scheme.Name);
            InvalidateOrRebuildPreview();
            RaiseSchemesChanged();
            RaiseStateChanged();
            return scheme;
        }

        public void DeleteScheme(string name)
        {
            string target = (name ?? "").Trim();
            _schemes = _store.Delete(target, _schemes);
            if (_activeSchemeName == target)
            {
                _activeSchemeName = _schemes.Count > 0 ? _schemes[0].Name : "";
                _config.ActiveTemplate = _activeSchemeName;
                SaveTemplateConfigIfChanged();
            }
            _schemeStatusText = "方案“" + target + "”已删除。";
            EmitLog("删除精雕方案：" + target);
            InvalidateOrRebuildPreview();
            RaiseSchemesChanged();
            RaiseStateChanged();
        }

        public Scheme FindScheme(string name)
        {
            string target = (name ?? "").Trim();
            for (int i = 0; i < _schemes.Count; i++)
            {
                if (_schemes[i].Name == target) return _schemes[i];
            }
            return null;
        }

        private bool ContainsScheme(string name)
        {
            return FindScheme(name) != null;
        }

        public void SetActiveScheme(string name, bool persist)
        {
            string clean = (name ?? "").Trim();
            if (!ContainsScheme(clean)) clean = "";
            _activeSchemeName = clean;
            if (!string.IsNullOrEmpty(clean))
            {
                Scheme s = FindScheme(clean);
                string bound = (!string.IsNullOrEmpty(s.NativeTemplate) ? s.NativeTemplate : s.Name).Trim();
                if (!string.IsNullOrEmpty(bound) && !_nativeTemplateLabels.Contains(bound))
                {
                    _nativeTemplateLabels.Add(bound);
                }
                _config.ActiveTemplate = clean;
                _config.NativeTemplate = "";
                if (!string.IsNullOrEmpty(bound)) _selectedTemplate = bound;
            }
            else
            {
                _config.ActiveTemplate = "";
                if (_directClickMode) SetDirectClickMode(false, "template_empty");
            }
            if (persist) SaveTemplateConfigIfChanged();
            InvalidateOrRebuildPreview();
            RaiseTemplatesChanged();
            RaiseStateChanged();
        }

        // ==================== Tool Library & Method.mth ====================
        public bool LoadToolLibrary(string preferredPath)
        {
            try
            {
                ToolLibrary lib = ToolLibraryReader.LoadToolLibrary(preferredPath);
                _library = lib;
                _libraryError = "";
                EmitLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "真实刀具库已加载：{0}（{1} 组 / {2} 把刀）",
                    lib.Path,
                    lib.Groups.Length,
                    lib.ToolCount));
                return true;
            }
            catch (Exception error)
            {
                _library = null;
                _libraryError = ChineseErrorFormatter.Format("", error);
                Trace.TraceInformation("JDPaint ToolLib not loaded: " + error.Message);
                return false;
            }
        }

        public bool SelectToolLibraryPath(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                EmitLog("指定的刀具库文件不存在：" + (path ?? ""));
                return false;
            }
            if (!LoadToolLibrary(path)) return false;
            try
            {
                ToolLibraryReader.SaveLibraryPath(path);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("SaveLibraryPath failed: " + ex.Message);
                EmitLog(ChineseErrorFormatter.Format("刀具库路径未能保存：", ex));
            }
            RaiseStateChanged();
            return true;
        }

        public bool SelectMethodLibraryPath(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                EmitLog("指定的模板库文件不存在：" + (path ?? ""));
                return false;
            }
            if (!MethodLibrary.ValidateMthFile(path))
            {
                EmitLog("无效的 Method.mth 文件（缺少 WizardGraphLib 标识）：" + path);
                return false;
            }
            try
            {
                ToolLibraryReader.SaveMthPath(path);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("SaveMthPath failed: " + ex.Message);
                EmitLog(ChineseErrorFormatter.Format("模板库路径未能保存：", ex));
            }
            ClearMthParseCache();
            LoadCachedNativeTemplates();
            UpdateMethodStatus();
            InvalidateOrRebuildPreview();
            RaiseStateChanged();
            return true;
        }

        private void ClearMthParseCache()
        {
            lock (_mthCacheLock)
            {
                _mthParseCache.Clear();
            }
            _lastMthStampKey = "";
        }

        private MthChoicesResult ReadMthChoicesCached()
        {
            List<string> candidates = MethodLibrary.GetMthCandidates(_library);
            for (int i = 0; i < candidates.Count; i++)
            {
                string cp = candidates[i];
                string stampKey = BuildStampKey(cp);
                if (stampKey == null) continue;
                lock (_mthCacheLock)
                {
                    MthChoicesResult cached;
                    if (_mthParseCache.TryGetValue(stampKey, out cached))
                    {
                        return cached;
                    }
                }
                break;
            }

            MthChoicesResult result = MethodLibrary.ReadMthTemplateChoicesWithPath(
                candidates,
                delegate(string msg) { EmitLog(msg); });
            if (!string.IsNullOrEmpty(result.HitPath))
            {
                string hitStamp = BuildStampKey(result.HitPath);
                if (hitStamp != null)
                {
                    lock (_mthCacheLock)
                    {
                        if (_mthParseCache.Count >= MTH_PARSE_CACHE_MAX)
                        {
                            _mthParseCache.Clear();
                        }
                        _mthParseCache[hitStamp] = result;
                    }
                }
            }
            return result;
        }

        private static string BuildStampKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return null;
                return fi.FullName.ToLowerInvariant() + "|" +
                    fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture) + "|" +
                    fi.Length.ToString(CultureInfo.InvariantCulture);
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("BuildStampKey IO error: " + ex.Message);
                return null;
            }
        }

        public void LoadCachedNativeTemplates()
        {
            MthChoicesResult res = ReadMthChoicesCached();
            if (res.Choices.Count > 0)
            {
                _activeMthPath = res.HitPath;
                ApplyNativeChoices(res.Choices);
                return;
            }

            List<string> labels = new List<string>();
            for (int i = 0; i < _config.KnownNames.Count; i++)
            {
                AddUniqueTemplate(labels, _config.KnownNames[i]);
            }
            AddUniqueTemplate(labels, _config.NativeTemplate);
            Scheme active = FindScheme(_activeSchemeName);
            if (active != null)
            {
                AddUniqueTemplate(labels, string.IsNullOrEmpty(active.NativeTemplate) ? active.Name : active.NativeTemplate);
            }
            string preferred = (_config.NativeTemplate ?? "").Trim();
            if (preferred == "默认轮廓切割") preferred = "";
            if (string.IsNullOrEmpty(preferred) && active != null)
            {
                preferred = string.IsNullOrEmpty(active.NativeTemplate) ? active.Name : active.NativeTemplate;
            }
            if (string.IsNullOrEmpty(preferred) && labels.Count > 0)
            {
                preferred = labels[0];
            }
            SetNativeChoiceValues(labels, preferred);
        }

        private void ApplyNativeChoices(List<MthTemplateChoice> choices)
        {
            List<string> labels = new List<string>();
            for (int i = 0; i < choices.Count; i++)
            {
                AddUniqueTemplate(labels, choices[i].Label);
            }
            if (labels.Count > 0)
            {
                _config.KnownNames = labels;
                SaveTemplateConfigIfChanged();
            }
            SetNativeChoiceValues(labels, _selectedTemplate);
        }

        private static void AddUniqueTemplate(List<string> target, string raw)
        {
            string text = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(text) || text == "默认轮廓切割") return;
            if (!target.Contains(text)) target.Add(text);
        }

        public void SetNativeChoiceValues(IList<string> labels, string preferred)
        {
            List<string> clean = new List<string>();
            if (labels != null)
            {
                for (int i = 0; i < labels.Count; i++)
                {
                    AddUniqueTemplate(clean, labels[i]);
                }
            }
            _nativeTemplateLabels = clean;

            string current = (preferred ?? "").Trim();
            if (current == "默认轮廓切割") current = "";
            if (!clean.Contains(current))
            {
                current = (_selectedTemplate ?? "").Trim();
            }
            if (!clean.Contains(current))
            {
                current = (_config.NativeTemplate ?? "").Trim();
            }
            if (!clean.Contains(current))
            {
                current = clean.Count > 0 ? clean[0] : "";
            }
            _selectedTemplate = current;
            if (!string.IsNullOrEmpty(current))
            {
                _config.NativeTemplate = current;
            }
            if (string.IsNullOrEmpty(_selectedTemplate) && _directClickMode)
            {
                SetDirectClickMode(false, "template_empty");
            }
            RaiseTemplatesChanged();
        }

        public void SetSelectedTemplate(string name, bool persist)
        {
            string clean = (name ?? "").Trim();
            if (clean == "默认轮廓切割") clean = "";
            if (!string.IsNullOrEmpty(clean) && !_nativeTemplateLabels.Contains(clean))
            {
                _nativeTemplateLabels.Add(clean);
            }
            bool changed = (_selectedTemplate != clean || _config.NativeTemplate != clean);
            _selectedTemplate = clean;
            _config.NativeTemplate = clean;
            if (string.IsNullOrEmpty(clean) && _directClickMode)
            {
                SetDirectClickMode(false, "template_empty");
            }
            if (persist && changed)
            {
                _config.ActiveTemplate = "";
                _activeSchemeName = "";
                SaveTemplateConfigIfChanged();
                EmitLog("切换精雕模板：" + clean + "（已设为当前默认模板）");
                SetRunStatus("当前已使用精雕模板“" + clean + "”。点击“设起点并生成刀路”或按住触发键 + 左键点击图形直接生成。", STATUS_SUCCESS);
            }
            InvalidateOrRebuildPreview();
            RaiseTemplatesChanged();
            RaiseStateChanged();
        }

        public void UpdateMethodStatus()
        {
            MthChoicesResult res = ReadMthChoicesCached();
            if (!string.IsNullOrEmpty(res.HitPath) && MethodLibrary.ValidateMthFile(res.HitPath))
            {
                _activeMthPath = res.HitPath;
                _methodSummary = string.Format(
                    CultureInfo.InvariantCulture,
                    "已加载精雕模板库：{0}（{1} 个模板）",
                    res.HitPath,
                    res.Choices.Count);
                _methodStatusLevel = STATUS_SUCCESS;
            }
            else
            {
                _activeMthPath = "";
                _methodSummary = "未检测到精雕模板库 Method.mth，请在参数设置中手动选择。";
                _methodStatusLevel = STATUS_DANGER;
            }
        }

        public bool SyncFromMthIfChanged()
        {
            if (_busy || _closing) return false;
            string active = _activeMthPath;
            if (string.IsNullOrEmpty(active) || !MethodLibrary.ValidateMthFile(active)) return false;
            string stamp = BuildStampKey(active);
            if (stamp == null || stamp == _lastMthStampKey) return false;
            _lastMthStampKey = stamp;
            MthChoicesResult res = ReadMthChoicesCached();
            if (res.Choices.Count > 0)
            {
                ApplyNativeChoices(res.Choices);
                UpdateMethodStatus();
                InvalidateOrRebuildPreview();
                RaiseStateChanged();
                return true;
            }
            return false;
        }

        public void RebuildPreview()
        {
            string manual = (_selectedTemplate ?? "").Trim();
            Scheme scheme = FindScheme(_activeSchemeName);
            if (scheme == null && !string.IsNullOrEmpty(manual))
            {
                for (int i = 0; i < _schemes.Count; i++)
                {
                    if (_schemes[i].NativeTemplate == manual || _schemes[i].Name == manual)
                    {
                        scheme = _schemes[i];
                        break;
                    }
                }
            }

            if (!string.IsNullOrEmpty(manual))
            {
                List<string> candidates = MethodLibrary.GetMthCandidates(_library);
                TemplateDetailResult detail = MethodLibrary.ParseNativeTemplateDetailsWithSource(
                    manual,
                    candidates,
                    _library,
                    scheme,
                    delegate(string msg) { EmitLog(msg); },
                    true);
                if (detail != null && detail.Groups.Count > 0)
                {
                    string srcNote = "";
                    if (detail.SourceKind == "calibrated")
                    {
                        srcNote = string.IsNullOrEmpty(detail.CalibratedAt)
                            ? "（已从精雕实机核对）"
                            : ("（已从精雕实机核对：" + detail.CalibratedAt + "）");
                    }
                    _lastPreview = new JdpaintTemplatePreviewSnapshot(
                        JdpaintParameters.EXECUTION_NATIVE,
                        "当前精雕路径模板：" + manual,
                        "生成刀路时直接应用精雕模板“" + manual + "”并确定。" + srcNote,
                        detail.Groups);
                    RaisePreviewUpdated();
                    return;
                }
                if (scheme == null)
                {
                    _lastPreview = new JdpaintTemplatePreviewSnapshot(
                        JdpaintParameters.EXECUTION_NATIVE,
                        "当前精雕路径模板：" + manual,
                        "该模板由操作员从精雕现有模板中选择。生成刀路时直接使用精雕模板“" + manual + "”并点“确定”。",
                        new List<TemplateDetailGroup>());
                    RaisePreviewUpdated();
                    return;
                }
            }

            if (scheme == null)
            {
                _lastPreview = new JdpaintTemplatePreviewSnapshot(
                    JdpaintParameters.EXECUTION_NATIVE,
                    "尚未选择精雕模板",
                    "请从首页“精雕模板”快捷菜单直接选择模板；列表为空时点“刷新模板”。",
                    new List<TemplateDetailGroup>());
                RaisePreviewUpdated();
                return;
            }

            _lastPreview = BuildPreviewFromScheme(scheme, _library, manual);
            RaisePreviewUpdated();
        }

        public static JdpaintTemplatePreviewSnapshot BuildPreviewFromScheme(
            Scheme scheme,
            ToolLibrary library,
            string fallbackTemplateName)
        {
            ContourParameters c = scheme.Contour;
            ToolParameters t = scheme.Tool;
            CuttingParameters k = scheme.Cutting;
            PathParameters p = scheme.Path;
            Tool realTool = null;
            if (library != null)
            {
                try
                {
                    realTool = library.GetTool(t.GroupName, t.ToolName);
                }
                catch (ToolLibraryError ex)
                {
                    Trace.TraceInformation("BuildPreviewFromScheme tool lookup missed: " + ex.Message);
                    realTool = null;
                }
            }

            List<TemplateDetailGroup> groups = new List<TemplateDetailGroup>();
            groups.Add(new TemplateDetailGroup("1 轮廓切割", new KeyValuePair<string, string>[]
            {
                Kv("半径补偿", c.RadiusCompensation),
                Kv("表面高度", Mm(c.SurfaceHeight)),
                Kv("加工深度", Mm(c.MachiningDepth)),
                Kv("侧面角度", Deg(c.SideAngle)),
                Kv("加工余量", Mm(c.Allowance))
            }, 2));
            groups.Add(new TemplateDetailGroup("2 刀具参数", new KeyValuePair<string, string>[]
            {
                Kv("刀具组", t.GroupName),
                Kv("刀具", t.ToolName),
                Kv("刀具类型", realTool != null ? realTool.Group : "-"),
                Kv("名义直径", realTool != null ? Mm(realTool.ShankDiameter) : "-"),
                Kv("切削直径", realTool != null ? Mm(realTool.CuttingDiameter) : "-"),
                Kv("刀尖直径", realTool != null ? Mm(realTool.TipDiameter) : "-"),
                Kv("锥度角", realTool != null ? Deg(realTool.TaperAngle) : "-"),
                Kv("圆角半径", realTool != null ? Mm(realTool.CornerRadius) : "-"),
                Kv("逼近方式", t.ApproachMethod),
                Kv("加工精度", Mm(t.MachiningPrecision)),
                Kv("走刀方向", t.CuttingDirection),
                Kv("加工顺序", t.MachiningOrder)
            }, 2));
            groups.Add(new TemplateDetailGroup("3 切削用量", new KeyValuePair<string, string>[]
            {
                Kv("主轴转速", JdpaintParameters.FormatNumber(k.SpindleSpeed) + " r/min"),
                Kv("进给速度", JdpaintParameters.FormatNumber(k.FeedSpeed)),
                Kv("吃刀深度", Mm(k.CutDepth)),
                Kv("开槽深度", Mm(k.SlotDepth)),
                Kv("路径间距", Mm(k.PathSpacing)),
                Kv("下刀角度", Deg(k.RampingAngle)),
                Kv("进刀方式", k.RampingMode)
            }, 2));
            groups.Add(new TemplateDetailGroup("4 加工路径", new KeyValuePair<string, string>[]
            {
                Kv("半径补偿", p.RadiusCompensation),
                Kv("定义补偿值", p.DefineCompensation ? "是" : "否"),
                Kv("补偿值", Mm(p.CompensationValue)),
                Kv("保留曲线高度", p.RetainCurveHeight ? "是" : "否"),
                Kv("从下向上切割", p.CutFromBottom ? "是" : "否"),
                Kv("进刀方式", p.ApproachStyle),
                Kv("直线长度", Mm(p.ApproachLineLength)),
                Kv("圆弧半径", Mm(p.ApproachArcRadius)),
                Kv("圆弧角度", Deg(p.ApproachArcAngle)),
                Kv("计算失败时", p.ApproachFailure),
                Kv("进刀位置", p.ApproachPosition)
            }, 2));

            string tplName = !string.IsNullOrEmpty(scheme.NativeTemplate)
                ? scheme.NativeTemplate
                : (!string.IsNullOrEmpty(fallbackTemplateName) ? fallbackTemplateName : scheme.Name);
            return new JdpaintTemplatePreviewSnapshot(
                JdpaintParameters.EXECUTION_NATIVE,
                "当前精雕路径模板：" + tplName,
                "方案“" + scheme.Name + "”；生成刀路时直接使用精雕模板“" + tplName + "”并点“确定”。",
                groups);
        }

        private static KeyValuePair<string, string> Kv(string k, string v)
        {
            return new KeyValuePair<string, string>(k, v ?? "");
        }

        private static string Mm(double val)
        {
            return JdpaintParameters.FormatNumber(val) + " mm";
        }

        private static string Deg(double val)
        {
            return JdpaintParameters.FormatNumber(val) + " 度";
        }

    }
}
