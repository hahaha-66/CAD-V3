using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Contracts;
using PureCS.Core.Align;
using PureCS.Infra.Storage;

namespace PureCS.Tools.AlignGolden
{
    internal static class GoldenRunner
    {
        private static Dictionary<string, object> AsDictionary(
            object value)
        {
            Dictionary<string, object> result =
                value as Dictionary<string, object>;
            if (result == null)
            {
                throw new InvalidOperationException(
                    "expected JSON object");
            }
            return result;
        }

        private static List<object> AsList(object value)
        {
            List<object> result = value as List<object>;
            if (result == null)
            {
                throw new InvalidOperationException(
                    "expected JSON array");
            }
            return result;
        }

        private static object GetValue(
            Dictionary<string, object> values,
            string key)
        {
            object value;
            if (values == null ||
                !values.TryGetValue(key, out value))
            {
                return null;
            }
            return value;
        }

        private static string GetString(
            Dictionary<string, object> values,
            string key)
        {
            object value = GetValue(values, key);
            if (value == null)
            {
                return null;
            }
            return Convert.ToString(
                value, CultureInfo.InvariantCulture);
        }

        private static double? ToNullableDouble(object value)
        {
            if (value == null)
            {
                return null;
            }
            if (value is double)
            {
                return (double)value;
            }
            if (value is long)
            {
                return (double)(long)value;
            }
            if (value is int)
            {
                return (double)(int)value;
            }
            if (value is float)
            {
                return (double)(float)value;
            }
            if (value is decimal)
            {
                return (double)(decimal)value;
            }
            double parsed;
            string text = Convert.ToString(
                value, CultureInfo.InvariantCulture);
            if (text != null && double.TryParse(
                text.Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out parsed))
            {
                return parsed;
            }
            throw new FormatException(
                "expected numeric JSON value");
        }

        private static double? GetNullableDouble(
            Dictionary<string, object> values,
            string key)
        {
            return ToNullableDouble(GetValue(values, key));
        }

        private static double GetDouble(
            Dictionary<string, object> values,
            string key,
            double defaultValue)
        {
            double? value = GetNullableDouble(values, key);
            return value.HasValue ? value.Value : defaultValue;
        }

        private static int? ToNullableInt(object value)
        {
            double? numeric = ToNullableDouble(value);
            if (!numeric.HasValue)
            {
                return null;
            }
            if (double.IsNaN(numeric.Value) ||
                double.IsInfinity(numeric.Value))
            {
                throw new FormatException(
                    "expected finite integer JSON value");
            }
            return (int)Math.Truncate(numeric.Value);
        }

        private static int? GetNullableInt(
            Dictionary<string, object> values,
            string key)
        {
            return ToNullableInt(GetValue(values, key));
        }

        private static int GetInt(
            Dictionary<string, object> values,
            string key,
            int defaultValue)
        {
            int? value = GetNullableInt(values, key);
            return value.HasValue ? value.Value : defaultValue;
        }

        private static bool GetBool(
            Dictionary<string, object> values,
            string key,
            bool defaultValue)
        {
            object value = GetValue(values, key);
            if (value == null)
            {
                return defaultValue;
            }
            if (value is bool)
            {
                return (bool)value;
            }
            return Convert.ToBoolean(
                value, CultureInfo.InvariantCulture);
        }

        private static Point2D? ParsePoint(object value)
        {
            if (value == null)
            {
                return null;
            }
            List<object> coordinates = AsList(value);
            if (coordinates.Count < 2)
            {
                throw new FormatException(
                    "expected [x, y] point");
            }
            double? x = ToNullableDouble(coordinates[0]);
            double? y = ToNullableDouble(coordinates[1]);
            if (!x.HasValue || !y.HasValue)
            {
                return null;
            }
            return new Point2D(x.Value, y.Value);
        }

        private static ScanContour ParseContour(
            Dictionary<string, object> values)
        {
            ScanContour contour = new ScanContour();
            contour.Handle = GetString(values, "handle");
            contour.EType = GetString(values, "etype");
            contour.Layer = GetString(values, "layer");
            contour.Color = GetNullableInt(values, "color");
            contour.EffectiveColor =
                GetNullableInt(values, "effective_color");
            contour.LL = ParsePoint(GetValue(values, "ll"));
            contour.UR = ParsePoint(GetValue(values, "ur"));
            contour.Flags = GetInt(values, "flags", 0);
            contour.Closed =
                GetBool(values, "closed", false);
            contour.Area = GetNullableDouble(values, "area");
            contour.Length =
                GetNullableDouble(values, "length");
            contour.Radius =
                GetNullableDouble(values, "radius");
            contour.P10 = ParsePoint(GetValue(values, "p10"));
            contour.Bulges = new List<double>();
            object bulgesValue = GetValue(values, "bulges");
            if (bulgesValue != null)
            {
                List<object> bulges = AsList(bulgesValue);
                for (int index = 0;
                    index < bulges.Count;
                    index++)
                {
                    double? bulge =
                        ToNullableDouble(bulges[index]);
                    contour.Bulges.Add(
                        bulge.HasValue ? bulge.Value : 0.0);
                }
            }
            return contour;
        }

        private static ScanText ParseText(
            Dictionary<string, object> values)
        {
            ScanText text = new ScanText();
            text.Handle = GetString(values, "handle");
            text.EType = GetString(values, "etype");
            text.Layer = GetString(values, "layer");
            text.Color = GetNullableInt(values, "color");
            text.EffectiveColor =
                GetNullableInt(values, "effective_color");
            text.LL = ParsePoint(GetValue(values, "ll"));
            text.UR = ParsePoint(GetValue(values, "ur"));
            text.Raw = GetString(values, "raw");
            text.Label = GetString(values, "label");
            text.Insert = ParsePoint(GetValue(values, "insert"));
            text.RawInsert =
                ParsePoint(GetValue(values, "raw_insert"));
            text.AlignPoint =
                ParsePoint(GetValue(values, "align_point"));
            text.DirVec =
                ParsePoint(GetValue(values, "dir_vec"));
            text.Rotation =
                GetNullableDouble(values, "rotation");
            text.Height =
                GetNullableDouble(values, "height");
            text.Width =
                GetNullableDouble(values, "width");
            text.ActualWidth =
                GetNullableDouble(values, "actual_width");
            text.ActualHeight =
                GetNullableDouble(values, "actual_height");
            text.Attachment =
                GetNullableInt(values, "attachment");
            text.RawLL =
                ParsePoint(GetValue(values, "raw_ll"));
            text.RawUR =
                ParsePoint(GetValue(values, "raw_ur"));
            return text;
        }

        private static ScanBlock ParseBlock(
            Dictionary<string, object> values)
        {
            ScanBlock block = new ScanBlock();
            block.Handle = GetString(values, "handle");
            block.EType = GetString(values, "etype");
            block.Layer = GetString(values, "layer");
            block.Color = GetNullableInt(values, "color");
            block.EffectiveColor =
                GetNullableInt(values, "effective_color");
            block.LL = ParsePoint(GetValue(values, "ll"));
            block.UR = ParsePoint(GetValue(values, "ur"));
            block.Insert =
                ParsePoint(GetValue(values, "insert"));
            return block;
        }

        private static ScanData ParseScan(ScanData scan, object value)
        {
            Dictionary<string, object> root =
                AsDictionary(value);
            scan.Blocks = new List<ScanBlock>();
            object blocksValue = GetValue(root, "blocks");
            if (blocksValue != null)
            {
                List<object> blocks = AsList(blocksValue);
                for (int index = 0;
                    index < blocks.Count;
                    index++)
                {
                    scan.Blocks.Add(ParseBlock(
                        AsDictionary(blocks[index])));
                }
            }
            scan.Contours = new List<ScanContour>();
            object contoursValue = GetValue(root, "contours");
            if (contoursValue != null)
            {
                List<object> contours = AsList(contoursValue);
                for (int index = 0;
                    index < contours.Count;
                    index++)
                {
                    scan.Contours.Add(ParseContour(
                        AsDictionary(contours[index])));
                }
            }
            scan.Texts = new List<ScanText>();
            object textsValue = GetValue(root, "texts");
            if (textsValue != null)
            {
                List<object> texts = AsList(textsValue);
                for (int index = 0;
                    index < texts.Count;
                    index++)
                {
                    scan.Texts.Add(ParseText(
                        AsDictionary(texts[index])));
                }
            }
            scan.Errors = new List<string[]>();
            object errorsValue = GetValue(root, "errors");
            if (errorsValue != null)
            {
                List<object> errors = AsList(errorsValue);
                for (int index = 0;
                    index < errors.Count;
                    index++)
                {
                    object error = errors[index];
                    if (error is List<object>)
                    {
                        List<object> parts = AsList(error);
                        string[] row = new string[parts.Count];
                        for (int partIndex = 0;
                            partIndex < parts.Count;
                            partIndex++)
                        {
                            row[partIndex] = parts[partIndex] == null
                                ? null
                                : Convert.ToString(
                                    parts[partIndex],
                                    CultureInfo.InvariantCulture);
                        }
                        scan.Errors.Add(row);
                    }
                    else
                    {
                        scan.Errors.Add(new string[] {
                            error == null
                                ? null
                                : Convert.ToString(
                                    error,
                                    CultureInfo.InvariantCulture)
                        });
                    }
                }
            }
            scan.VerticesMap =
                new Dictionary<string, List<Point2D>>();
            object verticesValue =
                GetValue(root, "vertices_map");
            if (verticesValue != null)
            {
                Dictionary<string, object> vertices =
                    AsDictionary(verticesValue);
                foreach (KeyValuePair<string, object> pair
                    in vertices)
                {
                    List<Point2D> points = new List<Point2D>();
                    List<object> pointRows = AsList(pair.Value);
                    for (int index = 0;
                        index < pointRows.Count;
                        index++)
                    {
                        Point2D? point =
                            ParsePoint(pointRows[index]);
                        if (point.HasValue)
                        {
                            points.Add(point.Value);
                        }
                    }
                    scan.VerticesMap[pair.Key] = points;
                }
            }
            return scan;
        }

        private static AlignOptions ParseOptions(object value)
        {
            AlignOptions options = new AlignOptions();
            Dictionary<string, object> root =
                value == null
                ? new Dictionary<string, object>()
                : AsDictionary(value);
            options.AlignLayer =
                GetString(root, "align_layer");
            object colorsValue =
                GetValue(root, "baseline_colors");
            if (colorsValue != null)
            {
                List<object> colors = AsList(colorsValue);
                for (int index = 0;
                    index < colors.Count;
                    index++)
                {
                    int? color =
                        ToNullableInt(colors[index]);
                    if (color.HasValue)
                    {
                        options.BaselineColors.Add(
                            color.Value);
                    }
                }
            }
            object handlesValue =
                GetValue(root, "selected_handles");
            if (handlesValue != null)
            {
                List<object> handles = AsList(handlesValue);
                for (int index = 0;
                    index < handles.Count;
                    index++)
                {
                    if (handles[index] != null)
                    {
                        options.SelectedHandles.Add(
                            Convert.ToString(
                                handles[index],
                                CultureInfo.InvariantCulture));
                    }
                }
            }
            object cleanValue = GetValue(root, "clean_layer");
            if (cleanValue != null)
            {
                options.CleanLayer = Convert.ToString(
                    cleanValue, CultureInfo.InvariantCulture);
            }
            object unlabeledValue =
                GetValue(root, "align_unlabeled_mode");
            if (unlabeledValue != null)
            {
                options.AlignUnlabeledMode = Convert.ToString(
                    unlabeledValue,
                    CultureInfo.InvariantCulture);
            }
            object autoColorValue =
                GetValue(root, "align_auto_label_color");
            if (autoColorValue != null)
            {
                options.AlignAutoLabelColor =
                    autoColorValue;
            }
            object autoPrefixValue =
                GetValue(root, "align_auto_label_prefix");
            if (autoPrefixValue != null)
            {
                options.AlignAutoLabelPrefix =
                    Convert.ToString(
                        autoPrefixValue,
                        CultureInfo.InvariantCulture);
            }
            return options;
        }

        private static List<object> SerializePoint(
            Point2D? point)
        {
            if (!point.HasValue)
            {
                return null;
            }
            List<object> result = new List<object>();
            result.Add(point.Value.X);
            result.Add(point.Value.Y);
            return result;
        }

        private static List<object> SerializeBBox(
            BBox? box)
        {
            if (!box.HasValue)
            {
                return null;
            }
            List<object> result = new List<object>();
            result.Add(box.Value.X0);
            result.Add(box.Value.Y0);
            result.Add(box.Value.X1);
            result.Add(box.Value.Y1);
            return result;
        }

        private static object SerializeNullable(
            double? value)
        {
            return value.HasValue
                ? (object)value.Value
                : null;
        }

        private static object SerializeNullableInt(
            int? value)
        {
            return value.HasValue
                ? (object)value.Value
                : null;
        }

        private static Dictionary<string, object> SerializeContour(
            ScanContour contour)
        {
            if (contour == null)
            {
                return null;
            }
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            result["area"] =
                SerializeNullable(contour.Area);
            List<object> bulges = new List<object>();
            if (contour.Bulges != null)
            {
                for (int index = 0;
                    index < contour.Bulges.Count;
                    index++)
                {
                    bulges.Add(contour.Bulges[index]);
                }
            }
            result["bulges"] = bulges;
            result["closed"] = contour.Closed;
            result["color"] =
                SerializeNullableInt(contour.Color);
            result["effective_color"] =
                SerializeNullableInt(
                    contour.EffectiveColor);
            result["etype"] = contour.EType;
            result["flags"] = contour.Flags;
            result["handle"] = contour.Handle;
            result["layer"] = contour.Layer;
            result["length"] =
                SerializeNullable(contour.Length);
            result["ll"] = SerializePoint(contour.LL);
            result["p10"] = SerializePoint(contour.P10);
            result["radius"] =
                SerializeNullable(contour.Radius);
            result["ur"] = SerializePoint(contour.UR);
            return result;
        }

        private static Dictionary<string, object> SerializeText(
            ScanText text)
        {
            if (text == null)
            {
                return null;
            }
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            result["actual_height"] =
                SerializeNullable(text.ActualHeight);
            result["actual_width"] =
                SerializeNullable(text.ActualWidth);
            result["align_point"] =
                SerializePoint(text.AlignPoint);
            result["attachment"] =
                SerializeNullableInt(text.Attachment);
            result["color"] =
                SerializeNullableInt(text.Color);
            result["dir_vec"] =
                SerializePoint(text.DirVec);
            result["effective_color"] =
                SerializeNullableInt(
                    text.EffectiveColor);
            result["etype"] = text.EType;
            result["handle"] = text.Handle;
            result["height"] =
                SerializeNullable(text.Height);
            result["insert"] =
                SerializePoint(text.Insert);
            result["label"] = text.Label;
            result["layer"] = text.Layer;
            result["ll"] = SerializePoint(text.LL);
            result["raw"] = text.Raw;
            result["raw_insert"] =
                SerializePoint(text.RawInsert);
            result["raw_ll"] =
                SerializePoint(text.RawLL);
            result["raw_ur"] =
                SerializePoint(text.RawUR);
            result["rotation"] =
                SerializeNullable(text.Rotation);
            result["ur"] = SerializePoint(text.UR);
            result["width"] =
                SerializeNullable(text.Width);
            return result;
        }

        private static List<object> SerializeContours(
            IList<ScanContour> contours)
        {
            List<object> result = new List<object>();
            if (contours != null)
            {
                for (int index = 0;
                    index < contours.Count;
                    index++)
                {
                    result.Add(
                        SerializeContour(contours[index]));
                }
            }
            return result;
        }

        private static List<object> SerializeOrderKey(
            object value)
        {
            List<object> result = new List<object>();
            LabelOrderKey labelKey =
                value as LabelOrderKey;
            if (labelKey != null)
            {
                List<object> tokens = new List<object>();
                for (int index = 0;
                    index < labelKey.Code.Tokens.Count;
                    index++)
                {
                    NaturalToken token =
                        labelKey.Code.Tokens[index];
                    List<object> pair = new List<object>();
                    pair.Add(token.Kind);
                    if (token.Kind == 0)
                    {
                        pair.Add(token.Number);
                    }
                    else
                    {
                        pair.Add(token.Text);
                    }
                    tokens.Add(pair);
                }
                result.Add(tokens);
                result.Add(labelKey.Code.Text);
                result.Add(labelKey.NegCenterY);
                result.Add(labelKey.CenterX);
                result.Add(labelKey.Handle);
                return result;
            }
            UnlabeledOrderKey unlabeledKey =
                value as UnlabeledOrderKey;
            if (unlabeledKey != null)
            {
                result.Add(1);
                result.Add(unlabeledKey.Left);
                result.Add(unlabeledKey.NegTop);
                result.Add(unlabeledKey.Handle);
                return result;
            }
            return null;
        }

        private static Dictionary<string, object> SerializeGroup(
            AlignGroup group)
        {
            if (group == null)
            {
                return null;
            }
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            result["anchor"] =
                SerializeContour(group.Anchor);
            result["bbox"] =
                SerializeBBox(group.BBox);
            result["label"] = group.Label;
            result["mapping_distance"] =
                group.MappingDistance.HasValue
                ? group.MappingDistance.Value
                : 0.0;
            result["members"] =
                SerializeContours(group.Members);
            result["order_key"] =
                SerializeOrderKey(group.OrderKey);
            result["text"] =
                SerializeText(group.Text);
            return result;
        }

        private static Dictionary<string, object> SerializeLayoutItem(
            AlignLayoutItem item)
        {
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            result["order"] = item.Order;
            result["group"] =
                SerializeGroup(item.Group);
            result["has_label"] = item.HasLabel;
            result["auto_label"] = item.AutoLabel;
            result["auto_label_color"] =
                SerializeNullableInt(
                    item.AutoLabelColor);
            result["auto_label_layer"] =
                item.AutoLabelLayer ?? "";
            result["orig_label_target"] =
                SerializePoint(item.OrigLabelTarget);
            result["label"] = item.Label ?? "";
            result["members"] =
                SerializeContours(item.Members);
            result["component_index"] =
                item.ComponentIndex;
            result["component_count"] =
                item.ComponentCount;
            result["quantity_index"] =
                item.QuantityIndex;
            result["quantity_count"] =
                item.QuantityCount;
            result["rotation_point"] =
                SerializePoint(item.RotationPoint);
            result["rotation_angle"] =
                SerializeNullable(item.RotationAngle);
            result["rotation_angle_deg"] =
                SerializeNullable(
                    item.RotationAngleDeg);
            result["arc_bend_before"] =
                SerializeNullable(item.ArcBendBefore);
            result["shape_dx"] =
                SerializeNullable(item.ShapeDx);
            result["shape_dy"] =
                SerializeNullable(item.ShapeDy);
            result["shape_target"] =
                SerializeBBox(item.ShapeTarget);
            result["label_target"] =
                SerializePoint(item.LabelTarget);
            result["label_copy"] = item.LabelCopy;
            result["label_box_height"] =
                SerializeNullable(item.LabelBoxHeight);
            result["label_width"] =
                SerializeNullable(item.LabelWidth);
            result["label_text_height"] =
                SerializeNullable(
                    item.LabelTextHeight);
            result["shape_center_x"] =
                SerializeNullable(item.ShapeCenterX);
            return result;
        }

        private static Dictionary<string, object> SerializeLayout(
            AlignLayout layout)
        {
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            List<object> items = new List<object>();
            if (layout != null && layout.Items != null)
            {
                for (int index = 0;
                    index < layout.Items.Count;
                    index++)
                {
                    items.Add(
                        SerializeLayoutItem(
                            layout.Items[index]));
                }
            }
            result["items"] = items;
            result["dest_x"] = layout.DestX;
            result["dest_y"] = layout.DestY;
            result["drawing_box"] =
                SerializeBBox(layout.DrawingBox);
            result["final_right"] = layout.FinalRight;
            result["max_width"] = layout.MaxWidth;
            result["max_height"] = layout.MaxHeight;
            result["piece_count"] = layout.PieceCount;
            result["label_copy_count"] =
                layout.LabelCopyCount;
            result["auto_label_count"] =
                layout.AutoLabelCount;
            result["quantity_expanded_count"] =
                layout.QuantityExpandedCount;
            result["label_line_y"] =
                layout.LabelLineY;
            result["arc_piece_count"] =
                layout.ArcPieceCount;
            result["arc_flipped_count"] =
                layout.ArcFlippedCount;
            result["label_text_height"] =
                layout.LabelTextHeight;
            if (layout.PieceCount != 0)
            {
                result["start_x"] = layout.StartX;
                result["label_gap"] = layout.LabelGap;
                result["row_gap"] = layout.RowGap;
                result["label_col_gap"] =
                    layout.LabelColGap;
            }
            return result;
        }

        private static List<object> SerializeShapeReasons(
            IList<AlignShapeReason> items)
        {
            List<object> result = new List<object>();
            if (items != null)
            {
                for (int index = 0;
                    index < items.Count;
                    index++)
                {
                    AlignShapeReason item = items[index];
                    Dictionary<string, object> row =
                        new Dictionary<string, object>();
                    row["shape"] = item == null
                        ? null
                        : SerializeContour(item.Shape);
                    row["reason"] = item == null
                        ? null
                        : item.Reason;
                    result.Add(row);
                }
            }
            return result;
        }

        private static List<object> SerializeTextReasons(
            IList<AlignTextReason> items)
        {
            List<object> result = new List<object>();
            if (items != null)
            {
                for (int index = 0;
                    index < items.Count;
                    index++)
                {
                    AlignTextReason item = items[index];
                    Dictionary<string, object> row =
                        new Dictionary<string, object>();
                    row["text"] = item == null
                        ? null
                        : SerializeText(item.Text);
                    row["reason"] = item == null
                        ? null
                        : item.Reason;
                    result.Add(row);
                }
            }
            return result;
        }

        private static List<object> SerializeStrings(
            IList<string> values)
        {
            List<object> result = new List<object>();
            if (values != null)
            {
                for (int index = 0;
                    index < values.Count;
                    index++)
                {
                    result.Add(values[index]);
                }
            }
            return result;
        }

        private static List<object> SerializeInts(
            IList<int> values)
        {
            List<object> result = new List<object>();
            if (values != null)
            {
                for (int index = 0;
                    index < values.Count;
                    index++)
                {
                    result.Add(values[index]);
                }
            }
            return result;
        }

        private static List<object> SerializeFaultDetails(
            IList<KeyValueMap> items)
        {
            List<object> result = new List<object>();
            if (items != null)
            {
                for (int index = 0;
                    index < items.Count;
                    index++)
                {
                    Dictionary<string, object> row =
                        new Dictionary<string, object>();
                    KeyValueMap source = items[index];
                    if (source != null)
                    {
                        foreach (KeyValuePair<string, object> pair
                            in source)
                        {
                            row[pair.Key] = pair.Value;
                        }
                    }
                    result.Add(row);
                }
            }
            return result;
        }

        private static List<object> SerializeGroups(
            IList<AlignGroup> groups)
        {
            List<object> result = new List<object>();
            if (groups != null)
            {
                for (int index = 0;
                    index < groups.Count;
                    index++)
                {
                    result.Add(SerializeGroup(groups[index]));
                }
            }
            return result;
        }

        private static Dictionary<string, object> SerializePlan(
            AlignPlan plan)
        {
            Dictionary<string, object> result =
                new Dictionary<string, object>();
            result["align_auto_label_color"] =
                plan.AlignAutoLabelColor;
            result["align_auto_label_prefix"] =
                plan.AlignAutoLabelPrefix;
            result["align_layer"] = plan.AlignLayer;
            result["align_unlabeled_mode"] =
                plan.AlignUnlabeledMode;
            result["auto_labeled_count"] =
                plan.AutoLabeledCount;
            result["baseline_colors"] =
                SerializeInts(plan.BaselineColors);
            result["baseline_handles"] =
                SerializeStrings(plan.BaselineHandles);
            result["fault_details"] =
                SerializeFaultDetails(plan.FaultDetails);
            result["frames"] =
                SerializeContours(plan.Frames);
            result["groups"] =
                SerializeGroups(plan.Groups);
            result["ignored_shapes"] =
                SerializeShapeReasons(plan.IgnoredShapes);
            Dictionary<string, object> labelFilter =
                new Dictionary<string, object>();
            if (plan.LabelFilter != null)
            {
                foreach (KeyValuePair<string, object> pair
                    in plan.LabelFilter)
                {
                    labelFilter[pair.Key] = pair.Value;
                }
            }
            result["label_filter"] = labelFilter;
            result["labels_total"] = plan.LabelsTotal;
            result["layout"] = SerializeLayout(plan.Layout);
            result["matched_total"] = plan.MatchedTotal;
            result["pieces_total"] = plan.PiecesTotal;
            result["problems"] =
                SerializeStrings(plan.Problems);
            result["selected_handles"] =
                SerializeStrings(plan.SelectedHandles);
            result["selected_total"] =
                plan.SelectedTotal;
            result["selection_mode"] =
                plan.SelectionMode;
            result["selection_rejected"] =
                SerializeStrings(plan.SelectionRejected);
            result["skipped_shapes"] =
                SerializeShapeReasons(plan.SkippedShapes);
            result["skipped_texts"] =
                SerializeTextReasons(plan.SkippedTexts);
            result["unassigned_shapes"] =
                SerializeContours(plan.UnassignedShapes);
            result["unlabeled_group_count"] =
                plan.UnlabeledGroupCount;
            result["vertices_total"] =
                plan.VerticesTotal;
            return result;
        }

        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine(
                    "usage: GoldenRunner.exe <dq_input.json> <dq_output_cs.json>");
                return 2;
            }
            try
            {
                byte[] inputBytes =
                    File.ReadAllBytes(args[0]);
                Dictionary<string, object> input =
                    AsDictionary(MiniJson.Parse(inputBytes));
                ScanData scan = ParseScan(
                    new ScanData(),
                    GetValue(input, "scan"));
                AlignOptions options = ParseOptions(
                    GetValue(input, "options"));
                AlignPlan plan =
                    AlignPlanRunner.PlanFromScan(
                        scan, options);

                Dictionary<string, object> output =
                    new Dictionary<string, object>();
                output["schema"] =
                    "v2_golden_dq_output_v1";
                output["dwg"] = GetString(input, "dwg");
                output["mode"] = GetString(input, "mode");
                output["align_layer"] = plan.AlignLayer;
                output["plan"] = SerializePlan(plan);

                string json = MiniJson.Serialize(
                    output,
                    false,
                    false,
                    -1);
                File.WriteAllText(
                    args[1],
                    json,
                    new UTF8Encoding(false));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(
                    ex.GetType().FullName + ": " +
                    ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 1;
            }
        }
    }
}
