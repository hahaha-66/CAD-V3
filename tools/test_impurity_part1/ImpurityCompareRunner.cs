using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Impurity;
using PureCS.Infra.Storage;

namespace PureCS.Tools.TestImpurityPart1
{
    internal static class ImpurityCompareRunner
    {
        private static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: ImpurityCompareRunner.exe <in.json> <out.json>");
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
            output["mode_results"] = RunStringListOp(GetList(root, "mode_cases"), ImpurityText.NormalizeCleanMode);
            output["scope_results"] = RunStringListOp(GetList(root, "scope_cases"), ImpurityText.NormalizeCleanScope);
            output["clean_handle_results"] = RunStringListOp(GetList(root, "clean_handle_cases"), ImpurityText.CleanHandle);
            output["strip_text_results"] = RunStringListOp(GetList(root, "strip_text_cases"), ImpurityText.StripCadText);
            output["dim_numeric_results"] = RunBoolTextOp(GetList(root, "dim_numeric_cases"), ImpurityText.IsDimNumericText);
            output["compact_label_results"] = RunBoolTextOp(GetList(root, "compact_label_cases"), ImpurityText.IsCompactLabelText);
            output["protected_raw_results"] = RunProtectedRawCases(GetList(root, "protected_raw_cases"));
            output["feature_key_results"] = RunFeatureKeyCases(GetList(root, "feature_key_cases"));
            output["match_feature_results"] = RunMatchFeatureCases(GetList(root, "match_feature_cases"));
            output["manual_keep_results"] = RunManualKeepCases(GetList(root, "manual_keep_cases"));
            output["eff_text_h_results"] = RunEffTextHeightCases(GetList(root, "eff_text_h_cases"));

            output["canon_etype_results"] = RunStringListOp(GetList(root, "canon_etype_cases"), ImpurityGeometry.CanonEtype);
            output["poly_ap_results"] = RunPolyAreaPerimCases(GetList(root, "poly_ap_cases"));
            output["arc_bbox_results"] = RunArcBboxCases(GetList(root, "arc_bbox_cases"));
            output["poly_bbox_results"] = RunPolyBboxCases(GetList(root, "poly_bbox_cases"));
            output["style_results"] = RunStyleCases(GetList(root, "style_cases"));
            output["sample_closed_results"] = RunSampleClosedCases(GetList(root, "sample_closed_cases"));
            output["pip_results"] = RunPipCases(GetList(root, "pip_cases"));
            output["point_in_closed_results"] = RunPointInClosedCases(GetList(root, "point_in_closed_cases"));
            output["probe_results"] = RunProbeCases(GetList(root, "probe_cases"));
            output["box_pred_results"] = RunBoxPredCases(GetList(root, "box_pred_cases"));
            output["grid_results"] = RunGridCases(GetList(root, "grid_cases"));
            output["arrowhead_results"] = RunArrowheadCases(GetList(root, "arrowhead_cases"));
            output["pt_seg_dist_results"] = RunPtSegDistCases(GetList(root, "pt_seg_dist_cases"));
            output["segs_intersect_results"] = RunSegsIntersectCases(GetList(root, "segs_intersect_cases"));
            output["open_pts_results"] = RunOpenPtsCases(GetList(root, "open_pts_cases"));
            output["open_touch_results"] = RunOpenTouchCases(GetList(root, "open_touch_cases"));
            output["loop_chain_results"] = RunLoopChainCases(GetList(root, "loop_chain_cases"));

            output["normalize_results"] = RunNormalizeCases(GetList(root, "normalize_cases"));
            output["benchmark_results"] = RunBenchmarkCases(GetList(root, "benchmark_cases"));
            output["cleanup_plan_results"] = RunCleanupPlanCases(GetList(root, "cleanup_plan_cases"));
            output["verify_results"] = RunVerifyCases(GetList(root, "verify_cases"));
            output["cancel_triggered"] = RunCancelTest();

            string outJson = MiniJson.Serialize(output, false, false, -1);
            File.WriteAllText(args[1], outJson, new UTF8Encoding(false));
            return 0;
        }

        private delegate string StringOp(string s);
        private delegate bool BoolTextOp(string s);

        private static List<object> RunStringListOp(List<object> cases, StringOp op)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                string input = cases[i] as string;
                outList.Add(op(input));
            }
            return outList;
        }

        private static List<object> RunBoolTextOp(List<object> cases, BoolTextOp op)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                string input = cases[i] as string;
                outList.Add(op(input));
            }
            return outList;
        }

        private static List<object> RunProtectedRawCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                outList.Add(ImpurityText.IsProtectedDimOrLabelRaw(ParseRaw(AsDict(cases[i]))));
            }
            return outList;
        }

        private static List<object> RunFeatureKeyCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> d = AsDict(cases[i]);
                outList.Add(ImpurityText.EntityFeatureKey(d == null ? null : ParseRaw(d)));
            }
            return outList;
        }

        private static List<object> RunMatchFeatureCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityFeatureMatchResult res = ImpurityText.MatchEntitiesByFeature(
                    ParseRawList(GetList(c, "entities")),
                    ParseStrList(GetList(c, "samples")),
                    GetStr(c, "clean_layer"));
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["matched"] = ToObjList(res.MatchedHandles);
                row["keys"] = ToObjList(res.FeatureKeys);
                outList.Add(row);
            }
            return outList;
        }

        private static List<object> RunManualKeepCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityManualKeepPlan p = ImpurityText.BuildManualKeepPlan(
                    ParseRawList(GetList(c, "entities")),
                    ParseStrList(GetList(c, "picked")),
                    ParseOptions(AsDict(GetObj(c, "options"))));
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["keep_handles"] = ToObjList(p.KeepHandles);
                row["move_to_output_handles"] = ToObjList(p.MoveToOutputHandles);
                row["preserved_handles"] = ToObjList(p.PreservedHandles);
                row["isolate_handles"] = ToObjList(p.IsolateHandles);
                row["isolate_reasons"] = ToObjDict(p.IsolateReasons);
                row["reason_counts"] = ToObjDictInt(p.ReasonCounts);
                row["clean_layer"] = p.CleanLayer;
                row["use_clean_output_layer"] = p.UseCleanOutputLayer;
                row["clean_output_layer"] = p.CleanOutputLayer;
                row["clean_mode"] = p.CleanMode;
                row["already_isolated"] = p.AlreadyIsolated;
                Dictionary<string, object> ss = new Dictionary<string, object>();
                ss["picked_count"] = p.SampleSummary.PickedCount;
                ss["preserved_count"] = p.SampleSummary.PreservedCount;
                ss["manual_keep_only"] = p.SampleSummary.ManualKeepOnly;
                ss["use_clean_output_layer"] = p.SampleSummary.UseCleanOutputLayer;
                ss["sample_count"] = p.SampleSummary.SampleCount;
                ss["auto_matched_count"] = p.SampleSummary.AutoMatchedCount;
                ss["feature_keys"] = ToObjList(p.SampleSummary.FeatureKeys);
                ss["match_mode"] = p.SampleSummary.MatchMode;
                row["sample_summary"] = ss;
                outList.Add(row);
            }
            return outList;
        }

        private static List<object> RunEffTextHeightCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityEntity e = new ImpurityEntity();
                e.TextHeight = GetDbl(c, "text_height", 0.0);
                e.HDim = GetDbl(c, "h_dim", 0.0);
                outList.Add(ImpurityText.EffectiveTextHeight(e));
            }
            return outList;
        }

        private static List<object> RunPolyAreaPerimCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                double a;
                double p;
                ImpurityGeometry.PolyAreaAndPerim(
                    ParsePts(GetList(c, "pts")),
                    ParseDbls(GetList(c, "bulges")),
                    GetBool(c, "closed", true),
                    out a,
                    out p);
                List<object> pair = new List<object>();
                pair.Add(a);
                pair.Add(p);
                outList.Add(pair);
            }
            return outList;
        }

        private static List<object> RunArcBboxCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityBox bb = ImpurityGeometry.ArcBboxExpand(
                    ParsePt(GetList(c, "p0")),
                    ParsePt(GetList(c, "p1")),
                    GetDbl(c, "bulge", 0.0),
                    GetDbl(c, "xmin", 0.0),
                    GetDbl(c, "ymin", 0.0),
                    GetDbl(c, "xmax", 0.0),
                    GetDbl(c, "ymax", 0.0));
                outList.Add(BoxToList(bb));
            }
            return outList;
        }

        private static List<object> RunPolyBboxCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityBox bb;
                bool ok = ImpurityGeometry.TryPolyBbox(
                    ParsePts(GetList(c, "pts")),
                    ParseDbls(GetList(c, "bulges")),
                    GetBool(c, "closed", true),
                    out bb);
                outList.Add(ok ? (object)BoxToList(bb) : null);
            }
            return outList;
        }

        private static List<object> RunStyleCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityStyle s = ParseStyle(GetList(c, "style"));
                ImpurityStyle cs = ImpurityGeometry.CanonStyle(s);
                List<object> allowedRaw = GetList(c, "allowed");
                Dictionary<ImpurityStyle, bool> allowed = new Dictionary<ImpurityStyle, bool>();
                for (int ai = 0; ai < allowedRaw.Count; ai++)
                {
                    allowed[ParseStyle(allowedRaw[ai] as List<object>)] = true;
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["canon"] = StyleToList(cs);
                row["in"] = ImpurityGeometry.StyleIn(s, allowed);
                outList.Add(row);
            }
            return outList;
        }

        private static List<object> RunSampleClosedCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                List<ImpurityPoint> dense = ImpurityGeometry.SampleClosedPoly(
                    ParsePts(GetList(c, "pts")),
                    ParseDbls(GetList(c, "bulges")));
                List<object> ptsOut = new List<object>();
                for (int pi = 0; pi < dense.Count; pi++)
                {
                    ptsOut.Add(PtToList(dense[pi]));
                }
                outList.Add(ptsOut);
            }
            return outList;
        }

        private static List<object> RunPipCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                outList.Add(ImpurityGeometry.PipRay(
                    GetDbl(c, "px", 0.0),
                    GetDbl(c, "py", 0.0),
                    ParsePts(GetList(c, "poly"))));
            }
            return outList;
        }

        private static List<object> RunPointInClosedCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityEntity e = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(GetObj(c, "ent"))));
                outList.Add(ImpurityGeometry.PointInClosedEntity(
                    GetDbl(c, "px", 0.0),
                    GetDbl(c, "py", 0.0),
                    e));
            }
            return outList;
        }

        private static List<object> RunProbeCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityEntity e = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(GetObj(c, "ent"))));
                ImpurityPoint pt;
                bool ok = ImpurityGeometry.TrySampleProbePoint(e, out pt);
                outList.Add(ok ? (object)PtToList(pt) : null);
            }
            return outList;
        }

        private static List<object> RunBoxPredCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityBox a = ParseBox(GetList(c, "a"));
                ImpurityBox b = ParseBox(GetList(c, "b"));
                double tol = GetDbl(c, "tol", 0.0);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["contains"] = ImpurityGeometry.BboxStrictlyContains(a, b, tol);
                row["overlap"] = ImpurityGeometry.BboxesOverlap(a, b, tol);
                outList.Add(row);
            }
            return outList;
        }

        private static List<object> RunGridCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                List<object> rawBoxes = GetList(c, "bboxes");
                List<ImpurityBox> boxes = new List<ImpurityBox>(rawBoxes.Count);
                List<bool> valid = new List<bool>(rawBoxes.Count);
                for (int bi = 0; bi < rawBoxes.Count; bi++)
                {
                    List<object> bl = rawBoxes[bi] as List<object>;
                    if (bl != null && bl.Count >= 4)
                    {
                        boxes.Add(ParseBox(bl));
                        valid.Add(true);
                    }
                    else
                    {
                        boxes.Add(new ImpurityBox(0.0, 0.0, 0.0, 0.0));
                        valid.Add(false);
                    }
                }
                double cellSize = GetDbl(c, "cell_size", 0.0);
                int maxItemCells = GetInt(c, "max_item_cells", 64);
                int maxQueryCells = GetInt(c, "max_query_cells", 256);
                ImpurityBboxGrid grid = ImpurityGeometry.BuildBboxGrid(boxes, valid, cellSize, maxItemCells);
                List<object> queries = GetList(c, "queries");
                List<object> qOuts = new List<object>();
                for (int qi = 0; qi < queries.Count; qi++)
                {
                    Dictionary<string, object> q = AsDict(queries[qi]);
                    List<int> hits = ImpurityGeometry.QueryBboxGrid(
                        grid,
                        ParseBox(GetList(q, "box")),
                        GetDbl(q, "pad", 0.0),
                        maxQueryCells);
                    hits.Sort();
                    List<object> ho = new List<object>();
                    for (int hi = 0; hi < hits.Count; hi++) ho.Add(hits[hi]);
                    qOuts.Add(ho);
                }
                outList.Add(qOuts);
            }
            return outList;
        }

        private static List<object> RunArrowheadCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                ImpurityEntity e = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(cases[i])));
                outList.Add(ImpurityGeometry.IsAcuteArrowhead(e));
            }
            return outList;
        }

        private static List<object> RunPtSegDistCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                outList.Add(ImpurityGeometry.PointToSegDist(
                    GetDbl(c, "px", 0.0),
                    GetDbl(c, "py", 0.0),
                    ParsePt(GetList(c, "p0")),
                    ParsePt(GetList(c, "p1"))));
            }
            return outList;
        }

        private static List<object> RunSegsIntersectCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                outList.Add(ImpurityGeometry.SegsIntersect(
                    ParsePt(GetList(c, "a1")),
                    ParsePt(GetList(c, "a2")),
                    ParsePt(GetList(c, "b1")),
                    ParsePt(GetList(c, "b2"))));
            }
            return outList;
        }

        private static List<object> RunOpenPtsCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                ImpurityEntity e = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(cases[i])));
                List<ImpurityPoint> pts = ImpurityGeometry.OpenSamplePoints(e);
                List<object> res = new List<object>();
                for (int pi = 0; pi < pts.Count; pi++) res.Add(PtToList(pts[pi]));
                outList.Add(res);
            }
            return outList;
        }

        private static List<object> RunOpenTouchCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityEntity oe = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(GetObj(c, "open_ent"))));
                ImpurityEntity ce = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(GetObj(c, "contour_ent"))));
                outList.Add(ImpurityGeometry.OpenTouchesContourBoundary(oe, ce, GetDbl(c, "tol", 6.0)));
            }
            return outList;
        }

        private static List<object> RunLoopChainCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                List<ImpurityRawEntity> raws = ParseRawList(GetList(c, "open_ents"));
                List<ImpurityEntity> ents = new List<ImpurityEntity>();
                for (int ri = 0; ri < raws.Count; ri++)
                {
                    ImpurityEntity e = ImpurityClassify.NormalizeEntity(raws[ri]);
                    if (e != null) ents.Add(e);
                }
                double minDim = GetDbl(c, "min_loop_dim", 10.0);
                double joinTol = GetDbl(c, "join_tol", 8.0);
                double maxDim = GetDbl(c, "max_loop_dim", 25000.0);
                ImpurityLoopInfo info = ImpurityGeometry.FindLoopChainedOpenInfo(ents, minDim, joinTol, maxDim);
                List<string> kept = new List<string>(info.KeptHandles.Keys);
                kept.Sort(StringComparer.Ordinal);
                List<object> bbs = new List<object>();
                for (int bi = 0; bi < info.LoopBboxes.Count; bi++) bbs.Add(BoxToList(info.LoopBboxes[bi]));
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["kept"] = ToObjList(kept);
                row["bboxes"] = bbs;
                outList.Add(row);
            }
            return outList;
        }

        private static List<object> RunNormalizeCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                ImpurityEntity e = ImpurityClassify.NormalizeEntity(ParseRaw(AsDict(cases[i])));
                if (e == null)
                {
                    outList.Add(null);
                    continue;
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["handle"] = e.Handle;
                row["etype"] = e.Etype;
                row["family"] = e.Family;
                row["layer"] = e.Layer;
                row["eff"] = e.Eff;
                row["tc"] = e.Tc;
                row["closed"] = e.Closed;
                row["nv"] = e.Nv;
                row["area"] = e.Area;
                row["perim"] = e.Perim;
                row["gap"] = e.Gap;
                row["bbox"] = e.HasBbox ? (object)BoxToList(e.Bbox) : null;
                row["w"] = e.W;
                row["h_dim"] = e.HDim;
                row["max_dim"] = e.MaxDim;
                row["min_dim"] = e.MinDim;
                row["clean_text"] = e.CleanText;
                row["text_height"] = e.TextHeight;
                row["block_name"] = e.BlockName;
                List<object> sc = new List<object>();
                for (int si = 0; si < e.SubColors.Count; si++) sc.Add(e.SubColors[si]);
                row["sub_colors"] = sc;
                row["sub_colors_truncated"] = e.SubColorsTruncated;
                row["attr_texts"] = ToObjList(e.AttrTexts);
                outList.Add(row);
            }
            return outList;
        }

        private static List<object> RunBenchmarkCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                List<ImpurityRawEntity> allRaw = ParseRawList(GetList(c, "all"));
                List<ImpurityEntity> allEnts = new List<ImpurityEntity>();
                for (int ri = 0; ri < allRaw.Count; ri++)
                {
                    ImpurityEntity e = ImpurityClassify.NormalizeEntity(allRaw[ri]);
                    if (e != null) allEnts.Add(e);
                }
                List<string> picked = ParseStrList(GetList(c, "picked"));
                Dictionary<string, bool> pset = new Dictionary<string, bool>(StringComparer.Ordinal);
                for (int pi = 0; pi < picked.Count; pi++) pset[ImpurityText.CleanHandle(picked[pi])] = true;
                List<ImpurityEntity> pEnts = new List<ImpurityEntity>();
                for (int ei = 0; ei < allEnts.Count; ei++)
                {
                    if (pset.ContainsKey(allEnts[ei].Handle)) pEnts.Add(allEnts[ei]);
                }
                ImpuritySampleBenchmarks b = ImpurityClassify.InduceSampleStyleBenchmarks(pEnts, allEnts);
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["closed_styles"] = SortedStyleListObj(b.ClosedStyles);
                row["open_styles"] = SortedStyleListObj(b.OpenStyles);
                row["text_styles"] = SortedStyleListObj(b.TextStyles);
                row["insert_styles"] = SortedStyleListObj(b.InsertStyles);
                List<string> ib = new List<string>(b.InsertBlocks.Keys);
                ib.Sort(StringComparer.Ordinal);
                row["insert_blocks"] = ToObjList(ib);
                row["picked_small_circle"] = b.PickedSmallCircle;
                row["picked_small_rect"] = b.PickedSmallRect;
                row["ref_contour_dim"] = b.RefContourDim;
                row["min_loop_dim"] = b.MinLoopDim;
                outList.Add(row);
            }
            return outList;
        }

        private static Dictionary<string, object> PlanToDict(ImpurityCleanupPlan p)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["keep_handles"] = ToObjList(p.KeepHandles);
            row["isolate_handles"] = ToObjList(p.IsolateHandles);
            row["isolate_reasons"] = ToObjDict(p.IsolateReasons);
            row["reason_counts"] = ToObjDictInt(p.ReasonCounts);
            row["clean_layer"] = p.CleanLayer;
            row["clean_output_layer"] = p.CleanOutputLayer;
            row["clean_mode"] = p.CleanMode;
            row["already_isolated"] = p.AlreadyIsolated;
            row["protected_plugin_count"] = p.ProtectedPluginCount;
            List<object> psc = new List<object>();
            for (int i = 0; i < p.ProtectedSampleColors.Count; i++) psc.Add(p.ProtectedSampleColors[i]);
            row["protected_sample_colors"] = psc;
            row["auto_reverted_handles"] = ToObjList(p.AutoRevertedHandles);
            Dictionary<string, object> ss = new Dictionary<string, object>();
            ss["picked_count"] = p.SampleSummary.PickedCount;
            ss["closed_styles"] = StyleListObj(p.SampleSummary.ClosedStyles);
            ss["open_styles"] = StyleListObj(p.SampleSummary.OpenStyles);
            ss["text_styles"] = StyleListObj(p.SampleSummary.TextStyles);
            ss["ref_contour_dim"] = p.SampleSummary.RefContourDim;
            row["sample_summary"] = ss;
            row["empty_selection"] = p.EmptySelection;
            return row;
        }

        private static List<object> RunCleanupPlanCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                ImpurityCleanupPlan p = ImpurityClassify.BuildCleanupPlan(
                    ParseRawList(GetList(c, "entities")),
                    ParseStrList(GetList(c, "picked")),
                    ParseOptions(AsDict(GetObj(c, "options"))));
                outList.Add(PlanToDict(p));
            }
            return outList;
        }

        private static List<object> RunVerifyCases(List<object> cases)
        {
            List<object> outList = new List<object>();
            for (int i = 0; i < cases.Count; i++)
            {
                Dictionary<string, object> c = AsDict(cases[i]);
                List<ImpurityRawEntity> raws = ParseRawList(GetList(c, "entities"));
                Dictionary<string, object> pd = AsDict(GetObj(c, "plan"));
                ImpurityCleanupPlan plan = new ImpurityCleanupPlan();
                plan.KeepHandles = ParseStrList(GetList(pd, "keep_handles"));
                plan.IsolateHandles = ParseStrList(GetList(pd, "isolate_handles"));
                Dictionary<string, object> ir = AsDict(GetObj(pd, "isolate_reasons"));
                if (ir != null)
                {
                    foreach (KeyValuePair<string, object> kv in ir)
                    {
                        plan.IsolateReasons[kv.Key] = kv.Value == null ? "" : Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                    }
                }
                List<object> psc = GetList(pd, "protected_sample_colors");
                for (int pi = 0; pi < psc.Count; pi++) plan.ProtectedSampleColors.Add(ToInt(psc[pi]));
                Dictionary<string, object> ss = AsDict(GetObj(pd, "sample_summary"));
                if (ss != null)
                {
                    List<object> cs = GetList(ss, "closed_styles");
                    for (int si = 0; si < cs.Count; si++) plan.SampleSummary.ClosedStyles.Add(ParseStyle(cs[si] as List<object>));
                    List<object> os = GetList(ss, "open_styles");
                    for (int si = 0; si < os.Count; si++) plan.SampleSummary.OpenStyles.Add(ParseStyle(os[si] as List<object>));
                }
                ImpurityCleanupPlan checkedPlan = ImpurityClassify.VerifyCleanupInvariants(
                    raws,
                    plan,
                    ParseStrList(GetList(c, "picked")));
                outList.Add(PlanToDict(checkedPlan));
            }
            return outList;
        }

        private static bool AlwaysCancel()
        {
            return true;
        }

        private static bool RunCancelTest()
        {
            ImpurityRawEntity r = new ImpurityRawEntity();
            r.Handle = "1";
            r.Etype = "CIRCLE";
            r.Layer = "0";
            r.HasCenter = true;
            r.Center = new ImpurityPoint(0.0, 0.0);
            r.Radius = 5.0;
            ImpurityCleanupOptions opts = new ImpurityCleanupOptions();
            opts.CancelCheck = AlwaysCancel;
            try
            {
                ImpurityClassify.BuildCleanupPlan(new ImpurityRawEntity[] { r }, new string[] { "1" }, opts);
                return false;
            }
            catch (ImpurityCancelledException)
            {
                return true;
            }
        }

        private static ImpurityCleanupOptions ParseOptions(Dictionary<string, object> d)
        {
            if (d == null) return null;
            ImpurityCleanupOptions opts = new ImpurityCleanupOptions();
            opts.CleanLayer = GetStr(d, "clean_layer");
            opts.UseCleanOutputLayer = GetBool(d, "use_clean_output_layer", false);
            opts.CleanOutputLayer = GetStr(d, "clean_output_layer");
            opts.CleanMode = GetStr(d, "clean_mode");
            List<object> pl = GetList(d, "protected_layers");
            if (pl.Count > 0) opts.ProtectedLayers = ParseStrList(pl);
            List<object> sh = GetList(d, "sample_handles");
            if (sh.Count > 0) opts.SampleHandles = ParseStrList(sh);
            List<object> ah = GetList(d, "auto_matched_handles");
            if (ah.Count > 0) opts.AutoMatchedHandles = ParseStrList(ah);
            List<object> fk = GetList(d, "feature_keys");
            if (fk.Count > 0) opts.FeatureKeys = ParseStrList(fk);
            return opts;
        }

        private static List<ImpurityRawEntity> ParseRawList(List<object> list)
        {
            List<ImpurityRawEntity> outList = new List<ImpurityRawEntity>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                outList.Add(ParseRaw(AsDict(list[i])));
            }
            return outList;
        }

        private static ImpurityRawEntity ParseRaw(Dictionary<string, object> d)
        {
            if (d == null) return null;
            ImpurityRawEntity r = new ImpurityRawEntity();
            object v;
            string h = GetStr(d, "handle");
            if (string.IsNullOrEmpty(h)) h = GetStr(d, "h");
            r.Handle = h;
            r.InBlock = GetBool(d, "in_block", false);
            string et = GetStr(d, "etype");
            if (string.IsNullOrEmpty(et)) et = GetStr(d, "type");
            if (string.IsNullOrEmpty(et)) et = GetStr(d, "ty");
            r.Etype = et;
            r.Layer = GetStr(d, "layer");

            if (d.TryGetValue("eff_color", out v))
            {
                r.HasEffColor = true;
                int iv;
                if (TryToInt(v, out iv)) r.EffColor = iv;
                else r.EffColor = 7;
            }
            if (d.TryGetValue("eff", out v))
            {
                if (v == null)
                {
                    r.HasEff = false;
                }
                else
                {
                    r.HasEff = true;
                    int iv;
                    if (TryToInt(v, out iv)) r.Eff = iv;
                    else r.EffRawInvalid = true;
                }
            }
            if (d.TryGetValue("true_color", out v))
            {
                r.HasTrueColor = true;
                int iv;
                if (TryToInt(v, out iv)) r.TrueColor = iv;
                else r.TrueColor = 0;
            }
            if (d.TryGetValue("tc", out v))
            {
                if (v == null)
                {
                    r.HasTc = false;
                }
                else
                {
                    r.HasTc = true;
                    int iv;
                    if (TryToInt(v, out iv)) r.Tc = iv;
                    else r.TcRawInvalid = true;
                }
            }

            if (d.TryGetValue("pts", out v) && v is List<object>)
            {
                r.Pts = ParsePts(v as List<object>);
            }
            if (d.TryGetValue("bulges", out v))
            {
                if (v is List<object>)
                {
                    r.HasBulges = true;
                    r.Bulges = ParseDbls(v as List<object>);
                }
            }
            else if (d.TryGetValue("bul", out v) && v is List<object>)
            {
                r.HasBulges = true;
                r.Bulges = ParseDbls(v as List<object>);
            }
            if (d.TryGetValue("center", out v) && v is List<object>)
            {
                List<object> cl = v as List<object>;
                if (cl.Count >= 2)
                {
                    r.HasCenter = true;
                    r.Center = ParsePt(cl);
                }
            }
            r.Radius = GetDbl(d, "radius", 0.0);
            r.Closed = GetBool(d, "closed", false);
            if (d.TryGetValue("bbox", out v) && v is List<object>)
            {
                List<object> bl = v as List<object>;
                if (bl.Count >= 4)
                {
                    r.HasBbox = true;
                    r.Bbox = ParseBox(bl);
                }
            }
            if (d.TryGetValue("nv", out v) && v != null)
            {
                int iv;
                if (TryToInt(v, out iv))
                {
                    r.HasNv = true;
                    r.Nv = iv;
                }
            }
            if (d.TryGetValue("area", out v) && v != null)
            {
                r.HasArea = true;
                r.Area = ToDbl(v);
            }
            if (d.TryGetValue("perim", out v) && v != null)
            {
                r.HasPerim = true;
                r.Perim = ToDbl(v);
            }
            if (d.TryGetValue("start_pt", out v) && v is List<object>)
            {
                List<object> sl = v as List<object>;
                if (sl.Count >= 2)
                {
                    r.HasStartPt = true;
                    r.StartPt = ParsePt(sl);
                }
            }
            if (d.TryGetValue("end_pt", out v) && v is List<object>)
            {
                List<object> el = v as List<object>;
                if (el.Count >= 2)
                {
                    r.HasEndPt = true;
                    r.EndPt = ParsePt(el);
                }
            }
            r.Text = GetStr(d, "text");
            r.TextHeight = GetDbl(d, "text_height", 0.0);
            r.Rotation = GetDbl(d, "rotation", 0.0);
            r.BlockName = GetStr(d, "block_name");
            r.SubColorsTruncated = GetBool(d, "sub_colors_truncated", false);
            if (d.TryGetValue("sub_colors", out v) && v is List<object>)
            {
                List<object> sc = v as List<object>;
                r.SubColors = new List<int>();
                for (int i = 0; i < sc.Count; i++)
                {
                    int iv;
                    if (TryToInt(sc[i], out iv)) r.SubColors.Add(iv);
                }
            }
            if (d.TryGetValue("block_colors", out v) && v is List<object>)
            {
                List<object> bc = v as List<object>;
                r.BlockColors = new List<int>();
                for (int i = 0; i < bc.Count; i++)
                {
                    int iv;
                    if (TryToInt(bc[i], out iv)) r.BlockColors.Add(iv);
                }
            }
            if (d.TryGetValue("attr_texts", out v) && v is List<object>)
            {
                r.AttrTexts = ParseStrList(v as List<object>);
            }
            return r;
        }

        private static Dictionary<string, object> AsDict(object o) { return o as Dictionary<string, object>; }
        private static object GetObj(Dictionary<string, object> d, string k)
        {
            object v;
            return (d != null && d.TryGetValue(k, out v)) ? v : null;
        }
        private static List<object> GetList(Dictionary<string, object> d, string k)
        {
            List<object> l = GetObj(d, k) as List<object>;
            return l ?? new List<object>();
        }
        private static string GetStr(Dictionary<string, object> d, string k)
        {
            object v = GetObj(d, k);
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        private static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            object v = GetObj(d, k);
            if (v == null) return def;
            if (v is bool) return (bool)v;
            if (v is long) return (long)v != 0;
            if (v is int) return (int)v != 0;
            if (v is double) return (double)v != 0.0;
            if (v is string) return ((string)v).Length > 0;
            return true;
        }
        private static int GetInt(Dictionary<string, object> d, string k, int def)
        {
            object v = GetObj(d, k);
            int iv;
            return (v != null && TryToInt(v, out iv)) ? iv : def;
        }
        private static double GetDbl(Dictionary<string, object> d, string k, double def)
        {
            object v = GetObj(d, k);
            if (v == null) return def;
            double dv;
            if (v is double) return (double)v;
            if (v is long) return (double)(long)v;
            if (v is int) return (double)(int)v;
            if (v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
            return def;
        }
        private static bool TryToInt(object v, out int iv)
        {
            if (v is int) { iv = (int)v; return true; }
            if (v is long) { iv = (int)(long)v; return true; }
            if (v is double) { iv = (int)(double)v; return true; }
            if (v is bool) { iv = (bool)v ? 1 : 0; return true; }
            if (v is string) return int.TryParse((string)v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv);
            iv = 0;
            return false;
        }
        private static int ToInt(object v) { int iv; TryToInt(v, out iv); return iv; }
        private static double ToDbl(object v)
        {
            if (v is double) return (double)v;
            if (v is long) return (double)(long)v;
            if (v is int) return (double)(int)v;
            double dv;
            if (v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
            return 0.0;
        }
        private static ImpurityPoint ParsePt(List<object> l)
        {
            return new ImpurityPoint(ToDbl(l[0]), ToDbl(l[1]));
        }
        private static List<ImpurityPoint> ParsePts(List<object> l)
        {
            List<ImpurityPoint> outList = new List<ImpurityPoint>();
            for (int i = 0; i < l.Count; i++)
            {
                List<object> pl = l[i] as List<object>;
                if (pl != null && pl.Count >= 2) outList.Add(ParsePt(pl));
            }
            return outList;
        }
        private static List<double> ParseDbls(List<object> l)
        {
            List<double> outList = new List<double>(l.Count);
            for (int i = 0; i < l.Count; i++) outList.Add(ToDbl(l[i]));
            return outList;
        }
        private static ImpurityBox ParseBox(List<object> l)
        {
            return new ImpurityBox(ToDbl(l[0]), ToDbl(l[1]), ToDbl(l[2]), ToDbl(l[3]));
        }
        private static ImpurityStyle ParseStyle(List<object> l)
        {
            return new ImpurityStyle(ToInt(l[0]), ToInt(l[1]));
        }
        private static List<string> ParseStrList(List<object> l)
        {
            List<string> outList = new List<string>(l.Count);
            for (int i = 0; i < l.Count; i++) outList.Add(l[i] == null ? "" : Convert.ToString(l[i], CultureInfo.InvariantCulture));
            return outList;
        }
        private static List<object> PtToList(ImpurityPoint p)
        {
            List<object> l = new List<object>(2); l.Add(p.X); l.Add(p.Y); return l;
        }
        private static List<object> BoxToList(ImpurityBox b)
        {
            List<object> l = new List<object>(4); l.Add(b.MinX); l.Add(b.MinY); l.Add(b.MaxX); l.Add(b.MaxY); return l;
        }
        private static List<object> StyleToList(ImpurityStyle s)
        {
            List<object> l = new List<object>(2); l.Add(s.Eff); l.Add(s.Tc); return l;
        }
        private static List<object> StyleListObj(List<ImpurityStyle> list)
        {
            List<object> o = new List<object>(list.Count);
            for (int i = 0; i < list.Count; i++) o.Add(StyleToList(list[i]));
            return o;
        }
        private static List<object> SortedStyleListObj(Dictionary<ImpurityStyle, bool> d)
        {
            List<ImpurityStyle> list = new List<ImpurityStyle>(d.Keys);
            list.Sort();
            return StyleListObj(list);
        }
        private static List<object> ToObjList(List<string> list)
        {
            List<object> o = new List<object>(list.Count);
            for (int i = 0; i < list.Count; i++) o.Add(list[i]);
            return o;
        }
        private static Dictionary<string, object> ToObjDict(Dictionary<string, string> d)
        {
            Dictionary<string, object> o = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in d) o[kv.Key] = kv.Value;
            return o;
        }
        private static Dictionary<string, object> ToObjDictInt(Dictionary<string, int> d)
        {
            Dictionary<string, object> o = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kv in d) o[kv.Key] = kv.Value;
            return o;
        }
    }
}
