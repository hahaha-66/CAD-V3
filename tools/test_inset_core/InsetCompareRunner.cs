using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PureCS.Core.Inset;
using PureCS.Infra.Storage;

namespace PureCS.Tools.TestInsetCore
{
    internal static class InsetCompareRunner
    {
        private static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: InsetCompareRunner.exe <in.json> <out.json>");
                return 1;
            }
            string inJson = File.ReadAllText(args[0], Encoding.UTF8);
            Dictionary<string, object> root = MiniJson.Parse(inJson) as Dictionary<string, object>;
            if (root == null)
            {
                Console.Error.WriteLine("Invalid input JSON root");
                return 2;
            }

            Dictionary<string, object> output = new Dictionary<string, object>();

            output["frame_results"] = RunFrameCases(GetList(root, "frame_cases"));
            output["box_results"] = RunBoxCases(GetList(root, "box_cases"));
            output["winding_results"] = RunWindingCases(GetList(root, "winding_cases"));
            output["outline_results"] = RunOutlineCases(GetList(root, "outline_cases"));
            output["all_inside_results"] = RunAllInsideCases(GetList(root, "all_inside_cases"));
            output["iter_pt_results"] = RunIterPointCases(GetList(root, "iter_pt_cases"));
            output["scene_results"] = RunSceneCases(GetList(root, "scene_cases"));
            output["filter_results"] = RunFilterCases(GetList(root, "filter_cases"));
            output["parse_refs_results"] = RunParseRefsCases(GetList(root, "parse_refs_cases"));
            output["parse_apply_results"] = RunParseApplyCases(GetList(root, "parse_apply_cases"));
            output["parse_export_results"] = RunParseExportCases(GetList(root, "parse_export_cases"));
            output["verify_apply_results"] = RunVerifyApplyCases(GetList(root, "verify_apply_cases"));
            output["verify_export_results"] = RunVerifyExportCases(GetList(root, "verify_export_cases"));
            output["color_results"] = RunColorCases(GetList(root, "color_cases"));
            output["scope_results"] = RunScopeCases(GetList(root, "scope_cases"));
            output["curve_results"] = RunCurveCases(GetList(root, "curve_cases"));
            output["offset_dir_results"] = RunOffsetDirCases(GetList(root, "offset_dir_cases"));
            output["tail_clean_results"] = RunTailCleanCases(GetList(root, "tail_clean_cases"));

            string outJson = MiniJson.Serialize(output);
            File.WriteAllText(args[1], outJson, Encoding.UTF8);
            return 0;
        }

        private static List<object> RunFrameCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetObject o = ParseObj((Dictionary<string, object>)tc["obj"]);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["is_rect_like"] = InsetGeometry.IsRectLike(o);
                row["is_frame_entity"] = InsetGeometry.IsFrameEntity(o);
                InsetBox bb = InsetGeometry.ObjBbox(o);
                row["bbox"] = BoxToList(bb);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunBoxCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetBox a = ParseBox((List<object>)tc["a"]);
                InsetBox b = ParseBox((List<object>)tc["b"]);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["contains"] = InsetGeometry.BoxContains(a, b);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunWindingCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetObject o = ParseObj((Dictionary<string, object>)tc["obj"]);
                InsetPrecomputedContour pre = InsetGeometry.PrecomputeContour(o);
                List<object> pts = (List<object>)tc["pts"];
                double btol = tc.ContainsKey("btol") ? GetDouble(tc, "btol") : 1.0e-4;
                List<object> results = new List<object>();
                for (int p = 0; p < pts.Count; p++)
                {
                    InsetPoint pt = ParsePt((List<object>)pts[p]);
                    bool onBnd;
                    bool inside = InsetGeometry.PointWindingAndBoundary(pt, pre, btol, out onBnd);
                    Dictionary<string, object> item = new Dictionary<string, object>();
                    item["inside"] = inside;
                    item["on_bnd"] = onBnd;
                    item["point_in"] = InsetGeometry.PointIn(pt, o);
                    results.Add(item);
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["kind"] = pre.Kind;
                row["edge_count"] = pre.Edges.Count;
                row["results"] = results;
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunOutlineCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetObject o = ParseObj((Dictionary<string, object>)tc["obj"]);
                int n = tc.ContainsKey("n") ? GetInt(tc, "n") : 16;
                List<InsetPoint> pts = InsetGeometry.OutlinePts(o, n);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["pts"] = PointsToList(pts);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunAllInsideCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetObject inner = ParseObj((Dictionary<string, object>)tc["inner"]);
                InsetObject outer = ParseObj((Dictionary<string, object>)tc["outer"]);
                InsetPrecomputedContour pre = InsetGeometry.PrecomputeContour(outer);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["all_inside"] = InsetGeometry.AllInside(inner, outer);
                row["contour_contains"] = InsetGeometry.ContourContains(pre, inner);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunIterPointCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetObject o = ParseObj((Dictionary<string, object>)tc["obj"]);
                List<InsetPoint> pts = new List<InsetPoint>(InsetGeometry.IterInnerTestPoints(o));
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["pts"] = PointsToList(pts);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunSceneCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                List<InsetObject> objs = ParseObjList(GetList(tc, "objs"));
                double? ratio = null;
                if (tc.ContainsKey("ratio") && tc["ratio"] != null)
                {
                    ratio = GetDouble(tc, "ratio");
                }
                double dist = tc.ContainsKey("dist") ? GetDouble(tc, "dist") : 3.0;
                int toColor = tc.ContainsKey("to_color") ? GetInt(tc, "to_color") : 2;

                List<List<InsetPieceItem>> pieces = InsetGeometry.BuildPieces(objs, ratio);
                InsetPlanResult plan = InsetPlanner.Plan(pieces, objs, dist, toColor);

                List<object> piecesJson = new List<object>();
                for (int pi = 0; pi < pieces.Count; pi++)
                {
                    List<object> pItems = new List<object>();
                    for (int k = 0; k < pieces[pi].Count; k++)
                    {
                        List<object> pair = new List<object>();
                        pair.Add(pieces[pi][k].Index);
                        pair.Add(pieces[pi][k].Level);
                        pItems.Add(pair);
                    }
                    piecesJson.Add(pItems);
                }

                List<object> isFrameFlags = new List<object>();
                for (int oi = 0; oi < objs.Count; oi++)
                {
                    isFrameFlags.Add(objs[oi].IsFrame);
                }

                List<object> actsJson = new List<object>();
                for (int ai = 0; ai < plan.Actions.Count; ai++)
                {
                    InsetAction a = plan.Actions[ai];
                    Dictionary<string, object> ad = new Dictionary<string, object>();
                    ad["act"] = a.Act;
                    ad["h"] = a.Handle;
                    ad["v"] = a.Value;
                    ad["want"] = a.Want;
                    ad["lvl"] = a.Level;
                    actsJson.Add(ad);
                }

                List<object> skipsJson = new List<object>();
                for (int si = 0; si < plan.Skips.Count; si++)
                {
                    InsetSkip s = plan.Skips[si];
                    Dictionary<string, object> sd = new Dictionary<string, object>();
                    sd["h"] = s.Obj.Handle;
                    sd["why"] = s.Reason;
                    skipsJson.Add(sd);
                }

                List<object> taskLines = new List<object>();
                List<string> rawLines = InsetPlanner.BuildActionTaskLines(plan.Actions);
                for (int li = 0; li < rawLines.Count; li++)
                {
                    taskLines.Add(rawLines[li]);
                }

                Dictionary<string, object> row = new Dictionary<string, object>();
                row["pieces"] = piecesJson;
                row["is_frames"] = isFrameFlags;
                row["acts"] = actsJson;
                row["skips"] = skipsJson;
                row["row_count"] = plan.Rows.Count;
                row["task_lines"] = taskLines;
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunFilterCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                List<InsetObject> objs = ParseObjList(GetList(tc, "objs"));
                List<InsetColorToken> targets = new List<InsetColorToken>();
                List<object> rawTargets = GetList(tc, "targets");
                for (int t = 0; t < rawTargets.Count; t++)
                {
                    List<object> pair = (List<object>)rawTargets[t];
                    targets.Add(new InsetColorToken(ToInt(pair[0]), ToInt(pair[1])));
                }
                string key = GetString(tc, "key");
                List<InsetRefObject> refs = ParseRefList(GetList(tc, "refs"));
                string insetLayer = tc.ContainsKey("inset_layer") && tc["inset_layer"] != null ? GetString(tc, "inset_layer") : null;
                string cleanLayer = tc.ContainsKey("clean_layer") && tc["clean_layer"] != null ? GetString(tc, "clean_layer") : null;
                string scope = tc.ContainsKey("scope") && tc["scope"] != null ? GetString(tc, "scope") : null;
                Dictionary<string, bool> scopeHandles = null;
                if (tc.ContainsKey("scope_handles") && tc["scope_handles"] != null)
                {
                    scopeHandles = new Dictionary<string, bool>(StringComparer.Ordinal);
                    List<object> sh = (List<object>)tc["scope_handles"];
                    for (int s = 0; s < sh.Count; s++)
                    {
                        scopeHandles[sh[s].ToString()] = true;
                    }
                }
                InsetFilterResult fr = InsetPlanner.FilterCandidateObjs(
                    objs, targets, key, refs, insetLayer, cleanLayer, scope, scopeHandles);
                List<object> keepH = new List<object>();
                for (int k = 0; k < fr.Keep.Count; k++)
                {
                    keepH.Add(fr.Keep[k].Handle);
                }
                List<object> normT = new List<object>();
                for (int t = 0; t < fr.NormTargets.Count; t++)
                {
                    List<object> tp = new List<object>();
                    tp.Add(fr.NormTargets[t].Color);
                    tp.Add(fr.NormTargets[t].TrueColor);
                    normT.Add(tp);
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["keep"] = keepH;
                row["n_skip_inset"] = fr.SkippedInset;
                row["n_skip_clean"] = fr.SkippedClean;
                row["norm_targets"] = normT;
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunParseRefsCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                string text = cases[i] == null ? "" : cases[i].ToString();
                InsetRefsAndScopeResult parsed = InsetPlanner.ParseRefsAndScope(text);
                List<object> refsJson = new List<object>();
                for (int r = 0; r < parsed.Refs.Count; r++)
                {
                    InsetRefObject rf = parsed.Refs[r];
                    Dictionary<string, object> rd = new Dictionary<string, object>();
                    rd["h"] = rf.Handle;
                    rd["raw"] = rf.RawColor;
                    rd["eff"] = rf.EffColor;
                    rd["tc"] = rf.TrueColor;
                    rd["type"] = rf.Type;
                    rd["layer"] = rf.Layer;
                    refsJson.Add(rd);
                }
                List<string> shList = new List<string>(parsed.ScopeHandles.Keys);
                shList.Sort(StringComparer.Ordinal);
                List<object> shJson = new List<object>();
                for (int s = 0; s < shList.Count; s++)
                {
                    shJson.Add(shList[s]);
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["refs"] = refsJson;
                row["scope_handles"] = shJson;
                row["parse_refs_count"] = InsetPlanner.ParseRefs(text).Count;
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunParseApplyCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                string text = cases[i] == null ? null : cases[i].ToString();
                InsetApplyOutput ao = InsetPlanner.ParseApplyOutput(text);
                Dictionary<string, object> row = new Dictionary<string, object>();
                if (ao == null)
                {
                    row["is_null"] = true;
                }
                else
                {
                    row["is_null"] = false;
                    row["ok"] = ao.Ok;
                    row["bad"] = ao.Bad;
                    row["msg"] = ao.Message;
                    Dictionary<string, object> itemsDict = new Dictionary<string, object>();
                    foreach (KeyValuePair<string, List<InsetCreatedItem>> kv in ao.Items)
                    {
                        List<object> pairs = new List<object>();
                        for (int k = 0; k < kv.Value.Count; k++)
                        {
                            List<object> pair = new List<object>();
                            pair.Add(kv.Value[k].Handle);
                            pair.Add(kv.Value[k].Area);
                            pairs.Add(pair);
                        }
                        itemsDict[kv.Key] = pairs;
                    }
                    row["items"] = itemsDict;
                }
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunParseExportCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                string text = cases[i] == null ? null : cases[i].ToString();
                List<InsetObject> objs = InsetPlanner.ParseExportText(text);
                Dictionary<string, object> row = new Dictionary<string, object>();
                if (objs == null)
                {
                    row["is_null"] = true;
                }
                else
                {
                    row["is_null"] = false;
                    List<object> list = new List<object>();
                    for (int k = 0; k < objs.Count; k++)
                    {
                        InsetObject o = objs[k];
                        Dictionary<string, object> od = new Dictionary<string, object>();
                        od["h"] = o.Handle;
                        od["ty"] = o.Type;
                        od["raw"] = o.RawColor;
                        od["eff"] = o.EffColor;
                        od["tc"] = o.TrueColor;
                        od["area"] = o.Area;
                        od["layflag"] = o.LayFlag;
                        od["layer"] = o.Layer;
                        od["bb"] = BoxToList(o.Bbox);
                        od["nv"] = o.Type == "P" ? o.VertexCount : 0;
                        if (o.Type == "C")
                        {
                            od["cx"] = o.Cx;
                            od["cy"] = o.Cy;
                            od["r"] = o.R;
                        }
                        else
                        {
                            od["pts"] = PointsToList(o.Points);
                            od["bl"] = DoublesToList(o.Bulges);
                        }
                        list.Add(od);
                    }
                    row["objs"] = list;
                }
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunVerifyApplyCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                List<InsetObject> objs = ParseObjList(GetList(tc, "objs"));
                List<List<InsetPieceItem>> pieces = ParsePieces(GetList(tc, "pieces"));
                Dictionary<string, bool> actHands = ParseStringSet(GetList(tc, "act_hands"));
                Dictionary<string, List<InsetCreatedItem>> itemMap = new Dictionary<string, List<InsetCreatedItem>>(StringComparer.Ordinal);
                Dictionary<string, object> rawMap = (Dictionary<string, object>)tc["item_map"];
                foreach (KeyValuePair<string, object> kv in rawMap)
                {
                    List<InsetCreatedItem> list = new List<InsetCreatedItem>();
                    List<object> arr = (List<object>)kv.Value;
                    for (int k = 0; k < arr.Count; k++)
                    {
                        List<object> p = (List<object>)arr[k];
                        list.Add(new InsetCreatedItem(p[0].ToString(), ToDouble(p[1])));
                    }
                    itemMap[kv.Key] = list;
                }
                InsetVerifyResult vr = InsetPlanner.VerifyFromApplyItems(pieces, objs, actHands, itemMap);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["npass"] = vr.NPass;
                row["ncheck"] = vr.NCheck;
                row["probs"] = StringsToList(vr.Problems);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunVerifyExportCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                List<InsetObject> objs = ParseObjList(GetList(tc, "objs"));
                List<List<InsetPieceItem>> pieces = ParsePieces(GetList(tc, "pieces"));
                double dist = GetDouble(tc, "dist");
                Dictionary<string, bool> actHands = ParseStringSet(GetList(tc, "act_hands"));
                List<InsetObject> after = tc["after"] == null ? null : ParseObjList((List<object>)tc["after"]);
                InsetVerifyResult vr = InsetPlanner.VerifyFromExport(pieces, objs, dist, actHands, after);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["has_count"] = vr.HasCount;
                row["npass"] = vr.NPass;
                row["ncheck"] = vr.NCheck;
                row["probs"] = StringsToList(vr.Problems);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunColorCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                InsetObject o = new InsetObject();
                o.RawColor = tc.ContainsKey("raw") ? GetInt(tc, "raw") : 7;
                o.EffColor = GetInt(tc, "eff");
                o.TrueColor = GetInt(tc, "tc");
                string key = GetString(tc, "key");
                InsetColorToken tok = InsetPlanner.ColorToken(o, key);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["color"] = tok.Color;
                row["tc"] = tok.TrueColor;
                row["label"] = InsetPlanner.ColorLabel(tok);
                row["name"] = InsetPlanner.ColorName(tok.Color);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunScopeCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                string raw = cases[i] == null ? null : cases[i].ToString();
                res.Add(InsetPlanner.NormalizeScope(raw));
            }
            return res;
        }

        private static List<object> RunCurveCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                string kind = GetString(tc, "kind");
                int nseg = GetInt(tc, "nseg");
                List<InsetPoint> pts;
                if (kind == "ellipse")
                {
                    pts = InsetPlanner.DiscretizeEllipse(
                        GetDouble(tc, "cx"),
                        GetDouble(tc, "cy"),
                        GetDouble(tc, "mx"),
                        GetDouble(tc, "my"),
                        GetDouble(tc, "ratio"),
                        GetDouble(tc, "sp"),
                        GetDouble(tc, "ep"),
                        nseg);
                }
                else
                {
                    pts = InsetPlanner.DiscretizeCircularArcByParam(
                        GetDouble(tc, "cx"),
                        GetDouble(tc, "cy"),
                        GetDouble(tc, "r"),
                        GetDouble(tc, "sp"),
                        GetDouble(tc, "ep"),
                        nseg);
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["count"] = pts.Count;
                row["pts"] = PointsToList(pts);
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunOffsetDirCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                double origArea = GetDouble(tc, "orig_area");
                double firstOff = GetDouble(tc, "first_offset");
                List<double> firstAreas = ParseDoubleList(GetList(tc, "first_areas"));
                List<double> secondAreas = ParseDoubleList(GetList(tc, "second_areas"));
                int want = GetInt(tc, "want");
                InsetOffsetDirectionResult odr = InsetPlanner.SelectOffsetDirection(
                    origArea, firstOff, firstAreas, secondAreas, want);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["ok"] = odr.Success;
                row["offset"] = odr.SelectedOffset;
                row["tot_area"] = odr.SelectedTotalArea;
                row["kept"] = odr.KeptCount;
                row["dropped"] = odr.DroppedCount;
                row["fallback"] = odr.UsedFallbackDirection;
                res.Add(row);
            }
            return res;
        }

        private static List<object> RunTailCleanCases(List<object> cases)
        {
            List<object> res = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)cases[i];
                List<InsetPoint> pts = ParsePointList(GetList(tc, "pts"));
                List<double> bul = ParseDoubleList(GetList(tc, "bl"));
                InsetCleanResult cr = InsetPlanner.CleanPseudoClosedTailVertices(pts, bul);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["pts"] = PointsToList(cr.Points);
                row["bl"] = DoublesToList(cr.Bulges);
                res.Add(row);
            }
            return res;
        }

        private static InsetObject ParseObj(Dictionary<string, object> d)
        {
            InsetObject o = new InsetObject();
            o.Handle = d.ContainsKey("h") && d["h"] != null ? d["h"].ToString() : "";
            o.Type = d.ContainsKey("ty") && d["ty"] != null ? d["ty"].ToString() : "P";
            o.RawColor = d.ContainsKey("raw") ? GetInt(d, "raw") : 7;
            o.EffColor = d.ContainsKey("eff") ? GetInt(d, "eff") : 7;
            o.TrueColor = d.ContainsKey("tc") ? GetInt(d, "tc") : 0;
            o.LayFlag = d.ContainsKey("layflag") ? GetInt(d, "layflag") : 0;
            o.Layer = d.ContainsKey("layer") && d["layer"] != null ? d["layer"].ToString() : "0";
            o.Area = d.ContainsKey("area") && d["area"] != null ? GetDouble(d, "area") : 0.0;
            if (o.Type == "C")
            {
                o.Cx = GetDouble(d, "cx");
                o.Cy = GetDouble(d, "cy");
                o.R = GetDouble(d, "r");
            }
            if (d.ContainsKey("pts") && d["pts"] != null)
            {
                o.Points = ParsePointList((List<object>)d["pts"]);
            }
            if (d.ContainsKey("bl") && d["bl"] != null)
            {
                o.Bulges = ParseDoubleList((List<object>)d["bl"]);
            }
            if (d.ContainsKey("bb") && d["bb"] != null)
            {
                o.HasBbox = true;
                o.Bbox = ParseBox((List<object>)d["bb"]);
            }
            if (d.ContainsKey("cen") && d["cen"] != null)
            {
                o.HasCenter = true;
                o.Center = ParsePt((List<object>)d["cen"]);
            }
            return o;
        }

        private static List<InsetObject> ParseObjList(List<object> list)
        {
            List<InsetObject> outList = new List<InsetObject>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                outList.Add(ParseObj((Dictionary<string, object>)list[i]));
            }
            return outList;
        }

        private static List<InsetRefObject> ParseRefList(List<object> list)
        {
            List<InsetRefObject> outList = new List<InsetRefObject>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> d = (Dictionary<string, object>)list[i];
                InsetRefObject r = new InsetRefObject();
                r.Handle = d.ContainsKey("h") && d["h"] != null ? d["h"].ToString() : "";
                r.RawColor = d.ContainsKey("raw") ? GetInt(d, "raw") : 7;
                r.EffColor = d.ContainsKey("eff") ? GetInt(d, "eff") : 7;
                r.TrueColor = d.ContainsKey("tc") ? GetInt(d, "tc") : 0;
                r.Type = d.ContainsKey("type") && d["type"] != null ? d["type"].ToString() : "";
                r.Layer = d.ContainsKey("layer") && d["layer"] != null ? d["layer"].ToString() : "";
                outList.Add(r);
            }
            return outList;
        }

        private static List<List<InsetPieceItem>> ParsePieces(List<object> list)
        {
            List<List<InsetPieceItem>> pieces = new List<List<InsetPieceItem>>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                List<object> rawItems = (List<object>)list[i];
                List<InsetPieceItem> items = new List<InsetPieceItem>(rawItems.Count);
                for (int k = 0; k < rawItems.Count; k++)
                {
                    List<object> pair = (List<object>)rawItems[k];
                    items.Add(new InsetPieceItem(ToInt(pair[0]), ToInt(pair[1])));
                }
                pieces.Add(items);
            }
            return pieces;
        }

        private static Dictionary<string, bool> ParseStringSet(List<object> list)
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                map[list[i].ToString()] = true;
            }
            return map;
        }

        private static InsetPoint ParsePt(List<object> arr)
        {
            return new InsetPoint(ToDouble(arr[0]), ToDouble(arr[1]));
        }

        private static InsetBox ParseBox(List<object> arr)
        {
            return new InsetBox(ToDouble(arr[0]), ToDouble(arr[1]), ToDouble(arr[2]), ToDouble(arr[3]));
        }

        private static List<InsetPoint> ParsePointList(List<object> arr)
        {
            List<InsetPoint> pts = new List<InsetPoint>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                pts.Add(ParsePt((List<object>)arr[i]));
            }
            return pts;
        }

        private static List<double> ParseDoubleList(List<object> arr)
        {
            List<double> ds = new List<double>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                ds.Add(ToDouble(arr[i]));
            }
            return ds;
        }

        private static List<object> BoxToList(InsetBox bb)
        {
            List<object> l = new List<object>(4);
            l.Add(bb.MinX);
            l.Add(bb.MinY);
            l.Add(bb.MaxX);
            l.Add(bb.MaxY);
            return l;
        }

        private static List<object> PointsToList(List<InsetPoint> pts)
        {
            List<object> outList = new List<object>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                List<object> p = new List<object>(2);
                p.Add(pts[i].X);
                p.Add(pts[i].Y);
                outList.Add(p);
            }
            return outList;
        }

        private static List<object> DoublesToList(List<double> ds)
        {
            List<object> outList = new List<object>(ds.Count);
            for (int i = 0; i < ds.Count; i++)
            {
                outList.Add(ds[i]);
            }
            return outList;
        }

        private static List<object> StringsToList(List<string> ss)
        {
            List<object> outList = new List<object>(ss.Count);
            for (int i = 0; i < ss.Count; i++)
            {
                outList.Add(ss[i]);
            }
            return outList;
        }

        private static List<object> GetList(Dictionary<string, object> d, string key)
        {
            if (!d.ContainsKey(key) || d[key] == null)
            {
                return new List<object>();
            }
            return (List<object>)d[key];
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            return d[key] == null ? "" : d[key].ToString();
        }

        private static int GetInt(Dictionary<string, object> d, string key)
        {
            return ToInt(d[key]);
        }

        private static double GetDouble(Dictionary<string, object> d, string key)
        {
            return ToDouble(d[key]);
        }

        private static int ToInt(object v)
        {
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            if (v is double) return (int)(double)v;
            return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static double ToDouble(object v)
        {
            if (v is double) return (double)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            return Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
