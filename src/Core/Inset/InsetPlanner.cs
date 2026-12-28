using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PureCS.Core.Inset
{
    /// <summary>
    /// Strict 1:1 C# 2.0 port of pure planning, parsing, filtering, verification,
    /// and curve-fallback math from V2 src/autoinset.py, src/autoinset_cad.py,
    /// and src/autoinset_lisp.py. Zero AutoCAD dependency.
    /// </summary>
    public static class InsetPlanner
    {
        private static readonly Regex ApplyOkRegex = new Regex(@"\bok=(-?\d+)", RegexOptions.Compiled);
        private static readonly Regex ApplyBadRegex = new Regex(@"\bbad=(-?\d+)", RegexOptions.Compiled);
        private static readonly char[] WhitespaceChars = new char[] { ' ', '\t', '\r', '\n', '\v', '\f' };

        // V2 Source: src/autoinset_lisp.py:14-17 (normalize_scope)
        public static string NormalizeScope(string scope)
        {
            return InsetConstants.SCOPE_SELECTED;
        }

        // V2 Source: src/autoinset.py:372-375 (color_name)
        public static string ColorName(int c)
        {
            switch (c)
            {
                case 1: return "红";
                case 2: return "黄";
                case 3: return "绿";
                case 4: return "青";
                case 5: return "蓝";
                case 6: return "洋红";
                case 7: return "白";
                case 8: return "灰";
                case 9: return "浅灰";
                case 250: return "深灰";
                default: return "索引色";
            }
        }

        // V2 Source: src/autoinset.py:107-186 (plan)
        public static InsetPlanResult Plan(List<List<InsetPieceItem>> pieces, List<InsetObject> objs, double dist, int toColor)
        {
            InsetPlanResult result = new InsetPlanResult();
            for (int pi = 0; pi < pieces.Count; pi++)
            {
                List<InsetPieceItem> items = pieces[pi];
                InsetObject head = objs[items[0].Index];
                InsetPlanRow row = new InsetPlanRow(pi + 1, head, items.Count);
                for (int ii = 0; ii < items.Count; ii++)
                {
                    int i = items[ii].Index;
                    int lvl = items[ii].Level;
                    InsetObject o = objs[i];
                    int want = (lvl % 2 != 0) ? 1 : -1;
                    string tag = want < 0 ? "内缩" : "外扩";

                    if (o.Area <= 1e-6)
                    {
                        string why = "面积约 0（退化图形），不处理";
                        result.Skips.Add(new InsetSkip(o, why));
                        row.Items.Add(new InsetPlanRowItem(o, lvl, tag, why));
                        continue;
                    }

                    if (InsetGeometry.IsFrameEntity(o) || o.IsFrame)
                    {
                        double areaM2 = o.Area / 1.0e6;
                        string why;
                        if (areaM2 >= 100.0)
                        {
                            why = string.Format(CultureInfo.InvariantCulture, "面积 {0:F0} 平方米的矩形框，按图框线跳过", areaM2);
                        }
                        else
                        {
                            why = string.Format(CultureInfo.InvariantCulture, "面积 {0:F1} 平方米的分区矩形框，按图框线跳过", areaM2);
                        }
                        result.Skips.Add(new InsetSkip(o, why));
                        row.Items.Add(new InsetPlanRowItem(o, lvl, tag, why));
                        continue;
                    }

                    if ((o.LayFlag & 5) != 0)
                    {
                        string why = string.Format(
                            CultureInfo.InvariantCulture,
                            "图层「{0}」被{1}",
                            o.Layer,
                            (o.LayFlag & 4) != 0 ? "锁定" : "冻结");
                        result.Skips.Add(new InsetSkip(o, why));
                        row.Items.Add(new InsetPlanRowItem(o, lvl, tag, why));
                        continue;
                    }

                    if (o.Type == "C")
                    {
                        double nr = o.R + want * dist;
                        if (nr <= 0.5)
                        {
                            string why = string.Format(CultureInfo.InvariantCulture, "半径只有 {0:F3}，再缩 {1:F1} 就没了", o.R, dist);
                            result.Skips.Add(new InsetSkip(o, why));
                            row.Items.Add(new InsetPlanRowItem(o, lvl, tag, why));
                            continue;
                        }
                        InsetAction act = new InsetAction();
                        act.Act = "R";
                        act.Handle = o.Handle;
                        act.Value = nr;
                        act.Obj = o;
                        act.Want = want;
                        act.Level = lvl;
                        result.Actions.Add(act);
                        row.Items.Add(new InsetPlanRowItem(
                            o, lvl, tag,
                            string.Format(CultureInfo.InvariantCulture, "半径 {0:F3} → {1:F3}", o.R, nr)));
                    }
                    else
                    {
                        if (want < 0 && o.HasBbox)
                        {
                            double bw = Math.Abs(o.Bbox.MaxX - o.Bbox.MinX);
                            double bh = Math.Abs(o.Bbox.MaxY - o.Bbox.MinY);
                            if (Math.Min(bw, bh) <= 2.0 * dist + 0.5)
                            {
                                string why = string.Format(
                                    CultureInfo.InvariantCulture,
                                    "尺寸过小（{0:F1}×{1:F1}），内缩 {2:F1} mm 会消失，跳过",
                                    bw, bh, dist);
                                result.Skips.Add(new InsetSkip(o, why));
                                row.Items.Add(new InsetPlanRowItem(o, lvl, tag, why));
                                continue;
                            }
                            if (o.Points != null && o.Points.Count >= 2)
                            {
                                double perim = InsetPrimitiveMath.PolylinePerimeter(o.Points, o.Bulges, true);
                                double area = Math.Abs(o.Area);
                                if (perim > 1e-6 &&
                                    Math.Min(bw, bh) <= Math.Max(60.0, 20.0 * dist) &&
                                    (2.0 * area / perim) <= dist)
                                {
                                    double eqW = 2.0 * area / perim;
                                    string why = string.Format(
                                        CultureInfo.InvariantCulture,
                                        "细笔画/壁厚过薄（等效宽 {0:F1} mm），内缩 {1:F1} mm 会自交消失，跳过",
                                        eqW, dist);
                                    result.Skips.Add(new InsetSkip(o, why));
                                    row.Items.Add(new InsetPlanRowItem(o, lvl, tag, why));
                                    continue;
                                }
                            }
                        }

                        double hint = 0.0;
                        if (o.Points != null && o.Points.Count >= 2)
                        {
                            double sa = InsetPrimitiveMath.SignedArea(o.Points, o.Bulges);
                            if (sa > 0.0)
                            {
                                hint = 1.0 * want;
                            }
                            else if (sa < 0.0)
                            {
                                hint = -1.0 * want;
                            }
                        }
                        if (hint == 0.0)
                        {
                            hint = -1.0 * want;
                        }

                        InsetAction act = new InsetAction();
                        act.Act = "O";
                        act.Handle = o.Handle;
                        act.Value = hint * dist;
                        act.Obj = o;
                        act.Want = want;
                        act.Level = lvl;
                        result.Actions.Add(act);
                        row.Items.Add(new InsetPlanRowItem(
                            o, lvl, tag,
                            string.Format(CultureInfo.InvariantCulture, "偏移 {0:+0.0;-0.0;+0.0} mm（结果再按面积校正方向）", hint * dist)));
                    }
                }
                result.Rows.Add(row);
            }
            // Keep unused parameter parity with V2 plan(pieces, objs, dist, to_color)
            if (toColor < -1000000)
            {
                return result;
            }
            return result;
        }

        // V2 Source: src/autoinset.py:195-229 (_parse_apply_output)
        public static InsetApplyOutput ParseApplyOutput(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return null;
            }
            string doneLine = null;
            Dictionary<string, List<InsetCreatedItem>> items = new Dictionary<string, List<InsetCreatedItem>>(StringComparer.Ordinal);
            string[] lines = SplitLines(s);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0)
                {
                    continue;
                }
                if (ln.StartsWith("DONE", StringComparison.Ordinal))
                {
                    doneLine = ln;
                }
                else if (ln.StartsWith("ITEM|", StringComparison.Ordinal))
                {
                    string[] parts = ln.Split(new char[] { '|' }, 4);
                    if (parts.Length == 4)
                    {
                        string srcH = parts[1].Trim();
                        List<InsetCreatedItem> made = new List<InsetCreatedItem>();
                        string[] pairs = parts[3].Split(',');
                        for (int p = 0; p < pairs.Length; p++)
                        {
                            string pair = pairs[p];
                            int colon = pair.IndexOf(':');
                            if (colon < 0)
                            {
                                continue;
                            }
                            string nh = pair.Substring(0, colon).Trim();
                            string naStr = pair.Substring(colon + 1);
                            double na;
                            if (double.TryParse(naStr.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out na))
                            {
                                made.Add(new InsetCreatedItem(nh, na));
                            }
                        }
                        items[srcH] = made;
                    }
                }
            }
            if (doneLine == null)
            {
                return null;
            }
            Match mOk = ApplyOkRegex.Match(doneLine);
            Match mBad = ApplyBadRegex.Match(doneLine);
            int msgIdx = doneLine.IndexOf(" msg=", StringComparison.Ordinal);
            string msg = msgIdx >= 0 ? doneLine.Substring(msgIdx + 5).Trim('|') : "";
            InsetApplyOutput output = new InsetApplyOutput();
            output.Ok = mOk.Success ? int.Parse(mOk.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            output.Bad = mBad.Success ? int.Parse(mBad.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            output.Message = msg;
            output.Items = items;
            return output;
        }

        // V2 Source: src/autoinset.py:237-244 (apply_actions task file format)
        public static List<string> BuildActionTaskLines(List<InsetAction> acts)
        {
            List<string> lines = new List<string>(acts.Count);
            for (int i = 0; i < acts.Count; i++)
            {
                InsetAction a = acts[i];
                if (a.Act == "R")
                {
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "R|{0}|{1:F6}", a.Handle, a.Value));
                }
                else
                {
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "O|{0}|{1:F6}|{2}", a.Handle, a.Value, a.Want));
                }
            }
            return lines;
        }

        // V2 Source: src/autoinset.py:258-287 (_verify_from_apply_items)
        public static InsetVerifyResult VerifyFromApplyItems(
            List<List<InsetPieceItem>> beforePieces,
            List<InsetObject> objs0,
            Dictionary<string, bool> actHands,
            Dictionary<string, List<InsetCreatedItem>> itemMap)
        {
            InsetVerifyResult res = new InsetVerifyResult();
            res.HasCount = true;
            for (int a = 0; a < beforePieces.Count; a++)
            {
                List<InsetPieceItem> items1 = beforePieces[a];
                bool anyAct = false;
                for (int k = 0; k < items1.Count; k++)
                {
                    if (actHands.ContainsKey(objs0[items1[k].Index].Handle))
                    {
                        anyAct = true;
                        break;
                    }
                }
                if (!anyAct)
                {
                    continue;
                }
                res.NCheck += 1;
                List<string> bad = new List<string>();
                for (int k = 0; k < items1.Count; k++)
                {
                    int i1 = items1[k].Index;
                    int lvl = items1[k].Level;
                    string h1 = objs0[i1].Handle;
                    if (!actHands.ContainsKey(h1))
                    {
                        continue;
                    }
                    List<InsetCreatedItem> created;
                    if (!itemMap.TryGetValue(h1, out created) || created == null || created.Count == 0)
                    {
                        bad.Add(string.Format(CultureInfo.InvariantCulture, "未生成新图形（{0}）", h1));
                        continue;
                    }
                    double a1 = objs0[i1].Area;
                    double a2 = 0.0;
                    for (int m = 0; m < created.Count; m++)
                    {
                        a2 += created[m].Area;
                    }
                    if (lvl % 2 != 0)
                    {
                        if (!(a2 > a1 + 1e-6))
                        {
                            bad.Add(string.Format(CultureInfo.InvariantCulture, "内圈面积没变大（{0:F1} → {1:F1}）", a1, a2));
                        }
                    }
                    else
                    {
                        if (!(a2 < a1 - 1e-6))
                        {
                            bad.Add(string.Format(CultureInfo.InvariantCulture, "外圈面积没变小（{0:F1} → {1:F1}）", a1, a2));
                        }
                    }
                }
                if (bad.Count > 0)
                {
                    res.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "件 {0}（{1}）：{2}",
                        a + 1,
                        objs0[items1[0].Index].Handle,
                        string.Join("；", bad.ToArray())));
                }
                else
                {
                    res.NPass += 1;
                }
            }
            return res;
        }

        // V2 Source: src/autoinset.py:290-350 (verify fallback export comparison)
        public static InsetVerifyResult VerifyFromExport(
            List<List<InsetPieceItem>> beforePieces,
            List<InsetObject> objs0,
            double dist,
            Dictionary<string, bool> actHands,
            List<InsetObject> after)
        {
            InsetVerifyResult res = new InsetVerifyResult();
            if (after == null)
            {
                res.HasCount = false;
                res.Problems.Add("核对时读不到图纸数据（导出超时）");
                return res;
            }
            res.HasCount = true;
            List<List<InsetPieceItem>> pieces2 = InsetGeometry.BuildPieces(after);
            InsetPoint[] k1 = ComputePieceCenters(beforePieces, objs0);
            InsetPoint[] k2 = ComputePieceCenters(pieces2, after);
            double tol = Math.Max(5.0, dist * 3.0);
            bool[] used = new bool[pieces2.Count];
            for (int a = 0; a < beforePieces.Count; a++)
            {
                List<InsetPieceItem> items1 = beforePieces[a];
                bool anyAct = false;
                for (int k = 0; k < items1.Count; k++)
                {
                    if (actHands.ContainsKey(objs0[items1[k].Index].Handle))
                    {
                        anyAct = true;
                        break;
                    }
                }
                if (!anyAct)
                {
                    continue;
                }
                res.NCheck += 1;
                int best = -1;
                double bd = 1e18;
                for (int b = 0; b < pieces2.Count; b++)
                {
                    if (used[b])
                    {
                        continue;
                    }
                    double d = InsetPrimitiveMath.Hypot(k1[a].X - k2[b].X, k1[a].Y - k2[b].Y);
                    if (d < bd)
                    {
                        best = b;
                        bd = d;
                    }
                }
                if (best < 0 || bd > tol)
                {
                    res.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "件 {0}：处理后在图上找不到对应的新图形（中心偏 {1:F1} mm）",
                        a + 1,
                        best >= 0 ? bd : -1.0));
                    continue;
                }
                used[best] = true;
                List<InsetPieceItem> items2 = pieces2[best];
                if (items2.Count != items1.Count)
                {
                    res.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "件 {0}：轮廓数 {1} → {2}，数量对不上",
                        a + 1, items1.Count, items2.Count));
                    continue;
                }
                List<string> bad = new List<string>();
                for (int k = 0; k < items1.Count; k++)
                {
                    int i1 = items1[k].Index;
                    int lvl = items1[k].Level;
                    int i2 = items2[k].Index;
                    double a1 = objs0[i1].Area;
                    double a2 = after[i2].Area;
                    if (lvl % 2 != 0)
                    {
                        if (!(a2 > a1 + 1e-6))
                        {
                            bad.Add(string.Format(CultureInfo.InvariantCulture, "内圈面积没变大（{0:F1} → {1:F1}）", a1, a2));
                        }
                    }
                    else
                    {
                        if (!(a2 < a1 - 1e-6))
                        {
                            bad.Add(string.Format(CultureInfo.InvariantCulture, "外圈面积没变小（{0:F1} → {1:F1}）", a1, a2));
                        }
                    }
                }
                if (bad.Count > 0)
                {
                    res.Problems.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "件 {0}（{1}）：{2}",
                        a + 1,
                        objs0[items1[0].Index].Handle,
                        string.Join("；", bad.ToArray())));
                }
                else
                {
                    res.NPass += 1;
                }
            }
            return res;
        }

        private static InsetPoint[] ComputePieceCenters(List<List<InsetPieceItem>> pieces, List<InsetObject> objs)
        {
            InsetPoint[] ks = new InsetPoint[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
            {
                InsetObject o = objs[pieces[i][0].Index];
                InsetBox bb = InsetGeometry.ObjBbox(o);
                ks[i] = new InsetPoint((bb.MinX + bb.MaxX) / 2.0, (bb.MinY + bb.MaxY) / 2.0);
            }
            return ks;
        }

        // V2 Source: src/autoinset_cad.py:252-258 (_parse_eff_tc)
        public static bool TryParseEffTc(string token, out int eff, out int tc)
        {
            eff = 0;
            tc = 0;
            if (token == null)
            {
                return false;
            }
            int colon = token.IndexOf(':');
            if (colon >= 0)
            {
                string effS = token.Substring(0, colon).Trim();
                string tcS = token.Substring(colon + 1).Trim();
                int parsedEff;
                int parsedTc;
                if (!int.TryParse(effS, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedEff) ||
                    !int.TryParse(tcS, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTc))
                {
                    return false;
                }
                eff = parsedEff;
                tc = parsedTc > 0 ? parsedTc : 0;
                return true;
            }
            int single;
            if (!int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out single))
            {
                return false;
            }
            eff = single;
            tc = 0;
            return true;
        }

        // V2 Source: src/autoinset_cad.py:261-268 (_color_token)
        public static InsetColorToken ColorToken(InsetObject obj, string key)
        {
            int c = (key == "raw") ? obj.RawColor : obj.EffColor;
            int tc = obj.TrueColor > 0 ? obj.TrueColor : 0;
            if (c == 7 && tc == 16777215)
            {
                tc = 0;
            }
            if (tc > 0)
            {
                return new InsetColorToken(c, tc);
            }
            return new InsetColorToken(c, 0);
        }

        // V2 Source: src/autoinset_cad.py:271-278 (_color_label)
        public static string ColorLabel(InsetColorToken tok)
        {
            if (tok.TrueColor > 0)
            {
                int tc = tok.TrueColor;
                int r = (tc >> 16) & 255;
                int g = (tc >> 8) & 255;
                int b = tc & 255;
                return string.Format(CultureInfo.InvariantCulture, "{0}/RGB({1},{2},{3})", tok.Color, r, g, b);
            }
            return tok.Color.ToString(CultureInfo.InvariantCulture);
        }

        // V2 Source: src/autoinset_cad.py:281-303 (_parse_refs_and_scope)
        public static InsetRefsAndScopeResult ParseRefsAndScope(string s)
        {
            InsetRefsAndScopeResult res = new InsetRefsAndScopeResult();
            if (string.IsNullOrEmpty(s))
            {
                return res;
            }
            string[] lines = SplitLines(s);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                string stripped = ln.Trim();
                if (stripped.Length == 0)
                {
                    continue;
                }
                if (stripped.StartsWith("SCOPE ", StringComparison.Ordinal))
                {
                    string h = stripped.Substring(6).Trim().ToUpperInvariant();
                    if (h.Length > 0)
                    {
                        res.ScopeHandles[h] = true;
                    }
                    continue;
                }
                string[] w = SplitMax(ln, 5);
                if (w.Length < 5)
                {
                    continue;
                }
                int rawC;
                int effC;
                int tcC;
                if (!int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out rawC))
                {
                    continue;
                }
                if (!TryParseEffTc(w[2], out effC, out tcC))
                {
                    continue;
                }
                InsetRefObject rf = new InsetRefObject();
                rf.Handle = w[0];
                rf.RawColor = rawC;
                rf.EffColor = effC;
                rf.TrueColor = tcC;
                rf.Type = w[3];
                rf.Layer = w[4];
                res.Refs.Add(rf);
            }
            return res;
        }

        // V2 Source: src/autoinset_cad.py:306-309 (_parse_refs)
        public static List<InsetRefObject> ParseRefs(string s)
        {
            return ParseRefsAndScope(s).Refs;
        }

        // V2 Source: src/autoinset_cad.py:424-506 (export_objs parser & post-clean)
        public static List<InsetObject> ParseExportText(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return null;
            }
            List<InsetObject> objs = new List<InsetObject>();
            InsetObject cur = null;
            string[] lines = SplitLines(s);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] w = lines[i].Split(WhitespaceChars, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0)
                {
                    continue;
                }
                if (w[0] == "C" && w.Length >= 9)
                {
                    int rawC;
                    int effC;
                    int tcC;
                    int layFlag;
                    if (!int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out rawC))
                    {
                        continue;
                    }
                    if (!TryParseEffTc(w[3], out effC, out tcC))
                    {
                        continue;
                    }
                    double? cx = InsetPrimitiveMath.FiniteOrNone(w[4]);
                    double? cy = InsetPrimitiveMath.FiniteOrNone(w[5]);
                    double? r = InsetPrimitiveMath.FiniteOrNone(w[6]);
                    if (!cx.HasValue || !cy.HasValue || !r.HasValue)
                    {
                        continue;
                    }
                    if (!int.TryParse(w[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out layFlag))
                    {
                        continue;
                    }
                    cur = null;
                    InsetObject obj = new InsetObject();
                    obj.Handle = w[1];
                    obj.RawColor = rawC;
                    obj.EffColor = effC;
                    obj.TrueColor = tcC;
                    obj.Type = "C";
                    obj.Cx = cx.Value;
                    obj.Cy = cy.Value;
                    obj.R = r.Value;
                    obj.HasBbox = true;
                    obj.Bbox = new InsetBox(cx.Value - r.Value, cy.Value - r.Value, cx.Value + r.Value, cy.Value + r.Value);
                    obj.Area = Math.PI * r.Value * r.Value;
                    obj.LayFlag = layFlag;
                    obj.Layer = JoinRange(w, 8);
                    obj.HasCenter = true;
                    obj.Center = new InsetPoint(cx.Value, cy.Value);
                    objs.Add(obj);
                }
                else if (w[0] == "P" && w.Length >= 10)
                {
                    int rawC;
                    int effC;
                    int tcC;
                    int layFlag;
                    if (!int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out rawC))
                    {
                        continue;
                    }
                    if (!TryParseEffTc(w[3], out effC, out tcC))
                    {
                        continue;
                    }
                    double? x0 = InsetPrimitiveMath.FiniteOrNone(w[4]);
                    double? y0 = InsetPrimitiveMath.FiniteOrNone(w[5]);
                    double? x1 = InsetPrimitiveMath.FiniteOrNone(w[6]);
                    double? y1 = InsetPrimitiveMath.FiniteOrNone(w[7]);
                    double? area = InsetPrimitiveMath.FiniteOrNone(w[8]);
                    if (!int.TryParse(w[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out layFlag))
                    {
                        continue;
                    }
                    if (!x0.HasValue || !y0.HasValue || !x1.HasValue || !y1.HasValue || !area.HasValue)
                    {
                        continue;
                    }
                    int nv = 0;
                    if (w.Length > 10)
                    {
                        int parsedNv;
                        if (int.TryParse(w[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedNv))
                        {
                            nv = parsedNv;
                        }
                    }
                    cur = new InsetObject();
                    cur.Handle = w[1];
                    cur.RawColor = rawC;
                    cur.EffColor = effC;
                    cur.TrueColor = tcC;
                    cur.Type = "P";
                    cur.HasBbox = true;
                    cur.Bbox = new InsetBox(
                        Math.Min(x0.Value, x1.Value),
                        Math.Min(y0.Value, y1.Value),
                        Math.Max(x0.Value, x1.Value),
                        Math.Max(y0.Value, y1.Value));
                    cur.Area = area.Value;
                    cur.LayFlag = layFlag;
                    cur.HasCenter = true;
                    cur.Center = new InsetPoint((x0.Value + x1.Value) / 2.0, (y0.Value + y1.Value) / 2.0);
                    cur.Points = new List<InsetPoint>();
                    cur.Bulges = new List<double>();
                    cur.VertexCount = nv;
                    cur.Layer = w.Length > 11 ? JoinRange(w, 11) : "";
                    objs.Add(cur);
                }
                else if (w[0] == "V" && cur != null && w.Length >= 4)
                {
                    double? vx = InsetPrimitiveMath.FiniteOrNone(w[1]);
                    double? vy = InsetPrimitiveMath.FiniteOrNone(w[2]);
                    double? bl = InsetPrimitiveMath.FiniteOrNone(w[3]);
                    if (!vx.HasValue || !vy.HasValue || !bl.HasValue)
                    {
                        if (objs.Count > 0 && object.ReferenceEquals(objs[objs.Count - 1], cur))
                        {
                            objs.RemoveAt(objs.Count - 1);
                        }
                        cur = null;
                    }
                    else
                    {
                        cur.Points.Add(new InsetPoint(vx.Value, vy.Value));
                        cur.Bulges.Add(bl.Value);
                    }
                }
            }

            for (int i = 0; i < objs.Count; i++)
            {
                InsetObject o = objs[i];
                if (o.Type == "P" && o.Points != null && o.Points.Count >= 3)
                {
                    InsetCleanResult cleaned = InsetPrimitiveMath.CleanPolylineVertices(o.Points, o.Bulges, true, 0.05);
                    o.Points = cleaned.Points;
                    o.Bulges = cleaned.Bulges;
                    o.VertexCount = cleaned.Points.Count;
                }
                if (o.Type == "P" && o.Area <= 1.0e-6 && o.Points != null && o.Points.Count >= 3)
                {
                    o.Area = Math.Abs(InsetPrimitiveMath.SignedArea(o.Points, o.Bulges));
                }
            }
            return objs;
        }

        // V2 Source: src/autoinset_cad.py:509-574 (filter_candidate_objs)
        public static InsetFilterResult FilterCandidateObjs(
            List<InsetObject> objsAll,
            List<InsetColorToken> targets,
            string key,
            List<InsetRefObject> refs,
            string insetLayer,
            string cleanLayer,
            string scope,
            Dictionary<string, bool> scopeHandles)
        {
            string effScope = scope == null ? InsetConstants.SCOPE_ALL_SAME_COLOR : NormalizeScope(scope);
            string targetLayer = (insetLayer ?? "").Trim();
            if (targetLayer.Length == 0)
            {
                targetLayer = InsetConstants.INSET_LAYER;
            }
            string targetClean = cleanLayer == null ? InsetConstants.CLEAN_LAYER : cleanLayer.Trim();

            InsetFilterResult res = new InsetFilterResult();
            Dictionary<string, bool> targetSet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    InsetColorToken tok = new InsetColorToken(targets[i].Color, targets[i].TrueColor);
                    string ks = tok.ToKeyString();
                    if (!targetSet.ContainsKey(ks))
                    {
                        targetSet[ks] = true;
                        res.NormTargets.Add(tok);
                    }
                }
            }

            Dictionary<string, bool> pickedLayers = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (refs != null)
            {
                for (int i = 0; i < refs.Count; i++)
                {
                    string ly = (refs[i].Layer ?? "").Trim().ToUpperInvariant();
                    pickedLayers[ly] = true;
                }
            }
            string tlUp = targetLayer.ToUpperInvariant();
            string tcUp = targetClean.ToUpperInvariant();
            bool skipInset = tlUp.Length > 0 && !pickedLayers.ContainsKey(tlUp);
            bool skipClean = tcUp.Length > 0 && !pickedLayers.ContainsKey(tcUp);

            Dictionary<string, bool> selectedHandles = null;
            if (effScope == InsetConstants.SCOPE_SELECTED)
            {
                selectedHandles = new Dictionary<string, bool>(StringComparer.Ordinal);
                if (scopeHandles != null)
                {
                    foreach (string h in scopeHandles.Keys)
                    {
                        string uh = (h ?? "").Trim().ToUpperInvariant();
                        if (uh.Length > 0)
                        {
                            selectedHandles[uh] = true;
                        }
                    }
                }
                else if (refs != null)
                {
                    for (int i = 0; i < refs.Count; i++)
                    {
                        string uh = (refs[i].Handle ?? "").Trim().ToUpperInvariant();
                        if (uh.Length > 0)
                        {
                            selectedHandles[uh] = true;
                        }
                    }
                }
            }

            List<InsetObject> keepRaw = new List<InsetObject>();
            int nSkippedClean = 0;
            if (objsAll != null)
            {
                for (int i = 0; i < objsAll.Count; i++)
                {
                    InsetObject o = objsAll[i];
                    if (effScope == InsetConstants.SCOPE_SELECTED)
                    {
                        string oh = (o.Handle ?? "").Trim().ToUpperInvariant();
                        if (!selectedHandles.ContainsKey(oh))
                        {
                            continue;
                        }
                    }
                    string lyUp = (o.Layer ?? "").Trim().ToUpperInvariant();
                    if (skipClean && lyUp == tcUp)
                    {
                        nSkippedClean += 1;
                        continue;
                    }
                    InsetColorToken ct = ColorToken(o, key);
                    if (targetSet.ContainsKey(ct.ToKeyString()))
                    {
                        keepRaw.Add(o);
                    }
                }
            }

            if (skipInset)
            {
                for (int i = 0; i < keepRaw.Count; i++)
                {
                    InsetObject o = keepRaw[i];
                    if ((o.Layer ?? "").Trim().ToUpperInvariant() != tlUp)
                    {
                        res.Keep.Add(o);
                    }
                }
                res.SkippedInset = keepRaw.Count - res.Keep.Count;
            }
            else
            {
                res.Keep = keepRaw;
                res.SkippedInset = 0;
            }
            res.SkippedClean = nSkippedClean;
            return res;
        }

        // V2 Source: src/autoinset_lisp.py:412-459 (ad:prep-wk pseudo-closed tail vertex cleanup)
        public static InsetCleanResult CleanPseudoClosedTailVertices(List<InsetPoint> pts, List<double> bulges)
        {
            List<InsetPoint> outPts = pts == null ? new List<InsetPoint>() : new List<InsetPoint>(pts);
            int n = outPts.Count;
            List<double> outBul = new List<double>(n);
            int srcBul = bulges == null ? 0 : bulges.Count;
            for (int i = 0; i < n; i++)
            {
                outBul.Add(i < srcBul ? bulges[i] : 0.0);
            }
            if (n >= 3)
            {
                InsetPoint p0 = outPts[0];
                while (n >= 3)
                {
                    InsetPoint pn = outPts[n - 1];
                    double bn = outBul[n - 1];
                    if (InsetPrimitiveMath.Dist(p0, pn) <= InsetConstants.PSEUDO_CLOSED_DIST_TOL &&
                        Math.Abs(bn) <= InsetConstants.PSEUDO_CLOSED_BULGE_TOL)
                    {
                        outPts.RemoveAt(n - 1);
                        outBul.RemoveAt(n - 1);
                        n -= 1;
                    }
                    else
                    {
                        break;
                    }
                }
            }
            return new InsetCleanResult(outPts, outBul);
        }

        // V2 Source: src/autoinset_lisp.py:329-349,463-503 (ad:curve->lwpoly uniform param sampling)
        public static List<InsetPoint> DiscretizeCircularArcByParam(
            double cx, double cy, double r, double startAngle, double endAngle, int nseg)
        {
            if (nseg <= 0)
            {
                nseg = InsetConstants.CURVE_FALLBACK_SEGMENTS;
            }
            List<InsetPoint> pts = new List<InsetPoint>(nseg);
            if (!(endAngle > startAngle))
            {
                return pts;
            }
            double step = (endAngle - startAngle) / nseg;
            for (int i = 0; i < nseg; i++)
            {
                double ang = startAngle + step * i;
                pts.Add(new InsetPoint(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang)));
            }
            return pts;
        }

        // V2 Source: src/autoinset_lisp.py:329-349,463-503 (ad:curve->lwpoly ellipse sampling; default 128)
        public static List<InsetPoint> DiscretizeEllipse(
            double cx, double cy, double majorX, double majorY, double radiusRatio,
            double startParam, double endParam, int nseg)
        {
            if (nseg <= 0)
            {
                nseg = InsetConstants.CURVE_FALLBACK_SEGMENTS;
            }
            List<InsetPoint> pts = new List<InsetPoint>(nseg);
            if (!(endParam > startParam))
            {
                return pts;
            }
            double minorX = -majorY * radiusRatio;
            double minorY = majorX * radiusRatio;

            int tableN = Math.Max(1024, nseg * 16);
            double[] cumLen = new double[tableN + 1];
            double[] paramsTable = new double[tableN + 1];
            double dt = (endParam - startParam) / tableN;
            double prevX = cx + majorX * Math.Cos(startParam) + minorX * Math.Sin(startParam);
            double prevY = cy + majorY * Math.Cos(startParam) + minorY * Math.Sin(startParam);
            cumLen[0] = 0.0;
            paramsTable[0] = startParam;
            for (int i = 1; i <= tableN; i++)
            {
                double t = startParam + dt * i;
                double px = cx + majorX * Math.Cos(t) + minorX * Math.Sin(t);
                double py = cy + majorY * Math.Cos(t) + minorY * Math.Sin(t);
                cumLen[i] = cumLen[i - 1] + InsetPrimitiveMath.Hypot(px - prevX, py - prevY);
                paramsTable[i] = t;
                prevX = px;
                prevY = py;
            }
            double totalLen = cumLen[tableN];
            if (totalLen > 1e-4)
            {
                int cursor = 0;
                for (int i = 0; i < nseg; i++)
                {
                    double targetDist = totalLen * ((double)i / (double)nseg);
                    while (cursor < tableN - 1 && cumLen[cursor + 1] < targetDist)
                    {
                        cursor += 1;
                    }
                    double segLen = cumLen[cursor + 1] - cumLen[cursor];
                    double frac = segLen > 0.0 ? (targetDist - cumLen[cursor]) / segLen : 0.0;
                    double t = paramsTable[cursor] + frac * (paramsTable[cursor + 1] - paramsTable[cursor]);
                    pts.Add(new InsetPoint(
                        cx + majorX * Math.Cos(t) + minorX * Math.Sin(t),
                        cy + majorY * Math.Cos(t) + minorY * Math.Sin(t)));
                }
            }
            else
            {
                double step = (endParam - startParam) / nseg;
                for (int i = 0; i < nseg; i++)
                {
                    double t = startParam + step * i;
                    pts.Add(new InsetPoint(
                        cx + majorX * Math.Cos(t) + minorX * Math.Sin(t),
                        cy + majorY * Math.Cos(t) + minorY * Math.Sin(t)));
                }
            }
            return pts;
        }

        // V2 Source: src/autoinset_lisp.py:505-565 (ad:try-dir area validation)
        public static bool ValidateOffsetResult(
            double originalArea, List<double> candidateAreas, int want,
            out double keptTotalArea, out int keptCount, out int droppedCount)
        {
            keptTotalArea = 0.0;
            keptCount = 0;
            droppedCount = 0;
            if (candidateAreas == null || candidateAreas.Count == 0)
            {
                return false;
            }
            for (int i = 0; i < candidateAreas.Count; i++)
            {
                double xa = candidateAreas[i];
                if (!double.IsNaN(xa) && !double.IsInfinity(xa) && xa > InsetConstants.MIN_VALID_AREA)
                {
                    keptTotalArea += xa;
                    keptCount += 1;
                }
                else
                {
                    droppedCount += 1;
                }
            }
            if (keptCount <= 0)
            {
                return false;
            }
            return (want == 1 && keptTotalArea > originalArea) ||
                   (want == -1 && keptTotalArea < originalArea);
        }

        // V2 Source: src/autoinset_lisp.py:567-591 (ad:try +d / -d fallback)
        public static InsetOffsetDirectionResult SelectOffsetDirection(
            double originalArea, double firstOffset, List<double> firstAreas, List<double> secondAreas, int want)
        {
            InsetOffsetDirectionResult res = new InsetOffsetDirectionResult();
            double totA;
            int kept;
            int dropped;
            if (ValidateOffsetResult(originalArea, firstAreas, want, out totA, out kept, out dropped))
            {
                res.Success = true;
                res.SelectedOffset = firstOffset;
                res.SelectedTotalArea = totA;
                res.KeptCount = kept;
                res.DroppedCount = dropped;
                res.UsedFallbackDirection = false;
                return res;
            }
            if (ValidateOffsetResult(originalArea, secondAreas, want, out totA, out kept, out dropped))
            {
                res.Success = true;
                res.SelectedOffset = -firstOffset;
                res.SelectedTotalArea = totA;
                res.KeptCount = kept;
                res.DroppedCount = dropped;
                res.UsedFallbackDirection = true;
                return res;
            }
            res.Success = false;
            res.SelectedOffset = 0.0;
            res.SelectedTotalArea = 0.0;
            res.KeptCount = 0;
            res.DroppedCount = 0;
            res.UsedFallbackDirection = false;
            return res;
        }

        private static string[] SplitLines(string s)
        {
            return s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        private static string[] SplitMax(string line, int maxParts)
        {
            List<string> parts = new List<string>(maxParts);
            int len = line.Length;
            int idx = 0;
            while (idx < len && parts.Count < maxParts - 1)
            {
                while (idx < len && char.IsWhiteSpace(line[idx]))
                {
                    idx += 1;
                }
                if (idx >= len)
                {
                    break;
                }
                int start = idx;
                while (idx < len && !char.IsWhiteSpace(line[idx]))
                {
                    idx += 1;
                }
                parts.Add(line.Substring(start, idx - start));
            }
            if (parts.Count == maxParts - 1)
            {
                while (idx < len && char.IsWhiteSpace(line[idx]))
                {
                    idx += 1;
                }
                if (idx < len)
                {
                    parts.Add(line.Substring(idx));
                }
            }
            return parts.ToArray();
        }

        private static string JoinRange(string[] arr, int startIndex)
        {
            if (startIndex >= arr.Length)
            {
                return "";
            }
            if (startIndex == arr.Length - 1)
            {
                return arr[startIndex];
            }
            string[] slice = new string[arr.Length - startIndex];
            Array.Copy(arr, startIndex, slice, 0, slice.Length);
            return string.Join(" ", slice);
        }
    }
}
