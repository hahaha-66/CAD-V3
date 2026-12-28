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
        private sealed class OffsetAttemptResult
        {
            public bool Ok;
            public Curve WorkCurve;
            public bool UsedCurveFallback;
            public List<InsetCreatedItem> CreatedItems;
            public double TotalArea;
            public string Error;

            // V2 Source: src/autoinset_lisp.py:505-565 (ad:try-dir return value)
            public OffsetAttemptResult()
            {
                CreatedItems = new List<InsetCreatedItem>();
                Error = "";
            }
        }


        // V2 Source: src/autoinset_lisp.py:368-634 (APPLY_LSP)
        private static NsBatchApplyOutcome ApplyActions(
            Database database,
            List<InsetAction> actions,
            int toColor,
            string insetLayer)
        {
            NsBatchApplyOutcome outcome = new NsBatchApplyOutcome();
            string targetLayer = (insetLayer ?? "").Trim();

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                if (targetLayer.Length > 0)
                {
                    EnsureInsetLayer(tr, database, targetLayer);
                }
                BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                for (int i = 0; i < actions.Count; i++)
                {
                    InsetAction act = actions[i];
                    NsApplyItemRecord rec = new NsApplyItemRecord();
                    rec.SourceHandle = act.Handle;
                    rec.Action = act.Act;
                    rec.BeforeArea = act.Obj != null ? act.Obj.Area : 0.0;
                    rec.Level = act.Level;
                    rec.Want = act.Want;

                    ObjectId id;
                    if (!TryGetObjectIdByHandle(database, act.Handle, out id))
                    {
                        outcome.Bad += 1;
                        rec.Message = act.Handle + "=对象已不存在";
                        outcome.Problems.Add(rec.Message);
                        outcome.Records.Add(rec);
                        continue;
                    }

                    Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null || ent.IsErased)
                    {
                        outcome.Bad += 1;
                        rec.Message = act.Handle + "=对象已不存在";
                        outcome.Problems.Add(rec.Message);
                        outcome.Records.Add(rec);
                        continue;
                    }

                    if (act.Act == "R")
                    {
                        ApplyRadiusAction(ent, act, targetLayer, toColor, rec, outcome);
                    }
                    else
                    {
                        ApplyOffsetAction(tr, ms, ent, act, targetLayer, toColor, rec, outcome);
                    }
                    outcome.Records.Add(rec);
                }

                tr.Commit();
            }

            outcome.Message = string.Join("|", outcome.Problems.ToArray());
            return outcome;
        }

        // V2 Source: src/autoinset_lisp.py:604-617 (R branch)
        private static void ApplyRadiusAction(
            Entity ent,
            InsetAction act,
            string targetLayer,
            int toColor,
            NsApplyItemRecord rec,
            NsBatchApplyOutcome outcome)
        {
            Circle circle = ent as Circle;
            if (circle == null)
            {
                outcome.Bad += 1;
                rec.Message = act.Handle + "=改半径失败(非圆对象)";
                outcome.Problems.Add(rec.Message);
                return;
            }
            try
            {
                circle.UpgradeOpen();
                circle.Radius = act.Value;
                ApplyOutputProps(circle, targetLayer, toColor);
                double newArea = Math.PI * act.Value * act.Value;
                string h = SafeHandle(circle);
                List<InsetCreatedItem> created = new List<InsetCreatedItem>();
                created.Add(new InsetCreatedItem(h, newArea));
                outcome.ItemMap[act.Handle] = created;
                rec.CreatedHandles.Add(h);
                rec.AfterArea = newArea;
                rec.Success = true;
                outcome.Ok += 1;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: radius update failed on " + act.Handle + ": " + ex.Message);
                outcome.Bad += 1;
                rec.Message = act.Handle + "=改半径失败(锁定图层?)";
                outcome.Problems.Add(rec.Message);
            }
        }

        // V2 Source: src/autoinset_lisp.py:567-591 + 618-622 (ad:try + O branch)
        private static void ApplyOffsetAction(
            Transaction tr,
            BlockTableRecord ms,
            Entity ent,
            InsetAction act,
            string targetLayer,
            int toColor,
            NsApplyItemRecord rec,
            NsBatchApplyOutcome outcome)
        {
            Curve origCurve = ent as Curve;
            if (origCurve == null)
            {
                outcome.Bad += 1;
                rec.Message = act.Handle + "=offset 失败(非曲线对象)";
                outcome.Problems.Add(rec.Message);
                return;
            }

            bool prepUsedCurveFallback;
            Curve workCurve = PrepareWorkCurve(origCurve, out prepUsedCurveFallback);
            if (workCurve == null)
            {
                outcome.Bad += 1;
                rec.Message = act.Handle + "=offset 失败(无法创建临时副本)";
                outcome.Problems.Add(rec.Message);
                return;
            }

            try
            {
                double origArea = SafeCurveArea(workCurve);
                if (!IsFinite(origArea) || origArea <= 0.0)
                {
                    origArea = SafeCurveArea(origCurve);
                }
                if (!IsFinite(origArea) || origArea <= 0.0)
                {
                    Curve polyFallback = CurveToClosedLwPolyline(workCurve, InsetConstants.CURVE_FALLBACK_SEGMENTS);
                    if (polyFallback != null)
                    {
                        workCurve.Dispose();
                        workCurve = polyFallback;
                        prepUsedCurveFallback = true;
                        origArea = SafeCurveArea(workCurve);
                    }
                }
                if (!IsFinite(origArea) || origArea <= 0.0)
                {
                    origArea = act.Obj != null ? act.Obj.Area : 0.0;
                }
                if (!IsFinite(origArea) || origArea <= 0.0)
                {
                    outcome.Bad += 1;
                    rec.Message = act.Handle + "=offset 失败(无法计算原面积)";
                    outcome.Problems.Add(rec.Message);
                    return;
                }

                OffsetAttemptResult attempt = TryOffsetDirection(
                    tr, ms, origCurve, act.Handle, workCurve, origArea, act.Value, act.Want, targetLayer, toColor);
                workCurve = attempt.WorkCurve;
                bool usedFallbackDir = false;
                bool usedCurveFallback = prepUsedCurveFallback || attempt.UsedCurveFallback;

                if (!attempt.Ok)
                {
                    attempt = TryOffsetDirection(
                        tr, ms, origCurve, act.Handle, workCurve, origArea, -act.Value, act.Want, targetLayer, toColor);
                    workCurve = attempt.WorkCurve;
                    usedFallbackDir = attempt.Ok;
                    usedCurveFallback = usedCurveFallback || attempt.UsedCurveFallback;
                }

                if (attempt.Ok)
                {
                    outcome.ItemMap[act.Handle] = attempt.CreatedItems;
                    for (int k = 0; k < attempt.CreatedItems.Count; k++)
                    {
                        rec.CreatedHandles.Add(attempt.CreatedItems[k].Handle);
                    }
                    rec.AfterArea = attempt.TotalArea;
                    rec.UsedFallbackDirection = usedFallbackDir;
                    rec.UsedCurveFallback = usedCurveFallback;
                    rec.Success = true;
                    outcome.Ok += 1;
                }
                else
                {
                    outcome.Bad += 1;
                    rec.UsedCurveFallback = usedCurveFallback;
                    rec.Message = string.IsNullOrEmpty(attempt.Error)
                        ? act.Handle + "=offset 失败(自交/锁定图层/圆弧半径不够)"
                        : act.Handle + "=" + attempt.Error;
                    outcome.Problems.Add(rec.Message);
                }
            }
            finally
            {
                if (workCurve != null)
                {
                    workCurve.Dispose();
                }
            }
        }

        // V2 Source: src/autoinset_lisp.py:412-459 (ad:prep-wk)
        private static Curve PrepareWorkCurve(Curve origCurve, out bool usedCurveFallback)
        {
            usedCurveFallback = false;
            Polyline srcPl = origCurve as Polyline;
            if (srcPl != null)
            {
                return PrepareWorkPolyline(srcPl);
            }

            Curve cloned = null;
            try
            {
                cloned = origCurve.Clone() as Curve;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: Clone failed on " + SafeHandle(origCurve) + ": " + ex.Message);
                cloned = null;
            }
            if (cloned == null)
            {
                if (origCurve is Ellipse || origCurve is Spline)
                {
                    usedCurveFallback = true;
                    return CurveToClosedLwPolyline(origCurve, InsetConstants.CURVE_FALLBACK_SEGMENTS);
                }
                return null;
            }

            Polyline2d pl2 = cloned as Polyline2d;
            if (pl2 != null)
            {
                try
                {
                    if (!pl2.Closed)
                    {
                        pl2.Closed = true;
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task02Inset: Polyline2d Close failed on " + SafeHandle(origCurve) + ": " + ex.Message);
                }
            }
            return cloned;
        }

        // V2 Source: src/autoinset_lisp.py:412-459 (ad:prep-wk AcDbPolyline branch + Normal.Z < 0 flatten)
        private static Curve PrepareWorkPolyline(Polyline srcPl)
        {
            bool flip = srcPl.Normal.Z < 0.0;
            int n = srcPl.NumberOfVertices;
            List<InsetPoint> pts = new List<InsetPoint>(n);
            List<double> bulges = new List<double>(n);
            for (int i = 0; i < n; i++)
            {
                Point3d pt = srcPl.GetPoint3dAt(i);
                double bulge = srcPl.GetBulgeAt(i);
                if (flip)
                {
                    bulge = -bulge;
                }
                pts.Add(new InsetPoint(pt.X, pt.Y));
                bulges.Add(bulge);
            }

            InsetCleanResult cleaned = InsetPlanner.CleanPseudoClosedTailVertices(pts, bulges);
            bool modified = cleaned.Points.Count < n;

            if (!flip && !modified)
            {
                try
                {
                    Polyline cloned = srcPl.Clone() as Polyline;
                    if (cloned != null)
                    {
                        if (!cloned.Closed)
                        {
                            cloned.Closed = true;
                        }
                        return cloned;
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task02Inset: Polyline Clone failed on " + SafeHandle(srcPl) + ": " + ex.Message);
                }
            }

            Polyline wk = new Polyline(cleaned.Points.Count);
            wk.Normal = Vector3d.ZAxis;
            wk.Elevation = 0.0;
            for (int i = 0; i < cleaned.Points.Count; i++)
            {
                wk.AddVertexAt(
                    i,
                    new Point2d(cleaned.Points[i].X, cleaned.Points[i].Y),
                    cleaned.Bulges[i],
                    0.0,
                    0.0);
            }
            wk.Closed = true;
            return wk;
        }

        // V2 Source: src/autoinset_lisp.py:505-565 (ad:try-dir)
        private static OffsetAttemptResult TryOffsetDirection(
            Transaction tr,
            BlockTableRecord ms,
            Curve origCurve,
            string sourceHandle,
            Curve workCurve,
            double origArea,
            double offsetDist,
            int want,
            string targetLayer,
            int toColor)
        {
            OffsetAttemptResult result = new OffsetAttemptResult();
            result.WorkCurve = workCurve;

            DBObjectCollection offsetCurves = null;
            try
            {
                bool offsetFailed = false;
                try
                {
                    offsetCurves = workCurve.GetOffsetCurves(offsetDist);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task02Inset: GetOffsetCurves(" + offsetDist.ToString("F4", CultureInfo.InvariantCulture) +
                        ") failed on " + sourceHandle + ": " + ex.Message);
                    offsetFailed = true;
                }

                if ((offsetFailed || offsetCurves == null || offsetCurves.Count == 0) &&
                    (workCurve is Ellipse || workCurve is Spline))
                {
                    DisposeCollection(offsetCurves);
                    offsetCurves = null;
                    Curve polyFallback = CurveToClosedLwPolyline(workCurve, InsetConstants.CURVE_FALLBACK_SEGMENTS);
                    if (polyFallback != null)
                    {
                        workCurve.Dispose();
                        workCurve = polyFallback;
                        result.WorkCurve = workCurve;
                        result.UsedCurveFallback = true;
                        try
                        {
                            offsetCurves = workCurve.GetOffsetCurves(offsetDist);
                        }
                        catch (Exception ex)
                        {
                            PluginLog.Warn(
                                "Task02Inset: fallback polyline GetOffsetCurves failed on " + sourceHandle + ": " + ex.Message);
                            offsetCurves = null;
                        }
                    }
                }

                if (offsetCurves == null || offsetCurves.Count == 0)
                {
                    DisposeCollection(offsetCurves);
                    offsetCurves = null;
                    result.Error = "offset 失败(自交/锁定图层/圆弧半径不够)";
                    return result;
                }

                List<Curve> keep = new List<Curve>();
                List<double> candidateAreas = new List<double>();
                List<Curve> allCurves = new List<Curve>();
                for (int i = 0; i < offsetCurves.Count; i++)
                {
                    Curve c = offsetCurves[i] as Curve;
                    if (c == null)
                    {
                        offsetCurves[i].Dispose();
                        continue;
                    }
                    allCurves.Add(c);
                    double xa = SafeCurveArea(c);
                    candidateAreas.Add(xa);
                    if (IsFinite(xa) && xa > InsetConstants.MIN_VALID_AREA)
                    {
                        keep.Add(c);
                    }
                }

                double keptTotalArea;
                int keptCount;
                int droppedCount;
                bool valid = InsetPlanner.ValidateOffsetResult(
                    origArea, candidateAreas, want, out keptTotalArea, out keptCount, out droppedCount);
                if (!valid || keep.Count == 0)
                {
                    DisposeCurves(allCurves);
                    result.Error = "offset 方向面积校验未通过";
                    return result;
                }

                try
                {
                    origCurve.UpgradeOpen();
                    origCurve.Erase(true);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task02Inset: erase original failed on " + sourceHandle + ": " + ex.Message);
                    DisposeCurves(allCurves);
                    result.Error = "offset 失败(原对象无法删除/锁定图层?)";
                    return result;
                }

                // Dispose dropped curves (those not in keep).
                for (int i = 0; i < allCurves.Count; i++)
                {
                    if (!keep.Contains(allCurves[i]))
                    {
                        allCurves[i].Dispose();
                    }
                }

                double finalTotalArea = 0.0;
                for (int i = 0; i < keep.Count; i++)
                {
                    Curve outCurve = keep[i];
                    if (outCurve is Spline || outCurve is Ellipse)
                    {
                        Curve converted = CurveToClosedLwPolyline(outCurve, InsetConstants.CURVE_FALLBACK_SEGMENTS);
                        if (converted != null)
                        {
                            outCurve.Dispose();
                            outCurve = converted;
                            result.UsedCurveFallback = true;
                        }
                    }
                    ApplyOutputProps(outCurve, targetLayer, toColor);
                    ms.AppendEntity(outCurve);
                    tr.AddNewlyCreatedDBObject(outCurve, true);
                    double outArea = SafeCurveArea(outCurve);
                    string outHandle = SafeHandle(outCurve);
                    result.CreatedItems.Add(new InsetCreatedItem(outHandle, outArea));
                    finalTotalArea += outArea;
                }

                result.TotalArea = finalTotalArea;
                result.Ok = true;
                return result;
            }
            finally
            {
                if (offsetCurves != null)
                {
                    offsetCurves.Clear();
                    offsetCurves.Dispose();
                }
            }
        }

        // V2 Source: src/autoinset_lisp.py:463-503 (ad:curve->lwpoly)
        private static Polyline CurveToClosedLwPolyline(Curve curve, int nseg)
        {
            List<InsetPoint> pts = SampleCurveUniform(curve, nseg);
            if (pts.Count < 3)
            {
                return null;
            }
            Polyline pl = new Polyline(pts.Count);
            pl.Layer = curve.Layer ?? "0";
            pl.Normal = Vector3d.ZAxis;
            pl.Elevation = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0.0, 0.0, 0.0);
            }
            pl.Closed = true;
            return pl;
        }

        // V2 Source: src/autoinset_lisp.py:386-399 (ensure target layer exists, on, thawed, unlocked)
        private static void EnsureInsetLayer(Transaction tr, Database database, string layerName)
        {
            LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
            LayerTableRecord rec;
            if (lt.Has(layerName))
            {
                rec = (LayerTableRecord)tr.GetObject(lt[layerName], OpenMode.ForWrite);
            }
            else
            {
                lt.UpgradeOpen();
                rec = new LayerTableRecord();
                rec.Name = layerName;
                lt.Add(rec);
                tr.AddNewlyCreatedDBObject(rec, true);
            }
            rec.IsOff = false;
            rec.IsFrozen = false;
            rec.IsLocked = false;
        }

        // V2 Source: src/autoinset_lisp.py:553-554 + 612-613 (put-Layer / put-Color)
        private static void ApplyOutputProps(Entity ent, string targetLayer, int toColor)
        {
            if (targetLayer.Length > 0)
            {
                ent.Layer = targetLayer;
            }
            ent.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)toColor);
        }

        // V2 Source: src/autoinset_lisp.py:130-159 (ad:eff / ad:tc)
        private static void GetEntityColors(
            Entity ent,
            LayerFilter layerFilter,
            out int rawColor,
            out int effColor,
            out int trueColor)
        {
            rawColor = ent.ColorIndex;
            trueColor = 0;
            EntityColor ec = ent.EntityColor;
            if (ec.IsByColor)
            {
                trueColor = ec.TrueColor & 0xFFFFFF;
            }

            if (rawColor == 0)
            {
                effColor = 7;
            }
            else if (rawColor == 256)
            {
                LayerInfo li = layerFilter.GetLayerInfo(ent.Layer);
                effColor = li.Aci;
                if (trueColor <= 0 && li.TrueColor > 0)
                {
                    trueColor = li.TrueColor;
                }
            }
            else
            {
                effColor = Math.Abs(rawColor);
            }
        }

        // V2 Source: src/autoinset_lisp.py:118-137 (ad:linfo / ad:lf / ad:vis)
        private static int GetLayerFlag(
            Transaction tr,
            LayerTable layerTable,
            string layerName,
            Dictionary<string, int> cache)
        {
            string key = (layerName ?? "").Trim();
            if (key.Length == 0)
            {
                return 0;
            }
            int cached;
            if (cache.TryGetValue(key, out cached))
            {
                return cached;
            }
            int flag = 0;
            try
            {
                if (layerTable.Has(key))
                {
                    LayerTableRecord rec = (LayerTableRecord)tr.GetObject(layerTable[key], OpenMode.ForRead);
                    if (rec.IsFrozen) flag |= 1;
                    if (rec.IsLocked) flag |= 4;
                    if (rec.IsOff) flag |= 8;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: unable to read layer flags for '" + key + "': " + ex.Message);
            }
            cache[key] = flag;
            return flag;
        }

        // V2 Source: src/autoinset_lisp.py:211-298 (vla-GetBoundingBox)
        private static bool TryGetEntityBbox(Entity ent, out InsetBox bb)
        {
            bb = new InsetBox(0.0, 0.0, 0.0, 0.0);
            try
            {
                Extents3d ext = ent.GeometricExtents;
                double minX = ext.MinPoint.X;
                double minY = ext.MinPoint.Y;
                double maxX = ext.MaxPoint.X;
                double maxY = ext.MaxPoint.Y;
                if (!IsFinite(minX) || !IsFinite(minY) || !IsFinite(maxX) || !IsFinite(maxY))
                {
                    return false;
                }
                bb = new InsetBox(Math.Min(minX, maxX), Math.Min(minY, maxY), Math.Max(minX, maxX), Math.Max(minY, maxY));
                return true;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: GeometricExtents failed on " + SafeHandle(ent) + ": " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/autoinset_lisp.py:232,315,523 (vla-get-Area with geometric fallback)
        private static double SafeCurveArea(Curve curve)
        {
            if (curve == null)
            {
                return 0.0;
            }
            try
            {
                double a = curve.Area;
                if (IsFinite(a))
                {
                    return Math.Abs(a);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: Curve.Area failed on " + SafeHandle(curve) + ": " + ex.Message);
            }

            Circle circle = curve as Circle;
            if (circle != null)
            {
                return Math.PI * circle.Radius * circle.Radius;
            }

            Polyline pl = curve as Polyline;
            if (pl != null && pl.NumberOfVertices >= 2)
            {
                try
                {
                    int n = pl.NumberOfVertices;
                    List<InsetPoint> pts = new List<InsetPoint>(n);
                    List<double> bulges = new List<double>(n);
                    for (int i = 0; i < n; i++)
                    {
                        Point3d p = pl.GetPoint3dAt(i);
                        pts.Add(new InsetPoint(p.X, p.Y));
                        bulges.Add(pl.GetBulgeAt(i));
                    }
                    return Math.Abs(InsetPrimitiveMath.SignedArea(pts, bulges));
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task02Inset: Polyline SignedArea fallback failed: " + ex.Message);
                    return 0.0;
                }
            }

            List<InsetPoint> sampled = SampleCurveUniform(curve, InsetConstants.CURVE_FALLBACK_SEGMENTS);
            if (sampled.Count >= 3)
            {
                List<double> zeros = new List<double>(sampled.Count);
                for (int i = 0; i < sampled.Count; i++)
                {
                    zeros.Add(0.0);
                }
                try
                {
                    return Math.Abs(InsetPrimitiveMath.SignedArea(sampled, zeros));
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task02Inset: sampled curve SignedArea fallback failed: " + ex.Message);
                }
            }
            return 0.0;
        }

        // V2 Source: src/autoinset_lisp.py:372 (handent lookup)
        private static bool TryGetObjectIdByHandle(Database database, string handleText, out ObjectId id)
        {
            id = ObjectId.Null;
            if (string.IsNullOrEmpty(handleText))
            {
                return false;
            }
            long handleVal;
            if (!long.TryParse(handleText.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out handleVal))
            {
                return false;
            }
            try
            {
                id = database.GetObjectId(false, new Handle(handleVal), 0);
                return !id.IsNull && !id.IsErased;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: unable to resolve handle " + handleText + ": " + ex.Message);
                id = ObjectId.Null;
                return false;
            }
        }

        // V2 Source: src/autoinset_lisp.py:72 (ObjectName)
        private static string GetAcadObjectName(Entity ent)
        {
            if (ent is Circle) return "AcDbCircle";
            if (ent is Polyline) return "AcDbPolyline";
            if (ent is Polyline2d) return "AcDb2dPolyline";
            if (ent is Ellipse) return "AcDbEllipse";
            if (ent is Spline) return "AcDbSpline";
            return ent.GetType().Name;
        }

        // V2 Source: src/autoinset_cad.py:331 (build extra excluded list)
        private static List<string> BuildLayerExcludeList(List<string> extraExcludedLayers)
        {
            List<string> list = new List<string>();
            if (extraExcludedLayers != null)
            {
                for (int i = 0; i < extraExcludedLayers.Count; i++)
                {
                    string s = (extraExcludedLayers[i] ?? "").Trim();
                    if (s.Length > 0)
                    {
                        list.Add(s);
                    }
                }
            }
            return list;
        }

        // V2 Source: src/autoinset_cad.py:535 (uppercase layer set)
        private static Dictionary<string, bool> BuildUpperSet(List<string> values)
        {
            Dictionary<string, bool> set = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    string s = (values[i] ?? "").Trim().ToUpperInvariant();
                    if (s.Length > 0)
                    {
                        set[s] = true;
                    }
                }
            }
            return set;
        }

        // V2 Source: src/autoinset_cad.py:383 (finite check)
        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        // V2 Source: src/autoinset_lisp.py:71 (DXF handle helper)
        private static string SafeHandle(DBObject obj)
        {
            if (obj == null)
            {
                return "";
            }
            try
            {
                return obj.Handle.ToString().ToUpperInvariant();
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task02Inset: unable to read handle: " + ex.Message);
                return "";
            }
        }

        // V2 Source: src/autoinset_lisp.py:535,563 (cleanup temporary offset objects)
        private static void DisposeCollection(DBObjectCollection col)
        {
            if (col == null)
            {
                return;
            }
            for (int i = 0; i < col.Count; i++)
            {
                if (col[i] != null)
                {
                    col[i].Dispose();
                }
            }
            col.Clear();
            col.Dispose();
        }

        // V2 Source: src/autoinset_lisp.py:535,563 (cleanup temporary curve list)
        private static void DisposeCurves(List<Curve> curves)
        {
            if (curves == null)
            {
                return;
            }
            for (int i = 0; i < curves.Count; i++)
            {
                if (curves[i] != null)
                {
                    curves[i].Dispose();
                }
            }
        }
    }
}
