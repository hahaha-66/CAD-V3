using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    public sealed class DqRunOptions
    {
        public string CleanLayer;
        public string AlignLayer;
        public List<string> Handles;
        public List<string> RegionHandles;
        public List<string> ExcludedLayers;
        public List<int> BaselineColors;
        public string LabelHandle;
        public bool Interactive;
        public bool CheckOnly;
        public bool IncludeExtendedCurves;
        public bool AllowLabelHeal;
        public int MaxOverlapRetries;
        public AlignOptions AlignOptions;

        // V2 Source: src/autocut_align.py:283-889 (run_once defaults)
        public DqRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            AlignLayer = Defaults.ALIGN_DEFAULT_LAYER;
            Handles = new List<string>();
            RegionHandles = new List<string>();
            ExcludedLayers = new List<string>();
            BaselineColors = new List<int>();
            LabelHandle = "";
            Interactive = false;
            CheckOnly = false;
            IncludeExtendedCurves = false;
            AllowLabelHeal = true;
            MaxOverlapRetries = 6;
            AlignOptions = new AlignOptions();
        }
    }

    public sealed class DqApplyItemResult
    {
        public int Order;
        public string Label;
        public List<string> SourceHandles;
        public List<string> CopyHandles;
        public string LabelHandle;
        public string OrigLabelHandle;
        public bool HasLabel;
        public bool AutoLabel;
        public string OrigLabelLayer;
        public int? OrigLabelColor;
        public double Left;
        public double Bottom;
        public double Right;
        public double Top;
        public double LabelX;
        public double LabelY;
        public double ShapeCenterX;

        // V2 Source: src/align_cad.py:849-935 (apply result item)
        public DqApplyItemResult()
        {
            Label = "";
            SourceHandles = new List<string>();
            CopyHandles = new List<string>();
            LabelHandle = "";
            OrigLabelHandle = "";
            OrigLabelLayer = "";
        }
    }

    public sealed class DqLabelOverlap
    {
        public int FirstOrder;
        public int SecondOrder;
        public string FirstLabel;
        public string SecondLabel;
        public double OverlapWidth;

        // V2 Source: src/align_cad_verify.py:249-274 (label_overlaps)
        public DqLabelOverlap()
        {
            FirstLabel = "";
            SecondLabel = "";
        }
    }

    public sealed class DqLabelMove
    {
        public string Handle;
        public double TargetX;
        public double TargetTopY;

        // V2 Source: src/align_cad.py:937-1004 (heal moves)
        public DqLabelMove()
        {
            Handle = "";
        }
    }

    public sealed class DqDeformedDetail
    {
        public int Order;
        public string Label;
        public string CopyHandle;
        public string SourceHandle;
        public List<string> Reasons;
        public string Detail;
        public double MaxDeviation;

        // V2 Source: src/align_cad_verify.py:57-79 (deformed_details)
        public DqDeformedDetail()
        {
            Label = "";
            CopyHandle = "";
            SourceHandle = "";
            Reasons = new List<string>();
            Detail = "";
        }
    }

    public sealed class DqVerifyResult
    {
        public List<string> Problems;
        public int CheckedShapes;
        public int CheckedWhiteShapes;
        public int CheckedRedShapes;
        public int CheckedLabels;
        public int CheckedAutoLabels;
        public List<string> DeformedHandles;
        public List<DqDeformedDetail> DeformedDetails;
        public List<DqLabelOverlap> LabelOverlaps;
        public List<DqLabelMove> LabelPosMismatches;

        // V2 Source: src/align_cad_verify.py:24-343 (verify_plan result)
        public DqVerifyResult()
        {
            Problems = new List<string>();
            DeformedHandles = new List<string>();
            DeformedDetails = new List<DqDeformedDetail>();
            LabelOverlaps = new List<DqLabelOverlap>();
            LabelPosMismatches = new List<DqLabelMove>();
        }
    }

    public sealed class DqApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public bool Completed;
        public string AlignLayer;
        public string Message;
        public List<string> Problems;
        public List<DqApplyItemResult> Items;
        public List<string> CreatedHandles;
        public List<string> CopyHandles;
        public List<string> DeformedHandles;
        public List<DqDeformedDetail> DeformedDetails;
        public DqVerifyResult Verify;
        public double FinalRight;
        public double LabelLineY;
        public int MovedShapes;
        public int MovedLabels;
        public int SpacingAttempts;

        // V2 Source: src/align_cad.py:849-935 (apply_plan result)
        public DqApplyResult()
        {
            AlignLayer = "";
            Message = "";
            Problems = new List<string>();
            Items = new List<DqApplyItemResult>();
            CreatedHandles = new List<string>();
            CopyHandles = new List<string>();
            DeformedHandles = new List<string>();
            DeformedDetails = new List<DqDeformedDetail>();
        }

        // V2 Source: src/align_cad.py:849-935 (serializable DQ report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root =
                new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["completed"] = Completed;
            root["align_layer"] = AlignLayer ?? "";
            root["message"] = Message ?? "";
            root["moved_shapes"] = MovedShapes;
            root["moved_labels"] = MovedLabels;
            root["spacing_attempts"] = SpacingAttempts;
            root["final_right"] = FinalRight;
            root["label_line_y"] = LabelLineY;
            root["copy_handles"] = ToStringObjects(CopyHandles);
            root["created_handles"] = ToStringObjects(CreatedHandles);
            root["deformed_handles"] = ToStringObjects(DeformedHandles);
            root["problems"] = ToStringObjects(Problems);
            List<object> itemRows = new List<object>();
            for (int index = 0; index < Items.Count; index++)
            {
                itemRows.Add(ItemToDictionary(Items[index]));
            }
            root["items"] = itemRows;
            List<object> detailRows = new List<object>();
            for (int index = 0; index < DeformedDetails.Count; index++)
            {
                detailRows.Add(DeformedToDictionary(
                    DeformedDetails[index]));
            }
            root["deformed_details"] = detailRows;
            if (Verify != null)
            {
                root["verify"] = VerifyToDictionary(Verify);
            }
            return root;
        }

        // V2 Source: src/align_cad.py:849-935 (serializable DQ report)
        public string ToJson()
        {
            return MiniJson.Serialize(
                ToDictionary(), false, true, -1);
        }

        // V2 Source: src/align_cad.py:849-935 (apply item report)
        private static Dictionary<string, object> ItemToDictionary(
            DqApplyItemResult item)
        {
            Dictionary<string, object> row =
                new Dictionary<string, object>();
            if (item == null)
            {
                return row;
            }
            row["order"] = item.Order;
            row["label"] = item.Label ?? "";
            row["source_handles"] = ToStringObjects(
                item.SourceHandles);
            row["copy_handles"] = ToStringObjects(
                item.CopyHandles);
            row["label_handle"] = item.LabelHandle ?? "";
            row["orig_label_handle"] =
                item.OrigLabelHandle ?? "";
            row["has_label"] = item.HasLabel;
            row["auto_label"] = item.AutoLabel;
            row["orig_label_layer"] =
                item.OrigLabelLayer ?? "";
            row["orig_label_color"] = item.OrigLabelColor.HasValue
                ? (object)item.OrigLabelColor.Value : null;
            row["left"] = item.Left;
            row["bottom"] = item.Bottom;
            row["right"] = item.Right;
            row["final_right"] = item.Right;
            row["top"] = item.Top;
            row["label_x"] = item.LabelX;
            row["label_y"] = item.LabelY;
            row["shape_center_x"] = item.ShapeCenterX;
            return row;
        }

        // V2 Source: src/align_cad_verify.py:57-79
        private static Dictionary<string, object> DeformedToDictionary(
            DqDeformedDetail detail)
        {
            Dictionary<string, object> row =
                new Dictionary<string, object>();
            if (detail == null)
            {
                return row;
            }
            row["order"] = detail.Order;
            row["label"] = detail.Label ?? "";
            row["copy_handle"] = detail.CopyHandle ?? "";
            row["source_handle"] = detail.SourceHandle ?? "";
            row["reasons"] = ToStringObjects(detail.Reasons);
            row["detail"] = detail.Detail ?? "";
            row["max_deviation"] = detail.MaxDeviation;
            return row;
        }

        // V2 Source: src/align_cad_verify.py:24-343
        private static Dictionary<string, object> VerifyToDictionary(
            DqVerifyResult verify)
        {
            Dictionary<string, object> row =
                new Dictionary<string, object>();
            row["problems"] = ToStringObjects(verify.Problems);
            row["checked_shapes"] = verify.CheckedShapes;
            row["checked_white_shapes"] =
                verify.CheckedWhiteShapes;
            row["checked_red_shapes"] =
                verify.CheckedRedShapes;
            row["checked_labels"] = verify.CheckedLabels;
            row["checked_auto_labels"] =
                verify.CheckedAutoLabels;
            row["deformed_handles"] = ToStringObjects(
                verify.DeformedHandles);
            List<object> overlaps = new List<object>();
            for (int index = 0;
                index < verify.LabelOverlaps.Count; index++)
            {
                DqLabelOverlap overlap =
                    verify.LabelOverlaps[index];
                Dictionary<string, object> item =
                    new Dictionary<string, object>();
                item["first_order"] = overlap.FirstOrder;
                item["second_order"] = overlap.SecondOrder;
                item["first_label"] =
                    overlap.FirstLabel ?? "";
                item["second_label"] =
                    overlap.SecondLabel ?? "";
                item["overlap_width"] =
                    overlap.OverlapWidth;
                overlaps.Add(item);
            }
            row["label_overlaps"] = overlaps;
            return row;
        }

        // V2 Source: src/align_cad.py:849-935
        private static List<object> ToStringObjects(
            IList<string> values)
        {
            return CadEntityUtils.ToStringObjects(values);
        }
    }

    /// <summary>
    /// DQ: align closed contours onto white copies in the configured output
    /// layer, place label copies below them, verify, heal labels, and mark
    /// deformed copies red. Mirrors V2 align_cad.py/apply/verify/autocut_align.
    /// </summary>
    public static partial class Task04Align
    {
        public const double DQ_DEFAULT_LABEL_HEIGHT = 50.0;
        public const double DQ_LABEL_OVERLAP_RETRY_STEP = 10.0;

        // V2 Source: src/autocut_align.py:283-889 (run_once full drawing)
        public static DqApplyResult RunAll()
        {
            return Run(new DqRunOptions());
        }

        // V2 Source: src/autocut_align.py:283-889 (interactive DQ)
        public static DqApplyResult RunInteractive()
        {
            return RunInteractive(new DqRunOptions());
        }

        // V2 Source: src/autocut_align.py:283-889 (interactive DQ with options)
        public static DqApplyResult RunInteractive(DqRunOptions options)
        {
            DqRunOptions opts = options ?? new DqRunOptions();
            opts.Interactive = true;
            return Run(opts);
        }

        // V2 Source: src/autocut_align.py:283-889 (run_once)
        public static DqApplyResult Run(DqRunOptions options)
        {
            DqRunOptions opts = options ?? new DqRunOptions();
            string cleanLayer = NormalizeLayerName(
                opts.CleanLayer,
                Defaults.CLEAN_DEFAULT_LAYER);
            string alignLayer = NormalizeLayerName(
                opts.AlignLayer,
                Defaults.ALIGN_DEFAULT_LAYER);

            DqApplyResult result = new DqApplyResult();
            result.AlignLayer = alignLayer;
            result.CheckOnly = opts.CheckOnly;

            string isolationProblem = ValidateLayerIsolation(
                alignLayer, cleanLayer, opts.ExcludedLayers);
            if (isolationProblem.Length > 0)
            {
                return Fail(result, isolationProblem);
            }

            Document document;
            try
            {
                document =
                    Application.DocumentManager.MdiActiveDocument;
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: unable to acquire active document",
                    ex);
                return Fail(result,
                    "【水平对齐】无法获取当前 AutoCAD 文档。");
            }
            if (document == null || document.Database == null)
            {
                return Fail(result,
                    "【水平对齐】当前没有打开的 AutoCAD 图纸。");
            }

            List<string> handles = CleanHandles(opts.Handles);
            List<string> regionHandles = CleanHandles(opts.RegionHandles);
            List<int> baselineColors = CleanColors(opts.BaselineColors);
            string labelHandle = (opts.LabelHandle ?? "")
                .Trim().ToUpperInvariant();
            if (opts.Interactive)
            {
                DqInteractivePick pick = CollectInteractiveSelection(
                    document,
                    cleanLayer,
                    alignLayer,
                    opts.ExcludedLayers);
                if (pick.Canceled)
                {
                    result.Canceled = true;
                    result.Message = pick.Message;
                    result.Success = true;
                    return result;
                }
                if (!pick.Success)
                {
                    return Fail(result, pick.Message);
                }
                baselineColors = pick.BaselineColors;
                labelHandle = pick.LabelHandle;
                regionHandles = pick.RegionHandles;
                handles = new List<string>();
                if (regionHandles.Count == 0)
                {
                    result.Message = string.IsNullOrEmpty(pick.Message)
                        ? "【水平对齐】框选区域内没有有效图形，图纸未修改。"
                        : pick.Message;
                    result.Success = true;
                    return result;
                }
            }

            // V2 Source: src/autocut_align.py:413-448 — when regionHandles is
            // provided, scan only regionHandles (+ reference label handle) so
            // contours and labels outside the picked box cannot leak in. When
            // regionHandles is empty, keep full visible ModelSpace scan intact
            // for non-interactive PURECS_DQ_REQ regression compatibility.
            List<string> excludedLayers = BuildExcludedLayers(
                cleanLayer, opts.ExcludedLayers);
            CadScanOptions scanOptions = new CadScanOptions();
            scanOptions.ExcludeLayers = excludedLayers;
            scanOptions.CleanLayer = cleanLayer;
            scanOptions.IncludeExtendedCurves =
                opts.IncludeExtendedCurves;
            scanOptions.SkipLockedLayers = true;
            if (regionHandles.Count > 0)
            {
                List<string> scanHandles = new List<string>(regionHandles);
                if (labelHandle.Length > 0 &&
                    !ContainsHandleIgnoreCase(scanHandles, labelHandle))
                {
                    scanHandles.Add(labelHandle);
                }
                scanOptions.SelectionHandles = scanHandles;
            }

            ScanData scan;
            try
            {
                scan = CadScanner.ScanModelSpace(
                    document.Database, scanOptions);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: model-space scan failed", ex);
                return Fail(result,
                    "【水平对齐】模型空间扫描失败：" + ex.Message);
            }

            Dictionary<string, bool> preExistingAlignHandles;
            List<string> existingAlignLabels;
            BBox? existingAlignBounds;
            SnapshotExistingAlignLayer(
                document.Database,
                alignLayer,
                out preExistingAlignHandles,
                out existingAlignLabels,
                out existingAlignBounds);

            AlignOptions alignOptions =
                CloneAlignOptions(opts.AlignOptions);
            alignOptions.AlignLayer = alignLayer;
            alignOptions.CleanLayer = cleanLayer;
            alignOptions.BaselineColors =
                new List<int>(baselineColors);
            alignOptions.LabelFilter = new KeyValueMap();
            alignOptions.ExtraExistingLabels = existingAlignLabels;

            if (labelHandle.Length > 0)
            {
                string labelProblem;
                KeyValueMap filter = BuildLabelFilter(
                    scan, labelHandle, out labelProblem);
                if (labelProblem.Length > 0)
                {
                    return Fail(result, labelProblem);
                }
                alignOptions.LabelFilter = filter;
            }

            if (regionHandles.Count > 0)
            {
                Dictionary<string, bool> regionSet =
                    BuildHandleSet(regionHandles);
                FilterScanToRegion(
                    scan,
                    regionSet,
                    labelHandle,
                    cleanLayer,
                    alignLayer,
                    excludedLayers);
                handles = CollectMatchingRegionContours(
                    scan,
                    regionSet,
                    baselineColors,
                    alignLayer,
                    excludedLayers);
                if (handles.Count == 0)
                {
                    result.Message =
                        "【水平对齐】框选区域内没有匹配基准颜色的闭合图形，图纸未修改。";
                    result.Success = true;
                    return result;
                }
            }

            alignOptions.SelectedHandles =
                new List<string>(handles);

            AlignPlan plan;
            try
            {
                plan = AlignPlanRunner.PlanFromScan(
                    scan, alignOptions);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: planning failed", ex);
                return Fail(result,
                    "【水平对齐】对齐规划失败：" + ex.Message);
            }
            if (plan == null)
            {
                return Fail(result,
                    "【水平对齐】对齐规划未返回结果。");
            }
            if (plan.Problems != null &&
                plan.Problems.Count > 0)
            {
                result.Problems.AddRange(plan.Problems);
                result.Message = plan.Problems[0];
                return result;
            }
            if (plan.Layout == null ||
                plan.Layout.Items == null ||
                plan.Layout.Items.Count == 0)
            {
                return Fail(result,
                    "【水平对齐】未找到可对齐的闭合轮廓。");
            }

            double shiftY = AlignBatchSafety.ComputeAvoidanceShiftY(
                existingAlignBounds,
                plan.Layout,
                Math.Max(150.0, plan.Layout.LabelGap));
            AlignBatchSafety.ShiftLayoutVertically(plan.Layout, shiftY);

            if (opts.CheckOnly)
            {
                result.Success = true;
                result.Applied = false;
                result.Completed = true;
                result.Message =
                    "【水平对齐】演练完成：图纸未修改。";
                result.FinalRight = plan.Layout.FinalRight;
                result.LabelLineY = plan.Layout.LabelLineY;
                result.Items = BuildPlannedItems(plan.Layout);
                result.MovedShapes = CountPlannedShapes(
                    plan.Layout);
                result.MovedLabels = CountPlannedLabels(
                    plan.Layout);
                return result;
            }

            return ApplyWithGuards(
                document,
                scan,
                plan,
                alignOptions,
                cleanLayer,
                alignLayer,
                opts,
                preExistingAlignHandles,
                existingAlignBounds);
        }

        // V2 Source: src/align_cad_verify.py:24-343 (public rescan verify)
        public static DqVerifyResult Verify(
            ScanData scan,
            AlignPlan plan,
            DqApplyResult applyResult,
            string alignLayer)
        {
            return VerifyPlan(
                scan, plan, applyResult, alignLayer);
        }

        // V2 Source: src/align_cad.py:937-1004 (public heal entry)
        public static bool HealLabels(
            Database database,
            List<DqLabelMove> moves)
        {
            return HealLabelsCore(database, moves);
        }

        // V2 Source: src/autocut_align.py:283-889 (apply orchestration)
        private static DqApplyResult ApplyWithGuards(
            Document document,
            ScanData scan,
            AlignPlan plan,
            AlignOptions layoutOptions,
            string cleanLayer,
            string alignLayer,
            DqRunOptions opts,
            IDictionary<string, bool> preExistingAlignHandles,
            BBox? existingAlignBounds)
        {
            Database database = document.Database;
            DqApplyResult result = new DqApplyResult();
            result.AlignLayer = alignLayer;
            try
            {
                using (UndoGuard undoGuard = UndoGuard.Begin())
                {
                    using (SysVarGuard sysVarGuard =
                        new SysVarGuard())
                    {
                        SysVarGuard.SetWorkingValue(
                            "CMDECHO", 0);
                        SysVarGuard.SetWorkingValue(
                            "HIGHLIGHT", 0);
                        SysVarGuard.SetWorkingValue(
                            "REGENMODE", 0);
                        SysVarGuard.SetWorkingValue(
                            "PEDITACCEPT", 1);
                        EnsureAlignLayer(database, alignLayer);
                        SysVarGuard.SetWorkingValue(
                            "CLAYER", alignLayer);
                        result = ApplyWithRetries(
                            database,
                            scan,
                            plan,
                            layoutOptions,
                            cleanLayer,
                            alignLayer,
                            opts,
                            preExistingAlignHandles,
                            existingAlignBounds);
                    }
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: apply failed", ex);
                return Fail(result,
                    "【水平对齐】执行失败：" + ex.Message);
            }
            return result;
        }

        // V2 Source: src/autocut_align.py:283-889 (guarded retry loop)
        private static DqApplyResult ApplyWithRetries(
            Database database,
            ScanData scan,
            AlignPlan plan,
            AlignOptions layoutOptions,
            string cleanLayer,
            string alignLayer,
            DqRunOptions opts,
            IDictionary<string, bool> preExistingAlignHandles,
            BBox? existingAlignBounds)
        {
            int maxRetries = Math.Max(0, opts.MaxOverlapRetries);
            int spacingAttempt = 0;
            while (true)
            {
                DqApplyResult attempt = ApplyAttempt(
                    database, plan, alignLayer, layoutOptions);
                if (!attempt.Success)
                {
                    CleanupAttempt(database, attempt);
                    return attempt;
                }

                DqVerifyResult verify;
                try
                {
                    ScanData verifyScan = ScanForVerify(
                        database,
                        scan,
                        plan,
                        attempt,
                        cleanLayer,
                        alignLayer);
                    verify = VerifyPlan(
                        verifyScan,
                        plan,
                        attempt,
                        alignLayer,
                        preExistingAlignHandles);
                }
                catch (System.Exception ex)
                {
                    PluginLog.Exception(
                        "Task04Align: verify scan failed", ex);
                    CleanupAttempt(database, attempt);
                    return Fail(attempt,
                        "【水平对齐】复核扫描失败：" + ex.Message);
                }

                if (IsPositionOnly(verify) &&
                    opts.AllowLabelHeal &&
                    verify.LabelPosMismatches.Count > 0)
                {
                    if (HealLabelsCore(database,
                        verify.LabelPosMismatches))
                    {
                        try
                        {
                            ScanData healedScan = ScanForVerify(
                                database,
                                scan,
                                plan,
                                attempt,
                                cleanLayer,
                                alignLayer);
                            verify = VerifyPlan(
                                healedScan,
                                plan,
                                attempt,
                                alignLayer,
                                preExistingAlignHandles);
                        }
                        catch (System.Exception ex)
                        {
                            PluginLog.Exception(
                                "Task04Align: post-heal verify failed",
                                ex);
                        }
                    }
                }

                if (IsOverlapOnly(verify) &&
                    spacingAttempt < maxRetries)
                {
                    CleanupAttempt(database, attempt);
                    spacingAttempt++;
                    double maxOverlap = MaxOverlapWidth(
                        verify.LabelOverlaps);
                    double currentGap = plan.Layout != null
                        ? plan.Layout.LabelColGap : 35.0;
                    if (currentGap <= 0.0)
                    {
                        currentGap = 35.0;
                    }
                    double nextGap = currentGap + maxOverlap +
                        DQ_LABEL_OVERLAP_RETRY_STEP;
                    layoutOptions.LabelColGap = nextGap;
                    List<string> layoutProblems;
                    AlignLayout nextLayout =
                        BuildRetryLayout(
                            scan,
                            plan.Groups,
                            layoutOptions,
                            out layoutProblems);
                    if (layoutProblems.Count > 0)
                    {
                        return Fail(attempt,
                            layoutProblems[0]);
                    }
                    double retryShiftY = AlignBatchSafety.ComputeAvoidanceShiftY(
                        existingAlignBounds,
                        nextLayout,
                        Math.Max(150.0, nextLayout.LabelGap));
                    AlignBatchSafety.ShiftLayoutVertically(nextLayout, retryShiftY);
                    plan.Layout = nextLayout;
                    continue;
                }

                attempt.Verify = verify;
                attempt.SpacingAttempts = spacingAttempt;
                if (verify.Problems.Count > 0)
                {
                    CleanupAttempt(database, attempt);
                    attempt.Problems.AddRange(
                        verify.Problems);
                    attempt.Success = false;
                    attempt.Applied = false;
                    attempt.Message =
                        verify.Problems[0];
                    return attempt;
                }

                attempt.Success = true;
                attempt.Applied = true;
                attempt.Completed = true;
                attempt.FinalRight =
                    plan.Layout.FinalRight;
                attempt.LabelLineY =
                    plan.Layout.LabelLineY;
                attempt.DeformedHandles =
                    new List<string>(
                        verify.DeformedHandles);
                attempt.DeformedDetails =
                    new List<DqDeformedDetail>(
                        verify.DeformedDetails);

                if (verify.DeformedHandles.Count > 0)
                {
                    MarkDeformedCore(
                        database,
                        verify.DeformedHandles,
                        alignLayer,
                        attempt);
                }
                UpdateItemCoordinates(attempt);
                if (verify.DeformedHandles.Count > 0)
                {
                    attempt.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "【水平对齐】运行完成：发现 {0} 个变形图形已标红，请检查。",
                        verify.DeformedHandles.Count);
                }
                else
                {
                    attempt.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "【水平对齐】运行完成：共对齐 {0} 个图形，已放入图层“{1}”。",
                        attempt.MovedShapes,
                        alignLayer);
                }
                return attempt;
            }
        }

        // V2 Source: src/align_cad.py:380-405 (scan_document)
        private static ScanData ScanForVerify(
            Database database,
            ScanData originalScan,
            AlignPlan plan,
            DqApplyResult attempt,
            string cleanLayer,
            string alignLayer)
        {
            List<string> extraHandles = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            for (int index = 0;
                index < plan.Layout.Items.Count; index++)
            {
                AlignLayoutItem item =
                    plan.Layout.Items[index];
                for (int memberIndex = 0;
                    memberIndex < item.Members.Count; memberIndex++)
                {
                    AddUniqueHandle(
                        extraHandles,
                        seen,
                        item.Members[memberIndex].Handle);
                }
                if (item.Group != null &&
                    item.Group.Text != null &&
                    !string.IsNullOrEmpty(
                        item.Group.Text.Handle))
                {
                    AddUniqueHandle(
                        extraHandles,
                        seen,
                        item.Group.Text.Handle);
                }
            }
            for (int index = 0;
                index < attempt.Items.Count; index++)
            {
                AddUniqueHandle(
                    extraHandles,
                    seen,
                    attempt.Items[index].LabelHandle);
            }
            CadScanOptions options = new CadScanOptions();
            options.SelectionHandles = extraHandles;
            options.OnlyLayers = new List<string>();
            options.OnlyLayers.Add(alignLayer);
            options.CleanLayer = cleanLayer;
            options.SkipLockedLayers = true;
            options.IncludeExtendedCurves = true;
            return CadScanner.ScanModelSpace(database, options);
        }

        private static void SnapshotExistingAlignLayer(
            Database database,
            string alignLayer,
            out Dictionary<string, bool> handles,
            out List<string> labels,
            out BBox? bounds)
        {
            Dictionary<string, bool> foundHandles =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<string> foundLabels = new List<string>();
            BBox? foundBounds = null;
            handles = foundHandles;
            labels = foundLabels;
            bounds = null;
            if (database == null || string.IsNullOrEmpty(alignLayer))
            {
                return;
            }
            try
            {
                CadTaskRunner.ExecuteRead(database, delegate(Transaction tr)
                {
                    LayerTable lt = (LayerTable)tr.GetObject(
                        database.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(alignLayer))
                    {
                        return;
                    }
                    BlockTable bt = (BlockTable)tr.GetObject(
                        database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        if (id.IsNull || id.IsErased)
                        {
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                        if (ent == null || ent.IsErased ||
                            !Defaults.IsSameLayer(ent.Layer, alignLayer))
                        {
                            continue;
                        }
                        string h = NormalizeHandle(SafeHandle(ent));
                        if (h.Length > 0)
                        {
                            foundHandles[h] = true;
                        }
                        DBText dbText = ent as DBText;
                        if (dbText != null)
                        {
                            string cleaned = LabelsAndProbe.CleanLabel(dbText.TextString);
                            if (cleaned.Length > 0)
                            {
                                foundLabels.Add(cleaned);
                            }
                        }
                        else
                        {
                            MText mtext = ent as MText;
                            if (mtext != null)
                            {
                                string cleaned = LabelsAndProbe.CleanLabel(mtext.Contents);
                                if (cleaned.Length > 0)
                                {
                                    foundLabels.Add(cleaned);
                                }
                            }
                        }
                        BBox? ext = TryReadExtents(ent, "existing_align");
                        double bx0, by0, bx1, by1;
                        if (!ext.HasValue && CadEntityUtils.TryReadEntityBounds2D(ent, out bx0, out by0, out bx1, out by1))
                            ext = new BBox(bx0, by0, bx1, by1);
                        if (ext.HasValue)
                        {
                            foundBounds = foundBounds.HasValue
                                ? UnionBoxes(foundBounds.Value, ext.Value)
                                : ext;
                        }
                    }
                });
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task04Align: snapshot existing align layer failed: " + ex.Message);
            }
            bounds = foundBounds;
        }
    }
}
