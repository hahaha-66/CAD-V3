using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Inset;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task02Inset
    {
        // V2 Source: src/autoinset_lisp.py:21-109 + src/autoinset_cad.py:331-371 (PICK_LSP / pick_refs_and_scope)
        private static void PickRefsAndScope(
            Document document,
            string cleanLayer,
            List<string> extraExcludedLayers,
            string effScope,
            out List<InsetRefObject> refs,
            out Dictionary<string, bool> scopeHandles,
            out bool canceled,
            out string error)
        {
            refs = new List<InsetRefObject>();
            scopeHandles = effScope == InsetConstants.SCOPE_SELECTED
                ? new Dictionary<string, bool>(StringComparer.Ordinal)
                : null;
            canceled = false;
            error = "";

            Editor editor = document.Editor;
            if (editor == null)
            {
                canceled = true;
                error = "AutoCAD 编辑器不可用。";
                return;
            }

            List<string> excluded = BuildLayerExcludeList(extraExcludedLayers);
            SelectionFilter excludeFilter = BuildExcludeLayerSelectionFilter(cleanLayer, excluded);

            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions step1Opts = CadSelectionGuard.CreateSelectionOptions(
                effScope == InsetConstants.SCOPE_SELECTED
                    ? "【图形内缩 第1步/共2步】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】进入框选区域: "
                    : "【图形内缩】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】确认: ",
                "【图形内缩】请点击要取消的基准图形: ");

            PromptSelectionResult step1Res = excludeFilter != null
                ? editor.GetSelection(step1Opts, excludeFilter)
                : editor.GetSelection(step1Opts);
            if (step1Res.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return;
            }
            if (step1Res.Status != PromptStatus.OK || step1Res.Value == null)
            {
                canceled = true;
                return;
            }

            ObjectId[] step1Ids = step1Res.Value.GetObjectIds();
            using (Transaction tr = document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(tr, document.Database, cleanLayer, excluded);
                for (int i = 0; i < step1Ids.Length; i++)
                {
                    Entity ent = tr.GetObject(step1Ids[i], OpenMode.ForRead) as Entity;
                    if (ent == null || layerFilter.IsEntityBlocked(ent))
                    {
                        continue;
                    }
                    int rawColor;
                    int effColor;
                    int trueColor;
                    GetEntityColors(ent, layerFilter, out rawColor, out effColor, out trueColor);
                    InsetRefObject rf = new InsetRefObject();
                    rf.Handle = SafeHandle(ent);
                    rf.RawColor = rawColor;
                    rf.EffColor = effColor;
                    rf.TrueColor = trueColor;
                    rf.Type = GetAcadObjectName(ent);
                    rf.Layer = (ent.Layer ?? "").Trim();
                    if (rf.Handle.Length > 0)
                    {
                        refs.Add(rf);
                    }
                }
                tr.Commit();
            }

            if (refs.Count == 0)
            {
                canceled = true;
                error = "未选中有效的基准图形。";
                return;
            }

            if (effScope != InsetConstants.SCOPE_SELECTED)
            {
                return;
            }

            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions step2Opts = CadSelectionGuard.CreateSelectionOptions(
                "【图形内缩 第2步/共2步】请框选要内缩的图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                "【图形内缩】请点击要移出范围的图形: ");

            PromptSelectionResult step2Res = excludeFilter != null
                ? editor.GetSelection(step2Opts, excludeFilter)
                : editor.GetSelection(step2Opts);
            if (step2Res.Status == PromptStatus.Cancel ||
                step2Res.Status != PromptStatus.OK ||
                step2Res.Value == null)
            {
                canceled = true;
                return;
            }

            ObjectId[] step2Ids = step2Res.Value.GetObjectIds();
            using (Transaction tr = document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(tr, document.Database, cleanLayer, excluded);
                for (int i = 0; i < step2Ids.Length; i++)
                {
                    Entity ent = tr.GetObject(step2Ids[i], OpenMode.ForRead) as Entity;
                    if (ent == null || layerFilter.IsEntityBlocked(ent))
                    {
                        continue;
                    }
                    string handle = SafeHandle(ent);
                    if (handle.Length > 0)
                    {
                        scopeHandles[handle] = true;
                    }
                }
                tr.Commit();
            }

            if (scopeHandles.Count == 0)
            {
                canceled = true;
                error = "框选范围内没有有效图形。";
                return;
            }
            PluginLog.CadRunning();
        }

        // V2 Source: src/autoinset_cad.py:331-334 (build selection filter excluding isolation/excluded layers)
        private static SelectionFilter BuildExcludeLayerSelectionFilter(
            string cleanLayer,
            List<string> extraExcluded)
        {
            List<string> excluded = LayerFilter.ExcludedLayers(cleanLayer, extraExcluded);
            if (excluded.Count == 0)
            {
                return null;
            }
            List<TypedValue> values = new List<TypedValue>();
            values.Add(new TypedValue((int)DxfCode.Operator, "<NOT"));
            values.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", excluded.ToArray())));
            values.Add(new TypedValue((int)DxfCode.Operator, "NOT>"));
            return new SelectionFilter(values.ToArray());
        }

        // V2 Source: src/autoinset_cad.py:386-506 + src/autoinset_lisp.py:111-363 (EXPORT_LSP / export_objs)
        private static List<InsetObject> ExportInsetObjects(
            Database database,
            string cleanLayer,
            List<string> extraExcludedLayers,
            List<string> onlyHandles)
        {
            List<InsetObject> objs = new List<InsetObject>();
            string skipClean = (cleanLayer ?? "").Trim();
            Dictionary<string, bool> excludedSet = BuildUpperSet(extraExcludedLayers);
            string skipCleanUp = skipClean.ToUpperInvariant();

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, database, skipClean, extraExcludedLayers);
                LayerTable layerTable = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
                Dictionary<string, int> layerFlagCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                if (onlyHandles != null)
                {
                    if (onlyHandles.Count == 0)
                    {
                        tr.Commit();
                        return objs;
                    }
                    Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
                    for (int i = 0; i < onlyHandles.Count; i++)
                    {
                        string hStr = (onlyHandles[i] ?? "").Trim().ToUpperInvariant();
                        if (hStr.Length == 0 || seen.ContainsKey(hStr))
                        {
                            continue;
                        }
                        seen[hStr] = true;
                        ObjectId id;
                        if (!TryGetObjectIdByHandle(database, hStr, out id))
                        {
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent != null)
                        {
                            InsetObject item = DumpOneEntity(
                                tr, ent, layerTable, layerFilter, layerFlagCache, skipCleanUp, excludedSet);
                            if (item != null)
                            {
                                objs.Add(item);
                            }
                        }
                    }
                }
                else
                {
                    BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null)
                        {
                            continue;
                        }
                        InsetObject item = DumpOneEntity(
                            tr, ent, layerTable, layerFilter, layerFlagCache, skipCleanUp, excludedSet);
                        if (item != null)
                        {
                            objs.Add(item);
                        }
                    }
                }

                tr.Commit();
            }

            // V2 Source: src/autoinset_cad.py:495-505 (clean vertices + area fallback)
            for (int i = 0; i < objs.Count; i++)
            {
                InsetObject o = objs[i];
                if (o.Type == "P" && o.Points != null && o.Points.Count >= 3)
                {
                    InsetCleanResult cleaned = InsetPrimitiveMath.CleanPolylineVertices(
                        o.Points, o.Bulges, true, 0.05);
                    o.Points = cleaned.Points;
                    o.Bulges = cleaned.Bulges;
                    o.VertexCount = cleaned.Points.Count;
                }
                if (o.Type == "P" && o.Area <= 1.0e-6 && o.Points != null && o.Points.Count >= 3)
                {
                    try
                    {
                        o.Area = Math.Abs(InsetPrimitiveMath.SignedArea(o.Points, o.Bulges));
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn(
                            "Task02Inset: fallback SignedArea failed on " + o.Handle + ": " + ex.Message);
                    }
                }
            }

            return objs;
        }

        // V2 Source: src/autoinset_lisp.py:194-359 (ad:dump-one)
        private static InsetObject DumpOneEntity(
            Transaction tr,
            Entity ent,
            LayerTable layerTable,
            LayerFilter layerFilter,
            Dictionary<string, int> layerFlagCache,
            string skipCleanUpper,
            Dictionary<string, bool> extraExcludedUpper)
        {
            if (XDataIc.IsIsolated(ent))
            {
                return null;
            }
            string layerName = (ent.Layer ?? "").Trim();
            string layerUpper = layerName.ToUpperInvariant();
            if (skipCleanUpper.Length > 0 && layerUpper == skipCleanUpper)
            {
                return null;
            }
            if (extraExcludedUpper.ContainsKey(layerUpper))
            {
                return null;
            }

            int layFlag = GetLayerFlag(tr, layerTable, layerName, layerFlagCache);
            // V2 ad:vis skips frozen (bit 1) or off layers (bit 8 in our helper).
            if ((layFlag & 1) != 0 || (layFlag & 8) != 0)
            {
                return null;
            }

            // Note: EXPORT_LSP keeps locked-layer entities so plan() can explicitly report skip reason;
            // non-locked check is enforced in plan() via (layflag & 5) and in ApplyActions.
            int rawColor;
            int effColor;
            int trueColor;
            GetEntityColors(ent, layerFilter, out rawColor, out effColor, out trueColor);

            Circle circle = ent as Circle;
            if (circle != null)
            {
                double cx = circle.Center.X;
                double cy = circle.Center.Y;
                double r = circle.Radius;
                if (!IsFinite(cx) || !IsFinite(cy) || !IsFinite(r))
                {
                    return null;
                }
                InsetObject obj = new InsetObject();
                obj.Handle = SafeHandle(circle);
                obj.RawColor = rawColor;
                obj.EffColor = effColor;
                obj.TrueColor = trueColor;
                obj.Type = "C";
                obj.Cx = cx;
                obj.Cy = cy;
                obj.R = r;
                obj.HasBbox = true;
                obj.Bbox = new InsetBox(cx - r, cy - r, cx + r, cy + r);
                obj.Area = Math.PI * r * r;
                obj.LayFlag = layFlag & 5;
                obj.Layer = layerName;
                obj.HasCenter = true;
                obj.Center = new InsetPoint(cx, cy);
                return obj;
            }

            Polyline pl = ent as Polyline;
            if (pl != null)
            {
                return ExtractPolyline(pl, rawColor, effColor, trueColor, layFlag & 5, layerName);
            }

            Polyline2d pl2 = ent as Polyline2d;
            if (pl2 != null)
            {
                return ExtractPolyline2d(tr, pl2, rawColor, effColor, trueColor, layFlag & 5, layerName);
            }

            Ellipse ellipse = ent as Ellipse;
            if (ellipse != null)
            {
                return ExtractCurveAsPolyline(ellipse, rawColor, effColor, trueColor, layFlag & 5, layerName);
            }

            Spline spline = ent as Spline;
            if (spline != null)
            {
                return ExtractCurveAsPolyline(spline, rawColor, effColor, trueColor, layFlag & 5, layerName);
            }

            return null;
        }

        // V2 Source: src/autoinset_lisp.py:224-298 (AcDbPolyline branch)
        private static InsetObject ExtractPolyline(
            Polyline pl,
            int rawColor,
            int effColor,
            int trueColor,
            int layFlag,
            string layerName)
        {
            if (!IsCurveClosedOrPseudoClosed(pl))
            {
                return null;
            }
            int vn = pl.NumberOfVertices;
            if (vn < 2)
            {
                return null;
            }
            InsetBox bb;
            if (!TryGetEntityBbox(pl, out bb))
            {
                return null;
            }
            bool flip = pl.Normal.Z < 0.0;
            List<InsetPoint> pts = new List<InsetPoint>(vn);
            List<double> bulges = new List<double>(vn);
            for (int i = 0; i < vn; i++)
            {
                Point3d pt = pl.GetPoint3dAt(i);
                double bulge = pl.GetBulgeAt(i);
                if (flip)
                {
                    bulge = -bulge;
                }
                if (!IsFinite(pt.X) || !IsFinite(pt.Y) || !IsFinite(bulge))
                {
                    return null;
                }
                pts.Add(new InsetPoint(pt.X, pt.Y));
                bulges.Add(bulge);
            }
            double area = SafeCurveArea(pl);
            InsetObject obj = new InsetObject();
            obj.Handle = SafeHandle(pl);
            obj.RawColor = rawColor;
            obj.EffColor = effColor;
            obj.TrueColor = trueColor;
            obj.Type = "P";
            obj.HasBbox = true;
            obj.Bbox = bb;
            obj.Area = IsFinite(area) ? Math.Abs(area) : 0.0;
            obj.LayFlag = layFlag;
            obj.Layer = layerName;
            obj.HasCenter = true;
            obj.Center = new InsetPoint((bb.MinX + bb.MaxX) * 0.5, (bb.MinY + bb.MaxY) * 0.5);
            obj.Points = pts;
            obj.Bulges = bulges;
            obj.VertexCount = pts.Count;
            return obj;
        }

        // V2 Source: src/autoinset_lisp.py:263-298 (AcDb2dPolyline branch)
        private static InsetObject ExtractPolyline2d(
            Transaction tr,
            Polyline2d pl2,
            int rawColor,
            int effColor,
            int trueColor,
            int layFlag,
            string layerName)
        {
            if (!IsCurveClosedOrPseudoClosed(pl2))
            {
                return null;
            }
            InsetBox bb;
            if (!TryGetEntityBbox(pl2, out bb))
            {
                return null;
            }
            bool flip = pl2.Normal.Z < 0.0;
            Matrix3d ecsToWcs = Matrix3d.PlaneToWorld(pl2.Normal);
            List<InsetPoint> pts = new List<InsetPoint>();
            List<double> bulges = new List<double>();
            foreach (ObjectId vid in pl2)
            {
                Vertex2d v = tr.GetObject(vid, OpenMode.ForRead) as Vertex2d;
                if (v == null)
                {
                    continue;
                }
                // Skip spline-frame control vertices (DXF group 70 bit 16).
                if (v.VertexType == Vertex2dType.SplineControlVertex)
                {
                    continue;
                }
                Point3d vp = new Point3d(v.Position.X, v.Position.Y, pl2.Elevation);
                double vb = v.Bulge;
                if (flip)
                {
                    vp = vp.TransformBy(ecsToWcs);
                    vb = -vb;
                }
                if (!IsFinite(vp.X) || !IsFinite(vp.Y) || !IsFinite(vb))
                {
                    return null;
                }
                pts.Add(new InsetPoint(vp.X, vp.Y));
                bulges.Add(vb);
            }
            if (pts.Count < 2)
            {
                return null;
            }
            double area = SafeCurveArea(pl2);
            InsetObject obj = new InsetObject();
            obj.Handle = SafeHandle(pl2);
            obj.RawColor = rawColor;
            obj.EffColor = effColor;
            obj.TrueColor = trueColor;
            obj.Type = "P";
            obj.HasBbox = true;
            obj.Bbox = bb;
            obj.Area = IsFinite(area) ? Math.Abs(area) : 0.0;
            obj.LayFlag = layFlag;
            obj.Layer = layerName;
            obj.HasCenter = true;
            obj.Center = new InsetPoint((bb.MinX + bb.MaxX) * 0.5, (bb.MinY + bb.MaxY) * 0.5);
            obj.Points = pts;
            obj.Bulges = bulges;
            obj.VertexCount = pts.Count;
            return obj;
        }

        // V2 Source: src/autoinset_lisp.py:299-359 (AcDbEllipse / AcDbSpline branch, 64 segments)
        private static InsetObject ExtractCurveAsPolyline(
            Curve curve,
            int rawColor,
            int effColor,
            int trueColor,
            int layFlag,
            string layerName)
        {
            if (!IsCurveClosedOrPseudoClosed(curve))
            {
                return null;
            }
            InsetBox bb;
            if (!TryGetEntityBbox(curve, out bb))
            {
                return null;
            }
            List<InsetPoint> pts = SampleCurveUniform(curve, InsetConstants.CURVE_EXPORT_SEGMENTS);
            if (pts.Count < 3)
            {
                return null;
            }
            List<double> bulges = new List<double>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                bulges.Add(0.0);
            }
            double area = SafeCurveArea(curve);
            InsetObject obj = new InsetObject();
            obj.Handle = SafeHandle(curve);
            obj.RawColor = rawColor;
            obj.EffColor = effColor;
            obj.TrueColor = trueColor;
            obj.Type = "P";
            obj.HasBbox = true;
            obj.Bbox = bb;
            obj.Area = IsFinite(area) ? Math.Abs(area) : 0.0;
            obj.LayFlag = layFlag;
            obj.Layer = layerName;
            obj.HasCenter = true;
            obj.Center = new InsetPoint((bb.MinX + bb.MaxX) * 0.5, (bb.MinY + bb.MaxY) * 0.5);
            obj.Points = pts;
            obj.Bulges = bulges;
            obj.VertexCount = pts.Count;
            return obj;
        }

        // V2 Source: src/autoinset_lisp.py:160-189 (ad:is-closed / ad:curve-closed)
        private static bool IsCurveClosedOrPseudoClosed(Curve curve)
        {
            if (curve == null)
            {
                return false;
            }
            try
            {
                if (curve.Closed)
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: Closed check fallback on " + SafeHandle(curve) + ": " + ex.Message);
            }
            try
            {
                Point3d sp = curve.StartPoint;
                Point3d ep = curve.EndPoint;
                double endParam = curve.EndParam;
                double startParam = curve.StartParam;
                double totalLen = curve.GetDistanceAtParameter(endParam) - curve.GetDistanceAtParameter(startParam);
                double gap = InsetPrimitiveMath.Hypot(sp.X - ep.X, sp.Y - ep.Y);
                return totalLen > 1.0 && gap <= InsetConstants.PSEUDO_CLOSED_DIST_TOL;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: pseudo-closed check failed on " + SafeHandle(curve) + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autoinset_lisp.py:329-349,472-494 (uniform arc-length / param curve sampling)
        private static List<InsetPoint> SampleCurveUniform(Curve curve, int nseg)
        {
            List<InsetPoint> pts = new List<InsetPoint>();
            if (curve == null || nseg <= 0)
            {
                return pts;
            }
            double sp;
            double ep;
            try
            {
                sp = curve.StartParam;
                ep = curve.EndParam;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: unable to read curve parameter range: " + ex.Message);
                return pts;
            }
            if (!(ep > sp))
            {
                return pts;
            }

            double startDist = 0.0;
            double totalLen = 0.0;
            bool useDist = false;
            try
            {
                startDist = curve.GetDistanceAtParameter(sp);
                double endDist = curve.GetDistanceAtParameter(ep);
                totalLen = endDist - startDist;
                useDist = IsFinite(totalLen) && totalLen > 1e-4;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: curve length query failed, using param sampling: " + ex.Message);
                useDist = false;
            }

            if (useDist)
            {
                for (int i = 0; i < nseg; i++)
                {
                    double dist = startDist + totalLen * ((double)i / (double)nseg);
                    try
                    {
                        Point3d pt = curve.GetPointAtDist(dist);
                        if (IsFinite(pt.X) && IsFinite(pt.Y))
                        {
                            pts.Add(new InsetPoint(pt.X, pt.Y));
                        }
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task02Inset: GetPointAtDist failed at " + dist.ToString("F4", CultureInfo.InvariantCulture) + ": " + ex.Message);
                    }
                }
            }
            else
            {
                double step = (ep - sp) / (double)nseg;
                for (int i = 0; i < nseg; i++)
                {
                    double param = sp + step * (double)i;
                    try
                    {
                        Point3d pt = curve.GetPointAtParameter(param);
                        if (IsFinite(pt.X) && IsFinite(pt.Y))
                        {
                            pts.Add(new InsetPoint(pt.X, pt.Y));
                        }
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task02Inset: GetPointAtParameter failed at " + param.ToString("F4", CultureInfo.InvariantCulture) + ": " + ex.Message);
                    }
                }
            }
            return pts;
        }
    }
}
