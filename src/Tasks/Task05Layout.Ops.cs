using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Common;
using PureCS.Core.Layout;
using PureCS.Infra.Cad;
using PureCS.Tasks.Common;
using PureCS.Infra.Graphics;

namespace PureCS.Tasks
{
    public static partial class Task05Layout
    {
        // V2 Source: src/autocut_layout_align_common.py:203-267 (_build_oversized_isolation_layout)
        private static PbExecRecord ApplyOversizedIsolation(
            Database database,
            List<LayoutRejection> oversizedList,
            LayoutResult layout,
            string layoutLayer,
            string frameLayer,
            PbRunOptions opts,
            PbApplyResult result,
            BBox? existingLayoutBounds,
            double boardGap)
        {
            double effBoardGap = boardGap > 0.0 ? boardGap : (opts.BoardGap > 0.0 ? opts.BoardGap : 100.0);
            double pieceGap = Math.Max(20.0, opts.PieceGap > 0.0 ? opts.PieceGap : 15.0);
            double cursorX;
            double topY;
            if (layout.Boards != null && layout.Boards.Count > 0)
            {
                double maxRight = double.NegativeInfinity;
                double selTop = 0.0;
                for (int i = 0; i < layout.Boards.Count; i++)
                {
                    BBox bb = layout.Boards[i].Box;
                    if (bb.X1 > maxRight)
                    {
                        maxRight = bb.X1;
                        selTop = bb.Y1;
                    }
                }
                cursorX = maxRight + Math.Max(200.0, effBoardGap * 2.0);
                topY = selTop;
            }
            else
            {
                cursorX = layout.DrawingBox.X1 + 300.0;
                if (existingLayoutBounds.HasValue)
                {
                    cursorX = Math.Max(cursorX, existingLayoutBounds.Value.X1 + Math.Max(effBoardGap, 200.0));
                }
                topY = layout.DrawingBox.Y1;
            }

            double labelH = layout.LabelTextHeight.HasValue && layout.LabelTextHeight.Value > 0.0
                ? layout.LabelTextHeight.Value
                : DEFAULT_LABEL_HEIGHT;
            double labelGap = opts.LabelGap > 0.0 ? opts.LabelGap : 15.0;

            LayoutResult isoLayout = new LayoutResult();
            isoLayout.LayoutLayer = layoutLayer;
            isoLayout.FrameLayer = frameLayer;
            isoLayout.LabelTextHeight = labelH;

            List<PbOversizedItem> tracked = new List<PbOversizedItem>();
            for (int i = 0; i < oversizedList.Count; i++)
            {
                LayoutRejection rej = oversizedList[i];
                if (rej == null || rej.Members == null || rej.Members.Count == 0)
                {
                    continue;
                }
                BBox cbox = rej.ComponentBox;
                double pw = Math.Max(1.0, cbox.X1 - cbox.X0);
                double ph = Math.Max(1.0, cbox.Y1 - cbox.Y0);
                double cx = (cbox.X0 + cbox.X1) * 0.5;
                double cy = (cbox.Y0 + cbox.Y1) * 0.5;
                double dx = cursorX - cbox.X0;
                double dy = topY - cbox.Y1;
                string rawLbl = string.IsNullOrEmpty(rej.Label)
                    ? ("超板件" + (i + 1).ToString(CultureInfo.InvariantCulture))
                    : rej.Label;

                BoardItem item = new BoardItem();
                item.Order = i + 1;
                item.Label = rawLbl + "(超板材)";
                item.Members = new List<ScanContour>(rej.Members);
                item.RotationPoint = new Point2D(cx, cy);
                item.RotationAngle = 0.0;
                item.RotationAngleDeg = 0.0;
                item.ShapeDx = dx;
                item.ShapeDy = dy;
                item.ShapeTarget = new BBox(cursorX, topY - ph, cursorX + pw, topY);
                item.LabelTarget = new Point2D(cursorX + pw * 0.5, topY - ph - labelGap);
                item.LabelTextHeight = labelH;
                item.LabelWidth = Math.Max(labelH, pw * 0.6);
                isoLayout.Items.Add(item);

                PbOversizedItem oi = new PbOversizedItem();
                oi.Label = rawLbl;
                oi.Reason = rej.Reason ?? "超板材尺寸";
                oi.Width = rej.Size.Width;
                oi.Height = rej.Size.Height;
                oi.InnerWidth = rej.InnerSize.Width;
                oi.InnerHeight = rej.InnerSize.Height;
                for (int m = 0; m < rej.Members.Count; m++)
                {
                    oi.SourceHandles.Add(NormalizeHandle(rej.Members[m].Handle));
                }
                tracked.Add(oi);

                cursorX += pw + pieceGap;
            }

            PbExecRecord isoExec = ApplyLayoutAttempt(
                database, isoLayout, layoutLayer, frameLayer, opts);
            try
            {
                // Per user directive A: mark oversized copies red (never scale, never drop!).
                List<string> toRed = new List<string>();
                for (int i = 0; i < isoExec.Shapes.Count; i++)
                {
                    toRed.Add(isoExec.Shapes[i].CopyHandle);
                }
                for (int i = 0; i < isoExec.Labels.Count; i++)
                {
                    for (int k = 0; k < isoExec.Labels[i].AllHandles.Count; k++)
                    {
                        toRed.Add(isoExec.Labels[i].AllHandles[k]);
                    }
                }
                PbMarkRedResult redRes = null;
                if (opts.MarkOversizedRed && toRed.Count > 0)
                {
                    redRes = MarkRedCore(database, toRed, layoutLayer);
                    result.OversizedHandles.AddRange(redRes.Red);
                }

                Dictionary<int, List<string>> shapesByOrder =
                    new Dictionary<int, List<string>>();
                for (int i = 0; i < isoExec.Shapes.Count; i++)
                {
                    PbExecShape s = isoExec.Shapes[i];
                    List<string> list;
                    if (!shapesByOrder.TryGetValue(s.Order, out list))
                    {
                        list = new List<string>();
                        shapesByOrder[s.Order] = list;
                    }
                    list.Add(s.CopyHandle);
                }
                Dictionary<int, string> lblByOrder = new Dictionary<int, string>();
                for (int i = 0; i < isoExec.Labels.Count; i++)
                {
                    lblByOrder[isoExec.Labels[i].Order] = isoExec.Labels[i].CopyHandle;
                }
                for (int i = 0; i < tracked.Count; i++)
                {
                    PbOversizedItem oi = tracked[i];
                    int order = i + 1;
                    List<string> copies;
                    if (shapesByOrder.TryGetValue(order, out copies))
                    {
                        oi.CopyHandles.AddRange(copies);
                    }
                    string lh;
                    if (lblByOrder.TryGetValue(order, out lh))
                    {
                        oi.LabelHandle = lh;
                    }
                    oi.MarkedRed = opts.MarkOversizedRed &&
                        redRes != null && redRes.Red.Count > 0;
                    result.OversizedItems.Add(oi);
                    PluginLog.Warn(
                        "Task05Layout: oversized piece isolated (NOT scaled): " +
                        oi.Label + " (" +
                        oi.Width.ToString("0.1", CultureInfo.InvariantCulture) + "x" +
                        oi.Height.ToString("0.1", CultureInfo.InvariantCulture) + " mm)");
                }
                return isoExec;
            }
            catch
            {
                if (isoExec != null && isoExec.CreatedHandles.Count > 0)
                {
                    EraseHandles(database, isoExec.CreatedHandles);
                }
                throw;
            }
        }

        // V2 Source: src/layout_cad.py:706-851 (_mark_red_lisp + mark_red)
        private static PbMarkRedResult MarkRedCore(
            Database database,
            IList<string> handles,
            string layoutLayer)
        {
            PbMarkRedResult res = new PbMarkRedResult();
            List<string> clean = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (handles != null)
            {
                for (int i = 0; i < handles.Count; i++)
                {
                    string h = NormalizeHandle(handles[i]);
                    if (h.Length == 0 || seen.ContainsKey(h) || !IsHexHandle(h))
                    {
                        continue;
                    }
                    seen[h] = true;
                    clean.Add(h);
                }
            }
            res.Handles.AddRange(clean);
            if (clean.Count == 0 || database == null)
            {
                return res;
            }
            string targetLayer = string.IsNullOrEmpty(layoutLayer)
                ? PureCS.Contracts.Defaults.LAYOUT_DEFAULT_LAYER
                : layoutLayer.Trim();

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    for (int i = 0; i < clean.Count; i++)
                    {
                        string h = clean[i];
                        ObjectId id;
                        if (!TryResolveHandle(database, h, out id))
                        {
                            res.Errors.Add("E|" + h + "|对象不存在");
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                        if (ent == null)
                        {
                            res.Errors.Add("E|" + h + "|对象不是实体");
                            continue;
                        }
                        if (!string.Equals(
                            (ent.Layer ?? "").Trim(),
                            targetLayer,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            res.Errors.Add("E|" + h + "|图层不是 " + targetLayer);
                            continue;
                        }
                        ent.ColorIndex = 1;
                        ent.RecordGraphicsModified(true);
                        res.Red.Add(h);
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task05Layout: MarkRedCore failed", ex);
                    res.Errors.Add("E|FATAL|" + ex.Message);
                }
            }
            return res;
        }

        // V2 Source: src/layout_cad.py:854-942 (_heal_labels_lisp + heal_labels_in_place)
        private static bool HealLabelsCore(
            Database database,
            IList<PbLabelMove> moves)
        {
            if (database == null || moves == null || moves.Count == 0)
            {
                return true;
            }
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    for (int i = 0; i < moves.Count; i++)
                    {
                        PbLabelMove m = moves[i];
                        ObjectId id;
                        if (m == null || !TryResolveHandle(database, m.Handle, out id))
                        {
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                        if (ent == null)
                        {
                            continue;
                        }
                        if (m.Height > 0.1)
                        {
                            DBText dbText = ent as DBText;
                            if (dbText != null)
                            {
                                dbText.Height = m.Height;
                            }
                            else
                            {
                                MText mt = ent as MText;
                                if (mt != null)
                                {
                                    mt.TextHeight = m.Height;
                                }
                            }
                        }
                        ent.RecordGraphicsModified(true);
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task05Layout: HealLabels resize failed", ex);
                    return false;
                }
            }

            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    for (int i = 0; i < moves.Count; i++)
                    {
                        PbLabelMove m = moves[i];
                        ObjectId id;
                        if (m == null || !TryResolveHandle(database, m.Handle, out id))
                        {
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                        if (ent == null)
                        {
                            continue;
                        }
                        BBox? box = MeasureLabelVisualBox(ent, m.Handle, "");
                        if (!box.HasValue)
                        {
                            continue;
                        }
                        double cx = (box.Value.X0 + box.Value.X1) * 0.5;
                        double dx = m.TargetX - cx;
                        double dy = m.TargetTopY - box.Value.Y1;
                        if (Math.Abs(dx) > 1.0e-4 || Math.Abs(dy) > 1.0e-4)
                        {
                            ent.TransformBy(Matrix3d.Displacement(
                                new Vector3d(dx, dy, 0.0)));
                            ent.RecordGraphicsModified(true);
                        }
                    }
                    tr.Commit();
                    return true;
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task05Layout: HealLabels move failed", ex);
                    return false;
                }
            }
        }

        // V2 Source: src/layout_cad_layers.py:345-462 (rollback created entities)
        private static void EraseHandles(Database database, IList<string> handles)
        {
            if (database == null || handles == null || handles.Count == 0)
            {
                return;
            }
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    for (int i = handles.Count - 1; i >= 0; i--)
                    {
                        ObjectId id;
                        if (!TryResolveHandle(database, handles[i], out id) ||
                            id.IsErased)
                        {
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForWrite, false) as Entity;
                        if (ent != null && !ent.IsErased)
                        {
                            ent.Erase();
                        }
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    PluginLog.Exception("Task05Layout: EraseHandles failed", ex);
                }
            }
        }

        // V2 Source: src/layout_cad.py:321-328 (_board_label_source)
        private static string FindBoardLabelSourceHandle(LayoutResult layout)
        {
            if (layout == null || layout.Items == null)
            {
                return "";
            }
            for (int i = 0; i < layout.Items.Count; i++)
            {
                BoardItem it = layout.Items[i];
                if (it != null && it.Group != null && it.Group.Text != null)
                {
                    string h = NormalizeHandle(it.Group.Text.Handle);
                    if (h.Length > 0)
                    {
                        return h;
                    }
                }
            }
            return "";
        }

        // V2 Source: src/layout_cad.py:331-336 (_strip_control_chars)
        private static string StripControlChars(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                sb.Append((ch < 32 || ch == 127) ? ' ' : ch);
            }
            return sb.ToString();
        }

        // V2 Source: src/layout_cad.py:339-346 (_mtext_content)
        private static string FormatMTextContent(string text)
        {
            string raw = StripControlChars(text);
            string escaped = raw.Replace("\\", "\\\\")
                .Replace("{", "\\{")
                .Replace("}", "\\}");
            bool hasNonAscii = false;
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] > 127)
                {
                    hasNonAscii = true;
                    break;
                }
            }
            if (hasNonAscii)
            {
                return "{\\fSimSun|b0|i0|c134|p2;" + escaped + "}";
            }
            return escaped;
        }

        // V2 Source: src/layout_cad.py:428 (label text fallback)
        private static string FirstNonEmpty(string a, string b, string c)
        {
            if (!string.IsNullOrEmpty(a))
            {
                return a;
            }
            if (!string.IsNullOrEmpty(b))
            {
                return b;
            }
            return c ?? "";
        }

        // V2 Source: src/layout_cad.py:809-810 (hex handle guard)
        private static bool IsHexHandle(string handle)
        {
            return CadEntityUtils.IsHexHandle(handle);
        }

        // V2 Source: src/layout_cad_lisp.py:62-84 (bbox helper)
        private static BBox? TryReadExtents(Entity entity, string context)
        {
            double x0;
            double y0;
            double x1;
            double y1;
            if (!CadEntityUtils.TryReadEntityBounds2D(entity, out x0, out y0, out x1, out y1))
            {
                return null;
            }
            return new BBox(x0, y0, x1, y1);
        }

        private static void FilterLayoutScanTextsToSelection(
            ScanData scan,
            List<string> selectedContours,
            List<string> selectedTextHandles)
        {
            if (scan == null || scan.Texts == null || scan.Contours == null) return;
            Dictionary<string, bool> selSet = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < selectedContours.Count; i++)
                selSet[NormalizeHandle(selectedContours[i])] = true;
            Bounds2D? selBounds = null;
            for (int i = 0; i < scan.Contours.Count; i++)
            {
                ScanContour c = scan.Contours[i];
                if (c == null || !selSet.ContainsKey(NormalizeHandle(c.Handle))) continue;
                Bounds2D? cb = TryAlignRowBounds(c.LL, c.UR, c.P10, c.Radius);
                if (cb.HasValue) selBounds = selBounds.HasValue ? Bounds2D.Union(selBounds.Value, cb.Value) : cb.Value;
            }
            if (!selBounds.HasValue) return;
            Dictionary<string, bool> pickedSet = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (selectedTextHandles != null)
            {
                for (int i = 0; i < selectedTextHandles.Count; i++)
                {
                    string h = NormalizeHandle(selectedTextHandles[i]);
                    if (h.Length > 0) pickedSet[h] = true;
                }
            }
            List<ScanText> kept = new List<ScanText>(scan.Texts.Count);
            for (int i = 0; i < scan.Texts.Count; i++)
            {
                ScanText t = scan.Texts[i];
                if (t == null) continue;
                Bounds2D? tb = TryAlignRowBounds(t.LL, t.UR, null, null);
                if (!tb.HasValue) tb = TryAlignRowBounds(t.RawLL, t.RawUR, null, null);
                if (!tb.HasValue && t.Insert.HasValue) tb = new Bounds2D(t.Insert.Value.X, t.Insert.Value.Y, t.Insert.Value.X, t.Insert.Value.Y);
                if (!tb.HasValue && t.RawInsert.HasValue) tb = new Bounds2D(t.RawInsert.Value.X, t.RawInsert.Value.Y, t.RawInsert.Value.X, t.RawInsert.Value.Y);
                if (!tb.HasValue || TaskBatchIsolation.ShouldKeepLayoutScanText(t.Handle, tb, selBounds, pickedSet, 300.0, 500.0))
                    kept.Add(t);
            }
            scan.Texts = kept;
        }

        private static Bounds2D? TryAlignRowBounds(Point2D? ll, Point2D? ur, Point2D? center, double? radius)
        {
            if (ll.HasValue && ur.HasValue)
                return new Bounds2D(ll.Value.X, ll.Value.Y, ur.Value.X, ur.Value.Y);
            if (center.HasValue && radius.HasValue && radius.Value > 0.0)
                return new Bounds2D(center.Value.X - radius.Value, center.Value.Y - radius.Value, center.Value.X + radius.Value, center.Value.Y + radius.Value);
            return null;
        }

        // V2 Source: src/layout_cad_lisp.py:85-90 (handle read helper)
        private static string SafeHandle(DBObject obj)
        {
            return CadEntityUtils.SafeHandle(obj, "Task05Layout");
        }

        // V2 Source: src/layout_cad_lisp.py:115 (handent)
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
                objectId = database.GetObjectId(false, new Handle(numeric), 0);
                return !objectId.IsNull;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task05Layout: unable to resolve handle " +
                    (handleText ?? "") + ": " + ex.Message);
                return false;
            }
        }

        private static void SnapshotExistingLayoutLayers(
            Database database,
            string layoutLayer,
            string frameLayer,
            out BBox? bounds,
            out List<string> frameTexts,
            out List<BBox> framePolyBoxes)
        {
            BBox? foundBounds = null;
            List<string> foundTexts = new List<string>();
            List<BBox> foundFramePolyBoxes = new List<BBox>();
            bounds = null;
            frameTexts = foundTexts;
            framePolyBoxes = foundFramePolyBoxes;
            if (database == null)
            {
                return;
            }
            try
            {
                CadTaskRunner.ExecuteRead(database, delegate(Transaction tr)
                {
                    LayerTable lt = (LayerTable)tr.GetObject(
                        database.LayerTableId, OpenMode.ForRead);
                    bool hasLayout = !string.IsNullOrEmpty(layoutLayer) && lt.Has(layoutLayer);
                    bool hasFrame = !string.IsNullOrEmpty(frameLayer) && lt.Has(frameLayer);
                    if (!hasLayout && !hasFrame)
                    {
                        return;
                    }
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
                        Entity ent = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                        if (ent == null || ent.IsErased)
                        {
                            continue;
                        }
                        bool inLayout = hasLayout && Defaults.IsSameLayer(ent.Layer, layoutLayer);
                        bool inFrame = hasFrame && Defaults.IsSameLayer(ent.Layer, frameLayer);
                        if (!inLayout && !inFrame)
                        {
                            continue;
                        }
                        BBox? ext = TryReadExtents(ent, "existing_layout");
                        if (ext.HasValue)
                        {
                            foundBounds = foundBounds.HasValue
                                ? (BBox?)new BBox(
                                    Math.Min(foundBounds.Value.X0, ext.Value.X0),
                                    Math.Min(foundBounds.Value.Y0, ext.Value.Y0),
                                    Math.Max(foundBounds.Value.X1, ext.Value.X1),
                                    Math.Max(foundBounds.Value.Y1, ext.Value.Y1))
                                : ext;
                            if (inFrame)
                            {
                                Polyline pl = ent as Polyline;
                                Polyline2d pl2 = ent as Polyline2d;
                                if ((pl != null && pl.Closed) || (pl2 != null && pl2.Closed))
                                {
                                    foundFramePolyBoxes.Add(ext.Value);
                                }
                            }
                        }
                        DBText dbText = ent as DBText;
                        if (dbText != null)
                        {
                            string cleaned = MTextNormalizer.CleanLabel(dbText.TextString);
                            if (cleaned.Length > 0)
                            {
                                foundTexts.Add(cleaned);
                            }
                        }
                        else
                        {
                            MText mtext = ent as MText;
                            if (mtext != null)
                            {
                                string cleaned = MTextNormalizer.CleanLabel(mtext.Contents);
                                if (cleaned.Length > 0)
                                {
                                    foundTexts.Add(cleaned);
                                }
                            }
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task05Layout: snapshot existing layout layers failed: " + ex.Message);
            }
            bounds = foundBounds;
        }
    }
}
