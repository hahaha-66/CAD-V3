using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Align;
using PureCS.Infra.Cad;
using PureCS.Infra.Storage;

namespace PureCS.Tasks.Common
{
    public static partial class CadScanner
    {
        // V2 Source: src/infra/cad/scanner.py:329-331 (DXF 5 handle)
        private static string SafeHandle(DBObject value)
        {
            return CadEntityUtils.SafeHandle(value, "CadScanner");
        }

        // V2 Source: src/infra/cad/scanner.py:242-255 (ap:bbox)
        private static BBox? TryEntityExtents(Entity entity)
        {
            return TryEntityExtents(entity, false, null, null);
        }

        // V2 Source: src/infra/cad/scanner.py:242-255 (ap:bbox, reusing pre-read MText metrics)
        private static BBox? TryEntityExtents(
            Entity entity,
            bool hasPreReadMTextSize,
            double? preReadActualWidth,
            double? preReadActualHeight)
        {
            if (entity == null)
            {
                return null;
            }
            try
            {
                Extents3d extents = entity.GeometricExtents;
                if (!AlignMath.IsFinite(extents.MinPoint.X) ||
                    !AlignMath.IsFinite(extents.MinPoint.Y) ||
                    !AlignMath.IsFinite(extents.MaxPoint.X) ||
                    !AlignMath.IsFinite(extents.MaxPoint.Y))
                {
                    PluginLog.Warn(
                        "CadScanner: non-finite extents on " +
                        SafeHandle(entity));
                    return null;
                }
                double x0 = Math.Min(extents.MinPoint.X, extents.MaxPoint.X);
                double y0 = Math.Min(extents.MinPoint.Y, extents.MaxPoint.Y);
                double x1 = Math.Max(extents.MinPoint.X, extents.MaxPoint.X);
                double y1 = Math.Max(extents.MinPoint.Y, extents.MaxPoint.Y);
                BBox box = new BBox(x0, y0, x1, y1);
                box = FixDbTextZeroOriginExtents(entity, box);
                return FixMTextZeroOriginExtents(
                    entity,
                    box,
                    hasPreReadMTextSize,
                    preReadActualWidth,
                    preReadActualHeight);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadScanner: unable to read extents on " +
                    SafeHandle(entity) + ": " + ex.Message);
                return null;
            }
        }

        // V2 Source: src/infra/cad/scanner.py:198-200,284-296 ((rtos x 2 6) precision)
        private static double Round6(double value)
        {
            return AlignMath.IsFinite(value)
                ? AlignMath.RoundToEven(value, 6)
                : value;
        }

        private static Point2D? RoundPoint6(Point2D? point)
        {
            if (!point.HasValue)
            {
                return null;
            }
            return new Point2D(Round6(point.Value.X), Round6(point.Value.Y));
        }

        /// <summary>
        /// AutoCAD 2007 .NET DBText.GeometricExtents spuriously unions (0,0,0)
        /// from the inactive AlignmentPoint on cloned/edited entities. Strip
        /// that bogus origin corner using Position/AlignmentPoint and Height.
        /// </summary>
        public static BBox FixDbTextZeroOriginExtents(Entity entity, BBox box)
        {
            DBText dbText = entity as DBText;
            if (dbText == null)
            {
                return box;
            }
            try
            {
                bool useAlign =
                    dbText.HorizontalMode != TextHorizontalMode.TextLeft ||
                    dbText.VerticalMode != TextVerticalMode.TextBase;
                Point3d pos = useAlign ? dbText.AlignmentPoint : dbText.Position;
                if (useAlign &&
                    Math.Abs(pos.X) <= 1.0e-6 &&
                    Math.Abs(pos.Y) <= 1.0e-6)
                {
                    pos = dbText.Position;
                }
                double h = Math.Abs(dbText.Height);
                if (!AlignMath.IsFinite(pos.X) || !AlignMath.IsFinite(pos.Y) ||
                    !AlignMath.IsFinite(h) || h <= 0.0)
                {
                    return box;
                }
                double x0 = box.X0;
                double y0 = box.Y0;
                double x1 = box.X1;
                double y1 = box.Y1;
                double estW = EstimateDbTextWidth(dbText);
                double padX = Math.Max(h * 1.5, 2.0);
                double padY = Math.Max(h * 1.5, 2.0);
                if (Math.Abs(dbText.Rotation) <= 1.0e-6)
                {
                    if (Math.Abs(x0) <= 1.0e-6 && pos.X > padX)
                    {
                        x0 = useAlign
                            ? Math.Max(pos.X - estW, 0.0)
                            : pos.X;
                    }
                    if (Math.Abs(x1) <= 1.0e-6 && pos.X < -padX)
                    {
                        x1 = useAlign
                            ? Math.Min(pos.X + estW, 0.0)
                            : pos.X + estW;
                    }
                    if (Math.Abs(y0) <= 1.0e-6 && pos.Y > padY)
                    {
                        y0 = useAlign
                            ? Math.Max(pos.Y - h, 0.0)
                            : pos.Y;
                    }
                    if (Math.Abs(y1) <= 1.0e-6 && pos.Y < -padY)
                    {
                        y1 = useAlign
                            ? Math.Min(pos.Y + h, 0.0)
                            : pos.Y + h;
                    }
                }
                if (x1 > x0 && y1 > y0)
                {
                    return new BBox(x0, y0, x1, y1);
                }
                return box;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadScanner: unable to normalize DBText extents: " + ex.Message);
                return box;
            }
        }

        /// <summary>
        /// AutoCAD 2007 .NET MText.GeometricExtents also spuriously unions
        /// (0,0,0) on many entities. Strip bogus zero corners outside the
        /// MText Location + reference/actual box span.
        /// </summary>
        private static BBox FixMTextZeroOriginExtents(
            Entity entity,
            BBox box,
            bool hasPreReadMTextSize,
            double? preReadActualWidth,
            double? preReadActualHeight)
        {
            MText mtext = entity as MText;
            if (mtext == null)
            {
                return box;
            }
            try
            {
                Point3d pos = mtext.Location;
                double h = Math.Abs(mtext.TextHeight);
                if (!AlignMath.IsFinite(pos.X) || !AlignMath.IsFinite(pos.Y) ||
                    !AlignMath.IsFinite(h) || h <= 0.0)
                {
                    return box;
                }
                double boxW = Math.Max(0.0, mtext.Width);
                double actW = 0.0;
                double actH = h;
                if (hasPreReadMTextSize)
                {
                    if (preReadActualWidth.HasValue)
                    {
                        actW = Math.Max(0.0, preReadActualWidth.Value);
                    }
                    if (preReadActualHeight.HasValue)
                    {
                        actH = Math.Max(h, preReadActualHeight.Value);
                    }
                }
                else
                {
                    try { actW = Math.Max(0.0, mtext.ActualWidth); }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("CadScanner: unable to read MText ActualWidth: " + ex.Message);
                    }
                    try { actH = Math.Max(h, mtext.ActualHeight); }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("CadScanner: unable to read MText ActualHeight: " + ex.Message);
                    }
                }
                double spanX = Math.Max(boxW, actW);
                if (spanX <= 0.0) spanX = h * 4.0;
                double spanY = actH;
                double minX = pos.X - spanX;
                double maxX = pos.X + spanX;
                double minY = pos.Y - spanY;
                double maxY = pos.Y + spanY;
                if (Math.Abs(mtext.Rotation) > 1.0e-6)
                {
                    double diag = AlignMath.Hypot(spanX, spanY);
                    minX = pos.X - diag;
                    maxX = pos.X + diag;
                    minY = pos.Y - diag;
                    maxY = pos.Y + diag;
                }
                double tol = Math.Max(h * 0.5, 2.0);
                double x0 = box.X0;
                double y0 = box.Y0;
                double x1 = box.X1;
                double y1 = box.Y1;
                if (Math.Abs(x0) <= 1.0e-6 && minX > tol)
                {
                    x0 = pos.X;
                    if (Math.Abs(mtext.Rotation) <= 1.0e-6)
                    {
                        int att = (int)mtext.Attachment;
                        if (att == 2 || att == 5 || att == 8) x0 = pos.X - spanX * 0.5;
                        else if (att == 3 || att == 6 || att == 9) x0 = pos.X - spanX;
                    }
                }
                if (Math.Abs(x1) <= 1.0e-6 && maxX < -tol)
                {
                    x1 = pos.X;
                    if (Math.Abs(mtext.Rotation) <= 1.0e-6)
                    {
                        int att = (int)mtext.Attachment;
                        if (att == 1 || att == 4 || att == 7) x1 = pos.X + spanX;
                        else if (att == 2 || att == 5 || att == 8) x1 = pos.X + spanX * 0.5;
                    }
                }
                if (Math.Abs(y0) <= 1.0e-6 && minY > tol)
                {
                    y0 = pos.Y;
                    if (Math.Abs(mtext.Rotation) <= 1.0e-6)
                    {
                        int att = (int)mtext.Attachment;
                        if (att == 1 || att == 2 || att == 3) y0 = pos.Y - spanY;
                        else if (att == 4 || att == 5 || att == 6) y0 = pos.Y - spanY * 0.5;
                    }
                }
                if (Math.Abs(y1) <= 1.0e-6 && maxY < -tol)
                {
                    y1 = pos.Y;
                    if (Math.Abs(mtext.Rotation) <= 1.0e-6)
                    {
                        int att = (int)mtext.Attachment;
                        if (att == 7 || att == 8 || att == 9) y1 = pos.Y + spanY;
                        else if (att == 4 || att == 5 || att == 6) y1 = pos.Y + spanY * 0.5;
                    }
                }
                if (x1 > x0 && y1 > y0)
                {
                    return new BBox(x0, y0, x1, y1);
                }
                return box;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadScanner: unable to normalize MText extents: " + ex.Message);
                return box;
            }
        }

        private static double EstimateDbTextWidth(DBText dbText)
        {
            string s = dbText.TextString ?? "";
            double factor = dbText.WidthFactor > 0.0 ? dbText.WidthFactor : 1.0;
            double h = Math.Abs(dbText.Height);
            double units = 0.0;
            for (int i = 0; i < s.Length; i++)
            {
                units += s[i] > 127 ? 1.0 : 0.67;
            }
            return Math.Max(h * 0.5, units * h * factor);
        }

        // V2 Source: src/infra/cad/scanner.py:375-388
        // (vla-get-Length guarded on AcDbCurve)
        private static double? TryCurveLength(Entity entity)
        {
            Curve curve = entity as Curve;
            if (curve == null)
            {
                return null;
            }
            try
            {
                double start = curve.StartParam;
                double end = curve.EndParam;
                double length = curve.GetDistanceAtParameter(end) -
                    curve.GetDistanceAtParameter(start);
                return FiniteDouble(length);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadScanner: unable to read curve length on " +
                    SafeHandle(entity) + ": " + ex.Message);
                return null;
            }
        }

        // V2 Source: src/infra/cad/scanner.py:350-356
        // (vl-string-translate CR/LF and pipe)
        private static string SanitizeRaw(string raw)
        {
            string value = raw ?? "";
            value = value.Replace('\r', ' ');
            value = value.Replace('\n', ' ');
            value = value.Replace('|', ' ');
            return value;
        }

        // V2 Source: src/core/align/labels_and_probe.py:621-628
        private static void AddBadPointError(
            Entity entity,
            ScanData result,
            string message)
        {
            if (result == null)
            {
                return;
            }
            result.Errors.Add(new string[] {
                "ERR",
                SafeHandle(entity),
                message ?? ""
            });
        }

        // V2 Source: src/infra/cad/scanner.py:331-336 (finite point)
        private static Point2D? FinitePoint(Point3d point)
        {
            if (!AlignMath.IsFinite(point.X) ||
                !AlignMath.IsFinite(point.Y))
            {
                return null;
            }
            return new Point2D(point.X, point.Y);
        }

        // V2 Source: src/infra/cad/scanner.py:331-336 (finite point)
        private static Point2D? FinitePoint(Point2d point)
        {
            if (!AlignMath.IsFinite(point.X) ||
                !AlignMath.IsFinite(point.Y))
            {
                return null;
            }
            return new Point2D(point.X, point.Y);
        }

        // V2 Source: src/infra/cad/scanner.py:342-346 (MText dir_vec)
        private static Point2D? FiniteVector(Vector3d vector)
        {
            if (!AlignMath.IsFinite(vector.X) ||
                !AlignMath.IsFinite(vector.Y) ||
                !AlignMath.IsFinite(vector.Z))
            {
                return null;
            }
            return new Point2D(vector.X, vector.Y);
        }

        // V2 Source: src/core/align/labels_and_probe.py:350-355
        // (finite_or_none)
        private static double? FiniteDouble(double value)
        {
            return AlignMath.IsFinite(value) ? (double?)value : null;
        }

        // V2 Source: src/core/align/labels_and_probe.py:738-745
        // (bullet padding to vertex count)
        private static void PadBulges(List<double> bulges, int vertexCount)
        {
            if (bulges == null)
            {
                return;
            }
            while (bulges.Count < vertexCount)
            {
                bulges.Add(0.0);
            }
            if (bulges.Count > vertexCount)
            {
                bulges.RemoveRange(vertexCount,
                    bulges.Count - vertexCount);
            }
        }

        // V2 Source: src/infra/cad/scanner.py:234-286 (ap:coords)
        private static void AddPolyline2dVertices(
            Transaction transaction,
            Polyline2d polyline,
            List<Point2D> vertices,
            List<double> bulges)
        {
            bool flip = false;
            try
            {
                flip = polyline.Normal.Z < 0.0;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadScanner: unable to read Polyline2d normal " +
                    SafeHandle(polyline) + ": " + ex.Message);
            }
            foreach (ObjectId vertexId in polyline)
            {
                if (vertexId.IsNull || vertexId.IsErased)
                {
                    continue;
                }
                Vertex2d vertex = transaction.GetObject(
                    vertexId, OpenMode.ForRead) as Vertex2d;
                if (vertex == null ||
                    vertex.VertexType == Vertex2dType.SplineControlVertex)
                {
                    continue;
                }
                Point2D? point = null;
                try
                {
                    point = FinitePoint(
                        polyline.VertexPosition(vertex));
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Vertex2d " +
                        SafeHandle(vertex) + ": " + ex.Message);
                }
                if (!point.HasValue)
                {
                    continue;
                }
                vertices.Add(point.Value);
                double bulge = 0.0;
                try
                {
                    bulge = vertex.Bulge;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Vertex2d bulge " +
                        SafeHandle(vertex) + ": " + ex.Message);
                }
                bulges.Add(flip ? -bulge : bulge);
            }
        }

        // V2 Source: src/infra/cad/scanner.py:234-286
        // (3D polyline vertex extraction)
        private static void AddPolyline3dVertices(
            Transaction transaction,
            Polyline3d polyline,
            List<Point2D> vertices)
        {
            foreach (ObjectId vertexId in polyline)
            {
                if (vertexId.IsNull || vertexId.IsErased)
                {
                    continue;
                }
                PolylineVertex3d vertex = transaction.GetObject(
                    vertexId, OpenMode.ForRead) as PolylineVertex3d;
                if (vertex == null)
                {
                    continue;
                }
                try
                {
                    Point2D? point = FinitePoint(vertex.Position);
                    if (point.HasValue)
                    {
                        vertices.Add(point.Value);
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read PolylineVertex3d " +
                        SafeHandle(vertex) + ": " + ex.Message);
                }
            }
        }

        // V2 Source: src/infra/cad/scanner.py:234-286
        // (curve sampling for ELLIPSE, SPLINE, ARC, LINE)
        private static void SampleCurve(
            Curve curve,
            bool closed,
            List<Point2D> vertices)
        {
            if (curve == null)
            {
                return;
            }
            if (curve is Line)
            {
                try
                {
                    Line line = (Line)curve;
                    Point2D? startPt = FinitePoint(line.StartPoint);
                    Point2D? endPt = FinitePoint(line.EndPoint);
                    if (startPt.HasValue)
                    {
                        vertices.Add(startPt.Value);
                    }
                    if (endPt.HasValue)
                    {
                        vertices.Add(endPt.Value);
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Line endpoints " +
                        SafeHandle(curve) + ": " + ex.Message);
                }
                return;
            }
            try
            {
                double start = curve.StartParam;
                double end = curve.EndParam;
                int steps = closed ? 64 : 24;
                for (int index = 0; index <= steps; index++)
                {
                    if (closed && index == steps)
                    {
                        break;
                    }
                    double parameter = start +
                        (end - start) * ((double)index / (double)steps);
                    Point2D? point = FinitePoint(
                        curve.GetPointAtParameter(parameter));
                    if (point.HasValue)
                    {
                        vertices.Add(point.Value);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadScanner: unable to sample curve " +
                    SafeHandle(curve) + ": " + ex.Message);
            }
        }

        // V2 Source: src/infra/cad/scanner.py:309-405 (closed test)
        private static bool IsExtendedCurveClosed(Entity entity)
        {
            if (entity is Polyline2d)
            {
                try
                {
                    return ((Polyline2d)entity).Closed;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Polyline2d closed " +
                        SafeHandle(entity) + ": " + ex.Message);
                    return false;
                }
            }
            if (entity is Polyline3d)
            {
                try
                {
                    return ((Polyline3d)entity).Closed;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Polyline3d closed " +
                        SafeHandle(entity) + ": " + ex.Message);
                    return false;
                }
            }
            if (entity is Spline)
            {
                try
                {
                    return ((Spline)entity).Closed;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Spline closed " +
                        SafeHandle(entity) + ": " + ex.Message);
                    return false;
                }
            }
            if (entity is Ellipse)
            {
                try
                {
                    return ((Ellipse)entity).Closed;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Ellipse closed " +
                        SafeHandle(entity) + ": " + ex.Message);
                    return false;
                }
            }
            return false;
        }

        // V2 Source: src/infra/cad/scanner.py:309-405 (extended curves)
        private static string ExtendedCurveType(Entity entity)
        {
            if (entity is Polyline2d) return "AcDb2dPolyline";
            if (entity is Polyline3d) return "AcDb3dPolyline";
            if (entity is Ellipse) return "AcDbEllipse";
            if (entity is Spline) return "AcDbSpline";
            if (entity is Arc) return "AcDbArc";
            if (entity is Line) return "AcDbLine";
            return "";
        }

        // V2 Source: src/infra/cad/scanner.py:309-405 (extended curves)
        private static void ReadExtendedCurve(
            Transaction transaction,
            Entity entity,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result)
        {
            string etype = ExtendedCurveType(entity);
            if (etype.Length == 0)
            {
                return;
            }
            bool closed = IsExtendedCurveClosed(entity);
            List<Point2D> vertices = new List<Point2D>();
            List<double> bulges = new List<double>();
            if (entity is Polyline2d)
            {
                AddPolyline2dVertices(transaction,
                    (Polyline2d)entity, vertices, bulges);
            }
            else if (entity is Polyline3d)
            {
                AddPolyline3dVertices(transaction,
                    (Polyline3d)entity, vertices);
            }
            else
            {
                SampleCurve(entity as Curve, closed, vertices);
            }
            if (vertices.Count == 0)
            {
                AddBadPointError(entity, result,
                    "损坏的轮廓字段（NaN/Inf/非数字）");
                return;
            }
            PadBulges(bulges, vertices.Count);
            BBox? extents = TryEntityExtents(entity);
            Point2D? p10 = vertices[0];
            double? area = null;
            if (closed)
            {
                try
                {
                    Curve curve = entity as Curve;
                    if (curve != null)
                    {
                        area = FiniteDouble(curve.Area);
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read curve area " +
                        SafeHandle(entity) + ": " + ex.Message);
                }
            }
            double? radius = null;
            if (entity is Arc)
            {
                try
                {
                    radius = FiniteDouble(((Arc)entity).Radius);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "CadScanner: unable to read Arc radius " +
                        SafeHandle(entity) + ": " + ex.Message);
                }
            }
            string handle = SafeHandle(entity);
            ScanContour contour = new ScanContour();
            contour.Handle = handle;
            contour.EType = etype;
            contour.Layer = entity.Layer ?? "";
            contour.Color = entity.ColorIndex;
            contour.EffectiveColor = EffectiveColor(transaction,
                contour.Color.Value, contour.Layer, layerCache, layerTable);
            bool hasBulge = false;
            for (int index = 0; index < bulges.Count; index++)
            {
                if (Math.Abs(bulges[index]) > 1.0e-12)
                {
                    hasBulge = true;
                    break;
                }
            }
            contour.Flags = (closed ? 1 : 0) | (hasBulge ? 128 : 0);
            contour.Closed = closed;
            contour.Area = area;
            contour.Length = TryCurveLength(entity);
            contour.Radius = radius;
            contour.P10 = p10;
            contour.LL = extents.HasValue
                ? new Point2D(extents.Value.X0, extents.Value.Y0) : (Point2D?)null;
            contour.UR = extents.HasValue
                ? new Point2D(extents.Value.X1, extents.Value.Y1) : (Point2D?)null;
            contour.Bulges = bulges;
            result.VerticesMap[handle] = new List<Point2D>(vertices);
            result.Contours.Add(contour);
        }

        // V2 Source: src/align_cad.py:849-935 + load_probe
        // (scan-to-dictionary golden comparison)
        public static Dictionary<string, object> ScanToDictionary(
            ScanData scan)
        {
            Dictionary<string, object> root =
                new Dictionary<string, object>();
            List<object> texts = new List<object>();
            List<object> contours = new List<object>();
            List<object> blocks = new List<object>();
            List<object> errors = new List<object>();
            Dictionary<string, object> verticesMap =
                new Dictionary<string, object>();
            if (scan == null)
            {
                root["texts"] = texts;
                root["contours"] = contours;
                root["blocks"] = blocks;
                root["vertices_map"] = verticesMap;
                root["errors"] = errors;
                return root;
            }
            for (int index = 0; index < scan.Texts.Count; index++)
            {
                texts.Add(TextToDictionary(scan.Texts[index]));
            }
            for (int index = 0; index < scan.Contours.Count; index++)
            {
                contours.Add(ContourToDictionary(scan.Contours[index]));
            }
            for (int index = 0; index < scan.Blocks.Count; index++)
            {
                blocks.Add(BlockToDictionary(scan.Blocks[index]));
            }
            for (int index = 0; index < scan.Errors.Count; index++)
            {
                string[] fields = scan.Errors[index] ??
                    new string[0];
                List<object> row = new List<object>();
                for (int field = 0; field < fields.Length; field++)
                {
                    row.Add(fields[field] ?? "");
                }
                errors.Add(row);
            }
            foreach (KeyValuePair<string, List<Point2D>> pair
                in scan.VerticesMap)
            {
                List<object> points = new List<object>();
                if (pair.Value != null)
                {
                    for (int index = 0; index < pair.Value.Count; index++)
                    {
                        points.Add(PointArray(pair.Value[index]));
                    }
                }
                verticesMap[pair.Key] = points;
            }
            root["texts"] = texts;
            root["contours"] = contours;
            root["blocks"] = blocks;
            root["vertices_map"] = verticesMap;
            root["errors"] = errors;
            return root;
        }

        // V2 Source: src/align_cad.py:849-935 (DQ input JSON)
        public static string ScanToJson(ScanData scan)
        {
            return MiniJson.Serialize(
                ScanToDictionary(scan), false, true, -1);
        }

        // V2 Source: src/core/align/labels_and_probe.py:571-690
        // (load_probe text keys)
        private static Dictionary<string, object> TextToDictionary(
            ScanText row)
        {
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            if (row == null)
            {
                return result;
            }
            result["handle"] = row.Handle ?? "";
            result["etype"] = row.EType ?? "";
            result["layer"] = row.Layer ?? "";
            result["color"] = row.Color.HasValue
                ? (object)row.Color.Value : null;
            result["effective_color"] = row.EffectiveColor.HasValue
                ? (object)row.EffectiveColor.Value
                : (row.Color.HasValue ? (object)row.Color.Value : null);
            result["raw"] = row.Raw ?? "";
            result["label"] = row.Label ?? "";
            result["insert"] = PointArray(row.Insert);
            result["raw_insert"] = PointArray(row.RawInsert);
            result["align_point"] = PointArray(row.AlignPoint);
            result["dir_vec"] = PointArray(row.DirVec);
            result["rotation"] = row.Rotation.HasValue
                ? (object)row.Rotation.Value : null;
            result["height"] = row.Height.HasValue
                ? (object)row.Height.Value : null;
            result["width"] = row.Width.HasValue
                ? (object)row.Width.Value : null;
            result["actual_width"] = row.ActualWidth.HasValue
                ? (object)row.ActualWidth.Value : null;
            result["actual_height"] = row.ActualHeight.HasValue
                ? (object)row.ActualHeight.Value : null;
            result["attachment"] = row.Attachment.HasValue
                ? (object)row.Attachment.Value : null;
            result["ll"] = PointArray(row.LL);
            result["ur"] = PointArray(row.UR);
            result["raw_ll"] = PointArray(row.RawLL);
            result["raw_ur"] = PointArray(row.RawUR);
            return result;
        }

        // V2 Source: src/core/align/labels_and_probe.py:658-689
        private static Dictionary<string, object> ContourToDictionary(
            ScanContour row)
        {
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            if (row == null)
            {
                return result;
            }
            result["handle"] = row.Handle ?? "";
            result["etype"] = row.EType ?? "";
            result["layer"] = row.Layer ?? "";
            result["color"] = row.Color.HasValue
                ? (object)row.Color.Value : null;
            result["effective_color"] = row.EffectiveColor.HasValue
                ? (object)row.EffectiveColor.Value
                : (row.Color.HasValue ? (object)row.Color.Value : null);
            result["flags"] = row.Flags;
            result["closed"] = row.Closed;
            result["area"] = row.Area.HasValue
                ? (object)row.Area.Value : null;
            result["length"] = row.Length.HasValue
                ? (object)row.Length.Value : null;
            result["radius"] = row.Radius.HasValue
                ? (object)row.Radius.Value : null;
            result["p10"] = PointArray(row.P10);
            result["ll"] = PointArray(row.LL);
            result["ur"] = PointArray(row.UR);
            List<object> bulges = new List<object>();
            if (row.Bulges != null)
            {
                for (int index = 0; index < row.Bulges.Count; index++)
                {
                    bulges.Add(row.Bulges[index]);
                }
            }
            result["bulges"] = bulges;
            return result;
        }

        // V2 Source: src/core/align/labels_and_probe.py:681-688
        private static Dictionary<string, object> BlockToDictionary(
            ScanBlock row)
        {
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            if (row == null)
            {
                return result;
            }
            result["handle"] = row.Handle ?? "";
            result["etype"] = row.EType ?? "";
            result["layer"] = row.Layer ?? "";
            result["color"] = row.Color.HasValue
                ? (object)row.Color.Value : null;
            result["effective_color"] = row.EffectiveColor.HasValue
                ? (object)row.EffectiveColor.Value
                : (row.Color.HasValue ? (object)row.Color.Value : null);
            result["insert"] = PointArray(row.Insert);
            result["ll"] = PointArray(row.LL);
            result["ur"] = PointArray(row.UR);
            return result;
        }

        // V2 Source: src/core/align/labels_and_probe.py:329-339
        private static object PointArray(Point2D? point)
        {
            if (!point.HasValue)
            {
                return null;
            }
            List<object> result = new List<object>();
            result.Add(point.Value.X);
            result.Add(point.Value.Y);
            return result;
        }
    }
}
