using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Storage;

namespace PureCS.Tools.LayoutPart2Compare
{
    public static class LayoutPart2CompareRunner
    {
        private static readonly UTF8Encoding Utf8NoBom =
            new UTF8Encoding(false);

        public static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine(
                    "Usage: LayoutPart2CompareRunner.exe <cases.json> <results.json>");
                return 2;
            }
            try
            {
                Run(args[0], args[1]);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static void Run(string inputPath, string outputPath)
        {
            byte[] bytes = File.ReadAllBytes(inputPath);
            Dictionary<string, object> root =
                AsDict(MiniJson.Parse(bytes), "root");
            Dictionary<string, object> results =
                new Dictionary<string, object>();

            results["normalizeCases"] =
                RunNormalizeCases(AsList(root, "normalizeCases"));
            results["layoutParamsCases"] =
                RunLayoutParamsCases(AsList(root, "layoutParamsCases"));
            results["datasetCases"] =
                RunDatasetCases(AsList(root, "datasetCases"));

            string text = MiniJson.Serialize(results, false, false, -1);
            File.WriteAllText(outputPath, text, Utf8NoBom);
        }

        private static List<object> RunNormalizeCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "normalizeCases[" + index + "]");
                Dictionary<string, object> opts = null;
                if (item.ContainsKey("options") && item["options"] != null)
                {
                    opts = AsDict(item["options"], "options");
                }
                LayoutOptions normalized =
                    OptionsAndPieces.normalize_options(opts);
                results.Add(WriteOptions(normalized));
            }
            return results;
        }

        private static List<object> RunLayoutParamsCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "layoutParamsCases[" + index + "]");
                Dictionary<string, object> layout = null;
                if (item.ContainsKey("layout") && item["layout"] != null)
                {
                    layout = AsDict(item["layout"], "layout");
                }
                LayoutOptions lp = OptionsAndPieces.layout_params(layout);
                results.Add(WriteOptions(lp));
            }
            return results;
        }

        private static List<object> RunDatasetCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "datasetCases[" + index + "]");
                results.Add(RunOneDataset(item));
            }
            return results;
        }

        private static Dictionary<string, object> RunOneDataset(
            Dictionary<string, object> item)
        {
            string name = GetString(item, "name");
            Dictionary<string, object> rawOpts = null;
            if (item.ContainsKey("options") && item["options"] != null)
            {
                rawOpts = AsDict(item["options"], "options");
            }
            LayoutOptions opts =
                OptionsAndPieces.normalize_options(rawOpts);
            List<AlignGroup> groups =
                ReadGroups(AsList(item, "groups"));
            List<ScanContour> contours =
                ReadContours(AsList(item, "contours"));
            List<string> selectedList =
                ReadStringList(AsList(item, "selected_handles"));
            Dictionary<string, List<Point2D>> vertices =
                ReadVertices(AsDict(item["vertices"], "vertices"));
            BBox drawingBox =
                ReadBox(AsList(item, "drawing_box"));
            bool skipLabels = GetBool(item, "skip_labels");
            bool runSynth = GetBool(item, "run_synth");

            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups,
                selectedList,
                vertices,
                opts.InnerW,
                opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT,
                opts.LayoutPianFeatures);

            int synthCount = 0;
            if (runSynth && col.MissingHandles.Count > 0)
            {
                List<string> missingCopy =
                    new List<string>(col.MissingHandles);
                List<AlignGroup> synthGroups =
                    PackingStrategy._build_synthetic_groups_for_unlabeled(
                        contours, missingCopy, vertices);
                if (synthGroups.Count > 0)
                {
                    LayoutCollected synthCol =
                        OptionsAndPieces.collect_selected_pieces(
                            synthGroups,
                            missingCopy,
                            vertices,
                            opts.InnerW,
                            opts.InnerH,
                            OptionsAndPieces.DEFAULT_LABEL_HEIGHT,
                            opts.LayoutPianFeatures);
                    col.Pieces.AddRange(synthCol.Pieces);
                    col.Rejected.AddRange(synthCol.Rejected);
                    Dictionary<string, bool> coveredAll =
                        new Dictionary<string, bool>(StringComparer.Ordinal);
                    for (int i = 0; i < col.CoveredHandles.Count; i++)
                    {
                        coveredAll[col.CoveredHandles[i]] = true;
                    }
                    for (int i = 0; i < synthCol.CoveredHandles.Count; i++)
                    {
                        coveredAll[synthCol.CoveredHandles[i]] = true;
                    }
                    List<string> covList =
                        new List<string>(coveredAll.Keys);
                    covList.Sort(StringComparer.Ordinal);
                    col.CoveredHandles = covList;

                    Dictionary<string, bool> selSet =
                        new Dictionary<string, bool>(StringComparer.Ordinal);
                    for (int i = 0; i < selectedList.Count; i++)
                    {
                        string h = (selectedList[i] ?? "")
                            .Trim().ToUpperInvariant();
                        if (h.Length > 0)
                        {
                            selSet[h] = true;
                        }
                    }
                    List<string> missList = new List<string>();
                    foreach (string h in selSet.Keys)
                    {
                        if (!coveredAll.ContainsKey(h))
                        {
                            missList.Add(h);
                        }
                    }
                    missList.Sort(StringComparer.Ordinal);
                    col.MissingHandles = missList;
                    synthCount = synthCol.Pieces.Count;
                }
            }

            List<string> skippedExceptions = new List<string>();
            for (int i = 0; i < col.MissingHandles.Count; i++)
            {
                skippedExceptions.Add(
                    "选中对象 " + col.MissingHandles[i] +
                    " 未归入任何编号切件");
            }
            List<object> rejectedOut = new List<object>();
            for (int i = 0; i < col.Rejected.Count; i++)
            {
                LayoutRejection rej = col.Rejected[i] as LayoutRejection;
                if (rej == null)
                {
                    continue;
                }
                string detail = string.IsNullOrEmpty(rej.Reason)
                    ? "无法排版"
                    : rej.Reason;
                if (rej.Details != null && rej.Details.Count > 0)
                {
                    detail += "（" +
                        string.Join("；", rej.Details.ToArray()) + "）";
                }
                string labelText = string.IsNullOrEmpty(rej.Label)
                    ? "未编号"
                    : rej.Label;
                skippedExceptions.Add(labelText + "：" + detail);
                rejectedOut.Add(WriteRejection(rej));
            }

            List<object> collectedPiecesOut = new List<object>();
            for (int i = 0; i < col.Pieces.Count; i++)
            {
                collectedPiecesOut.Add(WritePiece(col.Pieces[i]));
            }

            PackBoardsResult packResult = PackingStrategy._pack_boards(
                col.Pieces,
                drawingBox,
                opts,
                vertices,
                null,
                skipLabels);

            List<object> boardsOut = new List<object>();
            for (int i = 0; i < packResult.Boards.Count; i++)
            {
                boardsOut.Add(WriteBoard(packResult.Boards[i]));
            }
            List<object> flatItemsOut = new List<object>();
            for (int i = 0; i < packResult.Items.Count; i++)
            {
                flatItemsOut.Add(WritePlacedItem(packResult.Items[i]));
            }

            Dictionary<string, object> output =
                new Dictionary<string, object>();
            output["name"] = name;
            output["options"] = WriteOptions(opts);
            output["pieces"] = collectedPiecesOut;
            output["rejected"] = rejectedOut;
            output["covered_handles"] = StringListToObj(col.CoveredHandles);
            output["missing_handles"] = StringListToObj(col.MissingHandles);
            output["synthetic_label_count"] = synthCount;
            output["skipped_exceptions"] =
                StringListToObj(skippedExceptions);
            output["board_count"] = packResult.Boards.Count;
            output["item_count"] = packResult.Items.Count;
            output["boards"] = boardsOut;
            output["items"] = flatItemsOut;
            return output;
        }

        private static Dictionary<string, object> WriteOptions(
            LayoutOptions opts)
        {
            Dictionary<string, object> dict =
                new Dictionary<string, object>();
            dict["board_w"] = opts.BoardW;
            dict["board_h"] = opts.BoardH;
            dict["left_margin"] = opts.LeftMargin;
            dict["right_margin"] = opts.RightMargin;
            dict["top_margin"] = opts.TopMargin;
            dict["bottom_margin"] = opts.BottomMargin;
            dict["edge_margin"] = opts.EdgeMargin;
            dict["inner_w"] = opts.InnerW;
            dict["inner_h"] = opts.InnerH;
            dict["piece_gap"] = opts.PieceGap;
            dict["label_gap"] = opts.LabelGap;
            dict["label_col_gap"] = opts.LabelColGap;
            dict["label_row_gap"] = opts.LabelRowGap;
            dict["board_gap"] = opts.BoardGap;
            dict["board_offset_x"] = opts.BoardOffsetX;
            dict["pack_mode"] = opts.PackMode;
            dict["layout_layer"] = opts.LayoutLayer;
            dict["frame_layer"] = opts.FrameLayer;
            dict["align_layer"] = opts.AlignLayer;
            dict["customer"] = opts.Customer;
            dict["material"] = opts.Material;
            dict["quantity"] = opts.Quantity;
            dict["layout_pian_features"] =
                StringListToObj(opts.LayoutPianFeatures);
            return dict;
        }

        private static Dictionary<string, object> WriteRejection(
            LayoutRejection rej)
        {
            Dictionary<string, object> dict =
                new Dictionary<string, object>();
            dict["label"] = rej.Label;
            dict["reason"] = rej.Reason;
            dict["handles"] = StringListToObj(rej.Handles);
            dict["oversized"] = rej.Oversized;
            dict["details"] = StringListToObj(rej.Details);
            return dict;
        }

        private static Dictionary<string, object> WritePiece(
            LayoutPiece piece)
        {
            Dictionary<string, object> dict =
                new Dictionary<string, object>();
            dict["label"] = piece.Label;
            dict["handles"] = StringListToObj(piece.SelectedHandles);
            dict["component_index"] = piece.ComponentIndex;
            dict["component_count"] = piece.ComponentCount;
            dict["component_box"] = WriteBox(piece.ComponentBox);
            dict["source_left"] = piece.SourceLeft;
            dict["source_top"] = piece.SourceTop;
            dict["rotation_angle"] = piece.RotationAngle;
            dict["rotation_angle_deg"] = piece.RotationAngleDeg;
            dict["width"] = piece.Width;
            dict["height"] = piece.Height;
            dict["label_width"] = piece.LabelWidth;
            dict["label_height"] = piece.LabelHeight;
            dict["slot_width"] = piece.SlotWidth;
            dict["slot_height"] = piece.SlotHeight;
            dict["rotated_bbox"] = WriteBox(piece.RotatedBBox);
            return dict;
        }

        private static Dictionary<string, object> WriteBoard(
            BoardState board)
        {
            Dictionary<string, object> dict =
                new Dictionary<string, object>();
            dict["index"] = board.Index;
            dict["frame_label"] = board.FrameLabel;
            dict["row"] = board.Row;
            dict["repeat_count"] = LayoutPart2.GetRepeatCount(board);
            dict["box"] = WriteBox(board.Box);
            dict["inner_box"] = WriteBox(board.InnerBox);
            dict["used_width"] = board.UsedWidth.HasValue
                ? (object)board.UsedWidth.Value
                : null;
            dict["fill"] = board.Fill.HasValue
                ? (object)board.Fill.Value
                : null;
            dict["strategy"] = board.Strategy;
            List<object> itemsOut = new List<object>();
            if (board.Items != null)
            {
                for (int i = 0; i < board.Items.Count; i++)
                {
                    itemsOut.Add(WritePlacedItem(board.Items[i]));
                }
            }
            dict["items"] = itemsOut;
            return dict;
        }

        private static Dictionary<string, object> WritePlacedItem(
            BoardItem item)
        {
            Dictionary<string, object> dict =
                new Dictionary<string, object>();
            dict["label"] = item.Label;
            dict["handles"] = StringListToObj(item.SelectedHandles);
            dict["plate"] = item.Plate.HasValue
                ? (object)item.Plate.Value
                : null;
            dict["row"] = item.Row;
            dict["order"] = item.Order.HasValue
                ? (object)item.Order.Value
                : null;
            dict["profile_base"] = item.ProfileBase.HasValue
                ? (object)item.ProfileBase.Value
                : null;
            dict["rotation_angle"] = item.RotationAngle;
            dict["rotation_angle_deg"] = item.RotationAngleDeg;
            dict["shape_dx"] = item.ShapeDx;
            dict["shape_dy"] = item.ShapeDy;
            dict["width"] = item.Width;
            dict["height"] = item.Height;
            dict["slot_box"] = WriteBox(item.SlotBox);
            dict["shape_target"] = WriteBox(item.ShapeTarget);
            return dict;
        }

        private static List<AlignGroup> ReadGroups(List<object> rawGroups)
        {
            List<AlignGroup> list = new List<AlignGroup>();
            for (int i = 0; i < rawGroups.Count; i++)
            {
                Dictionary<string, object> g =
                    AsDict(rawGroups[i], "group[" + i + "]");
                AlignGroup group = new AlignGroup();
                group.Label = GetString(g, "label");
                if (g.ContainsKey("bbox") && g["bbox"] != null)
                {
                    group.BBox = ReadBox(AsList(g, "bbox"));
                }
                if (g.ContainsKey("text") && g["text"] != null)
                {
                    group.Text = ReadText(AsDict(g["text"], "text"));
                }
                if (g.ContainsKey("members") && g["members"] != null)
                {
                    group.Members = ReadContours(AsList(g, "members"));
                }
                if (group.Members.Count > 0)
                {
                    group.Anchor = group.Members[0];
                }
                if (g.ContainsKey("unlabeled"))
                {
                    group.Unlabeled = GetBool(g, "unlabeled");
                }
                list.Add(group);
            }
            return list;
        }

        private static ScanText ReadText(Dictionary<string, object> t)
        {
            ScanText text = new ScanText();
            text.Handle = GetString(t, "handle");
            text.EType = GetString(t, "etype");
            text.Layer = GetString(t, "layer");
            text.Raw = GetString(t, "raw");
            text.Label = GetString(t, "label");
            text.Text = GetString(t, "text");
            if (t.ContainsKey("insert") && t["insert"] != null)
            {
                text.Insert = ReadPoint(AsList(t, "insert"));
            }
            if (t.ContainsKey("height") && t["height"] != null)
            {
                text.Height = ToDouble(t["height"], "height");
            }
            if (t.ContainsKey("width") && t["width"] != null)
            {
                text.Width = ToDouble(t["width"], "width");
            }
            if (t.ContainsKey("actual_width") && t["actual_width"] != null)
            {
                text.ActualWidth = ToDouble(t["actual_width"], "actual_width");
            }
            if (t.ContainsKey("actual_height") &&
                t["actual_height"] != null)
            {
                text.ActualHeight =
                    ToDouble(t["actual_height"], "actual_height");
            }
            if (t.ContainsKey("rotation") && t["rotation"] != null)
            {
                text.Rotation = ToDouble(t["rotation"], "rotation");
            }
            if (t.ContainsKey("ll") && t["ll"] != null)
            {
                text.LL = ReadPoint(AsList(t, "ll"));
            }
            if (t.ContainsKey("ur") && t["ur"] != null)
            {
                text.UR = ReadPoint(AsList(t, "ur"));
            }
            return text;
        }

        private static List<ScanContour> ReadContours(List<object> rawRows)
        {
            List<ScanContour> list = new List<ScanContour>();
            for (int i = 0; i < rawRows.Count; i++)
            {
                Dictionary<string, object> r =
                    AsDict(rawRows[i], "contour[" + i + "]");
                ScanContour c = new ScanContour();
                c.Handle = GetString(r, "handle");
                c.EType = GetString(r, "etype");
                c.Layer = GetString(r, "layer");
                c.Closed = GetBool(r, "closed");
                if (r.ContainsKey("color") && r["color"] != null)
                {
                    c.Color = ToInt(r["color"], "color");
                }
                if (r.ContainsKey("effective_color") &&
                    r["effective_color"] != null)
                {
                    c.EffectiveColor =
                        ToInt(r["effective_color"], "effective_color");
                }
                if (r.ContainsKey("area") && r["area"] != null)
                {
                    c.Area = ToDouble(r["area"], "area");
                }
                if (r.ContainsKey("length") && r["length"] != null)
                {
                    c.Length = ToDouble(r["length"], "length");
                }
                if (r.ContainsKey("radius") && r["radius"] != null)
                {
                    c.Radius = ToDouble(r["radius"], "radius");
                }
                if (r.ContainsKey("flags") && r["flags"] != null)
                {
                    c.Flags = ToInt(r["flags"], "flags");
                }
                if (r.ContainsKey("ll") && r["ll"] != null)
                {
                    c.LL = ReadPoint(AsList(r, "ll"));
                }
                if (r.ContainsKey("ur") && r["ur"] != null)
                {
                    c.UR = ReadPoint(AsList(r, "ur"));
                }
                if (r.ContainsKey("p10") && r["p10"] != null)
                {
                    c.P10 = ReadPoint(AsList(r, "p10"));
                }
                if (r.ContainsKey("bulges") && r["bulges"] != null)
                {
                    List<object> rawB = AsList(r, "bulges");
                    c.Bulges = new List<double>();
                    for (int j = 0; j < rawB.Count; j++)
                    {
                        c.Bulges.Add(ToDouble(rawB[j], "bulge"));
                    }
                }
                list.Add(c);
            }
            return list;
        }

        private static Dictionary<string, List<Point2D>> ReadVertices(
            Dictionary<string, object> raw)
        {
            Dictionary<string, List<Point2D>> result =
                new Dictionary<string, List<Point2D>>(
                    StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> pair in raw)
            {
                List<object> rawPts =
                    pair.Value as List<object>;
                List<Point2D> pts = new List<Point2D>();
                if (rawPts != null)
                {
                    for (int i = 0; i < rawPts.Count; i++)
                    {
                        List<object> xy = rawPts[i] as List<object>;
                        if (xy != null && xy.Count >= 2)
                        {
                            pts.Add(new Point2D(
                                ToDouble(xy[0], "vx"),
                                ToDouble(xy[1], "vy")));
                        }
                    }
                }
                result[pair.Key] = pts;
            }
            return result;
        }

        private static List<object> WriteBox(BBox box)
        {
            List<object> list = new List<object>(4);
            list.Add(box.X0);
            list.Add(box.Y0);
            list.Add(box.X1);
            list.Add(box.Y1);
            return list;
        }

        private static BBox ReadBox(List<object> values)
        {
            return new BBox(
                ToDouble(values[0], "box[0]"),
                ToDouble(values[1], "box[1]"),
                ToDouble(values[2], "box[2]"),
                ToDouble(values[3], "box[3]"));
        }

        private static Point2D ReadPoint(List<object> values)
        {
            return new Point2D(
                ToDouble(values[0], "pt[0]"),
                ToDouble(values[1], "pt[1]"));
        }

        private static List<string> ReadStringList(List<object> values)
        {
            List<string> list = new List<string>();
            for (int i = 0; i < values.Count; i++)
            {
                list.Add(values[i] == null ? "" : Convert.ToString(
                    values[i], CultureInfo.InvariantCulture));
            }
            return list;
        }

        private static List<object> StringListToObj(IList<string> values)
        {
            List<object> list = new List<object>();
            if (values == null)
            {
                return list;
            }
            for (int i = 0; i < values.Count; i++)
            {
                list.Add(values[i]);
            }
            return list;
        }

        private static Dictionary<string, object> AsDict(
            object value, string name)
        {
            Dictionary<string, object> dict =
                value as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ArgumentException("Expected dict for " + name);
            }
            return dict;
        }

        private static List<object> AsList(
            Dictionary<string, object> dict, string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return new List<object>();
            }
            List<object> list = dict[key] as List<object>;
            if (list == null)
            {
                throw new ArgumentException("Expected list for " + key);
            }
            return list;
        }

        private static string GetString(
            Dictionary<string, object> dict, string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return "";
            }
            return Convert.ToString(dict[key], CultureInfo.InvariantCulture);
        }

        private static bool GetBool(
            Dictionary<string, object> dict, string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return false;
            }
            if (dict[key] is bool)
            {
                return (bool)dict[key];
            }
            return Convert.ToBoolean(dict[key], CultureInfo.InvariantCulture);
        }

        private static int ToInt(object value, string name)
        {
            if (value == null)
            {
                throw new ArgumentException("Null int for " + name);
            }
            if (value is int)
            {
                return (int)value;
            }
            if (value is long)
            {
                return (int)(long)value;
            }
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        private static double ToDouble(object value, string name)
        {
            if (value == null)
            {
                throw new ArgumentException("Null double for " + name);
            }
            if (value is double)
            {
                return (double)value;
            }
            if (value is float)
            {
                return (double)(float)value;
            }
            if (value is int)
            {
                return (double)(int)value;
            }
            if (value is long)
            {
                return (double)(long)value;
            }
            return double.Parse(
                Convert.ToString(value, CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);
        }
    }
}
