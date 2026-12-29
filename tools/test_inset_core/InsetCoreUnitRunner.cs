using System;
using System.Collections.Generic;
using PureCS.Core.Inset;

namespace PureCS.Tools.InsetCoreUnit
{
    public static class Program
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string msg)
        {
            if (cond)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg);
            }
        }

        private static void AssertNear(double actual, double expected, double tol, string msg)
        {
            if (Math.Abs(actual - expected) <= tol)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL: " + msg + " (expected=" + expected + ", actual=" + actual + ", tol=" + tol + ")");
            }
        }

        private static InsetObject MakeRect(string h, double x0, double y0, double x1, double y1, int eff, int layFlag, string layer)
        {
            InsetObject o = new InsetObject();
            o.Handle = h;
            o.Type = "P";
            o.RawColor = eff;
            o.EffColor = eff;
            o.TrueColor = 0;
            o.LayFlag = layFlag;
            o.Layer = layer;
            o.Points = new List<InsetPoint>();
            o.Points.Add(new InsetPoint(x0, y0));
            o.Points.Add(new InsetPoint(x1, y0));
            o.Points.Add(new InsetPoint(x1, y1));
            o.Points.Add(new InsetPoint(x0, y1));
            o.Bulges = new List<double>(new double[] { 0.0, 0.0, 0.0, 0.0 });
            o.HasBbox = true;
            o.Bbox = new InsetBox(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
            o.Area = Math.Abs((x1 - x0) * (y1 - y0));
            o.HasCenter = true;
            o.Center = new InsetPoint(0.5 * (x0 + x1), 0.5 * (y0 + y1));
            return o;
        }

        private static InsetObject MakeCircle(string h, double cx, double cy, double r, int eff, int layFlag, string layer)
        {
            InsetObject o = new InsetObject();
            o.Handle = h;
            o.Type = "C";
            o.RawColor = eff;
            o.EffColor = eff;
            o.TrueColor = 0;
            o.LayFlag = layFlag;
            o.Layer = layer;
            o.Cx = cx;
            o.Cy = cy;
            o.R = r;
            o.HasBbox = true;
            o.Bbox = new InsetBox(cx - r, cy - r, cx + r, cy + r);
            o.Area = Math.PI * r * r;
            o.HasCenter = true;
            o.Center = new InsetPoint(cx, cy);
            return o;
        }

        private static void TestPrimitiveMath()
        {
            AssertNear(InsetPrimitiveMath.Hypot(3.0, 4.0), 5.0, 1e-12, "Hypot 3-4-5");
            AssertNear(InsetPrimitiveMath.Dist(new InsetPoint(0, 0), new InsetPoint(3, 4)), 5.0, 1e-12, "Dist 3-4-5");

            InsetArcParams ap = InsetPrimitiveMath.ArcParams(new InsetPoint(0, 0), new InsetPoint(10, 0), 1.0);
            Assert(ap != null, "ArcParams semicircle non-null");
            AssertNear(ap.Radius, 5.0, 1e-9, "ArcParams semicircle radius=5");
            InsetPoint mid = InsetPrimitiveMath.ArcMid(new InsetPoint(0, 0), new InsetPoint(10, 0), -1.0);
            AssertNear(mid.X, 5.0, 1e-9, "ArcMid X=5");
            AssertNear(mid.Y, 5.0, 1e-9, "ArcMid Y=5");

            List<InsetPoint> ccw = new List<InsetPoint>(new InsetPoint[] {
                new InsetPoint(0, 0), new InsetPoint(10, 0), new InsetPoint(10, 5), new InsetPoint(0, 5)
            });
            List<InsetPoint> cw = new List<InsetPoint>(new InsetPoint[] {
                new InsetPoint(0, 0), new InsetPoint(0, 5), new InsetPoint(10, 5), new InsetPoint(10, 0)
            });
            List<double> zb = new List<double>(new double[] { 0, 0, 0, 0 });
            AssertNear(InsetPrimitiveMath.SignedArea(ccw, zb), 50.0, 1e-9, "CCW SignedArea +50");
            AssertNear(InsetPrimitiveMath.SignedArea(cw, zb), -50.0, 1e-9, "CW SignedArea -50");
            AssertNear(InsetPrimitiveMath.AreaExact(ccw, zb), 50.0, 1e-9, "AreaExact 50");
            AssertNear(InsetPrimitiveMath.PolylinePerimeter(ccw, zb, true), 30.0, 1e-9, "PolylinePerimeter 30");

            Assert(InsetPrimitiveMath.FiniteOrNone(double.NaN) == null, "FiniteOrNone NaN null");
            Assert(InsetPrimitiveMath.FiniteOrNone("abc") == null, "FiniteOrNone invalid string null");
            AssertNear(InsetPrimitiveMath.FiniteOrNone("12.5").Value, 12.5, 1e-12, "FiniteOrNone valid string");
        }

        private static void TestRectLikeFrameAndBoxContains()
        {
            InsetObject part = MakeRect("P1", 0, 0, 100, 80, 1, 0, "0");
            InsetObject circ = MakeCircle("C1", 50, 50, 20, 1, 0, "0");
            InsetObject hugeFrame = MakeRect("F1", 0, 0, 20000, 15000, 1, 0, "0");

            Assert(InsetGeometry.IsRectLike(part), "rect is RectLike");
            Assert(!InsetGeometry.IsRectLike(circ), "circle is not RectLike");
            Assert(InsetGeometry.IsFrameEntity(hugeFrame), "huge 20m x 15m rect detected as frame");
            Assert(!InsetGeometry.IsFrameEntity(part), "small part rect not a frame");

            InsetBox outer = new InsetBox(0, 0, 100, 100);
            InsetBox inner = new InsetBox(10, 10, 90, 90);
            Assert(InsetGeometry.BoxContains(outer, inner), "outer box contains inner box");
            Assert(!InsetGeometry.BoxContains(inner, outer), "inner box does not contain outer box");
        }

        private static void TestWindingAndBoundary()
        {
            InsetObject sq = MakeRect("R", 0, 0, 100, 100, 1, 0, "0");
            InsetPrecomputedContour pre = InsetGeometry.PrecomputeContour(sq);
            bool onBnd;
            Assert(InsetGeometry.PointWindingAndBoundary(new InsetPoint(50, 50), pre, 1e-4, out onBnd) && !onBnd,
                "center strictly inside square");
            Assert(!InsetGeometry.PointWindingAndBoundary(new InsetPoint(150, 50), pre, 1e-4, out onBnd) && !onBnd,
                "exterior point outside square");
            InsetGeometry.PointWindingAndBoundary(new InsetPoint(50, 0), pre, 1e-4, out onBnd);
            Assert(onBnd, "edge midpoint flagged on boundary");

            InsetObject circ = MakeCircle("C", 0, 0, 10, 1, 0, "0");
            Assert(InsetGeometry.PointIn(new InsetPoint(3, 4), circ), "(3,4) inside r=10 circle");
            Assert(!InsetGeometry.PointIn(new InsetPoint(10, 10), circ), "(10,10) outside r=10 circle");

            // Concave L-shape notch must be outside
            InsetObject lShape = new InsetObject();
            lShape.Handle = "L";
            lShape.Type = "P";
            lShape.Points = new List<InsetPoint>(new InsetPoint[] {
                new InsetPoint(0, 0), new InsetPoint(100, 0), new InsetPoint(100, 40),
                new InsetPoint(40, 40), new InsetPoint(40, 100), new InsetPoint(0, 100)
            });
            lShape.Bulges = new List<double>(new double[] { 0, 0, 0, 0, 0, 0 });
            lShape.HasBbox = true;
            lShape.Bbox = new InsetBox(0, 0, 100, 100);
            Assert(InsetGeometry.PointIn(new InsetPoint(20, 80), lShape), "point inside L vertical arm");
            Assert(!InsetGeometry.PointIn(new InsetPoint(80, 80), lShape), "point in L concave notch is outside");
        }

        private static void TestBuildPiecesNestingLevels()
        {
            List<InsetObject> objs = new List<InsetObject>();
            objs.Add(MakeRect("OUT", 0, 0, 200, 200, 1, 0, "0"));      // level 0 -> inset
            objs.Add(MakeRect("HOLE", 20, 20, 180, 180, 1, 0, "0"));  // level 1 -> outset
            objs.Add(MakeRect("ISL", 60, 60, 140, 140, 1, 0, "0"));   // level 2 -> inset
            objs.Add(MakeCircle("SEP", 400, 100, 30, 1, 0, "0"));     // separate piece, level 0

            List<List<InsetPieceItem>> pieces = InsetGeometry.BuildPieces(objs, null);
            Assert(pieces.Count == 2, "BuildPieces splits nested group and disjoint circle into 2 pieces");

            int[] levels = new int[4];
            for (int i = 0; i < 4; i++) levels[i] = -1;
            for (int p = 0; p < pieces.Count; p++)
            {
                for (int k = 0; k < pieces[p].Count; k++)
                {
                    levels[pieces[p][k].Index] = pieces[p][k].Level;
                }
            }
            Assert(levels[0] == 0 && levels[1] == 1 && levels[2] == 2 && levels[3] == 0,
                "nesting levels are 0 (outer), 1 (hole), 2 (island), 0 (disjoint)");
        }

        private static void TestPlanNormalDirections()
        {
            List<InsetObject> objs = new List<InsetObject>();
            objs.Add(MakeCircle("OUTC", 0, 0, 50.0, 1, 0, "0"));
            objs.Add(MakeCircle("INC", 0, 0, 20.0, 1, 0, "0"));
            List<List<InsetPieceItem>> pieces = InsetGeometry.BuildPieces(objs, null);

            InsetPlanResult plan = InsetPlanner.Plan(pieces, objs, 3.0, 2);
            Assert(plan.Skips.Count == 0, "valid nested circles produce 0 skips");
            Assert(plan.Actions.Count == 2, "valid nested circles produce 2 actions");

            InsetAction outerAct = null;
            InsetAction innerAct = null;
            for (int i = 0; i < plan.Actions.Count; i++)
            {
                if (plan.Actions[i].Handle == "OUTC") outerAct = plan.Actions[i];
                if (plan.Actions[i].Handle == "INC") innerAct = plan.Actions[i];
            }
            Assert(outerAct != null && outerAct.Want == -1, "outer circle want=-1 (inset)");
            AssertNear(outerAct.Value, 47.0, 1e-9, "outer circle radius shrinks 50 -> 47");
            Assert(innerAct != null && innerAct.Want == 1, "inner hole circle want=+1 (outset)");
            AssertNear(innerAct.Value, 23.0, 1e-9, "inner hole radius grows 20 -> 23");

            List<string> lines = InsetPlanner.BuildActionTaskLines(plan.Actions);
            Assert(lines.Count == 2, "BuildActionTaskLines emits 1 line per action");
        }

        private static void TestPlanDegenerateAndThinStrokeSkips()
        {
            List<InsetObject> objs = new List<InsetObject>();
            InsetObject zeroArea = MakeRect("Z", 0, 0, 10, 0, 1, 0, "0");
            InsetObject frame = MakeRect("F", 0, 0, 20000, 15000, 1, 0, "0");
            InsetObject locked = MakeRect("LK", 100, 100, 200, 200, 1, 4, "LOCKED");
            InsetObject frozen = MakeRect("FZ", 300, 100, 400, 200, 1, 1, "FROZEN");
            InsetObject tinyCircle = MakeCircle("TINY", 500, 100, 2.0, 1, 0, "0"); // 2.0 - 3.0 <= 0.5
            objs.Add(zeroArea);
            objs.Add(frame);
            objs.Add(locked);
            objs.Add(frozen);
            objs.Add(tinyCircle);

            List<List<InsetPieceItem>> pieces = new List<List<InsetPieceItem>>();
            for (int i = 0; i < objs.Count; i++)
            {
                List<InsetPieceItem> p = new List<InsetPieceItem>();
                p.Add(new InsetPieceItem(i, 0));
                pieces.Add(p);
            }

            InsetPlanResult plan = InsetPlanner.Plan(pieces, objs, 3.0, 2);
            Assert(plan.Actions.Count == 0, "all degenerate/locked/frozen/tiny entities skipped");
            Assert(plan.Skips.Count == 5, "all 5 skip reasons recorded");
        }

        private static void TestValidateAndSelectOffsetDirection()
        {
            double tot;
            int kept;
            int dropped;
            // Strict area decrease required for inset (want = -1)
            Assert(InsetPlanner.ValidateOffsetResult(100.0, new List<double>(new double[] { 80.0 }), -1, out tot, out kept, out dropped),
                "inset validates when area strictly decreases");
            Assert(!InsetPlanner.ValidateOffsetResult(100.0, new List<double>(new double[] { 120.0 }), -1, out tot, out kept, out dropped),
                "inset rejects when area expands");
            Assert(!InsetPlanner.ValidateOffsetResult(100.0, new List<double>(new double[] { 100.0 }), -1, out tot, out kept, out dropped),
                "inset rejects equal area");
            Assert(InsetPlanner.ValidateOffsetResult(100.0, new List<double>(new double[] { 120.0, double.NaN, 0.0 }), 1, out tot, out kept, out dropped)
                && kept == 1 && dropped == 2, "outset drops NaN/zero fragments and keeps valid expanded piece");

            // Fallback direction flips sign when first offset went wrong way
            InsetOffsetDirectionResult odr = InsetPlanner.SelectOffsetDirection(
                100.0, 3.0,
                new List<double>(new double[] { 120.0 }),
                new List<double>(new double[] { 82.0 }),
                -1);
            Assert(odr.Success && odr.UsedFallbackDirection, "SelectOffsetDirection falls back to opposite sign");
            AssertNear(odr.SelectedOffset, -3.0, 1e-9, "fallback offset is -3.0");
            AssertNear(odr.SelectedTotalArea, 82.0, 1e-9, "fallback keeps strictly smaller area");

            // Both directions fail/degenerate
            InsetOffsetDirectionResult fail = InsetPlanner.SelectOffsetDirection(
                100.0, 3.0,
                new List<double>(new double[] { double.NaN }),
                new List<double>(new double[] { 0.0 }),
                -1);
            Assert(!fail.Success, "SelectOffsetDirection reports failure when all candidates degenerate");
        }

        private static void TestParsingAndColorHelpers()
        {
            Assert(InsetPlanner.ParseExportText("") == null, "empty export text returns null");
            string exportTxt = "C H1 1 1:0 10 20 5 0 0\n"
                + "P H2 2 2:0 0 0 10 10 100 0 4 0\n"
                + "V 0 0 0\nV 10 0 0\nV 10 10 0\nV 0 10 0\n";
            List<InsetObject> parsed = InsetPlanner.ParseExportText(exportTxt);
            Assert(parsed != null && parsed.Count == 2, "ParseExportText parses circle and polyline");
            Assert(parsed[0].Type == "C" && Math.Abs(parsed[0].R - 5.0) <= 1e-9, "parsed circle radius exact");
            Assert(parsed[1].Type == "P" && parsed[1].Points.Count == 4, "parsed polyline vertex count exact");

            InsetApplyOutput badAo = InsetPlanner.ParseApplyOutput("");
            Assert(badAo == null, "empty apply output returns null");
            InsetApplyOutput okAo = InsetPlanner.ParseApplyOutput("DONE ok=1 bad=0 msg=done\nITEM|H1|ok|A1:75.5\n");
            Assert(okAo != null && okAo.Ok == 1 && okAo.Bad == 0 && okAo.Items.ContainsKey("H1"), "ParseApplyOutput reads OK/BAD counts and ITEM");

            InsetRefsAndScopeResult rs = InsetPlanner.ParseRefsAndScope("H1 1 1:0 P 0\nSCOPE H1\n");
            Assert(rs.Refs.Count == 1 && rs.ScopeHandles.ContainsKey("H1"), "ParseRefsAndScope parses ref and scope");

            InsetObject cObj = MakeCircle("C", 0, 0, 10, 1, 0, "0");
            InsetColorToken tok = InsetPlanner.ColorToken(cObj, "color");
            Assert(tok.Color == 1 && InsetPlanner.ColorName(1).Length > 0, "ColorToken and ColorName valid");
            Assert(InsetPlanner.NormalizeScope(InsetConstants.SCOPE_ALL_SAME_COLOR) == InsetConstants.SCOPE_SELECTED, "NormalizeScope enforces SCOPE_SELECTED contract");
            Assert(InsetPlanner.NormalizeScope("unknown") == InsetConstants.SCOPE_DEFAULT, "NormalizeScope falls back to default");
        }

        private static void TestFilterCandidates()
        {
            List<InsetObject> objs = new List<InsetObject>();
            objs.Add(MakeRect("A", 0, 0, 100, 100, 1, 0, "0"));
            objs.Add(MakeRect("B", 200, 0, 300, 100, 2, 0, "0"));
            objs.Add(MakeRect("C", 400, 0, 500, 100, 1, 0, "INSET_OUT"));
            objs.Add(MakeRect("D", 600, 0, 700, 100, 1, 0, "CLEAN_OUT"));

            List<InsetColorToken> targets = new List<InsetColorToken>();
            targets.Add(new InsetColorToken(1, 0));
            InsetFilterResult fr = InsetPlanner.FilterCandidateObjs(
                objs, targets, "color", new List<InsetRefObject>(), "INSET_OUT", "CLEAN_OUT", null, null);
            Assert(fr.Keep.Count == 1 && fr.Keep[0].Handle == "A", "FilterCandidateObjs (null scope = all_same_color) keeps only matching layer/color");
            Assert(fr.SkippedInset == 1 && fr.SkippedClean == 1, "FilterCandidateObjs counts skipped inset/clean layers");

            Dictionary<string, bool> scoped = new Dictionary<string, bool>(StringComparer.Ordinal);
            scoped["B"] = true;
            InsetFilterResult frScoped = InsetPlanner.FilterCandidateObjs(
                objs, targets, "color", new List<InsetRefObject>(), "INSET_OUT", "CLEAN_OUT", InsetConstants.SCOPE_SELECTED, scoped);
            Assert(frScoped.Keep.Count == 0, "FilterCandidateObjs (selected scope) excludes unmatched color outside selection");
        }

        private static void TestVerifyAndDiscretization()
        {
            List<InsetObject> objs = new List<InsetObject>();
            objs.Add(MakeCircle("C1", 0, 0, 50.0, 1, 0, "0"));
            List<List<InsetPieceItem>> pieces = InsetGeometry.BuildPieces(objs, null);
            Dictionary<string, bool> actHands = new Dictionary<string, bool>(StringComparer.Ordinal);
            actHands["C1"] = true;

            double expectedNewArea = Math.PI * 47.0 * 47.0;
            Dictionary<string, List<InsetCreatedItem>> itemMap = new Dictionary<string, List<InsetCreatedItem>>(StringComparer.Ordinal);
            List<InsetCreatedItem> items = new List<InsetCreatedItem>();
            items.Add(new InsetCreatedItem("NEW1", expectedNewArea));
            itemMap["C1"] = items;
            InsetVerifyResult vrOk = InsetPlanner.VerifyFromApplyItems(pieces, objs, actHands, itemMap);
            Assert(vrOk.Problems.Count == 0 && vrOk.NPass == 1, "VerifyFromApplyItems passes for strictly smaller inset circle");

            // Corrupted area (larger instead of smaller) fails verification
            Dictionary<string, List<InsetCreatedItem>> badMap = new Dictionary<string, List<InsetCreatedItem>>(StringComparer.Ordinal);
            List<InsetCreatedItem> badItems = new List<InsetCreatedItem>();
            badItems.Add(new InsetCreatedItem("NEW1", Math.PI * 55.0 * 55.0));
            badMap["C1"] = badItems;
            InsetVerifyResult vrBad = InsetPlanner.VerifyFromApplyItems(pieces, objs, actHands, badMap);
            Assert(vrBad.Problems.Count > 0, "VerifyFromApplyItems flags wrong-direction inset area");

            // Pseudo-closed tail vertex stripped
            List<InsetPoint> tailPts = new List<InsetPoint>(new InsetPoint[] {
                new InsetPoint(0, 0), new InsetPoint(10, 0), new InsetPoint(10, 10), new InsetPoint(0, 10), new InsetPoint(0, 0)
            });
            List<double> tailBul = new List<double>(new double[] { 0, 0, 0, 0, 0 });
            InsetCleanResult cr = InsetPlanner.CleanPseudoClosedTailVertices(tailPts, tailBul);
            Assert(cr.Points.Count == 4, "CleanPseudoClosedTailVertices removes duplicate closing vertex");

            // Discretize ellipse points lie on exact ellipse equation (x/a)^2 + (y/b)^2 = 1
            List<InsetPoint> el = InsetPlanner.DiscretizeEllipse(0, 0, 10, 0, 0.5, 0.0, 2.0 * Math.PI, 16);
            Assert(el.Count >= 16, "DiscretizeEllipse emits >= nseg points");
            for (int i = 0; i < el.Count; i++)
            {
                double eq = (el[i].X * el[i].X) / 100.0 + (el[i].Y * el[i].Y) / 25.0;
                AssertNear(eq, 1.0, 1e-6, "ellipse sample point satisfies equation");
            }
        }

        public static int Main()
        {
            TestPrimitiveMath();
            TestRectLikeFrameAndBoxContains();
            TestWindingAndBoundary();
            TestBuildPiecesNestingLevels();
            TestPlanNormalDirections();
            TestPlanDegenerateAndThinStrokeSkips();
            TestValidateAndSelectOffsetDirection();
            TestParsingAndColorHelpers();
            TestFilterCandidates();
            TestVerifyAndDiscretization();

            Console.WriteLine("InsetCoreUnitRunner: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
