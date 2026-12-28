using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Cut;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task03Cut
    {
        // V2 Source: src/infra/cad/autocut_dump_io.py:107-122 (_normalize_handle_list)
        private static List<string> NormalizeHandleList(IList<string> handles)
        {
            List<string> result = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (handles == null)
            {
                return result;
            }
            for (int i = 0; i < handles.Count; i++)
            {
                string h = (handles[i] ?? "").Trim().ToUpperInvariant();
                if (h.Length == 0 || h.StartsWith("BLK_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (h.IndexOf(' ') >= 0 || h.IndexOf('\t') >= 0 ||
                    h.IndexOf('\r') >= 0 || h.IndexOf('\n') >= 0 ||
                    h.IndexOf('"') >= 0 || h.IndexOf('\\') >= 0)
                {
                    continue;
                }
                if (!seen.ContainsKey(h))
                {
                    seen[h] = true;
                    result.Add(h);
                }
            }
            return result;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:125-580 + 766-821 (lisp_dump + parse_dump)
        private static CutDumpResult DumpModelSpace(
            Database database,
            QgRunOptions options,
            IList<string> roiHandles,
            List<string> logs)
        {
            CutDumpResult dump = new CutDumpResult();
            string cleanLayer = Defaults.NormalizeLayerName(
                options.CleanLayer,
                Defaults.CLEAN_DEFAULT_LAYER);
            List<string> roiList = options.IncludeBlocks
                ? NormalizeHandleList(roiHandles)
                : new List<string>();
            Dictionary<string, bool> roiSet =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < roiList.Count; i++)
            {
                roiSet[roiList[i]] = true;
            }

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr,
                    database,
                    cleanLayer,
                    options.ExcludedLayers);
                BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                    bt[BlockTableRecord.ModelSpace],
                    OpenMode.ForRead);

                bool roiValid = false;
                double roiMinX = 0.0;
                double roiMinY = 0.0;
                double roiMaxX = 0.0;
                double roiMaxY = 0.0;
                List<ObjectId> blockIds = new List<ObjectId>();
                List<string> blockHandles = new List<string>();

                foreach (ObjectId oid in ms)
                {
                    if (oid.IsNull || oid.IsErased)
                    {
                        continue;
                    }
                    Entity ent = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    if (ent == null || XDataIc.IsIsolated(ent))
                    {
                        continue;
                    }
                    string handle = SafeHandle(ent);
                    bool inRoi = roiSet.Count > 0 && roiSet.ContainsKey(handle);

                    BlockReference blkRef = ent as BlockReference;
                    if (blkRef != null)
                    {
                        if (!options.IncludeBlocks)
                        {
                            continue;
                        }
                        if (inRoi)
                        {
                            ExtendRoi(ent, ref roiValid, ref roiMinX, ref roiMinY, ref roiMaxX, ref roiMaxY);
                        }
                        if (!layerFilter.IsLayerBlocked(ent.Layer))
                        {
                            blockIds.Add(oid);
                            blockHandles.Add(handle);
                        }
                        continue;
                    }

                    if (!IsSupportedDumpEntity(ent))
                    {
                        continue;
                    }
                    if (inRoi)
                    {
                        ExtendRoi(ent, ref roiValid, ref roiMinX, ref roiMinY, ref roiMaxX, ref roiMaxY);
                    }
                    if (layerFilter.IsLayerBlocked(ent.Layer))
                    {
                        continue;
                    }
                    CutDumpEntity parsed = ExtractDumpEntity(
                        tr, ent, layerFilter, false, 0, null, 0, ref seqCounterDummy);
                    if (parsed != null)
                    {
                        AddDumpEntity(dump, parsed);
                    }
                }

                if (roiValid)
                {
                    roiMinX -= 100.0;
                    roiMinY -= 100.0;
                    roiMaxX += 100.0;
                    roiMaxY += 100.0;
                }

                int blkSeq = 0;
                int blkUsed = 0;
                int blkSkip = 0;
                int blkMax = options.BlkMax > 0 ? options.BlkMax : 300;

                for (int i = 0; i < blockIds.Count; i++)
                {
                    if (blkUsed >= blkMax)
                    {
                        continue;
                    }
                    Entity ent = tr.GetObject(blockIds[i], OpenMode.ForRead) as Entity;
                    BlockReference blkRef = ent as BlockReference;
                    if (blkRef == null)
                    {
                        continue;
                    }
                    bool skip = false;
                    if (roiValid && !roiSet.ContainsKey(blockHandles[i]))
                    {
                        try
                        {
                            Extents3d ext = blkRef.GeometricExtents;
                            if (ext.MaxPoint.X < roiMinX || ext.MinPoint.X > roiMaxX ||
                                ext.MaxPoint.Y < roiMinY || ext.MinPoint.Y > roiMaxY)
                            {
                                skip = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            PluginLog.Warn(
                                "Task03Cut: GeometricExtents unavailable for block " +
                                blockHandles[i] + " (keeping for zero-miss): " + ex.Message);
                        }
                    }
                    if (skip)
                    {
                        blkSkip++;
                        continue;
                    }
                    blkUsed++;
                    int parentEff = ResolveEffectiveColor(ent, layerFilter, 0, null);
                    string parentLayer = ent.Layer ?? "";
                    ExpandBlockReference(
                        tr,
                        blkRef,
                        layerFilter,
                        parentEff,
                        parentLayer,
                        0,
                        dump,
                        ref blkSeq);
                }

                dump.BlockUsed = blkUsed;
                dump.BlockTotal = blockIds.Count - blkSkip;
                tr.Commit();
            }

            if (dump.BlockTotal > 0 && dump.BlockUsed < dump.BlockTotal)
            {
                AddLog(
                    logs,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "  !! 块引用只展开了 {0}/{1} 个（上限 BLK_MAX={2}）：没展开的块里的切割线读不到。",
                        dump.BlockUsed,
                        dump.BlockTotal,
                        options.BlkMax > 0 ? options.BlkMax : 300));
            }
            return dump;
        }

        private static int seqCounterDummy;

        // V2 Source: src/infra/cad/autocut_dump_io.py:216-225 (supported entity check)
        private static bool IsSupportedDumpEntity(Entity ent)
        {
            return ent is Polyline ||
                   ent is Polyline2d ||
                   ent is Circle ||
                   ent is Line ||
                   ent is Arc ||
                   ent is Ellipse ||
                   ent is Spline;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:276-290 (acut:rext-obj)
        private static void ExtendRoi(
            Entity ent,
            ref bool valid,
            ref double minX,
            ref double minY,
            ref double maxX,
            ref double maxY)
        {
            try
            {
                Extents3d ext = ent.GeometricExtents;
                if (!valid)
                {
                    minX = ext.MinPoint.X;
                    minY = ext.MinPoint.Y;
                    maxX = ext.MaxPoint.X;
                    maxY = ext.MaxPoint.Y;
                    valid = true;
                }
                else
                {
                    if (ext.MinPoint.X < minX) minX = ext.MinPoint.X;
                    if (ext.MinPoint.Y < minY) minY = ext.MinPoint.Y;
                    if (ext.MaxPoint.X > maxX) maxX = ext.MaxPoint.X;
                    if (ext.MaxPoint.Y > maxY) maxY = ext.MaxPoint.Y;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task03Cut: ROI extents unavailable on " + SafeHandle(ent) + ": " + ex.Message);
            }
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:482-515 (acut:flat in-memory explode)
        private static void ExpandBlockReference(
            Transaction tr,
            BlockReference blkRef,
            LayerFilter layerFilter,
            int parentEff,
            string parentLayer,
            int depth,
            CutDumpResult dump,
            ref int blkSeq)
        {
            if (blkRef == null || depth >= 12)
            {
                return;
            }
            DBObjectCollection exploded = new DBObjectCollection();
            try
            {
                blkRef.Explode(exploded);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task03Cut: block explode failed at depth " +
                    depth.ToString(CultureInfo.InvariantCulture) + ": " + ex.Message);
                DisposeDbObjects(exploded);
                return;
            }
            try
            {
                for (int i = 0; i < exploded.Count; i++)
                {
                    Entity child = exploded[i] as Entity;
                    if (child == null)
                    {
                        continue;
                    }
                    string childLayer = child.Layer ?? "";
                    if (childLayer == "0" && !string.IsNullOrEmpty(parentLayer))
                    {
                        childLayer = parentLayer;
                    }
                    BlockReference nestedBlk = child as BlockReference;
                    if (nestedBlk != null)
                    {
                        int nextEff = ResolveEffectiveColor(child, layerFilter, parentEff, childLayer);
                        ExpandBlockReference(
                            tr,
                            nestedBlk,
                            layerFilter,
                            nextEff,
                            childLayer,
                            depth + 1,
                            dump,
                            ref blkSeq);
                        continue;
                    }
                    if (!IsSupportedDumpEntity(child))
                    {
                        continue;
                    }
                    CutDumpEntity parsed = ExtractDumpEntity(
                        tr,
                        child,
                        layerFilter,
                        true,
                        parentEff,
                        parentLayer,
                        0,
                        ref blkSeq);
                    if (parsed != null)
                    {
                        AddDumpEntity(dump, parsed);
                    }
                }
            }
            finally
            {
                DisposeDbObjects(exploded);
            }
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:482-515 (exploded memory cleanup)
        private static void DisposeDbObjects(DBObjectCollection objects)
        {
            if (objects == null)
            {
                return;
            }
            for (int i = 0; i < objects.Count; i++)
            {
                DBObject obj = objects[i];
                if (obj != null)
                {
                    try
                    {
                        obj.Dispose();
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task03Cut: dispose exploded object failed: " + ex.Message);
                    }
                }
            }
            objects.Clear();
            objects.Dispose();
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:300-325 (acut:eff / acut:tc)
        private static int ResolveEffectiveColor(
            Entity ent,
            LayerFilter layerFilter,
            int parentEff,
            string effLayerOverride)
        {
            int c = ent.ColorIndex;
            string lay = !string.IsNullOrEmpty(effLayerOverride)
                ? effLayerOverride
                : (ent.Layer ?? "");
            if (c == 0)
            {
                return parentEff > 0 ? parentEff : 7;
            }
            if (c == 256)
            {
                LayerInfo info = layerFilter.GetLayerInfo(lay);
                return info.Aci > 0 ? Math.Abs(info.Aci) : 7;
            }
            return c;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:310-320 (acut:tc)
        private static int ResolveTrueColor(
            Entity ent,
            LayerFilter layerFilter,
            string effLayerOverride)
        {
            try
            {
                EntityColor ec = ent.EntityColor;
                if (ec.IsByColor)
                {
                    return ec.TrueColor & 0xFFFFFF;
                }
                if (ent.ColorIndex == 256)
                {
                    string lay = !string.IsNullOrEmpty(effLayerOverride)
                        ? effLayerOverride
                        : (ent.Layer ?? "");
                    LayerInfo info = layerFilter.GetLayerInfo(lay);
                    return info.TrueColor > 0 ? info.TrueColor : 0;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task03Cut: TrueColor read failed on " + SafeHandle(ent) + ": " + ex.Message);
            }
            return 0;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:322-480 + 811-819 (acut:put + clean_polyline_vertices)
        private static CutDumpEntity ExtractDumpEntity(
            Transaction tr,
            Entity ent,
            LayerFilter layerFilter,
            bool isBlock,
            int parentEff,
            string parentLayer,
            int unused,
            ref int blkSeq)
        {
            string lay = ent.Layer ?? "";
            if (isBlock && lay == "0" && !string.IsNullOrEmpty(parentLayer))
            {
                lay = parentLayer;
            }
            if (!isBlock && layerFilter.IsLayerBlocked(lay))
            {
                return null;
            }
            if (isBlock && layerFilter.IsLayerBlocked(lay))
            {
                return null;
            }

            int rawColor = ent.ColorIndex;
            int effColor = ResolveEffectiveColor(ent, layerFilter, parentEff, lay);
            int trueColor = ResolveTrueColor(ent, layerFilter, lay);
            string handle;
            if (isBlock)
            {
                blkSeq++;
                handle = "BLK_" + blkSeq.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                handle = SafeHandle(ent);
            }

            List<CutPoint> pts = new List<CutPoint>();
            List<double> bul = new List<double>();
            bool closed = false;
            string typeName = "";

            Line line = ent as Line;
            Arc arc = ent as Arc;
            Polyline pl = ent as Polyline;
            Polyline2d pl2d = ent as Polyline2d;
            Circle circle = ent as Circle;
            Curve curve = ent as Curve;

            if (line != null)
            {
                typeName = "LINE";
                pts.Add(new CutPoint(line.StartPoint.X, line.StartPoint.Y));
                bul.Add(0.0);
                pts.Add(new CutPoint(line.EndPoint.X, line.EndPoint.Y));
                bul.Add(0.0);
            }
            else if (arc != null)
            {
                typeName = "ARC";
                bool flip = arc.Normal.Z < 0.0;
                double ang = arc.EndAngle - arc.StartAngle;
                while (ang <= 0.0) ang += 2.0 * Math.PI;
                while (ang >= 2.0 * Math.PI) ang -= 2.0 * Math.PI;
                double qAng = 0.25 * ang;
                double ca = Math.Cos(qAng);
                double bVal = Math.Abs(ca) < 1e-12 ? 0.0 : Math.Sin(qAng) / ca;
                if (flip) bVal = -bVal;
                pts.Add(new CutPoint(arc.StartPoint.X, arc.StartPoint.Y));
                bul.Add(bVal);
                pts.Add(new CutPoint(arc.EndPoint.X, arc.EndPoint.Y));
                bul.Add(0.0);
            }
            else if (pl != null)
            {
                typeName = "LWPOLYLINE";
                bool flip = pl.Normal.Z < 0.0;
                int n = pl.NumberOfVertices;
                closed = pl.Closed;
                for (int i = 0; i < n; i++)
                {
                    Point3d wpt = pl.GetPoint3dAt(i);
                    double bVal = pl.GetBulgeAt(i);
                    if (flip) bVal = -bVal;
                    pts.Add(new CutPoint(wpt.X, wpt.Y));
                    bul.Add(bVal);
                }
                if (!closed && pts.Count >= 3 &&
                    AcutGeometry.Dist(pts[0], pts[pts.Count - 1]) <= 0.1)
                {
                    closed = true;
                }
            }
            else if (pl2d != null)
            {
                typeName = "LWPOLYLINE";
                bool flip = pl2d.Normal.Z < 0.0;
                closed = pl2d.Closed;
                Matrix3d ocsToWcs = Matrix3d.PlaneToWorld(pl2d.Normal);
                foreach (ObjectId vid in pl2d)
                {
                    if (vid.IsNull || vid.IsErased)
                    {
                        continue;
                    }
                    Vertex2d v = tr.GetObject(vid, OpenMode.ForRead) as Vertex2d;
                    if (v == null)
                    {
                        continue;
                    }
                    Point3d wpt = v.Position.TransformBy(ocsToWcs);
                    double bVal = v.Bulge;
                    if (flip) bVal = -bVal;
                    pts.Add(new CutPoint(wpt.X, wpt.Y));
                    bul.Add(bVal);
                }
                if (!closed && pts.Count >= 3 &&
                    AcutGeometry.Dist(pts[0], pts[pts.Count - 1]) <= 0.1)
                {
                    closed = true;
                }
                if (pts.Count < 2)
                {
                    return null;
                }
            }
            else if (circle != null)
            {
                typeName = "CIRCLE";
                closed = true;
                double cx = circle.Center.X;
                double cy = circle.Center.Y;
                double r = circle.Radius;
                pts.Add(new CutPoint(cx + r, cy));
                bul.Add(1.0);
                pts.Add(new CutPoint(cx - r, cy));
                bul.Add(1.0);
            }
            else if ((ent is Ellipse || ent is Spline) && curve != null)
            {
                typeName = "LWPOLYLINE";
                closed = curve.Closed;
                double sp;
                double ep;
                try
                {
                    sp = curve.StartParam;
                    ep = curve.EndParam;
                    if (!closed && AcutGeometry.Dist(
                        new CutPoint(curve.StartPoint.X, curve.StartPoint.Y),
                        new CutPoint(curve.EndPoint.X, curve.EndPoint.Y)) <= 0.1)
                    {
                        closed = true;
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task03Cut: curve params unavailable on " + handle + ": " + ex.Message);
                    return null;
                }
                if (!closed || ep <= sp)
                {
                    return null;
                }
                int n = 128;
                double step = (ep - sp) / n;
                for (int i = 0; i < n; i++)
                {
                    try
                    {
                        Point3d pt = curve.GetPointAtParameter(sp + step * i);
                        pts.Add(new CutPoint(pt.X, pt.Y));
                        bul.Add(0.0);
                    }
                    catch (Exception ex)
                    {
                        PluginLog.Warn("Task03Cut: sample failed on " + handle + ": " + ex.Message);
                    }
                }
                if (pts.Count < 3)
                {
                    return null;
                }
            }
            else
            {
                return null;
            }

            if (unused < 0)
            {
                return null;
            }

            if (pts.Count >= 2)
            {
                CutPolyline cleaned = AcutGeometry.CleanPolylineVertices(pts, bul, closed, 0.05);
                pts = cleaned.Points;
                bul = cleaned.Bulges;
            }

            CutDumpEntity res = new CutDumpEntity();
            res.Handle = handle;
            res.Color = rawColor;
            res.Eff = effColor;
            res.TrueColor = trueColor;
            res.Closed = closed;
            res.Type = typeName;
            res.Layer = lay;
            res.InBlock = isBlock;
            res.Points = pts;
            res.Bulges = bul;
            return res;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:786-820 (parse_dump add)
        private static void AddDumpEntity(CutDumpResult dump, CutDumpEntity entity)
        {
            dump.Entities.Add(entity);
            if (!string.IsNullOrEmpty(entity.Handle))
            {
                dump.ByHandle[entity.Handle] = entity;
            }
        }

        // V2 Source: src/autocut_sel.py:130-142 (_shape_problem)
        private static string ShapeProblem(CutDumpEntity e)
        {
            if (e == null)
            {
                return "对象不存在";
            }
            if (!e.Closed)
            {
                return "不是闭合图形";
            }
            string ty = (e.Type ?? "").ToUpperInvariant();
            if (e.Points == null || e.Points.Count < 2)
            {
                return "顶点数不足";
            }
            if (ty != "CIRCLE" && !AcutGeometry.ClosedHasArea(e.Points, e.Bulges))
            {
                return "闭合但没有围合面积（退化多段线）";
            }
            return null;
        }

        // V2 Source: src/autocut_sel_pick.py:576-579 (_entity_matches_tie_colors)
        private static bool EntityMatchesTieColors(CutDumpEntity e, IList<CutColorKey> colors)
        {
            for (int i = 0; i < colors.Count; i++)
            {
                CutColorKey ck = colors[i];
                if (ck.TrueColor > 0)
                {
                    if (e.Eff == ck.Eff && e.TrueColor == ck.TrueColor)
                    {
                        return true;
                    }
                }
                else
                {
                    if (e.Eff == ck.Eff)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // V2 Source: src/autocut_sel_pick.py:582-629 (_tie_path)
        private static List<CutPoint> BuildTiePath(CutDumpEntity e)
        {
            if (e == null || e.Points == null)
            {
                return null;
            }
            string ty = (e.Type ?? "").ToUpperInvariant();
            List<CutPoint> pts = e.Points;
            if (ty == "LINE")
            {
                if (pts.Count != 2 || AcutGeometry.Dist(pts[0], pts[1]) < 1e-6)
                {
                    return null;
                }
                List<CutPoint> seg = new List<CutPoint>(2);
                seg.Add(pts[0]);
                seg.Add(pts[1]);
                return seg;
            }
            if (ty == "ARC")
            {
                if (pts.Count != 2)
                {
                    return null;
                }
                List<double> bArc = PadBulges(e.Bulges, 2);
                List<CutPoint> pathArc = OffsetAndPaths.PathFromPolyline(pts, bArc, false);
                if (pathArc.Count < 2 || PolylineLen(pathArc) < 1e-6)
                {
                    return null;
                }
                return pathArc;
            }
            if (ty != "LWPOLYLINE" || pts.Count < 2)
            {
                return null;
            }
            List<double> bul = PadBulges(e.Bulges, pts.Count);
            if (e.Closed && AcutGeometry.ClosedHasArea(pts, bul))
            {
                return null;
            }
            List<CutPoint> path = OffsetAndPaths.PathFromPolyline(pts, bul, false);
            if (path.Count < 2 || PolylineLen(path) < 1e-6)
            {
                return null;
            }
            return path;
        }

        // V2 Source: src/autocut_sel_pick.py:632-634 (_is_tie_candidate)
        private static bool IsTieCandidate(CutDumpEntity e)
        {
            return BuildTiePath(e) != null;
        }

        // V2 Source: src/autocut_sel_pick.py:637-695 (pick_ties)
        private static List<CutTie> PickTies(
            IList<CutDumpEntity> entsList,
            IList<CutColorKey> tieColors,
            out TiePickStats stat)
        {
            stat = new TiePickStats();
            List<CutTie> ties = new List<CutTie>();
            for (int i = 0; i < entsList.Count; i++)
            {
                CutDumpEntity e = entsList[i];
                if (!EntityMatchesTieColors(e, tieColors))
                {
                    continue;
                }
                string ty = (e.Type ?? "").ToUpperInvariant();
                List<CutPoint> path = BuildTiePath(e);
                if (path == null)
                {
                    if (ty == "LWPOLYLINE" && e.Closed)
                    {
                        stat.SkipClosed++;
                    }
                    else if (ty != "LINE" && ty != "LWPOLYLINE")
                    {
                        stat.SkipNonLine++;
                    }
                    else
                    {
                        stat.SkipShort++;
                    }
                    continue;
                }
                if (e.Color == 0 || e.Color == 256)
                {
                    stat.ByLayer++;
                }
                else
                {
                    stat.ByColor++;
                }
                if (ty == "LWPOLYLINE")
                {
                    stat.Polyline++;
                    for (int bi = 0; bi < e.Bulges.Count; bi++)
                    {
                        if (Math.Abs(e.Bulges[bi]) > 1e-9)
                        {
                            stat.Arc++;
                            break;
                        }
                    }
                }
                else if (ty == "ARC")
                {
                    stat.Arc++;
                }

                CutTie tie = new CutTie();
                tie.Handle = e.Handle ?? "";
                if (ty == "ARC" && e.Points.Count == 2 && e.Bulges.Count >= 1 &&
                    Math.Abs(e.Bulges[0]) > 1e-12)
                {
                    tie.P0 = e.Points[0];
                    tie.P1 = e.Points[1];
                    tie.Bulge = e.Bulges[0];
                    tie.Bb = AcutGeometry.SegBboxExact(tie.P0, tie.P1, tie.Bulge);
                    tie.HasBb = true;
                    tie.Path = null;
                }
                else
                {
                    tie.P0 = path[0];
                    tie.P1 = path[path.Count - 1];
                    tie.Bb = AcutGeometry.PointsBbox(path);
                    tie.HasBb = true;
                    tie.Path = path;
                    tie.Bulge = 0.0;
                }
                ties.Add(tie);
            }
            return ties;
        }

        // V2 Source: src/autocut_sel_pick.py:698-745 (log_ties)
        private static void LogTies(
            IList<CutDumpEntity> entsList,
            IList<CutTie> ties,
            TiePickStats stat,
            IList<CutColorKey> tieColors,
            CutDumpResult dump,
            List<string> logs)
        {
            List<string> labels = new List<string>(tieColors.Count);
            for (int i = 0; i < tieColors.Count; i++)
            {
                labels.Add(tieColors[i].Label());
            }
            string label = string.Join("、", labels.ToArray());
            AddLog(logs, "参考线显示色 " + label + "：全图同色切割线候选 " + ties.Count.ToString() + " 条");
            if (stat.Polyline > 0)
            {
                AddLog(
                    logs,
                    "  其中 " + stat.Polyline.ToString() + " 条是多段线（" +
                    stat.Arc.ToString() + " 条含圆弧段），按整条路径求交。");
            }
            if (stat.ByLayer > 0)
            {
                AddLog(logs, "  其中 " + stat.ByLayer.ToString() + " 条是「随层/随块」，已计入候选。");
            }
            if (stat.ByColor > 0)
            {
                AddLog(logs, "  其中 " + stat.ByColor.ToString() + " 条是对象自身显式设置的同色。");
            }
            if (ties.Count > 0)
            {
                return;
            }
            Dictionary<int, int> dist = new Dictionary<int, int>();
            for (int i = 0; i < entsList.Count; i++)
            {
                string ty = (entsList[i].Type ?? "").ToUpperInvariant();
                if (ty != "LINE" && ty != "ARC" && ty != "LWPOLYLINE")
                {
                    continue;
                }
                int k = entsList[i].Eff;
                int prev;
                dist[k] = dist.TryGetValue(k, out prev) ? prev + 1 : 1;
            }
            List<KeyValuePair<int, int>> pairs = new List<KeyValuePair<int, int>>(dist);
            pairs.Sort(CompareCountDesc);
            List<string> top = new List<string>();
            for (int i = 0; i < pairs.Count && i < 6; i++)
            {
                top.Add(pairs[i].Key.ToString() + ":" + pairs[i].Value.ToString() + " 条");
            }
            AddLog(
                logs,
                "  !! 没有找到显示色为 " + label + " 的切割线。图中直线/多段线显示色分布：" +
                (top.Count > 0 ? string.Join("、", top.ToArray()) : "无"));
            if (stat.SkipClosed > 0)
            {
                AddLog(logs, "     另有 " + stat.SkipClosed.ToString() + " 条同色闭合多段线（是轮廓），已忽略。");
            }
            if (stat.SkipShort > 0)
            {
                AddLog(logs, "     另有 " + stat.SkipShort.ToString() + " 条同色多段线顶点不足或长度为零，已忽略。");
            }
            if (stat.SkipNonLine > 0)
            {
                AddLog(logs, "     另有 " + stat.SkipNonLine.ToString() + " 个同色对象不是直线/开放多段线，已忽略。");
            }
            if (dump != null && dump.BlockTotal > 0 && dump.BlockUsed < dump.BlockTotal)
            {
                AddLog(
                    logs,
                    "     块引用只展开了 " + dump.BlockUsed.ToString() + "/" +
                    dump.BlockTotal.ToString() + " 个：没展开的块里的切割线读不到。");
            }
        }

        // V2 Source: src/autocut_sel_pick.py:30-77 (_format_no_cutline_reason)
        private static string FormatNoCutlineReason(
            string handle,
            IDictionary<string, CutDumpEntity> dumpByHandle,
            int tieCol,
            string cleanLayer,
            List<OpenBBoxInfo> openBBoxes)
        {
            string baseMsg = "没有与它相交的同色（显示色 " + tieCol.ToString() + "）切割线";
            CutDumpEntity ent;
            if (!dumpByHandle.TryGetValue(handle, out ent) || ent == null || ent.Points.Count == 0)
            {
                return baseMsg;
            }
            CutBBox bb = AcutGeometry.PointsBbox(ent.Points);
            int otherOpen = 0;
            Dictionary<int, bool> otherCols = new Dictionary<int, bool>();
            double pad = 20.0;
            for (int i = 0; i < openBBoxes.Count; i++)
            {
                OpenBBoxInfo info = openBBoxes[i];
                if (string.Equals(info.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (info.Box.MinX > bb.MaxX + pad || info.Box.MaxX < bb.MinX - pad ||
                    info.Box.MinY > bb.MaxY + pad || info.Box.MaxY < bb.MinY - pad)
                {
                    continue;
                }
                if (info.EffColor != tieCol)
                {
                    otherOpen++;
                    if (info.EffColor > 0)
                    {
                        otherCols[info.EffColor] = true;
                    }
                }
            }
            string cleanName = Defaults.NormalizeLayerName(cleanLayer, Defaults.CLEAN_DEFAULT_LAYER);
            if (otherOpen > 0)
            {
                List<int> colList = new List<int>(otherCols.Keys);
                colList.Sort();
                List<string> colTxts = new List<string>();
                for (int i = 0; i < colList.Count && i < 4; i++)
                {
                    colTxts.Add(colList[i].ToString());
                }
                return baseMsg + "（诊断：附近有 " + otherOpen.ToString() + " 条其他颜色[" +
                    (colTxts.Count > 0 ? string.Join(",", colTxts.ToArray()) : "?") +
                    "]开放线，请确认参考切割线颜色或检查是否被移入“" + cleanName + "”）";
            }
            return baseMsg + "（诊断：若图面可见切割线，请检查是否位于“" + cleanName + "”或被冻结图层）";
        }

        private struct OpenBBoxInfo
        {
            public string Handle;
            public CutBBox Box;
            public int EffColor;

            public OpenBBoxInfo(string handle, CutBBox box, int effColor)
            {
                Handle = handle;
                Box = box;
                EffColor = effColor;
            }
        }

        // V2 Source: src/autocut_sel_pick.py:725-730 (color distribution sort)
        private static int CompareCountDesc(KeyValuePair<int, int> a, KeyValuePair<int, int> b)
        {
            int c = b.Value.CompareTo(a.Value);
            return c != 0 ? c : a.Key.CompareTo(b.Key);
        }

        // V2 Source: src/autocut_sel_pick.py:600-620 (bulge padding helper)
        private static List<double> PadBulges(IList<double> raw, int count)
        {
            List<double> result = new List<double>(count);
            for (int i = 0; i < count; i++)
            {
                result.Add((raw != null && i < raw.Count) ? raw[i] : 0.0);
            }
            return result;
        }

        // V2 Source: src/autocut_sel_pick.py:624-628 (polyline length helper)
        private static double PolylineLen(IList<CutPoint> path)
        {
            double len = 0.0;
            for (int i = 0; i < path.Count - 1; i++)
            {
                len += AcutGeometry.Dist(path[i], path[i + 1]);
            }
            return len;
        }

        // V2 Source: src/infra/cad/autocut_dump_io.py:331 (safe handle helper)
        private static string SafeHandle(Entity ent)
        {
            if (ent == null)
            {
                return "";
            }
            try
            {
                return ent.Handle.ToString().ToUpperInvariant();
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task03Cut: SafeHandle failed: " + ex.Message);
                return "";
            }
        }
    }
}
