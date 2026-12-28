using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using PureCS.Contracts;
using PureCS.Core.Bh;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;
using PureCS.Tasks;

[assembly: ExtensionApplication(typeof(PureCS.App.Engine.PluginEntry))]
[assembly: CommandClass(typeof(PureCS.App.Engine.PluginCommands))]

namespace PureCS.App.Engine
{
    public sealed class PluginEntry : IExtensionApplication
    {
        private static readonly object _traceLock = new object();
        private static PluginLogTraceListener _traceListener;

        // V2 Source: src/autobh.py:553-586 (run_once)
        public void Initialize()
        {
            lock (_traceLock)
            {
                if (_traceListener == null)
                {
                    _traceListener = new PluginLogTraceListener();
                    System.Diagnostics.Trace.Listeners.Add(_traceListener);
                }
            }
            PluginLog.Info(
                "PureCS engine initialized " +
                "(BH/NS/QG/DQ/PB/BZ/QC/JT/JTH + PURECS_*_REQ available).");
        }

        // V2 Source: src/autobh.py:553-586 (run_once)
        public void Terminate()
        {
            PluginLog.Info("PureCS engine terminated.");
            PluginLogTraceListener listener = null;
            lock (_traceLock)
            {
                listener = _traceListener;
                _traceListener = null;
            }
            if (listener != null)
            {
                try
                {
                    System.Diagnostics.Trace.Listeners.Remove(listener);
                    listener.Dispose();
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn("PluginLogTraceListener teardown failed: " + ex.Message);
                }
            }
        }

        private sealed class PluginLogTraceListener : TraceListener
        {
            [ThreadStatic]
            private static bool _inWrite;
            [ThreadStatic]
            private static StringBuilder _pendingLine;

            public override void Write(string message)
            {
                if (_inWrite || string.IsNullOrEmpty(message)) return;
                if (_pendingLine == null) _pendingLine = new StringBuilder();
                _pendingLine.Append(message);
            }

            public override void WriteLine(string message)
            {
                if (_inWrite) return;
                string combined = message ?? "";
                if (_pendingLine != null && _pendingLine.Length > 0)
                {
                    _pendingLine.Append(combined);
                    combined = _pendingLine.ToString();
                    _pendingLine.Length = 0;
                }
                _inWrite = true;
                try
                {
                    if (combined.Length > 0) PluginLog.Warn(combined);
                }
                catch (System.Exception ex)
                {
                    // Guard against recursive log writes inside Trace listener; emit to stderr only.
                    Console.Error.WriteLine("PluginLogTraceListener write failed: " + ex.Message);
                }
                finally
                {
                    _inWrite = false;
                }
            }
        }
    }

    public static partial class PluginCommands
    {
        private const string BhStatusOk = "BH_STATUS=OK";
        private const string BhStatusFailed = "BH_STATUS=FAILED";
        private const string BhStatusError = "BH_STATUS=ERROR";
        private const string DqStatusOk = "DQ_STATUS=OK";
        private const string DqStatusFailed = "DQ_STATUS=FAILED";
        private const string DqStatusError = "DQ_STATUS=ERROR";
        private const string DqStatusCanceled = "DQ_STATUS=CANCELED";
        private const string PbStatusOk = "PB_STATUS=OK";
        private const string PbStatusFailed = "PB_STATUS=FAILED";
        private const string PbStatusError = "PB_STATUS=ERROR";
        private const string PbStatusCanceled = "PB_STATUS=CANCELED";

        private static string GetRequestPath(string fileName)
        {
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(
                Path.Combine(localAppData, "AutoCutCADPlugin"),
                fileName);
        }

        [CommandMethod("PURECS_BH_REQ")]
        // V2 Source: src/autobh.py:339-550 (run/report via request file)
        public static void RunBhFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_bh.json");
                if (!File.Exists(reqPath))
                {
                    string missingMsg =
                        "PURECS_BH_REQ: request file not found: " + reqPath;
                    PluginLog.Error(missingMsg);
                    PluginLog.Error(BhStatusError);
                    return;
                }
                Dictionary<string, object> req =
                    AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();

                BhRunOptions options = new BhRunOptions();
                int closedColor;
                if (TryGetInt(req, "closed_color", out closedColor))
                {
                    options.ClosedColor = closedColor;
                }
                else
                {
                    options.ClosedColor = Defaults.BH_DEFAULT_COLOR;
                }

                string cleanLayer = MiniJson.GetString(
                    req, "clean_layer", "").Trim();
                options.CleanLayer = cleanLayer.Length > 0
                    ? cleanLayer
                    : Defaults.CLEAN_DEFAULT_LAYER;

                options.TargetColors = ParseTargetColors(req);
                options.RegionHandles = ParseStringListOrNull(
                    req, "region_handles");

                PluginLog.Info(
                    "【闭合多段线】PURECS_BH_REQ 请求文件模式开始（colors=" +
                    options.TargetColors.Count.ToString(
                        CultureInfo.InvariantCulture) +
                    ", region=" +
                    (options.RegionHandles == null
                        ? "ALL"
                        : options.RegionHandles.Count.ToString(
                            CultureInfo.InvariantCulture)) +
                    "）。");

                BhRunResult result = Task01Bh.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteBhResultFile(resultPath, result, "");
                }
                PublishResult(result);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_BH_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteBhResultFile(resultPath, null, ex.Message);
                }
                PluginLog.Error(BhStatusError);
            }
        }

        [CommandMethod("DQ")]
        // V2 Source: src/autocut_align.py:283-889 (interactive DQ)
        public static void RunDqInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【水平对齐】DQ 交互模式开始。");
                DqApplyResult result = Task04Align.RunInteractive(
                    BuildDqInteractiveOptions());
                PublishDqResult(result);
                EmitInteractiveSummary(
                    "水平对齐",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("DQ failed", ex);
                PluginLog.Error(DqStatusError);
                PluginLog.CadMessage("【水平对齐】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_DQ_REQ")]
        // V2 Source: src/autocut_align.py:283-889 (request file DQ)
        public static void RunDqFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_dq.json");
                if (!File.Exists(reqPath))
                {
                    string missingMsg =
                        "PURECS_DQ_REQ: request file not found: " + reqPath;
                    PluginLog.Error(missingMsg);
                    PluginLog.Error(DqStatusError);
                    return;
                }
                Dictionary<string, object> req =
                    AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();

                DqRunOptions options = new DqRunOptions();
                options.Interactive = false;

                string cleanLayer = MiniJson.GetString(
                    req, "clean_layer", "").Trim();
                if (cleanLayer.Length > 0)
                {
                    options.CleanLayer = cleanLayer;
                }
                string alignLayer = MiniJson.GetString(
                    req, "align_layer", "").Trim();
                if (alignLayer.Length > 0)
                {
                    options.AlignLayer = alignLayer;
                }
                List<string> handles = ParseStringListOrNull(req, "handles");
                if (handles != null)
                {
                    options.Handles = handles;
                }
                List<string> excludedLayers = ParseStringListOrNull(
                    req, "excluded_layers");
                if (excludedLayers != null)
                {
                    options.ExcludedLayers = excludedLayers;
                }
                List<int> baselineColors = ParseIntList(
                    req, "baseline_colors");
                if (baselineColors != null)
                {
                    options.BaselineColors = baselineColors;
                }
                string labelHandle = MiniJson.GetString(
                    req, "label_handle", "").Trim();
                if (labelHandle.Length > 0)
                {
                    options.LabelHandle = labelHandle;
                }
                bool flagValue;
                if (TryGetBool(req, "check_only", out flagValue))
                {
                    options.CheckOnly = flagValue;
                }
                if (TryGetBool(req, "include_extended_curves", out flagValue))
                {
                    options.IncludeExtendedCurves = flagValue;
                }
                if (TryGetBool(req, "allow_label_heal", out flagValue))
                {
                    options.AllowLabelHeal = flagValue;
                }
                int maxRetries;
                if (TryGetInt(req, "max_overlap_retries", out maxRetries) &&
                    maxRetries >= 0)
                {
                    options.MaxOverlapRetries = maxRetries;
                }

                PluginLog.Info(
                    "【水平对齐】PURECS_DQ_REQ 请求文件模式开始（handles=" +
                    options.Handles.Count.ToString(
                        CultureInfo.InvariantCulture) +
                    ", check_only=" +
                    (options.CheckOnly ? "true" : "false") +
                    "）。");

                DqApplyResult result = Task04Align.Run(options);
                if (resultPath.Length > 0)
                {
                    WriteDqResultFile(resultPath, result, "");
                }
                PublishDqResult(result);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_DQ_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WriteDqResultFile(resultPath, null, ex.Message);
                }
                PluginLog.Error(DqStatusError);
            }
        }

        [CommandMethod("PB")]
        // V2 Source: src/autocut_layout_align.py:107-128 (interactive PB)
        public static void RunPbInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                PluginLog.Info("【排版对齐】PB 交互模式开始。");
                PbApplyResult result = Task05Layout.RunInteractive(
                    BuildPbInteractiveOptions());
                PublishPbResult(result);
                EmitInteractiveSummary(
                    "排版对齐",
                    result != null,
                    result != null && result.Success,
                    result != null && result.Canceled,
                    result != null ? result.Message : "");
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PB failed", ex);
                PluginLog.Error(PbStatusError);
                PluginLog.CadMessage("【排版对齐】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        [CommandMethod("PURECS_PB_REQ")]
        // V2 Source: src/autocut_layout_align.py:107-685 (request file PB)
        public static void RunPbFromRequestFile()
        {
            string resultPath = "";
            try
            {
                string reqPath = GetRequestPath("req_pb.json");
                if (!File.Exists(reqPath))
                {
                    PluginLog.Error("PURECS_PB_REQ: request file not found: " + reqPath);
                    PluginLog.Error(PbStatusError);
                    return;
                }
                Dictionary<string, object> req = AtomicJson.ReadJsonDict(reqPath);
                resultPath = MiniJson.GetString(req, "result_path", "").Trim();
                PbRunOptions options = ParsePbOptions(req);
                PluginLog.Info(
                    "【排版对齐】PURECS_PB_REQ 请求文件模式开始（handles=" +
                    options.Handles.Count.ToString(CultureInfo.InvariantCulture) +
                    ", board=" +
                    options.BoardW.ToString("0.###", CultureInfo.InvariantCulture) +
                    "x" +
                    options.BoardH.ToString("0.###", CultureInfo.InvariantCulture) +
                    "）。");
                PbApplyResult result = Task05Layout.Run(options);
                if (resultPath.Length > 0)
                {
                    WritePbResultFile(resultPath, result, "");
                }
                PublishPbResult(result);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_PB_REQ failed", ex);
                if (resultPath.Length > 0)
                {
                    WritePbResultFile(resultPath, null, ex.Message);
                }
                PluginLog.Error(PbStatusError);
            }
        }

        [CommandMethod("PURECS_BH")]
        // V2 Source: src/autobh.py:339-550 (run/report)
        public static void RunBhWholeDrawing()
        {
            try
            {
                PluginLog.Info(
                    "【闭合多段线】PURECS_BH 无交互全图模式开始。");
                BhRunResult result = Task01Bh.RunAll();
                PublishResult(result);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("PURECS_BH failed", ex);
                PluginLog.Error(BhStatusError);
            }
        }

        [CommandMethod("BH")]
        // V2 Source: src/autobh.py:553-586 (run_once)
        public static void RunBhInteractive()
        {
            PluginLog.ResetRunTimer();
            try
            {
                Document document =
                    Application.DocumentManager.MdiActiveDocument;
                if (document == null ||
                    document.Database == null ||
                    document.Editor == null)
                {
                    PluginLog.Error(
                        "BH: no active AutoCAD drawing.");
                    PluginLog.Error(BhStatusError);
                    return;
                }
                Database database = document.Database;
                Editor editor = document.Editor;
                BhRunOptions bhOptions = BuildBhInteractiveOptions();
                string cleanLayer = bhOptions.CleanLayer;
                SelectionFilter excludeFilter =
                    BuildExcludeLayerSelectionFilter(cleanLayer);

                CadSelectionGuard.ClearImpliedSelection(editor);
                PromptSelectionOptions step1Opts =
                    CadSelectionGuard.CreateSelectionOptions(
                        "\n【闭合多段线 第1步/共2步】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】进入框选区域: ",
                        "\n请选择要移除的基准图形: ");
                PromptSelectionResult colorPick = excludeFilter != null
                    ? editor.GetSelection(step1Opts, excludeFilter)
                    : editor.GetSelection(step1Opts);
                if (colorPick.Status != PromptStatus.OK ||
                    colorPick.Value == null)
                {
                    HandleCanceledPrompt(colorPick.Status);
                    PluginLog.CadMessage("【闭合多段线】已取消。");
                    return;
                }

                List<BhColorPair> pickedColors =
                    CollectReferenceColors(
                        database,
                        cleanLayer,
                        colorPick.Value.GetObjectIds());
                if (pickedColors.Count == 0)
                {
                    PluginLog.Info(
                        "  已取消或未点中有效基准图形。");
                    PluginLog.Info("BH_STATUS=CANCELED");
                    PluginLog.CadMessage("【闭合多段线】已取消。");
                    return;
                }

                CadSelectionGuard.ClearImpliedSelection(editor);
                PromptSelectionOptions step2Opts =
                    CadSelectionGuard.CreateSelectionOptions(
                        "\n【闭合多段线 第2步/共2步】请框选要闭合的图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                        "\n请从区域中移除图形: ");
                PromptSelectionResult regionPick = excludeFilter != null
                    ? editor.GetSelection(step2Opts, excludeFilter)
                    : editor.GetSelection(step2Opts);
                if (regionPick.Status == PromptStatus.Cancel)
                {
                    HandleCanceledPrompt(regionPick.Status);
                    PluginLog.CadMessage("【闭合多段线】已取消。");
                    return;
                }
                if (regionPick.Status != PromptStatus.OK ||
                    regionPick.Value == null)
                {
                    PluginLog.Info(
                        "  未框选到任何图形区域，本次未修改图纸。");
                    PluginLog.Info("BH_STATUS=CANCELED");
                    PluginLog.CadMessage("【闭合多段线】未框选到任何图形区域。");
                    return;
                }

                List<string> regionHandles = CollectRegionHandles(
                    database,
                    cleanLayer,
                    regionPick.Value.GetObjectIds());
                if (regionHandles.Count == 0)
                {
                    PluginLog.Info(
                        "  未框选到任何图形区域，本次未修改图纸。");
                    PluginLog.Info("BH_STATUS=CANCELED");
                    PluginLog.CadMessage("【闭合多段线】未框选到任何图形区域。");
                    return;
                }

                LogPickedColors(pickedColors, regionHandles.Count);
                PluginLog.CadRunning();

                bhOptions.TargetColors = pickedColors;
                bhOptions.RegionHandles = regionHandles;

                BhRunResult result = Task01Bh.Run(bhOptions);
                PublishResult(result);
                PluginLog.CadMessage(result != null && PluginLog.HasRunTimer ? PluginLog.AppendRunElapsed(FormatBhCadSummary(result)) : FormatBhCadSummary(result));
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception("BH failed", ex);
                PluginLog.Error(BhStatusError);
                PluginLog.CadMessage("【闭合多段线】执行异常，请查看日志文件。");
            }
            finally
            {
                PluginLog.StopRunTimer();
            }
        }

        // V2 Source: src/autobh_lisp.py:31-57 (BH_PICK_LSP)
        private static List<BhColorPair> CollectReferenceColors(
            Database database,
            string cleanLayer,
            ObjectId[] objectIds)
        {
            List<BhColorPair> picked = new List<BhColorPair>();
            if (objectIds == null || objectIds.Length == 0)
            {
                return picked;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    null);
                for (int index = 0;
                    index < objectIds.Length;
                    index++)
                {
                    ObjectId objectId = objectIds[index];
                    if (objectId.IsNull || objectId.IsErased)
                    {
                        continue;
                    }
                    Entity entity = transaction.GetObject(
                        objectId,
                        OpenMode.ForRead) as Entity;
                    if (entity == null ||
                        layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    int rawAci;
                    int rawTrueColor;
                    Task01Bh.GetRawColor(
                        entity,
                        out rawAci,
                        out rawTrueColor);
                    int effectiveAci;
                    int effectiveTrueColor;
                    Task01Bh.ResolveEffectiveColor(
                        layerFilter,
                        entity,
                        rawAci,
                        rawTrueColor,
                        out effectiveAci,
                        out effectiveTrueColor);
                    if (effectiveAci <= 0 &&
                        effectiveTrueColor <= 0)
                    {
                        continue;
                    }
                    string key =
                        effectiveAci.ToString(
                            CultureInfo.InvariantCulture) +
                        "|" +
                        Math.Max(0, effectiveTrueColor).ToString(
                            CultureInfo.InvariantCulture);
                    if (seen.ContainsKey(key))
                    {
                        continue;
                    }
                    seen[key] = true;
                    picked.Add(new BhColorPair(
                        effectiveAci,
                        Math.Max(0, effectiveTrueColor)));
                }
                transaction.Commit();
            }
            return picked;
        }

        // V2 Source: src/autobh.py:553-586 (run_once)
        private static void LogPickedColors(
            IList<BhColorPair> pickedColors,
            int regionCount)
        {
            List<string> descriptions = new List<string>();
            for (int index = 0;
                index < pickedColors.Count;
                index++)
            {
                BhColorPair item = pickedColors[index];
                if (item.TrueColor > 0)
                {
                    descriptions.Add(
                        "RGB #" +
                        item.TrueColor.ToString(
                            "X6",
                            CultureInfo.InvariantCulture) +
                        "(ACI " +
                        item.Aci.ToString(
                            CultureInfo.InvariantCulture) +
                        ")");
                }
                else
                {
                    descriptions.Add(
                        "颜色 " +
                        item.Aci.ToString(
                            CultureInfo.InvariantCulture));
                }
            }
            PluginLog.Info(
                "  已锁定基准显示颜色（共 " +
                pickedColors.Count.ToString(
                    CultureInfo.InvariantCulture) +
                " 种）：" +
                string.Join("、", descriptions.ToArray()) +
                "；框选区域共 " +
                regionCount.ToString(
                    CultureInfo.InvariantCulture) +
                " 个图元，开始合并同色未闭合多段线（模糊距离 8 mm）。");
        }

        // V2 Source: src/autobh.py:509-586 (report/run_once)
        private static void PublishResult(BhRunResult result)
        {
            if (result == null)
            {
                Task01Bh.Report(null);
                PluginLog.Error(BhStatusError);
                return;
            }
            Task01Bh.Report(result);
            PluginLog.Info(Task01Bh.ToResultLine(result));
            PluginLog.Info("BH_JSON=" + Task01Bh.ToJson(result));
            PluginLog.Info(
                result.Bad == 0 ? BhStatusOk : BhStatusFailed);
        }

        // V2 Source: src/autocut_align.py:283-889 (report DQ result)
        private static void PublishDqResult(DqApplyResult result)
        {
            if (result == null)
            {
                PluginLog.Error("【水平对齐】执行返回空结果。");
                PluginLog.Error(DqStatusError);
                return;
            }
            if (!string.IsNullOrEmpty(result.Message))
            {
                PluginLog.Info("  " + result.Message);
            }
            PluginLog.Info("DQ_JSON=" + result.ToJson());
            if (result.Canceled)
            {
                PluginLog.Info(DqStatusCanceled);
                return;
            }
            PluginLog.Info(result.Success ? DqStatusOk : DqStatusFailed);
        }

        // V2 Source: src/autocut_layout_align.py:450-520 (report PB result)
        private static void PublishPbResult(PbApplyResult result)
        {
            if (result == null)
            {
                PluginLog.Error("【排版对齐】执行返回空结果。");
                PluginLog.Error(PbStatusError);
                return;
            }
            if (!string.IsNullOrEmpty(result.Message))
            {
                PluginLog.Info("  " + result.Message);
            }
            PluginLog.Info("PB_JSON=" + result.ToJson());
            if (result.Canceled)
            {
                PluginLog.Info(PbStatusCanceled);
                return;
            }
            PluginLog.Info(result.Success ? PbStatusOk : PbStatusFailed);
        }

        private static void WritePbResultFile(
            string resultPath,
            PbApplyResult result,
            string errorMessage)
        {
            try
            {
                object payload;
                if (result != null)
                {
                    payload = result.ToDictionary();
                }
                else
                {
                    Dictionary<string, object> err = new Dictionary<string, object>();
                    err["success"] = false;
                    err["applied"] = false;
                    err["completed"] = false;
                    err["message"] = errorMessage ?? "Task05Layout returned null";
                    payload = err;
                }
                AtomicJson.WriteJsonAtomically(
                    resultPath, payload, "", 2, true, false, 3, 0.05);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "PURECS_PB_REQ: failed to write result_path " + resultPath, ex);
            }
        }

        private static PbRunOptions ParsePbOptions(Dictionary<string, object> req)
        {
            PbRunOptions options = new PbRunOptions();
            options.Interactive = false;
            if (req == null)
            {
                return options;
            }
            Dictionary<string, object> optDict = req.ContainsKey("options")
                ? MiniJson.AsDictionary(req["options"]) : null;
            List<string> handles = ParseStringListOrNull(req, "selected_handles");
            if (handles == null)
            {
                handles = ParseStringListOrNull(req, "handles");
            }
            if (handles == null && optDict != null)
            {
                handles = ParseStringListOrNull(optDict, "selected_handles");
                if (handles == null)
                {
                    handles = ParseStringListOrNull(optDict, "handles");
                }
            }
            if (handles != null)
            {
                options.Handles = handles;
            }
            List<string> textHandles = ParseStringListOrNull(req, "selected_text_handles");
            if (textHandles == null && optDict != null)
            {
                textHandles = ParseStringListOrNull(optDict, "selected_text_handles");
            }
            if (textHandles != null)
            {
                options.SelectedTextHandles = textHandles;
            }
            ApplyPbOptionSource(options, req);
            if (optDict != null)
            {
                ApplyPbOptionSource(options, optDict);
            }
            return options;
        }

        private static void ApplyPbOptionSource(
            PbRunOptions options,
            Dictionary<string, object> src)
        {
            if (src == null)
            {
                return;
            }
            string s;
            if (TryGetNonEmptyString(src, "clean_layer", out s)) options.CleanLayer = s;
            if (TryGetNonEmptyString(src, "align_layer", out s)) options.AlignLayer = s;
            if (TryGetNonEmptyString(src, "layout_layer", out s)) options.LayoutLayer = s;
            if (TryGetNonEmptyString(src, "frame_layer", out s)) options.FrameLayer = s;
            if (TryGetNonEmptyString(src, "pack_mode", out s)) options.PackMode = s;
            if (TryGetNonEmptyString(src, "customer", out s)) options.Customer = s;
            if (TryGetNonEmptyString(src, "material", out s)) options.Material = s;
            if (TryGetNonEmptyString(src, "quantity", out s)) options.Quantity = s;
            if (TryGetNonEmptyString(src, "glyph_font_name", out s)) options.GlyphFontName = s;
            double d;
            if (TryGetDouble(src, "board_w", out d)) options.BoardW = d;
            if (TryGetDouble(src, "board_h", out d)) options.BoardH = d;
            if (TryGetDouble(src, "left_margin", out d)) options.LeftMargin = d;
            if (TryGetDouble(src, "right_margin", out d)) options.RightMargin = d;
            if (TryGetDouble(src, "top_margin", out d)) options.TopMargin = d;
            if (TryGetDouble(src, "bottom_margin", out d)) options.BottomMargin = d;
            if (TryGetDouble(src, "piece_gap", out d)) options.PieceGap = d;
            if (TryGetDouble(src, "label_gap", out d)) options.LabelGap = d;
            if (TryGetDouble(src, "label_col_gap", out d)) options.LabelColGap = d;
            if (TryGetDouble(src, "label_row_gap", out d)) options.LabelRowGap = d;
            if (TryGetDouble(src, "board_gap", out d)) options.BoardGap = d;
            if (TryGetDouble(src, "board_offset_x", out d)) options.BoardOffsetX = d;
            List<string> list;
            if ((list = ParseStringListOrNull(src, "layout_pian_features")) != null)
                options.LayoutPianFeatures = list;
            if ((list = ParseStringListOrNull(src, "excluded_layers")) != null)
                options.ExcludedLayers = list;
            bool b;
            if (TryGetBool(src, "check_only", out b)) options.CheckOnly = b;
            if (TryGetBool(src, "include_extended_curves", out b)) options.IncludeExtendedCurves = b;
            if (TryGetBool(src, "use_vector_glyphs", out b)) options.UseVectorGlyphs = b;
            if (TryGetBool(src, "draw_inner_frame", out b)) options.DrawInnerFrame = b;
            if (TryGetBool(src, "isolate_oversized", out b)) options.IsolateOversized = b;
            if (TryGetBool(src, "mark_oversized_red", out b)) options.MarkOversizedRed = b;
            if (TryGetBool(src, "restrict_to_source_layers", out b)) options.RestrictToSourceLayers = b;
            if (TryGetBool(src, "auto_label_fallback", out b)) options.AutoLabelFallback = b;
            if (TryGetBool(src, "force_synthetic_labels", out b)) options.ForceSyntheticLabels = b;
            int iv;
            if (TryGetInt(src, "max_heal_rounds", out iv) && iv >= 0) options.MaxHealRounds = iv;
            if (TryGetInt(src, "glyph_curve_steps", out iv) && iv > 0) options.GlyphCurveSteps = iv;
            foreach (KeyValuePair<string, object> kv in src)
            {
                if (kv.Key != "options" && kv.Key != "result_path" &&
                    kv.Key != "selected_handles" && kv.Key != "handles" &&
                    kv.Key != "selected_text_handles")
                {
                    options.ExtraOptions[kv.Key] = kv.Value;
                }
            }
        }

        private static void WriteBhResultFile(
            string resultPath,
            BhRunResult result,
            string errorMessage)
        {
            try
            {
                object payload;
                if (result != null)
                {
                    payload = MiniJson.Parse(Task01Bh.ToJson(result));
                }
                else
                {
                    Dictionary<string, object> err =
                        new Dictionary<string, object>();
                    err["bad"] = 1L;
                    err["error"] = errorMessage ?? "Task01Bh returned null";
                    payload = err;
                }
                AtomicJson.WriteJsonAtomically(
                    resultPath, payload, "", 2, true, false, 3, 0.05);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "PURECS_BH_REQ: failed to write result_path " +
                    resultPath,
                    ex);
            }
        }

        private static void WriteDqResultFile(
            string resultPath,
            DqApplyResult result,
            string errorMessage)
        {
            try
            {
                object payload;
                if (result != null)
                {
                    payload = result.ToDictionary();
                }
                else
                {
                    Dictionary<string, object> err =
                        new Dictionary<string, object>();
                    err["success"] = false;
                    err["applied"] = false;
                    err["completed"] = false;
                    err["message"] = errorMessage ?? "Task04Align returned null";
                    payload = err;
                }
                AtomicJson.WriteJsonAtomically(
                    resultPath, payload, "", 2, true, false, 3, 0.05);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "PURECS_DQ_REQ: failed to write result_path " +
                    resultPath,
                    ex);
            }
        }

        private static List<BhColorPair> ParseTargetColors(
            Dictionary<string, object> req)
        {
            List<BhColorPair> result = new List<BhColorPair>();
            if (req == null || !req.ContainsKey("target_colors"))
            {
                return result;
            }
            List<object> rawList = MiniJson.AsList(req["target_colors"]);
            if (rawList == null)
            {
                return result;
            }
            for (int i = 0; i < rawList.Count; i++)
            {
                object entry = rawList[i];
                List<object> pair = MiniJson.AsList(entry);
                if (pair != null && pair.Count >= 1)
                {
                    int aci;
                    int tc = 0;
                    if (TryConvertInt(pair[0], out aci))
                    {
                        if (pair.Count >= 2)
                        {
                            int parsedTc;
                            if (TryConvertInt(pair[1], out parsedTc))
                            {
                                tc = parsedTc;
                            }
                        }
                        result.Add(new BhColorPair(aci, tc));
                    }
                    continue;
                }
                Dictionary<string, object> dict =
                    MiniJson.AsDictionary(entry);
                if (dict != null)
                {
                    int aci = 0;
                    int tc = 0;
                    if (!TryGetInt(dict, "aci", out aci))
                    {
                        TryGetInt(dict, "color", out aci);
                    }
                    if (!TryGetInt(dict, "tc", out tc))
                    {
                        TryGetInt(dict, "true_color", out tc);
                    }
                    if (aci > 0 || tc > 0)
                    {
                        result.Add(new BhColorPair(aci, tc));
                    }
                    continue;
                }
                int singleAci;
                if (TryConvertInt(entry, out singleAci))
                {
                    result.Add(new BhColorPair(singleAci, 0));
                }
            }
            return result;
        }

        private static List<string> ParseStringListOrNull(
            Dictionary<string, object> req,
            string key)
        {
            if (req == null || !req.ContainsKey(key) || req[key] == null)
            {
                return null;
            }
            List<object> raw = MiniJson.AsList(req[key]);
            if (raw == null)
            {
                return null;
            }
            List<string> result = new List<string>();
            for (int i = 0; i < raw.Count; i++)
            {
                object item = raw[i];
                if (item == null)
                {
                    continue;
                }
                string text = item.ToString().Trim();
                if (text.Length > 0)
                {
                    result.Add(text);
                }
            }
            return result;
        }

        private static List<int> ParseIntList(
            Dictionary<string, object> req,
            string key)
        {
            if (req == null || !req.ContainsKey(key) || req[key] == null)
            {
                return null;
            }
            List<object> raw = MiniJson.AsList(req[key]);
            if (raw == null)
            {
                return null;
            }
            List<int> result = new List<int>();
            for (int i = 0; i < raw.Count; i++)
            {
                int value;
                if (TryConvertInt(raw[i], out value))
                {
                    result.Add(value);
                }
            }
            return result;
        }

        private static bool TryGetNonEmptyString(
            Dictionary<string, object> req,
            string key,
            out string value)
        {
            value = "";
            if (req == null || !req.ContainsKey(key) || req[key] == null)
            {
                return false;
            }
            string s = req[key].ToString().Trim();
            if (s.Length == 0)
            {
                return false;
            }
            value = s;
            return true;
        }

        private static bool TryGetDouble(
            Dictionary<string, object> req,
            string key,
            out double value)
        {
            value = 0.0;
            if (req == null || !req.ContainsKey(key) || req[key] == null)
            {
                return false;
            }
            object raw = req[key];
            if (raw is bool)
            {
                return false;
            }
            if (raw is double)
            {
                double d = (double)raw;
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    return false;
                }
                value = d;
                return true;
            }
            if (raw is int)
            {
                value = (int)raw;
                return true;
            }
            if (raw is long)
            {
                value = (long)raw;
                return true;
            }
            return double.TryParse(
                raw.ToString().Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
        }

        private static bool TryGetInt(
            Dictionary<string, object> req,
            string key,
            out int value)
        {
            value = 0;
            if (req == null || !req.ContainsKey(key) || req[key] == null)
            {
                return false;
            }
            return TryConvertInt(req[key], out value);
        }

        private static bool TryConvertInt(object raw, out int value)
        {
            value = 0;
            if (raw == null || raw is bool)
            {
                return false;
            }
            if (raw is int)
            {
                value = (int)raw;
                return true;
            }
            if (raw is long)
            {
                long l = (long)raw;
                if (l < int.MinValue || l > int.MaxValue)
                {
                    return false;
                }
                value = (int)l;
                return true;
            }
            if (raw is double)
            {
                double d = (double)raw;
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    return false;
                }
                value = (int)d;
                return true;
            }
            return int.TryParse(
                raw.ToString().Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value);
        }

        private static bool TryGetBool(
            Dictionary<string, object> req,
            string key,
            out bool value)
        {
            value = false;
            if (req == null || !req.ContainsKey(key) || req[key] == null)
            {
                return false;
            }
            object raw = req[key];
            if (raw is bool)
            {
                value = (bool)raw;
                return true;
            }
            return bool.TryParse(raw.ToString().Trim(), out value);
        }
    }
}
