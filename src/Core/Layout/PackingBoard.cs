using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using PureCS.Core.Align;

namespace PureCS.Core.Layout
{
    public static partial class PackingBoard
    {
        private sealed class BoardIdentityEntry
        {
            public List<string> Handles;
            public double X0;
            public double Y0;
            public double X1;
            public double Y1;
            public double Rotation;
            public string Label;
            public string SourceKey;

            public int CompareTo(BoardIdentityEntry other)
            {
                int compare = string.CompareOrdinal(
                    Label ?? "", other.Label ?? "");
                if (compare != 0)
                {
                    return compare;
                }
                compare = string.CompareOrdinal(
                    SourceKey ?? "", other.SourceKey ?? "");
                if (compare != 0)
                {
                    return compare;
                }
                int count = Math.Min(
                    Handles.Count, other.Handles.Count);
                for (int index = 0; index < count; index++)
                {
                    compare = string.CompareOrdinal(
                        Handles[index], other.Handles[index]);
                    if (compare != 0)
                    {
                        return compare;
                    }
                }
                compare = Handles.Count.CompareTo(
                    other.Handles.Count);
                if (compare != 0)
                {
                    return compare;
                }
                compare = X0.CompareTo(other.X0);
                if (compare != 0)
                {
                    return compare;
                }
                compare = Y0.CompareTo(other.Y0);
                if (compare != 0)
                {
                    return compare;
                }
                compare = X1.CompareTo(other.X1);
                if (compare != 0)
                {
                    return compare;
                }
                compare = Y1.CompareTo(other.Y1);
                if (compare != 0)
                {
                    return compare;
                }
                return Rotation.CompareTo(other.Rotation);
            }
        }

        private static double RoundEven(double value, int digits)
        {
            return Math.Round(
                value, digits, MidpointRounding.ToEven);
        }

        private static string RoundText(double value, int digits)
        {
            return RoundEven(value, digits).ToString(
                "R", CultureInfo.InvariantCulture);
        }

        private static bool HasBox(BBox box)
        {
            return box.X0 != 0.0 || box.Y0 != 0.0 ||
                box.X1 != 0.0 || box.Y1 != 0.0;
        }

        private static string IdentityString(BoardState board)
        {
            BBox box = board.Box;
            BBox inner = HasBox(board.InnerBox)
                ? board.InnerBox
                : box;
            List<BoardIdentityEntry> entries =
                new List<BoardIdentityEntry>();
            if (board.Items != null)
            {
                for (int index = 0;
                    index < board.Items.Count;
                    index++)
                {
                    BoardItem item = board.Items[index];
                    if (!HasBox(item.ShapeTarget))
                    {
                        continue;
                    }
                    BoardIdentityEntry entry =
                        new BoardIdentityEntry();
                    entry.Handles = new List<string>();
                    for (int memberIndex = 0;
                        item.Members != null &&
                        memberIndex < item.Members.Count;
                        memberIndex++)
                    {
                        entry.Handles.Add(
                            (item.Members[memberIndex].Handle ?? "")
                            .Trim().ToUpperInvariant());
                    }
                    entry.X0 = RoundEven(
                        item.ShapeTarget.X0 - inner.X0, 6);
                    entry.Y0 = RoundEven(
                        item.ShapeTarget.Y0 - inner.Y0, 6);
                    entry.X1 = RoundEven(
                        item.ShapeTarget.X1 - inner.X0, 6);
                    entry.Y1 = RoundEven(
                        item.ShapeTarget.Y1 - inner.Y0, 6);
                    entry.Rotation = RoundEven(
                        item.RotationAngle, 9);
                    entry.Label = (item.Label ?? "").Trim();
                    entry.SourceKey =
                        (LayoutPart2.GetPianSourceKey(item) ?? "").Trim();
                    entries.Add(entry);
                }
            }
            AlignCollection.StableSort(
                entries,
                delegate(BoardIdentityEntry first,
                    BoardIdentityEntry second)
                {
                    return first.CompareTo(second);
                });
            StringBuilder sb = new StringBuilder();
            sb.Append(RoundText(box.X1 - box.X0, 6));
            sb.Append('\u001f');
            sb.Append(RoundText(box.Y1 - box.Y0, 6));
            sb.Append('\u001f');
            sb.Append((board.PianSourceKey ?? "").Trim());
            sb.Append('\u001f');
            for (int index = 0; index < entries.Count; index++)
            {
                BoardIdentityEntry entry = entries[index];
                for (int hi = 0; hi < entry.Handles.Count; hi++)
                {
                    if (hi > 0)
                    {
                        sb.Append(',');
                    }
                    sb.Append(entry.Handles[hi]);
                }
                sb.Append('\u001e');
                sb.Append(RoundText(entry.X0, 6));
                sb.Append('\u001f');
                sb.Append(RoundText(entry.Y0, 6));
                sb.Append('\u001f');
                sb.Append(RoundText(entry.X1, 6));
                sb.Append('\u001f');
                sb.Append(RoundText(entry.Y1, 6));
                sb.Append('\u001f');
                sb.Append(RoundText(entry.Rotation, 9));
                sb.Append('\u001f');
                sb.Append(entry.Label);
                sb.Append('\u001f');
                sb.Append(entry.SourceKey);
                sb.Append('\u001d');
            }
            return sb.ToString();
        }

        // V2 Source: src/core/layout/packing_board.py:39-68 (_board_identity_key)
        public static string _board_identity_key(BoardState board)
        {
            return IdentityString(board);
        }

        // V2 Source: src/core/layout/packing_board.py:71-110 (_translate_board_x)
        public static BoardState _translate_board_x(
            BoardState board,
            double deltaX)
        {
            if (Math.Abs(deltaX) < 1.0e-9)
            {
                return board;
            }
            if (HasBox(board.Box))
            {
                board.Box = new BBox(
                    board.Box.X0 + deltaX,
                    board.Box.Y0,
                    board.Box.X1 + deltaX,
                    board.Box.Y1);
            }
            if (HasBox(board.InnerBox))
            {
                board.InnerBox = new BBox(
                    board.InnerBox.X0 + deltaX,
                    board.InnerBox.Y0,
                    board.InnerBox.X1 + deltaX,
                    board.InnerBox.Y1);
            }
            if (board.Items != null)
            {
                for (int index = 0; index < board.Items.Count; index++)
                {
                    BoardItem item = board.Items[index];
                    if (HasBox(item.ShapeTarget))
                    {
                        item.ShapeTarget = new BBox(
                            item.ShapeTarget.X0 + deltaX,
                            item.ShapeTarget.Y0,
                            item.ShapeTarget.X1 + deltaX,
                            item.ShapeTarget.Y1);
                    }
                    if (HasBox(item.SlotBox))
                    {
                        item.SlotBox = new BBox(
                            item.SlotBox.X0 + deltaX,
                            item.SlotBox.Y0,
                            item.SlotBox.X1 + deltaX,
                            item.SlotBox.Y1);
                    }
                    if (item.LabelTarget.HasValue)
                    {
                        Point2D target = item.LabelTarget.Value;
                        item.LabelTarget = new Point2D(
                            target.X + deltaX, target.Y);
                    }
                    if (item.LabelBox.HasValue &&
                        HasBox(item.LabelBox.Value))
                    {
                        item.LabelBox = new BBox(
                            item.LabelBox.Value.X0 + deltaX,
                            item.LabelBox.Value.Y0,
                            item.LabelBox.Value.X1 + deltaX,
                            item.LabelBox.Value.Y1);
                    }
                    item.ShapeDx += deltaX;
                }
            }
            List<BoardFooterLine> footerObjects =
                LayoutPart2.GetFooterLineObjects(board);
            if (footerObjects != null)
            {
                for (int index = 0;
                    index < footerObjects.Count;
                    index++)
                {
                    footerObjects[index].X += deltaX;
                }
            }
            return board;
        }

        // V2 Source: src/core/layout/packing_board.py:113-171 (_merge_identical_boards)
        public static BoardMergeResult _merge_identical_boards(
            IList<BoardState> boards,
            LayoutOptions options)
        {
            BoardMergeResult result = new BoardMergeResult();
            if (boards == null || boards.Count == 0)
            {
                return result;
            }
            List<BoardMergeEntry> seen =
                new List<BoardMergeEntry>();
            Dictionary<string, BoardMergeEntry> seenByKey =
                new Dictionary<string, BoardMergeEntry>(StringComparer.Ordinal);
            for (int serial = 0; serial < boards.Count; serial++)
            {
                BoardState board = boards[serial];
                bool hasCopy = BoardHasPianItems(board, options);
                string key = hasCopy
                    ? "copy\u001f" + IdentityString(board)
                    : "normal\u001f" +
                        serial.ToString(CultureInfo.InvariantCulture);
                int inc = hasCopy
                    ? Math.Max(1, LayoutPart2.GetRepeatCount(board))
                    : 1;
                BoardMergeEntry existing;
                if (seenByKey.TryGetValue(key, out existing))
                {
                    existing.Count += inc;
                }
                else
                {
                    BoardMergeEntry added = new BoardMergeEntry(
                        key, board, inc, hasCopy);
                    seen.Add(added);
                    seenByKey[key] = added;
                }
            }
            List<BoardState> merged = new List<BoardState>();
            for (int index = 0; index < seen.Count; index++)
            {
                BoardMergeEntry entry = seen[index];
                LayoutPart2.SetRepeatCount(
                    entry.Board,
                    entry.Mergeable ? entry.Count : 1);
                merged.Add(entry.Board);
            }
            AlignCollection.StableSort(
                merged,
                delegate(BoardState first, BoardState second)
                {
                    return first.Index.CompareTo(second.Index);
                });
            double? originLeft = null;
            for (int index = 0; index < merged.Count; index++)
            {
                if (HasBox(merged[index].Box))
                {
                    originLeft = merged[index].Box.X0;
                    break;
                }
            }
            if (!originLeft.HasValue)
            {
                originLeft = 0.0;
            }
            double boardW = options.BoardW != 0.0
                ? options.BoardW
                : OptionsAndPieces.BOARD_W;
            double boardGap = options.BoardGap != 0.0
                ? options.BoardGap
                : OptionsAndPieces.BOARD_GAP;
            int order = 0;
            for (int index = 0; index < merged.Count; index++)
            {
                BoardState board = merged[index];
                int newIndex = index + 1;
                double left = originLeft.Value +
                    (newIndex - 1) * (boardW + boardGap);
                double deltaX = left - board.Box.X0;
                _translate_board_x(board, deltaX);
                board.Index = newIndex;
                board.FrameLabel = "板" +
                    newIndex.ToString(CultureInfo.InvariantCulture);
                for (int itemIndex = 0;
                    itemIndex < board.Items.Count;
                    itemIndex++)
                {
                    BoardItem item = board.Items[itemIndex];
                    item.Plate = newIndex;
                    order += 1;
                    item.Order = order;
                    result.Items.Add(item);
                }
                LayoutPart2.SetFooterLineObjects(
                    board,
                    BuildBoardFooterLines(board, options));
                result.Boards.Add(board);
            }
            return result;
        }

        // V2 Source: src/core/layout/packing_board.py:174-207 (_piece_geom_signature)
        public static string _piece_geom_signature(LayoutPiece piece)
        {
            PieceProfile profile = piece.Profile;
            PieceProfile cachedProfile =
                LayoutPart2.GetGeomSignatureProfile(piece);
            if (profile != null &&
                cachedProfile != null &&
                object.ReferenceEquals(
                    cachedProfile, profile))
            {
                return LayoutPart2.GetGeomSignature(piece);
            }
            PieceProfile prof = profile ?? new PieceProfile();
            List<BandFull> bandsFull = prof.BandsFull ??
                new List<BandFull>();
            int stride = Math.Max(1, bandsFull.Count / 16);
            StringBuilder sampleBuilder = new StringBuilder();
            for (int index = 0;
                index < bandsFull.Count;
                index += stride)
            {
                BandFull band = bandsFull[index];
                sampleBuilder.Append(band.Index.ToString(
                    CultureInfo.InvariantCulture));
                sampleBuilder.Append(',');
                sampleBuilder.Append(RoundText(band.Left, 1));
                sampleBuilder.Append(',');
                sampleBuilder.Append(RoundText(band.Right, 1));
                sampleBuilder.Append(';');
            }
            bool hasMulti = prof.HasMulti;
            StringBuilder multiBuilder = new StringBuilder();
            if (hasMulti)
            {
                List<BandMulti> bandsMulti =
                    prof.BandsMulti ?? new List<BandMulti>();
                int mStride = Math.Max(1, bandsMulti.Count / 12);
                for (int index = 0;
                    index < bandsMulti.Count;
                    index += mStride)
                {
                    BandMulti band = bandsMulti[index];
                    multiBuilder.Append(band.Index.ToString(
                        CultureInfo.InvariantCulture));
                    multiBuilder.Append(':');
                    for (int segIndex = 0;
                        segIndex < band.Segments.Count;
                        segIndex++)
                    {
                        multiBuilder.Append(RoundText(
                            band.Segments[segIndex].Start, 1));
                        multiBuilder.Append(',');
                        multiBuilder.Append(RoundText(
                            band.Segments[segIndex].End, 1));
                        multiBuilder.Append('/');
                    }
                    multiBuilder.Append(';');
                }
            }
            double profileArea = prof.ProfileArea.HasValue
                ? prof.ProfileArea.Value
                : 0.0;
            double maxBandThickness =
                prof.MaxBandThickness.HasValue
                ? prof.MaxBandThickness.Value
                : 0.0;
            string signature =
                RoundText(piece.Width, 2) + "\u001f" +
                RoundText(piece.Height, 2) + "\u001f" +
                bandsFull.Count.ToString(
                    CultureInfo.InvariantCulture) + "\u001f" +
                (hasMulti ? "1" : "0") + "\u001f" +
                RoundText(profileArea, 1) + "\u001f" +
                RoundText(maxBandThickness, 1) + "\u001f" +
                sampleBuilder.ToString() + "\u001f" + multiBuilder.ToString();
            if (profile != null)
            {
                LayoutPart2.SetGeomSignatureProfile(
                    piece, profile);
                LayoutPart2.SetGeomSignature(
                    piece, signature);
            }
            return signature;
        }

        // V2 Source: src/core/layout/packing_board.py:210-221 (_variant_cache_key)
        public static string _variant_cache_key(
            LayoutPiece piece,
            LayoutOptions options,
            double step)
        {
            StringBuilder sb = new StringBuilder();
            if (piece.Members != null)
            {
                for (int index = 0;
                    index < piece.Members.Count;
                    index++)
                {
                    if (index > 0)
                    {
                        sb.Append(',');
                    }
                    sb.Append(
                        (piece.Members[index].Handle ?? "")
                        .Trim().ToUpperInvariant());
                }
            }
            sb.Append('\u001f');
            sb.Append(piece.ComponentIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append('\u001f');
            sb.Append(piece.Label ?? "");
            sb.Append('\u001f');
            sb.Append(RoundText(piece.RotationPoint.X, 9));
            sb.Append(',');
            sb.Append(RoundText(piece.RotationPoint.Y, 9));
            sb.Append('\u001f');
            sb.Append(RoundText(step, 4));
            sb.Append('\u001f');
            sb.Append(RoundText(options.InnerW, 3));
            sb.Append('\u001f');
            sb.Append(RoundText(options.InnerH, 3));
            return sb.ToString();
        }

        private static bool ContainsString(
            IList<string> values,
            string target)
        {
            if (values == null)
            {
                return false;
            }
            for (int index = 0; index < values.Count; index++)
            {
                if (values[index] == target)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasExplicitCurve(IList<ScanContour> members)
        {
            if (members == null)
            {
                return false;
            }
            for (int i = 0; i < members.Count; i++)
            {
                ScanContour member = members[i];
                if (member == null)
                {
                    continue;
                }
                string etype = member.EType;
                if (etype == "AcDbArc" ||
                    etype == "AcDbSpline" ||
                    etype == "AcDbEllipse")
                {
                    return true;
                }
                List<double> bulges = member.Bulges;
                if (bulges != null)
                {
                    for (int bi = 0; bi < bulges.Count; bi++)
                    {
                        if (Math.Abs(bulges[bi]) >
                            DeviationAndRotation.GEOM_BULGE_TOL)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static bool HasSmoothDiscreteCurve(
            IList<ScanContour> members,
            Dictionary<string, List<Point2D>> vertices)
        {
            if (members == null || vertices == null)
            {
                return false;
            }
            const double dupDistSq = 1.0e-12;
            const double minTurnRad = 0.5 * Math.PI / 180.0;
            const double maxTurnRad = 35.0 * Math.PI / 180.0;
            for (int mi = 0; mi < members.Count; mi++)
            {
                ScanContour member = members[mi];
                if (member == null || string.IsNullOrEmpty(member.Handle))
                {
                    continue;
                }
                List<Point2D> rawPts;
                if (!vertices.TryGetValue(member.Handle, out rawPts) ||
                    rawPts == null ||
                    rawPts.Count < 6)
                {
                    continue;
                }
                List<Point2D> pts = new List<Point2D>(rawPts.Count);
                for (int pi = 0; pi < rawPts.Count; pi++)
                {
                    Point2D cur = rawPts[pi];
                    if (pts.Count > 0)
                    {
                        Point2D prev = pts[pts.Count - 1];
                        double ddx = cur.X - prev.X;
                        double ddy = cur.Y - prev.Y;
                        if (ddx * ddx + ddy * ddy <= dupDistSq)
                        {
                            continue;
                        }
                    }
                    pts.Add(cur);
                }
                bool isClosed = member.Closed;
                while (pts.Count > 1)
                {
                    Point2D first = pts[0];
                    Point2D last = pts[pts.Count - 1];
                    double ddx = last.X - first.X;
                    double ddy = last.Y - first.Y;
                    if (ddx * ddx + ddy * ddy <= dupDistSq)
                    {
                        isClosed = true;
                        pts.RemoveAt(pts.Count - 1);
                    }
                    else
                    {
                        break;
                    }
                }
                int n = pts.Count;
                if (n < 6)
                {
                    continue;
                }
                int startIdx = isClosed ? 0 : 1;
                int endIdx = isClosed ? n + 2 : n - 1;
                int runSign = 0;
                int runLen = 0;
                for (int i = startIdx; i < endIdx; i++)
                {
                    Point2D pPrev = pts[(i + n - 1) % n];
                    Point2D pCurr = pts[i % n];
                    Point2D pNext = pts[(i + 1) % n];
                    double e1x = pCurr.X - pPrev.X;
                    double e1y = pCurr.Y - pPrev.Y;
                    double e2x = pNext.X - pCurr.X;
                    double e2y = pNext.Y - pCurr.Y;
                    if (e1x * e1x + e1y * e1y <= dupDistSq ||
                        e2x * e2x + e2y * e2y <= dupDistSq)
                    {
                        runSign = 0;
                        runLen = 0;
                        continue;
                    }
                    double cross = e1x * e2y - e1y * e2x;
                    double dot = e1x * e2x + e1y * e2y;
                    double turn = Math.Atan2(cross, dot);
                    double absTurn = Math.Abs(turn);
                    if (absTurn >= minTurnRad && absTurn <= maxTurnRad)
                    {
                        int sign = turn > 0.0 ? 1 : -1;
                        if (sign == runSign)
                        {
                            runLen += 1;
                        }
                        else
                        {
                            runSign = sign;
                            runLen = 1;
                        }
                        if (runLen >= 3)
                        {
                            return true;
                        }
                    }
                    else
                    {
                        runSign = 0;
                        runLen = 0;
                    }
                }
            }
            return false;
        }

        private static bool IsExactRectShape(
            LayoutPiece piece,
            PieceProfile baseProf)
        {
            return !baseProf.IsNonrect &&
                !baseProf.HasMulti &&
                baseProf.ProfileArea.HasValue &&
                Math.Abs(
                    baseProf.ProfileArea.Value -
                    piece.Width * piece.Height) <=
                Math.Max(
                    1.0,
                    piece.Width * piece.Height * 0.01);
        }

        internal static bool IsCurvedOrBowedPiece(
            LayoutPiece piece,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<ScanContour> members = piece.Members ??
                new List<ScanContour>();
            if (HasExplicitCurve(members))
            {
                return true;
            }
            if (HasSmoothDiscreteCurve(members, vertices))
            {
                return true;
            }
            PieceProfile baseProf = piece.Profile ?? new PieceProfile();
            if (IsExactRectShape(piece, baseProf) &&
                Math.Abs(piece.ArcBendBefore) >
                    DeviationAndRotation.ARC_BEND_EPS)
            {
                return true;
            }
            return false;
        }

        // V2 Source: src/core/layout/packing_board.py:224-325 (_compact_orientations)
        public static List<LayoutPiece> _compact_orientations(
            LayoutPiece piece,
            Dictionary<string, List<Point2D>> vertices,
            LayoutOptions options,
            double step,
            Dictionary<string, List<LayoutPiece>> variantCache)
        {
            string cacheKey = null;
            if (variantCache != null)
            {
                cacheKey = _variant_cache_key(
                    piece, options, step);
                List<LayoutPiece> cached;
                if (variantCache.TryGetValue(cacheKey, out cached))
                {
                    return cached;
                }
            }
            else if (LayoutPart2.GetCompactVariants(piece) != null)
            {
                return LayoutPart2.GetCompactVariants(piece);
            }
            List<LayoutPiece> variants =
                new List<LayoutPiece>();
            variants.Add(piece);
            List<ScanContour> members = piece.Members ??
                new List<ScanContour>();
            if (members.Count == 0 ||
                vertices == null ||
                vertices.Count == 0)
            {
                StoreVariants(
                    piece, variantCache, cacheKey, variants);
                return variants;
            }
            Point2D pivot = piece.RotationPoint;
            double baseAngle = piece.RotationAngle;
            double innerW = options.InnerW;
            double innerH = options.InnerH;
            bool forceBBox = options.ForceBboxEnvelope ||
                ContainsString(options.ForceBboxLabels, piece.Label);
            bool isSingleCircle = members.Count == 1 &&
                (members[0].EType == "AcDbCircle");
            PieceProfile baseProf =
                piece.Profile ?? new PieceProfile();
            bool hasExplicitCurve = HasExplicitCurve(members);
            bool isExactRect =
                IsExactRectShape(piece, baseProf) &&
                !hasExplicitCurve &&
                Math.Abs(piece.ArcBendBefore) <=
                    DeviationAndRotation.ARC_BEND_EPS;
            Dictionary<string, bool> seenSigs =
                new Dictionary<string, bool>();
            seenSigs[_piece_geom_signature(piece)] = true;
            List<double> deltas = new List<double>();
            if (isSingleCircle)
            {
            }
            else if (isExactRect)
            {
                deltas.Add(Math.PI * 0.5);
            }
            else if (!IsCurvedOrBowedPiece(piece, vertices))
            {
                deltas.Add(Math.PI);
                deltas.Add(Math.PI * 0.5);
                deltas.Add(Math.PI * 1.5);
                List<double> obbDeltas =
                    CompactLayoutHeuristics.ComputeStraightObbDeltas(
                        piece, vertices, innerW, innerH);
                for (int oi = 0; oi < obbDeltas.Count; oi++)
                {
                    deltas.Add(obbDeltas[oi]);
                }
            }
            BBox baseBox = piece.RotatedBBox;
            bool rot90Fits = true;
            for (int deltaIndex = 0;
                deltaIndex < deltas.Count;
                deltaIndex++)
            {
                double delta = deltas[deltaIndex];
                if (Math.Abs(delta - Math.PI * 1.5) < 1.0e-9 &&
                    !rot90Fits)
                {
                    continue;
                }
                double angle = baseAngle + delta;
                BBox box = new BBox();
                bool hasBox = false;
                if (HasBox(baseBox) &&
                    Math.Abs(delta - Math.PI) < 1.0e-9)
                {
                    box = new BBox(
                        2.0 * pivot.X - baseBox.X1,
                        2.0 * pivot.Y - baseBox.Y1,
                        2.0 * pivot.X - baseBox.X0,
                        2.0 * pivot.Y - baseBox.Y0);
                    hasBox = true;
                }
                else if (HasBox(baseBox) &&
                    Math.Abs(delta - Math.PI * 0.5) < 1.0e-9)
                {
                    box = new BBox(
                        pivot.X - (baseBox.Y1 - pivot.Y),
                        pivot.Y + (baseBox.X0 - pivot.X),
                        pivot.X - (baseBox.Y0 - pivot.Y),
                        pivot.Y + (baseBox.X1 - pivot.X));
                    hasBox = true;
                }
                else if (HasBox(baseBox) &&
                    Math.Abs(delta - Math.PI * 1.5) < 1.0e-9)
                {
                    box = new BBox(
                        pivot.X + (baseBox.Y0 - pivot.Y),
                        pivot.Y - (baseBox.X1 - pivot.X),
                        pivot.X + (baseBox.Y1 - pivot.Y),
                        pivot.Y - (baseBox.X0 - pivot.X));
                    hasBox = true;
                }
                else
                {
                    BBox? rotated =
                        DeviationAndRotation.RotatedBBox(
                            members, vertices, pivot, angle);
                    if (rotated.HasValue)
                    {
                        box = rotated.Value;
                        hasBox = true;
                    }
                }
                if (!hasBox)
                {
                    continue;
                }
                Size2D size = OptionsAndPieces._box_size(box);
                double width = size.Width;
                double height = size.Height;
                if (width > innerW + OptionsAndPieces.EPS ||
                    height > innerH + OptionsAndPieces.EPS ||
                    width <= OptionsAndPieces.EPS ||
                    height <= OptionsAndPieces.EPS)
                {
                    if (Math.Abs(delta - Math.PI * 0.5) <
                        1.0e-9)
                    {
                        rot90Fits = false;
                    }
                    continue;
                }
                LayoutPiece variant =
                    LayoutPart2.ShallowCopyPiece(piece);
                LayoutPart2.SetCompactVariants(variant, null);
                variant.RotationAngle = angle;
                variant.RotationAngleDeg =
                    angle * 180.0 / Math.PI;
                variant.RotatedBBox = box;
                variant.RotatedCenter =
                    OptionsAndPieces._box_center(box);
                variant.Width = width;
                variant.Height = height;
                variant.Profile =
                    ProfileAndFrontier._piece_profile(
                        variant, vertices, step, forceBBox);
                string sig = _piece_geom_signature(variant);
                if (seenSigs.ContainsKey(sig))
                {
                    continue;
                }
                seenSigs[sig] = true;
                variants.Add(variant);
            }
            StoreVariants(piece, variantCache, cacheKey, variants);
            return variants;
        }

        private static void StoreVariants(
            LayoutPiece piece,
            Dictionary<string, List<LayoutPiece>> variantCache,
            string cacheKey,
            List<LayoutPiece> variants)
        {
            if (variantCache != null)
            {
                variantCache[cacheKey] = variants;
            }
            else
            {
                LayoutPart2.SetCompactVariants(piece, variants);
            }
        }

        // V2 Source: src/core/layout/packing_board.py:328-385 (_init_board)
        public static BoardState _init_board(
            int boardNumber,
            double left,
            double boardTop,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel)
        {
            return _init_board(
                boardNumber,
                left,
                boardTop,
                options,
                bandCount,
                kernel,
                OptionsAndPieces.PROFILE_STEP);
        }

        // V2 Source: src/core/layout/packing_board.py:328-385 (_init_board)
        public static BoardState _init_board(
            int boardNumber,
            double left,
            double boardTop,
            LayoutOptions options,
            int bandCount,
            IList<KernelBand> kernel,
            double step)
        {
            double effectiveStep = step > ProfileAndFrontier.EPS
                ? step
                : OptionsAndPieces.PROFILE_STEP;
            double bottom = boardTop - options.BoardH;
            double safetyCap =
                effectiveStep < OptionsAndPieces.PROFILE_STEP - ProfileAndFrontier.EPS
                    ? ProfileAndFrontier.COMPACT_PROFILE_SAFETY
                    : ProfileAndFrontier.PROFILE_SAFETY;
            double clearance =
                ProfileAndFrontier._profile_clearance(
                    options.PieceGap,
                    options.ExtraSafetyMm,
                    safetyCap);
            BoardState board = new BoardStatePart2();
            board.Index = boardNumber;
            board.Box = new BBox(
                left,
                bottom,
                left + options.BoardW,
                boardTop);
            board.InnerBox = new BBox(
                left + options.LeftMargin,
                bottom + options.BottomMargin,
                left + options.BoardW - options.RightMargin,
                boardTop - options.TopMargin);
            board.FrameLabel = "板" +
                boardNumber.ToString(CultureInfo.InvariantCulture);
            board.Items = new List<BoardItem>();
            board.Occupancy = new List<double>();
            board.Forbidden = new List<List<Span2D>>();
            for (int index = 0; index < bandCount; index++)
            {
                board.Occupancy.Add(-clearance);
                board.Forbidden.Add(new List<Span2D>());
            }
            board.Kernel = new List<KernelBand>();
            if (kernel != null)
            {
                for (int index = 0; index < kernel.Count; index++)
                {
                    board.Kernel.Add(kernel[index]);
                }
            }
            board.PieceGap = options.PieceGap;
            board.Row = 1;
            board.PianSourceKey = null;
            board.FailedHandles = new Dictionary<string, bool>();
            board.InnerW = options.InnerW;
            board.Step = effectiveStep;
            board.StepBands = new List<int>();
            board.StepBandSet = new Dictionary<int, bool>();
            board.FailedGeomSigs = new Dictionary<string, bool>();
            board.HasNonrect = false;
            board.StateVersion = 0;
            board.MinLegalCache = new MinLegalCache();
            board.MaxFreeSpan = options.InnerW;
            board.TotalFreeLen = options.InnerW * bandCount;
            board.FreeArea = options.InnerW * bandCount * effectiveStep;
            board.LiveUsedWidth = 0.0;
            board.HasPockets = false;
            board.PocketBandCount = 0;
            board.BandMaxFree = new List<double>();
            board.BandFreeLen = new List<double>();
            board.BandHasPocket = new List<bool>();
            for (int index = 0; index < bandCount; index++)
            {
                board.BandMaxFree.Add(options.InnerW);
                board.BandFreeLen.Add(options.InnerW);
                board.BandHasPocket.Add(false);
            }
            board.Frontier = new List<double>();
            if (bandCount <= 0)
            {
                board.MinFrontier = 0.0;
                board.MinFrontierBand = 0;
            }
            else if (board.Kernel.Count > 0)
            {
                double maxReq = board.Kernel[0].Required;
                for (int index = 1;
                    index < board.Kernel.Count;
                    index++)
                {
                    if (board.Kernel[index].Required > maxReq)
                    {
                        maxReq = board.Kernel[index].Required;
                    }
                }
                double initValue = -clearance + maxReq;
                for (int index = 0; index < bandCount; index++)
                {
                    board.Frontier.Add(initValue);
                }
                board.MinFrontier = initValue;
                board.MinFrontierBand = 0;
            }
            else
            {
                for (int index = 0; index < bandCount; index++)
                {
                    board.Frontier.Add(-1.0e30);
                }
                board.MinFrontier = -1.0e30;
                board.MinFrontierBand = 0;
            }
            LayoutPart2.SetRepeatCount(board, 1);
            LayoutPart2.SetFooterLineObjects(
                board, new List<BoardFooterLine>());
            return board;
        }
    }
}
