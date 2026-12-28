using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:98-127 (click candidate tuple)
    public struct RowClickCandidate
    {
        public readonly double Factor;
        public readonly int X;
        public readonly int Y;

        public RowClickCandidate(double factor, int x, int y)
        {
            Factor = factor;
            X = x;
            Y = y;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:48-87 (group/tool index pair)
    public struct ToolRowPath
    {
        public readonly int GroupIndex;
        public readonly int ToolIndex;

        public ToolRowPath(int groupIndex, int toolIndex)
        {
            GroupIndex = groupIndex;
            ToolIndex = toolIndex;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:1-290
    /// <summary>
    /// Tree-row helpers for the JDPaint contour-toolpath wizard.
    /// </summary>
    public static class ToolpathWizardTree
    {
        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:19-24 (_snapshot_rows)
        public static List<AccessibleSnapshot> SnapshotRows(IntPtr treeHwnd, string label)
        {
            try
            {
                return Accessibility.DirectChildren(treeHwnd);
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(string.Format("无法读取{0}：{1}", label, error.Message), error);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:27-29 (_row_value)
        public static string RowValue(AccessibleSnapshot row)
        {
            if (row == null)
            {
                return string.Empty;
            }
            return ToolpathWizard.Normalized(row.Value);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:32-40 (find_contour_row_index)
        public static int FindContourRowIndex(IList<AccessibleSnapshot> rows)
        {
            List<int> matches = new List<int>();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null && rows[i].Name == "轮廓切割")
                    {
                        matches.Add(i);
                    }
                }
            }
            if (matches.Count != 1)
            {
                throw new ToolpathWizardError("加工方法树中没有唯一的“轮廓切割”。");
            }
            return matches[0];
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:43-46 (find_tool_row_index)
        public static int FindToolRowIndex(IList<AccessibleSnapshot> rows, string groupName, string toolName)
        {
            return FindToolRowPathIndexes(rows, groupName, toolName).ToolIndex;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:49-87 (find_tool_row_path_indexes)
        public static ToolRowPath FindToolRowPathIndexes(
            IList<AccessibleSnapshot> rows,
            string groupName,
            string toolName)
        {
            string safeGroup = groupName ?? string.Empty;
            string safeTool = toolName ?? string.Empty;
            List<int> systemRows = new List<int>();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null && rows[i].Name == "系统刀具库" && RowValue(rows[i]) == "0")
                    {
                        systemRows.Add(i);
                    }
                }
            }
            if (systemRows.Count != 1)
            {
                throw new ToolpathWizardError("刀具树中没有唯一的“系统刀具库”。");
            }
            int systemIndex = systemRows[0];
            List<int> groupRows = new List<int>();
            for (int i = systemIndex + 1; i < rows.Count; i++)
            {
                AccessibleSnapshot row = rows[i];
                string rv = RowValue(row);
                if (rv == "0")
                {
                    break;
                }
                if (row != null && row.Name == safeGroup && rv == "1")
                {
                    groupRows.Add(i);
                }
            }
            if (groupRows.Count != 1)
            {
                throw new ToolpathWizardError(
                    string.Format("系统刀具库中没有唯一的刀具组“{0}”。", safeGroup));
            }
            int groupIndex = groupRows[0];
            int cursor = groupIndex + 1;
            List<int> matches = new List<int>();
            while (cursor < rows.Count && RowValue(rows[cursor]) == "2")
            {
                if (rows[cursor] != null && rows[cursor].Name == safeTool)
                {
                    matches.Add(cursor);
                }
                cursor++;
            }
            if (matches.Count == 0)
            {
                throw new ToolpathWizardError(
                    string.Format("刀具组“{0}”中没有刀具“{1}”。", safeGroup, safeTool));
            }
            if (matches.Count != 1)
            {
                throw new ToolpathWizardError(
                    string.Format("刀具组“{0}”中的刀具“{1}”不唯一。", safeGroup, safeTool));
            }
            return new ToolRowPath(groupIndex, matches[0]);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:90-95 (_selected_indexes)
        public static List<int> SelectedIndexes(IntPtr treeHwnd)
        {
            try
            {
                return Accessibility.DirectSelectedIndexes(treeHwnd);
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(
                    string.Format("无法读取精雕树当前选中项：{0}", error.Message), error);
            }
        }

        private static bool IsSingleSelected(IList<int> indexes, int expected)
        {
            return indexes != null && indexes.Count == 1 && indexes[0] == expected;
        }

        private static string FormatIndexes(IList<int> indexes)
        {
            if (indexes == null || indexes.Count == 0)
            {
                return "[]";
            }
            string[] parts = new string[indexes.Count];
            for (int i = 0; i < indexes.Count; i++)
            {
                parts[i] = indexes[i].ToString();
            }
            return "[" + string.Join(", ", parts) + "]";
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:98-127 (row_click_candidates)
        public static List<RowClickCandidate> RowClickCandidates(
            Win32Defs.RECT? location,
            Win32Defs.RECT treeRect,
            double preferredScale)
        {
            List<RowClickCandidate> result = new List<RowClickCandidate>();
            if (!location.HasValue)
            {
                return result;
            }
            Win32Defs.RECT loc = location.Value;
            if (loc.right <= loc.left || loc.bottom <= loc.top)
            {
                return result;
            }
            double centerX = ((double)loc.left + (double)loc.right) / 2.0;
            double centerY = ((double)loc.top + (double)loc.bottom) / 2.0;
            double[] rawFactors = new double[] { preferredScale, 1.0, 1.25, 1.5, 2.0, 0.75 };
            List<double> factors = new List<double>();
            for (int i = 0; i < rawFactors.Length; i++)
            {
                double factor = Math.Round(rawFactors[i], 4);
                if (factor > 0.0 && !factors.Contains(factor))
                {
                    factors.Add(factor);
                }
            }
            for (int i = 0; i < factors.Count; i++)
            {
                double factor = factors[i];
                int x = (int)Math.Round(centerX * factor);
                int y = (int)Math.Round(centerY * factor);
                if (treeRect.left <= x && x < treeRect.right &&
                    treeRect.top <= y && y < treeRect.bottom)
                {
                    result.Add(new RowClickCandidate(factor, x, y));
                }
            }
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:130-154 (_row_click_point)
        public static RowClickCandidate? RowClickPoint(IntPtr treeHwnd, AccessibleSnapshot row, string label)
        {
            if (row == null || !row.HasVisibleRect())
            {
                return null;
            }
            Win32Defs.RECT treeRect = Win32Input.WindowRect(treeHwnd);
            double prefScale = Win32Input.SystemDpiScale();
            try
            {
                Win32Defs.RECT rootLoc;
                using (AccessibleTree tree = Accessibility.OpenAccessible(treeHwnd))
                {
                    rootLoc = tree.Self.Location();
                }
                double accW = (double)(rootLoc.right - rootLoc.left);
                double winW = (double)(treeRect.right - treeRect.left);
                if (accW > 10.0 && winW > 10.0)
                {
                    double ratio = winW / accW;
                    prefScale = Math.Abs(ratio - 1.0) <= 0.05 ? 1.0 : ratio;
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_tree.row_click_point." + (label ?? "tree"), ex);
            }
            List<RowClickCandidate> candidates = RowClickCandidates(row.Location, treeRect, prefScale);
            for (int i = 0; i < candidates.Count; i++)
            {
                RowClickCandidate c = candidates[i];
                if (Win32Input.PointHitsWindow(c.X, c.Y, treeHwnd))
                {
                    return c;
                }
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:157-174 (_click_tree_row)
        public static bool ClickTreeRow(
            WizardSession session,
            IntPtr treeHwnd,
            AccessibleSnapshot row,
            int targetIndex,
            string label)
        {
            RowClickCandidate? point = RowClickPoint(treeHwnd, row, label);
            if (!point.HasValue)
            {
                return false;
            }
            Win32Defs.RECT treeRect = Win32Input.WindowRect(treeHwnd);
            Win32Input.ActivateWindow(session.Dialog);
            Win32Input.PhysicalClickWindow(
                treeHwnd, point.Value.X - treeRect.left, point.Value.Y - treeRect.top);
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 2.0)
            {
                List<int> actual = SelectedIndexes(treeHwnd);
                if (IsSingleSelected(actual, targetIndex))
                {
                    return true;
                }
                ToolpathWizard.SleepOrCancel(0.03);
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:177-215 (_navigate_tree_row)
        public static bool NavigateTreeRow(
            WizardSession session,
            IntPtr treeHwnd,
            int targetIndex,
            string label)
        {
            Win32Input.ActivateWindow(session.Dialog);
            Win32Input.SendVirtualKey(Win32Defs.VK_HOME, 0.12);
            Stopwatch homeSw = Stopwatch.StartNew();
            List<int> current = new List<int>();
            while (homeSw.Elapsed.TotalSeconds < 1.5)
            {
                current = SelectedIndexes(treeHwnd);
                if (IsSingleSelected(current, 0))
                {
                    break;
                }
                ToolpathWizard.SleepOrCancel(0.06);
            }
            if (!IsSingleSelected(current, 0))
            {
                throw new ToolpathWizardError(
                    string.Format("{0}树无法从顶部建立导航选中项，当前选中：{1}。", label, FormatIndexes(current)));
            }
            for (int step = 0; step < 512; step++)
            {
                if (IsSingleSelected(current, targetIndex))
                {
                    return true;
                }
                if (current == null || current.Count != 1)
                {
                    throw new ToolpathWizardError(
                        string.Format("{0}树导航选中项不唯一：{1}。", label, FormatIndexes(current)));
                }
                int before = current[0];
                Win32Input.SendVirtualKey(Win32Defs.VK_DOWN, 0.035);
                Stopwatch moveSw = Stopwatch.StartNew();
                bool moved = false;
                while (moveSw.Elapsed.TotalSeconds < 0.8)
                {
                    current = SelectedIndexes(treeHwnd);
                    if (current != null && current.Count == 1 && current[0] != before)
                    {
                        moved = true;
                        break;
                    }
                    ToolpathWizard.SleepOrCancel(0.035);
                }
                if (!moved)
                {
                    throw new ToolpathWizardError(
                        string.Format(
                            "{0}树无法继续向下导航，当前第 {1} 行，目标第 {2} 行。",
                            label, before + 1, targetIndex + 1));
                }
                if (current[0] > targetIndex)
                {
                    throw new ToolpathWizardError(
                        string.Format("{0}目标行当前未展开，无法通过可见树行到达。", label));
                }
            }
            throw new ToolpathWizardError(string.Format("{0}树导航超过安全步数。", label));
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:218-228 (_wait_target_row_visible)
        public static List<AccessibleSnapshot> WaitTargetRowVisible(
            IntPtr treeHwnd,
            int targetIndex,
            string label,
            double timeout)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                List<AccessibleSnapshot> rows = SnapshotRows(treeHwnd, label);
                if (targetIndex < rows.Count && rows[targetIndex].HasVisibleRect())
                {
                    return rows;
                }
                ToolpathWizard.SleepOrCancel(0.08);
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:231-247 (_expand_tool_group)
        public static List<AccessibleSnapshot> ExpandToolGroup(
            WizardSession session,
            IntPtr treeHwnd,
            int targetIndex,
            int? parentIndex,
            string label)
        {
            List<AccessibleSnapshot> rows = SnapshotRows(treeHwnd, label);
            if (!parentIndex.HasValue || parentIndex.Value < 0 || parentIndex.Value >= rows.Count)
            {
                throw new ToolpathWizardError(
                    string.Format("{0}目标行当前不可见，且没有可展开的上级刀具组。", label));
            }
            AccessibleSnapshot parent = rows[parentIndex.Value];
            NavigateTreeRow(session, treeHwnd, parentIndex.Value, label);
            if (!parent.IsCollapsed)
            {
                return rows;
            }
            Win32Input.SendVirtualKey(Win32Defs.VK_RIGHT, 0.18);
            List<AccessibleSnapshot> visibleRows = WaitTargetRowVisible(treeHwnd, targetIndex, label, 2.0);
            if (visibleRows == null)
            {
                return SnapshotRows(treeHwnd, label);
            }
            return visibleRows;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_tree.py:250-290 (select_tree_row)
        public static int SelectTreeRow(
            WizardSession session,
            IntPtr treeHwnd,
            int targetIndex,
            string label,
            double timeout,
            int? parentIndex)
        {
            if (targetIndex < 0)
            {
                throw new ToolpathWizardError(string.Format("{0}的目标行无效。", label));
            }
            if (IsSingleSelected(SelectedIndexes(treeHwnd), targetIndex))
            {
                return targetIndex;
            }
            if (!Win32Input.IsEnabled(treeHwnd))
            {
                throw new ToolpathWizardError(string.Format("{0}当前不可用。", label));
            }

            List<AccessibleSnapshot> rows = SnapshotRows(treeHwnd, label);
            if (targetIndex >= rows.Count)
            {
                throw new ToolpathWizardError(
                    string.Format("{0}目标行超出当前树范围：第 {1} 行。", label, targetIndex + 1));
            }
            AccessibleSnapshot targetRow = rows[targetIndex];
            if (ClickTreeRow(session, treeHwnd, targetRow, targetIndex, label))
            {
                return targetIndex;
            }

            if (!targetRow.HasVisibleRect() && parentIndex.HasValue)
            {
                rows = ExpandToolGroup(session, treeHwnd, targetIndex, parentIndex, label);
                targetRow = rows[targetIndex];
                if (ClickTreeRow(session, treeHwnd, targetRow, targetIndex, label))
                {
                    return targetIndex;
                }
            }

            NavigateTreeRow(session, treeHwnd, targetIndex, label);
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate { return IsSingleSelected(SelectedIndexes(treeHwnd), targetIndex); },
                    timeout,
                    0.05,
                    string.Format("{0}选中项读回不一致：期望第 {1} 行。", label, targetIndex + 1),
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError(
                        string.Format("{0}选中项读回不一致：期望第 {1} 行。", label, targetIndex + 1));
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
            return targetIndex;
        }
    }
}
