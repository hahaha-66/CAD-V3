using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Storage;

namespace PureCS.Tools.LayoutCompare
{
    public static class LayoutCompareRunner
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine(
                    "Usage: LayoutCompareRunner.exe <cases.json> <results.json>");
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

            results["profileResults"] =
                RunProfileCases(AsList(root, "profileCases"));
            results["kernelResults"] =
                RunKernelCases(AsList(root, "kernelCases"));
            results["frontierResults"] =
                RunFrontierCases(AsList(root, "frontierCases"));
            results["minLegalResults"] =
                RunMinLegalCases(AsList(root, "minLegalCases"));
            results["dilationResults"] =
                RunDilationCases(AsList(root, "dilationCases"));
            results["placeResults"] =
                RunPlaceCases(AsList(root, "placeCases"));
            results["markResults"] =
                RunMarkCases(AsList(root, "markCases"));

            string text = MiniJson.Serialize(results, false, false, -1);
            File.WriteAllText(outputPath, text, Utf8NoBom);
        }

        private static List<object> RunProfileCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "profileCases[" + index + "]");
                LayoutPiece piece = ReadPiece(item, false);
                Dictionary<string, List<Point2D>> vertices =
                    ReadVertices(AsDict(item["vertices"], "vertices"));
                double step = GetDouble(item, "step");
                bool forceBBox = GetBool(item, "forceBBox");
                PieceProfile profile = ProfileAndFrontier._piece_profile(
                    piece, vertices, step, forceBBox);
                results.Add(WriteProfile(profile));
            }
            return results;
        }

        private static List<object> RunKernelCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "kernelCases[" + index + "]");
                double gap = GetDouble(item, "gap");
                double step = GetDouble(item, "step");
                List<KernelBand> kernel =
                    ProfileAndFrontier._gap_kernel(gap, step);
                results.Add(WriteKernel(kernel));
            }
            return results;
        }

        private static List<object> RunFrontierCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "frontierCases[" + index + "]");
                List<double> occupancy =
                    ReadDoubleList(AsList(item, "occupancy"));
                List<KernelBand> kernel =
                    ReadKernel(AsList(item, "kernel"));
                List<double> frontier =
                    ProfileAndFrontier._build_frontier(
                        occupancy, kernel);
                results.Add(DoubleList(frontier));
            }
            return results;
        }

        private static List<object> RunMinLegalCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "minLegalCases[" + index + "]");
                int baseBand = GetInt(item, "base");
                double minX = GetDouble(item, "minX");
                double limit = GetDouble(item, "limit");
                List<List<Span2D>> forbidden =
                    ReadSpanRows(AsList(item, "forbidden"));
                List<double> bandMaxFree = null;
                if (item.ContainsKey("bandMaxFree") &&
                    item["bandMaxFree"] != null)
                {
                    bandMaxFree =
                        ReadDoubleList(AsList(item, "bandMaxFree"));
                }
                string form = GetString(item, "form");
                double value;
                if (form == "minLegalRows")
                {
                    MinLegalRows rows =
                        ReadMinLegalRows(AsDict(item["rows"], "rows"));
                    value = ProfileAndFrontier._min_legal_x_multi(
                        baseBand,
                        rows,
                        forbidden,
                        minX,
                        limit,
                        bandMaxFree,
                        null,
                        null);
                }
                else if (form == "fastRows")
                {
                    List<BandMultiFast> rows =
                        ReadBandMultiFastList(AsList(item, "rows"));
                    value = ProfileAndFrontier._min_legal_x_multi(
                        baseBand,
                        rows,
                        forbidden,
                        minX,
                        limit,
                        bandMaxFree,
                        null,
                        null);
                }
                else
                {
                    List<BandMulti> rows =
                        ReadBandMultiList(AsList(item, "rows"));
                    value = ProfileAndFrontier._min_legal_x_multi(
                        baseBand,
                        rows,
                        forbidden,
                        minX,
                        limit,
                        bandMaxFree,
                        null,
                        null);
                }
                results.Add(value);
            }
            return results;
        }

        private static List<object> RunDilationCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "dilationCases[" + index + "]");
                PieceProfile profile =
                    ReadProfile(AsDict(item["profile"], "profile"));
                List<KernelBand> kernel =
                    ReadKernel(AsList(item, "kernel"));
                double step = GetDouble(item, "step");
                bool hasMulti = GetBool(item, "hasMulti");
                DilationResult result =
                    PlacementAndDilation._profile_dilation_cache(
                        profile, kernel, step, hasMulti);
                results.Add(WriteDilationResult(result));
            }
            return results;
        }

        private static List<object> RunPlaceCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "placeCases[" + index + "]");
                BoardState board =
                    ReadBoard(AsDict(item["board"], "board"));
                LayoutPiece piece = ReadPiece(item, true);
                LayoutOptions options =
                    ReadOptions(AsDict(item["options"], "options"));
                double minX = GetDouble(item, "minX");
                PlacementSpot spot =
                    PlacementAndDilation._place_on_board(
                        board, piece, options, minX);
                if (spot == null)
                {
                    results.Add(null);
                }
                else
                {
                    Dictionary<string, object> spotOut =
                        new Dictionary<string, object>();
                    spotOut["x"] = spot.X;
                    spotOut["base"] = spot.BaseBand;
                    results.Add(spotOut);
                }
            }
            return results;
        }

        private static List<object> RunMarkCases(List<object> cases)
        {
            List<object> results = new List<object>();
            for (int index = 0; index < cases.Count; index++)
            {
                Dictionary<string, object> item =
                    AsDict(cases[index], "markCases[" + index + "]");
                BoardState board =
                    ReadBoard(AsDict(item["board"], "board"));
                LayoutPiece piece = ReadPiece(item, true);
                double x = GetDouble(item, "x");
                int baseBand = GetInt(item, "base");
                List<BandChange> changed =
                    PlacementAndDilation._mark_board(
                        board, piece, x, baseBand);
                Dictionary<string, object> result =
                    new Dictionary<string, object>();
                result["board"] = WriteBoard(board);
                if (changed == null)
                {
                    result["changed"] = null;
                }
                else
                {
                    List<object> changes = new List<object>();
                    for (int changeIndex = 0;
                         changeIndex < changed.Count;
                         changeIndex++)
                    {
                        List<object> pair = new List<object>();
                        pair.Add(changed[changeIndex].Band);
                        pair.Add(changed[changeIndex].Right);
                        changes.Add(pair);
                    }
                    result["changed"] = changes;
                }
                results.Add(result);
            }
            return results;
        }

        private static Dictionary<string, object> WriteProfile(
            PieceProfile profile)
        {
            Dictionary<string, object> data =
                new Dictionary<string, object>();
            data["left"] = NullableDoubleList(profile.Left);
            data["right"] = NullableDoubleList(profile.Right);
            data["spans"] = WriteSpanRows(profile.Spans);
            data["hasMulti"] = profile.HasMulti;
            data["step"] = profile.Step;
            data["bands"] = WriteBandLeftList(profile.Bands);
            data["bandsFull"] = WriteBandFullList(profile.BandsFull);
            data["bandsMulti"] = WriteBandMultiList(profile.BandsMulti);
            data["probeBands"] = WriteBandLeftList(profile.ProbeBands);
            data["probeFull"] = WriteBandFullList(profile.ProbeFull);
            data["probeMulti"] = WriteBandMultiList(profile.ProbeMulti);
            data["bandsMultiFast"] = profile.BandsMultiFast == null
                ? null
                : WriteBandMultiFastList(profile.BandsMultiFast);
            data["probeMultiFast"] = profile.ProbeMultiFast == null
                ? null
                : WriteBandMultiFastList(profile.ProbeMultiFast);
            data["minLegalRowsFull"] =
                profile.MinLegalRowsFull == null
                    ? null
                    : WriteMinLegalRows(profile.MinLegalRowsFull);
            data["minLegalRowsProbe"] =
                profile.MinLegalRowsProbe == null
                    ? null
                    : WriteMinLegalRows(profile.MinLegalRowsProbe);
            data["lastBand"] = profile.LastBand;
            data["maxBandThickness"] =
                profile.MaxBandThickness.HasValue
                    ? (object)profile.MaxBandThickness.Value
                    : null;
            data["profileArea"] =
                profile.ProfileArea.HasValue
                    ? (object)profile.ProfileArea.Value
                    : null;
            data["isNonrect"] = profile.IsNonrect;
            data["stepEdges"] = IntList(profile.StepEdges);
            return data;
        }

        private static Dictionary<string, object> WriteDilationResult(
            DilationResult result)
        {
            Dictionary<string, object> data =
                new Dictionary<string, object>();
            data["kPad"] = result.KPad;
            data["localMinIdx"] = result.LocalMinIdx;
            data["isMulti"] = result.IsMulti;
            data["localLo"] = NullableDoubleList(result.LocalLo);
            data["localHi"] = NullableDoubleList(result.LocalHi);
            data["localSpans"] = WriteSpanRows(result.LocalSpans);
            data["localRightMax"] = NullableDoubleList(
                result.LocalRightMax);
            return data;
        }

        private static Dictionary<string, object> WriteBoard(
            BoardState board)
        {
            Dictionary<string, object> data =
                new Dictionary<string, object>();
            data["occupancy"] = DoubleList(board.Occupancy);
            data["forbidden"] = WriteSpanRows(board.Forbidden);
            data["kernel"] = board.Kernel == null
                ? null
                : WriteKernel(board.Kernel);
            data["frontier"] = board.Frontier == null
                ? null
                : DoubleList(board.Frontier);
            data["stepBands"] = board.StepBands == null
                ? null
                : IntList(board.StepBands);
            data["stepBandSet"] = board.StepBandSet == null
                ? null
                : IntList(SortedKeys(board.StepBandSet));
            data["innerW"] = NullableDouble(board.InnerW);
            data["step"] = NullableDouble(board.Step);
            data["pieceGap"] = NullableDouble(board.PieceGap);
            data["hasNonrect"] = board.HasNonrect;
            data["stateVersion"] = NullableInt(board.StateVersion);
            data["maxFreeSpan"] = NullableDouble(board.MaxFreeSpan);
            data["totalFreeLen"] = NullableDouble(board.TotalFreeLen);
            data["freeArea"] = NullableDouble(board.FreeArea);
            data["liveUsedWidth"] = NullableDouble(board.LiveUsedWidth);
            data["hasPockets"] = NullableBool(board.HasPockets);
            data["pocketBandCount"] =
                NullableInt(board.PocketBandCount);
            data["bandMaxFree"] = board.BandMaxFree == null
                ? null
                : DoubleList(board.BandMaxFree);
            data["bandFreeLen"] = board.BandFreeLen == null
                ? null
                : DoubleList(board.BandFreeLen);
            data["bandHasPocket"] = board.BandHasPocket == null
                ? null
                : BoolList(board.BandHasPocket);
            data["minFrontier"] = NullableDouble(board.MinFrontier);
            data["minFrontierBand"] =
                NullableInt(board.MinFrontierBand);
            return data;
        }

        private static LayoutPiece ReadPiece(
            Dictionary<string, object> item,
            bool withProfile)
        {
            Dictionary<string, object> data =
                AsDict(item["piece"], "piece");
            LayoutPiece piece = new LayoutPiece();
            piece.Width = GetDouble(data, "width");
            piece.Height = GetDouble(data, "height");
            piece.RotatedBBox = ReadBox(AsList(data, "rotatedBBox"));
            piece.RotationAngle = GetDouble(data, "rotationAngle");
            piece.RotationPoint =
                ReadPoint(AsList(data, "rotationPoint"));
            piece.Members = ReadMembers(AsList(data, "members"));
            if (withProfile)
            {
                piece.Profile = ReadProfile(AsDict(data["profile"], "profile"));
            }
            return piece;
        }

        private static List<ScanContour> ReadMembers(List<object> values)
        {
            List<ScanContour> members = new List<ScanContour>();
            for (int index = 0; index < values.Count; index++)
            {
                Dictionary<string, object> data =
                    AsDict(values[index], "member");
                ScanContour member = new ScanContour();
                if (data.ContainsKey("handle") &&
                    data["handle"] != null)
                {
                    member.Handle = Convert.ToString(
                        data["handle"], CultureInfo.InvariantCulture);
                }
                if (data.ContainsKey("etype") &&
                    data["etype"] != null)
                {
                    member.EType = Convert.ToString(
                        data["etype"], CultureInfo.InvariantCulture);
                }
                if (data.ContainsKey("ll") && data["ll"] != null)
                {
                    member.LL = ReadPoint(AsList(data, "ll"));
                }
                if (data.ContainsKey("ur") && data["ur"] != null)
                {
                    member.UR = ReadPoint(AsList(data, "ur"));
                }
                if (data.ContainsKey("p10") && data["p10"] != null)
                {
                    member.P10 = ReadPoint(AsList(data, "p10"));
                }
                member.Radius = OptDouble(data, "radius");
                member.Bulges = ReadDoubleList(AsList(data, "bulges"));
                members.Add(member);
            }
            return members;
        }

        private static Dictionary<string, List<Point2D>> ReadVertices(
            Dictionary<string, object> data)
        {
            Dictionary<string, List<Point2D>> vertices =
                new Dictionary<string, List<Point2D>>();
            foreach (KeyValuePair<string, object> pair in data)
            {
                List<object> points = AsList(
                    pair.Value, "vertices[" + pair.Key + "]");
                List<Point2D> converted = new List<Point2D>();
                for (int index = 0; index < points.Count; index++)
                {
                    converted.Add(ReadPoint(AsList(
                        points[index], "vertex")));
                }
                vertices[pair.Key] = converted;
            }
            return vertices;
        }

        private static LayoutOptions ReadOptions(
            Dictionary<string, object> data)
        {
            LayoutOptions options = new LayoutOptions();
            options.InnerW = GetDouble(data, "innerW");
            options.InnerH = GetDouble(data, "innerH");
            options.PieceGap = GetDouble(data, "pieceGap");
            options.ExtraSafetyMm = GetDouble(data, "extraSafetyMm");
            return options;
        }

        private static BoardState ReadBoard(
            Dictionary<string, object> data)
        {
            BoardState board = new BoardState();
            board.Occupancy =
                ReadDoubleList(AsList(data, "occupancy"));
            board.Forbidden =
                data.ContainsKey("forbidden") &&
                data["forbidden"] != null
                    ? ReadSpanRows(AsList(data, "forbidden"))
                    : null;
            board.Kernel =
                data.ContainsKey("kernel") && data["kernel"] != null
                    ? ReadKernel(AsList(data, "kernel"))
                    : null;
            board.Frontier =
                data.ContainsKey("frontier") &&
                data["frontier"] != null
                    ? ReadDoubleList(AsList(data, "frontier"))
                    : null;
            board.StepBands =
                data.ContainsKey("stepBands") &&
                data["stepBands"] != null
                    ? ReadIntList(AsList(data, "stepBands"))
                    : null;
            if (data.ContainsKey("stepBandSet") &&
                data["stepBandSet"] != null)
            {
                List<int> setValues =
                    ReadIntList(AsList(data, "stepBandSet"));
                Dictionary<int, bool> setMap =
                    new Dictionary<int, bool>();
                for (int index = 0; index < setValues.Count; index++)
                {
                    setMap[setValues[index]] = true;
                }
                board.StepBandSet = setMap;
            }
            else
            {
                board.StepBandSet = null;
            }
            board.InnerW = OptDouble(data, "innerW");
            board.Step = OptDouble(data, "step");
            board.PieceGap = OptDouble(data, "pieceGap");
            board.HasNonrect = GetBool(data, "hasNonrect");
            board.StateVersion = OptInt(data, "stateVersion");
            board.MaxFreeSpan = OptDouble(data, "maxFreeSpan");
            board.TotalFreeLen = OptDouble(data, "totalFreeLen");
            board.FreeArea = OptDouble(data, "freeArea");
            board.LiveUsedWidth = OptDouble(data, "liveUsedWidth");
            board.HasPockets = OptBool(data, "hasPockets");
            board.PocketBandCount =
                OptInt(data, "pocketBandCount");
            board.BandMaxFree =
                data.ContainsKey("bandMaxFree") &&
                data["bandMaxFree"] != null
                    ? ReadDoubleList(AsList(data, "bandMaxFree"))
                    : null;
            board.BandFreeLen =
                data.ContainsKey("bandFreeLen") &&
                data["bandFreeLen"] != null
                    ? ReadDoubleList(AsList(data, "bandFreeLen"))
                    : null;
            board.BandHasPocket =
                data.ContainsKey("bandHasPocket") &&
                data["bandHasPocket"] != null
                    ? ReadBoolList(AsList(data, "bandHasPocket"))
                    : null;
            board.MinFrontier = OptDouble(data, "minFrontier");
            board.MinFrontierBand =
                OptInt(data, "minFrontierBand");
            return board;
        }

        private static PieceProfile ReadProfile(
            Dictionary<string, object> data)
        {
            PieceProfile profile = new PieceProfile();
            profile.Left = ReadNullableDoubleList(AsList(data, "left"));
            profile.Right = ReadNullableDoubleList(AsList(data, "right"));
            profile.Spans = ReadSpanRows(AsList(data, "spans"));
            profile.HasMulti = GetBool(data, "hasMulti");
            profile.Step = GetDouble(data, "step");
            profile.Bands = ReadBandLeftList(AsList(data, "bands"));
            profile.BandsFull =
                ReadBandFullList(AsList(data, "bandsFull"));
            profile.BandsMulti =
                ReadBandMultiList(AsList(data, "bandsMulti"));
            profile.ProbeBands =
                ReadBandLeftList(AsList(data, "probeBands"));
            profile.ProbeFull =
                ReadBandFullList(AsList(data, "probeFull"));
            profile.ProbeMulti =
                ReadBandMultiList(AsList(data, "probeMulti"));
            profile.BandsMultiFast =
                data.ContainsKey("bandsMultiFast") &&
                data["bandsMultiFast"] != null
                    ? ReadBandMultiFastList(
                        AsList(data, "bandsMultiFast"))
                    : null;
            profile.ProbeMultiFast =
                data.ContainsKey("probeMultiFast") &&
                data["probeMultiFast"] != null
                    ? ReadBandMultiFastList(
                        AsList(data, "probeMultiFast"))
                    : null;
            profile.MinLegalRowsFull =
                data.ContainsKey("minLegalRowsFull") &&
                data["minLegalRowsFull"] != null
                    ? ReadMinLegalRows(AsDict(
                        data["minLegalRowsFull"], "minLegalRowsFull"))
                    : null;
            profile.MinLegalRowsProbe =
                data.ContainsKey("minLegalRowsProbe") &&
                data["minLegalRowsProbe"] != null
                    ? ReadMinLegalRows(AsDict(
                        data["minLegalRowsProbe"], "minLegalRowsProbe"))
                    : null;
            profile.LastBand = GetInt(data, "lastBand");
            profile.MaxBandThickness = OptDouble(data, "maxBandThickness");
            profile.ProfileArea = OptDouble(data, "profileArea");
            profile.IsNonrect = GetBool(data, "isNonrect");
            profile.StepEdges =
                ReadIntList(AsList(data, "stepEdges"));
            return profile;
        }

        private static List<KernelBand> ReadKernel(List<object> values)
        {
            List<KernelBand> kernel = new List<KernelBand>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> pair = AsList(
                    values[index], "kernel band");
                int offset = ToInt(pair[0], "kernel offset");
                double required = ToDouble(pair[1], "kernel required");
                kernel.Add(new KernelBand(offset, required));
            }
            return kernel;
        }

        private static List<object> WriteKernel(
            IList<KernelBand> kernel)
        {
            List<object> list = new List<object>();
            for (int index = 0; index < kernel.Count; index++)
            {
                List<object> pair = new List<object>();
                pair.Add(kernel[index].Offset);
                pair.Add(kernel[index].Required);
                list.Add(pair);
            }
            return list;
        }

        private static MinLegalRows ReadMinLegalRows(
            Dictionary<string, object> data)
        {
            MinLegalRows rows = new MinLegalRows();
            rows.Indices = ReadIntList(AsList(data, "indices"));
            rows.Widths = ReadDoubleList(AsList(data, "widths"));
            rows.Singles = ReadBoolList(AsList(data, "singles"));
            rows.Los = ReadDoubleList(AsList(data, "los"));
            rows.His = ReadDoubleList(AsList(data, "his"));
            rows.Rows = ReadSpanRows(AsList(data, "rows"));
            return rows;
        }

        private static Dictionary<string, object> WriteMinLegalRows(
            MinLegalRows rows)
        {
            Dictionary<string, object> data =
                new Dictionary<string, object>();
            data["indices"] = IntList(rows.Indices);
            data["widths"] = DoubleList(rows.Widths);
            data["singles"] = BoolList(rows.Singles);
            data["los"] = DoubleList(rows.Los);
            data["his"] = DoubleList(rows.His);
            data["rows"] = WriteSpanRows(rows.Rows);
            return data;
        }

        private static List<BandLeft> ReadBandLeftList(
            List<object> values)
        {
            List<BandLeft> list = new List<BandLeft>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> pair =
                    AsList(values[index], "band_left");
                list.Add(new BandLeft(
                    ToInt(pair[0], "band index"),
                    ToDouble(pair[1], "band left")));
            }
            return list;
        }

        private static List<object> WriteBandLeftList(
            IList<BandLeft> values)
        {
            List<object> list = new List<object>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> pair = new List<object>();
                pair.Add(values[index].Index);
                pair.Add(values[index].Left);
                list.Add(pair);
            }
            return list;
        }

        private static List<BandFull> ReadBandFullList(
            List<object> values)
        {
            List<BandFull> list = new List<BandFull>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> row =
                    AsList(values[index], "band_full");
                list.Add(new BandFull(
                    ToInt(row[0], "band index"),
                    ToDouble(row[1], "band left"),
                    ToDouble(row[2], "band right")));
            }
            return list;
        }

        private static List<object> WriteBandFullList(
            IList<BandFull> values)
        {
            List<object> list = new List<object>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> row = new List<object>();
                row.Add(values[index].Index);
                row.Add(values[index].Left);
                row.Add(values[index].Right);
                list.Add(row);
            }
            return list;
        }

        private static List<BandMulti> ReadBandMultiList(
            List<object> values)
        {
            List<BandMulti> list = new List<BandMulti>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> row =
                    AsList(values[index], "band_multi");
                list.Add(new BandMulti(
                    ToInt(row[0], "band index"),
                    ReadSpanRow(AsList(row[1], "band spans"))));
            }
            return list;
        }

        private static List<object> WriteBandMultiList(
            IList<BandMulti> values)
        {
            List<object> list = new List<object>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> row = new List<object>();
                row.Add(values[index].Index);
                row.Add(WriteSpanRow(values[index].Segments));
                list.Add(row);
            }
            return list;
        }

        private static List<BandMultiFast> ReadBandMultiFastList(
            List<object> values)
        {
            List<BandMultiFast> list = new List<BandMultiFast>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> row =
                    AsList(values[index], "band_multi_fast");
                list.Add(new BandMultiFast(
                    ToInt(row[0], "band index"),
                    ToDouble(row[1], "widest"),
                    ToBool(row[2], "is_single"),
                    ToDouble(row[3], "lo"),
                    ToDouble(row[4], "hi"),
                    ReadSpanRow(AsList(row[5], "band spans"))));
            }
            return list;
        }

        private static List<object> WriteBandMultiFastList(
            IList<BandMultiFast> values)
        {
            List<object> list = new List<object>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> row = new List<object>();
                row.Add(values[index].Index);
                row.Add(values[index].Widest);
                row.Add(values[index].IsSingle);
                row.Add(values[index].Lo);
                row.Add(values[index].Hi);
                row.Add(WriteSpanRow(values[index].Segments));
                list.Add(row);
            }
            return list;
        }

        private static List<List<Span2D>> ReadSpanRows(
            List<object> values)
        {
            List<List<Span2D>> rows = new List<List<Span2D>>();
            for (int index = 0; index < values.Count; index++)
            {
                rows.Add(ReadSpanRow(
                    AsList(values[index], "span row")));
            }
            return rows;
        }

        private static List<Span2D> ReadSpanRow(List<object> values)
        {
            List<Span2D> row = new List<Span2D>();
            for (int index = 0; index < values.Count; index++)
            {
                List<object> pair =
                    AsList(values[index], "span");
                row.Add(new Span2D(
                    ToDouble(pair[0], "span start"),
                    ToDouble(pair[1], "span end")));
            }
            return row;
        }

        private static List<object> WriteSpanRows(
            IList<List<Span2D>> rows)
        {
            List<object> list = new List<object>();
            if (rows == null)
            {
                return list;
            }
            for (int index = 0; index < rows.Count; index++)
            {
                list.Add(WriteSpanRow(rows[index]));
            }
            return list;
        }

        private static List<object> WriteSpanRow(
            IList<Span2D> row)
        {
            List<object> list = new List<object>();
            if (row == null)
            {
                return list;
            }
            for (int index = 0; index < row.Count; index++)
            {
                List<object> pair = new List<object>();
                pair.Add(row[index].Start);
                pair.Add(row[index].End);
                list.Add(pair);
            }
            return list;
        }

        private static BBox ReadBox(List<object> values)
        {
            if (values.Count != 4)
            {
                throw new ArgumentException("Expected four box values");
            }
            return new BBox(
                ToDouble(values[0], "box[0]"),
                ToDouble(values[1], "box[1]"),
                ToDouble(values[2], "box[2]"),
                ToDouble(values[3], "box[3]"));
        }

        private static Point2D ReadPoint(List<object> values)
        {
            if (values.Count < 2)
            {
                throw new ArgumentException("Expected point pair");
            }
            return new Point2D(
                ToDouble(values[0], "point[0]"),
                ToDouble(values[1], "point[1]"));
        }

        private static List<object> NullableDoubleList(
            IList<double?> values)
        {
            List<object> list = new List<object>();
            if (values == null)
            {
                return list;
            }
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(values[index].HasValue
                    ? (object)values[index].Value
                    : null);
            }
            return list;
        }

        private static List<double?> ReadNullableDoubleList(
            List<object> values)
        {
            List<double?> list = new List<double?>();
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(values[index] == null
                    ? (double?)null
                    : ToDouble(values[index], "nullable double"));
            }
            return list;
        }

        private static List<object> DoubleList(
            IList<double> values)
        {
            List<object> list = new List<object>();
            if (values == null)
            {
                return list;
            }
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(values[index]);
            }
            return list;
        }

        private static List<double> ReadDoubleList(
            List<object> values)
        {
            List<double> list = new List<double>();
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(ToDouble(values[index], "double"));
            }
            return list;
        }

        private static List<object> IntList(IList<int> values)
        {
            List<object> list = new List<object>();
            if (values == null)
            {
                return list;
            }
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(values[index]);
            }
            return list;
        }

        private static List<int> ReadIntList(List<object> values)
        {
            List<int> list = new List<int>();
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(ToInt(values[index], "int"));
            }
            return list;
        }

        private static List<object> BoolList(IList<bool> values)
        {
            List<object> list = new List<object>();
            if (values == null)
            {
                return list;
            }
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(values[index]);
            }
            return list;
        }

        private static List<bool> ReadBoolList(List<object> values)
        {
            List<bool> list = new List<bool>();
            for (int index = 0; index < values.Count; index++)
            {
                list.Add(ToBool(values[index], "bool"));
            }
            return list;
        }

        private static List<int> SortedKeys(
            Dictionary<int, bool> values)
        {
            List<int> keys = new List<int>(values.Keys);
            keys.Sort();
            return keys;
        }

        private static object NullableDouble(double? value)
        {
            return value.HasValue ? (object)value.Value : null;
        }

        private static object NullableInt(int? value)
        {
            return value.HasValue ? (object)value.Value : null;
        }

        private static object NullableBool(bool? value)
        {
            return value.HasValue ? (object)value.Value : null;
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
                    "Expected JSON object at " + where);
            }
            return dict;
        }

        private static List<object> AsList(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key))
            {
                throw new ArgumentException(
                    "Missing JSON key: " + key);
            }
            return AsList(dict[key], key);
        }

        private static List<object> AsList(
            object value,
            string where)
        {
            List<object> list = value as List<object>;
            if (list == null)
            {
                throw new ArgumentException(
                    "Expected JSON array at " + where);
            }
            return list;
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

        private static int GetInt(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                throw new ArgumentException(
                    "Missing integer key: " + key);
            }
            return ToInt(dict[key], key);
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

        private static bool GetBool(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                throw new ArgumentException(
                    "Missing boolean key: " + key);
            }
            return ToBool(dict[key], key);
        }

        private static bool? OptBool(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                return null;
            }
            return ToBool(dict[key], key);
        }

        private static string GetString(
            Dictionary<string, object> dict,
            string key)
        {
            if (!dict.ContainsKey(key) || dict[key] == null)
            {
                throw new ArgumentException(
                    "Missing string key: " + key);
            }
            return Convert.ToString(
                dict[key], CultureInfo.InvariantCulture);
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
                long longValue = (long)value;
                return checked((int)longValue);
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

        private static bool ToBool(object value, string where)
        {
            if (value is bool)
            {
                return (bool)value;
            }
            throw new ArgumentException(
                "Expected boolean at " + where);
        }
    }
}
