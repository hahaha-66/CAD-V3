using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using PureCS.Contracts;
using PureCS.Core.Impurity;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;

namespace PureCS.Tasks
{
    public sealed class JtRunOptions
    {
        public List<string> SampleHandles;
        public List<string> RegionHandles;
        public List<string> PickedHandles;
        public string Mode;
        public string Scope;
        public string CleanLayer;
        public bool UseCleanOutputLayer;
        public string CleanOutputLayer;
        public int CleanColor;
        public bool ManualKeep;
        public bool PromptDelete;
        public bool Interactive;
        public bool CheckOnly;
        public List<string> ProtectedLayers;
        public List<string> ExcludedLayers;

        // V2 Source: src/impurity_cleanup_cad.py:553-595 (run_once options)
        public JtRunOptions()
        {
            SampleHandles = new List<string>();
            RegionHandles = new List<string>();
            PickedHandles = new List<string>();
            Mode = ImpurityConsts.CLEAN_MODE_HIDE;
            Scope = ImpurityConsts.CLEAN_SCOPE_REGION;
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            UseCleanOutputLayer = false;
            CleanOutputLayer = Defaults.CLEAN_OUTPUT_DEFAULT_LAYER;
            CleanColor = Defaults.CLEAN_DEFAULT_COLOR;
            ManualKeep = false;
            PromptDelete = true;
            Interactive = false;
            CheckOnly = false;
            ProtectedLayers = new List<string>();
            ExcludedLayers = new List<string>();
        }
    }

    public sealed class JthRunOptions
    {
        public string CleanLayer;
        public List<string> Handles;
        public bool Interactive;
        public bool CheckOnly;
        public bool EnsureTargetLayerVisible;

        // V2 Source: src/impurity_cleanup_cad.py:424-441 (restore_selected_once options)
        public JthRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            Handles = new List<string>();
            Interactive = false;
            CheckOnly = false;
            EnsureTargetLayerVisible = true;
        }
    }

    public sealed class JtApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public bool ManualKeep;
        public string Mode;
        public string Scope;
        public string CleanLayer;
        public bool UseCleanOutputLayer;
        public string CleanOutputLayer;
        public int CleanColor;
        public int ScannedCount;
        public int SampleCount;
        public int AutoMatchedCount;
        public int PickedCount;
        public int PreservedCount;
        public int KeepCount;
        public int ExpectedIsolateCount;
        public int ActualIsolateCount;
        public int FailedCount;
        public int RevertedCount;
        public int MovedToOutputCount;
        public int AlreadyIsolatedCount;
        public bool DeletedAfterPrompt;
        public int DeletedAfterPromptCount;
        public int DeletedAfterPromptFailedCount;
        public string ClayerSwitchedFrom;
        public string ClayerSwitchedTo;
        public List<string> FeatureKeys;
        public List<string> KeepHandles;
        public List<string> IsolateHandles;
        public List<string> AutoRevertedHandles;
        public List<string> FailedHandles;
        public Dictionary<string, int> ReasonCounts;
        public string Message;

        // V2 Source: src/impurity_cleanup_cad.py:553-831 (run_once result)
        public JtApplyResult()
        {
            Mode = ImpurityConsts.CLEAN_MODE_HIDE;
            Scope = ImpurityConsts.CLEAN_SCOPE_REGION;
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            CleanOutputLayer = Defaults.CLEAN_OUTPUT_DEFAULT_LAYER;
            CleanColor = Defaults.CLEAN_DEFAULT_COLOR;
            ClayerSwitchedFrom = "";
            ClayerSwitchedTo = "";
            FeatureKeys = new List<string>();
            KeepHandles = new List<string>();
            IsolateHandles = new List<string>();
            AutoRevertedHandles = new List<string>();
            FailedHandles = new List<string>();
            ReasonCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            Message = "";
        }

        // V2 Source: src/impurity_cleanup_cad.py:514-530 (save_diag_snapshot meta)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["manual_keep"] = ManualKeep;
            root["mode"] = Mode ?? "";
            root["scope"] = Scope ?? "";
            root["clean_layer"] = CleanLayer ?? "";
            root["use_clean_output_layer"] = UseCleanOutputLayer;
            root["clean_output_layer"] = CleanOutputLayer ?? "";
            root["clean_color"] = CleanColor;
            root["scanned_count"] = ScannedCount;
            root["sample_count"] = SampleCount;
            root["auto_matched_count"] = AutoMatchedCount;
            root["picked_count"] = PickedCount;
            root["preserved_count"] = PreservedCount;
            root["keep_count"] = KeepCount;
            root["expected_isolate_count"] = ExpectedIsolateCount;
            root["actual_isolate_count"] = ActualIsolateCount;
            root["failed_count"] = FailedCount;
            root["reverted_count"] = RevertedCount;
            root["moved_to_output_count"] = MovedToOutputCount;
            root["already_isolated_count"] = AlreadyIsolatedCount;
            root["deleted_after_prompt"] = DeletedAfterPrompt;
            root["deleted_after_prompt_count"] = DeletedAfterPromptCount;
            root["deleted_after_prompt_failed_count"] = DeletedAfterPromptFailedCount;
            root["clayer_switched_from"] = ClayerSwitchedFrom ?? "";
            root["clayer_switched_to"] = ClayerSwitchedTo ?? "";
            root["feature_keys"] = Task08CleanImpurity.ToObjectList(FeatureKeys);
            root["keep_handles"] = Task08CleanImpurity.ToObjectList(KeepHandles);
            root["isolate_handles"] = Task08CleanImpurity.ToObjectList(IsolateHandles);
            root["auto_reverted_handles"] = Task08CleanImpurity.ToObjectList(AutoRevertedHandles);
            root["failed_handles"] = Task08CleanImpurity.ToObjectList(FailedHandles);

            Dictionary<string, object> reasonObj = new Dictionary<string, object>();
            if (ReasonCounts != null)
            {
                foreach (KeyValuePair<string, int> kv in ReasonCounts)
                {
                    reasonObj[kv.Key] = kv.Value;
                }
            }
            root["reason_counts"] = reasonObj;
            root["message"] = Message ?? "";
            return root;
        }

        // V2 Source: src/impurity_cleanup_cad.py:514-530 (serializable JT report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }
    }

    public sealed class JthRestoreResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public string CleanLayer;
        public int CandidateCount;
        public int RestoredCount;
        public int FallbackCount;
        public int SkippedCount;
        public int FailedCount;
        public int UnlockedLayersCount;
        public List<string> RestoredHandles;
        public List<string> FallbackHandles;
        public List<string> FailedHandles;
        public List<string> RestoredLayers;
        public string Message;

        // V2 Source: src/impurity_cleanup_cad.py:424-496 (restore result)
        public JthRestoreResult()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            RestoredHandles = new List<string>();
            FallbackHandles = new List<string>();
            FailedHandles = new List<string>();
            RestoredLayers = new List<string>();
            Message = "";
        }

        // V2 Source: src/impurity_cleanup_cad.py:459-485 (serializable JTH report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["clean_layer"] = CleanLayer ?? "";
            root["candidate_count"] = CandidateCount;
            root["restored_count"] = RestoredCount;
            root["fallback_count"] = FallbackCount;
            root["skipped_count"] = SkippedCount;
            root["failed_count"] = FailedCount;
            root["unlocked_layers_count"] = UnlockedLayersCount;
            root["restored_handles"] = Task08CleanImpurity.ToObjectList(RestoredHandles);
            root["fallback_handles"] = Task08CleanImpurity.ToObjectList(FallbackHandles);
            root["failed_handles"] = Task08CleanImpurity.ToObjectList(FailedHandles);
            root["restored_layers"] = Task08CleanImpurity.ToObjectList(RestoredLayers);
            root["message"] = Message ?? "";
            return root;
        }

        // V2 Source: src/impurity_cleanup_cad.py:459-485 (serializable JTH report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }
    }

    /// <summary>
    /// Task 08 (JT / JTH): sample-guided impurity isolation and full XData restoration.
    /// Mirrors V2 src/impurity_cleanup_cad.py, src/impurity_cleanup_cad_lisp_scan.py,
    /// and src/impurity_cleanup_cad_lisp_apply.py. Never saves the drawing automatically.
    /// </summary>
    public static partial class Task08CleanImpurity
    {
        public const int DefaultCleanColor = Defaults.CLEAN_DEFAULT_COLOR;

        // V2 Source: src/impurity_cleanup_cad.py:21-39 (REASON_LABELS_CN)
        private static readonly Dictionary<string, string> ReasonLabelsCn = BuildReasonLabels();

        // V2 Source: src/impurity_cleanup_cad.py:21-39 (REASON_LABELS_CN)
        private static Dictionary<string, string> BuildReasonLabels()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            map["not_picked"] = "未手动点选对象";
            map["unselected_color"] = "未选颜色图元";
            map["annotation_or_hatch_type"] = "标注/引线/填充杂项";
            map["enclosing_frame"] = "外围分区大框/图框";
            map["outlined_glyph"] = "炸开轮廓字/微碎笔划";
            map["external_micro_circle"] = "外部高频微圆点簇";
            map["micro_accessory_rect"] = "灯珠/配件微型方框簇";
            map["micro_accessory_text"] = "灯带内部微字规格标";
            map["open_arrowhead"] = "游离箭头/短刻度";
            map["open_clutter_unselected"] = "同色游离开口杂线";
            map["open_non_cutline"] = "未搭边同色杂线";
            map["unselected_text"] = "未选文字说明";
            map["dimension_text"] = "同色尺寸数值文字";
            map["summary_note_text"] = "长段说明/汇总备注";
            map["empty_text"] = "空白文字对象";
            map["unselected_block"] = "背景图块引用";
            map["micro_sliver"] = "微米级碎屑(<1.2mm)";
            return map;
        }

        // V2 Source: src/impurity_cleanup_cad.py:553-605 (run_once non-interactive)
        public static JtApplyResult RunAll()
        {
            return Run(new JtRunOptions());
        }

        // V2 Source: src/impurity_cleanup_cad.py:553-605 (run_once interactive)
        public static JtApplyResult RunInteractive()
        {
            JtRunOptions options = new JtRunOptions();
            options.Interactive = true;
            options.ManualKeep = true;
            return Run(options);
        }

        // V2 Source: src/impurity_cleanup_cad.py:424-441 (restore_selected_once default)
        public static JthRestoreResult RestoreAll()
        {
            return RestoreAll(Defaults.CLEAN_DEFAULT_LAYER);
        }

        // V2 Source: src/impurity_cleanup_cad.py:424-496 (restore all isolated entities)
        public static JthRestoreResult RestoreAll(string cleanLayer)
        {
            JthRunOptions options = new JthRunOptions();
            options.CleanLayer = Defaults.NormalizeLayerName(cleanLayer, Defaults.CLEAN_DEFAULT_LAYER);
            options.Interactive = false;
            return Restore(options);
        }

        // V2 Source: src/impurity_cleanup_cad.py:424-496 (restore_selected_once)
        public static JthRestoreResult RestoreSelected(string cleanLayer)
        {
            JthRunOptions options = new JthRunOptions();
            options.CleanLayer = Defaults.NormalizeLayerName(cleanLayer, Defaults.CLEAN_DEFAULT_LAYER);
            options.Interactive = true;
            return Restore(options);
        }

        // V2 Source: src/impurity_cleanup_cad.py:553-831 (run_once)
        public static JtApplyResult Run(JtRunOptions options)
        {
            JtRunOptions opts = options ?? new JtRunOptions();
            string cleanLayer = Defaults.NormalizeLayerName(
                opts.CleanLayer, Defaults.CLEAN_DEFAULT_LAYER);
            string cleanOutputLayer = Defaults.NormalizeLayerName(
                opts.CleanOutputLayer, Defaults.CLEAN_OUTPUT_DEFAULT_LAYER);
            bool useCleanOutputLayer = opts.UseCleanOutputLayer;
            string cleanMode = ImpurityText.NormalizeCleanMode(opts.Mode);
            string cleanScope = ImpurityText.NormalizeCleanScope(opts.Scope);
            int cleanColor = NormalizeCleanColor(opts.CleanColor);

            JtApplyResult result = new JtApplyResult();
            result.ManualKeep = opts.ManualKeep;
            result.Mode = cleanMode;
            result.Scope = cleanScope;
            result.CleanLayer = cleanLayer;
            result.UseCleanOutputLayer = useCleanOutputLayer;
            result.CleanOutputLayer = useCleanOutputLayer ? cleanOutputLayer : "";
            result.CleanColor = cleanColor;
            result.CheckOnly = opts.CheckOnly;

            if (useCleanOutputLayer && Defaults.IsSameLayer(cleanOutputLayer, cleanLayer))
            {
                result.Message = "净图图层名“" + cleanOutputLayer + "”与杂质隔离层同名，请修改为不同名称。";
                PluginLog.Error("Task08CleanImpurity: " + result.Message);
                return result;
            }

            Document document;
            try
            {
                document = Application.DocumentManager.MdiActiveDocument;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task08CleanImpurity: unable to acquire active document", ex);
                result.Message = "无法获取当前 AutoCAD 图纸：" + ex.Message;
                return result;
            }
            if (document == null || document.Database == null)
            {
                result.Message = "未检测到活动 AutoCAD 图纸。";
                PluginLog.Error("Task08CleanImpurity: " + result.Message);
                return result;
            }

            Database database = document.Database;
            List<string> sampleHandles = CleanHandles(opts.SampleHandles);
            List<string> regionHandles = CleanHandles(opts.RegionHandles);
            List<string> pickedHandles = CleanHandles(opts.PickedHandles);
            List<string> autoMatchedHandles = new List<string>();
            List<string> featureKeys = new List<string>();
            List<ImpurityRawEntity> reusedScanRows = null;
            List<string> addedScanHandles = null;

            if (opts.Interactive)
            {
                bool canceled;
                string pickErr;
                InteractivePickState pickState = PickSamplesAndRegion(
                    document, database, cleanLayer, opts.ExcludedLayers,
                    opts.ManualKeep, out canceled, out pickErr);
                if (canceled)
                {
                    result.Success = true;
                    result.Canceled = true;
                    result.Message = "已取消选图（未完成样本选择或未框选局部区域，图纸未修改）。";
                    PluginLog.Info("Task08CleanImpurity: " + result.Message);
                    return result;
                }
                if (pickErr.Length > 0)
                {
                    result.Message = pickErr;
                    PluginLog.Error("Task08CleanImpurity: " + pickErr);
                    return result;
                }
                PluginLog.CadRunning();
                sampleHandles = pickState.SampleHandles;
                regionHandles = pickState.RegionHandles;
                pickedHandles = pickState.PickedHandles;
                autoMatchedHandles = pickState.AutoMatchedHandles;
                featureKeys = pickState.FeatureKeys;
                reusedScanRows = pickState.ScannedRows;
                addedScanHandles = pickState.AddedHandles;
            }
            else if (pickedHandles.Count == 0 && sampleHandles.Count > 0)
            {
                pickedHandles = new List<string>(sampleHandles);
            }

            List<ImpurityRawEntity> rawEntities;
            try
            {
                if (opts.ManualKeep && reusedScanRows != null)
                {
                    rawEntities = reusedScanRows;
                    if (addedScanHandles != null && addedScanHandles.Count > 0)
                    {
                        Dictionary<string, bool> scannedSet =
                            new Dictionary<string, bool>(StringComparer.Ordinal);
                        for (int i = 0; i < rawEntities.Count; i++)
                        {
                            if (rawEntities[i] != null && rawEntities[i].Handle.Length > 0)
                            {
                                scannedSet[rawEntities[i].Handle] = true;
                            }
                        }
                        List<string> missingHandles = new List<string>();
                        for (int i = 0; i < addedScanHandles.Count; i++)
                        {
                            string h = addedScanHandles[i];
                            if (!scannedSet.ContainsKey(h))
                            {
                                missingHandles.Add(h);
                            }
                        }
                        if (missingHandles.Count > 0)
                        {
                            List<ImpurityRawEntity> extraRows = ScanEntitiesForImpurity(
                                database, cleanLayer, opts.ExcludedLayers,
                                missingHandles, missingHandles, true);
                            for (int i = 0; i < extraRows.Count; i++)
                            {
                                ImpurityRawEntity er = extraRows[i];
                                if (er != null && er.Handle.Length > 0 && !scannedSet.ContainsKey(er.Handle))
                                {
                                    scannedSet[er.Handle] = true;
                                    rawEntities.Add(er);
                                }
                            }
                        }
                    }
                }
                else
                {
                    rawEntities = ScanEntitiesForImpurity(
                        database, cleanLayer, opts.ExcludedLayers,
                        regionHandles, pickedHandles, opts.ManualKeep);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task08CleanImpurity: entity scan failed", ex);
                result.Message = "扫描图元失败：" + ex.Message;
                return result;
            }
            result.ScannedCount = rawEntities.Count;

            if (rawEntities.Count == 0)
            {
                result.Success = true;
                result.Message = "当前范围未扫描到可处理的可见图元，图纸未修改。";
                PluginLog.Info("Task08CleanImpurity: " + result.Message);
                return result;
            }

            if (opts.ManualKeep && sampleHandles.Count > 0 && featureKeys.Count == 0)
            {
                ImpurityFeatureMatchResult matched = ImpurityText.MatchEntitiesByFeature(
                    rawEntities, sampleHandles, cleanLayer);
                featureKeys = matched.FeatureKeys;
                autoMatchedHandles = matched.MatchedHandles;
                if (pickedHandles.Count == 0)
                {
                    pickedHandles = new List<string>(matched.MatchedHandles);
                }
            }

            ImpurityCleanupOptions planOpts = new ImpurityCleanupOptions();
            planOpts.CleanLayer = cleanLayer;
            planOpts.UseCleanOutputLayer = useCleanOutputLayer;
            planOpts.CleanOutputLayer = useCleanOutputLayer ? cleanOutputLayer : "";
            planOpts.CleanMode = cleanMode;
            planOpts.ProtectedLayers = opts.ProtectedLayers;
            planOpts.SampleHandles = sampleHandles;
            planOpts.AutoMatchedHandles = autoMatchedHandles;
            planOpts.FeatureKeys = featureKeys;

            List<string> keepHandles;
            List<string> isolateHandles;
            List<string> moveHandles;
            List<string> preservedHandles = new List<string>();
            List<string> autoRevertedHandles = new List<string>();
            Dictionary<string, int> reasonCounts;

            if (opts.ManualKeep)
            {
                ImpurityManualKeepPlan manualPlan = ImpurityText.BuildManualKeepPlan(
                    rawEntities, pickedHandles, planOpts);
                keepHandles = manualPlan.KeepHandles;
                isolateHandles = manualPlan.IsolateHandles;
                moveHandles = useCleanOutputLayer
                    ? manualPlan.MoveToOutputHandles
                    : new List<string>();
                preservedHandles = manualPlan.PreservedHandles;
                autoRevertedHandles = manualPlan.AutoRevertedHandles;
                reasonCounts = manualPlan.ReasonCounts;
                result.AlreadyIsolatedCount = manualPlan.AlreadyIsolated;
                result.SampleCount = manualPlan.SampleSummary.SampleCount;
                result.AutoMatchedCount = manualPlan.SampleSummary.AutoMatchedCount;
                result.PickedCount = manualPlan.SampleSummary.PickedCount;
                result.FeatureKeys = new List<string>(manualPlan.SampleSummary.FeatureKeys);
            }
            else
            {
                ImpurityCleanupPlan autoPlan = ImpurityClassify.BuildCleanupPlan(
                    rawEntities, pickedHandles, planOpts);
                autoPlan = ImpurityClassify.VerifyCleanupInvariants(
                    rawEntities, autoPlan, pickedHandles);

                string invariantErr = CheckPostPlanInvariants(autoPlan, pickedHandles);
                if (invariantErr.Length > 0)
                {
                    result.Success = false;
                    result.Message = "规划不变量校验失败，已回滚未修改图纸：" + invariantErr;
                    PluginLog.Error("Task08CleanImpurity: " + result.Message);
                    return result;
                }

                keepHandles = autoPlan.KeepHandles;
                isolateHandles = autoPlan.IsolateHandles;
                moveHandles = useCleanOutputLayer
                    ? new List<string>(pickedHandles)
                    : new List<string>();
                autoRevertedHandles = autoPlan.AutoRevertedHandles;
                reasonCounts = autoPlan.ReasonCounts;
                result.AlreadyIsolatedCount = autoPlan.AlreadyIsolated;
                result.SampleCount = sampleHandles.Count;
                result.AutoMatchedCount = autoMatchedHandles.Count;
                result.PickedCount = autoPlan.SampleSummary.PickedCount;
                result.FeatureKeys = featureKeys;
            }

            result.PreservedCount = preservedHandles.Count;
            result.KeepCount = keepHandles.Count;
            result.ExpectedIsolateCount = isolateHandles.Count;
            result.KeepHandles = new List<string>(keepHandles);
            result.IsolateHandles = new List<string>(isolateHandles);
            result.AutoRevertedHandles = new List<string>(autoRevertedHandles);
            result.ReasonCounts = new Dictionary<string, int>(reasonCounts, StringComparer.Ordinal);

            LogReasonSummary(result.ReasonCounts, autoRevertedHandles.Count);

            if (isolateHandles.Count == 0 && moveHandles.Count == 0)
            {
                result.Success = true;
                result.Applied = false;
                result.Message = "当前区域无需处理：未检测到需处理的杂质或待移入净图图层的对象。";
                PluginLog.Info("Task08CleanImpurity: " + result.Message);
                return result;
            }

            if (opts.CheckOnly)
            {
                result.Success = true;
                result.Applied = false;
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "JT 演练完成：计划处理杂质 {0} 个，保留 {1} 个（未修改图纸）。",
                    isolateHandles.Count, keepHandles.Count);
                PluginLog.Info("Task08CleanImpurity: " + result.Message);
                return result;
            }

            string safeLayer = (useCleanOutputLayer && !Defaults.IsSameLayer(cleanOutputLayer, cleanLayer))
                ? cleanOutputLayer
                : "0";
            string stampStr = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            List<string> checkKeepHandles = useCleanOutputLayer ? moveHandles : keepHandles;

            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVarGuard = new SysVarGuard())
                {
                    SysVarGuard.SetWorkingValue("CMDECHO", 0);
                    SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                    SysVarGuard.SetWorkingValue("REGENMODE", 0);

                    ApplyCleanupOutcome apply = ApplyCleanupTransaction(
                        database, cleanLayer, cleanMode, cleanColor, safeLayer,
                        useCleanOutputLayer ? cleanOutputLayer : "",
                        stampStr, isolateHandles, checkKeepHandles,
                        useCleanOutputLayer ? moveHandles : null);

                    if (!apply.Success)
                    {
                        result.Success = false;
                        result.FailedHandles = apply.FailedHandles;
                        result.FailedCount = apply.FailedHandles.Count;
                        result.Message = "净图执行失败（已回滚事务）：" + apply.ErrorMessage;
                        PluginLog.Error("Task08CleanImpurity: " + result.Message);
                        return result;
                    }

                    result.Applied = true;
                    result.ActualIsolateCount = apply.OkCount;
                    result.FailedCount = apply.BadCount;
                    result.FailedHandles = apply.FailedHandles;
                    result.RevertedCount = apply.RevertedCount;
                    result.MovedToOutputCount = apply.MovedCount;
                    result.ClayerSwitchedFrom = apply.ClayerSwitchedFrom;
                    result.ClayerSwitchedTo = apply.ClayerSwitchedTo;

                    try
                    {
                        if (document.Editor != null)
                        {
                            document.Editor.Regen();
                        }
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task08CleanImpurity: editor regen failed: " + ex.Message);
                    }

                    if (cleanMode != ImpurityConsts.CLEAN_MODE_DELETE &&
                        apply.OkCount > 0 &&
                        opts.Interactive &&
                        opts.PromptDelete)
                    {
                        PromptDeleteOutcome delOut = PromptAndDeleteIsolated(
                            document, database, cleanLayer, safeLayer, isolateHandles, apply.OkCount,
                            apply.CleanLayerExistedBefore, apply.CleanLayerWasOff, apply.CleanLayerWasFrozen);
                        result.DeletedAfterPrompt = delOut.Deleted;
                        result.DeletedAfterPromptCount = delOut.OkCount;
                        result.DeletedAfterPromptFailedCount = delOut.BadCount;
                        result.FailedCount += delOut.BadCount;
                        if (delOut.Deleted)
                        {
                            result.Message = string.Format(
                                CultureInfo.InvariantCulture,
                                "已按确认删除本次隔离的 {0} 个灰色杂质（可 Ctrl+Z 撤销）。",
                                delOut.OkCount);
                        }
                    }

                    if (result.Message.Length == 0)
                    {
                        string verb = cleanMode == ImpurityConsts.CLEAN_MODE_DELETE ? "删除" : "隔离";
                        result.Message = useCleanOutputLayer
                            ? string.Format(
                                CultureInfo.InvariantCulture,
                                "一键净图完成：已{0}杂质 {1} 个，保留 {2} 个图形并放入图层“{3}”（可 Ctrl+Z 撤销）。",
                                verb, apply.OkCount, apply.MovedCount, cleanOutputLayer)
                            : string.Format(
                                CultureInfo.InvariantCulture,
                                "一键净图完成：已{0}杂质 {1} 个，原图层保留 {2} 个图形（可 Ctrl+Z 撤销）。",
                                verb, apply.OkCount, result.PickedCount);
                    }

                    result.Success = result.FailedCount == 0;
                    PluginLog.Info("Task08CleanImpurity: " + result.Message);
                }
                EnsureSafeCurrentLayerAfterTask(database, cleanLayer, safeLayer);
            }

            return result;
        }

        // V2 Source: src/impurity_cleanup_cad.py:424-496 (restore_selected_once / JTH)
        public static JthRestoreResult Restore(JthRunOptions options)
        {
            JthRunOptions opts = options ?? new JthRunOptions();
            string cleanLayer = Defaults.NormalizeLayerName(
                opts.CleanLayer, Defaults.CLEAN_DEFAULT_LAYER);

            JthRestoreResult result = new JthRestoreResult();
            result.CleanLayer = cleanLayer;
            result.CheckOnly = opts.CheckOnly;

            Document document;
            try
            {
                document = Application.DocumentManager.MdiActiveDocument;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task08CleanImpurity: unable to acquire active document", ex);
                result.Message = "无法获取当前 AutoCAD 图纸：" + ex.Message;
                return result;
            }
            if (document == null || document.Database == null)
            {
                result.Message = "未检测到活动 AutoCAD 图纸。";
                PluginLog.Error("Task08CleanImpurity: " + result.Message);
                return result;
            }

            Database database = document.Database;
            List<string> targetHandles = CleanHandles(opts.Handles);

            if (opts.Interactive)
            {
                bool canceled;
                string pickErr;
                List<string> picked = PickRestoreEntities(
                    document, database, cleanLayer, out canceled, out pickErr);
                if (canceled)
                {
                    result.Success = true;
                    result.Canceled = true;
                    result.Message = "已取消选图（未选择恢复对象，图纸未修改）。";
                    PluginLog.Info("Task08CleanImpurity: " + result.Message);
                    return result;
                }
                if (pickErr.Length > 0)
                {
                    result.Message = pickErr;
                    PluginLog.Error("Task08CleanImpurity: " + pickErr);
                    return result;
                }
                if (picked.Count == 0)
                {
                    result.Success = true;
                    result.Message = "未选中任何恢复对象，图纸未修改。";
                    PluginLog.Info("Task08CleanImpurity: " + result.Message);
                    return result;
                }
                PluginLog.CadRunning();
                targetHandles = picked;
            }

            if (opts.CheckOnly)
            {
                List<string> preview = CollectRestoreCandidateHandles(
                    database, cleanLayer, targetHandles);
                result.CandidateCount = preview.Count;
                result.Success = true;
                result.Applied = false;
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "JTH 演练完成：检测到待还原对象 {0} 个（未修改图纸）。",
                    preview.Count);
                PluginLog.Info("Task08CleanImpurity: " + result.Message);
                return result;
            }

            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVarGuard = new SysVarGuard())
                {
                    SysVarGuard.SetWorkingValue("CMDECHO", 0);
                    SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                    SysVarGuard.SetWorkingValue("REGENMODE", 0);

                    ApplyRestoreOutcome restore = ApplyRestoreTransaction(
                        database, cleanLayer, targetHandles, opts.EnsureTargetLayerVisible);

                    if (!restore.Success)
                    {
                        result.Success = false;
                        result.FailedHandles = restore.FailedHandles;
                        result.FailedCount = restore.FailedHandles.Count;
                        result.Message = "还原执行失败（已回滚事务）：" + restore.ErrorMessage;
                        PluginLog.Error("Task08CleanImpurity: " + result.Message);
                        return result;
                    }

                    result.Applied = true;
                    result.CandidateCount = restore.CandidateCount;
                    result.RestoredCount = restore.RestoredHandles.Count;
                    result.FallbackCount = restore.FallbackHandles.Count;
                    result.SkippedCount = restore.SkippedCount;
                    result.FailedCount = restore.FailedHandles.Count;
                    result.UnlockedLayersCount = restore.UnlockedLayersCount;
                    result.RestoredHandles = restore.RestoredHandles;
                    result.FallbackHandles = restore.FallbackHandles;
                    result.FailedHandles = restore.FailedHandles;
                    result.RestoredLayers = restore.RestoredLayers;

                    try
                    {
                        if (document.Editor != null)
                        {
                            document.Editor.Regen();
                        }
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task08CleanImpurity: editor regen failed after restore: " + ex.Message);
                    }

                    result.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "还原完成：精准还原 {0} 个，兜底移回 0 层 {1} 个，跳过非隔离对象 {2} 个，失败 {3} 个（可 Ctrl+Z 撤销）。",
                        result.RestoredCount, result.FallbackCount, result.SkippedCount, result.FailedCount);
                    result.Success = result.FailedCount == 0;
                    PluginLog.Info("Task08CleanImpurity: " + result.Message);
                }
                EnsureSafeCurrentLayerAfterTask(database, cleanLayer, "0");
            }

            return result;
        }

        // V2 Source: src/impurity_cleanup_cad.py:669-676 (reason summary log)
        private static void LogReasonSummary(Dictionary<string, int> reasonCounts, int autoRevertedCount)
        {
            if (reasonCounts != null && reasonCounts.Count > 0)
            {
                List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>(reasonCounts);
                items.Sort(CompareReasonCountDesc);
                for (int i = 0; i < items.Count; i++)
                {
                    string label;
                    if (!ReasonLabelsCn.TryGetValue(items[i].Key, out label))
                    {
                        label = items[i].Key;
                    }
                    PluginLog.Info("  · " + label + "：" + items[i].Value.ToString(CultureInfo.InvariantCulture) + " 个");
                }
            }
            if (autoRevertedCount > 0)
            {
                PluginLog.Info("  [规划自检] 已自动保护放回 " +
                    autoRevertedCount.ToString(CultureInfo.InvariantCulture) +
                    " 个含样品/切割色的关键对象。");
            }
        }

        // V2 Source: src/impurity_cleanup_cad.py:669 (sort descending by count)
        private static int CompareReasonCountDesc(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
        {
            int cmp = b.Value.CompareTo(a.Value);
            if (cmp != 0)
            {
                return cmp;
            }
            return string.Compare(a.Key, b.Key, StringComparison.Ordinal);
        }

        // V2 Source: src/impurity_cleanup_core_classify.py:1060-1152 (invariant check guard)
        private static string CheckPostPlanInvariants(ImpurityCleanupPlan plan, List<string> pickedHandles)
        {
            if (plan == null)
            {
                return "plan is null";
            }
            Dictionary<string, bool> isoSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (plan.IsolateHandles != null)
            {
                for (int i = 0; i < plan.IsolateHandles.Count; i++)
                {
                    string h = ImpurityText.CleanHandle(plan.IsolateHandles[i]);
                    if (h.Length > 0)
                    {
                        isoSet[h] = true;
                    }
                }
            }
            if (pickedHandles != null)
            {
                for (int i = 0; i < pickedHandles.Count; i++)
                {
                    string h = ImpurityText.CleanHandle(pickedHandles[i]);
                    if (h.Length > 0 && isoSet.ContainsKey(h))
                    {
                        return "picked handle leaked into isolate set: " + h;
                    }
                }
            }
            return "";
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:15-22 (_normalize_clean_color)
        internal static int NormalizeCleanColor(int value)
        {
            if (value >= 1 && value <= 255)
            {
                return value;
            }
            return DefaultCleanColor;
        }

        // V2 Source: src/impurity_cleanup_cad.py:514-530 (JSON helper)
        internal static List<object> ToObjectList(List<string> values)
        {
            List<object> list = new List<object>();
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    list.Add(values[i] ?? "");
                }
            }
            return list;
        }
    }
}
