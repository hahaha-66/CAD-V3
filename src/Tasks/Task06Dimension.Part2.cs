using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Dimension;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task06Dimension
    {
        // V2 Source: src/dimension_cad.py:100-103 (style_name MD5 signature)
        private static string ComputeDimStyleName(DimensionStyle style)
        {
            string sig = string.Format(
                CultureInfo.InvariantCulture,
                "{0:F9}|{1:F9}|{2:F9}|{3:F9}|{4:F9}|{5}|{6}",
                style.TextHeight,
                style.ArrowSize,
                style.ExtensionOffset,
                style.ExtensionLength,
                style.TextGap,
                style.Color,
                style.Decimals);
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.ASCII.GetBytes(sig));
                StringBuilder sb = new StringBuilder(8);
                for (int i = 0; i < 4; i++)
                {
                    sb.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
                }
                return "CADPLUGIN_DIM_" + sb.ToString();
            }
        }

        // V2 Source: src/dimension_cad.py:397-421 + src/autocut_sel_lisp.py (2-step plain selection)
        private static void PickPlainSelection(
            Document document,
            string cleanLayer,
            List<string> excludedLayers,
            out List<string> selectedHandles,
            out List<int> baselineColors,
            out bool canceled,
            out string errorMessage)
        {
            selectedHandles = new List<string>();
            baselineColors = new List<int>();
            canceled = false;
            errorMessage = "";

            Editor editor = document.Editor;
            if (editor == null)
            {
                errorMessage = "AutoCAD 编辑器不可用。";
                return;
            }

            SelectionFilter excludeFilter =
                LayerFilter.CreateExcludeSelectionFilter(cleanLayer, excludedLayers);

            // Step 1: pick baseline objects to determine color
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions colOpts = CadSelectionGuard.CreateSelectionOptions(
                "【标注尺寸 第1步/共2步】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】进入框选区域: ",
                "请从基准图形中移除: ");

            PromptSelectionResult colRes = excludeFilter != null
                ? editor.GetSelection(colOpts, excludeFilter)
                : editor.GetSelection(colOpts);
            if (colRes.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return;
            }
            if (colRes.Status != PromptStatus.OK || colRes.Value == null)
            {
                return;
            }

            Dictionary<int, bool> colorSet = new Dictionary<int, bool>();
            using (Transaction tr =
                document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, document.Database, cleanLayer, excludedLayers);
                ObjectId[] ids = colRes.Value.GetObjectIds();
                for (int i = 0; i < ids.Length; i++)
                {
                    ObjectId id = ids[i];
                    if (id.IsNull || id.IsErased)
                    {
                        continue;
                    }
                    Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    int eff = ResolveEffectiveColor(entity, layerFilter);
                    if (!colorSet.ContainsKey(eff))
                    {
                        colorSet[eff] = true;
                        baselineColors.Add(eff);
                    }
                }
                tr.Commit();
            }
            if (baselineColors.Count == 0)
            {
                errorMessage = "未点选到有效的基准图形颜色。";
                return;
            }
            baselineColors.Sort();

            // Step 2: box-select region to dimension
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions rgnOpts = CadSelectionGuard.CreateSelectionOptions(
                "【标注尺寸 第2步/共2步】请框选要标注的图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                "请从区域中移除图形: ");

            PromptSelectionResult rgnRes = excludeFilter != null
                ? editor.GetSelection(rgnOpts, excludeFilter)
                : editor.GetSelection(rgnOpts);
            if (rgnRes.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return;
            }
            if (rgnRes.Status != PromptStatus.OK || rgnRes.Value == null)
            {
                return;
            }

            Dictionary<string, bool> seenH =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            using (Transaction tr =
                document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, document.Database, cleanLayer, excludedLayers);
                ObjectId[] ids = rgnRes.Value.GetObjectIds();
                for (int i = 0; i < ids.Length; i++)
                {
                    ObjectId id = ids[i];
                    if (id.IsNull || id.IsErased)
                    {
                        continue;
                    }
                    Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    if (!IsClosedContourEntity(entity))
                    {
                        continue;
                    }
                    int eff = ResolveEffectiveColor(entity, layerFilter);
                    if (!colorSet.ContainsKey(eff))
                    {
                        continue;
                    }
                    string handle = SafeHandle(entity);
                    if (handle.Length > 0 && !seenH.ContainsKey(handle))
                    {
                        seenH[handle] = true;
                        selectedHandles.Add(handle);
                    }
                }
                tr.Commit();
            }
            if (selectedHandles.Count > 0)
            {
                PluginLog.CadRunning();
            }
        }

        // V2 Source: src/dimension_cad.py:665-710 (3-step cutline selection)
        private static void PickCutlineInputs(
            Document document,
            string cleanLayer,
            List<string> excludedLayers,
            out List<string> selectedHandles,
            out List<int> baselineColors,
            out DimensionReference cutReference,
            out bool canceled,
            out string errorMessage)
        {
            selectedHandles = new List<string>();
            baselineColors = new List<int>();
            cutReference = null;
            canceled = false;
            errorMessage = "";

            Editor editor = document.Editor;
            if (editor == null)
            {
                errorMessage = "AutoCAD 编辑器不可用。";
                return;
            }

            SelectionFilter excludeFilter =
                LayerFilter.CreateExcludeSelectionFilter(cleanLayer, excludedLayers);

            // Step 1: pick color reference entities
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions colOpts = CadSelectionGuard.CreateSelectionOptions(
                "【标注尺寸 第1步/共3步】请点选基准图形确定颜色（Shift+点击可取消已选），选完按【回车/空格】下一步: ",
                "请从基准图形中移除: ");

            PromptSelectionResult colRes = excludeFilter != null
                ? editor.GetSelection(colOpts, excludeFilter)
                : editor.GetSelection(colOpts);
            if (colRes.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return;
            }
            if (colRes.Status != PromptStatus.OK || colRes.Value == null)
            {
                return;
            }

            Dictionary<int, bool> colorSet = new Dictionary<int, bool>();
            using (Transaction tr =
                document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, document.Database, cleanLayer, excludedLayers);
                ObjectId[] ids = colRes.Value.GetObjectIds();
                for (int i = 0; i < ids.Length; i++)
                {
                    Entity entity = tr.GetObject(ids[i], OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    int eff = ResolveEffectiveColor(entity, layerFilter);
                    if (!colorSet.ContainsKey(eff))
                    {
                        colorSet[eff] = true;
                        baselineColors.Add(eff);
                    }
                }
                tr.Commit();
            }
            if (baselineColors.Count == 0)
            {
                errorMessage = "未点选到有效的基准图形颜色。";
                return;
            }
            baselineColors.Sort();

            // Step 2: pick one reference cut line (confirm with Enter/Space; supports nested entities)
            bool hasRef = false;
            ObjectId hlRefId = ObjectId.Null;
            try
            {
                while (true)
                {
                    CadSelectionGuard.ClearImpliedSelection(editor);
                    PromptNestedEntityOptions refOpts = new PromptNestedEntityOptions(hasRef
                        ? "\n已选中参考切割线（继续点选可更换），按【回车/空格】确认进入框选区域（Esc 取消）: "
                        : "\n【标注尺寸 第2步/共3步】请点选一条参考切割线（直线或开放多段线），选完按【回车/空格】确认下一步（Esc 取消）: ");
                    refOpts.AllowNone = true;
                    PromptNestedEntityResult refRes = editor.GetNestedEntity(refOpts);
                    if (refRes.Status == PromptStatus.Cancel)
                    {
                        canceled = true;
                        return;
                    }
                    if (refRes.Status == PromptStatus.None)
                    {
                        if (hasRef)
                        {
                            break;
                        }
                        PluginLog.CadMessage("尚未选择参考切割线，请先点选一条参考切割线（按 Esc 取消）。");
                        continue;
                    }
                    if (refRes.Status != PromptStatus.OK || refRes.ObjectId.IsNull || refRes.ObjectId.IsErased)
                    {
                        continue;
                    }

                    ObjectId[] refContainers = refRes.GetContainers();
                    DimensionReference candRef = null;
                    bool layerBlocked = false;
                    bool geomInvalid = false;
                    using (Transaction tr =
                        document.Database.TransactionManager.StartTransaction())
                    {
                        LayerFilter layerFilter = new LayerFilter(
                            tr, document.Database, cleanLayer, excludedLayers);
                        Entity refEnt = tr.GetObject(refRes.ObjectId, OpenMode.ForRead) as Entity;
                        if (refEnt == null || layerFilter.IsEntityBlocked(refEnt))
                        {
                            layerBlocked = true;
                        }
                        else if (refContainers != null && refContainers.Length > 0)
                        {
                            for (int ci = 0; ci < refContainers.Length; ci++)
                            {
                                ObjectId cid = refContainers[ci];
                                if (cid.IsNull || cid.IsErased)
                                {
                                    continue;
                                }
                                Entity container = tr.GetObject(cid, OpenMode.ForRead) as Entity;
                                if (container != null && layerFilter.IsEntityBlocked(container))
                                {
                                    layerBlocked = true;
                                    break;
                                }
                            }
                        }
                        if (!layerBlocked && refEnt != null)
                        {
                            Polyline refPl = refEnt as Polyline;
                            bool isOpenPl = (refPl != null) && !refPl.Closed;
                            if (!(refEnt is Line) && !isOpenPl)
                            {
                                geomInvalid = true;
                            }
                            else
                            {
                                string refHandle = SafeHandle(refEnt);
                                int refEff = ResolveNestedEffectiveColor(tr, refEnt, refContainers, layerFilter);
                                candRef = new DimensionReference(refHandle, refEff);
                            }
                        }
                        tr.Commit();
                    }
                    if (layerBlocked)
                    {
                        PluginLog.CadMessage("选中的对象位于锁定/关闭/隔离层或无法读取，请重新点选。");
                        continue;
                    }
                    if (geomInvalid || candRef == null)
                    {
                        PluginLog.CadMessage("选中的对象不是有效的参考切割线（仅支持直线或开放多段线），请重新点选。");
                        continue;
                    }
                    ObjectId nextHl = (refContainers != null && refContainers.Length > 0)
                        ? refContainers[refContainers.Length - 1]
                        : refRes.ObjectId;
                    if (!hlRefId.IsNull && hlRefId != nextHl)
                    {
                        SetRefHighlight(document.Database, hlRefId, false);
                    }
                    hlRefId = nextHl;
                    SetRefHighlight(document.Database, hlRefId, true);
                    cutReference = candRef;
                    hasRef = true;
                }
            }
            finally
            {
                if (!hlRefId.IsNull)
                {
                    SetRefHighlight(document.Database, hlRefId, false);
                }
            }

            // Step 3: box-select target region
            CadSelectionGuard.ClearImpliedSelection(editor);
            PromptSelectionOptions rgnOpts = CadSelectionGuard.CreateSelectionOptions(
                "【标注尺寸 第3步/共3步】请框选要标注的图形区域，框选完成后按【回车/空格】确认执行（Esc 取消）: ",
                "请从区域中移除图形: ");

            PromptSelectionResult rgnRes = excludeFilter != null
                ? editor.GetSelection(rgnOpts, excludeFilter)
                : editor.GetSelection(rgnOpts);
            if (rgnRes.Status == PromptStatus.Cancel)
            {
                canceled = true;
                return;
            }
            if (rgnRes.Status != PromptStatus.OK || rgnRes.Value == null)
            {
                return;
            }

            Dictionary<string, bool> seenH =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            using (Transaction tr =
                document.Database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, document.Database, cleanLayer, excludedLayers);
                ObjectId[] ids = rgnRes.Value.GetObjectIds();
                for (int i = 0; i < ids.Length; i++)
                {
                    Entity entity = tr.GetObject(ids[i], OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }
                    if (!IsClosedContourEntity(entity))
                    {
                        continue;
                    }
                    int eff = ResolveEffectiveColor(entity, layerFilter);
                    if (!colorSet.ContainsKey(eff))
                    {
                        continue;
                    }
                    string handle = SafeHandle(entity);
                    if (handle.Length > 0 && !seenH.ContainsKey(handle))
                    {
                        seenH[handle] = true;
                        selectedHandles.Add(handle);
                    }
                }
                tr.Commit();
            }
            if (selectedHandles.Count > 0)
            {
                PluginLog.CadRunning();
            }
        }

        private static void SetRefHighlight(Database db, ObjectId id, bool on)
        {
            if (id.IsNull || id.IsErased)
            {
                return;
            }
            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    Entity e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e != null)
                    {
                        if (on)
                        {
                            e.Highlight();
                        }
                        else
                        {
                            e.Unhighlight();
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Task06Dimension: ref highlight failed: " + ex.Message);
            }
        }

        // V2 Source: src/dimension_cad.py:495-545 (_contours_from_dump + _read_cut_lines)
        private static void CollectGeometry(
            Database database,
            string cleanLayer,
            List<string> excludedLayers,
            bool includeCutLines,
            out List<DimensionContour> contours,
            out List<DimensionCutLine> cutLines)
        {
            contours = new List<DimensionContour>();
            cutLines = new List<DimensionCutLine>();

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                LayerFilter layerFilter = new LayerFilter(
                    tr, database, cleanLayer, excludedLayers);
                BlockTable bt = (BlockTable)tr.GetObject(
                    database.BlockTableId, OpenMode.ForRead);
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                    bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId id in ms)
                {
                    if (id.IsNull || id.IsErased)
                    {
                        continue;
                    }
                    Entity entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (entity == null || layerFilter.IsEntityBlocked(entity))
                    {
                        continue;
                    }

                    string handle = SafeHandle(entity);
                    if (handle.Length == 0)
                    {
                        continue;
                    }
                    int rawColor = entity.ColorIndex;
                    int effColor = ResolveEffectiveColor(entity, layerFilter);
                    string layer = (entity.Layer ?? "").Trim();

                    if (entity is Circle)
                    {
                        Circle circle = (Circle)entity;
                        Point3d center = circle.Center;
                        double radius = circle.Radius;
                        if (!IsFinite(center.X) || !IsFinite(center.Y) ||
                            !IsFinite(radius) || radius <= 0.0)
                        {
                            continue;
                        }
                        DimensionContour row = new DimensionContour();
                        row.Handle = handle;
                        row.EntityType = "AcDbCircle";
                        row.Layer = layer;
                        row.Color = rawColor;
                        row.EffectiveColor = effColor;
                        row.Closed = true;
                        row.P10 = new object[] { center.X, center.Y };
                        row.Radius = radius;
                        row.Ll = new object[] { center.X - radius, center.Y - radius };
                        row.Ur = new object[] { center.X + radius, center.Y + radius };
                        contours.Add(row);
                    }
                    else if (entity is Polyline)
                    {
                        Polyline pl = (Polyline)entity;
                        bool isClosed = pl.Closed;
                        List<Point2d> pts = new List<Point2d>();
                        List<double> buls = new List<double>();
                        if (!ReadPolylineWorldPoints(pl, handle, pts, buls))
                        {
                            continue;
                        }
                        if (isClosed)
                        {
                            double x0;
                            double y0;
                            double x1;
                            double y1;
                            if (TryExtentsOrPointsBBox(pl, pts, handle, out x0, out y0, out x1, out y1))
                            {
                                DimensionContour row = new DimensionContour();
                                row.Handle = handle;
                                row.EntityType = "AcDbPolyline";
                                row.Layer = layer;
                                row.Color = rawColor;
                                row.EffectiveColor = effColor;
                                row.Closed = true;
                                row.Ll = new object[] { x0, y0 };
                                row.Ur = new object[] { x1, y1 };
                                contours.Add(row);
                            }
                        }
                        if (includeCutLines && pts.Count >= 2)
                        {
                            DimensionCutLine cl = new DimensionCutLine();
                            cl.H = handle;
                            cl.Type = "LWPOLYLINE";
                            cl.Eff = effColor;
                            cl.Closed = isClosed;
                            for (int i = 0; i < pts.Count; i++)
                            {
                                cl.Pts.Add(new object[] { pts[i].X, pts[i].Y });
                                cl.Bul.Add(buls[i]);
                            }
                            cutLines.Add(cl);
                        }
                    }
                    else if (entity is Polyline2d)
                    {
                        Polyline2d pl2 = (Polyline2d)entity;
                        bool isClosed = pl2.Closed;
                        List<Point2d> pts = new List<Point2d>();
                        List<double> buls = new List<double>();
                        if (!ReadPolyline2dWorldPoints(tr, pl2, handle, pts, buls))
                        {
                            continue;
                        }
                        if (isClosed)
                        {
                            double x0;
                            double y0;
                            double x1;
                            double y1;
                            if (TryExtentsOrPointsBBox(pl2, pts, handle, out x0, out y0, out x1, out y1))
                            {
                                DimensionContour row = new DimensionContour();
                                row.Handle = handle;
                                row.EntityType = "AcDb2dPolyline";
                                row.Layer = layer;
                                row.Color = rawColor;
                                row.EffectiveColor = effColor;
                                row.Closed = true;
                                row.Ll = new object[] { x0, y0 };
                                row.Ur = new object[] { x1, y1 };
                                contours.Add(row);
                            }
                        }
                        if (includeCutLines && pts.Count >= 2)
                        {
                            DimensionCutLine cl = new DimensionCutLine();
                            cl.H = handle;
                            cl.Type = "POLYLINE";
                            cl.Eff = effColor;
                            cl.Closed = isClosed;
                            for (int i = 0; i < pts.Count; i++)
                            {
                                cl.Pts.Add(new object[] { pts[i].X, pts[i].Y });
                                cl.Bul.Add(buls[i]);
                            }
                            cutLines.Add(cl);
                        }
                    }
                    else if (includeCutLines && entity is Line)
                    {
                        Line line = (Line)entity;
                        Point3d s = line.StartPoint;
                        Point3d e = line.EndPoint;
                        if (!IsFinite(s.X) || !IsFinite(s.Y) || !IsFinite(e.X) || !IsFinite(e.Y))
                        {
                            continue;
                        }
                        DimensionCutLine cl = new DimensionCutLine();
                        cl.H = handle;
                        cl.Type = "LINE";
                        cl.Eff = effColor;
                        cl.Closed = false;
                        cl.Pts.Add(new object[] { s.X, s.Y });
                        cl.Pts.Add(new object[] { e.X, e.Y });
                        cl.Bul.Add(0.0);
                        cl.Bul.Add(0.0);
                        cutLines.Add(cl);
                    }
                }
                tr.Commit();
            }
        }

        // V2 Source: src/dimension_cad.py:76-306 (dimension_lisp single transaction apply)
        private static bool ApplyDimensionTransaction(
            Database database,
            DimensionPlan plan,
            string styleName,
            out List<BzDimensionRecord> created,
            out string errorMessage)
        {
            created = new List<BzDimensionRecord>();
            errorMessage = "";
            DimensionStyle style = plan.Style;
            string layerName = (plan.Layer ?? "").Trim();
            if (layerName.Length == 0)
            {
                layerName = DimensionCore.DIMENSION_LAYER;
            }
            Color dimColor = Color.FromColorIndex(ColorMethod.ByAci, (short)style.Color);

            int expected = 0;
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    // Ensure dimension layer exists, is on, thawed, unlocked.
                    EnsureLayerWritable(tr, database, layerName);

                    // Create or update named DimStyle strictly from DimensionStyle (no hardcoding).
                    ObjectId dimStyleId = EnsureDimStyle(tr, database, styleName, style, dimColor);

                    BlockTable bt = (BlockTable)tr.GetObject(
                        database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    List<DimensionPlanItem> items = plan.Items ?? new List<DimensionPlanItem>();
                    for (int i = 0; i < items.Count; i++)
                    {
                        DimensionPlanItem item = items[i];
                        string sourceHandle = CleanSingleHandle(item.Handle);
                        if (sourceHandle.Length == 0 || item.Dimensions == null)
                        {
                            continue;
                        }
                        for (int d = 0; d < item.Dimensions.Count; d++)
                        {
                            DimensionEntry entry = item.Dimensions[d];
                            string kind = entry.Kind ?? "";
                            string displayText = (entry.DisplayText ?? "").Trim();
                            if (kind == "diameter" &&
                                displayText.Length > 0 &&
                                !displayText.StartsWith("%%c", StringComparison.OrdinalIgnoreCase) &&
                                !displayText.StartsWith("\u00d8", StringComparison.Ordinal))
                            {
                                displayText = "%%c" + displayText;
                            }

                            Dimension dimEntity = CreateDimensionEntity(
                                entry, kind, displayText, dimStyleId);
                            if (dimEntity == null)
                            {
                                continue;
                            }
                            expected++;

                            ApplyDimensionStyle(
                                dimEntity, layerName, dimColor, dimStyleId, style, entry, kind, displayText);

                            ObjectId addedId = ms.AppendEntity(dimEntity);
                            tr.AddNewlyCreatedDBObject(dimEntity, true);
                            if (addedId.IsNull)
                            {
                                tr.Abort();
                                errorMessage = "【一键标注尺寸】创建尺寸标注失败，对象句柄：" + sourceHandle;
                                created = new List<BzDimensionRecord>();
                                return false;
                            }

                            BzDimensionRecord rec = new BzDimensionRecord();
                            rec.SourceHandle = sourceHandle;
                            rec.Kind = kind;
                            rec.DimHandle = SafeHandle(dimEntity);
                            rec.DisplayText = displayText;
                            rec.EntityType = dimEntity.GetType().Name;
                            created.Add(rec);
                        }
                    }

                    if (created.Count != expected)
                    {
                        tr.Abort();
                        errorMessage = string.Format(
                            CultureInfo.InvariantCulture,
                            "【一键标注尺寸】尺寸数量不一致（计划 {0}，实际 {1}），已回滚。",
                            expected, created.Count);
                        created = new List<BzDimensionRecord>();
                        return false;
                    }

                    tr.Commit();
                    return true;
                }
                catch (Exception ex)
                {
                    tr.Abort();
                    PluginLog.Exception("Task06Dimension: dimension transaction aborted", ex);
                    errorMessage = "【一键标注尺寸】标注事务异常并已回滚：" + ex.Message;
                    created = new List<BzDimensionRecord>();
                    return false;
                }
            }
        }

        // V2 Source: src/dimension_cad.py:255-285 (add_call dispatch)
        private static Dimension CreateDimensionEntity(
            DimensionEntry entry,
            string kind,
            string displayText,
            ObjectId dimStyleId)
        {
            if (entry == null || entry.P1 == null || entry.P2 == null)
            {
                return null;
            }
            Point3d p1 = new Point3d(entry.P1.X, entry.P1.Y, 0.0);
            Point3d p2 = new Point3d(entry.P2.X, entry.P2.Y, 0.0);

            if (kind == "diameter")
            {
                double leader = entry.HasLeader ? entry.Leader : 0.0;
                return new DiametricDimension(p1, p2, leader, displayText, dimStyleId);
            }

            if (entry.Location == null)
            {
                return null;
            }
            Point3d loc = new Point3d(entry.Location.X, entry.Location.Y, 0.0);

            if (kind == "horizontal")
            {
                return new RotatedDimension(0.0, p1, p2, loc, displayText, dimStyleId);
            }
            if (kind == "vertical")
            {
                return new RotatedDimension(Math.PI * 0.5, p1, p2, loc, displayText, dimStyleId);
            }
            return new AlignedDimension(p1, p2, loc, displayText, dimStyleId);
        }

        // V2 Source: src/dimension_cad.py:165-190 + 286-300 (apply style & overrides)
        private static void ApplyDimensionStyle(
            Dimension dimEntity,
            string layerName,
            Color dimColor,
            ObjectId dimStyleId,
            DimensionStyle style,
            DimensionEntry entry,
            string kind,
            string displayText)
        {
            dimEntity.Layer = layerName;
            dimEntity.Color = dimColor;
            dimEntity.DimensionStyle = dimStyleId;
            dimEntity.DimensionText = displayText;
            dimEntity.Dimscale = 1.0;
            dimEntity.Dimtxt = style.TextHeight;
            dimEntity.Dimasz = style.ArrowSize;
            dimEntity.Dimexo = style.ExtensionOffset;
            dimEntity.Dimexe = style.ExtensionLength;
            dimEntity.Dimgap = style.TextGap;
            dimEntity.Dimclrd = dimColor;
            dimEntity.Dimclre = dimColor;
            dimEntity.Dimclrt = dimColor;
            dimEntity.Dimdec = style.Decimals;
            dimEntity.TextRotation = entry.HasRotation ? entry.Rotation : 0.0;

            if (kind == "horizontal" || kind == "vertical")
            {
                DimensionPoint textPt = entry.TextLocation != null ? entry.TextLocation : entry.Location;
                if (textPt != null)
                {
                    dimEntity.TextPosition = new Point3d(textPt.X, textPt.Y, 0.0);
                }
            }
        }

        // V2 Source: src/dimension_cad.py:155-167 (ensure layer visible and writable)
        private static void EnsureLayerWritable(
            Transaction tr,
            Database database,
            string layerName)
        {
            LayerTable lt = (LayerTable)tr.GetObject(database.LayerTableId, OpenMode.ForRead);
            LayerTableRecord ltr;
            if (!lt.Has(layerName))
            {
                lt.UpgradeOpen();
                ltr = new LayerTableRecord();
                ltr.Name = layerName;
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
            else
            {
                ltr = (LayerTableRecord)tr.GetObject(lt[layerName], OpenMode.ForWrite);
            }
            ltr.IsOff = false;
            ltr.IsFrozen = false;
            ltr.IsLocked = false;
        }

        // V2 Source: src/dimension_cad.py:180-190 (create/update DimStyleTableRecord)
        private static ObjectId EnsureDimStyle(
            Transaction tr,
            Database database,
            string styleName,
            DimensionStyle style,
            Color dimColor)
        {
            DimStyleTable dst = (DimStyleTable)tr.GetObject(
                database.DimStyleTableId, OpenMode.ForRead);
            DimStyleTableRecord rec;
            ObjectId styleId;
            if (!dst.Has(styleName))
            {
                dst.UpgradeOpen();
                rec = new DimStyleTableRecord();
                rec.Name = styleName;
                styleId = dst.Add(rec);
                tr.AddNewlyCreatedDBObject(rec, true);
            }
            else
            {
                styleId = dst[styleName];
                rec = (DimStyleTableRecord)tr.GetObject(styleId, OpenMode.ForWrite);
            }

            rec.Dimscale = 1.0;
            rec.Dimtxt = style.TextHeight;
            rec.Dimasz = style.ArrowSize;
            rec.Dimexo = style.ExtensionOffset;
            rec.Dimexe = style.ExtensionLength;
            rec.Dimgap = style.TextGap;
            rec.Dimclrd = dimColor;
            rec.Dimclre = dimColor;
            rec.Dimclrt = dimColor;
            rec.Dimdec = style.Decimals;
            rec.Dimlunit = 2;
            return styleId;
        }

        // V2 Source: src/dimension_cad.py:495-535 (polyline vertices world transform)
        private static bool ReadPolylineWorldPoints(
            Polyline pl,
            string handle,
            List<Point2d> pts,
            List<double> buls)
        {
            int count = pl.NumberOfVertices;
            if (count < 2)
            {
                return false;
            }
            Vector3d normal;
            try
            {
                normal = pl.Normal;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task06Dimension: unable to read polyline normal on " + handle + ": " + ex.Message);
                normal = Vector3d.ZAxis;
            }
            bool flip = normal.Z < 0.0;
            Matrix3d planeToWorld = flip ? Matrix3d.PlaneToWorld(normal) : Matrix3d.Identity;
            double elevation = 0.0;
            try
            {
                elevation = pl.Elevation;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task06Dimension: unable to read polyline elevation on " + handle + ": " + ex.Message);
            }
            for (int i = 0; i < count; i++)
            {
                Point2d raw = pl.GetPoint2dAt(i);
                double px;
                double py;
                if (flip)
                {
                    Point3d w = new Point3d(raw.X, raw.Y, elevation).TransformBy(planeToWorld);
                    px = w.X;
                    py = w.Y;
                }
                else
                {
                    px = raw.X;
                    py = raw.Y;
                }
                if (!IsFinite(px) || !IsFinite(py))
                {
                    return false;
                }
                pts.Add(new Point2d(px, py));
                double b = pl.GetBulgeAt(i);
                if (!IsFinite(b))
                {
                    b = 0.0;
                }
                buls.Add(flip ? -b : b);
            }
            return true;
        }

        // V2 Source: src/dimension_cad.py:515-525 (bbox extraction fallback)
        private static bool TryExtentsOrPointsBBox(
            Entity entity,
            List<Point2d> pts,
            string handle,
            out double x0,
            out double y0,
            out double x1,
            out double y1)
        {
            x0 = 0.0;
            y0 = 0.0;
            x1 = 0.0;
            y1 = 0.0;
            try
            {
                Extents3d ext = entity.GeometricExtents;
                if (IsFinite(ext.MinPoint.X) && IsFinite(ext.MinPoint.Y) &&
                    IsFinite(ext.MaxPoint.X) && IsFinite(ext.MaxPoint.Y))
                {
                    x0 = ext.MinPoint.X;
                    y0 = ext.MinPoint.Y;
                    x1 = ext.MaxPoint.X;
                    y1 = ext.MaxPoint.Y;
                    return true;
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task06Dimension: GeometricExtents fallback on " + handle + ": " + ex.Message);
            }
            if (pts == null || pts.Count == 0)
            {
                return false;
            }
            x0 = pts[0].X;
            y0 = pts[0].Y;
            x1 = pts[0].X;
            y1 = pts[0].Y;
            for (int i = 1; i < pts.Count; i++)
            {
                if (pts[i].X < x0) x0 = pts[i].X;
                if (pts[i].Y < y0) y0 = pts[i].Y;
                if (pts[i].X > x1) x1 = pts[i].X;
                if (pts[i].Y > y1) y1 = pts[i].Y;
            }
            return IsFinite(x0) && IsFinite(y0) && IsFinite(x1) && IsFinite(y1);
        }

        // V2 Source: src/infra/cad/scanner.py:234-286 (Polyline2d world vertices, skipping SplineControlVertex)
        private static bool ReadPolyline2dWorldPoints(
            Transaction tr,
            Polyline2d pl2,
            string handle,
            List<Point2d> pts,
            List<double> buls)
        {
            bool flip = false;
            try
            {
                flip = pl2.Normal.Z < 0.0;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task06Dimension: unable to read Polyline2d normal on " + handle + ": " + ex.Message);
            }
            foreach (ObjectId vid in pl2)
            {
                if (vid.IsNull || vid.IsErased)
                {
                    continue;
                }
                Vertex2d vertex = tr.GetObject(vid, OpenMode.ForRead) as Vertex2d;
                if (vertex == null || vertex.VertexType == Vertex2dType.SplineControlVertex)
                {
                    continue;
                }
                Point3d worldPt;
                try
                {
                    worldPt = pl2.VertexPosition(vertex);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task06Dimension: unable to read Vertex2d on " + handle + ": " + ex.Message);
                    continue;
                }
                if (!IsFinite(worldPt.X) || !IsFinite(worldPt.Y))
                {
                    return false;
                }
                pts.Add(new Point2d(worldPt.X, worldPt.Y));
                double b = 0.0;
                try
                {
                    b = vertex.Bulge;
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task06Dimension: unable to read Vertex2d bulge on " + handle + ": " + ex.Message);
                }
                buls.Add(IsFinite(b) ? (flip ? -b : b) : 0.0);
            }
            return pts.Count >= 2;
        }

        // V2 Source: src/dimension_cad.py:498-514 (closed contour predicate)
        private static bool IsClosedContourEntity(Entity entity)
        {
            if (entity is Circle)
            {
                return true;
            }
            if (entity is Polyline)
            {
                return ((Polyline)entity).Closed;
            }
            if (entity is Polyline2d)
            {
                return ((Polyline2d)entity).Closed;
            }
            return false;
        }

        // V2 Source: src/infra/cad/scanner.py:195-230 (effective color lookup)
        private static int ResolveEffectiveColor(Entity entity, LayerFilter layerFilter)
        {
            int rawColor = entity.ColorIndex;
            if (rawColor == 0)
            {
                return 7;
            }
            if (rawColor == 256)
            {
                LayerInfo info = layerFilter.GetLayerInfo(entity.Layer);
                return info.Aci > 0 ? info.Aci : 7;
            }
            return rawColor;
        }

        // V2 Source: src/autocut_sel_lisp.py:242-255 (acut:tieeff ByBlock parent inheritance)
        private static int ResolveNestedEffectiveColor(
            Transaction tr,
            Entity entity,
            ObjectId[] containers,
            LayerFilter layerFilter)
        {
            int rawColor = entity.ColorIndex;
            if (rawColor == 256)
            {
                LayerInfo info = layerFilter.GetLayerInfo(entity.Layer);
                return info.Aci > 0 ? info.Aci : 7;
            }
            if (rawColor == 0)
            {
                if (containers != null)
                {
                    for (int i = 0; i < containers.Length; i++)
                    {
                        ObjectId cid = containers[i];
                        if (cid.IsNull || cid.IsErased)
                        {
                            continue;
                        }
                        Entity parent = tr.GetObject(cid, OpenMode.ForRead) as Entity;
                        if (parent == null)
                        {
                            continue;
                        }
                        int pc = parent.ColorIndex;
                        if (pc == 256)
                        {
                            LayerInfo pinfo = layerFilter.GetLayerInfo(parent.Layer);
                            return pinfo.Aci > 0 ? pinfo.Aci : 7;
                        }
                        if (pc != 0)
                        {
                            return pc;
                        }
                    }
                }
                return 7;
            }
            return rawColor;
        }

        // V2 Source: src/infra/cad/scanner.py:551-560 (safe handle string)
        private static string SafeHandle(DBObject obj)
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
                PluginLog.Warn("Task06Dimension: unable to read handle: " + ex.Message);
                return "";
            }
        }

        // V2 Source: src/dimension_core.py:55-62 (finite check)
        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
