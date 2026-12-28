using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Core.Layout;

namespace PureCS.Tasks
{
    public static partial class Task05Layout
    {
        private sealed class PbOutlineEntry
        {
            public string Label;
            public BandMap Bands;
            public BBox Box;
            public List<List<Point2D>> Loops;

            // V2 Source: src/autocut_layout_align_verify.py:232-235
            public PbOutlineEntry(string label, BBox box, List<List<Point2D>> loops)
            {
                Label = label ?? "";
                Box = box;
                Loops = loops ?? new List<List<Point2D>>();
            }
        }

        private sealed class PbLabelBoxEntry
        {
            public string Label;
            public BBox Box;

            // V2 Source: src/autocut_layout_align_verify.py:385-387
            public PbLabelBoxEntry(string label, BBox box)
            {
                Label = label ?? "";
                Box = box;
            }
        }

        private sealed class PbProblemDiag
        {
            public string Kind;
            public List<string> OffendingLabels;
            public List<int> OffendingBoards;

            // V2 Source: src/autocut_layout_align_verify.py:628-678
            public PbProblemDiag()
            {
                Kind = "ok";
                OffendingLabels = new List<string>();
                OffendingBoards = new List<int>();
            }
        }

        private static readonly Regex BoardNumRegex =
            new Regex(@"板\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex BoardPairRegex =
            new Regex(@"板\s*\d+：([^\s与]+)\s*与\s*([^\s的]+)", RegexOptions.Compiled);
        private static readonly Regex BoardLabelPairRegex =
            new Regex(@"板\s*\d+：([^\s的]+)\s*的(?:编号|图例)与\s*([^\s的]+)\s*的(?:编号|图例)",
                RegexOptions.Compiled);
        private static readonly Regex SingleLabelRegex =
            new Regex(@"^([^\s的]+)\s*的(?:轮廓)?编号", RegexOptions.Compiled);

        // V2 Source: src/autocut_layout_align_verify.py:83-577 (_verify_layout)
        private static PbVerifyResult VerifyLayout(
            ScanData sourceScan,
            ScanData verifyScan,
            LayoutResult layout,
            PbExecRecord execution,
            string prepLayer)
        {
            PbVerifyResult result = new PbVerifyResult();
            if (sourceScan == null || verifyScan == null ||
                layout == null || execution == null)
            {
                result.Problems.Add("Verification input is incomplete.");
                return result;
            }

            string expectedLayoutLayer = Defaults.NormalizeLayerName(
                layout.LayoutLayer, Defaults.LAYOUT_DEFAULT_LAYER);
            string expectedFrameLayer = Defaults.NormalizeLayerName(
                layout.FrameLayer, Defaults.FRAME_DEFAULT_LAYER);
            double pieceGap = layout.Params != null
                ? layout.Params.PieceGap : layout.PieceGap;
            string prepUpper = (prepLayer ?? "").Trim().ToUpperInvariant();

            Dictionary<string, ScanContour> sourceContours =
                BuildContourMap(sourceScan.Contours);
            Dictionary<string, ScanText> sourceTexts =
                BuildTextMap(sourceScan.Texts);
            Dictionary<string, ScanContour> contours =
                BuildContourMap(verifyScan.Contours);
            Dictionary<string, ScanText> texts =
                BuildTextMap(verifyScan.Texts);

            List<BoardItem> items = layout.Items ?? new List<BoardItem>();
            Dictionary<int, BoardState> boards = new Dictionary<int, BoardState>();
            if (layout.Boards != null)
            {
                for (int i = 0; i < layout.Boards.Count; i++)
                {
                    boards[layout.Boards[i].Index] = layout.Boards[i];
                }
            }

            if (!execution.Ok)
            {
                result.Problems.Add("CAD 没有返回完整完成标记（#OK）");
            }
            if (execution.Count != items.Count)
            {
                result.Problems.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "CAD 完成数量 {0} 与计划 {1} 不一致",
                    execution.Count, items.Count));
            }
            for (int i = 0; i < execution.Errors.Count; i++)
            {
                result.Problems.Add("CAD 执行错误：" + execution.Errors[i]);
            }
            for (int i = 0; i < execution.Missing.Count; i++)
            {
                result.Problems.Add("CAD 缺对象：" + execution.Missing[i]);
            }

            Dictionary<int, List<PbExecShape>> shapesByOrder =
                new Dictionary<int, List<PbExecShape>>();
            for (int i = 0; i < execution.Shapes.Count; i++)
            {
                PbExecShape s = execution.Shapes[i];
                List<PbExecShape> bucket;
                if (!shapesByOrder.TryGetValue(s.Order, out bucket))
                {
                    bucket = new List<PbExecShape>();
                    shapesByOrder[s.Order] = bucket;
                }
                bucket.Add(s);
            }
            Dictionary<int, List<PbExecLabel>> labelsByOrder =
                new Dictionary<int, List<PbExecLabel>>();
            for (int i = 0; i < execution.Labels.Count; i++)
            {
                PbExecLabel l = execution.Labels[i];
                List<PbExecLabel> bucket;
                if (!labelsByOrder.TryGetValue(l.Order, out bucket))
                {
                    bucket = new List<PbExecLabel>();
                    labelsByOrder[l.Order] = bucket;
                }
                bucket.Add(l);
            }

            Dictionary<int, List<PbOutlineEntry>> outlinesByBoard =
                new Dictionary<int, List<PbOutlineEntry>>();
            Dictionary<int, List<PbLabelBoxEntry>> labelsByBoard =
                new Dictionary<int, List<PbLabelBoxEntry>>();
            Dictionary<string, List<Point2D>> srcPtsCache =
                new Dictionary<string, List<Point2D>>(StringComparer.OrdinalIgnoreCase);

            for (int ii = 0; ii < items.Count; ii++)
            {
                BoardItem item = items[ii];
                int order = item.Order.HasValue ? item.Order.Value : (ii + 1);
                int plate = item.Plate.HasValue ? item.Plate.Value : -1;
                BoardState board;
                if (!boards.TryGetValue(plate, out board))
                {
                    result.Problems.Add(
                        "切件 " + (item.Label ?? "") + " 没有对应板号");
                    continue;
                }
                BBox inner = board.InnerBox;

                List<PbExecShape> shapeRows;
                if (!shapesByOrder.TryGetValue(order, out shapeRows))
                {
                    shapeRows = new List<PbExecShape>();
                }
                List<ScanContour> members = item.Members ?? new List<ScanContour>();
                if (shapeRows.Count != members.Count)
                {
                    result.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} 的轮廓副本数量 {1}，计划 {2}",
                        item.Label ?? "", shapeRows.Count, members.Count));
                }

                Dictionary<string, PbExecShape> bySource =
                    new Dictionary<string, PbExecShape>(StringComparer.OrdinalIgnoreCase);
                for (int k = 0; k < shapeRows.Count; k++)
                {
                    bySource[NormalizeHandle(shapeRows[k].SourceHandle)] = shapeRows[k];
                }

                List<BBox> boxes = new List<BBox>();
                List<List<Point2D>> memberLoops = new List<List<Point2D>>();
                List<string> memberCenterHandles = new List<string>();
                List<Point2D> memberCenters = new List<Point2D>();

                for (int m = 0; m < members.Count; m++)
                {
                    string srcH = NormalizeHandle(members[m].Handle);
                    PbExecShape row;
                    if (!bySource.TryGetValue(srcH, out row))
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的原轮廓 " + srcH + " 没有对应副本");
                        continue;
                    }
                    string copyH = NormalizeHandle(row.CopyHandle);
                    ScanContour copyRow;
                    if (!contours.TryGetValue(copyH, out copyRow))
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的副本 " + copyH + " 在复核扫描中不存在");
                        continue;
                    }
                    result.CheckedShapes++;
                    if (!LayerEquals(copyRow.Layer, expectedLayoutLayer))
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的副本 " + copyH +
                            " 不在“" + expectedLayoutLayer + "”图层");
                    }
                    if (LabelsAndProbe.EffectiveColor(copyRow) != 7)
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的副本 " + copyH + " 不是白色");
                    }
                    if (!copyRow.Closed)
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的副本 " + copyH + " 不是闭合轮廓");
                    }
                    BBox? copyBoxOpt = LabelsAndProbe.BBoxOf(copyRow);
                    if (!copyBoxOpt.HasValue)
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的副本 " + copyH + " 没有包围盒");
                        continue;
                    }
                    BBox copyBox = copyBoxOpt.Value;
                    boxes.Add(copyBox);
                    memberCenterHandles.Add(srcH);
                    memberCenters.Add(LabelsAndProbe.BBoxCenter(copyBox));

                    if (!BoxInside(copyBox, inner, 0.5))
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} 的副本 {1} 超出板 {2} 内区",
                            item.Label ?? "", copyH, board.Index));
                    }

                    double execDev = Math.Max(
                        Math.Max(
                            Math.Abs(row.Box.X0 - copyBox.X0),
                            Math.Abs(row.Box.Y0 - copyBox.Y0)),
                        Math.Max(
                            Math.Abs(row.Box.X1 - copyBox.X1),
                            Math.Abs(row.Box.Y1 - copyBox.Y1)));
                    if (execDev > 0.6)
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} 的副本 {1} 位置回读偏差 {2:0.###} mm",
                            item.Label ?? "", copyH, execDev));
                    }

                    ScanContour srcRow;
                    if (!sourceContours.TryGetValue(srcH, out srcRow))
                    {
                        result.Problems.Add(
                            "原轮廓 " + srcH + " 在复核扫描中不存在");
                        continue;
                    }
                    List<Point2D> srcPts;
                    if (!srcPtsCache.TryGetValue(srcH, out srcPts))
                    {
                        srcPts = SpatialAndGeometry.RawMemberPoints(
                            srcRow, sourceScan.VerticesMap);
                        srcPtsCache[srcH] = srcPts;
                    }
                    List<Point2D> copyPts = SpatialAndGeometry.RawMemberPoints(
                        copyRow, verifyScan.VerticesMap);
                    List<List<Point2D>> expanded = SpatialAndGeometry.MemberPointSets(
                        new ScanContour[] { copyRow }, verifyScan.VerticesMap);
                    if (expanded != null)
                    {
                        for (int ei = 0; ei < expanded.Count; ei++)
                        {
                            if (expanded[ei] != null && expanded[ei].Count >= 2)
                            {
                                memberLoops.Add(expanded[ei]);
                            }
                        }
                    }
                    GeometryDeviationResult dev = DeviationAndRotation.GeometryDeviation(
                        srcRow, copyRow, srcPts, copyPts);
                    if (dev != null && dev.Deformed)
                    {
                        result.DeformedHandles.Add(copyH);
                        PbDeformedDetail dd = new PbDeformedDetail();
                        dd.Label = item.Label ?? "?";
                        dd.SourceHandle = srcH;
                        dd.CopyHandle = copyH;
                        dd.Detail = string.IsNullOrEmpty(dev.Detail) ? "几何变化" : dev.Detail;
                        result.DeformedDetails.Add(dd);
                    }
                }

                if (boxes.Count > 0)
                {
                    BBox actualUnion = UnionBoxList(boxes);
                    List<PbOutlineEntry> bOutlines;
                    if (!outlinesByBoard.TryGetValue(plate, out bOutlines))
                    {
                        bOutlines = new List<PbOutlineEntry>();
                        outlinesByBoard[plate] = bOutlines;
                    }
                    bOutlines.Add(new PbOutlineEntry(item.Label, actualUnion, memberLoops));

                    BBox target = item.ShapeTarget;
                    Point2D tc = LabelsAndProbe.BBoxCenter(target);
                    Point2D ac = LabelsAndProbe.BBoxCenter(actualUnion);
                    double centerDev = Math.Max(Math.Abs(tc.X - ac.X), Math.Abs(tc.Y - ac.Y));
                    if (centerDev > 0.6)
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} 的副本中心偏离计划 {1:0.###} mm",
                            item.Label ?? "", centerDev));
                    }
                    double span = Math.Max(
                        Math.Max(actualUnion.X1 - actualUnion.X0, actualUnion.Y1 - actualUnion.Y0),
                        1.0);
                    double sizeTol = Math.Max(0.9, span * 0.002);
                    double sizeDev = Math.Max(
                        Math.Abs((target.X1 - target.X0) - (actualUnion.X1 - actualUnion.X0)),
                        Math.Abs((target.Y1 - target.Y0) - (actualUnion.Y1 - actualUnion.Y0)));
                    if (sizeDev > sizeTol)
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} 的副本外框尺寸偏差 {1:0.###} mm",
                            item.Label ?? "", sizeDev));
                    }
                    if (memberCenters.Count > 1)
                    {
                        Point2D rotPt = item.RotationPoint;
                        double rotAng = item.RotationAngle;
                        BBox? rotUnion = DeviationAndRotation.RotatedBBox(
                            members, sourceScan.VerticesMap, rotPt, rotAng);
                        Point2D rotCenter = rotUnion.HasValue
                            ? LabelsAndProbe.BBoxCenter(rotUnion.Value)
                            : item.RotatedCenter;
                        for (int mc = 0; mc < memberCenters.Count; mc++)
                        {
                            ScanContour mRow;
                            if (!sourceContours.TryGetValue(memberCenterHandles[mc], out mRow))
                            {
                                continue;
                            }
                            BBox? expBox = DeviationAndRotation.RotatedBBox(
                                new ScanContour[] { mRow },
                                sourceScan.VerticesMap, rotPt, rotAng);
                            if (!expBox.HasValue)
                            {
                                continue;
                            }
                            Point2D expMc = LabelsAndProbe.BBoxCenter(expBox.Value);
                            double offset = Math.Max(
                                Math.Abs((expMc.X - rotCenter.X) - (memberCenters[mc].X - ac.X)),
                                Math.Abs((expMc.Y - rotCenter.Y) - (memberCenters[mc].Y - ac.Y)));
                            if (offset > sizeTol)
                            {
                                result.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "{0} 的轮廓 {1} 相对位置偏移 {2:0.###} mm",
                                    item.Label ?? "", memberCenterHandles[mc], offset));
                            }
                        }
                    }
                }

                // Label check
                List<PbExecLabel> lRows;
                if (!labelsByOrder.TryGetValue(order, out lRows))
                {
                    lRows = new List<PbExecLabel>();
                }
                if (lRows.Count != 1)
                {
                    result.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} 的编号副本数量 {1}，计划 1",
                        item.Label ?? "", lRows.Count));
                    continue;
                }
                PbExecLabel lRow = lRows[0];
                string copyLH = NormalizeHandle(lRow.CopyHandle);
                if (lRow.SourceHandle == "OUTLINE")
                {
                    ScanContour outlineEnt;
                    if (!contours.TryGetValue(copyLH, out outlineEnt))
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的轮廓编号 " + copyLH +
                            " 在复核扫描中不存在");
                        continue;
                    }
                    result.CheckedLabels++;
                    if (!LayerEquals(outlineEnt.Layer, expectedLayoutLayer))
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的轮廓编号不在“" +
                            expectedLayoutLayer + "”图层");
                    }
                    if (LabelsAndProbe.EffectiveColor(outlineEnt) != 7)
                    {
                        result.Problems.Add(
                            (item.Label ?? "") + " 的轮廓编号不是白色");
                    }
                    continue;
                }

                ScanText lbl;
                if (!texts.TryGetValue(copyLH, out lbl))
                {
                    result.Problems.Add(
                        (item.Label ?? "") + " 的编号副本 " + copyLH +
                        " 在复核扫描中不存在");
                    continue;
                }
                result.CheckedLabels++;
                if (!LayerEquals(lbl.Layer, expectedLayoutLayer))
                {
                    result.Problems.Add(
                        (item.Label ?? "") + " 的编号副本不在“" +
                        expectedLayoutLayer + "”图层");
                }
                if (LabelsAndProbe.EffectiveColor(lbl) != 7)
                {
                    result.Problems.Add(
                        (item.Label ?? "") + " 的编号副本不是白色");
                }
                double targetH = item.LabelTextHeight.HasValue && item.LabelTextHeight.Value > 0.0
                    ? item.LabelTextHeight.Value
                    : (layout.LabelTextHeight.HasValue ? layout.LabelTextHeight.Value : 0.0);
                double actualH = lbl.Height.HasValue ? lbl.Height.Value : 0.0;
                if (targetH > 0.0 && Math.Abs(actualH - targetH) > Math.Max(0.01, targetH * 0.001))
                {
                    result.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} 的编号字高 {1:0.###}，计划统一为 {2:0.###} mm",
                        item.Label ?? "", actualH, targetH));
                }
                ScanText srcLbl;
                if (sourceTexts.TryGetValue(NormalizeHandle(lRow.SourceHandle), out srcLbl) &&
                    !string.Equals(lbl.Label, srcLbl.Label, StringComparison.Ordinal))
                {
                    result.Problems.Add(
                        (item.Label ?? "") + " 的编号文字发生变化：" +
                        (srcLbl.Label ?? "") + " -> " + (lbl.Label ?? ""));
                }
                BBox? lblBoxOpt = VisibleLabelBox(lbl, targetH);
                if (!lblBoxOpt.HasValue)
                {
                    result.Problems.Add(
                        (item.Label ?? "") + " 的编号副本没有包围盒");
                    continue;
                }
                BBox lblBox = lblBoxOpt.Value;
                Point2D lCenter = LabelsAndProbe.BBoxCenter(lblBox);
                if (lCenter.X < item.ShapeTarget.X0 - 0.6 ||
                    lCenter.X > item.ShapeTarget.X1 + 0.6 ||
                    lCenter.Y < item.ShapeTarget.Y0 - 0.6 ||
                    lCenter.Y > item.ShapeTarget.Y1 + 0.6)
                {
                    result.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} 的编号中心没有落在板 {1} 对应图形内部",
                        item.Label ?? "", board.Index));
                }
                if (item.LabelTarget.HasValue)
                {
                    double tOff = Math.Max(
                        Math.Abs(lCenter.X - item.LabelTarget.Value.X),
                        Math.Abs(lblBox.Y1 - item.LabelTarget.Value.Y));
                    if (tOff > 1.2)
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} 的编号偏离图形内部目标位置 {1:0.###} mm",
                            item.Label ?? "", tOff));
                    }
                }
                List<PbLabelBoxEntry> bLabels;
                if (!labelsByBoard.TryGetValue(plate, out bLabels))
                {
                    bLabels = new List<PbLabelBoxEntry>();
                    labelsByBoard[plate] = bLabels;
                }
                bLabels.Add(new PbLabelBoxEntry(item.Label, lblBox));
            }

            // Pairwise contour clearance check via Core.Layout.GapBandsAndVerify.
            GapCheckThresholds thr = GapBandsAndVerify.gap_check_thresholds(
                pieceGap, "cad_verify");
            foreach (KeyValuePair<int, List<PbOutlineEntry>> kv in outlinesByBoard)
            {
                int boardNum = kv.Key;
                List<PbOutlineEntry> rows = kv.Value;
                rows.Sort(delegate(PbOutlineEntry a, PbOutlineEntry b)
                {
                    return a.Box.X0.CompareTo(b.Box.X0);
                });
                for (int i = 0; i < rows.Count; i++)
                {
                    PbOutlineEntry first = rows[i];
                    for (int j = i + 1; j < rows.Count; j++)
                    {
                        PbOutlineEntry second = rows[j];
                        if (thr.ZeroGapMode)
                        {
                            if (second.Box.X0 >= first.Box.X1)
                            {
                                break;
                            }
                            if (!OptionsAndPieces._boxes_overlap(first.Box, second.Box))
                            {
                                continue;
                            }
                            EnsureOutlineBands(first);
                            EnsureOutlineBands(second);
                            if (GapBandsAndVerify._bands_interior_overlap(
                                first.Bands, second.Bands, thr.OverlapTol))
                            {
                                result.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "板 {0}：{1} 与 {2} 的图形重叠",
                                    boardNum, first.Label, second.Label));
                            }
                            continue;
                        }
                        if (second.Box.X0 - first.Box.X1 >= thr.Threshold)
                        {
                            break;
                        }
                        Size2D gapAxes = OptionsAndPieces._axis_gap(first.Box, second.Box);
                        if (gapAxes.Width >= thr.Threshold || gapAxes.Height >= thr.Threshold)
                        {
                            continue;
                        }
                        EnsureOutlineBands(first);
                        EnsureOutlineBands(second);
                        double? gap = GapBandsAndVerify._global_bands_min_gap(
                            first.Bands, second.Bands,
                            OptionsAndPieces.PROFILE_STEP,
                            pieceGap,
                            thr.Threshold);
                        if (gap.HasValue)
                        {
                            if (gap.Value < thr.Threshold)
                            {
                                result.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "板 {0}：{1} 与 {2} 的真实轮廓间距 {3:0.###} mm",
                                    boardNum, first.Label, second.Label, gap.Value));
                            }
                            continue;
                        }
                        if (OptionsAndPieces._boxes_overlap(first.Box, second.Box))
                        {
                            result.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "板 {0}：{1} 与 {2} 的图形重叠",
                                boardNum, first.Label, second.Label));
                        }
                    }
                }
            }

            // Pairwise label overlap check.
            foreach (KeyValuePair<int, List<PbLabelBoxEntry>> kv in labelsByBoard)
            {
                int boardNum = kv.Key;
                List<PbLabelBoxEntry> rows = kv.Value;
                rows.Sort(delegate(PbLabelBoxEntry a, PbLabelBoxEntry b)
                {
                    return a.Box.X0.CompareTo(b.Box.X0);
                });
                for (int i = 0; i < rows.Count; i++)
                {
                    for (int j = i + 1; j < rows.Count; j++)
                    {
                        if (rows[j].Box.X0 >= rows[i].Box.X1 - OptionsAndPieces.EPS)
                        {
                            break;
                        }
                        if (OptionsAndPieces._boxes_overlap(rows[i].Box, rows[j].Box))
                        {
                            result.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "板 {0}：{1} 的编号与 {2} 的编号重叠",
                                boardNum, rows[i].Label, rows[j].Label));
                        }
                    }
                }
            }

            // Board frame & board label check.
            Dictionary<int, PbExecBoard> execBoards = new Dictionary<int, PbExecBoard>();
            for (int i = 0; i < execution.Boards.Count; i++)
            {
                execBoards[execution.Boards[i].Board] = execution.Boards[i];
            }
            if (layout.Boards != null)
            {
                for (int i = 0; i < layout.Boards.Count; i++)
                {
                    BoardState b = layout.Boards[i];
                    PbExecBoard eb;
                    if (!execBoards.TryGetValue(b.Index, out eb))
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "板 {0} 没有生成板框", b.Index));
                        continue;
                    }
                    ScanContour frameRow;
                    if (!contours.TryGetValue(NormalizeHandle(eb.FrameHandle), out frameRow))
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "板 {0} 的板框对象不存在", b.Index));
                    }
                    else
                    {
                        if (!LayerEquals(frameRow.Layer, expectedFrameLayer))
                        {
                            result.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "板 {0} 的板框不在“{1}”图层", b.Index, expectedFrameLayer));
                        }
                        if (!frameRow.Closed)
                        {
                            result.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "板 {0} 的板框没有闭合", b.Index));
                        }
                        BBox? fboxOpt = LabelsAndProbe.BBoxOf(frameRow);
                        if (!fboxOpt.HasValue)
                        {
                            result.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "板 {0} 的板框没有包围盒", b.Index));
                        }
                        else
                        {
                            BBox fb = fboxOpt.Value;
                            double diff = Math.Max(
                                Math.Max(
                                    Math.Abs(fb.X0 - b.Box.X0),
                                    Math.Abs(fb.Y0 - b.Box.Y0)),
                                Math.Max(
                                    Math.Abs(fb.X1 - b.Box.X1),
                                    Math.Abs(fb.Y1 - b.Box.Y1)));
                            if (diff > 0.6)
                            {
                                result.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "板 {0} 的板框尺寸偏差 {1:0.###} mm", b.Index, diff));
                            }
                        }
                    }

                    string blH = NormalizeHandle(eb.LabelHandle);
                    if (blH.Length == 0)
                    {
                        result.Problems.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "板 {0} 没有生成“板{0}”文字", b.Index));
                    }
                    else
                    {
                        ScanText blText;
                        ScanContour blPoly;
                        if (texts.TryGetValue(blH, out blText))
                        {
                            if (!LayerEquals(blText.Layer, expectedFrameLayer))
                            {
                                result.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "板 {0} 的板号不在“{1}”图层",
                                    b.Index, expectedFrameLayer));
                            }
                        }
                        else if (contours.TryGetValue(blH, out blPoly))
                        {
                            if (!LayerEquals(blPoly.Layer, expectedFrameLayer))
                            {
                                result.Problems.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "板 {0} 的板号不在“{1}”图层",
                                    b.Index, expectedFrameLayer));
                            }
                        }
                        else
                        {
                            result.Problems.Add(string.Format(
                                CultureInfo.InvariantCulture,
                                "板 {0} 的板号不存在", b.Index));
                        }
                    }
                }
            }

            // Source preservation check.
            Dictionary<string, bool> checkedSrc =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int ii = 0; ii < items.Count; ii++)
            {
                BoardItem item = items[ii];
                if (item.Members == null)
                {
                    continue;
                }
                for (int m = 0; m < item.Members.Count; m++)
                {
                    string h = NormalizeHandle(item.Members[m].Handle);
                    if (h.Length == 0 || checkedSrc.ContainsKey(h))
                    {
                        continue;
                    }
                    checkedSrc[h] = true;
                    ScanContour srcRow;
                    if (!sourceContours.TryGetValue(h, out srcRow))
                    {
                        continue;
                    }
                    if (prepUpper.Length > 0 && LayerEquals(srcRow.Layer, prepUpper))
                    {
                        continue;
                    }
                    ScanContour verRow;
                    if (!contours.TryGetValue(h, out verRow))
                    {
                        result.Problems.Add("原轮廓 " + h + " 没有被保留");
                        continue;
                    }
                    List<Point2D> srcPts;
                    if (!srcPtsCache.TryGetValue(h, out srcPts))
                    {
                        srcPts = SpatialAndGeometry.RawMemberPoints(
                            srcRow, sourceScan.VerticesMap);
                        srcPtsCache[h] = srcPts;
                    }
                    List<Point2D> verPts = SpatialAndGeometry.RawMemberPoints(
                        verRow, verifyScan.VerticesMap);
                    GeometryDeviationResult dev = DeviationAndRotation.GeometryDeviation(
                        srcRow, verRow, srcPts, verPts);
                    if (dev != null && dev.Deformed)
                    {
                        result.Problems.Add(
                            "原轮廓 " + h + " 被修改：" +
                            (string.IsNullOrEmpty(dev.Detail) ? "几何变化" : dev.Detail));
                    }
                    if (!string.Equals(srcRow.Layer, verRow.Layer, StringComparison.Ordinal))
                    {
                        result.Problems.Add("原轮廓 " + h + " 的图层被修改");
                    }
                }
            }

            return result;
        }

        // V2 Source: src/autocut_layout_align_verify.py:580-625 (_collect_verify_handles)
        private static List<string> CollectVerifyHandles(
            LayoutResult layout,
            PbExecRecord execution,
            string prepLayer)
        {
            List<string> handles = new List<string>();
            Dictionary<string, bool> seen =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            string prepUpper = (prepLayer ?? "").Trim().ToUpperInvariant();
            Dictionary<string, bool> prepSrc =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            if (prepUpper.Length > 0 && layout != null && layout.Items != null)
            {
                for (int i = 0; i < layout.Items.Count; i++)
                {
                    BoardItem it = layout.Items[i];
                    if (it.Members != null)
                    {
                        for (int m = 0; m < it.Members.Count; m++)
                        {
                            if (LayerEquals(it.Members[m].Layer, prepUpper))
                            {
                                prepSrc[NormalizeHandle(it.Members[m].Handle)] = true;
                            }
                        }
                    }
                }
            }

            if (layout != null && layout.Items != null)
            {
                for (int i = 0; i < layout.Items.Count; i++)
                {
                    BoardItem it = layout.Items[i];
                    if (it.Members != null)
                    {
                        for (int m = 0; m < it.Members.Count; m++)
                        {
                            AddVerifyHandle(handles, seen, prepSrc, it.Members[m].Handle, true);
                        }
                    }
                    if (it.Group != null && it.Group.Text != null)
                    {
                        AddVerifyHandle(handles, seen, prepSrc, it.Group.Text.Handle, true);
                    }
                }
            }
            if (execution != null)
            {
                for (int i = 0; i < execution.Shapes.Count; i++)
                {
                    AddVerifyHandle(handles, seen, prepSrc, execution.Shapes[i].SourceHandle, true);
                    AddVerifyHandle(handles, seen, prepSrc, execution.Shapes[i].CopyHandle, false);
                }
                for (int i = 0; i < execution.Labels.Count; i++)
                {
                    AddVerifyHandle(handles, seen, prepSrc, execution.Labels[i].SourceHandle, true);
                    AddVerifyHandle(handles, seen, prepSrc, execution.Labels[i].CopyHandle, false);
                }
                for (int i = 0; i < execution.Boards.Count; i++)
                {
                    AddVerifyHandle(handles, seen, prepSrc, execution.Boards[i].FrameHandle, false);
                    AddVerifyHandle(handles, seen, prepSrc, execution.Boards[i].LabelHandle, false);
                }
            }
            return handles;
        }

        // V2 Source: src/autocut_layout_align_verify.py:628-678 (_classify_verify_problems)
        private static PbProblemDiag ClassifyVerifyProblems(IList<string> problems)
        {
            PbProblemDiag diag = new PbProblemDiag();
            bool hasLabel = false;
            bool hasSpacing = false;
            bool hasFatal = false;
            Dictionary<string, bool> seenLabels =
                new Dictionary<string, bool>(StringComparer.Ordinal);
            Dictionary<int, bool> seenBoards = new Dictionary<int, bool>();

            string[] fatalLabelKw = new string[]
            {
                "没有被保留", "不存在", "数量", "发生变化", "被修改",
                "不在", "不是白色", "仍有旋转"
            };
            string[] spacingKw = new string[]
            {
                "真实轮廓间距", "图形重叠", "超出板", "排版槽超出"
            };

            if (problems != null)
            {
                for (int i = 0; i < problems.Count; i++)
                {
                    string txt = problems[i] ?? "";
                    Match mb = BoardNumRegex.Match(txt);
                    if (mb.Success)
                    {
                        int bnum;
                        if (int.TryParse(mb.Groups[1].Value, out bnum) &&
                            !seenBoards.ContainsKey(bnum))
                        {
                            seenBoards[bnum] = true;
                            diag.OffendingBoards.Add(bnum);
                        }
                    }
                    Match mlp = BoardLabelPairRegex.Match(txt);
                    if (mlp.Success)
                    {
                        AddUniqueString(diag.OffendingLabels, seenLabels, mlp.Groups[1].Value);
                        AddUniqueString(diag.OffendingLabels, seenLabels, mlp.Groups[2].Value);
                    }
                    else
                    {
                        Match mp = BoardPairRegex.Match(txt);
                        if (mp.Success)
                        {
                            AddUniqueString(diag.OffendingLabels, seenLabels, mp.Groups[1].Value);
                            AddUniqueString(diag.OffendingLabels, seenLabels, mp.Groups[2].Value);
                        }
                        else
                        {
                            Match ms = SingleLabelRegex.Match(txt);
                            if (ms.Success)
                            {
                                AddUniqueString(diag.OffendingLabels, seenLabels, ms.Groups[1].Value);
                            }
                        }
                    }

                    bool isFatalKw = ContainsAny(txt, fatalLabelKw);
                    bool isLabelKw = txt.IndexOf("编号", StringComparison.Ordinal) >= 0 ||
                        txt.IndexOf("图例", StringComparison.Ordinal) >= 0;
                    bool isSpacingKw = ContainsAny(txt, spacingKw);
                    if (isFatalKw)
                    {
                        hasFatal = true;
                    }
                    else if (isLabelKw &&
                             txt.IndexOf("真实轮廓间距", StringComparison.Ordinal) < 0 &&
                             txt.IndexOf("图形重叠", StringComparison.Ordinal) < 0)
                    {
                        hasLabel = true;
                    }
                    else if (isSpacingKw)
                    {
                        hasSpacing = true;
                    }
                    else
                    {
                        hasFatal = true;
                    }
                }
            }

            if (hasFatal)
            {
                diag.Kind = "fatal";
            }
            else if (hasSpacing)
            {
                diag.Kind = "spacing_or_bounds";
            }
            else if (hasLabel)
            {
                diag.Kind = "label_only";
            }
            else
            {
                diag.Kind = "ok";
            }
            return diag;
        }

        // V2 Source: src/autocut_layout_align_verify.py:681-740 (_try_heal_labels_in_place)
        private static List<PbLabelMove> BuildLabelHealMoves(
            LayoutResult layout,
            PbExecRecord execution,
            List<int> offendingBoards,
            List<string> offendingLabels)
        {
            List<PbLabelMove> moves = new List<PbLabelMove>();
            if (layout == null || execution == null)
            {
                return moves;
            }
            Dictionary<int, string> labelCopies = new Dictionary<int, string>();
            for (int i = 0; i < execution.Labels.Count; i++)
            {
                PbExecLabel l = execution.Labels[i];
                if (string.Equals(l.SourceHandle, "OUTLINE", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                labelCopies[l.Order] = NormalizeHandle(l.CopyHandle);
            }
            Dictionary<string, bool> filter = null;
            if (offendingLabels != null && offendingLabels.Count > 0)
            {
                filter = new Dictionary<string, bool>(StringComparer.Ordinal);
                for (int i = 0; i < offendingLabels.Count; i++)
                {
                    filter[(offendingLabels[i] ?? "").Trim()] = true;
                }
            }
            Dictionary<int, bool> boardFilter = null;
            if (offendingBoards != null && offendingBoards.Count > 0)
            {
                boardFilter = new Dictionary<int, bool>();
                for (int i = 0; i < offendingBoards.Count; i++)
                {
                    boardFilter[offendingBoards[i]] = true;
                }
            }

            if (layout.Boards == null)
            {
                return moves;
            }
            for (int bi = 0; bi < layout.Boards.Count; bi++)
            {
                BoardState board = layout.Boards[bi];
                if (boardFilter != null && !boardFilter.ContainsKey(board.Index))
                {
                    continue;
                }
                if (board.Items == null)
                {
                    continue;
                }
                for (int ii = 0; ii < board.Items.Count; ii++)
                {
                    BoardItem item = board.Items[ii];
                    string lbl = (item.Label ?? "").Trim();
                    if (filter != null && !filter.ContainsKey(lbl))
                    {
                        continue;
                    }
                    int order = item.Order.HasValue ? item.Order.Value : 0;
                    string copyH;
                    if (!labelCopies.TryGetValue(order, out copyH) || !item.LabelTarget.HasValue)
                    {
                        continue;
                    }
                    double itemH = item.LabelTextHeight.HasValue && item.LabelTextHeight.Value > 0.0
                        ? item.LabelTextHeight.Value
                        : (layout.LabelTextHeight.HasValue && layout.LabelTextHeight.Value > 0.0
                            ? layout.LabelTextHeight.Value : 60.0);
                    PbLabelMove mv = new PbLabelMove();
                    mv.Handle = copyH;
                    mv.TargetX = item.LabelTarget.Value.X;
                    mv.TargetTopY = item.LabelTarget.Value.Y;
                    mv.Height = Math.Max(6.0, itemH * 0.82);
                    moves.Add(mv);
                    item.LabelTextHeight = mv.Height;
                }
            }
            return moves;
        }

        // V2 Source: src/autocut_layout_align_verify.py:424-431
        private static void EnsureOutlineBands(PbOutlineEntry entry)
        {
            if (entry.Bands != null)
            {
                return;
            }
            entry.Bands = (entry.Loops != null && entry.Loops.Count > 0)
                ? GapBandsAndVerify._global_outline_bands_multi(
                    entry.Loops, OptionsAndPieces.PROFILE_STEP)
                : new BandMap();
        }

        // V2 Source: src/autocut_layout_align_common.py:303-321 (_visible_label_box)
        private static BBox? VisibleLabelBox(ScanText row, double targetHeight)
        {
            BBox? boxOpt = LabelsAndProbe.BBoxOf(row);
            if (!boxOpt.HasValue)
            {
                return null;
            }
            BBox box = boxOpt.Value;
            double actualH = row.Height.HasValue ? row.Height.Value : 0.0;
            double height = Math.Max(actualH, targetHeight);
            if (height <= 0.0)
            {
                height = box.Y1 - box.Y0;
            }
            double visH = Math.Max(0.0, height * 1.20);
            double cx = (box.X0 + box.X1) * 0.5;
            double halfW = (box.X1 - box.X0) * 0.5;
            return new BBox(cx - halfW, box.Y1 - visH, cx + halfW, box.Y1);
        }

        // V2 Source: src/autocut_layout_align_verify.py:58-63 (_contour_map)
        private static Dictionary<string, ScanContour> BuildContourMap(
            IList<ScanContour> rows)
        {
            Dictionary<string, ScanContour> map =
                new Dictionary<string, ScanContour>(StringComparer.OrdinalIgnoreCase);
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null)
                    {
                        string h = NormalizeHandle(rows[i].Handle);
                        if (h.Length > 0)
                        {
                            map[h] = rows[i];
                        }
                    }
                }
            }
            return map;
        }

        // V2 Source: src/autocut_layout_align_verify.py:66-71 (_text_map)
        private static Dictionary<string, ScanText> BuildTextMap(IList<ScanText> rows)
        {
            Dictionary<string, ScanText> map =
                new Dictionary<string, ScanText>(StringComparer.OrdinalIgnoreCase);
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null)
                    {
                        string h = NormalizeHandle(rows[i].Handle);
                        if (h.Length > 0)
                        {
                            map[h] = rows[i];
                        }
                    }
                }
            }
            return map;
        }

        private static bool BoxInside(BBox inner, BBox outer, double tolerance)
        {
            return inner.X0 >= outer.X0 - tolerance &&
                inner.Y0 >= outer.Y0 - tolerance &&
                inner.X1 <= outer.X1 + tolerance &&
                inner.Y1 <= outer.Y1 + tolerance;
        }

        private static BBox UnionBoxList(List<BBox> boxes)
        {
            BBox u = boxes[0];
            for (int i = 1; i < boxes.Count; i++)
            {
                u = new BBox(
                    Math.Min(u.X0, boxes[i].X0),
                    Math.Min(u.Y0, boxes[i].Y0),
                    Math.Max(u.X1, boxes[i].X1),
                    Math.Max(u.Y1, boxes[i].Y1));
            }
            return u;
        }

        private static bool LayerEquals(string a, string b)
        {
            return string.Equals(
                (a ?? "").Trim(), (b ?? "").Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                if (text.IndexOf(keywords[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static void AddVerifyHandle(
            List<string> handles,
            Dictionary<string, bool> seen,
            Dictionary<string, bool> prepSrc,
            string raw,
            bool isSource)
        {
            string h = NormalizeHandle(raw);
            if (h.Length == 0 || h == "OUTLINE" || h == "SYNTH")
            {
                return;
            }
            if (isSource && prepSrc.ContainsKey(h))
            {
                return;
            }
            if (!seen.ContainsKey(h))
            {
                seen[h] = true;
                handles.Add(h);
            }
        }
    }
}
