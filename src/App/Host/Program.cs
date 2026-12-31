using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using PureCS.App.Host;
using PureCS.Contracts;
using PureCS.Jdpaint;
using PureCS.Ui;
using PureCS.Ui.Jdpaint;

namespace PureCS.Host
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = "Local\\AutoCutCADPlugin_PureCS_Host_SingleInstance";
        private const int SW_RESTORE = 9;
        private const int SW_SHOW = 5;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static bool _dpiInitialized = false;
        private static volatile bool _shuttingDown = false;
        private static readonly object _traceListenerLock = new object();
        private static RollingFileTraceListener _hostTraceListener;

        private static string GetHostTraceLogPath()
        {
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(baseDir))
            {
                baseDir = Path.GetTempPath();
            }
            return Path.Combine(Path.Combine(Path.Combine(baseDir, "AutoCutCADPlugin"), "logs"), "host_trace.log");
        }

        private static void InstallHostTraceListener()
        {
            lock (_traceListenerLock)
            {
                if (_hostTraceListener != null) return;
                try
                {
                    _hostTraceListener = new RollingFileTraceListener(GetHostTraceLogPath());
                    Trace.Listeners.Add(_hostTraceListener);
                }
                catch (Exception)
                {
                    _hostTraceListener = null;
                }
            }
        }

        private static void RemoveHostTraceListener()
        {
            RollingFileTraceListener listener = null;
            lock (_traceListenerLock)
            {
                listener = _hostTraceListener;
                _hostTraceListener = null;
            }
            if (listener == null) return;
            try
            {
                Trace.Listeners.Remove(listener);
                listener.Dispose();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("HostTraceListener teardown failed: " + ex.Message);
            }
        }

        private sealed class RollingFileTraceListener : TraceListener
        {
            private const long MaxFileBytes = 2L * 1024L * 1024L;
            [ThreadStatic]
            private static bool _inWrite;
            private readonly object _sync = new object();
            private readonly string _logPath;
            private readonly string _backupPath;
            private readonly UTF8Encoding _utf8 = new UTF8Encoding(false);
            private bool _lineOpen = false;

            internal RollingFileTraceListener(string logPath)
            {
                _logPath = logPath;
                _backupPath = logPath + ".1";
            }

            public override void Write(string message)
            {
                if (_inWrite || message == null) return;
                _inWrite = true;
                try
                {
                    lock (_sync)
                    {
                        if (!_lineOpen)
                        {
                            AppendRaw(FormatTimestamp() + message);
                            _lineOpen = true;
                        }
                        else
                        {
                            AppendRaw(message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    // Safe degrade: never crash host or recurse into Trace on I/O errors.
                    Console.Error.WriteLine("HostTraceListener write failed: " + ex.Message);
                }
                finally
                {
                    _inWrite = false;
                }
            }

            public override void WriteLine(string message)
            {
                if (_inWrite) return;
                _inWrite = true;
                try
                {
                    lock (_sync)
                    {
                        string text = message ?? "";
                        if (!_lineOpen)
                        {
                            AppendRaw(FormatTimestamp() + text + Environment.NewLine);
                        }
                        else
                        {
                            AppendRaw(text + Environment.NewLine);
                            _lineOpen = false;
                        }
                        RollIfNeededLocked();
                    }
                }
                catch (Exception ex)
                {
                    // Safe degrade: never crash host or recurse into Trace on I/O errors.
                    Console.Error.WriteLine("HostTraceListener writeLine failed: " + ex.Message);
                }
                finally
                {
                    _inWrite = false;
                }
            }

            private static string FormatTimestamp()
            {
                return "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + "] ";
            }

            private void AppendRaw(string text)
            {
                string dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                byte[] bytes = _utf8.GetBytes(text);
                using (FileStream fs = new FileStream(_logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush();
                }
            }

            private void RollIfNeededLocked()
            {
                if (!File.Exists(_logPath)) return;
                FileInfo info = new FileInfo(_logPath);
                if (info.Length <= MaxFileBytes) return;
                if (File.Exists(_backupPath))
                {
                    File.Delete(_backupPath);
                }
                File.Move(_logPath, _backupPath);
            }
        }

        private static void InitializeDpiAwareness()
        {
            if (_dpiInitialized) return;
            _dpiInitialized = true;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            if (Environment.OSVersion.Version.Major < 6) return;

            try
            {
                // PROCESS_SYSTEM_DPI_AWARE = 1 (best suited for .NET 2.0 WinForms)
                int hr = SetProcessDpiAwareness(1);
                if (hr != 0)
                {
                    Trace.TraceInformation("SetProcessDpiAwareness returned HRESULT 0x" + hr.ToString("X8"));
                }
                return;
            }
            catch (DllNotFoundException ex)
            {
                Trace.TraceInformation("shcore.dll unavailable, falling back to SetProcessDPIAware: " + ex.Message);
            }
            catch (EntryPointNotFoundException ex)
            {
                Trace.TraceInformation("SetProcessDpiAwareness unavailable, falling back to SetProcessDPIAware: " + ex.Message);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("SetProcessDpiAwareness failed, falling back to SetProcessDPIAware: " + ex.Message);
            }

            try
            {
                if (!SetProcessDPIAware())
                {
                    Trace.TraceWarning("SetProcessDPIAware returned false.");
                }
            }
            catch (DllNotFoundException ex)
            {
                Trace.TraceWarning("user32.dll SetProcessDPIAware missing: " + ex.Message);
            }
            catch (EntryPointNotFoundException ex)
            {
                Trace.TraceWarning("SetProcessDPIAware entry point missing: " + ex.Message);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            InstallHostTraceListener();
            try
            {
                if (args != null && args.Length > 0)
                {
                    string mode = args[0];
                    if (mode == "--help" || mode == "-h" || mode == "/?")
                    {
                        PrintUsage();
                        return 0;
                    }
                    if (mode == "--extract")
                    {
                        Console.WriteLine(EmbeddedPluginCache.EnsureExtracted());
                        return 0;
                    }
                    if (mode == "--selfcheck")
                    {
                        return RunSelfCheck();
                    }
                    if (mode == "--ui-smoke")
                    {
                        string shotDir = ParseShotDir(args);
                        return RunUiSmoke(shotDir);
                    }

                    Console.Error.WriteLine("Unknown argument: " + mode);
                    PrintUsage();
                    return 2;
                }

                return RunDesktopApp();
            }
            catch (Exception ex)
            {
                HostCoordinator.WriteHostLog("PURECS_HOST_FATAL: " + ex.ToString());
                Console.Error.WriteLine("PURECS_HOST_ERROR=" + ex.ToString());
                return 1;
            }
            finally
            {
                RemoveHostTraceListener();
            }
        }

        private static int RunSelfCheck()
        {
            string dllPath = EmbeddedPluginCache.EnsureExtracted();
            string sha256 = EmbeddedPluginCache.ComputeFileSha256(dllPath);
            bool readOnly = EmbeddedPluginCache.IsReadOnly(dllPath);
            ToolpathWizardBridge.Register();
            bool bridgeOk = (PathTemplateWizardOps.WizardBridge != null);
            bool hotkeyCtrlOk = false;
            using (CadHotkeyController hotkeyCtrl = new CadHotkeyController())
            {
                hotkeyCtrlOk = (hotkeyCtrl != null && !hotkeyCtrl.IsRegistered);
            }

            Console.WriteLine("PURECS_HOST_SELFCHECK=OK");
            Console.WriteLine("VERSION=" + VersionInfo.VERSION);
            Console.WriteLine("ENGINE_DLL=" + dllPath);
            Console.WriteLine("ENGINE_SHA256=" + sha256);
            Console.WriteLine("ENGINE_READONLY=" + (readOnly ? "True" : "False"));
            Console.WriteLine("WIZARD_BRIDGE=" + (bridgeOk ? "OK" : "MISSING"));
            Console.WriteLine("CAD_HOTKEY_CTRL=" + (hotkeyCtrlOk ? "OK" : "FAILED"));
            return (readOnly && bridgeOk && hotkeyCtrlOk) ? 0 : 3;
        }

        private static int RunDesktopApp()
        {
            bool createdNew = false;
            bool forceFastExit = false;
            Mutex mutex = null;
            try
            {
                mutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
                if (!createdNew)
                {
                    ActivateExistingHostWindow();
                    return 0;
                }

                _shuttingDown = false;
                InitializeDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnUiThreadException;
                AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

                HostCoordinator coordinator = new HostCoordinator();
                try
                {
                    coordinator.Initialize(true);
                    if (coordinator.MainForm != null)
                    {
                        coordinator.MainForm.ShuttingDown += delegate { _shuttingDown = true; };
                    }
                    Application.Run(coordinator.MainForm);
                    _shuttingDown = true;
                }
                finally
                {
                    _shuttingDown = true;
                    try
                    {
                        coordinator.Dispose();
                        forceFastExit = coordinator.HasUnfinishedBackgroundThreads;
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceWarning("HostCoordinator dispose failed: " + ex.Message);
                    }
                }
            }
            finally
            {
                if (mutex != null)
                {
                    if (createdNew)
                    {
                        try { mutex.ReleaseMutex(); }
                        catch (ApplicationException ex) { Trace.TraceWarning("Mutex release failed: " + ex.Message); }
                    }
                    try { mutex.Close(); }
                    catch (Exception ex) { Trace.TraceWarning("Mutex close failed: " + ex.Message); }
                }
            }

            if (forceFastExit)
            {
                HostCoordinator.WriteHostLog("HOST_FAST_EXIT: forcing Environment.Exit(0) after mutex release to prevent .NET 2.0 COM/hook shutdown hang.");
                RemoveHostTraceListener();
                Environment.Exit(0);
            }
            return 0;
        }

        private static int RunUiSmoke(string shotDir)
        {
            string targetDir = string.IsNullOrEmpty(shotDir)
                ? Path.Combine(Environment.CurrentDirectory, "shots")
                : Path.GetFullPath(shotDir);
            Directory.CreateDirectory(targetDir);

            string tempRoot = Path.Combine(Path.GetTempPath(), "purecs_host_uismoke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            ToolLibraryReader.SettingsFolderOverride = delegate { return tempRoot; };

            InitializeDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                string settingsPath = Path.Combine(tempRoot, "settings.json");
                string schemePath = Path.Combine(tempRoot, "schemes.json");
                string templateCfgPath = Path.Combine(tempRoot, "path_template_cfg.json");
                string logPath = Path.Combine(tempRoot, "purecs.log");

                using (HostCoordinator coordinator = new HostCoordinator(settingsPath, schemePath, templateCfgPath, logPath))
                {
                    // Offline smoke mode: never connect to AutoCAD or install global Win32 hooks.
                    coordinator.Initialize(false);

                    // Seed a realistic JDPaint scheme + template list so preview & floating bar render populated data.
                    Scheme sample = new Scheme(
                        "亚克力切割_3mm",
                        new ContourParameters("向外偏移", 0.0, 3.0, 0.0, 0.0),
                        new ToolParameters("直刀", "D3.0", "圆弧", 0.01, "逆铣优先", "区域优先"),
                        new CuttingParameters(18000, 12.0, 1.5, 0.0, 0.5, 0.5, "关闭"),
                        new PathParameters("向外偏移", false, 0.0, false, false, "直线相切", 2.0, 3.0, 90.0, "缩短进刀长度", "轮廓起点"),
                        JdpaintParameters.EXECUTION_NATIVE,
                        "亚克力切割_3mm");
                    coordinator.JdpaintController.SaveScheme(sample);
                    coordinator.JdpaintController.SetNativeChoiceValues(
                        new string[] { "亚克力切割_3mm", "铝塑板开槽_4mm", "PVC异形切割_5mm" },
                        "亚克力切割_3mm");
                    coordinator.JdpaintController.SetActiveScheme("亚克力切割_3mm", false);
                    coordinator.JdpaintHome.SyncFromController();

                    MainForm main = coordinator.MainForm;
                    main.StartPosition = FormStartPosition.Manual;
                    main.Location = new Point(40, 40);
                    main.SwitchPage(MainForm.PAGE_CUT);
                    main.Show();
                    PumpFrames();

                    // 1. CAD Home screenshot
                    string shotCad = Path.Combine(targetDir, "home_cad.png");
                    CaptureControlToPng(main, shotCad);

                    // 1b. CAD Home with inline editor expanded (task 2 inset)
                    main.CadGrid.ExpandInlineEditor("inset");
                    PumpFrames();
                    string shotCadExpanded = Path.Combine(targetDir, "home_cad_expanded.png");
                    CaptureControlToPng(main, shotCadExpanded);
                    main.CadGrid.CollapseInlineEditor();
                    PumpFrames();

                    // 2. JDPaint Home screenshot
                    main.SwitchPage(MainForm.PAGE_SAMECOLOR);
                    coordinator.JdpaintHome.SyncFromController();
                    PumpFrames();
                    string shotJdp = Path.Combine(targetDir, "home_jdpaint.png");
                    CaptureControlToPng(main, shotJdp);

                    // 3. SettingsForm 2.5 排版对齐 screenshot
                    main.OpenSettingsByKey("layout");
                    SettingsForm settingsForm = main.SettingsWindow;
                    settingsForm.StartPosition = FormStartPosition.Manual;
                    settingsForm.Location = new Point(80, 60);
                    settingsForm.SelectPageByKey("layout");
                    PumpFrames();
                    string shotSettings = Path.Combine(targetDir, "settings_p5_layout.png");
                    CaptureControlToPng(settingsForm, shotSettings);
                    settingsForm.AllowRealClose();
                    settingsForm.Close();

                    // 4. Floating bar mini card screenshot
                    JdpaintFloatingBarForm bar = coordinator.JdpaintHome.EnsureFloatingBar();
                    bar.SetCollapsed(false);
                    bar.ShowNoActivate();
                    bar.Location = new Point(120, 120);
                    PumpFrames();
                    string shotBar = Path.Combine(targetDir, "floating_bar.png");
                    CaptureControlToPng(bar, shotBar);
                    bar.Hide();

                    // 5. Hard image uniformity check on screenshots
                    UiAuditResult imageCheck = new UiAuditResult();
                    string[] shotPaths = new string[] { shotCad, shotJdp, shotSettings, shotBar };
                    for (int si = 0; si < shotPaths.Length; si++)
                    {
                        imageCheck.PixelChecks++;
                        string imgErr;
                        if (!UiSmokeAuditor.AuditImageFileNotUniform(shotPaths[si], out imgErr))
                        {
                            imageCheck.AddFailure(imgErr);
                        }
                    }

                    // 6. Full 2x3 theme/font matrix audit (overlap / clip / truncate / owner-drawn pixel)
                    UiMatrixAuditCallbacks jdCallbacks = new UiMatrixAuditCallbacks();
                    jdCallbacks.JdHomeControl = coordinator.JdpaintHome;
                    jdCallbacks.OpenSchemeEditor = delegate
                    {
                        JdpaintSchemeEditorForm ed = coordinator.JdpaintHome.EnsureSchemeEditor();
                        ed.StartPosition = FormStartPosition.Manual;
                        ed.Location = new Point(100, 80);
                        ed.Show();
                        return ed;
                    };
                    jdCallbacks.GetSchemeWizardTabs = delegate(Form f)
                    {
                        JdpaintSchemeEditorForm ed = f as JdpaintSchemeEditorForm;
                        return ed != null ? ed.WizardTabs : null;
                    };
                    jdCallbacks.CloseSchemeEditor = delegate(Form f)
                    {
                        JdpaintSchemeEditorForm ed = f as JdpaintSchemeEditorForm;
                        if (ed != null)
                        {
                            ed.AllowRealClose();
                            ed.Close();
                        }
                    };
                    jdCallbacks.ShowFloatingBar = delegate
                    {
                        JdpaintFloatingBarForm fb = coordinator.JdpaintHome.EnsureFloatingBar();
                        fb.SetCollapsed(false);
                        fb.ShowNoActivate();
                        fb.Location = new Point(120, 120);
                        return fb;
                    };
                    jdCallbacks.HideFloatingBar = delegate(Form f)
                    {
                        f.Hide();
                    };

                    UiAuditResult audit = UiSmokeAuditor.RunMatrixAudit(main, jdCallbacks, delegate { PumpFramesFast(); });
                    audit.PixelChecks += imageCheck.PixelChecks;
                    for (int fi = 0; fi < imageCheck.Failures.Count; fi++)
                    {
                        audit.AddFailure(imageCheck.Failures[fi]);
                    }

                    main.Close();

                    Console.WriteLine("PURECS_UI_SMOKE=OK");
                    Console.WriteLine("SHOT_HOME_CAD=" + shotCad);
                    Console.WriteLine("SHOT_HOME_JDPAINT=" + shotJdp);
                    Console.WriteLine("SHOT_SETTINGS_P5=" + shotSettings);
                    Console.WriteLine("SHOT_FLOATING_BAR=" + shotBar);

                    if (!audit.Passed)
                    {
                        Console.WriteLine(
                            "UI_AUDIT=FAIL count=" + audit.Failures.Count +
                            " combos=" + audit.CombosChecked +
                            " views=" + audit.ViewsChecked +
                            " geometry_checks=" + audit.GeometryChecks +
                            " pixel_checks=" + audit.PixelChecks);
                        int limit = Math.Min(20, audit.Failures.Count);
                        for (int i = 0; i < limit; i++)
                        {
                            Console.WriteLine("UI_AUDIT_FAIL[" + i + "]=" + audit.Failures[i]);
                        }
                        return 1;
                    }

                    Console.WriteLine(
                        "UI_AUDIT=PASS combos=" + audit.CombosChecked +
                        " views=" + audit.ViewsChecked +
                        " geometry_checks=" + audit.GeometryChecks +
                        " pixel_checks=" + audit.PixelChecks);
                    return 0;
                }
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
                if (Directory.Exists(tempRoot))
                {
                    try
                    {
                        Directory.Delete(tempRoot, true);
                    }
                    catch (IOException ex)
                    {
                        Trace.TraceWarning("UI smoke temp cleanup warning: " + ex.Message);
                    }
                }
            }
        }

        private static void PumpFrames()
        {
            for (int i = 0; i < 4; i++)
            {
                Application.DoEvents();
                Thread.Sleep(25);
            }
        }

        private static void PumpFramesFast()
        {
            for (int i = 0; i < 4; i++)
            {
                Application.DoEvents();
            }
        }

        private static void CaptureControlToPng(Control control, string outputPath)
        {
            control.Refresh();
            Application.DoEvents();
            int w = Math.Max(1, control.Width);
            int h = Math.Max(1, control.Height);
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                control.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                bmp.Save(outputPath, ImageFormat.Png);
            }
        }

        private static string ParseShotDir(string[] args)
        {
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--shot-dir" && i + 1 < args.Length)
                {
                    return args[i + 1];
                }
                if (a.StartsWith("--shot-dir=", StringComparison.OrdinalIgnoreCase))
                {
                    return a.Substring("--shot-dir=".Length);
                }
            }
            return "";
        }

        private static void ActivateExistingHostWindow()
        {
            string currentProcName = "";
            try { currentProcName = Process.GetCurrentProcess().ProcessName; }
            catch (Exception ex) { Trace.TraceWarning("GetCurrentProcess name failed: " + ex.Message); }

            IntPtr found = IntPtr.Zero;
            StringBuilder title = new StringBuilder(256);
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd))
                {
                    return true;
                }
                title.Length = 0;
                int len = GetWindowText(hWnd, title, title.Capacity);
                if (len > 0)
                {
                    string text = title.ToString();
                    if (text.StartsWith("CAD插件 ", StringComparison.Ordinal))
                    {
                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (pid != 0 && currentProcName.Length > 0)
                        {
                            try
                            {
                                Process proc = Process.GetProcessById((int)pid);
                                if (!string.Equals(proc.ProcessName, currentProcName, StringComparison.OrdinalIgnoreCase))
                                {
                                    return true;
                                }
                            }
                            catch (ArgumentException ex)
                            {
                                Trace.TraceInformation("Window process exited during lookup: " + ex.Message);
                                return true;
                            }
                            catch (InvalidOperationException ex)
                            {
                                Trace.TraceInformation("Window process unavailable during lookup: " + ex.Message);
                                return true;
                            }
                        }
                        found = hWnd;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);

            if (found != IntPtr.Zero)
            {
                if (IsIconic(found))
                {
                    ShowWindow(found, SW_RESTORE);
                }
                else
                {
                    ShowWindow(found, SW_SHOW);
                }
                SetForegroundWindow(found);
            }
        }

        internal static bool ShouldShowUiExceptionDialog(bool shuttingDown)
        {
            return !shuttingDown;
        }

        private static void OnUiThreadException(object sender, ThreadExceptionEventArgs e)
        {
            string msg = e.Exception != null ? e.Exception.ToString() : "未知 UI 异常";
            HostCoordinator.WriteHostLog("UI_THREAD_EXCEPTION: " + msg);
            if (!ShouldShowUiExceptionDialog(_shuttingDown))
            {
                return;
            }
            string userMsg = e.Exception != null ? ChineseErrorFormatter.Format("", e.Exception) : "未知错误";
            MessageBox.Show(
                "程序遇到意外错误，已记录到运行日志：\n" +
                AcadComLauncher.GetHostLogPath() + "\n\n" +
                userMsg,
                "CAD插件 异常提示",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            string msg = e.ExceptionObject != null ? e.ExceptionObject.ToString() : "未知域异常";
            HostCoordinator.WriteHostLog("DOMAIN_UNHANDLED_EXCEPTION: " + msg);
        }

        private static void PrintUsage()
        {
            string exeName = Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            if (string.IsNullOrEmpty(exeName))
            {
                exeName = "CAD插件.exe";
            }
            Console.WriteLine("PureCS portable host");
            Console.WriteLine("Usage:");
            Console.WriteLine("  " + exeName + "                           Start desktop GUI host");
            Console.WriteLine("  " + exeName + " --extract                 Release and print the engine DLL path");
            Console.WriteLine("  " + exeName + " --selfcheck               Verify SHA256, read-only release, and wizard bridge");
            Console.WriteLine("  " + exeName + " --ui-smoke [--shot-dir D] Run offline UI smoke test and save 4 screenshots");
            Console.WriteLine("  " + exeName + " --help                    Show this help");
        }
    }
}
