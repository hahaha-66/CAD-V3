using System;
using System.Collections.Generic;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    internal static class TailRepackOps
    {
        private const double TIGHTEN_MIN_SAVING_MM = 5.0;
        private const double WASTE_DELTA_USED_BAND = 0.25;
        private const double WASTE_TIE_EPS = 25.0;
        private const double PROMOTION_BUDGET_SEC = 0.45;
        private const int PROMOTION_PREV_TOP_K = 3;

        private static double BoardUsedWidth(BoardState board)
        {
            if (board == null) return 0.0;
            if (board.LiveUsedWidth.HasValue) return board.LiveUsedWidth.Value;
            if (board.UsedWidth.HasValue) return board.UsedWidth.Value;
            return 0.0;
        }

        private static bool IsBoardProtected(BoardState board, LayoutOptions options)
        {
            if (board == null) return true;
            return PackingBoard.BoardHasPianItems(board, options) ||
                LayoutPart2.GetRepeatCount(board) > 1;
        }

        private static bool IsBetterSpotScore(
            BoardState board,
            LayoutPiece variant,
            PlacementSpot spot,
            SpotScore vs,
            ref double bestWaste,
            LayoutPiece bestVariant,
            PlacementSpot bestSpot,
            SpotScore bestVS)
        {
            double candWaste = CompactLayoutHeuristics.EstimateFrontierWasteDelta(
                board, variant, spot);
            if (bestVS == null)
            {
                bestWaste = candWaste;
                return true;
            }
            if (Math.Abs(vs.DeltaUsed - bestVS.DeltaUsed) <= WASTE_DELTA_USED_BAND)
            {
                if (bestVariant != null && bestSpot != null &&
                    candWaste < bestWaste - WASTE_TIE_EPS)
                {
                    bestWaste = candWaste;
                    return true;
                }
                if (bestVariant != null && bestSpot != null &&
                    bestWaste < candWaste - WASTE_TIE_EPS)
                {
                    return false;
                }
            }
            if (vs.CompareTo(bestVS) < 0)
            {
                bestWaste = candWaste;
                return true;
            }
            return false;
        }

        internal static bool IsBetterVariantScore(
            BoardState board,
            LayoutPiece variant,
            PlacementSpot spot,
            SpotScore vs,
            ref double bestWaste,
            SpotScore bestVS)
        {
            double candWaste = CompactLayoutHeuristics.EstimateFrontierWasteDelta(
                board, variant, spot);
            if (bestVS == null)
            {
                bestWaste = candWaste;
                return true;
            }
            if (Math.Abs(vs.DeltaUsed - bestVS.DeltaUsed) <= WASTE_DELTA_USED_BAND)
            {
                if (candWaste < bestWaste - WASTE_TIE_EPS)
                {
                    bestWaste = candWaste;
                    return true;
                }
                if (bestWaste < candWaste - WASTE_TIE_EPS)
                {
                    return false;
                }
            }
            if (vs.CompareTo(bestVS) < 0)
            {
                bestWaste = candWaste;
                return true;
            }
            return false;
        }

        private static bool BoardHasRoomForVariants(
            BoardState board,
            IList<LayoutPiece> variants,
            out double minThick,
            out double minArea)
        {
            minThick = double.MaxValue;
            minArea = double.MaxValue;
            for (int index = 0; index < variants.Count; index++)
            {
                double thick = PackingStrategy.MaxBandThickness(variants[index]);
                double area = PackingStrategy.ProfileArea(variants[index]);
                if (thick < minThick) minThick = thick;
                if (area < minArea) minArea = area;
            }
            if (variants.Count == 0)
            {
                minThick = 0.0;
                minArea = 0.0;
            }
            double maxFree = board.MaxFreeSpan.HasValue ? board.MaxFreeSpan.Value : 0.0;
            double freeArea = board.FreeArea.HasValue ? board.FreeArea.Value : 0.0;
            return maxFree + OptionsAndPieces.EPS >= minThick &&
                freeArea + OptionsAndPieces.EPS >= minArea;
        }

        private static bool TryPlaceOnSingleBoard(
            BoardState board,
            IList<LayoutPiece> variants,
            LayoutOptions options,
            out LayoutPiece bestVariant,
            out PlacementSpot bestSpot,
            out SpotScore bestScore)
        {
            bestVariant = null;
            bestSpot = null;
            bestScore = null;
            double bestWaste = 0.0;
            for (int vi = 0; vi < variants.Count; vi++)
            {
                LayoutPiece variant = variants[vi];
                PlacementSpot spot = PlacementAndDilation._place_on_board(
                    board, variant, options, 0.0, true);
                if (spot == null) continue;
                SpotScore vs = PackingBoard._variant_spot_score(board, variant, spot);
                if (IsBetterSpotScore(
                        board, variant, spot, vs,
                        ref bestWaste, bestVariant, bestSpot, bestScore))
                {
                    bestScore = vs;
                    bestSpot = spot;
                    bestVariant = variant;
                }
            }
            return bestVariant != null;
        }

        private static List<BoardState> TryPackPiecesIntoBoards(
            IList<LayoutPiece> pieces,
            Comparison<LayoutPiece> order,
            int maxBoards,
            int baseBoardNumber,
            double baseLeft,
            double boardTop,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel,
            double step,
            Dictionary<string, List<Point2D>> vertices,
            Dictionary<string, List<LayoutPiece>> variantCache)
        {
            List<BoardState> repacked = new List<BoardState>();
            List<LayoutPiece> sorted = PackingStrategy.StableSort(pieces, order);
            double stride = options.BoardW + options.BoardGap;
            for (int pi = 0; pi < sorted.Count; pi++)
            {
                LayoutPiece tp = sorted[pi];
                List<LayoutPiece> variants = PackingBoard._compact_orientations(
                    tp, vertices, options, step, variantCache);
                bool placed = false;
                for (int bi = 0; bi < repacked.Count; bi++)
                {
                    BoardState rb = repacked[bi];
                    if (!PackingBoard._board_accepts_piece(rb, tp, options))
                    {
                        continue;
                    }
                    double minThick;
                    double minArea;
                    if (!BoardHasRoomForVariants(rb, variants, out minThick, out minArea))
                    {
                        continue;
                    }
                    LayoutPiece bestV;
                    PlacementSpot bestS;
                    SpotScore bestVS;
                    if (TryPlaceOnSingleBoard(rb, variants, options, out bestV, out bestS, out bestVS))
                    {
                        PackingBoard._append_board_item(
                            rb, bestV, bestS.X, bestS.BaseBand, step, options);
                        placed = true;
                        break;
                    }
                }
                if (placed) continue;
                if (repacked.Count >= maxBoards)
                {
                    return null;
                }
                int bnum = baseBoardNumber + repacked.Count;
                double bleft = baseLeft + (double)repacked.Count * stride;
                BoardState nb = PackingBoard._init_board(
                    bnum, bleft, boardTop, options, bandCount, kernel, step);
                if (!PackingBoard._board_accepts_piece(nb, tp, options))
                {
                    return null;
                }
                LayoutPiece nv;
                PlacementSpot ns;
                SpotScore nvs;
                if (!TryPlaceOnSingleBoard(nb, variants, options, out nv, out ns, out nvs))
                {
                    return null;
                }
                PackingBoard._append_board_item(
                    nb, nv, ns.X, ns.BaseBand, step, options);
                repacked.Add(nb);
            }
            return repacked;
        }

        private static Comparison<LayoutPiece>[] BuildTailOrders()
        {
            return new Comparison<LayoutPiece>[]
            {
                CompactLayoutHeuristics.CompareConcavityFirst,
                PackingStrategy.CompareTailAlt1,
                PackingStrategy.CompareTailAlt2,
                PackingStrategy.CompareTailAlt3
            };
        }

        private static void CollectTailPieces(
            IList<BoardState> boards,
            int takeCount,
            List<LayoutPiece> target)
        {
            int start = boards.Count - takeCount;
            for (int bi = start; bi < boards.Count; bi++)
            {
                BoardState board = boards[bi];
                if (board == null || board.Items == null) continue;
                for (int ii = 0; ii < board.Items.Count; ii++)
                {
                    target.Add(board.Items[ii]);
                }
            }
        }

        private static void ReplaceTailBoards(
            List<BoardState> boards,
            int removeCount,
            IList<BoardState> replacement)
        {
            for (int i = 0; i < removeCount; i++)
            {
                boards.RemoveAt(boards.Count - 1);
            }
            for (int i = 0; i < replacement.Count; i++)
            {
                boards.Add(replacement[i]);
            }
        }

        private static double SumUsedWidths(IList<BoardState> boards)
        {
            double sum = 0.0;
            for (int i = 0; i < boards.Count; i++)
            {
                sum += BoardUsedWidth(boards[i]);
            }
            return sum;
        }

        public static void TryCompressTailTwoToOne(
            List<BoardState> boards,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel,
            double step,
            Dictionary<string, List<Point2D>> vertices,
            double[] yieldState,
            LayoutProgressCallback progressCb,
            Dictionary<string, List<LayoutPiece>> variantCache,
            double legacyWidthRatio,
            bool allowTwoBoardTighten)
        {
            if (boards == null || options == null) return;
            Comparison<LayoutPiece>[] tailOrders = BuildTailOrders();
            while (boards.Count >= 2)
            {
                if (PackingStrategy.CancelRequested()) break;
                BoardState prevBoard = boards[boards.Count - 2];
                BoardState lastBoard = boards[boards.Count - 1];
                if (IsBoardProtected(prevBoard, options) || IsBoardProtected(lastBoard, options))
                {
                    break;
                }
                if (legacyWidthRatio < 1.0 &&
                    !CompactLayoutHeuristics.CanAttemptTailMergeByArea(
                        boards, 2, options.InnerW, options.InnerH, legacyWidthRatio))
                {
                    break;
                }
                List<LayoutPiece> tailPieces = new List<LayoutPiece>();
                CollectTailPieces(boards, 2, tailPieces);
                int baseNum = prevBoard.Index;
                double baseLeft = prevBoard.Box.X0;
                double boardTop = prevBoard.Box.Y1;

                List<BoardState> mergedOne = null;
                for (int oi = 0; oi < tailOrders.Length; oi++)
                {
                    PackingBoard._maybe_yield_gil(yieldState);
                    if (PackingStrategy.CancelRequested()) break;
                    List<BoardState> cand = TryPackPiecesIntoBoards(
                        tailPieces, tailOrders[oi], 1,
                        baseNum, baseLeft, boardTop,
                        options, bandCount, kernel, step,
                        vertices, variantCache);
                    if (cand != null && cand.Count <= 1)
                    {
                        mergedOne = cand;
                        break;
                    }
                }
                if (mergedOne != null)
                {
                    ReplaceTailBoards(boards, 2, mergedOne);
                    continue;
                }
                if (!allowTwoBoardTighten || PackingStrategy.CancelRequested())
                {
                    break;
                }
                double origSum = BoardUsedWidth(prevBoard) + BoardUsedWidth(lastBoard);
                List<BoardState> bestTwo = null;
                double bestTwoSum = origSum;
                for (int oi = 0; oi < tailOrders.Length; oi++)
                {
                    PackingBoard._maybe_yield_gil(yieldState);
                    if (PackingStrategy.CancelRequested()) break;
                    List<BoardState> cand = TryPackPiecesIntoBoards(
                        tailPieces, tailOrders[oi], 2,
                        baseNum, baseLeft, boardTop,
                        options, bandCount, kernel, step,
                        vertices, variantCache);
                    if (cand == null) continue;
                    double candSum = SumUsedWidths(cand);
                    if (cand.Count < 2)
                    {
                        bestTwo = cand;
                        bestTwoSum = candSum;
                        break;
                    }
                    if (candSum < bestTwoSum)
                    {
                        bestTwo = cand;
                        bestTwoSum = candSum;
                    }
                }
                if (bestTwo != null && bestTwo.Count < 2)
                {
                    ReplaceTailBoards(boards, 2, bestTwo);
                    continue;
                }
                if (bestTwo != null && bestTwoSum + TIGHTEN_MIN_SAVING_MM < origSum)
                {
                    ReplaceTailBoards(boards, 2, bestTwo);
                }
                break;
            }
        }

        public static void TryCompressTailThreeToTwo(
            List<BoardState> boards,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel,
            double step,
            Dictionary<string, List<Point2D>> vertices,
            double[] yieldState,
            LayoutProgressCallback progressCb,
            Dictionary<string, List<LayoutPiece>> variantCache,
            double legacyWidthRatio)
        {
            if (boards == null || options == null || boards.Count < 3) return;
            for (int i = boards.Count - 3; i < boards.Count; i++)
            {
                if (IsBoardProtected(boards[i], options)) return;
            }
            if (legacyWidthRatio < 1.0 &&
                !CompactLayoutHeuristics.CanAttemptTailMergeByArea(
                    boards, 3, options.InnerW, options.InnerH, legacyWidthRatio))
            {
                return;
            }
            List<LayoutPiece> tailPieces = new List<LayoutPiece>();
            CollectTailPieces(boards, 3, tailPieces);
            BoardState firstBoard = boards[boards.Count - 3];
            int baseNum = firstBoard.Index;
            double baseLeft = firstBoard.Box.X0;
            double boardTop = firstBoard.Box.Y1;
            Comparison<LayoutPiece>[] tailOrders = BuildTailOrders();
            for (int oi = 0; oi < tailOrders.Length; oi++)
            {
                PackingBoard._maybe_yield_gil(yieldState);
                if (PackingStrategy.CancelRequested()) break;
                List<BoardState> repacked = TryPackPiecesIntoBoards(
                    tailPieces, tailOrders[oi], 2,
                    baseNum, baseLeft, boardTop,
                    options, bandCount, kernel, step,
                    vertices, variantCache);
                if (repacked != null && repacked.Count <= 2)
                {
                    ReplaceTailBoards(boards, 3, repacked);
                    if (repacked.Count == 2 && boards.Count >= 2)
                    {
                        TryCompressTailTwoToOne(
                            boards, options, bandCount, kernel, step,
                            vertices, yieldState, progressCb, variantCache,
                            legacyWidthRatio, true);
                    }
                    break;
                }
            }
        }

        private static string FirstMemberHandleUpper(LayoutPiece piece)
        {
            if (piece == null || piece.Members == null || piece.Members.Count == 0)
            {
                return "";
            }
            ScanContour first = piece.Members[0];
            if (first == null || first.Handle == null) return "";
            return first.Handle.Trim().ToUpperInvariant();
        }

        private static int FindMatchingOriginalIndex(
            IList<LayoutPiece> orderedPieces,
            bool[] used,
            LayoutPiece item)
        {
            if (item == null) return -1;
            string itemHandle = FirstMemberHandleUpper(item);
            if (item.Group != null)
            {
                for (int i = 0; i < orderedPieces.Count; i++)
                {
                    if (used[i]) continue;
                    LayoutPiece orig = orderedPieces[i];
                    if (object.ReferenceEquals(orig.Group, item.Group) &&
                        orig.ComponentIndex == item.ComponentIndex)
                    {
                        return i;
                    }
                }
            }
            if (itemHandle.Length > 0)
            {
                for (int i = 0; i < orderedPieces.Count; i++)
                {
                    if (used[i]) continue;
                    LayoutPiece orig = orderedPieces[i];
                    if (orig.ComponentIndex == item.ComponentIndex &&
                        FirstMemberHandleUpper(orig) == itemHandle)
                    {
                        return i;
                    }
                }
            }
            for (int i = 0; i < orderedPieces.Count; i++)
            {
                if (used[i]) continue;
                LayoutPiece orig = orderedPieces[i];
                if (orig.ComponentIndex == item.ComponentIndex &&
                    (orig.Label ?? "") == (item.Label ?? "") &&
                    Math.Abs(orig.SourceLeft - item.SourceLeft) <= 1.0e-3 &&
                    Math.Abs(orig.SourceTop - item.SourceTop) <= 1.0e-3)
                {
                    return i;
                }
            }
            return -1;
        }

        private static List<LayoutPiece> BuildPromotedOrder(
            IList<LayoutPiece> orderedPieces,
            IList<LayoutPiece> promotedItems,
            Comparison<LayoutPiece> promotedSort,
            Comparison<LayoutPiece> remainingSort)
        {
            bool[] used = new bool[orderedPieces.Count];
            List<LayoutPiece> promoted = new List<LayoutPiece>();
            for (int i = 0; i < promotedItems.Count; i++)
            {
                int idx = FindMatchingOriginalIndex(orderedPieces, used, promotedItems[i]);
                if (idx >= 0)
                {
                    used[idx] = true;
                    promoted.Add(orderedPieces[idx]);
                }
            }
            if (promoted.Count == 0) return null;
            List<LayoutPiece> rest = new List<LayoutPiece>();
            for (int i = 0; i < orderedPieces.Count; i++)
            {
                if (!used[i]) rest.Add(orderedPieces[i]);
            }
            List<LayoutPiece> sortedPromoted = promotedSort != null
                ? PackingStrategy.StableSort(promoted, promotedSort)
                : promoted;
            List<LayoutPiece> sortedRest = remainingSort != null
                ? PackingStrategy.StableSort(rest, remainingSort)
                : rest;
            List<LayoutPiece> result = new List<LayoutPiece>(orderedPieces.Count);
            result.AddRange(sortedPromoted);
            result.AddRange(sortedRest);
            return result.Count == orderedPieces.Count ? result : null;
        }

        private static int CompareProfileAreaDesc(LayoutPiece a, LayoutPiece b)
        {
            double aa = PackingStrategy.ProfileArea(a);
            double ab = PackingStrategy.ProfileArea(b);
            int cmp = Math.Round(ab, 0).CompareTo(Math.Round(aa, 0));
            if (cmp != 0) return cmp;
            return PackingStrategy.CompareTailAlt2(a, b);
        }

        private static int CompareConcavityAndAreaDesc(LayoutPiece a, LayoutPiece b)
        {
            double pa = PackingStrategy.ProfileArea(a);
            double pb = PackingStrategy.ProfileArea(b);
            double ca = Math.Max(0.0, a.Width * a.Height - pa);
            double cb = Math.Max(0.0, b.Width * b.Height - pb);
            int cmp = Math.Round(cb / 10.0, 0).CompareTo(Math.Round(ca / 10.0, 0));
            if (cmp != 0) return cmp;
            return Math.Round(pb, 0).CompareTo(Math.Round(pa, 0));
        }

        public static List<BoardState> TryOverflowPromotionRepack(
            List<BoardState> bestBoards,
            IList<LayoutPiece> orderedPieces,
            double originLeft,
            double boardTop,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel,
            double step,
            Dictionary<string, List<Point2D>> vertices,
            double[] yieldState,
            LayoutProgressCallback progressCb,
            Dictionary<string, List<LayoutPiece>> variantCache)
        {
            if (bestBoards == null || bestBoards.Count < 2 ||
                orderedPieces == null || orderedPieces.Count < 2 ||
                options == null)
            {
                return bestBoards;
            }
            BoardState lastBoard = bestBoards[bestBoards.Count - 1];
            if (IsBoardProtected(lastBoard, options) ||
                lastBoard.Items == null || lastBoard.Items.Count == 0)
            {
                return bestBoards;
            }
            double deadline = PackingStrategy.NowSeconds() + PROMOTION_BUDGET_SEC;
            PackingStrategy.BoardRank bestRank = PackingStrategy.ComputeBoardRank(bestBoards);

            List<List<LayoutPiece>> candidates = new List<List<LayoutPiece>>();
            List<LayoutPiece> lastItems = new List<LayoutPiece>();
            for (int i = 0; i < lastBoard.Items.Count; i++)
            {
                lastItems.Add(lastBoard.Items[i]);
            }
            List<LayoutPiece> seq1 = BuildPromotedOrder(
                orderedPieces, lastItems,
                CompareProfileAreaDesc,
                CompactLayoutHeuristics.CompareConcavityFirst);
            if (seq1 != null) candidates.Add(seq1);

            BoardState prevBoard = bestBoards[bestBoards.Count - 2];
            if (!IsBoardProtected(prevBoard, options) &&
                prevBoard.Items != null && prevBoard.Items.Count > 0)
            {
                List<LayoutPiece> prevCopy = new List<LayoutPiece>();
                for (int i = 0; i < prevBoard.Items.Count; i++)
                {
                    prevCopy.Add(prevBoard.Items[i]);
                }
                List<LayoutPiece> prevSorted = PackingStrategy.StableSort(
                    prevCopy, CompareConcavityAndAreaDesc);
                List<LayoutPiece> promoted2 = new List<LayoutPiece>(lastItems);
                int take = Math.Min(PROMOTION_PREV_TOP_K, prevSorted.Count);
                for (int i = 0; i < take; i++)
                {
                    promoted2.Add(prevSorted[i]);
                }
                List<LayoutPiece> seq2 = BuildPromotedOrder(
                    orderedPieces, promoted2,
                    CompareConcavityAndAreaDesc,
                    PackingStrategy.CompareHeightArea);
                if (seq2 != null) candidates.Add(seq2);
            }

            List<BoardState> currentBest = bestBoards;
            for (int ci = 0; ci < candidates.Count; ci++)
            {
                if (PackingStrategy.CancelRequested() ||
                    PackingStrategy.NowSeconds() >= deadline)
                {
                    break;
                }
                List<BoardState> altBoards = PackingStrategy._pack_compact_strategy(
                    candidates[ci], originLeft, boardTop, options,
                    bandCount, kernel, step, vertices, null,
                    yieldState, progressCb, variantCache,
                    0, true, OptionsAndPieces.COMPACT_LOOKAHEAD_BOARDS);
                if (altBoards == null || altBoards.Count == 0) continue;
                PackingStrategy.BoardRank altRank =
                    PackingStrategy.ComputeBoardRank(altBoards);
                if (altRank.CompareTo(bestRank) < 0)
                {
                    bestRank = altRank;
                    currentBest = altBoards;
                }
            }
            return currentBest;
        }
    }
}
