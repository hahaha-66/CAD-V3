using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Infra.Cad;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    public static partial class Task04Align
    {
        private sealed class LabelHealTarget
        {
            public ObjectId Id;
            public string Normalized;
            public double TargetX;
            public double TargetTopY;
            public double Dx;
            public double Dy;
        }

        // V2 Source: src/align_cad.py:937-1004 (heal_align_labels)
        // Batched into 3 transactions total (normalize attachment -> measure -> translate) instead of 3M.
        private static bool HealLabelsCore(
            Database database,
            List<DqLabelMove> moves)
        {
            if (database == null || moves == null ||
                moves.Count == 0)
            {
                return false;
            }
            List<LabelHealTarget> candidates = new List<LabelHealTarget>();
            for (int index = 0; index < moves.Count; index++)
            {
                DqLabelMove move = moves[index];
                if (move == null ||
                    string.IsNullOrEmpty(move.Handle) ||
                    !Finite(move.TargetX) ||
                    !Finite(move.TargetTopY))
                {
                    continue;
                }
                LabelHealTarget item = new LabelHealTarget();
                item.Normalized = NormalizeHandle(move.Handle);
                item.TargetX = move.TargetX;
                item.TargetTopY = move.TargetTopY;
                candidates.Add(item);
            }
            if (candidates.Count == 0)
            {
                return false;
            }

            // Batch 1: normalize MText attachment and mark graphics modified.
            List<LabelHealTarget> prepared = new List<LabelHealTarget>();
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                for (int index = 0; index < candidates.Count; index++)
                {
                    LabelHealTarget item = candidates[index];
                    try
                    {
                        ObjectId id;
                        if (!TryResolveHandle(
                            database, item.Normalized, out id))
                        {
                            continue;
                        }
                        Entity entity = transaction.GetObject(
                            id, OpenMode.ForWrite) as Entity;
                        if (!(entity is DBText) &&
                            !(entity is MText))
                        {
                            continue;
                        }
                        MText mtext = entity as MText;
                        if (mtext != null)
                        {
                            mtext.Attachment = (AttachmentPoint)1;
                        }
                        entity.RecordGraphicsModified(true);
                        item.Id = id;
                        prepared.Add(item);
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Exception(
                            "Task04Align: heal label " +
                            item.Normalized + " failed", ex);
                    }
                }
                transaction.Commit();
            }
            if (prepared.Count == 0)
            {
                return false;
            }

            // Batch 2: read refreshed extents and compute displacements.
            bool anyMoved = false;
            List<LabelHealTarget> pendingMoves = new List<LabelHealTarget>();
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                for (int index = 0; index < prepared.Count; index++)
                {
                    LabelHealTarget item = prepared[index];
                    try
                    {
                        Entity entity = transaction.GetObject(
                            item.Id, OpenMode.ForRead) as Entity;
                        if (entity == null)
                        {
                            continue;
                        }
                        BBox? box = TryReadExtents(
                            entity, "heal " + item.Normalized);
                        MText mtext = entity as MText;
                        if (mtext != null && box.HasValue)
                        {
                            ScanText row = BuildMTextRow(
                                mtext, item.Normalized, "",
                                box.Value);
                            BBox? visual =
                                LabelsAndProbe._text_visual_bbox(row);
                            if (visual.HasValue)
                            {
                                box = visual;
                            }
                        }
                        if (!box.HasValue)
                        {
                            continue;
                        }
                        double dx = item.TargetX -
                            (box.Value.X0 + box.Value.X1) * 0.5;
                        double dy = item.TargetTopY - box.Value.Y1;
                        if (Math.Abs(dx) <= 0.05 &&
                            Math.Abs(dy) <= 0.05)
                        {
                            anyMoved = true;
                            continue;
                        }
                        item.Dx = dx;
                        item.Dy = dy;
                        pendingMoves.Add(item);
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Exception(
                            "Task04Align: heal label " +
                            item.Normalized + " failed", ex);
                    }
                }
                transaction.Commit();
            }

            // Batch 3: apply all required label translations in one transaction.
            if (pendingMoves.Count > 0)
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int index = 0; index < pendingMoves.Count; index++)
                    {
                        LabelHealTarget item = pendingMoves[index];
                        try
                        {
                            Entity entity = transaction.GetObject(
                                item.Id, OpenMode.ForWrite) as Entity;
                            if (entity == null)
                            {
                                continue;
                            }
                            entity.TransformBy(
                                Matrix3d.Displacement(
                                    new Vector3d(item.Dx, item.Dy, 0.0)));
                            entity.RecordGraphicsModified(true);
                            anyMoved = true;
                        }
                        catch (System.Exception ex)
                        {
                            PluginLog.Exception(
                                "Task04Align: heal label " +
                                item.Normalized + " failed", ex);
                        }
                    }
                    transaction.Commit();
                }
            }
            return anyMoved;
        }

        // V2 Source: src/align_cad.py:156-380 (mark_deformed)
        private static void MarkDeformedCore(
            Database database,
            List<string> handles,
            string alignLayer,
            DqApplyResult result)
        {
            if (handles == null || handles.Count == 0)
            {
                return;
            }
            List<string> clean = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < handles.Count; index++)
            {
                string handle = NormalizeHandle(
                    handles[index]);
                if (IsHexHandle(handle) &&
                    !seen.ContainsKey(handle))
                {
                    seen[handle] = true;
                    clean.Add(handle);
                }
            }
            if (clean.Count == 0)
            {
                return;
            }
            bool committed = false;
            string error = "";
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int index = 0;
                        index < clean.Count; index++)
                    {
                        ObjectId id;
                        if (!TryResolveHandle(
                            database, clean[index], out id))
                        {
                            error = "MISS " + clean[index];
                            break;
                        }
                        Entity entity = transaction.GetObject(
                            id, OpenMode.ForWrite) as Entity;
                        if (entity == null)
                        {
                            error = "ERROR " + clean[index];
                            break;
                        }
                        if (!string.Equals(
                            (entity.Layer ?? "").Trim(),
                            alignLayer,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            error = "SKIP " + clean[index] +
                                " layer " + (entity.Layer ?? "");
                            break;
                        }
                        entity.ColorIndex = 1;
                        entity.RecordGraphicsModified(true);
                        if (entity.ColorIndex != 1)
                        {
                            error = "ERROR " + clean[index] +
                                " color";
                            break;
                        }
                    }
                    if (error.Length == 0)
                    {
                        transaction.Commit();
                        committed = true;
                    }
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: mark deformed failed", ex);
                error = ex.Message;
            }
            if (!committed)
            {
                string message =
                    "变形副本标红失败：" +
                    (error.Length > 0
                        ? error : "事务未提交。");
                result.Problems.Add(message);
                result.Success = false;
                result.Message = message;
            }
        }

        // V2 Source: src/align_cad.py:304-380
        private static bool IsHexHandle(string handle)
        {
            return CadEntityUtils.IsHexHandle(handle);
        }
    }
}
