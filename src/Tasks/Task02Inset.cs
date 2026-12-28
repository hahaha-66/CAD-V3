using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Contracts;
using PureCS.Core.Inset;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;

namespace PureCS.Tasks
{
    public sealed class NsRunOptions
    {
        public double InsetMm;
        public int ToColor;
        public string MatchMode;
        public string Scope;
        public string InsetLayer;
        public string CleanLayer;
        public List<InsetColorToken> TargetColors;
        public List<string> RegionHandles;
        public List<string> ExcludedLayers;
        public bool Interactive;
        public bool CheckOnly;

        // V2 Source: src/autoinset.py:99-101 + 422-432 (defaults & one_round options)
        public NsRunOptions()
        {
            InsetMm = 3.0;
            ToColor = Defaults.INSET_DEFAULT_COLOR;
            MatchMode = "eff";
            Scope = InsetConstants.SCOPE_DEFAULT;
            InsetLayer = Defaults.INSET_DEFAULT_LAYER;
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            TargetColors = new List<InsetColorToken>();
            RegionHandles = null;
            ExcludedLayers = new List<string>();
            Interactive = false;
            CheckOnly = false;
        }
    }

    public sealed class NsApplyItemRecord
    {
        public string SourceHandle;
        public string Action;
        public List<string> CreatedHandles;
        public double BeforeArea;
        public double AfterArea;
        public int Level;
        public int Want;
        public bool Success;
        public bool UsedFallbackDirection;
        public bool UsedCurveFallback;
        public string Message;

        // V2 Source: src/autoinset.py:203-220 (ITEM| result record)
        public NsApplyItemRecord()
        {
            SourceHandle = "";
            Action = "";
            CreatedHandles = new List<string>();
            Message = "";
        }
    }

    public sealed class NsSkippedItem
    {
        public string Handle;
        public string Layer;
        public string Reason;

        // V2 Source: src/autoinset.py:121-183 (skips tuple)
        public NsSkippedItem()
        {
            Handle = "";
            Layer = "";
            Reason = "";
        }

        // V2 Source: src/autoinset.py:121-183 (skips tuple)
        public NsSkippedItem(string handle, string layer, string reason)
        {
            Handle = handle ?? "";
            Layer = layer ?? "";
            Reason = reason ?? "";
        }
    }

    public sealed class NsApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public double InsetMm;
        public int ToColor;
        public string MatchMode;
        public string Scope;
        public string InsetLayer;
        public string CleanLayer;
        public int ExportedCount;
        public int CandidateCount;
        public int SkippedInsetCount;
        public int SkippedCleanCount;
        public int PieceCount;
        public int MultiContourPieceCount;
        public int ActionCount;
        public int RadiusActionCount;
        public int OffsetActionCount;
        public int SkipCount;
        public int OkCount;
        public int BadCount;
        public bool VerifyHasCount;
        public int VerifyPassCount;
        public int VerifyCheckCount;
        public List<string> TargetColors;
        public List<NsApplyItemRecord> Items;
        public List<NsSkippedItem> Skipped;
        public List<string> VerifyProblems;
        public List<string> Problems;
        public string Message;

        // V2 Source: src/autoinset.py:647-650 (one_round result dict)
        public NsApplyResult()
        {
            MatchMode = "eff";
            Scope = InsetConstants.SCOPE_DEFAULT;
            InsetLayer = Defaults.INSET_DEFAULT_LAYER;
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            TargetColors = new List<string>();
            Items = new List<NsApplyItemRecord>();
            Skipped = new List<NsSkippedItem>();
            VerifyProblems = new List<string>();
            Problems = new List<string>();
            Message = "";
        }

        // V2 Source: src/autoinset.py:647-650 (serializable NS report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["inset_mm"] = InsetMm;
            root["to_color"] = ToColor;
            root["match_mode"] = MatchMode ?? "eff";
            root["scope"] = Scope ?? InsetConstants.SCOPE_DEFAULT;
            root["inset_layer"] = InsetLayer ?? Defaults.INSET_DEFAULT_LAYER;
            root["clean_layer"] = CleanLayer ?? Defaults.CLEAN_DEFAULT_LAYER;
            root["exported_count"] = ExportedCount;
            root["candidate_count"] = CandidateCount;
            root["skipped_inset_count"] = SkippedInsetCount;
            root["skipped_clean_count"] = SkippedCleanCount;
            root["piece_count"] = PieceCount;
            root["multi_contour_piece_count"] = MultiContourPieceCount;
            root["action_count"] = ActionCount;
            root["radius_action_count"] = RadiusActionCount;
            root["offset_action_count"] = OffsetActionCount;
            root["skip_count"] = SkipCount;
            root["ok_count"] = OkCount;
            root["bad_count"] = BadCount;
            root["verify_has_count"] = VerifyHasCount;
            root["verify_pass_count"] = VerifyPassCount;
            root["verify_check_count"] = VerifyCheckCount;
            root["target_colors"] = ToStringObjects(TargetColors);
            root["verify_problems"] = ToStringObjects(VerifyProblems);
            root["problems"] = ToStringObjects(Problems);
            root["message"] = Message ?? "";

            List<object> itemRows = new List<object>();
            for (int i = 0; i < Items.Count; i++)
            {
                NsApplyItemRecord it = Items[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["source_handle"] = it.SourceHandle ?? "";
                row["action"] = it.Action ?? "";
                row["created_handles"] = ToStringObjects(it.CreatedHandles);
                row["before_area"] = it.BeforeArea;
                row["after_area"] = it.AfterArea;
                row["level"] = it.Level;
                row["want"] = it.Want;
                row["success"] = it.Success;
                row["used_fallback_direction"] = it.UsedFallbackDirection;
                row["used_curve_fallback"] = it.UsedCurveFallback;
                row["message"] = it.Message ?? "";
                itemRows.Add(row);
            }
            root["items"] = itemRows;

            List<object> skippedRows = new List<object>();
            for (int i = 0; i < Skipped.Count; i++)
            {
                NsSkippedItem sk = Skipped[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["handle"] = sk.Handle ?? "";
                row["layer"] = sk.Layer ?? "";
                row["reason"] = sk.Reason ?? "";
                skippedRows.Add(row);
            }
            root["skipped"] = skippedRows;

            return root;
        }

        // V2 Source: src/autoinset.py:647-650 (serializable NS report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }

        // V2 Source: src/autoinset.py:647-650 (string list helper)
        private static List<object> ToStringObjects(List<string> values)
        {
            List<object> rows = new List<object>();
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    rows.Add(values[i] ?? "");
                }
            }
            return rows;
        }
    }

    internal sealed class NsBatchApplyOutcome
    {
        public int Ok;
        public int Bad;
        public string Message;
        public Dictionary<string, List<InsetCreatedItem>> ItemMap;
        public List<NsApplyItemRecord> Records;
        public List<string> Problems;

        // V2 Source: src/autoinset.py:224-229 (apply_actions return dict)
        public NsBatchApplyOutcome()
        {
            Message = "";
            ItemMap = new Dictionary<string, List<InsetCreatedItem>>(StringComparer.Ordinal);
            Records = new List<NsApplyItemRecord>();
            Problems = new List<string>();
        }
    }

    /// <summary>
    /// Task 02 (NS): graphic inset by color/region using PureCS.Core.Inset.
    /// Strict 1:1 port of V2 src/autoinset.py, src/autoinset_cad.py, and
    /// src/autoinset_lisp.py. Never auto-saves the drawing.
    /// </summary>
    public static partial class Task02Inset
    {
        // V2 Source: src/autoinset.py:422-650 (one_round default)
        public static NsApplyResult RunAll()
        {
            return Run(new NsRunOptions());
        }

        // V2 Source: src/autoinset.py:422-650 (one_round interactive)
        public static NsApplyResult RunInteractive()
        {
            NsRunOptions options = new NsRunOptions();
            options.Interactive = true;
            options.Scope = InsetConstants.SCOPE_SELECTED;
            return Run(options);
        }

        // V2 Source: src/autoinset.py:422-650 (one_round interactive with options)
        public static NsApplyResult RunInteractive(NsRunOptions options)
        {
            NsRunOptions opts = options ?? new NsRunOptions();
            opts.Interactive = true;
            opts.Scope = InsetConstants.SCOPE_SELECTED;
            return Run(opts);
        }

        // V2 Source: src/autoinset.py:422-650 (one_round)
        public static NsApplyResult Run(NsRunOptions options)
        {
            NsRunOptions opts = options ?? new NsRunOptions();
            double insetMm = opts.InsetMm;
            if (double.IsNaN(insetMm) || double.IsInfinity(insetMm) || insetMm <= 0.0)
            {
                insetMm = 3.0;
            }
            int toColor = opts.ToColor;
            if (toColor < 1 || toColor > 255)
            {
                toColor = Defaults.INSET_DEFAULT_COLOR;
            }
            string matchMode = string.Equals(opts.MatchMode, "raw", StringComparison.OrdinalIgnoreCase)
                ? "raw"
                : "eff";
            string insetLayer = Defaults.NormalizeLayerName(
                opts.InsetLayer, Defaults.INSET_DEFAULT_LAYER);
            string cleanLayer = opts.CleanLayer == null
                ? Defaults.CLEAN_DEFAULT_LAYER
                : opts.CleanLayer.Trim();

            bool hasForcedColors = opts.TargetColors != null && opts.TargetColors.Count > 0;
            bool hasRegionHandles = opts.RegionHandles != null;
            string effScope = ResolveEffectiveScope(opts, hasForcedColors, hasRegionHandles);

            NsApplyResult result = new NsApplyResult();
            result.InsetMm = insetMm;
            result.ToColor = toColor;
            result.MatchMode = matchMode;
            result.Scope = effScope;
            result.InsetLayer = insetLayer;
            result.CleanLayer = cleanLayer;
            result.CheckOnly = opts.CheckOnly;

            if (Defaults.IsSameLayer(insetLayer, cleanLayer))
            {
                result.Message = "内缩输出层不能与隔离层同名：" + insetLayer + "。";
                result.Problems.Add(result.Message);
                PluginLog.Error("Task02Inset: " + result.Message);
                return result;
            }

            Document document;
            try
            {
                document = Application.DocumentManager.MdiActiveDocument;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task02Inset: unable to acquire active document", ex);
                result.Message = "无法获取当前 AutoCAD 图纸：" + ex.Message;
                result.Problems.Add(result.Message);
                return result;
            }
            if (document == null || document.Database == null)
            {
                result.Message = "未检测到活动 AutoCAD 图纸。";
                result.Problems.Add(result.Message);
                PluginLog.Error("Task02Inset: " + result.Message);
                return result;
            }

            Database database = document.Database;
            List<InsetRefObject> refs = new List<InsetRefObject>();
            Dictionary<string, bool> scopeHandles = null;
            List<InsetColorToken> targets = new List<InsetColorToken>();

            if (opts.Interactive && !hasForcedColors)
            {
                bool canceled;
                string pickError;
                PickRefsAndScope(
                    document,
                    cleanLayer,
                    opts.ExcludedLayers,
                    effScope,
                    out refs,
                    out scopeHandles,
                    out canceled,
                    out pickError);
                if (canceled)
                {
                    result.Canceled = true;
                    result.Message = string.IsNullOrEmpty(pickError)
                        ? "本次内缩已取消，返回主界面。"
                        : pickError;
                    PluginLog.Info("【图形内缩】" + result.Message);
                    return result;
                }
                if (refs.Count == 0 || (effScope == InsetConstants.SCOPE_SELECTED && (scopeHandles == null || scopeHandles.Count == 0)))
                {
                    result.Canceled = true;
                    result.Message = "未点选基准图形或未框选处理范围，本次内缩已取消。";
                    PluginLog.Info("【图形内缩】" + result.Message);
                    return result;
                }
                targets = CollectRefColorTokens(refs, matchMode);
                LogPickedRefs(refs, scopeHandles, effScope);
            }
            else
            {
                if (hasForcedColors)
                {
                    targets = DedupeColorTokens(opts.TargetColors);
                }
                if (hasRegionHandles)
                {
                    scopeHandles = BuildHandleSet(opts.RegionHandles);
                }
            }

            List<string> pickedLayers = CollectPickedLayersUpper(refs);
            string exportCleanLayer = ShouldSkipCleanLayer(cleanLayer, pickedLayers) ? cleanLayer : "";
            List<string> exportHandles = (effScope == InsetConstants.SCOPE_SELECTED && scopeHandles != null)
                ? DictKeysToList(scopeHandles)
                : null;

            List<InsetObject> exportedObjs;
            try
            {
                exportedObjs = ExportInsetObjects(
                    database,
                    exportCleanLayer,
                    opts.ExcludedLayers,
                    exportHandles);
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task02Inset: export failed", ex);
                result.Message = "读不到图纸数据：" + ex.Message;
                result.Problems.Add(result.Message);
                return result;
            }
            result.ExportedCount = exportedObjs.Count;

            if (targets.Count == 0 && exportedObjs.Count > 0)
            {
                // Non-interactive callers without explicit target colors default to all exported colors.
                targets = CollectObjectColorTokens(exportedObjs, matchMode);
            }
            for (int i = 0; i < targets.Count; i++)
            {
                result.TargetColors.Add(InsetPlanner.ColorLabel(targets[i]));
            }

            if (targets.Count == 0)
            {
                result.Success = true;
                result.Message = "未找到可内缩的颜色与图形。";
                PluginLog.Info("【图形内缩】" + result.Message);
                return result;
            }

            InsetFilterResult filtered = InsetPlanner.FilterCandidateObjs(
                exportedObjs,
                targets,
                matchMode,
                refs,
                insetLayer,
                cleanLayer,
                effScope == InsetConstants.SCOPE_ALL_SAME_COLOR ? null : effScope,
                scopeHandles);
            result.CandidateCount = filtered.Keep.Count;
            result.SkippedInsetCount = filtered.SkippedInset;
            result.SkippedCleanCount = filtered.SkippedClean;

            LogFilterSummary(filtered, matchMode, effScope, insetLayer, cleanLayer);

            if (filtered.Keep.Count == 0)
            {
                result.Success = true;
                result.Message = "没有符合条件的同色圆 / 闭合多段线。";
                PluginLog.Info("【图形内缩】" + result.Message);
                return result;
            }

            List<List<InsetPieceItem>> pieces = InsetGeometry.BuildPieces(filtered.Keep);
            InsetPlanResult plan = InsetPlanner.Plan(pieces, filtered.Keep, insetMm, toColor);

            int multiCount = 0;
            for (int i = 0; i < plan.Rows.Count; i++)
            {
                if (plan.Rows[i].Count > 1)
                {
                    multiCount += 1;
                }
            }
            int rCount = 0;
            int oCount = 0;
            for (int i = 0; i < plan.Actions.Count; i++)
            {
                if (plan.Actions[i].Act == "R")
                {
                    rCount += 1;
                }
                else
                {
                    oCount += 1;
                }
            }

            result.PieceCount = plan.Rows.Count;
            result.MultiContourPieceCount = multiCount;
            result.ActionCount = plan.Actions.Count;
            result.RadiusActionCount = rCount;
            result.OffsetActionCount = oCount;
            result.SkipCount = plan.Skips.Count;
            for (int i = 0; i < plan.Skips.Count; i++)
            {
                InsetSkip sk = plan.Skips[i];
                result.Skipped.Add(new NsSkippedItem(sk.Obj.Handle, sk.Obj.Layer, sk.Reason));
            }

            LogPlanSummary(plan);

            if (plan.Actions.Count == 0)
            {
                result.Success = true;
                result.Message = "没有可以处理的对象（全部被跳过）。";
                PluginLog.Info("【图形内缩】" + result.Message);
                return result;
            }

            if (opts.CheckOnly)
            {
                result.Success = true;
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "演练模式：规划 {0} 个动作（改半径 {1}、偏移 {2}，跳过 {3}），图纸未做任何改动。",
                    plan.Actions.Count, rCount, oCount, plan.Skips.Count);
                PluginLog.Info("【图形内缩】" + result.Message);
                return result;
            }

            NsBatchApplyOutcome applyOutcome = null;
            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVarGuard = new SysVarGuard())
                {
                    try
                    {
                        SysVarGuard.SetWorkingValue("CMDECHO", 0);
                        SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                        SysVarGuard.SetWorkingValue("REGENMODE", 0);

                        applyOutcome = ApplyActions(
                            database,
                            plan.Actions,
                            toColor,
                            insetLayer);
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Exception("Task02Inset: apply phase failed", ex);
                        result.Message = "内缩执行异常：" + ex.Message;
                        result.Problems.Add(result.Message);
                        return result;
                    }
                }
            }

            result.Applied = true;
            result.OkCount = applyOutcome.Ok;
            result.BadCount = applyOutcome.Bad;
            result.Items = applyOutcome.Records;
            for (int i = 0; i < applyOutcome.Problems.Count; i++)
            {
                result.Problems.Add(applyOutcome.Problems[i]);
            }

            Dictionary<string, bool> actHands = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < plan.Actions.Count; i++)
            {
                actHands[plan.Actions[i].Handle] = true;
            }

            InsetVerifyResult verify = VerifyApplied(
                database,
                pieces,
                filtered.Keep,
                insetMm,
                actHands,
                applyOutcome,
                exportCleanLayer,
                opts.ExcludedLayers);

            result.VerifyHasCount = verify.HasCount;
            result.VerifyPassCount = verify.NPass;
            result.VerifyCheckCount = verify.NCheck;
            for (int i = 0; i < verify.Problems.Count; i++)
            {
                result.VerifyProblems.Add(verify.Problems[i]);
            }

            bool hasPartialIssue = (applyOutcome.Bad > 0 || (verify.HasCount && verify.NPass < verify.NCheck));
            bool allFailed = (applyOutcome.Ok == 0 && applyOutcome.Bad > 0);
            result.Success = !allFailed;
            if (allFailed)
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "内缩未成功：{0} 个图形（{1} 件），内缩 {2:F1} mm，成功 0、失败 {3}，跳过 {4}。",
                    plan.Actions.Count,
                    plan.Rows.Count,
                    insetMm,
                    applyOutcome.Bad,
                    plan.Skips.Count);
            }
            else if (hasPartialIssue)
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "内缩完成（局部细小图形受几何限制保留原样）：{0} 个图形（{1} 件），内缩 {2:F1} mm，成功 {3}、失败 {4}，跳过 {5}。",
                    plan.Actions.Count,
                    plan.Rows.Count,
                    insetMm,
                    applyOutcome.Ok,
                    applyOutcome.Bad,
                    plan.Skips.Count);
            }
            else
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "内缩完成：{0} 个图形（{1} 件），内缩 {2:F1} mm，成功 {3}、失败 {4}，跳过 {5}。",
                    plan.Actions.Count,
                    plan.Rows.Count,
                    insetMm,
                    applyOutcome.Ok,
                    applyOutcome.Bad,
                    plan.Skips.Count);
            }
            if (verify.HasCount)
            {
                result.Message += string.Format(
                    CultureInfo.InvariantCulture,
                    " 核对通过 {0}/{1} 件{2}",
                    verify.NPass,
                    verify.NCheck,
                    hasPartialIssue ? "，详见运行日志。" : "。");
            }
            else if (hasPartialIssue)
            {
                result.Message += " 详见运行日志。";
            }
            PluginLog.Info("【图形内缩】" + result.Message);
            for (int i = 0; i < verify.Problems.Count; i++)
            {
                PluginLog.Warn("【图形内缩】核对问题：" + verify.Problems[i]);
            }
            return result;
        }

        // V2 Source: src/autoinset.py:428-429 + src/autoinset_lisp.py:14-17 (scope resolution)
        private static string ResolveEffectiveScope(
            NsRunOptions opts,
            bool hasForcedColors,
            bool hasRegionHandles)
        {
            if (opts.Interactive)
            {
                return InsetPlanner.NormalizeScope(opts.Scope);
            }
            if (hasRegionHandles)
            {
                return InsetConstants.SCOPE_SELECTED;
            }
            if (string.Equals(opts.Scope, InsetConstants.SCOPE_ALL_SAME_COLOR, StringComparison.OrdinalIgnoreCase))
            {
                return InsetConstants.SCOPE_ALL_SAME_COLOR;
            }
            if (hasForcedColors)
            {
                return InsetConstants.SCOPE_ALL_SAME_COLOR;
            }
            if (opts.Scope == null)
            {
                return InsetConstants.SCOPE_ALL_SAME_COLOR;
            }
            return InsetPlanner.NormalizeScope(opts.Scope);
        }

        // V2 Source: src/autoinset.py:290-350 (verify with apply-items fast path and export fallback)
        private static InsetVerifyResult VerifyApplied(
            Database database,
            List<List<InsetPieceItem>> beforePieces,
            List<InsetObject> keepObjs,
            double insetMm,
            Dictionary<string, bool> actHands,
            NsBatchApplyOutcome applyOutcome,
            string exportCleanLayer,
            List<string> excludedLayers)
        {
            if (applyOutcome != null && applyOutcome.ItemMap != null)
            {
                return InsetPlanner.VerifyFromApplyItems(
                    beforePieces,
                    keepObjs,
                    actHands,
                    applyOutcome.ItemMap);
            }

            List<InsetObject> after;
            try
            {
                after = ExportInsetObjects(
                    database,
                    exportCleanLayer,
                    excludedLayers,
                    null);
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task02Inset: verify export failed", ex);
                after = null;
            }
            return InsetPlanner.VerifyFromExport(
                beforePieces,
                keepObjs,
                insetMm,
                actHands,
                after);
        }

        // V2 Source: src/autoinset.py:456-460 (collect reference color tokens)
        private static List<InsetColorToken> CollectRefColorTokens(List<InsetRefObject> refs, string key)
        {
            List<InsetColorToken> list = new List<InsetColorToken>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < refs.Count; i++)
            {
                InsetObject dummy = new InsetObject();
                dummy.RawColor = refs[i].RawColor;
                dummy.EffColor = refs[i].EffColor;
                dummy.TrueColor = refs[i].TrueColor;
                InsetColorToken tok = InsetPlanner.ColorToken(dummy, key);
                string ks = tok.ToKeyString();
                if (!seen.ContainsKey(ks))
                {
                    seen[ks] = true;
                    list.Add(tok);
                }
            }
            return list;
        }

        // V2 Source: src/autoinset.py:456-460 (dedupe forced target colors)
        private static List<InsetColorToken> DedupeColorTokens(List<InsetColorToken> rawTargets)
        {
            List<InsetColorToken> list = new List<InsetColorToken>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (rawTargets == null)
            {
                return list;
            }
            for (int i = 0; i < rawTargets.Count; i++)
            {
                InsetColorToken tok = new InsetColorToken(rawTargets[i].Color, rawTargets[i].TrueColor);
                string ks = tok.ToKeyString();
                if (!seen.ContainsKey(ks))
                {
                    seen[ks] = true;
                    list.Add(tok);
                }
            }
            return list;
        }

        // V2 Source: src/autoinset.py:456-460 (fallback target colors from exported objects)
        private static List<InsetColorToken> CollectObjectColorTokens(List<InsetObject> objs, string key)
        {
            List<InsetColorToken> list = new List<InsetColorToken>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < objs.Count; i++)
            {
                InsetColorToken tok = InsetPlanner.ColorToken(objs[i], key);
                string ks = tok.ToKeyString();
                if (!seen.ContainsKey(ks))
                {
                    seen[ks] = true;
                    list.Add(tok);
                }
            }
            return list;
        }

        // V2 Source: src/autoinset.py:482-484 (export_skip when user picked clean layer)
        private static List<string> CollectPickedLayersUpper(List<InsetRefObject> refs)
        {
            List<string> list = new List<string>();
            if (refs == null)
            {
                return list;
            }
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < refs.Count; i++)
            {
                string ly = (refs[i].Layer ?? "").Trim().ToUpperInvariant();
                if (ly.Length > 0 && !seen.ContainsKey(ly))
                {
                    seen[ly] = true;
                    list.Add(ly);
                }
            }
            return list;
        }

        // V2 Source: src/autoinset.py:482-484 (export_skip)
        private static bool ShouldSkipCleanLayer(string cleanLayer, List<string> pickedLayersUpper)
        {
            string clUp = (cleanLayer ?? "").Trim().ToUpperInvariant();
            if (clUp.Length == 0)
            {
                return false;
            }
            for (int i = 0; i < pickedLayersUpper.Count; i++)
            {
                if (pickedLayersUpper[i] == clUp)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/autoinset_cad.py:539-546 (normalize handle set)
        private static Dictionary<string, bool> BuildHandleSet(List<string> handles)
        {
            Dictionary<string, bool> set = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (handles == null)
            {
                return set;
            }
            for (int i = 0; i < handles.Count; i++)
            {
                string h = (handles[i] ?? "").Trim().ToUpperInvariant();
                if (h.Length > 0)
                {
                    set[h] = true;
                }
            }
            return set;
        }

        // V2 Source: src/autoinset.py:478-479 (dict keys to list)
        private static List<string> DictKeysToList(Dictionary<string, bool> map)
        {
            List<string> list = new List<string>(map.Count);
            foreach (string key in map.Keys)
            {
                list.Add(key);
            }
            return list;
        }

        // V2 Source: src/autoinset.py:461-470 (log picked refs)
        private static void LogPickedRefs(
            List<InsetRefObject> refs,
            Dictionary<string, bool> scopeHandles,
            string effScope)
        {
            PluginLog.Info(string.Format(
                CultureInfo.InvariantCulture,
                "【图形内缩】已点中 {0} 个基准图形。",
                refs.Count));
            if (effScope == InsetConstants.SCOPE_SELECTED && scopeHandles != null)
            {
                PluginLog.Info(string.Format(
                    CultureInfo.InvariantCulture,
                    "【图形内缩】已框选处理范围：包含 {0} 个图元。",
                    scopeHandles.Count));
            }
        }

        // V2 Source: src/autoinset.py:497-509 (log filter summary)
        private static void LogFilterSummary(
            InsetFilterResult filtered,
            string matchMode,
            string effScope,
            string insetLayer,
            string cleanLayer)
        {
            string scopeText = effScope == InsetConstants.SCOPE_SELECTED ? "框选范围内" : "全图";
            PluginLog.Info(string.Format(
                CultureInfo.InvariantCulture,
                "【图形内缩】{0}候选 {1} 个（匹配模式：{2}，跳过内缩层 {3} 个，跳过隔离层 {4} 个）。",
                scopeText,
                filtered.Keep.Count,
                matchMode,
                filtered.SkippedInset,
                filtered.SkippedClean));
            if (filtered.SkippedInset > 0)
            {
                PluginLog.Info(string.Format(
                    CultureInfo.InvariantCulture,
                    "【图形内缩】已跳过「{0}」层已有结果 {1} 个，防止重复内缩。",
                    insetLayer,
                    filtered.SkippedInset));
            }
            if (filtered.SkippedClean > 0)
            {
                PluginLog.Info(string.Format(
                    CultureInfo.InvariantCulture,
                    "【图形内缩】已跳过「{0}」杂质隔离层 {1} 个。",
                    cleanLayer,
                    filtered.SkippedClean));
            }
        }

        // V2 Source: src/autoinset.py:378-399 (summarize)
        private static void LogPlanSummary(InsetPlanResult plan)
        {
            PluginLog.Info(string.Format(
                CultureInfo.InvariantCulture,
                "【图形内缩】内缩方案：共 {0} 件，动作 {1} 个，跳过 {2} 个。",
                plan.Rows.Count,
                plan.Actions.Count,
                plan.Skips.Count));
            int limit = Math.Min(12, plan.Skips.Count);
            for (int i = 0; i < limit; i++)
            {
                InsetSkip sk = plan.Skips[i];
                PluginLog.Info(string.Format(
                    CultureInfo.InvariantCulture,
                    "  跳过 {0}（{1}）：{2}",
                    sk.Obj.Handle,
                    sk.Obj.Layer,
                    sk.Reason));
            }
            if (plan.Skips.Count > limit)
            {
                PluginLog.Info(string.Format(
                    CultureInfo.InvariantCulture,
                    "  …另外 {0} 个同类跳过。",
                    plan.Skips.Count - limit));
            }
        }
    }
}
