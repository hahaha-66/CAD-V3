using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Infra.Cad;

namespace PureCS.Tasks.Common
{
    /// <summary>
    /// Shared CAD entity helpers consolidated from Tasks 01-08 and CadScanner
    /// to eliminate duplicated handle, color, JSON list, and polyline readers.
    /// </summary>
    public static class CadEntityUtils
    {
        public static string SafeHandle(DBObject obj)
        {
            return SafeHandle(obj, "CadEntityUtils");
        }

        public static string SafeHandle(DBObject obj, string logTag)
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
                PluginLog.Warn(
                    (string.IsNullOrEmpty(logTag) ? "CadEntityUtils" : logTag) +
                    ": unable to read entity handle: " + ex.Message);
                return "";
            }
        }

        public static bool IsHexHandle(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            for (int index = 0; index < text.Length; index++)
            {
                char ch = text[index];
                bool isDigit = ch >= '0' && ch <= '9';
                bool isUpperHex = ch >= 'A' && ch <= 'F';
                if (!isDigit && !isUpperHex)
                {
                    return false;
                }
            }
            return true;
        }

        public static List<string> CleanHandles(IEnumerable<string> rawHandles)
        {
            return CleanHandles(rawHandles, true);
        }

        public static List<string> CleanHandles(
            IEnumerable<string> rawHandles,
            bool requireHex)
        {
            List<string> result = new List<string>();
            if (rawHandles == null)
            {
                return result;
            }
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in rawHandles)
            {
                string handle = (raw ?? "").Trim().ToUpperInvariant();
                if (handle.Length == 0 || seen.ContainsKey(handle))
                {
                    continue;
                }
                if (requireHex && !IsHexHandle(handle))
                {
                    continue;
                }
                seen[handle] = true;
                result.Add(handle);
            }
            return result;
        }

        public static List<object> ToStringObjects(IList<string> values)
        {
            List<object> result = new List<object>();
            if (values == null)
            {
                return result;
            }
            for (int index = 0; index < values.Count; index++)
            {
                result.Add(values[index] ?? "");
            }
            return result;
        }

        public static int ResolveEffectiveColor(
            Entity entity,
            LayerFilter layerFilter)
        {
            return ResolveEffectiveColor(entity, layerFilter, 0, null, true);
        }

        public static int ResolveEffectiveColor(
            Entity entity,
            LayerFilter layerFilter,
            int parentEff,
            string layerOverride,
            bool absDirectColor)
        {
            if (entity == null)
            {
                return parentEff > 0 ? parentEff : 7;
            }
            int rawColor = entity.ColorIndex;
            if (rawColor == 0)
            {
                return parentEff > 0 ? parentEff : 7;
            }
            if (rawColor == 256)
            {
                string layer = !string.IsNullOrEmpty(layerOverride)
                    ? layerOverride
                    : (entity.Layer ?? "");
                LayerInfo info = layerFilter.GetLayerInfo(layer);
                int layerAci = info.Aci;
                if (layerAci > 0)
                {
                    return absDirectColor ? layerAci : Math.Abs(layerAci);
                }
                return 7;
            }
            return absDirectColor ? Math.Abs(rawColor) : rawColor;
        }

        public static void ResolveEffectiveColor(
            LayerFilter layerFilter,
            Entity entity,
            int rawAci,
            int rawTrueColor,
            out int effectiveAci,
            out int effectiveTrueColor)
        {
            effectiveTrueColor = rawTrueColor;
            if (rawAci == 0)
            {
                effectiveAci = 7;
            }
            else if (rawAci == 256)
            {
                LayerInfo info = layerFilter.GetLayerInfo(entity.Layer);
                effectiveAci = info.Aci;
                if (effectiveTrueColor == 0)
                {
                    effectiveTrueColor = info.TrueColor;
                }
            }
            else
            {
                effectiveAci = Math.Abs(rawAci);
            }
        }

        public static void ReadPolylineWorldTransform(
            Polyline polyline,
            string logTag,
            string handle,
            double flipThreshold,
            out bool flip,
            out Matrix3d planeToWorld,
            out double elevation)
        {
            string tag = string.IsNullOrEmpty(logTag)
                ? "CadEntityUtils"
                : logTag;
            Vector3d normal;
            try
            {
                normal = polyline.Normal;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to read polyline normal on " +
                    handle + ": " + ex.Message);
                normal = Vector3d.ZAxis;
            }
            flip = normal.Z < flipThreshold;
            planeToWorld = flip
                ? Matrix3d.PlaneToWorld(normal)
                : Matrix3d.Identity;
            elevation = 0.0;
            try
            {
                elevation = polyline.Elevation;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to read polyline elevation on " +
                    handle + ": " + ex.Message);
            }
        }

        public static bool ReadPolylineWorldPoints(
            Polyline polyline,
            string logTag,
            string handle,
            List<Point2d> points,
            List<double> bulges,
            bool rejectNonFinitePoint)
        {
            if (polyline == null)
            {
                return false;
            }
            int count = polyline.NumberOfVertices;
            if (count <= 0)
            {
                return false;
            }
            bool flip;
            Matrix3d planeToWorld;
            double elevation;
            ReadPolylineWorldTransform(
                polyline,
                logTag,
                handle,
                0.0,
                out flip,
                out planeToWorld,
                out elevation);

            for (int index = 0; index < count; index++)
            {
                Point2d raw = polyline.GetPoint2dAt(index);
                double px;
                double py;
                if (flip)
                {
                    Point3d world = new Point3d(raw.X, raw.Y, elevation)
                        .TransformBy(planeToWorld);
                    px = world.X;
                    py = world.Y;
                }
                else
                {
                    px = raw.X;
                    py = raw.Y;
                }
                if (rejectNonFinitePoint && (!IsFinite(px) || !IsFinite(py)))
                {
                    return false;
                }
                points.Add(new Point2d(px, py));
                double bulge = polyline.GetBulgeAt(index);
                if (!IsFinite(bulge))
                {
                    bulge = 0.0;
                }
                bulges.Add(flip ? -bulge : bulge);
            }
            return true;
        }

        public static bool ReadPolyline2dWorldPoints(
            Transaction tr,
            Polyline2d polyline2d,
            string logTag,
            string handle,
            List<Point2d> points,
            List<double> bulges,
            bool skipSplineControl,
            bool useVertexPositionMethod,
            bool rejectNonFinite)
        {
            if (tr == null || polyline2d == null)
            {
                return false;
            }
            string tag = string.IsNullOrEmpty(logTag)
                ? "CadEntityUtils"
                : logTag;
            bool flip = false;
            Matrix3d planeToWorld = Matrix3d.Identity;
            double elevation = 0.0;
            try
            {
                Vector3d normal = polyline2d.Normal;
                flip = normal.Z < 0.0;
                if (!useVertexPositionMethod && flip)
                {
                    planeToWorld = Matrix3d.PlaneToWorld(normal);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    tag + ": unable to read Polyline2d normal on " +
                    handle + ": " + ex.Message);
            }
            if (!useVertexPositionMethod)
            {
                try
                {
                    elevation = polyline2d.Elevation;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        tag + ": unable to read Polyline2d elevation on " +
                        handle + ": " + ex.Message);
                }
            }

            foreach (ObjectId vid in polyline2d)
            {
                if (vid.IsNull || vid.IsErased)
                {
                    continue;
                }
                Vertex2d vertex = tr.GetObject(vid, OpenMode.ForRead) as Vertex2d;
                if (vertex == null)
                {
                    continue;
                }
                if (skipSplineControl &&
                    vertex.VertexType == Vertex2dType.SplineControlVertex)
                {
                    continue;
                }
                Point3d worldPt;
                if (useVertexPositionMethod)
                {
                    try
                    {
                        worldPt = polyline2d.VertexPosition(vertex);
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn(
                            tag + ": unable to read Vertex2d on " +
                            handle + ": " + ex.Message);
                        continue;
                    }
                }
                else
                {
                    Point3d raw = new Point3d(
                        vertex.Position.X,
                        vertex.Position.Y,
                        elevation);
                    worldPt = flip ? raw.TransformBy(planeToWorld) : raw;
                }
                double bulge = 0.0;
                try
                {
                    bulge = vertex.Bulge;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        tag + ": unable to read Vertex2d bulge on " +
                        handle + ": " + ex.Message);
                }
                if (rejectNonFinite &&
                    (!IsFinite(worldPt.X) || !IsFinite(worldPt.Y)))
                {
                    return false;
                }
                points.Add(new Point2d(worldPt.X, worldPt.Y));
                bulges.Add(IsFinite(bulge) ? (flip ? -bulge : bulge) : 0.0);
            }
            return true;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
