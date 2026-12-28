using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Bh
{
    public sealed class BhPoint
    {
        public double X;
        public double Y;

        public BhPoint()
        {
        }

        public BhPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class BhOpenRow
    {
        public string Handle;
        public string EntityType;
        public BhPoint Start;
        public BhPoint End;
        public bool HasLength;
        public double Length;
    }

    public sealed class BhColorPair
    {
        public int Aci;
        public int TrueColor;

        public BhColorPair()
        {
        }

        public BhColorPair(int aci, int trueColor)
        {
            Aci = aci;
            TrueColor = trueColor;
        }
    }

    public sealed class BhFilterResult
    {
        public List<string> SelfClose;
        public List<string> JoinHandles;
        public int IsolatedCount;
    }

    public sealed class BhScanStat
    {
        public int Total;
        public int Closed;
        public int Open;
        public int SkipLock;
        public List<BhPoint> SplineEndpoints =
            new List<BhPoint>();
    }

    public sealed class BhScanResult
    {
        public List<BhOpenRow> OpenRows =
            new List<BhOpenRow>();
        public List<string> RecolorHandles =
            new List<string>();
        public List<string> SplineHandles =
            new List<string>();
        public BhScanStat Stat = new BhScanStat();
        public List<string> Warnings = new List<string>();
    }

    public sealed class BhPickResult
    {
        public List<BhColorPair> Colors =
            new List<BhColorPair>();
        public List<string> RegionHandles =
            new List<string>();
        public bool Canceled;
    }

    /// <summary>
    /// Pure-math port of V2 autobh.py candidate filtering and result parsers.
    /// This class has no AutoCAD or file-system dependency and is offline testable.
    /// </summary>
    public static class BhFilter
    {
        public const double JOIN_TOL = 8.0;
        public static readonly double[] FuzzPasses =
            new double[] { 0.05, 0.5, 2.0, 8.0 };

        private struct GridKey
        {
            public int X;
            public int Y;

            public GridKey(int x, int y)
            {
                X = x;
                Y = y;
            }

            public override bool Equals(object obj)
            {
                if (!(obj is GridKey))
                {
                    return false;
                }
                GridKey other = (GridKey)obj;
                return X == other.X && Y == other.Y;
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (X * 397) ^ Y;
                }
            }
        }

        private sealed class GridEntry
        {
            public int RowIndex;
            public BhPoint Point;
        }

        private sealed class RemainingRow
        {
            public BhOpenRow Row;
            public double EndDistance;
            public bool IsShort;
        }

        // V2 Source: src/autobh.py:90-167 (_filter_join_candidates)
        public static BhFilterResult FilterJoinCandidates(
            IList<BhOpenRow> openRows,
            double tol,
            IList<BhPoint> extraPoints)
        {
            List<string> selfClose = new List<string>();
            List<RemainingRow> remaining = new List<RemainingRow>();
            if (openRows != null)
            {
                for (int index = 0; index < openRows.Count; index++)
                {
                    BhOpenRow row = openRows[index];
                    if (row == null || row.Start == null || row.End == null)
                    {
                        continue;
                    }
                    double dx = row.End.X - row.Start.X;
                    double dy = row.End.Y - row.Start.Y;
                    double endDistance = Math.Sqrt(dx * dx + dy * dy);
                    bool isShort = row.HasLength &&
                        row.Length <= Math.Max(endDistance * 2.5, 1.0);
                    if (IsPolyline(row.EntityType) &&
                        endDistance <= 0.05 &&
                        !isShort)
                    {
                        selfClose.Add(row.Handle);
                    }
                    else
                    {
                        RemainingRow meta = new RemainingRow();
                        meta.Row = row;
                        meta.EndDistance = endDistance;
                        meta.IsShort = isShort;
                        remaining.Add(meta);
                    }
                }
            }

            double cell = Math.Max(1.0, tol);
            Dictionary<GridKey, List<GridEntry>> grid =
                new Dictionary<GridKey, List<GridEntry>>();
            for (int index = 0; index < remaining.Count; index++)
            {
                BhOpenRow row = remaining[index].Row;
                AddGridPoint(grid, row.Start, index, cell);
                AddGridPoint(grid, row.End, index, cell);
            }
            if (extraPoints != null)
            {
                for (int index = 0; index < extraPoints.Count; index++)
                {
                    BhPoint point = extraPoints[index];
                    if (point == null)
                    {
                        continue;
                    }
                    AddGridPoint(grid, point, -1, cell);
                }
            }

            double tolSq = tol * tol;
            List<string> joinHandles = new List<string>();
            int isolatedCount = 0;
            for (int index = 0; index < remaining.Count; index++)
            {
                RemainingRow meta = remaining[index];
                BhOpenRow row = meta.Row;
                bool hasNeighbor = false;
                if (HasNeighbor(grid, row.Start, index, cell, tolSq))
                {
                    hasNeighbor = true;
                }
                if (!hasNeighbor &&
                    HasNeighbor(grid, row.End, index, cell, tolSq))
                {
                    hasNeighbor = true;
                }

                if (IsPolyline(row.EntityType) &&
                    meta.EndDistance <= tol &&
                    !meta.IsShort &&
                    !hasNeighbor)
                {
                    selfClose.Add(row.Handle);
                }
                else if (hasNeighbor)
                {
                    joinHandles.Add(row.Handle);
                }
                else
                {
                    isolatedCount++;
                }
            }

            BhFilterResult result = new BhFilterResult();
            result.SelfClose = selfClose;
            result.JoinHandles = joinHandles;
            result.IsolatedCount = isolatedCount;
            return result;
        }

        // V2 Source: src/autobh.py:90-167 (_filter_join_candidates)
        public static BhFilterResult FilterJoinCandidates(
            IList<BhOpenRow> openRows)
        {
            return FilterJoinCandidates(openRows, JOIN_TOL, null);
        }

        // V2 Source: src/autobh.py:170-224 (_parse_scan_output)
        public static BhScanResult ParseScanOutput(string text)
        {
            BhScanResult result = new BhScanResult();
            BhScanStat stat = new BhScanStat();
            string[] lines = (text ?? "").Split('\n');
            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = lines[lineIndex].Trim();
                if (line.Length == 0)
                {
                    continue;
                }
                string[] parts = line.Split('|');
                string tag = parts[0];
                if (tag == "O" && parts.Length >= 5)
                {
                    BhPoint startPoint;
                    BhPoint endPoint;
                    if (!TryParsePair(parts[3], out startPoint) ||
                        !TryParsePair(parts[4], out endPoint))
                    {
                        result.Warnings.Add(
                            "Invalid O row at line " +
                            (lineIndex + 1).ToString(
                                CultureInfo.InvariantCulture) + ".");
                        continue;
                    }
                    BhOpenRow row = new BhOpenRow();
                    row.Handle = parts[1].Trim().ToUpperInvariant();
                    row.EntityType =
                        parts[2].Trim().ToUpperInvariant();
                    row.Start = startPoint;
                    row.End = endPoint;
                    if (parts.Length >= 6)
                    {
                        double length;
                        if (TryParseDouble(parts[5], out length))
                        {
                            row.HasLength = true;
                            row.Length = length;
                        }
                    }
                    result.OpenRows.Add(row);
                }
                else if (tag == "R" && parts.Length >= 2)
                {
                    result.RecolorHandles.Add(
                        parts[1].Trim().ToUpperInvariant());
                }
                else if (tag == "S" && parts.Length >= 2)
                {
                    result.SplineHandles.Add(
                        parts[1].Trim().ToUpperInvariant());
                    if (parts.Length >= 4)
                    {
                        BhPoint startPoint;
                        BhPoint endPoint;
                        if (TryParsePair(parts[2], out startPoint) &&
                            TryParsePair(parts[3], out endPoint))
                        {
                            stat.SplineEndpoints.Add(startPoint);
                            stat.SplineEndpoints.Add(endPoint);
                        }
                        else
                        {
                            result.Warnings.Add(
                                "Invalid S row at line " +
                                (lineIndex + 1).ToString(
                                    CultureInfo.InvariantCulture) + ".");
                        }
                    }
                }
                else if (tag == "STAT" && parts.Length >= 5)
                {
                    BhScanStat parsed = new BhScanStat();
                    if (int.TryParse(
                            parts[1],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out parsed.Total) &&
                        int.TryParse(
                            parts[2],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out parsed.Closed) &&
                        int.TryParse(
                            parts[3],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out parsed.Open) &&
                        int.TryParse(
                            parts[4],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out parsed.SkipLock))
                    {
                        parsed.SplineEndpoints.AddRange(
                            stat.SplineEndpoints);
                        stat = parsed;
                    }
                    else
                    {
                        result.Warnings.Add(
                            "Invalid STAT row at line " +
                            (lineIndex + 1).ToString(
                                CultureInfo.InvariantCulture) + ".");
                    }
                }
            }
            result.Stat = stat;
            return result;
        }

        // V2 Source: src/autobh.py:227-265 (_parse_pick_result)
        public static BhPickResult ParsePickResult(string text)
        {
            BhPickResult result = new BhPickResult();
            if (string.IsNullOrEmpty(text))
            {
                result.RegionHandles = null;
                return result;
            }

            bool emptyRegion = false;
            string[] lines = text.Split('\n');
            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = lines[lineIndex].Trim();
                if (line.Length == 0 ||
                    line == "READY" ||
                    line == "END")
                {
                    continue;
                }
                if (line.StartsWith(
                    "CANCEL",
                    StringComparison.Ordinal))
                {
                    result.Colors.Clear();
                    result.RegionHandles = null;
                    result.Canceled = true;
                    return result;
                }
                if (line == "EMPTY_RGN")
                {
                    emptyRegion = true;
                    continue;
                }

                string[] parts = line.Split('|');
                if (parts.Length >= 2 && parts[0] == "COLOR")
                {
                    int aci;
                    if (!int.TryParse(
                        parts[1],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out aci))
                    {
                        continue;
                    }
                    int trueColor = 0;
                    if (parts.Length >= 3 &&
                        IsDigitsOnly(parts[2]))
                    {
                        int.TryParse(
                            parts[2],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out trueColor);
                    }
                    bool duplicate = false;
                    for (int index = 0;
                        index < result.Colors.Count;
                        index++)
                    {
                        if (result.Colors[index].Aci == aci &&
                            result.Colors[index].TrueColor == trueColor)
                        {
                            duplicate = true;
                            break;
                        }
                    }
                    if (!duplicate)
                    {
                        result.Colors.Add(
                            new BhColorPair(aci, trueColor));
                    }
                }
                else if (parts.Length >= 2 && parts[0] == "RGN")
                {
                    string handle =
                        parts[1].Trim().ToUpperInvariant();
                    if (handle.Length > 0 &&
                        !result.RegionHandles.Contains(handle))
                    {
                        result.RegionHandles.Add(handle);
                    }
                }
            }

            if (emptyRegion && result.RegionHandles.Count == 0)
            {
                result.RegionHandles = new List<string>();
            }
            return result;
        }

        // V2 Source: src/autobh.py:268-271 (_parse_pick_colors)
        public static List<BhColorPair> ParsePickColors(string text)
        {
            return ParsePickResult(text).Colors;
        }

        // V2 Source: src/autobh.py:274-307 (_build_target_color_lisp)
        public static bool MatchesTargetColor(
            IList<BhColorPair> targetColors,
            int effectiveAci,
            int trueColor)
        {
            List<BhColorPair> pairs = NormalizeTargetColors(targetColors);
            if (pairs.Count == 0)
            {
                return true;
            }
            for (int index = 0; index < pairs.Count; index++)
            {
                BhColorPair pair = pairs[index];
                if (pair.TrueColor > 0)
                {
                    if (trueColor == pair.TrueColor)
                    {
                        return true;
                    }
                }
                else if (effectiveAci == pair.Aci &&
                    trueColor == 0)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/autobh.py:274-307 (_build_target_color_lisp)
        public static List<BhColorPair> NormalizeTargetColors(
            IList<BhColorPair> targetColors)
        {
            List<BhColorPair> pairs = new List<BhColorPair>();
            if (targetColors == null)
            {
                return pairs;
            }
            for (int index = 0; index < targetColors.Count; index++)
            {
                BhColorPair item = targetColors[index];
                if (item == null)
                {
                    continue;
                }
                if (item.Aci > 0 || item.TrueColor > 0)
                {
                    pairs.Add(new BhColorPair(
                        item.Aci,
                        Math.Max(0, item.TrueColor)));
                }
            }
            return pairs;
        }

        // V2 Source: src/autobh.py:115-120 (_filter_join_candidates)
        private static bool IsPolyline(string entityType)
        {
            return entityType == "LWPOLYLINE" ||
                entityType == "POLYLINE";
        }

        // V2 Source: src/autobh.py:122-132 (_filter_join_candidates)
        private static void AddGridPoint(
            Dictionary<GridKey, List<GridEntry>> grid,
            BhPoint point,
            int rowIndex,
            double cell)
        {
            GridKey key = new GridKey(
                (int)Math.Floor(point.X / cell),
                (int)Math.Floor(point.Y / cell));
            List<GridEntry> bucket;
            if (!grid.TryGetValue(key, out bucket))
            {
                bucket = new List<GridEntry>();
                grid[key] = bucket;
            }
            GridEntry entry = new GridEntry();
            entry.RowIndex = rowIndex;
            entry.Point = point;
            bucket.Add(entry);
        }

        // V2 Source: src/autobh.py:137-157 (_filter_join_candidates)
        private static bool HasNeighbor(
            Dictionary<GridKey, List<GridEntry>> grid,
            BhPoint point,
            int rowIndex,
            double cell,
            double tolSq)
        {
            int cellX = (int)Math.Floor(point.X / cell);
            int cellY = (int)Math.Floor(point.Y / cell);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    GridKey key = new GridKey(cellX + dx, cellY + dy);
                    List<GridEntry> bucket;
                    if (!grid.TryGetValue(key, out bucket))
                    {
                        continue;
                    }
                    for (int index = 0; index < bucket.Count; index++)
                    {
                        GridEntry other = bucket[index];
                        if (other.RowIndex == rowIndex)
                        {
                            continue;
                        }
                        double ddx = point.X - other.Point.X;
                        double ddy = point.Y - other.Point.Y;
                        if (ddx * ddx + ddy * ddy <= tolSq)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        // V2 Source: src/autobh.py:182-187 (_parse_scan_output)
        private static bool TryParsePair(string text, out BhPoint point)
        {
            point = null;
            string[] parts = (text ?? "").Split(',');
            if (parts.Length < 2)
            {
                return false;
            }
            double x;
            double y;
            if (!TryParseDouble(parts[0], out x) ||
                !TryParseDouble(parts[1], out y))
            {
                return false;
            }
            point = new BhPoint(x, y);
            return true;
        }

        // V2 Source: src/autobh.py:188-193 (_parse_scan_output)
        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse(
                (text ?? "").Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
        }

        // V2 Source: src/autobh.py:252 (_parse_pick_result)
        private static bool IsDigitsOnly(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] < '0' || text[index] > '9')
                {
                    return false;
                }
            }
            return true;
        }
    }
}
