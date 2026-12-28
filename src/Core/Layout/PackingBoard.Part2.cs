using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class PackingBoard
    {
        private sealed class PassRank : IComparable<PassRank>
        {
            public List<double> Values;

            public PassRank()
            {
                Values = new List<double>();
            }

            public PassRank Add(double value)
            {
                Values.Add(value);
                return this;
            }

            public int CompareTo(PassRank other)
            {
                if (other == null)
                {
                    return 1;
                }
                int count = Math.Min(
                    Values.Count, other.Values.Count);
                for (int index = 0; index < count; index++)
                {
                    int compare =
                        Values[index].CompareTo(other.Values[index]);
                    if (compare != 0)
                    {
                        return compare;
                    }
                }
                return Values.Count.CompareTo(other.Values.Count);
            }
        }

        private static double NowSeconds()
        {
            return (double)DateTime.UtcNow.Ticks /
                (double)TimeSpan.TicksPerSecond;
        }

        // V2 Source: src/core/layout/labels.py:897-909 (_board_has_pian_items)
        public static bool BoardHasPianItems(
            BoardState board,
            LayoutOptions options)
        {
            string[] features =
                OptionsAndPieces._layout_pian_features(options);
            if (board == null || board.Items == null)
            {
                return false;
            }
            for (int index = 0;
                index < board.Items.Count;
                index++)
            {
                BoardItem item = board.Items[index];
                if (LayoutPart2.GetPianExpanded(item) ||
                    !string.IsNullOrEmpty(
                        LayoutPart2.GetPianSourceKey(item)))
                {
                    return true;
                }
                if (OptionsAndPieces._parse_pian_count(
                    LayoutPart2.GetPianSourceLabel(item),
                    features).HasValue)
                {
                    return true;
                }
                if (OptionsAndPieces._parse_pian_count(
                    item.Label, features).HasValue)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/core/layout/labels.py:605-615 (_estimate_text_width_units)
        public static double _estimate_text_width_units(string text)
        {
            double units = 0.0;
            string value = text ?? "";
            for (int index = 0; index < value.Length; index++)
            {
                char ch = value[index];
                if ((int)ch > 127)
                {
                    units += 1.05;
                }
                else if (ch == ' ' || ch == '/' || ch == '-' ||
                    ch == '.' || ch == '1' || ch == 'I' ||
                    ch == 'i' || ch == 'l')
                {
                    units += 0.45;
                }
                else
                {
                    units += 0.65;
                }
            }
            return Math.Max(0.6, units);
        }

        // V2 Source: src/core/layout/labels.py:911-951 (_build_board_footer_lines)
        public static List<BoardFooterLine> BuildBoardFooterLines(
            BoardState board,
            LayoutOptions options)
        {
            List<BoardFooterLine> lines =
                new List<BoardFooterLine>();
            int repeatCount = LayoutPart2.GetRepeatCount(board);
            bool hasCopy = BoardHasPianItems(board, options);
            string quantityText =
                (options.Quantity ?? "").Trim();
            if (hasCopy)
            {
                quantityText = (repeatCount > 1
                    ? repeatCount
                    : 1).ToString(CultureInfo.InvariantCulture);
            }
            List<string[]> rawLines = new List<string[]>();
            rawLines.Add(new string[]
            {
                "material", (options.Material ?? "").Trim()
            });
            rawLines.Add(new string[] { "quantity", quantityText });
            rawLines.Add(new string[]
            {
                "customer", (options.Customer ?? "").Trim()
            });
            List<string[]> active = new List<string[]>();
            for (int index = 0; index < rawLines.Count; index++)
            {
                if (rawLines[index][1].Length > 0)
                {
                    active.Add(rawLines[index]);
                }
            }
            if (hasCopy && repeatCount > 1)
            {
                active.Add(new string[]
                {
                    "repeat",
                    "重复: " +
                    repeatCount.ToString(CultureInfo.InvariantCulture) +
                    "套"
                });
            }
            if (active.Count == 0)
            {
                board.FooterLines = new List<string>();
                return lines;
            }
            BBox box = board.Box;
            double boardW = Math.Max(100.0, box.X1 - box.X0);
            double maxLineW = boardW * 0.92;
            double cx = (box.X0 + box.X1) / 2.0;
            double baseH = Math.Max(
                60.0, Math.Min(180.0, boardW * 0.11));
            double topGap = Math.Max(
                options.LabelGap, baseH * 0.35);
            double y = box.Y0 - topGap;
            board.FooterLines = new List<string>();
            for (int index = 0; index < active.Count; index++)
            {
                string kind = active[index][0];
                string text = active[index][1];
                double estUnits = _estimate_text_width_units(text);
                double lineH = baseH;
                if (estUnits * lineH > maxLineW)
                {
                    lineH = Math.Max(24.0, maxLineW / estUnits);
                }
                lines.Add(new BoardFooterLine(
                    kind, text, cx, y, lineH, maxLineW, 7));
                board.FooterLines.Add(text);
                y -= lineH + Math.Max(18.0, lineH * 0.35);
            }
            return lines;
        }

        // V2 Source: src/core/layout/packing_board.py:388-401 (_maybe_yield_gil)
        public static void _maybe_yield_gil(
            double[] state,
            LayoutProgressCallback progressCb,
            string message)
        {
            double now = NowSeconds();
            if (state == null)
            {
                state = new double[] { now, 0.0 };
            }
            if (state[0] == 0.0)
            {
                state[0] = now;
            }
            if (now - state[0] >= 0.025)
            {
                state[0] = now;
                Thread.Sleep(0);
            }
            if (progressCb != null &&
                !string.IsNullOrEmpty(message) &&
                now - state[1] >= 0.35)
            {
                state[1] = now;
                try
                {
                    progressCb(message);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(
                        "progress_cb failed: " + ex.Message);
                }
            }
        }

        // V2 Source: src/core/layout/packing_board.py:388-401 (_maybe_yield_gil defaults)
        public static void _maybe_yield_gil(double[] state)
        {
            _maybe_yield_gil(state, null, null);
        }

        // V2 Source: src/core/layout/packing_board.py:404-411 (_piece_pian_source_key)
        public static string _piece_pian_source_key(
            LayoutPiece piece,
            LayoutOptions options)
        {
            string existingKey =
                LayoutPart2.GetPianSourceKey(piece);
            if (!string.IsNullOrEmpty(existingKey))
            {
                return existingKey;
            }
            string[] features =
                OptionsAndPieces._layout_pian_features(options);
            if (!OptionsAndPieces._parse_pian_count(
                piece.Label, features).HasValue)
            {
                return null;
            }
            return OptionsAndPieces._pian_source_key(piece);
        }

        // V2 Source: src/core/layout/packing_board.py:414-422 (_board_accepts_piece)
        public static bool _board_accepts_piece(
            BoardState board,
            LayoutPiece piece,
            LayoutOptions options)
        {
            string sourceKey =
                _piece_pian_source_key(piece, options);
            if (string.IsNullOrEmpty(sourceKey))
            {
                return true;
            }
            string boardKey = board.PianSourceKey;
            if (!string.IsNullOrEmpty(boardKey))
            {
                return boardKey == sourceKey &&
                    LayoutPart2.GetRepeatCount(board) == 1;
            }
            return board.Items == null || board.Items.Count == 0;
        }

        // V2 Source: src/core/layout/packing_board.py:425-466 (_board_accepts_piece_strict)
        public static bool _board_accepts_piece_strict(
            IList<BoardState> boards,
            BoardState board,
            LayoutPiece piece,
            Dictionary<string, int> remainingSourceCounts,
            LayoutOptions options,
            Dictionary<string, BoardState> tailBoardByKey,
            Dictionary<string, int> maxFullCountByKey)
        {
            string sourceKey =
                _piece_pian_source_key(piece, options);
            if (!string.IsNullOrEmpty(sourceKey))
            {
                string boardKey = board.PianSourceKey;
                if (!string.IsNullOrEmpty(boardKey))
                {
                    return boardKey == sourceKey &&
                        LayoutPart2.GetRepeatCount(board) == 1;
                }
                return board.Items == null || board.Items.Count == 0;
            }
            string bkey = board.PianSourceKey;
            if (string.IsNullOrEmpty(bkey))
            {
                return true;
            }
            int remaining = 0;
            remainingSourceCounts.TryGetValue(bkey, out remaining);
            if (remaining > 0)
            {
                return false;
            }
            if (LayoutPart2.GetRepeatCount(board) != 1)
            {
                return false;
            }
            if (tailBoardByKey != null)
            {
                BoardState tail;
                if (!tailBoardByKey.TryGetValue(bkey, out tail) ||
                    !object.ReferenceEquals(tail, board))
                {
                    return false;
                }
                if (maxFullCountByKey != null)
                {
                    int maxFull;
                    if (!maxFullCountByKey.TryGetValue(
                        bkey, out maxFull))
                    {
                        return true;
                    }
                    return board.Items.Count < maxFull;
                }
                List<BoardState> sameKey =
                    SameKeyBoards(boards, bkey);
                if (sameKey.Count == 1)
                {
                    return true;
                }
                int maxFullCount = 0;
                for (int index = 0;
                    index < sameKey.Count - 1;
                    index++)
                {
                    int count = sameKey[index].Items.Count;
                    if (count > maxFullCount)
                    {
                        maxFullCount = count;
                    }
                }
                return board.Items.Count < maxFullCount;
            }
            List<BoardState> sameKeyBoards =
                SameKeyBoards(boards, bkey);
            if (sameKeyBoards.Count == 0 ||
                !object.ReferenceEquals(
                    sameKeyBoards[sameKeyBoards.Count - 1], board))
            {
                return false;
            }
            if (sameKeyBoards.Count == 1)
            {
                return true;
            }
            int maxFullCountLast = 0;
            for (int index = 0;
                index < sameKeyBoards.Count - 1;
                index++)
            {
                int count = sameKeyBoards[index].Items.Count;
                if (count > maxFullCountLast)
                {
                    maxFullCountLast = count;
                }
            }
            return board.Items.Count < maxFullCountLast;
        }

        private static List<BoardState> SameKeyBoards(
            IList<BoardState> boards,
            string bkey)
        {
            List<BoardState> result = new List<BoardState>();
            for (int index = 0; index < boards.Count; index++)
            {
                if (boards[index].PianSourceKey == bkey)
                {
                    result.Add(boards[index]);
                }
            }
            return result;
        }

        // V2 Source: src/core/layout/packing_board.py:469-479 (_variant_spot_score)
        public static SpotScore _variant_spot_score(
            BoardState board,
            LayoutPiece variant,
            PlacementSpot spot)
        {
            double curUsed = board.LiveUsedWidth.HasValue
                ? board.LiveUsedWidth.Value
                : 0.0;
            double x = spot.X;
            double right = x + variant.Width;
            double newUsed = curUsed >= right ? curUsed : right;
            double deltaUsed = newUsed - curUsed;
            if (deltaUsed < 0.0)
            {
                deltaUsed = 0.0;
            }
            return new SpotScore(
                RoundEven(deltaUsed, 2),
                RoundEven(newUsed, 2),
                RoundEven(x, 2),
                -variant.Height);
        }

        private static BoardItem CloneAsBoardItem(LayoutPiece piece)
        {
            BoardItemPart2 item = new BoardItemPart2();
            LayoutPart2.CopyPieceFields(piece, item);
            item.PianExpanded =
                LayoutPart2.GetPianExpanded(piece);
            item.PianSourceLabel =
                LayoutPart2.GetPianSourceLabel(piece);
            item.PianSourceKey =
                LayoutPart2.GetPianSourceKey(piece);
            item.CompactVariants =
                LayoutPart2.GetCompactVariants(piece);
            item.GeomSignature =
                LayoutPart2.GetGeomSignature(piece);
            item.GeomSignatureProfile =
                LayoutPart2.GetGeomSignatureProfile(piece);
            item.ProfileKeyIsBBox =
                LayoutPart2.GetProfileKeyIsBBox(piece);
            return item;
        }

        // V2 Source: src/core/layout/packing_board.py:482-511 (_append_board_item)
        public static BoardItem _append_board_item(
            BoardState board,
            LayoutPiece piece,
            double x,
            int baseBand,
            double step,
            LayoutOptions options)
        {
            double innerLeft = board.InnerBox.X0;
            double innerBottom = board.InnerBox.Y0;
            BBox shapeBox = new BBox(
                innerLeft + x,
                innerBottom + baseBand * step,
                innerLeft + x + piece.Width,
                innerBottom + baseBand * step + piece.Height);
            Point2D targetCenter =
                OptionsAndPieces._box_center(shapeBox);
            BoardItem item = CloneAsBoardItem(piece);
            string sourceKey =
                _piece_pian_source_key(piece, options);
            if (!string.IsNullOrEmpty(sourceKey))
            {
                LayoutPart2.SetPianSourceKey(item, sourceKey);
                if (string.IsNullOrEmpty(board.PianSourceKey))
                {
                    board.PianSourceKey = sourceKey;
                }
            }
            LayoutPart2.SetCompactVariants(item, null);
            item.Plate = board.Index;
            item.Row = 1;
            item.SlotBox = shapeBox;
            item.ShapeTarget = shapeBox;
            item.ShapeDx = targetCenter.X -
                piece.RotatedCenter.X;
            item.ShapeDy = targetCenter.Y -
                piece.RotatedCenter.Y;
            item.ProfileBase = baseBand;
            board.Items.Add(item);
            PlacementAndDilation._mark_board(
                board, piece, x, baseBand);
            return item;
        }

        private static string FailKey(
            string geomSig,
            string sourceKey,
            bool isBBox,
            bool compactMode)
        {
            return geomSig + "\u001f" +
                (sourceKey ?? "") + "\u001f" +
                (isBBox ? "1" : "0") + "\u001f" +
                (compactMode ? "1" : "0");
        }

        // V2 Source: src/core/layout/packing_board.py:514-628 (_pack_board_pass)
        public static int _pack_board_pass(
            List<LayoutPiece> remaining,
            BoardState board,
            LayoutOptions options,
            double step,
            bool compactMode,
            Dictionary<string, List<Point2D>> vertices,
            double[] yieldState,
            LayoutProgressCallback progressCb,
            bool strictOrder,
            Dictionary<string, List<LayoutPiece>> variantCache)
        {
            int placed = 0;
            if (yieldState == null)
            {
                yieldState = new double[]
                {
                    NowSeconds(), 0.0
                };
            }
            bool useFailedCache = true;
            Dictionary<string, int> remainingSourceCounts =
                new Dictionary<string, int>();
            for (int index = 0; index < remaining.Count; index++)
            {
                string skey = _piece_pian_source_key(
                    remaining[index], options);
                if (!string.IsNullOrEmpty(skey))
                {
                    int count = 0;
                    remainingSourceCounts.TryGetValue(
                        skey, out count);
                    remainingSourceCounts[skey] = count + 1;
                }
            }
            while (remaining.Count > 0)
            {
                _maybe_yield_gil(
                    yieldState,
                    progressCb,
                    "排版规划中：第 " +
                    board.Index.ToString(
                        CultureInfo.InvariantCulture) +
                    " 张板，剩余 " +
                    remaining.Count.ToString(
                        CultureInfo.InvariantCulture) +
                    " 件…");
                int chosenIndex = -1;
                PlacementSpot chosenSpot = null;
                LayoutPiece chosenVariant = null;
                string chosenSourceKey = "";
                PassRank bestRank = null;
                bool blockedOrder = false;
                Dictionary<string, bool> passGeomSeen =
                    new Dictionary<string, bool>();
                string boardSourceKey = board.PianSourceKey;
                for (int index = 0;
                    index < remaining.Count;
                    index++)
                {
                    if ((index & 7) == 0)
                    {
                        _maybe_yield_gil(yieldState);
                    }
                    LayoutPiece candidate = remaining[index];
                    string sourceKey =
                        _piece_pian_source_key(
                            candidate, options) ?? "";
                    bool accepted = _board_accepts_piece(
                        board, candidate, options);
                    int remainingForBoard = 0;
                    if (!string.IsNullOrEmpty(boardSourceKey))
                    {
                        remainingSourceCounts.TryGetValue(
                            boardSourceKey, out remainingForBoard);
                    }
                    if (accepted &&
                        sourceKey.Length == 0 &&
                        !string.IsNullOrEmpty(boardSourceKey) &&
                        remainingForBoard > 0)
                    {
                        accepted = false;
                    }
                    if (!accepted)
                    {
                        if (strictOrder && index == 0)
                        {
                            blockedOrder = true;
                            break;
                        }
                        continue;
                    }
                    bool isBBox =
                        LayoutPart2.GetProfileKeyIsBBox(candidate);
                    string geomSig =
                        _piece_geom_signature(candidate);
                    string failKey = FailKey(
                        geomSig,
                        sourceKey,
                        isBBox,
                        compactMode);
                    if (useFailedCache &&
                        board.FailedHandles.ContainsKey(failKey))
                    {
                        continue;
                    }
                    if (passGeomSeen.ContainsKey(failKey))
                    {
                        continue;
                    }
                    passGeomSeen[failKey] = true;
                    List<LayoutPiece> variants;
                    if (compactMode)
                    {
                        variants = _compact_orientations(
                            candidate,
                            vertices,
                            options,
                            step,
                            variantCache);
                    }
                    else
                    {
                        variants = new List<LayoutPiece>();
                        variants.Add(candidate);
                    }
                    PlacementSpot bestVarSpot = null;
                    LayoutPiece bestVar = null;
                    SpotScore bestVarScore = null;
                    for (int variantIndex = 0;
                        variantIndex < variants.Count;
                        variantIndex++)
                    {
                        LayoutPiece variant =
                            variants[variantIndex];
                        PlacementSpot spot =
                            PlacementAndDilation._place_on_board(
                                board, variant, options, 0.0);
                        if (spot == null)
                        {
                            continue;
                        }
                        SpotScore vScore =
                            _variant_spot_score(
                                board, variant, spot);
                        if (bestVarScore == null ||
                            vScore.CompareTo(bestVarScore) < 0)
                        {
                            bestVarScore = vScore;
                            bestVarSpot = spot;
                            bestVar = variant;
                        }
                    }
                    if (bestVarSpot == null)
                    {
                        if (useFailedCache)
                        {
                            board.FailedHandles[failKey] = true;
                        }
                        if (strictOrder && index == 0)
                        {
                            break;
                        }
                        continue;
                    }
                    if ((!compactMode || strictOrder) &&
                        index == 0)
                    {
                        chosenIndex = index;
                        chosenSpot = bestVarSpot;
                        chosenVariant = bestVar;
                        chosenSourceKey = sourceKey;
                        break;
                    }
                    double curUsed = board.LiveUsedWidth.HasValue
                        ? board.LiveUsedWidth.Value
                        : 0.0;
                    PassRank rank = new PassRank();
                    if (curUsed <= OptionsAndPieces.EPS)
                    {
                        rank.Add(-RoundEven(
                            bestVar.Height * bestVar.Width, 0));
                        rank.Add(-RoundEven(
                            bestVar.Height, 1));
                        rank.Add(-RoundEven(
                            bestVar.Width, 1));
                        rank.Add(index);
                    }
                    else
                    {
                        rank.Add(RoundEven(
                            bestVarSpot.X, 2));
                        rank.Add(bestVarScore.DeltaUsed);
                        rank.Add(-bestVar.Height);
                        rank.Add(-bestVar.Width);
                        rank.Add(index);
                    }
                    if (bestRank == null ||
                        rank.CompareTo(bestRank) < 0)
                    {
                        bestRank = rank;
                        chosenIndex = index;
                        chosenSpot = bestVarSpot;
                        chosenVariant = bestVar;
                        chosenSourceKey = sourceKey;
                    }
                }
                if (blockedOrder || chosenIndex < 0)
                {
                    break;
                }
                remaining.RemoveAt(chosenIndex);
                if (!string.IsNullOrEmpty(chosenSourceKey))
                {
                    int count = 0;
                    remainingSourceCounts.TryGetValue(
                        chosenSourceKey, out count);
                    remainingSourceCounts[chosenSourceKey] =
                        Math.Max(0, count - 1);
                }
                _append_board_item(
                    board,
                    chosenVariant,
                    chosenSpot.X,
                    chosenSpot.BaseBand,
                    step,
                    options);
                placed += 1;
            }
            return placed;
        }
    }
}
