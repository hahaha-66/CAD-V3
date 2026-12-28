using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Overlap;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;

namespace PureCS.Tasks
{
    public sealed class QcRunOptions
    {
        public string CleanLayer;
        public List<string> Handles;
        public List<string> ExcludedLayers;
        public bool Interactive;
        public bool CheckOnly;
        public bool RemoveSubsumed;
        public bool OverlapConfirm;

        // V2 Source: src/overlap_cleanup_cad.py:332-365 (run_once options, remove_subsumed=True)
        public QcRunOptions()
        {
            CleanLayer = Defaults.CLEAN_DEFAULT_LAYER;
            Handles = new List<string>();
            ExcludedLayers = new List<string>();
            Interactive = false;
            CheckOnly = false;
            RemoveSubsumed = true;
            OverlapConfirm = true;
        }
    }

    public sealed class QcGroupResult
    {
        public string Type;
        public string Layer;
        public int Color;
        public int TrueColor;
        public string Keep;
        public List<string> Delete;
        public int Count;
        public bool Subsumed;
        public string Reason;

        // V2 Source: src/overlap_cleanup_core.py:1040-1085 (plan item dict)
        public QcGroupResult()
        {
            Type = "";
            Layer = "";
            Keep = "";
            Delete = new List<string>();
            Reason = "";
        }
    }

    public sealed class QcSkippedItem
    {
        public string Handle;
        public string Reason;

        // V2 Source: src/overlap_cleanup_core.py:983-990 (skipped item dict)
        public QcSkippedItem()
        {
            Handle = "";
            Reason = "";
        }

        // V2 Source: src/overlap_cleanup_core.py:983-990 (skipped item dict)
        public QcSkippedItem(string handle, string reason)
        {
            Handle = handle ?? "";
            Reason = reason ?? "";
        }
    }

    public sealed class QcApplyResult
    {
        public bool Success;
        public bool Applied;
        public bool CheckOnly;
        public bool Canceled;
        public bool RemoveSubsumed;
        public int ScannedCount;
        public int GroupCount;
        public int SubsumedCount;
        public int ExpectedDeleteCount;
        public int ActualDeleteCount;
        public List<string> DeletedHandles;
        public List<string> FailedHandles;
        public List<QcGroupResult> Groups;
        public List<QcSkippedItem> Skipped;
        public List<string> Problems;
        public string Message;

        // V2 Source: src/overlap_cleanup_cad.py:169-175 + 369-396 (apply result)
        public QcApplyResult()
        {
            DeletedHandles = new List<string>();
            FailedHandles = new List<string>();
            Groups = new List<QcGroupResult>();
            Skipped = new List<QcSkippedItem>();
            Problems = new List<string>();
            Message = "";
        }

        // V2 Source: src/overlap_cleanup_cad.py:169-175 (serializable QC report)
        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["success"] = Success;
            root["applied"] = Applied;
            root["check_only"] = CheckOnly;
            root["canceled"] = Canceled;
            root["remove_subsumed"] = RemoveSubsumed;
            root["scanned_count"] = ScannedCount;
            root["group_count"] = GroupCount;
            root["subsumed_count"] = SubsumedCount;
            root["expected_delete_count"] = ExpectedDeleteCount;
            root["actual_delete_count"] = ActualDeleteCount;
            root["deleted_handles"] = ToStringObjects(DeletedHandles);
            root["failed_handles"] = ToStringObjects(FailedHandles);
            root["problems"] = ToStringObjects(Problems);
            root["message"] = Message ?? "";

            List<object> groupRows = new List<object>();
            for (int i = 0; i < Groups.Count; i++)
            {
                QcGroupResult g = Groups[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["type"] = g.Type ?? "";
                row["layer"] = g.Layer ?? "";
                row["color"] = g.Color;
                row["true_color"] = g.TrueColor;
                row["keep"] = g.Keep ?? "";
                row["delete"] = ToStringObjects(g.Delete);
                row["count"] = g.Count;
                row["subsumed"] = g.Subsumed;
                row["reason"] = g.Reason ?? "";
                groupRows.Add(row);
            }
            root["groups"] = groupRows;

            List<object> skippedRows = new List<object>();
            for (int i = 0; i < Skipped.Count; i++)
            {
                QcSkippedItem s = Skipped[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["handle"] = s.Handle ?? "";
                row["reason"] = s.Reason ?? "";
                skippedRows.Add(row);
            }
            root["skipped"] = skippedRows;

            return root;
        }

        // V2 Source: src/overlap_cleanup_cad.py:169-175 (serializable QC report)
        public string ToJson()
        {
            return MiniJson.Serialize(ToDictionary(), false, true, -1);
        }

        // V2 Source: src/overlap_cleanup_cad.py:169-175 (string list helper)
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

    /// <summary>
    /// Task 07 (QC): duplicate-geometry cleanup using PureCS.Core.Overlap.OverlapCore.
    /// Mirrors V2 src/overlap_cleanup_cad.py. Never saves the drawing automatically.
    /// </summary>
    public static class Task07Dedup
    {
        // V2 Source: src/overlap_cleanup_cad.py:332-407 (run_once non-interactive)
        public static QcApplyResult RunAll()
        {
            return Run(new QcRunOptions());
        }

        // V2 Source: src/overlap_cleanup_cad.py:332-407 (run_once interactive)
        public static QcApplyResult RunInteractive()
        {
            QcRunOptions options = new QcRunOptions();
            options.Interactive = true;
            return Run(options);
        }

        // V2 Source: src/overlap_cleanup_cad.py:332-407 (run_once)
        public static QcApplyResult Run(QcRunOptions options)
        {
            QcRunOptions opts = options ?? new QcRunOptions();
            string cleanLayer = Defaults.NormalizeLayerName(
                opts.CleanLayer, Defaults.CLEAN_DEFAULT_LAYER);

            QcApplyResult result = new QcApplyResult();
            result.CheckOnly = opts.CheckOnly;
            result.RemoveSubsumed = opts.RemoveSubsumed;

            Document document;
            try
            {
                document = Application.DocumentManager.MdiActiveDocument;
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task07Dedup: unable to acquire active document", ex);
                result.Message = "无法获取当前 AutoCAD 图纸：" + ex.Message;
                return result;
            }
            if (document == null || document.Database == null)
            {
                result.Message = "未检测到活动 AutoCAD 图纸。";
                PluginLog.Error("Task07Dedup: " + result.Message);
                return result;
            }

            Database database = document.Database;
            List<string> targetHandles = CleanHandles(opts.Handles);
            bool hasHandleFilter = targetHandles.Count > 0;

            if (opts.Interactive)
            {
                bool canceled;
                string pickError;
                List<string> picked = SelectRegionHandles(
                    document, cleanLayer, opts.ExcludedLayers, out canceled, out pickError);
                if (canceled)
                {
                    result.Success = true;
                    result.Canceled = true;
                    result.Message = "【删除重叠线/图形】已取消，图纸未修改。";
                    PluginLog.Info("Task07Dedup: " + result.Message);
                    return result;
                }
                if (pickError.Length > 0)
                {
                    result.Message = pickError;
                    PluginLog.Error("Task07Dedup: " + pickError);
                    return result;
                }
                if (picked.Count == 0)
                {
                    result.Success = true;
                    result.Message = "【删除重叠线/图形】未框选到任何图形区域，图纸未修改。";
                    PluginLog.Info("Task07Dedup: " + result.Message);
                    return result;
                }
                PluginLog.CadRunning();
                targetHandles = picked;
                hasHandleFilter = true;
            }

            List<OverlapEntity> entities;
            try
            {
                entities = CollectEntities(
                    database, cleanLayer, opts.ExcludedLayers,
                    hasHandleFilter ? targetHandles : null);
            }
            catch (Exception ex)
            {
                PluginLog.Exception("Task07Dedup: entity scan failed", ex);
                result.Message = "扫描区域图元失败：" + ex.Message;
                return result;
            }

            OverlapPlan plan = OverlapCore.BuildPlan(
                entities, cleanLayer, opts.RemoveSubsumed, null);
            List<string> problems = OverlapCore.ValidatePlan(plan);

            PopulateResultFromPlan(result, plan);
            if (problems != null && problems.Count > 0)
            {
                result.Problems.AddRange(problems);
                result.Success = false;
                result.Message = "【删除重叠线/图形】清理前校验未通过：" + problems[0];
                PluginLog.Error("Task07Dedup: " + result.Message);
                return result;
            }

            if (plan.DeleteHandles == null || plan.DeleteHandles.Count == 0)
            {
                result.Success = true;
                result.Applied = false;
                result.Message = "【删除重叠线/图形】运行完成：未发现重叠线或图形。";
                PluginLog.Info("Task07Dedup: " + result.Message);
                return result;
            }

            if (opts.CheckOnly)
            {
                result.Success = true;
                result.Applied = false;
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "【删除重叠线/图形】只读演练完成：发现 {0} 组重叠，预计清理 {1} 个对象。",
                    result.GroupCount, result.ExpectedDeleteCount);
                PluginLog.Info("Task07Dedup: " + result.Message);
                return result;
            }

            if (opts.Interactive && opts.OverlapConfirm && document.Editor != null)
            {
                PromptKeywordOptions pko = new PromptKeywordOptions(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "\n【删除重叠线/图形】发现 {0} 组重叠，预计删除 {1} 个对象，是否确认删除？",
                        result.GroupCount, result.ExpectedDeleteCount));
                pko.Keywords.Add("Yes");
                pko.Keywords.Add("No");
                pko.Keywords.Default = "No";
                pko.AllowNone = true;

                PluginLog.StopRunTimer();
                PromptResult pr = document.Editor.GetKeywords(pko);
                if (pr.Status != PromptStatus.OK ||
                    !string.Equals(pr.StringResult, "Yes", StringComparison.OrdinalIgnoreCase))
                {
                    result.Success = true;
                    result.Canceled = true;
                    result.Applied = false;
                    result.Message = "【删除重叠线/图形】已取消删除，图纸未修改。";
                    PluginLog.Info("Task07Dedup: " + result.Message);
                    return result;
                }
                if (PluginLog.HasRunTimer)
                {
                    PluginLog.StartRunTimer();
                }
            }

            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVarGuard = new SysVarGuard())
                {
                    SysVarGuard.SetWorkingValue("CMDECHO", 0);
                    SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                    SysVarGuard.SetWorkingValue("REGENMODE", 0);

                    bool applyOk;
                    string applyError;
                    List<string> deleted;
                    List<string> failed;
                    applyOk = ApplyDeleteTransaction(
                        database, cleanLayer, opts.ExcludedLayers,
                        plan.DeleteHandles, out deleted, out failed, out applyError);

                    result.DeletedHandles = deleted;
                    result.FailedHandles = failed;
                    result.ActualDeleteCount = deleted.Count;

                    if (!applyOk)
                    {
                        result.Success = false;
                        result.Applied = false;
                        result.Message = applyError;
                        PluginLog.Error("Task07Dedup: " + applyError);
                        return result;
                    }
                }
            }

            result.Success = true;
            result.Applied = true;
            if (result.SubsumedCount > 0)
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "【删除重叠线/图形】运行完成：已清理 {0} 个重叠对象（共 {1} 组，含 {2} 条被覆盖碎线/碎弧）。",
                    result.ActualDeleteCount, result.GroupCount, result.SubsumedCount);
            }
            else
            {
                result.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "【删除重叠线/图形】运行完成：已清理 {0} 个重叠对象（共 {1} 组）。",
                    result.ActualDeleteCount, result.GroupCount);
            }
            PluginLog.Info("Task07Dedup: " + result.Message);
            return result;
        }

        // V2 Source: src/overlap_cleanup_cad.py:181-278 (_select_region_handles)
        private static List<string> SelectRegionHandles(
            Document document,
            string cleanLayer,
            List<string> extraExcluded,
            out bool canceled,
            out string errorMessage)
        {
            canceled = false;
            errorMessage = "";
            List<string> handles = new List<string>();
            Editor editor = document.Editor;
            if (editor == null)
            {
                errorMessage = "AutoCAD 编辑器不可用。";
                return handles;
            }

            SelectionFilter excludeFilter =
                LayerFilter.CreateExcludeSelectionFilter(cleanLayer, extraExcluded);

            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions selOpts = CadSelectionGuard.CreateSelectionOptions(
                "【删除重叠线/图形】请框选要清理重叠的图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                "请从区域中移除图形: ");

            PromptSelectionResult psr = excludeFilter != null
                ? editor.GetSelection(selOpts, excludeFilter)
                : editor.GetSelection(selOpts);
            if (psr.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return handles;
            }
            if (psr.Status != PromptStatus.OK || psr.Value == null)
            {
                return handles;
            }

            ObjectId[] ids = psr.Value.GetObjectIds();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            using (Transaction tr =
                document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, document.Database, cleanLayer, extraExcluded);
                for (int i = 0; i < ids.Length; i++)
                {
                    ObjectId id = ids[i];
                    if (id.IsNull || id.IsErased)
                    {
                        continue;
                    }
                    Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    string handle = SafeHandle(entity);
                    if (handle.Length > 0 && !seen.ContainsKey(handle))
                    {
                        seen[handle] = true;
                        handles.Add(handle);
                    }
                }
                tr.Commit();
            }
            return handles;
        }

        // V2 Source: src/overlap_cleanup_cad.py:281-300 (_dump_handles)
        private static List<OverlapEntity> CollectEntities(
            Database database,
            string cleanLayer,
            List<string> extraExcluded,
            List<string> onlyHandles)
        {
            List<OverlapEntity> result = new List<OverlapEntity>();
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, database, cleanLayer, extraExcluded);

                if (onlyHandles != null)
                {
                    Dictionary<string, bool> seen =
                        new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < onlyHandles.Count; i++)
                    {
                        string handle = onlyHandles[i];
                        if (seen.ContainsKey(handle))
                        {
                            continue;
                        }
                        seen[handle] = true;
                        ObjectId id = ResolveHandle(database, handle);
                        if (id.IsNull || id.IsErased)
                        {
                            continue;
                        }
                        Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (entity == null || layerFilter.IsEntityBlocked(entity))
                        {
                            continue;
                        }
                        OverlapEntity packed = PackEntity(entity, layerFilter);
                        if (packed != null)
                        {
                            result.Add(packed);
                        }
                    }
                }
                else
                {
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
                        Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (entity == null || layerFilter.IsEntityBlocked(entity))
                        {
                            continue;
                        }
                        OverlapEntity packed = PackEntity(entity, layerFilter);
                        if (packed != null)
                        {
                            result.Add(packed);
                        }
                    }
                }
                tr.Commit();
            }
            return result;
        }

        // V2 Source: src/overlap_cleanup_core.py:374-471 (entity packing contract)
        private static OverlapEntity PackEntity(Entity entity, LayerFilter layerFilter)
        {
            if (entity == null)
            {
                return null;
            }
            string handle = SafeHandle(entity);
            if (handle.Length == 0)
            {
                return null;
            }

            string layer = (entity.Layer ?? "").Trim();
            LayerInfo layerInfo = layerFilter.GetLayerInfo(layer);
            int rawColor = entity.ColorIndex;
            int effColor;
            if (rawColor == 256)
            {
                effColor = layerInfo.Aci > 0 ? layerInfo.Aci : 7;
            }
            else if (rawColor == 0)
            {
                effColor = 7;
            }
            else
            {
                effColor = rawColor;
            }

            int trueColor = 0;
            try
            {
                Autodesk.AutoCAD.Colors.EntityColor ec = entity.EntityColor;
                if (ec.IsByColor)
                {
                    trueColor = ec.TrueColor & 0xFFFFFF;
                }
                else if (rawColor == 256 && layerInfo.TrueColor > 0)
                {
                    trueColor = layerInfo.TrueColor;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task07Dedup: unable to read true color on " + handle + ": " + ex.Message);
            }

            OverlapEntity packed = new OverlapEntity();
            packed.Handle = handle;
            packed.Layer = layer;
            packed.HasColor = true;
            packed.Color = rawColor;
            packed.HasEff = true;
            packed.Eff = effColor;
            if (trueColor > 0)
            {
                packed.TrueColor = trueColor;
            }
            packed.InBlock = false;

            if (entity is Line)
            {
                Line line = (Line)entity;
                Point3d s = line.StartPoint;
                Point3d e = line.EndPoint;
                if (!IsFinitePoint(s.X, s.Y) || !IsFinitePoint(e.X, e.Y))
                {
                    packed.HasInvalidPoint = true;
                }
                packed.Type = "LINE";
                packed.Closed = false;
                packed.Points.Add(new OverlapPoint(s.X, s.Y));
                packed.Points.Add(new OverlapPoint(e.X, e.Y));
                packed.Bulges.Add(0.0);
                packed.Bulges.Add(0.0);
                return packed;
            }

            if (entity is Circle)
            {
                Circle circle = (Circle)entity;
                Point3d center = circle.Center;
                double radius = circle.Radius;
                if (!IsFinitePoint(center.X, center.Y) || !IsFinite(radius) || radius <= 0.0)
                {
                    packed.HasInvalidPoint = true;
                }
                packed.Type = "CIRCLE";
                packed.Closed = true;
                packed.Points.Add(new OverlapPoint(center.X - radius, center.Y));
                packed.Points.Add(new OverlapPoint(center.X + radius, center.Y));
                return packed;
            }

            if (entity is Arc)
            {
                Arc arc = (Arc)entity;
                Point3d s = arc.StartPoint;
                Point3d e = arc.EndPoint;
                if (!IsFinitePoint(s.X, s.Y) || !IsFinitePoint(e.X, e.Y))
                {
                    packed.HasInvalidPoint = true;
                    packed.Type = "ARC";
                    return packed;
                }
                double sweep = arc.EndAngle - arc.StartAngle;
                while (sweep <= 0.0)
                {
                    sweep += 2.0 * Math.PI;
                }
                while (sweep > 2.0 * Math.PI)
                {
                    sweep -= 2.0 * Math.PI;
                }
                double bulge = Math.Tan(sweep * 0.25);
                try
                {
                    if (arc.Normal.Z < 0.0)
                    {
                        bulge = -bulge;
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task07Dedup: unable to read arc normal on " + handle + ": " + ex.Message);
                }
                packed.Type = "ARC";
                packed.Closed = false;
                packed.Points.Add(new OverlapPoint(s.X, s.Y));
                packed.Points.Add(new OverlapPoint(e.X, e.Y));
                packed.Bulges.Add(IsFinite(bulge) ? bulge : 0.0);
                packed.Bulges.Add(0.0);
                return packed;
            }

            if (entity is Polyline)
            {
                Polyline pl = (Polyline)entity;
                int count = pl.NumberOfVertices;
                bool closed = pl.Closed;
                Vector3d normal;
                try
                {
                    normal = pl.Normal;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task07Dedup: unable to read polyline normal on " + handle + ": " + ex.Message);
                    normal = Vector3d.ZAxis;
                }
                bool flip = normal.Z < 0.0;
                Matrix3d planeToWorld = flip ? Matrix3d.PlaneToWorld(normal) : Matrix3d.Identity;
                double elevation = 0.0;
                try
                {
                    elevation = pl.Elevation;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task07Dedup: unable to read polyline elevation on " + handle + ": " + ex.Message);
                }

                packed.Type = "LWPOLYLINE";
                packed.Closed = closed;
                for (int i = 0; i < count; i++)
                {
                    Point2d rawPt = pl.GetPoint2dAt(i);
                    double px;
                    double py;
                    if (flip)
                    {
                        Point3d world = new Point3d(rawPt.X, rawPt.Y, elevation).TransformBy(planeToWorld);
                        px = world.X;
                        py = world.Y;
                    }
                    else
                    {
                        px = rawPt.X;
                        py = rawPt.Y;
                    }
                    if (!IsFinitePoint(px, py))
                    {
                        packed.HasInvalidPoint = true;
                        break;
                    }
                    packed.Points.Add(new OverlapPoint(px, py));
                    double bulge = pl.GetBulgeAt(i);
                    if (!IsFinite(bulge))
                    {
                        bulge = 0.0;
                    }
                    packed.Bulges.Add(flip ? -bulge : bulge);
                }
                return packed;
            }

            packed.Type = entity.GetType().Name.ToUpperInvariant();
            packed.Closed = false;
            return packed;
        }

        // V2 Source: src/overlap_cleanup_cad.py:33-175 (delete_lisp + _apply single transaction)
        private static bool ApplyDeleteTransaction(
            Database database,
            string cleanLayer,
            List<string> extraExcluded,
            List<string> deleteHandles,
            out List<string> deleted,
            out List<string> failed,
            out string errorMessage)
        {
            deleted = new List<string>();
            failed = new List<string>();
            errorMessage = "";

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    LayerFilter layerFilter = new LayerFilter(
                        tr, database, cleanLayer, extraExcluded);
                    List<ObjectId> erasedIds = new List<ObjectId>();
                    List<string> erasedHandles = new List<string>();

                    for (int i = 0; i < deleteHandles.Count; i++)
                    {
                        string handle = deleteHandles[i];
                        ObjectId id = ResolveHandle(database, handle);
                        if (id.IsNull || id.IsErased)
                        {
                            failed.Add("MISS|" + handle);
                            continue;
                        }
                        Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (entity == null)
                        {
                            failed.Add("MISS|" + handle);
                            continue;
                        }
                        if (layerFilter.IsEntityBlocked(entity))
                        {
                            failed.Add("BLOCKED|" + handle);
                            continue;
                        }
                        entity.UpgradeOpen();
                        entity.Erase(true);
                        if (!entity.IsErased)
                        {
                            failed.Add("ERR|" + handle);
                        }
                        else
                        {
                            string upperHandle = handle.ToUpperInvariant();
                            deleted.Add(upperHandle);
                            erasedIds.Add(id);
                            erasedHandles.Add(upperHandle);
                        }
                    }

                    // Immediate post-delete verification matching V2 oc:chk
                    for (int i = 0; i < erasedIds.Count; i++)
                    {
                        if (!erasedIds[i].IsErased)
                        {
                            failed.Add("LEFT|" + erasedHandles[i]);
                        }
                    }

                    if (failed.Count > 0 || deleted.Count != deleteHandles.Count)
                    {
                        tr.Abort();
                        string detail = failed.Count > 0
                            ? string.Join("；", failed.GetRange(0, Math.Min(6, failed.Count)).ToArray())
                            : "返回数量不一致";
                        errorMessage = string.Format(
                            CultureInfo.InvariantCulture,
                            "【删除重叠线/图形】未完整执行（计划 {0}，实际 {1}）：{2}；已回滚。",
                            deleteHandles.Count, deleted.Count, detail);
                        deleted = new List<string>();
                        return false;
                    }

                    tr.Commit();
                    return true;
                }
                catch (Exception ex)
                {
                    tr.Abort();
                    PluginLog.Exception("Task07Dedup: delete transaction aborted", ex);
                    errorMessage = "【删除重叠线/图形】删除事务失败并已回滚：" + ex.Message;
                    deleted = new List<string>();
                    return false;
                }
            }
        }

        // V2 Source: src/overlap_cleanup_cad.py:369-388 (populate report from plan)
        private static void PopulateResultFromPlan(QcApplyResult result, OverlapPlan plan)
        {
            if (plan == null)
            {
                return;
            }
            result.ScannedCount = plan.ScannedCount;
            result.GroupCount = plan.GroupCount;
            result.SubsumedCount = plan.SubsumedCount;
            result.ExpectedDeleteCount = plan.DeleteCount;

            if (plan.Items != null)
            {
                for (int i = 0; i < plan.Items.Count; i++)
                {
                    OverlapPlanItem item = plan.Items[i];
                    QcGroupResult g = new QcGroupResult();
                    g.Type = item.Type ?? "";
                    g.Layer = item.Layer ?? "";
                    g.Color = item.Color;
                    g.TrueColor = item.TrueColor;
                    g.Keep = item.Keep ?? "";
                    if (item.Delete != null)
                    {
                        g.Delete.AddRange(item.Delete);
                    }
                    g.Count = item.Count;
                    g.Subsumed = item.Subsumed;
                    g.Reason = item.Reason ?? "";
                    result.Groups.Add(g);
                }
            }

            if (plan.Skipped != null)
            {
                for (int i = 0; i < plan.Skipped.Count; i++)
                {
                    OverlapSkippedItem s = plan.Skipped[i];
                    result.Skipped.Add(new QcSkippedItem(s.Handle, s.Reason));
                }
            }
        }

        // V2 Source: src/overlap_cleanup_cad.py:181-190 (handle list cleaner)
        private static List<string> CleanHandles(List<string> rawHandles)
        {
            List<string> result = new List<string>();
            if (rawHandles == null)
            {
                return result;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawHandles.Count; i++)
            {
                string h = (rawHandles[i] ?? "").Trim().ToUpperInvariant();
                if (h.Length == 0 || seen.ContainsKey(h))
                {
                    continue;
                }
                if (!IsHexHandle(h))
                {
                    continue;
                }
                seen[h] = true;
                result.Add(h);
            }
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:551-560 (handle lookup)
        private static ObjectId ResolveHandle(Database database, string handle)
        {
            if (database == null || string.IsNullOrEmpty(handle))
            {
                return ObjectId.Null;
            }
            try
            {
                long numeric = long.Parse(
                    handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return database.GetObjectId(false, new Handle(numeric), 0);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task07Dedup: unable to resolve handle '" + handle + "': " + ex.Message);
                return ObjectId.Null;
            }
        }

        // V2 Source: src/overlap_cleanup_core.py:38-44 (_handle)
        private static bool IsHexHandle(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                bool ok = (ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'F');
                if (!ok)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/infra/cad/scanner.py:551-560 (safe handle string)
        private static string SafeHandle(DBObject obj)
        {
            if (obj == null)
            {
                return "";
            }
            try
            {
                return obj.Handle.ToString().Trim().ToUpperInvariant();
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task07Dedup: unable to read handle: " + ex.Message);
                return "";
            }
        }

        // V2 Source: src/overlap_cleanup_core.py:65-78 (finite check)
        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        // V2 Source: src/overlap_cleanup_core.py:65-78 (finite point check)
        private static bool IsFinitePoint(double x, double y)
        {
            return IsFinite(x) && IsFinite(y);
        }
    }
}
