using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Align;
using PureCS.Infra.Cad;
using PureCS.Tasks.Common;

namespace PureCS.Tasks
{
    public static partial class Task04Align
    {
        // V2 Source: src/align_cad_apply_lisp.py:29-37 (layer ensure)
        private static void EnsureAlignLayer(
            Database database,
            string alignLayer)
        {
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerTable layerTable =
                    (LayerTable)transaction.GetObject(
                        database.LayerTableId,
                        OpenMode.ForWrite);
                LayerTableRecord record;
                if (layerTable.Has(alignLayer))
                {
                    ObjectId id = layerTable[alignLayer];
                    record = (LayerTableRecord)
                        transaction.GetObject(
                            id, OpenMode.ForWrite);
                }
                else
                {
                    record = new LayerTableRecord();
                    record.Name = alignLayer;
                    layerTable.Add(record);
                    transaction.AddNewlyCreatedDBObject(
                        record, true);
                }
                record.IsOff = false;
                record.IsFrozen = false;
                record.IsLocked = false;
                transaction.Commit();
            }
        }

        // V2 Source: src/align_cad_apply_lisp.py:112-139 (flatten-z)
        private static void FlattenEntityZ(Entity entity)
        {
            Polyline polyline = entity as Polyline;
            if (polyline != null)
            {
                polyline.Elevation = 0.0;
                return;
            }
            Polyline2d polyline2d = entity as Polyline2d;
            if (polyline2d != null)
            {
                polyline2d.Elevation = 0.0;
                return;
            }
            Circle circle = entity as Circle;
            if (circle != null)
            {
                Point3d center = circle.Center;
                if (Math.Abs(center.Z) > 1.0e-9)
                {
                    circle.Center = new Point3d(
                        center.X, center.Y, 0.0);
                }
                return;
            }
            Arc arc = entity as Arc;
            if (arc != null)
            {
                Point3d center = arc.Center;
                if (Math.Abs(center.Z) > 1.0e-9)
                {
                    arc.Center = new Point3d(
                        center.X, center.Y, 0.0);
                }
                return;
            }
            Ellipse ellipse = entity as Ellipse;
            if (ellipse != null)
            {
                Point3d center = ellipse.Center;
                if (Math.Abs(center.Z) > 1.0e-9)
                {
                    ellipse.Center = new Point3d(
                        center.X, center.Y, 0.0);
                }
                return;
            }
            Line line = entity as Line;
            if (line != null)
            {
                Point3d start = line.StartPoint;
                Point3d end = line.EndPoint;
                if (Math.Abs(start.Z) > 1.0e-9 ||
                    Math.Abs(end.Z) > 1.0e-9)
                {
                    line.StartPoint = new Point3d(
                        start.X, start.Y, 0.0);
                    line.EndPoint = new Point3d(
                        end.X, end.Y, 0.0);
                }
            }
        }

        // V2 Source: src/align_cad_apply_lisp.py:112-139 (flatten text-z)
        private static void FlattenTextZ(Entity entity)
        {
            DBText text = entity as DBText;
            if (text != null)
            {
                Point3d position = text.Position;
                if (Math.Abs(position.Z) > 1.0e-9)
                {
                    text.Position = new Point3d(
                        position.X, position.Y, 0.0);
                }
                return;
            }
            MText mtext = entity as MText;
            if (mtext != null)
            {
                Point3d location = mtext.Location;
                if (Math.Abs(location.Z) > 1.0e-9)
                {
                    mtext.Location = new Point3d(
                        location.X, location.Y, 0.0);
                }
            }
        }

        // V2 Source: src/align_cad_apply_lisp.py:120-146 (bbox helper)
        private static BBox? TryReadExtents(
            Entity entity,
            string context)
        {
            if (entity == null)
            {
                return null;
            }
            try
            {
                Extents3d extents =
                    entity.GeometricExtents;
                if (!Finite(extents.MinPoint.X) ||
                    !Finite(extents.MinPoint.Y) ||
                    !Finite(extents.MaxPoint.X) ||
                    !Finite(extents.MaxPoint.Y))
                {
                    return null;
                }
                BBox rawBox = new BBox(
                    Math.Min(extents.MinPoint.X,
                        extents.MaxPoint.X),
                    Math.Min(extents.MinPoint.Y,
                        extents.MaxPoint.Y),
                    Math.Max(extents.MinPoint.X,
                        extents.MaxPoint.X),
                    Math.Max(extents.MinPoint.Y,
                        extents.MaxPoint.Y));
                return CadScanner.FixDbTextZeroOriginExtents(entity, rawBox);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task04Align: unable to read extents for " +
                    (context ?? "") + ": " + ex.Message);
                return null;
            }
        }

        // V2 Source: src/align_cad_apply_lisp.py:146-154 (union)
        private static BBox UnionBoxes(
            BBox first,
            BBox second)
        {
            return new BBox(
                Math.Min(first.X0, second.X0),
                Math.Min(first.Y0, second.Y0),
                Math.Max(first.X1, second.X1),
                Math.Max(first.Y1, second.Y1));
        }

        // V2 Source: src/align_cad_apply_lisp.py:568-586 (result handles)
        private static List<string> AggregateCopyHandles(
            DqApplyResult result)
        {
            List<string> handles = new List<string>();
            if (result == null || result.Items == null)
            {
                return handles;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            for (int index = 0;
                index < result.Items.Count; index++)
            {
                DqApplyItemResult item =
                    result.Items[index];
                for (int copyIndex = 0;
                    copyIndex < item.CopyHandles.Count;
                    copyIndex++)
                {
                    AddUniqueHandle(
                        handles,
                        seen,
                        item.CopyHandles[copyIndex]);
                }
            }
            return handles;
        }

        // V2 Source: src/align_cad.py:849-935 (cleanup retry)
        private static bool CleanupAttempt(
            Database database,
            DqApplyResult attempt)
        {
            if (attempt == null ||
                attempt.CreatedHandles.Count == 0)
            {
                return true;
            }
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int index = 0;
                        index < attempt.CreatedHandles.Count;
                        index++)
                    {
                        ObjectId id;
                        if (!TryResolveHandle(
                            database,
                            attempt.CreatedHandles[index],
                            out id) ||
                            id.IsErased)
                        {
                            continue;
                        }
                        Entity entity =
                            transaction.GetObject(
                                id,
                                OpenMode.ForWrite,
                                false) as Entity;
                        if (entity != null &&
                            !entity.IsErased)
                        {
                            entity.Erase();
                        }
                    }
                    transaction.Commit();
                }
                return true;
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: cleanup failed", ex);
                attempt.Problems.Add(
                    "Unable to remove generated objects: " +
                    ex.Message);
                return false;
            }
        }

        // V2 Source: src/autocut_align.py:741-768 (spacing retry)
        private static AlignLayout BuildRetryLayout(
            ScanData scan,
            List<AlignGroup> groups,
            AlignOptions options,
            out List<string> problems)
        {
            List<AlignRow> rows = new List<AlignRow>();
            for (int index = 0;
                index < scan.Texts.Count; index++)
            {
                rows.Add(scan.Texts[index]);
            }
            for (int index = 0;
                index < scan.Contours.Count; index++)
            {
                rows.Add(scan.Contours[index]);
            }
            for (int index = 0;
                index < scan.Blocks.Count; index++)
            {
                rows.Add(scan.Blocks[index]);
            }
            AlignLayout layout =
                LayoutAndValidate.MakeHorizontalLayout(
                    groups,
                    rows,
                    scan.VerticesMap,
                    options);
            problems = LayoutAndValidate.ValidateHorizontalLayout(
                layout);
            return layout;
        }

        // V2 Source: src/autocut_align.py:283-889 (result finalization)
        private static void UpdateItemCoordinates(
            DqApplyResult result)
        {
            double finalRight = double.NegativeInfinity;
            for (int index = 0;
                index < result.Items.Count; index++)
            {
                DqApplyItemResult item =
                    result.Items[index];
                if (item.Right > finalRight)
                {
                    finalRight = item.Right;
                }
            }
            if (finalRight != double.NegativeInfinity)
            {
                result.FinalRight = finalRight;
            }
            result.CopyHandles =
                AggregateCopyHandles(result);
        }

        // V2 Source: src/align_cad_verify.py:24-343 (problem-only checks)
        private static bool IsPositionOnly(
            DqVerifyResult verify)
        {
            if (verify == null ||
                verify.Problems.Count == 0 ||
                verify.LabelPosMismatches.Count == 0)
            {
                return false;
            }
            for (int index = 0;
                index < verify.Problems.Count; index++)
            {
                string problem = verify.Problems[index] ?? "";
                if (problem.IndexOf(
                        "label is not on the common line",
                        StringComparison.Ordinal) < 0 &&
                    problem.IndexOf(
                        "label is not horizontally centered",
                        StringComparison.Ordinal) < 0 &&
                    problem.IndexOf(
                        "label is not on the horizontal line",
                        StringComparison.Ordinal) < 0)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/align_cad_verify.py:249-274
        private static bool IsOverlapOnly(
            DqVerifyResult verify)
        {
            if (verify == null ||
                verify.Problems.Count == 0 ||
                verify.LabelOverlaps.Count == 0)
            {
                return false;
            }
            for (int index = 0;
                index < verify.Problems.Count; index++)
            {
                string problem = verify.Problems[index] ?? "";
                if (problem.IndexOf(
                        "label text boxes overlap",
                        StringComparison.Ordinal) < 0 &&
                    problem.IndexOf(
                        "label text box overlap",
                        StringComparison.Ordinal) < 0)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/autocut_align.py:687-707
        private static double MaxOverlapWidth(
            IList<DqLabelOverlap> overlaps)
        {
            double max = 0.0;
            for (int index = 0;
                index < overlaps.Count; index++)
            {
                if (overlaps[index].OverlapWidth > max)
                {
                    max = overlaps[index].OverlapWidth;
                }
            }
            return max;
        }

        // V2 Source: src/align_cad.py:849-935 (add problem)
        private static bool AddProblem(
            DqApplyResult result,
            string message)
        {
            string text = message ?? "Unknown alignment error.";
            result.Problems.Add(text);
            result.Success = false;
            result.Applied = false;
            result.Message = text;
            return false;
        }

        // V2 Source: src/align_cad.py:849-935 (handle problem)
        private static string AddHandleProblem(
            string message)
        {
            PluginLog.Warn("Task04Align: " + message);
            return message;
        }

        // V2 Source: src/align_cad.py:849-935 (handle helpers)
        private static bool TryResolveHandle(
            Database database,
            string handleText,
            out ObjectId objectId)
        {
            objectId = ObjectId.Null;
            long numeric;
            if (!long.TryParse(
                (handleText ?? "").Trim(),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out numeric))
            {
                return false;
            }
            try
            {
                objectId = database.GetObjectId(
                    false,
                    new Handle(numeric),
                    0);
                return !objectId.IsNull;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task04Align: unable to resolve handle " +
                    (handleText ?? "") + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/align_cad.py:849-935 (safe handle)
        private static string SafeHandle(DBObject item)
        {
            if (item == null)
            {
                return "";
            }
            try
            {
                return item.Handle.ToString()
                    .Trim().ToUpperInvariant();
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task04Align: unable to read handle: " +
                    ex.Message);
                return "";
            }
        }

        // V2 Source: src/align_cad_apply_lisp.py:120-146 (finite)
        private static bool Finite(double value)
        {
            return !double.IsNaN(value) &&
                !double.IsInfinity(value);
        }
    }
}
