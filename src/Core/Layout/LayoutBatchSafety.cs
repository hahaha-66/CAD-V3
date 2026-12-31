using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PureCS.Core.Align;
using PureCS.Core.Common;

namespace PureCS.Core.Layout
{
    /// <summary>
    /// Pure geometry and board-number helpers keeping Task05Layout batch-safe
    /// when run repeatedly against non-empty layout/frame output layers.
    /// Zero AutoCAD dependency; zero RegexOptions.Compiled; C# 2.0 compatible.
    /// </summary>
    public static class LayoutBatchSafety
    {
        private sealed class ReferenceBoardItemComparer : IEqualityComparer<BoardItem>
        {
            public bool Equals(BoardItem x, BoardItem y)
            {
                return object.ReferenceEquals(x, y);
            }

            public int GetHashCode(BoardItem obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        public static int ParseMaxBoardNumber(IList<string> existingTexts)
        {
            if (existingTexts == null || existingTexts.Count == 0)
            {
                return 0;
            }
            int maxNo = 0;
            for (int index = 0; index < existingTexts.Count; index++)
            {
                string raw = existingTexts[index];
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }
                string cleaned = MTextNormalizer.CleanLabel(raw);
                if (cleaned.Length == 0)
                {
                    continue;
                }
                int candidate = ExtractMaxBoardNumberFromCleaned(cleaned);
                if (candidate > maxNo)
                {
                    maxNo = candidate;
                }
            }
            return maxNo;
        }

        public static int CountExistingTopLevelBoardFrames(
            IList<BBox> framePolyBoxes,
            double minBoardWidth,
            double minBoardHeight)
        {
            if (framePolyBoxes == null || framePolyBoxes.Count == 0)
            {
                return 0;
            }
            double minW = minBoardWidth > 0.0 ? minBoardWidth : 300.0;
            double minH = minBoardHeight > 0.0 ? minBoardHeight : 300.0;

            List<BBox> uniqueBoxes = new List<BBox>();
            for (int i = 0; i < framePolyBoxes.Count; i++)
            {
                BBox raw = framePolyBoxes[i];
                double x0 = Math.Min(raw.X0, raw.X1);
                double y0 = Math.Min(raw.Y0, raw.Y1);
                double x1 = Math.Max(raw.X0, raw.X1);
                double y1 = Math.Max(raw.Y0, raw.Y1);
                double w = x1 - x0;
                double h = y1 - y0;
                if (w < minW || h < minH)
                {
                    continue;
                }
                bool isDup = false;
                for (int u = 0; u < uniqueBoxes.Count; u++)
                {
                    BBox ex = uniqueBoxes[u];
                    if (Math.Abs(ex.X0 - x0) <= 1.0 &&
                        Math.Abs(ex.Y0 - y0) <= 1.0 &&
                        Math.Abs(ex.X1 - x1) <= 1.0 &&
                        Math.Abs(ex.Y1 - y1) <= 1.0)
                    {
                        isDup = true;
                        break;
                    }
                }
                if (!isDup)
                {
                    uniqueBoxes.Add(new BBox(x0, y0, x1, y1));
                }
            }

            int topLevel = 0;
            for (int i = 0; i < uniqueBoxes.Count; i++)
            {
                BBox inner = uniqueBoxes[i];
                double innerArea = (inner.X1 - inner.X0) * (inner.Y1 - inner.Y0);
                bool contained = false;
                for (int j = 0; j < uniqueBoxes.Count; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }
                    BBox outer = uniqueBoxes[j];
                    double outerArea = (outer.X1 - outer.X0) * (outer.Y1 - outer.Y0);
                    if (outer.X0 <= inner.X0 + 1.0 &&
                        outer.Y0 <= inner.Y0 + 1.0 &&
                        outer.X1 >= inner.X1 - 1.0 &&
                        outer.Y1 >= inner.Y1 - 1.0 &&
                        outerArea > innerArea * 1.02)
                    {
                        contained = true;
                        break;
                    }
                }
                if (!contained)
                {
                    topLevel++;
                }
            }
            return topLevel;
        }

        public static int ComputeBoardNumberOffset(
            IList<string> existingFrameTexts,
            IList<BBox> framePolyBoxes)
        {
            int fromTexts = ParseMaxBoardNumber(existingFrameTexts);
            int fromFrames = CountExistingTopLevelBoardFrames(framePolyBoxes, 300.0, 300.0);
            return fromTexts >= fromFrames ? fromTexts : fromFrames;
        }

        public static string FormatBoardTag(int boardIndex, int boardNumberOffset)
        {
            int offset = boardNumberOffset > 0 ? boardNumberOffset : 0;
            int displayNo = boardIndex + offset;
            return "板" + displayNo.ToString(CultureInfo.InvariantCulture);
        }

        public static BBox? ComputePlannedBoardsBox(LayoutResult layout)
        {
            if (layout == null || layout.Boards == null || layout.Boards.Count == 0)
            {
                return null;
            }
            bool hasAny = false;
            double x0 = 0.0;
            double y0 = 0.0;
            double x1 = 0.0;
            double y1 = 0.0;
            for (int index = 0; index < layout.Boards.Count; index++)
            {
                BoardState board = layout.Boards[index];
                if (board == null)
                {
                    continue;
                }
                BBox b = board.Box;
                double bx0 = b.X0;
                double by0 = b.Y0 - 150.0;
                double bx1 = b.X1;
                double by1 = b.Y1 + 120.0;
                if (!hasAny)
                {
                    x0 = bx0;
                    y0 = by0;
                    x1 = bx1;
                    y1 = by1;
                    hasAny = true;
                }
                else
                {
                    if (bx0 < x0) { x0 = bx0; }
                    if (by0 < y0) { y0 = by0; }
                    if (bx1 > x1) { x1 = bx1; }
                    if (by1 > y1) { y1 = by1; }
                }
                List<BoardFooterLine> footers = LayoutPart2.GetFooterLineObjects(board);
                if (footers != null)
                {
                    for (int fi = 0; fi < footers.Count; fi++)
                    {
                        BoardFooterLine fl = footers[fi];
                        if (fl == null)
                        {
                            continue;
                        }
                        double fyBottom = fl.Y - (fl.Height > 0.0 ? fl.Height : 0.0);
                        if (fl.X < x0) { x0 = fl.X; }
                        if (fl.X > x1) { x1 = fl.X; }
                        if (fyBottom < y0) { y0 = fyBottom; }
                        if (fl.Y > y1) { y1 = fl.Y; }
                    }
                }
            }
            return hasAny ? (BBox?)new BBox(x0, y0, x1, y1) : null;
        }

        public static double ComputeAvoidanceShiftX(
            BBox? existingLayoutBox,
            LayoutResult layout,
            double boardGapX)
        {
            if (!existingLayoutBox.HasValue || layout == null)
            {
                return 0.0;
            }
            BBox? plannedBox = ComputePlannedBoardsBox(layout);
            if (!plannedBox.HasValue)
            {
                return 0.0;
            }
            double gap = boardGapX > 0.0 ? boardGapX : 200.0;
            double pad = Math.Min(gap * 0.5, 50.0);
            BBox a = plannedBox.Value;
            BBox b = existingLayoutBox.Value;
            bool intersects = a.X1 + pad > b.X0 &&
                b.X1 + pad > a.X0 &&
                a.Y1 + pad > b.Y0 &&
                b.Y1 + pad > a.Y0;
            if (!intersects)
            {
                return 0.0;
            }
            double targetLeft = b.X1 + gap;
            double deltaX = targetLeft - a.X0;
            if (deltaX <= 0.0)
            {
                return 0.0;
            }
            return deltaX;
        }

        public static void ShiftLayoutHorizontally(LayoutResult layout, double deltaX)
        {
            if (layout == null || Math.Abs(deltaX) <= 1.0e-9)
            {
                return;
            }
            Dictionary<BoardItem, bool> shifted =
                new Dictionary<BoardItem, bool>(new ReferenceBoardItemComparer());
            if (layout.Boards != null)
            {
                for (int bi = 0; bi < layout.Boards.Count; bi++)
                {
                    BoardState board = layout.Boards[bi];
                    if (board == null)
                    {
                        continue;
                    }
                    board.Box = ShiftBoxX(board.Box, deltaX);
                    board.InnerBox = ShiftBoxX(board.InnerBox, deltaX);
                    List<BoardFooterLine> footers = LayoutPart2.GetFooterLineObjects(board);
                    if (footers != null)
                    {
                        for (int fi = 0; fi < footers.Count; fi++)
                        {
                            BoardFooterLine fl = footers[fi];
                            if (fl != null)
                            {
                                fl.X += deltaX;
                            }
                        }
                    }
                    ShiftItemList(board.Items, shifted, deltaX);
                }
            }
            ShiftItemList(layout.Items, shifted, deltaX);
        }

        private static void ShiftItemList(
            IList<BoardItem> items,
            Dictionary<BoardItem, bool> shifted,
            double deltaX)
        {
            if (items == null)
            {
                return;
            }
            for (int index = 0; index < items.Count; index++)
            {
                BoardItem item = items[index];
                if (item == null || shifted.ContainsKey(item))
                {
                    continue;
                }
                shifted[item] = true;
                item.SlotBox = ShiftBoxX(item.SlotBox, deltaX);
                item.ShapeTarget = ShiftBoxX(item.ShapeTarget, deltaX);
                item.ShapeDx += deltaX;
                if (item.LabelTarget.HasValue)
                {
                    Point2D p = item.LabelTarget.Value;
                    item.LabelTarget = new Point2D(p.X + deltaX, p.Y);
                }
                if (item.LabelBox.HasValue)
                {
                    item.LabelBox = ShiftBoxX(item.LabelBox.Value, deltaX);
                }
            }
        }

        private static BBox ShiftBoxX(BBox box, double deltaX)
        {
            return new BBox(box.X0 + deltaX, box.Y0, box.X1 + deltaX, box.Y1);
        }

        private static int ExtractMaxBoardNumberFromCleaned(string text)
        {
            int maxNo = 0;
            int len = text.Length;
            for (int i = 0; i < len; i++)
            {
                char ch = text[i];
                if (ch == '第')
                {
                    int p = SkipSpaces(text, i + 1);
                    int numStart = p;
                    while (p < len && IsAsciiDigit(text[p]))
                    {
                        p++;
                    }
                    if (p > numStart)
                    {
                        int afterNum = SkipSpaces(text, p);
                        if (afterNum < len && text[afterNum] == '板')
                        {
                            int val = ParsePositiveInt(text, numStart, p - numStart);
                            if (val > maxNo) { maxNo = val; }
                            i = afterNum;
                            continue;
                        }
                    }
                }
                else if (ch == '板')
                {
                    if (i > 0 && IsDisallowedBoardPrefix(text[i - 1]))
                    {
                        continue;
                    }
                    int p = SkipSpaces(text, i + 1);
                    int numStart = p;
                    while (p < len && IsAsciiDigit(text[p]))
                    {
                        p++;
                    }
                    if (p > numStart && (p >= len || !IsDisallowedBoardSuffix(text[p])))
                    {
                        int val = ParsePositiveInt(text, numStart, p - numStart);
                        if (val > maxNo) { maxNo = val; }
                        i = p - 1;
                    }
                }
            }
            return maxNo;
        }

        private static int SkipSpaces(string text, int start)
        {
            int i = start;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }
            return i;
        }

        private static bool IsAsciiDigit(char ch)
        {
            return ch >= '0' && ch <= '9';
        }

        private static bool IsDisallowedBoardPrefix(char ch)
        {
            return char.IsLetterOrDigit(ch);
        }

        private static bool IsDisallowedBoardSuffix(char ch)
        {
            return char.IsLetterOrDigit(ch) || ch == '×' || ch == '*';
        }

        private static int ParsePositiveInt(string text, int start, int length)
        {
            string slice = text.Substring(start, length);
            int value;
            if (int.TryParse(
                slice,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value) && value > 0)
            {
                return value;
            }
            return 0;
        }
    }
}
