using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PureCS.Core.Align;
using PureCS.Infra.Cad;

namespace PureCS.Tasks
{
    public static partial class Task04Align
    {
        private sealed class DqLabelJob
        {
            public AlignLayoutItem PlanItem;
            public DqApplyItemResult ResultItem;
            public ScanText SourceText;
            public bool AutoLabel;
            public string SourceHandle;
            public string LabelHandle;
            public double TargetX;
            public double LabelHeight;
            public int AutoColor;

            // V2 Source: src/align_cad.py:849-935 (label job)
            public DqLabelJob()
            {
                SourceHandle = "";
                LabelHandle = "";
                AutoColor = LabelsAndProbe.AUTO_LABEL_DEFAULT_COLOR;
            }
        }

        // V2 Source: src/align_cad.py:849-935 (apply_plan)
        private static DqApplyResult ApplyAttempt(
            Database database,
            AlignPlan plan,
            string alignLayer,
            AlignOptions layoutOptions)
        {
            DqApplyResult result = new DqApplyResult();
            result.AlignLayer = alignLayer;
            result.Items = BuildAttemptItems(plan.Layout);
            if (result.Items.Count != plan.Layout.Items.Count)
            {
                return Fail(result,
                    "水平对齐内部项数量不一致。");
            }

            double minBottom;
            if (!ApplyShapes(
                database,
                plan,
                result,
                alignLayer,
                out minBottom))
            {
                return result;
            }
            if (!ApplyLabels(
                database,
                plan,
                result,
                alignLayer,
                minBottom,
                layoutOptions))
            {
                return result;
            }
            result.MovedShapes = CountPlannedShapes(plan.Layout);
            result.MovedLabels = CountPlannedLabels(plan.Layout);
            result.Success = true;
            result.Completed = true;
            result.Applied = true;
            result.FinalRight = plan.Layout.FinalRight;
            result.LabelLineY = plan.Layout.LabelLineY;
            result.CopyHandles = AggregateCopyHandles(result);
            return result;
        }

        // V2 Source: src/align_cad.py:849-935 (apply items)
        private static List<DqApplyItemResult> BuildAttemptItems(
            AlignLayout layout)
        {
            List<DqApplyItemResult> items =
                new List<DqApplyItemResult>();
            for (int index = 0;
                index < layout.Items.Count; index++)
            {
                AlignLayoutItem source = layout.Items[index];
                DqApplyItemResult row =
                    new DqApplyItemResult();
                row.Order = source.Order;
                row.Label = source.Label ?? "";
                row.HasLabel = source.HasLabel;
                row.AutoLabel = source.AutoLabel;
                row.ShapeCenterX =
                    source.ShapeCenterX.HasValue
                        ? source.ShapeCenterX.Value : 0.0;
                if (source.ShapeTarget.HasValue)
                {
                    BBox target = source.ShapeTarget.Value;
                    row.Left = target.X0;
                    row.Bottom = target.Y0;
                    row.Right = target.X1;
                    row.Top = target.Y1;
                }
                if (source.LabelTarget.HasValue)
                {
                    row.LabelX =
                        source.LabelTarget.Value.X;
                    row.LabelY =
                        source.LabelTarget.Value.Y;
                }
                for (int memberIndex = 0;
                    memberIndex < source.Members.Count;
                    memberIndex++)
                {
                    ScanContour member =
                        source.Members[memberIndex];
                    if (member != null &&
                        !string.IsNullOrEmpty(member.Handle))
                    {
                        row.SourceHandles.Add(member.Handle);
                    }
                }
                if (source.Group != null &&
                    source.Group.Text != null &&
                    !string.IsNullOrEmpty(
                        source.Group.Text.Handle))
                {
                    ScanText sourceText = source.Group.Text;
                    row.OrigLabelHandle = sourceText.Handle;
                    row.OrigLabelLayer =
                        sourceText.Layer ?? "";
                    row.OrigLabelColor =
                        sourceText.Color;
                }
                items.Add(row);
            }
            return items;
        }

        // V2 Source: src/align_cad_apply_lisp.py:197-342 (ap:layout-piece)
        // Batched into 3 transactions total (copy -> measure -> translate) instead of 3N.
        private static bool ApplyShapes(
            Database database,
            AlignPlan plan,
            DqApplyResult result,
            string alignLayer,
            out double minBottom)
        {
            minBottom = double.MaxValue;
            double finalRight = double.NegativeInfinity;
            int itemCount = plan.Layout.Items.Count;
            if (itemCount == 0)
            {
                plan.Layout.FinalRight = finalRight;
                return true;
            }

            for (int index = 0; index < itemCount; index++)
            {
                AlignLayoutItem planItem = plan.Layout.Items[index];
                if (planItem.RotationPoint == null ||
                    planItem.RotationAngle == null ||
                    planItem.ShapeTarget == null)
                {
                    return AddProblem(result,
                        "水平对齐第 " +
                        planItem.Order.ToString(
                            CultureInfo.InvariantCulture) +
                        " 项缺少图形定位数据。");
                }
            }

            // Batch 1: copy, flatten, and rotate all shape members in one transaction.
            List<List<string>> perItemHandles =
                new List<List<string>>(itemCount);
            string copyError = CreateAllShapeCopies(
                database,
                plan.Layout.Items,
                alignLayer,
                perItemHandles);
            if (copyError.Length > 0)
            {
                return AddProblem(result, copyError);
            }
            for (int index = 0; index < itemCount; index++)
            {
                List<string> copyHandles = perItemHandles[index];
                DqApplyItemResult resultItem = result.Items[index];
                for (int copyIndex = 0;
                    copyIndex < copyHandles.Count; copyIndex++)
                {
                    result.CreatedHandles.Add(copyHandles[copyIndex]);
                    resultItem.CopyHandles.Add(copyHandles[copyIndex]);
                }
            }

            // Batch 2: measure true extents of all copied items in one transaction.
            List<BBox?> perItemBoxes = new List<BBox?>(itemCount);
            string measureError = MeasureAllShapeHandles(
                database,
                perItemHandles,
                perItemBoxes);
            if (measureError.Length > 0)
            {
                return AddProblem(result, measureError);
            }

            double[] dxs = new double[itemCount];
            double[] dys = new double[itemCount];
            BBox[] actualBoxes = new BBox[itemCount];
            double[] targetCenterXs = new double[itemCount];
            double[] widths = new double[itemCount];
            double[] heights = new double[itemCount];
            bool anyMove = false;
            for (int index = 0; index < itemCount; index++)
            {
                AlignLayoutItem planItem = plan.Layout.Items[index];
                BBox? measured = perItemBoxes[index];
                if (!measured.HasValue)
                {
                    return AddProblem(
                        result,
                        "无法计算复制轮廓的外包围框。");
                }
                BBox box = measured.Value;
                double width = box.X1 - box.X0;
                double height = box.Y1 - box.Y0;
                double targetLeft = planItem.ShapeTarget.Value.X0;
                double targetCenterX = targetLeft + width * 0.5;
                double targetCenterY = plan.Layout.DestY;
                double sourceCenterX = (box.X0 + box.X1) * 0.5;
                double sourceCenterY = (box.Y0 + box.Y1) * 0.5;
                double dx = targetCenterX - sourceCenterX;
                double dy = targetCenterY - sourceCenterY;
                dxs[index] = dx;
                dys[index] = dy;
                if (Math.Abs(dx) > 1.0e-12 || Math.Abs(dy) > 1.0e-12)
                {
                    anyMove = true;
                }
                widths[index] = width;
                heights[index] = height;
                targetCenterXs[index] = targetCenterX;
                actualBoxes[index] = new BBox(
                    box.X0 + dx,
                    box.Y0 + dy,
                    box.X1 + dx,
                    box.Y1 + dy);
            }

            // Batch 3: translate all moving items in one transaction.
            if (anyMove)
            {
                string translateError = TranslateAllShapeHandles(
                    database,
                    perItemHandles,
                    dxs,
                    dys,
                    alignLayer);
                if (translateError.Length > 0)
                {
                    return AddProblem(result, translateError);
                }
            }

            for (int index = 0; index < itemCount; index++)
            {
                AlignLayoutItem planItem = plan.Layout.Items[index];
                DqApplyItemResult resultItem = result.Items[index];
                BBox actual = actualBoxes[index];
                double targetCenterX = targetCenterXs[index];
                planItem.ShapeTarget = actual;
                planItem.Width = widths[index];
                planItem.Height = heights[index];
                planItem.ShapeCenterX = targetCenterX;
                planItem.LabelTarget = new Point2D(
                    targetCenterX,
                    planItem.LabelTarget.HasValue
                        ? planItem.LabelTarget.Value.Y
                        : plan.Layout.LabelLineY);
                resultItem.Left = actual.X0;
                resultItem.Bottom = actual.Y0;
                resultItem.Right = actual.X1;
                resultItem.Top = actual.Y1;
                resultItem.ShapeCenterX = targetCenterX;
                if (actual.Y0 < minBottom)
                {
                    minBottom = actual.Y0;
                }
                if (actual.X1 > finalRight)
                {
                    finalRight = actual.X1;
                }
            }
            plan.Layout.FinalRight = finalRight;
            return true;
        }

        // V2 Source: src/align_cad_apply_lisp.py:147-228 (ap:rotate-all, batched)
        private static string CreateAllShapeCopies(
            Database database,
            IList<AlignLayoutItem> items,
            string alignLayer,
            List<List<string>> perItemHandles)
        {
            bool committed = false;
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable blockTable =
                        (BlockTable)transaction.GetObject(
                            database.BlockTableId,
                            OpenMode.ForRead);
                    ObjectId modelSpaceId =
                        blockTable[BlockTableRecord.ModelSpace];
                    BlockTableRecord modelSpace =
                        (BlockTableRecord)transaction.GetObject(
                            modelSpaceId,
                            OpenMode.ForWrite);
                    for (int itemIndex = 0;
                        itemIndex < items.Count; itemIndex++)
                    {
                        AlignLayoutItem item = items[itemIndex];
                        if (item.RotationPoint == null ||
                            item.RotationAngle == null)
                        {
                            return "水平对齐第 " +
                                item.Order.ToString(
                                    CultureInfo.InvariantCulture) +
                                " 项缺少旋转数据。";
                        }
                        List<string> copyHandles = new List<string>();
                        double angle = item.RotationAngle.Value;
                        bool needRotate = Math.Abs(angle) > 1.0e-9;
                        Matrix3d rotation = needRotate
                            ? Matrix3d.Rotation(
                                angle,
                                Vector3d.ZAxis,
                                new Point3d(
                                    item.RotationPoint.Value.X,
                                    item.RotationPoint.Value.Y,
                                    0.0))
                            : Matrix3d.Identity;
                        for (int index = 0;
                            index < item.Members.Count; index++)
                        {
                            ScanContour member = item.Members[index];
                            ObjectId id;
                            if (member == null ||
                                !TryResolveHandle(
                                    database,
                                    member.Handle,
                                    out id))
                            {
                                return AddHandleProblem(
                                    "找不到源轮廓对象 " +
                                    (member == null ? "" :
                                        member.Handle) + "。");
                            }
                            Entity source =
                                transaction.GetObject(
                                    id,
                                    OpenMode.ForRead) as Entity;
                            if (source == null)
                            {
                                return AddHandleProblem(
                                    "源对象不是有效图元：" +
                                    member.Handle + "。");
                            }
                            Entity copy =
                                source.GetTransformedCopy(
                                    Matrix3d.Identity);
                            if (copy == null)
                            {
                                return AddHandleProblem(
                                    "无法复制轮廓对象 " +
                                    member.Handle + "。");
                            }
                            modelSpace.AppendEntity(copy);
                            transaction.AddNewlyCreatedDBObject(copy, true);
                            copy.Layer = alignLayer;
                            copy.ColorIndex = 7;
                            FlattenEntityZ(copy);
                            if (needRotate)
                            {
                                copy.TransformBy(rotation);
                            }
                            copy.RecordGraphicsModified(true);
                            copyHandles.Add(SafeHandle(copy));
                        }
                        perItemHandles.Add(copyHandles);
                    }
                    transaction.Commit();
                    committed = true;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Exception(
                        "Task04Align: contour copy failed", ex);
                    return "Contour copy failed: " + ex.Message;
                }
            }
            if (!committed)
            {
                return "Contour copy transaction did not commit.";
            }
            return "";
        }

        // V2 Source: src/align_cad_apply_lisp.py:120-146 (ap:bbox, batched)
        private static string MeasureAllShapeHandles(
            Database database,
            List<List<string>> perItemHandles,
            List<BBox?> perItemBoxes)
        {
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int itemIndex = 0;
                        itemIndex < perItemHandles.Count; itemIndex++)
                    {
                        IList<string> handles = perItemHandles[itemIndex];
                        BBox? box = null;
                        for (int index = 0;
                            index < handles.Count; index++)
                        {
                            ObjectId id;
                            if (!TryResolveHandle(
                                database,
                                handles[index],
                                out id))
                            {
                                return "Unable to resolve handle " +
                                    handles[index] + ".";
                            }
                            Entity entity =
                                transaction.GetObject(
                                    id,
                                    OpenMode.ForRead) as Entity;
                            if (entity == null)
                            {
                                return "Handle is not an entity: " +
                                    handles[index] + ".";
                            }
                            BBox? one = TryReadExtents(
                                entity,
                                "measure handle " + handles[index]);
                            if (one.HasValue)
                            {
                                box = box.HasValue
                                    ? UnionBoxes(box.Value, one.Value)
                                    : one;
                            }
                        }
                        perItemBoxes.Add(box);
                    }
                    transaction.Commit();
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: handle bbox read failed", ex);
                return "Bounding-box read failed: " + ex.Message;
            }
            return "";
        }

        // V2 Source: src/align_cad_apply_lisp.py:104-119 (ap:translate, batched)
        private static string TranslateAllShapeHandles(
            Database database,
            List<List<string>> perItemHandles,
            double[] dxs,
            double[] dys,
            string alignLayer)
        {
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int itemIndex = 0;
                        itemIndex < perItemHandles.Count; itemIndex++)
                    {
                        double dx = dxs[itemIndex];
                        double dy = dys[itemIndex];
                        if (Math.Abs(dx) <= 1.0e-12 &&
                            Math.Abs(dy) <= 1.0e-12)
                        {
                            continue;
                        }
                        Matrix3d move = Matrix3d.Displacement(
                            new Vector3d(dx, dy, 0.0));
                        IList<string> handles = perItemHandles[itemIndex];
                        for (int index = 0;
                            index < handles.Count; index++)
                        {
                            ObjectId id;
                            if (!TryResolveHandle(
                                database,
                                handles[index],
                                out id))
                            {
                                return "Unable to resolve handle " +
                                    handles[index] + ".";
                            }
                            Entity entity =
                                transaction.GetObject(
                                    id,
                                    OpenMode.ForWrite) as Entity;
                            if (entity == null)
                            {
                                return "Handle is not an entity: " +
                                    handles[index] + ".";
                            }
                            entity.TransformBy(move);
                            entity.Layer = alignLayer;
                            entity.RecordGraphicsModified(true);
                        }
                    }
                    transaction.Commit();
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: contour translation failed",
                    ex);
                return "Contour translation failed: " +
                    ex.Message;
            }
            return "";
        }

        // V2 Source: src/align_cad_apply_lisp.py:497-586 (label jobs)
        private static bool ApplyLabels(
            Database database,
            AlignPlan plan,
            DqApplyResult result,
            string alignLayer,
            double minBottom,
            AlignOptions layoutOptions)
        {
            double labelGap = plan.Layout.LabelGap;
            if (labelGap < 0.0)
            {
                labelGap = 180.0;
            }
            double labelLineY = minBottom - labelGap;
            List<DqLabelJob> jobs = new List<DqLabelJob>();
            for (int index = 0;
                index < plan.Layout.Items.Count; index++)
            {
                AlignLayoutItem planItem =
                    plan.Layout.Items[index];
                DqApplyItemResult resultItem =
                    result.Items[index];
                DqLabelJob job = BuildLabelJob(
                    plan,
                    planItem,
                    resultItem,
                    layoutOptions);
                if (job != null)
                {
                    jobs.Add(job);
                }
            }

            if (jobs.Count > 0)
            {
                string createError = CreateLabelEntities(
                    database,
                    plan,
                    jobs,
                    alignLayer,
                    labelLineY,
                    result);
                if (createError.Length > 0)
                {
                    return AddProblem(result, createError);
                }

                List<BBox> boxes = new List<BBox>();
                string measureError =
                    MeasureLabelEntitiesFresh(
                        database, jobs, boxes);
                if (measureError.Length > 0)
                {
                    return AddProblem(
                        result, measureError);
                }

                string moveError = PlaceLabelsOnce(
                    database,
                    jobs,
                    boxes,
                    labelLineY,
                    alignLayer);
                if (moveError.Length > 0)
                {
                    return AddProblem(result, moveError);
                }
                for (int index = 0; index < jobs.Count; index++)
                {
                    jobs[index].ResultItem.LabelX =
                        jobs[index].TargetX;
                    jobs[index].ResultItem.LabelY =
                        labelLineY;
                }
            }

            plan.Layout.LabelLineY = labelLineY;
            result.LabelLineY = labelLineY;
            return true;
        }

        // V2 Source: src/align_cad_apply_lisp.py:497-550 (label job build)
        private static DqLabelJob BuildLabelJob(
            AlignPlan plan,
            AlignLayoutItem planItem,
            DqApplyItemResult resultItem,
            AlignOptions layoutOptions)
        {
            string sourceHandle = "";
            ScanText sourceText = null;
            if (planItem.Group != null &&
                planItem.Group.Text != null &&
                !string.IsNullOrEmpty(
                    planItem.Group.Text.Handle))
            {
                sourceText = planItem.Group.Text;
                sourceHandle = sourceText.Handle
                    .Trim().ToUpperInvariant();
            }
            bool autoLabel = IsAutoLabel(planItem);
            if (sourceHandle.Length == 0 && !autoLabel)
            {
                return null;
            }
            DqLabelJob job = new DqLabelJob();
            job.PlanItem = planItem;
            job.ResultItem = resultItem;
            job.SourceText = sourceText;
            job.AutoLabel = autoLabel;
            job.SourceHandle = sourceHandle;
            job.TargetX = resultItem.ShapeCenterX;
            double height = planItem.LabelTextHeight.HasValue
                ? planItem.LabelTextHeight.Value
                : plan.Layout.LabelTextHeight;
            if (height <= 0.0 && autoLabel)
            {
                height = DQ_DEFAULT_LABEL_HEIGHT;
            }
            job.LabelHeight = height;
            job.AutoColor =
                LayoutAndValidate.NormalizeAutoLabelColor(
                    planItem.AutoLabelColor);
            resultItem.AutoLabel = autoLabel;
            if (autoLabel)
            {
                resultItem.OrigLabelHandle = "";
            }
            return job;
        }

        // V2 Source: src/align_cad_apply_lisp.py:364-496 (copy/create label)
        private static string CreateLabelEntities(
            Database database,
            AlignPlan plan,
            IList<DqLabelJob> jobs,
            string alignLayer,
            double labelLineY,
            DqApplyResult result)
        {
            List<string> handles = new List<string>();
            bool committed = false;
            using (Transaction transaction =
                database.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable blockTable =
                        (BlockTable)transaction.GetObject(
                            database.BlockTableId,
                            OpenMode.ForRead);
                    ObjectId modelSpaceId =
                        blockTable[BlockTableRecord.ModelSpace];
                    BlockTableRecord modelSpace =
                        (BlockTableRecord)transaction.GetObject(
                            modelSpaceId,
                            OpenMode.ForWrite);
                    for (int index = 0;
                        index < jobs.Count; index++)
                    {
                        DqLabelJob job = jobs[index];
                        Entity label;
                        if (job.AutoLabel)
                        {
                            DBText text = new DBText();
                            text.SetDatabaseDefaults(database);
                            text.TextString =
                                job.PlanItem.Label ?? "";
                            text.Height = job.LabelHeight > 0.0
                                ? job.LabelHeight
                                : DQ_DEFAULT_LABEL_HEIGHT;
                            text.Rotation = 0.0;
                            text.Position = new Point3d(
                                job.TargetX,
                                labelLineY,
                                0.0);
                            text.Layer = alignLayer;
                            text.ColorIndex = job.AutoColor;
                            text.AdjustAlignment(database);
                            label = text;
                        }
                        else
                        {
                            ObjectId sourceId;
                            if (!TryResolveHandle(
                                database,
                                job.SourceHandle,
                                out sourceId))
                            {
                                return AddHandleProblem(
                                    "Missing source label " +
                                    job.SourceHandle + ".");
                            }
                            Entity source =
                                transaction.GetObject(
                                    sourceId,
                                    OpenMode.ForRead) as Entity;
                            if (!(source is DBText) &&
                                !(source is MText))
                            {
                                return AddHandleProblem(
                                    "Source label is not TEXT/MTEXT: " +
                                    job.SourceHandle + ".");
                            }
                            label = source.Clone() as Entity;
                            if (label == null)
                            {
                                label = source.GetTransformedCopy(
                                    Matrix3d.Identity);
                            }
                            if (label == null)
                            {
                                return AddHandleProblem(
                                    "Unable to clone label " +
                                    job.SourceHandle + ".");
                            }
                        }
                        modelSpace.AppendEntity(label);
                        transaction.AddNewlyCreatedDBObject(
                            label, true);
                        label.Layer = alignLayer;
                        if (!job.AutoLabel)
                        {
                            NormalizeClonedLabel(
                                label,
                                job,
                                alignLayer,
                                database);
                        }
                        else
                        {
                            FlattenTextZ(label);
                            label.RecordGraphicsModified(true);
                        }
                        job.LabelHandle =
                            SafeHandle(label);
                        handles.Add(job.LabelHandle);
                    }
                    transaction.Commit();
                    committed = true;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Exception(
                        "Task04Align: label copy failed", ex);
                    return "Label copy failed: " + ex.Message;
                }
            }
            if (!committed)
            {
                return "Label copy transaction did not commit.";
            }
            for (int index = 0; index < jobs.Count; index++)
            {
                DqLabelJob job = jobs[index];
                job.ResultItem.LabelHandle =
                    job.LabelHandle;
                result.CreatedHandles.Add(job.LabelHandle);
            }
            return "";
        }

        // V2 Source: src/align_cad_apply_lisp.py:257-360 (ap:fit-label)
        private static void NormalizeClonedLabel(
            Entity label,
            DqLabelJob job,
            string alignLayer,
            Database database)
        {
            FlattenTextZ(label);
            label.Layer = alignLayer;
            ScanText source = job.SourceText;
            if (source != null && source.Color.HasValue)
            {
                int raw = source.Color.Value;
                if (raw == 0)
                {
                    label.ColorIndex = 7;
                }
                else if (raw == 256)
                {
                    label.ColorIndex =
                        source.EffectiveColor.HasValue
                            ? source.EffectiveColor.Value
                            : 7;
                }
            }
            if (job.LabelHeight > 1.0e-9)
            {
                DBText text = label as DBText;
                if (text != null)
                {
                    text.Height = job.LabelHeight;
                }
                else
                {
                    MText mtext = label as MText;
                    if (mtext != null)
                    {
                        mtext.TextHeight = job.LabelHeight;
                    }
                }
            }
            DBText dbText = label as DBText;
            if (dbText != null)
            {
                dbText.Rotation = 0.0;
                dbText.AdjustAlignment(database);
            }
            MText multi = label as MText;
            if (multi != null)
            {
                multi.Width = 0.0;
                multi.Attachment = (AttachmentPoint)1;
                multi.Rotation = 0.0;
            }
            label.RecordGraphicsModified(true);
        }

        // V2 Source: src/align_cad_apply_lisp.py:257-360 (fresh bbox)
        private static string MeasureLabelEntitiesFresh(
            Database database,
            IList<DqLabelJob> jobs,
            IList<BBox> boxes)
        {
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int index = 0;
                        index < jobs.Count; index++)
                    {
                        DqLabelJob job = jobs[index];
                        ObjectId id;
                        if (!TryResolveHandle(
                            database,
                            job.LabelHandle,
                            out id))
                        {
                            return "Unable to resolve new label " +
                                job.LabelHandle + ".";
                        }
                        Entity entity =
                            transaction.GetObject(
                                id,
                                OpenMode.ForRead) as Entity;
                        if (entity == null)
                        {
                            return "New label is not an entity: " +
                                job.LabelHandle + ".";
                        }
                        BBox? box = MeasureLabelVisualBox(
                            entity, job);
                        if (!box.HasValue)
                        {
                            return "No bounding box for label " +
                                job.LabelHandle + ".";
                        }
                        boxes.Add(box.Value);
                    }
                    transaction.Commit();
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: fresh label measure failed", ex);
                return "Label measurement failed: " +
                    ex.Message;
            }
            return "";
        }

        // V2 Source: src/core/align/labels_and_probe.py:469-568
        // + align_cad_apply_lisp.py:283-360
        private static BBox? MeasureLabelVisualBox(
            Entity entity,
            DqLabelJob job)
        {
            BBox? extents = TryReadExtents(
                entity,
                "label " + job.LabelHandle);
            MText mtext = entity as MText;
            if (mtext == null || !extents.HasValue)
            {
                return extents;
            }
            ScanText row = BuildMTextRow(
                mtext,
                job.LabelHandle,
                job.PlanItem != null
                    ? job.PlanItem.Label : "",
                extents.Value);
            BBox? visual =
                LabelsAndProbe._text_visual_bbox(row);
            return visual.HasValue ? visual : extents;
        }

        // V2 Source: src/core/align/labels_and_probe.py:571-690
        private static ScanText BuildMTextRow(
            MText mtext,
            string handle,
            string label,
            BBox extents)
        {
            ScanText row = new ScanText();
            row.Handle = handle;
            row.EType = "AcDbMText";
            row.Layer = mtext.Layer ?? "";
            try
            {
                row.Color = mtext.ColorIndex;
                row.Raw = mtext.Contents ?? "";
                row.Label = string.IsNullOrEmpty(label)
                    ? LabelsAndProbe.ExtractLabel(row.Raw)
                    : label;
                Point3d location = mtext.Location;
                row.Insert = new Point2D(
                    location.X, location.Y);
                row.RawInsert = row.Insert;
                Vector3d direction = mtext.Direction;
                row.DirVec = new Point2D(
                    direction.X, direction.Y);
                row.Rotation = mtext.Rotation;
                row.Height = mtext.TextHeight;
                row.Width = mtext.Width;
                row.ActualWidth = mtext.ActualWidth;
                row.ActualHeight = mtext.ActualHeight;
                row.Attachment = (int)mtext.Attachment;
                row.LL = new Point2D(
                    extents.X0, extents.Y0);
                row.UR = new Point2D(
                    extents.X1, extents.Y1);
                row.RawLL = row.LL;
                row.RawUR = row.UR;
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Task04Align: unable to inspect MText " +
                    handle + ": " + ex.Message);
                return row;
            }
            return row;
        }

        // V2 Source: src/align_cad_apply_lisp.py:283-360 (single move)
        private static string PlaceLabelsOnce(
            Database database,
            IList<DqLabelJob> jobs,
            IList<BBox> boxes,
            double labelLineY,
            string alignLayer)
        {
            try
            {
                using (Transaction transaction =
                    database.TransactionManager.StartTransaction())
                {
                    for (int index = 0;
                        index < jobs.Count; index++)
                    {
                        DqLabelJob job = jobs[index];
                        BBox box = boxes[index];
                        double dx = job.TargetX -
                            (box.X0 + box.X1) * 0.5;
                        double dy = labelLineY - box.Y1;
                        if (Math.Abs(dx) <= 1.0e-12 &&
                            Math.Abs(dy) <= 1.0e-12)
                        {
                            continue;
                        }
                        ObjectId id;
                        if (!TryResolveHandle(
                            database,
                            job.LabelHandle,
                            out id))
                        {
                            return "Unable to resolve label " +
                                job.LabelHandle + ".";
                        }
                        Entity entity =
                            transaction.GetObject(
                                id,
                                OpenMode.ForWrite) as Entity;
                        if (entity == null)
                        {
                            return "Label is not an entity: " +
                                job.LabelHandle + ".";
                        }
                        entity.TransformBy(
                            Matrix3d.Displacement(
                                new Vector3d(dx, dy, 0.0)));
                        DBText movedDbText = entity as DBText;
                        if (movedDbText != null)
                        {
                            movedDbText.AdjustAlignment(database);
                        }
                        entity.Layer = alignLayer;
                        entity.RecordGraphicsModified(true);
                    }
                    transaction.Commit();
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Exception(
                    "Task04Align: label placement failed", ex);
                return "Label placement failed: " +
                    ex.Message;
            }
            return "";
        }
    }
}
