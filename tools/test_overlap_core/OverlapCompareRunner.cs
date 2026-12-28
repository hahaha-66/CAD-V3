using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Overlap;
using PureCS.Infra.Storage;

namespace OverlapCompareRunner
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage: OverlapCompareRunner.exe <input.json> <output.json>");
                return 2;
            }
            string inText = File.ReadAllText(args[0], Encoding.UTF8);
            Dictionary<string, object> root = MiniJson.Parse(inText) as Dictionary<string, object>;
            if (root == null)
            {
                Console.Error.WriteLine("Invalid input JSON root");
                return 3;
            }

            List<object> planResults = new List<object>();
            List<object> planCases = GetList(root, "plan_cases");
            for (int i = 0; i < planCases.Count; i++)
            {
                Dictionary<string, object> tc = (Dictionary<string, object>)planCases[i];
                planResults.Add(RunPlanCase(tc));
            }

            List<object> validateResults = new List<object>();
            List<object> valCases = GetList(root, "validate_cases");
            for (int i = 0; i < valCases.Count; i++)
            {
                Dictionary<string, object> vc = (Dictionary<string, object>)valCases[i];
                validateResults.Add(RunValidateCase(vc));
            }

            List<object> geomResults = new List<object>();
            List<object> geomCases = GetList(root, "geom_cases");
            for (int i = 0; i < geomCases.Count; i++)
            {
                Dictionary<string, object> gc = (Dictionary<string, object>)geomCases[i];
                geomResults.Add(RunGeomCase(gc));
            }

            Dictionary<string, object> output = new Dictionary<string, object>();
            output["plan_results"] = planResults;
            output["validate_results"] = validateResults;
            output["geom_results"] = geomResults;

            File.WriteAllText(args[1], MiniJson.Serialize(output, true, false, 0), new UTF8Encoding(false));
            return 0;
        }

        private static object RunPlanCase(Dictionary<string, object> tc)
        {
            string name = GetString(tc, "name");
            List<object> rawEnts = GetList(tc, "entities");
            List<OverlapEntity> ents = new List<OverlapEntity>(rawEnts.Count);
            for (int i = 0; i < rawEnts.Count; i++)
            {
                ents.Add(ParseEntity((Dictionary<string, object>)rawEnts[i]));
            }
            string cleanLayer = tc.ContainsKey("clean_layer") && tc["clean_layer"] != null
                ? Convert.ToString(tc["clean_layer"], CultureInfo.InvariantCulture)
                : null;
            bool useDefault = GetBool(tc, "use_default_remove_subsumed");
            OverlapPlan plan;
            if (useDefault)
            {
                plan = cleanLayer != null
                    ? OverlapCore.BuildPlan(ents, cleanLayer)
                    : OverlapCore.BuildPlan(ents);
            }
            else
            {
                bool removeSubsumed = GetBool(tc, "remove_subsumed");
                plan = OverlapCore.BuildPlan(ents, cleanLayer, removeSubsumed);
            }
            List<string> problems = OverlapCore.ValidatePlan(plan);

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["name"] = name;
            res["group_count"] = (long)plan.GroupCount;
            res["delete_count"] = (long)plan.DeleteCount;
            res["subsumed_count"] = (long)plan.SubsumedCount;
            res["scanned_count"] = (long)plan.ScannedCount;
            res["delete_handles"] = ToObjList(plan.DeleteHandles);
            res["problems"] = ToObjList(problems);

            List<object> itemsOut = new List<object>();
            for (int i = 0; i < plan.Items.Count; i++)
            {
                OverlapPlanItem it = plan.Items[i];
                Dictionary<string, object> io = new Dictionary<string, object>();
                List<object> sig = new List<object>();
                sig.Add(it.Signature.Kind);
                sig.Add(it.Signature.LayerUpper);
                sig.Add((long)it.Signature.Color);
                sig.Add((long)it.Signature.TrueColor);
                sig.Add((long)it.Signature.ClosedFlag);
                sig.Add((long)it.Signature.N);
                io["signature"] = sig;
                io["type"] = it.Type;
                io["layer"] = it.Layer;
                io["color"] = (long)it.Color;
                io["true_color"] = (long)it.TrueColor;
                io["keep"] = it.Keep;
                io["delete"] = ToObjList(it.Delete);
                io["count"] = (long)it.Count;
                io["subsumed"] = it.Subsumed;
                io["reason"] = it.Reason;
                itemsOut.Add(io);
            }
            res["items"] = itemsOut;

            List<object> skippedOut = new List<object>();
            for (int i = 0; i < plan.Skipped.Count; i++)
            {
                Dictionary<string, object> so = new Dictionary<string, object>();
                so["handle"] = plan.Skipped[i].Handle;
                so["reason"] = plan.Skipped[i].Reason;
                skippedOut.Add(so);
            }
            res["skipped"] = skippedOut;
            return res;
        }

        private static object RunValidateCase(Dictionary<string, object> vc)
        {
            string name = GetString(vc, "name");
            OverlapPlan plan = new OverlapPlan();
            List<object> rawDel = GetList(vc, "delete_handles");
            for (int i = 0; i < rawDel.Count; i++)
            {
                plan.DeleteHandles.Add(Convert.ToString(rawDel[i], CultureInfo.InvariantCulture));
            }
            List<object> rawItems = GetList(vc, "items");
            for (int i = 0; i < rawItems.Count; i++)
            {
                Dictionary<string, object> ri = (Dictionary<string, object>)rawItems[i];
                OverlapPlanItem item = new OverlapPlanItem();
                item.Keep = GetString(ri, "keep");
                List<object> del = GetList(ri, "delete");
                for (int j = 0; j < del.Count; j++)
                {
                    item.Delete.Add(Convert.ToString(del[j], CultureInfo.InvariantCulture));
                }
                plan.Items.Add(item);
            }
            List<string> problems = OverlapCore.ValidatePlan(plan);
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["name"] = name;
            res["problems"] = ToObjList(problems);
            return res;
        }

        private static object RunGeomCase(Dictionary<string, object> gc)
        {
            string name = GetString(gc, "name");
            string op = GetString(gc, "op");
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["name"] = name;
            res["op"] = op;

            if (string.Equals(op, "arc_point_at", StringComparison.Ordinal))
            {
                OverlapPoint p0 = ParsePoint((List<object>)gc["p0"]);
                OverlapPoint p1 = ParsePoint((List<object>)gc["p1"]);
                double bulge = ToDouble(gc["bulge"]);
                double t = ToDouble(gc["t"]);
                OverlapPoint pt = OverlapCore.ArcPointAt(p0, p1, bulge, t);
                res["pt"] = PointToList(pt);
            }
            else if (string.Equals(op, "arc_circle_params", StringComparison.Ordinal))
            {
                OverlapPoint p0 = ParsePoint((List<object>)gc["p0"]);
                OverlapPoint p1 = ParsePoint((List<object>)gc["p1"]);
                double bulge = ToDouble(gc["bulge"]);
                double cx;
                double cy;
                double r;
                double sw;
                bool ok = OverlapCore.ArcCircleParams(p0, p1, bulge, out cx, out cy, out r, out sw);
                res["ok"] = ok;
                if (ok)
                {
                    res["params"] = new List<object>(new object[] { cx, cy, r, sw });
                }
            }
            else if (string.Equals(op, "closed_poly_as_circle", StringComparison.Ordinal))
            {
                List<OverlapPoint> pts = ParsePointList(GetList(gc, "pts"));
                List<double> buls = ParseDoubleList(GetList(gc, "buls"));
                double cx;
                double cy;
                double diam;
                bool ok = OverlapCore.ClosedPolyAsCircle(
                    pts, buls, OverlapCore.TOLERANCE, OverlapCore.BULGE_TOLERANCE,
                    out cx, out cy, out diam);
                res["ok"] = ok;
                if (ok)
                {
                    res["circle"] = new List<object>(new object[] { cx, cy, diam });
                }
            }
            else if (string.Equals(op, "normalize_poly", StringComparison.Ordinal))
            {
                List<OverlapPoint> pts = ParsePointList(GetList(gc, "pts"));
                List<double> buls = ParseDoubleList(GetList(gc, "buls"));
                bool closed = GetBool(gc, "closed");
                List<OverlapPoint> outPts;
                List<double> outBuls;
                OverlapCore.NormalizePolyPairs(
                    pts, buls, closed, OverlapCore.TOLERANCE, OverlapCore.BULGE_TOLERANCE,
                    out outPts, out outBuls);
                List<object> pList = new List<object>();
                for (int i = 0; i < outPts.Count; i++)
                {
                    pList.Add(PointToList(outPts[i]));
                }
                List<object> bList = new List<object>();
                for (int i = 0; i < outBuls.Count; i++)
                {
                    bList.Add(outBuls[i]);
                }
                res["pts"] = pList;
                res["buls"] = bList;
            }
            else if (string.Equals(op, "is_straight_bulge", StringComparison.Ordinal))
            {
                OverlapPoint p0 = ParsePoint((List<object>)gc["p0"]);
                OverlapPoint p1 = ParsePoint((List<object>)gc["p1"]);
                double bulge = ToDouble(gc["bulge"]);
                res["straight"] = OverlapCore.IsStraightBulge(p0, p1, bulge);
            }
            else if (string.Equals(op, "reverse_pairs", StringComparison.Ordinal))
            {
                List<OverlapPoint> pts = ParsePointList(GetList(gc, "pts"));
                List<double> buls = ParseDoubleList(GetList(gc, "buls"));
                bool closed = GetBool(gc, "closed");
                List<OverlapVertexPair> rev = OverlapCore.ReversePairs(OverlapCore.VertexPairs(pts, buls), closed);
                List<object> pList = new List<object>();
                List<object> bList = new List<object>();
                for (int i = 0; i < rev.Count; i++)
                {
                    pList.Add(PointToList(rev[i].Point));
                    bList.Add(rev[i].Bulge);
                }
                res["pts"] = pList;
                res["buls"] = bList;
            }
            return res;
        }

        private static OverlapEntity ParseEntity(Dictionary<string, object> d)
        {
            OverlapEntity e = new OverlapEntity();
            if (d.ContainsKey("h") && d["h"] != null)
            {
                e.Handle = Convert.ToString(d["h"], CultureInfo.InvariantCulture);
            }
            if (d.ContainsKey("type") && d["type"] != null)
            {
                e.Type = Convert.ToString(d["type"], CultureInfo.InvariantCulture);
            }
            if (d.ContainsKey("layer") && d["layer"] != null)
            {
                e.Layer = Convert.ToString(d["layer"], CultureInfo.InvariantCulture);
            }
            if (d.ContainsKey("in_block"))
            {
                e.InBlock = ToBool(d["in_block"]);
            }
            if (d.ContainsKey("closed"))
            {
                e.Closed = ToBool(d["closed"]);
            }
            if (d.ContainsKey("eff"))
            {
                e.HasEff = true;
                e.Eff = TryParseInt(d["eff"]);
            }
            if (d.ContainsKey("color"))
            {
                e.HasColor = true;
                e.Color = TryParseInt(d["color"]);
            }
            if (d.ContainsKey("tc"))
            {
                e.TrueColor = TryParseInt(d["tc"]);
            }
            if (d.ContainsKey("true_color"))
            {
                e.TrueColorAlt = TryParseInt(d["true_color"]);
            }
            if (d.ContainsKey("pts") && d["pts"] is List<object>)
            {
                List<object> pts = (List<object>)d["pts"];
                for (int i = 0; i < pts.Count; i++)
                {
                    List<object> p = pts[i] as List<object>;
                    if (p == null || p.Count < 2)
                    {
                        continue;
                    }
                    double x;
                    double y;
                    if (!TryParseDouble(p[0], out x) || !TryParseDouble(p[1], out y))
                    {
                        e.HasInvalidPoint = true;
                        break;
                    }
                    e.Points.Add(new OverlapPoint(x, y));
                }
            }
            if (d.ContainsKey("bul") && d["bul"] is List<object>)
            {
                List<object> bul = (List<object>)d["bul"];
                for (int i = 0; i < bul.Count; i++)
                {
                    double b;
                    if (!TryParseDouble(bul[i], out b))
                    {
                        b = 0.0;
                    }
                    e.Bulges.Add(b);
                }
            }
            return e;
        }

        private static List<object> GetList(Dictionary<string, object> d, string key)
        {
            if (d.ContainsKey(key) && d[key] is List<object>)
            {
                return (List<object>)d[key];
            }
            return new List<object>();
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            if (d.ContainsKey(key) && d[key] != null)
            {
                return Convert.ToString(d[key], CultureInfo.InvariantCulture);
            }
            return "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d.ContainsKey(key))
            {
                return ToBool(d[key]);
            }
            return false;
        }

        private static bool ToBool(object val)
        {
            if (val == null) return false;
            if (val is bool) return (bool)val;
            if (val is long) return (long)val != 0L;
            if (val is double) return (double)val != 0.0;
            string s = val as string;
            if (s != null) return s.Length > 0;
            return true;
        }

        private static int? TryParseInt(object val)
        {
            if (val == null) return null;
            if (val is long) return (int)(long)val;
            if (val is int) return (int)val;
            if (val is double)
            {
                double d = (double)val;
                if (double.IsNaN(d) || double.IsInfinity(d)) return null;
                return (int)d;
            }
            if (val is bool) return (bool)val ? 1 : 0;
            string s = val as string;
            if (s != null)
            {
                int parsed;
                if (int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return null;
        }

        private static bool TryParseDouble(object val, out double result)
        {
            result = 0.0;
            if (val == null) return false;
            if (val is double)
            {
                result = (double)val;
                return true;
            }
            if (val is long)
            {
                result = (double)(long)val;
                return true;
            }
            if (val is int)
            {
                result = (double)(int)val;
                return true;
            }
            string s = val as string;
            if (s != null)
            {
                string t = s.Trim();
                if (string.Equals(t, "NaN", StringComparison.OrdinalIgnoreCase))
                {
                    result = double.NaN;
                    return true;
                }
                if (string.Equals(t, "Inf", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t, "Infinity", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t, "+Inf", StringComparison.OrdinalIgnoreCase))
                {
                    result = double.PositiveInfinity;
                    return true;
                }
                if (string.Equals(t, "-Inf", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t, "-Infinity", StringComparison.OrdinalIgnoreCase))
                {
                    result = double.NegativeInfinity;
                    return true;
                }
                return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
            }
            return false;
        }

        private static double ToDouble(object val)
        {
            double d;
            if (TryParseDouble(val, out d))
            {
                return d;
            }
            throw new FormatException("Invalid double value: " + Convert.ToString(val, CultureInfo.InvariantCulture));
        }

        private static OverlapPoint ParsePoint(List<object> arr)
        {
            return new OverlapPoint(ToDouble(arr[0]), ToDouble(arr[1]));
        }

        private static List<OverlapPoint> ParsePointList(List<object> arr)
        {
            List<OverlapPoint> list = new List<OverlapPoint>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                list.Add(ParsePoint((List<object>)arr[i]));
            }
            return list;
        }

        private static List<double> ParseDoubleList(List<object> arr)
        {
            List<double> list = new List<double>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                list.Add(ToDouble(arr[i]));
            }
            return list;
        }

        private static List<object> PointToList(OverlapPoint p)
        {
            return new List<object>(new object[] { p.X, p.Y });
        }

        private static List<object> ToObjList(List<string> src)
        {
            List<object> dst = new List<object>(src.Count);
            for (int i = 0; i < src.Count; i++)
            {
                dst.Add(src[i]);
            }
            return dst;
        }
    }
}
