using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PureCS.Core.Align
{
    public static partial class SpatialAndGeometry
    {
        private sealed class HorizontalPairCandidate
        {
            public HorizontalResultPairKey Key;
            public ScanText Text;
            public ScanContour Shape;
        }

        private sealed class ShapeEntry
        {
            public double X0;
            public double X1;
            public BBox Box;
            public ScanContour Shape;
        }

        public sealed class SapEntry
        {
            public double X0;
            public double X1;
            public double Y0;
            public double Y1;
            public ScanContour Row;
        }

        private sealed class RowIdentityKey
        {
            private readonly string _handle;
            private readonly ScanContour _row;

            public RowIdentityKey(ScanContour row)
            {
                _row = row;
                _handle = row == null ? null : row.Handle;
            }

            public override bool Equals(object obj)
            {
                RowIdentityKey other = obj as RowIdentityKey;
                if (other == null)
                {
                    return false;
                }
                if (!string.IsNullOrEmpty(_handle) && !string.IsNullOrEmpty(other._handle))
                {
                    return string.Equals(_handle, other._handle, StringComparison.Ordinal);
                }
                return object.ReferenceEquals(_row, other._row);
            }

            public override int GetHashCode()
            {
                return !string.IsNullOrEmpty(_handle)
                    ? _handle.GetHashCode()
                    : RuntimeHelpers.GetHashCode(_row);
            }
        }

        public sealed class LargeGrid
        {
            private readonly List<ScanContour> _rows;
            private List<SapEntry> _sapEntries;
            private List<double> _sapX0;
            private List<double> _sapX1Prefix;

            // V2 Source: src/core/align/spatial_and_geometry.py:166-201 (_LargeGrid)
            internal LargeGrid(IEnumerable<ScanContour> rows)
            {
                _rows = new List<ScanContour>();
                if (rows != null)
                {
                    foreach (ScanContour row in rows)
                    {
                        _rows.Add(row);
                    }
                }
                _sapEntries = new List<SapEntry>();
                _sapX0 = new List<double>();
                _sapX1Prefix = new List<double>();
                _rebuild_sap();
            }

            // V2 Source: src/core/align/spatial_and_geometry.py:176-201 (_LargeGrid._rebuild_sap)
            private void _rebuild_sap()
            {
                List<SapEntry> entries = new List<SapEntry>();
                for (int index = 0; index < _rows.Count; index++)
                {
                    ScanContour row = _rows[index];
                    BBox? box = LabelsAndProbe.BBoxOf(row);
                    if (!box.HasValue)
                    {
                        continue;
                    }
                    SapEntry entry = new SapEntry();
                    entry.X0 = box.Value.X0;
                    entry.X1 = box.Value.X1;
                    entry.Y0 = box.Value.Y0;
                    entry.Y1 = box.Value.Y1;
                    entry.Row = row;
                    entries.Add(entry);
                }
                AlignCollection.StableSort(entries, delegate(SapEntry first, SapEntry second)
                {
                    return first.X0.CompareTo(second.X0);
                });
                List<double> x0s = new List<double>();
                List<double> x1Prefix = new List<double>();
                bool hasRunning = false;
                double running = 0.0;
                for (int index = 0; index < entries.Count; index++)
                {
                    SapEntry entry = entries[index];
                    x0s.Add(entry.X0);
                    if (!hasRunning || entry.X1 > running)
                    {
                        running = entry.X1;
                        hasRunning = true;
                    }
                    x1Prefix.Add(running);
                }
                _sapEntries = entries;
                _sapX0 = x0s;
                _sapX1Prefix = x1Prefix;
            }

            internal List<ScanContour> Rows
            {
                get { return _rows; }
            }

            internal List<SapEntry> SapEntries
            {
                get { return _sapEntries; }
            }

            internal List<double> SapX0
            {
                get { return _sapX0; }
            }

            internal List<double> SapX1Prefix
            {
                get { return _sapX1Prefix; }
            }
        }

        public sealed class BBoxGrid
        {
            public Dictionary<GridCell, List<ScanContour>> Buckets;
            public LargeGrid Large;

            public BBoxGrid()
            {
                Buckets = new Dictionary<GridCell, List<ScanContour>>();
            }
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:176-201 (_LargeGrid._rebuild_sap)
        private static int BisectLeft(IList<double> values, double target, int lo, int hi)
        {
            while (lo < hi)
            {
                int middle = (lo + hi) / 2;
                if (values[middle] < target)
                {
                    lo = middle + 1;
                }
                else
                {
                    hi = middle;
                }
            }
            return lo;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:176-201 (_LargeGrid._rebuild_sap)
        private static int BisectRight(IList<double> values, double target, int lo, int hi)
        {
            while (lo < hi)
            {
                int middle = (lo + hi) / 2;
                if (target < values[middle])
                {
                    hi = middle;
                }
                else
                {
                    lo = middle + 1;
                }
            }
            return lo;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:176-201 (_LargeGrid._rebuild_sap)
        private static int BisectLeft(IList<double> values, double target)
        {
            return BisectLeft(values, target, 0, values.Count);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:176-201 (_LargeGrid._rebuild_sap)
        private static int BisectRight(IList<double> values, double target)
        {
            return BisectRight(values, target, 0, values.Count);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:18-25 (nearest_label_distance)
        public static double NearestLabelDistance(IList<ScanText> labels, BBox? box)
        {
            if (labels == null || labels.Count == 0 || !box.HasValue)
            {
                return double.PositiveInfinity;
            }
            List<Point2D> points = new List<Point2D>();
            for (int index = 0; index < labels.Count; index++)
            {
                Point2D? point = LabelsAndProbe.TextAnchor(labels[index]);
                if (point.HasValue)
                {
                    points.Add(point.Value);
                }
            }
            if (points.Count == 0)
            {
                return double.PositiveInfinity;
            }
            double best = double.PositiveInfinity;
            for (int index = 0; index < points.Count; index++)
            {
                double distance = PointBoxDistance(points[index], box.Value);
                if (distance < best)
                {
                    best = distance;
                }
            }
            return best;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:28-68 (_horizontal_result_pair_key)
        private static HorizontalResultPairKey _horizontal_result_pair_key(
            ScanText text,
            ScanContour shape)
        {
            BBox? textBox = LabelsAndProbe._text_visual_bbox(text);
            BBox? shapeBox = LabelsAndProbe.BBoxOf(shape);
            if (!textBox.HasValue || !shapeBox.HasValue)
            {
                return null;
            }
            Point2D textCenter = LabelsAndProbe.BBoxCenter(textBox.Value);
            Point2D shapeCenter = LabelsAndProbe.BBoxCenter(shapeBox.Value);
            double shapeWidth = Math.Max(shapeBox.Value.X1 - shapeBox.Value.X0, 50.0);
            double shapeHeight = Math.Max(shapeBox.Value.Y1 - shapeBox.Value.Y0, 100.0);
            double textWidth = Math.Max(textBox.Value.X1 - textBox.Value.X0, 20.0);
            if (textBox.Value.Y0 >
                shapeBox.Value.Y1 + Math.Max(shapeHeight * 0.5, 300.0))
            {
                return null;
            }
            if (shapeBox.Value.Y0 - textBox.Value.Y1 >
                Math.Max(shapeHeight * 2.5, 2500.0))
            {
                return null;
            }
            double xGap;
            if (textBox.Value.X1 < shapeBox.Value.X0)
            {
                xGap = shapeBox.Value.X0 - textBox.Value.X1;
            }
            else if (shapeBox.Value.X1 < textBox.Value.X0)
            {
                xGap = textBox.Value.X0 - shapeBox.Value.X1;
            }
            else
            {
                xGap = 0.0;
            }
            if (xGap > Math.Max(shapeWidth * 1.2, 350.0))
            {
                return null;
            }
            if (Math.Abs(textCenter.X - shapeCenter.X) >
                Math.Max(shapeWidth * 1.5 + textWidth * 0.8, 500.0))
            {
                return null;
            }
            double yDistance = 0.0;
            if (textBox.Value.Y1 < shapeBox.Value.Y0)
            {
                yDistance = shapeBox.Value.Y0 - textBox.Value.Y1;
            }
            else if (textBox.Value.Y0 > shapeBox.Value.Y1)
            {
                yDistance = textBox.Value.Y0 - shapeBox.Value.Y1;
            }
            double negativeArea = -(shape.Area.HasValue ? shape.Area.Value : 0.0);
            string handle = (shape.Handle ?? "").ToUpperInvariant();
            return new HorizontalResultPairKey(
                Math.Abs(textCenter.X - shapeCenter.X),
                xGap,
                AlignMath.RoundToEven(yDistance, 2),
                negativeArea,
                handle);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:72-147 (_horizontal_result_pairs)
        public static HorizontalResultPairs HorizontalResultPairs(
            IList<ScanText> labels,
            IList<ScanContour> pieces,
            IList<string> resultLayers)
        {
            Dictionary<string, bool> normalizedLayers = new Dictionary<string, bool>();
            if (resultLayers != null)
            {
                for (int index = 0; index < resultLayers.Count; index++)
                {
                    string layer = resultLayers[index] == null ? "None" : resultLayers[index];
                    string normalized = layer.Trim().ToUpperInvariant();
                    if (normalized.Length > 0)
                    {
                        normalizedLayers[normalized] = true;
                    }
                }
            }
            List<ScanText> resultLabels = new List<ScanText>();
            if (labels != null)
            {
                for (int index = 0; index < labels.Count; index++)
                {
                    ScanText text = labels[index];
                    string layer = (text.Layer ?? "").Trim().ToUpperInvariant();
                    if (normalizedLayers.ContainsKey(layer))
                    {
                        resultLabels.Add(text);
                    }
                }
            }
            List<ScanContour> resultShapes = new List<ScanContour>();
            if (pieces != null)
            {
                for (int index = 0; index < pieces.Count; index++)
                {
                    ScanContour shape = pieces[index];
                    string layer = (shape.Layer ?? "").Trim().ToUpperInvariant();
                    if (normalizedLayers.ContainsKey(layer))
                    {
                        resultShapes.Add(shape);
                    }
                }
            }
            HorizontalResultPairs output = new HorizontalResultPairs();
            if (resultLabels.Count == 0 || resultShapes.Count == 0)
            {
                return output;
            }

            List<ShapeEntry> shapeEntries = new List<ShapeEntry>();
            for (int index = 0; index < resultShapes.Count; index++)
            {
                ScanContour shape = resultShapes[index];
                BBox? shapeBox = LabelsAndProbe.BBoxOf(shape);
                if (shapeBox.HasValue)
                {
                    ShapeEntry entry = new ShapeEntry();
                    entry.X0 = shapeBox.Value.X0;
                    entry.X1 = shapeBox.Value.X1;
                    entry.Box = shapeBox.Value;
                    entry.Shape = shape;
                    shapeEntries.Add(entry);
                }
            }
            AlignCollection.StableSort(shapeEntries, delegate(ShapeEntry first, ShapeEntry second)
            {
                return first.X0.CompareTo(second.X0);
            });
            List<double> shapeX0s = new List<double>();
            List<double> shapeX1Prefix = new List<double>();
            bool hasRunning = false;
            double running = 0.0;
            for (int index = 0; index < shapeEntries.Count; index++)
            {
                ShapeEntry entry = shapeEntries[index];
                shapeX0s.Add(entry.X0);
                if (!hasRunning || entry.X1 > running)
                {
                    running = entry.X1;
                    hasRunning = true;
                }
                shapeX1Prefix.Add(running);
            }

            List<HorizontalPairCandidate> candidates = new List<HorizontalPairCandidate>();
            for (int textIndex = 0; textIndex < resultLabels.Count; textIndex++)
            {
                ScanText text = resultLabels[textIndex];
                BBox? textBox = LabelsAndProbe._text_visual_bbox(text);
                if (!textBox.HasValue)
                {
                    continue;
                }
                double textCenterX = (textBox.Value.X0 + textBox.Value.X1) * 0.5;
                double padX = Math.Max((textBox.Value.X1 - textBox.Value.X0) * 1.5, 600.0);
                double lowX = textBox.Value.X0 - padX;
                double highX = textBox.Value.X1 + padX;
                int highIndex = BisectRight(shapeX0s, highX);
                if (highIndex <= 0 || shapeX1Prefix[highIndex - 1] < lowX)
                {
                    continue;
                }
                int lowIndex = BisectLeft(shapeX1Prefix, lowX, 0, highIndex);
                for (int index = lowIndex; index < highIndex; index++)
                {
                    ShapeEntry entry = shapeEntries[index];
                    if (entry.X1 < lowX)
                    {
                        continue;
                    }
                    double shapeWidth = Math.Max(entry.Box.X1 - entry.Box.X0, 50.0);
                    double shapeCenterX = (entry.Box.X0 + entry.Box.X1) * 0.5;
                    if (Math.Abs(textCenterX - shapeCenterX) >
                        Math.Max(shapeWidth * 1.5 +
                            (textBox.Value.X1 - textBox.Value.X0) * 0.8, 500.0))
                    {
                        continue;
                    }
                    HorizontalResultPairKey key =
                        _horizontal_result_pair_key(text, entry.Shape);
                    if (key != null)
                    {
                        HorizontalPairCandidate candidate = new HorizontalPairCandidate();
                        candidate.Key = key;
                        candidate.Text = text;
                        candidate.Shape = entry.Shape;
                        candidates.Add(candidate);
                    }
                }
            }
            AlignCollection.StableSort(candidates, delegate(
                HorizontalPairCandidate first,
                HorizontalPairCandidate second)
            {
                int compare = first.Key.CompareTo(second.Key);
                if (compare != 0)
                {
                    return compare;
                }
                string firstHandle = (first.Text.Handle ?? "").ToUpperInvariant();
                string secondHandle = (second.Text.Handle ?? "").ToUpperInvariant();
                return string.CompareOrdinal(firstHandle, secondHandle);
            });

            for (int index = 0; index < candidates.Count; index++)
            {
                HorizontalPairCandidate candidate = candidates[index];
                string textHandle = (candidate.Text.Handle ?? "").ToUpperInvariant();
                string shapeHandle = (candidate.Shape.Handle ?? "").ToUpperInvariant();
                if (textHandle.Length == 0 || shapeHandle.Length == 0)
                {
                    continue;
                }
                if (output.UsedTexts.ContainsKey(textHandle) ||
                    output.UsedShapes.ContainsKey(shapeHandle))
                {
                    continue;
                }
                output.UsedTexts[textHandle] = true;
                output.UsedShapes[shapeHandle] = true;
                HorizontalPair pair = new HorizontalPair();
                pair.CenterDistance = candidate.Key.CenterDistance;
                pair.YDistanceRounded = candidate.Key.RoundedYDistance;
                pair.TextHandle = textHandle;
                pair.ShapeHandle = shapeHandle;
                pair.Text = candidate.Text;
                pair.Shape = candidate.Shape;
                output.Pairs.Add(pair);
            }
            return output;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:150-163 (_grid_cells)
        internal static List<GridCell> GridCells(BBox? box, double cellSize, int maxCells)
        {
            const double maxSafeCoord = 1.0e15;
            if (!box.HasValue || !AlignMath.IsFinite(cellSize) || cellSize <= 0.0)
            {
                return null;
            }
            double bx0 = box.Value.X0;
            double by0 = box.Value.Y0;
            double bx1 = box.Value.X1;
            double by1 = box.Value.Y1;
            if (!AlignMath.IsFinite(bx0) || !AlignMath.IsFinite(by0) ||
                !AlignMath.IsFinite(bx1) || !AlignMath.IsFinite(by1))
            {
                return null;
            }
            double dLeft = Math.Floor(bx0 / cellSize);
            double dBottom = Math.Floor(by0 / cellSize);
            double dRight = Math.Floor(bx1 / cellSize);
            double dTop = Math.Floor(by1 / cellSize);
            if (!AlignMath.IsFinite(dLeft) || !AlignMath.IsFinite(dBottom) ||
                !AlignMath.IsFinite(dRight) || !AlignMath.IsFinite(dTop) ||
                Math.Abs(dLeft) >= maxSafeCoord || Math.Abs(dBottom) >= maxSafeCoord ||
                Math.Abs(dRight) >= maxSafeCoord || Math.Abs(dTop) >= maxSafeCoord)
            {
                return null;
            }
            double dColumns = dRight - dLeft + 1.0;
            double dRows = dTop - dBottom + 1.0;
            if (dColumns <= 0.0 || dRows <= 0.0 ||
                dColumns > (double)maxCells || dRows > (double)maxCells ||
                dColumns * dRows > (double)maxCells)
            {
                return null;
            }
            long left = (long)dLeft;
            long bottom = (long)dBottom;
            long right = (long)dRight;
            long top = (long)dTop;
            List<GridCell> cells = new List<GridCell>();
            for (long column = left; column <= right; column++)
            {
                for (long row = bottom; row <= top; row++)
                {
                    cells.Add(new GridCell(column, row));
                }
            }
            return cells;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:150-163 (_grid_cells)
        internal static List<GridCell> GridCells(BBox? box, double cellSize)
        {
            return GridCells(box, cellSize, LabelsAndProbe.SPATIAL_GRID_MAX_CELLS);
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:204-229 (_query_large_grid)
        internal static List<ScanContour> QueryLargeGrid(LargeGrid large, BBox? box)
        {
            if (large == null)
            {
                return new List<ScanContour>();
            }
            List<SapEntry> entries = large.SapEntries;
            if (entries == null || !box.HasValue)
            {
                return new List<ScanContour>(large.Rows);
            }
            if (entries.Count == 0)
            {
                return new List<ScanContour>();
            }
            List<double> x0s = large.SapX0;
            List<double> x1Prefix = large.SapX1Prefix;
            double qx0 = box.Value.X0;
            double qy0 = box.Value.Y0;
            double qx1 = box.Value.X1;
            double qy1 = box.Value.Y1;
            int high = BisectRight(x0s, qx1);
            if (high <= 0 || x1Prefix[high - 1] < qx0)
            {
                return new List<ScanContour>();
            }
            int low = BisectLeft(x1Prefix, qx0, 0, high);
            List<ScanContour> result = new List<ScanContour>();
            for (int index = low; index < high; index++)
            {
                SapEntry entry = entries[index];
                if (entry.X1 < qx0)
                {
                    continue;
                }
                if (entry.Y1 < qy0 || entry.Y0 > qy1)
                {
                    continue;
                }
                result.Add(entry.Row);
            }
            return result;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:232-241 (_build_point_grid)
        public static Dictionary<GridCell, List<ScanText>> BuildPointGrid(
            IList<ScanText> rows,
            double cellSize)
        {
            Dictionary<GridCell, List<ScanText>> buckets =
                new Dictionary<GridCell, List<ScanText>>();
            if (rows == null || !AlignMath.IsFinite(cellSize) || cellSize <= 0.0)
            {
                return buckets;
            }
            const double maxSafeCoord = 1.0e15;
            for (int index = 0; index < rows.Count; index++)
            {
                ScanText row = rows[index];
                Point2D? point = LabelsAndProbe.TextAnchor(row);
                if (!point.HasValue ||
                    !AlignMath.IsFinite(point.Value.X) ||
                    !AlignMath.IsFinite(point.Value.Y))
                {
                    continue;
                }
                double gx = Math.Floor(point.Value.X / cellSize);
                double gy = Math.Floor(point.Value.Y / cellSize);
                if (!AlignMath.IsFinite(gx) || !AlignMath.IsFinite(gy) ||
                    Math.Abs(gx) >= maxSafeCoord || Math.Abs(gy) >= maxSafeCoord)
                {
                    continue;
                }
                GridCell key = new GridCell((long)gx, (long)gy);
                List<ScanText> bucket;
                if (!buckets.TryGetValue(key, out bucket))
                {
                    bucket = new List<ScanText>();
                    buckets[key] = bucket;
                }
                bucket.Add(row);
            }
            return buckets;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:244-251 (_query_point_grid)
        public static List<ScanText> QueryPointGrid(
            Dictionary<GridCell, List<ScanText>> buckets,
            IList<ScanText> rows,
            BBox? box,
            double cellSize)
        {
            List<GridCell> cells = GridCells(box, cellSize);
            if (cells == null)
            {
                List<ScanText> fallback = new List<ScanText>();
                if (rows != null)
                {
                    for (int index = 0; index < rows.Count; index++)
                    {
                        fallback.Add(rows[index]);
                    }
                }
                return fallback;
            }
            List<ScanText> result = new List<ScanText>();
            for (int index = 0; index < cells.Count; index++)
            {
                List<ScanText> bucket;
                if (buckets.TryGetValue(cells[index], out bucket))
                {
                    result.AddRange(bucket);
                }
            }
            return result;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:254-265 (_build_bbox_grid)
        public static BBoxGrid BuildBBoxGrid(IList<ScanContour> rows, double cellSize)
        {
            BBoxGrid grid = new BBoxGrid();
            List<ScanContour> largeRows = new List<ScanContour>();
            if (rows != null)
            {
                for (int index = 0; index < rows.Count; index++)
                {
                    ScanContour row = rows[index];
                    BBox? box = LabelsAndProbe.BBoxOf(row);
                    List<GridCell> cells = GridCells(box, cellSize);
                    if (cells == null)
                    {
                        largeRows.Add(row);
                        continue;
                    }
                    for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
                    {
                        List<ScanContour> bucket;
                        if (!grid.Buckets.TryGetValue(cells[cellIndex], out bucket))
                        {
                            bucket = new List<ScanContour>();
                            grid.Buckets[cells[cellIndex]] = bucket;
                        }
                        bucket.Add(row);
                    }
                }
            }
            grid.Large = new LargeGrid(largeRows);
            return grid;
        }

        // V2 Source: src/core/align/spatial_and_geometry.py:268-278 (_query_bbox_grid)
        public static List<ScanContour> QueryBBoxGrid(
            Dictionary<GridCell, List<ScanContour>> buckets,
            LargeGrid large,
            IList<ScanContour> rows,
            BBox? box,
            double cellSize)
        {
            List<GridCell> cells = GridCells(box, cellSize);
            if (cells == null)
            {
                List<ScanContour> fallback = new List<ScanContour>();
                if (rows != null)
                {
                    for (int index = 0; index < rows.Count; index++)
                    {
                        fallback.Add(rows[index]);
                    }
                }
                return fallback;
            }
            Dictionary<RowIdentityKey, ScanContour> found =
                new Dictionary<RowIdentityKey, ScanContour>();
            List<ScanContour> largeRows = QueryLargeGrid(large, box);
            for (int index = 0; index < largeRows.Count; index++)
            {
                ScanContour row = largeRows[index];
                found[new RowIdentityKey(row)] = row;
            }
            for (int index = 0; index < cells.Count; index++)
            {
                List<ScanContour> bucket;
                if (!buckets.TryGetValue(cells[index], out bucket))
                {
                    continue;
                }
                for (int rowIndex = 0; rowIndex < bucket.Count; rowIndex++)
                {
                    ScanContour row = bucket[rowIndex];
                    found[new RowIdentityKey(row)] = row;
                }
            }
            return new List<ScanContour>(found.Values);
        }
    }
}
