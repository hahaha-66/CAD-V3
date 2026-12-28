using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Align;
using PureCS.Infra.Cad;

namespace PureCS.Tasks.Common
{
    /// <summary>
    /// Options for the PureCS model-space scanner. Defaults mirror V2
    /// scanner.py; extended curves are opt-in to keep DQ scans 1:1.
    /// </summary>
    public sealed class CadScanOptions
    {
        public List<string> SelectionHandles;
        public List<string> OnlyLayers;
        public List<string> ExcludeLayers;
        public string CleanLayer;
        public bool TextsOnly;
        public bool IncludeExtendedCurves;
        public bool SkipLockedLayers;
        public object Features;

        // V2 Source: src/infra/cad/scanner.py:21-358 (scan_lisp)
        public CadScanOptions()
        {
            SelectionHandles = new List<string>();
            OnlyLayers = new List<string>();
            ExcludeLayers = new List<string>();
            CleanLayer = "";
            TextsOnly = false;
            IncludeExtendedCurves = false;
            SkipLockedLayers = true;
            Features = null;
        }
    }

    /// <summary>
    /// Pure C# translation of V2 src/infra/cad/scanner.py plus
    /// core.align.labels_and_probe.load_probe post-processing.
    /// </summary>
    public static partial class CadScanner
    {
        private sealed class CadLayerState
        {
            public bool Exists;
            public bool Frozen;
            public bool Off;
            public bool Locked;
            public int Aci;

            // V2 Source: src/infra/cad/scanner.py:181-230 (ap:layer-vis)
            public CadLayerState()
            {
                Exists = false;
                Frozen = false;
                Off = false;
                Locked = false;
                Aci = 7;
            }
        }

        // V2 Source: src/infra/cad/scanner.py:548-593 (scan_document)
        public static ScanData ScanModelSpace(Database database)
        {
            return ScanModelSpace(database, new CadScanOptions());
        }

        // V2 Source: src/infra/cad/scanner.py:548-593 (scan_document)
        public static ScanData ScanModelSpace(
            Database database,
            CadScanOptions options)
        {
            if (database == null)
            {
                throw new ArgumentNullException("database");
            }
            CadScanOptions opts = options ?? new CadScanOptions();
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                ScanData result = ScanModelSpace(transaction, database, opts);
                transaction.Commit();
                return result;
            }
        }

        // V2 Source: src/infra/cad/scanner.py:21-547 (scan_lisp)
        public static ScanData ScanModelSpace(
            Transaction transaction,
            Database database,
            CadScanOptions options)
        {
            if (transaction == null)
            {
                throw new ArgumentNullException("transaction");
            }
            if (database == null)
            {
                throw new ArgumentNullException("database");
            }
            CadScanOptions opts = options ?? new CadScanOptions();
            ScanData result = new ScanData();
            List<string> handles = CleanHandles(opts.SelectionHandles);
            List<string> onlyLayers = CleanLayers(opts.OnlyLayers);
            Dictionary<string, bool> onlyLayerSet = BuildLayerSet(onlyLayers);
            Dictionary<string, bool> excluded = BuildExcludedSet(opts);
            Dictionary<string, CadLayerState> layerCache =
                new Dictionary<string, CadLayerState>(
                    StringComparer.OrdinalIgnoreCase);

            BlockTable blockTable = (BlockTable)transaction.GetObject(
                database.BlockTableId, OpenMode.ForRead);
            ObjectId modelSpaceId = blockTable[BlockTableRecord.ModelSpace];
            BlockTableRecord modelSpace = (BlockTableRecord)transaction.GetObject(
                modelSpaceId, OpenMode.ForRead);
            LayerTable layerTable = (LayerTable)transaction.GetObject(
                database.LayerTableId, OpenMode.ForRead);

            bool keepHidden = handles.Count > 0;
            if (keepHidden)
            {
                // V2 scanner.py: clean_handles makes keep_hidden=T for both the
                // layer loop and the handle loop; isolation is still skipped.
                if (onlyLayers.Count > 0)
                {
                    foreach (ObjectId id in modelSpace)
                    {
                        if (id.IsNull || id.IsErased) continue;
                        Entity entity = transaction.GetObject(
                            id, OpenMode.ForRead) as Entity;
                        if (entity == null || string.IsNullOrEmpty(entity.Layer))
                            continue;
                        if (!onlyLayerSet.ContainsKey(entity.Layer.Trim()))
                            continue;
                        if (!IsModelSpaceTypeSupported(entity, opts, false) ||
                            XDataIc.IsIsolated(entity))
                            continue;
                        ProcessEntity(transaction, entity, opts,
                            layerCache, layerTable, result);
                    }
                    for (int index = 0; index < handles.Count; index++)
                    {
                        ProcessHandle(handles[index], transaction, database,
                            opts, layerCache, layerTable, result, onlyLayerSet);
                    }
                }
                else
                {
                    for (int index = 0; index < handles.Count; index++)
                    {
                        ProcessHandle(handles[index], transaction, database,
                            opts, layerCache, layerTable, result, null);
                    }
                }
            }
            else
            {
                foreach (ObjectId id in modelSpace)
                {
                    if (id.IsNull || id.IsErased) continue;
                    Entity entity = transaction.GetObject(
                        id, OpenMode.ForRead) as Entity;
                    if (entity == null) continue;
                    if (!IsModelSpaceTypeSupported(entity, opts, false))
                        continue;
                    if (onlyLayers.Count > 0 &&
                        !onlyLayerSet.ContainsKey((entity.Layer ?? "").Trim()))
                        continue;
                    CadLayerState layerState = GetLayerState(
                        transaction, layerCache, layerTable, entity.Layer);
                    if (!IsLayerVisible(layerState, opts.SkipLockedLayers))
                        continue;
                    string layerUpper = (entity.Layer ?? "").Trim()
                        .ToUpperInvariant();
                    if (layerUpper.Length > 0 &&
                        excluded.ContainsKey(layerUpper))
                        continue;
                    if (XDataIc.IsIsolated(entity)) continue;
                    ProcessEntity(transaction, entity, opts,
                        layerCache, layerTable, result);
                }
            }
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:28-46 (only_handles cleaning)
        private static List<string> CleanHandles(IEnumerable<string> rawHandles)
        {
            List<string> result = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (rawHandles == null) return result;
            foreach (string raw in rawHandles)
            {
                string handle = (raw ?? "").Trim().ToUpperInvariant();
                if (handle.Length == 0 || seen.ContainsKey(handle)) continue;
                if (!IsHexHandle(handle)) continue;
                seen[handle] = true;
                result.Add(handle);
            }
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:31-46 (layer lists cleaning)
        private static List<string> CleanLayers(IEnumerable<string> rawLayers)
        {
            List<string> result = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (rawLayers == null) return result;
            foreach (string raw in rawLayers)
            {
                string layer = (raw ?? "").Trim();
                if (layer.Length == 0 || seen.ContainsKey(layer)) continue;
                seen[layer] = true;
                result.Add(layer);
            }
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:35-92 (only_layers handling)
        private static Dictionary<string, bool> BuildLayerSet(
            IList<string> layers)
        {
            Dictionary<string, bool> result =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (layers == null) return result;
            for (int index = 0; index < layers.Count; index++)
            {
                string layer = (layers[index] ?? "").Trim();
                if (layer.Length > 0) result[layer] = true;
            }
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:46-77 (exclude_layers handling)
        private static Dictionary<string, bool> BuildExcludedSet(
            CadScanOptions options)
        {
            Dictionary<string, bool> result =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<string> layers = new List<string>();
            if (options != null)
            {
                if (!string.IsNullOrEmpty(options.CleanLayer) &&
                    options.CleanLayer.Trim().Length > 0)
                    layers.Add(options.CleanLayer.Trim());
                if (options.ExcludeLayers != null)
                {
                    for (int index = 0;
                        index < options.ExcludeLayers.Count; index++)
                    {
                        string layer =
                            (options.ExcludeLayers[index] ?? "").Trim();
                        if (layer.Length > 0) layers.Add(layer);
                    }
                }
            }
            for (int index = 0; index < layers.Count; index++)
                result[layers[index].ToUpperInvariant()] = true;
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:181-230 (ap:layer-vis)
        private static CadLayerState GetLayerState(
            Transaction transaction,
            Dictionary<string, CadLayerState> cache,
            LayerTable layerTable,
            string layerName)
        {
            string key = (layerName ?? "").Trim().ToUpperInvariant();
            if (key.Length == 0) return new CadLayerState();
            CadLayerState cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            CadLayerState state = new CadLayerState();
            try
            {
                if (layerTable != null && layerTable.Has(layerName))
                {
                    LayerTableRecord record =
                        (LayerTableRecord)transaction.GetObject(
                            layerTable[layerName], OpenMode.ForRead);
                    state.Exists = true;
                    state.Frozen = record.IsFrozen;
                    state.Off = record.IsOff;
                    state.Locked = record.IsLocked;
                    int colorIndex = record.EntityColor.ColorIndex;
                    state.Aci = colorIndex == 0 ? 7 : Math.Abs(colorIndex);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("CadScanner: unable to inspect layer '" +
                    (layerName ?? "") + "': " + ex.Message);
            }
            cache[key] = state;
            return state;
        }

        // V2 Source: src/infra/cad/scanner.py:181-193 (ap:layer-vis)
        private static bool IsLayerVisible(CadLayerState state, bool skipLocked)
        {
            if (state == null || !state.Exists) return true;
            if (state.Frozen || state.Off) return false;
            if (skipLocked && state.Locked) return false;
            return true;
        }

        // V2 Source: src/infra/cad/scanner.py:195-230 (ap:visible-color)
        private static int EffectiveColor(
            Transaction transaction,
            int rawColor,
            string layerName,
            Dictionary<string, CadLayerState> cache,
            LayerTable layerTable)
        {
            if (rawColor == 0) return 7;
            if (rawColor == 256)
            {
                CadLayerState state = GetLayerState(
                    transaction, cache, layerTable, layerName);
                return state.Aci > 0 ? state.Aci : 7;
            }
            return rawColor;
        }

        // V2 Source: src/infra/cad/scanner.py:328-334 (type whitelist)
        private static bool IsModelSpaceTypeSupported(
            Entity entity,
            CadScanOptions options,
            bool allowTopLevelAttribute)
        {
            if (entity == null) return false;
            if (entity is AttributeReference)
                return allowTopLevelAttribute;
            if (entity is DBText || entity is MText ||
                entity is BlockReference)
                return true;
            if (options != null && options.TextsOnly) return false;
            if (entity is Polyline || entity is Circle) return true;
            if (options != null && options.IncludeExtendedCurves)
            {
                return entity is Polyline2d || entity is Polyline3d ||
                    entity is Ellipse || entity is Spline ||
                    entity is Arc || entity is Line;
            }
            return false;
        }

        // V2 Source: src/infra/cad/scanner.py:72-146 (handle loop)
        private static void ProcessHandle(
            string handle,
            Transaction transaction,
            Database database,
            CadScanOptions options,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result,
            Dictionary<string, bool> skipLayerSet)
        {
            ObjectId id = ResolveHandle(database, handle);
            if (id.IsNull || id.IsErased) return;
            Entity entity = transaction.GetObject(
                id, OpenMode.ForRead) as Entity;
            if (entity == null) return;
            // V2 scanner.py:82-86: when only_layers is also supplied, the
            // handle loop only processes handles whose layer is NOT already
            // covered by the layer loop (so layer members are never duplicated
            // and explicit handles outside only_layers are still included).
            if (skipLayerSet != null && !string.IsNullOrEmpty(entity.Layer) &&
                skipLayerSet.ContainsKey(entity.Layer.Trim()))
                return;
            if (!IsModelSpaceTypeSupported(entity, options, true)) return;
            if (XDataIc.IsIsolated(entity)) return;
            ProcessEntity(transaction, entity, options,
                layerCache, layerTable, result);
        }

        // V2 Source: src/infra/cad/scanner.py:551-560 (handle lookup)
        private static ObjectId ResolveHandle(Database database, string handle)
        {
            if (database == null || string.IsNullOrEmpty(handle))
                return ObjectId.Null;
            try
            {
                long numeric = long.Parse(handle,
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return database.GetObjectId(false, new Handle(numeric), 0);
            }
            catch (Exception ex)
            {
                PluginLog.Warn("CadScanner: unable to resolve handle '" +
                    handle + "': " + ex.Message);
                return ObjectId.Null;
            }
        }

        // V2 Source: src/infra/cad/scanner.py:309-485 (ap:one dispatch)
        private static void ProcessEntity(
            Transaction transaction,
            Entity entity,
            CadScanOptions options,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result)
        {
            if (entity == null) return;
            try
            {
                if (entity is BlockReference)
                {
                    ReadBlock(transaction, (BlockReference)entity, options,
                        layerCache, layerTable, result);
                    return;
                }
                if (entity is MText)
                {
                    ReadText(transaction, entity, "AcDbMText", options,
                        layerCache, layerTable, result, false);
                    return;
                }
                if (entity is AttributeReference)
                {
                    ReadText(transaction, entity, "AcDbAttribute", options,
                        layerCache, layerTable, result, false);
                    return;
                }
                if (entity is DBText)
                {
                    ReadText(transaction, entity, "AcDbText", options,
                        layerCache, layerTable, result, false);
                    return;
                }
                if (options != null && options.TextsOnly) return;
                if (entity is Polyline)
                {
                    ReadPolyline(transaction, (Polyline)entity,
                        layerCache, layerTable, result);
                    return;
                }
                if (entity is Circle)
                {
                    ReadCircle(transaction, (Circle)entity,
                        layerCache, layerTable, result);
                    return;
                }
                if (options != null && options.IncludeExtendedCurves)
                {
                    ReadExtendedCurve(transaction, entity,
                        layerCache, layerTable, result);
                }
            }
            catch (Exception ex)
            {
                string handle = SafeHandle(entity);
                PluginLog.Warn("CadScanner: failed to scan entity " +
                    (handle.Length > 0 ? handle : "?") + ": " + ex.Message);
                result.Errors.Add(new string[] {
                    "ERR", handle, ex.Message
                });
            }
        }

        // V2 Source: src/infra/cad/scanner.py:335-362 + load_probe 571-690
        private static void ReadText(
            Transaction transaction,
            Entity entity,
            string etype,
            CadScanOptions options,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result,
            bool requireNonEmpty)
        {
            string raw;
            Point2D? position;
            Point2D? alignPoint = null;
            Point2D? dirVector = null;
            double? rotation = null;
            double? height = null;
            double? width = null;
            double? actualWidth = null;
            double? actualHeight = null;
            int? attachment = null;
            bool isMText = etype == "AcDbMText";

            if (entity is MText)
            {
                MText mtext = (MText)entity;
                raw = mtext.Contents;
                position = FinitePoint(mtext.Location);
                rotation = FiniteDouble(mtext.Rotation);
                height = FiniteDouble(mtext.TextHeight);
                width = FiniteDouble(mtext.Width);
                attachment = (int)mtext.Attachment;
                try
                {
                    dirVector = FiniteVector(mtext.Direction);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to read MText direction " +
                        SafeHandle(entity) + ": " + ex.Message);
                }
                try
                {
                    actualWidth = FiniteDouble(mtext.ActualWidth);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to read MText ActualWidth " +
                        SafeHandle(entity) + ": " + ex.Message);
                }
                try
                {
                    actualHeight = FiniteDouble(mtext.ActualHeight);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to read MText ActualHeight " +
                        SafeHandle(entity) + ": " + ex.Message);
                }
            }
            else if (entity is AttributeReference)
            {
                AttributeReference attribute = (AttributeReference)entity;
                raw = attribute.TextString;
                position = FinitePoint(attribute.Position);
                rotation = FiniteDouble(attribute.Rotation);
                height = FiniteDouble(attribute.Height);
                width = FiniteDouble(attribute.WidthFactor);
                if ((int)attribute.HorizontalMode != 0 ||
                    (int)attribute.VerticalMode != 0)
                    alignPoint = FinitePoint(attribute.AlignmentPoint);
            }
            else
            {
                DBText text = (DBText)entity;
                raw = text.TextString;
                position = FinitePoint(text.Position);
                rotation = FiniteDouble(text.Rotation);
                height = FiniteDouble(text.Height);
                width = FiniteDouble(text.WidthFactor);
                if ((int)text.HorizontalMode != 0 ||
                    (int)text.VerticalMode != 0)
                    alignPoint = FinitePoint(text.AlignmentPoint);
            }

            raw = SanitizeRaw(raw);
            if (requireNonEmpty && raw.Length == 0) return;
            if (!position.HasValue)
            {
                AddBadPointError(entity, result,
                    "损坏的文字字段（NaN/Inf/非数字）");
                return;
            }
            if (alignPoint.HasValue &&
                Math.Abs(alignPoint.Value.X) <= 1.0e-6 &&
                Math.Abs(alignPoint.Value.Y) <= 1.0e-6 &&
                AlignMath.Hypot(position.Value.X, position.Value.Y) > 1.0)
                alignPoint = null;

            BBox? extents = TryEntityExtents(entity);
            Point2D? ll = null;
            Point2D? ur = null;
            if (extents.HasValue)
            {
                ll = new Point2D(extents.Value.X0, extents.Value.Y0);
                ur = new Point2D(extents.Value.X1, extents.Value.Y1);
            }
            int rawColor = entity.ColorIndex;
            string layer = entity.Layer ?? "";
            int effective = EffectiveColor(transaction, rawColor, layer,
                layerCache, layerTable);

            ScanText row = new ScanText();
            row.Handle = SafeHandle(entity);
            row.EType = etype;
            row.Layer = layer;
            row.Color = rawColor;
            row.EffectiveColor = effective;
            row.Raw = raw;
            row.Label = LabelsAndProbe.ExtractLabel(raw, options.Features);
            row.Insert = position;
            row.RawInsert = position;
            row.AlignPoint = alignPoint;
            row.DirVec = isMText ? dirVector : null;
            row.Rotation = rotation;
            row.Height = height;
            row.Width = width;
            row.ActualWidth = actualWidth;
            row.ActualHeight = actualHeight;
            row.Attachment = attachment;
            row.LL = ll;
            row.UR = ur;
            row.RawLL = ll;
            row.RawUR = ur;

            Point2D? anchor = LabelsAndProbe.TextAnchor(row);
            if (anchor.HasValue) row.Insert = anchor;
            if (isMText)
            {
                BBox? visualBox = LabelsAndProbe._text_visual_bbox(row);
                if (visualBox.HasValue)
                {
                    row.LL = new Point2D(visualBox.Value.X0, visualBox.Value.Y0);
                    row.UR = new Point2D(visualBox.Value.X1, visualBox.Value.Y1);
                }
            }
            result.Texts.Add(row);
        }

        // V2 Source: src/infra/cad/scanner.py:363-405 + 234-286
        private static void ReadPolyline(
            Transaction transaction,
            Polyline polyline,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result)
        {
            int vertexCount = polyline.NumberOfVertices;
            bool isClosed = polyline.Closed;
            double? length = TryCurveLength(polyline);
            if (!isClosed)
            {
                try
                {
                    Point3d start = polyline.StartPoint;
                    Point3d end = polyline.EndPoint;
                    if (length.HasValue && length.Value > 1.0 &&
                        AlignMath.Hypot(start.X - end.X, start.Y - end.Y) <= 0.1)
                        isClosed = true;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to inspect polyline " +
                        "endpoints " + SafeHandle(polyline) + ": " + ex.Message);
                }
            }
            if (!isClosed) return;

            Point2D? p10 = null;
            if (vertexCount > 0)
            {
                try
                {
                    p10 = RoundPoint6(FinitePoint(polyline.GetPoint2dAt(0)));
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to read polyline first " +
                        "point " + SafeHandle(polyline) + ": " + ex.Message);
                }
            }
            if (!p10.HasValue)
            {
                AddBadPointError(polyline, result,
                    "损坏的轮廓字段（NaN/Inf/非数字）");
                return;
            }
            BBox? extents = TryEntityExtents(polyline);
            if (!extents.HasValue)
            {
                AddBadPointError(polyline, result,
                    "损坏的轮廓字段（NaN/Inf/非数字）");
                return;
            }
            double? area = null;
            try
            {
                area = FiniteDouble(polyline.Area);
            }
            catch (Exception ex)
            {
                PluginLog.Warn("CadScanner: unable to read polyline area " +
                    SafeHandle(polyline) + ": " + ex.Message);
            }

            List<Point2D> vertices = new List<Point2D>();
            List<double> bulges = new List<double>();
            if (vertexCount > 0)
            {
                Vector3d normal;
                try { normal = polyline.Normal; }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to read polyline normal " +
                        SafeHandle(polyline) + ": " + ex.Message);
                    normal = Vector3d.ZAxis;
                }
                bool flip = normal.Z < 0.0;
                Matrix3d planeToWorld = flip
                    ? Matrix3d.PlaneToWorld(normal)
                    : Matrix3d.Identity;
                double elevation = 0.0;
                try { elevation = polyline.Elevation; }
                catch (Exception ex)
                {
                    PluginLog.Warn("CadScanner: unable to read polyline " +
                        "elevation " + SafeHandle(polyline) + ": " + ex.Message);
                }
                for (int index = 0; index < vertexCount; index++)
                {
                    Point2d rawPoint = polyline.GetPoint2dAt(index);
                    Point2D point;
                    if (flip)
                    {
                        Point3d world = new Point3d(rawPoint.X, rawPoint.Y,
                            elevation).TransformBy(planeToWorld);
                        point = new Point2D(world.X, world.Y);
                    }
                    else
                    {
                        point = new Point2D(rawPoint.X, rawPoint.Y);
                    }
                    vertices.Add(new Point2D(Round6(point.X), Round6(point.Y)));
                    double bulge = polyline.GetBulgeAt(index);
                    bulges.Add(Round6(flip ? -bulge : bulge));
                }
            }
            string handle = SafeHandle(polyline);
            if (vertices.Count > 0)
                result.VerticesMap[handle] = new List<Point2D>(vertices);
            PadBulges(bulges, vertices.Count);

            ScanContour contour = new ScanContour();
            contour.Handle = handle;
            contour.EType = "AcDbPolyline";
            contour.Layer = polyline.Layer ?? "";
            contour.Color = polyline.ColorIndex;
            contour.EffectiveColor = EffectiveColor(transaction,
                contour.Color.Value, contour.Layer, layerCache, layerTable);
            contour.Flags = 1 | (polyline.Plinegen ? 128 : 0);
            contour.Closed = true;
            contour.Area = area;
            contour.Length = length;
            contour.Radius = null;
            contour.P10 = p10;
            contour.LL = new Point2D(Round6(extents.Value.X0), Round6(extents.Value.Y0));
            contour.UR = new Point2D(Round6(extents.Value.X1), Round6(extents.Value.Y1));
            contour.Bulges = bulges;
            result.Contours.Add(contour);
        }

        // V2 Source: src/infra/cad/scanner.py:363-405 (CIRCLE)
        private static void ReadCircle(
            Transaction transaction,
            Circle circle,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result)
        {
            Point2D? center = FinitePoint(circle.Center);
            double radius = circle.Radius;
            if (!center.HasValue || !AlignMath.IsFinite(radius))
            {
                AddBadPointError(circle, result,
                    "损坏的轮廓字段（NaN/Inf/非数字）");
                return;
            }
            BBox? extents = TryEntityExtents(circle);
            ScanContour contour = new ScanContour();
            contour.Handle = SafeHandle(circle);
            contour.EType = "AcDbCircle";
            contour.Layer = circle.Layer ?? "";
            contour.Color = circle.ColorIndex;
            contour.EffectiveColor = EffectiveColor(transaction,
                contour.Color.Value, contour.Layer, layerCache, layerTable);
            contour.Flags = 1;
            contour.Closed = true;
            contour.Area = Math.PI * radius * radius;
            contour.Length = 2.0 * Math.PI * radius;
            contour.Radius = radius;
            contour.P10 = center;
            contour.LL = extents.HasValue
                ? new Point2D(extents.Value.X0, extents.Value.Y0) : (Point2D?)null;
            contour.UR = extents.HasValue
                ? new Point2D(extents.Value.X1, extents.Value.Y1) : (Point2D?)null;
            List<Point2D> vertices = new List<Point2D>();
            vertices.Add(center.Value);
            result.VerticesMap[contour.Handle] = vertices;
            result.Contours.Add(contour);
        }

        // V2 Source: src/infra/cad/scanner.py:406-485 (block + attributes)
        private static void ReadBlock(
            Transaction transaction,
            BlockReference block,
            CadScanOptions options,
            Dictionary<string, CadLayerState> layerCache,
            LayerTable layerTable,
            ScanData result)
        {
            Point2D? insert = FinitePoint(block.Position);
            if (!insert.HasValue)
            {
                AddBadPointError(block, result,
                    "损坏的块字段（NaN/Inf/非数字）");
                return;
            }
            BBox? extents = TryEntityExtents(block);
            ScanBlock row = new ScanBlock();
            row.Handle = SafeHandle(block);
            row.EType = "AcDbBlockReference";
            row.Layer = block.Layer ?? "";
            row.Color = block.ColorIndex;
            row.EffectiveColor = EffectiveColor(transaction,
                row.Color.Value, row.Layer, layerCache, layerTable);
            row.Insert = insert;
            row.LL = extents.HasValue
                ? new Point2D(extents.Value.X0, extents.Value.Y0) : (Point2D?)null;
            row.UR = extents.HasValue
                ? new Point2D(extents.Value.X1, extents.Value.Y1) : (Point2D?)null;
            result.Blocks.Add(row);

            AttributeCollection attributes = block.AttributeCollection;
            if (attributes == null) return;
            foreach (ObjectId attributeId in attributes)
            {
                if (attributeId.IsNull || attributeId.IsErased) continue;
                AttributeReference attribute =
                    transaction.GetObject(attributeId,
                        OpenMode.ForRead) as AttributeReference;
                if (attribute == null || attribute.Invisible) continue;
                ReadText(transaction, attribute, "AcDbAttribute", options,
                    layerCache, layerTable, result, true);
            }
        }
    }
}
