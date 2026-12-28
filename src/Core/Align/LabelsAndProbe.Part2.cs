using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PureCS.Core.Align
{
    public static partial class LabelsAndProbe
    {
        // V2 Source: src/core/align/labels_and_probe.py:571-759 (load_probe)
        private static double? FiniteOrNoneString(string value)
        {
            if (value == null)
            {
                return null;
            }
            double parsed;
            if (!AlignMath.TryParseDouble(value, out parsed) ||
                !AlignMath.IsFinite(parsed))
            {
                return null;
            }
            return parsed;
        }

        // V2 Source: src/core/align/labels_and_probe.py:571-759 (load_probe)
        public static ProbeLoadResult LoadProbe(string probePath, string verticesPath, object features)
        {
            ProbeLoadResult result = new ProbeLoadResult();
            string data = Encoding.Default.GetString(File.ReadAllBytes(probePath));
            using (StringReader reader = new StringReader(data))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 ||
                        line.StartsWith("#DONE", StringComparison.Ordinal) ||
                        line.StartsWith("#OK", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    string[] fields = line.Split('|');
                    if (fields[0] == "ERR")
                    {
                        result.Errors.Add(fields);
                    }
                    else if (fields[0] == "T" && fields.Length >= 13)
                    {
                        string etype = fields[2];
                        string raw = fields[5];
                        Point2D? insert = ParsePoint(fields[6]);
                        Point2D? rawP11 = ParsePoint(fields[7]);
                        double? rotation = FiniteOrNoneString(fields[8]);
                        double? height = FiniteOrNoneString(fields[9]);
                        double? width = FiniteOrNoneString(fields[10]);
                        Point2D? ll = ParsePoint(fields[11]);
                        Point2D? ur = ParsePoint(fields[12]);
                        double? actualWidth = fields.Length >= 15
                            ? FiniteOrNoneString(fields[14])
                            : null;
                        double? actualHeight = fields.Length >= 16
                            ? FiniteOrNoneString(fields[15])
                            : null;
                        int? attachment = fields.Length >= 17 && fields[16].Length > 0
                            ? (int?)ParseInt(fields[16], 0)
                            : null;
                        if (_point_bad(fields[6]) ||
                            _point_bad(fields[11]) ||
                            _point_bad(fields[12]))
                        {
                            result.Errors.Add(new string[] {
                                "ERR",
                                fields.Length > 1 ? fields[1] : "",
                                "损坏的文字字段（NaN/Inf/非数字）"
                            });
                            continue;
                        }
                        bool isMText = _is_mtext_type(etype);
                        Point2D? dirVector = isMText ? rawP11 : null;
                        Point2D? alignPoint = isMText ? null : rawP11;
                        if (alignPoint.HasValue && insert.HasValue &&
                            Math.Abs(alignPoint.Value.X) <= 1.0e-6 &&
                            Math.Abs(alignPoint.Value.Y) <= 1.0e-6 &&
                            AlignMath.Hypot(insert.Value.X, insert.Value.Y) > 1.0)
                        {
                            alignPoint = null;
                        }
                        int color = ParseInt(fields[4]);
                        int effectiveColor = fields.Length >= 14
                            ? ParseInt(fields[13], color)
                            : color;
                        ScanText row = new ScanText();
                        row.Handle = fields[1];
                        row.EType = etype;
                        row.Layer = fields[3];
                        row.Color = color;
                        row.EffectiveColor = effectiveColor;
                        row.Raw = raw;
                        row.Label = ExtractLabel(raw, features);
                        row.Insert = insert;
                        row.RawInsert = insert;
                        row.AlignPoint = alignPoint;
                        row.DirVec = dirVector;
                        row.Rotation = rotation;
                        row.Height = height;
                        row.Width = width;
                        row.ActualWidth = actualWidth;
                        row.ActualHeight = actualHeight;
                        row.Attachment = attachment;
                        row.LL = ll;
                        row.UR = ur;
                        row.RawLL = ll;
                        row.RawUR = ur;
                        Point2D? anchor = TextAnchor(row);
                        if (anchor.HasValue)
                        {
                            row.Insert = anchor;
                        }
                        if (isMText)
                        {
                            BBox? visualBox = _text_visual_bbox(row);
                            if (visualBox.HasValue)
                            {
                                row.LL = new Point2D(visualBox.Value.X0, visualBox.Value.Y0);
                                row.UR = new Point2D(visualBox.Value.X1, visualBox.Value.Y1);
                            }
                        }
                        result.Texts.Add(row);
                    }
                    else if (fields[0] == "C" && fields.Length >= 12)
                    {
                        double? area = FiniteOrNoneString(fields[6]);
                        double? length = FiniteOrNoneString(fields[7]);
                        double? radius = FiniteOrNoneString(fields[8]);
                        Point2D? p10 = ParsePoint(fields[9]);
                        Point2D? ll = ParsePoint(fields[10]);
                        Point2D? ur = ParsePoint(fields[11]);
                        if (_point_bad(fields[9]) ||
                            _point_bad(fields[10]) ||
                            _point_bad(fields[11]))
                        {
                            result.Errors.Add(new string[] {
                                "ERR",
                                fields.Length > 1 ? fields[1] : "",
                                "损坏的轮廓字段（NaN/Inf/非数字）"
                            });
                            continue;
                        }
                        int color = ParseInt(fields[4]);
                        int flags = ParseInt(fields[5]);
                        ScanContour contour = new ScanContour();
                        contour.Handle = fields[1];
                        contour.EType = fields[2];
                        contour.Layer = fields[3];
                        contour.Color = color;
                        contour.EffectiveColor = fields.Length >= 13
                            ? ParseInt(fields[12], color)
                            : color;
                        contour.Flags = flags;
                        contour.Closed = fields[2] == "AcDbCircle" || (flags & 1) != 0;
                        contour.Area = area;
                        contour.Length = length;
                        contour.Radius = radius;
                        contour.P10 = p10;
                        contour.LL = ll;
                        contour.UR = ur;
                        result.Contours.Add(contour);
                    }
                    else if (fields[0] == "B" && fields.Length >= 8)
                    {
                        Point2D? insert = ParsePoint(fields[5]);
                        Point2D? ll = ParsePoint(fields[6]);
                        Point2D? ur = ParsePoint(fields[7]);
                        if (_point_bad(fields[5]) ||
                            _point_bad(fields[6]) ||
                            _point_bad(fields[7]))
                        {
                            result.Errors.Add(new string[] {
                                "ERR",
                                fields.Length > 1 ? fields[1] : "",
                                "损坏的块字段（NaN/Inf/非数字）"
                            });
                            continue;
                        }
                        int color = ParseInt(fields[4]);
                        ScanBlock block = new ScanBlock();
                        block.Handle = fields[1];
                        block.EType = fields[2];
                        block.Layer = fields[3];
                        block.Color = color;
                        block.EffectiveColor = fields.Length >= 9
                            ? ParseInt(fields[8], color)
                            : color;
                        block.Insert = insert;
                        block.LL = ll;
                        block.UR = ur;
                        result.Blocks.Add(block);
                    }
                }
            }

            Dictionary<string, List<double>> vertexBulges =
                new Dictionary<string, List<double>>();
            if (!string.IsNullOrEmpty(verticesPath))
            {
                string vertexData = Encoding.Default.GetString(File.ReadAllBytes(verticesPath));
                using (StringReader reader = new StringReader(vertexData))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        string[] fields = line.Split('|');
                        if (fields[0] != "V" || fields.Length < 4)
                        {
                            continue;
                        }
                        string bulgeValues = "";
                        string values;
                        if (fields[2].StartsWith("AcDb", StringComparison.Ordinal))
                        {
                            if (fields[2] == "AcDbCircle" && fields.Length >= 4)
                            {
                                values = fields[3].Replace(",", ";");
                            }
                            else if (fields.Length >= 6)
                            {
                                values = fields[5];
                                if (fields.Length >= 7)
                                {
                                    bulgeValues = fields[6];
                                }
                            }
                            else
                            {
                                continue;
                            }
                        }
                        else
                        {
                            values = fields[2];
                            if (fields.Length >= 4)
                            {
                                bulgeValues = fields[3];
                            }
                        }

                        List<double> numbers = new List<double>();
                        if (values.Length > 0)
                        {
                            string[] valueParts = values.Split(';');
                            for (int index = 0; index < valueParts.Length; index++)
                            {
                                if (valueParts[index].Length == 0)
                                {
                                    continue;
                                }
                                double? number = FiniteOrNoneString(valueParts[index]);
                                if (!number.HasValue)
                                {
                                    numbers.Clear();
                                    break;
                                }
                                numbers.Add(number.Value);
                            }
                        }
                        List<double> bulges = new List<double>();
                        if (bulgeValues.Length > 0)
                        {
                            string[] bulgeParts = bulgeValues.Split(';');
                            for (int index = 0; index < bulgeParts.Length; index++)
                            {
                                if (bulgeParts[index].Length == 0)
                                {
                                    continue;
                                }
                                double? bulge = FiniteOrNoneString(bulgeParts[index]);
                                if (!bulge.HasValue)
                                {
                                    bulges.Clear();
                                    break;
                                }
                                bulges.Add(bulge.Value);
                            }
                        }
                        List<Point2D> points = new List<Point2D>();
                        int pointIndex = 0;
                        while (pointIndex + 1 < numbers.Count)
                        {
                            points.Add(new Point2D(numbers[pointIndex], numbers[pointIndex + 1]));
                            pointIndex += 2;
                        }
                        string handle = fields.Length > 1 ? fields[1] : "";
                        if (handle.Length == 0 || points.Count == 0)
                        {
                            continue;
                        }
                        result.Vertices[handle] = points;
                        while (bulges.Count < points.Count)
                        {
                            bulges.Add(0.0);
                        }
                        List<double> trimmedBulges = new List<double>();
                        for (int index = 0; index < points.Count; index++)
                        {
                            trimmedBulges.Add(bulges[index]);
                        }
                        vertexBulges[handle] = trimmedBulges;
                    }
                }
            }
            for (int index = 0; index < result.Contours.Count; index++)
            {
                ScanContour contour = result.Contours[index];
                List<double> bulges;
                if (contour.Handle != null &&
                    vertexBulges.TryGetValue(contour.Handle, out bulges))
                {
                    contour.Bulges = bulges;
                }
                else
                {
                    contour.Bulges = new List<double>();
                }
            }
            return result;
        }

        // V2 Source: src/core/align/labels_and_probe.py:571-759 (load_probe)
        public static ProbeLoadResult LoadProbe(string probePath, string verticesPath)
        {
            return LoadProbe(probePath, verticesPath, null);
        }

        // V2 Source: src/core/align/labels_and_probe.py:571-759 (load_probe)
        public static ProbeLoadResult LoadProbe(string probePath)
        {
            return LoadProbe(probePath, null, null);
        }
    }
}
