using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Common;
using PureCS.Core.Layout;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{

    /// <summary>
    /// PB sheet-layout CAD task: mirrors V2 layout_cad.py, layout_cad_layers.py,
    /// layout_cad_lisp.py, autocut_layout_align.py and autocut_layout_align_steps.py.
    /// Zero-scale rigid-body placement, vector glyph / native text labels, board
    /// frames, oversized piece isolation &amp; mark-red reporting, single UndoGuard.
    /// </summary>
    public static partial class Task05Layout
    {
        public const string LAYOUT_PREP_LAYER = "_CAD插件排版临时层";
        public const double DEFAULT_LABEL_HEIGHT = OptionsAndPieces.DEFAULT_LABEL_HEIGHT;

        // V2 Source: src/autocut_layout_align.py:107-128 (run_once non-interactive)
        public static PbApplyResult RunAll()
        {
            return Run(new PbRunOptions());
        }

        // V2 Source: src/autocut_layout_align.py:107-128 (run_once interactive)
        public static PbApplyResult RunInteractive()
        {
            return RunInteractive(new PbRunOptions());
        }

        // V2 Source: src/autocut_layout_align.py:107-128 (run_once interactive with options)
        public static PbApplyResult RunInteractive(PbRunOptions options)
        {
            PbRunOptions opts = options ?? new PbRunOptions();
            opts.Interactive = true;
            return Run(opts);
        }

        // V2 Source: src/autocut_layout_align.py:522-685 (_run_once_impl)
        public static PbApplyResult Run(PbRunOptions options)
        {
            PbRunOptions opts = options ?? new PbRunOptions();
            string cleanLayer = Defaults.NormalizeLayerName(
                opts.CleanLayer, Defaults.CLEAN_DEFAULT_LAYER);
            string alignLayer = Defaults.NormalizeLayerName(
                opts.AlignLayer, Defaults.ALIGN_DEFAULT_LAYER);
            string layoutLayer = Defaults.NormalizeLayerName(
                opts.LayoutLayer, Defaults.LAYOUT_DEFAULT_LAYER);
            string frameLayer = Defaults.NormalizeLayerName(
                opts.FrameLayer, Defaults.FRAME_DEFAULT_LAYER);

            PbApplyResult result = new PbApplyResult();
            result.LayoutLayer = layoutLayer;
            result.FrameLayer = frameLayer;
            result.CheckOnly = opts.CheckOnly;

            Dictionary<string, object> planOptions = BuildPlanOptionsDictionary(
                opts, cleanLayer, alignLayer, layoutLayer, frameLayer);
            LayoutOptions normalized;
            try
            {
                normalized = OptionsAndPieces.normalize_options(planOptions);
            }
            catch (ArgumentException ex)
            {
                PluginLog.Warn("Task05Layout: invalid layout options: " + ex.Message);
                return Fail(result, ex.Message);
            }
            layoutLayer = Defaults.NormalizeLayerName(
                normalized.LayoutLayer, Defaults.LAYOUT_DEFAULT_LAYER);
            frameLayer = Defaults.NormalizeLayerName(
                normalized.FrameLayer, Defaults.FRAME_DEFAULT_LAYER);
            result.LayoutLayer = layoutLayer;
            result.FrameLayer = frameLayer;

            string isolationProblem = ValidateLayerIsolation(
                layoutLayer, frameLayer, cleanLayer);
            if (isolationProblem.Length > 0)
            {
                return Fail(result, isolationProblem);
            }

            Document document;
            try
            {
                document = Application.DocumentManager.MdiActiveDocument;
            }
            catch (Exception ex)
            {
                PluginLog.Exception(
                    "Task05Layout: unable to acquire active document", ex);
                return Fail(result, "无法获取当前 AutoCAD 文档。");
            }
            if (document == null || document.Database == null)
            {
                return Fail(result, "当前没有打开的 AutoCAD 图纸。");
            }

            Database database = document.Database;
            List<string> selectedContours = CleanHandles(opts.Handles);
            List<string> selectedTextHandles = CleanHandles(opts.SelectedTextHandles);
            List<string> ignoredSummary = new List<string>();
            List<string> scanLayers = new List<string>();

            if (opts.Interactive)
            {
                PbPickResult pick = CollectInteractiveSelection(
                    document, cleanLayer, layoutLayer, frameLayer, opts.ExcludedLayers);
                if (pick.Canceled)
                {
                    result.Canceled = true;
                    result.Success = true;
                    result.Message = pick.Message;
                    return result;
                }
                if (!pick.Success)
                {
                    return Fail(result, pick.Message);
                }
                selectedContours = pick.ContourHandles;
                selectedTextHandles = pick.TextHandles;
                ignoredSummary = pick.IgnoredReasons;
                scanLayers = pick.ScanLayers;
                if (selectedContours.Count == 0)
                {
                    result.Success = true;
                    result.Message = string.IsNullOrEmpty(pick.Message)
                        ? "【排版对齐】未框选到任何有效图形，图纸未修改。"
                        : pick.Message;
                    for (int i = 0; i < ignoredSummary.Count; i++)
                    {
                        result.SkippedExceptions.Add(ignoredSummary[i]);
                    }
                    result.SkippedCount = result.SkippedExceptions.Count;
                    return result;
                }
            }

            List<string> excludedLayers = BuildSelectionExcludeLayers(
                cleanLayer, layoutLayer, frameLayer, opts.ExcludedLayers);

            ScanData scan;
            try
            {
                CadScanOptions scanOptions = new CadScanOptions();
                scanOptions.CleanLayer = cleanLayer;
                scanOptions.IncludeExtendedCurves = opts.IncludeExtendedCurves;
                scanOptions.SkipLockedLayers = true;
                scanOptions.Features = normalized.LayoutPianFeatures;
                // V2 Source: tools/capture_v2_golden.py:2051 — always scan full
                // visible ModelSpace (not SelectionHandles-only) so TEXT/MTEXT/ATTRIB
                // labels and nearby contours are discovered for piece grouping.
                if (selectedContours.Count > 0 && scanLayers.Count > 0)
                {
                    scanOptions.OnlyLayers = new List<string>(scanLayers);
                }
                scanOptions.ExcludeLayers = excludedLayers;
                scan = CadScanner.ScanModelSpace(database, scanOptions);
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task05Layout: model-space scan failed", ex);
                return Fail(result, "模型空间扫描失败：" + ex.Message);
            }

            if (opts.Interactive && selectedContours.Count > 0 && scan != null)
            {
                AppendBlockAttributeHandles(scan, selectedTextHandles);
                FilterLayoutScanTextsToSelection(scan, selectedContours, selectedTextHandles);
            }

            // In non-interactive full-drawing mode, collect all eligible closed contours
            // outside off/frozen/locked/isolation/result/frame/prep layers.
            if (selectedContours.Count == 0)
            {
                selectedContours = CollectAllEligibleContours(
                    scan, cleanLayer, layoutLayer, frameLayer, opts.ExcludedLayers);
                if (selectedContours.Count == 0)
                {
                    result.Success = true;
                    result.Message = "未找到可排版的闭合图形，图纸未修改。";
                    return result;
                }
            }
            else
            {
                // Filter passed handles against excluded/frame/result/isolation layers.
                selectedContours = FilterHandleRowsByLayer(
                    scan, selectedContours, cleanLayer, layoutLayer,
                    frameLayer, opts.ExcludedLayers);
                if (selectedContours.Count == 0)
                {
                    result.Success = true;
                    result.Message = "图层过滤后没有可排版的闭合图形，图纸未修改。";
                    return result;
                }
            }

            // If block/INSERT handles were picked, also include their ATTRIB text rows.
            AppendBlockAttributeHandles(scan, selectedTextHandles);

            result.ExpectedInputContours = selectedContours.Count;
            if (selectedTextHandles.Count > 0)
            {
                planOptions["selected_text_handles"] = selectedTextHandles;
            }
            planOptions["restrict_to_source_layers"] =
                opts.Interactive ? true : opts.RestrictToSourceLayers;
            planOptions["allow_partial_skip_rejected"] = false;

            LayoutResult layout;
            try
            {
                layout = OrchestrateAndValidate.layout_selected(
                    null, scan, selectedContours, planOptions,
                    delegate(string msg) { PluginLog.Info("Task05Layout: " + msg); });
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task05Layout: layout planning failed", ex);
                return Fail(result, "排版规划失败：" + ex.Message);
            }

            if (layout == null)
            {
                return Fail(result, "排版规划未返回结果。");
            }

            List<LayoutRejection> rejectedList = ExtractRejections(layout);
            bool hasOversizedOnly = HasOversizedOnlyRejects(layout, rejectedList);
            bool hasLayoutProblems = layout.Problems != null && layout.Problems.Count > 0;
            List<LayoutRejection> isolatedOversized = new List<LayoutRejection>();
            if (opts.IsolateOversized && rejectedList.Count > 0 && hasOversizedOnly)
            {
                if (opts.PromptOversizedInteractive && !hasLayoutProblems)
                {
                    int validCount = (layout.Collected != null && layout.Collected.Pieces != null)
                        ? layout.Collected.Pieces.Count
                        : (layout.Items != null ? layout.Items.Count : 0);
                    double innerW = rejectedList[0].InnerSize.Width > 0.0
                        ? rejectedList[0].InnerSize.Width
                        : normalized.BoardW;
                    double innerH = rejectedList[0].InnerSize.Height > 0.0
                        ? rejectedList[0].InnerSize.Height
                        : normalized.BoardH;
                    if (!PromptOversizedPiecesCommandLine(
                        document.Editor,
                        rejectedList,
                        validCount,
                        normalized.BoardW,
                        normalized.BoardH,
                        innerW,
                        innerH))
                    {
                        result.Success = true;
                        result.Canceled = true;
                        result.Message = "【排版对齐】已取消，图纸未修改。";
                        PopulateOversizedSummaryOnly(result, isolatedOversized, rejectedList);
                        return result;
                    }
                    PluginLog.Warn(string.Format(
                        CultureInfo.InvariantCulture,
                        "Task05Layout: user confirmed isolating {0} oversized piece(s) and continuing with {1} valid piece(s).",
                        rejectedList.Count, validCount));
                }
                isolatedOversized.AddRange(rejectedList);
            }

            if (layout.Problems != null && layout.Problems.Count > 0)
            {
                result.Problems.AddRange(layout.Problems);
                result.SkippedExceptions.AddRange(layout.SkippedExceptions);
                result.SkippedCount = result.SkippedExceptions.Count;
                result.Message = layout.Problems[0];
                PopulateOversizedSummaryOnly(result, isolatedOversized, rejectedList);
                return result;
            }

            if (layout.SkippedExceptions != null &&
                layout.SkippedExceptions.Count > 0 &&
                isolatedOversized.Count == 0)
            {
                result.SkippedExceptions.AddRange(layout.SkippedExceptions);
                result.SkippedCount = result.SkippedExceptions.Count;
                result.Problems.AddRange(layout.SkippedExceptions);
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "零漏件检查拦截：{0} 个图形无法排入，图纸未修改。",
                    layout.SkippedExceptions.Count);
                PopulateOversizedSummaryOnly(result, isolatedOversized, rejectedList);
                return result;
            }

            if (layout.AutoHealed != null && layout.AutoHealed.Count > 0)
            {
                result.AutoHealed.AddRange(layout.AutoHealed);
            }

            List<string> missingFromPlan = FindMissingPlannedHandles(
                selectedContours, layout, isolatedOversized);
            if (missingFromPlan.Count > 0)
            {
                string detail = string.Format(
                    CultureInfo.InvariantCulture,
                    "零漏件校验不一致：{0} 个选中图形未进入方案，图纸未修改。",
                    missingFromPlan.Count);
                result.Problems.Add(detail);
                result.SkippedCount = missingFromPlan.Count;
                result.Message = detail;
                return result;
            }

            BBox? existingLayoutBounds;
            List<string> existingFrameTexts;
            List<BBox> existingFramePolyBoxes;
            SnapshotExistingLayoutLayers(
                database,
                layoutLayer,
                frameLayer,
                out existingLayoutBounds,
                out existingFrameTexts,
                out existingFramePolyBoxes);
            int boardNumberOffset = LayoutBatchSafety.ComputeBoardNumberOffset(
                existingFrameTexts, existingFramePolyBoxes);
            double shiftX = LayoutBatchSafety.ComputeAvoidanceShiftX(
                existingLayoutBounds, layout, normalized.BoardGap);
            LayoutBatchSafety.ShiftLayoutHorizontally(layout, shiftX);

            if (opts.CheckOnly)
            {
                PopulateCheckOnlyResult(result, layout, isolatedOversized);
                return result;
            }

            return ApplyWithGuards(
                database, scan, layout, planOptions, opts,
                cleanLayer, layoutLayer, frameLayer,
                selectedContours, isolatedOversized, result,
                existingLayoutBounds, boardNumberOffset, normalized.BoardGap);
        }

        // V2 Source: src/autocut_layout_align_verify.py:66-577 (_verify_layout public wrapper)
        public static PbVerifyResult Verify(
            ScanData sourceScan,
            ScanData verifyScan,
            LayoutResult layout,
            PbExecRecord execution,
            string prepLayer)
        {
            return VerifyLayout(sourceScan, verifyScan, layout, execution, prepLayer);
        }

        // V2 Source: src/layout_cad.py:798-851 (mark_red public wrapper)
        public static PbMarkRedResult MarkRed(
            Database database,
            IList<string> handles,
            string layoutLayer)
        {
            return MarkRedCore(database, handles, layoutLayer);
        }

        // V2 Source: src/layout_cad.py:854-942 (heal_labels_in_place public wrapper)
        public static bool HealLabels(
            Database database,
            IList<PbLabelMove> moves)
        {
            return HealLabelsCore(database, moves);
        }

        // V2 Source: src/autocut_layout_align.py:131-685 (guarded apply/verify/heal loop)
        private static PbApplyResult ApplyWithGuards(
            Database database,
            ScanData sourceScan,
            LayoutResult layout,
            Dictionary<string, object> planOptions,
            PbRunOptions opts,
            string cleanLayer,
            string layoutLayer,
            string frameLayer,
            List<string> selectedContours,
            List<LayoutRejection> isolatedOversized,
            PbApplyResult result,
            BBox? existingLayoutBounds,
            int boardNumberOffset,
            double boardGapX)
        {
            try
            {
                using (UndoGuard undoGuard = UndoGuard.Begin())
                {
                    using (SysVarGuard sysVarGuard = new SysVarGuard())
                    {
                        SysVarGuard.SetWorkingValue("CMDECHO", 0);
                        SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                        SysVarGuard.SetWorkingValue("REGENMODE", 0);
                        SysVarGuard.SetWorkingValue("DIMZIN", 0);
                        SysVarGuard.SetWorkingValue("PEDITACCEPT", 1);

                        CadLayerOps.EnsureLayer(database, layoutLayer, 7);
                        CadLayerOps.EnsureLayer(database, frameLayer, 7);

                        return ApplyWithSelfHeal(
                            database, sourceScan, layout, planOptions, opts,
                            cleanLayer, layoutLayer, frameLayer,
                            selectedContours, isolatedOversized, result,
                            existingLayoutBounds, boardNumberOffset, boardGapX);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task05Layout: apply failed", ex);
                return Fail(result, "排版执行失败：" + ex.Message);
            }
        }

        // V2 Source: src/autocut_layout_align.py:131-389 (_run_apply_and_finalize)
        private static PbApplyResult ApplyWithSelfHeal(
            Database database,
            ScanData sourceScan,
            LayoutResult layout,
            Dictionary<string, object> planOptions,
            PbRunOptions opts,
            string cleanLayer,
            string layoutLayer,
            string frameLayer,
            List<string> selectedContours,
            List<LayoutRejection> isolatedOversized,
            PbApplyResult result,
            BBox? existingLayoutBounds,
            int boardNumberOffset,
            double boardGapX)
        {
            int maxRounds = Math.Max(0, opts.MaxHealRounds);
            PbExecRecord execution = null;
            PbVerifyResult verify = null;
            int roundUsed = 0;

            for (int healRound = 0; healRound <= maxRounds; healRound++)
            {
                roundUsed = healRound;
                execution = ApplyLayoutAttempt(
                    database, layout, layoutLayer, frameLayer, opts, boardNumberOffset);

                if (execution.Errors.Count > 0 || execution.Missing.Count > 0)
                {
                    EraseHandles(database, execution.CreatedHandles);
                    for (int i = 0; i < execution.Errors.Count; i++)
                    {
                        result.Problems.Add(execution.Errors[i]);
                    }
                    for (int i = 0; i < execution.Missing.Count; i++)
                    {
                        result.Problems.Add(execution.Missing[i]);
                    }
                    result.Message = result.Problems.Count > 0
                        ? result.Problems[0]
                        : "排版图元创建出错。";
                    return result;
                }

                ScanData verifyScan;
                try
                {
                    List<string> verifyHandles = CollectVerifyHandles(
                        layout, execution, null);
                    CadScanOptions vOpts = new CadScanOptions();
                    vOpts.SelectionHandles = verifyHandles;
                    vOpts.CleanLayer = cleanLayer;
                    vOpts.SkipLockedLayers = false;
                    vOpts.IncludeExtendedCurves = true;
                    verifyScan = CadScanner.ScanModelSpace(database, vOpts);
                    verify = VerifyLayout(
                        sourceScan, verifyScan, layout, execution, null);
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task05Layout: verify scan failed", ex);
                    EraseHandles(database, execution.CreatedHandles);
                    return Fail(result, "排版复核失败：" + ex.Message);
                }

                if (verify.Problems.Count == 0)
                {
                    break;
                }

                PbProblemDiag diag = ClassifyVerifyProblems(verify.Problems);

                // Tier-2: label-only issues -> heal native labels in place.
                if (diag.Kind == "label_only" && !opts.UseVectorGlyphs)
                {
                    List<PbLabelMove> moves = BuildLabelHealMoves(
                        layout, execution, diag.OffendingBoards, diag.OffendingLabels);
                    if (moves.Count > 0 && HealLabelsCore(database, moves))
                    {
                        try
                        {
                            List<string> vh2 = CollectVerifyHandles(
                                layout, execution, null);
                            CadScanOptions vOpts2 = new CadScanOptions();
                            vOpts2.SelectionHandles = vh2;
                            vOpts2.CleanLayer = cleanLayer;
                            vOpts2.SkipLockedLayers = false;
                            vOpts2.IncludeExtendedCurves = true;
                            ScanData vScan2 = CadScanner.ScanModelSpace(database, vOpts2);
                            PbVerifyResult verify2 = VerifyLayout(
                                sourceScan, vScan2, layout, execution, null);
                            verify = verify2;
                            if (verify2.Problems.Count == 0)
                            {
                                break;
                            }
                            diag = ClassifyVerifyProblems(verify2.Problems);
                        }
                        catch (Exception ex)
                        {
                            PluginLog.Warn(
                                "Task05Layout: post-heal verify failed: " + ex.Message);
                        }
                    }
                }

                // Tier-3: spacing/bounds or unresolved label issues -> rollback & re-pack.
                if ((diag.Kind == "spacing_or_bounds" || diag.Kind == "label_only") &&
                    healRound < maxRounds)
                {
                    EraseHandles(database, execution.CreatedHandles);
                    Dictionary<string, object> retryOpts =
                        new Dictionary<string, object>(planOptions);
                    if (diag.Kind == "label_only")
                    {
                        retryOpts["force_synthetic_labels"] = true;
                    }
                    double prevSafety = OptionsAndPieces._as_float(
                        retryOpts.ContainsKey("extra_safety_mm")
                            ? retryOpts["extra_safety_mm"] : 0.0, 0.0);
                    if (healRound == 0)
                    {
                        retryOpts["extra_safety_mm"] = prevSafety + 2.0;
                        if (diag.OffendingLabels.Count > 0)
                        {
                            retryOpts["force_bbox_labels"] =
                                new List<string>(diag.OffendingLabels);
                        }
                    }
                    else
                    {
                        retryOpts["extra_safety_mm"] = prevSafety + 2.5;
                        retryOpts["force_bbox_envelope"] = true;
                        retryOpts["force_synthetic_labels"] = true;
                    }
                    LayoutResult retried = OrchestrateAndValidate.layout_selected(
                        null, sourceScan, selectedContours, retryOpts, null);
                    if (retried != null &&
                        (retried.Problems == null || retried.Problems.Count == 0))
                    {
                        double retryShiftX = LayoutBatchSafety.ComputeAvoidanceShiftX(
                            existingLayoutBounds, retried, boardGapX);
                        LayoutBatchSafety.ShiftLayoutHorizontally(retried, retryShiftX);
                        layout = retried;
                        continue;
                    }
                    if (retried != null && retried.Problems != null &&
                        retried.Problems.Count > 0)
                    {
                        result.Problems.AddRange(retried.Problems);
                        result.Message = retried.Problems[0];
                        return result;
                    }
                }

                // Unresolved verify failure: roll back all created entities.
                EraseHandles(database, execution.CreatedHandles);
                result.Verify = verify;
                result.Problems.AddRange(verify.Problems);
                result.HealRounds = roundUsed;
                result.Message = verify.Problems[0];
                return result;
            }

            // Copy oversized pieces rigidly to the right of the last board frame (never scale!).
            PbExecRecord isoExec = null;
            if (isolatedOversized.Count > 0)
            {
                try
                {
                    isoExec = ApplyOversizedIsolation(
                        database, isolatedOversized, layout,
                        layoutLayer, frameLayer, opts, result,
                        existingLayoutBounds, boardGapX);
                }
                catch (Exception ex)
                {
                    PluginLog.Exception(
                        "Task05Layout: oversized isolation failed", ex);
                    result.Problems.Add("Oversized isolation failed: " + ex.Message);
                }
            }

            // Mark deformed copies red per V2 layout_cad.mark_red.
            if (verify != null && verify.DeformedHandles.Count > 0)
            {
                PbMarkRedResult redRes = MarkRedCore(
                    database, verify.DeformedHandles, layoutLayer);
                for (int i = 0; i < redRes.Errors.Count; i++)
                {
                    PluginLog.Warn("Task05Layout mark_red warning: " + redRes.Errors[i]);
                }
                result.DeformedHandles.AddRange(redRes.Red);
                result.DeformedDetails.AddRange(verify.DeformedDetails);
            }

            PopulateFinalResult(
                result, layout, execution, isoExec, verify,
                isolatedOversized, roundUsed);
            return result;
        }

        // V2 Source: src/autocut_layout_align_steps.py:114-243 (_run_select_contours)
        private sealed class PbPickResult
        {
            public bool Canceled;
            public bool Success;
            public string Message;
            public List<string> ContourHandles;
            public List<string> TextHandles;
            public List<string> IgnoredReasons;
            public List<string> ScanLayers;

            public PbPickResult()
            {
                Message = "";
                ContourHandles = new List<string>();
                TextHandles = new List<string>();
                IgnoredReasons = new List<string>();
                ScanLayers = new List<string>();
            }
        }

        private static void PopulateOversizedSummaryOnly(
            PbApplyResult result,
            List<LayoutRejection> isolatedOversized,
            List<LayoutRejection> rejectedList)
        {
            List<LayoutRejection> src = (isolatedOversized != null && isolatedOversized.Count > 0)
                ? isolatedOversized
                : rejectedList;
            if (src == null)
            {
                return;
            }
            for (int i = 0; i < src.Count; i++)
            {
                LayoutRejection rej = src[i];
                if (rej == null)
                {
                    continue;
                }
                PbOversizedItem oi = new PbOversizedItem();
                oi.Label = rej.Label ?? "";
                oi.Reason = rej.Reason ?? "";
                oi.Width = rej.Size.Width;
                oi.Height = rej.Size.Height;
                oi.InnerWidth = rej.InnerSize.Width;
                oi.InnerHeight = rej.InnerSize.Height;
                if (rej.Members != null)
                {
                    for (int m = 0; m < rej.Members.Count; m++)
                    {
                        oi.SourceHandles.Add(NormalizeHandle(rej.Members[m].Handle));
                    }
                }
                result.OversizedItems.Add(oi);
            }
        }

        // V2 Source: src/autocut_layout_align.py:450-519 (final summary)
        private static void PopulateFinalResult(
            PbApplyResult result,
            LayoutResult layout,
            PbExecRecord execution,
            PbExecRecord isoExec,
            PbVerifyResult verify,
            List<LayoutRejection> isolatedOversized,
            int healRounds)
        {
            result.Success = true;
            result.Applied = true;
            result.Completed = true;
            result.HealRounds = healRounds;
            result.Verify = verify;
            result.BoardCount = layout.Boards == null ? 0 : layout.Boards.Count;
            result.ItemCount = layout.Items == null ? 0 : layout.Items.Count;
            if (layout.SkippedExceptions != null)
            {
                result.SkippedExceptions.AddRange(layout.SkippedExceptions);
            }
            result.SkippedCount = result.SkippedExceptions.Count;

            if (execution != null)
            {
                result.CreatedHandles.AddRange(execution.CreatedHandles);
                for (int i = 0; i < execution.Shapes.Count; i++)
                {
                    result.ShapeHandles.Add(execution.Shapes[i].CopyHandle);
                }
                for (int i = 0; i < execution.Labels.Count; i++)
                {
                    result.LabelHandles.Add(execution.Labels[i].CopyHandle);
                }
                for (int i = 0; i < execution.Boards.Count; i++)
                {
                    PbExecBoard b = execution.Boards[i];
                    result.BoardHandles.Add(b.FrameHandle);
                    if (!string.IsNullOrEmpty(b.InnerFrameHandle))
                    {
                        result.BoardHandles.Add(b.InnerFrameHandle);
                    }
                    if (!string.IsNullOrEmpty(b.LabelHandle))
                    {
                        result.BoardLabelHandles.Add(b.LabelHandle);
                    }
                }
                for (int i = 0; i < execution.BoardFooters.Count; i++)
                {
                    result.BoardFooterHandles.Add(execution.BoardFooters[i].CopyHandle);
                }

                Dictionary<int, List<PbExecShape>> shapesByOrder =
                    new Dictionary<int, List<PbExecShape>>();
                for (int i = 0; i < execution.Shapes.Count; i++)
                {
                    PbExecShape s = execution.Shapes[i];
                    List<PbExecShape> bucket;
                    if (!shapesByOrder.TryGetValue(s.Order, out bucket))
                    {
                        bucket = new List<PbExecShape>();
                        shapesByOrder[s.Order] = bucket;
                    }
                    bucket.Add(s);
                }
                Dictionary<int, PbExecLabel> labelByOrder =
                    new Dictionary<int, PbExecLabel>();
                for (int i = 0; i < execution.Labels.Count; i++)
                {
                    labelByOrder[execution.Labels[i].Order] = execution.Labels[i];
                }
                if (layout.Items != null)
                {
                    for (int i = 0; i < layout.Items.Count; i++)
                    {
                        BoardItem it = layout.Items[i];
                        int order = it.Order.HasValue ? it.Order.Value : (i + 1);
                        PbApplyItemResult ir = new PbApplyItemResult();
                        ir.Order = order;
                        ir.Plate = it.Plate.HasValue ? it.Plate.Value : 0;
                        ir.Label = it.Label ?? "";
                        ir.Left = it.ShapeTarget.X0;
                        ir.Bottom = it.ShapeTarget.Y0;
                        ir.Right = it.ShapeTarget.X1;
                        ir.Top = it.ShapeTarget.Y1;
                        if (it.LabelTarget.HasValue)
                        {
                            ir.LabelX = it.LabelTarget.Value.X;
                            ir.LabelY = it.LabelTarget.Value.Y;
                        }
                        ir.RotationAngleDeg = it.RotationAngleDeg;
                        ir.ShapeDx = it.ShapeDx;
                        ir.ShapeDy = it.ShapeDy;
                        if (it.Members != null)
                        {
                            for (int m = 0; m < it.Members.Count; m++)
                            {
                                ir.SourceHandles.Add(
                                    NormalizeHandle(it.Members[m].Handle));
                            }
                        }
                        List<PbExecShape> sb;
                        if (shapesByOrder.TryGetValue(order, out sb))
                        {
                            for (int k = 0; k < sb.Count; k++)
                            {
                                ir.CopyHandles.Add(sb[k].CopyHandle);
                            }
                        }
                        PbExecLabel lb;
                        if (labelByOrder.TryGetValue(order, out lb))
                        {
                            ir.LabelHandle = lb.CopyHandle;
                            ir.LabelIsOutline = lb.SourceHandle == "OUTLINE";
                            ir.LabelAllHandles.AddRange(lb.AllHandles);
                        }
                        result.Items.Add(ir);
                    }
                }

                Dictionary<int, PbExecBoard> boardExecMap =
                    new Dictionary<int, PbExecBoard>();
                for (int i = 0; i < execution.Boards.Count; i++)
                {
                    boardExecMap[execution.Boards[i].Board] = execution.Boards[i];
                }
                Dictionary<int, List<string>> footersByBoard =
                    new Dictionary<int, List<string>>();
                for (int i = 0; i < execution.BoardFooters.Count; i++)
                {
                    PbExecFooter f = execution.BoardFooters[i];
                    List<string> fl;
                    if (!footersByBoard.TryGetValue(f.Board, out fl))
                    {
                        fl = new List<string>();
                        footersByBoard[f.Board] = fl;
                    }
                    fl.Add(f.CopyHandle);
                }
                if (layout.Boards != null)
                {
                    for (int i = 0; i < layout.Boards.Count; i++)
                    {
                        BoardState b = layout.Boards[i];
                        PbApplyBoardResult br = new PbApplyBoardResult();
                        br.Index = b.Index;
                        br.Left = b.Box.X0;
                        br.Bottom = b.Box.Y0;
                        br.Right = b.Box.X1;
                        br.Top = b.Box.Y1;
                        br.InnerLeft = b.InnerBox.X0;
                        br.InnerBottom = b.InnerBox.Y0;
                        br.InnerRight = b.InnerBox.X1;
                        br.InnerTop = b.InnerBox.Y1;
                        br.RepeatCount = LayoutPart2.GetRepeatCount(b);
                        br.Fill = b.Fill.HasValue ? b.Fill.Value : 0.0;
                        PbExecBoard eb;
                        if (boardExecMap.TryGetValue(b.Index, out eb))
                        {
                            br.FrameHandle = eb.FrameHandle;
                            br.InnerFrameHandle = eb.InnerFrameHandle;
                            br.LabelHandle = eb.LabelHandle;
                        }
                        List<string> fl;
                        if (footersByBoard.TryGetValue(b.Index, out fl))
                        {
                            br.FooterHandles.AddRange(fl);
                        }
                        result.Boards.Add(br);
                    }
                }
            }

            if (isoExec != null)
            {
                result.IsolatedShapes = isoExec.Shapes.Count;
                result.IsolatedLabels = isoExec.Labels.Count;
                result.CreatedHandles.AddRange(isoExec.CreatedHandles);
                for (int i = 0; i < isoExec.Shapes.Count; i++)
                {
                    result.ShapeHandles.Add(isoExec.Shapes[i].CopyHandle);
                }
                for (int i = 0; i < isoExec.Labels.Count; i++)
                {
                    result.LabelHandles.Add(isoExec.Labels[i].CopyHandle);
                }
            }

            string msg;
            if (result.IsolatedShapes > 0)
            {
                msg = string.Format(
                    CultureInfo.InvariantCulture,
                    "【排版对齐】运行完成：共排 {0} 块板、{1} 个图形（另有 {2} 个超规件未缩放，请人工处理）。",
                    result.BoardCount, result.ItemCount,
                    result.IsolatedShapes);
            }
            else
            {
                msg = string.Format(
                    CultureInfo.InvariantCulture,
                    "【排版对齐】运行完成：共排 {0} 块板、{1} 个图形。",
                    result.BoardCount, result.ItemCount);
            }
            if (result.DeformedHandles.Count > 0)
            {
                msg += string.Format(
                    CultureInfo.InvariantCulture,
                    " 另有 {0} 个变形图形已标红，请检查。",
                    result.DeformedHandles.Count);
            }
            result.Message = msg;
        }

        // V2 Source: src/autocut_layout_align_common.py:164-205 (_prompt_oversized_pieces)
        private static bool PromptOversizedPiecesCommandLine(
            Editor editor,
            List<LayoutRejection> oversizedList,
            int validCount,
            double boardW,
            double boardH,
            double innerW,
            double innerH)
        {
            if (editor == null)
            {
                PluginLog.Warn("Task05Layout: editor unavailable for oversized piece confirmation; canceling.");
                return false;
            }

            int cnt = oversizedList.Count;
            double iw = innerW > 0.0 ? innerW : boardW;
            double ih = innerH > 0.0 ? innerH : boardH;
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "【排版对齐】发现 {0} 个超板材图形，无法排入当前板材（{1:0}×{2:0} mm，可用内区 {3:0}×{4:0} mm）：\n",
                cnt, boardW, boardH, iw, ih);
            int limit = Math.Min(12, cnt);
            for (int i = 0; i < limit; i++)
            {
                LayoutRejection rej = oversizedList[i];
                string lbl = string.IsNullOrEmpty(rej.Label) ? "未编号" : rej.Label;
                if (rej.Size.Width > 0.0 || rej.Size.Height > 0.0)
                {
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "  • {0}：{1:0.0} × {2:0.0} mm\n",
                        lbl, rej.Size.Width, rej.Size.Height);
                }
                else
                {
                    string reason = string.IsNullOrEmpty(rej.Reason) ? "超出板材内区" : rej.Reason;
                    sb.Append("  • ").Append(lbl).Append("：").Append(reason).Append("\n");
                }
            }
            if (cnt > 12)
            {
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "  … 另有 {0} 个超板材图形\n",
                    cnt - 12);
            }
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "处理方式：继续(Y)=排版其余 {0} 个正常件并将 {1} 个超板材件复制到末张板框右侧隔离；取消(N)=停止本次排版且不修改图纸。",
                validCount, cnt);

            bool resumeTimer = PluginLog.HasRunTimer;
            PluginLog.StopRunTimer();
            bool confirmed = false;
            try
            {
                PluginLog.CadMessage(editor, sb.ToString());
                PromptKeywordOptions pko = new PromptKeywordOptions(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "\n【排版对齐】发现 {0} 个超板材图形，是否继续排版其余 {1} 个正常件？",
                        cnt, validCount));
                pko.Keywords.Add("Y", "Y", "继续(Y)");
                pko.Keywords.Add("N", "N", "取消(N)");
                pko.Keywords.Default = "N";
                pko.AllowNone = true;

                PromptResult pr = editor.GetKeywords(pko);
                confirmed = (pr.Status == PromptStatus.OK &&
                    string.Equals(pr.StringResult, "Y", StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task05Layout: oversized command-line confirmation failed: " + ex.Message);
                return false;
            }
            finally
            {
                if (confirmed && resumeTimer)
                {
                    PluginLog.StartRunTimer();
                }
            }
            return confirmed;
        }

        // V2 Source: src/autocut_layout_align.py:131-520 (failure helper)
        private static PbApplyResult Fail(PbApplyResult result, string message)
        {
            PbApplyResult target = result ?? new PbApplyResult();
            target.Success = false;
            target.Applied = false;
            target.Message = message ?? "";
            if (target.Message.Length > 0 &&
                !ContainsIgnoreCase(target.Problems, target.Message))
            {
                target.Problems.Add(target.Message);
            }
            return target;
        }

        // V2 Source: src/layout_cad.py:611-670 (handle helper)
        private static string NormalizeHandle(string raw)
        {
            return (raw ?? "").Trim().ToUpperInvariant();
        }

        // V2 Source: src/layout_cad.py:611-670 (clean handles)
        private static List<string> CleanHandles(List<string> rawHandles)
        {
            return CadEntityUtils.CleanHandles(rawHandles, false);
        }

        // V2 Source: src/autocut_layout_align_common.py:141-162
        private static void AddUniqueString(
            List<string> list,
            Dictionary<string, bool> seen,
            string value)
        {
            string trimmed = (value ?? "").Trim();
            if (trimmed.Length == 0 || seen.ContainsKey(trimmed))
            {
                return;
            }
            seen[trimmed] = true;
            list.Add(trimmed);
        }

        // V2 Source: src/autocut_layout_align_common.py:141-162
        private static bool ContainsIgnoreCase(IList<string> list, string target)
        {
            if (list == null)
            {
                return false;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
