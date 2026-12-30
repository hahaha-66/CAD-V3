using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Storage;

namespace PureCS.Tools.LayoutStressBench
{
    internal sealed class ShapeSpec
    {
        public string Label;
        public string Name;
        public string Category;
        public string EType;
        public bool HasBulge;
        public bool OversizeTall;
        public double Diameter;
        public string Tag;
        public double Area;
        public List<Point2D> Points;

        public ShapeSpec()
        {
            Points = new List<Point2D>();
        }
    }

    internal sealed class DatasetSpec
    {
        public double BoardW;
        public double BoardH;
        public double LeftMargin;
        public double RightMargin;
        public double TopMargin;
        public double BottomMargin;
        public double PieceGap;
        public List<ShapeSpec> Shapes;

        public DatasetSpec()
        {
            Shapes = new List<ShapeSpec>();
        }
    }

    public static class LayoutStressRunner
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: LayoutStressRunner.exe <input_json> <output_json>");
                return 2;
            }

            string inputPath = args[0];
            string outputPath = args[1];

            try
            {
                string jsonText = File.ReadAllText(inputPath, Encoding.UTF8);
                DatasetSpec dataset = ParseDataset(jsonText);

                string[] modes = new string[]
                {
                    OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER,
                    OptionsAndPieces.PACK_MODE_TAIL_REORDER,
                    OptionsAndPieces.PACK_MODE_COMPACT
                };

                List<object> modeResults = new List<object>();
                bool allClean = true;

                for (int mi = 0; mi < modes.Length; mi++)
                {
                    Dictionary<string, object> resObj = RunMode(dataset, modes[mi]);
                    modeResults.Add(resObj);

                    int placed = Convert.ToInt32(resObj["placed_count"], Inv);
                    int total = Convert.ToInt32(resObj["total_count"], Inv);
                    double minGap = Convert.ToDouble(resObj["min_pairwise_gap_mm"], Inv);
                    if (placed != total || minGap < dataset.PieceGap - 0.5)
                    {
                        allClean = false;
                    }
                }

                Dictionary<string, object> root = new Dictionary<string, object>();
                root["board_w"] = dataset.BoardW;
                root["board_h"] = dataset.BoardH;
                root["left_margin"] = dataset.LeftMargin;
                root["right_margin"] = dataset.RightMargin;
                root["top_margin"] = dataset.TopMargin;
                root["bottom_margin"] = dataset.BottomMargin;
                root["piece_gap"] = dataset.PieceGap;
                root["total_count"] = dataset.Shapes.Count;
                root["results"] = modeResults;

                string outJson = MiniJson.Serialize(root, false, false, -1);
                string outDir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }
                File.WriteAllText(outputPath, outJson, new UTF8Encoding(false));

                PrintSummary(modeResults, dataset.PieceGap);
                return allClean ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("STRESS_BENCH_ERROR: " + ex.ToString());
                return 3;
            }
        }

        private static double GetDouble(Dictionary<string, object> map, string key, double fallback)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null)
            {
                return fallback;
            }
            return Convert.ToDouble(val, Inv);
        }

        private static string GetString(Dictionary<string, object> map, string key, string fallback)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null)
            {
                return fallback;
            }
            return Convert.ToString(val, Inv);
        }

        private static bool GetBool(Dictionary<string, object> map, string key, bool fallback)
        {
            object val;
            if (!map.TryGetValue(key, out val) || val == null)
            {
                return fallback;
            }
            return Convert.ToBoolean(val, Inv);
        }

        private static DatasetSpec ParseDataset(string jsonText)
        {
            Dictionary<string, object> root = MiniJson.Parse(jsonText) as Dictionary<string, object>;
            if (root == null)
            {
                throw new InvalidDataException("Root JSON must be an object.");
            }
            DatasetSpec ds = new DatasetSpec();
            ds.BoardW = GetDouble(root, "board_w", 2440.0);
            ds.BoardH = GetDouble(root, "board_h", 1220.0);
            ds.LeftMargin = GetDouble(root, "left_margin", 15.0);
            ds.RightMargin = GetDouble(root, "right_margin", 15.0);
            ds.TopMargin = GetDouble(root, "top_margin", 15.0);
            ds.BottomMargin = GetDouble(root, "bottom_margin", 15.0);
            ds.PieceGap = GetDouble(root, "piece_gap", 15.0);

            List<object> shapesList = root["shapes"] as List<object>;
            if (shapesList == null)
            {
                throw new InvalidDataException("Missing shapes array.");
            }
            for (int i = 0; i < shapesList.Count; i++)
            {
                Dictionary<string, object> sm = shapesList[i] as Dictionary<string, object>;
                if (sm == null) continue;
                ShapeSpec s = new ShapeSpec();
                s.Label = GetString(sm, "label", "P" + (i + 1).ToString(Inv));
                s.Name = GetString(sm, "name", s.Label);
                s.Category = GetString(sm, "category", "basic");
                s.EType = GetString(sm, "etype", "AcDbPolyline");
                s.HasBulge = GetBool(sm, "has_bulge", false);
                s.OversizeTall = GetBool(sm, "oversize_tall", false);
                s.Diameter = GetDouble(sm, "diameter", 0.0);
                s.Tag = GetString(sm, "tag", "");
                s.Area = GetDouble(sm, "area", 0.0);

                List<object> ptsObj = sm["points"] as List<object>;
                if (ptsObj != null)
                {
                    for (int pi = 0; pi < ptsObj.Count; pi++)
                    {
                        List<object> pair = ptsObj[pi] as List<object>;
                        if (pair != null && pair.Count >= 2)
                        {
                            double px = Convert.ToDouble(pair[0], Inv);
                            double py = Convert.ToDouble(pair[1], Inv);
                            s.Points.Add(new Point2D(px, py));
                        }
                    }
                }
                ds.Shapes.Add(s);
            }
            return ds;
        }

        private static double PolygonSignedArea(List<Point2D> pts)
        {
            double sum = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Point2D a = pts[i];
                Point2D b = pts[(i + 1) % n];
                sum += a.X * b.Y - b.X * a.Y;
            }
            return 0.5 * sum;
        }

        private static double PolygonPerimeter(List<Point2D> pts)
        {
            double len = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Point2D a = pts[i];
                Point2D b = pts[(i + 1) % n];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                len += Math.Sqrt(dx * dx + dy * dy);
            }
            return len;
        }

        private static double NormalizedAngleDeltaRad(double a, double b)
        {
            return AlignMath.PyMod(a - b + Math.PI, 2.0 * Math.PI) - Math.PI;
        }

        private static Dictionary<string, object> RunMode(DatasetSpec ds, string mode)
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            Dictionary<string, ShapeSpec> specByLabel = new Dictionary<string, ShapeSpec>();
            Dictionary<string, double> baseLeftAngle = new Dictionary<string, double>();
            List<AlignGroup> groups = new List<AlignGroup>();
            ScanData scan = new ScanData();
            scan.VerticesMap = verts;
            AlignPlan plan = new AlignPlan();
            plan.Groups = groups;
            plan.SelectedHandles = new List<string>();

            // Spread parts cleanly on non-overlapping grid cells to mimic real scattered CAD sheet
            double cellW = 1700.0;
            double cellH = 1700.0;
            int cols = 10;

            for (int i = 0; i < ds.Shapes.Count; i++)
            {
                ShapeSpec s = ds.Shapes[i];
                specByLabel[s.Label] = s;
                double ox = (i % cols) * cellW;
                double oy = (i / cols) * cellH;
                string handle = "H_" + s.Label;

                List<Point2D> pts = new List<Point2D>(s.Points.Count);
                double minX = double.PositiveInfinity;
                double minY = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double maxY = double.NegativeInfinity;
                for (int pi = 0; pi < s.Points.Count; pi++)
                {
                    double x = s.Points[pi].X + ox;
                    double y = s.Points[pi].Y + oy;
                    pts.Add(new Point2D(x, y));
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
                verts[handle] = pts;

                ScanContour c = new ScanContour();
                c.Handle = handle;
                c.EType = s.EType;
                c.Layer = "0";
                c.Closed = true;
                c.Flags = 1;

                if (s.EType == "AcDbCircle")
                {
                    double r = s.Diameter * 0.5;
                    double cx = ox + r;
                    double cy = oy + r;
                    c.P10 = new Point2D(cx, cy);
                    c.Radius = r;
                    c.Area = Math.PI * r * r;
                    c.Length = 2.0 * Math.PI * r;
                    c.LL = new Point2D(cx - r, cy - r);
                    c.UR = new Point2D(cx + r, cy + r);
                    c.Bulges = new List<double>();
                    minX = c.LL.Value.X;
                    minY = c.LL.Value.Y;
                    maxX = c.UR.Value.X;
                    maxY = c.UR.Value.Y;
                }
                else
                {
                    c.Area = Math.Abs(PolygonSignedArea(pts));
                    c.Length = PolygonPerimeter(pts);
                    c.LL = new Point2D(minX, minY);
                    c.UR = new Point2D(maxX, maxY);
                    List<double> bulges = new List<double>(pts.Count);
                    for (int bi = 0; bi < pts.Count; bi++)
                    {
                        // Tiny non-zero bulge triggers explicit curve check (>1e-5) with <0.2mm sagitta distortion
                        bulges.Add((s.HasBulge && bi == 0) ? 0.005 : 0.0);
                    }
                    c.Bulges = bulges;
                }

                AlignGroup g = new AlignGroup();
                g.Label = s.Label;
                g.BBox = new BBox(minX, minY, maxX, maxY);
                g.Members = new List<ScanContour>();
                g.Members.Add(c);
                g.Anchor = c;

                ScanText t = new ScanText();
                t.Handle = "T_" + handle;
                t.EType = "AcDbText";
                t.Label = s.Label;
                t.Raw = s.Label;
                t.Text = s.Label;
                t.Height = 30.0;
                t.Width = 60.0;
                t.Insert = new Point2D(minX + 5.0, minY + 5.0);
                t.LL = new Point2D(minX + 5.0, minY + 5.0);
                t.UR = new Point2D(minX + 65.0, minY + 35.0);
                g.Text = t;

                if (s.Category == "curve")
                {
                    LeftFacingRotationResult lfr = DeviationAndRotation.LeftFacingRotation(g.Members, verts);
                    baseLeftAngle[s.Label] = lfr.Angle;
                }

                groups.Add(g);
                scan.Contours.Add(c);
                scan.Texts.Add(t);
                plan.SelectedHandles.Add(handle);
            }

            Dictionary<string, object> rawOpts = new Dictionary<string, object>();
            rawOpts["board_w"] = ds.BoardW;
            rawOpts["board_h"] = ds.BoardH;
            rawOpts["left_margin"] = ds.LeftMargin;
            rawOpts["right_margin"] = ds.RightMargin;
            rawOpts["top_margin"] = ds.TopMargin;
            rawOpts["bottom_margin"] = ds.BottomMargin;
            rawOpts["piece_gap"] = ds.PieceGap;
            rawOpts["pack_mode"] = mode;

            Stopwatch sw = Stopwatch.StartNew();
            LayoutResult res = OrchestrateAndValidate.layout_selected(plan, scan, plan.SelectedHandles, rawOpts);
            sw.Stop();

            double innerW = ds.BoardW - ds.LeftMargin - ds.RightMargin;
            double innerH = ds.BoardH - ds.TopMargin - ds.BottomMargin;
            double boardArea = ds.BoardW * ds.BoardH;

            double totalUsedW = 0.0;
            double lastUsedW = 0.0;
            double totalFillSum = 0.0;
            double fullFillSum = 0.0;
            int fullCount = 0;

            double minGap = double.PositiveInfinity;
            string minGapPair = "";
            int minGapBoard = -1;

            int curveTotal = 0;
            int curveLeftOk = 0;
            List<object> curveIssues = new List<object>();

            List<object> boardsJson = new List<object>();
            for (int bi = 0; bi < res.Boards.Count; bi++)
            {
                BoardState board = res.Boards[bi];
                double bx0 = board.InnerBox.X0;
                double maxX1 = bx0;
                double usedArea = 0.0;

                List<List<Point2D>> polys = new List<List<Point2D>>(board.Items.Count);
                List<object> itemsJson = new List<object>();
                for (int ii = 0; ii < board.Items.Count; ii++)
                {
                    BoardItem item = board.Items[ii];
                    if (item.ShapeTarget.X1 > maxX1) maxX1 = item.ShapeTarget.X1;
                    ShapeSpec spec;
                    specByLabel.TryGetValue(item.Label, out spec);
                    if (spec != null)
                    {
                        usedArea += spec.Area;
                    }

                    List<Point2D> poly = TransformItemPolygon(item, verts);
                    polys.Add(poly);

                    bool leftOk = true;
                    double angleDeltaDeg = 0.0;
                    double bendScore = 0.0;
                    if (spec != null && spec.Category == "curve")
                    {
                        curveTotal++;
                        double baseAng = baseLeftAngle[item.Label];
                        angleDeltaDeg = NormalizedAngleDeltaRad(item.RotationAngle, baseAng) * 180.0 / Math.PI;
                        bendScore = OptionsAndPieces._bend_score_at(item.Members, verts, item.RotationPoint, item.RotationAngle);
                        double absD = Math.Abs(angleDeltaDeg);
                        if (spec.OversizeTall)
                        {
                            // Oversize tall arcs must tilt <= 45 deg and stay left-facing (not 90 deg horizontal or 180 deg right-facing)
                            leftOk = absD >= 0.5 && absD <= 46.0;
                        }
                        else
                        {
                            leftOk = absD <= 1.5;
                        }
                        if (leftOk)
                        {
                            curveLeftOk++;
                        }
                        else
                        {
                            curveIssues.Add(string.Format(Inv,
                                "{0}(B{1}):delta={2:F1}deg,bend={3:F4},reason={4}",
                                item.Label, bi + 1, angleDeltaDeg, bendScore, item.RotationReason ?? ""));
                        }
                    }

                    List<object> ptsOut = new List<object>(poly.Count);
                    for (int pi = 0; pi < poly.Count; pi++)
                    {
                        List<object> xy = new List<object>(2);
                        xy.Add(Math.Round(poly[pi].X, 2));
                        xy.Add(Math.Round(poly[pi].Y, 2));
                        ptsOut.Add(xy);
                    }

                    Dictionary<string, object> itemObj = new Dictionary<string, object>();
                    itemObj["label"] = item.Label;
                    itemObj["category"] = spec != null ? spec.Category : "basic";
                    itemObj["etype"] = spec != null ? spec.EType : "AcDbPolyline";
                    itemObj["tag"] = spec != null ? spec.Tag : "";
                    itemObj["has_bulge"] = spec != null && spec.HasBulge;
                    itemObj["oversize_tall"] = spec != null && spec.OversizeTall;
                    itemObj["diameter"] = spec != null ? spec.Diameter : 0.0;
                    itemObj["rotation_deg"] = Math.Round(item.RotationAngle * 180.0 / Math.PI, 2);
                    itemObj["angle_delta_deg"] = Math.Round(angleDeltaDeg, 2);
                    itemObj["bend_score"] = Math.Round(bendScore, 4);
                    itemObj["curve_left_ok"] = leftOk;
                    itemObj["rotation_reason"] = item.RotationReason ?? "";
                    itemObj["points"] = ptsOut;
                    itemsJson.Add(itemObj);
                }

                // Exact pairwise distance check (analytical for circles!)
                for (int i = 0; i < board.Items.Count; i++)
                {
                    for (int j = i + 1; j < board.Items.Count; j++)
                    {
                        double d = ItemMinDistance(board.Items[i], polys[i], board.Items[j], polys[j]);
                        if (d < minGap)
                        {
                            minGap = d;
                            minGapPair = board.Items[i].Label + "-" + board.Items[j].Label;
                            minGapBoard = bi + 1;
                        }
                    }
                }

                double usedW = maxX1 - bx0;
                if (usedW < 0.0) usedW = 0.0;
                double fillPct = boardArea > 0.0 ? (usedArea / boardArea * 100.0) : 0.0;
                totalUsedW += usedW;
                totalFillSum += fillPct;
                if (bi == res.Boards.Count - 1)
                {
                    lastUsedW = usedW;
                }
                else
                {
                    fullFillSum += fillPct;
                    fullCount++;
                }

                Dictionary<string, object> bObj = new Dictionary<string, object>();
                bObj["index"] = bi + 1;
                bObj["box"] = MakeBoxArr(board.Box);
                bObj["inner_box"] = MakeBoxArr(board.InnerBox);
                bObj["used_width"] = Math.Round(usedW, 1);
                bObj["remaining_width"] = Math.Round(Math.Max(0.0, innerW - usedW), 1);
                bObj["fill_pct"] = Math.Round(fillPct, 2);
                bObj["item_count"] = board.Items.Count;
                bObj["items"] = itemsJson;
                boardsJson.Add(bObj);
            }

            double avgFill = res.Boards.Count > 0 ? totalFillSum / res.Boards.Count : 0.0;
            double fullAvgFill = fullCount > 0 ? fullFillSum / fullCount : avgFill;

            List<object> problemsOut = new List<object>();
            if (res.Problems != null)
            {
                for (int pi = 0; pi < res.Problems.Count; pi++)
                {
                    problemsOut.Add(res.Problems[pi]);
                }
            }

            Dictionary<string, object> modeObj = new Dictionary<string, object>();
            modeObj["mode"] = mode;
            modeObj["board_count"] = res.Boards.Count;
            modeObj["placed_count"] = res.Items.Count;
            modeObj["total_count"] = ds.Shapes.Count;
            modeObj["total_used_width"] = Math.Round(totalUsedW, 1);
            modeObj["last_board_used_width"] = Math.Round(lastUsedW, 1);
            modeObj["inner_w"] = Math.Round(innerW, 1);
            modeObj["inner_h"] = Math.Round(innerH, 1);
            modeObj["avg_fill_pct"] = Math.Round(avgFill, 2);
            modeObj["full_board_avg_fill_pct"] = Math.Round(fullAvgFill, 2);
            modeObj["min_pairwise_gap_mm"] = minGap == double.PositiveInfinity ? -1.0 : Math.Round(minGap, 2);
            modeObj["min_gap_pair"] = minGapPair;
            modeObj["min_gap_board"] = minGapBoard;
            modeObj["curve_left_ok_count"] = curveLeftOk;
            modeObj["curve_total_count"] = curveTotal;
            modeObj["curve_issues"] = curveIssues;
            modeObj["elapsed_ms"] = sw.ElapsedMilliseconds;
            modeObj["problems"] = problemsOut;
            modeObj["boards"] = boardsJson;
            return modeObj;
        }

        private static List<object> MakeBoxArr(BBox b)
        {
            List<object> arr = new List<object>(4);
            arr.Add(Math.Round(b.X0, 2));
            arr.Add(Math.Round(b.Y0, 2));
            arr.Add(Math.Round(b.X1, 2));
            arr.Add(Math.Round(b.Y1, 2));
            return arr;
        }

        private static List<Point2D> TransformItemPolygon(
            BoardItem item,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<Point2D> result = new List<Point2D>();
            if (item.Members == null || item.Members.Count == 0) return result;
            List<Point2D> src;
            if (!vertices.TryGetValue(item.Members[0].Handle, out src) || src == null)
            {
                return result;
            }
            for (int i = 0; i < src.Count; i++)
            {
                Point2D rp = DeviationAndRotation.RotatePoint(
                    src[i], item.RotationPoint, item.RotationAngle);
                result.Add(new Point2D(rp.X + item.ShapeDx, rp.Y + item.ShapeDy));
            }
            return result;
        }

        private static double ItemMinDistance(
            BoardItem ia, List<Point2D> polyA,
            BoardItem ib, List<Point2D> polyB)
        {
            bool ca = ia.Members != null && ia.Members.Count > 0 && ia.Members[0].EType == "AcDbCircle" && ia.Members[0].P10.HasValue && ia.Members[0].Radius.HasValue;
            bool cb = ib.Members != null && ib.Members.Count > 0 && ib.Members[0].EType == "AcDbCircle" && ib.Members[0].P10.HasValue && ib.Members[0].Radius.HasValue;
            if (ca && cb)
            {
                Point2D oa = DeviationAndRotation.RotatePoint(ia.Members[0].P10.Value, ia.RotationPoint, ia.RotationAngle);
                oa = new Point2D(oa.X + ia.ShapeDx, oa.Y + ia.ShapeDy);
                Point2D ob = DeviationAndRotation.RotatePoint(ib.Members[0].P10.Value, ib.RotationPoint, ib.RotationAngle);
                ob = new Point2D(ob.X + ib.ShapeDx, ob.Y + ib.ShapeDy);
                double dx = ob.X - oa.X;
                double dy = ob.Y - oa.Y;
                double d = Math.Sqrt(dx * dx + dy * dy) - ia.Members[0].Radius.Value - ib.Members[0].Radius.Value;
                return d < 0.0 ? 0.0 : d;
            }
            if (ca)
            {
                Point2D oa = DeviationAndRotation.RotatePoint(ia.Members[0].P10.Value, ia.RotationPoint, ia.RotationAngle);
                oa = new Point2D(oa.X + ia.ShapeDx, oa.Y + ia.ShapeDy);
                return CircleToPolyDistance(oa, ia.Members[0].Radius.Value, polyB);
            }
            if (cb)
            {
                Point2D ob = DeviationAndRotation.RotatePoint(ib.Members[0].P10.Value, ib.RotationPoint, ib.RotationAngle);
                ob = new Point2D(ob.X + ib.ShapeDx, ob.Y + ib.ShapeDy);
                return CircleToPolyDistance(ob, ib.Members[0].Radius.Value, polyA);
            }
            return PolygonMinDistance(polyA, polyB);
        }

        private static double CircleToPolyDistance(Point2D center, double radius, List<Point2D> poly)
        {
            if (poly.Count == 0) return double.PositiveInfinity;
            if (PointInPolygon(center, poly)) return 0.0;
            double best = double.PositiveInfinity;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                double d = PointToSegmentDist(center, poly[i], poly[(i + 1) % n]);
                if (d < best) best = d;
            }
            double gap = best - radius;
            return gap < 0.0 ? 0.0 : gap;
        }

        private static double PointToSegmentDist(Point2D p, Point2D a, Point2D b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            if (len2 <= 1.0e-12)
            {
                double px = p.X - a.X;
                double py = p.Y - a.Y;
                return Math.Sqrt(px * px + py * py);
            }
            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            double cx = a.X + t * dx;
            double cy = a.Y + t * dy;
            double ex = p.X - cx;
            double ey = p.Y - cy;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        private static double Cross(Point2D o, Point2D a, Point2D b)
        {
            return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        }

        private static bool OnSegment(Point2D p, Point2D a, Point2D b)
        {
            return p.X >= Math.Min(a.X, b.X) - 1.0e-9 &&
                p.X <= Math.Max(a.X, b.X) + 1.0e-9 &&
                p.Y >= Math.Min(a.Y, b.Y) - 1.0e-9 &&
                p.Y <= Math.Max(a.Y, b.Y) + 1.0e-9;
        }

        private static bool SegmentsIntersect(Point2D a, Point2D b, Point2D c, Point2D d)
        {
            double d1 = Cross(c, d, a);
            double d2 = Cross(c, d, b);
            double d3 = Cross(a, b, c);
            double d4 = Cross(a, b, d);
            if (((d1 > 1.0e-9 && d2 < -1.0e-9) || (d1 < -1.0e-9 && d2 > 1.0e-9)) &&
                ((d3 > 1.0e-9 && d4 < -1.0e-9) || (d3 < -1.0e-9 && d4 > 1.0e-9)))
            {
                return true;
            }
            if (Math.Abs(d1) <= 1.0e-9 && OnSegment(a, c, d)) return true;
            if (Math.Abs(d2) <= 1.0e-9 && OnSegment(b, c, d)) return true;
            if (Math.Abs(d3) <= 1.0e-9 && OnSegment(c, a, b)) return true;
            if (Math.Abs(d4) <= 1.0e-9 && OnSegment(d, a, b)) return true;
            return false;
        }

        private static bool PointInPolygon(Point2D p, List<Point2D> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Point2D pi = poly[i];
                Point2D pj = poly[j];
                bool cond = ((pi.Y > p.Y) != (pj.Y > p.Y)) &&
                    (p.X < (pj.X - pi.X) * (p.Y - pi.Y) / (pj.Y - pi.Y) + pi.X);
                if (cond) inside = !inside;
            }
            return inside;
        }

        private static double PolygonMinDistance(List<Point2D> a, List<Point2D> b)
        {
            if (a.Count == 0 || b.Count == 0) return double.PositiveInfinity;
            int na = a.Count;
            int nb = b.Count;
            for (int i = 0; i < na; i++)
            {
                Point2D a1 = a[i];
                Point2D a2 = a[(i + 1) % na];
                for (int j = 0; j < nb; j++)
                {
                    Point2D b1 = b[j];
                    Point2D b2 = b[(j + 1) % nb];
                    if (SegmentsIntersect(a1, a2, b1, b2)) return 0.0;
                }
            }
            if (PointInPolygon(a[0], b) || PointInPolygon(b[0], a)) return 0.0;
            double best = double.PositiveInfinity;
            for (int i = 0; i < na; i++)
            {
                for (int j = 0; j < nb; j++)
                {
                    double d = PointToSegmentDist(a[i], b[j], b[(j + 1) % nb]);
                    if (d < best) best = d;
                }
            }
            for (int j = 0; j < nb; j++)
            {
                for (int i = 0; i < na; i++)
                {
                    double d = PointToSegmentDist(b[j], a[i], a[(i + 1) % na]);
                    if (d < best) best = d;
                }
            }
            return best;
        }

        private static void PrintSummary(List<object> modeResults, double targetGap)
        {
            double baseWidth = 0.0;
            for (int i = 0; i < modeResults.Count; i++)
            {
                Dictionary<string, object> r = (Dictionary<string, object>)modeResults[i];
                if (GetString(r, "mode", "") == OptionsAndPieces.PACK_MODE_BOX_SELECT_ORDER)
                {
                    baseWidth = GetDouble(r, "total_used_width", 0.0);
                    break;
                }
            }

            Console.WriteLine("=== 68-Piece Layout Stress Benchmark Summary ===");
            Console.WriteLine(string.Format(Inv,
                "{0,-18} {1,6} {2,7} {3,10} {4,10} {5,9} {6,8} {7,8} {8,9} {9,7}",
                "mode", "boards", "placed", "totalW_mm", "saved_mm", "lastW_mm", "fill%", "minGap", "curveOK", "ms"));

            for (int i = 0; i < modeResults.Count; i++)
            {
                Dictionary<string, object> r = (Dictionary<string, object>)modeResults[i];
                string mode = GetString(r, "mode", "");
                int boards = Convert.ToInt32(r["board_count"], Inv);
                int placed = Convert.ToInt32(r["placed_count"], Inv);
                int total = Convert.ToInt32(r["total_count"], Inv);
                double totalW = GetDouble(r, "total_used_width", 0.0);
                double savedW = baseWidth - totalW;
                double lastW = GetDouble(r, "last_board_used_width", 0.0);
                double avgFill = GetDouble(r, "avg_fill_pct", 0.0);
                double minGap = GetDouble(r, "min_pairwise_gap_mm", -1.0);
                int curveOk = Convert.ToInt32(r["curve_left_ok_count"], Inv);
                int curveTot = Convert.ToInt32(r["curve_total_count"], Inv);
                long ms = Convert.ToInt64(r["elapsed_ms"], Inv);

                Console.WriteLine(string.Format(Inv,
                    "{0,-18} {1,6} {2,4}/{3,-2} {4,10:F1} {5,10:F1} {6,9:F1} {7,7:F1}% {8,8:F2} {9,4}/{10,-4} {11,7}",
                    mode, boards, placed, total, totalW, savedW, lastW, avgFill, minGap, curveOk, curveTot, ms));

                List<object> boardsList = r["boards"] as List<object>;
                if (boardsList != null)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append("  boards: ");
                    for (int bi = 0; bi < boardsList.Count; bi++)
                    {
                        Dictionary<string, object> b = (Dictionary<string, object>)boardsList[bi];
                        if (bi > 0) sb.Append(" | ");
                        sb.AppendFormat(Inv, "B{0}={1:F1}mm({2:F1}%,{3}pcs)",
                            Convert.ToInt32(b["index"], Inv),
                            GetDouble(b, "used_width", 0.0),
                            GetDouble(b, "fill_pct", 0.0),
                            Convert.ToInt32(b["item_count"], Inv));
                    }
                    Console.WriteLine(sb.ToString());
                }

                List<object> issues = r["curve_issues"] as List<object>;
                if (issues != null && issues.Count > 0)
                {
                    Console.WriteLine("  curve_issues: " + issues.Count.ToString(Inv));
                    for (int ci = 0; ci < issues.Count; ci++)
                    {
                        Console.WriteLine("    - " + Convert.ToString(issues[ci], Inv));
                    }
                }
                if (minGap < targetGap - 0.5)
                {
                    Console.WriteLine(string.Format(Inv,
                        "  GAP_VIOLATION: B{0} {1} = {2:F2}mm (< {3:F1}mm)",
                        Convert.ToInt32(r["min_gap_board"], Inv),
                        GetString(r, "min_gap_pair", ""),
                        minGap,
                        targetGap - 0.5));
                }
            }
        }
    }
}
