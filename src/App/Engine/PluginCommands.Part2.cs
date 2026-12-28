using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Autodesk.AutoCAD.Runtime;
using PureCS.Core.Bh;
using PureCS.Core.Dimension;
using PureCS.Core.Inset;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;
using PureCS.Tasks;

namespace PureCS.App.Engine
{
    public static partial class PluginCommands
    {
        private const string NsStatusOk = "NS_STATUS=OK";
        private const string NsStatusFailed = "NS_STATUS=FAILED";
        private const string NsStatusError = "NS_STATUS=ERROR";
        private const string NsStatusCanceled = "NS_STATUS=CANCELED";

        private const string QgStatusOk = "QG_STATUS=OK";
        private const string QgStatusFailed = "QG_STATUS=FAILED";
        private const string QgStatusError = "QG_STATUS=ERROR";
        private const string QgStatusCanceled = "QG_STATUS=CANCELED";

        private const string BzStatusOk = "BZ_STATUS=OK";
        private const string BzStatusFailed = "BZ_STATUS=FAILED";
        private const string BzStatusError = "BZ_STATUS=ERROR";
        private const string BzStatusCanceled = "BZ_STATUS=CANCELED";

        private const string QcStatusOk = "QC_STATUS=OK";
        private const string QcStatusFailed = "QC_STATUS=FAILED";
        private const string QcStatusError = "QC_STATUS=ERROR";
        private const string QcStatusCanceled = "QC_STATUS=CANCELED";

        private const string JtStatusOk = "JT_STATUS=OK";
        private const string JtStatusFailed = "JT_STATUS=FAILED";
        private const string JtStatusError = "JT_STATUS=ERROR";
        private const string JtStatusCanceled = "JT_STATUS=CANCELED";

        private const string JthStatusOk = "JTH_STATUS=OK";
        private const string JthStatusFailed = "JTH_STATUS=FAILED";
        private const string JthStatusError = "JTH_STATUS=ERROR";
        private const string JthStatusCanceled = "JTH_STATUS=CANCELED";

        [CommandMethod("NS")]
        public static void RunNsInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【图形内缩】NS 交互模式开始。");
                NsApplyResult result = Task02Inset.Run(
                    BuildNsInteractiveOptions());
                PublishTaskResult(
                    "图形内缩", "NS_JSON=",
                    NsStatusOk, NsStatusFailed, NsStatusError, NsStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
                EmitInteractiveSummary(
                    "图形内缩",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("NS failed", ex);
                PluginLog.Error(NsStatusError);
                PluginLog.CadMessage("【图形内缩】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_NS_REQ")]
        public static void RunNsFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_ns.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_NS_REQ: request file not found: " + reqPath);
                    PluginLog.Error(NsStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                Dictionary<string, object> src = UnwrapOptionsDict(req);

                NsRunOptions options = new NsRunOptions();
                options.Interactive = false;
                double d;
                if (TryGetDouble(src, "inset_mm", out d)) options.InsetMm = d;
                int iv;
                if (TryGetInt(src, "to_color", out iv)) options.ToColor = iv;
                string s;
                if (TryGetNonEmptyString(src, "match_mode", out s)) options.MatchMode = s;
                if (TryGetNonEmptyString(src, "scope", out s)) options.Scope = s;
                if (TryGetNonEmptyString(src, "inset_layer", out s)) options.InsetLayer = s;
                if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
                bool b;
                if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
                List<string> list;
                if ((list = ParseStringListOrNull(src, "region_handles")) != null)
                    options.RegionHandles = list;
                else if ((list = ParseStringListOrNull(req, "handles")) != null)
                    options.RegionHandles = list;
                if ((list = ParseStringListOrNull(src, "excluded_layers")) != null)
                    options.ExcludedLayers = list;
                options.TargetColors = ParseInsetColorTokens(src);

                PluginLog.Info(
                    "【图形内缩】PURECS_NS_REQ 请求文件模式开始（inset_mm=" +
                    options.InsetMm.ToString("0.###", CultureInfo.InvariantCulture) +
                    ", colors=" +
                    options.TargetColors.Count.ToString(CultureInfo.InvariantCulture) +
                    "）。");

                NsApplyResult result = Task02Inset.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(
                        resultPath,
                        result != null ? result.ToDictionary() : null,
                        "PURECS_NS_REQ",
                        "Task02Inset returned null");
                }
                PublishTaskResult(
                    "图形内缩", "NS_JSON=",
                    NsStatusOk, NsStatusFailed, NsStatusError, NsStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_NS_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(resultPath, null, "PURECS_NS_REQ", ex.Message);
                }
                PluginLog.Error(NsStatusError);
            }
        }

        [CommandMethod("QG")]
        public static void RunQgInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【手动切割】QG 交互模式开始。");
                QgApplyResult result = Task03Cut.Run(
                    BuildQgInteractiveOptions());
                PublishTaskResult(
                    "手动切割", "QG_JSON=",
                    QgStatusOk, QgStatusFailed, QgStatusError, QgStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
                EmitInteractiveSummary(
                    "手动切割",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("QG failed", ex);
                PluginLog.Error(QgStatusError);
                PluginLog.CadMessage("【手动切割】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_QG_REQ")]
        public static void RunQgFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_qg.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_QG_REQ: request file not found: " + reqPath);
                    PluginLog.Error(QgStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                Dictionary<string, object> src = UnwrapOptionsDict(req);

                QgRunOptions options = new QgRunOptions();
                options.Interactive = false;
                string s;
                if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
                if (TryGetNonEmptyString(src, "cut_layer", out s)) options.CutLayer = s;
                if (TryGetNonEmptyString(src, "reference_tie_handle", out s))
                    options.ReferenceTieHandle = s;
                double d;
                if (TryGetDouble(src, "over_mm", out d)) options.OverMm = d;
                if (TryGetDouble(src, "bbox_margin", out d)) options.BboxMargin = d;
                if (TryGetDouble(src, "area_tol_rel", out d)) options.AreaTolRel = d;
                if (TryGetDouble(src, "sum_tol_rel", out d)) options.SumTolRel = d;
                bool b;
                if (TryGetBool(src, "delete_source", out b)) options.DeleteSource = b;
                if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
                if (TryGetBool(src, "include_blocks", out b)) options.IncludeBlocks = b;
                if (TryGetBool(src, "has_tie_color", out b)) options.HasTieColor = b;
                int iv;
                if (TryGetInt(src, "blk_max", out iv) && iv > 0) options.BlkMax = iv;
                if (TryGetInt(src, "tie_color", out iv))
                {
                    options.TieColor = iv;
                    if (!src.ContainsKey("has_tie_color")) options.HasTieColor = true;
                }
                if (TryGetInt(src, "tie_true_color", out iv))
                {
                    options.TieTrueColor = iv;
                    if (!src.ContainsKey("has_tie_color")) options.HasTieColor = true;
                }
                List<string> list;
                if ((list = ParseStringListOrNull(src, "handles")) != null)
                    options.Handles = list;
                else if ((list = ParseStringListOrNull(req, "handles")) != null)
                    options.Handles = list;
                if ((list = ParseStringListOrNull(src, "excluded_layers")) != null)
                    options.ExcludedLayers = list;

                PluginLog.Info(
                    "【手动切割】PURECS_QG_REQ 请求文件模式开始（handles=" +
                    options.Handles.Count.ToString(CultureInfo.InvariantCulture) +
                    ", over_mm=" +
                    options.OverMm.ToString("0.###", CultureInfo.InvariantCulture) +
                    "）。");

                QgApplyResult result = Task03Cut.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(
                        resultPath,
                        result != null ? result.ToDictionary() : null,
                        "PURECS_QG_REQ",
                        "Task03Cut returned null");
                }
                PublishTaskResult(
                    "手动切割", "QG_JSON=",
                    QgStatusOk, QgStatusFailed, QgStatusError, QgStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_QG_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(resultPath, null, "PURECS_QG_REQ", ex.Message);
                }
                PluginLog.Error(QgStatusError);
            }
        }

        [CommandMethod("BZ")]
        public static void RunBzInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【标注尺寸】BZ 交互模式开始。");
                BzApplyResult result = Task06Dimension.RunInteractive(
                    BuildBzInteractiveOptions());
                PublishTaskResult(
                    "标注尺寸", "BZ_JSON=",
                    BzStatusOk, BzStatusFailed, BzStatusError, BzStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
                EmitInteractiveSummary(
                    "标注尺寸",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("BZ failed", ex);
                PluginLog.Error(BzStatusError);
                PluginLog.CadMessage("【标注尺寸】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_BZ_REQ")]
        public static void RunBzFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_bz.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_BZ_REQ: request file not found: " + reqPath);
                    PluginLog.Error(BzStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                Dictionary<string, object> src = UnwrapOptionsDict(req);

                BzRunOptions options = new BzRunOptions();
                options.Interactive = false;
                string s;
                if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
                if (TryGetNonEmptyString(src, "mode", out s)) options.Mode = s;
                if (TryGetNonEmptyString(src, "reference_cut_handle", out s))
                    options.ReferenceCutHandle = s;
                bool b;
                if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
                List<string> list;
                if ((list = ParseStringListOrNull(src, "handles")) != null)
                    options.Handles = list;
                else if ((list = ParseStringListOrNull(req, "handles")) != null)
                    options.Handles = list;
                if ((list = ParseStringListOrNull(src, "excluded_layers")) != null)
                    options.ExcludedLayers = list;
                List<int> intList = ParseIntList(src, "baseline_colors");
                if (intList != null) options.BaselineColors = intList;

                DimensionOptions dimOpts = new DimensionOptions();
                Dictionary<string, object> dimSrc = src.ContainsKey("dimension_options")
                    ? MiniJson.AsDictionary(src["dimension_options"])
                    : src;
                if (dimSrc != null)
                {
                    double d;
                    int iv;
                    if (TryGetDouble(dimSrc, "offset", out d)) dimOpts.Offset = d;
                    if (TryGetInt(dimSrc, "decimals", out iv)) dimOpts.Decimals = iv;
                    if (TryGetDouble(dimSrc, "row_tolerance", out d)) dimOpts.RowTolerance = d;
                    if (TryGetInt(dimSrc, "color", out iv)) dimOpts.Color = iv;
                    if (TryGetDouble(dimSrc, "text_height", out d)) dimOpts.TextHeight = d;
                    if (TryGetDouble(dimSrc, "arrow_size", out d)) dimOpts.ArrowSize = d;
                    if (TryGetDouble(dimSrc, "extension_offset", out d))
                        dimOpts.ExtensionOffset = d;
                    if (TryGetDouble(dimSrc, "extension_length", out d))
                        dimOpts.ExtensionLength = d;
                    if (TryGetDouble(dimSrc, "text_gap", out d)) dimOpts.TextGap = d;
                    if (TryGetNonEmptyString(dimSrc, "dimension_layer", out s))
                        dimOpts.DimensionLayer = s;
                }
                options.DimensionOptions = dimOpts;

                PluginLog.Info(
                    "【标注尺寸】PURECS_BZ_REQ 请求文件模式开始（handles=" +
                    options.Handles.Count.ToString(CultureInfo.InvariantCulture) +
                    ", mode=" + (options.Mode ?? "") +
                    "）。");

                BzApplyResult result = Task06Dimension.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(
                        resultPath,
                        result != null ? result.ToDictionary() : null,
                        "PURECS_BZ_REQ",
                        "Task06Dimension returned null");
                }
                PublishTaskResult(
                    "标注尺寸", "BZ_JSON=",
                    BzStatusOk, BzStatusFailed, BzStatusError, BzStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_BZ_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(resultPath, null, "PURECS_BZ_REQ", ex.Message);
                }
                PluginLog.Error(BzStatusError);
            }
        }

        [CommandMethod("QC")]
        public static void RunQcInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【删除重叠】QC 交互模式开始。");
                QcApplyResult result = Task07Dedup.Run(
                    BuildQcInteractiveOptions());
                PublishTaskResult(
                    "删除重叠", "QC_JSON=",
                    QcStatusOk, QcStatusFailed, QcStatusError, QcStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
                EmitInteractiveSummary(
                    "删除重叠",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("QC failed", ex);
                PluginLog.Error(QcStatusError);
                PluginLog.CadMessage("【删除重叠】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_QC_REQ")]
        public static void RunQcFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_qc.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_QC_REQ: request file not found: " + reqPath);
                    PluginLog.Error(QcStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                Dictionary<string, object> src = UnwrapOptionsDict(req);

                QcRunOptions options = new QcRunOptions();
                options.Interactive = false;
                string s;
                if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
                bool b;
                if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
                if (TryGetBool(src, "remove_subsumed", out b)) options.RemoveSubsumed = b;
                List<string> list;
                if ((list = ParseStringListOrNull(src, "handles")) != null)
                    options.Handles = list;
                else if ((list = ParseStringListOrNull(req, "handles")) != null)
                    options.Handles = list;
                if ((list = ParseStringListOrNull(src, "excluded_layers")) != null)
                    options.ExcludedLayers = list;

                PluginLog.Info(
                    "【删除重叠】PURECS_QC_REQ 请求文件模式开始（handles=" +
                    options.Handles.Count.ToString(CultureInfo.InvariantCulture) +
                    "）。");

                QcApplyResult result = Task07Dedup.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(
                        resultPath,
                        result != null ? result.ToDictionary() : null,
                        "PURECS_QC_REQ",
                        "Task07Dedup returned null");
                }
                PublishTaskResult(
                    "删除重叠", "QC_JSON=",
                    QcStatusOk, QcStatusFailed, QcStatusError, QcStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_QC_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(resultPath, null, "PURECS_QC_REQ", ex.Message);
                }
                PluginLog.Error(QcStatusError);
            }
        }

        [CommandMethod("JT")]
        public static void RunJtInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【净图隔离】JT 交互模式开始。");
                JtApplyResult result = Task08CleanImpurity.Run(
                    BuildJtInteractiveOptions());
                PublishTaskResult(
                    "净图隔离", "JT_JSON=",
                    JtStatusOk, JtStatusFailed, JtStatusError, JtStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
                EmitInteractiveSummary(
                    "净图隔离",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("JT failed", ex);
                PluginLog.Error(JtStatusError);
                PluginLog.CadMessage("【净图隔离】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_JT_REQ")]
        public static void RunJtFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_jt.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_JT_REQ: request file not found: " + reqPath);
                    PluginLog.Error(JtStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                Dictionary<string, object> src = UnwrapOptionsDict(req);

                JtRunOptions options = new JtRunOptions();
                options.Interactive = false;
                string s;
                if (TryGetNonEmptyString(src, "mode", out s)) options.Mode = s;
                if (TryGetNonEmptyString(src, "scope", out s)) options.Scope = s;
                if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
                if (TryGetNonEmptyString(src, "clean_output_layer", out s))
                    options.CleanOutputLayer = s;
                int iv;
                if (TryGetInt(src, "clean_color", out iv)) options.CleanColor = iv;
                bool b;
                if (TryGetBool(src, "use_clean_output_layer", out b))
                    options.UseCleanOutputLayer = b;
                if (TryGetBool(src, "manual_keep", out b)) options.ManualKeep = b;
                if (TryGetBool(src, "prompt_delete", out b)) options.PromptDelete = b;
                if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
                List<string> list;
                if ((list = ParseStringListOrNull(src, "sample_handles")) != null)
                    options.SampleHandles = list;
                if ((list = ParseStringListOrNull(src, "region_handles")) != null)
                    options.RegionHandles = list;
                if ((list = ParseStringListOrNull(src, "picked_handles")) != null)
                    options.PickedHandles = list;
                if ((list = ParseStringListOrNull(src, "protected_layers")) != null)
                    options.ProtectedLayers = list;
                if ((list = ParseStringListOrNull(src, "excluded_layers")) != null)
                    options.ExcludedLayers = list;

                PluginLog.Info(
                    "【净图隔离】PURECS_JT_REQ 请求文件模式开始（samples=" +
                    options.SampleHandles.Count.ToString(CultureInfo.InvariantCulture) +
                    ", region=" +
                    options.RegionHandles.Count.ToString(CultureInfo.InvariantCulture) +
                    "）。");

                JtApplyResult result = Task08CleanImpurity.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(
                        resultPath,
                        result != null ? result.ToDictionary() : null,
                        "PURECS_JT_REQ",
                        "Task08CleanImpurity returned null");
                }
                PublishTaskResult(
                    "净图隔离", "JT_JSON=",
                    JtStatusOk, JtStatusFailed, JtStatusError, JtStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_JT_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(resultPath, null, "PURECS_JT_REQ", ex.Message);
                }
                PluginLog.Error(JtStatusError);
            }
        }

        [CommandMethod("JTH")]
        public static void RunJthInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【净图恢复】JTH 交互模式开始。");
                JthRestoreResult result = Task08CleanImpurity.Restore(
                    BuildJthInteractiveOptions());
                PublishTaskResult(
                    "净图恢复", "JTH_JSON=",
                    JthStatusOk, JthStatusFailed, JthStatusError, JthStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
                EmitInteractiveSummary(
                    "净图恢复",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("JTH failed", ex);
                PluginLog.Error(JthStatusError);
                PluginLog.CadMessage("【净图恢复】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_JTH_REQ")]
        public static void RunJthFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_jth.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_JTH_REQ: request file not found: " + reqPath);
                    PluginLog.Error(JthStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                Dictionary<string, object> src = UnwrapOptionsDict(req);

                JthRunOptions options = new JthRunOptions();
                options.Interactive = false;
                string s;
                if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
                bool b;
                if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
                if (TryGetBool(src, "ensure_target_layer_visible", out b))
                    options.EnsureTargetLayerVisible = b;
                List<string> list;
                if ((list = ParseStringListOrNull(src, "handles")) != null)
                    options.Handles = list;
                else if ((list = ParseStringListOrNull(req, "handles")) != null)
                    options.Handles = list;

                PluginLog.Info(
                    "【净图恢复】PURECS_JTH_REQ 请求文件模式开始（handles=" +
                    options.Handles.Count.ToString(CultureInfo.InvariantCulture) +
                    "）。");

                JthRestoreResult result = Task08CleanImpurity.Restore(options);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(
                        resultPath,
                        result != null ? result.ToDictionary() : null,
                        "PURECS_JTH_REQ",
                        "Task08CleanImpurity.Restore returned null");
                }
                PublishTaskResult(
                    "净图恢复", "JTH_JSON=",
                    JthStatusOk, JthStatusFailed, JthStatusError, JthStatusCanceled,
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "",
                    result != null ? result.ToJson() : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_JTH_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteTaskResultFile(resultPath, null, "PURECS_JTH_REQ", ex.Message);
                }
                PluginLog.Error(JthStatusError);
            }
        }

        private static Dictionary<string, object> UnwrapOptionsDict(
            Dictionary<string, object> req)
        {
            if (req == null)
            {
                return new Dictionary<string, object>();
            }
            if (req.ContainsKey("options"))
            {
                Dictionary<string, object> inner = MiniJson.AsDictionary(req["options"]);
                if (inner != null)
                {
                    Dictionary<string, object> merged =
                        new Dictionary<string, object>(req);
                    foreach (KeyValuePair<string, object> kv in inner)
                    {
                        merged[kv.Key] = kv.Value;
                    }
                    return merged;
                }
            }
            return req;
        }

        private static List<InsetColorToken> ParseInsetColorTokens(
            Dictionary<string, object> req)
        {
            List<BhColorPair> pairs = ParseTargetColors(req);
            List<InsetColorToken> tokens = new List<InsetColorToken>();
            for (int i = 0; i < pairs.Count; i++)
            {
                tokens.Add(new InsetColorToken(pairs[i].Aci, pairs[i].TrueColor));
            }
            return tokens;
        }

        private static void PublishTaskResult(
            string title,
            string jsonPrefix,
            string okStatus,
            string failedStatus,
            string errorStatus,
            string canceledStatus,
            bool hasResult,
            bool success,
            bool canceled,
            string message,
            string json)
        {
            if (!hasResult)
            {
                PluginLog.Error("【" + title + "】执行返回空结果。");
                PluginLog.Error(errorStatus);
                return;
            }
            if (!string.IsNullOrEmpty(message))
            {
                PluginLog.Info("  " + message);
            }
            if (!string.IsNullOrEmpty(json))
            {
                PluginLog.Info(jsonPrefix + json);
            }
            if (canceled)
            {
                PluginLog.Info(canceledStatus);
                return;
            }
            PluginLog.Info(success ? okStatus : failedStatus);
        }

        private static string FormatBhCadSummary(BhRunResult result)
        {
            if (result == null)
            {
                return "【闭合多段线】执行未完成，请查看日志文件。";
            }
            if (result.Open > 0)
            {
                return "【闭合多段线】合并完成：共 " +
                    result.Total.ToString(CultureInfo.InvariantCulture) +
                    " 条，已闭合 " +
                    result.Closed.ToString(CultureInfo.InvariantCulture) +
                    " 条，本次合并 " +
                    result.Changed.ToString(CultureInfo.InvariantCulture) +
                    " 条（另有 " +
                    result.Open.ToString(CultureInfo.InvariantCulture) +
                    " 条保持未闭合）。";
            }
            return "【闭合多段线】合并完成：共 " +
                result.Total.ToString(CultureInfo.InvariantCulture) +
                " 条，本次合并闭合 " +
                result.Changed.ToString(CultureInfo.InvariantCulture) +
                " 条。";
        }

        private static void EmitInteractiveSummary(
            string title,
            bool hasResult,
            bool success,
            bool canceled,
            string message)
        {
            if (!hasResult)
            {
                PluginLog.CadMessage("【" + title + "】执行未完成，请查看日志文件。");
                return;
            }
            if (canceled)
            {
                PluginLog.CadMessage("【" + title + "】已取消，图纸未修改。");
                return;
            }
            string clean = (message ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            bool isCanceledMessage = clean.IndexOf("已取消", StringComparison.Ordinal) >= 0;
            string outText;
            if (clean.Length > 0)
            {
                outText = clean.StartsWith("【", StringComparison.Ordinal)
                    ? clean
                    : "【" + title + "】" + clean;
            }
            else
            {
                outText = "【" + title + "】" + (success ? "执行完成。" : "执行未全部成功，请查看日志文件。");
            }
            if (!isCanceledMessage && PluginLog.HasRunTimer)
            {
                outText = PluginLog.AppendRunElapsed(outText);
            }
            PluginLog.CadMessage(outText);
        }

        private static void WriteTaskResultFile(
            string resultPath,
            Dictionary<string, object> payload,
            string commandName,
            string errorMessage)
        {
            WriteTaskResultFilePayload(
                resultPath, payload, commandName, errorMessage, false);
        }

        private static void WriteTaskResultFilePayload(
            string resultPath,
            object payload,
            string commandName,
            string errorMessage,
            bool bhErrorFormat)
        {
            try
            {
                object data = payload;
                if (data == null)
                {
                    Dictionary<string, object> err =
                        new Dictionary<string, object>();
                    if (bhErrorFormat)
                    {
                        err["bad"] = 1L;
                        err["error"] = errorMessage ?? (commandName + " returned null");
                    }
                    else
                    {
                        err["success"] = false;
                        err["applied"] = false;
                        err["completed"] = false;
                        err["message"] = errorMessage ?? (commandName + " returned null");
                    }
                    data = err;
                }
                AtomicJson.WriteJsonAtomically(
                    resultPath, data, "", 2, true, false, 3, 0.05);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    commandName + ": failed to write result_path " + resultPath, ex);
            }
        }
    }
}
