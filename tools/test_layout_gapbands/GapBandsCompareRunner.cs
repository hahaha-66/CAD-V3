using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Storage;

namespace PureCS.Tools.GapBandsCompare
{
    public static class GapBandsCompareRunner
    {
        private static readonly UTF8Encoding Utf8NoBom =
            new UTF8Encoding(false);

        public static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine(
                    "Usage: GapBandsCompareRunner.exe <cases.json> <results.json>");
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

            results["thresholdCases"] =
                RunThresholdCases(AsList(root, "thresholdCases"));
            results["outlineSingleCases"] =
                RunOutlineSingleCases(AsList(root, "outlineSingleCases"));
            results["outlineMultiCases"] =
                RunOutlineMultiCases(AsList(root, "outlineMultiCases"));
            results["minGapCases"] =
                RunMinGapCases(AsList(root, "minGapCases"));
            results["overlapCases"] =
                RunOverlapCases(AsList(root, "overlapCases"));
            results["datasetCases"] =
                RunDatasetCases(AsList(root, "datasetCases"));

            string text = MiniJson.Serialize(results, false, false, -1);
            File.WriteAllText(outputPath, text, Utf8NoBom);
        }

        private static List<object> RunThresholdCases(List<object> cases)
        {
            List<object> results = new List<object>(cases.Count);
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c =
                    AsDict(cases[i], "thresholdCases[" + i + "]");
                double? pieceGap = null;
                if (c.ContainsKey("piece_gap") && c["piece_gap"] != null)
                {
                    pieceGap = ToDouble(c["piece_gap"], "piece_gap");
                }
                string mode = GetString(c, "mode");
                GapCheckThresholds th =
                    GapBandsAndVerify.gap_check_thresholds(pieceGap, mode);
                Dictionary<string, object> row =
                    new Dictionary<string, object>();
                row["zero_gap_mode"] = th.ZeroGapMode;
                row["threshold"] = th.Threshold;
                row["overlap_tol"] = th.OverlapTol;
                results.Add(row);
            }
            return results;
        }

        private static List<object> RunOutlineSingleCases(List<object> cases)
        {
            List<object> results = new List<object>(cases.Count);
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c =
                    AsDict(cases[i], "outlineSingleCases[" + i + "]");
                List<Point2D> pts = ReadPointList(AsList(c, "points"));
                double step = ToDouble(c["step"], "step");
                Dictionary<int, double[]> bands =
                    GapBandsAndVerify._global_outline_bands(pts, step);
                Dictionary<string, object> outDict =
                    new Dictionary<string, object>();
                List<int> keys = new List<int>(bands.Keys);
                keys.Sort();
                for (int ki = 0; ki < keys.Count; ki++)
                {
                    int k = keys[ki];
                    double[] pair = bands[k];
                    List<object> arr = new List<object>(2);
                    arr.Add(pair[0]);
                    arr.Add(pair[1]);
                    outDict[k.ToString(CultureInfo.InvariantCulture)] = arr;
                }
                results.Add(outDict);
            }
            return results;
        }

        private static List<object> RunOutlineMultiCases(List<object> cases)
        {
            List<object> results = new List<object>(cases.Count);
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c =
                    AsDict(cases[i], "outlineMultiCases[" + i + "]");
                List<List<Point2D>> loops = ReadLoopSets(AsList(c, "loops"));
                double step = ToDouble(c["step"], "step");
                BandMap bands =
                    GapBandsAndVerify._global_outline_bands_multi(loops, step);
                results.Add(SerializeBandMap(bands));
            }
            return results;
        }

        private static List<object> RunMinGapCases(List<object> cases)
        {
            List<object> results = new List<object>(cases.Count);
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c =
                    AsDict(cases[i], "minGapCases[" + i + "]");
                double step = ToDouble(c["step"], "step");
                double searchGap = ToDouble(c["search_gap"], "search_gap");
                double? stopBelow = null;
                if (c.ContainsKey("stop_below") && c["stop_below"] != null)
                {
                    stopBelow = ToDouble(c["stop_below"], "stop_below");
                }
                bool fastMode = GetBool(c, "fast_mode");
                string kind = GetString(c, "kind");
                IBandMap first;
                IBandMap second;
                if (kind == "profile")
                {
                    first = BuildProfileBandMap(
                        AsDict(c["first"], "first"));
                    second = BuildProfileBandMap(
                        AsDict(c["second"], "second"));
                }
                else
                {
                    first = GapBandsAndVerify._global_outline_bands_multi(
                        ReadLoopSets(AsList(c, "first_loops")), step);
                    second = GapBandsAndVerify._global_outline_bands_multi(
                        ReadLoopSets(AsList(c, "second_loops")), step);
                }
                bool oldFast = GapBandsAndVerify._GLOBAL_GAP_FAST_MODE;
                GapBandsAndVerify._GLOBAL_GAP_FAST_MODE = fastMode;
                double? gap;
                try
                {
                    gap = GapBandsAndVerify._global_bands_min_gap(
                        first, second, step, searchGap, stopBelow);
                }
                finally
                {
                    GapBandsAndVerify._GLOBAL_GAP_FAST_MODE = oldFast;
                }
                results.Add(gap.HasValue ? (object)gap.Value : null);
            }
            return results;
        }

        private static List<object> RunOverlapCases(List<object> cases)
        {
            List<object> results = new List<object>(cases.Count);
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c =
                    AsDict(cases[i], "overlapCases[" + i + "]");
                double step = ToDouble(c["step"], "step");
                double tol = ToDouble(c["tol"], "tol");
                BandMap first = GapBandsAndVerify._global_outline_bands_multi(
                    ReadLoopSets(AsList(c, "first_loops")), step);
                BandMap second = GapBandsAndVerify._global_outline_bands_multi(
                    ReadLoopSets(AsList(c, "second_loops")), step);
                bool overlap = GapBandsAndVerify._bands_interior_overlap(
                    first, second, tol);
                results.Add(overlap);
            }
            return results;
        }

        private static List<object> RunDatasetCases(List<object> cases)
        {
            List<object> results = new List<object>(cases.Count);
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[i], "datasetCases[" + i + "]");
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
            LayoutOptions opts = OptionsAndPieces.normalize_options(rawOpts);
            List<AlignGroup> groups = ReadGroups(AsList(item, "groups"));
            List<ScanContour> contours = ReadContours(AsList(item, "contours"));
            List<string> selectedList =
                ReadStringList(AsList(item, "selected_handles"));
            Dictionary<string, List<Point2D>> vertices =
                ReadVertices(AsDict(item["vertices"], "vertices"));
            BBox drawingBox = ReadBox(AsList(item, "drawing_box"));

            LayoutCollected col = OptionsAndPieces.collect_selected_pieces(
                groups,
                selectedList,
                vertices,
                opts.InnerW,
                opts.InnerH,
                OptionsAndPieces.DEFAULT_LABEL_HEIGHT,
                opts.LayoutPianFeatures);
            if (col.MissingHandles.Count > 0)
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
                }
            }

            List<LayoutPiece> healPieces = ClonePieces(col.Pieces);
            PreverifyHealResult healRes =
                GapBandsAndVerify._pack_with_preverify_heal(
                    healPieces, drawingBox, opts, vertices, null, true);

            List<object> preverifyRuns = new List<object>();
            List<object> pvGaps = AsList(item, "preverify_gaps");
            List<LayoutPiece> basePieces = ClonePieces(col.Pieces);
            PackBoardsResult packed = PackingStrategy._pack_boards(
                basePieces, drawingBox, opts, vertices, null, true);

            for (int gi = 0; gi < pvGaps.Count; gi++)
            {
                double testGap = ToDouble(pvGaps[gi], "pv_gap");
                List<GapViolation> fastViol =
                    GapBandsAndVerify._global_band_preverify(
                        packed.Boards, testGap, vertices,
                        OptionsAndPieces.PROFILE_STEP);
                List<BoardState> fallbackBoards =
                    CloneBoardsStripProfileKey(packed.Boards);
                List<GapViolation> fallbackViol =
                    GapBandsAndVerify._global_band_preverify(
                        fallbackBoards, testGap, vertices,
                        OptionsAndPieces.PROFILE_STEP);
                Dictionary<string, object> pvRow =
                    new Dictionary<string, object>();
                pvRow["gap"] = testGap;
                pvRow["fast"] = SerializeViolations(fastViol);
                pvRow["fallback"] = SerializeViolations(fallbackViol);
                preverifyRuns.Add(pvRow);
            }

            Dictionary<string, object> output =
                new Dictionary<string, object>();
            output["name"] = name;
            output["preverify_runs"] = preverifyRuns;
            output["heal_board_count"] = healRes.Boards.Count;
            output["heal_item_count"] = healRes.Items.Count;
            output["heal_clean"] = healRes.PreverifyClean;
            output["heal_notes"] = StringListToObj(healRes.HealedNotes);
            output["heal_items"] = SerializeHealItems(healRes.Boards);
            return output;
        }

        private static List<LayoutPiece> ClonePieces(List<LayoutPiece> source)
        {
            List<LayoutPiece> list = new List<LayoutPiece>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                list.Add(LayoutPart2.ShallowCopyPiece(source[i]));
            }
            return list;
        }

        private static List<BoardState> CloneBoardsStripProfileKey(
            List<BoardState> source)
        {
            List<BoardState> boards = new List<BoardState>(source.Count);
            for (int bi = 0; bi < source.Count; bi++)
            {
                BoardState b = source[bi];
                BoardState nb = new BoardState();
                nb.Index = b.Index;
                nb.InnerBox = b.InnerBox;
                nb.Box = b.Box;
                if (b.Items != null)
                {
                    for (int ii = 0; ii < b.Items.Count; ii++)
                    {
                        BoardItem it = b.Items[ii];
                        BoardItemPart2 copy = new BoardItemPart2();
                        LayoutPart2.CopyPieceFields(it, copy);
                        copy.ProfileKey = null;
                        copy.ProfileKeyIsBBox = false;
                        nb.Items.Add(copy);
                    }
                }
                boards.Add(nb);
            }
            return boards;
        }

        private static ProfileBandMap BuildProfileBandMap(
            Dictionary<string, object> data)
        {
            int baseBand = ToInt(data["base"], "base");
            double x0 = ToDouble(data["x0"], "x0");
            List<object> rawSpans = AsList(data, "spans");
            PieceProfile profile = new PieceProfile();
            profile.Spans = new List<List<Span2D>>(rawSpans.Count);
            profile.Bands = new List<BandLeft>();
            for (int i = 0; i < rawSpans.Count; i++)
            {
                object rowObj = rawSpans[i];
                if (rowObj == null)
                {
                    profile.Spans.Add(new List<Span2D>());
                    continue;
                }
                List<object> segs = rowObj as List<object>;
                if (segs == null || segs.Count == 0)
                {
                    profile.Spans.Add(new List<Span2D>());
                    continue;
                }
                List<Span2D> row = new List<Span2D>(segs.Count);
                for (int si = 0; si < segs.Count; si++)
                {
                    List<object> pair = AsList(segs[si], "span");
                    row.Add(new Span2D(
                        ToDouble(pair[0], "s0"),
                        ToDouble(pair[1], "s1")));
                }
                profile.Spans.Add(row);
                profile.Bands.Add(new BandLeft(i, row[0].Start));
            }
            return new ProfileBandMap(profile, baseBand, x0);
        }

        private static Dictionary<string, object> SerializeBandMap(
            BandMap bands)
        {
            Dictionary<string, object> outDict =
                new Dictionary<string, object>();
            List<int> keys = new List<int>(bands.Keys);
            keys.Sort();
            for (int ki = 0; ki < keys.Count; ki++)
            {
                int k = keys[ki];
                List<Span2D> row = bands[k];
                List<object> segs = new List<object>(row.Count);
                for (int si = 0; si < row.Count; si++)
                {
                    List<object> pair = new List<object>(2);
                    pair.Add(row[si].Start);
                    pair.Add(row[si].End);
                    segs.Add(pair);
                }
                outDict[k.ToString(CultureInfo.InvariantCulture)] = segs;
            }
            return outDict;
        }

        private static List<object> SerializeViolations(
            List<GapViolation> viols)
        {
            List<object> list = new List<object>(viols.Count);
            for (int i = 0; i < viols.Count; i++)
            {
                GapViolation v = viols[i];
                List<object> row = new List<object>(4);
                row.Add(v.BoardIndex);
                row.Add(v.LabelA);
                row.Add(v.LabelB);
                row.Add(v.Gap);
                list.Add(row);
            }
            return list;
        }

        private static List<object> SerializeHealItems(
            List<BoardState> boards)
        {
            List<object> list = new List<object>();
            for (int bi = 0; bi < boards.Count; bi++)
            {
                BoardState b = boards[bi];
                if (b.Items == null)
                {
                    continue;
                }
                for (int ii = 0; ii < b.Items.Count; ii++)
                {
                    BoardItem it = b.Items[ii];
                    Dictionary<string, object> row =
                        new Dictionary<string, object>();
                    row["board_index"] = b.Index;
                    row["label"] = it.Label ?? "";
                    row["shape_target"] = WriteBox(it.ShapeTarget);
                    if (it.LabelTarget.HasValue)
                    {
                        List<object> pt = new List<object>(2);
                        pt.Add(it.LabelTarget.Value.X);
                        pt.Add(it.LabelTarget.Value.Y);
                        row["label_target"] = pt;
                    }
                    else
                    {
                        row["label_target"] = null;
                    }
                    if (it.LabelBox.HasValue)
                    {
                        row["label_box"] = WriteBox(it.LabelBox.Value);
                    }
                    else
                    {
                        row["label_box"] = null;
                    }
                    row["label_rotation"] = it.LabelRotation.HasValue
                        ? (object)it.LabelRotation.Value
                        : null;
                    list.Add(row);
                }
            }
            return list;
        }

        private static List<List<Point2D>> ReadLoopSets(List<object> rawLoops)
        {
            List<List<Point2D>> loops =
                new List<List<Point2D>>(rawLoops.Count);
            for (int i = 0; i < rawLoops.Count; i++)
            {
                loops.Add(ReadPointList(AsList(rawLoops[i], "loop")));
            }
            return loops;
        }

        private static List<Point2D> ReadPointList(List<object> rawPts)
        {
            List<Point2D> pts = new List<Point2D>(rawPts.Count);
            for (int i = 0; i < rawPts.Count; i++)
            {
                List<object> xy = AsList(rawPts[i], "pt");
                pts.Add(new Point2D(
                    ToDouble(xy[0], "x"),
                    ToDouble(xy[1], "y")));
            }
            return pts;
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
                List<object> rawPts = pair.Value as List<object>;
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

        private static BBox ReadBox(List<object> raw)
        {
            return new BBox(
                ToDouble(raw[0], "b0"),
                ToDouble(raw[1], "b1"),
                ToDouble(raw[2], "b2"),
                ToDouble(raw[3], "b3"));
        }

        private static Point2D ReadPoint(List<object> raw)
        {
            return new Point2D(
                ToDouble(raw[0], "px"),
                ToDouble(raw[1], "py"));
        }

        private static List<string> ReadStringList(List<object> raw)
        {
            List<string> list = new List<string>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                list.Add(raw[i] == null ? "" : raw[i].ToString());
            }
            return list;
        }

        private static List<object> StringListToObj(IList<string> src)
        {
            List<object> list = new List<object>(src.Count);
            for (int i = 0; i < src.Count; i++)
            {
                list.Add(src[i]);
            }
            return list;
        }

        private static Dictionary<string, object> AsDict(
            object obj,
            string label)
        {
            Dictionary<string, object> dict =
                obj as Dictionary<string, object>;
            if (dict == null)
            {
                throw new InvalidOperationException(
                    "Expected dictionary for " + label);
            }
            return dict;
        }

        private static List<object> AsList(
            Dictionary<string, object> dict,
            string key)
        {
            object obj;
            if (!dict.TryGetValue(key, out obj) || obj == null)
            {
                throw new InvalidOperationException("Missing list key: " + key);
            }
            return AsList(obj, key);
        }

        private static List<object> AsList(object obj, string label)
        {
            List<object> list = obj as List<object>;
            if (list == null)
            {
                throw new InvalidOperationException(
                    "Expected list for " + label);
            }
            return list;
        }

        private static string GetString(
            Dictionary<string, object> dict,
            string key)
        {
            object obj;
            if (!dict.TryGetValue(key, out obj) || obj == null)
            {
                return "";
            }
            return obj.ToString();
        }

        private static bool GetBool(
            Dictionary<string, object> dict,
            string key)
        {
            object obj;
            if (!dict.TryGetValue(key, out obj) || obj == null)
            {
                return false;
            }
            return Convert.ToBoolean(obj, CultureInfo.InvariantCulture);
        }

        private static int ToInt(object obj, string label)
        {
            if (obj == null)
            {
                throw new InvalidOperationException("Null int for " + label);
            }
            return Convert.ToInt32(obj, CultureInfo.InvariantCulture);
        }

        private static double ToDouble(object obj, string label)
        {
            if (obj == null)
            {
                throw new InvalidOperationException(
                    "Null double for " + label);
            }
            return Convert.ToDouble(obj, CultureInfo.InvariantCulture);
        }
    }
}
