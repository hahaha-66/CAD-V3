using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Contracts;
using PureCS.Core.Bh;
using PureCS.Core.Common;
using PureCS.Infra.Cad;
using PureCS.Tasks.Common;
using PureCS.Infra.Storage;

namespace PureCS.Tasks
{
    public sealed class BhRunOptions
    {
        public int ClosedColor = 2;
        public List<BhColorPair> TargetColors;
        public bool HasTargetColor;
        public int TargetColor;
        public int TargetTc;
        public string CleanLayer;
        public List<string> ExcludedLayers;
        public List<string> RegionHandles;

        public BhRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            ExcludedLayers = new List<string>();
        }
    }

    public sealed class BhRunResult
    {
        public int Total;
        public int Closed;
        public int Open;
        public int Changed;
        public int Recolored;
        public int Converted;
        public int Bad;
        public int DimDisassoc;
        public int DimLocked;
        public int Isolated;
        public int SkipLock;
        public int JoinCandidates;
        public double TScan;
        public double TFilter;
        public double TApply;
        public double TTotal;
        public int FinalClosed;
        public int FinalOpen;
    }

    /// <summary>
    /// Task 01 (BH): close all eligible model-space polylines in one Undo group.
    /// Mirrors V2 src/autobh.py and src/autobh_lisp.py.
    /// </summary>
    public static partial class Task01Bh
    {
        public const int BH_DEFAULT_CLOSED_COLOR = 2;
        public const double AUTO_CLOSE_TOL = 8.0;

        // V2 Source: src/autobh.py:339-506 (run)
        public static BhRunResult RunAll()
        {
            return Run(new BhRunOptions());
        }

        // V2 Source: src/autobh.py:339-506 (run)
        public static BhRunResult Run(BhRunOptions options)
        {
            BhRunOptions opts = options ?? new BhRunOptions();
            Stopwatch totalWatch = Stopwatch.StartNew();
            Document document;
            try
            {
                document =
                    Application.DocumentManager.MdiActiveDocument;
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task01Bh: unable to acquire active document",
                    ex);
                return null;
            }
            if (document == null || document.Database == null)
            {
                PluginLog.Error(
                    "Task01Bh: no active AutoCAD drawing.");
                return null;
            }

            Database database = document.Database;
            int closedColor = opts.ClosedColor;
            if (closedColor < 0 || closedColor > 255)
            {
                closedColor = BH_DEFAULT_CLOSED_COLOR;
            }

            string cleanLayer = (opts.CleanLayer ?? "").Trim();
            if (cleanLayer.Length == 0)
            {
                cleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            }

            List<string> regionHandles = null;
            if (opts.RegionHandles != null)
            {
                regionHandles = new List<string>();
                Dictionary<string, bool> seenRegion =
                    new Dictionary<string, bool>(
                        StringComparer.OrdinalIgnoreCase);
                for (int index = 0;
                    index < opts.RegionHandles.Count;
                    index++)
                {
                    string raw = opts.RegionHandles[index];
                    string handle = (raw ?? "").Trim().ToUpperInvariant();
                    if (handle.Length > 0 &&
                        !seenRegion.ContainsKey(handle))
                    {
                        seenRegion[handle] = true;
                        regionHandles.Add(handle);
                    }
                }
                if (regionHandles.Count == 0)
                {
                    return EmptyResult(totalWatch);
                }
            }

            List<BhColorPair> targetColors =
                BuildTargetColors(opts);

            Stopwatch scanWatch = Stopwatch.StartNew();
            BhScanResult scan;
            try
            {
                scan = ScanModelSpace(
                    database,
                    cleanLayer,
                    opts.ExcludedLayers,
                    closedColor,
                    targetColors,
                    regionHandles);
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task01Bh: scan failed", ex);
                return null;
            }
            double tScan = scanWatch.Elapsed.TotalSeconds;

            Stopwatch filterWatch = Stopwatch.StartNew();
            BhFilterResult filterResult = BhFilter.FilterJoinCandidates(
                scan.OpenRows,
                BhFilter.JOIN_TOL,
                scan.Stat.SplineEndpoints);
            double tFilter = filterWatch.Elapsed.TotalSeconds;

            bool shouldApply =
                filterResult.SelfClose.Count > 0 ||
                filterResult.JoinHandles.Count > 0 ||
                scan.SplineHandles.Count > 0 ||
                (closedColor > 0 && scan.RecolorHandles.Count > 0);

            BhRunResult result = new BhRunResult();
            result.Isolated = filterResult.IsolatedCount;
            result.SkipLock = scan.Stat.SkipLock;
            result.JoinCandidates = filterResult.JoinHandles.Count;
            result.TScan = tScan;
            result.TFilter = tFilter;
            result.Bad = 0;

            if (!shouldApply)
            {
                result.Total = scan.Stat.Total;
                result.Closed = scan.Stat.Closed;
                result.Open = Math.Max(0, scan.Stat.Open);
                result.TApply = 0.0;
                result.TTotal = totalWatch.Elapsed.TotalSeconds;
                return result;
            }

            Stopwatch applyWatch = Stopwatch.StartNew();
            int changed = 0;
            int recolored = 0;
            int converted = 0;
            int dimDisassoc = 0;
            int dimLocked = 0;
            int finalClosed = 0;
            int finalOpen = 0;
            bool ucsChanged = false;

            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVarGuard = new SysVarGuard())
                {
                    try
                    {
                        SysVarGuard.SetWorkingValue("CMDECHO", 0);
                        SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                        SysVarGuard.SetWorkingValue("REGENMODE", 0);
                        SysVarGuard.SetWorkingValue("PEDITACCEPT", 1);

                        try
                        {
                            Bounds2D? scopeBounds =
                                (regionHandles != null && regionHandles.Count > 0)
                                ? DimAssocProtector.TryComputeHandlesBounds(database, regionHandles)
                                : null;
                            DisassociateVisibleDimensions(
                                document,
                                database,
                                cleanLayer,
                                scopeBounds,
                                out dimLocked,
                                out dimDisassoc);
                        }
                        catch (System.Exception ex)
                        {
                            PluginLog.Exception(
                                "Task01Bh: dissociate dimensions failed",
                                ex);
                        }

                        int worldUcs = SysVarGuard.GetInteger(
                            "WORLDUCS",
                            0);
                        if (worldUcs == 0)
                        {
                            int ucsResult = AcadNativeCmd.UcsWorld();
                            ucsChanged =
                                ucsResult == AcadNativeCmd.RTNORM;
                            if (!ucsChanged)
                            {
                                PluginLog.Warn(
                                    "Task01Bh: _.UCS _W did not complete.");
                            }
                        }

                        FlattenHandlesZ(
                            database,
                            filterResult.JoinHandles,
                            "join");
                        FlattenHandlesZ(
                            database,
                            filterResult.SelfClose,
                            "self-close");

                        List<string> convertedHandles =
                            new List<string>();
                        ConvertSplineHandles(
                            database,
                            scan.SplineHandles,
                            convertedHandles,
                            out converted);

                        List<string> watchHandles =
                            new List<string>();
                        Dictionary<string, bool> watchSeen =
                            new Dictionary<string, bool>(
                                StringComparer.OrdinalIgnoreCase);
                        for (int index = 0;
                            index < filterResult.JoinHandles.Count;
                            index++)
                        {
                            AddWatchHandle(
                                watchHandles,
                                watchSeen,
                                filterResult.JoinHandles[index]);
                        }
                        for (int index = 0;
                            index < convertedHandles.Count;
                            index++)
                        {
                            AddWatchHandle(
                                watchHandles,
                                watchSeen,
                                convertedHandles[index]);
                        }

                        Dictionary<string, bool> knownModelSpaceHandles =
                            SnapshotModelSpaceHandles(database);
                        List<string> keepWatch =
                            new List<string>(watchHandles);
                        for (int pass = 0;
                            pass < BhFilter.FuzzPasses.Length;
                            pass++)
                        {
                            keepWatch = RunPeditPass(
                                database,
                                cleanLayer,
                                keepWatch,
                                BhFilter.FuzzPasses[pass]);
                            AddNewModelSpaceHandles(
                                database,
                                knownModelSpaceHandles,
                                watchHandles,
                                watchSeen,
                                keepWatch);
                        }

                        CloseSelfHandles(
                            database,
                            filterResult.SelfClose,
                            closedColor,
                            ref changed,
                            ref finalClosed);

                        FinalizeWatchedPolylines(
                            database,
                            cleanLayer,
                            watchHandles,
                            closedColor,
                            ref changed,
                            ref finalClosed,
                            ref finalOpen);

                        recolored = RecolorOriginalClosed(
                            database,
                            scan.RecolorHandles,
                            closedColor);
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Exception(
                            "Task01Bh: apply phase failed", ex);
                    }
                    finally
                    {
                        if (ucsChanged)
                        {
                            int restoreResult =
                                AcadNativeCmd.UcsPrevious();
                            if (restoreResult !=
                                AcadNativeCmd.RTNORM)
                            {
                                PluginLog.Warn(
                                    "Task01Bh: _.UCS _P did not " +
                                    "restore the original UCS.");
                            }
                        }
                    }
                }
            }

            double tApply = applyWatch.Elapsed.TotalSeconds;
            int closedAfter = scan.Stat.Closed + finalClosed;
            int openAfter = filterResult.IsolatedCount + finalOpen;
            int totalAfter = closedAfter + openAfter;

            result.Total = totalAfter;
            result.Closed = closedAfter;
            result.Open = openAfter;
            result.Changed = changed;
            result.Recolored = recolored;
            result.Converted = converted;
            result.DimDisassoc = dimDisassoc;
            result.DimLocked = dimLocked;
            result.TApply = tApply;
            result.TTotal = totalWatch.Elapsed.TotalSeconds;
            result.FinalClosed = finalClosed;
            result.FinalOpen = finalOpen;
            return result;
        }

        // V2 Source: src/autobh.py:339-389 (run)
        private static BhRunResult EmptyResult(Stopwatch totalWatch)
        {
            BhRunResult result = new BhRunResult();
            result.TTotal = totalWatch.Elapsed.TotalSeconds;
            return result;
        }

        // V2 Source: src/autobh.py:274-307 (_build_target_color_lisp)
        private static List<BhColorPair> BuildTargetColors(
            BhRunOptions options)
        {
            if (options.TargetColors != null &&
                options.TargetColors.Count > 0)
            {
                return BhFilter.NormalizeTargetColors(
                    options.TargetColors);
            }
            if (options.HasTargetColor || options.TargetTc > 0)
            {
                List<BhColorPair> single = new List<BhColorPair>();
                single.Add(new BhColorPair(
                    options.TargetColor,
                    options.TargetTc));
                return BhFilter.NormalizeTargetColors(single);
            }
            return new List<BhColorPair>();
        }

        // V2 Source: src/autobh_lisp.py:92-224 (BH_SCAN_LSP)
        private static BhScanResult ScanModelSpace(
            Database database,
            string cleanLayer,
            List<string> excludedLayers,
            int closedColor,
            List<BhColorPair> targetColors,
            List<string> regionHandles)
        {
            BhScanResult result = new BhScanResult();
            Dictionary<string, bool> regionSet = null;
            if (regionHandles != null)
            {
                regionSet = new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
                for (int index = 0;
                    index < regionHandles.Count;
                    index++)
                {
                    regionSet[regionHandles[index]] = true;
                }
            }

            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    excludedLayers);
                BlockTableRecord modelSpace = OpenModelSpace(
                    transaction,
                    database,
                    OpenMode.ForRead);

                foreach (ObjectId objectId in modelSpace)
                {
                    if (objectId.IsErased)
                    {
                        continue;
                    }
                    Entity entity =
                        transaction.GetObject(
                            objectId,
                            OpenMode.ForRead) as Entity;
                    if (entity == null)
                    {
                        continue;
                    }

                    string handle = entity.Handle
                        .ToString()
                        .ToUpperInvariant();
                    if (regionSet != null &&
                        !regionSet.ContainsKey(handle))
                    {
                        continue;
                    }

                    string entityType = GetSupportedType(entity);
                    if (entityType == null)
                    {
                        continue;
                    }
                    if (layerFilter.IsEntityBlocked(entity))
                    {
                        result.Stat.SkipLock++;
                        continue;
                    }
                    if (entityType == "POLYLINE" &&
                        IsUnsupportedPolyline(entity))
                    {
                        continue;
                    }

                    int rawAci;
                    int rawTrueColor;
                    GetRawColor(
                        entity,
                        out rawAci,
                        out rawTrueColor);
                    int effectiveAci;
                    int effectiveTrueColor;
                    ResolveEffectiveColor(
                        layerFilter,
                        entity,
                        rawAci,
                        rawTrueColor,
                        out effectiveAci,
                        out effectiveTrueColor);

                    if (targetColors.Count > 0 &&
                        !BhFilter.MatchesTargetColor(
                            targetColors,
                            effectiveAci,
                            effectiveTrueColor))
                    {
                        continue;
                    }

                    if (entityType == "SPLINE" ||
                        entityType == "ELLIPSE")
                    {
                        result.Stat.Open++;
                        result.SplineHandles.Add(handle);
                        ScanSplineEndpoints(
                            result,
                            entity as Curve,
                            handle);
                        continue;
                    }

                    if (entityType == "LINE" ||
                        entityType == "ARC")
                    {
                        result.Stat.Open++;
                        AppendOpenCurveRow(
                            result,
                            entity as Curve,
                            handle,
                            entityType,
                            false);
                        continue;
                    }

                    result.Stat.Total++;
                    bool isClosed = IsClosedPolyline(entity);
                    if (isClosed)
                    {
                        result.Stat.Closed++;
                        if (closedColor > 0 &&
                            (rawAci != closedColor ||
                             effectiveTrueColor > 0))
                        {
                            result.RecolorHandles.Add(handle);
                        }
                    }
                    else
                    {
                        result.Stat.Open++;
                        AppendOpenCurveRow(
                            result,
                            entity as Curve,
                            handle,
                            entityType,
                            true);
                    }
                }
                transaction.Commit();
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:161-187 (BH_SCAN_LSP)
        private static string GetSupportedType(Entity entity)
        {
            if (entity is Polyline)
            {
                return "LWPOLYLINE";
            }
            if (entity is Polyline2d ||
                entity is Polyline3d ||
                entity is PolygonMesh ||
                entity is PolyFaceMesh)
            {
                return "POLYLINE";
            }
            if (entity is Spline)
            {
                return "SPLINE";
            }
            if (entity is Ellipse)
            {
                return "ELLIPSE";
            }
            if (entity is Line)
            {
                return "LINE";
            }
            if (entity is Arc)
            {
                return "ARC";
            }
            return null;
        }

        // V2 Source: src/autobh_lisp.py:192-193 (BH_SCAN_LSP)
        private static bool IsUnsupportedPolyline(Entity entity)
        {
            return entity is Polyline3d ||
                entity is PolygonMesh ||
                entity is PolyFaceMesh;
        }

        // V2 Source: src/autobh_lisp.py:145-155 (BH_SCAN_LSP)
        internal static void GetRawColor(
            Entity entity,
            out int rawAci,
            out int rawTrueColor)
        {
            rawAci = entity.ColorIndex;
            rawTrueColor = 0;
            try
            {
                Autodesk.AutoCAD.Colors.EntityColor color =
                    entity.EntityColor;
                if (color.IsByColor)
                {
                    rawTrueColor = color.TrueColor & 0xFFFFFF;
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read entity color on " +
                    SafeEntityHandle(entity) + ": " + ex.Message);
            }
        }

        // V2 Source: src/autobh_lisp.py:145-155 (BH_SCAN_LSP)
        internal static void ResolveEffectiveColor(
            LayerFilter layerFilter,
            Entity entity,
            int rawAci,
            int rawTrueColor,
            out int effectiveAci,
            out int effectiveTrueColor)
        {
            CadEntityUtils.ResolveEffectiveColor(
                layerFilter,
                entity,
                rawAci,
                rawTrueColor,
                out effectiveAci,
                out effectiveTrueColor);
        }

        // V2 Source: src/autobh_lisp.py:161-176 (BH_SCAN_LSP)
        private static void ScanSplineEndpoints(
            BhScanResult result,
            Curve curve,
            string handle)
        {
            if (curve == null)
            {
                return;
            }
            bool closed = false;
            try
            {
                closed = curve.Closed;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read spline closed flag " +
                    handle + ": " + ex.Message);
            }
            if (closed)
            {
                return;
            }
            BhPoint startPoint;
            BhPoint endPoint;
            if (TryGetEndpoints(
                curve,
                handle,
                out startPoint,
                out endPoint))
            {
                result.Stat.SplineEndpoints.Add(startPoint);
                result.Stat.SplineEndpoints.Add(endPoint);
            }
        }

        // V2 Source: src/autobh_lisp.py:177-214 (BH_SCAN_LSP)
        private static void AppendOpenCurveRow(
            BhScanResult result,
            Curve curve,
            string handle,
            string entityType,
            bool includeLength)
        {
            if (curve == null)
            {
                return;
            }
            BhPoint startPoint;
            BhPoint endPoint;
            if (!TryGetEndpoints(
                curve,
                handle,
                out startPoint,
                out endPoint))
            {
                return;
            }

            BhOpenRow row = new BhOpenRow();
            row.Handle = handle;
            row.EntityType = entityType;
            row.Start = startPoint;
            row.End = endPoint;
            if (includeLength)
            {
                row.HasLength = true;
                row.Length = GetCurveLength(curve, handle);
            }
            result.OpenRows.Add(row);
        }

        // V2 Source: src/autobh.py:509-550 (report)
        public static void Report(BhRunResult result)
        {
            if (result == null)
            {
                PluginLog.Info(
                    "【闭合多段线】执行未完成，请检查 CAD 状态。");
                return;
            }

            string line =
                "合并完成 —— 多段线总数 " +
                result.Total.ToString(CultureInfo.InvariantCulture) +
                " 条  |  已闭合 " +
                result.Closed.ToString(CultureInfo.InvariantCulture) +
                " 条  |  未闭合 " +
                result.Open.ToString(CultureInfo.InvariantCulture) +
                " 条  |  本次合并闭合 " +
                result.Changed.ToString(CultureInfo.InvariantCulture) +
                " 条";
            PluginLog.Info("");
            PluginLog.Info("  " + line);
            if (result.Converted > 0)
            {
                PluginLog.Info(
                    "  已将 " +
                    result.Converted.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条样条曲线/椭圆自动转为多段线以便后续内缩与切割。");
            }
            if (result.DimDisassoc > 0)
            {
                PluginLog.Info(
                    "  已对模型空间 " +
                    result.DimDisassoc.ToString(
                        CultureInfo.InvariantCulture) +
                    " 个可见关联标注自动解除关联，防止闭合过程标注错位乱飞（外观与数值保持不变）。");
            }
            if (result.DimLocked > 0)
            {
                PluginLog.Info(
                    "  提示：检测到 " +
                    result.DimLocked.ToString(
                        CultureInfo.InvariantCulture) +
                    " 个位于锁定/隐藏/隔离图层的关联标注，已按隔离规则跳过；如后续出现错位，请解锁后先执行 DIMDISASSOCIATE。");
            }
            if (result.Isolated > 0)
            {
                PluginLog.Info(
                    "  8 mm 邻域预筛选：跳过 " +
                    result.Isolated.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条孤立线段（仅送交 " +
                    result.JoinCandidates.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条可合并线段给 PEDIT）。");
            }
            if (result.SkipLock > 0)
            {
                PluginLog.Info(
                    "  已跳过关闭/锁定/冻结图层图元：" +
                    result.SkipLock.ToString(
                        CultureInfo.InvariantCulture) + " 条。");
            }
            if (result.Open > 0)
            {
                PluginLog.Info(
                    "  另有 " +
                    result.Open.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条仍为未闭合（两端距离超过 8 mm 模糊距离或无相邻可合并线段，已保留原状）。");
            }
            else if (result.Total == 0)
            {
                PluginLog.Info(
                    "  框选区域内没有同色多段线，未做修改。");
            }
            else
            {
                PluginLog.Info(
                    "  全部多段线现在都是闭合状态。");
            }
            if (result.Bad > 0)
            {
                PluginLog.Info(
                    "  另有 " +
                    result.Bad.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条修改失败（请检查对象状态或图层属性）。");
            }
            PluginLog.Info(
                "  分步耗时：扫描 " +
                result.TScan.ToString("0.00", CultureInfo.InvariantCulture) +
                "s | 邻域过滤 " +
                result.TFilter.ToString("0.000", CultureInfo.InvariantCulture) +
                "s | 合并改色 " +
                result.TApply.ToString("0.00", CultureInfo.InvariantCulture) +
                "s | 总耗时 " +
                result.TTotal.ToString("0.00", CultureInfo.InvariantCulture) +
                "s");
            if (result.Open > 0)
            {
                PluginLog.Info(
                    "【闭合多段线】合并完成：共 " +
                    result.Total.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条，已闭合 " +
                    result.Closed.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条，本次合并 " +
                    result.Changed.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条（另有 " +
                    result.Open.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条保持未闭合）。");
            }
            else
            {
                PluginLog.Info(
                    "【闭合多段线】合并完成：共 " +
                    result.Total.ToString(
                        CultureInfo.InvariantCulture) +
                    " 条，本次合并闭合 " +
                    result.Changed.ToString(
                        CultureInfo.InvariantCulture) + " 条。");
            }
        }

        // V2 Source: src/autobh_lisp.py:774-785 (BH_LSP)
        public static string ToResultLine(BhRunResult result)
        {
            if (result == null)
            {
                return "RESULT changed=0 recolored=0 converted=0 bad=0 " +
                    "dim_disassoc=0 dim_locked=0 final_cl=0 final_op=0";
            }
            return "RESULT changed=" +
                result.Changed.ToString(CultureInfo.InvariantCulture) +
                " recolored=" +
                result.Recolored.ToString(CultureInfo.InvariantCulture) +
                " converted=" +
                result.Converted.ToString(CultureInfo.InvariantCulture) +
                " bad=" +
                result.Bad.ToString(CultureInfo.InvariantCulture) +
                " dim_disassoc=" +
                result.DimDisassoc.ToString(CultureInfo.InvariantCulture) +
                " dim_locked=" +
                result.DimLocked.ToString(CultureInfo.InvariantCulture) +
                " final_cl=" +
                result.FinalClosed.ToString(CultureInfo.InvariantCulture) +
                " final_op=" +
                result.FinalOpen.ToString(CultureInfo.InvariantCulture);
        }

        // V2 Source: src/autobh.py:489-506 (run)
        public static string ToJson(BhRunResult result)
        {
            BhRunResult value = result ?? new BhRunResult();
            Dictionary<string, object> payload =
                new Dictionary<string, object>();
            payload["total"] = (long)value.Total;
            payload["closed"] = (long)value.Closed;
            payload["open"] = (long)value.Open;
            payload["changed"] = (long)value.Changed;
            payload["recolored"] = (long)value.Recolored;
            payload["converted"] = (long)value.Converted;
            payload["bad"] = (long)value.Bad;
            payload["dim_disassoc"] = (long)value.DimDisassoc;
            payload["dim_locked"] = (long)value.DimLocked;
            payload["isolated"] = (long)value.Isolated;
            payload["skip_lock"] = (long)value.SkipLock;
            payload["join_candidates"] = (long)value.JoinCandidates;
            payload["t_scan"] = value.TScan;
            payload["t_filter"] = value.TFilter;
            payload["t_apply"] = value.TApply;
            payload["t_total"] = value.TTotal;
            return MiniJson.Serialize(
                payload,
                false,
                true,
                2);
        }

        // V2 Source: src/autobh_lisp.py:131-135 (BH_SCAN_LSP)
        private static string SafeEntityHandle(Entity entity)
        {
            return CadEntityUtils.SafeHandle(entity, "Task01Bh");
        }
    }
}
