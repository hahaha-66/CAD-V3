using System;
using System.Collections.Generic;
using System.Globalization;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class PackingStrategy
    {
        private sealed class SpotChoice
        {
            public BoardState Board;
            public LayoutPiece Variant;
            public double X;
            public int BaseBand;

            // V2 Source: src/core/layout/packing_strategy.py:119-179 (best_choice)
            public SpotChoice(
                BoardState board,
                LayoutPiece variant,
                double x,
                int baseBand)
            {
                Board = board;
                Variant = variant;
                X = x;
                BaseBand = baseBand;
            }
        }

        private sealed class CompactScore : IComparable<CompactScore>
        {
            public int BoardIndex;
            public SpotScore Spot;

            // V2 Source: src/core/layout/packing_strategy.py:153-168 (score tuple)
            public CompactScore(int boardIndex, SpotScore spot)
            {
                BoardIndex = boardIndex;
                Spot = spot;
            }

            // V2 Source: src/core/layout/packing_strategy.py:153-168 (score tuple)
            public int CompareTo(CompactScore other)
            {
                if (other == null)
                {
                    return 1;
                }
                int compare = BoardIndex.CompareTo(other.BoardIndex);
                if (compare != 0)
                {
                    return compare;
                }
                return Spot.CompareTo(other.Spot);
            }
        }

        // V2 Source: src/core/layout/packing_strategy.py:49-399 (_pack_compact_strategy)
        public static List<BoardState> _pack_compact_strategy(
            IList<LayoutPiece> pieces,
            double originLeft,
            double boardTop,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel,
            double step,
            Dictionary<string, List<Point2D>> vertices,
            Comparison<LayoutPiece> sortKey,
            double[] yieldState,
            LayoutProgressCallback progressCb,
            Dictionary<string, List<LayoutPiece>> variantCache,
            int startIndex,
            bool presorted,
            int lookaheadBoards)
        {
            lookaheadBoards = Math.Max(0, lookaheadBoards);
            if (variantCache == null)
            {
                variantCache =
                    new Dictionary<string, List<LayoutPiece>>();
            }
            double innerW = options.InnerW;
            bool allowFastReplicate =
                LayoutPart2.GetAllowCopyFastReplicate(options);
            bool useFailedCache = true;
            List<LayoutPiece> ordered = presorted
                ? new List<LayoutPiece>(pieces)
                : StableSortPieces(pieces, sortKey);
            Dictionary<string, int> remainingSourceCounts =
                new Dictionary<string, int>();
            for (int index = 0; index < ordered.Count; index++)
            {
                string skey = PackingBoard._piece_pian_source_key(
                    ordered[index], options);
                if (!string.IsNullOrEmpty(skey))
                {
                    int count;
                    remainingSourceCounts.TryGetValue(
                        skey, out count);
                    remainingSourceCounts[skey] = count + 1;
                }
            }
            List<BoardState> boards = new List<BoardState>();
            Dictionary<string, BoardState> tailBoardByKey =
                new Dictionary<string, BoardState>();
            Dictionary<string, int> maxFullCountByKey =
                new Dictionary<string, int>();

            int pieceIdx = 0;
            int totalPieces = ordered.Count;
            while (pieceIdx < totalPieces)
            {
                LayoutPiece candidate = ordered[pieceIdx];
                if ((pieceIdx & 3) == 0)
                {
                    PackingBoard._maybe_yield_gil(
                        yieldState,
                        progressCb,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "紧凑排版中：已排 {0}/{1} 件（当前 {2} 张板）…",
                            pieceIdx,
                            totalPieces,
                            boards.Count));
                }
                string sourceKey =
                    PackingBoard._piece_pian_source_key(
                        candidate, options) ?? "";
                bool isBBox =
                    candidate.ProfileKey != null &&
                    LayoutPart2.GetProfileKeyIsBBox(candidate);
                string failKey = FailKey(
                    PackingBoard._piece_geom_signature(candidate),
                    sourceKey,
                    isBBox,
                    true);
                List<LayoutPiece> variants =
                    PackingBoard._compact_orientations(
                        candidate,
                        vertices,
                        options,
                        step,
                        variantCache);
                double minThick = double.MaxValue;
                double minArea = double.MaxValue;
                for (int index = 0; index < variants.Count; index++)
                {
                    double thick = MaxBandThickness(variants[index]);
                    double area = ProfileArea(variants[index]);
                    if (thick < minThick)
                    {
                        minThick = thick;
                    }
                    if (area < minArea)
                    {
                        minArea = area;
                    }
                }
                if (variants.Count == 0)
                {
                    minThick = 0.0;
                    minArea = 0.0;
                }

                SpotChoice bestChoice = null;
                CompactScore bestScore = null;
                int? firstHitIdx = null;
                SpotChoice zeroChoice = null;
                CompactScore zeroScore = null;
                for (int boardIndex = 0;
                    boardIndex < boards.Count;
                    boardIndex++)
                {
                    if (firstHitIdx.HasValue &&
                        boardIndex >
                        firstHitIdx.Value + lookaheadBoards)
                    {
                        break;
                    }
                    BoardState board = boards[boardIndex];
                    if (!PackingBoard._board_accepts_piece_strict(
                            boards,
                            board,
                            candidate,
                            remainingSourceCounts,
                            options,
                            tailBoardByKey,
                            maxFullCountByKey))
                    {
                        continue;
                    }
                    if (useFailedCache &&
                        board.FailedGeomSigs.ContainsKey(failKey))
                    {
                        continue;
                    }
                    double maxFree = board.MaxFreeSpan.HasValue
                        ? board.MaxFreeSpan.Value
                        : 0.0;
                    if (maxFree + OptionsAndPieces.EPS < minThick)
                    {
                        if (useFailedCache)
                        {
                            board.FailedGeomSigs[failKey] = true;
                        }
                        continue;
                    }
                    double freeArea = board.FreeArea.HasValue
                        ? board.FreeArea.Value
                        : 0.0;
                    if (freeArea + OptionsAndPieces.EPS < minArea)
                    {
                        if (useFailedCache)
                        {
                            board.FailedGeomSigs[failKey] = true;
                        }
                        continue;
                    }
                    bool placedOnThisBoard = false;
                    for (int variantIndex = 0;
                        variantIndex < variants.Count;
                        variantIndex++)
                    {
                        LayoutPiece variant = variants[variantIndex];
                        PlacementSpot spot =
                            PlacementAndDilation._place_on_board(
                                board, variant, options, 0.0);
                        if (spot == null)
                        {
                            continue;
                        }
                        placedOnThisBoard = true;
                        SpotScore variantScore =
                            PackingBoard._variant_spot_score(
                                board, variant, spot);
                        CompactScore score = new CompactScore(
                            boardIndex, variantScore);
                        if (firstHitIdx.HasValue)
                        {
                            if (variantScore.DeltaUsed <= 0.0 &&
                                (zeroScore == null ||
                                 score.CompareTo(zeroScore) < 0))
                            {
                                zeroScore = score;
                                zeroChoice = new SpotChoice(
                                    board,
                                    variant,
                                    spot.X,
                                    spot.BaseBand);
                            }
                        }
                        else if (bestScore == null ||
                            score.CompareTo(bestScore) < 0)
                        {
                            bestScore = score;
                            bestChoice = new SpotChoice(
                                board,
                                variant,
                                spot.X,
                                spot.BaseBand);
                        }
                    }
                    if (!placedOnThisBoard && useFailedCache)
                    {
                        board.FailedGeomSigs[failKey] = true;
                    }
                    if (zeroChoice != null)
                    {
                        break;
                    }
                    if (bestScore != null && !firstHitIdx.HasValue)
                    {
                        if (lookaheadBoards <= 0 ||
                            bestScore.Spot.DeltaUsed <= 0.0)
                        {
                            break;
                        }
                        firstHitIdx = boardIndex;
                    }
                }
                if (zeroChoice != null)
                {
                    bestChoice = zeroChoice;
                }

                if (bestChoice == null)
                {
                    bool replicated = false;
                    if (allowFastReplicate &&
                        sourceKey.Length > 0)
                    {
                        BoardState prevBoard = null;
                        for (int boardIndex = boards.Count - 1;
                            boardIndex >= 0;
                            boardIndex--)
                        {
                            if (boards[boardIndex].PianSourceKey ==
                                sourceKey)
                            {
                                prevBoard = boards[boardIndex];
                                break;
                            }
                        }
                        if (prevBoard != null &&
                            LayoutPart2.GetRepeatCount(prevBoard) == 1 &&
                            prevBoard.Items != null &&
                            prevBoard.Items.Count > 0 &&
                            AllItemsSourceKey(
                                prevBoard, sourceKey, options))
                        {
                            int k = prevBoard.Items.Count;
                            int m = 0;
                            int scanIndex = pieceIdx;
                            while (scanIndex < totalPieces &&
                                (PackingBoard._piece_pian_source_key(
                                    ordered[scanIndex], options) ?? "") ==
                                    sourceKey)
                            {
                                m += 1;
                                scanIndex += 1;
                            }
                            if (k >= 1 && m >= k)
                            {
                                int extra = m / k;
                                LayoutPart2.SetRepeatCount(
                                    prevBoard,
                                    LayoutPart2.GetRepeatCount(prevBoard) +
                                    extra);
                                int consumed = extra * k;
                                int remaining = 0;
                                remainingSourceCounts.TryGetValue(
                                    sourceKey, out remaining);
                                remainingSourceCounts[sourceKey] =
                                    Math.Max(0, remaining - consumed);
                                pieceIdx += consumed;
                                replicated = true;
                            }
                        }
                    }
                    if (replicated)
                    {
                        continue;
                    }
                    int boardNumber =
                        startIndex + boards.Count + 1;
                    double left = originLeft +
                        (boardNumber - 1) *
                        (options.BoardW + options.BoardGap);
                    BoardState board = PackingBoard._init_board(
                        boardNumber,
                        left,
                        boardTop,
                        options,
                        bandCount,
                        kernel);
                    LayoutPiece bestVar = null;
                    PlacementSpot bestSpot = null;
                    SpotScore bestKey = null;
                    for (int variantIndex = 0;
                        variantIndex < variants.Count;
                        variantIndex++)
                    {
                        LayoutPiece variant = variants[variantIndex];
                        PlacementSpot spot =
                            PlacementAndDilation._place_on_board(
                                board, variant, options, 0.0);
                        if (spot == null)
                        {
                            continue;
                        }
                        SpotScore key =
                            PackingBoard._variant_spot_score(
                                board, variant, spot);
                        if (bestKey == null ||
                            key.CompareTo(bestKey) < 0)
                        {
                            bestKey = key;
                            bestVar = variant;
                            bestSpot = spot;
                        }
                    }
                    if (bestVar == null)
                    {
                        throw new InvalidOperationException(
                            "板材排版失败：切件无法放入空板");
                    }
                    PackingBoard._append_board_item(
                        board,
                        bestVar,
                        bestSpot.X,
                        bestSpot.BaseBand,
                        step,
                        options);
                    TrackTailBoard(
                        tailBoardByKey,
                        maxFullCountByKey,
                        board,
                        null);
                    boards.Add(board);
                }
                else
                {
                    BoardState board = bestChoice.Board;
                    string prevBkey = board.PianSourceKey;
                    PackingBoard._append_board_item(
                        board,
                        bestChoice.Variant,
                        bestChoice.X,
                        bestChoice.BaseBand,
                        step,
                        options);
                    TrackTailBoard(
                        tailBoardByKey,
                        maxFullCountByKey,
                        board,
                        prevBkey);
                }
                if (sourceKey.Length > 0)
                {
                    int count = 0;
                    remainingSourceCounts.TryGetValue(
                        sourceKey, out count);
                    remainingSourceCounts[sourceKey] =
                        Math.Max(0, count - 1);
                }
                pieceIdx += 1;
            }

            Comparison<LayoutPiece>[] tailAltOrders =
                new Comparison<LayoutPiece>[]
                {
                    CompareTailAlt1,
                    CompareTailAlt2,
                    CompareTailAlt3
                };
            while (boards.Count >= 2)
            {
                if (CancelRequested())
                {
                    break;
                }
                BoardState lastBoard = boards[boards.Count - 1];
                double lastUsed = lastBoard.LiveUsedWidth.HasValue
                    ? lastBoard.LiveUsedWidth.Value
                    : 0.0;
                if (lastUsed > innerW * 0.75)
                {
                    break;
                }
                BoardState prevBoard = boards[boards.Count - 2];
                if (PackingBoard.BoardHasPianItems(
                        prevBoard, options) ||
                    PackingBoard.BoardHasPianItems(
                        lastBoard, options) ||
                    LayoutPart2.GetRepeatCount(prevBoard) > 1 ||
                    LayoutPart2.GetRepeatCount(lastBoard) > 1)
                {
                    break;
                }
                List<LayoutPiece> tailPieces =
                    new List<LayoutPiece>();
                if (prevBoard.Items != null)
                {
                    for (int index = 0;
                        index < prevBoard.Items.Count;
                        index++)
                    {
                        tailPieces.Add(prevBoard.Items[index]);
                    }
                }
                if (lastBoard.Items != null)
                {
                    for (int index = 0;
                        index < lastBoard.Items.Count;
                        index++)
                    {
                        tailPieces.Add(lastBoard.Items[index]);
                    }
                }
                BoardState mergedBoard = null;
                for (int orderIndex = 0;
                    orderIndex < tailAltOrders.Length;
                    orderIndex++)
                {
                    PackingBoard._maybe_yield_gil(yieldState);
                    if (CancelRequested())
                    {
                        break;
                    }
                    BoardState tailBoard = PackingBoard._init_board(
                        startIndex + boards.Count - 1,
                        prevBoard.Box.X0,
                        boardTop,
                        options,
                        bandCount,
                        kernel);
                    bool ok = true;
                    List<LayoutPiece> sortedTail =
                        StableSortPieces(
                            tailPieces,
                            tailAltOrders[orderIndex]);
                    for (int pieceIndex = 0;
                        pieceIndex < sortedTail.Count;
                        pieceIndex++)
                    {
                        LayoutPiece tailPiece =
                            sortedTail[pieceIndex];
                        if (!PackingBoard._board_accepts_piece(
                                tailBoard, tailPiece, options))
                        {
                            ok = false;
                            break;
                        }
                        List<LayoutPiece> variants =
                            PackingBoard._compact_orientations(
                                tailPiece,
                                vertices,
                                options,
                                step,
                                variantCache);
                        double minThick = double.MaxValue;
                        double minArea = double.MaxValue;
                        for (int index = 0;
                            index < variants.Count;
                            index++)
                        {
                            double thick =
                                MaxBandThickness(variants[index]);
                            double area =
                                ProfileArea(variants[index]);
                            if (thick < minThick)
                            {
                                minThick = thick;
                            }
                            if (area < minArea)
                            {
                                minArea = area;
                            }
                        }
                        if (variants.Count == 0)
                        {
                            minThick = 0.0;
                            minArea = 0.0;
                        }
                        double maxFree =
                            tailBoard.MaxFreeSpan.HasValue
                            ? tailBoard.MaxFreeSpan.Value
                            : 0.0;
                        double freeArea =
                            tailBoard.FreeArea.HasValue
                            ? tailBoard.FreeArea.Value
                            : 0.0;
                        if (maxFree + OptionsAndPieces.EPS <
                                minThick ||
                            freeArea + OptionsAndPieces.EPS <
                                minArea)
                        {
                            ok = false;
                            break;
                        }
                        LayoutPiece bestV = null;
                        PlacementSpot bestS = null;
                        SpotScore bestVS = null;
                        for (int variantIndex = 0;
                            variantIndex < variants.Count;
                            variantIndex++)
                        {
                            LayoutPiece variant =
                                variants[variantIndex];
                            PlacementSpot spot =
                                PlacementAndDilation._place_on_board(
                                    tailBoard,
                                    variant,
                                    options,
                                    0.0);
                            if (spot == null)
                            {
                                continue;
                            }
                            SpotScore vs =
                                PackingBoard._variant_spot_score(
                                    tailBoard, variant, spot);
                            if (bestVS == null ||
                                vs.CompareTo(bestVS) < 0)
                            {
                                bestVS = vs;
                                bestS = spot;
                                bestV = variant;
                            }
                        }
                        if (bestV == null)
                        {
                            ok = false;
                            break;
                        }
                        PackingBoard._append_board_item(
                            tailBoard,
                            bestV,
                            bestS.X,
                            bestS.BaseBand,
                            step,
                            options);
                    }
                    if (ok)
                    {
                        mergedBoard = tailBoard;
                        break;
                    }
                }
                if (mergedBoard != null)
                {
                    boards[boards.Count - 2] = mergedBoard;
                    boards.RemoveAt(boards.Count - 1);
                }
                else
                {
                    break;
                }
            }

            if (boards.Count >= 3)
            {
                BoardState lastBoard = boards[boards.Count - 1];
                double lastUsed = lastBoard.LiveUsedWidth.HasValue
                    ? lastBoard.LiveUsedWidth.Value
                    : 0.0;
                bool anyBlocked = false;
                for (int index = boards.Count - 3;
                    index < boards.Count;
                    index++)
                {
                    if (PackingBoard.BoardHasPianItems(
                            boards[index], options) ||
                        LayoutPart2.GetRepeatCount(boards[index]) > 1)
                    {
                        anyBlocked = true;
                        break;
                    }
                }
                if (lastUsed < innerW * 0.65 && !anyBlocked)
                {
                    List<LayoutPiece> tail3 =
                        new List<LayoutPiece>();
                    for (int boardIndex = boards.Count - 3;
                        boardIndex < boards.Count;
                        boardIndex++)
                    {
                        BoardState board = boards[boardIndex];
                        if (board.Items == null)
                        {
                            continue;
                        }
                        for (int itemIndex = 0;
                            itemIndex < board.Items.Count;
                            itemIndex++)
                        {
                            tail3.Add(board.Items[itemIndex]);
                        }
                    }
                    for (int orderIndex = 0;
                        orderIndex < tailAltOrders.Length;
                        orderIndex++)
                    {
                        PackingBoard._maybe_yield_gil(yieldState);
                        if (CancelRequested())
                        {
                            break;
                        }
                        List<BoardState> repacked =
                            new List<BoardState>();
                        bool ok3 = true;
                        List<LayoutPiece> sortedTail3 =
                            StableSortPieces(
                                tail3,
                                tailAltOrders[orderIndex]);
                        for (int pieceIndex = 0;
                            pieceIndex < sortedTail3.Count;
                            pieceIndex++)
                        {
                            LayoutPiece tailPiece =
                                sortedTail3[pieceIndex];
                            List<LayoutPiece> variants =
                                PackingBoard._compact_orientations(
                                    tailPiece,
                                    vertices,
                                    options,
                                    step,
                                    variantCache);
                            double minThick = double.MaxValue;
                            double minArea = double.MaxValue;
                            for (int index = 0;
                                index < variants.Count;
                                index++)
                            {
                                double thick =
                                    MaxBandThickness(variants[index]);
                                double area =
                                    ProfileArea(variants[index]);
                                if (thick < minThick)
                                {
                                    minThick = thick;
                                }
                                if (area < minArea)
                                {
                                    minArea = area;
                                }
                            }
                            if (variants.Count == 0)
                            {
                                minThick = 0.0;
                                minArea = 0.0;
                            }
                            SpotChoice placed = null;
                            for (int repackIndex = 0;
                                repackIndex < repacked.Count;
                                repackIndex++)
                            {
                                BoardState rb =
                                    repacked[repackIndex];
                                if (!PackingBoard._board_accepts_piece(
                                        rb, tailPiece, options))
                                {
                                    continue;
                                }
                                double rbMaxFree =
                                    rb.MaxFreeSpan.HasValue
                                    ? rb.MaxFreeSpan.Value
                                    : 0.0;
                                double rbFreeArea =
                                    rb.FreeArea.HasValue
                                    ? rb.FreeArea.Value
                                    : 0.0;
                                if (rbMaxFree +
                                        OptionsAndPieces.EPS <
                                        minThick ||
                                    rbFreeArea +
                                        OptionsAndPieces.EPS <
                                        minArea)
                                {
                                    continue;
                                }
                                LayoutPiece bestV = null;
                                PlacementSpot bestS = null;
                                SpotScore bestVS = null;
                                for (int variantIndex = 0;
                                    variantIndex < variants.Count;
                                    variantIndex++)
                                {
                                    LayoutPiece variant =
                                        variants[variantIndex];
                                    PlacementSpot spot =
                                        PlacementAndDilation._place_on_board(
                                            rb,
                                            variant,
                                            options,
                                            0.0);
                                    if (spot == null)
                                    {
                                        continue;
                                    }
                                    SpotScore vs =
                                        PackingBoard._variant_spot_score(
                                            rb, variant, spot);
                                    if (bestVS == null ||
                                        vs.CompareTo(bestVS) < 0)
                                    {
                                        bestVS = vs;
                                        bestS = spot;
                                        bestV = variant;
                                    }
                                }
                                if (bestV != null)
                                {
                                    placed = new SpotChoice(
                                        rb,
                                        bestV,
                                        bestS.X,
                                        bestS.BaseBand);
                                    break;
                                }
                            }
                            if (placed == null)
                            {
                                if (repacked.Count >= 2)
                                {
                                    ok3 = false;
                                    break;
                                }
                                int bnum =
                                    startIndex + boards.Count - 3 +
                                    repacked.Count + 1;
                                double bleft = originLeft +
                                    (bnum - 1) *
                                    (options.BoardW + options.BoardGap);
                                BoardState nb =
                                    PackingBoard._init_board(
                                        bnum,
                                        bleft,
                                        boardTop,
                                        options,
                                        bandCount,
                                        kernel);
                                LayoutPiece bestV = null;
                                PlacementSpot bestS = null;
                                SpotScore bestVS = null;
                                for (int variantIndex = 0;
                                    variantIndex < variants.Count;
                                    variantIndex++)
                                {
                                    LayoutPiece variant =
                                        variants[variantIndex];
                                    PlacementSpot spot =
                                        PlacementAndDilation._place_on_board(
                                            nb,
                                            variant,
                                            options,
                                            0.0);
                                    if (spot == null)
                                    {
                                        continue;
                                    }
                                    SpotScore vs =
                                        PackingBoard._variant_spot_score(
                                            nb, variant, spot);
                                    if (bestVS == null ||
                                        vs.CompareTo(bestVS) < 0)
                                    {
                                        bestVS = vs;
                                        bestS = spot;
                                        bestV = variant;
                                    }
                                }
                                if (bestV == null)
                                {
                                    ok3 = false;
                                    break;
                                }
                                PackingBoard._append_board_item(
                                    nb,
                                    bestV,
                                    bestS.X,
                                    bestS.BaseBand,
                                    step,
                                    options);
                                repacked.Add(nb);
                            }
                            else
                            {
                                PackingBoard._append_board_item(
                                    placed.Board,
                                    placed.Variant,
                                    placed.X,
                                    placed.BaseBand,
                                    step,
                                    options);
                            }
                        }
                        if (ok3 && repacked.Count <= 2)
                        {
                            boards.RemoveAt(boards.Count - 1);
                            boards.RemoveAt(boards.Count - 1);
                            boards.RemoveAt(boards.Count - 1);
                            for (int index = 0;
                                index < repacked.Count;
                                index++)
                            {
                                boards.Add(repacked[index]);
                            }
                            break;
                        }
                    }
                }
            }
            return boards;
        }

        // V2 Source: src/core/layout/packing_strategy.py:402-455 (_finalize_board)
        public static void _finalize_board(
            BoardState board,
            IList<LayoutPiece> remaining,
            LayoutOptions options,
            bool skipLabels)
        {
            double innerLeft = board.InnerBox.X0;
            double innerW = options.InnerW;
            double usedWidth = 0.0;
            for (int index = 0; index < board.Items.Count; index++)
            {
                double right =
                    board.Items[index].ShapeTarget.X1 - innerLeft;
                if (right > usedWidth)
                {
                    usedWidth = right;
                }
            }
            board.UsedWidth = usedWidth;
            board.Fill = innerW > OptionsAndPieces.EPS
                ? usedWidth / innerW
                : 0.0;
            board.Leftover = innerW - usedWidth;
            board.RemainingCount = remaining == null
                ? 0
                : remaining.Count;
            double minWidth = 0.0;
            if (remaining != null && remaining.Count > 0)
            {
                minWidth = remaining[0].Width;
                for (int index = 1; index < remaining.Count; index++)
                {
                    if (remaining[index].Width < minWidth)
                    {
                        minWidth = remaining[index].Width;
                    }
                }
            }
            board.RemainingMinWidth = minWidth;
            if (remaining != null && remaining.Count > 0)
            {
                LayoutPiece next = remaining[0];
                board.NextPieceWidth =
                    OptionsAndPieces._as_float(next.Width, 0.0);
                board.NextPieceHeight =
                    OptionsAndPieces._as_float(next.Height, 0.0);
                board.NextPieceLabel = next.Label ?? "";
            }
            else
            {
                board.NextPieceWidth = 0.0;
                board.NextPieceHeight = 0.0;
                board.NextPieceLabel = "";
            }
            board.Strategy = options.PackMode ?? "";
            board.Occupancy = null;
            board.Frontier = null;
            board.FailedHandles = null;
            board.Forbidden = null;
            board.StepBands = null;
            board.StepBandSet = null;
            board.FailedGeomSigs = null;
            board.HasNonrect = false;
            board.MaxFreeSpan = null;
            board.TotalFreeLen = null;
            board.FreeArea = null;
            board.LiveUsedWidth = null;
            board.InnerW = null;
            board.Step = null;
            board.HasPockets = null;
            board.PocketBandCount = null;
            board.BandMaxFree = null;
            board.BandFreeLen = null;
            board.BandHasPocket = null;
            board.MinFrontier = null;
            board.MinFrontierBand = null;
            board.MinLegalCache = null;
            board.StateVersion = null;
            board.Kernel = null;
            for (int index = 0; index < board.Items.Count; index++)
            {
                LayoutPart2.SetCompactVariants(
                    board.Items[index], null);
            }
            if (!skipLabels)
            {
                List<BoardFooterLine> lines =
                    Labels._place_board_labels(
                        board,
                        options,
                        LayoutPart2.GetRepeatCount(board));
                LayoutPart2.SetFooterLineObjects(board, lines);
            }
        }

        // V2 Source: src/core/layout/packing_strategy.py:457-468 (_piece_has_real_label)
        public static bool _piece_has_real_label(LayoutPiece piece)
        {
            AlignGroup group = piece.Group;
            if (group != null)
            {
                ScanText text = group.Text;
                if (text != null)
                {
                    ScanTextPart2 syntheticText =
                        text as ScanTextPart2;
                    if (syntheticText != null &&
                        syntheticText.Synthetic)
                    {
                        return false;
                    }
                    if ((text.Handle ?? "").Trim().Length > 0)
                    {
                        return true;
                    }
                }
                if (group.Unlabeled)
                {
                    return false;
                }
            }
            return (piece.Label ?? "").Trim().Length > 0;
        }

        // V2 Source: src/core/layout/packing_strategy.py:49-399 (_pack_compact_strategy helper)
        private static string FailKey(
            string geom,
            string source,
            bool isBBox,
            bool compact)
        {
            string geomValue = geom ?? "";
            string sourceValue = source ?? "";
            return (compact ? "1" : "0") + "|" +
                (isBBox ? "1" : "0") + "|" +
                sourceValue.Length.ToString(
                    CultureInfo.InvariantCulture) + ":" +
                sourceValue + "|" +
                geomValue.Length.ToString(
                    CultureInfo.InvariantCulture) + ":" +
                geomValue;
        }

        // V2 Source: src/core/layout/packing_strategy.py:114-117 (variant profile minima)
        private static double MaxBandThickness(LayoutPiece variant)
        {
            PieceProfile profile = variant.Profile;
            return profile != null &&
                profile.MaxBandThickness.HasValue
                ? profile.MaxBandThickness.Value
                : 0.0;
        }

        // V2 Source: src/core/layout/packing_strategy.py:116-117 (variant profile minima)
        private static double ProfileArea(LayoutPiece variant)
        {
            PieceProfile profile = variant.Profile;
            return profile != null &&
                profile.ProfileArea.HasValue
                ? profile.ProfileArea.Value
                : 0.0;
        }

        // V2 Source: src/core/layout/packing_strategy.py:82-96 (_track_tail_board)
        private static void TrackTailBoard(
            Dictionary<string, BoardState> tailBoardByKey,
            Dictionary<string, int> maxFullCountByKey,
            BoardState targetBoard,
            string prevBkey)
        {
            string newBkey = targetBoard.PianSourceKey;
            if (string.IsNullOrEmpty(newBkey))
            {
                return;
            }
            BoardState curTail;
            bool hasCur = tailBoardByKey.TryGetValue(
                newBkey, out curTail);
            if (string.IsNullOrEmpty(prevBkey))
            {
                if (hasCur &&
                    !object.ReferenceEquals(
                        curTail, targetBoard))
                {
                    int cnt = curTail.Items == null
                        ? 0
                        : curTail.Items.Count;
                    int max;
                    if (!maxFullCountByKey.TryGetValue(
                            newBkey, out max))
                    {
                        max = -1;
                    }
                    if (cnt > max)
                    {
                        maxFullCountByKey[newBkey] = cnt;
                    }
                }
                tailBoardByKey[newBkey] = targetBoard;
            }
            else if (hasCur &&
                !object.ReferenceEquals(curTail, targetBoard))
            {
                int cnt = targetBoard.Items == null
                    ? 0
                    : targetBoard.Items.Count;
                int max;
                if (!maxFullCountByKey.TryGetValue(
                        newBkey, out max))
                {
                    max = -1;
                }
                if (cnt > max)
                {
                    maxFullCountByKey[newBkey] = cnt;
                }
            }
        }

        // V2 Source: src/core/layout/packing_strategy.py:189-193 (fast replicate guard)
        private static bool AllItemsSourceKey(
            BoardState board,
            string sourceKey,
            LayoutOptions options)
        {
            if (board.Items == null)
            {
                return true;
            }
            for (int index = 0; index < board.Items.Count; index++)
            {
                string key = PackingBoard._piece_pian_source_key(
                    board.Items[index], options) ?? "";
                if (key != sourceKey)
                {
                    return false;
                }
            }
            return true;
        }

        // V2 Source: src/cancel_state.py:24-25 (requested)
        private static bool CancelRequested()
        {
            return LayoutCancelBridge.IsCancelRequested();
        }

        // V2 Source: src/core/layout/packing_strategy.py:252-260 (tail_alt_orders)
        private static int CompareTailAlt1(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RoundEven(
                ProfileArea(second), 0).CompareTo(
                    RoundEven(ProfileArea(first), 0));
            if (compare != 0)
            {
                return compare;
            }
            double firstMax = Math.Max(first.Width, first.Height);
            double secondMax = Math.Max(second.Width, second.Height);
            return RoundEven(secondMax, 1).CompareTo(
                RoundEven(firstMax, 1));
        }

        // V2 Source: src/core/layout/packing_strategy.py:255-256 (tail_alt_orders)
        private static int CompareTailAlt2(
            LayoutPiece first,
            LayoutPiece second)
        {
            double firstMax = Math.Max(first.Width, first.Height);
            double secondMax = Math.Max(second.Width, second.Height);
            int compare = RoundEven(secondMax, 1).CompareTo(
                RoundEven(firstMax, 1));
            if (compare != 0)
            {
                return compare;
            }
            double firstArea = first.Width * first.Height;
            double secondArea = second.Width * second.Height;
            return RoundEven(secondArea, 0).CompareTo(
                RoundEven(firstArea, 0));
        }

        // V2 Source: src/core/layout/packing_strategy.py:257-259 (tail_alt_orders)
        private static int CompareTailAlt3(
            LayoutPiece first,
            LayoutPiece second)
        {
            int compare = RoundEven(second.Width, 1).CompareTo(
                RoundEven(first.Width, 1));
            if (compare != 0)
            {
                return compare;
            }
            compare = RoundEven(second.Height, 1).CompareTo(
                RoundEven(first.Height, 1));
            if (compare != 0)
            {
                return compare;
            }
            return RoundEven(
                ProfileArea(second), 0).CompareTo(
                    RoundEven(ProfileArea(first), 0));
        }

        // V2 Source: src/core/layout/packing_strategy.py:252-260 (tail_alt_orders)
        private static double RoundEven(double value, int digits)
        {
            return Math.Round(value, digits);
        }
    }
}
