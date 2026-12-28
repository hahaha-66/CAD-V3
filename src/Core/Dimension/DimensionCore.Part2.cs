using System;
using System.Collections.Generic;
using System.Globalization;

namespace PureCS.Core.Dimension
{
    public static partial class DimensionCore
    {
        private sealed class CutAxis
        {
            public string Axis;
            public double Coord;
            public double Start;
            public double End;

            public CutAxis(string axis, double coord, double start, double end)
            {
                Axis = axis;
                Coord = coord;
                Start = start;
                End = end;
            }
        }

        private sealed class CutSeg
        {
            public double Start;
            public double End;
            public double Coord;

            public CutSeg(double start, double end, double coord)
            {
                Start = start;
                End = end;
                Coord = coord;
            }
        }

        private sealed class CutGroup
        {
            public string Axis;
            public double RefCoord;
            public List<CutSeg> Segs;

            public CutGroup(string axis, double refCoord, CutSeg first)
            {
                Axis = axis;
                RefCoord = refCoord;
                Segs = new List<CutSeg>();
                Segs.Add(first);
            }
        }

        private sealed class IndexedCutAxis
        {
            public int Index;
            public CutAxis Value;

            public IndexedCutAxis(int index, CutAxis value)
            {
                Index = index;
                Value = value;
            }
        }

        private sealed class SpanPair
        {
            public double Start;
            public double End;

            public SpanPair(double start, double end)
            {
                Start = start;
                End = end;
            }
        }

        // V2 Source: src/dimension_core.py:423-517 (_axis_of_cut)
        private static CutAxis AxisOfCut(DimensionCutLine line)
        {
            if (line == null || line.Pts == null || line.Pts.Count < 2)
            {
                return null;
            }
            List<object> rawBul = line.Bul != null ? line.Bul : new List<object>();
            bool isClosed = line.Closed;
            int maxBul = isClosed ? rawBul.Count : Math.Max(0, line.Pts.Count - 1);
            int checkLen = Math.Min(rawBul.Count, maxBul);
            for (int i = 0; i < checkLen; i++)
            {
                object bObj = rawBul[i];
                double bv = 0.0;
                if (PyTruthy(bObj))
                {
                    if (!TryPyFloat(bObj, out bv))
                    {
                        return null;
                    }
                }
                if (!IsFinite(bv) || Math.Abs(bv) > 1.0e-9)
                {
                    return null;
                }
            }

            List<DimensionPoint> values = new List<DimensionPoint>(line.Pts.Count);
            for (int i = 0; i < line.Pts.Count; i++)
            {
                object[] pt = line.Pts[i];
                if (pt == null || pt.Length < 2)
                {
                    return null;
                }
                double px;
                double py;
                if (!TryPyFloat(pt[0], out px) || !TryPyFloat(pt[1], out py))
                {
                    return null;
                }
                if (!IsFinite(px) || !IsFinite(py))
                {
                    return null;
                }
                values.Add(new DimensionPoint(px, py));
            }

            double xMin = values[0].X;
            double xMax = values[0].X;
            double yMin = values[0].Y;
            double yMax = values[0].Y;
            for (int i = 1; i < values.Count; i++)
            {
                double vx = values[i].X;
                double vy = values[i].Y;
                if (vx < xMin) xMin = vx;
                if (vx > xMax) xMax = vx;
                if (vy < yMin) yMin = vy;
                if (vy > yMax) yMax = vy;
            }

            double xSpan = xMax - xMin;
            double ySpan = yMax - yMin;
            double tiltX = Math.Max(CUT_TOLERANCE, xSpan * 0.009);
            double tiltY = Math.Max(CUT_TOLERANCE, ySpan * 0.009);

            CutAxis result;
            double span;
            DimensionPoint p0;
            DimensionPoint p1;
            if (ySpan <= tiltX && xSpan > CUT_TOLERANCE)
            {
                result = new CutAxis("horizontal", (yMin + yMax) / 2.0, xMin, xMax);
                span = xSpan;
                p0 = values[0];
                p1 = values[0];
                for (int i = 1; i < values.Count; i++)
                {
                    if (values[i].X < p0.X) p0 = values[i];
                    if (values[i].X > p1.X) p1 = values[i];
                }
            }
            else if (xSpan <= tiltY && ySpan > CUT_TOLERANCE)
            {
                result = new CutAxis("vertical", (xMin + xMax) / 2.0, yMin, yMax);
                span = ySpan;
                p0 = values[0];
                p1 = values[0];
                for (int i = 1; i < values.Count; i++)
                {
                    if (values[i].Y < p0.Y) p0 = values[i];
                    if (values[i].Y > p1.Y) p1 = values[i];
                }
            }
            else
            {
                return null;
            }

            if (values.Count > 2)
            {
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                double chord = Hypot(dx, dy);
                if (chord <= CUT_TOLERANCE)
                {
                    return null;
                }
                double ux = dx / chord;
                double uy = dy / chord;
                double perpTol = Math.Max(CUT_TOLERANCE, span * 0.002);
                for (int i = 0; i < values.Count; i++)
                {
                    double vx = values[i].X - p0.X;
                    double vy = values[i].Y - p0.Y;
                    double perp = Math.Abs(vx * (-uy) + vy * ux);
                    if (perp > perpTol)
                    {
                        return null;
                    }
                }
                bool folded = isClosed ||
                    (Hypot(values[0].X - values[values.Count - 1].X,
                           values[0].Y - values[values.Count - 1].Y) <= CUT_TOLERANCE);
                if (folded)
                {
                    double ox = values[0].X;
                    double oy = values[0].Y;
                    double twiceArea = 0.0;
                    int m = values.Count;
                    for (int i = 0; i < m; i++)
                    {
                        DimensionPoint a0 = values[i];
                        DimensionPoint a1 = values[(i + 1) % m];
                        twiceArea += ((a0.X - ox) * (a1.Y - oy) -
                                      (a1.X - ox) * (a0.Y - oy));
                    }
                    if (Math.Abs(0.5 * twiceArea) > perpTol * span)
                    {
                        return null;
                    }
                }
                else
                {
                    DimensionPoint q0 = values[0];
                    DimensionPoint q1 = values[values.Count - 1];
                    double qdx = q1.X - q0.X;
                    double qdy = q1.Y - q0.Y;
                    double qchord = Hypot(qdx, qdy);
                    if (qchord <= CUT_TOLERANCE)
                    {
                        return null;
                    }
                    double qux = qdx / qchord;
                    double quy = qdy / qchord;
                    double prevProj = 0.0;
                    for (int i = 1; i < values.Count; i++)
                    {
                        double proj = (values[i].X - q0.X) * qux + (values[i].Y - q0.Y) * quy;
                        if (proj < prevProj - CUT_TOLERANCE)
                        {
                            return null;
                        }
                        prevProj = proj;
                    }
                }
            }
            return result;
        }

        // V2 Source: src/dimension_core.py:520-558 (_merge_collinear_cuts)
        private static List<CutAxis> MergeCollinearCuts(
            IList<CutAxis> cutAxes,
            double coordTol,
            double gapTol)
        {
            if (cutAxes == null || cutAxes.Count == 0)
            {
                return new List<CutAxis>();
            }
            List<IndexedCutAxis> ordered = new List<IndexedCutAxis>(cutAxes.Count);
            for (int i = 0; i < cutAxes.Count; i++)
            {
                ordered.Add(new IndexedCutAxis(i, cutAxes[i]));
            }
            ordered.Sort(delegate(IndexedCutAxis a, IndexedCutAxis b)
            {
                int cmp = string.CompareOrdinal(a.Value.Axis, b.Value.Axis);
                if (cmp != 0) return cmp;
                cmp = a.Value.Coord.CompareTo(b.Value.Coord);
                if (cmp != 0) return cmp;
                cmp = a.Value.Start.CompareTo(b.Value.Start);
                if (cmp != 0) return cmp;
                cmp = a.Value.End.CompareTo(b.Value.End);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });

            List<CutGroup> groups = new List<CutGroup>();
            for (int i = 0; i < ordered.Count; i++)
            {
                CutAxis item = ordered[i].Value;
                CutSeg seg = new CutSeg(item.Start, item.End, item.Coord);
                if (groups.Count > 0 &&
                    groups[groups.Count - 1].Axis == item.Axis &&
                    Math.Abs(item.Coord - groups[groups.Count - 1].RefCoord) <= coordTol)
                {
                    groups[groups.Count - 1].Segs.Add(seg);
                }
                else
                {
                    groups.Add(new CutGroup(item.Axis, item.Coord, seg));
                }
            }

            List<IndexedCutAxis> mergedIndexed = new List<IndexedCutAxis>();
            int seq = 0;
            for (int g = 0; g < groups.Count; g++)
            {
                CutGroup grp = groups[g];
                grp.Segs.Sort(delegate(CutSeg a, CutSeg b)
                {
                    int cmp = a.Start.CompareTo(b.Start);
                    if (cmp != 0) return cmp;
                    return a.End.CompareTo(b.End);
                });
                double curS = grp.Segs[0].Start;
                double curE = grp.Segs[0].End;
                double sumC = grp.Segs[0].Coord;
                int cnt = 1;
                for (int i = 1; i < grp.Segs.Count; i++)
                {
                    CutSeg seg = grp.Segs[i];
                    if (seg.Start <= curE + gapTol)
                    {
                        if (seg.End > curE)
                        {
                            curE = seg.End;
                        }
                        sumC += seg.Coord;
                        cnt++;
                    }
                    else
                    {
                        mergedIndexed.Add(new IndexedCutAxis(
                            seq++,
                            new CutAxis(grp.Axis, sumC / (double)cnt, curS, curE)));
                        curS = seg.Start;
                        curE = seg.End;
                        sumC = seg.Coord;
                        cnt = 1;
                    }
                }
                mergedIndexed.Add(new IndexedCutAxis(
                    seq++,
                    new CutAxis(grp.Axis, sumC / (double)cnt, curS, curE)));
            }

            mergedIndexed.Sort(delegate(IndexedCutAxis a, IndexedCutAxis b)
            {
                int cmp = a.Value.Coord.CompareTo(b.Value.Coord);
                if (cmp != 0) return cmp;
                return a.Index.CompareTo(b.Index);
            });

            List<CutAxis> merged = new List<CutAxis>(mergedIndexed.Count);
            for (int i = 0; i < mergedIndexed.Count; i++)
            {
                merged.Add(mergedIndexed[i].Value);
            }
            return merged;
        }

        // V2 Source: src/dimension_core.py:561-573 (_cut_crosses_span)
        private static bool CutCrossesSpan(double start, double end, double low, double high)
        {
            if (start <= low + CUT_TOLERANCE && end >= high - CUT_TOLERANCE)
            {
                return true;
            }
            double span = high - low;
            double minPen = Math.Min(5.0, span * 0.15);
            if (start <= low + 1.0 && end >= low + minPen && end < high)
            {
                return true;
            }
            if (end >= high - 1.0 && start <= high - minPen && start > low)
            {
                return true;
            }
            return false;
        }

        // V2 Source: src/dimension_core.py:576-603 (_stagger_segment_texts)
        private static void StaggerSegmentTexts(
            IList<DimensionEntry> segDims,
            string axis,
            double textHeight)
        {
            if (segDims == null || segDims.Count < 2)
            {
                return;
            }
            double staggerStep = Math.Max(textHeight * 1.45, 5.0);
            List<double> tierEnds = new List<double>();
            for (int i = 0; i < segDims.Count; i++)
            {
                DimensionEntry dim = segDims[i];
                string txt = dim.DisplayText ?? "";
                double estW = Math.Max(
                    textHeight * 0.9,
                    textHeight * txt.Length * 0.72 * 1.15);
                double centerPos = axis == "horizontal" ? dim.Location.X : dim.Location.Y;
                double halfW = estW * 0.5;
                double curStart = centerPos - halfW;
                int tier = -1;
                for (int idx = 0; idx < tierEnds.Count; idx++)
                {
                    if (curStart >= tierEnds[idx])
                    {
                        tier = idx;
                        break;
                    }
                }
                if (tier < 0)
                {
                    tier = tierEnds.Count;
                    tierEnds.Add(centerPos + halfW);
                }
                else
                {
                    tierEnds[tier] = centerPos + halfW;
                }
                if (tier > 0)
                {
                    double tx = dim.TextLocation.X;
                    double ty = dim.TextLocation.Y;
                    if (axis == "horizontal")
                    {
                        dim.TextLocation = new DimensionPoint(tx, ty + tier * staggerStep);
                    }
                    else
                    {
                        dim.TextLocation = new DimensionPoint(tx + tier * staggerStep, ty);
                    }
                }
            }
        }

        // V2 Source: src/dimension_core.py:606-613 (_find_reference_line)
        private static DimensionCutLine FindReferenceLine(
            IList<DimensionCutLine> lines,
            DimensionReference reference)
        {
            string handle = reference != null ? NormalizeHandle(reference.Handle) : "";
            if (handle.Length == 0 || lines == null)
            {
                return null;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                DimensionCutLine line = lines[i];
                if (line != null && NormalizeHandle(line.H) == handle)
                {
                    return line;
                }
            }
            return null;
        }

        // V2 Source: src/dimension_core.py:616-627 (_segments)
        private static List<SpanPair> Segments(
            IList<double> edges,
            double low,
            double high,
            double minSeg)
        {
            double tol = Math.Max(CUT_TOLERANCE, minSeg);
            List<double> sortedEdges = new List<double>(edges);
            sortedEdges.Sort();
            List<double> values = new List<double>();
            values.Add(low);
            for (int i = 0; i < sortedEdges.Count; i++)
            {
                double value = sortedEdges[i];
                if (value <= values[values.Count - 1] + tol || value >= high - tol)
                {
                    continue;
                }
                values.Add(value);
            }
            values.Add(high);

            List<SpanPair> pairs = new List<SpanPair>();
            for (int i = 0; i < values.Count - 1; i++)
            {
                if ((values[i + 1] - values[i]) > tol)
                {
                    pairs.Add(new SpanPair(values[i], values[i + 1]));
                }
            }
            return pairs;
        }

        // V2 Source: src/dimension_core.py:630-854 (build_cutline_plan)
        public static DimensionPlan BuildCutlinePlan(
            IList<DimensionContour> contours,
            IList<DimensionCutLine> cutLines,
            IList<string> selectedHandles,
            IList<int> baselineColors,
            DimensionOptions options,
            DimensionReference reference)
        {
            DimensionOptions opts = options != null ? options : new DimensionOptions();
            Dictionary<string, bool> selectedSet = CollectSelectedHandles(selectedHandles);
            Dictionary<int, bool> colorSet = CollectColors(baselineColors);

            if (selectedSet.Count > 0 && colorSet.Count == 0 && contours != null)
            {
                for (int i = 0; i < contours.Count; i++)
                {
                    DimensionContour row = contours[i];
                    if (row == null)
                    {
                        continue;
                    }
                    string h = NormalizeHandle(row.Handle);
                    if (selectedSet.ContainsKey(h))
                    {
                        colorSet[EffectiveColor(row)] = true;
                    }
                }
            }

            string dimLayer = NormalizeLayer(opts.DimensionLayer, DIMENSION_LAYER);
            DimensionStyle planStyle = ResolveStyle(opts);
            DimensionPlan plan = new DimensionPlan();
            plan.SelectedHandles = SortedKeys(selectedSet);
            plan.BaselineColors = SortedInts(colorSet);
            plan.MatchedCount = 0;
            plan.HasSegmentedCount = true;
            plan.SegmentedCount = 0;
            plan.HasFallbackCount = true;
            plan.FallbackCount = 0;
            plan.Layer = dimLayer;
            plan.Style = planStyle;
            plan.Mode = "cutline";
            plan.HasCutReference = true;
            plan.CutReference = "";
            plan.HasCutAxis = true;
            plan.CutAxis = "";

            int decimals = planStyle.Decimals;
            if (selectedSet.Count > 0 && colorSet.Count == 0)
            {
                plan.Problems.Add("未能从所选对象中识别到有效基准颜色，请重新选择闭合图形。");
                return plan;
            }

            DimensionCutLine referenceLine = FindReferenceLine(cutLines, reference);
            if (referenceLine == null)
            {
                plan.Problems.Add(
                    "没有在当前图纸数据中找到手动选择的参考切割线，" +
                    "请重新点选一条直线、开放多段线或面积为 0 的退化闭合线。");
                return plan;
            }
            CutAxis referenceAxis = AxisOfCut(referenceLine);
            if (referenceAxis == null)
            {
                plan.Problems.Add("参考切割线不是水平或垂直直线，无法用于分段标注。");
                return plan;
            }
            string axisName = referenceAxis.Axis;
            int referenceColor;
            if (!TryPyInt(referenceLine.Eff, out referenceColor))
            {
                object refEff = reference != null ? reference.Eff : null;
                if (refEff == null || !PyTruthy(refEff))
                {
                    referenceColor = 0;
                }
                else if (!TryPyInt(refEff, out referenceColor))
                {
                    referenceColor = 0;
                }
            }
            if (referenceColor <= 0)
            {
                plan.Problems.Add("参考切割线的显示颜色无效，请重新点选。");
                return plan;
            }
            plan.CutReference = NormalizeHandle(referenceLine.H);
            plan.CutAxis = axisName;

            List<CutAxis> cutAxes = new List<CutAxis>();
            if (cutLines != null)
            {
                for (int i = 0; i < cutLines.Count; i++)
                {
                    DimensionCutLine line = cutLines[i];
                    if (line == null)
                    {
                        continue;
                    }
                    int effColor;
                    if (!TryPyInt(line.Eff, out effColor) || effColor != referenceColor)
                    {
                        continue;
                    }
                    CutAxis axis = AxisOfCut(line);
                    if (axis == null || axis.Axis != axisName)
                    {
                        continue;
                    }
                    cutAxes.Add(axis);
                }
            }

            if (cutAxes.Count == 0)
            {
                plan.Problems.Add("没有找到与参考切割线同显示色、同方向的切割线。");
                return plan;
            }

            cutAxes = MergeCollinearCuts(cutAxes, 0.5, 1.0);
            List<double> cutCoords = new List<double>(cutAxes.Count);
            for (int i = 0; i < cutAxes.Count; i++)
            {
                cutCoords.Add(cutAxes[i].Coord);
            }
            double textHeight = planStyle.TextHeight;

            List<DimensionPlanItem> items = new List<DimensionPlanItem>();
            int segmentedCount = 0;
            int fallbackCount = 0;
            List<DimensionSkippedItem> skipped = plan.Skipped;
            Dictionary<string, bool> skipLayers = new Dictionary<string, bool>(StringComparer.Ordinal);
            skipLayers[DIMENSION_LAYER.ToUpperInvariant()] = true;
            skipLayers[dimLayer.ToUpperInvariant()] = true;

            if (contours != null)
            {
                for (int i = 0; i < contours.Count; i++)
                {
                    DimensionContour row = contours[i];
                    if (row == null)
                    {
                        continue;
                    }
                    string handle = NormalizeHandle(row.Handle);
                    if (handle.Length == 0)
                    {
                        continue;
                    }
                    string layerKey = (row.Layer ?? "").Trim().ToUpperInvariant();
                    if (skipLayers.ContainsKey(layerKey))
                    {
                        continue;
                    }
                    if (!row.Closed)
                    {
                        continue;
                    }
                    if (colorSet.Count > 0 && !colorSet.ContainsKey(EffectiveColor(row)))
                    {
                        continue;
                    }
                    string etype = row.EntityType ?? "";
                    if (etype != "AcDbPolyline" && etype != "AcDbCircle")
                    {
                        continue;
                    }
                    string problem;
                    DimensionPlanItem item = BuildItem(row, opts, planStyle, out problem);
                    if (item == null)
                    {
                        skipped.Add(new DimensionSkippedItem(handle, problem));
                        continue;
                    }

                    double left = item.BBox.Left;
                    double bottom = item.BBox.Bottom;
                    double right = item.BBox.Right;
                    double top = item.BBox.Top;
                    double offset = item.Offset;
                    double clearance = TextClearance(planStyle);
                    List<DimensionEntry> dimensions = new List<DimensionEntry>();
                    List<double> verticalCuts = new List<double>();
                    List<double> horizontalCuts = new List<double>();
                    double roundHalf = 0.5 * Math.Pow(10.0, -decimals);
                    double edgeMargin;

                    if (axisName == "vertical")
                    {
                        edgeMargin = Math.Max(0.05, Math.Min(2.0, Math.Max(roundHalf, (right - left) * 0.005)));
                        int loIdx = BisectRight(cutCoords, left + edgeMargin, 0, cutCoords.Count);
                        int hiIdx = BisectLeft(cutCoords, right - edgeMargin, 0, cutCoords.Count);
                        for (int idx = loIdx; idx < hiIdx; idx++)
                        {
                            CutAxis ca = cutAxes[idx];
                            if (CutCrossesSpan(ca.Start, ca.End, bottom, top))
                            {
                                verticalCuts.Add(ca.Coord);
                            }
                        }
                    }
                    else
                    {
                        edgeMargin = Math.Max(0.05, Math.Min(2.0, Math.Max(roundHalf, (top - bottom) * 0.005)));
                        int loIdx = BisectRight(cutCoords, bottom + edgeMargin, 0, cutCoords.Count);
                        int hiIdx = BisectLeft(cutCoords, top - edgeMargin, 0, cutCoords.Count);
                        for (int idx = loIdx; idx < hiIdx; idx++)
                        {
                            CutAxis ca = cutAxes[idx];
                            if (CutCrossesSpan(ca.Start, ca.End, left, right))
                            {
                                horizontalCuts.Add(ca.Coord);
                            }
                        }
                    }

                    if (verticalCuts.Count == 0 && horizontalCuts.Count == 0)
                    {
                        item.HasCutCount = true;
                        item.CutCount = 0;
                        item.DimensionMode = "plain";
                        items.Add(item);
                        fallbackCount++;
                        continue;
                    }

                    if (etype == "AcDbCircle")
                    {
                        skipped.Add(new DimensionSkippedItem(handle, "圆有切割线，暂不支持分段标注"));
                        continue;
                    }

                    if (verticalCuts.Count > 0)
                    {
                        List<DimensionEntry> vSegDims = new List<DimensionEntry>();
                        List<SpanPair> pairs = Segments(verticalCuts, left, right, edgeMargin);
                        for (int p = 0; p < pairs.Count; p++)
                        {
                            double start = pairs[p].Start;
                            double end = pairs[p].End;
                            double midX = (start + end) / 2.0;
                            DimensionEntry d = new DimensionEntry();
                            d.Kind = "horizontal";
                            d.Text = "分段";
                            d.DisplayText = RoundedText(end - start, decimals);
                            d.P1 = new DimensionPoint(start, top);
                            d.P2 = new DimensionPoint(end, top);
                            d.Location = new DimensionPoint(midX, top + offset);
                            d.TextLocation = new DimensionPoint(midX, top + offset + clearance);
                            d.HasTextClearance = true;
                            d.TextClearance = clearance;
                            d.HasRotation = true;
                            d.Rotation = 0.0;
                            vSegDims.Add(d);
                        }
                        StaggerSegmentTexts(vSegDims, "horizontal", textHeight);
                        dimensions.AddRange(vSegDims);

                        DimensionEntry totalH = new DimensionEntry();
                        totalH.Kind = "vertical";
                        totalH.Text = "总高";
                        totalH.DisplayText = RoundedText(top - bottom, decimals);
                        totalH.P1 = new DimensionPoint(left, bottom);
                        totalH.P2 = new DimensionPoint(left, top);
                        totalH.Location = new DimensionPoint(left - offset, (bottom + top) / 2.0);
                        totalH.TextLocation = new DimensionPoint(left - offset - clearance, (bottom + top) / 2.0);
                        totalH.HasTextClearance = true;
                        totalH.TextClearance = clearance;
                        totalH.HasRotation = true;
                        totalH.Rotation = Math.PI / 2.0;
                        dimensions.Add(totalH);
                    }

                    if (horizontalCuts.Count > 0)
                    {
                        List<DimensionEntry> hSegDims = new List<DimensionEntry>();
                        List<SpanPair> pairs = Segments(horizontalCuts, bottom, top, edgeMargin);
                        for (int p = 0; p < pairs.Count; p++)
                        {
                            double start = pairs[p].Start;
                            double end = pairs[p].End;
                            double midY = (start + end) / 2.0;
                            DimensionEntry d = new DimensionEntry();
                            d.Kind = "vertical";
                            d.Text = "分段";
                            d.DisplayText = RoundedText(end - start, decimals);
                            d.P1 = new DimensionPoint(right, start);
                            d.P2 = new DimensionPoint(right, end);
                            d.Location = new DimensionPoint(right + offset, midY);
                            d.TextLocation = new DimensionPoint(right + offset + clearance, midY);
                            d.HasTextClearance = true;
                            d.TextClearance = clearance;
                            d.HasRotation = true;
                            d.Rotation = Math.PI / 2.0;
                            hSegDims.Add(d);
                        }
                        StaggerSegmentTexts(hSegDims, "vertical", textHeight);
                        dimensions.AddRange(hSegDims);

                        DimensionEntry totalW = new DimensionEntry();
                        totalW.Kind = "horizontal";
                        totalW.Text = "总宽";
                        totalW.DisplayText = RoundedText(right - left, decimals);
                        totalW.P1 = new DimensionPoint(left, top);
                        totalW.P2 = new DimensionPoint(right, top);
                        totalW.Location = new DimensionPoint((left + right) / 2.0, top + offset);
                        totalW.TextLocation = new DimensionPoint((left + right) / 2.0, top + offset + clearance);
                        totalW.HasTextClearance = true;
                        totalW.TextClearance = clearance;
                        totalW.HasRotation = true;
                        totalW.Rotation = 0.0;
                        dimensions.Add(totalW);
                    }

                    if (dimensions.Count == 0)
                    {
                        continue;
                    }
                    item.Dimensions = dimensions;
                    item.HasCutCount = true;
                    item.CutCount = verticalCuts.Count + horizontalCuts.Count;
                    item.DimensionMode = "cutline";
                    item.Center = new DimensionPoint((left + right) / 2.0, (bottom + top) / 2.0);
                    items.Add(item);
                    segmentedCount++;
                }
            }

            plan.Items = items;
            plan.MatchedCount = items.Count;
            plan.SegmentedCount = segmentedCount;
            plan.FallbackCount = fallbackCount;
            if (items.Count == 0)
            {
                plan.Problems.Add("没有找到可标注的同色闭合图形，未生成尺寸。");
            }
            return plan;
        }

        // V2 Source: src/dimension_core.py:857-880 (validate_plan)
        public static List<string> ValidatePlan(DimensionPlan plan)
        {
            List<string> problems = new List<string>();
            if (plan != null && plan.Problems != null)
            {
                problems.AddRange(plan.Problems);
            }
            string mode = (plan != null && plan.Mode != null && plan.Mode.Length > 0)
                ? plan.Mode
                : "plain";
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (plan != null && plan.Items != null)
            {
                for (int i = 0; i < plan.Items.Count; i++)
                {
                    DimensionPlanItem item = plan.Items[i];
                    string handle = item.Handle ?? "";
                    if (seen.ContainsKey(handle))
                    {
                        problems.Add("图形句柄重复：" + handle);
                    }
                    seen[handle] = true;
                    int dimCount = item.Dimensions != null ? item.Dimensions.Count : 0;
                    if (item.Kind == "circle")
                    {
                        if (dimCount != 1)
                        {
                            problems.Add("圆的直径尺寸计划无效：" + handle);
                        }
                    }
                    else if (mode == "plain" && dimCount != 2)
                    {
                        problems.Add("图形长宽尺寸计划无效：" + handle);
                    }
                    else if (mode == "cutline" && dimCount == 0)
                    {
                        problems.Add("切割线分段尺寸计划为空：" + handle);
                    }
                    if (item.Dimensions != null)
                    {
                        for (int d = 0; d < item.Dimensions.Count; d++)
                        {
                            DimensionEntry dim = item.Dimensions[d];
                            if (dim.P1 == null || dim.P2 == null)
                            {
                                problems.Add("尺寸端点无效：" + handle);
                            }
                            if (dim.DisplayText == null || dim.DisplayText.Length == 0)
                            {
                                problems.Add("尺寸文字为空：" + handle);
                            }
                        }
                    }
                }
            }
            if (plan != null)
            {
                plan.Problems = problems;
            }
            return problems;
        }

        private static bool PyTruthy(object value)
        {
            if (value == null) return false;
            if (value is bool) return (bool)value;
            string s = value as string;
            if (s != null) return s.Length > 0;
            if (value is int) return (int)value != 0;
            if (value is long) return (long)value != 0L;
            if (value is double) return (double)value != 0.0;
            if (value is float) return (float)value != 0.0f;
            if (value is decimal) return (decimal)value != 0m;
            return true;
        }

        private static bool TryPyFloat(object value, out double result)
        {
            result = 0.0;
            if (value == null) return false;
            if (value is double)
            {
                result = (double)value;
                return true;
            }
            if (value is float)
            {
                result = (float)value;
                return true;
            }
            if (value is int)
            {
                result = (int)value;
                return true;
            }
            if (value is long)
            {
                result = (long)value;
                return true;
            }
            if (value is decimal)
            {
                result = (double)(decimal)value;
                return true;
            }
            if (value is bool)
            {
                result = (bool)value ? 1.0 : 0.0;
                return true;
            }
            string s = value as string;
            if (s != null)
            {
                return double.TryParse(s.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out result);
            }
            return false;
        }

        private static bool TryPyInt(object value, out int result)
        {
            result = 0;
            if (value == null) return false;
            if (value is int)
            {
                result = (int)value;
                return true;
            }
            if (value is long)
            {
                long lv = (long)value;
                if (lv < int.MinValue || lv > int.MaxValue) return false;
                result = (int)lv;
                return true;
            }
            if (value is bool)
            {
                result = (bool)value ? 1 : 0;
                return true;
            }
            if (value is double)
            {
                double dv = (double)value;
                if (!IsFinite(dv) || dv < int.MinValue || dv > int.MaxValue) return false;
                result = (int)dv;
                return true;
            }
            if (value is float)
            {
                double dv = (float)value;
                if (!IsFinite(dv) || dv < int.MinValue || dv > int.MaxValue) return false;
                result = (int)dv;
                return true;
            }
            if (value is decimal)
            {
                decimal dec = (decimal)value;
                if (dec < int.MinValue || dec > int.MaxValue) return false;
                result = (int)dec;
                return true;
            }
            string s = value as string;
            if (s != null)
            {
                string trimmed = s.Trim();
                if (trimmed.Length == 0) return false;
                return int.TryParse(trimmed, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out result);
            }
            return false;
        }

        private static bool TryToDecimal(object value, out decimal result)
        {
            result = 0m;
            if (value == null) return false;
            if (value is decimal)
            {
                result = (decimal)value;
                return true;
            }
            if (value is int)
            {
                result = (int)value;
                return true;
            }
            if (value is long)
            {
                result = (long)value;
                return true;
            }
            if (value is bool)
            {
                result = (bool)value ? 1m : 0m;
                return true;
            }
            string text;
            if (value is double)
            {
                double dv = (double)value;
                if (!IsFinite(dv)) return false;
                text = dv.ToString("R", CultureInfo.InvariantCulture);
            }
            else if (value is float)
            {
                float fv = (float)value;
                if (float.IsNaN(fv) || float.IsInfinity(fv)) return false;
                text = fv.ToString("R", CultureInfo.InvariantCulture);
            }
            else
            {
                string s = value as string;
                if (s == null) return false;
                text = s.Trim();
            }
            if (text.Length == 0) return false;
            return decimal.TryParse(text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out result);
        }
    }
}
