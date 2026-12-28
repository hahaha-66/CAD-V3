using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Bh;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task01Bh
    {
        private sealed class PolyVertex
        {
            public Point2d Point;
            public double Bulge;
            public double StartWidth;
            public double EndWidth;
        }

        // V2 Source: src/autobh_lisp.py:665-678 (BH_LSP)
        private static Dictionary<string, bool> SnapshotModelSpaceHandles(
            Database database)
        {
            Dictionary<string, bool> known =
                new Dictionary<string, bool>(
                    StringComparer.OrdinalIgnoreCase);
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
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
                    Entity entity = transaction.GetObject(
                        objectId,
                        OpenMode.ForRead) as Entity;
                    if (entity != null)
                    {
                        known[entity.Handle
                            .ToString()
                            .ToUpperInvariant()] = true;
                    }
                }
                transaction.Commit();
            }
            return known;
        }

        // V2 Source: src/autobh_lisp.py:665-678 (BH_LSP)
        private static void AddNewModelSpaceHandles(
            Database database,
            Dictionary<string, bool> known,
            List<string> watchHandles,
            Dictionary<string, bool> watchSeen,
            List<string> keepWatch)
        {
            if (known == null)
            {
                return;
            }
            List<string> newlyCreated = new List<string>();
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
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
                    Entity entity = transaction.GetObject(
                        objectId,
                        OpenMode.ForRead) as Entity;
                    if (entity == null)
                    {
                        continue;
                    }
                    string handle = entity.Handle
                        .ToString()
                        .ToUpperInvariant();
                    if (known.ContainsKey(handle))
                    {
                        continue;
                    }
                    known[handle] = true;
                    AddWatchHandle(
                        watchHandles,
                        watchSeen,
                        handle);
                    newlyCreated.Add(handle);
                }
                transaction.Commit();
            }
            if (keepWatch != null && newlyCreated.Count > 0)
            {
                // Mirror V2 (while (entnext) (setq keep_watch (cons cur keep_watch))).
                newlyCreated.Reverse();
                keepWatch.InsertRange(0, newlyCreated);
            }
        }

        // V2 Source: src/autobh_lisp.py:652-655 (BH_LSP)
        private static void FlattenHandlesZ(
            Database database,
            IList<string> handles,
            string context)
        {
            if (handles == null || handles.Count == 0)
            {
                return;
            }
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                for (int index = 0; index < handles.Count; index++)
                {
                    string handle = handles[index];
                    Entity entity = GetEntityByHandle(
                        transaction,
                        database,
                        handle,
                        OpenMode.ForWrite);
                    if (entity == null)
                    {
                        continue;
                    }
                    try
                    {
                        FlattenZEntity(transaction, entity);
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "Task01Bh: flatten Z failed for " + context +
                            " handle " + handle + ": " + ex.Message);
                    }
                }
                transaction.Commit();
            }
        }

        // V2 Source: src/autobh_lisp.py:272-309 (bh:flatten-z)
        private static void FlattenZEntity(
            Transaction transaction,
            Entity entity)
        {
            Polyline light = entity as Polyline;
            if (light != null)
            {
                if (Math.Abs(light.Elevation) > 1e-6)
                {
                    light.Elevation = 0.0;
                }
                return;
            }

            Line line = entity as Line;
            if (line != null)
            {
                Point3d startPoint = line.StartPoint;
                Point3d endPoint = line.EndPoint;
                if (Math.Abs(startPoint.Z) > 1e-6)
                {
                    line.StartPoint = new Point3d(
                        startPoint.X,
                        startPoint.Y,
                        0.0);
                }
                if (Math.Abs(endPoint.Z) > 1e-6)
                {
                    line.EndPoint = new Point3d(
                        endPoint.X,
                        endPoint.Y,
                        0.0);
                }
                return;
            }

            Arc arc = entity as Arc;
            if (arc != null)
            {
                Point3d center = arc.Center;
                if (Math.Abs(center.Z) > 1e-6)
                {
                    arc.Center = new Point3d(
                        center.X,
                        center.Y,
                        0.0);
                }
                return;
            }

            Polyline2d old = entity as Polyline2d;
            if (old != null)
            {
                if (Math.Abs(old.Elevation) > 1e-6)
                {
                    old.Elevation = 0.0;
                }
                System.Collections.IEnumerator enumerator =
                    old.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    ObjectId vertexId = (ObjectId)enumerator.Current;
                    Vertex2d vertex = transaction.GetObject(
                        vertexId,
                        OpenMode.ForWrite) as Vertex2d;
                    if (vertex == null)
                    {
                        continue;
                    }
                    Point3d position = vertex.Position;
                    if (Math.Abs(position.Z) > 1e-6)
                    {
                        vertex.Position = new Point3d(
                            position.X,
                            position.Y,
                            0.0);
                    }
                }
            }
        }

        // V2 Source: src/autobh_lisp.py:656-664 (BH_LSP)
        private static void ConvertSplineHandles(
            Database database,
            IList<string> splineHandles,
            List<string> convertedHandles,
            out int converted)
        {
            converted = 0;
            if (splineHandles == null || splineHandles.Count == 0)
            {
                return;
            }
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                BlockTableRecord modelSpace = OpenModelSpace(
                    transaction,
                    database,
                    OpenMode.ForWrite);
                for (int index = 0;
                    index < splineHandles.Count;
                    index++)
                {
                    string handle = splineHandles[index];
                    Entity entity = GetEntityByHandle(
                        transaction,
                        database,
                        handle,
                        OpenMode.ForWrite);
                    if (entity == null ||
                        !(entity is Spline || entity is Ellipse))
                    {
                        continue;
                    }
                    try
                    {
                        string newHandle = CurveToPolyline(
                            transaction,
                            modelSpace,
                            entity as Curve);
                        if (!string.IsNullOrEmpty(newHandle))
                        {
                            convertedHandles.Add(newHandle);
                            converted++;
                        }
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "Task01Bh: spline conversion failed for " +
                            handle + ": " + ex.Message);
                    }
                }
                transaction.Commit();
            }
        }

        // V2 Source: src/autobh_lisp.py:456-497 (bh:curve->pline)
        private static string CurveToPolyline(
            Transaction transaction,
            BlockTableRecord modelSpace,
            Curve curve)
        {
            if (curve == null)
            {
                return null;
            }

            double totalLength;
            try
            {
                double endParam = curve.EndParam;
                totalLength = curve.GetDistanceAtParameter(endParam);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read curve length: " +
                    ex.Message);
                return null;
            }
            if (double.IsNaN(totalLength) ||
                double.IsInfinity(totalLength) ||
                totalLength <= 1e-4)
            {
                return null;
            }

            bool closed = false;
            try
            {
                closed = curve.Closed;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read curve closed flag: " +
                    ex.Message);
            }

            int segments;
            if (totalLength >= 1280.0)
            {
                segments = 256;
            }
            else
            {
                segments = (int)Math.Floor(totalLength / 5.0);
                if (segments < 24)
                {
                    segments = 24;
                }
                if (segments > 256)
                {
                    segments = 256;
                }
            }

            List<Point2d> points = new List<Point2d>();
            for (int index = 0; index < segments; index++)
            {
                double distance = totalLength *
                    ((double)index / (double)segments);
                Point3d point = curve.GetPointAtDist(distance);
                points.Add(new Point2d(point.X, point.Y));
            }
            if (!closed)
            {
                Point3d endPoint = curve.EndPoint;
                points.Add(new Point2d(endPoint.X, endPoint.Y));
            }
            if (points.Count < 2)
            {
                return null;
            }

            Polyline polyline = new Polyline();
            for (int index = 0; index < points.Count; index++)
            {
                polyline.AddVertexAt(
                    polyline.NumberOfVertices,
                    points[index],
                    0.0,
                    0.0,
                    0.0);
            }
            polyline.Closed = closed;
            polyline.Layer = curve.Layer;
            polyline.Color = curve.Color;

            modelSpace.AppendEntity(polyline);
            transaction.AddNewlyCreatedDBObject(polyline, true);
            string handle = polyline.Handle
                .ToString()
                .ToUpperInvariant();
            curve.Erase();
            return handle;
        }

        // V2 Source: src/autobh_lisp.py:684-702 (BH_LSP)
        private static void CloseSelfHandles(
            Database database,
            IList<string> handles,
            int closedColor,
            ref int changed,
            ref int finalClosed)
        {
            if (handles == null || handles.Count == 0)
            {
                return;
            }
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                for (int index = 0; index < handles.Count; index++)
                {
                    string handle = handles[index];
                    Entity entity = GetEntityByHandle(
                        transaction,
                        database,
                        handle,
                        OpenMode.ForWrite);
                    if (entity == null)
                    {
                        continue;
                    }
                    Polyline light = entity as Polyline;
                    Polyline2d old = entity as Polyline2d;
                    if (light == null && old == null)
                    {
                        continue;
                    }
                    if (IsClosedPolyline(entity))
                    {
                        continue;
                    }
                    try
                    {
                        if (light != null)
                        {
                            CleanLastBulge(light);
                        }
                        SetClosedPolyline(entity);
                        if (closedColor > 0)
                        {
                            SetAci(entity, closedColor);
                        }
                        if (light != null)
                        {
                            CleanPolyVerts(light);
                        }
                        changed++;
                        finalClosed++;
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "Task01Bh: direct close failed for " +
                            handle + ": " + ex.Message);
                    }
                }
                transaction.Commit();
            }
        }

        // V2 Source: src/autobh_lisp.py:703-755 (BH_LSP)
        private static void FinalizeWatchedPolylines(
            Database database,
            string cleanLayer,
            List<string> watchHandles,
            int closedColor,
            ref int changed,
            ref int finalClosed,
            ref int finalOpen)
        {
            if (watchHandles == null || watchHandles.Count == 0)
            {
                return;
            }
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    transaction,
                    database,
                    cleanLayer,
                    null);
                Dictionary<string, bool> seen =
                    new Dictionary<string, bool>(
                        StringComparer.OrdinalIgnoreCase);
                for (int index = 0;
                    index < watchHandles.Count;
                    index++)
                {
                    string handle = watchHandles[index];
                    if (string.IsNullOrEmpty(handle) ||
                        seen.ContainsKey(handle))
                    {
                        continue;
                    }
                    seen[handle] = true;

                    Entity entity = GetEntityByHandle(
                        transaction,
                        database,
                        handle,
                        OpenMode.ForRead);
                    if (entity == null ||
                        layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    entity.UpgradeOpen();

                    Polyline light = entity as Polyline;
                    Polyline2d old = entity as Polyline2d;
                    if (light != null || old != null)
                    {
                        try
                        {
                            if (!IsClosedPolyline(entity))
                            {
                                TryAutoClose(entity, handle);
                            }
                            if (IsClosedPolyline(entity))
                            {
                                changed++;
                                finalClosed++;
                                if (closedColor > 0)
                                {
                                    SetAci(entity, closedColor);
                                }
                            }
                            else
                            {
                                finalOpen++;
                            }
                            if (light != null)
                            {
                                CleanPolyVerts(light);
                            }
                        }
                        catch (System.Exception ex)
                        {
                            PluginLog.Warn(
                                "Task01Bh: finalize failed for " +
                                handle + ": " + ex.Message);
                        }
                    }
                    else if (entity is Line || entity is Arc)
                    {
                        finalOpen++;
                    }
                }
                transaction.Commit();
            }
        }

        // V2 Source: src/autobh_lisp.py:721-743 (BH_LSP)
        private static bool TryAutoClose(
            Entity entity,
            string handle)
        {
            Polyline light = entity as Polyline;
            Polyline2d old = entity as Polyline2d;
            if (light == null && old == null)
            {
                return false;
            }
            BhPoint startPoint;
            BhPoint endPoint;
            if (!TryGetEndpoints(
                entity as Curve,
                handle,
                out startPoint,
                out endPoint))
            {
                return false;
            }
            double length = GetCurveLength(entity as Curve, handle);
            if (length <= 1.0)
            {
                return false;
            }
            double endpointDistance =
                Distance2d(startPoint, endPoint);
            if (endpointDistance > AUTO_CLOSE_TOL)
            {
                return false;
            }
            if (length <= 2.5 * Math.Max(0.1, endpointDistance))
            {
                return false;
            }
            if (light != null)
            {
                CleanLastBulge(light);
            }
            SetClosedPolyline(entity);
            return true;
        }

        // V2 Source: src/autobh_lisp.py:756-763 (BH_LSP)
        private static int RecolorOriginalClosed(
            Database database,
            IList<string> handles,
            int closedColor)
        {
            if (closedColor <= 0 || handles == null || handles.Count == 0)
            {
                return 0;
            }
            int recolored = 0;
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                for (int index = 0; index < handles.Count; index++)
                {
                    string handle = handles[index];
                    Entity entity = GetEntityByHandle(
                        transaction,
                        database,
                        handle,
                        OpenMode.ForWrite);
                    if (entity == null)
                    {
                        continue;
                    }
                    try
                    {
                        SetAci(entity, closedColor);
                        recolored++;
                    }
                    catch (System.Exception ex)
                    {
                        PluginLog.Warn(
                            "Task01Bh: recolor failed for " +
                            handle + ": " + ex.Message);
                    }
                }
                transaction.Commit();
            }
            return recolored;
        }

        // V2 Source: src/autobh_lisp.py:413-455 (bh:clean-last-bulge)
        private static void CleanLastBulge(Polyline polyline)
        {
            if (polyline == null)
            {
                return;
            }
            int count = polyline.NumberOfVertices;
            if (count <= 0)
            {
                return;
            }
            if (count > 2)
            {
                Point2d first = polyline.GetPoint2dAt(0);
                Point2d last = polyline.GetPoint2dAt(count - 1);
                double dx = first.X - last.X;
                double dy = first.Y - last.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < 1e-4)
                {
                    polyline.RemoveVertexAt(count - 1);
                    return;
                }
            }
            polyline.SetBulgeAt(count - 1, 0.0);
        }

        // V2 Source: src/autobh_lisp.py:310-412 (bh:clean-poly-verts)
        private static bool CleanPolyVerts(Polyline polyline)
        {
            if (polyline == null)
            {
                return false;
            }
            int originalCount = polyline.NumberOfVertices;
            List<PolyVertex> original = new List<PolyVertex>();
            for (int index = 0; index < originalCount; index++)
            {
                PolyVertex vertex = new PolyVertex();
                vertex.Point = polyline.GetPoint2dAt(index);
                vertex.Bulge = polyline.GetBulgeAt(index);
                vertex.StartWidth = polyline.GetStartWidthAt(index);
                vertex.EndWidth = polyline.GetEndWidthAt(index);
                original.Add(vertex);
            }

            int minimumCount;
            if (polyline.Closed)
            {
                if (originalCount == 2 &&
                    (Math.Abs(original[0].Bulge) > 1e-6 ||
                     Math.Abs(original[1].Bulge) > 1e-6))
                {
                    minimumCount = 2;
                }
                else
                {
                    minimumCount = 3;
                }
            }
            else
            {
                minimumCount = 2;
            }
            if (originalCount <= minimumCount)
            {
                return false;
            }

            List<PolyVertex> output = new List<PolyVertex>();
            output.Add(original[0]);
            int remaining = originalCount - 1;
            for (int index = 1; index < originalCount; index++)
            {
                remaining--;
                PolyVertex previous = output[output.Count - 1];
                PolyVertex current = original[index];
                double dx =
                    previous.Point.X - current.Point.X;
                double dy =
                    previous.Point.Y - current.Point.Y;
                double chord = Math.Sqrt(dx * dx + dy * dy);
                double sagitta =
                    0.25 * chord * Math.Abs(previous.Bulge);
                if (chord < 0.05 &&
                    sagitta < 0.005 &&
                    output.Count + remaining >= minimumCount)
                {
                    previous.Bulge = current.Bulge;
                }
                else
                {
                    output.Add(current);
                }
            }

            if (polyline.Closed)
            {
                while (output.Count > minimumCount)
                {
                    PolyVertex last = output[output.Count - 1];
                    PolyVertex first = output[0];
                    double dx = last.Point.X - first.Point.X;
                    double dy = last.Point.Y - first.Point.Y;
                    double chord = Math.Sqrt(dx * dx + dy * dy);
                    double sagitta =
                        0.25 * chord * Math.Abs(last.Bulge);
                    if (chord < 0.05 && sagitta < 0.005)
                    {
                        output.RemoveAt(output.Count - 1);
                    }
                    else
                    {
                        break;
                    }
                }
            }

            if (output.Count >= originalCount)
            {
                return false;
            }
            while (polyline.NumberOfVertices > output.Count)
            {
                polyline.RemoveVertexAt(
                    polyline.NumberOfVertices - 1);
            }
            for (int index = 0; index < output.Count; index++)
            {
                PolyVertex vertex = output[index];
                polyline.SetPointAt(index, vertex.Point);
                polyline.SetBulgeAt(index, vertex.Bulge);
                polyline.SetStartWidthAt(index, vertex.StartWidth);
                polyline.SetEndWidthAt(index, vertex.EndWidth);
            }
            return true;
        }

        // V2 Source: src/autobh_lisp.py:263-271 (bh:set-aci)
        private static void SetAci(Entity entity, int aci)
        {
            entity.Color =
                Autodesk.AutoCAD.Colors.Color.FromColorIndex(
                    Autodesk.AutoCAD.Colors.ColorMethod.ByAci,
                    (short)aci);
        }

        // V2 Source: src/autobh_lisp.py:687-701 (BH_LSP)
        private static bool SetClosedPolyline(Entity entity)
        {
            Polyline light = entity as Polyline;
            if (light != null)
            {
                light.Closed = true;
                return true;
            }
            Polyline2d old = entity as Polyline2d;
            if (old != null)
            {
                old.Closed = true;
                return true;
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:196-214 (BH_SCAN_LSP)
        private static bool IsClosedPolyline(Entity entity)
        {
            Polyline light = entity as Polyline;
            if (light != null)
            {
                return light.Closed;
            }
            Polyline2d old = entity as Polyline2d;
            if (old != null)
            {
                return old.Closed;
            }
            return false;
        }

        // V2 Source: src/autobh_lisp.py:707-708 (BH_LSP)
        private static void AddWatchHandle(
            List<string> watchHandles,
            Dictionary<string, bool> watchSeen,
            string handle)
        {
            string normalized =
                (handle ?? "").Trim().ToUpperInvariant();
            if (normalized.Length == 0 ||
                watchSeen.ContainsKey(normalized))
            {
                return;
            }
            watchSeen[normalized] = true;
            watchHandles.Add(normalized);
        }

        // V2 Source: src/autobh_lisp.py:107-123 (bh:layer-info)
        private static BlockTableRecord OpenModelSpace(
            Transaction transaction,
            Database database,
            OpenMode mode)
        {
            BlockTable blockTable = (BlockTable)transaction.GetObject(
                database.BlockTableId,
                OpenMode.ForRead);
            return (BlockTableRecord)transaction.GetObject(
                blockTable[BlockTableRecord.ModelSpace],
                mode);
        }

        // V2 Source: src/autobh.py:207-213 (_parse_scan_output)
        private static bool TryGetEndpoints(
            Curve curve,
            string handle,
            out BhPoint startPoint,
            out BhPoint endPoint)
        {
            startPoint = null;
            endPoint = null;
            if (curve == null)
            {
                return false;
            }
            try
            {
                Point3d start = curve.StartPoint;
                Point3d end = curve.EndPoint;
                startPoint = new BhPoint(start.X, start.Y);
                endPoint = new BhPoint(end.X, end.Y);
                return true;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read endpoints for " +
                    (handle ?? "<unknown>") + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autobh_lisp.py:124-130 (bh:curve-len)
        private static double GetCurveLength(
            Curve curve,
            string handle)
        {
            if (curve == null)
            {
                return 0.0;
            }
            try
            {
                double endParam = curve.EndParam;
                double length =
                    curve.GetDistanceAtParameter(endParam);
                if (double.IsNaN(length) ||
                    double.IsInfinity(length))
                {
                    return 0.0;
                }
                return length;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to read curve length for " +
                    (handle ?? "<unknown>") + ": " + ex.Message);
                return 0.0;
            }
        }

        // V2 Source: src/autobh_lisp.py:521-522 (bh:collect-open-ss)
        private static double Distance2d(
            BhPoint first,
            BhPoint second)
        {
            if (first == null || second == null)
            {
                return double.PositiveInfinity;
            }
            double dx = first.X - second.X;
            double dy = first.Y - second.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // V2 Source: src/autobh_lisp.py:620 (BH_LSP)
        private static Entity GetEntityByHandle(
            Transaction transaction,
            Database database,
            string handle,
            OpenMode mode)
        {
            ObjectId objectId;
            if (!TryResolveHandle(database, handle, out objectId))
            {
                return null;
            }
            if (objectId.IsNull || objectId.IsErased)
            {
                return null;
            }
            try
            {
                return transaction.GetObject(
                    objectId,
                    mode) as Entity;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to open handle " +
                    (handle ?? "") + ": " + ex.Message);
                return null;
            }
        }

        // V2 Source: src/autobh_lisp.py:620 (BH_LSP)
        private static bool TryResolveHandle(
            Database database,
            string handleText,
            out ObjectId objectId)
        {
            objectId = ObjectId.Null;
            long handleValue;
            if (!long.TryParse(
                (handleText ?? "").Trim(),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out handleValue))
            {
                return false;
            }
            try
            {
                objectId = database.GetObjectId(
                    false,
                    new Handle(handleValue),
                    0);
                return !objectId.IsNull;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task01Bh: unable to resolve handle " +
                    (handleText ?? "") + ": " + ex.Message);
                return false;
            }
        }
    }
}
