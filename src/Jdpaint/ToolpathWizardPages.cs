using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:718-724 (page tuple)
    public sealed class WizardPageSection
    {
        public readonly string Title;
        public readonly List<KeyValuePair<string, string>> Rows;
        public readonly int Columns;

        public WizardPageSection(string title, List<KeyValuePair<string, string>> rows, int columns)
        {
            Title = title ?? string.Empty;
            Rows = rows ?? new List<KeyValuePair<string, string>>();
            Columns = columns;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:624-634 (tool metadata tuple)
    public sealed class ToolMetaResult
    {
        public readonly string ToolGroup;
        public readonly string ToolClean;
        public readonly Tool RealTool;

        public ToolMetaResult(string toolGroup, string toolClean, Tool realTool)
        {
            ToolGroup = toolGroup ?? "-";
            ToolClean = toolClean ?? "-";
            RealTool = realTool;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:1-724
    /// <summary>
    /// Parameter page apply, verify and readback helpers for the wizard.
    /// </summary>
    public static class ToolpathWizardPages
    {
        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:63-70 (ensure_contour_method)
        public static void EnsureContourMethod(WizardSession session)
        {
            IntPtr tree = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.METHOD_TREE_ID, "SysTreeView32", true);
            List<AccessibleSnapshot> rows = ToolpathWizardTree.SnapshotRows(tree, "加工方法树");
            int index = ToolpathWizardTree.FindContourRowIndex(rows);
            ToolpathWizardTree.SelectTreeRow(session, tree, index, "加工方法", 4.0, null);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:73-97 (_wait_enabled_state_settled)
        public static bool? WaitEnabledStateSettled(
            WizardSession session,
            int controlId,
            string classFilter,
            double stableFor,
            double timeout)
        {
            Stopwatch sw = Stopwatch.StartNew();
            bool? last = null;
            double? stableSince = null;
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                IntPtr control = Win32Input.FindControl(
                    session.Dialog, controlId, classFilter, null, false);
                bool? state = control != IntPtr.Zero ? (bool?)Win32Input.IsEnabled(control) : null;
                double now = sw.Elapsed.TotalSeconds;
                if (state != last)
                {
                    last = state;
                    stableSince = now;
                }
                else if (stableSince.HasValue && (now - stableSince.Value) >= stableFor)
                {
                    return state;
                }
                ToolpathWizard.SleepOrCancel(0.05);
            }
            return last;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:100-124 (apply_contour_page)
        public static void ApplyContourPage(WizardSession session, ContourParameters contour)
        {
            if (contour == null)
            {
                throw new ToolpathWizardError("轮廓切割参数对象无效。");
            }
            ToolpathWizardSession.WaitForParameterPage(
                session.Dialog, ToolpathWizardConsts.PAGE_CONTOUR, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT);
            EnsureContourMethod(session);
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.RADIUS_COMPENSATION_ID,
                contour.RadiusCompensation,
                RadiusCompensation.Values,
                "半径补偿");
            WaitEnabledStateSettled(session, ToolpathWizardConsts.SIDE_ANGLE_ID, "ComboBox", 0.25, 2.0);
            ToolpathWizard.SetNumber(
                session, ToolpathWizardConsts.SURFACE_HEIGHT_ID, contour.SurfaceHeight, "表面高度", "ComboBox");
            ToolpathWizard.SetNumber(
                session, ToolpathWizardConsts.MACHINING_DEPTH_ID, contour.MachiningDepth, "加工深度", "ComboBox");
            ToolpathWizard.SetOptionalNumber(
                session, ToolpathWizardConsts.SIDE_ANGLE_ID, contour.SideAngle, "侧面角度", "ComboBox");
            ToolpathWizard.SetOptionalNumber(
                session, ToolpathWizardConsts.ALLOWANCE_ID, contour.Allowance, "加工余量", "ComboBox");
            VerifyContourPage(session, contour);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:127-136 (_read_number_value)
        public static double ReadNumberValue(IntPtr control, string label)
        {
            ControlReadingsResult readingsResult = ToolpathWizard.ControlReadings(control);
            for (int i = 0; i < readingsResult.Readings.Count; i++)
            {
                try
                {
                    return Win32Input.ParseNumber(readingsResult.Readings[i].Text);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_pages.read_number", ex);
                }
            }
            throw new ToolpathWizardError(
                string.Format(
                    "无法读取{0}的数值：{1}。",
                    label,
                    ToolpathWizard.ReadingsText(readingsResult.Readings)));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:139-174 (verify_contour_page)
        public static void VerifyContourPage(WizardSession session, ContourParameters contour)
        {
            if (contour == null)
            {
                throw new ToolpathWizardError("轮廓切割参数对象无效。");
            }
            ToolpathWizardSession.WaitForParameterPage(session.Dialog, ToolpathWizardConsts.PAGE_CONTOUR, 1.0);
            IntPtr combo = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.RADIUS_COMPENSATION_ID, "ComboBox", null);
            ToolpathWizard.WaitAllTextValue(combo, contour.RadiusCompensation, "半径补偿", 1.0);
            int[] ids = new int[]
            {
                ToolpathWizardConsts.SURFACE_HEIGHT_ID,
                ToolpathWizardConsts.MACHINING_DEPTH_ID,
                ToolpathWizardConsts.SIDE_ANGLE_ID,
                ToolpathWizardConsts.ALLOWANCE_ID
            };
            double[] expecteds = new double[]
            {
                contour.SurfaceHeight,
                contour.MachiningDepth,
                contour.SideAngle,
                contour.Allowance
            };
            string[] labels = new string[] { "表面高度", "加工深度", "侧面角度", "加工余量" };
            for (int i = 0; i < ids.Length; i++)
            {
                IntPtr control = ToolpathWizard.RequiredControl(session, ids[i], "ComboBox", null);
                if (!Win32Input.IsEnabled(control))
                {
                    if (Math.Abs(expecteds[i]) > 1e-9)
                    {
                        throw new ToolpathWizardError(
                            string.Format(
                                "{0}整页校验失败：精雕把该控件置为不可用，但方案要求{1}。",
                                labels[i],
                                JdpaintParameters.FormatNumber(expecteds[i])));
                    }
                    continue;
                }
                ToolpathWizard.WaitAllNumberValue(control, expecteds[i], labels[i], 1.0);
            }
            ToolpathWizardSession.Trace(
                string.Format("精雕参数页“{0}”整页回读一致。", ToolpathWizardConsts.PAGE_CONTOUR));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:177-182 (_click_next)
        public static void ClickNext(WizardSession session)
        {
            IntPtr button = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.WIZARD_NEXT_ID, "Button", true);
            Win32Input.ActivateWindow(session.Dialog);
            Win32Input.PhysicalClickWindow(button, null, null);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:185-221 (verify_tool_page)
        public static void VerifyToolPage(WizardSession session, ToolParameters toolParams, ToolLibrary library)
        {
            if (toolParams == null)
            {
                throw new ToolpathWizardError("刀具参数对象无效。");
            }
            if (library == null)
            {
                throw new ToolpathWizardError("没有加载真实刀具库。");
            }
            Tool realTool;
            try
            {
                realTool = library.GetTool(toolParams.GroupName, toolParams.ToolName);
            }
            catch (ToolLibraryError error)
            {
                throw new ToolpathWizardError(error.Message, error);
            }
            ToolpathWizardSession.WaitForParameterPage(session.Dialog, ToolpathWizardConsts.PAGE_TOOL, 1.0);
            IntPtr selectedTool = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.SELECTED_TOOL_NAME_ID, "ComboBox", null);
            ToolpathWizard.WaitAllTextValue(selectedTool, realTool.Name, "当前刀具", 2.0);
            ToolpathWizard.WaitAllTextValue(
                ToolpathWizard.RequiredControl(session, ToolpathWizardConsts.APPROACH_METHOD_ID, "ComboBox", null),
                toolParams.ApproachMethod,
                "逼近方式",
                1.0);
            ToolpathWizard.WaitAllNumberValue(
                ToolpathWizard.RequiredControl(session, ToolpathWizardConsts.MACHINING_PRECISION_ID, "ComboBox", null),
                toolParams.MachiningPrecision,
                "加工精度",
                1.0);
            ToolpathWizard.WaitAllTextValue(
                ToolpathWizard.RequiredControl(session, ToolpathWizardConsts.CUTTING_DIRECTION_ID, "ComboBox", null),
                toolParams.CuttingDirection,
                "走刀方向",
                1.0);
            ToolpathWizard.WaitAllTextValue(
                ToolpathWizard.RequiredControl(session, ToolpathWizardConsts.MACHINING_ORDER_ID, "ComboBox", null),
                toolParams.MachiningOrder,
                "加工顺序",
                1.0);
            ToolpathWizardSession.Trace(
                string.Format("精雕参数页“{0}”整页回读一致。", ToolpathWizardConsts.PAGE_TOOL));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:224-262 (apply_tool_page)
        public static void ApplyToolPage(WizardSession session, ToolParameters toolParams, ToolLibrary library)
        {
            if (toolParams == null)
            {
                throw new ToolpathWizardError("刀具参数对象无效。");
            }
            if (library == null)
            {
                throw new ToolpathWizardError("没有加载真实刀具库。");
            }
            Tool realTool;
            try
            {
                realTool = library.GetTool(toolParams.GroupName, toolParams.ToolName);
            }
            catch (ToolLibraryError error)
            {
                throw new ToolpathWizardError(error.Message, error);
            }

            ClickNext(session);
            ToolpathWizardSession.WaitForParameterPage(
                session.Dialog, ToolpathWizardConsts.PAGE_TOOL, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT);
            IntPtr tree = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.TOOL_TREE_ID, "SysTreeView32", true);
            List<AccessibleSnapshot> rows = ToolpathWizardTree.SnapshotRows(tree, "刀具树");
            ToolRowPath path = ToolpathWizardTree.FindToolRowPathIndexes(
                rows, toolParams.GroupName, toolParams.ToolName);
            ToolpathWizardTree.SelectTreeRow(session, tree, path.ToolIndex, "刀具", 4.0, path.GroupIndex);
            IntPtr toolName = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.SELECTED_TOOL_NAME_ID, "ComboBox", null);
            ToolpathWizard.WaitTextValue(toolName, realTool.Name, "当前刀具", 2.0);
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.APPROACH_METHOD_ID,
                toolParams.ApproachMethod,
                ApproachMethod.Values,
                "逼近方式");
            ToolpathWizard.SetNumber(
                session,
                ToolpathWizardConsts.MACHINING_PRECISION_ID,
                toolParams.MachiningPrecision,
                "加工精度",
                "ComboBox");
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.CUTTING_DIRECTION_ID,
                toolParams.CuttingDirection,
                CuttingDirection.Values,
                "走刀方向");
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.MACHINING_ORDER_ID,
                toolParams.MachiningOrder,
                MachiningOrder.Values,
                "加工顺序");
            VerifyToolPage(session, toolParams, library);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:265-298 (apply_cutting_page)
        public static void ApplyCuttingPage(WizardSession session, CuttingParameters cutting)
        {
            if (cutting == null)
            {
                throw new ToolpathWizardError("切削用量参数对象无效。");
            }
            ClickNext(session);
            ToolpathWizardSession.WaitForParameterPage(
                session.Dialog, ToolpathWizardConsts.PAGE_CUTTING, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT);
            ToolpathWizard.SetNumber(
                session, ToolpathWizardConsts.SPINDLE_SPEED_ID, cutting.SpindleSpeed, "主轴转速", "ComboBox");
            ToolpathWizard.SetNumber(
                session, ToolpathWizardConsts.FEED_SPEED_ID, cutting.FeedSpeed, "进给速度", "ComboBox");
            ToolpathWizard.SetNumber(
                session, ToolpathWizardConsts.CUT_DEPTH_ID, cutting.CutDepth, "吃刀深度", "ComboBox");
            IntPtr slot = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.SLOT_DEPTH_ID, "ComboBox", null);
            IntPtr spacing = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.PATH_SPACING_ID, "ComboBox", null);
            if (Win32Input.IsEnabled(slot))
            {
                ToolpathWizard.SetNumber(
                    session, ToolpathWizardConsts.SLOT_DEPTH_ID, cutting.SlotDepth, "开槽深度", "ComboBox");
            }
            if (Win32Input.IsEnabled(spacing))
            {
                ToolpathWizard.SetNumber(
                    session, ToolpathWizardConsts.PATH_SPACING_ID, cutting.PathSpacing, "路径间距", "ComboBox");
            }
            ToolpathWizard.SetNumber(
                session, ToolpathWizardConsts.RAMPING_ANGLE_ID, cutting.RampingAngle, "下刀角度", "ComboBox");
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.RAMPING_MODE_ID,
                cutting.RampingMode,
                RampingMode.Values,
                "进刀方式");
            VerifyCuttingPage(session, cutting);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:301-331 (verify_cutting_page)
        public static void VerifyCuttingPage(WizardSession session, CuttingParameters cutting)
        {
            if (cutting == null)
            {
                throw new ToolpathWizardError("切削用量参数对象无效。");
            }
            ToolpathWizardSession.WaitForParameterPage(session.Dialog, ToolpathWizardConsts.PAGE_CUTTING, 1.0);
            int[] ids = new int[]
            {
                ToolpathWizardConsts.SPINDLE_SPEED_ID,
                ToolpathWizardConsts.FEED_SPEED_ID,
                ToolpathWizardConsts.CUT_DEPTH_ID,
                ToolpathWizardConsts.SLOT_DEPTH_ID,
                ToolpathWizardConsts.PATH_SPACING_ID,
                ToolpathWizardConsts.RAMPING_ANGLE_ID
            };
            double[] expecteds = new double[]
            {
                cutting.SpindleSpeed,
                cutting.FeedSpeed,
                cutting.CutDepth,
                cutting.SlotDepth,
                cutting.PathSpacing,
                cutting.RampingAngle
            };
            string[] labels = new string[]
            {
                "主轴转速", "进给速度", "吃刀深度", "开槽深度", "路径间距", "下刀角度"
            };
            for (int i = 0; i < ids.Length; i++)
            {
                IntPtr control = ToolpathWizard.RequiredControl(session, ids[i], "ComboBox", null);
                if (!Win32Input.IsEnabled(control))
                {
                    ToolpathWizardSession.Trace(
                        string.Format("精雕参数 {0} 当前被精雕禁用，轮廓切割会忽略该字段。", labels[i]));
                    continue;
                }
                ToolpathWizard.WaitAllNumberValue(control, expecteds[i], labels[i], 1.0);
            }
            IntPtr rampingMode = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.RAMPING_MODE_ID, "ComboBox", null);
            ToolpathWizard.WaitAllTextValue(rampingMode, cutting.RampingMode, "进刀方式", 1.0);
            ToolpathWizardSession.Trace(
                string.Format("精雕参数页“{0}”整页回读一致。", ToolpathWizardConsts.PAGE_CUTTING));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:334-339 (_parameter_rows)
        public static List<AccessibleSnapshot> ParameterRows(WizardSession session, out IntPtr tree)
        {
            tree = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.PARAMETER_TREE_ID, "SysTreeView32", true);
            return ToolpathWizardTree.SnapshotRows(tree, "加工参数树");
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:342-352 (_parameter_row_index)
        public static int? ParameterRowIndex(IList<AccessibleSnapshot> rows, string name, string level)
        {
            string safeLevel = level ?? "2";
            List<int> matches = new List<int>();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null && rows[i].Name == name &&
                        ToolpathWizardTree.RowValue(rows[i]) == safeLevel)
                    {
                        matches.Add(i);
                    }
                }
            }
            if (matches.Count == 0)
            {
                return null;
            }
            if (matches.Count > 1)
            {
                throw new ToolpathWizardError(string.Format("加工参数树中的“{0}”不唯一。", name));
            }
            return matches[0];
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:355-397 (select_parameter_node)
        public static void SelectParameterNode(
            WizardSession session,
            string name,
            string parentName,
            int? expectedCombo,
            string expectedClass)
        {
            string safeClass = string.IsNullOrEmpty(expectedClass) ? "ComboBox" : expectedClass;
            IntPtr tree;
            List<AccessibleSnapshot> rows = ParameterRows(session, out tree);
            int? index = ParameterRowIndex(rows, name, "2");
            if (!index.HasValue && parentName != null)
            {
                int? parentIndex = ParameterRowIndex(rows, parentName, "1");
                if (!parentIndex.HasValue)
                {
                    throw new ToolpathWizardError(string.Format("加工参数树中没有找到“{0}”。", parentName));
                }
                ToolpathWizardTree.SelectTreeRow(session, tree, parentIndex.Value, parentName, 4.0, null);
                if (rows[parentIndex.Value].IsCollapsed)
                {
                    Win32Input.SendVirtualKey(Win32Defs.VK_RIGHT, 0.04);
                    Stopwatch expandSw = Stopwatch.StartNew();
                    while (true)
                    {
                        rows = ParameterRows(session, out tree);
                        index = ParameterRowIndex(rows, name, "2");
                        if (index.HasValue)
                        {
                            break;
                        }
                        int? curParent = ParameterRowIndex(rows, parentName, "1");
                        if (curParent.HasValue && !rows[curParent.Value].IsCollapsed)
                        {
                            break;
                        }
                        if (expandSw.Elapsed.TotalSeconds >= 1.5)
                        {
                            break;
                        }
                        ToolpathWizard.SleepOrCancel(0.04);
                    }
                }
            }
            if (!index.HasValue)
            {
                throw new ToolpathWizardError(string.Format("加工参数树中没有找到“{0}”。", name));
            }
            ToolpathWizardTree.SelectTreeRow(session, tree, index.Value, name, 4.0, null);
            if (expectedCombo.HasValue)
            {
                int comboId = expectedCombo.Value;
                try
                {
                    bool ok = Win32Input.WaitUntil(
                        delegate
                        {
                            return Win32Input.FindControl(session.Dialog, comboId, safeClass, null, false) != IntPtr.Zero;
                        },
                        3.0,
                        0.05,
                        string.Format("选中“{0}”后参数面板没有出现控件 {1}。", name, comboId),
                        false);
                    if (!ok)
                    {
                        throw new ToolpathWizardError(
                            string.Format("选中“{0}”后参数面板没有出现控件 {1}。", name, comboId));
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
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:400-438 (apply_path_page)
        public static void ApplyPathPage(WizardSession session, PathParameters pathParams)
        {
            if (pathParams == null)
            {
                throw new ToolpathWizardError("加工路径参数对象无效。");
            }
            ClickNext(session);
            ToolpathWizardSession.WaitForFinishPage(session.Dialog, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT);
            SelectParameterNode(session, "轮廓切割", null, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "Button");
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.PATH_RADIUS_COMPENSATION_ID,
                pathParams.RadiusCompensation,
                RadiusCompensation.Values,
                "路径半径补偿");
            IntPtr define = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "Button", true);
            Win32Input.EnsureCheckbox(define, pathParams.DefineCompensation);
            if (pathParams.DefineCompensation)
            {
                bool ready = Win32Input.WaitUntil(
                    delegate
                    {
                        IntPtr comp = ToolpathWizard.RequiredControl(
                            session, ToolpathWizardConsts.COMPENSATION_VALUE_ID, "Edit", null);
                        return Win32Input.IsEnabled(comp);
                    },
                    2.0,
                    0.05,
                    "勾选“定义补偿值”后补偿值仍不可输入。",
                    false);
                if (!ready)
                {
                    throw new ToolpathWizardError("勾选“定义补偿值”后补偿值仍不可输入。");
                }
                ToolpathWizard.SetNumber(
                    session, ToolpathWizardConsts.COMPENSATION_VALUE_ID, pathParams.CompensationValue, "补偿值", "Edit");
            }
            IntPtr retain = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.RETAIN_CURVE_HEIGHT_ID, "Button", true);
            Win32Input.EnsureCheckbox(retain, pathParams.RetainCurveHeight);
            IntPtr bottom = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.CUT_FROM_BOTTOM_ID, "Button", true);
            Win32Input.EnsureCheckbox(bottom, pathParams.CutFromBottom);
            ApplyApproachPage(session, pathParams);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:441-479 (apply_approach_page)
        public static void ApplyApproachPage(WizardSession session, PathParameters pathParams)
        {
            if (pathParams == null)
            {
                throw new ToolpathWizardError("加工路径参数对象无效。");
            }
            SelectParameterNode(session, "进刀方式", "进给设置", ToolpathWizardConsts.APPROACH_POSITION_ID, "ComboBox");
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.APPROACH_STYLE_ID,
                pathParams.ApproachStyle,
                ApproachStyle.Values,
                "进刀方式");
            string style = pathParams.ApproachStyle;
            if (style == "直线连接" || style == "直线相切")
            {
                ToolpathWizard.WaitControlEnabled(
                    session, ToolpathWizardConsts.APPROACH_LINE_LENGTH_ID, "Edit", "直线长度", 2.0);
                ToolpathWizard.SetNumber(
                    session,
                    ToolpathWizardConsts.APPROACH_LINE_LENGTH_ID,
                    pathParams.ApproachLineLength,
                    "直线长度",
                    "Edit");
            }
            if (style == "圆弧相切")
            {
                ToolpathWizard.WaitControlEnabled(
                    session, ToolpathWizardConsts.APPROACH_ARC_RADIUS_ID, "Edit", "圆弧半径", 2.0);
                ToolpathWizard.SetNumber(
                    session,
                    ToolpathWizardConsts.APPROACH_ARC_RADIUS_ID,
                    pathParams.ApproachArcRadius,
                    "圆弧半径",
                    "Edit");
                ToolpathWizard.SetNumber(
                    session,
                    ToolpathWizardConsts.APPROACH_ARC_ANGLE_ID,
                    pathParams.ApproachArcAngle,
                    "圆弧角度",
                    "Edit");
            }
            if (style != "关闭")
            {
                ToolpathWizard.WaitControlEnabled(
                    session, ToolpathWizardConsts.APPROACH_FAILURE_ID, "ComboBox", "计算失败时", 2.0);
                ToolpathWizard.SetCombo(
                    session,
                    ToolpathWizardConsts.APPROACH_FAILURE_ID,
                    pathParams.ApproachFailure,
                    ApproachFailure.Values,
                    "计算失败时");
            }
            ToolpathWizard.SetCombo(
                session,
                ToolpathWizardConsts.APPROACH_POSITION_ID,
                pathParams.ApproachPosition,
                ApproachPosition.Values,
                "进刀位置");
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:482-543 (verify_finish_page)
        public static void VerifyFinishPage(WizardSession session, Scheme scheme)
        {
            ToolpathWizardSession.WaitForFinishPage(session.Dialog, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT);
            SelectParameterNode(session, "轮廓切割", null, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "Button");

            IntPtr pathComp = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.PATH_RADIUS_COMPENSATION_ID, "ComboBox", null);
            ToolpathWizard.WaitAllTextValue(pathComp, scheme.Path.RadiusCompensation, "路径半径补偿", 2.0);

            IntPtr retain = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.RETAIN_CURVE_HEIGHT_ID, "Button", null);
            if (Win32Input.ControlChecked(retain) != (scheme.Path.RetainCurveHeight ? 1 : 0))
            {
                throw new ToolpathWizardError("保留曲线高度在最终确认页状态不一致。");
            }

            IntPtr bottom = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.CUT_FROM_BOTTOM_ID, "Button", null);
            if (Win32Input.ControlChecked(bottom) != (scheme.Path.CutFromBottom ? 1 : 0))
            {
                throw new ToolpathWizardError("从下向上切割在最终确认页状态不一致。");
            }

            IntPtr define = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "Button", null);
            if (Win32Input.ControlChecked(define) != (scheme.Path.DefineCompensation ? 1 : 0))
            {
                throw new ToolpathWizardError("定义补偿值在最终确认页状态不一致。");
            }
            if (scheme.Path.DefineCompensation)
            {
                IntPtr comp = ToolpathWizard.RequiredControl(
                    session, ToolpathWizardConsts.COMPENSATION_VALUE_ID, "Edit", null);
                ToolpathWizard.WaitAllNumberValue(comp, scheme.Path.CompensationValue, "补偿值", 2.0);
            }

            SelectParameterNode(session, "进刀方式", "进给设置", ToolpathWizardConsts.APPROACH_POSITION_ID, "ComboBox");
            IntPtr styleControl = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.APPROACH_STYLE_ID, "ComboBox", null);
            ToolpathWizard.WaitAllTextValue(styleControl, scheme.Path.ApproachStyle, "进刀方式", 2.0);
            if (scheme.Path.ApproachStyle == "直线连接" || scheme.Path.ApproachStyle == "直线相切")
            {
                IntPtr lineControl = ToolpathWizard.RequiredControl(
                    session, ToolpathWizardConsts.APPROACH_LINE_LENGTH_ID, "Edit", null);
                ToolpathWizard.WaitAllNumberValue(lineControl, scheme.Path.ApproachLineLength, "直线长度", 2.0);
            }
            if (scheme.Path.ApproachStyle == "圆弧相切")
            {
                IntPtr radiusControl = ToolpathWizard.RequiredControl(
                    session, ToolpathWizardConsts.APPROACH_ARC_RADIUS_ID, "Edit", null);
                ToolpathWizard.WaitAllNumberValue(radiusControl, scheme.Path.ApproachArcRadius, "圆弧半径", 2.0);
                IntPtr angleControl = ToolpathWizard.RequiredControl(
                    session, ToolpathWizardConsts.APPROACH_ARC_ANGLE_ID, "Edit", null);
                ToolpathWizard.WaitAllNumberValue(angleControl, scheme.Path.ApproachArcAngle, "圆弧角度", 2.0);
            }
            if (scheme.Path.ApproachStyle != "关闭")
            {
                IntPtr failureControl = ToolpathWizard.RequiredControl(
                    session, ToolpathWizardConsts.APPROACH_FAILURE_ID, "ComboBox", null);
                ToolpathWizard.WaitAllTextValue(failureControl, scheme.Path.ApproachFailure, "计算失败时", 2.0);
            }
            IntPtr approach = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.APPROACH_POSITION_ID, "ComboBox", null);
            ToolpathWizard.WaitAllTextValue(approach, scheme.Path.ApproachPosition, "进刀位置", 2.0);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:546-556 (apply_scheme_until_confirmation)
        public static void ApplySchemeUntilConfirmation(WizardSession session, Scheme scheme, ToolLibrary library)
        {
            if (scheme == null)
            {
                throw new ToolpathWizardError("加工方案对象无效。");
            }
            using (new ComInitialization())
            {
                ApplyContourPage(session, scheme.Contour);
                ApplyToolPage(session, scheme.Tool, library);
                ApplyCuttingPage(session, scheme.Cutting);
                ApplyPathPage(session, scheme.Path);
                VerifyFinishPage(session, scheme);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:559-578 (_click_finish_and_wait)
        public static void ClickFinishAndWait(WizardSession session)
        {
            IntPtr finish = ToolpathWizard.RequiredControl(
                session, ToolpathWizardConsts.WIZARD_FINISH_ID, "Button", true);
            Win32Input.ActivateWindow(session.Dialog);
            session.FinishClicked = true;
            Win32Input.PhysicalClickWindow(finish, null, null);
            try
            {
                bool closed = Win32Input.WaitUntil(
                    delegate { return !Win32Defs.IsWindow(session.Dialog); },
                    ToolpathWizardConsts.FINISH_TIMEOUT,
                    0.05,
                    "精雕生成刀路超时，路径向导仍未关闭。",
                    false);
                if (!closed)
                {
                    throw new ToolpathWizardError("精雕生成刀路超时，路径向导仍未关闭。");
                }
                bool restored = Win32Input.WaitUntil(
                    delegate
                    {
                        return session.Window != null &&
                            Win32Defs.IsWindow(session.Window.Main) &&
                            Win32Input.IsEnabled(session.Window.Main);
                    },
                    ToolpathWizardConsts.FINISH_TIMEOUT,
                    0.05,
                    "生成刀路后精雕主窗口没有恢复。",
                    false);
                if (!restored)
                {
                    throw new ToolpathWizardError("生成刀路后精雕主窗口没有恢复。");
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
            session.Finished = true;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:598-606 (pure field formatter)
        public static string FormatWizardFieldText(string rawText, string suffix)
        {
            string raw = (rawText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(raw))
            {
                return "-";
            }
            if (!string.IsNullOrEmpty(suffix))
            {
                try
                {
                    double num = Win32Input.ParseNumber(raw);
                    return JdpaintParameters.FormatNumber(num) + suffix;
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_pages.format_field", ex);
                }
            }
            return raw;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:581-606 (_read_wizard_field)
        public static string ReadWizardField(IntPtr dialog, int controlId, string suffix, bool isCheck)
        {
            IntPtr ctrl = Win32Input.FindControl(dialog, controlId, null, null, false);
            if (ctrl == IntPtr.Zero || !Win32Input.IsVisible(ctrl))
            {
                return "-";
            }
            if (isCheck)
            {
                return Win32Input.ControlChecked(ctrl) != 0 ? "是" : "否";
            }
            string raw = string.Empty;
            try
            {
                raw = (Accessibility.ControlValue(ctrl) ?? string.Empty).Trim();
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_pages.read_field.msaa", ex);
                raw = string.Empty;
            }
            if (string.IsNullOrEmpty(raw))
            {
                try
                {
                    raw = (Win32Input.ControlText(ctrl, true) ?? string.Empty).Trim();
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_pages.read_field.text", ex);
                    raw = string.Empty;
                }
            }
            return FormatWizardFieldText(raw, suffix);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:609-622 (_advance_wizard_page)
        public static void AdvanceWizardPage(WizardSession session, string expectedTitle, double timeout)
        {
            string prevTitle = Win32Input.WindowText(session.Dialog);
            ClickNext(session);
            bool ok = Win32Input.WaitUntil(
                delegate
                {
                    if (!Win32Defs.IsWindow(session.Dialog))
                    {
                        return false;
                    }
                    string cur = Win32Input.WindowText(session.Dialog);
                    return cur == expectedTitle || (!string.IsNullOrEmpty(cur) && cur != prevTitle);
                },
                timeout,
                0.05,
                string.Format("精雕向导未能切换到“{0}”页面。", expectedTitle),
                false);
            if (!ok)
            {
                throw new ToolpathWizardError(string.Format("精雕向导未能切换到“{0}”页面。", expectedTitle));
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:625-635 (_resolve_tool_meta)
        public static ToolMetaResult ResolveToolMeta(string toolRaw, ToolLibrary library)
        {
            string toolClean = (toolRaw ?? string.Empty).Trim();
            string toolGroup = "-";
            if (toolClean.StartsWith("[", StringComparison.Ordinal) && toolClean.IndexOf(']') >= 0)
            {
                int idx = toolClean.IndexOf(']');
                string tstr = toolClean.Substring(1, idx - 1);
                if (!string.IsNullOrEmpty(tstr))
                {
                    toolGroup = tstr + (tstr.EndsWith("刀", StringComparison.Ordinal) ? string.Empty : "刀");
                }
            }
            string resolvedGroup;
            Tool realTool = ToolLibraryReader.FindToolInLibrary(library, toolGroup, toolClean, null, out resolvedGroup);
            return new ToolMetaResult(resolvedGroup, string.IsNullOrEmpty(toolClean) ? "-" : toolClean, realTool);
        }

        private static string FormatMm(double val)
        {
            return JdpaintParameters.FormatNumber(val) + " mm";
        }

        private static string FormatDeg(double val)
        {
            return JdpaintParameters.FormatNumber(val) + " 度";
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:638-724 (read_all_wizard_pages)
        public static List<WizardPageSection> ReadAllWizardPages(
            WizardSession session,
            ToolLibrary library,
            double timeout)
        {
            if (session == null || !Win32Defs.IsWindow(session.Dialog))
            {
                throw new ToolpathWizardError("精雕路径向导未打开，无法读取参数。");
            }
            List<KeyValuePair<string, string>> p1Rows = new List<KeyValuePair<string, string>>();
            List<KeyValuePair<string, string>> p2Rows = new List<KeyValuePair<string, string>>();
            List<KeyValuePair<string, string>> p3Rows = new List<KeyValuePair<string, string>>();
            List<KeyValuePair<string, string>> p4Rows = new List<KeyValuePair<string, string>>();

            using (new ComInitialization())
            {
                // Page 1: 设定加工范围
                ToolpathWizardSession.WaitForParameterPage(session.Dialog, ToolpathWizardConsts.PAGE_CONTOUR, timeout);
                p1Rows.Add(new KeyValuePair<string, string>("半径补偿", ReadWizardField(session.Dialog, ToolpathWizardConsts.RADIUS_COMPENSATION_ID, "", false)));
                p1Rows.Add(new KeyValuePair<string, string>("表面高度", ReadWizardField(session.Dialog, ToolpathWizardConsts.SURFACE_HEIGHT_ID, " mm", false)));
                p1Rows.Add(new KeyValuePair<string, string>("加工深度", ReadWizardField(session.Dialog, ToolpathWizardConsts.MACHINING_DEPTH_ID, " mm", false)));
                p1Rows.Add(new KeyValuePair<string, string>("侧面角度", ReadWizardField(session.Dialog, ToolpathWizardConsts.SIDE_ANGLE_ID, " 度", false)));
                p1Rows.Add(new KeyValuePair<string, string>("加工余量", ReadWizardField(session.Dialog, ToolpathWizardConsts.ALLOWANCE_ID, " mm", false)));

                // Page 2: 选择加工刀具
                AdvanceWizardPage(session, ToolpathWizardConsts.PAGE_TOOL, timeout);
                string toolRaw = ReadWizardField(session.Dialog, ToolpathWizardConsts.SELECTED_TOOL_NAME_ID, "", false);
                ToolMetaResult meta = ResolveToolMeta(toolRaw == "-" ? string.Empty : toolRaw, library);
                Tool realTool = meta.RealTool;
                p2Rows.Add(new KeyValuePair<string, string>("刀具组", meta.ToolGroup));
                p2Rows.Add(new KeyValuePair<string, string>("刀具", meta.ToolClean));
                p2Rows.Add(new KeyValuePair<string, string>("刀具类型", realTool != null ? realTool.Group : (string.IsNullOrEmpty(meta.ToolGroup) ? "-" : meta.ToolGroup)));
                p2Rows.Add(new KeyValuePair<string, string>("名义直径", realTool != null ? FormatMm(realTool.ShankDiameter) : "-"));
                p2Rows.Add(new KeyValuePair<string, string>("切削直径", realTool != null ? FormatMm(realTool.CuttingDiameter) : "-"));
                p2Rows.Add(new KeyValuePair<string, string>("刀尖直径", realTool != null ? FormatMm(realTool.TipDiameter) : "-"));
                p2Rows.Add(new KeyValuePair<string, string>("锥度角", realTool != null ? FormatDeg(realTool.TaperAngle) : "-"));
                p2Rows.Add(new KeyValuePair<string, string>("圆角半径", realTool != null ? FormatMm(realTool.CornerRadius) : "-"));
                p2Rows.Add(new KeyValuePair<string, string>("逼近方式", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_METHOD_ID, "", false)));
                p2Rows.Add(new KeyValuePair<string, string>("加工精度", ReadWizardField(session.Dialog, ToolpathWizardConsts.MACHINING_PRECISION_ID, " mm", false)));
                p2Rows.Add(new KeyValuePair<string, string>("走刀方向", ReadWizardField(session.Dialog, ToolpathWizardConsts.CUTTING_DIRECTION_ID, "", false)));
                p2Rows.Add(new KeyValuePair<string, string>("加工顺序", ReadWizardField(session.Dialog, ToolpathWizardConsts.MACHINING_ORDER_ID, "", false)));

                // Page 3: 设定切削用量
                AdvanceWizardPage(session, ToolpathWizardConsts.PAGE_CUTTING, timeout);
                p3Rows.Add(new KeyValuePair<string, string>("主轴转速", ReadWizardField(session.Dialog, ToolpathWizardConsts.SPINDLE_SPEED_ID, " r/min", false)));
                p3Rows.Add(new KeyValuePair<string, string>("进给速度", ReadWizardField(session.Dialog, ToolpathWizardConsts.FEED_SPEED_ID, "", false)));
                p3Rows.Add(new KeyValuePair<string, string>("吃刀深度", ReadWizardField(session.Dialog, ToolpathWizardConsts.CUT_DEPTH_ID, " mm", false)));
                p3Rows.Add(new KeyValuePair<string, string>("开槽深度", ReadWizardField(session.Dialog, ToolpathWizardConsts.SLOT_DEPTH_ID, " mm", false)));
                p3Rows.Add(new KeyValuePair<string, string>("路径间距", ReadWizardField(session.Dialog, ToolpathWizardConsts.PATH_SPACING_ID, " mm", false)));
                p3Rows.Add(new KeyValuePair<string, string>("下刀角度", ReadWizardField(session.Dialog, ToolpathWizardConsts.RAMPING_ANGLE_ID, " 度", false)));
                p3Rows.Add(new KeyValuePair<string, string>("进刀方式", ReadWizardField(session.Dialog, ToolpathWizardConsts.RAMPING_MODE_ID, "", false)));

                // Page 4: 加工路径参数
                ClickNext(session);
                ToolpathWizardSession.WaitForFinishPage(session.Dialog, timeout);
                SelectParameterNode(session, "轮廓切割", null, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "Button");
                p4Rows.Add(new KeyValuePair<string, string>("半径补偿", ReadWizardField(session.Dialog, ToolpathWizardConsts.PATH_RADIUS_COMPENSATION_ID, "", false)));
                p4Rows.Add(new KeyValuePair<string, string>("定义补偿值", ReadWizardField(session.Dialog, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "", true)));
                p4Rows.Add(new KeyValuePair<string, string>("补偿值", ReadWizardField(session.Dialog, ToolpathWizardConsts.COMPENSATION_VALUE_ID, " mm", false)));
                p4Rows.Add(new KeyValuePair<string, string>("保留曲线高度", ReadWizardField(session.Dialog, ToolpathWizardConsts.RETAIN_CURVE_HEIGHT_ID, "", true)));
                p4Rows.Add(new KeyValuePair<string, string>("从下向上切割", ReadWizardField(session.Dialog, ToolpathWizardConsts.CUT_FROM_BOTTOM_ID, "", true)));

                SelectParameterNode(session, "进刀方式", "进给设置", ToolpathWizardConsts.APPROACH_POSITION_ID, "ComboBox");
                p4Rows.Add(new KeyValuePair<string, string>("进刀方式", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_STYLE_ID, "", false)));
                p4Rows.Add(new KeyValuePair<string, string>("直线长度", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_LINE_LENGTH_ID, " mm", false)));
                p4Rows.Add(new KeyValuePair<string, string>("圆弧半径", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_ARC_RADIUS_ID, " mm", false)));
                p4Rows.Add(new KeyValuePair<string, string>("圆弧角度", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_ARC_ANGLE_ID, " 度", false)));
                p4Rows.Add(new KeyValuePair<string, string>("计算失败时", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_FAILURE_ID, "", false)));
                p4Rows.Add(new KeyValuePair<string, string>("进刀位置", ReadWizardField(session.Dialog, ToolpathWizardConsts.APPROACH_POSITION_ID, "", false)));
            }

            List<WizardPageSection> sections = new List<WizardPageSection>(4);
            sections.Add(new WizardPageSection("1 轮廓切割", p1Rows, 2));
            sections.Add(new WizardPageSection("2 刀具参数", p2Rows, 2));
            sections.Add(new WizardPageSection("3 切削用量", p3Rows, 2));
            sections.Add(new WizardPageSection("4 加工路径", p4Rows, 2));
            return sections;
        }

        // Adapter mapping 4-page sections to IToolpathWizardBridge Dictionary contract.
        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_pages.py:718-724 + path_template_consts.py:48
        public static Dictionary<string, object> ToBridgeDictionary(List<WizardPageSection> sections)
        {
            Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.Ordinal);
            List<WizardPageSection> safeSections = sections ?? new List<WizardPageSection>();
            List<Dictionary<string, object>> pages = new List<Dictionary<string, object>>(safeSections.Count);
            for (int i = 0; i < safeSections.Count; i++)
            {
                WizardPageSection s = safeSections[i];
                Dictionary<string, object> page = new Dictionary<string, object>(StringComparer.Ordinal);
                page["title"] = s.Title;
                page["columns"] = s.Columns;
                page["rows"] = s.Rows;
                pages.Add(page);
                result[s.Title] = s.Rows;
            }
            result["groups"] = safeSections;
            result["pages"] = pages;
            return result;
        }
    }
}
