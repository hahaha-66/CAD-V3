using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class PackingStrategy
    {
        internal sealed class BoardRank : IComparable<BoardRank>
        {
            public int Physical;
            public int BoardCount;
            public double Tail;
            public double Sum;

            // V2 Source: src/core/layout/packing_strategy.py:600-602 (alt_rank)
            public BoardRank(
                int physical,
                int boardCount,
                double tail,
                double sum)
            {
                Physical = physical;
                BoardCount = boardCount;
                Tail = tail;
                Sum = sum;
            }

            // V2 Source: src/core/layout/packing_strategy.py:600-605 (alt_rank)
            public int CompareTo(BoardRank other)
            {
                if (other == null)
                {
                    return 1;
                }
                int compare = Physical.CompareTo(other.Physical);
                if (compare != 0)
                {
                    return compare;
                }
                compare = BoardCount.CompareTo(other.BoardCount);
                if (compare != 0)
                {
                    return compare;
                }
                compare = Tail.CompareTo(other.Tail);
                if (compare != 0)
                {
                    return compare;
                }
                return Sum.CompareTo(other.Sum);
            }
        }

        private sealed class SyntheticGroupEntry
        {
            public double X;
            public double NegY;
            public string Handle;
            public List<ScanContour> Members;
            public BBox? Box;

            // V2 Source: src/core/layout/packing_strategy.py:772-774 (groups entry)
            public SyntheticGroupEntry(
                double x,
                double negY,
                string handle,
                List<ScanContour> members,
                BBox? box)
            {
                X = x;
                NegY = negY;
                Handle = handle;
                Members = members;
                Box = box;
            }
        }

        private sealed class SortEntry<T>
        {
            public T Value;
            public int Index;

            // V2 Source: src/core/layout/packing_strategy.py:482-498 (stable sorted)
            public SortEntry(T value, int index)
            {
                Value = value;
                Index = index;
            }
        }

        internal static BoardRank ComputeBoardRank(IList<BoardState> boards)
        {
            int physical = 0;
            double sum = 0.0;
            double tail = 0.0;
            if (boards != null && boards.Count > 0)
            {
                for (int boardIndex = 0; boardIndex < boards.Count; boardIndex++)
                {
                    BoardState board = boards[boardIndex];
                    physical += Math.Max(1, LayoutPart2.GetRepeatCount(board));
                    double used = board.LiveUsedWidth.HasValue
                        ? board.LiveUsedWidth.Value
                        : (board.UsedWidth.HasValue ? board.UsedWidth.Value : 0.0);
                    sum += used;
                    if (boardIndex == boards.Count - 1)
                    {
                        tail = used;
                    }
                }
            }
            return new BoardRank(
                physical,
                boards != null ? boards.Count : 0,
                Math.Round(tail, 1),
                Math.Round(sum, 1));
        }

        // V2 Source: src/core/layout/packing_strategy.py:471-706 (_pack_boards)
        public static PackBoardsResult _pack_boards(
            IList<LayoutPiece> pieces,
            BBox drawingBox,
            LayoutOptions options,
            Dictionary<string, List<Point2D>> vertices,
            LayoutProgressCallback progressCb,
            bool skipLabels)
        {
            double innerW = options.InnerW;
            double innerH = options.InnerH;
            string packMode = options.PackMode ??
                OptionsAndPieces.PACK_MODE_TAIL_REORDER;
            bool compactMode =
                packMode == OptionsAndPieces.PACK_MODE_COMPACT;
            bool useFineStep = compactMode && pieces != null && pieces.Count <= 150;
            double step = useFineStep
                ? ProfileAndFrontier.COMPACT_PROFILE_STEP
                : OptionsAndPieces.PROFILE_STEP;
            double safetyCap = useFineStep
                ? ProfileAndFrontier.COMPACT_PROFILE_SAFETY
                : ProfileAndFrontier.PROFILE_SAFETY;
            bool strictLabelOrder =
                packMode == OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER ||
                packMode ==
                    OptionsAndPieces.PACK_MODE_LABEL_ORDER_NO_TAIL;
            double[] yieldState = new double[]
            {
                NowSeconds(), 0.0
            };
            List<LayoutPiece> ordered = StableSort(
                pieces,
                strictLabelOrder
                    ? (Comparison<LayoutPiece>)CompareStrictInitial
                    : CompareNormalInitial);
            bool forceBBoxAll = options.ForceBboxEnvelope;
            Dictionary<string, bool> forceBBoxLabels =
                new Dictionary<string, bool>();
            if (options.ForceBboxLabels != null)
            {
                for (int index = 0;
                    index < options.ForceBboxLabels.Count;
                    index++)
                {
                    forceBBoxLabels[
                        options.ForceBboxLabels[index]] = true;
                }
            }
            double extraSafety = options.ExtraSafetyMm;
            for (int index = 0; index < ordered.Count; index++)
            {
                LayoutPiece piece = ordered[index];
                bool useBBox = forceBBoxAll ||
                    forceBBoxLabels.ContainsKey(
                        piece.Label ?? "");
                GapBandProfileKey profileKey =
                    new GapBandProfileKey(step, useBBox);
                GapBandProfileKey existingKey =
                    piece.ProfileKey as GapBandProfileKey;
                if (piece.Profile == null ||
                    existingKey == null ||
                    !profileKey.Equals(existingKey))
                {
                    piece.Profile =
                        ProfileAndFrontier._piece_profile(
                            piece,
                            vertices,
                            step,
                            useBBox);
                    piece.ProfileKey = profileKey;
                    LayoutPart2.SetProfileKeyIsBBox(
                        piece, useBBox);
                }
                if ((index & 15) == 0)
                {
                    PackingBoard._maybe_yield_gil(yieldState);
                }
            }

            double originLeft =
                drawingBox.X1 + options.BoardOffsetX;
            double boardTop = drawingBox.Y1;
            int bandCount =
                (int)Math.Ceiling(innerH / step) + 2;
            double clearance = ProfileAndFrontier._profile_clearance(
                options.PieceGap,
                extraSafety,
                safetyCap);
            List<KernelBand> kernel =
                ProfileAndFrontier._gap_kernel(clearance, step);
            Dictionary<string, List<LayoutPiece>> variantCache =
                new Dictionary<string, List<LayoutPiece>>();
            bool allowFastReplicate =
                LayoutPart2.GetAllowCopyFastReplicate(options);
            List<BoardState> boards;
            if (compactMode)
            {
                List<Comparison<LayoutPiece>> sortKeys =
                    new List<Comparison<LayoutPiece>>();
                sortKeys.Add(CompareHeightArea);
                sortKeys.Add(CompareAreaWidth);
                sortKeys.Add(CompactLayoutHeuristics.CompareConcavityFirst);
                if (ordered.Count <= 40)
                {
                    sortKeys.Add(CompareWidthHeight);
                    sortKeys.Add(CompareShapeCluster);
                }
                else if (ordered.Count <= 150)
                {
                    sortKeys.Add(CompareShapeCluster);
                }
                int lookaheadBoards = LookaheadBoards();
                int[] lookaheadPolicies = lookaheadBoards > 0
                    ? new int[] { 0, lookaheadBoards }
                    : new int[] { 0 };
                Dictionary<string, bool> seenOrderSigs =
                    new Dictionary<string, bool>();
                List<BoardState> bestBoards = null;
                BoardRank bestRank = null;
                bool stopAlts = false;
                for (int keyIndex = 0;
                    keyIndex < sortKeys.Count;
                    keyIndex++)
                {
                    if (stopAlts)
                    {
                        break;
                    }
                    Comparison<LayoutPiece> altKey =
                        sortKeys[keyIndex];
                    List<LayoutPiece> altOrdered =
                        StableSort(ordered, altKey);
                    string orderSig =
                        OrderSignature(altOrdered, options);
                    if (seenOrderSigs.ContainsKey(orderSig))
                    {
                        continue;
                    }
                    seenOrderSigs[orderSig] = true;
                    for (int policyIndex = 0;
                        policyIndex < lookaheadPolicies.Length;
                        policyIndex++)
                    {
                        if (bestBoards != null &&
                            CancelRequested())
                        {
                            stopAlts = true;
                            break;
                        }
                        List<BoardState> altBoards =
                            _pack_compact_strategy(
                                altOrdered,
                                originLeft,
                                boardTop,
                                options,
                                bandCount,
                                kernel,
                                step,
                                vertices,
                                altKey,
                                yieldState,
                                progressCb,
                                variantCache,
                                0,
                                true,
                                lookaheadPolicies[policyIndex]);
                        BoardRank altRank = ComputeBoardRank(altBoards);
                        if (bestRank == null ||
                            altRank.CompareTo(bestRank) < 0)
                        {
                            bestBoards = altBoards;
                            bestRank = altRank;
                        }
                    }
                }
                if (bestBoards != null && bestBoards.Count >= 2)
                {
                    bestBoards = TailRepackOps.TryOverflowPromotionRepack(
                        bestBoards,
                        ordered,
                        originLeft,
                        boardTop,
                        options,
                        bandCount,
                        kernel,
                        step,
                        vertices,
                        yieldState,
                        progressCb,
                        variantCache);
                }
                boards = bestBoards ?? new List<BoardState>();
                for (int boardIndex = 0;
                    boardIndex < boards.Count;
                    boardIndex++)
                {
                    _finalize_board(
                        boards[boardIndex],
                        new List<LayoutPiece>(),
                        options,
                        skipLabels);
                }
            }
            else
            {
                List<LayoutPiece> remaining =
                    new List<LayoutPiece>(ordered);
                boards = new List<BoardState>();
                while (remaining.Count > 0)
                {
                    int boardNumber = boards.Count + 1;
                    double left = originLeft +
                        (boardNumber - 1) *
                        (options.BoardW + options.BoardGap);
                    BoardState board =
                        PackingBoard._init_board(
                            boardNumber,
                            left,
                            boardTop,
                            options,
                            bandCount,
                            kernel,
                            step);
                    int placed = PackingBoard._pack_board_pass(
                        remaining,
                        board,
                        options,
                        step,
                        false,
                        vertices,
                        yieldState,
                        progressCb,
                        strictLabelOrder,
                        variantCache);
                    if (placed == 0)
                    {
                        throw new InvalidOperationException(
                            "板材排版失败：剩余切件均无法放入空板");
                    }
                    if (allowFastReplicate &&
                        board.Items.Count > 0 &&
                        remaining.Count > 0)
                    {
                        string bkey = board.PianSourceKey;
                        if (!string.IsNullOrEmpty(bkey) &&
                            LayoutPart2.GetRepeatCount(board) == 1 &&
                            AllItemsSourceKey(
                                board, bkey, options))
                        {
                            int k = board.Items.Count;
                            int m = 0;
                            int totalRem = remaining.Count;
                            while (m < totalRem &&
                                (PackingBoard._piece_pian_source_key(
                                    remaining[m], options) ?? "") ==
                                    bkey)
                            {
                                m += 1;
                            }
                            if (k >= 1 && m >= k)
                            {
                                int extra = m / k;
                                LayoutPart2.SetRepeatCount(
                                    board,
                                    LayoutPart2.GetRepeatCount(board) +
                                    extra);
                                remaining.RemoveRange(0, extra * k);
                            }
                        }
                    }
                    _finalize_board(
                        board, remaining, options, skipLabels);
                    boards.Add(board);
                }

                if (packMode ==
                        OptionsAndPieces.PACK_MODE_TAIL_REORDER &&
                    boards.Count >= 2)
                {
                    TailRepackOps.TryCompressTailTwoToOne(
                        boards,
                        options,
                        bandCount,
                        kernel,
                        step,
                        vertices,
                        yieldState,
                        progressCb,
                        variantCache,
                        1.0,
                        true);
                    if (boards.Count >= 3)
                    {
                        TailRepackOps.TryCompressTailThreeToTwo(
                            boards,
                            options,
                            bandCount,
                            kernel,
                            step,
                            vertices,
                            yieldState,
                            progressCb,
                            variantCache,
                            0.85);
                    }
                    for (int boardIndex = 0;
                        boardIndex < boards.Count;
                        boardIndex++)
                    {
                        if (boards[boardIndex].Frontier != null)
                        {
                            _finalize_board(
                                boards[boardIndex],
                                new List<LayoutPiece>(),
                                options,
                                skipLabels);
                        }
                    }
                }
            }

            List<BoardItem> items = new List<BoardItem>();
            int order = 0;
            for (int boardIndex = 0;
                boardIndex < boards.Count;
                boardIndex++)
            {
                BoardState board = boards[boardIndex];
                for (int itemIndex = 0;
                    itemIndex < board.Items.Count;
                    itemIndex++)
                {
                    BoardItem item = board.Items[itemIndex];
                    order += 1;
                    item.Order = order;
                    items.Add(item);
                }
            }
            PackBoardsResult result = new PackBoardsResult();
            result.Boards = boards;
            result.Items = items;
            return result;
        }

        // V2 Source: src/core/layout/packing_strategy.py:709-791 (_build_synthetic_groups_for_unlabeled)
        public static List<AlignGroup>
            _build_synthetic_groups_for_unlabeled(
                IList<ScanContour> contours,
                ICollection<string> missingHandles,
                Dictionary<string, List<Point2D>> vertices)
        {
            Dictionary<string, bool> missing =
                new Dictionary<string, bool>();
            if (missingHandles != null)
            {
                foreach (string handle in missingHandles)
                {
                    missing[handle] = true;
                }
            }
            Dictionary<string, ScanContour> byHandle =
                new Dictionary<string, ScanContour>();
            List<ScanContour> orderedRows =
                new List<ScanContour>();
            if (contours != null)
            {
                for (int index = 0;
                    index < contours.Count;
                    index++)
                {
                    ScanContour row = contours[index];
                    string h = (row.Handle ?? "")
                        .Trim().ToUpperInvariant();
                    if (h.Length == 0 ||
                        !missing.ContainsKey(h) ||
                        !row.Closed)
                    {
                        continue;
                    }
                    BBox? box = LabelsAndProbe.BBoxOf(row);
                    double? area = row.Area;
                    if (box.HasValue &&
                        (!area.HasValue || area.Value > 1.0))
                    {
                        if (!byHandle.ContainsKey(h))
                        {
                            orderedRows.Add(row);
                        }
                        byHandle[h] = row;
                    }
                }
            }
            if (byHandle.Count == 0)
            {
                return new List<AlignGroup>();
            }
            List<ScanContour> rows = StableSort(
                orderedRows,
                CompareSyntheticRow);
            Dictionary<string, bool> assigned =
                new Dictionary<string, bool>();
            List<SyntheticGroupEntry> groups =
                new List<SyntheticGroupEntry>();
            Dictionary<string, BBox?> boxByHandle =
                new Dictionary<string, BBox?>();
            for (int index = 0; index < rows.Count; index++)
            {
                string handle = (rows[index].Handle ?? "")
                    .Trim().ToUpperInvariant();
                boxByHandle[handle] =
                    LabelsAndProbe.BBoxOf(rows[index]);
            }
            List<ScanContour> gridRows =
                new List<ScanContour>(rows);
            List<double> boxSizes = new List<double>();
            foreach (KeyValuePair<string, BBox?> entry
                in boxByHandle)
            {
                if (!entry.Value.HasValue)
                {
                    continue;
                }
                Size2D size = OptionsAndPieces._box_size(
                    entry.Value.Value);
                boxSizes.Add(Math.Max(size.Width, size.Height));
            }
            boxSizes.Sort();
            double medianSize = boxSizes.Count > 0
                ? boxSizes[boxSizes.Count / 2]
                : 200.0;
            double cellSize = Math.Max(
                100.0,
                Math.Min(2000.0, medianSize));
            SpatialAndGeometry.BBoxGrid grid =
                SpatialAndGeometry.BuildBBoxGrid(
                    gridRows, cellSize);
            Dictionary<string, int> rankByHandle =
                new Dictionary<string, int>();
            for (int index = 0; index < rows.Count; index++)
            {
                string handle = (rows[index].Handle ?? "")
                    .Trim().ToUpperInvariant();
                rankByHandle[handle] = index;
            }
            for (int rowIndex = 0;
                rowIndex < rows.Count;
                rowIndex++)
            {
                ScanContour row = rows[rowIndex];
                string h = (row.Handle ?? "")
                    .Trim().ToUpperInvariant();
                if (assigned.ContainsKey(h))
                {
                    continue;
                }
                assigned[h] = true;
                List<ScanContour> members =
                    new List<ScanContour>();
                members.Add(row);
                BBox? rowBox;
                if (!boxByHandle.TryGetValue(h, out rowBox))
                {
                    rowBox = null;
                }
                List<ScanContour> candidates;
                if (rowBox.HasValue)
                {
                    candidates =
                        SpatialAndGeometry.QueryBBoxGrid(
                            grid.Buckets,
                            grid.Large,
                            gridRows,
                            rowBox,
                            cellSize);
                    candidates = StableSort(
                        candidates,
                        delegate(ScanContour first,
                            ScanContour second)
                        {
                            int firstRank = rows.Count;
                            int secondRank = rows.Count;
                            rankByHandle.TryGetValue(
                                (first.Handle ?? "")
                                    .Trim().ToUpperInvariant(),
                                out firstRank);
                            rankByHandle.TryGetValue(
                                (second.Handle ?? "")
                                    .Trim().ToUpperInvariant(),
                                out secondRank);
                            return firstRank.CompareTo(
                                secondRank);
                        });
                }
                else
                {
                    candidates =
                        new List<ScanContour>(rows);
                }
                for (int candidateIndex = 0;
                    candidateIndex < candidates.Count;
                    candidateIndex++)
                {
                    ScanContour other =
                        candidates[candidateIndex];
                    string oh = (other.Handle ?? "")
                        .Trim().ToUpperInvariant();
                    if (assigned.ContainsKey(oh))
                    {
                        continue;
                    }
                    BBox? otherBox;
                    if (!boxByHandle.TryGetValue(
                            oh, out otherBox) ||
                        !otherBox.HasValue ||
                        !rowBox.HasValue)
                    {
                        continue;
                    }
                    if (!SpatialAndGeometry.BBoxContains(
                            rowBox, otherBox))
                    {
                        continue;
                    }
                    if (SpatialAndGeometry.ShapeContains(
                            row, other, vertices))
                    {
                        members.Add(other);
                        assigned[oh] = true;
                    }
                }
                List<BBox?> memberBoxes = new List<BBox?>();
                for (int index = 0;
                    index < members.Count;
                    index++)
                {
                    memberBoxes.Add(
                        LabelsAndProbe.BBoxOf(members[index]));
                }
                BBox? mbox =
                    LabelsAndProbe.BBoxUnion(memberBoxes);
                double x = mbox.HasValue ? mbox.Value.X0 : 0.0;
                double negY = mbox.HasValue
                    ? -mbox.Value.Y1
                    : 0.0;
                groups.Add(new SyntheticGroupEntry(
                    x, negY, h, members, mbox));
            }
            groups.Sort(delegate(
                SyntheticGroupEntry first,
                SyntheticGroupEntry second)
            {
                int compare = Math.Round(
                    first.X, 3).CompareTo(
                        Math.Round(second.X, 3));
                if (compare != 0)
                {
                    return compare;
                }
                compare = Math.Round(
                    first.NegY, 3).CompareTo(
                        Math.Round(second.NegY, 3));
                if (compare != 0)
                {
                    return compare;
                }
                return string.CompareOrdinal(
                    first.Handle, second.Handle);
            });
            List<AlignGroup> synthetic = new List<AlignGroup>();
            for (int index = 0; index < groups.Count; index++)
            {
                SyntheticGroupEntry entry = groups[index];
                string label = "件" +
                    (index + 1).ToString(
                        CultureInfo.InvariantCulture);
                ScanTextPart2 text = new ScanTextPart2();
                text.Handle = "";
                text.Synthetic = true;
                text.Label = label;
                text.Height = OptionsAndPieces.DEFAULT_LABEL_HEIGHT;
                AlignGroup group = new AlignGroup();
                group.Label = label;
                group.Text = text;
                group.Anchor = entry.Members[0];
                group.Members = entry.Members;
                group.BBox = entry.Box;
                group.MappingDistance = 0.0;
                synthetic.Add(group);
            }
            return synthetic;
        }

        // V2 Source: src/core/layout/packing_strategy.py:794-809 (_selection_box)
        public static BBox? _selection_box(
            IList<ScanContour> contours,
            ICollection<string> selected)
        {
            Dictionary<string, bool> selectedSet =
                new Dictionary<string, bool>();
            if (selected != null)
            {
                foreach (string handle in selected)
                {
                    selectedSet[handle] = true;
                }
            }
            List<BBox?> boxes = new List<BBox?>();
            if (contours != null)
            {
                for (int index = 0;
                    index < contours.Count;
                    index++)
                {
                    ScanContour row = contours[index];
                    string handle = (row.Handle ?? "")
                        .Trim().ToUpperInvariant();
                    if (!selectedSet.ContainsKey(handle))
                    {
                        continue;
                    }
                    BBox? box = LabelsAndProbe.BBoxOf(row);
                    if (box.HasValue)
                    {
                        boxes.Add(box);
                    }
                }
            }
            return LabelsAndProbe.RobustAnchorBox(boxes);
        }

    }
}
