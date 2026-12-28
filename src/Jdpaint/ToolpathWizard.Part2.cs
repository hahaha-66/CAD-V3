using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:414-1039 (Part 2)
    public static partial class ToolpathWizard
    {
        private delegate void ComboSelectFn(WizardSession session, IntPtr control, string value, string label);

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:414-432 (_wait_all_number_value)
        public static string WaitAllNumberValue(IntPtr control, double expected, string label, double timeout)
        {
            List<ControlReading> readings = new List<ControlReading>();
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                readings = ControlReadings(control).Readings;
                ControlReading? match = MatchingNumberReading(readings, expected);
                if (match.HasValue && ReadingsAllMatch(readings, expected))
                {
                    return match.Value.Text;
                }
                SleepOrCancel(0.04);
            }
            if (readings.Count == 0)
            {
                readings = ControlReadings(control).Readings;
            }
            throw new ToolpathWizardError(WizardError(
                string.Format("{0}整页校验未通过，请在路径向导中核对后重试。", label),
                string.Format(
                    "期望：{0}\n读数：{1}\n控件：{2}",
                    JdpaintParameters.FormatNumber(expected),
                    ReadingsText(readings),
                    ControlDiagnostic(control))));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:435-465 (_wait_all_number_value_stable)
        public static string WaitAllNumberValueStable(
            IntPtr control,
            double expected,
            string label,
            double timeout,
            double settle)
        {
            List<ControlReading> readings = new List<ControlReading>();
            double? firstMatch = null;
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                readings = ControlReadings(control).Readings;
                if (ReadingsAllMatch(readings, expected))
                {
                    double now = sw.Elapsed.TotalSeconds;
                    if (!firstMatch.HasValue)
                    {
                        firstMatch = now;
                    }
                    else if ((now - firstMatch.Value) >= settle)
                    {
                        ControlReading? match = MatchingNumberReading(readings, expected);
                        if (match.HasValue)
                        {
                            return match.Value.Text;
                        }
                    }
                }
                else
                {
                    firstMatch = null;
                }
                SleepOrCancel(0.04);
            }
            if (readings.Count == 0)
            {
                readings = ControlReadings(control).Readings;
            }
            throw new ToolpathWizardError(WizardError(
                string.Format("{0}稳定校验未通过，数值在稳定期内被改回或读数不一致，请重试。", label),
                string.Format(
                    "期望：{0}\n读数：{1}\n控件：{2}",
                    JdpaintParameters.FormatNumber(expected),
                    ReadingsText(readings),
                    ControlDiagnostic(control))));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:468-485 (_wait_all_text_value)
        public static string WaitAllTextValue(IntPtr control, string expected, string label, double timeout)
        {
            List<ControlReading> readings = new List<ControlReading>();
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                readings = ControlReadings(control).Readings;
                if (ReadingsAllTextMatch(readings, expected))
                {
                    return expected;
                }
                SleepOrCancel(0.04);
            }
            if (readings.Count == 0)
            {
                readings = ControlReadings(control).Readings;
            }
            throw new ToolpathWizardError(WizardError(
                string.Format("{0}文本校验未通过，请在路径向导中核对后重试。", label),
                string.Format(
                    "期望：{0}\n读数：{1}\n控件：{2}",
                    expected,
                    ReadingsText(readings),
                    ControlDiagnostic(control))));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:488-502 (_wait_control_enabled)
        public static void WaitControlEnabled(
            WizardSession session,
            int controlId,
            string classFilter,
            string label,
            double timeout)
        {
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate
                    {
                        IntPtr control = Win32Input.FindControl(
                            session.Dialog, controlId, classFilter, null, false);
                        return control != IntPtr.Zero && Win32Input.IsEnabled(control);
                    },
                    timeout,
                    0.05,
                    string.Format("选择进刀方式后“{0}”仍不可输入。", label),
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError(string.Format("选择进刀方式后“{0}”仍不可输入。", label));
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
                throw new ToolpathWizardError(error.Message, error);
            }
        }

        private static List<double> ExtractRoundedNumbers(IList<ControlReading> readings)
        {
            List<double> result = new List<double>();
            if (readings == null)
            {
                return result;
            }
            for (int i = 0; i < readings.Count; i++)
            {
                try
                {
                    double rounded = Math.Round(Win32Input.ParseNumber(readings[i].Text), 4);
                    if (!result.Contains(rounded))
                    {
                        result.Add(rounded);
                    }
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.extract_num", ex);
                }
            }
            result.Sort();
            return result;
        }

        private static bool NumberSetsEqual(IList<double> left, IList<double> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:505-688 (_set_number_once)
        private static string SetNumberOnce(
            WizardSession session,
            int controlId,
            double value,
            string label,
            string classFilter)
        {
            string safeClass = string.IsNullOrEmpty(classFilter) ? "ComboBox" : classFilter;
            IntPtr control = RequiredControl(session, controlId, safeClass, true);
            IntPtr target = control;
            if (safeClass == "ComboBox")
            {
                IntPtr foundEdit = Win32Input.FindVisibleChildEdit(control);
                if (foundEdit != IntPtr.Zero)
                {
                    target = foundEdit;
                }
            }
            ControlReadingsResult initialResult = ControlReadings(control);
            List<ControlReading> readings = initialResult.Readings;
            ControlReading? match = MatchingNumberReading(readings, value);
            string formatted = JdpaintParameters.FormatNumber(value);
            if (match.HasValue && ReadingsAllMatch(readings, value))
            {
                ToolpathWizardSession.Trace(
                    string.Format("精雕参数 {0} 已是{1}，无需输入（{2}）。", label, formatted, ReadingsText(readings)));
                ToolpathWizardSession.LedgerAdd(label, control, formatted, match.Value.Text, "已存在", true, string.Empty);
                return match.Value.Text;
            }
            if (match.HasValue)
            {
                ToolpathWizardSession.Trace(
                    string.Format(
                        "精雕参数 {0} 只有部分读数等于目标值，不能直接跳过，将重新写入（{1}）。",
                        label, ReadingsText(readings)));
            }

            List<double> initialNumbers = ExtractRoundedNumbers(readings);
            ToolpathWizardSession.Trace(
                string.Format("精雕参数 {0} 开始写入{1}，当前：{2}。", label, formatted, ReadingsText(readings)));
            string pageTitle = Win32Input.WindowText(session.Dialog);
            string messageText = TryMessageNumber(session, control, value, label);
            if (messageText != null)
            {
                EnsurePageUnchanged(session, pageTitle, label);
                ToolpathWizardSession.Trace(
                    string.Format("精雕参数 {0} 已通过消息通道写入并通过三方读回校验，读回“{1}”。", label, messageText));
                ToolpathWizardSession.LedgerAdd(label, control, formatted, messageText, "窗口消息", true, string.Empty);
                return messageText;
            }
            EnsurePageUnchanged(session, pageTitle, label);
            ToolpathWizardSession.Trace(string.Format("精雕参数 {0} 的消息通道未通过校验，改用剪贴板通道。", label));
            string clipText = TryClipboardNumber(session, control, value, label, target);
            if (clipText != null)
            {
                EnsurePageUnchanged(session, pageTitle, label);
                ToolpathWizardSession.Trace(
                    string.Format("精雕参数 {0} 已通过剪贴板粘贴写入并稳定读回“{1}”。", label, clipText));
                ToolpathWizardSession.LedgerAdd(label, control, formatted, clipText, "剪贴板粘贴", true, string.Empty);
                return clipText;
            }
            ToolpathWizardSession.Trace(
                string.Format("精雕参数 {0} 的剪贴板通道未通过校验，改用逐字符键盘通道。", label));
            Win32Input.ActivateWindow(session.Dialog);
            Exception focusError = null;
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    Win32Input.PhysicalClickWindow(target, null, null);
                    Win32Input.WaitForFocus(control, target, 1.5);
                    focusError = null;
                    break;
                }
                catch (Exception error)
                {
                    focusError = error;
                    ToolpathWizardSession.Trace(
                        string.Format("精雕参数 {0} 第{1}次点击未获得焦点：{2}", label, attempt, error.Message));
                    if (attempt == 1)
                    {
                        SleepOrCancel(0.35);
                    }
                }
            }
            if (focusError != null)
            {
                throw new ToolpathWizardError(WizardError(
                    string.Format("{0}无法获得键盘焦点，已停止输入，请确认精雕窗口在前台后重试。", label),
                    string.Format("控件：{0}\n原因：{1}", ControlDiagnostic(control), focusError.Message)));
            }

            SleepOrCancel(0.03);
            List<ControlReading> reread = ControlReadings(control).Readings;
            if (ReadingsAllMatch(reread, value))
            {
                ControlReading? rereadMatch = MatchingNumberReading(reread, value);
                ToolpathWizardSession.Trace(string.Format("精雕参数 {0} 在获得焦点后已等于目标值，不再重复输入。", label));
                string actualVal = rereadMatch.HasValue ? rereadMatch.Value.Text : formatted;
                ToolpathWizardSession.LedgerAdd(label, control, formatted, actualVal, "焦点复核已正确", true, string.Empty);
                return actualVal;
            }
            Win32Input.AssertInputTarget(session.Dialog, target, label + "（键盘通道）");
            Win32Input.SendHotkey(Win32Defs.VK_CONTROL, Win32Defs.VK_A, 0.05);
            SleepOrCancel(0.10);
            Win32Input.SendUnicodeTextGuarded(formatted, session.Dialog, target, label + "（键盘通道）", 0.09);

            ControlReadingsResult typedResult = ControlReadings(control);
            List<ControlReading> typedReadings = typedResult.Readings;
            IntPtr currentEdit = typedResult.Edit;
            ControlReading? typedMatch = MatchingNumberReading(typedReadings, value);
            if (!typedMatch.HasValue)
            {
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < 1.2)
                {
                    SleepOrCancel(0.03);
                    typedResult = ControlReadings(control);
                    typedReadings = typedResult.Readings;
                    currentEdit = typedResult.Edit;
                    typedMatch = MatchingNumberReading(typedReadings, value);
                    if (typedMatch.HasValue)
                    {
                        break;
                    }
                }
            }
            if (!typedMatch.HasValue && currentEdit != IntPtr.Zero)
            {
                string editText = string.Empty;
                for (int i = 0; i < typedReadings.Count; i++)
                {
                    ControlReading r = typedReadings[i];
                    if (r.Source.StartsWith("编辑框", StringComparison.Ordinal) && !string.IsNullOrEmpty(r.Text))
                    {
                        try
                        {
                            Win32Input.ParseNumber(r.Text);
                            editText = r.Text;
                            break;
                        }
                        catch (Exception ex)
                        {
                            Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.typed_edit_parse", ex);
                        }
                    }
                }
                if (!string.IsNullOrEmpty(editText))
                {
                    ToolpathWizardSession.Trace(
                        string.Format("精雕参数 {0} 编辑框仍为“{1}”，执行一次纠正输入。", label, editText));
                    Win32Input.WaitForFocus(control, target, 1.0);
                    Win32Input.AssertInputTarget(session.Dialog, target, label + "（纠正输入）");
                    Win32Input.SendHotkey(Win32Defs.VK_CONTROL, Win32Defs.VK_A, 0.05);
                    SleepOrCancel(0.08);
                    Win32Input.SendUnicodeTextGuarded(formatted, session.Dialog, target, label + "（纠正输入）", 0.10);
                    Stopwatch corrSw = Stopwatch.StartNew();
                    while (corrSw.Elapsed.TotalSeconds < 1.2)
                    {
                        SleepOrCancel(0.08);
                        typedResult = ControlReadings(control);
                        typedReadings = typedResult.Readings;
                        currentEdit = typedResult.Edit;
                        typedMatch = MatchingNumberReading(typedReadings, value);
                        if (typedMatch.HasValue)
                        {
                            break;
                        }
                    }
                }
            }
            if (!typedMatch.HasValue)
            {
                ToolpathWizardSession.Trace(
                    string.Format(
                        "精雕参数 {0} 输入后仍未出现目标值，读数：{1}。{2}",
                        label, ReadingsText(typedReadings), Win32Input.InputChannelState(session.Dialog)));
            }

            Win32Input.AssertInputTarget(session.Dialog, target, label + "（TAB提交）");
            Win32Input.SendVirtualKey(Win32Defs.VK_TAB, 0.05);
            string actual;
            try
            {
                actual = WaitAllNumberValueStable(control, value, label, 2.8, 0.30);
            }
            catch (ToolpathWizardError error)
            {
                bool unchanged = false;
                List<ControlReading> current = new List<ControlReading>();
                try
                {
                    current = ControlReadings(control).Readings;
                    List<double> currentNumbers = ExtractRoundedNumbers(current);
                    unchanged = initialNumbers.Count > 0 && NumberSetsEqual(currentNumbers, initialNumbers);
                }
                catch (Exception readEx)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.fail_reread", readEx);
                    unchanged = false;
                }
                ToolpathWizardSession.LedgerAdd(
                    label, control, formatted, ReadingsText(current), "键盘逐字符", false, error.Message);
                if (unchanged)
                {
                    string actualStr = initialNumbers.Count > 0
                        ? JdpaintParameters.FormatNumber(initialNumbers[0])
                        : ReadingsText(current);
                    throw new ToolpathWizardError(WizardError(
                        string.Format(
                            "{0}没有接收到键盘输入，数值仍是{1}，请确认精雕窗口在最前面且未被输入法占用后重试。",
                            label, actualStr),
                        string.Format("输入通道：{0}\n详情：{1}", Win32Input.InputChannelState(session.Dialog), error.Message)));
                }
                throw;
            }
            ToolpathWizardSession.Trace(string.Format("精雕参数 {0} 写入完成，读回“{1}”。", label, actual));
            ToolpathWizardSession.LedgerAdd(label, control, formatted, actual, "键盘逐字符", true, string.Empty);
            return actual;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:691-730 (_recover_field)
        public static void RecoverField(WizardSession session, int controlId, string classFilter, string label)
        {
            if (!Win32Defs.IsWindow(session.Dialog))
            {
                throw new ToolpathWizardError("精雕参数窗口已关闭，自动重新打开路径向导。");
            }
            try
            {
                CloseStrayComboLists(session, new Dictionary<IntPtr, bool>());
            }
            catch (Exception error)
            {
                ToolpathWizardSession.Trace(string.Format("恢复{0}时关闭残留下拉列表失败：{1}", label, error.Message));
            }
            try
            {
                Win32Input.ActivateWindow(session.Dialog);
            }
            catch (Exception error)
            {
                ToolpathWizardSession.Trace(string.Format("恢复{0}时激活精雕窗口失败：{1}", label, error.Message));
            }
            IntPtr control = Win32Input.FindControl(session.Dialog, controlId, classFilter, true, false);
            if (control == IntPtr.Zero)
            {
                return;
            }
            IntPtr target = control;
            if (classFilter == "ComboBox")
            {
                IntPtr edit = Win32Input.FindVisibleChildEdit(control);
                if (edit != IntPtr.Zero)
                {
                    target = edit;
                }
            }
            try
            {
                Win32Input.PhysicalClickWindow(target, null, null);
                Win32Input.WaitForFocus(control, target, 1.0);
            }
            catch (Exception error)
            {
                ToolpathWizardSession.Trace(string.Format("恢复{0}时重新点击输入框失败：{1}", label, error.Message));
            }
            SleepOrCancel(0.03);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:733-786 (set_number)
        public static string SetNumber(
            WizardSession session,
            int controlId,
            double value,
            string label,
            string classFilter)
        {
            string safeClass = string.IsNullOrEmpty(classFilter) ? "ComboBox" : classFilter;
            string formatted = JdpaintParameters.FormatNumber(value);
            List<string> problems = new List<string>();
            for (int roundIndex = 1; roundIndex <= ToolpathWizardConsts.FIELD_WRITE_ROUNDS; roundIndex++)
            {
                try
                {
                    return SetNumberOnce(session, controlId, value, label, safeClass);
                }
                catch (JdpaintCancelledException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    problems.Add(string.Format("第{0}轮：{1}", roundIndex, error.Message));
                    if (roundIndex >= ToolpathWizardConsts.FIELD_WRITE_ROUNDS)
                    {
                        break;
                    }
                    ToolpathWizardSession.Trace(
                        string.Format("精雕参数 {0} 第{1}轮未稳定，自动恢复后重写：{2}", label, roundIndex, error.Message));
                    RecoverField(session, controlId, safeClass, label);
                    SleepOrCancel(0.03);
                    IntPtr current = Win32Input.FindControl(session.Dialog, controlId, safeClass, null, false);
                    if (current != IntPtr.Zero)
                    {
                        List<ControlReading> readings = ControlReadings(current).Readings;
                        if (ReadingsAllMatch(readings, value))
                        {
                            ControlReading? match = MatchingNumberReading(readings, value);
                            string actualVal = match.HasValue ? match.Value.Text : formatted;
                            ToolpathWizardSession.Trace(
                                string.Format("精雕参数 {0} 在自动恢复后已经等于目标值，不再重复输入。", label));
                            ToolpathWizardSession.LedgerAdd(
                                label, current, formatted, actualVal, "恢复后已正确", true, string.Empty);
                            return actualVal;
                        }
                    }
                }
            }
            IntPtr finalControl = Win32Input.FindControl(session.Dialog, controlId, safeClass, null, false);
            string joined = string.Join("；", problems.ToArray());
            ToolpathWizardSession.LedgerAdd(label, finalControl, formatted, string.Empty, "自动重试", false, joined);
            throw new ToolpathWizardError(WizardError(
                string.Format(
                    "{0}已自动重试 {1} 轮仍未稳定，为避免带着错误参数生成刀路，本页已暂停。请核对参数后重试。",
                    label, ToolpathWizardConsts.FIELD_WRITE_ROUNDS),
                "轮次详情：" + joined));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:789-819 (set_optional_number)
        public static string SetOptionalNumber(
            WizardSession session,
            int controlId,
            double value,
            string label,
            string classFilter)
        {
            string safeClass = string.IsNullOrEmpty(classFilter) ? "ComboBox" : classFilter;
            IntPtr control = Win32Input.FindControl(session.Dialog, controlId, safeClass, null, false);
            if (control == IntPtr.Zero)
            {
                throw new ToolpathWizardError(string.Format("精雕页面缺少控件 {0}（{1}）。", controlId, label));
            }
            if (!Win32Input.IsEnabled(control))
            {
                string formatted = JdpaintParameters.FormatNumber(value);
                if (Math.Abs(value) > 1e-9)
                {
                    throw new ToolpathWizardError(
                        string.Format(
                            "{0}当前不可用，但方案中设置为{1}。请把半径补偿改为“向外偏移/向内偏移”，或把{0}改为0后再执行。",
                            label, formatted));
                }
                ToolpathWizardSession.Trace(string.Format("精雕参数 {0} 当前不可用，目标值为0，已安全跳过。", label));
                try
                {
                    ToolpathWizardSession.Trace(
                        string.Format("精雕参数 {0} 当前显示“{1}”，该控件已被精雕禁用。", label, CurrentValue(control, label)));
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.opt_num_trace", ex);
                }
                return formatted;
            }
            return SetNumber(session, controlId, value, label, safeClass);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:822-832 (_visible_combo_listboxes)
        public static List<IntPtr> VisibleComboListboxes(WindowInfo window)
        {
            List<IntPtr> result = new List<IntPtr>();
            if (window == null)
            {
                return result;
            }
            List<IntPtr> tops = Win32Input.TopWindows();
            for (int i = 0; i < tops.Count; i++)
            {
                IntPtr hwnd = tops[i];
                if (Win32Input.WindowPid(hwnd) != window.Pid)
                {
                    continue;
                }
                if (!Win32Input.IsVisible(hwnd))
                {
                    continue;
                }
                if (Win32Input.ClassName(hwnd) == "ComboLBox")
                {
                    result.Add(hwnd);
                }
            }
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:839-853 (pure listbox geometry check)
        public static bool IsAdjacentListboxRect(Win32Defs.RECT comboRect, Win32Defs.RECT listRect)
        {
            bool adjacent = Math.Abs(listRect.top - comboRect.bottom) <= 4 ||
                Math.Abs(listRect.bottom - comboRect.top) <= 4;
            int horizontalOverlap = Math.Min(listRect.right, comboRect.right) -
                Math.Max(listRect.left, comboRect.left);
            return adjacent && horizontalOverlap > 0;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:835-865 (_wait_combo_listbox)
        public static IntPtr WaitComboListbox(
            WizardSession session,
            IntPtr control,
            Dictionary<IntPtr, bool> before,
            double timeout)
        {
            Win32Defs.RECT comboRect = Win32Input.WindowRect(control);
            List<IntPtr> boxes = new List<IntPtr>();
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate
                    {
                        List<IntPtr> found = new List<IntPtr>();
                        List<IntPtr> visible = VisibleComboListboxes(session.Window);
                        for (int i = 0; i < visible.Count; i++)
                        {
                            IntPtr hwnd = visible[i];
                            if (before != null && before.ContainsKey(hwnd))
                            {
                                continue;
                            }
                            Win32Defs.RECT rect = Win32Input.WindowRect(hwnd);
                            if (IsAdjacentListboxRect(comboRect, rect))
                            {
                                found.Add(hwnd);
                            }
                        }
                        if (found.Count > 0)
                        {
                            boxes = found;
                            return true;
                        }
                        return false;
                    },
                    timeout,
                    0.05,
                    "展开下拉框后没有找到选项列表。",
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError("展开下拉框后没有找到选项列表。");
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
                throw new ToolpathWizardError(error.Message, error);
            }
            if (boxes.Count != 1)
            {
                throw new ToolpathWizardError("检测到多个下拉选项列表，为避免误点已停止。");
            }
            return boxes[0];
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:868-886 (_close_combo_list)
        public static void CloseComboList(WizardSession session, IntPtr listbox)
        {
            if (!Win32Defs.IsWindow(listbox) || !Win32Input.IsVisible(listbox))
            {
                return;
            }
            Win32Input.ActivateWindow(session.Dialog);
            Win32Input.SendVirtualKey(Win32Defs.VK_ESCAPE, 0.2);
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate { return !Win32Defs.IsWindow(listbox) || !Win32Input.IsVisible(listbox); },
                    2.0,
                    0.05,
                    "关闭下拉选项后列表没有消失。",
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError("关闭下拉选项后列表没有消失。");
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
                throw new ToolpathWizardError(error.Message, error);
            }
        }

        private static Dictionary<IntPtr, bool> SnapshotVisibleListboxes(WindowInfo window)
        {
            Dictionary<IntPtr, bool> map = new Dictionary<IntPtr, bool>();
            List<IntPtr> list = VisibleComboListboxes(window);
            for (int i = 0; i < list.Count; i++)
            {
                map[list[i]] = true;
            }
            return map;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:889-930 (_select_combo_item_by_text)
        private static void SelectComboItemByText(WizardSession session, IntPtr control, string value, string label)
        {
            Dictionary<IntPtr, bool> before = SnapshotVisibleListboxes(session.Window);
            try
            {
                Win32Input.ActivateWindow(session.Dialog);
                Win32Input.ClickComboArrow(control);
                IntPtr listbox = WaitComboListbox(session, control, before, 2.0);
                List<AccessibleSnapshot> items = ToolpathWizardTree.SnapshotRows(listbox, label + "选项列表");
                string wanted = Normalized(value);
                List<AccessibleSnapshot> matches = new List<AccessibleSnapshot>();
                for (int i = 0; i < items.Count; i++)
                {
                    if (Normalized(items[i].Name) == wanted)
                    {
                        matches.Add(items[i]);
                    }
                }
                if (matches.Count != 1)
                {
                    List<string> names = new List<string>();
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(items[i].Name))
                        {
                            names.Add(items[i].Name);
                        }
                    }
                    throw new ToolpathWizardError(
                        string.Format("{0}中没有唯一选项“{1}”。现场选项：{2}。", label, value, string.Join("、", names.ToArray())));
                }
                AccessibleSnapshot item = matches[0];
                if (!item.HasVisibleRect() || !item.Location.HasValue)
                {
                    throw new ToolpathWizardError(string.Format("{0}选项“{1}”当前不可见。", label, value));
                }
                Win32Defs.RECT loc = item.Location.Value;
                Win32Defs.RECT listRect = Win32Input.WindowRect(listbox);
                int x = (loc.left + loc.right) / 2;
                int y = (loc.top + loc.bottom) / 2;
                if (!(listRect.left <= x && x < listRect.right && listRect.top <= y && y < listRect.bottom))
                {
                    throw new ToolpathWizardError(string.Format("{0}选项“{1}”的位置超出下拉列表范围。", label, value));
                }
                Win32Input.PhysicalClickWindow(listbox, x - listRect.left, y - listRect.top);
            }
            catch (Exception)
            {
                CloseStrayComboLists(session, before);
                throw;
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:933-982 (set_combo)
        public static string SetCombo(
            WizardSession session,
            int controlId,
            string value,
            IList<string> options,
            string label)
        {
            IntPtr control = RequiredControl(session, controlId, "ComboBox", true);
            string current = CurrentValue(control, label);
            string wantedNorm = Normalized(value);
            if (Normalized(current) == wantedNorm)
            {
                ToolpathWizardSession.Trace(string.Format("精雕选项 {0} 已是“{1}”，无需选择。", label, current));
                ToolpathWizardSession.LedgerAdd(label, control, value, current, "已存在", true, string.Empty);
                return current;
            }
            bool supported = false;
            if (options != null)
            {
                for (int i = 0; i < options.Count; i++)
                {
                    if (Normalized(options[i]) == wantedNorm)
                    {
                        supported = true;
                        break;
                    }
                }
            }
            if (!supported)
            {
                throw new ToolpathWizardError(string.Format("{0}不支持选项“{1}”。", label, value));
            }
            ToolpathWizardSession.Trace(string.Format("精雕选项 {0} 开始选择“{1}”，当前“{2}”。", label, value, current));
            ComboSelectFn[] strategies = new ComboSelectFn[] { SelectComboItemByText, SelectComboItemByKeys };
            List<string> problems = new List<string>();
            for (int roundIndex = 1; roundIndex <= ToolpathWizardConsts.FIELD_WRITE_ROUNDS; roundIndex++)
            {
                for (int s = 0; s < strategies.Length; s++)
                {
                    try
                    {
                        strategies[s](session, control, value, label);
                    }
                    catch (JdpaintCancelledException)
                    {
                        throw;
                    }
                    catch (Exception error)
                    {
                        problems.Add(string.Format("第{0}轮 {1}", roundIndex, error.Message));
                        continue;
                    }
                    SleepOrCancel(0.12);
                    try
                    {
                        string actual = WaitAllTextValue(control, value, label, 2.0);
                        ToolpathWizardSession.Trace(string.Format("精雕选项 {0} 选择完成，读回“{1}”。", label, actual));
                        ToolpathWizardSession.LedgerAdd(label, control, value, actual, "下拉选择", true, string.Empty);
                        return actual;
                    }
                    catch (JdpaintCancelledException)
                    {
                        throw;
                    }
                    catch (Exception error)
                    {
                        problems.Add(string.Format("第{0}轮 {1}", roundIndex, error.Message));
                    }
                }
                if (roundIndex < ToolpathWizardConsts.FIELD_WRITE_ROUNDS)
                {
                    ToolpathWizardSession.Trace(string.Format("精雕选项 {0} 第{1}轮未选中，自动恢复后重试。", label, roundIndex));
                    RecoverField(session, controlId, "ComboBox", label);
                    SleepOrCancel(0.20);
                }
            }
            string joined = string.Join("；", problems.ToArray());
            ToolpathWizardSession.LedgerAdd(label, control, value, string.Empty, "下拉选择", false, joined);
            throw new ToolpathWizardError(WizardError(
                string.Format("设置{0}失败，请核对可选值后在路径向导中重试。", label),
                "轮次详情：" + joined));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:985-994 (_close_stray_combo_lists)
        public static void CloseStrayComboLists(WizardSession session, Dictionary<IntPtr, bool> before)
        {
            List<IntPtr> visible = VisibleComboListboxes(session.Window);
            for (int i = 0; i < visible.Count; i++)
            {
                IntPtr listbox = visible[i];
                if (before != null && before.ContainsKey(listbox))
                {
                    continue;
                }
                try
                {
                    CloseComboList(session, listbox);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard.close_stray_combo", ex);
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard.py:997-1039 (_select_combo_item_by_keys)
        private static void SelectComboItemByKeys(WizardSession session, IntPtr control, string value, string label)
        {
            Dictionary<IntPtr, bool> before = SnapshotVisibleListboxes(session.Window);
            CloseStrayComboLists(session, before);
            before = SnapshotVisibleListboxes(session.Window);
            try
            {
                Win32Input.ActivateWindow(session.Dialog);
                Win32Input.ClickComboArrow(control);
                IntPtr listbox = WaitComboListbox(session, control, before, 2.0);
                List<AccessibleSnapshot> items = ToolpathWizardTree.SnapshotRows(listbox, label + "选项列表");
                List<string> names = new List<string>(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    names.Add(items[i].Name);
                }
                string wanted = Normalized(value);
                List<int> targets = new List<int>();
                for (int i = 0; i < names.Count; i++)
                {
                    if (Normalized(names[i]) == wanted)
                    {
                        targets.Add(i);
                    }
                }
                if (targets.Count != 1)
                {
                    throw new ToolpathWizardError(
                        string.Format("{0}中没有唯一选项“{1}”。现场选项：{2}。", label, value, string.Join("、", names.ToArray())));
                }
                int target = targets[0];
                string current = Normalized(CurrentValue(control, label));
                int start = -1;
                for (int i = 0; i < names.Count; i++)
                {
                    if (Normalized(names[i]) == current)
                    {
                        start = i;
                        break;
                    }
                }
                if (start < 0)
                {
                    Win32Input.SendVirtualKey(Win32Defs.VK_HOME, 0.08);
                    start = 0;
                }
                int delta = target - start;
                ushort key = delta > 0 ? (ushort)Win32Defs.VK_DOWN : (ushort)Win32Defs.VK_UP;
                int steps = Math.Abs(delta);
                for (int i = 0; i < steps; i++)
                {
                    Win32Input.SendVirtualKey(key, 0.08);
                }
                Win32Input.SendVirtualKey(Win32Defs.VK_RETURN, 0.18);
            }
            catch (Exception)
            {
                CloseStrayComboLists(session, before);
                throw;
            }
            CloseStrayComboLists(session, before);
        }
    }
}
