using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task04Align
    {
        // V2 Source: src/align_cad.py:937-1004 (heal_align_labels)
        private static bool HealLabelsCore(
            Database database,
            List<DqLabelMove> moves)
        {
            if (database == null || moves == null ||
                moves.Count == 0)
            {
                return false;
            }
            bool anyMoved = false;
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
                if (HealOneLabel(
                    database,
                    move.Handle,
                    move.TargetX,
                    move.TargetTopY))
                {
                    anyMoved = true;
                }
            }
            return anyMoved;
        }

        // V2 Source: src/align_cad.py:937-1004 (single label heal)
        private static bool HealOneLabel(
            Database database,
            string handle,
            double targetX,
            double targetTopY)
        {
            string normalized = NormalizeHandle(handle);
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    ObjectId id;
                    if (!TryResolveHandle(
                        database, normalized, out id))
                    {
                        return false;
                    }
                    Entity entity = transaction.GetObject(
                        id, OpenMode.ForWrite) as Entity;
                    if (!(entity is DBText) &&
                        !(entity is MText))
                    {
                        return false;
                    }
                    MText mtext = entity as MText;
                    if (mtext != null)
                    {
                        mtext.Attachment =
                            (AttachmentPoint)1;
                    }
                    entity.RecordGraphicsModified(true);
                    transaction.Commit();
                }

                BBox? box = null;
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    ObjectId id;
                    if (!TryResolveHandle(
                        database, normalized, out id))
                    {
                        return false;
                    }
                    Entity entity = transaction.GetObject(
                        id, OpenMode.ForRead) as Entity;
                    if (entity == null)
                    {
                        return false;
                    }
                    box = TryReadExtents(
                        entity, "heal " + normalized);
                    MText mtext = entity as MText;
                    if (mtext != null && box.HasValue)
                    {
                        ScanText row = BuildMTextRow(
                            mtext, normalized, "",
                            box.Value);
                        BBox? visual =
                            LabelsAndProbe._text_visual_bbox(row);
                        if (visual.HasValue)
                        {
                            box = visual;
                        }
                    }
                    transaction.Commit();
                }
                if (!box.HasValue)
                {
                    return false;
                }
                double dx = targetX -
                    (box.Value.X0 + box.Value.X1) * 0.5;
                double dy = targetTopY - box.Value.Y1;
                if (Math.Abs(dx) <= 0.05 &&
                    Math.Abs(dy) <= 0.05)
                {
                    return true;
                }

                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    ObjectId id;
                    if (!TryResolveHandle(
                        database, normalized, out id))
                    {
                        return false;
                    }
                    Entity entity = transaction.GetObject(
                        id, OpenMode.ForWrite) as Entity;
                    if (entity == null)
                    {
                        return false;
                    }
                    entity.TransformBy(
                        Matrix3d.Displacement(
                            new Vector3d(dx, dy, 0.0)));
                    entity.RecordGraphicsModified(true);
                    transaction.Commit();
                }
                return true;
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: heal label " +
                    normalized + " failed", ex);
                return false;
            }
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
                    "Deformed-copy marking failed: " +
                    (error.Length > 0
                        ? error : "transaction not committed.");
                result.Problems.Add(message);
                result.Success = false;
                result.Message = message;
            }
        }

        // V2 Source: src/align_cad.py:304-380
        private static bool IsHexHandle(string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return false;
            }
            for (int index = 0;
                index < handle.Length; index++)
            {
                char ch = handle[index];
                bool isDigit = ch >= '0' && ch <= '9';
                bool isUpper = ch >= 'A' && ch <= 'F';
                if (!isDigit && !isUpper)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
