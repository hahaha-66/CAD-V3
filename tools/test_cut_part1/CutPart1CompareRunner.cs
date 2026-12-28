using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PureCS.Core.Cut;

namespace PureCS.Tools.CutPart1Compare
{
    public static class Program
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static double Pd(string s)
        {
            return double.Parse(s, Inv);
        }

        private static int Pi(string s)
        {
            return int.Parse(s, Inv);
        }

        private static bool Pb(string s)
        {
            return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static string Fd(double v)
        {
            return v.ToString("R", Inv);
        }

        private static CutPoint Pt(string[] f, int idx)
        {
            return new CutPoint(Pd(f[idx]), Pd(f[idx + 1]));
        }

        private static List<CutPoint> ParsePts(string s)
        {
            List<CutPoint> res = new List<CutPoint>();
            if (string.IsNullOrEmpty(s)) return res;
            string[] items = s.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                string[] xy = items[i].Split(',');
                res.Add(new CutPoint(Pd(xy[0]), Pd(xy[1])));
            }
            return res;
        }

        private static List<double> ParseDbls(string s)
        {
            List<double> res = new List<double>();
            if (string.IsNullOrEmpty(s)) return res;
            string[] items = s.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                res.Add(Pd(items[i]));
            }
            return res;
        }

        private static List<bool> ParseBools(string s)
        {
            List<bool> res = new List<bool>();
            if (string.IsNullOrEmpty(s)) return res;
            string[] items = s.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Length == 0) continue;
                res.Add(Pb(items[i]));
            }
            return res;
        }

        private static string FmtPt(CutPoint p)
        {
            return Fd(p.X) + "," + Fd(p.Y);
        }

        private static string FmtPts(IList<CutPoint> pts)
        {
            string[] arr = new string[pts.Count];
            for (int i = 0; i < pts.Count; i++) arr[i] = FmtPt(pts[i]);
            return string.Join(";", arr);
        }

        private static string FmtDbls(IList<double> vals)
        {
            string[] arr = new string[vals.Count];
            for (int i = 0; i < vals.Count; i++) arr[i] = Fd(vals[i]);
            return string.Join(";", arr);
        }

        private static string FmtBb(CutBBox bb)
        {
            return Fd(bb.MinX) + "," + Fd(bb.MinY) + "," + Fd(bb.MaxX) + "," + Fd(bb.MaxY);
        }

        private static string FmtHits(IList<CutHit> hits)
        {
            string[] arr = new string[hits.Count];
            for (int i = 0; i < hits.Count; i++)
            {
                CutHit h = hits[i];
                arr[i] = Fd(h.T) + "," + Fd(h.U) + "," + Fd(h.Point.X) + "," + Fd(h.Point.Y);
            }
            return string.Join(";", arr);
        }

        private static CutTie ParseTie(string s)
        {
            // p0x,p0y|p1x,p1y|minx,miny,maxx,maxy|bulge|handle|path(x,y;...)
            string[] p = s.Split('|');
            string[] p0s = p[0].Split(',');
            string[] p1s = p[1].Split(',');
            CutPoint p0 = new CutPoint(Pd(p0s[0]), Pd(p0s[1]));
            CutPoint p1 = new CutPoint(Pd(p1s[0]), Pd(p1s[1]));
            CutBBox bb = new CutBBox(0, 0, 0, 0);
            bool hasBb = false;
            if (p[2].Length > 0)
            {
                string[] bs = p[2].Split(',');
                bb = new CutBBox(Pd(bs[0]), Pd(bs[1]), Pd(bs[2]), Pd(bs[3]));
                hasBb = true;
            }
            double bulge = p[3].Length > 0 ? Pd(p[3]) : 0.0;
            string handle = p[4];
            List<CutPoint> path = p[5].Length > 0 ? ParsePts(p[5]) : null;
            CutTie t = new CutTie();
            t.P0 = p0;
            t.P1 = p1;
            t.Bb = bb;
            t.HasBb = hasBb;
            t.Bulge = bulge;
            t.Handle = handle;
            t.Path = path;
            return t;
        }

        private static CutOffsetCurve ParseOffsetCurve(string s)
        {
            string[] p = s.Split(',');
            if (p[0] == "L")
            {
                return CutOffsetCurve.Line(
                    new CutPoint(Pd(p[1]), Pd(p[2])),
                    new CutPoint(Pd(p[3]), Pd(p[4])));
            }
            bool hasRef = Pb(p[4]);
            CutPoint refPt = hasRef ? new CutPoint(Pd(p[5]), Pd(p[6])) : new CutPoint(0, 0);
            return CutOffsetCurve.Circle(new CutPoint(Pd(p[1]), Pd(p[2])), Pd(p[3]), hasRef, refPt);
        }

        private static string RunCase(string line)
        {
            string[] f = line.Split('\t');
            string op = f[0];

            if (op == "dist")
                return Fd(AcutGeometry.Dist(Pt(f, 1), Pt(f, 3)));
            if (op == "arc_params")
            {
                CutArcParams ap = AcutGeometry.ArcParams(Pt(f, 1), Pt(f, 3), Pd(f[5]));
                if (ap == null) return "NONE";
                return Fd(ap.Center.X) + "," + Fd(ap.Center.Y) + "," + Fd(ap.Radius) + "," + Fd(ap.StartAngle) + "," + Fd(ap.Sweep);
            }
            if (op == "arc_sweep_delta")
                return Fd(AcutGeometry.ArcSweepDelta(Pd(f[1]), Pd(f[2]), Pd(f[3]), Pd(f[4])));
            if (op == "signed_area")
                return Fd(AcutGeometry.SignedArea(ParsePts(f[1]), ParseDbls(f[2])));
            if (op == "area_exact")
                return Fd(AcutGeometry.AreaExact(ParsePts(f[1]), ParseDbls(f[2])));
            if (op == "closed_has_area")
                return AcutGeometry.ClosedHasArea(ParsePts(f[1]), ParseDbls(f[2]), Pd(f[3])) ? "1" : "0";
            if (op == "arc_point_at")
                return FmtPt(AcutGeometry.ArcPointAt(Pt(f, 1), Pt(f, 3), Pd(f[5]), Pd(f[6])));
            if (op == "arc_sub_bulge")
                return Fd(AcutGeometry.ArcSubBulge(Pd(f[1]), Pd(f[2]), Pd(f[3])));
            if (op == "seg_bbox_exact")
                return FmtBb(AcutGeometry.SegBboxExact(Pt(f, 1), Pt(f, 3), Pd(f[5])));
            if (op == "seg_seg_hits")
                return FmtHits(AcutGeometry.SegSegHits(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7), Pd(f[9])));
            if (op == "line_arc_hits")
                return FmtHits(AcutGeometry.LineArcHits(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7), Pd(f[9]), Pd(f[10])));
            if (op == "arc_arc_hits")
                return FmtHits(AcutGeometry.ArcArcHits(Pt(f, 1), Pt(f, 3), Pd(f[5]), Pt(f, 6), Pt(f, 8), Pd(f[10]), Pd(f[11])));
            if (op == "points_bbox")
                return FmtBb(AcutGeometry.PointsBbox(ParsePts(f[1])));
            if (op == "finite_or_none")
            {
                object v;
                if (f[1] == "null") v = null;
                else if (f[1] == "dbl") v = Pd(f[2]);
                else if (f[1] == "int") v = Pi(f[2]);
                else if (f[1] == "nan") v = double.NaN;
                else if (f[1] == "inf") v = double.PositiveInfinity;
                else if (f[1] == "ninf") v = double.NegativeInfinity;
                else v = f[2];
                double? r = AcutGeometry.FiniteOrNone(v);
                return r.HasValue ? Fd(r.Value) : "NONE";
            }
            if (op == "point_to_seg_dist")
                return Fd(AcutGeometry.PointToSegDist(Pd(f[1]), Pd(f[2]), Pt(f, 3), Pt(f, 5), Pd(f[7])));
            if (op == "polyline_perimeter")
                return Fd(AcutGeometry.PolylinePerimeter(ParsePts(f[1]), ParseDbls(f[2]), Pb(f[3])));
            if (op == "clean_polyline_vertices")
            {
                CutPolyline cp = AcutGeometry.CleanPolylineVertices(ParsePts(f[1]), ParseDbls(f[2]), Pb(f[3]), Pd(f[4]));
                return FmtPts(cp.Points) + "|" + FmtDbls(cp.Bulges);
            }

            if (op == "bulge_frac")
                return Fd(CurvesAndHits.BulgeFrac(Pd(f[1]), Pd(f[2])));
            if (op == "nearest_t")
            {
                CutNearestResult nr = CurvesAndHits.NearestT(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pd(f[7]));
                return Fd(nr.T) + "," + Fd(nr.Dist);
            }
            if (op == "tang_start")
                return FmtPt(CurvesAndHits.TangStart(Pt(f, 1), Pt(f, 3), Pd(f[5])));
            if (op == "tang_end")
                return FmtPt(CurvesAndHits.TangEnd(Pt(f, 1), Pt(f, 3), Pd(f[5])));
            if (op == "seg_line_hits")
                return FmtDbls(CurvesAndHits.SegLineHits(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7)));
            if (op == "seg_arc_hits")
                return FmtDbls(CurvesAndHits.SegArcHits(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7), Pd(f[9])));
            if (op == "tie_hits")
                return FmtPts(CurvesAndHits.TieHits(Pt(f, 1), Pt(f, 3), ParsePts(f[5]), ParseDbls(f[6])));
            if (op == "chain_hits")
            {
                List<CutChainHit> hits = CurvesAndHits.ChainHits(ParsePts(f[1]), ParsePts(f[2]), ParseDbls(f[3]));
                string[] arr = new string[hits.Count];
                for (int i = 0; i < hits.Count; i++)
                    arr[i] = Fd(hits[i].S) + "," + Fd(hits[i].Point.X) + "," + Fd(hits[i].Point.Y);
                return string.Join(";", arr);
            }
            if (op == "bbox_exact")
                return FmtBb(CurvesAndHits.BboxExact(ParsePts(f[1]), ParseDbls(f[2])));
            if (op == "dist_to_outline")
                return Fd(CurvesAndHits.DistToOutline(Pt(f, 1), ParsePts(f[3]), ParseDbls(f[4])));
            if (op == "arc_mid")
                return FmtPt(CurvesAndHits.ArcMid(Pt(f, 1), Pt(f, 3), Pd(f[5])));
            if (op == "inside_poly")
                return CurvesAndHits.InsidePoly(Pt(f, 1), ParsePts(f[3]), ParseDbls(f[4]), Pi(f[5])) ? "1" : "0";

            if (op == "line_line")
            {
                CutPoint? r = OffsetAndPaths.LineLine(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7));
                return r.HasValue ? FmtPt(r.Value) : "NONE";
            }
            if (op == "line_circle")
            {
                CutPoint? refPt = Pb(f[8]) ? (CutPoint?)Pt(f, 9) : null;
                return FmtPts(OffsetAndPaths.LineCircle(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pd(f[7]), refPt));
            }
            if (op == "ang_diff")
                return Fd(OffsetAndPaths.AngDiff(Pd(f[1]), Pd(f[2])));
            if (op == "circle_circle_near")
            {
                CutPoint? r = OffsetAndPaths.CircleCircleNear(Pt(f, 1), Pd(f[3]), Pt(f, 4), Pd(f[6]), Pt(f, 7));
                return r.HasValue ? FmtPt(r.Value) : "NONE";
            }
            if (op == "intersect_offset_curves")
            {
                CutPoint? r = OffsetAndPaths.IntersectOffsetCurves(
                    ParseOffsetCurve(f[1]), ParseOffsetCurve(f[2]), Pt(f, 3));
                return r.HasValue ? FmtPt(r.Value) : "NONE";
            }
            if (op == "grow_piece")
            {
                CutGrowResult gr = OffsetAndPaths.GrowPiece(
                    ParsePts(f[1]), ParseDbls(f[2]), ParseBools(f[3]), Pd(f[4]));
                return gr.BadCount.ToString(Inv) + "|" + FmtPts(gr.Points) + "|" + FmtDbls(gr.Bulges);
            }
            if (op == "resample_path")
                return FmtPts(OffsetAndPaths.ResamplePath(ParsePts(f[1]), Pi(f[2])));
            if (op == "same_path")
                return OffsetAndPaths.SamePath(ParsePts(f[1]), ParsePts(f[2]), Pd(f[3])) ? "1" : "0";
            if (op == "dedupe_ties")
            {
                List<CutTie> ties = new List<CutTie>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split('^');
                    for (int i = 0; i < items.Length; i++) ties.Add(ParseTie(items[i]));
                }
                CutDedupeResult dr = OffsetAndPaths.DedupeTies(ties, Pd(f[2]));
                string[] ids = new string[dr.Kept.Count];
                for (int i = 0; i < dr.Kept.Count; i++) ids[i] = dr.Kept[i].Handle;
                return dr.Dropped.ToString(Inv) + "|" + string.Join(",", ids);
            }
            if (op == "shared_ends")
            {
                List<CutTie> ties = new List<CutTie>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split('^');
                    for (int i = 0; i < items.Length; i++) ties.Add(ParseTie(items[i]));
                }
                List<CutSharedEnd> se = OffsetAndPaths.SharedEnds(ties, Pd(f[2]));
                string[] arr = new string[se.Count];
                for (int i = 0; i < se.Count; i++)
                    arr[i] = se[i].TieA.ToString(Inv) + "," + se[i].TieB.ToString(Inv);
                return string.Join(";", arr);
            }
            if (op == "arc_poly")
                return FmtPts(OffsetAndPaths.ArcPoly(Pt(f, 1), Pt(f, 3), Pd(f[5]), Pi(f[6])));
            if (op == "arc_poly_tol")
                return FmtPts(OffsetAndPaths.ArcPolyTol(Pt(f, 1), Pt(f, 3), Pd(f[5]), Pd(f[6]), Pi(f[7])));
            if (op == "path_from_polyline")
                return FmtPts(OffsetAndPaths.PathFromPolyline(ParsePts(f[1]), ParseDbls(f[2]), Pb(f[3])));
            if (op == "outline_crossings")
                return OffsetAndPaths.OutlineCrossings(ParsePts(f[1]), ParseDbls(f[2]), Pi(f[3])).ToString(Inv);
            if (op == "node_index")
            {
                List<CutPoint> init = ParsePts(f[1]);
                List<CutPoint> queries = ParsePts(f[2]);
                CutNodeIndex ni = new CutNodeIndex(init, Pd(f[3]), Pd(f[4]));
                string[] ids = new string[queries.Count];
                for (int i = 0; i < queries.Count; i++)
                    ids[i] = ni.GetOrAdd(queries[i]).ToString(Inv);
                return ni.Added.ToString(Inv) + "|" + ni.Nodes.Count.ToString(Inv) + "|" + string.Join(",", ids);
            }
            if (op == "seg_cross_ties")
            {
                CutParamHit? r = OffsetAndPaths.SegCrossTies(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7), Pd(f[9]));
                return r.HasValue ? Fd(r.Value.T) + "," + Fd(r.Value.U) : "NONE";
            }
            if (op == "seg_cross")
            {
                CutParamHit? r = OffsetAndPaths.SegCross(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7), Pd(f[9]));
                return r.HasValue ? Fd(r.Value.T) + "," + Fd(r.Value.U) : "NONE";
            }
            if (op == "seg_cross_ties_inclusive")
            {
                CutParamHit? r = OffsetAndPaths.SegCrossTiesInclusive(Pt(f, 1), Pt(f, 3), Pt(f, 5), Pt(f, 7), Pd(f[9]));
                return r.HasValue ? Fd(r.Value.T) + "," + Fd(r.Value.U) : "NONE";
            }
            if (op == "split_polyline")
            {
                List<CutPoint> pl = ParsePts(f[1]);
                Dictionary<int, List<CutSplitMark>> marks = new Dictionary<int, List<CutSplitMark>>();
                if (f[2].Length > 0)
                {
                    string[] items = f[2].Split(';');
                    for (int i = 0; i < items.Length; i++)
                    {
                        string[] kv = items[i].Split(',');
                        int segIdx = Pi(kv[0]);
                        List<CutSplitMark> lst;
                        if (!marks.TryGetValue(segIdx, out lst))
                        {
                            lst = new List<CutSplitMark>();
                            marks[segIdx] = lst;
                        }
                        lst.Add(new CutSplitMark(Pd(kv[1]), Pi(kv[2])));
                    }
                }
                List<CutSplitPart> parts = OffsetAndPaths.SplitPolyline(pl, marks, Pi(f[3]), Pi(f[4]));
                string[] arr = new string[parts.Count];
                for (int i = 0; i < parts.Count; i++)
                    arr[i] = parts[i].NodeA + ":" + parts[i].NodeB + ":" + FmtPts(parts[i].Points);
                return string.Join("|", arr);
            }
            if (op == "euler_expected_faces")
            {
                List<CutEdge> edges = new List<CutEdge>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split(';');
                    for (int i = 0; i < items.Length; i++)
                    {
                        string[] kv = items[i].Split(',');
                        edges.Add(new CutEdge(Pi(kv[0]), Pi(kv[1]), Pb(kv[2])));
                    }
                }
                return OffsetAndPaths.EulerExpectedFaces(null, edges).ToString(Inv);
            }
            if (op == "prune_dangle_edges")
            {
                List<CutEdge> edges = new List<CutEdge>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split(';');
                    for (int i = 0; i < items.Length; i++)
                    {
                        string[] kv = items[i].Split(',');
                        CutEdge e = new CutEdge(Pi(kv[0]), Pi(kv[1]), Pb(kv[2]));
                        e.Tag = kv[3];
                        edges.Add(e);
                    }
                }
                List<CutEdge> kept = OffsetAndPaths.PruneDangleEdges(edges, Pi(f[2]));
                string[] arr = new string[kept.Count];
                for (int i = 0; i < kept.Count; i++) arr[i] = kept[i].Tag;
                return string.Join(",", arr);
            }
            if (op == "tie_grid_query")
            {
                List<CutTie> ties = new List<CutTie>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split('^');
                    for (int i = 0; i < items.Length; i++) ties.Add(ParseTie(items[i]));
                }
                double cellSize = Pd(f[2]);
                string[] bbs = f[3].Split(',');
                CutBBox bb = new CutBBox(Pd(bbs[0]), Pd(bbs[1]), Pd(bbs[2]), Pd(bbs[3]));
                double margin = Pd(f[4]);
                CutTieGrid grid = OffsetAndPaths.BuildTieGrid(ties, cellSize);
                List<CutTie> res = OffsetAndPaths.QueryTieGrid(ties, grid, bb, margin);
                string[] arr = new string[res.Count];
                for (int i = 0; i < res.Count; i++) arr[i] = res[i].Handle;
                return (grid == null ? "NULL" : "GRID") + "|" + string.Join(",", arr);
            }
            if (op == "sanitize_closed_contour")
            {
                CutSanitizeResult sr = OffsetAndPaths.SanitizeClosedContour(
                    ParsePts(f[1]), ParseDbls(f[2]), Pd(f[3]), Pd(f[4]));
                return sr.RemovedCount.ToString(Inv) + "|" + FmtPts(sr.Points) + "|" + FmtDbls(sr.Bulges);
            }
            if (op == "extend_seg_ends")
            {
                CutSegPair sp = OffsetAndPaths.ExtendSegEnds(Pt(f, 1), Pt(f, 3), Pd(f[5]));
                return FmtPt(sp.P) + ";" + FmtPt(sp.Q);
            }
            if (op == "extend_path_ends")
                return FmtPts(OffsetAndPaths.ExtendPathEnds(ParsePts(f[1]), Pd(f[2])));
            if (op == "point_to_seg_dist_tight")
                return Fd(OffsetAndPaths.PointToSegDist(Pt(f, 1), Pt(f, 3), Pt(f, 5)));
            if (op == "shift_ties_local")
            {
                List<CutTie> ties = new List<CutTie>();
                if (f[1].Length > 0)
                {
                    string[] items = f[1].Split('^');
                    for (int i = 0; i < items.Length; i++) ties.Add(ParseTie(items[i]));
                }
                List<CutTie> res = OffsetAndPaths.ShiftTiesLocal(ties, Pd(f[2]), Pd(f[3]));
                string[] arr = new string[res.Count];
                for (int i = 0; i < res.Count; i++)
                {
                    CutTie t = res[i];
                    string ps = t.Path != null ? FmtPts(t.Path) : "";
                    arr[i] = FmtPt(t.P0) + ";" + FmtPt(t.P1) + ";" + FmtBb(t.Bb) + ";" + ps;
                }
                return string.Join("|", arr);
            }
            if (op == "shift_plan_result")
            {
                CutPlanResult pr = new CutPlanResult();
                pr.Pieces = new List<CutPiece>();
                pr.Pieces.Add(new CutPiece(f[1], ParsePts(f[2]), ParseDbls(f[3])));
                OffsetAndPaths.ShiftPlanResult(pr, Pd(f[4]), Pd(f[5]));
                return pr.Pieces[0].Name + "|" + FmtPts(pr.Pieces[0].Points) + "|" + FmtDbls(pr.Pieces[0].Bulges);
            }
            if (op == "path_at")
                return FmtPt(OffsetAndPaths.PathAt(ParsePts(f[1]), Pd(f[2])));
            if (op == "path_slice")
                return FmtPts(OffsetAndPaths.PathSlice(ParsePts(f[1]), Pd(f[2]), Pd(f[3])));

            throw new InvalidOperationException("Unknown op: " + op);
        }

        public static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: CutPart1CompareRunner.exe <in.tsv> <out.tsv>");
                return 2;
            }
            string[] lines = File.ReadAllLines(args[0]);
            List<string> outLines = new List<string>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;
                outLines.Add(RunCase(line));
            }
            File.WriteAllLines(args[1], outLines.ToArray());
            return 0;
        }
    }
}
