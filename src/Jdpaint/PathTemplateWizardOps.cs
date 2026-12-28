using System;
using System.Collections.Generic;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:194-198 (save result dict)
    public sealed class TemplateSaveResult
    {
        public readonly string Template;
        public readonly string Path;
        public readonly string Method;

        public TemplateSaveResult(string template, string path, string method)
        {
            Template = template ?? string.Empty;
            Path = path ?? string.Empty;
            Method = method ?? string.Empty;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:1-231
    public static class PathTemplateWizardOps
    {
        // Pluggable bridge populated by ToolpathWizard (default-registered in static ctor).
        public static IToolpathWizardBridge WizardBridge;

        static PathTemplateWizardOps()
        {
            ToolpathWizardBridge.Register();
        }

        // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:20-34
        internal static IToolpathWizardBridge RequireWizardBridge()
        {
            IToolpathWizardBridge bridge = WizardBridge;
            if (bridge == null)
            {
                throw new TemplateError("路径向导桥接尚未注册，不能执行向导相关模板操作。");
            }
            return bridge;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:21-33 (_new_wizard_for_method)
        public static IToolpathWizardSession NewWizardForMethod(
            TemplateDialog dialog,
            WindowInfo window,
            TemplateItem group,
            double timeout)
        {
            IToolpathWizardBridge bridge = RequireWizardBridge();
            if (!dialog.Select(group.Handle))
            {
                throw new TemplateError(string.Format("选中精雕模板组“{0}”失败。", group.Name));
            }
            PathTemplateDialogs.ClickControl(dialog.Hwnd, PathTemplateConsts.BTN_ADD_METHOD, "添加方法");
            IntPtr wizard;
            try
            {
                wizard = Win32Input.FindTopDialog(window.Pid, bridge.PageContour, timeout, false);
            }
            catch (Exception error)
            {
                throw new TemplateError("添加模板方法后精雕没有打开四页路径向导：" + error.Message, error);
            }
            return bridge.CreateWizardSession(window, wizard);
        }

        // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:36-55 (_finish_template_wizard)
        public static void FinishTemplateWizard(IToolpathWizardSession session, double timeout)
        {
            IToolpathWizardBridge bridge = RequireWizardBridge();
            if (session == null || !Win32Defs.IsWindow(session.Dialog))
            {
                throw new TemplateError("精雕模板方法向导已经关闭。");
            }
            IntPtr finish = Win32Input.FindControl(
                session.Dialog,
                bridge.WizardFinishId,
                "Button",
                true,
                false);
            if (finish == IntPtr.Zero)
            {
                throw new TemplateError("精雕模板方法向导没有可用的“完成”按钮。");
            }
            Win32Input.ActivateWindow(session.Dialog);
            session.FinishClicked = true;
            Win32Input.PhysicalClickWindow(finish, null, null);
            if (!Win32Input.WaitUntil(
                delegate { return !Win32Defs.IsWindow(session.Dialog); },
                timeout,
                0.05,
                "保存精雕模板方法超时，路径向导仍未关闭。",
                false))
            {
                throw new TemplateError("保存精雕模板方法超时，路径向导仍未关闭。");
            }
            session.Finished = true;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:58-92 (validation helper)
        public static string ValidateTemplateSaveName(string templateName)
        {
            string name = (templateName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name))
            {
                throw new TemplateError("精雕模板名称不能为空。");
            }
            if (name.Length > 80)
            {
                throw new TemplateError("精雕模板名称不能超过80个字符。");
            }
            string normalized = PathTemplateDialogs.Normalize(name);
            for (int i = 0; i < PathTemplateConsts.PROTECTED_TEMPLATE_NAMES.Length; i++)
            {
                if (normalized == PathTemplateDialogs.Normalize(PathTemplateConsts.PROTECTED_TEMPLATE_NAMES[i]))
                {
                    throw new TemplateError(
                        string.Format(
                            "“{0}”是精雕生产模板，禁止覆盖或删除。\n请给插件方案换一个名称。",
                            name));
                }
            }
            return name;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:58-221 (save_scheme_template)
        public static TemplateSaveResult SaveSchemeTemplate(
            WindowInfo window,
            Scheme scheme,
            ToolLibrary library,
            string templateName,
            JdpaintLogCallback log,
            double timeout,
            bool allowReplace)
        {
            IToolpathWizardBridge bridge = RequireWizardBridge();
            if (scheme == null)
            {
                throw new TemplateError("加工方案对象无效。");
            }
            if (library == null)
            {
                throw new TemplateError("真实刀具库尚未加载，不能写入精雕模板。");
            }
            string name = ValidateTemplateSaveName(templateName);
            if (!Win32Defs.IsWindow(window.Main))
            {
                throw new TemplateError("精雕主窗口已经关闭。");
            }
            if (!Win32Input.IsEnabled(window.Main))
            {
                throw new TemplateError("精雕主窗口当前不可用，请先关闭其他对话框。");
            }
            IntPtr existingWizard = bridge.FindOpenWizard(window);
            if (existingWizard != IntPtr.Zero)
            {
                throw new TemplateError("精雕已经打开了路径向导，请先完成或取消。");
            }

            TemplateDialog dialog = PathTemplate.OpenTemplateDialog(window, 8.0, log, null);
            string temporary = null;
            string backup = null;
            try
            {
                List<TemplateItem> items = dialog.Items();
                TemplateItem existingGroup = PathTemplate.FindGroup(items, name);
                if (existingGroup != null)
                {
                    if (!allowReplace)
                    {
                        throw new TemplateError(
                            string.Format(
                                "精雕中已经存在同名路径模板“{0}”。\n新建方案不能覆盖已有模板，请换一个方案名称。",
                                existingGroup.Name));
                    }
                    if (log != null)
                    {
                        log("保存方案将替换同名精雕模板：" + name);
                    }
                }

                string stamp = DateTime.Now.ToString("HHmmss");
                temporary = PathTemplateDialogs.UniqueName(items, name, "_保存中" + stamp);
                TemplateItem tempGroup = PathTemplateDialogs.CreateGroup(dialog, window, temporary, log);
                IToolpathWizardSession session = NewWizardForMethod(dialog, window, tempGroup, 20.0);
                try
                {
                    bridge.ApplySchemeUntilConfirmation(session, scheme, library);
                    if (log != null)
                    {
                        log("四页参数已写入精雕模板方法，正在保存：" + name);
                    }
                    FinishTemplateWizard(session, timeout);
                }
                catch (Exception)
                {
                    if (!session.Finished)
                    {
                        try
                        {
                            session.Cancel();
                        }
                        catch (Exception cancelEx)
                        {
                            Win32DebugLog.DebugThrottled("jdpaint.path_template_wizard_ops.session_cancel", cancelEx);
                        }
                    }
                    throw;
                }

                List<TemplateItem> after = PathTemplateDialogs.WaitItems(
                    dialog,
                    delegate(List<TemplateItem> values)
                    {
                        TemplateItem candidate = PathTemplate.FindTemplate(values, temporary) ?? tempGroup;
                        return PathTemplate.FindMethods(values, candidate).Count == 1;
                    },
                    30.0,
                    "保存模板方法",
                    null,
                    false);

                tempGroup = PathTemplate.FindTemplate(after, temporary);
                if (tempGroup == null)
                {
                    throw new TemplateError(string.Format("保存后没有找到临时精雕模板“{0}”。", temporary));
                }
                List<TemplateItem> methods = PathTemplate.FindMethods(after, tempGroup);
                if (methods.Count != 1)
                {
                    throw new TemplateError(
                        string.Format("保存后临时精雕模板“{0}”下应有一个方法，实际 {1} 个。", temporary, methods.Count));
                }

                TemplateItem oldGroup = PathTemplate.FindGroup(after, name);
                if (oldGroup != null)
                {
                    backup = PathTemplateDialogs.UniqueName(after, name, "_旧" + DateTime.Now.ToString("HHmmss"));
                    PathTemplateDialogs.RenameGroup(dialog, window, oldGroup, backup);
                    if (log != null)
                    {
                        log("旧精雕模板已暂存为：" + backup);
                    }
                }

                try
                {
                    PathTemplateDialogs.RenameGroup(dialog, window, tempGroup, name);
                }
                catch (Exception)
                {
                    if (backup != null)
                    {
                        try
                        {
                            List<TemplateItem> restoreItems = dialog.Items();
                            TemplateItem backupItem = PathTemplate.FindGroup(restoreItems, backup);
                            if (backupItem != null)
                            {
                                PathTemplateDialogs.RenameGroup(dialog, window, backupItem, name);
                                backup = null;
                            }
                        }
                        catch (Exception restoreError)
                        {
                            if (log != null)
                            {
                                log(string.Format(
                                    "恢复旧精雕模板失败：{0}\n旧模板仍保留为“{1}”，请回到精雕手工改名。",
                                    restoreError.Message,
                                    backup));
                            }
                        }
                    }
                    throw;
                }
                temporary = null;

                List<TemplateItem> afterRename = dialog.Items();
                PathTemplate.RequireGroupMethod(afterRename, name);

                if (backup != null)
                {
                    TemplateItem backupItem = PathTemplate.FindGroup(afterRename, backup);
                    if (backupItem != null)
                    {
                        try
                        {
                            PathTemplate.DeleteTemplateGroup(dialog, window.Pid, backupItem, "旧模板组", log, false);
                            backup = null;
                        }
                        catch (Exception error)
                        {
                            if (log != null)
                            {
                                log(string.Format(
                                    "新模板已保存，但旧模板暂存组“{0}”未能删除：{1}",
                                    backup,
                                    error.Message));
                            }
                        }
                    }
                }

                dialog.Cancel();
                if (!dialog.WaitClosed(10.0))
                {
                    throw new TemplateError("关闭路径模板对话框超时，无法验证模板已持久化。");
                }
                dialog.Close();
                dialog = null;

                if (log != null)
                {
                    log("正在重新打开路径模板，验证模板已持久化：" + name);
                }
                dialog = PathTemplate.OpenTemplateDialog(window, 8.0, log, null);
                List<TemplateItem> verifiedItems = dialog.Items();
                GroupMethodMatch verified = PathTemplate.RequireGroupMethod(verifiedItems, name);
                if (log != null)
                {
                    log(string.Format("精雕模板持久化验证通过：{0} / {1}", verified.Group.Name, verified.Method.Name));
                }
                return new TemplateSaveResult(verified.Group.Name, verified.Group.Path, verified.Method.Name);
            }
            finally
            {
                try
                {
                    if (dialog != null && dialog.IsOpen)
                    {
                        if (!string.IsNullOrEmpty(temporary))
                        {
                            try
                            {
                                List<TemplateItem> cleanupItems = dialog.Items();
                                TemplateItem leftover = PathTemplate.FindGroup(cleanupItems, temporary);
                                if (leftover != null)
                                {
                                    PathTemplate.DeleteTemplateGroup(
                                        dialog, window.Pid, leftover, "失败后临时模板组", log, true);
                                }
                            }
                            catch (Exception cleanupError)
                            {
                                if (log != null)
                                {
                                    log("清理临时精雕模板失败：" + cleanupError.Message);
                                }
                            }
                        }
                        try
                        {
                            dialog.Cancel();
                            dialog.WaitClosed(5.0);
                        }
                        catch (Exception closeEx)
                        {
                            Win32DebugLog.DebugThrottled("jdpaint.path_template_wizard_ops.dialog_cancel", closeEx);
                        }
                    }
                }
                finally
                {
                    if (dialog != null)
                    {
                        dialog.Close();
                    }
                }
            }
        }
    }
}
