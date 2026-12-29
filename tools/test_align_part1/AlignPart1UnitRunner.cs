using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;

namespace PureCS.Tools.AlignPart1Unit
{
    public static class AlignPart1UnitRunner
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int _passed;
        private static int _failed;

        public static int Main(string[] args)
        {
            try
            {
                TestCleanAndExtractLabel();
                TestParseLabelQuantity();
                TestNaturalLabelKeySorting();
                TestTextAnchorAndVisualBBox();
                TestRobustAnchorBoxOutlierRejection();
                TestMinimumAreaRectangleRotated();
                TestShapeContains();
                TestVerticalRotation();
                TestCurveBendScore();
                TestGeometryDeviationRigidAndScaled();
                TestSplitGroupComponents();
                TestPlanFromScanNormalAndNaturalOrder();
                TestPlanFromScanRotatedAndMultiMember();
                TestPlanFromScanDegenerateAndEmpty();
                TestOptionalFixtureTextsSanity();
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("UNIT FAIL: unhandled_exception :: " + ex.ToString());
            }

            Console.WriteLine(string.Format(
                Inv,
                "SUMMARY: passed={0} failed={1} total={2}",
                _passed,
                _failed,
                _passed + _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("UNIT PASS: " + name + " :: " + detail);
            }
            else
            {
                _failed++;
                Console.WriteLine("UNIT FAIL: " + name + " :: " + detail);
            }
        }

        private static bool Near(double a, double b, double tol)
        {
            if (double.IsNaN(a) || double.IsNaN(b))
            {
                return double.IsNaN(a) && double.IsNaN(b);
            }
            if (double.IsInfinity(a) || double.IsInfinity(b))
            {
                return a == b;
            }
            return Math.Abs(a - b) <= tol;
        }

        private static bool NearPoint(Point2D? a, Point2D? b, double tol)
        {
            if (!a.HasValue || !b.HasValue)
            {
                return a.HasValue == b.HasValue;
            }
            return Near(a.Value.X, b.Value.X, tol) && Near(a.Value.Y, b.Value.Y, tol);
        }

        private static bool NearBox(BBox? a, BBox? b, double tol)
        {
            if (!a.HasValue || !b.HasValue)
            {
                return a.HasValue == b.HasValue;
            }
            return Near(a.Value.X0, b.Value.X0, tol) &&
                Near(a.Value.Y0, b.Value.Y0, tol) &&
                Near(a.Value.X1, b.Value.X1, tol) &&
                Near(a.Value.Y1, b.Value.Y1, tol);
        }

        private static ScanContour MakeRect(
            string handle,
            double x0,
            double y0,
            double x1,
            double y1,
            Dictionary<string, List<Point2D>> vertices)
        {
            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Color = 7;
            c.EffectiveColor = 7;
            c.Flags = 1;
            c.Closed = true;
            c.Area = Math.Abs((x1 - x0) * (y1 - y0));
            c.Length = 2.0 * (Math.Abs(x1 - x0) + Math.Abs(y1 - y0));
            c.LL = new Point2D(Math.Min(x0, x1), Math.Min(y0, y1));
            c.UR = new Point2D(Math.Max(x0, x1), Math.Max(y0, y1));
            c.Bulges = new List<double>();
            List<Point2D> pts = new List<Point2D>();
            pts.Add(new Point2D(x0, y0));
            pts.Add(new Point2D(x1, y0));
            pts.Add(new Point2D(x1, y1));
            pts.Add(new Point2D(x0, y1));
            vertices[handle] = pts;
            return c;
        }

        private static ScanContour MakeRotatedRect(
            string handle,
            double cx,
            double cy,
            double w,
            double h,
            double angleRad,
            Dictionary<string, List<Point2D>> vertices)
        {
            double ca = Math.Cos(angleRad);
            double sa = Math.Sin(angleRad);
            double hw = w * 0.5;
            double hh = h * 0.5;
            double[] lx = new double[] { -hw, hw, hw, -hw };
            double[] ly = new double[] { -hh, -hh, hh, hh };
            List<Point2D> pts = new List<Point2D>();
            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxX = double.MinValue;
            double maxY = double.MinValue;
            for (int i = 0; i < 4; i++)
            {
                double px = cx + lx[i] * ca - ly[i] * sa;
                double py = cy + lx[i] * sa + ly[i] * ca;
                pts.Add(new Point2D(px, py));
                if (px < minX) minX = px;
                if (py < minY) minY = py;
                if (px > maxX) maxX = px;
                if (py > maxY) maxY = py;
            }
            ScanContour c = new ScanContour();
            c.Handle = handle;
            c.EType = "AcDbPolyline";
            c.Layer = "0";
            c.Color = 7;
            c.EffectiveColor = 7;
            c.Flags = 1;
            c.Closed = true;
            c.Area = w * h;
            c.Length = 2.0 * (w + h);
            c.LL = new Point2D(minX, minY);
            c.UR = new Point2D(maxX, maxY);
            c.Bulges = new List<double>();
            vertices[handle] = pts;
            return c;
        }

        private static ScanText MakeLabelText(
            string handle,
            string label,
            double cx,
            double cy,
            double height)
        {
            ScanText t = new ScanText();
            t.Handle = handle;
            t.EType = "AcDbText";
            t.Layer = "0";
            t.Color = 7;
            t.EffectiveColor = 7;
            t.Raw = label;
            t.Label = label;
            t.Text = label;
            double halfW = Math.Max(20.0, label.Length * height * 0.35);
            double halfH = height * 0.5;
            t.Insert = new Point2D(cx - halfW, cy - halfH);
            t.RawInsert = t.Insert;
            t.Height = height;
            t.Width = halfW * 2.0;
            t.Rotation = 0.0;
            t.LL = new Point2D(cx - halfW, cy - halfH);
            t.UR = new Point2D(cx + halfW, cy + halfH);
            t.RawLL = t.LL;
            t.RawUR = t.UR;
            return t;
        }

        private static void TestCleanAndExtractLabel()
        {
            string c1 = LabelsAndProbe.CleanLabel("{\\fSimSun b0 i0 c134 p2;Z11}");
            string c2 = LabelsAndProbe.CleanLabel("A1\\P{\\fSimSun;note}");
            string e1 = LabelsAndProbe.ExtractLabel("{\\fSimSun b0 i0 c134 p2;Z11}", null);
            string eEmpty = LabelsAndProbe.ExtractLabel("   ", null);
            bool ok = c1 == "Z11" && c2 == "A1 note" && e1 == "Z11" && string.IsNullOrEmpty(eEmpty);
            Check("clean_and_extract_label", ok, "c1=" + c1 + " c2=" + c2 + " e1=" + (e1 ?? "<null>"));
        }

        private static void TestParseLabelQuantity()
        {
            int q1 = LabelsAndProbe.ParseLabelQuantity("4-4GE", 500, null);
            int q2 = LabelsAndProbe.ParseLabelQuantity("A1-15件", 10, "GE,个,件,套");
            int q3 = LabelsAndProbe.ParseLabelQuantity("A1-99999999999999999999GE", 500, null);
            int q4 = LabelsAndProbe.ParseLabelQuantity("B2", 500, null);
            bool ok = q1 == 4 && q2 == 10 && q3 == 500 && q4 == 1;
            Check("parse_label_quantity", ok,
                string.Format(Inv, "q1={0} q2={1} q3={2} q4={3}", q1, q2, q3, q4));
        }

        private static void TestNaturalLabelKeySorting()
        {
            NaturalLabelKey kA2 = DeviationAndRotation.NaturalLabelKeyFor("A2");
            NaturalLabelKey kA10 = DeviationAndRotation.NaturalLabelKeyFor("A10");
            NaturalLabelKey kA1 = DeviationAndRotation.NaturalLabelKeyFor("A1");
            NaturalLabelKey kB1 = DeviationAndRotation.NaturalLabelKeyFor("B1");
            bool ok = kA1.CompareTo(kA2) < 0 &&
                kA2.CompareTo(kA10) < 0 &&
                kA10.CompareTo(kB1) < 0 &&
                kA2.CompareTo(kA2) == 0;
            Check("natural_label_key_sorting", ok,
                "A1=" + kA1.TokenSignature() + " A2=" + kA2.TokenSignature() +
                " A10=" + kA10.TokenSignature());
        }

        private static void TestTextAnchorAndVisualBBox()
        {
            ScanText mtext = new ScanText();
            mtext.Handle = "1FB300";
            mtext.EType = "AcDbMText";
            mtext.Raw = "{\\fSimSun b0 i0 c134 p2;Z11}";
            mtext.Label = "Z11";
            mtext.RawInsert = new Point2D(1000.0, 2000.0);
            mtext.Insert = mtext.RawInsert;
            mtext.ActualWidth = 400.0;
            mtext.ActualHeight = 200.0;
            mtext.Attachment = 1;
            mtext.Rotation = 0.0;
            mtext.DirVec = new Point2D(1.0, 0.0);
            mtext.LL = new Point2D(1000.0, 1800.0);
            mtext.UR = new Point2D(1400.0, 2000.0);

            Point2D? anchor = LabelsAndProbe.TextAnchor(mtext);
            BBox? visual = LabelsAndProbe._text_visual_bbox(mtext);

            ScanText text = new ScanText();
            text.Handle = "23A";
            text.EType = "AcDbText";
            text.Raw = "A2";
            text.Label = "A2";
            text.LL = new Point2D(100.0, 200.0);
            text.UR = new Point2D(300.0, 300.0);
            text.RawInsert = new Point2D(100.0, 200.0);
            text.Insert = text.RawInsert;
            text.Height = 100.0;
            text.Width = 1.0;
            text.Rotation = 0.0;
            Point2D? textAnchor = LabelsAndProbe.TextAnchor(text);

            bool ok = NearPoint(anchor, new Point2D(1200.0, 1900.0), 1.0e-6) &&
                NearBox(visual, new BBox(1000.0, 1800.0, 1400.0, 2000.0), 1.0e-6) &&
                NearPoint(textAnchor, new Point2D(200.0, 250.0), 1.0e-6);
            Check("text_anchor_and_visual_bbox", ok,
                "mtext_ok=" + NearPoint(anchor, new Point2D(1200.0, 1900.0), 1.0e-6) +
                " text_ok=" + NearPoint(textAnchor, new Point2D(200.0, 250.0), 1.0e-6));
        }

        private static void TestRobustAnchorBoxOutlierRejection()
        {
            List<BBox?> boxes = new List<BBox?>();
            boxes.Add(new BBox(0.0, 0.0, 10.0, 10.0));
            boxes.Add(new BBox(10.0, 10.0, 20.0, 20.0));
            boxes.Add(new BBox(5.0, 5.0, 15.0, 15.0));
            boxes.Add(new BBox(0.0, 10.0, 10.0, 20.0));
            boxes.Add(new BBox(100000.0, 100000.0, 100010.0, 100010.0));
            BBox? robust = LabelsAndProbe.RobustAnchorBox(boxes);
            bool ok = NearBox(robust, new BBox(0.0, 0.0, 20.0, 20.0), 1.0e-9);
            Check("robust_anchor_box_outlier", ok,
                robust.HasValue
                    ? string.Format(Inv, "({0},{1},{2},{3})",
                        robust.Value.X0, robust.Value.Y0, robust.Value.X1, robust.Value.Y1)
                    : "<null>");
        }

        private static void TestMinimumAreaRectangleRotated()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double angle30 = Math.PI / 6.0;
            MakeRotatedRect("R30", 10.0, 20.0, 100.0, 20.0, angle30, verts);
            MinimumAreaRectangleResult mar = SpatialAndGeometry.MinimumAreaRectangle(verts["R30"]);
            bool ok = Near(mar.LongAxisAngle, angle30, 1.0e-6) &&
                Near(mar.LongSide, 100.0, 1.0e-6) &&
                Near(mar.ShortSide, 20.0, 1.0e-6);
            Check("minimum_area_rectangle_rotated", ok,
                string.Format(Inv, "angle={0:F6} long={1:F3} short={2:F3}",
                    mar.LongAxisAngle, mar.LongSide, mar.ShortSide));
        }

        private static void TestShapeContains()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            ScanContour outer = MakeRect("O", 0.0, 0.0, 100.0, 100.0, verts);
            ScanContour inner = MakeRect("I", 15.0, 15.0, 45.0, 45.0, verts);
            ScanContour overlap = MakeRect("X", 80.0, 80.0, 120.0, 120.0, verts);
            bool ok = SpatialAndGeometry.ShapeContains(outer, inner, verts) &&
                !SpatialAndGeometry.ShapeContains(outer, overlap, verts) &&
                !SpatialAndGeometry.ShapeContains(inner, outer, verts);
            Check("shape_contains", ok, "outer_contains_inner=True overlap=False reverse=False");
        }

        private static void TestVerticalRotation()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            double angle30 = Math.PI / 6.0;
            ScanContour rect = MakeRotatedRect("RECT30", 0.0, 0.0, 120.0, 30.0, angle30, verts);
            List<ScanContour> list = new List<ScanContour>();
            list.Add(rect);
            VerticalRotationResult res = DeviationAndRotation.VerticalRotation(list, verts);
            double expected = Math.PI / 2.0 - angle30;
            bool ok = Near(res.Angle, expected, 1.0e-6) &&
                res.LongAngle.HasValue &&
                Near(res.LongAngle.Value, angle30, 1.0e-6);
            Check("vertical_rotation_30deg", ok,
                string.Format(Inv, "angle={0:F6} expected={1:F6}", res.Angle, expected));
        }

        private static void TestCurveBendScore()
        {
            List<List<Point2D>> straight = new List<List<Point2D>>();
            straight.Add(new List<Point2D>(new Point2D[] {
                new Point2D(0.0, 0.0), new Point2D(0.0, 100.0),
                new Point2D(0.1, 100.0), new Point2D(0.1, 0.0)
            }));
            straight.Add(new List<Point2D>(new Point2D[] {
                new Point2D(10.0, 0.0), new Point2D(10.0, 100.0),
                new Point2D(10.1, 100.0), new Point2D(10.1, 0.0)
            }));
            double straightScore = DeviationAndRotation.CurveBendScore(straight);

            List<List<Point2D>> bowed = new List<List<Point2D>>();
            bowed.Add(new List<Point2D>());
            bowed.Add(new List<Point2D>());
            double[] ys = new double[] { 0.0, 15.0, 25.0, 35.0, 50.0, 65.0, 75.0, 85.0, 100.0 };
            for (int setIndex = 0; setIndex < 2; setIndex++)
            {
                double baseX = setIndex == 0 ? 0.0 : 10.0;
                for (int i = 0; i < ys.Length; i++)
                {
                    double shift = 10.0 * Math.Sin(Math.PI * ys[i] / 100.0);
                    bowed[setIndex].Add(new Point2D(baseX + shift, ys[i]));
                    bowed[setIndex].Add(new Point2D(baseX + shift + 0.1, ys[i]));
                }
            }
            double bowedScore = DeviationAndRotation.CurveBendScore(bowed);
            bool ok = Near(straightScore, 0.0, 1.0e-12) && bowedScore > 0.01;
            Check("curve_bend_score", ok,
                string.Format(Inv, "straight={0:E2} bowed={1:F4}", straightScore, bowedScore));
        }

        private static void TestGeometryDeviationRigidAndScaled()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            ScanContour src = MakeRect("S", 0.0, 0.0, 100.0, 100.0, verts);
            ScanContour dst = MakeRect("D", 0.0, 0.0, 100.0, 100.0, verts);
            List<Point2D> srcPts = verts["S"];
            List<Point2D> rotatedPts = new List<Point2D>();
            for (int i = 0; i < srcPts.Count; i++)
            {
                rotatedPts.Add(DeviationAndRotation.RotatePoint(
                    srcPts[i], new Point2D(10.0, 20.0), Math.PI / 6.0));
            }
            List<Point2D> scaledPts = new List<Point2D>();
            for (int i = 0; i < srcPts.Count; i++)
            {
                scaledPts.Add(new Point2D(srcPts[i].X * 1.2, srcPts[i].Y * 1.2));
            }
            GeometryDeviationResult rigid = DeviationAndRotation.GeometryDeviation(
                src, dst, srcPts, rotatedPts);
            GeometryDeviationResult scaled = DeviationAndRotation.GeometryDeviation(
                src, dst, srcPts, scaledPts);
            bool ok = !rigid.Deformed && scaled.Deformed && scaled.Score > 1.0;
            Check("geometry_deviation_rigid_and_scaled", ok,
                string.Format(Inv, "rigid={0}/{1:F4} scaled={2}/{3:F4}",
                    rigid.Deformed, rigid.Score, scaled.Deformed, scaled.Score));
        }

        private static void TestSplitGroupComponents()
        {
            Dictionary<string, List<Point2D>> verts = new Dictionary<string, List<Point2D>>();
            ScanContour outer = MakeRect("O", 0.0, 0.0, 100.0, 100.0, verts);
            ScanContour inner = MakeRect("I", 10.0, 10.0, 20.0, 20.0, verts);
            ScanContour outside = MakeRect("X", 200.0, 200.0, 260.0, 260.0, verts);

            AlignGroup nested = new AlignGroup();
            nested.Members.Add(outer);
            nested.Members.Add(inner);
            List<GroupComponent> nestedComps = DeviationAndRotation.SplitGroupComponents(nested, verts);

            AlignGroup separate = new AlignGroup();
            separate.Members.Add(outer);
            separate.Members.Add(outside);
            List<GroupComponent> separateComps = DeviationAndRotation.SplitGroupComponents(separate, verts);

            bool ok = nestedComps.Count == 1 && separateComps.Count == 2;
            Check("split_group_components", ok,
                string.Format(Inv, "nested={0} separate={1}", nestedComps.Count, separateComps.Count));
        }

        private static void TestPlanFromScanNormalAndNaturalOrder()
        {
            ScanData scan = new ScanData();
            ScanContour c10 = MakeRect("C10", 0.0, 0.0, 200.0, 400.0, scan.VerticesMap);
            ScanContour c2 = MakeRect("C2", 500.0, 0.0, 700.0, 400.0, scan.VerticesMap);
            ScanContour c1 = MakeRect("C1", 1000.0, 0.0, 1200.0, 400.0, scan.VerticesMap);
            scan.Contours.Add(c10);
            scan.Contours.Add(c2);
            scan.Contours.Add(c1);

            scan.Texts.Add(MakeLabelText("T10", "A10", 100.0, 200.0, 60.0));
            scan.Texts.Add(MakeLabelText("T2", "A2", 600.0, 200.0, 60.0));
            scan.Texts.Add(MakeLabelText("T1", "A1", 1100.0, 200.0, 60.0));

            AlignOptions opts = new AlignOptions();
            opts.AlignLayer = "对齐层";
            opts.ExpandLabelQuantity = false;
            AlignPlan plan = AlignPlanRunner.PlanFromScan(scan, opts);

            bool hasAll = plan != null &&
                plan.Groups != null &&
                plan.Groups.Count == 3 &&
                plan.Layout != null &&
                plan.Layout.Items != null &&
                plan.Layout.Items.Count == 3;
            bool ordered = false;
            if (hasAll)
            {
                ordered = plan.Groups[0].Label == "A1" &&
                    plan.Groups[1].Label == "A2" &&
                    plan.Groups[2].Label == "A10";
            }
            Check("plan_from_scan_normal_natural_order", hasAll && ordered,
                hasAll
                    ? "groups=" + plan.Groups.Count + " order=" +
                      plan.Groups[0].Label + "," + plan.Groups[1].Label + "," + plan.Groups[2].Label
                    : "groups=" + (plan != null && plan.Groups != null ? plan.Groups.Count.ToString(Inv) : "null"));
        }

        private static void TestPlanFromScanRotatedAndMultiMember()
        {
            ScanData scan = new ScanData();
            double angle30 = Math.PI / 6.0;
            ScanContour outer = MakeRotatedRect("R_OUT", 500.0, 500.0, 600.0, 200.0, angle30, scan.VerticesMap);
            ScanContour hole = MakeRotatedRect("R_IN", 500.0, 500.0, 80.0, 80.0, angle30, scan.VerticesMap);
            scan.Contours.Add(outer);
            scan.Contours.Add(hole);
            scan.Texts.Add(MakeLabelText("TR", "P1", 500.0, 500.0, 40.0));

            AlignOptions opts = new AlignOptions();
            opts.AlignLayer = "对齐层";
            opts.ExpandLabelQuantity = false;
            AlignPlan plan = AlignPlanRunner.PlanFromScan(scan, opts);

            bool ok = plan != null &&
                plan.Groups.Count == 1 &&
                plan.Groups[0].Members.Count == 2 &&
                plan.Layout != null &&
                plan.Layout.Items.Count == 1 &&
                plan.Layout.Items[0].RotationAngle.HasValue &&
                Math.Abs(plan.Layout.Items[0].RotationAngle.Value) > 0.1;
            Check("plan_from_scan_rotated_multi_member", ok,
                plan != null && plan.Groups.Count == 1
                    ? string.Format(Inv, "members={0} rot={1}",
                        plan.Groups[0].Members.Count,
                        plan.Layout != null && plan.Layout.Items.Count == 1 && plan.Layout.Items[0].RotationAngle.HasValue
                            ? plan.Layout.Items[0].RotationAngle.Value.ToString("F4", Inv)
                            : "null")
                    : "groups=" + (plan == null ? -1 : plan.Groups.Count));
        }

        private static void TestPlanFromScanDegenerateAndEmpty()
        {
            ScanData emptyScan = new ScanData();
            AlignOptions opts = new AlignOptions();
            opts.AlignLayer = "对齐层";
            bool emptyThrew = false;
            try
            {
                AlignPlanRunner.PlanFromScan(emptyScan, opts);
            }
            catch (InvalidOperationException)
            {
                emptyThrew = true;
            }

            ScanData tinyScan = new ScanData();
            ScanContour tiny = MakeRect("TINY", 0.0, 0.0, 0.5, 0.5, tinyScan.VerticesMap);
            tinyScan.Contours.Add(tiny);
            tinyScan.Texts.Add(MakeLabelText("TT", "X1", 0.25, 0.25, 1.0));
            bool tinyThrew = false;
            AlignPlan tinyPlan = null;
            try
            {
                tinyPlan = AlignPlanRunner.PlanFromScan(tinyScan, opts);
            }
            catch (InvalidOperationException)
            {
                tinyThrew = true;
            }

            bool ok = emptyThrew && (tinyThrew || (tinyPlan != null && tinyPlan.Groups.Count == 0));
            Check("plan_from_scan_degenerate_and_empty", ok,
                string.Format(Inv, "empty_threw={0} tiny_threw={1}", emptyThrew, tinyThrew));
        }

        private static void TestOptionalFixtureTextsSanity()
        {
            string fixturePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                Path.Combine("fixtures", "label_cases.tsv"));
            if (!File.Exists(fixturePath))
            {
                Check("optional_fixture_label_cases", true, "skipped (fixtures/label_cases.tsv not in base dir)");
                return;
            }
            string[] lines = File.ReadAllLines(fixturePath, new UTF8Encoding(false));
            int nonEmpty = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length > 0)
                {
                    nonEmpty++;
                }
            }
            Check("optional_fixture_label_cases", nonEmpty > 0, "rows=" + nonEmpty.ToString(Inv));
        }
    }
}
