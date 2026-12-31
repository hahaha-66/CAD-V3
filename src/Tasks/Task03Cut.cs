using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Common;
using PureCS.Core.Cut;
using PureCS.Infra.Cad;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    /// <summary>
    /// Task 03 (QG): manual-selection cut using PureCS.Core.Cut.
    /// Mirrors V2 src/autocut.py, src/autocut_sel.py, src/autocut_runner.py,
    /// src/autocut_planner.py and src/infra/cad/autocut_dump_io.py.
    /// Never saves the drawing automatically. Protects associative dimensions
    /// via native _.DIMDISASSOCIATE + DIMTMOVE=2 position restoration before
    /// deleting or modifying source contours.
    /// </summary>
    public static partial class Task03Cut
    {
        // V2 Source: src/autocut_ins.py:424-439 (run_cut_gui interactive entry)
        public static QgApplyResult RunInteractive()
        {
            QgRunOptions options = new QgRunOptions();
            options.Interactive = true;
            return Run(options);
        }

        // V2 Source: src/autocut_sel.py:318-715 (_run_cut + main)
        public static QgApplyResult Run(QgRunOptions options)
        {
            QgRunOptions opts = options ?? new QgRunOptions();
            QgApplyResult result = new QgApplyResult();
            result.CheckOnly = opts.CheckOnly;
            result.DeleteSource = opts.DeleteSource;
            result.OverMm = NormalizeOverMm(opts.OverMm);
            result.CutLayer = Defaults.NormalizeLayerName(
                opts.CutLayer,
                Defaults.CUT_DEFAULT_LAYER);
            string cleanLayer = Defaults.NormalizeLayerName(
                opts.CleanLayer,
                Defaults.CLEAN_DEFAULT_LAYER);

            if (Defaults.IsSameLayer(result.CutLayer, cleanLayer))
            {
                result.Message = "切割输出层不能与隔离层同名：" + result.CutLayer + "。";
                result.Problems.Add(result.Message);
                PluginLog.Error("Task03Cut: " + result.Message);
                return result;
            }

            Document document = Application.DocumentManager.MdiActiveDocument;
            if (document == null || document.Database == null || document.Editor == null)
            {
                result.Problems.Add("No active AutoCAD document.");
                result.Message = "未检测到活动 AutoCAD 图纸。";
                return result;
            }
            Database database = document.Database;
            Editor editor = document.Editor;

            List<string> selectedHandles;
            TieRefInfo tieRef;
            bool canceled;
            bool resolved;
            try
            {
                resolved = ResolveInputs(
                    editor,
                    database,
                    opts,
                    cleanLayer,
                    result.CutLayer,
                    result.Logs,
                    out selectedHandles,
                    out tieRef,
                    out canceled);
            }
            catch (System.Exception ex)
            {
                PluginLog.Error("Task03Cut selection failed: " + ex.Message);
                result.Success = false;
                result.Problems.Add(ex.Message);
                result.Message = "手动切割选图异常：" + ex.Message;
                return result;
            }
            if (!resolved)
            {
                result.Canceled = canceled;
                result.Success = canceled;
                result.Message = canceled
                    ? "本次切割已取消，图纸未修改。"
                    : "未能获取有效选图或参考切割线，图纸未修改。";
                if (!canceled && result.Problems.Count == 0)
                {
                    result.Problems.Add(result.Message);
                }
                return result;
            }

            result.SelectedCount = selectedHandles.Count;
            result.TieHandle = tieRef.Handle ?? "";
            result.TieColor = tieRef.EffColor;
            result.TieTrueColor = tieRef.TrueColor;

            using (DocumentLock docLock = document.LockDocument())
            using (SysVarGuard sysVars = new SysVarGuard())
            using (UndoGuard undo = UndoGuard.Begin())
            {
                try
                {
                    SysVarGuard.SetWorkingValue("CMDECHO", 0);
                    SysVarGuard.SetWorkingValue("OSMODE", 0);
                    SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                    SysVarGuard.SetWorkingValue("REGENMODE", 0);

                    List<string> roiHandles = new List<string>(selectedHandles);
                    if (!string.IsNullOrEmpty(tieRef.Handle))
                    {
                        roiHandles.Add(tieRef.Handle);
                    }
                    AddLog(result.Logs, "正在导出图形数据...");
                    CutDumpResult dump = DumpModelSpace(database, opts, roiHandles, result.Logs);
                    result.ScannedCount = dump.Entities.Count;
                    result.BlockUsed = dump.BlockUsed;
                    result.BlockTotal = dump.BlockTotal;
                    AddLog(result.Logs, "模型空间对象 " + dump.Entities.Count.ToString() + " 条");

                    // Validate selected target shapes
                    List<string> valid = new List<string>();
                    for (int i = 0; i < selectedHandles.Count; i++)
                    {
                        string h = selectedHandles[i];
                        CutDumpEntity e;
                        dump.ByHandle.TryGetValue(h, out e);
                        string why = ShapeProblem(e);
                        if (why != null)
                        {
                            result.Skipped.Add(new QgSkippedItem(h, why));
                            AddLog(result.Logs, "  跳过 " + h + "：" + why);
                        }
                        else
                        {
                            valid.Add(h);
                        }
                    }
                    result.ValidCount = valid.Count;
                    if (valid.Count == 0)
                    {
                        result.Message = "选中的图形都不能切割（需为闭合且有围合面积的多段线或圆）。";
                        result.Problems.Add(result.Message);
                        return result;
                    }

                    // Re-check reference cut line effective color against dumped entity
                    int tieCol = tieRef.EffColor;
                    int tieTc = tieRef.TrueColor > 0 ? tieRef.TrueColor : 0;
                    if (!string.IsNullOrEmpty(tieRef.Handle))
                    {
                        CutDumpEntity te;
                        if (!dump.ByHandle.TryGetValue(tieRef.Handle, out te) || te == null)
                        {
                            AddLog(
                                result.Logs,
                                "  参考线 " + tieRef.Handle + " 不在顶层导出列表中，按指定显示色 " +
                                new CutColorKey(tieCol, tieTc).Label() + " 匹配。");
                        }
                        else if (!IsTieCandidate(te))
                        {
                            result.Message = "参考线 " + tieRef.Handle + " 的几何不能当切割线（需为直线/弧/开放多段线）。";
                            result.Problems.Add(result.Message);
                            return result;
                        }
                        else if (te.Eff != tieCol || te.TrueColor != tieTc)
                        {
                            AddLog(
                                result.Logs,
                                "  参考线显示色复核：" + new CutColorKey(tieCol, tieTc).Label() +
                                " -> " + new CutColorKey(te.Eff, te.TrueColor).Label() + "，以导出为准。");
                            tieCol = te.Eff;
                            tieTc = te.TrueColor;
                        }
                    }
                    result.TieColor = tieCol;
                    result.TieTrueColor = tieTc;

                    List<CutColorKey> tieColorList = new List<CutColorKey>(1);
                    tieColorList.Add(new CutColorKey(tieCol, tieTc));
                    TiePickStats tieStat;
                    List<CutTie> ties = PickTies(dump.Entities, tieColorList, out tieStat);
                    result.TieCandidateCount = ties.Count;
                    LogTies(dump.Entities, ties, tieStat, tieColorList, dump, result.Logs);

                    // Build CutEntity map for Core.Cut planning
                    Dictionary<string, CutEntity> cutEnts =
                        new Dictionary<string, CutEntity>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < dump.Entities.Count; i++)
                    {
                        CutDumpEntity de = dump.Entities[i];
                        if (!string.IsNullOrEmpty(de.Handle))
                        {
                            cutEnts[de.Handle] = de.ToCutEntity();
                        }
                    }

                    // 6-round peeling + multi-ring planning loop
                    CutPlanConfig cfg = new CutPlanConfig(
                        opts.BboxMargin > 0.0 ? opts.BboxMargin : 30.0,
                        opts.AreaTolRel > 0.0 ? opts.AreaTolRel : 1e-7,
                        opts.SumTolRel > 0.0 ? opts.SumTolRel : 1e-7);
                    List<CutShapePlan> plans;
                    List<CutShapeGroup> shapes;
                    List<string> uncutContainers;
                    RunPeelingPlanner(
                        valid,
                        cutEnts,
                        dump.ByHandle,
                        ties,
                        tieCol,
                        cleanLayer,
                        result.CutLayer,
                        cfg,
                        result.OverMm,
                        result.Logs,
                        result.Skipped,
                        out plans,
                        out shapes,
                        out uncutContainers);

                    result.ShapeGroupCount = shapes.Count;
                    result.PlanCount = plans.Count;
                    result.UncutContainers.AddRange(uncutContainers);

                    if (plans.Count == 0)
                    {
                        result.Message = "未切割：选中对象 " + selectedHandles.Count.ToString() +
                            " 个，有效轮廓组 " + shapes.Count.ToString() + " 个；没有生成切割方案，原图未修改。";
                        result.Problems.Add(result.Message);
                        return result;
                    }

                    if (opts.CheckOnly)
                    {
                        result.Success = true;
                        result.Applied = false;
                        result.Message = "演练模式（CheckOnly）：已生成 " + plans.Count.ToString() + " 个切割方案，未修改图纸。";
                        return result;
                    }

                    // Redline: disassociate all visible associative dimensions BEFORE
                    // deleting or modifying any source contour, preserving DXF 11 text position.
                    if (opts.DeleteSource)
                    {
                        int dimLocked;
                        int dimDisassoc;
                        Bounds2D? scopeBounds =
                            (selectedHandles != null && selectedHandles.Count > 0)
                            ? DimAssocProtector.TryComputeHandlesBounds(database, selectedHandles)
                            : null;
                        DisassociateVisibleDimensions(
                            database,
                            cleanLayer,
                            scopeBounds,
                            out dimLocked,
                            out dimDisassoc);
                        result.DimLocked = dimLocked;
                        result.DimDisassoc = dimDisassoc;
                        if (dimDisassoc > 0)
                        {
                            AddLog(
                                result.Logs,
                                "  已对 " + dimDisassoc.ToString() + " 个可见关联标注执行防位移脱钩保护（DIMTMOVE=2）。");
                        }
                    }

                    // Execute cut plans in CAD database
                    AddLog(result.Logs, "切件输出图层：" + result.CutLayer + "（不存在时自动新建）");
                    ExecutePlans(
                        database,
                        plans,
                        dump.ByHandle,
                        result.CutLayer,
                        opts.DeleteSource,
                        cfg.AreaTolRel,
                        cfg.SumTolRel,
                        result.Logs,
                        result.Results);

                    // Final handle-level deletion audit when DeleteSource is enabled
                    bool auditOk = true;
                    if (opts.DeleteSource)
                    {
                        auditOk = AuditDeletedSources(database, result.Results, result.Logs);
                    }
                    result.DeleteAuditOk = auditOk;

                    int nok = 0;
                    int totalPieces = 0;
                    for (int i = 0; i < result.Results.Count; i++)
                    {
                        QgShapeResult sr = result.Results[i];
                        if (sr.Ok)
                        {
                            nok++;
                            totalPieces += sr.Pieces;
                        }
                    }
                    result.OkShapeCount = nok;
                    result.FailedShapeCount = plans.Count - nok;
                    result.TotalPieceCount = totalPieces;
                    result.Applied = totalPieces > 0 || nok > 0;
                    result.Success = (result.FailedShapeCount == 0) && auditOk;
                    result.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "切割完成：选中 {0} 个，有效组 {1} 个，生成方案 {2} 个，成功 {3} 个，失败 {4} 个，共切出 {5} 块。",
                        result.SelectedCount,
                        result.ShapeGroupCount,
                        result.PlanCount,
                        result.OkShapeCount,
                        result.FailedShapeCount,
                        result.TotalPieceCount);
                    if (!auditOk)
                    {
                        result.Message += " 原图删除复核未通过。";
                    }
                    AddLog(result.Logs, result.Message);
                    return result;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Error("Task03Cut failed: " + ex.Message);
                    result.Success = false;
                    result.Problems.Add(ex.Message);
                    result.Message = "手动切割执行异常：" + ex.Message;
                    return result;
                }
            }
        }

        // V2 Source: src/autocut_sel.py:422-515 (6-round peeling + ring/plain planning loop)
        private static void RunPeelingPlanner(
            List<string> valid,
            Dictionary<string, CutEntity> cutEnts,
            Dictionary<string, CutDumpEntity> dumpByHandle,
            List<CutTie> ties,
            int tieCol,
            string cleanLayer,
            string targetLayer,
            CutPlanConfig cfg,
            double overMm,
            List<string> logs,
            List<QgSkippedItem> skipped,
            out List<CutShapePlan> plans,
            out List<CutShapeGroup> shapes,
            out List<string> uncutContainers)
        {
            List<string> activeValid = new List<string>(valid);
            shapes = FacesAndPlanning.GroupShapes(
                activeValid,
                cutEnts,
                true,
                delegate(string msg) { AddLog(logs, msg); });

            AddLog(logs, "切割方案：");
            plans = new List<CutShapePlan>();
            Dictionary<string, bool> uncutSet = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, CutShapePlan> planCache = new Dictionary<string, CutShapePlan>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> errorCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            CutTieGrid tieGrid = OffsetAndPaths.BuildTieGrid(ties);
            List<OpenBBoxInfo> openBBoxes = null;

            for (int pass = 0; pass < 6; pass++)
            {
                plans = new List<CutShapePlan>();
                List<string> newlyPeeled = new List<string>();
                List<QgSkippedItem> passSkipped = new List<QgSkippedItem>();

                for (int si = 0; si < shapes.Count; si++)
                {
                    CutShapeGroup sh = shapes[si];
                    string h = sh.Outer;
                    string cacheKey = BuildShapeCacheKey(sh);
                    CutShapePlan pl = null;
                    try
                    {
                        string prevErr;
                        if (errorCache.TryGetValue(cacheKey, out prevErr))
                        {
                            throw new InvalidOperationException(prevErr);
                        }
                        if (planCache.TryGetValue(cacheKey, out pl))
                        {
                            // Cached hit (may be null)
                        }
                        else if (sh.Holes != null && sh.Holes.Count > 0)
                        {
                            CutRingPlanResult ringRes = null;
                            try
                            {
                                ringRes = FacesAndPlanning.PlanRing(
                                    sh,
                                    cutEnts,
                                    ties,
                                    true,
                                    tieGrid,
                                    cfg,
                                    delegate(string msg) { AddLog(logs, msg); },
                                    delegate() { return overMm; },
                                    null);
                            }
                            catch (InvalidOperationException ringEx)
                            {
                                if (ringEx.Message != null && ringEx.Message.IndexOf("没有被任何切割线穿过") >= 0)
                                {
                                    pl = PlanSingleShape(h, cutEnts, ties, tieGrid, cfg, overMm, logs);
                                }
                                else
                                {
                                    throw;
                                }
                            }
                            if (ringRes != null)
                            {
                                pl = ConvertRingPlan(ringRes);
                            }
                            else if (pl == null)
                            {
                                pl = PlanSingleShape(h, cutEnts, ties, tieGrid, cfg, overMm, logs);
                            }
                            planCache[cacheKey] = pl;
                            if (pl == null)
                            {
                                newlyPeeled.Add(h);
                                continue;
                            }
                        }
                        else
                        {
                            pl = PlanSingleShape(h, cutEnts, ties, tieGrid, cfg, overMm, logs);
                            planCache[cacheKey] = pl;
                        }
                    }
                    catch (System.Exception ex)
                    {
                        errorCache[cacheKey] = ex.Message;
                        PluginLog.Warn("Task03Cut: plan failed for " + h + ": " + ex.Message);
                        AddLog(logs, "  " + h + " 规划失败: " + ex.Message);
                        passSkipped.Add(new QgSkippedItem(h, ex.Message));
                        pl = null;
                    }

                    if (pl != null)
                    {
                        pl.Layer = targetLayer;
                        plans.Add(pl);
                        if (pl.Ring)
                        {
                            AddLog(
                                logs,
                                string.Format(
                                    CultureInfo.InvariantCulture,
                                    "  {0} 环形（内圈 {1}）净面积 {2:F3} -> {3} 块",
                                    h,
                                    string.Join("、", pl.Holes.ToArray()),
                                    pl.AOrig,
                                    pl.Pieces.Count));
                        }
                        else
                        {
                            AddLog(
                                logs,
                                string.Format(
                                    CultureInfo.InvariantCulture,
                                    "  {0} 面积 {1:F3} -> {2} 块",
                                    h,
                                    pl.AOrig,
                                    pl.Pieces.Count));
                        }
                    }
                    else
                    {
                        string reason = FindSkippedReason(passSkipped, h);
                        if (reason == null)
                        {
                            if (openBBoxes == null)
                            {
                                openBBoxes = BuildOpenBBoxList(dumpByHandle);
                            }
                            reason = FormatNoCutlineReason(h, dumpByHandle, tieCol, cleanLayer, openBBoxes);
                            passSkipped.Add(new QgSkippedItem(h, reason));
                        }
                        AddLog(logs, "  " + h + " 跳过：" + reason);
                    }
                }

                if (newlyPeeled.Count == 0)
                {
                    for (int pi = 0; pi < passSkipped.Count; pi++)
                    {
                        skipped.Add(passSkipped[pi]);
                    }
                    break;
                }

                for (int ni = 0; ni < newlyPeeled.Count; ni++)
                {
                    uncutSet[newlyPeeled[ni]] = true;
                }
                List<string> nextActive = new List<string>();
                for (int vi = 0; vi < activeValid.Count; vi++)
                {
                    if (!uncutSet.ContainsKey(activeValid[vi]))
                    {
                        nextActive.Add(activeValid[vi]);
                    }
                }
                activeValid = nextActive;
                if (activeValid.Count == 0)
                {
                    shapes = new List<CutShapeGroup>();
                    for (int pi = 0; pi < passSkipped.Count; pi++)
                    {
                        skipped.Add(passSkipped[pi]);
                    }
                    break;
                }
                AddLog(
                    logs,
                    "  外框 " + string.Join("、", newlyPeeled.ToArray()) +
                    " 无切割线，释放内部图形重新成组规划…");
                shapes = FacesAndPlanning.GroupShapes(
                    activeValid,
                    cutEnts,
                    true,
                    delegate(string msg) { AddLog(logs, msg); });
            }

            uncutContainers = new List<string>(uncutSet.Keys);
            uncutContainers.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < uncutContainers.Count; i++)
            {
                skipped.Add(new QgSkippedItem(uncutContainers[i], "无切割线的外框轮廓（已释放内部图形）"));
            }
        }

        // V2 Source: src/autocut_runner.py:390-510 (draw/verify/delete/rollback execution)
        private static void ExecutePlans(
            Database database,
            List<CutShapePlan> plans,
            Dictionary<string, CutDumpEntity> dumpByHandle,
            string targetLayer,
            bool deleteSource,
            double areaTolRel,
            double sumTolRel,
            List<string> logs,
            List<QgShapeResult> results)
        {
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                EnsureLayerWritable(tr, database, targetLayer);
                BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                for (int pi = 0; pi < plans.Count; pi++)
                {
                    CutShapePlan pl = plans[pi];
                    QgShapeResult sr = new QgShapeResult();
                    sr.Handle = pl.Handle;
                    sr.Ring = pl.Ring;
                    sr.OrigArea = pl.AOrig;
                    sr.OverMm = pl.OverMm;
                    sr.BadCorners = pl.Bad;
                    sr.Holes.AddRange(pl.Holes);

                    int pieceColor = 256;
                    Autodesk.AutoCAD.Colors.Color pieceTrueColor = null;
                    CutDumpEntity srcEnt;
                    if (dumpByHandle.TryGetValue(pl.Handle, out srcEnt) && srcEnt != null)
                    {
                        pieceColor = (srcEnt.Color == 0 || srcEnt.Color == 256) ? 256 : srcEnt.Color;
                    }
                    ObjectId srcObjId;
                    if (TryResolveObjectId(database, pl.Handle, out srcObjId))
                    {
                        Entity srcCadEnt = tr.GetObject(srcObjId, OpenMode.ForRead) as Entity;
                        if (srcCadEnt != null &&
                            srcCadEnt.Color != null &&
                            srcCadEnt.Color.ColorMethod == Autodesk.AutoCAD.Colors.ColorMethod.ByColor)
                        {
                            pieceTrueColor = srcCadEnt.Color;
                        }
                    }

                    double wantSum = 0.0;
                    double gotSum = 0.0;
                    List<ObjectId> madeIds = new List<ObjectId>();

                    for (int idx = 0; idx < pl.Pieces.Count; idx++)
                    {
                        CutPiece piece = pl.Pieces[idx];
                        double wantA = AcutGeometry.AreaExact(piece.Points, piece.Bulges);
                        wantSum += wantA;
                        if (piece.Points == null || piece.Points.Count < 2)
                        {
                            sr.Fail.Add(piece.Name);
                            continue;
                        }
                        try
                        {
                            Polyline poly = new Polyline(piece.Points.Count);
                            for (int vi = 0; vi < piece.Points.Count; vi++)
                            {
                                double bVal = (piece.Bulges != null && vi < piece.Bulges.Count)
                                    ? piece.Bulges[vi]
                                    : 0.0;
                                poly.AddVertexAt(vi, new Point2d(piece.Points[vi].X, piece.Points[vi].Y), bVal, 0.0, 0.0);
                            }
                            poly.Closed = true;
                            poly.Layer = targetLayer;
                            if (pieceTrueColor != null)
                            {
                                poly.Color = pieceTrueColor;
                            }
                            else
                            {
                                poly.ColorIndex = pieceColor;
                            }
                            ObjectId newId = ms.AppendEntity(poly);
                            tr.AddNewlyCreatedDBObject(poly, true);

                            double cadA = poly.Area;
                            double tol = Math.Max(1e-4, Math.Abs(wantA) * areaTolRel);
                            if (Math.Abs(cadA - wantA) <= tol)
                            {
                                string newHandle = SafeHandle(poly);
                                madeIds.Add(newId);
                                sr.PieceHandles.Add(newHandle);
                                sr.PieceRecords.Add(new QgPieceRecord(piece.Name, newHandle, wantA, cadA));
                                gotSum += cadA;
                            }
                            else
                            {
                                AddLog(
                                    logs,
                                    string.Format(
                                        CultureInfo.InvariantCulture,
                                        "    {0} 面积不符 期望 {1:F6} 得 {2:F6}",
                                        piece.Name,
                                        wantA,
                                        cadA));
                                poly.Erase(true);
                                sr.Fail.Add(piece.Name);
                            }
                        }
                        catch (System.Exception ex)
                        {
                            PluginLog.Warn("Task03Cut: draw piece failed on " + piece.Name + ": " + ex.Message);
                            sr.Fail.Add(piece.Name);
                        }
                    }

                    sr.ExpectedSum = wantSum;
                    sr.CadSum = gotSum;
                    sr.Diff = gotSum - wantSum;
                    bool good = (sr.Fail.Count == 0) &&
                        Math.Abs(sr.Diff) <= Math.Max(1e-3, Math.Abs(wantSum) * sumTolRel);

                    if (good)
                    {
                        if (deleteSource)
                        {
                            List<string> srcHandles = new List<string>(pl.Holes);
                            srcHandles.Add(pl.Handle);
                            List<ObjectId> erasedIds = new List<ObjectId>();
                            for (int si = 0; si < srcHandles.Count; si++)
                            {
                                string sh = srcHandles[si];
                                if (TryEraseByHandle(tr, database, sh, erasedIds))
                                {
                                    AddLog(logs, "  OK 已删除原对象 " + sh);
                                }
                                else
                                {
                                    sr.DeleteFailed.Add(sh);
                                    AddLog(logs, "  !! 删除原对象失败：" + sh);
                                    break;
                                }
                            }
                            if (sr.DeleteFailed.Count > 0)
                            {
                                for (int ei = erasedIds.Count - 1; ei >= 0; ei--)
                                {
                                    try
                                    {
                                        Entity re = tr.GetObject(erasedIds[ei], OpenMode.ForWrite, true) as Entity;
                                        if (re != null && re.IsErased)
                                        {
                                            re.Erase(false);
                                            sr.Restored.Add(SafeHandle(re));
                                        }
                                    }
                                    catch (System.Exception ex)
                                    {
                                        PluginLog.Warn("Task03Cut: restore source failed: " + ex.Message);
                                    }
                                }
                                if (sr.Restored.Count == erasedIds.Count)
                                {
                                    EraseMadePieces(tr, madeIds, sr.RollbackFailed);
                                    sr.Pieces = sr.RollbackFailed.Count;
                                }
                                else
                                {
                                    sr.Pieces = madeIds.Count;
                                }
                                sr.Ok = false;
                                sr.DeleteVerified = false;
                            }
                            else
                            {
                                sr.Ok = true;
                                sr.Pieces = madeIds.Count;
                                sr.DeleteVerified = true;
                            }
                        }
                        else
                        {
                            sr.Ok = true;
                            sr.Pieces = madeIds.Count;
                            sr.DeleteVerified = true;
                        }
                    }
                    else
                    {
                        EraseMadePieces(tr, madeIds, sr.RollbackFailed);
                        sr.Ok = false;
                        sr.Pieces = sr.RollbackFailed.Count;
                        sr.DeleteVerified = false;
                    }
                    results.Add(sr);
                }
                tr.Commit();
            }
        }

        // V2 Source: src/autocut_runner.py:440-496 (rollback helper)
        private static void EraseMadePieces(Transaction tr, List<ObjectId> madeIds, List<string> rollbackFailed)
        {
            for (int i = 0; i < madeIds.Count; i++)
            {
                try
                {
                    Entity ent = tr.GetObject(madeIds[i], OpenMode.ForWrite) as Entity;
                    if (ent != null && !ent.IsErased)
                    {
                        ent.Erase(true);
                    }
                }
                catch (System.Exception ex)
                {
                    PluginLog.Warn("Task03Cut: rollback piece failed: " + ex.Message);
                    rollbackFailed.Add(madeIds[i].ToString());
                }
            }
        }

        // V2 Source: src/autocut_runner.py:86-106 (erase_ent)
        private static bool TryEraseByHandle(
            Transaction tr,
            Database database,
            string handleHex,
            List<ObjectId> erasedIds)
        {
            ObjectId oid;
            if (!TryResolveObjectId(database, handleHex, out oid))
            {
                return false;
            }
            try
            {
                Entity ent = tr.GetObject(oid, OpenMode.ForWrite) as Entity;
                if (ent == null || ent.IsErased)
                {
                    return false;
                }
                ent.Erase(true);
                erasedIds.Add(oid);
                return true;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn("Task03Cut: erase " + handleHex + " failed: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autocut_sel.py:217-315 (_purge_cut_originals)
        private static bool AuditDeletedSources(
            Database database,
            List<QgShapeResult> results,
            List<string> logs)
        {
            List<string> expected = new List<string>();
            for (int i = 0; i < results.Count; i++)
            {
                QgShapeResult r = results[i];
                if (!r.Ok) continue;
                if (!string.IsNullOrEmpty(r.Handle)) expected.Add(r.Handle);
                for (int hi = 0; hi < r.Holes.Count; hi++)
                {
                    if (!string.IsNullOrEmpty(r.Holes[hi])) expected.Add(r.Holes[hi]);
                }
            }
            if (expected.Count == 0)
            {
                return true;
            }
            List<string> alive = new List<string>();
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < expected.Count; i++)
                {
                    ObjectId oid;
                    if (TryResolveObjectId(database, expected[i], out oid))
                    {
                        alive.Add(expected[i]);
                    }
                }
                tr.Commit();
            }
            if (alive.Count > 0)
            {
                AddLog(logs, "  !! 原图删除复核失败，仍存在：" + string.Join(", ", alive.ToArray()));
                return false;
            }
            AddLog(logs, "  原图删除复核：全部成功方案的 " + expected.Count.ToString() + " 个原图实体已删除。");
            return true;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:175-182 (handent resolution helper for AutoCAD 2007)
        private static bool TryResolveObjectId(Database database, string handleHex, out ObjectId oid)
        {
            oid = ObjectId.Null;
            if (database == null || string.IsNullOrEmpty(handleHex))
            {
                return false;
            }
            long hVal;
            if (!long.TryParse(handleHex.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hVal))
            {
                return false;
            }
            try
            {
                ObjectId found = database.GetObjectId(false, new Handle(hVal), 0);
                if (found.IsNull || found.IsErased)
                {
                    return false;
                }
                oid = found;
                return true;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn("Task03Cut: GetObjectId failed for handle " + handleHex + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/dimension_cad.py:155-167 (ensure layer visible & writable)
        private static void EnsureLayerWritable(Transaction tr, Database database, string layerName)
        {
            LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
            LayerTableRecord ltr;
            if (!lt.Has(layerName))
            {
                lt.UpgradeOpen();
                ltr = new LayerTableRecord();
                ltr.Name = layerName;
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
            else
            {
                ltr = (LayerTableRecord)tr.GetObject(lt[layerName], OpenMode.ForWrite);
            }
            ltr.IsOff = false;
            ltr.IsFrozen = false;
            ltr.IsLocked = false;
        }

        // V2 Source: src/autocut.py:372-382 (over_mm)
        private static double NormalizeOverMm(double raw)
        {
            if (double.IsNaN(raw) || double.IsInfinity(raw)) return 3.0;
            return raw;
        }

        // V2 Source: src/autocut_sel.py:424 (cache key builder)
        private static string BuildShapeCacheKey(CutShapeGroup sh)
        {
            if (sh.Holes == null || sh.Holes.Count == 0) return sh.Outer;
            return sh.Outer + "|" + string.Join(",", sh.Holes.ToArray());
        }

        // V2 Source: src/autocut_sel.py:446-455 (CutRingPlanResult -> CutShapePlan)
        private static CutShapePlan ConvertRingPlan(CutRingPlanResult r)
        {
            CutShapePlan p = new CutShapePlan();
            p.Handle = r.Handle;
            p.Holes.AddRange(r.Holes);
            p.Ring = true;
            p.Layer = r.Layer ?? "";
            p.AOrig = r.AOrig;
            p.AOuter = r.AOuter;
            p.AHole = r.AHole;
            p.ASum = r.ASum;
            p.OverMm = r.Over;
            p.Bad = r.Bad;
            p.Pieces.AddRange(r.Pieces);
            return p;
        }

        // V2 Source: src/autocut_sel.py:478-485 (find skipped reason helper)
        private static string FindSkippedReason(List<QgSkippedItem> items, string handle)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return items[i].Reason;
                }
            }
            return null;
        }

        // V2 Source: src/autocut_sel.py:486-496 (open bbox diagnostic list)
        private static List<OpenBBoxInfo> BuildOpenBBoxList(Dictionary<string, CutDumpEntity> dumpByHandle)
        {
            List<OpenBBoxInfo> list = new List<OpenBBoxInfo>();
            foreach (KeyValuePair<string, CutDumpEntity> kv in dumpByHandle)
            {
                CutDumpEntity e = kv.Value;
                if (e == null || e.Closed || e.Points == null || e.Points.Count == 0) continue;
                list.Add(new OpenBBoxInfo(e.Handle, AcutGeometry.PointsBbox(e.Points), e.Eff));
            }
            return list;
        }

        // V2 Source: src/autocut.py:296-306 (log collector helper)
        private static void AddLog(List<string> logs, string msg)
        {
            string line = msg ?? "";
            if (logs != null) logs.Add(line);
            PluginLog.Info(line);
        }
    }
}
