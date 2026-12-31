using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Contracts;
using PureCS.Core.Common;
using PureCS.Core.Dimension;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    public sealed class BzRunOptions
    {
        public string CleanLayer;
        public string Mode;
        public List<string> Handles;
        public List<string> ExcludedLayers;
        public List<int> BaselineColors;
        public string ReferenceCutHandle;
        public bool Interactive;
        public bool CheckOnly;
        public DimensionOptions DimensionOptions;

        // V2 Source: src/dimension_cad.py:617-622 (run_once options)
        public BzRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            Mode = "plain";
            Handles = new List<string>();
            ExcludedLayers = new List<string>();
            BaselineColors = new List<int>();
            ReferenceCutHandle = "";
            Interactive = false;
            CheckOnly = false;
            DimensionOptions = new DimensionOptions();
        }
    }

    public sealed class BzDimensionRecord
    {
        public string SourceHandle;
        public string Kind;
        public string DimHandle;
        public string DisplayText;
        public string EntityType;

        // V2 Source: src/dimension_cad.py:322-336 (_parse_result made row)
        public BzDimensionRecord()
        {
            SourceHandle = "";
            Kind = "";
            DimHandle = "";
            DisplayText = "";
            EntityType = "";
        }
    }

    public sealed class BzSkippedItem
    {
        public string Handle;
        public string Reason;

        // V2 Source: src/dimension_core.py:389-410 (skipped row)
        public BzSkippedItem()
        {
            Handle = "";
            Reason = "";
        }

        // V2 Source: src/dimension_core.py:389-410 (skipped row)
        public BzSkippedItem(string handle, string reason)
        {
            Handle = handle ?? "";
            Reason = reason ?? "";
        }
    }

    public sealed class BzApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public string Mode;
        public string Layer;
        public string DimStyleName;
        public List<int> BaselineColors;
        public int MatchedCount;
        public int SegmentedCount;
        public int FallbackCount;
        public int ExpectedCount;
        public int ActualCount;
        public string CutReference;
        public string CutAxis;
        public List<BzDimensionRecord> Dimensions;
        public List<BzSkippedItem> Skipped;
        public List<string> Problems;
        public string Message;

        // V2 Source: src/dimension_cad.py:608-613 + 740-770 (apply result)
        public BzApplyResult()
        {
            Mode = "plain";
            Layer = "";
            DimStyleName = "";
            BaselineColors = new List<int>();
            CutReference = "";
            CutAxis = "";
            Dimensions = new List<BzDimensionRecord>();
            Skipped = new List<BzSkippedItem>();
            Problems = new List<string>();
            Message = "";
        }

        // V2 Source: src/dimension_cad.py:608-613 (serializable BZ report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["mode"] = Mode ?? "plain";
            root["layer"] = Layer ?? "";
            root["dim_style_name"] = DimStyleName ?? "";
            root["matched_count"] = MatchedCount;
            root["segmented_count"] = SegmentedCount;
            root["fallback_count"] = FallbackCount;
            root["expected_count"] = ExpectedCount;
            root["actual_count"] = ActualCount;
            root["cut_reference"] = CutReference ?? "";
            root["cut_axis"] = CutAxis ?? "";
            root["message"] = Message ?? "";

            List<object> colorRows = new List<object>();
            for (int i = 0; i < BaselineColors.Count; i++)
            {
                colorRows.Add(BaselineColors[i]);
            }
            root["baseline_colors"] = colorRows;
            root["problems"] = ToStringObjects(Problems);

            List<object> dimRows = new List<object>();
            for (int i = 0; i < Dimensions.Count; i++)
            {
                BzDimensionRecord d = Dimensions[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["source"] = d.SourceHandle ?? "";
                row["kind"] = d.Kind ?? "";
                row["handle"] = d.DimHandle ?? "";
                row["display_text"] = d.DisplayText ?? "";
                row["entity_type"] = d.EntityType ?? "";
                dimRows.Add(row);
            }
            root["dimensions"] = dimRows;

            List<object> skippedRows = new List<object>();
            for (int i = 0; i < Skipped.Count; i++)
            {
                BzSkippedItem s = Skipped[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["handle"] = s.Handle ?? "";
                row["reason"] = s.Reason ?? "";
                skippedRows.Add(row);
            }
            root["skipped"] = skippedRows;

            return root;
        }

        // V2 Source: src/dimension_cad.py:608-613 (serializable BZ report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }

        // V2 Source: src/dimension_cad.py:608-613 (string list helper)
        private static List<object> ToStringObjects(List<string> values)
        {
            return CadEntityUtils.ToStringObjects(values);
        }
    }

    /// <summary>
    /// Task 06 (BZ): one-click dimensioning using PureCS.Core.Dimension.DimensionCore.
    /// Mirrors V2 src/dimension_cad.py. Supports plain and cutline modes, non-interactive
    /// full/handle-set runs, and interactive selection. All style settings come from
    /// DimensionOptions with zero hardcoded style constants. Never auto-saves the drawing.
    /// </summary>
    public static partial class Task06Dimension
    {
        // V2 Source: src/dimension_cad.py:617-781 (run_once non-interactive)
        public static BzApplyResult RunAll()
        {
            return Run(new BzRunOptions());
        }

        // V2 Source: src/dimension_cad.py:617-781 (run_once interactive)
        public static BzApplyResult RunInteractive(string mode)
        {
            BzRunOptions options = new BzRunOptions();
            options.Mode = string.Equals(mode, "cutline", StringComparison.OrdinalIgnoreCase)
                ? "cutline"
                : "plain";
            return RunInteractive(options);
        }

        // V2 Source: src/dimension_cad.py:617-781 (run_once interactive with options)
        public static BzApplyResult RunInteractive(BzRunOptions options)
        {
            BzRunOptions opts = options ?? new BzRunOptions();
            opts.Interactive = true;
            opts.Mode = string.Equals(opts.Mode, "cutline", StringComparison.OrdinalIgnoreCase)
                ? "cutline"
                : "plain";
            return Run(opts);
        }

        // V2 Source: src/dimension_cad.py:617-781 (run_once)
        public static BzApplyResult Run(BzRunOptions options)
        {
            BzRunOptions opts = options ?? new BzRunOptions();
            string mode = string.Equals(opts.Mode, "cutline", StringComparison.OrdinalIgnoreCase)
                ? "cutline"
                : "plain";
            string cleanLayer = Defaults.NormalizeLayerName(
                opts.CleanLayer, Defaults.CLEAN_DEFAULT_LAYER);
            DimensionOptions dimOpts = opts.DimensionOptions ?? new DimensionOptions();
            DimensionStyle resolvedStyle = DimensionCore.ResolveStyle(dimOpts);
            string dimLayer = Defaults.NormalizeLayerName(
                dimOpts.DimensionLayer, DimensionCore.DIMENSION_LAYER);
            dimOpts.DimensionLayer = dimLayer;

            BzApplyResult result = new BzApplyResult();
            result.Mode = mode;
            result.Layer = dimLayer;
            result.CheckOnly = opts.CheckOnly;
            result.DimStyleName = ComputeDimStyleName(resolvedStyle);

            if (Defaults.IsSameLayer(dimLayer, cleanLayer))
            {
                result.Message = "【一键标注尺寸】标注输出图层不能与隔离图层同名。";
                result.Problems.Add(result.Message);
                PluginLog.Error("Task06Dimension: " + result.Message);
                return result;
            }

            Document document;
            try
            {
                document = Application.DocumentManager.MdiActiveDocument;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task06Dimension: unable to acquire active document", ex);
                result.Message = "无法获取当前 AutoCAD 图纸：" + ex.Message;
                return result;
            }
            if (document == null || document.Database == null)
            {
                result.Message = "未检测到活动 AutoCAD 图纸。";
                PluginLog.Error("Task06Dimension: " + result.Message);
                return result;
            }

            Database database = document.Database;
            List<string> excludedLayers = BuildExcludedLayers(cleanLayer, dimLayer, opts.ExcludedLayers);
            List<string> selectedHandles = CleanHandles(opts.Handles);
            List<int> baselineColors = opts.BaselineColors != null
                ? new List<int>(opts.BaselineColors)
                : new List<int>();
            string refCutHandle = (opts.ReferenceCutHandle ?? "").Trim().ToUpperInvariant();
            DimensionReference cutReference = null;

            if (opts.Interactive)
            {
                if (mode == "cutline")
                {
                    bool canceled;
                    string pickError;
                    PickCutlineInputs(
                        document, cleanLayer, excludedLayers,
                        out selectedHandles, out baselineColors, out cutReference,
                        out canceled, out pickError);
                    if (canceled)
                    {
                        result.Success = true;
                        result.Canceled = true;
                        result.Message = "【一键标注尺寸】已取消，图纸未修改。";
                        PluginLog.Info("Task06Dimension: " + result.Message);
                        return result;
                    }
                    if (pickError.Length > 0)
                    {
                        result.Message = pickError;
                        result.Problems.Add(pickError);
                        PluginLog.Error("Task06Dimension: " + pickError);
                        return result;
                    }
                    if (selectedHandles.Count == 0)
                    {
                        result.Success = true;
                        result.Message = "【一键标注尺寸】框选区域内没有同色闭合多段线或圆，图纸未修改。";
                        PluginLog.Info("Task06Dimension: " + result.Message);
                        return result;
                    }
                }
                else
                {
                    bool canceled;
                    string pickError;
                    PickPlainSelection(
                        document, cleanLayer, excludedLayers,
                        out selectedHandles, out baselineColors,
                        out canceled, out pickError);
                    if (canceled)
                    {
                        result.Success = true;
                        result.Canceled = true;
                        result.Message = "【一键标注尺寸】已取消，图纸未修改。";
                        PluginLog.Info("Task06Dimension: " + result.Message);
                        return result;
                    }
                    if (pickError.Length > 0)
                    {
                        result.Message = pickError;
                        result.Problems.Add(pickError);
                        PluginLog.Error("Task06Dimension: " + pickError);
                        return result;
                    }
                    if (selectedHandles.Count == 0)
                    {
                        result.Success = true;
                        result.Message = "【一键标注尺寸】框选区域内没有同色闭合多段线或圆，图纸未修改。";
                        PluginLog.Info("Task06Dimension: " + result.Message);
                        return result;
                    }
                }
            }
            else if (mode == "cutline" && refCutHandle.Length > 0)
            {
                cutReference = new DimensionReference(refCutHandle, null);
            }

            List<DimensionContour> contours;
            List<DimensionCutLine> cutLines;
            try
            {
                CollectGeometry(
                    database, cleanLayer, excludedLayers,
                    mode == "cutline",
                    out contours, out cutLines);
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task06Dimension: geometry scan failed", ex);
                result.Message = "【一键标注尺寸】几何扫描失败：" + ex.Message;
                return result;
            }

            if (selectedHandles.Count > 0)
            {
                Dictionary<string, bool> selSet = BuildHandleSet(selectedHandles);
                List<DimensionContour> filtered = new List<DimensionContour>();
                for (int i = 0; i < contours.Count; i++)
                {
                    DimensionContour c = contours[i];
                    if (c != null && selSet.ContainsKey((c.Handle ?? "").Trim().ToUpperInvariant()))
                    {
                        filtered.Add(c);
                    }
                }
                contours = filtered;
            }

            if (mode == "cutline" && cutReference != null && cutReference.Eff == null)
            {
                string rh = (cutReference.Handle ?? "").Trim().ToUpperInvariant();
                for (int i = 0; i < cutLines.Count; i++)
                {
                    if (string.Equals(
                        (cutLines[i].H ?? "").Trim().ToUpperInvariant(),
                        rh,
                        StringComparison.Ordinal))
                    {
                        cutReference.Eff = cutLines[i].Eff;
                        break;
                    }
                }
            }

            if (mode == "cutline" && selectedHandles.Count > 0 && contours.Count > 0)
            {
                cutLines = FilterCutLinesForContours(
                    cutLines,
                    contours,
                    cutReference != null ? cutReference.Handle : refCutHandle);
            }

            DimensionPlan plan;
            if (mode == "cutline")
            {
                plan = DimensionCore.BuildCutlinePlan(
                    contours, cutLines, selectedHandles, baselineColors, dimOpts, cutReference);
            }
            else
            {
                plan = DimensionCore.BuildPlan(
                    contours, selectedHandles, baselineColors, dimOpts);
            }

            List<string> problems = DimensionCore.ValidatePlan(plan);
            PopulateResultFromPlan(result, plan);

            if (problems != null && problems.Count > 0)
            {
                result.Problems.AddRange(problems);
                result.Success = false;
                result.Message = "【一键标注尺寸】标注前校验未通过：" + problems[0];
                PluginLog.Error("Task06Dimension: " + result.Message);
                return result;
            }

            if (result.ExpectedCount == 0)
            {
                result.Success = true;
                result.Applied = false;
                result.Message = "【一键标注尺寸】未规划出可标注的尺寸，图纸未修改。";
                PluginLog.Info("Task06Dimension: " + result.Message);
                return result;
            }

            if (opts.CheckOnly)
            {
                result.Success = true;
                result.Applied = false;
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "【一键标注尺寸】演练完成：匹配 {0} 个轮廓，计划标注 {1} 个尺寸（未修改图纸）。",
                    result.MatchedCount, result.ExpectedCount);
                PluginLog.Info("Task06Dimension: " + result.Message);
                return result;
            }

            int duplicateSkipped = 0;
            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVarGuard = new SysVarGuard())
                {
                    SysVarGuard.SetWorkingValue("CMDECHO", 0);
                    SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                    SysVarGuard.SetWorkingValue("REGENMODE", 0);

                    List<BzDimensionRecord> created;
                    string applyError;
                    bool ok = ApplyDimensionTransaction(
                        database, plan, result.DimStyleName, out created, out duplicateSkipped, out applyError);
                    result.Dimensions = created;
                    result.ActualCount = created.Count;

                    if (!ok)
                    {
                        result.Success = false;
                        result.Applied = false;
                        result.Message = applyError;
                        PluginLog.Error("Task06Dimension: " + applyError);
                        return result;
                    }
                }
            }

            result.Success = true;
            result.Applied = true;
            if (duplicateSkipped > 0)
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "【一键标注尺寸】运行完成：已标注 {0} 个尺寸（跳过 {1} 个重复尺寸），统一放入图层“{2}”。",
                    result.ActualCount, duplicateSkipped, result.Layer);
            }
            else
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "【一键标注尺寸】运行完成：已标注 {0} 个尺寸，统一放入图层“{1}”。",
                    result.ActualCount, result.Layer);
            }
            PluginLog.Info("Task06Dimension: " + result.Message);
            return result;
        }

        // V2 Source: src/dimension_cad.py:608-770 (populate report from plan)
        private static void PopulateResultFromPlan(BzApplyResult result, DimensionPlan plan)
        {
            if (plan == null)
            {
                return;
            }
            result.Mode = plan.Mode ?? "plain";
            result.Layer = plan.Layer ?? DimensionCore.DIMENSION_LAYER;
            result.MatchedCount = plan.MatchedCount;
            result.SegmentedCount = plan.HasSegmentedCount ? plan.SegmentedCount : 0;
            result.FallbackCount = plan.HasFallbackCount ? plan.FallbackCount : 0;
            result.CutReference = plan.HasCutReference ? (plan.CutReference ?? "") : "";
            result.CutAxis = plan.HasCutAxis ? (plan.CutAxis ?? "") : "";
            if (plan.BaselineColors != null)
            {
                result.BaselineColors.AddRange(plan.BaselineColors);
            }
            if (plan.Skipped != null)
            {
                for (int i = 0; i < plan.Skipped.Count; i++)
                {
                    DimensionSkippedItem s = plan.Skipped[i];
                    result.Skipped.Add(new BzSkippedItem(s.Handle, s.Reason));
                }
            }
            int expected = 0;
            if (plan.Items != null)
            {
                for (int i = 0; i < plan.Items.Count; i++)
                {
                    DimensionPlanItem item = plan.Items[i];
                    if (item != null && item.Dimensions != null)
                    {
                        expected += item.Dimensions.Count;
                    }
                }
            }
            result.ExpectedCount = expected;
        }

        // V2 Source: src/dimension_cad.py:424-432 (_filter_clean_layer)
        private static List<string> BuildExcludedLayers(
            string cleanLayer,
            string dimLayer,
            List<string> extraExcluded)
        {
            List<string> list = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            AddUniqueLayer(list, seen, cleanLayer);
            AddUniqueLayer(list, seen, DimensionCore.DIMENSION_LAYER);
            AddUniqueLayer(list, seen, dimLayer);
            if (extraExcluded != null)
            {
                for (int i = 0; i < extraExcluded.Count; i++)
                {
                    AddUniqueLayer(list, seen, extraExcluded[i]);
                }
            }
            return list;
        }

        // V2 Source: src/dimension_cad.py:424-432 (layer dedup helper)
        private static void AddUniqueLayer(
            List<string> list,
            Dictionary<string, bool> seen,
            string layer)
        {
            string trimmed = (layer ?? "").Trim();
            if (trimmed.Length == 0 || seen.ContainsKey(trimmed))
            {
                return;
            }
            seen[trimmed] = true;
            list.Add(trimmed);
        }

        // V2 Source: src/dimension_cad.py:31-38 (_clean_handle)
        private static List<string> CleanHandles(List<string> rawHandles)
        {
            return CadEntityUtils.CleanHandles(rawHandles, true);
        }

        // V2 Source: src/dimension_cad.py:31-38 (_clean_handle)
        private static string CleanSingleHandle(string value)
        {
            string s = (value ?? "").Trim().ToUpperInvariant();
            return CadEntityUtils.IsHexHandle(s) ? s : "";
        }

        private static List<DimensionCutLine> FilterCutLinesForContours(
            List<DimensionCutLine> cutLines,
            List<DimensionContour> contours,
            string refHandle)
        {
            if (cutLines == null || cutLines.Count == 0 || contours == null || contours.Count == 0)
            {
                return cutLines;
            }
            List<Bounds2D> contourBoxes = new List<Bounds2D>();
            for (int i = 0; i < contours.Count; i++)
            {
                DimensionContour c = contours[i];
                if (c != null && c.Ll != null && c.Ur != null && c.Ll.Length >= 2 && c.Ur.Length >= 2)
                {
                    contourBoxes.Add(new Bounds2D(
                        Convert.ToDouble(c.Ll[0], CultureInfo.InvariantCulture),
                        Convert.ToDouble(c.Ll[1], CultureInfo.InvariantCulture),
                        Convert.ToDouble(c.Ur[0], CultureInfo.InvariantCulture),
                        Convert.ToDouble(c.Ur[1], CultureInfo.InvariantCulture)));
                }
            }
            if (contourBoxes.Count == 0)
            {
                return cutLines;
            }
            List<DimensionCutLine> kept = new List<DimensionCutLine>(cutLines.Count);
            for (int i = 0; i < cutLines.Count; i++)
            {
                DimensionCutLine cl = cutLines[i];
                if (cl == null)
                {
                    continue;
                }
                Bounds2D? cb = TryComputeCutLineBounds(cl);
                if (TaskBatchIsolation.ShouldKeepCutLineForContours(cl.H, refHandle, cb, contourBoxes, 200.0))
                {
                    kept.Add(cl);
                }
            }
            return kept;
        }

        private static Bounds2D? TryComputeCutLineBounds(DimensionCutLine cl)
        {
            if (cl == null || cl.Pts == null || cl.Pts.Count == 0)
            {
                return null;
            }
            bool hasAny = false;
            double minX = 0.0, minY = 0.0, maxX = 0.0, maxY = 0.0;
            for (int i = 0; i < cl.Pts.Count; i++)
            {
                object[] pt = cl.Pts[i];
                if (pt == null || pt.Length < 2)
                {
                    continue;
                }
                double x = Convert.ToDouble(pt[0], CultureInfo.InvariantCulture);
                double y = Convert.ToDouble(pt[1], CultureInfo.InvariantCulture);
                if (!hasAny)
                {
                    minX = maxX = x;
                    minY = maxY = y;
                    hasAny = true;
                }
                else
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            return hasAny ? (Bounds2D?)new Bounds2D(minX, minY, maxX, maxY) : null;
        }

        // V2 Source: src/dimension_cad.py:460-476 (handle lookup set)
        private static Dictionary<string, bool> BuildHandleSet(List<string> handles)
        {
            Dictionary<string, bool> set =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < handles.Count; i++)
            {
                set[handles[i]] = true;
            }
            return set;
        }
    }
}
