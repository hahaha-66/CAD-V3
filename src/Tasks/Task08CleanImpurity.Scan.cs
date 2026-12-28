using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Impurity;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task08CleanImpurity
    {
        private sealed class BlockColorScanState
        {
            public List<int> Colors;
            public int Count;
            public bool Truncated;

            // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:488-538 (ic:blk-cols)
            public BlockColorScanState()
            {
                Colors = new List<int>();
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:678-803 (scan dump loop)
        internal static List<ImpurityRawEntity> ScanEntitiesForImpurity(
            Database database,
            string cleanLayer,
            List<string> extraExcluded,
            List<string> regionHandles,
            List<string> pickedHandles,
            bool lightweight)
        {
            List<ImpurityRawEntity> rows = new List<ImpurityRawEntity>();
            Dictionary<string, bool> pickedSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (pickedHandles != null)
            {
                for (int i = 0; i < pickedHandles.Count; i++)
                {
                    string h = ImpurityText.CleanHandle(pickedHandles[i]);
                    if (h.Length > 0) pickedSet[h] = true;
                }
            }

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(tr, database, cleanLayer, extraExcluded);
                Dictionary<string, string> blockColorCache =
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);

                if (regionHandles != null && regionHandles.Count > 0)
                {
                    for (int i = 0; i < regionHandles.Count; i++)
                    {
                        ObjectId id = ResolveHandle(database, regionHandles[i]);
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        TryAddPackedEntity(
                            tr, database, ent, layerFilter, pickedSet, seen,
                            lightweight, blockColorCache, rows);
                    }
                    foreach (string ph in pickedSet.Keys)
                    {
                        if (seen.ContainsKey(ph)) continue;
                        ObjectId id = ResolveHandle(database, ph);
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        TryAddPackedEntity(
                            tr, database, ent, layerFilter, pickedSet, seen,
                            lightweight, blockColorCache, rows);
                    }
                }
                else
                {
                    BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        if (id.IsNull || id.IsErased) continue;
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        TryAddPackedEntity(
                            tr, database, ent, layerFilter, pickedSet, seen,
                            lightweight, blockColorCache, rows);
                    }
                }

                tr.Commit();
            }

            return rows;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:689-701 (entity filter)
        private static void TryAddPackedEntity(
            Transaction tr,
            Database database,
            Entity entity,
            LayerFilter layerFilter,
            Dictionary<string, bool> pickedSet,
            Dictionary<string, bool> seen,
            bool lightweight,
            Dictionary<string, string> blockColorCache,
            List<ImpurityRawEntity> output)
        {
            string h = SafeHandle(entity);
            if (h.Length == 0 || seen.ContainsKey(h)) return;
            if (XDataIc.IsIsolated(entity)) return;
            bool isPicked = pickedSet.ContainsKey(h);
            if (!isPicked && layerFilter.IsLayerBlocked(entity.Layer)) return;

            ImpurityRawEntity raw = PackImpurityEntity(
                tr, database, entity, h, layerFilter, lightweight, blockColorCache);
            if (raw != null)
            {
                seen[h] = true;
                output.Add(raw);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:699-799 (entity serialization)
        internal static ImpurityRawEntity PackImpurityEntity(
            Transaction tr,
            Database database,
            Entity entity,
            string handle,
            LayerFilter layerFilter,
            bool lightweight,
            Dictionary<string, string> blockColorCache)
        {
            string layer = (entity.Layer ?? "0").Trim();
            if (layer.Length == 0) layer = "0";
            LayerInfo linfo = layerFilter.GetLayerInfo(layer);
            int eff;
            int tc;
            ResolveEntityColors(entity, linfo, lightweight, out eff, out tc);

            ImpurityRawEntity raw = new ImpurityRawEntity();
            raw.Handle = handle;
            raw.InBlock = false;
            raw.Layer = layer;
            raw.HasEff = true;
            raw.Eff = eff;
            raw.HasTc = true;
            raw.Tc = tc;

            if (entity is DBText)
            {
                DBText txt = (DBText)entity;
                raw.Etype = "TEXT";
                raw.Text = txt.TextString ?? "";
                raw.TextHeight = SafeFinite(txt.Height, 0.0);
                raw.Rotation = SafeFinite(txt.Rotation, 0.0);
                if (!lightweight) AssignBbox(entity, raw);
                return raw;
            }
            if (entity is MText)
            {
                MText mt = (MText)entity;
                raw.Etype = "MTEXT";
                raw.Text = mt.Contents ?? "";
                raw.TextHeight = SafeFinite(mt.TextHeight, 0.0);
                raw.Rotation = SafeFinite(mt.Rotation, 0.0);
                if (!lightweight) AssignBbox(entity, raw);
                return raw;
            }
            if (entity is AttributeDefinition)
            {
                AttributeDefinition ad = (AttributeDefinition)entity;
                raw.Etype = "ATTDEF";
                raw.Text = ad.TextString ?? "";
                raw.TextHeight = SafeFinite(ad.Height, 0.0);
                raw.Rotation = SafeFinite(ad.Rotation, 0.0);
                if (!lightweight) AssignBbox(entity, raw);
                return raw;
            }
            if (entity is BlockReference)
            {
                BlockReference br = (BlockReference)entity;
                string bname = GetBlockName(tr, br);
                raw.Etype = "INSERT";
                raw.BlockName = bname;
                AssignBbox(entity, raw);
                raw.AttrTexts = ReadVisibleBlockAttributes(tr, br);
                if (!lightweight)
                {
                    bool truncated;
                    raw.SubColors = ScanBlockSubColors(
                        tr, database, bname, eff, tc,
                        linfo.Aci, linfo.TrueColor, layerFilter,
                        blockColorCache, out truncated);
                    raw.SubColorsTruncated = truncated;
                }
                else
                {
                    raw.SubColors = new List<int>();
                }
                return raw;
            }

            if (lightweight)
            {
                raw.Etype = CanonicalEntityType(entity);
                return raw;
            }

            if (entity is Polyline)
            {
                PackLwPolyline((Polyline)entity, raw);
                return raw;
            }
            if (entity is Circle)
            {
                Circle c = (Circle)entity;
                if (c.Radius > 0.0 && IsFinitePoint(c.Center.X, c.Center.Y))
                {
                    raw.Etype = "CIRCLE";
                    raw.Closed = true;
                    raw.HasCenter = true;
                    raw.Center = new ImpurityPoint(c.Center.X, c.Center.Y);
                    raw.Radius = c.Radius;
                    return raw;
                }
                raw.Etype = "CIRCLE";
                return raw;
            }
            if (entity is Line)
            {
                Line l = (Line)entity;
                raw.Etype = "LINE";
                raw.Closed = false;
                if (IsFinitePoint(l.StartPoint.X, l.StartPoint.Y) &&
                    IsFinitePoint(l.EndPoint.X, l.EndPoint.Y))
                {
                    raw.Pts = new List<ImpurityPoint>();
                    raw.Pts.Add(new ImpurityPoint(l.StartPoint.X, l.StartPoint.Y));
                    raw.Pts.Add(new ImpurityPoint(l.EndPoint.X, l.EndPoint.Y));
                }
                return raw;
            }
            if (entity is Arc)
            {
                PackArc((Arc)entity, raw);
                return raw;
            }
            if (entity is Spline || entity is Ellipse || entity is Polyline2d || entity is Polyline3d)
            {
                PackCurveEntity((Curve)entity, raw);
                return raw;
            }

            raw.Etype = CanonicalEntityType(entity);
            AssignBbox(entity, raw);
            return raw;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:591-634 (ic:dump-lwpoly)
        private static void PackLwPolyline(Polyline pl, ImpurityRawEntity raw)
        {
            raw.Etype = "LWPOLYLINE";
            raw.Closed = pl.Closed;
            int nv = pl.NumberOfVertices;
            raw.HasNv = true;
            raw.Nv = nv;

            Vector3d norm = Vector3d.ZAxis;
            try { norm = pl.Normal; }
            catch (Exception ex) { PluginLog.Warn("Task08CleanImpurity: polyline normal read failed: " + ex.Message); }
            bool flip = norm.Z < -1e-6;
            Matrix3d p2w = flip ? Matrix3d.PlaneToWorld(norm) : Matrix3d.Identity;
            double elev = 0.0;
            try { elev = pl.Elevation; }
            catch (Exception ex) { PluginLog.Warn("Task08CleanImpurity: polyline elevation read failed: " + ex.Message); }

            double perim = SafeCurveLength(pl);
            if (perim > 0.0)
            {
                raw.HasPerim = true;
                raw.Perim = perim;
            }

            List<ImpurityPoint> pts = new List<ImpurityPoint>();
            List<double> buls = new List<double>();
            bool hasNonZeroBulge = false;
            int step = nv <= 96 ? 1 : Math.Max(1, nv / 32);

            for (int i = 0; i < nv; i++)
            {
                if (nv > 96 && i != 0 && i != nv - 1 && (i % step) != 0)
                {
                    continue;
                }
                Point2d p2 = pl.GetPoint2dAt(i);
                double px;
                double py;
                if (flip)
                {
                    Point3d w = new Point3d(p2.X, p2.Y, elev).TransformBy(p2w);
                    px = w.X;
                    py = w.Y;
                }
                else
                {
                    px = p2.X;
                    py = p2.Y;
                }
                if (IsFinitePoint(px, py))
                {
                    pts.Add(new ImpurityPoint(px, py));
                    if (nv <= 96)
                    {
                        double b = SafeFinite(pl.GetBulgeAt(i), 0.0);
                        if (flip) b = -b;
                        buls.Add(b);
                        if (Math.Abs(b) > 1e-6) hasNonZeroBulge = true;
                    }
                }
            }

            raw.Pts = pts;
            if (nv <= 96 && pts.Count == nv && hasNonZeroBulge)
            {
                raw.HasBulges = true;
                raw.Bulges = buls;
            }
            if (nv > 64)
            {
                AssignBbox(pl, raw);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:720-740 (ARC dump)
        private static void PackArc(Arc arc, ImpurityRawEntity raw)
        {
            raw.Etype = "ARC";
            raw.Closed = false;
            raw.HasCenter = true;
            raw.Center = new ImpurityPoint(arc.Center.X, arc.Center.Y);
            raw.Radius = SafeFinite(arc.Radius, 0.0);
            double sa = arc.StartAngle;
            double ea = arc.EndAngle;
            try
            {
                if (arc.Normal.Z < -1e-6)
                {
                    double tmp = Math.PI - ea;
                    ea = Math.PI - sa;
                    sa = tmp;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: arc normal read failed: " + ex.Message);
            }

            bool hasSp = false;
            bool hasEp = false;
            ImpurityPoint sp = new ImpurityPoint();
            ImpurityPoint ep = new ImpurityPoint();
            try
            {
                Point3d p = arc.StartPoint;
                if (IsFinitePoint(p.X, p.Y)) { sp = new ImpurityPoint(p.X, p.Y); hasSp = true; }
                p = arc.EndPoint;
                if (IsFinitePoint(p.X, p.Y)) { ep = new ImpurityPoint(p.X, p.Y); hasEp = true; }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: arc endpoints read failed: " + ex.Message);
            }

            if (hasSp && hasEp)
            {
                raw.Pts = new List<ImpurityPoint>();
                raw.Pts.Add(sp);
                raw.Pts.Add(ep);
                raw.HasStartPt = true;
                raw.StartPt = sp;
                raw.HasEndPt = true;
                raw.EndPt = ep;
            }

            ImpurityBox bb;
            if (TryArcBboxFromAngles(raw.Center, raw.Radius, sa, ea, hasSp, sp, hasEp, ep, out bb))
            {
                raw.HasBbox = true;
                raw.Bbox = bb;
            }
            else
            {
                AssignBbox(arc, raw);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:741-775 (SPLINE/ELLIPSE/POLYLINE)
        private static void PackCurveEntity(Curve curve, ImpurityRawEntity raw)
        {
            raw.Etype = CanonicalEntityType(curve);
            bool closed = false;
            try { closed = curve.Closed; }
            catch (Exception ex) { PluginLog.Warn("Task08CleanImpurity: curve Closed read failed: " + ex.Message); }
            raw.Closed = closed;

            double len = SafeCurveLength(curve);
            if (len > 0.0)
            {
                raw.HasPerim = true;
                raw.Perim = len;
            }

            try
            {
                Point3d p0 = curve.StartPoint;
                if (IsFinitePoint(p0.X, p0.Y))
                {
                    raw.HasStartPt = true;
                    raw.StartPt = new ImpurityPoint(p0.X, p0.Y);
                }
                Point3d p1 = curve.EndPoint;
                if (IsFinitePoint(p1.X, p1.Y))
                {
                    raw.HasEndPt = true;
                    raw.EndPt = new ImpurityPoint(p1.X, p1.Y);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: curve endpoints read failed: " + ex.Message);
            }

            if (closed)
            {
                try
                {
                    double area = curve.Area;
                    if (IsFinite(area) && area > 0.0)
                    {
                        raw.HasArea = true;
                        raw.Area = area;
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task08CleanImpurity: curve Area read failed: " + ex.Message);
                }
                List<ImpurityPoint> sampled = SampleCurvePoints(curve, 24);
                if (sampled.Count > 0)
                {
                    raw.Pts = sampled;
                    raw.HasNv = true;
                    raw.Nv = sampled.Count;
                }
            }

            AssignBbox(curve, raw);
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:570-585 (ic:sample-curve)
        private static List<ImpurityPoint> SampleCurvePoints(Curve curve, int segments)
        {
            List<ImpurityPoint> pts = new List<ImpurityPoint>();
            if (segments <= 0) return pts;
            try
            {
                double p0 = curve.StartParam;
                double p1 = curve.EndParam;
                if (!IsFinite(p0) || !IsFinite(p1) || p1 <= p0) return pts;
                double step = (p1 - p0) / (double)segments;
                for (int i = 0; i < segments; i++)
                {
                    Point3d p = curve.GetPointAtParameter(p0 + step * (double)i);
                    if (IsFinitePoint(p.X, p.Y))
                    {
                        pts.Add(new ImpurityPoint(p.X, p.Y));
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: curve sampling failed: " + ex.Message);
            }
            return pts;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:488-538 (ic:blk-cols)
        private static List<int> ScanBlockSubColors(
            Transaction tr,
            Database database,
            string blockName,
            int parentEff,
            int parentTc,
            int parentLayerEff,
            int parentLayerTc,
            LayerFilter layerFilter,
            Dictionary<string, string> cache,
            out bool truncated)
        {
            truncated = false;
            List<int> result = new List<int>();
            if (string.IsNullOrEmpty(blockName)) return result;

            string key = blockName.ToUpperInvariant() + "|" +
                parentEff.ToString(CultureInfo.InvariantCulture) + "|" +
                parentTc.ToString(CultureInfo.InvariantCulture) + "|" +
                parentLayerEff.ToString(CultureInfo.InvariantCulture) + "|" +
                parentLayerTc.ToString(CultureInfo.InvariantCulture);

            string cached;
            if (!cache.TryGetValue(key, out cached))
            {
                BlockColorScanState state = new BlockColorScanState();
                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                BlockTable bt = (BlockTable)tr.GetObject(database.BlockTableId, OpenMode.ForRead);
                ScanBlockSubColorsRec(
                    tr, bt, blockName, parentEff, parentTc,
                    parentLayerEff, parentLayerTc, 0, seen, layerFilter, state);
                if (state.Truncated) state.Colors.Add(998);
                List<string> tokens = new List<string>();
                for (int i = 0; i < state.Colors.Count; i++)
                {
                    tokens.Add(state.Colors[i].ToString(CultureInfo.InvariantCulture));
                }
                cached = string.Join(",", tokens.ToArray());
                cache[key] = cached;
            }

            if (!string.IsNullOrEmpty(cached))
            {
                string[] parts = cached.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    int ci;
                    if (int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out ci))
                    {
                        if (ci == 998)
                        {
                            truncated = true;
                        }
                        else if (ci > 0 && !result.Contains(ci))
                        {
                            result.Add(ci);
                        }
                    }
                }
            }
            return result;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:488-524 (ic:blk-cols-rec)
        private static void ScanBlockSubColorsRec(
            Transaction tr,
            BlockTable bt,
            string blockName,
            int parentEff,
            int parentTc,
            int parentLayerEff,
            int parentLayerTc,
            int depth,
            Dictionary<string, bool> seen,
            LayerFilter layerFilter,
            BlockColorScanState state)
        {
            if (string.IsNullOrEmpty(blockName) || depth >= 5 || seen.ContainsKey(blockName))
            {
                return;
            }
            if (!bt.Has(blockName)) return;
            seen[blockName] = true;

            BlockTableRecord btr = (BlockTableRecord)tr.GetObject(bt[blockName], OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                if (state.Count >= 2000)
                {
                    state.Truncated = true;
                    break;
                }
                state.Count++;
                if (id.IsNull || id.IsErased) continue;
                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                string la = (ent.Layer ?? "0").Trim();
                if (la.Length == 0) la = "0";
                LayerInfo li = layerFilter.GetLayerInfo(la);
                if (li.Blocked) continue;

                int rawC = ent.ColorIndex;
                int tc = 0;
                try
                {
                    if (ent.EntityColor.IsByColor) tc = ent.EntityColor.TrueColor & 0xFFFFFF;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task08CleanImpurity: block sub truecolor read failed: " + ex.Message);
                }

                int c;
                if (rawC == 0)
                {
                    c = parentEff;
                    if (tc <= 0) tc = parentTc;
                }
                else if (rawC == 256)
                {
                    if (string.Equals(la, "0", StringComparison.OrdinalIgnoreCase))
                    {
                        c = parentLayerEff;
                        if (tc <= 0) tc = parentLayerTc;
                    }
                    else
                    {
                        c = li.Aci;
                        if (tc <= 0) tc = li.TrueColor;
                    }
                }
                else
                {
                    c = Math.Abs(rawC);
                }
                if (tc < 0) tc = 0;

                if (ent is BlockReference)
                {
                    BlockReference subBr = (BlockReference)ent;
                    string subName = GetBlockName(tr, subBr);
                    int nple = string.Equals(la, "0", StringComparison.OrdinalIgnoreCase)
                        ? parentLayerEff : li.Aci;
                    int nplt = string.Equals(la, "0", StringComparison.OrdinalIgnoreCase)
                        ? parentLayerTc : li.TrueColor;
                    ScanBlockSubColorsRec(tr, bt, subName, c, tc, nple, nplt, depth + 1, seen, layerFilter, state);
                }
                else if (ent is Line || ent is Polyline || ent is Polyline2d || ent is Polyline3d ||
                         ent is Circle || ent is Arc || ent is Ellipse || ent is Spline)
                {
                    if (tc != 0 && tc != ImpurityConsts.PURE_WHITE_TC) c = 999;
                    if (c > 0 && !state.Colors.Contains(c))
                    {
                        state.Colors.Add(c);
                    }
                }
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:540-564 (ic:blk-attrs)
        private static List<string> ReadVisibleBlockAttributes(Transaction tr, BlockReference br)
        {
            List<string> attrs = new List<string>();
            if (br.AttributeCollection == null || br.AttributeCollection.Count == 0) return attrs;
            foreach (ObjectId attId in br.AttributeCollection)
            {
                if (attId.IsNull || attId.IsErased) continue;
                try
                {
                    AttributeReference ar = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                    if (ar == null || ar.Invisible) continue;
                    string text = (ar.TextString ?? "").Replace('|', ' ').Replace('\r', ' ')
                        .Replace('\n', ' ').Replace('\t', ' ').Trim();
                    if (text.Length > 0) attrs.Add(text);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn("Task08CleanImpurity: attribute read failed: " + ex.Message);
                }
            }
            return attrs;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:217-231 / 462-476 (color resolution)
        private static void ResolveEntityColors(
            Entity entity,
            LayerInfo linfo,
            bool lightweight,
            out int eff,
            out int tc)
        {
            int c = entity.ColorIndex;
            tc = 0;
            try
            {
                if (entity.EntityColor.IsByColor) tc = entity.EntityColor.TrueColor & 0xFFFFFF;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: entity truecolor read failed: " + ex.Message);
            }

            if (c == 0)
            {
                eff = lightweight ? 0 : 7;
            }
            else if (c == 256)
            {
                eff = linfo.Aci > 0 ? linfo.Aci : 7;
                if (tc <= 0 && linfo.TrueColor > 0) tc = linfo.TrueColor;
            }
            else
            {
                eff = Math.Abs(c);
            }
            if (tc < 0) tc = 0;
        }

        // V2 Source: src/impurity_cleanup_cad.py:86-114 (_arc_bbox_from_angles)
        private static bool TryArcBboxFromAngles(
            ImpurityPoint center,
            double radius,
            double sa,
            double ea,
            bool hasSp,
            ImpurityPoint sp,
            bool hasEp,
            ImpurityPoint ep,
            out ImpurityBox bbox)
        {
            bbox = new ImpurityBox();
            if (radius <= 0.0 || !IsFinitePoint(center.X, center.Y))
            {
                if (hasSp && hasEp)
                {
                    bbox = new ImpurityBox(
                        Math.Min(sp.X, ep.X), Math.Min(sp.Y, ep.Y),
                        Math.Max(sp.X, ep.X), Math.Max(sp.Y, ep.Y));
                    return true;
                }
                return false;
            }

            double twoPi = 2.0 * Math.PI;
            double a0 = ((sa % twoPi) + twoPi) % twoPi;
            double a1 = ((ea % twoPi) + twoPi) % twoPi;
            double sweep = ((a1 - a0) % twoPi + twoPi) % twoPi;
            if (sweep <= 1e-9) sweep = twoPi;

            List<ImpurityPoint> pts = new List<ImpurityPoint>();
            pts.Add(hasSp ? sp : new ImpurityPoint(center.X + radius * Math.Cos(a0), center.Y + radius * Math.Sin(a0)));
            pts.Add(hasEp ? ep : new ImpurityPoint(center.X + radius * Math.Cos(a1), center.Y + radius * Math.Sin(a1)));
            for (int k = 0; k < 4; k++)
            {
                double ang = k * 0.5 * Math.PI;
                double d = ((ang - a0) % twoPi + twoPi) % twoPi;
                if (d <= sweep + 1e-9)
                {
                    pts.Add(new ImpurityPoint(center.X + radius * Math.Cos(ang), center.Y + radius * Math.Sin(ang)));
                }
            }

            double minX = pts[0].X;
            double minY = pts[0].Y;
            double maxX = pts[0].X;
            double maxY = pts[0].Y;
            for (int i = 1; i < pts.Count; i++)
            {
                if (pts[i].X < minX) minX = pts[i].X;
                if (pts[i].Y < minY) minY = pts[i].Y;
                if (pts[i].X > maxX) maxX = pts[i].X;
                if (pts[i].Y > maxY) maxY = pts[i].Y;
            }
            bbox = new ImpurityBox(minX, minY, maxX, maxY);
            return true;
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:424-441 (ic:bbox)
        private static void AssignBbox(Entity entity, ImpurityRawEntity raw)
        {
            try
            {
                Extents3d ext = entity.GeometricExtents;
                if (IsFinitePoint(ext.MinPoint.X, ext.MinPoint.Y) &&
                    IsFinitePoint(ext.MaxPoint.X, ext.MaxPoint.Y))
                {
                    raw.HasBbox = true;
                    raw.Bbox = new ImpurityBox(
                        ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: extents unavailable for " + raw.Handle + ": " + ex.Message);
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:745 (curve length)
        private static double SafeCurveLength(Curve curve)
        {
            try
            {
                double len = curve.GetDistanceAtParameter(curve.EndParam) -
                    curve.GetDistanceAtParameter(curve.StartParam);
                return IsFinite(len) && len > 0.0 ? len : 0.0;
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: curve length read failed: " + ex.Message);
                return 0.0;
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:699 (canonical DXF entity name)
        private static string CanonicalEntityType(Entity entity)
        {
            try
            {
                string dxfName = entity.GetRXClass().DxfName;
                if (!string.IsNullOrEmpty(dxfName))
                {
                    return dxfName.Trim().ToUpperInvariant();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: RXClass DxfName read failed: " + ex.Message);
            }
            if (entity is Dimension) return "DIMENSION";
            if (entity is Leader) return "LEADER";
            if (entity is Hatch) return "HATCH";
            if (entity is Solid) return "SOLID";
            if (entity is Trace) return "TRACE";
            if (entity is DBPoint) return "POINT";
            if (entity is Xline) return "XLINE";
            if (entity is Ray) return "RAY";
            if (entity is Viewport) return "VIEWPORT";
            if (entity is Mline) return "MLINE";
            if (entity is Polyline) return "LWPOLYLINE";
            if (entity is Polyline2d || entity is Polyline3d) return "POLYLINE";
            if (entity is Spline) return "SPLINE";
            if (entity is Ellipse) return "ELLIPSE";
            if (entity is Circle) return "CIRCLE";
            if (entity is Arc) return "ARC";
            if (entity is Line) return "LINE";
            if (entity is Table) return "TABLE";
            return entity.GetType().Name.ToUpperInvariant();
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_scan.py:553-558 (block name helper)
        private static string GetBlockName(Transaction tr, BlockReference br)
        {
            try
            {
                ObjectId btrId = br.BlockTableRecord;
                if (!btrId.IsNull && !btrId.IsErased)
                {
                    BlockTableRecord btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                    if (btr != null && !string.IsNullOrEmpty(btr.Name))
                    {
                        return btr.Name;
                    }
                }
                return "";
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: block name read failed: " + ex.Message);
                return "";
            }
        }

        // V2 Source: src/infra/cad/scanner.py:551-560 (AutoCAD 2007 safe handle lookup)
        internal static ObjectId ResolveHandle(Database database, string handle)
        {
            if (database == null || string.IsNullOrEmpty(handle)) return ObjectId.Null;
            try
            {
                long numeric = long.Parse(handle.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return database.GetObjectId(false, new Handle(numeric), 0);
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: unable to resolve handle '" + handle + "': " + ex.Message);
                return ObjectId.Null;
            }
        }

        // V2 Source: src/impurity_cleanup_core_text.py:299-310 (clean handle list)
        internal static List<string> CleanHandles(List<string> rawHandles)
        {
            List<string> result = new List<string>();
            if (rawHandles == null) return result;
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < rawHandles.Count; i++)
            {
                string h = ImpurityText.CleanHandle(rawHandles[i]);
                if (h.Length > 0 && !seen.ContainsKey(h))
                {
                    seen[h] = true;
                    result.Add(h);
                }
            }
            return result;
        }

        // V2 Source: src/infra/cad/scanner.py:551-560 (safe handle string)
        internal static string SafeHandle(DBObject obj)
        {
            if (obj == null) return "";
            try
            {
                return obj.Handle.ToString().Trim().ToUpperInvariant();
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task08CleanImpurity: unable to read handle: " + ex.Message);
                return "";
            }
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:24 (finite check)
        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:24 (finite point check)
        private static bool IsFinitePoint(double x, double y)
        {
            return IsFinite(x) && IsFinite(y);
        }

        // V2 Source: src/impurity_cleanup_core_geometry.py:24 (safe finite fallback)
        private static double SafeFinite(double value, double fallback)
        {
            return IsFinite(value) ? value : fallback;
        }
    }
}
