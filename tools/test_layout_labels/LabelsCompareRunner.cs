using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Storage;

namespace PureCS.Tools.LayoutLabels
{
    public static class LabelsCompareRunner
    {
        private static readonly UTF8Encoding Utf8NoBom =
            new UTF8Encoding(false);

        private sealed class TestBoardState : BoardState
        {
            public int RepeatCount;
        }

        private sealed class TestBoardItem : BoardItem
        {
            public bool PianExpanded;
            public string PianSourceLabel;
            public string PianSourceKey;
        }

        public static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine(
                    "Usage: LabelsCompareRunner.exe <cases.json> <results.json>");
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
            Dictionary<string, object> root =
                AsDict(MiniJson.Parse(File.ReadAllBytes(inputPath)), "root");
            List<object> cases = AsList(root["cases"], "cases");
            List<object> results = new List<object>();
            for (int casePos = 0; casePos < cases.Count; casePos++)
            {
                Dictionary<string, object> input =
                    AsDict(cases[casePos], "cases[" + casePos + "]");
                string caseId = GetString(input, "caseId");
                Dictionary<string, object> boardDict =
                    AsDict(input["board"], caseId + ".board");
                LayoutOptions options =
                    ReadOptions(AsDict(input["options"], caseId + ".options"));

                BoardState board = ReadBoard(boardDict);
                List<BoardFooterLine> footer =
                    Labels._place_board_labels(board, options);

                BoardState standaloneBoard = ReadBoard(boardDict);
                for (int itemPos = 0;
                     itemPos < standaloneBoard.Items.Count;
                     itemPos++)
                {
                    Labels._place_item_label_inside(
                        standaloneBoard.Items[itemPos], null);
                }

                Dictionary<string, object> result =
                    new Dictionary<string, object>();
                result["caseId"] = caseId;
                result["boardItems"] = WriteItems(board.Items);
                result["footerLines"] = WriteFooterLines(footer);
                result["standaloneItems"] =
                    WriteItems(standaloneBoard.Items);
                results.Add(result);
            }
            Dictionary<string, object> output =
                new Dictionary<string, object>();
            output["results"] = results;
            string text = MiniJson.Serialize(output, false, false, -1);
            File.WriteAllText(outputPath, text, Utf8NoBom);
        }

        private static BoardState ReadBoard(
            Dictionary<string, object> input)
        {
            TestBoardState board = new TestBoardState();
            board.Box = ReadBox(AsList(input["box"], "board.box"));
            board.RepeatCount = OptInt(input, "repeatCount") ?? 0;
            if (input.ContainsKey("pianSourceKey") &&
                input["pianSourceKey"] != null)
            {
                board.PianSourceKey =
                    Convert.ToString(
                        input["pianSourceKey"],
                        CultureInfo.InvariantCulture);
            }
            List<object> items = AsList(input["items"], "board.items");
            for (int index = 0; index < items.Count; index++)
            {
                board.Items.Add(
                    ReadItem(AsDict(items[index], "board.items[" + index + "]")));
            }
            return board;
        }

        private static BoardItem ReadItem(
            Dictionary<string, object> input)
        {
            TestBoardItem item = new TestBoardItem();
            item.Label = OptString(input, "label") ?? "";
            item.PianExpanded =
                input.ContainsKey("pianExpanded") &&
                input["pianExpanded"] is bool &&
                (bool)input["pianExpanded"];
            item.PianSourceLabel = OptString(input, "pianSourceLabel") ?? "";
            item.PianSourceKey = OptString(input, "pianSourceKey") ?? "";
            item.ShapeTarget =
                ReadBox(AsList(input["shapeTarget"], "item.shapeTarget"));
            item.LabelWidth = GetDouble(input, "labelWidth");
            item.LabelHeight = GetDouble(input, "labelHeight");
            item.LabelTextHeight = OptDouble(input, "labelTextHeight");
            item.Profile =
                ReadProfile(AsDict(input["profile"], "item.profile"));
            return item;
        }

        private static PieceProfile ReadProfile(
            Dictionary<string, object> input)
        {
            PieceProfile profile = new PieceProfile();
            List<object> spans = AsList(input["spans"], "profile.spans");
            for (int rowPos = 0; rowPos < spans.Count; rowPos++)
            {
                List<Span2D> row = new List<Span2D>();
                List<object> segments =
                    AsList(spans[rowPos], "profile.spans[" + rowPos + "]");
                for (int segPos = 0;
                     segPos < segments.Count;
                     segPos++)
                {
                    List<object> pair =
                        AsList(
                            segments[segPos],
                            "profile.spans[" + rowPos + "][" + segPos + "]");
                    row.Add(new Span2D(
                        ToDouble(pair[0], "span.lo"),
                        ToDouble(pair[1], "span.hi")));
                }
                profile.Spans.Add(row);
            }
            if (input.ContainsKey("left") && input["left"] != null)
            {
                List<object> left =
                    AsList(input["left"], "profile.left");
                for (int index = 0; index < left.Count; index++)
                {
                    profile.Left.Add(
                        left[index] == null
                            ? (double?)null
                            : (double?)ToDouble(
                                left[index],
                                "profile.left[" + index + "]"));
                }
            }
            profile.Step = OptDouble(input, "step") ?? 1.5;
            profile.MaxBandThickness =
                OptDouble(input, "maxBandThickness");
            profile.LabelIndices = new List<int>();
            if (input.ContainsKey("labelIndices") &&
                input["labelIndices"] != null)
            {
                List<object> indices =
                    AsList(input["labelIndices"], "profile.labelIndices");
                for (int index = 0; index < indices.Count; index++)
                {
                    profile.LabelIndices.Add(
                        ToInt(indices[index], "profile.labelIndices"));
                }
            }
            profile.LabelPrecompBox = new List<object>();
            profile.LabelPrecompBox.Add(null);
            return profile;
        }

        private static LayoutOptions ReadOptions(
            Dictionary<string, object> input)
        {
            LayoutOptions options = new LayoutOptions();
            options.Material = OptString(input, "material") ?? "";
            options.Quantity = OptString(input, "quantity") ?? "";
            options.Customer = OptString(input, "customer") ?? "";
            options.LabelGap = OptDouble(input, "labelGap") ?? 15.0;
            options.LayoutPianFeatures = new List<string>();
            if (input.ContainsKey("layoutPianFeatures") &&
                input["layoutPianFeatures"] != null)
            {
                List<object> features =
                    AsList(
                        input["layoutPianFeatures"],
                        "options.layoutPianFeatures");
                for (int index = 0; index < features.Count; index++)
                {
                    options.LayoutPianFeatures.Add(
                        Convert.ToString(
                            features[index],
                            CultureInfo.InvariantCulture));
                }
            }
            return options;
        }

        private static BBox ReadBox(List<object> values)
        {
            if (values.Count != 4)
            {
                throw new ArgumentException("Expected 4-value box");
            }
            return new BBox(
                ToDouble(values[0], "box[0]"),
                ToDouble(values[1], "box[1]"),
                ToDouble(values[2], "box[2]"),
                ToDouble(values[3], "box[3]"));
        }

        private static List<object> WriteItems(IList<BoardItem> items)
        {
            List<object> output = new List<object>();
            for (int index = 0; index < items.Count; index++)
            {
                BoardItem item = items[index];
                Dictionary<string, object> row =
                    new Dictionary<string, object>();
                row["label"] = item.Label ?? "";
                row["label_width"] = item.LabelWidth;
                row["label_height"] = item.LabelHeight;
                row["label_text_height"] = item.LabelTextHeight.HasValue
                    ? (object)item.LabelTextHeight.Value
                    : null;
                row["label_rotation"] = item.LabelRotation.HasValue
                    ? (object)item.LabelRotation.Value
                    : null;
                if (item.LabelTarget.HasValue)
                {
                    List<object> target = new List<object>();
                    target.Add(item.LabelTarget.Value.X);
                    target.Add(item.LabelTarget.Value.Y);
                    row["label_target"] = target;
                }
                else
                {
                    row["label_target"] = null;
                }
                if (item.LabelBox.HasValue)
                {
                    List<object> box = new List<object>();
                    box.Add(item.LabelBox.Value.X0);
                    box.Add(item.LabelBox.Value.Y0);
                    box.Add(item.LabelBox.Value.X1);
                    box.Add(item.LabelBox.Value.Y1);
                    row["label_box"] = box;
                }
                else
                {
                    row["label_box"] = null;
                }
                row["label_inside_piece"] =
                    item.LabelInsidePiece.HasValue
                    ? (object)item.LabelInsidePiece.Value
                    : null;
                output.Add(row);
            }
            return output;
        }

        private static List<object> WriteFooterLines(
            IList<BoardFooterLine> lines)
        {
            List<object> output = new List<object>();
            for (int index = 0; index < lines.Count; index++)
            {
                BoardFooterLine line = lines[index];
                Dictionary<string, object> row =
                    new Dictionary<string, object>();
                row["kind"] = line.Kind ?? "";
                row["text"] = line.Text ?? "";
                row["x"] = line.X;
                row["y"] = line.Y;
                row["height"] = line.Height;
                row["max_width"] = line.MaxWidth;
                row["color"] = line.Color;
                output.Add(row);
            }
            return output;
        }

        private static Dictionary<string, object> AsDict(
            object value,
            string where)
        {
            Dictionary<string, object> dict =
                value as Dictionary<string, object>;
            if (dict == null)
            {
                throw new ArgumentException(
                    "Expected object at " + where);
            }
            return dict;
        }

        private static List<object> AsList(object value, string where)
        {
            List<object> list = value as List<object>;
            if (list == null)
            {
                throw new ArgumentException(
                    "Expected array at " + where);
            }
            return list;
        }

        private static string OptString(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            return Convert.ToString(
                dict[key], CultureInfo.InvariantCulture);
        }

        private static string GetString(
            Dictionary<string, object> dict,
            string key)
        {
            string value = OptString(dict, key);
            if (value == null)
            {
                throw new ArgumentException(
                    "Missing string key: " + key);
            }
            return value;
        }

        private static double GetDouble(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                throw new ArgumentException(
                    "Missing numeric key: " + key);
            }
            return ToDouble(dict[key], key);
        }

        private static double? OptDouble(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            return ToDouble(dict[key], key);
        }

        private static int? OptInt(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            return ToInt(dict[key], key);
        }

        private static double ToDouble(object value, string where)
        {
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
            throw new ArgumentException(
                "Expected number at " + where);
        }

        private static int ToInt(object value, string where)
        {
            if (value is int)
            {
                return (int)value;
            }
            if (value is long)
            {
                return checked((int)(long)value);
            }
            if (value is double)
            {
                double doubleValue = (double)value;
                if (doubleValue != Math.Floor(doubleValue))
                {
                    throw new ArgumentException(
                        "Expected integer at " + where);
                }
                return checked((int)doubleValue);
            }
            throw new ArgumentException(
                "Expected integer at " + where);
        }
    }
}
