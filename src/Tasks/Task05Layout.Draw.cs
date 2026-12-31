using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Cad;
using PureCS.Infra.Graphics;

namespace PureCS.Tasks
{

    public static partial class Task05Layout
    {
        private sealed class GlyphTemplateKey : IEquatable<GlyphTemplateKey>
        {
            public readonly string Text;
            public readonly double HeightKey;
            public readonly string Align;
            public readonly bool HasMaxWidth;
            public readonly double MaxWidthKey;
            public readonly double RotationKey;
            public readonly string FontName;
            public readonly int CurveSteps;

            // V2 Source: src/layout_cad.py:368-373 (_emit_cached_glyph key)
            public GlyphTemplateKey(
                string text,
                double effH,
                string align,
                double? maxWidth,
                double rotDeg,
                string fontName,
                int curveSteps)
            {
                Text = text ?? "";
                HeightKey = Math.Round(effH, 2);
                Align = align ?? "top_center";
                HasMaxWidth = maxWidth.HasValue;
                MaxWidthKey = maxWidth.HasValue ? Math.Round(maxWidth.Value, 1) : 0.0;
                RotationKey = Math.Round(rotDeg, 1);
                FontName = fontName ?? GdiTextPolylines.DEFAULT_FONT_NAME;
                CurveSteps = curveSteps;
            }

            public bool Equals(GlyphTemplateKey other)
            {
                if (other == null)
                {
                    return false;
                }
                return HeightKey == other.HeightKey &&
                    HasMaxWidth == other.HasMaxWidth &&
                    MaxWidthKey == other.MaxWidthKey &&
                    RotationKey == other.RotationKey &&
                    CurveSteps == other.CurveSteps &&
                    string.Equals(Text, other.Text, StringComparison.Ordinal) &&
                    string.Equals(Align, other.Align, StringComparison.Ordinal) &&
                    string.Equals(FontName, other.FontName, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return Equals(obj as GlyphTemplateKey);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Text.GetHashCode();
                    h = (h * 397) ^ HeightKey.GetHashCode();
                    h = (h * 397) ^ Align.GetHashCode();
                    h = (h * 397) ^ (HasMaxWidth ? 1 : 0);
                    h = (h * 397) ^ MaxWidthKey.GetHashCode();
                    h = (h * 397) ^ RotationKey.GetHashCode();
                    h = (h * 397) ^ FontName.GetHashCode();
                    h = (h * 397) ^ CurveSteps;
                    return h;
                }
            }
        }

        private sealed class PbNativeLabelJob
        {
            public int Order;
            public string SourceHandle;
            public string LabelText;
            public double TargetX;
            public double TargetTopY;
            public double TextHeight;
            public double TextWidth;
            public double RotationRad;
            public string CreatedHandle;
            public string TargetLayer;
            public bool IsBoardLabel;
            public int BoardIndex;
            public double BoardLeft;
            public double BoardTop;

            public PbNativeLabelJob()
            {
                SourceHandle = "";
                LabelText = "";
                CreatedHandle = "";
                TargetLayer = "";
            }
        }

        // V2 Source: src/layout_cad.py:395-597 + src/layout_cad_lisp.py:6-518
        private static PbExecRecord ApplyLayoutAttempt(
            Database database,
            LayoutResult layout,
            string layoutLayer,
            string frameLayer,
            PbRunOptions opts)
        {
            return ApplyLayoutAttempt(
                database, layout, layoutLayer, frameLayer, opts, 0);
        }

        private static PbExecRecord ApplyLayoutAttempt(
            Database database,
            LayoutResult layout,
            string layoutLayer,
            string frameLayer,
            PbRunOptions opts,
            int boardNumberOffset)
        {
            PbExecRecord exec = new PbExecRecord();
            Dictionary<GlyphTemplateKey, List<List<GdiPoint>>> glyphCache =
                new Dictionary<GlyphTemplateKey, List<List<GdiPoint>>>();
            List<PbNativeLabelJob> pendingNativeLabels = new List<PbNativeLabelJob>();

            string fontName = string.IsNullOrEmpty(opts.GlyphFontName)
                ? GdiTextPolylines.DEFAULT_FONT_NAME
                : opts.GlyphFontName;
            int curveSteps = opts.GlyphCurveSteps > 0
                ? opts.GlyphCurveSteps
                : GdiTextPolylines.DEFAULT_CURVE_STEPS;

            // Phase 1: create shape copies (strict rigid-body rotation + translation, zero scale),
            // vector glyph labels (or stage native labels), board frames, board labels, and footers.
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable bt = (BlockTable)tr.GetObject(
                        database.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord ms = (BlockTableRecord)tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    List<BoardItem> items = layout.Items ?? new List<BoardItem>();
                    for (int i = 0; i < items.Count; i++)
                    {
                        BoardItem item = items[i];
                        int order = item.Order.HasValue ? item.Order.Value : (i + 1);
                        PlacePieceMembers(
                            database, tr, ms, item, order, layoutLayer, exec);
                        EmitPieceLabel(
                            database, tr, ms, item, order, layout,
                            layoutLayer, opts, glyphCache, fontName, curveSteps,
                            pendingNativeLabels, exec);
                    }

                    string boardLabelSource = FindBoardLabelSourceHandle(layout);
                    double boardLabelH = layout.LabelTextHeight.HasValue &&
                        layout.LabelTextHeight.Value > 0.0
                        ? layout.LabelTextHeight.Value
                        : DEFAULT_LABEL_HEIGHT;

                    List<BoardState> boards = layout.Boards ?? new List<BoardState>();
                    for (int i = 0; i < boards.Count; i++)
                    {
                        BoardState board = boards[i];
                        EmitBoard(
                            database, tr, ms, board, frameLayer,
                            boardLabelSource, boardLabelH, opts,
                            glyphCache, fontName, curveSteps,
                            pendingNativeLabels, exec, boardNumberOffset);
                    }

                    tr.Commit();
                    exec.Ok = exec.Errors.Count == 0 && exec.Missing.Count == 0;
                    exec.Count = items.Count;
                }
                catch (Exception ex)
                {
                    PluginLog.Exception(
                        "Task05Layout: ApplyLayoutAttempt transaction failed", ex);
                    exec.Errors.Add("FATAL|TRANSACTION|" + ex.Message);
                    exec.Ok = false;
                    return exec;
                }
            }

            // Phase 2: after commit so AutoCAD 2007 recalculates fresh extents for
            // DBText/MText (no double-translation or wild jumps!), align native labels once.
            if (pendingNativeLabels.Count > 0)
            {
                AlignNativeLabelsOnce(database, pendingNativeLabels, exec);
            }

            return exec;
        }

        // V2 Source: src/layout_cad_lisp.py:165-232 (lc:shape)
        private static void PlacePieceMembers(
            Database database,
            Transaction tr,
            BlockTableRecord ms,
            BoardItem item,
            int order,
            string layoutLayer,
            PbExecRecord exec)
        {
            if (item == null || item.Members == null)
            {
                return;
            }
            Point3d rotCenter = new Point3d(
                item.RotationPoint.X, item.RotationPoint.Y, 0.0);
            double rotAngle = item.RotationAngle;
            Matrix3d moveMatrix = Matrix3d.Displacement(
                new Vector3d(item.ShapeDx, item.ShapeDy, 0.0));
            Matrix3d rotMatrix = Math.Abs(rotAngle) > 1.0e-9
                ? Matrix3d.Rotation(rotAngle, Vector3d.ZAxis, rotCenter)
                : Matrix3d.Identity;

            for (int m = 0; m < item.Members.Count; m++)
            {
                ScanContour member = item.Members[m];
                string srcHandle = NormalizeHandle(member == null ? "" : member.Handle);
                ObjectId srcId;
                if (srcHandle.Length == 0 ||
                    !TryResolveHandle(database, srcHandle, out srcId))
                {
                    exec.Missing.Add("M|" + srcHandle + "|源对象不存在");
                    continue;
                }
                Entity srcEnt = tr.GetObject(srcId, OpenMode.ForRead) as Entity;
                if (srcEnt == null)
                {
                    exec.Missing.Add("M|" + srcHandle + "|源对象不是实体");
                    continue;
                }

                Entity copy;
                try
                {
                    copy = CloneEntityForLayout(srcEnt, tr, ms);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task05Layout: clone failed for " + srcHandle + ": " + ex.Message);
                    exec.Missing.Add("M|" + srcHandle + "|复制失败|" + ex.Message);
                    continue;
                }
                if (copy == null)
                {
                    exec.Missing.Add("M|" + srcHandle + "|复制返回空对象");
                    continue;
                }

                try
                {
                    NormalizeAndFlattenEntity(copy, srcHandle);
                    copy.Layer = layoutLayer;
                    copy.ColorIndex = 7;

                    // Strict rigid-body transform: rotate all members around the SAME
                    // RotationPoint, then translate by the SAME (ShapeDx, ShapeDy). Zero scaling!
                    if (Math.Abs(rotAngle) > 1.0e-9)
                    {
                        copy.TransformBy(rotMatrix);
                    }
                    if (Math.Abs(item.ShapeDx) > 1.0e-12 ||
                        Math.Abs(item.ShapeDy) > 1.0e-12)
                    {
                        copy.TransformBy(moveMatrix);
                    }
                    copy.RecordGraphicsModified(true);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task05Layout: rigid transform failed for " +
                        srcHandle + ": " + ex.Message);
                    exec.Errors.Add("E|" + order.ToString(CultureInfo.InvariantCulture) +
                        "|TRANSFORM|" + srcHandle + "|" + ex.Message);
                    copy.Erase();
                    continue;
                }

                string copyHandle = SafeHandle(copy);
                exec.CreatedHandles.Add(copyHandle);
                BBox? box = TryReadExtents(copy, "shape " + copyHandle);
                if (!box.HasValue)
                {
                    exec.Errors.Add("E|" + order.ToString(CultureInfo.InvariantCulture) +
                        "|BBOX_AFTER|移动后没有包围盒|" + copyHandle);
                    continue;
                }

                PbExecShape shapeRow = new PbExecShape();
                shapeRow.Order = order;
                shapeRow.SourceHandle = srcHandle;
                shapeRow.CopyHandle = copyHandle;
                shapeRow.Box = box.Value;
                exec.Shapes.Add(shapeRow);
            }
        }

        // V2 Source: src/layout_cad_lisp.py:114-163 (lc:copy)
        private static Entity CloneEntityForLayout(
            Entity srcEnt,
            Transaction tr,
            BlockTableRecord ms)
        {
            Entity copy;
            AttributeReference attr = srcEnt as AttributeReference;
            if (attr != null)
            {
                DBText txt = new DBText();
                txt.TextString = attr.TextString ?? "";
                txt.Height = attr.Height > 1.0e-6 ? attr.Height : 10.0;
                txt.Position = attr.Position;
                txt.Rotation = attr.Rotation;
                txt.ColorIndex = ResolveEffectiveAci(srcEnt, tr);
                copy = txt;
            }
            else
            {
                copy = srcEnt.GetTransformedCopy(Matrix3d.Identity);
            }
            if (copy != null)
            {
                ms.AppendEntity(copy);
                tr.AddNewlyCreatedDBObject(copy, true);
            }
            return copy;
        }

        // V2 Source: src/layout_cad_lisp.py:121-150 (layer ACI fallback)
        private static int ResolveEffectiveAci(Entity entity, Transaction tr)
        {
            int raw = entity.ColorIndex;
            if (raw > 0 && raw < 256)
            {
                return raw;
            }
            try
            {
                LayerTable lt = (LayerTable)tr.GetObject(
                    entity.Database.LayerTableId, OpenMode.ForRead);
                if (lt.Has(entity.Layer))
                {
                    LayerTableRecord lr = (LayerTableRecord)tr.GetObject(
                        lt[entity.Layer], OpenMode.ForRead);
                    int lc = lr.Color.ColorIndex;
                    if (lc > 0 && lc < 256)
                    {
                        return Math.Abs(lc);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task05Layout: resolve layer ACI failed for '" +
                    (entity.Layer ?? "") + "': " + ex.Message);
            }
            return 7;
        }

        // V2 Source: src/layout_cad_lisp.py:92-112 (lc:flatten-z + Normal.Z < 0 guard)
        private static void NormalizeAndFlattenEntity(Entity entity, string handle)
        {
            Polyline pl = entity as Polyline;
            if (pl != null)
            {
                Vector3d n = pl.Normal;
                if (n.Z < 0.0 && Math.Abs(Math.Abs(n.Z) - 1.0) < 1.0e-6)
                {
                    // AutoCAD 2007 keeps OCS Elevation negated for Normal=(0,0,-1);
                    // Elevation=0.0 safely keeps geometry in the Z=0 plane without flipping X/Y.
                    pl.Elevation = 0.0;
                }
                else if (Math.Abs(Math.Abs(n.Z) - 1.0) < 1.0e-6)
                {
                    pl.Elevation = 0.0;
                }
                else
                {
                    PluginLog.Warn(
                        "Task05Layout: non-planar polyline normal on " + handle +
                        " (nz=" + n.Z.ToString("0.###", CultureInfo.InvariantCulture) + ")");
                }
                return;
            }
            Polyline2d pl2 = entity as Polyline2d;
            if (pl2 != null)
            {
                Vector3d n2 = pl2.Normal;
                if (Math.Abs(Math.Abs(n2.Z) - 1.0) < 1.0e-6)
                {
                    pl2.Elevation = 0.0;
                }
                return;
            }
            Circle circle = entity as Circle;
            if (circle != null)
            {
                Point3d c = circle.Center;
                if (Math.Abs(c.Z) > 1.0e-9)
                {
                    circle.Center = new Point3d(c.X, c.Y, 0.0);
                }
                return;
            }
            Arc arc = entity as Arc;
            if (arc != null)
            {
                Point3d c = arc.Center;
                if (Math.Abs(c.Z) > 1.0e-9)
                {
                    arc.Center = new Point3d(c.X, c.Y, 0.0);
                }
                return;
            }
            Ellipse ellipse = entity as Ellipse;
            if (ellipse != null)
            {
                Point3d c = ellipse.Center;
                if (Math.Abs(c.Z) > 1.0e-9)
                {
                    ellipse.Center = new Point3d(c.X, c.Y, 0.0);
                }
                return;
            }
            Line line = entity as Line;
            if (line != null)
            {
                Point3d s = line.StartPoint;
                Point3d e = line.EndPoint;
                if (Math.Abs(s.Z) > 1.0e-9 || Math.Abs(e.Z) > 1.0e-9)
                {
                    line.StartPoint = new Point3d(s.X, s.Y, 0.0);
                    line.EndPoint = new Point3d(e.X, e.Y, 0.0);
                }
            }
        }

        // V2 Source: src/layout_cad.py:412-478 (_lisp_items label branch)
        private static void EmitPieceLabel(
            Database database,
            Transaction tr,
            BlockTableRecord ms,
            BoardItem item,
            int order,
            LayoutResult layout,
            string layoutLayer,
            PbRunOptions opts,
            Dictionary<GlyphTemplateKey, List<List<GdiPoint>>> glyphCache,
            string fontName,
            int curveSteps,
            List<PbNativeLabelJob> pendingNativeLabels,
            PbExecRecord exec)
        {
            ScanText labelSource = (item.Group != null) ? item.Group.Text : null;
            string labelHandle = NormalizeHandle(labelSource == null ? "" : labelSource.Handle);
            Point2D labelTarget = item.LabelTarget.HasValue
                ? item.LabelTarget.Value
                : new Point2D(
                    (item.ShapeTarget.X0 + item.ShapeTarget.X1) * 0.5,
                    item.ShapeTarget.Y1);
            double labelRotDeg = item.LabelRotation.HasValue ? item.LabelRotation.Value : 0.0;
            double labelRotRad = labelRotDeg * (Math.PI / 180.0);
            double labelTextH = item.LabelTextHeight.HasValue && item.LabelTextHeight.Value > 0.0
                ? item.LabelTextHeight.Value
                : (layout.LabelTextHeight.HasValue && layout.LabelTextHeight.Value > 0.0
                    ? layout.LabelTextHeight.Value
                    : 0.0);
            double labelTextW = item.LabelWidth;
            if (labelTextW <= 0.0)
            {
                double srcW = (labelSource != null && labelSource.Width.HasValue)
                    ? labelSource.Width.Value : 0.0;
                labelTextW = Math.Max(labelTextH, srcW);
            }
            string labelText = FirstNonEmpty(
                item.Label,
                labelSource == null ? "" : labelSource.Raw,
                labelSource == null ? "" : labelSource.Label).Trim();

            if (opts.UseVectorGlyphs && labelText.Length > 0)
            {
                double effH;
                double ax;
                double ay;
                string align;
                double? maxWidth;
                double rotDeg;

                if (item.LabelBox.HasValue)
                {
                    BBox lb = item.LabelBox.Value;
                    ax = (lb.X0 + lb.X1) * 0.5;
                    ay = (lb.Y0 + lb.Y1) * 0.5;
                    double lboxW = Math.Max(4.0, lb.X1 - lb.X0);
                    double lboxH = Math.Max(4.0, lb.Y1 - lb.Y0);
                    align = "center";
                    if (Math.Abs(labelRotDeg - 90.0) < 1.0)
                    {
                        effH = Math.Min(labelTextH > 0.0 ? labelTextH : 60.0, lboxW * 0.96);
                        maxWidth = lboxH * 0.98;
                        rotDeg = 90.0;
                    }
                    else
                    {
                        effH = Math.Min(labelTextH > 0.0 ? labelTextH : 60.0, lboxH * 0.96);
                        maxWidth = lboxW * 0.98;
                        rotDeg = 0.0;
                    }
                }
                else
                {
                    ax = labelTarget.X;
                    ay = labelTarget.Y;
                    effH = labelTextH > 0.0 ? labelTextH : 60.0;
                    align = "top_center";
                    maxWidth = Math.Max(8.0, (item.ShapeTarget.X1 - item.ShapeTarget.X0) * 0.88);
                    rotDeg = 0.0;
                }

                List<string> createdGlyphs = EmitCachedGlyph(
                    tr, ms, layoutLayer, labelText, ax, ay, effH, align,
                    maxWidth, rotDeg, fontName, curveSteps, glyphCache, exec);
                if (createdGlyphs.Count > 0)
                {
                    PbExecLabel lrow = new PbExecLabel();
                    lrow.Order = order;
                    lrow.SourceHandle = "OUTLINE";
                    lrow.CopyHandle = createdGlyphs[0];
                    lrow.AllHandles.AddRange(createdGlyphs);
                    lrow.X = labelTarget.X;
                    lrow.Y = labelTarget.Y;
                    exec.Labels.Add(lrow);
                    return;
                }
            }

            // Native TEXT/MTEXT fallback (when UseVectorGlyphs=false or GDI returned empty contours).
            Entity labelEnt = null;
            string sourceTag = "SYNTH";
            if (labelHandle.Length > 0)
            {
                ObjectId srcId;
                if (TryResolveHandle(database, labelHandle, out srcId))
                {
                    Entity srcEnt = tr.GetObject(srcId, OpenMode.ForRead) as Entity;
                    if (srcEnt != null)
                    {
                        labelEnt = CloneEntityForLayout(srcEnt, tr, ms);
                        if (labelEnt != null)
                        {
                            sourceTag = labelHandle;
                            ConfigureClonedLabel(
                                labelEnt, layoutLayer, labelTextH, labelTextW, labelRotRad);
                        }
                    }
                }
            }
            if (labelEnt == null && labelText.Length > 0)
            {
                DBText txt = new DBText();
                txt.Layer = layoutLayer;
                txt.ColorIndex = 7;
                txt.Position = new Point3d(labelTarget.X, labelTarget.Y, 0.0);
                txt.Height = labelTextH > 1.0 ? labelTextH : DEFAULT_LABEL_HEIGHT;
                txt.TextString = StripControlChars(labelText);
                txt.Rotation = labelRotRad;
                ms.AppendEntity(txt);
                tr.AddNewlyCreatedDBObject(txt, true);
                labelEnt = txt;
                sourceTag = "SYNTH";
            }
            if (labelEnt == null)
            {
                exec.Errors.Add("E|" + order.ToString(CultureInfo.InvariantCulture) +
                    "|LABEL|创建编号失败");
                return;
            }
            labelEnt.RecordGraphicsModified(true);
            string newHandle = SafeHandle(labelEnt);
            exec.CreatedHandles.Add(newHandle);

            PbExecLabel row = new PbExecLabel();
            row.Order = order;
            row.SourceHandle = sourceTag;
            row.CopyHandle = newHandle;
            row.AllHandles.Add(newHandle);
            row.X = labelTarget.X;
            row.Y = labelTarget.Y;
            exec.Labels.Add(row);

            PbNativeLabelJob job = new PbNativeLabelJob();
            job.Order = order;
            job.SourceHandle = sourceTag;
            job.LabelText = labelText;
            job.TargetX = labelTarget.X;
            job.TargetTopY = labelTarget.Y;
            job.TextHeight = labelTextH;
            job.TextWidth = labelTextW;
            job.RotationRad = labelRotRad;
            job.CreatedHandle = newHandle;
            job.TargetLayer = layoutLayer;
            job.IsBoardLabel = false;
            pendingNativeLabels.Add(job);
        }

        // V2 Source: src/layout_cad.py:480-544 (_lisp_boards)
        private static void EmitBoard(
            Database database,
            Transaction tr,
            BlockTableRecord ms,
            BoardState board,
            string frameLayer,
            string boardLabelSource,
            double boardLabelH,
            PbRunOptions opts,
            Dictionary<GlyphTemplateKey, List<List<GdiPoint>>> glyphCache,
            string fontName,
            int curveSteps,
            List<PbNativeLabelJob> pendingNativeLabels,
            PbExecRecord exec,
            int boardNumberOffset)
        {
            if (board == null)
            {
                return;
            }
            int number = board.Index;
            string frameHandle = EmitClosedRect(
                tr, ms, frameLayer, board.Box, 7, exec);
            if (frameHandle.Length == 0)
            {
                exec.Errors.Add("E|" + number.ToString(CultureInfo.InvariantCulture) +
                    "|FRAME|创建板框失败");
                return;
            }

            string innerFrameHandle = "";
            if (opts.DrawInnerFrame)
            {
                innerFrameHandle = EmitClosedRect(
                    tr, ms, frameLayer, board.InnerBox, 7, exec);
            }

            PbExecBoard brow = new PbExecBoard();
            brow.Board = number;
            brow.Left = board.Box.X0;
            brow.Bottom = board.Box.Y0;
            brow.Right = board.Box.X1;
            brow.Top = board.Box.Y1;
            brow.FrameHandle = frameHandle;
            brow.InnerFrameHandle = innerFrameHandle;

            string btag = LayoutBatchSafety.FormatBoardTag(number, boardNumberOffset);
            double btagX = board.Box.X0 + 20.0;
            double btagY = board.Box.Y1 + 30.0;
            double effBh = boardLabelH > 0.0 ? boardLabelH : DEFAULT_LABEL_HEIGHT;

            bool btagDone = false;
            if (opts.UseVectorGlyphs)
            {
                List<string> glyphHandles = EmitCachedGlyph(
                    tr, ms, frameLayer, btag, btagX, btagY, effBh,
                    "bottom_left", null, 0.0, fontName, curveSteps, glyphCache, exec);
                if (glyphHandles.Count > 0)
                {
                    brow.LabelHandle = glyphHandles[0];
                    brow.LabelAllHandles.AddRange(glyphHandles);
                    btagDone = true;
                }
            }
            if (!btagDone)
            {
                Entity blEnt = null;
                if (boardLabelSource.Length > 0)
                {
                    ObjectId srcId;
                    if (TryResolveHandle(database, boardLabelSource, out srcId))
                    {
                        Entity src = tr.GetObject(srcId, OpenMode.ForRead) as Entity;
                        if (src != null)
                        {
                            blEnt = CloneEntityForLayout(src, tr, ms);
                            if (blEnt != null)
                            {
                                SetEntityText(blEnt, btag);
                                ConfigureClonedLabel(blEnt, frameLayer, effBh, 0.0, 0.0);
                            }
                        }
                    }
                }
                if (blEnt == null)
                {
                    DBText bt = new DBText();
                    bt.Layer = frameLayer;
                    bt.ColorIndex = 7;
                    bt.Position = new Point3d(btagX, btagY, 0.0);
                    bt.Height = effBh > 1.0 ? effBh : DEFAULT_LABEL_HEIGHT;
                    bt.TextString = btag;
                    bt.Rotation = 0.0;
                    ms.AppendEntity(bt);
                    tr.AddNewlyCreatedDBObject(bt, true);
                    blEnt = bt;
                }
                blEnt.RecordGraphicsModified(true);
                string blHandle = SafeHandle(blEnt);
                exec.CreatedHandles.Add(blHandle);
                brow.LabelHandle = blHandle;
                brow.LabelAllHandles.Add(blHandle);

                PbNativeLabelJob job = new PbNativeLabelJob();
                job.IsBoardLabel = true;
                job.BoardIndex = number;
                job.BoardLeft = board.Box.X0;
                job.BoardTop = board.Box.Y1;
                job.CreatedHandle = blHandle;
                job.TargetLayer = frameLayer;
                pendingNativeLabels.Add(job);
            }
            exec.Boards.Add(brow);

            double boardW = Math.Max(100.0, board.Box.X1 - board.Box.X0);
            List<BoardFooterLine> footers = LayoutPart2.GetFooterLineObjects(board);
            if (footers != null)
            {
                for (int fi = 0; fi < footers.Count; fi++)
                {
                    BoardFooterLine fl = footers[fi];
                    string rawText = (fl == null ? "" : (fl.Text ?? "")).Trim();
                    if (rawText.Length == 0)
                    {
                        continue;
                    }
                    int fIdx = fi + 1;
                    bool fDone = false;
                    if (opts.UseVectorGlyphs)
                    {
                        List<string> fGlyphs = EmitCachedGlyph(
                            tr, ms, frameLayer, rawText, fl.X, fl.Y, fl.Height,
                            "top_center", boardW * 0.92, 0.0, fontName, curveSteps,
                            glyphCache, exec);
                        if (fGlyphs.Count > 0)
                        {
                            PbExecFooter frow = new PbExecFooter();
                            frow.Board = number;
                            frow.Index = fIdx;
                            frow.CopyHandle = fGlyphs[0];
                            frow.AllHandles.AddRange(fGlyphs);
                            exec.BoardFooters.Add(frow);
                            fDone = true;
                        }
                    }
                    if (!fDone)
                    {
                        MText mt = new MText();
                        mt.Layer = frameLayer;
                        mt.ColorIndex = 7;
                        mt.Location = new Point3d(fl.X, fl.Y, 0.0);
                        mt.TextHeight = fl.Height > 1.0 ? fl.Height : 120.0;
                        mt.Width = 0.0;
                        mt.Attachment = (AttachmentPoint)2; // TopCenter
                        mt.Contents = FormatMTextContent(rawText);
                        mt.Rotation = 0.0;
                        ms.AppendEntity(mt);
                        tr.AddNewlyCreatedDBObject(mt, true);
                        mt.RecordGraphicsModified(true);
                        string fh = SafeHandle(mt);
                        exec.CreatedHandles.Add(fh);
                        PbExecFooter frow = new PbExecFooter();
                        frow.Board = number;
                        frow.Index = fIdx;
                        frow.CopyHandle = fh;
                        frow.AllHandles.Add(fh);
                        exec.BoardFooters.Add(frow);
                    }
                }
            }
        }

        // V2 Source: src/layout_cad_lisp.py:301-334 (lc:frame)
        private static string EmitClosedRect(
            Transaction tr,
            BlockTableRecord ms,
            string layer,
            BBox box,
            int colorIndex,
            PbExecRecord exec)
        {
            Polyline pl = new Polyline(4);
            pl.AddVertexAt(0, new Point2d(box.X0, box.Y0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(1, new Point2d(box.X1, box.Y0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(2, new Point2d(box.X1, box.Y1), 0.0, 0.0, 0.0);
            pl.AddVertexAt(3, new Point2d(box.X0, box.Y1), 0.0, 0.0, 0.0);
            pl.Closed = true;
            pl.Layer = layer;
            pl.ColorIndex = colorIndex;
            pl.Elevation = 0.0;
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            pl.RecordGraphicsModified(true);
            string handle = SafeHandle(pl);
            exec.CreatedHandles.Add(handle);
            return handle;
        }

        // V2 Source: src/layout_cad.py:368-392 (_emit_cached_glyph)
        // + src/layout_cad_lisp.py:451-482 (lc:glyph-poly/def/place)
        private static List<string> EmitCachedGlyph(
            Transaction tr,
            BlockTableRecord ms,
            string layer,
            string text,
            double ax,
            double ay,
            double effH,
            string align,
            double? maxWidth,
            double rotDeg,
            string fontName,
            int curveSteps,
            Dictionary<GlyphTemplateKey, List<List<GdiPoint>>> cache,
            PbExecRecord exec)
        {
            List<string> created = new List<string>();
            GlyphTemplateKey key = new GlyphTemplateKey(
                text, effH, align, maxWidth, rotDeg, fontName, curveSteps);
            List<List<GdiPoint>> polys;
            if (!cache.TryGetValue(key, out polys))
            {
                try
                {
                    polys = GdiTextPolylines.TextToPolylines(
                        text, 0.0, 0.0, effH, align, maxWidth,
                        fontName, curveSteps, rotDeg);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Task05Layout: GdiTextPolylines failed for '" +
                        (text ?? "") + "': " + ex.Message);
                    polys = new List<List<GdiPoint>>();
                }
                cache[key] = polys;
            }
            if (polys == null || polys.Count == 0)
            {
                return created;
            }
            for (int c = 0; c < polys.Count; c++)
            {
                List<GdiPoint> pts = polys[c];
                if (pts == null || pts.Count < 3)
                {
                    continue;
                }
                Polyline pl = new Polyline(pts.Count);
                for (int p = 0; p < pts.Count; p++)
                {
                    pl.AddVertexAt(
                        p,
                        new Point2d(pts[p].X + ax, pts[p].Y + ay),
                        0.0, 0.0, 0.0);
                }
                pl.Closed = true;
                pl.Layer = layer;
                pl.ColorIndex = 7;
                pl.Elevation = 0.0;
                ms.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                pl.RecordGraphicsModified(true);
                string h = SafeHandle(pl);
                if (h.Length > 0)
                {
                    created.Add(h);
                    exec.CreatedHandles.Add(h);
                }
            }
            return created;
        }

        // V2 Source: src/layout_cad_lisp.py:233-299 (lc:label + lc:board-label single move)
        private static void AlignNativeLabelsOnce(
            Database database,
            List<PbNativeLabelJob> jobs,
            PbExecRecord exec)
        {
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                try
                {
                    for (int i = 0; i < jobs.Count; i++)
                    {
                        PbNativeLabelJob job = jobs[i];
                        ObjectId id;
                        if (!TryResolveHandle(database, job.CreatedHandle, out id))
                        {
                            continue;
                        }
                        Entity ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                        if (ent == null)
                        {
                            continue;
                        }
                        BBox? box = MeasureLabelVisualBox(ent, job.CreatedHandle, job.LabelText);
                        if (!box.HasValue)
                        {
                            continue;
                        }
                        double dx;
                        double dy;
                        if (job.IsBoardLabel)
                        {
                            dx = (job.BoardLeft + 20.0) - box.Value.X0;
                            dy = (job.BoardTop + 30.0) - box.Value.Y0;
                        }
                        else
                        {
                            double cx = (box.Value.X0 + box.Value.X1) * 0.5;
                            dx = job.TargetX - cx;
                            dy = job.TargetTopY - box.Value.Y1;
                        }
                        if (Math.Abs(dx) > 1.0e-6 || Math.Abs(dy) > 1.0e-6)
                        {
                            ent.TransformBy(Matrix3d.Displacement(
                                new Vector3d(dx, dy, 0.0)));
                            ent.Layer = job.TargetLayer;
                            ent.RecordGraphicsModified(true);
                        }
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    PluginLog.Exception(
                        "Task05Layout: AlignNativeLabelsOnce failed", ex);
                    exec.Errors.Add("LABEL_ALIGN|" + ex.Message);
                }
            }
        }

        // V2 Source: src/core/align/labels_and_probe.py:469-568
        private static BBox? MeasureLabelVisualBox(
            Entity entity,
            string handle,
            string label)
        {
            BBox? extents = TryReadExtents(entity, "label " + handle);
            MText mtext = entity as MText;
            if (mtext == null || !extents.HasValue)
            {
                return extents;
            }
            ScanText row = new ScanText();
            row.Handle = handle;
            row.EType = "AcDbMText";
            row.Layer = mtext.Layer ?? "";
            try
            {
                row.Color = mtext.ColorIndex;
                row.Raw = mtext.Contents ?? "";
                row.Label = string.IsNullOrEmpty(label) ? row.Raw : label;
                Point3d loc = mtext.Location;
                row.Insert = new Point2D(loc.X, loc.Y);
                row.RawInsert = row.Insert;
                Vector3d dir = mtext.Direction;
                row.DirVec = new Point2D(dir.X, dir.Y);
                row.Rotation = mtext.Rotation;
                row.Height = mtext.TextHeight;
                row.Width = mtext.Width;
                row.ActualWidth = mtext.ActualWidth;
                row.ActualHeight = mtext.ActualHeight;
                row.Attachment = (int)mtext.Attachment;
                row.LL = new Point2D(extents.Value.X0, extents.Value.Y0);
                row.UR = new Point2D(extents.Value.X1, extents.Value.Y1);
                row.RawLL = row.LL;
                row.RawUR = row.UR;
                BBox? visual = LabelsAndProbe._text_visual_bbox(row);
                return visual.HasValue ? visual : extents;
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Task05Layout: MText visual bbox fallback for " +
                    handle + ": " + ex.Message);
                return extents;
            }
        }

        // V2 Source: src/layout_cad_lisp.py:233-267 (configure cloned label)
        private static void ConfigureClonedLabel(
            Entity entity,
            string layer,
            double height,
            double width,
            double rotRad)
        {
            entity.Layer = layer;
            entity.ColorIndex = 7;
            DBText dbText = entity as DBText;
            if (dbText != null)
            {
                if (height > 0.0)
                {
                    dbText.Height = height;
                }
                dbText.Rotation = rotRad;
                Point3d pos = dbText.Position;
                if (Math.Abs(pos.Z) > 1.0e-9)
                {
                    dbText.Position = new Point3d(pos.X, pos.Y, 0.0);
                }
                return;
            }
            MText mtext = entity as MText;
            if (mtext != null)
            {
                if (height > 0.0)
                {
                    mtext.TextHeight = height;
                }
                mtext.Width = Math.Max(width, height);
                mtext.Attachment = (AttachmentPoint)1; // TopLeft
                mtext.Rotation = rotRad;
                Point3d loc = mtext.Location;
                if (Math.Abs(loc.Z) > 1.0e-9)
                {
                    mtext.Location = new Point3d(loc.X, loc.Y, 0.0);
                }
            }
        }

        // V2 Source: src/layout_cad_lisp.py:341 (vla-put-TextString)
        private static void SetEntityText(Entity entity, string text)
        {
            DBText dbText = entity as DBText;
            if (dbText != null)
            {
                dbText.TextString = text ?? "";
                return;
            }
            MText mtext = entity as MText;
            if (mtext != null)
            {
                mtext.Contents = FormatMTextContent(text ?? "");
            }
        }

    }
}
