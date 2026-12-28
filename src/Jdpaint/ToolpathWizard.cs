using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:210-250 (control reading pair)
    public struct ControlReading
    {
        public readonly string Source;
        public readonly string Text;

        public ControlReading(string source, string text)
        {
            Source = source ?? string.Empty;
            Text = text ?? string.Empty;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:216-247 (_control_readings return)
    public sealed class ControlReadingsResult
    {
        public readonly List<ControlReading> Readings;
        public readonly IntPtr Edit;

        public ControlReadingsResult(List<ControlReading> readings, IntPtr edit)
        {
            Readings = readings ?? new List<ControlReading>();
            Edit = edit;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_consts.py:41-49 (IToolpathWizardBridge impl)
    /// <summary>
    /// Concrete bridge connecting PathTemplateWizardOps to ToolpathWizard.
    /// </summary>
    public sealed class ToolpathWizardBridge : IToolpathWizardBridge
    {
        private static readonly ToolpathWizardBridge _instance = new ToolpathWizardBridge();

        public static ToolpathWizardBridge Instance { get { return _instance; } }

        // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:20-34 (bridge registration)
        public static void Register()
        {
            PathTemplateWizardOps.WizardBridge = _instance;
        }

        public string PageContour
        {
            get { return ToolpathWizardConsts.PAGE_CONTOUR; }
        }

        public int WizardFinishId
        {
            get { return ToolpathWizardConsts.WIZARD_FINISH_ID; }
        }

        public IntPtr FindOpenWizard(WindowInfo window)
        {
            return ToolpathWizardSession.FindOpenWizard(window);
        }

        public IToolpathWizardSession CreateWizardSession(WindowInfo window, IntPtr wizardDialog)
        {
            return new WizardSession(window, wizardDialog);
        }

        public void ApplySchemeUntilConfirmation(IToolpathWizardSession session, Scheme scheme, ToolLibrary library)
        {
            WizardSession concrete = session as WizardSession;
            if (concrete == null)
            {
                throw new ToolpathWizardError("路径向导会话类型无效，必须为 WizardSession。");
            }
            ToolpathWizardPages.ApplySchemeUntilConfirmation(concrete, scheme, library);
        }

        public Dictionary<string, object> ReadAllWizardPages(IToolpathWizardSession session, ToolLibrary library, double timeout)
        {
            WizardSession concrete = session as WizardSession;
            if (concrete == null)
            {
                throw new ToolpathWizardError("路径向导会话类型无效，必须为 WizardSession。");
            }
            List<WizardPageSection> sections = ToolpathWizardPages.ReadAllWizardPages(concrete, library, timeout);
            return ToolpathWizardPages.ToBridgeDictionary(sections);
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:1-1039 (Part 1)
    /// <summary>
    /// Contour-toolpath wizard control for JDPaint 5.21.
    /// Never saves the drawing.
    /// </summary>
    public static partial class ToolpathWizard
    {
        private delegate string ControlTextReader(IntPtr hwnd);

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:69-71 (_sleep_or_cancel)
        public static void SleepOrCancel(double seconds)
        {
            if (JdpaintCancelState.Sleep(seconds))
            {
                throw new JdpaintCancelledException("用户中断了精雕任务");
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:74-154 (open_wizard)
        public static WizardSession OpenWizard(WindowInfo window)
        {
            IntPtr existing = ToolpathWizardSession.FindOpenWizard(window);
            if (existing != IntPtr.Zero)
            {
                throw new ToolpathWizardError("精雕已经打开了路径向导，请先取消后再开始。");
            }
            try
            {
                bool mainReady = Win32Input.WaitUntil(
                    delegate { return Win32Input.IsEnabled(window.Main); },
                    5.0,
                    0.05,
                    "精雕主窗口仍被其他对话框占用。",
                    false);
                if (!mainReady)
                {
                    throw new ToolpathWizardError("精雕主窗口仍被其他对话框占用。 请先关闭精雕中的其他对话框。");
                }
            }
            catch (JdpaintCancelledException)
            {
                throw;
            }
            catch (ToolpathWizardError)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(error.Message + " 请先关闭精雕中的其他对话框。", error);
            }
            if (!Win32Input.IsEnabled(window.Main))
            {
                throw new ToolpathWizardError("精雕主窗口当前不可用，请先关闭其他对话框。");
            }
            Win32Input.EnsureSameDrawing(window);
            Dictionary<IntPtr, bool> before = new Dictionary<IntPtr, bool>();
            List<IntPtr> initialDialogs = ToolpathWizardSession.VisibleDialogs(window, null);
            for (int i = 0; i < initialDialogs.Count; i++)
            {
                before[initialDialogs[i]] = true;
            }
            Win32Input.ActivateWindow(window.Main);
            if (!Win32Input.WaitModifiersReleased(1.0))
            {
                throw new ToolpathWizardError(
                    "检测到 Ctrl/Alt/Shift 仍被按住，为避免组合键串键已停止打开路径向导。请松开修饰键后重试。");
            }
            Win32Input.SendHotkey(Win32Defs.VK_MENU, (ushort)'P', 0.05);
            Win32Input.SendVirtualKey(Win32Defs.VK_HOME, 0.05);
            Win32Input.SendVirtualKey(Win32Defs.VK_RETURN, 0.05);
            IntPtr dialog = IntPtr.Zero;
            try
            {
                bool found = Win32Input.WaitUntil(
                    delegate
                    {
                        List<IntPtr> current = ToolpathWizardSession.VisibleDialogs(window, null);
                        for (int i = 0; i < current.Count; i++)
                        {
                            IntPtr candidate = current[i];
                            if (before.ContainsKey(candidate))
                            {
                                continue;
                            }
                            if (Win32Input.WindowText(candidate) == ToolpathWizardConsts.PAGE_CONTOUR)
                            {
                                dialog = candidate;
                                return true;
                            }
                        }
                        return false;
                    },
                    ToolpathWizardConsts.WIZARD_OPEN_TIMEOUT,
                    0.03,
                    "打开精雕路径向导超时。",
                    false);
                if (!found)
                {
                    throw new WindowError("打开精雕路径向导超时。");
                }
            }
            catch (JdpaintCancelledException)
            {
                throw;
            }
            catch (Exception error)
            {
                IntPtr fallbackExisting = IntPtr.Zero;
                try
                {
                    fallbackExisting = ToolpathWizardSession.FindOpenWizard(window);
                }
                catch (Exception findEx)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.open_fallback", findEx);
                    fallbackExisting = IntPtr.Zero;
                }
                if (fallbackExisting != IntPtr.Zero)
                {
                    dialog = fallbackExisting;
                }
                else
                {
                    List<string> titles = new List<string>();
                    try
                    {
                        List<IntPtr> openDialogs = ToolpathWizardSession.VisibleDialogs(window, null);
                        for (int i = 0; i < openDialogs.Count; i++)
                        {
                            string title = Win32Input.WindowText(openDialogs[i]);
                            if (!string.IsNullOrEmpty(title) && !titles.Contains(title))
                            {
                                titles.Add(title);
                            }
                        }
                    }
                    catch (Exception titleEx)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.open_titles", titleEx);
                    }
                    string state = Win32Input.IsEnabled(window.Main) ? "可用" : "被占用";
                    string titleText = titles.Count > 0 ? string.Join("、", titles.ToArray()) : "无";
                    throw new ToolpathWizardError(
                        string.Format(
                            "{0} 精雕主窗口当前{1}；已打开的对话框：{2}。" +
                            "请确认图纸已经打开，并关闭其他对话框后重试。" +
                            "如果精雕中没有选中任何图形，路径向导也不会弹出，" +
                            "请先框选或点选要加工的图形，再点本程序的按钮。",
                            error.Message, state, titleText),
                        error);
                }
            }
            WizardSession session = new WizardSession(window, dialog);
            try
            {
                using (new ComInitialization())
                {
                    ToolpathWizardSession.WaitForParameterPage(
                        dialog, ToolpathWizardConsts.PAGE_CONTOUR, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT);
                    ToolpathWizardPages.EnsureContourMethod(session);
                    RequiredControl(session, ToolpathWizardConsts.RADIUS_COMPENSATION_ID, "ComboBox", null);
                    RequiredControl(session, ToolpathWizardConsts.SURFACE_HEIGHT_ID, "ComboBox", null);
                    RequiredControl(session, ToolpathWizardConsts.MACHINING_DEPTH_ID, "ComboBox", null);
                    RequiredControl(session, ToolpathWizardConsts.SIDE_ANGLE_ID, "ComboBox", null);
                    RequiredControl(session, ToolpathWizardConsts.ALLOWANCE_ID, "ComboBox", null);
                }
            }
            catch (Exception)
            {
                try
                {
                    session.Cancel();
                }
                catch (Exception cancelEx)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.open_cancel", cancelEx);
                }
                throw;
            }
            return session;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:156-168 (required_control)
        public static IntPtr RequiredControl(
            WizardSession session,
            int controlId,
            string classFilter,
            bool? enabled)
        {
            IntPtr dialog = session.Dialog;
            if (!Win32Defs.IsWindow(dialog))
            {
                throw new ToolpathWizardError("精雕路径向导已经关闭。");
            }
            try
            {
                return Win32Input.FindControl(dialog, controlId, classFilter, enabled, true);
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(
                    string.Format("精雕页面缺少控件 {0}：{1}", controlId, error.Message), error);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:171-188 (_current_value)
        public static string CurrentValue(IntPtr control, string label)
        {
            try
            {
                string value = Accessibility.ControlValue(control);
                if (!string.IsNullOrEmpty(Normalized(value)))
                {
                    return value;
                }
                IntPtr edit = Win32Input.FindVisibleChildEdit(control);
                if (edit != IntPtr.Zero)
                {
                    value = Accessibility.ControlValue(edit);
                    if (!string.IsNullOrEmpty(Normalized(value)))
                    {
                        return value;
                    }
                    value = Win32Input.WindowText(edit);
                    if (!string.IsNullOrEmpty(Normalized(value)))
                    {
                        return value;
                    }
                }
                return value ?? string.Empty;
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(
                    string.Format("无法读取{0}当前值：{1}", label, error.Message), error);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:191-192 (_normalized)
        public static string Normalized(string value)
        {
            return Win32Input.NormalizeText(value);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:195-205 (_wait_text_value)
        public static string WaitTextValue(IntPtr control, string expected, string label, double timeout)
        {
            string wanted = Normalized(expected);
            string actual = string.Empty;
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                actual = CurrentValue(control, label);
                if (Normalized(actual) == wanted)
                {
                    return actual;
                }
                SleepOrCancel(0.03);
            }
            throw new ToolpathWizardError(
                string.Format("{0}读回不一致：期望“{1}”，实际“{2}”。", label, expected, actual));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:208-212 (_read_text)
        private static ControlReading ReadText(IntPtr control, string source, ControlTextReader reader)
        {
            try
            {
                return new ControlReading(source, reader(control) ?? string.Empty);
            }
            catch (Exception error)
            {
                return new ControlReading(source, "<读取失败：" + error.Message + ">");
            }
        }

        private static string ReadWinText(IntPtr hwnd)
        {
            try
            {
                return Win32Input.MessageText(hwnd);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.read_win_text", ex);
                return Win32Input.WindowText(hwnd);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:215-244 (_control_readings)
        public static ControlReadingsResult ControlReadings(IntPtr control)
        {
            bool isCombo;
            try
            {
                isCombo = Win32Input.ClassName(control) == "ComboBox";
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.readings_cls", ex);
                isCombo = false;
            }
            string prefix = isCombo ? "下拉框" : "输入框";
            List<ControlReading> readings = new List<ControlReading>();
            readings.Add(ReadText(control, prefix + "MSAA", Accessibility.ControlValue));
            readings.Add(ReadText(control, prefix + "文本", ReadWinText));
            IntPtr edit = IntPtr.Zero;
            if (isCombo)
            {
                try
                {
                    edit = Win32Input.FindVisibleChildEdit(control);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.readings_edit", ex);
                    edit = IntPtr.Zero;
                }
            }
            if (edit != IntPtr.Zero)
            {
                readings.Add(ReadText(edit, "编辑框MSAA", Accessibility.ControlValue));
                readings.Add(ReadText(edit, "编辑框文本", ReadWinText));
            }
            return new ControlReadingsResult(readings, edit);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:247-255 (_matching_number_reading)
        public static ControlReading? MatchingNumberReading(IList<ControlReading> readings, double expected)
        {
            if (readings == null)
            {
                return null;
            }
            for (int i = 0; i < readings.Count; i++)
            {
                try
                {
                    if (Win32Input.NumbersEqual(Win32Input.ParseNumber(readings[i].Text), expected, 1e-6))
                    {
                        return readings[i];
                    }
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.match_number", ex);
                }
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:258-278 (_readings_all_match)
        public static bool ReadingsAllMatch(IList<ControlReading> readings, double expected)
        {
            if (readings == null)
            {
                return false;
            }
            bool matched = false;
            for (int i = 0; i < readings.Count; i++)
            {
                string text = readings[i].Text;
                if (string.IsNullOrEmpty(text) || text.StartsWith("<读取失败", StringComparison.Ordinal))
                {
                    continue;
                }
                double number;
                try
                {
                    number = Win32Input.ParseNumber(text);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.all_match_parse", ex);
                    return false;
                }
                if (!Win32Input.NumbersEqual(number, expected, 1e-6))
                {
                    return false;
                }
                matched = true;
            }
            return matched;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:281-292 (_readings_all_text_match)
        public static bool ReadingsAllTextMatch(IList<ControlReading> readings, string expected)
        {
            if (readings == null)
            {
                return false;
            }
            string wanted = Normalized(expected);
            bool matched = false;
            for (int i = 0; i < readings.Count; i++)
            {
                string text = readings[i].Text;
                if (string.IsNullOrEmpty(text) || text.StartsWith("<读取失败", StringComparison.Ordinal))
                {
                    continue;
                }
                if (Normalized(text) != wanted)
                {
                    return false;
                }
                matched = true;
            }
            return matched;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:295-301 (_ensure_page_unchanged)
        public static void EnsurePageUnchanged(WizardSession session, string title, string label)
        {
            string current = Win32Input.WindowText(session.Dialog);
            if (current != title)
            {
                throw new ToolpathWizardError(
                    string.Format(
                        "{0}写入期间精雕参数页发生了变化（原页面“{1}”，现在“{2}”），已停止，避免参数写入错误的页面。",
                        label, title, string.IsNullOrEmpty(current) ? "已关闭" : current));
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:304-328 (_try_message_number)
        public static string TryMessageNumber(WizardSession session, IntPtr control, double value, string label)
        {
            try
            {
                IntPtr target;
                IntPtr parent;
                bool isCombo;
                Win32Input.MessageTarget(control, out target, out parent, out isCombo);
                if (Win32Input.ClassName(target) != "Edit")
                {
                    return null;
                }
                string text = JdpaintParameters.FormatNumber(value);
                if (!Win32Input.MessageSetText(target, text))
                {
                    return null;
                }
                Win32Input.NotifyTextChanged(isCombo ? control : target, parent, isCombo);
                try
                {
                    WaitAllNumberValueStable(control, value, label, 1.0, 0.15);
                    return text;
                }
                catch (ToolpathWizardError)
                {
                    return null;
                }
            }
            catch (Exception error)
            {
                ToolpathWizardSession.Trace(string.Format("精雕参数 {0} 消息通道不可用：{1}", label, error.Message));
                return null;
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:331-383 (_try_clipboard_number)
        public static string TryClipboardNumber(
            WizardSession session,
            IntPtr control,
            double value,
            string label,
            IntPtr target)
        {
            IntPtr resolvedTarget = target;
            if (resolvedTarget == IntPtr.Zero)
            {
                try
                {
                    if (Win32Input.ClassName(control) == "ComboBox")
                    {
                        IntPtr edit = Win32Input.FindVisibleChildEdit(control);
                        resolvedTarget = edit != IntPtr.Zero ? edit : control;
                    }
                    else
                    {
                        resolvedTarget = control;
                    }
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.clip_target", ex);
                    resolvedTarget = control;
                }
            }
            try
            {
                Win32Input.ActivateWindow(session.Dialog);
                Win32Input.PhysicalClickWindow(resolvedTarget, null, null);
                Win32Input.WaitForFocus(control, resolvedTarget, 1.0);
            }
            catch (Exception error)
            {
                ToolpathWizardSession.Trace(
                    string.Format("精雕参数 {0} 剪贴板通道无法聚焦控件：{1}", label, error.Message));
                return null;
            }

            string previous = Win32Input.ClipboardReadText();
            string text = JdpaintParameters.FormatNumber(value);
            if (!Win32Input.ClipboardWriteText(text))
            {
                return null;
            }
            try
            {
                string stored = Win32Input.ClipboardReadText();
                if (stored != text)
                {
                    return null;
                }
                Win32Input.AssertInputTarget(session.Dialog, resolvedTarget, label + "（剪贴板通道）");
                Win32Input.SendHotkey(Win32Defs.VK_CONTROL, Win32Defs.VK_A, 0.06);
                Win32Input.SendHotkey(Win32Defs.VK_CONTROL, Win32Defs.VK_V, 0.10);
                Win32Input.SendVirtualKey(Win32Defs.VK_TAB, 0.20);
                try
                {
                    return WaitAllNumberValueStable(control, value, label, 1.4, 0.20);
                }
                catch (ToolpathWizardError)
                {
                    return null;
                }
            }
            catch (Exception error)
            {
                ToolpathWizardSession.Trace(
                    string.Format("精雕参数 {0} 剪贴板通道不可用：{1}", label, error.Message));
                return null;
            }
            finally
            {
                if (previous != null)
                {
                    try
                    {
                        Win32Input.ClipboardWriteText(previous);
                    }
                    catch (Exception restoreEx)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.clip_restore", restoreEx);
                    }
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:386-393 (_readings_text)
        public static string ReadingsText(IList<ControlReading> readings)
        {
            if (readings == null || readings.Count == 0)
            {
                return string.Empty;
            }
            List<string> parts = new List<string>(readings.Count);
            for (int i = 0; i < readings.Count; i++)
            {
                ControlReading r = readings[i];
                if (!string.IsNullOrEmpty(r.Text))
                {
                    parts.Add(string.Format("{0}=“{1}”", r.Source, r.Text));
                }
                else
                {
                    parts.Add(string.Format("{0}=空", r.Source));
                }
            }
            return string.Join("、", parts.ToArray());
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:396-402 (_control_diagnostic)
        public static string ControlDiagnostic(IntPtr control)
        {
            try
            {
                return string.Format(
                    "{0} hwnd={1} id={2}",
                    Win32Input.ClassName(control),
                    control.ToInt64(),
                    Win32Input.GetControlId(control));
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.control_diag", ex);
                return "hwnd=" + control.ToInt64().ToString();
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:405-411 (_wizard_error)
        public static string WizardError(string conclusion, string detail)
        {
            string c = (conclusion ?? string.Empty).Trim();
            string d = (detail ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(d))
            {
                return c + "\n\n" + d;
            }
            return c;
        }
    }
}
