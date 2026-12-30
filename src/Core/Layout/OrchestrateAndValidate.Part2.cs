using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class OrchestrateAndValidate
    {
        private sealed class GapOffsetEntry
        {
            public int Offset;
            public double DySq;

            // V2 Source: src/core/layout/orchestrate_and_validate.py:508-515 (_outline_min_gap)
            public GapOffsetEntry(int offset, double dySq)
            {
                Offset = offset;
                DySq = dySq;
            }
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:450-632 (_outline_min_gap)
        public static double? _outline_min_gap(
            BoardItem first,
            BoardItem second,
            double step,
            double gap,
            double? stopBelow)
        {
            if (first == null || second == null)
            {
                return null;
            }
            PieceProfile firstProfile = first.Profile;
            PieceProfile secondProfile = second.Profile;
            if (firstProfile == null || secondProfile == null)
            {
                return null;
            }
            List<double?> firstLeft = firstProfile.Left;
            List<double?> firstRight = firstProfile.Right;
            List<double?> secondLeft = secondProfile.Left;
            List<double?> secondRight = secondProfile.Right;
            if (firstLeft == null || firstRight == null ||
                secondLeft == null || secondRight == null)
            {
                return null;
            }
            List<List<Span2D>> firstSpans = firstProfile.Spans;
            List<List<Span2D>> secondSpans = secondProfile.Spans;
            bool useSpans = firstSpans != null && firstSpans.Count > 0 &&
                secondSpans != null && secondSpans.Count > 0 &&
                (firstProfile.HasMulti || secondProfile.HasMulti);
            int firstBase = first.ProfileBase.HasValue
                ? first.ProfileBase.Value
                : 0;
            int secondBase = second.ProfileBase.HasValue
                ? second.ProfileBase.Value
                : 0;
            double firstX = first.ShapeTarget.X0;
            BBox secondTarget = second.ShapeTarget;
            double secondX = secondTarget.X0;
            double secondXMin = secondTarget.X0;
            double secondXMax = secondTarget.X1;
            List<KernelBand> kernel = ProfileAndFrontier._gap_kernel(gap, step);
            int firstCount = firstLeft.Count;
            int secondCount = secondLeft.Count;
            int maxOffset = 0;
            for (int i = 0; i < kernel.Count; i++)
            {
                int offset = kernel[i].Offset;
                int ao = offset < 0 ? -offset : offset;
                if (ao > maxOffset)
                {
                    maxOffset = ao;
                }
            }
            int indexStart = secondBase - firstBase - maxOffset;
            if (indexStart < 0)
            {
                indexStart = 0;
            }
            int indexEnd = secondBase - firstBase + secondCount - 1 + maxOffset;
            if (indexEnd >= firstCount)
            {
                indexEnd = firstCount - 1;
            }
            if (indexStart > indexEnd)
            {
                return null;
            }
            int secLo = firstBase + indexStart - secondBase - maxOffset;
            if (secLo < 0)
            {
                secLo = 0;
            }
            int secHi = firstBase + indexEnd - secondBase + maxOffset;
            if (secHi >= secondCount)
            {
                secHi = secondCount - 1;
            }
            if (secLo > secHi)
            {
                return null;
            }
            List<GapOffsetEntry> offsets =
                new List<GapOffsetEntry>(kernel.Count + 1);
            offsets.Add(new GapOffsetEntry(0, 0.0));
            for (int i = 0; i < kernel.Count; i++)
            {
                int offset = kernel[i].Offset;
                if (offset == 0)
                {
                    continue;
                }
                double dStep = (double)(offset < 0 ? -offset : offset) * step;
                offsets.Add(new GapOffsetEntry(offset, dStep * dStep));
            }
            if (offsets.Count > 2)
            {
                SortGapOffsetsAfterFirst(offsets);
            }
            int nBlk = (secondCount + 15) >> 4;
            double[] blkMin = new double[nBlk];
            double[] blkMax = new double[nBlk];
            for (int b = 0; b < nBlk; b++)
            {
                blkMin[b] = 1.0e30;
                blkMax[b] = -1.0e30;
            }
            for (int other = secLo; other <= secHi; other++)
            {
                double? otherLow = secondLeft[other];
                if (!otherLow.HasValue)
                {
                    continue;
                }
                double rowLo;
                double rowHi;
                if (useSpans)
                {
                    List<Span2D> sSegs = secondSpans[other];
                    rowLo = secondX + sSegs[0].Start;
                    rowHi = secondX + sSegs[sSegs.Count - 1].End;
                }
                else
                {
                    rowLo = secondX + otherLow.Value;
                    rowHi = secondX + secondRight[other].Value;
                }
                int block = other >> 4;
                if (rowLo < blkMin[block])
                {
                    blkMin[block] = rowLo;
                }
                if (rowHi > blkMax[block])
                {
                    blkMax[block] = rowHi;
                }
            }
            double? minPruned = null;
            double? stopValue = null;
            double? stopBelowSq = null;
            if (stopBelow.HasValue)
            {
                double sv = stopBelow.Value < 0.0 ? 0.0 : stopBelow.Value;
                stopValue = sv;
                stopBelowSq = sv * sv;
            }
            double? worstSq = null;
            for (int index = indexStart; index <= indexEnd; index++)
            {
                double? low = firstLeft[index];
                if (!low.HasValue)
                {
                    continue;
                }
                double high = firstRight[index].Value;
                List<Span2D> fSegs = null;
                int fCount;
                if (useSpans)
                {
                    fSegs = firstSpans[index];
                    fCount = fSegs.Count;
                }
                else
                {
                    fCount = 1;
                }
                double aLo = firstX + low.Value;
                double aHi = firstX + high;
                double hBox = aLo > secondXMax
                    ? aLo - secondXMax
                    : (secondXMin > aHi ? secondXMin - aHi : 0.0);
                if (worstSq.HasValue && hBox * hBox >= worstSq.Value)
                {
                    continue;
                }
                int shared = firstBase + index - secondBase;
                int loIdx = shared - maxOffset;
                if (loIdx < 0)
                {
                    loIdx = 0;
                }
                int hiIdx = shared + maxOffset;
                if (hiIdx >= secondCount)
                {
                    hiIdx = secondCount - 1;
                }
                if (loIdx > hiIdx)
                {
                    continue;
                }
                int b0 = loIdx >> 4;
                int b1 = hiIdx >> 4;
                double locMin = blkMin[b0];
                double locMax = blkMax[b0];
                for (int bk = b0 + 1; bk <= b1; bk++)
                {
                    double mv = blkMin[bk];
                    if (mv < locMin)
                    {
                        locMin = mv;
                    }
                    double xv = blkMax[bk];
                    if (xv > locMax)
                    {
                        locMax = xv;
                    }
                }
                if (locMin == 1.0e30)
                {
                    continue;
                }
                double hLoc = aLo > locMax
                    ? aLo - locMax
                    : (locMin > aHi ? locMin - aHi : 0.0);
                if (worstSq.HasValue && hLoc * hLoc >= worstSq.Value)
                {
                    continue;
                }
                if (stopValue.HasValue && stopValue.Value > 0.0 &&
                    hLoc >= stopValue.Value)
                {
                    if (!minPruned.HasValue || hLoc < minPruned.Value)
                    {
                        minPruned = hLoc;
                    }
                    continue;
                }
                bool fSingle = fCount == 1;
                for (int oi = 0; oi < offsets.Count; oi++)
                {
                    GapOffsetEntry off = offsets[oi];
                    if (worstSq.HasValue && off.DySq >= worstSq.Value)
                    {
                        break;
                    }
                    int other = shared + off.Offset;
                    if (other < 0 || other >= secondCount)
                    {
                        continue;
                    }
                    double? otherLow = secondLeft[other];
                    if (!otherLow.HasValue)
                    {
                        continue;
                    }
                    List<Span2D> sSegs = useSpans ? secondSpans[other] : null;
                    int sCount = useSpans ? sSegs.Count : 1;
                    if (fSingle && sCount == 1)
                    {
                        double fl = useSpans ? fSegs[0].Start : low.Value;
                        double fh = useSpans ? fSegs[0].End : high;
                        double sl = useSpans
                            ? sSegs[0].Start
                            : otherLow.Value;
                        double sh = useSpans
                            ? sSegs[0].End
                            : secondRight[other].Value;
                        double f0 = firstX + fl;
                        double f1 = firstX + fh;
                        double s0 = secondX + sl;
                        double s1 = secondX + sh;
                        double dx = f0 > s1
                            ? f0 - s1
                            : (s0 > f1 ? s0 - f1 : 0.0);
                        double distanceSq = dx * dx + off.DySq;
                        if (!worstSq.HasValue || distanceSq < worstSq.Value)
                        {
                            worstSq = distanceSq;
                            if (worstSq.Value == 0.0)
                            {
                                return 0.0;
                            }
                            if (stopBelowSq.HasValue &&
                                worstSq.Value < stopBelowSq.Value)
                            {
                                return Math.Sqrt(worstSq.Value);
                            }
                        }
                    }
                    else
                    {
                        for (int fi = 0; fi < fCount; fi++)
                        {
                            double fl = useSpans
                                ? fSegs[fi].Start
                                : low.Value;
                            double fh = useSpans ? fSegs[fi].End : high;
                            double f0 = firstX + fl;
                            double f1 = firstX + fh;
                            for (int si = 0; si < sCount; si++)
                            {
                                double sl = useSpans
                                    ? sSegs[si].Start
                                    : otherLow.Value;
                                double sh = useSpans
                                    ? sSegs[si].End
                                    : secondRight[other].Value;
                                double s0 = secondX + sl;
                                double s1 = secondX + sh;
                                double dx = f0 > s1
                                    ? f0 - s1
                                    : (s0 > f1 ? s0 - f1 : 0.0);
                                double distanceSq = dx * dx + off.DySq;
                                if (!worstSq.HasValue ||
                                    distanceSq < worstSq.Value)
                                {
                                    worstSq = distanceSq;
                                    if (worstSq.Value == 0.0)
                                    {
                                        return 0.0;
                                    }
                                    if (stopBelowSq.HasValue &&
                                        worstSq.Value < stopBelowSq.Value)
                                    {
                                        return Math.Sqrt(worstSq.Value);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            if (!worstSq.HasValue)
            {
                return minPruned;
            }
            double result = Math.Sqrt(worstSq.Value);
            if (!minPruned.HasValue || result <= minPruned.Value)
            {
                return result;
            }
            return minPruned;
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:635-845 (validate_sheet_layout)
        public static List<string> validate_sheet_layout(
            LayoutResult layout,
            bool skipOutlineGapCheck)
        {
            List<string> problems = new List<string>();
            if (layout == null)
            {
                return problems;
            }
            List<BoardState> boards = layout.Boards ?? new List<BoardState>();
            List<BoardItem> items = layout.Items ?? new List<BoardItem>();
            LayoutOptions parameters = layout.Params != null
                ? layout.Params
                : OptionsAndPieces.normalize_options(
                    new Dictionary<string, object>());
            double boardWidth = parameters.BoardW;
            double boardHeight = parameters.BoardH;
            double leftMargin = parameters.LeftMargin;
            double rightMargin = parameters.RightMargin;
            double topMargin = parameters.TopMargin;
            double bottomMargin = parameters.BottomMargin;
            double pieceGap = parameters.PieceGap;
            if (boards.Count == 0 && items.Count > 0)
            {
                problems.Add("有切件但没有板框");
            }
            if (boards.Count > 0 && items.Count == 0)
            {
                problems.Add("有板框但没有切件");
            }

            if (boards.Count > 0)
            {
                BBox drawingBox = layout.DrawingBox;
                for (int i = 0; i < boards.Count; i++)
                {
                    BoardState board = boards[i];
                    BBox box = board.Box;
                    if (box.X0 < drawingBox.X1 - OptionsAndPieces.EPS)
                    {
                        problems.Add(
                            "板 " +
                            board.Index.ToString(CultureInfo.InvariantCulture) +
                            " 与选中对象范围重叠（板左边 " +
                            box.X0.ToString("0.000", CultureInfo.InvariantCulture) +
                            "，选中对象右边 " +
                            drawingBox.X1.ToString("0.000", CultureInfo.InvariantCulture) +
                            "）");
                    }
                }
            }

            Dictionary<int, bool> boardIndexes = new Dictionary<int, bool>();
            List<BoardState> boardBoxes = new List<BoardState>(boards.Count);
            for (int i = 0; i < boards.Count; i++)
            {
                BoardState board = boards[i];
                int number = board.Index;
                if (boardIndexes.ContainsKey(number))
                {
                    problems.Add(
                        "板号 " +
                        number.ToString(CultureInfo.InvariantCulture) +
                        " 重复");
                }
                boardIndexes[number] = true;
                BBox box = board.Box;
                Size2D sz = OptionsAndPieces._box_size(box);
                if (Math.Abs(sz.Width - boardWidth) > 0.01 ||
                    Math.Abs(sz.Height - boardHeight) > 0.01)
                {
                    problems.Add(
                        "板 " +
                        number.ToString(CultureInfo.InvariantCulture) +
                        " 尺寸 " +
                        sz.Width.ToString("0.0", CultureInfo.InvariantCulture) +
                        "×" +
                        sz.Height.ToString("0.0", CultureInfo.InvariantCulture) +
                        "，应为 " +
                        boardWidth.ToString("0.0", CultureInfo.InvariantCulture) +
                        "×" +
                        boardHeight.ToString("0.0", CultureInfo.InvariantCulture));
                }
                double[] expectedInner = new double[]
                {
                    box.X0 + leftMargin,
                    box.Y0 + bottomMargin,
                    box.X1 - rightMargin,
                    box.Y1 - topMargin
                };
                BBox inner = board.InnerBox;
                double[] actualInner = new double[]
                {
                    inner.X0, inner.Y0, inner.X1, inner.Y1
                };
                for (int k = 0; k < 4; k++)
                {
                    if (Math.Abs(actualInner[k] - expectedInner[k]) > 0.01)
                    {
                        problems.Add(
                            "板 " +
                            number.ToString(CultureInfo.InvariantCulture) +
                            " 内区没有按左/右/上/下距离生成");
                        break;
                    }
                }
                if ((board.FrameLabel ?? "").Trim().Length == 0)
                {
                    problems.Add(
                        "板 " +
                        number.ToString(CultureInfo.InvariantCulture) +
                        " 没有板号文字");
                }
                if (board.Items == null || board.Items.Count == 0)
                {
                    problems.Add(
                        "板 " +
                        number.ToString(CultureInfo.InvariantCulture) +
                        " 没有切件");
                }
                boardBoxes.Add(board);
            }

            for (int i = 0; i < boardBoxes.Count; i++)
            {
                for (int j = i + 1; j < boardBoxes.Count; j++)
                {
                    if (OptionsAndPieces._boxes_overlap(
                        boardBoxes[i].Box, boardBoxes[j].Box))
                    {
                        problems.Add(
                            "板 " +
                            boardBoxes[i].Index.ToString(
                                CultureInfo.InvariantCulture) +
                            " 与板 " +
                            boardBoxes[j].Index.ToString(
                                CultureInfo.InvariantCulture) +
                            " 的板框重叠");
                    }
                }
            }

            Dictionary<string, bool> expandedHandles =
                ToHandleSet(layout.ExpandedHandles);
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            Dictionary<int, bool> seenOrders = new Dictionary<int, bool>();
            Dictionary<int, bool> itemBoards = new Dictionary<int, bool>();

            for (int bi = 0; bi < boards.Count; bi++)
            {
                BoardState board = boards[bi];
                BBox inner = board.InnerBox;
                List<BoardItem> boardItems = board.Items ?? new List<BoardItem>();
                for (int ii = 0; ii < boardItems.Count; ii++)
                {
                    BoardItem item = boardItems[ii];
                    string label = string.IsNullOrEmpty(item.Label)
                        ? "?"
                        : item.Label;
                    BBox shape = item.ShapeTarget;
                    int plate = item.Plate.HasValue ? item.Plate.Value : -1;
                    if (plate != board.Index)
                    {
                        problems.Add(label + " 的板号与所属板不一致");
                    }
                    itemBoards[plate] = true;
                    if (item.Order.HasValue)
                    {
                        int order = item.Order.Value;
                        if (seenOrders.ContainsKey(order))
                        {
                            problems.Add(
                                "排版序号 " +
                                order.ToString(CultureInfo.InvariantCulture) +
                                " 重复");
                        }
                        seenOrders[order] = true;
                    }
                    BBox slot = item.SlotBox;
                    if (!OptionsAndPieces._box_inside(slot, inner))
                    {
                        problems.Add(
                            label + " 的排版槽超出板 " +
                            board.Index.ToString(CultureInfo.InvariantCulture) +
                            " 内区");
                    }
                    if (!OptionsAndPieces._box_inside(shape, inner))
                    {
                        problems.Add(
                            label + " 超出板 " +
                            board.Index.ToString(CultureInfo.InvariantCulture) +
                            " 内区");
                    }
                    if (!OptionsAndPieces._box_inside(shape, slot))
                    {
                        problems.Add(label + " 的图形不在排版槽内");
                    }
                    if (item.LabelTarget.HasValue && item.LabelBox.HasValue)
                    {
                        BBox labelBox = item.LabelBox.Value;
                        Point2D labelTarget = item.LabelTarget.Value;
                        if (Math.Abs((labelBox.X0 + labelBox.X1) / 2.0 -
                            labelTarget.X) > 1.0e-3)
                        {
                            problems.Add(label + " 的编号没有按计划水平居中");
                        }
                        if (Math.Abs(labelBox.Y1 - labelTarget.Y) > 1.0e-3)
                        {
                            problems.Add(
                                label + " 的编号顶部坐标与计划不一致");
                        }
                        double lcx = (labelBox.X0 + labelBox.X1) / 2.0;
                        double lcy = (labelBox.Y0 + labelBox.Y1) / 2.0;
                        if (lcx < shape.X0 - 1.0e-3 ||
                            lcx > shape.X1 + 1.0e-3 ||
                            lcy < shape.Y0 - 1.0e-3 ||
                            lcy > shape.Y1 + 1.0e-3)
                        {
                            problems.Add(
                                label + " 的编号中心没有落在对应图形内部");
                        }
                    }
                    if (item.Members != null)
                    {
                        for (int mi = 0; mi < item.Members.Count; mi++)
                        {
                            string handle = (item.Members[mi].Handle ?? "")
                                .ToUpperInvariant();
                            if (seen.ContainsKey(handle) &&
                                !expandedHandles.ContainsKey(handle))
                            {
                                problems.Add("轮廓 " + handle + " 被重复排版");
                            }
                            seen[handle] = true;
                        }
                    }
                }

                GapCheckThresholds thr = GapBandsAndVerify.gap_check_thresholds(
                    pieceGap, "validate");
                List<BoardItem> sortedItems = skipOutlineGapCheck
                    ? new List<BoardItem>()
                    : StableSortItemsByShapeX(boardItems);
                for (int fi = 0; fi < sortedItems.Count; fi++)
                {
                    BoardItem first = sortedItems[fi];
                    BBox firstBox = first.ShapeTarget;
                    double xLimit = firstBox.X1 +
                        (thr.ZeroGapMode ? 0.0 : thr.Threshold);
                    for (int si = fi + 1; si < sortedItems.Count; si++)
                    {
                        BoardItem second = sortedItems[si];
                        BBox secondBox = second.ShapeTarget;
                        if (secondBox.X0 >= xLimit)
                        {
                            break;
                        }
                        Size2D gapAxes = OptionsAndPieces._axis_gap(
                            firstBox, secondBox);
                        bool boxesOverlap = OptionsAndPieces._boxes_overlap(
                            firstBox, secondBox);
                        if (!boxesOverlap &&
                            (thr.ZeroGapMode ||
                             gapAxes.Width >= thr.Threshold ||
                             gapAxes.Height >= thr.Threshold))
                        {
                            continue;
                        }
                        double gapStep = OptionsAndPieces.PROFILE_STEP;
                        if (board != null && board.Step.HasValue &&
                            board.Step.Value > ProfileAndFrontier.EPS)
                        {
                            gapStep = board.Step.Value;
                        }
                        else if (first != null && first.Profile != null &&
                            first.Profile.Step > ProfileAndFrontier.EPS)
                        {
                            gapStep = first.Profile.Step;
                        }
                        double? outlineGap = _outline_min_gap(
                            first,
                            second,
                            gapStep,
                            pieceGap,
                            thr.ZeroGapMode ? thr.OverlapTol : thr.Threshold);
                        if (outlineGap.HasValue)
                        {
                            if (thr.ZeroGapMode)
                            {
                                if (outlineGap.Value <= 1.0e-6 &&
                                    GapBandsAndVerify._profile_interior_overlap(
                                        first, second, thr.OverlapTol))
                                {
                                    problems.Add(
                                        "板 " +
                                        board.Index.ToString(
                                            CultureInfo.InvariantCulture) +
                                        "：" + first.Label + " 与 " +
                                        second.Label + " 的图形重叠");
                                }
                            }
                            else if (outlineGap.Value < thr.Threshold)
                            {
                                problems.Add(
                                    "板 " +
                                    board.Index.ToString(
                                        CultureInfo.InvariantCulture) +
                                    "：" + first.Label + " 与 " +
                                    second.Label + " 的真实轮廓间距 " +
                                    outlineGap.Value.ToString(
                                        "0.000", CultureInfo.InvariantCulture) +
                                    " mm，小于 " +
                                    pieceGap.ToString(
                                        "0.0", CultureInfo.InvariantCulture) +
                                    " mm");
                            }
                            continue;
                        }
                        if (boxesOverlap)
                        {
                            problems.Add(
                                "板 " +
                                board.Index.ToString(
                                    CultureInfo.InvariantCulture) +
                                "：" + first.Label + " 与 " +
                                second.Label + " 的图形重叠");
                            continue;
                        }
                        if (gapAxes.Width < thr.Threshold &&
                            gapAxes.Height < thr.Threshold)
                        {
                            problems.Add(
                                "板 " +
                                board.Index.ToString(
                                    CultureInfo.InvariantCulture) +
                                "：" + first.Label + " 与 " +
                                second.Label + " 的间距小于 " +
                                pieceGap.ToString(
                                    "0.0", CultureInfo.InvariantCulture) +
                                " mm");
                        }
                    }
                }

                List<BoardItem> sortedLabels =
                    StableSortItemsByLabelX(boardItems);
                for (int fi = 0; fi < sortedLabels.Count; fi++)
                {
                    BoardItem first = sortedLabels[fi];
                    if (!first.LabelBox.HasValue)
                    {
                        continue;
                    }
                    BBox firstLabelBox = first.LabelBox.Value;
                    double lxLimit = firstLabelBox.X1 + 1.0e-4;
                    for (int si = fi + 1; si < sortedLabels.Count; si++)
                    {
                        BoardItem second = sortedLabels[si];
                        if (!second.LabelBox.HasValue)
                        {
                            continue;
                        }
                        BBox secondLabelBox = second.LabelBox.Value;
                        if (secondLabelBox.X0 >= lxLimit)
                        {
                            break;
                        }
                        if (OptionsAndPieces._boxes_overlap(
                            firstLabelBox, secondLabelBox))
                        {
                            problems.Add(
                                "板 " +
                                board.Index.ToString(
                                    CultureInfo.InvariantCulture) +
                                "：" + first.Label + " 与 " +
                                second.Label + " 的编号重叠");
                        }
                    }
                }
            }

            for (int i = 0; i < boards.Count; i++)
            {
                if (!itemBoards.ContainsKey(boards[i].Index))
                {
                    problems.Add(
                        "板 " +
                        boards[i].Index.ToString(CultureInfo.InvariantCulture) +
                        " 没有关联切件");
                }
            }
            return problems;
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:635-845 (validate_sheet_layout)
        public static List<string> validate_sheet_layout(LayoutResult layout)
        {
            return validate_sheet_layout(layout, false);
        }

        // V2 Source: src/core/layout/orchestrate_and_validate.py:848-880 (summarize)
        public static LayoutSummary summarize(LayoutResult layout)
        {
            LayoutSummary summary = new LayoutSummary();
            if (layout == null)
            {
                return summary;
            }
            List<BoardItem> items = layout.Items ?? new List<BoardItem>();
            List<BoardState> boards = layout.Boards ?? new List<BoardState>();
            double innerW = layout.Params != null
                ? layout.Params.InnerW
                : (OptionsAndPieces.BOARD_W -
                    OptionsAndPieces.LEFT_MARGIN -
                    OptionsAndPieces.RIGHT_MARGIN);
            double averageFill = 0.0;
            if (boards.Count > 0 && innerW > OptionsAndPieces.EPS)
            {
                double totalUsed = 0.0;
                for (int i = 0; i < boards.Count; i++)
                {
                    totalUsed += boards[i].UsedWidth.HasValue
                        ? boards[i].UsedWidth.Value
                        : 0.0;
                }
                averageFill = totalUsed / ((double)boards.Count * innerW);
            }
            bool hasLowest = false;
            int lowestPlate = 0;
            double lowestFill = 0.0;
            for (int i = 0; i < boards.Count; i++)
            {
                double f = boards[i].Fill.HasValue ? boards[i].Fill.Value : 0.0;
                if (!hasLowest || f < lowestFill)
                {
                    hasLowest = true;
                    lowestPlate = boards[i].Index;
                    lowestFill = f;
                }
            }
            int copies = 0;
            int rotated = 0;
            int arcs = 0;
            double maxW = 0.0;
            double maxH = 0.0;
            bool hasMax = false;
            for (int i = 0; i < items.Count; i++)
            {
                BoardItem item = items[i];
                if (item.Members != null)
                {
                    copies += item.Members.Count;
                }
                if (Math.Abs(item.RotationAngleDeg) > 0.01)
                {
                    rotated++;
                }
                if (Math.Abs(item.ArcBendBefore) >
                    DeviationAndRotation.ARC_BEND_EPS)
                {
                    arcs++;
                }
                if (!hasMax ||
                    item.Width > maxW ||
                    (item.Width == maxW && item.Height > maxH))
                {
                    hasMax = true;
                    maxW = item.Width;
                    maxH = item.Height;
                }
            }
            summary.Pieces = items.Count;
            summary.Boards = boards.Count;
            summary.Copies = copies;
            summary.Labels = items.Count;
            summary.AverageFill = averageFill;
            summary.HasLowestFill = hasLowest;
            summary.LowestFillPlate = lowestPlate;
            summary.LowestFillValue = lowestFill;
            summary.Rotated = rotated;
            summary.Arcs = arcs;
            summary.MaxPieceWidth = maxW;
            summary.MaxPieceHeight = maxH;
            return summary;
        }

        private static string NormalizeHandle(string handle)
        {
            return (handle ?? "").Trim().ToUpperInvariant();
        }

        private static Dictionary<string, bool> CopyHandleSet(
            Dictionary<string, bool> source)
        {
            Dictionary<string, bool> copy = new Dictionary<string, bool>();
            if (source != null)
            {
                foreach (string k in source.Keys)
                {
                    copy[k] = true;
                }
            }
            return copy;
        }

        private static Dictionary<string, bool> ToHandleSet(
            IList<string> handles)
        {
            Dictionary<string, bool> set = new Dictionary<string, bool>();
            if (handles != null)
            {
                for (int i = 0; i < handles.Count; i++)
                {
                    if (!string.IsNullOrEmpty(handles[i]))
                    {
                        set[handles[i]] = true;
                    }
                }
            }
            return set;
        }

        private static List<string> SortedKeys(Dictionary<string, bool> set)
        {
            List<string> keys = new List<string>(set.Keys);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        private static bool IsLayerFamily(
            string layerName,
            Dictionary<string, bool> bases)
        {
            string ly = (layerName ?? "").Trim();
            if (ly.Length == 0 || bases == null)
            {
                return false;
            }
            foreach (string b in bases.Keys)
            {
                string bn = (b ?? "").Trim();
                if (bn.Length == 0)
                {
                    continue;
                }
                if (ly == bn)
                {
                    return true;
                }
                if (ly.StartsWith(bn, StringComparison.Ordinal) &&
                    ly.Length > bn.Length)
                {
                    bool allDigits = true;
                    for (int i = bn.Length; i < ly.Length; i++)
                    {
                        if (!char.IsDigit(ly[i]))
                        {
                            allDigits = false;
                            break;
                        }
                    }
                    if (allDigits)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static AlignGroup CopyAlignGroup(AlignGroup source)
        {
            AlignGroup copy = new AlignGroup();
            if (source == null)
            {
                return copy;
            }
            copy.Anchor = source.Anchor;
            copy.BBox = source.BBox;
            copy.Label = source.Label;
            copy.MappingDistance = source.MappingDistance;
            copy.Members = source.Members != null
                ? new List<ScanContour>(source.Members)
                : new List<ScanContour>();
            copy.Text = source.Text;
            copy.OrderKey = source.OrderKey;
            copy.Unlabeled = source.Unlabeled;
            copy.AutoLabel = source.AutoLabel;
            copy.AutoLabelColor = source.AutoLabelColor;
            copy.AutoLabelLayer = source.AutoLabelLayer;
            return copy;
        }

        private static Dictionary<string, object> LayoutOptionsToDictionary(
            LayoutOptions options)
        {
            Dictionary<string, object> dict = new Dictionary<string, object>();
            if (options == null)
            {
                return dict;
            }
            dict["board_w"] = options.BoardW;
            dict["board_h"] = options.BoardH;
            dict["left_margin"] = options.LeftMargin;
            dict["right_margin"] = options.RightMargin;
            dict["top_margin"] = options.TopMargin;
            dict["bottom_margin"] = options.BottomMargin;
            dict["edge_margin"] = options.EdgeMargin;
            dict["piece_gap"] = options.PieceGap;
            dict["label_gap"] = options.LabelGap;
            dict["label_col_gap"] = options.LabelColGap;
            dict["label_row_gap"] = options.LabelRowGap;
            dict["board_gap"] = options.BoardGap;
            dict["board_offset_x"] = options.BoardOffsetX;
            dict["pack_mode"] = options.PackMode;
            dict["layout_pian_features"] = options.LayoutPianFeatures;
            dict["layout_layer"] = options.LayoutLayer;
            dict["frame_layer"] = options.FrameLayer;
            dict["align_layer"] = options.AlignLayer;
            dict["customer"] = options.Customer;
            dict["material"] = options.Material;
            dict["quantity"] = options.Quantity;
            dict["restrict_to_source_layers"] = options.RestrictToSourceLayers;
            dict["extra_safety_mm"] = options.ExtraSafetyMm;
            dict["force_bbox_envelope"] = options.ForceBboxEnvelope;
            dict["force_bbox_labels"] = options.ForceBboxLabels;
            dict["allow_partial_skip_rejected"] =
                options.AllowPartialSkipRejected;
            dict["force_synthetic_labels"] = options.ForceSyntheticLabels;
            dict["selected_text_handles"] = options.SelectedTextHandles;
            if (options.CleanLayer != null)
            {
                dict["clean_layer"] = options.CleanLayer;
            }
            dict["auto_label_fallback"] = options.AutoLabelFallback;
            dict["_allow_copy_fast_replicate"] =
                LayoutPart2.GetAllowCopyFastReplicate(options);
            return dict;
        }

        private static void SortGapOffsetsAfterFirst(
            List<GapOffsetEntry> offsets)
        {
            for (int i = 2; i < offsets.Count; i++)
            {
                GapOffsetEntry key = offsets[i];
                int j = i - 1;
                while (j >= 1 && offsets[j].DySq > key.DySq)
                {
                    offsets[j + 1] = offsets[j];
                    j--;
                }
                offsets[j + 1] = key;
            }
        }

        private static List<BoardItem> StableSortItemsByShapeX(
            List<BoardItem> items)
        {
            List<BoardItem> copy = new List<BoardItem>(items);
            AlignCollection.StableSort(
                copy,
                delegate(BoardItem first, BoardItem second)
                {
                    return first.ShapeTarget.X0.CompareTo(
                        second.ShapeTarget.X0);
                });
            return copy;
        }

        private static List<BoardItem> StableSortItemsByLabelX(
            List<BoardItem> items)
        {
            List<BoardItem> copy = new List<BoardItem>(items);
            AlignCollection.StableSort(
                copy,
                delegate(BoardItem first, BoardItem second)
                {
                    double firstX = first.LabelBox.HasValue
                        ? first.LabelBox.Value.X0
                        : 0.0;
                    double secondX = second.LabelBox.HasValue
                        ? second.LabelBox.Value.X0
                        : 0.0;
                    return firstX.CompareTo(secondX);
                });
            return copy;
        }
    }
}
