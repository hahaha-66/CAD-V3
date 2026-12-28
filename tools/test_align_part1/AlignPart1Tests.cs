using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace PureCS.Core.Align
{
    public static class AlignPart1Tests
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int _unitTotal;
        private static int _unitFailed;

        private static void UnitCheck(string name, bool condition, string detail)
        {
            _unitTotal++;
            if (!condition)
            {
                _unitFailed++;
            }
            Console.WriteLine((condition ? "UNIT PASS: " : "UNIT FAIL: ") + name + " :: " + detail);
        }

        private static bool Near(double actual, double expected, double tolerance)
        {
            if (double.IsNaN(actual) || double.IsNaN(expected))
            {
                return double.IsNaN(actual) && double.IsNaN(expected);
            }
            if (double.IsInfinity(actual) || double.IsInfinity(expected))
            {
                return actual == expected;
            }
            return Math.Abs(actual - expected) <= tolerance;
        }

        private static bool NearPoint(Point2D? actual, Point2D? expected, double tolerance)
        {
            if (!actual.HasValue || !expected.HasValue)
            {
                return actual.HasValue == expected.HasValue;
            }
            return Near(actual.Value.X, expected.Value.X, tolerance) &&
                Near(actual.Value.Y, expected.Value.Y, tolerance);
        }

        private static bool NearBox(BBox? actual, BBox? expected, double tolerance)
        {
            if (!actual.HasValue || !expected.HasValue)
            {
                return actual.HasValue == expected.HasValue;
            }
            return Near(actual.Value.X0, expected.Value.X0, tolerance) &&
                Near(actual.Value.Y0, expected.Value.Y0, tolerance) &&
                Near(actual.Value.X1, expected.Value.X1, tolerance) &&
                Near(actual.Value.Y1, expected.Value.Y1, tolerance);
        }

        private static string[] ReadLines(string path)
        {
            List<string> lines = new List<string>();
            using (StreamReader reader = new StreamReader(path, Utf8NoBom))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length > 0)
                    {
                        lines.Add(line);
                    }
                }
            }
            return lines.ToArray();
        }

        private static void WriteLines(string path, List<string> lines)
        {
            using (StreamWriter writer = new StreamWriter(path, false, Utf8NoBom))
            {
                for (int index = 0; index < lines.Count; index++)
                {
                    writer.Write(lines[index]);
                    writer.Write('\n');
                }
            }
        }

        private static string B64(string value)
        {
            if (value == null)
            {
                return "N";
            }
            return "B" + Convert.ToBase64String(Utf8NoBom.GetBytes(value));
        }

        private static string UnB64(string value)
        {
            if (value == "N")
            {
                return null;
            }
            return Utf8NoBom.GetString(Convert.FromBase64String(value.Substring(1)));
        }

        private static string Num(double? value)
        {
            if (!value.HasValue)
            {
                return "N";
            }
            return value.Value.ToString("R", Inv);
        }

        private static string Num(double value)
        {
            return value.ToString("R", Inv);
        }

        private static double? Unum(string value)
        {
            if (value == "N")
            {
                return null;
            }
            double parsed;
            if (!AlignMath.TryParseDouble(value, out parsed))
            {
                throw new FormatException("Bad number: " + value);
            }
            return parsed;
        }

        private static string PointField(Point2D? point)
        {
            if (!point.HasValue)
            {
                return "N";
            }
            return Num(point.Value.X) + "," + Num(point.Value.Y);
        }

        private static Point2D? UnPoint(string value)
        {
            if (value == "N")
            {
                return null;
            }
            string[] fields = value.Split(',');
            return new Point2D(
                AlignMath.ParseDouble(fields[0]),
                AlignMath.ParseDouble(fields[1]));
        }

        private static string BoxField(BBox? box)
        {
            if (!box.HasValue)
            {
                return "N";
            }
            return Num(box.Value.X0) + "," + Num(box.Value.Y0) + "," +
                Num(box.Value.X1) + "," + Num(box.Value.Y1);
        }

        private static BBox? UnBox(string value)
        {
            if (value == "N")
            {
                return null;
            }
            string[] fields = value.Split(',');
            return new BBox(
                AlignMath.ParseDouble(fields[0]),
                AlignMath.ParseDouble(fields[1]),
                AlignMath.ParseDouble(fields[2]),
                AlignMath.ParseDouble(fields[3]));
        }

        private static string PointsField(List<Point2D> points)
        {
            if (points == null)
            {
                return "N";
            }
            StringBuilder builder = new StringBuilder();
            for (int index = 0; index < points.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append(';');
                }
                builder.Append(Num(points[index].X));
                builder.Append(',');
                builder.Append(Num(points[index].Y));
            }
            return builder.ToString();
        }

        private static string FloatsField(List<double> values)
        {
            if (values == null)
            {
                return "N";
            }
            StringBuilder builder = new StringBuilder();
            for (int index = 0; index < values.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append(';');
                }
                builder.Append(Num(values[index]));
            }
            return builder.ToString();
        }

        private static List<double> UnFloats(string value)
        {
            if (value == "N")
            {
                return null;
            }
            List<double> values = new List<double>();
            if (value.Length == 0)
            {
                return values;
            }
            string[] fields = value.Split(';');
            for (int index = 0; index < fields.Length; index++)
            {
                values.Add(AlignMath.ParseDouble(fields[index]));
            }
            return values;
        }

        private static List<Point2D> ParsePointsField(string value)
        {
            List<Point2D> points = new List<Point2D>();
            if (value == "N" || value.Length == 0)
            {
                return points;
            }
            string[] items = value.Split(';');
            for (int index = 0; index < items.Length; index++)
            {
                string[] fields = items[index].Split(',');
                points.Add(new Point2D(
                    AlignMath.ParseDouble(fields[0]),
                    AlignMath.ParseDouble(fields[1])));
            }
            return points;
        }

        private static void WriteTextRow(StringBuilder builder, ScanText row)
        {
            builder.Append('\t');
            builder.Append(B64(row.Handle));
            builder.Append('\t');
            builder.Append(B64(row.EType));
            builder.Append('\t');
            builder.Append(B64(row.Layer));
            builder.Append('\t');
            builder.Append(row.Color.HasValue
                ? row.Color.Value.ToString(Inv)
                : "0");
            builder.Append('\t');
            builder.Append(LabelsAndProbe.EffectiveColor(row).ToString(Inv));
            builder.Append('\t');
            builder.Append(B64(row.Raw));
            builder.Append('\t');
            builder.Append(B64(row.Label));
            builder.Append('\t');
            builder.Append(PointField(row.Insert));
            builder.Append('\t');
            builder.Append(PointField(row.RawInsert));
            builder.Append('\t');
            builder.Append(PointField(row.AlignPoint));
            builder.Append('\t');
            builder.Append(PointField(row.DirVec));
            builder.Append('\t');
            builder.Append(Num(row.Rotation));
            builder.Append('\t');
            builder.Append(Num(row.Height));
            builder.Append('\t');
            builder.Append(Num(row.Width));
            builder.Append('\t');
            builder.Append(Num(row.ActualWidth));
            builder.Append('\t');
            builder.Append(Num(row.ActualHeight));
            builder.Append('\t');
            builder.Append(row.Attachment.HasValue
                ? row.Attachment.Value.ToString(Inv)
                : "N");
            builder.Append('\t');
            builder.Append(PointField(row.LL));
            builder.Append('\t');
            builder.Append(PointField(row.UR));
        }

        private static ScanText ReadTextRow(string[] f)
        {
            ScanText row = new ScanText();
            row.Handle = UnB64(f[1]);
            row.EType = UnB64(f[2]);
            row.Layer = UnB64(f[3]);
            row.Color = int.Parse(f[4], Inv);
            row.EffectiveColor = int.Parse(f[5], Inv);
            row.Raw = UnB64(f[6]);
            row.Label = UnB64(f[7]);
            row.Insert = UnPoint(f[8]);
            row.RawInsert = UnPoint(f[9]);
            row.AlignPoint = UnPoint(f[10]);
            row.DirVec = UnPoint(f[11]);
            row.Rotation = Unum(f[12]);
            row.Height = Unum(f[13]);
            row.Width = Unum(f[14]);
            row.ActualWidth = Unum(f[15]);
            row.ActualHeight = Unum(f[16]);
            row.Attachment = f[17] == "N" ? (int?)null : int.Parse(f[17], Inv);
            row.LL = UnPoint(f[18]);
            row.UR = UnPoint(f[19]);
            row.RawLL = row.LL;
            row.RawUR = row.UR;
            return row;
        }

        private static string MatchSig(List<CopyHandleMatch> matches)
        {
            if (matches == null)
            {
                return "N";
            }
            StringBuilder builder = new StringBuilder();
            for (int index = 0; index < matches.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append(';');
                }
                CopyHandleMatch match = matches[index];
                builder.Append(match.Member.Handle);
                builder.Append('>');
                builder.Append(match.CopyHandle);
                builder.Append('|');
                builder.Append(Num(match.Deviation.Score));
                builder.Append('|');
                builder.Append(Num(match.Deviation.MaxDeviation));
                builder.Append('|');
                builder.Append(match.Deviation.Deformed ? "1" : "0");
                builder.Append('|');
                builder.Append(B64(match.Deviation.Detail));
            }
            return builder.ToString();
        }

        private static AlignLayoutItem MakeCopyItem(
            List<ScanContour> members,
            List<string> copyHandles,
            Point2D? rotationPoint,
            double? rotationAngle,
            double? shapeDx,
            double? shapeDy,
            double? width,
            double? height)
        {
            AlignLayoutItem item = new AlignLayoutItem();
            item.Members = new List<ScanContour>(members);
            item.CopyHandles = new List<string>(copyHandles);
            item.RotationPoint = rotationPoint;
            item.RotationAngle = rotationAngle;
            item.ShapeDx = shapeDx;
            item.ShapeDy = shapeDy;
            item.Width = width;
            item.Height = height;
            return item;
        }

        private static ScanContour MakeSquare(
            string handle,
            double x0,
            double y0,
            double x1,
            double y1,
            Dictionary<string, List<Point2D>> vertices)
        {
            ScanContour contour = new ScanContour();
            contour.Handle = handle;
            contour.EType = "AcDbPolyline";
            contour.Layer = "0";
            contour.Color = 0;
            contour.EffectiveColor = 7;
            contour.Flags = 1;
            contour.Closed = true;
            contour.LL = new Point2D(x0, y0);
            contour.UR = new Point2D(x1, y1);
            contour.Bulges = new List<double>();
            List<Point2D> points = new List<Point2D>();
            points.Add(new Point2D(x0, y0));
            points.Add(new Point2D(x1, y0));
            points.Add(new Point2D(x1, y1));
            points.Add(new Point2D(x0, y1));
            vertices[handle] = points;
            return contour;
        }

        private static void RunUnitTests()
        {
            UnitCheck(
                "clean_label",
                LabelsAndProbe.CleanLabel("{\\fSimSun b0 i0 c134 p2;Z11}") == "Z11" &&
                LabelsAndProbe.CleanLabel("A1\\P{\\fSimSun;note}") == "A1 note",
                "clean=" + LabelsAndProbe.CleanLabel("{\\fSimSun b0 i0 c134 p2;Z11}"));
            string extracted = LabelsAndProbe.ExtractLabel("{\\fSimSun b0 i0 c134 p2;Z11}", null);
            UnitCheck("extract_label", extracted == "Z11", "extract=" + (extracted ?? "<null>"));
            int qty = LabelsAndProbe.ParseLabelQuantity("4-4GE", 500, null);
            int customQty = LabelsAndProbe.ParseLabelQuantity("A1-15件", 10, "GE,个,件,套");
            int hugeQty = LabelsAndProbe.ParseLabelQuantity(
                "A1-99999999999999999999GE", 500, null);
            UnitCheck("parse_label_quantity",
                qty == 4 && customQty == 10 && hugeQty == 500,
                "qty=" + qty.ToString(Inv) + " customQty=" + customQty.ToString(Inv) +
                " hugeQty=" + hugeQty.ToString(Inv));
            NaturalLabelKey keyA2 = DeviationAndRotation.NaturalLabelKeyFor("A2");
            NaturalLabelKey keyA10 = DeviationAndRotation.NaturalLabelKeyFor("A10");
            UnitCheck("natural_label_key", keyA2.CompareTo(keyA10) < 0,
                "A2=" + keyA2.TokenSignature() + " A10=" + keyA10.TokenSignature());

            ScanText wide = new ScanText();
            wide.Handle = "1FB300";
            wide.EType = "AcDbMText";
            wide.Raw = "{\\fSimSun b0 i0 c134 p2;Z11}";
            wide.Label = "Z11";
            wide.RawInsert = new Point2D(399265.943292, 2642.203379);
            wide.Insert = wide.RawInsert;
            wide.ActualWidth = 389.944134;
            wide.ActualHeight = 200.0;
            wide.Attachment = 1;
            wide.Rotation = 0.0;
            wide.DirVec = new Point2D(1.0, 0.0);
            wide.LL = new Point2D(399265.943292, 2442.203379);
            wide.UR = new Point2D(399655.887426, 2642.203379);
            Point2D? wideAnchor = LabelsAndProbe.TextAnchor(wide);
            UnitCheck("mtext_anchor_wide",
                NearPoint(wideAnchor, new Point2D(399460.915359, 2542.203379), 1.0e-6),
                "anchor=" + PointField(wideAnchor));
            BBox? wideVisual = LabelsAndProbe._text_visual_bbox(wide);
            UnitCheck("mtext_visual_bbox",
                NearBox(wideVisual, new BBox(399265.943292, 2442.203379, 399655.887426, 2642.203379), 1.0e-6),
                "visual=" + BoxField(wideVisual));

            ScanText normal = new ScanText();
            normal.Handle = "23A";
            normal.EType = "AcDbText";
            normal.Raw = "A2";
            normal.Label = "A2";
            normal.LL = new Point2D(1627.799635, 4748.80939);
            normal.UR = new Point2D(1794.466302, 4848.80939);
            normal.RawInsert = new Point2D(1627.799635, 4748.80939);
            normal.Insert = normal.RawInsert;
            normal.Height = 100.0;
            normal.Width = 1.0;
            normal.Rotation = 0.0;
            Point2D? normalAnchor = LabelsAndProbe.TextAnchor(normal);
            Point2D expectedNormal = new Point2D(1711.1329685, 4798.80939);
            UnitCheck("text_anchor_normal",
                NearPoint(normalAnchor, expectedNormal, 1.0e-6),
                "anchor=" + PointField(normalAnchor));

            List<BBox?> robustBoxes = new List<BBox?>();
            robustBoxes.Add(new BBox(0.0, 0.0, 10.0, 10.0));
            robustBoxes.Add(new BBox(10.0, 10.0, 20.0, 20.0));
            robustBoxes.Add(new BBox(5.0, 5.0, 15.0, 15.0));
            robustBoxes.Add(new BBox(0.0, 10.0, 10.0, 20.0));
            robustBoxes.Add(new BBox(100000.0, 100000.0, 100010.0, 100010.0));
            BBox? robust = LabelsAndProbe.RobustAnchorBox(robustBoxes);
            UnitCheck("robust_anchor_box_outlier",
                NearBox(robust, new BBox(0.0, 0.0, 20.0, 20.0), 1.0e-9),
                "robust=" + BoxField(robust));

            List<Point2D> rectPoints = new List<Point2D>();
            double angle30 = Math.PI / 6.0;
            double c30 = Math.Cos(angle30);
            double s30 = Math.Sin(angle30);
            double[] localX = new double[] { -50.0, 50.0, 50.0, -50.0 };
            double[] localY = new double[] { -10.0, -10.0, 10.0, 10.0 };
            for (int index = 0; index < 4; index++)
            {
                rectPoints.Add(new Point2D(
                    10.0 + localX[index] * c30 - localY[index] * s30,
                    20.0 + localX[index] * s30 + localY[index] * c30));
            }
            MinimumAreaRectangleResult mar =
                SpatialAndGeometry.MinimumAreaRectangle(rectPoints);
            UnitCheck("minimum_area_rectangle_rotated",
                Near(mar.LongAxisAngle, angle30, 1.0e-6) &&
                Near(mar.LongSide, 100.0, 1.0e-6) &&
                Near(mar.ShortSide, 20.0, 1.0e-6),
                "angle=" + Num(mar.LongAxisAngle) + " long=" + Num(mar.LongSide) +
                " short=" + Num(mar.ShortSide));

            Dictionary<string, List<Point2D>> squareVerts =
                new Dictionary<string, List<Point2D>>();
            ScanContour outer = MakeSquare("O", 0.0, 0.0, 100.0, 100.0, squareVerts);
            ScanContour inner = MakeSquare("I", 10.0, 10.0, 20.0, 20.0, squareVerts);
            ScanContour outside = MakeSquare("X", 90.0, 90.0, 120.0, 120.0, squareVerts);
            UnitCheck("shape_contains_square",
                SpatialAndGeometry.ShapeContains(outer, inner, squareVerts) &&
                !SpatialAndGeometry.ShapeContains(outer, outside, squareVerts),
                "inner=True outside=False");

            List<ScanContour> rectContours = new List<ScanContour>();
            ScanContour rectContour = new ScanContour();
            rectContour.Handle = "RECT";
            rectContour.EType = "AcDbPolyline";
            rectContour.Closed = true;
            rectContour.LL = new Point2D(0.0, 0.0);
            rectContour.UR = new Point2D(100.0, 100.0);
            rectContour.Bulges = new List<double>();
            rectContours.Add(rectContour);
            Dictionary<string, List<Point2D>> rectVerts =
                new Dictionary<string, List<Point2D>>();
            rectVerts["RECT"] = rectPoints;
            VerticalRotationResult vertical =
                DeviationAndRotation.VerticalRotation(rectContours, rectVerts);
            UnitCheck("vertical_rotation_30deg",
                Near(vertical.Angle, Math.PI / 2.0 - angle30, 1.0e-9) &&
                vertical.LongAngle.HasValue &&
                Near(vertical.LongAngle.Value, angle30, 1.0e-9),
                "angle=" + Num(vertical.Angle) + " long=" + Num(vertical.LongAngle));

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
            for (int setIndex = 0; setIndex < 2; setIndex++)
            {
                double baseX = setIndex == 0 ? 0.0 : 10.0;
                double[] ys = new double[] { 0.0, 15.0, 25.0, 35.0, 50.0, 65.0, 75.0, 85.0, 100.0 };
                for (int index = 0; index < ys.Length; index++)
                {
                    double shift = 10.0 * Math.Sin(Math.PI * ys[index] / 100.0);
                    bowed[setIndex].Add(new Point2D(baseX + shift, ys[index]));
                    bowed[setIndex].Add(new Point2D(baseX + shift + 0.1, ys[index]));
                }
            }
            double bowedScore = DeviationAndRotation.CurveBendScore(bowed);
            UnitCheck("curve_bend_score",
                Near(straightScore, 0.0, 1.0e-12) && bowedScore > 0.01,
                "straight=" + Num(straightScore) + " bowed=" + Num(bowedScore));

            ScanContour copy = new ScanContour();
            copy.Handle = "COPY";
            copy.EType = "AcDbPolyline";
            copy.Closed = true;
            copy.LL = outer.LL;
            copy.UR = outer.UR;
            copy.Area = 10000.0;
            copy.Length = 400.0;
            copy.Bulges = new List<double>();
            outer.Area = 10000.0;
            outer.Length = 400.0;
            List<Point2D> outerPoints = new List<Point2D>(squareVerts["O"]);
            List<Point2D> rotatedPoints = new List<Point2D>();
            for (int index = 0; index < outerPoints.Count; index++)
            {
                rotatedPoints.Add(DeviationAndRotation.RotatePoint(
                    outerPoints[index], new Point2D(10.0, 20.0), angle30));
            }
            GeometryDeviationResult rigid = DeviationAndRotation.GeometryDeviation(
                outer, copy, outerPoints, rotatedPoints);
            List<Point2D> scaledPoints = new List<Point2D>();
            for (int index = 0; index < outerPoints.Count; index++)
            {
                scaledPoints.Add(new Point2D(
                    outerPoints[index].X * 1.2, outerPoints[index].Y * 1.2));
            }
            GeometryDeviationResult scaled = DeviationAndRotation.GeometryDeviation(
                outer, copy, outerPoints, scaledPoints);
            UnitCheck("geometry_deviation_rigid_and_scaled",
                !rigid.Deformed && scaled.Deformed && scaled.Score > 1.0,
                "rigid_score=" + Num(rigid.Score) + " scaled_score=" + Num(scaled.Score));

            AlignGroup nested = new AlignGroup();
            nested.Members.Add(outer);
            nested.Members.Add(inner);
            List<GroupComponent> nestedComponents =
                DeviationAndRotation.SplitGroupComponents(nested, squareVerts);
            AlignGroup separate = new AlignGroup();
            separate.Members.Add(outer);
            separate.Members.Add(outside);
            List<GroupComponent> separateComponents =
                DeviationAndRotation.SplitGroupComponents(separate, squareVerts);
            UnitCheck("split_group_components",
                nestedComponents.Count == 1 && separateComponents.Count == 2,
                "nested=" + nestedComponents.Count.ToString(Inv) +
                " separate=" + separateComponents.Count.ToString(Inv));
        }

        private static void ProcessTexts(
            string fixtureDir,
            string outDir,
            List<ScanText> texts,
            Dictionary<string, int> textIndex)
        {
            List<string> output = new List<string>();
            string[] lines = ReadLines(Path.Combine(fixtureDir, "texts.tsv"));
            for (int index = 0; index < lines.Length; index++)
            {
                string[] f = lines[index].Split('\t');
                ScanText row = ReadTextRow(f);
                texts.Add(row);
                if (row.Handle != null)
                {
                    textIndex[row.Handle] = texts.Count - 1;
                }
                output.Add(TextOutputLine(texts.Count - 1, row));
            }
            WriteLines(Path.Combine(outDir, "out_texts.tsv"), output);

            string normalPath = Path.Combine(fixtureDir, "normal_texts.tsv");
            if (File.Exists(normalPath))
            {
                List<string> normalOutput = new List<string>();
                string[] normalLines = ReadLines(normalPath);
                for (int index = 0; index < normalLines.Length; index++)
                {
                    string[] f = normalLines[index].Split('\t');
                    ScanText row = ReadTextRow(f);
                    normalOutput.Add(TextOutputLine(index, row));
                }
                WriteLines(Path.Combine(outDir, "out_normal_texts.tsv"), normalOutput);
            }
        }

        private static string TextOutputLine(int index, ScanText row)
        {
            Point2D? anchor = LabelsAndProbe.TextAnchor(row);
            BBox? visual = LabelsAndProbe._text_visual_bbox(row);
            BBox? bbox = LabelsAndProbe.BBoxOf(row);
            string rowLabel = LabelsAndProbe.RowLabel(row);
            int effective = LabelsAndProbe.EffectiveColor(row);
            return index.ToString(Inv) + "\t" +
                PointField(anchor) + "\t" +
                BoxField(visual) + "\t" +
                BoxField(bbox) + "\t" +
                B64(rowLabel) + "\t" +
                effective.ToString(Inv);
        }

        private static void ProcessContours(
            string fixtureDir,
            string outDir,
            List<ScanContour> contours,
            Dictionary<string, int> contourIndex,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<string> output = new List<string>();
            string[] lines = ReadLines(Path.Combine(fixtureDir, "contours.tsv"));
            for (int index = 0; index < lines.Length; index++)
            {
                string[] f = lines[index].Split('\t');
                ScanContour row = new ScanContour();
                row.Handle = UnB64(f[1]);
                row.EType = UnB64(f[2]);
                row.Layer = UnB64(f[3]);
                row.Color = int.Parse(f[4], Inv);
                row.EffectiveColor = int.Parse(f[5], Inv);
                row.Flags = int.Parse(f[6], Inv);
                row.Closed = f[7] == "1";
                row.Area = Unum(f[8]);
                row.Length = Unum(f[9]);
                row.Radius = Unum(f[10]);
                row.P10 = UnPoint(f[11]);
                row.LL = UnPoint(f[12]);
                row.UR = UnPoint(f[13]);
                row.Bulges = UnFloats(f[14]);
                if (row.Bulges == null)
                {
                    row.Bulges = new List<double>();
                }
                List<Point2D> points = ParsePointsField(f[15]);
                contours.Add(row);
                if (row.Handle != null)
                {
                    contourIndex[row.Handle] = contours.Count - 1;
                    vertices[row.Handle] = points;
                }
                List<Point2D> memberPoints =
                    SpatialAndGeometry.MemberPoints(row, vertices, 0.1);
                List<Point2D> rawPoints =
                    SpatialAndGeometry.RawMemberPoints(row, vertices);
                Point2D? center =
                    SpatialAndGeometry.MemberGeometryCenter(row, vertices);
                MinimumAreaRectangleResult mar =
                    SpatialAndGeometry.MinimumAreaRectangle(memberPoints);
                output.Add(
                    (contours.Count - 1).ToString(Inv) + "\t" +
                    PointsField(memberPoints) + "\t" +
                    PointsField(rawPoints) + "\t" +
                    PointField(center) + "\t" +
                    Num(mar.LongAxisAngle) + "\t" +
                    Num(mar.LongSide) + "\t" +
                    Num(mar.ShortSide));
            }
            WriteLines(Path.Combine(outDir, "out_contours.tsv"), output);
        }

        private static void ProcessPairs(
            string outDir,
            List<ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices)
        {
            List<string> shapeLines = new List<string>();
            for (int i = 0; i < contours.Count; i++)
            {
                for (int j = 0; j < contours.Count; j++)
                {
                    bool contains = SpatialAndGeometry.ShapeContains(
                        contours[i], contours[j], vertices);
                    shapeLines.Add(i.ToString(Inv) + "\t" + j.ToString(Inv) + "\t" +
                        (contains ? "1" : "0"));
                }
            }
            WriteLines(Path.Combine(outDir, "out_shape_contains.tsv"), shapeLines);

            List<string> minLines = new List<string>();
            for (int i = 0; i < contours.Count; i++)
            {
                for (int j = i + 1; j < contours.Count; j++)
                {
                    double distance = SpatialAndGeometry.MinVertexDistance(
                        contours[i], contours[j], vertices);
                    minLines.Add(i.ToString(Inv) + "\t" + j.ToString(Inv) + "\t" +
                        Num(distance));
                }
            }
            WriteLines(Path.Combine(outDir, "out_min_dist.tsv"), minLines);

            List<string> devLines = new List<string>();
            for (int i = 0; i < contours.Count; i++)
            {
                for (int mode = 0; mode < 2; mode++)
                {
                    List<Point2D> sp = mode == 0
                        ? SpatialAndGeometry.RawMemberPoints(contours[i], vertices)
                        : SpatialAndGeometry.MemberPoints(contours[i], vertices, 0.1);
                    List<Point2D> ap = mode == 0
                        ? SpatialAndGeometry.RawMemberPoints(contours[i], vertices)
                        : SpatialAndGeometry.MemberPoints(contours[i], vertices, 0.1);
                    GeometryDeviationResult dev = DeviationAndRotation.GeometryDeviation(
                        contours[i], contours[i], sp, ap);
                    devLines.Add(i.ToString(Inv) + "\t" + i.ToString(Inv) + "\t" +
                        (mode == 0 ? "raw" : "member") + "\t" +
                        (dev.Deformed ? "1" : "0") + "\t" + Num(dev.Score) + "\t" +
                        Num(dev.MaxDeviation) + "\t" + B64(dev.Detail));
                }
            }
            for (int i = 0; i < contours.Count; i++)
            {
                for (int j = i + 1; j < contours.Count; j++)
                {
                    if (!string.Equals(contours[i].EType, contours[j].EType,
                        StringComparison.Ordinal))
                    {
                        continue;
                    }
                    List<Point2D> rawSp =
                        SpatialAndGeometry.RawMemberPoints(contours[i], vertices);
                    List<Point2D> rawAp =
                        SpatialAndGeometry.RawMemberPoints(contours[j], vertices);
                    GeometryDeviationResult rawDev = DeviationAndRotation.GeometryDeviation(
                        contours[i], contours[j], rawSp, rawAp);
                    devLines.Add(i.ToString(Inv) + "\t" + j.ToString(Inv) +
                        "\traw\t" + (rawDev.Deformed ? "1" : "0") + "\t" +
                        Num(rawDev.Score) + "\t" + Num(rawDev.MaxDeviation) + "\t" +
                        B64(rawDev.Detail));
                    if (contours[i].EType != "AcDbCircle")
                    {
                        List<Point2D> memSp =
                            SpatialAndGeometry.MemberPoints(contours[i], vertices, 0.1);
                        List<Point2D> memAp =
                            SpatialAndGeometry.MemberPoints(contours[j], vertices, 0.1);
                        GeometryDeviationResult memDev = DeviationAndRotation.GeometryDeviation(
                            contours[i], contours[j], memSp, memAp);
                        devLines.Add(i.ToString(Inv) + "\t" + j.ToString(Inv) +
                            "\tmember\t" + (memDev.Deformed ? "1" : "0") + "\t" +
                            Num(memDev.Score) + "\t" + Num(memDev.MaxDeviation) + "\t" +
                            B64(memDev.Detail));
                    }
                }
            }
            WriteLines(Path.Combine(outDir, "out_geom_dev.tsv"), devLines);

            double[] angles = new double[] { 0.0, 0.37, Math.PI / 2.0 };
            List<string> rotLines = new List<string>();
            for (int i = 0; i < contours.Count; i++)
            {
                BBox? box = LabelsAndProbe.BBoxOf(contours[i]);
                if (!box.HasValue)
                {
                    continue;
                }
                Point2D pivot = LabelsAndProbe.BBoxCenter(box.Value);
                List<ScanContour> single = new List<ScanContour>();
                single.Add(contours[i]);
                for (int ai = 0; ai < angles.Length; ai++)
                {
                    BBox? rotated = DeviationAndRotation.RotatedBBox(
                        single, vertices, pivot, angles[ai]);
                    rotLines.Add(i.ToString(Inv) + "\t" + ai.ToString(Inv) + "\t" +
                        BoxField(rotated));
                }
            }
            WriteLines(Path.Combine(outDir, "out_rot_bbox.tsv"), rotLines);

            List<string> rotResult = new List<string>();
            for (int i = 0; i < contours.Count; i++)
            {
                List<ScanContour> single = new List<ScanContour>();
                single.Add(contours[i]);
                VerticalRotationResult v =
                    DeviationAndRotation.VerticalRotation(single, vertices);
                LeftFacingRotationResult l =
                    DeviationAndRotation.LeftFacingRotation(single, vertices);
                rotResult.Add(i.ToString(Inv) + "\t" + Num(v.Angle) + "\t" +
                    Num(v.LongAngle) + "\t" + Num(l.Angle) + "\t" +
                    Num(l.LongAngle) + "\t" + Num(l.Score));
            }
            WriteLines(Path.Combine(outDir, "out_contour_rot.tsv"), rotResult);
        }

        private static void ProcessLabels(string fixtureDir, string outDir)
        {
            List<string> output = new List<string>();
            string[] lines = ReadLines(Path.Combine(fixtureDir, "label_cases.tsv"));
            for (int index = 0; index < lines.Length; index++)
            {
                string[] f = lines[index].Split('\t');
                string id = f[0];
                string raw = UnB64(f[1]);
                string labelText = UnB64(f[2]);
                string features = UnB64(f[3]);
                string units = UnB64(f[4]);
                int? maxQuantity = f[5] == "N" ? (int?)null : int.Parse(f[5], Inv);
                string clean = LabelsAndProbe.CleanLabel(raw);
                string extract = LabelsAndProbe.ExtractLabel(raw, features);
                int quantity = LabelsAndProbe.ParseLabelQuantity(
                    labelText, maxQuantity, units);
                NaturalLabelKey natural =
                    DeviationAndRotation.NaturalLabelKeyFor(labelText);
                output.Add(
                    id + "\t" + B64(clean) + "\t" + B64(extract) + "\t" +
                    quantity.ToString(Inv) + "\t" +
                    B64(natural.TokenSignature()) + "\t" + B64(natural.Text));
            }
            WriteLines(Path.Combine(outDir, "out_labels.tsv"), output);
        }

        private static void ProcessRobust(string fixtureDir, string outDir)
        {
            List<string> output = new List<string>();
            string[] lines = ReadLines(Path.Combine(fixtureDir, "robust_cases.tsv"));
            for (int index = 0; index < lines.Length; index++)
            {
                string[] f = lines[index].Split('\t');
                string id = f[0];
                int count = int.Parse(f[1], Inv);
                List<BBox?> boxes = new List<BBox?>();
                for (int b = 0; b < count; b++)
                {
                    boxes.Add(UnBox(f[2 + b]));
                }
                BBox? robust = LabelsAndProbe.RobustAnchorBox(boxes);
                output.Add(id + "\t" + BoxField(robust));
            }
            WriteLines(Path.Combine(outDir, "out_robust.tsv"), output);
        }

        private static void ProcessGroups(
            string fixtureDir,
            string outDir,
            List<ScanText> texts,
            List<ScanContour> contours,
            Dictionary<string, List<Point2D>> vertices)
        {
            Dictionary<string, ScanContour> contourMap =
                new Dictionary<string, ScanContour>();
            for (int index = 0; index < contours.Count; index++)
            {
                if (contours[index].Handle != null)
                {
                    contourMap[contours[index].Handle] = contours[index];
                }
            }
            List<string> output = new List<string>();
            string[] lines = ReadLines(Path.Combine(fixtureDir, "groups.tsv"));
            for (int index = 0; index < lines.Length; index++)
            {
                string[] f = lines[index].Split('\t');
                int gi = int.Parse(f[0], Inv);
                int textIdx = int.Parse(f[1], Inv);
                string[] memberTokens = f[2].Split(',');
                List<ScanContour> members = new List<ScanContour>();
                for (int token = 0; token < memberTokens.Length; token++)
                {
                    if (memberTokens[token].Length == 0)
                    {
                        continue;
                    }
                    members.Add(contours[int.Parse(memberTokens[token], Inv)]);
                }
                AlignGroup group = new AlignGroup();
                group.Text = texts[textIdx];
                group.Members = members;
                List<BBox?> memberBoxes = new List<BBox?>();
                for (int m = 0; m < members.Count; m++)
                {
                    memberBoxes.Add(LabelsAndProbe.BBoxOf(members[m]));
                }
                BBox? bbox = LabelsAndProbe.BBoxUnion(memberBoxes);
                List<AlignGroup> singleGroup = new List<AlignGroup>();
                singleGroup.Add(group);
                List<BBox?> anchorBoxes = LabelsAndProbe.GroupAnchorBoxes(singleGroup);
                BBox? robust = LabelsAndProbe.RobustAnchorBox(anchorBoxes);
                List<Point2D> componentPoints =
                    DeviationAndRotation.ComponentPoints(members, vertices);
                MinimumAreaRectangleResult mar =
                    SpatialAndGeometry.MinimumAreaRectangle(componentPoints);
                VerticalRotationResult vertical =
                    DeviationAndRotation.VerticalRotation(members, vertices);
                LeftFacingRotationResult left =
                    DeviationAndRotation.LeftFacingRotation(members, vertices);
                BBox? rotatedBox = null;
                if (bbox.HasValue)
                {
                    Point2D pivot = LabelsAndProbe.BBoxCenter(bbox.Value);
                    rotatedBox = DeviationAndRotation.RotatedBBox(
                        members, vertices, pivot, 0.37);
                }
                List<GroupComponent> components =
                    DeviationAndRotation.SplitGroupComponents(group, vertices);
                StringBuilder splitSig = new StringBuilder();
                for (int c = 0; c < components.Count; c++)
                {
                    if (c > 0)
                    {
                        splitSig.Append(';');
                    }
                    for (int m = 0; m < components[c].Members.Count; m++)
                    {
                        if (m > 0)
                        {
                            splitSig.Append(',');
                        }
                        splitSig.Append(components[c].Members[m].Handle);
                    }
                    splitSig.Append('^');
                    splitSig.Append(BoxField(components[c].BBox));
                }

                List<string> handles = new List<string>();
                List<string> reversedHandles = new List<string>();
                for (int m = 0; m < members.Count; m++)
                {
                    handles.Add(members[m].Handle);
                }
                for (int m = members.Count - 1; m >= 0; m--)
                {
                    reversedHandles.Add(members[m].Handle);
                }
                double bboxWidth = bbox.HasValue ? bbox.Value.X1 - bbox.Value.X0 : 0.0;
                double bboxHeight = bbox.HasValue ? bbox.Value.Y1 - bbox.Value.Y0 : 0.0;
                AlignLayoutItem identityItem = MakeCopyItem(
                    members, reversedHandles, null, 0.0, 0.0, 0.0,
                    bboxWidth, bboxHeight);
                List<CopyHandleMatch> identityMatches =
                    DeviationAndRotation.MatchCopyHandles(identityItem, contourMap, vertices);
                AlignLayoutItem layoutItem = MakeCopyItem(
                    members, reversedHandles, UnPoint(f[3]), Unum(f[4]),
                    Unum(f[5]), Unum(f[6]), Unum(f[7]), Unum(f[8]));
                List<CopyHandleMatch> layoutMatches =
                    DeviationAndRotation.MatchCopyHandles(layoutItem, contourMap, vertices);
                string greedySig = "N";
                if (members.Count >= 2)
                {
                    List<string> greedyHandles = new List<string>();
                    greedyHandles.Add(handles[handles.Count - 1]);
                    AlignLayoutItem greedyItem = MakeCopyItem(
                        members, greedyHandles, null, 0.0, 0.0, 0.0,
                        bboxWidth, bboxHeight);
                    greedySig = MatchSig(DeviationAndRotation.MatchCopyHandles(
                        greedyItem, contourMap, vertices));
                }
                output.Add(
                    gi.ToString(Inv) + "\t" +
                    BoxField(bbox) + "\t" +
                    BoxField(robust) + "\t" +
                    Num(mar.LongAxisAngle) + "\t" +
                    Num(mar.LongSide) + "\t" +
                    Num(mar.ShortSide) + "\t" +
                    Num(vertical.Angle) + "\t" +
                    Num(vertical.LongAngle) + "\t" +
                    Num(left.Angle) + "\t" +
                    Num(left.LongAngle) + "\t" +
                    Num(left.Score) + "\t" +
                    BoxField(rotatedBox) + "\t" +
                    splitSig.ToString() + "\t" +
                    MatchSig(identityMatches) + "\t" +
                    MatchSig(layoutMatches) + "\t" +
                    greedySig);
            }
            WriteLines(Path.Combine(outDir, "out_groups.tsv"), output);
        }

        private static void ProcessProbe(
            string fixtureDir,
            string outDir,
            List<ScanText> goldenTexts)
        {
            string probePath = Path.Combine(fixtureDir, "probe_sample.txt");
            string verticesPath = Path.Combine(fixtureDir, "vertices_sample.txt");
            ProbeLoadResult loaded =
                LabelsAndProbe.LoadProbe(probePath, verticesPath, null);
            List<string> meta = new List<string>();
            meta.Add("counts\t" +
                loaded.Texts.Count.ToString(Inv) + "\t" +
                loaded.Contours.Count.ToString(Inv) + "\t" +
                loaded.Blocks.Count.ToString(Inv) + "\t" +
                loaded.Vertices.Count.ToString(Inv) + "\t" +
                loaded.Errors.Count.ToString(Inv));
            WriteLines(Path.Combine(outDir, "out_probe_meta.tsv"), meta);

            List<string> textLines = new List<string>();
            for (int index = 0; index < loaded.Texts.Count; index++)
            {
                StringBuilder builder = new StringBuilder();
                builder.Append(index.ToString(Inv));
                WriteTextRow(builder, loaded.Texts[index]);
                textLines.Add(builder.ToString());
            }
            WriteLines(Path.Combine(outDir, "out_probe_texts.tsv"), textLines);

            List<string> contourLines = new List<string>();
            for (int index = 0; index < loaded.Contours.Count; index++)
            {
                ScanContour row = loaded.Contours[index];
                contourLines.Add(
                    index.ToString(Inv) + "\t" +
                    B64(row.Handle) + "\t" +
                    B64(row.EType) + "\t" +
                    B64(row.Layer) + "\t" +
                    (row.Color.HasValue ? row.Color.Value.ToString(Inv) : "0") + "\t" +
                    (row.EffectiveColor.HasValue ? row.EffectiveColor.Value.ToString(Inv) : "0") + "\t" +
                    row.Flags.ToString(Inv) + "\t" +
                    (row.Closed ? "1" : "0") + "\t" +
                    Num(row.Area) + "\t" +
                    Num(row.Length) + "\t" +
                    Num(row.Radius) + "\t" +
                    PointField(row.P10) + "\t" +
                    PointField(row.LL) + "\t" +
                    PointField(row.UR) + "\t" +
                    FloatsField(row.Bulges));
            }
            WriteLines(Path.Combine(outDir, "out_probe_contours.tsv"), contourLines);

            List<string> blockLines = new List<string>();
            for (int index = 0; index < loaded.Blocks.Count; index++)
            {
                ScanBlock row = loaded.Blocks[index];
                blockLines.Add(
                    index.ToString(Inv) + "\t" +
                    B64(row.Handle) + "\t" +
                    B64(row.EType) + "\t" +
                    B64(row.Layer) + "\t" +
                    (row.Color.HasValue ? row.Color.Value.ToString(Inv) : "0") + "\t" +
                    (row.EffectiveColor.HasValue ? row.EffectiveColor.Value.ToString(Inv) : "0") + "\t" +
                    PointField(row.Insert) + "\t" +
                    PointField(row.LL) + "\t" +
                    PointField(row.UR));
            }
            WriteLines(Path.Combine(outDir, "out_probe_blocks.tsv"), blockLines);

            List<string> vertexLines = new List<string>();
            foreach (KeyValuePair<string, List<Point2D>> pair in loaded.Vertices)
            {
                vertexLines.Add(B64(pair.Key) + "\t" + PointsField(pair.Value));
            }
            WriteLines(Path.Combine(outDir, "out_probe_vertices.tsv"), vertexLines);
            UnitCheck("load_probe_counts",
                loaded.Texts.Count == 219 && loaded.Contours.Count == 41 &&
                loaded.Blocks.Count == 5 && loaded.Vertices.Count == 41 &&
                loaded.Errors.Count == 0,
                "texts=" + loaded.Texts.Count.ToString(Inv) +
                " contours=" + loaded.Contours.Count.ToString(Inv) +
                " blocks=" + loaded.Blocks.Count.ToString(Inv) +
                " vertices=" + loaded.Vertices.Count.ToString(Inv) +
                " errors=" + loaded.Errors.Count.ToString(Inv));
            if (goldenTexts.Count > 0 && loaded.Texts.Count == goldenTexts.Count)
            {
                UnitCheck("load_probe_1fb300_anchor",
                    NearPoint(loaded.Texts[0].Insert, goldenTexts[0].Insert, 1.0e-6),
                    "loaded=" + PointField(loaded.Texts[0].Insert));
            }
        }

        public static int Main(string[] args)
        {
            string baseDir = Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location);
            string fixtureDir = Path.Combine(baseDir, "fixtures");
            string outDir = Path.Combine(baseDir, "out");
            if (!Directory.Exists(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            RunUnitTests();
            List<ScanText> texts = new List<ScanText>();
            Dictionary<string, int> textIndex = new Dictionary<string, int>();
            ProcessTexts(fixtureDir, outDir, texts, textIndex);
            List<ScanContour> contours = new List<ScanContour>();
            Dictionary<string, int> contourIndex = new Dictionary<string, int>();
            Dictionary<string, List<Point2D>> vertices =
                new Dictionary<string, List<Point2D>>();
            ProcessContours(
                fixtureDir, outDir, contours, contourIndex, vertices);
            ProcessPairs(outDir, contours, vertices);
            ProcessLabels(fixtureDir, outDir);
            ProcessRobust(fixtureDir, outDir);
            ProcessGroups(
                fixtureDir, outDir, texts, contours, vertices);
            ProcessProbe(fixtureDir, outDir, texts);
            Console.WriteLine("UNIT SUMMARY: total=" + _unitTotal.ToString(Inv) +
                " failed=" + _unitFailed.ToString(Inv));
            return _unitFailed == 0 ? 0 : 1;
        }
    }
}
