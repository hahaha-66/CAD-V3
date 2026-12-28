using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Dimension;

internal static class DimensionCompareRunner
{
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: DimensionCompareRunner.exe <in.tsv> <out.tsv>");
            return 2;
        }
        string inPath = args[0];
        string outPath = args[1];

        string[] lines = File.ReadAllLines(inPath, Encoding.UTF8);
        StringBuilder sb = new StringBuilder();
        try
        {
            RunAll(lines, sb);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetType().FullName + ": " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return 1;
        }
        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
        return 0;
    }

    private static void RunAll(string[] lines, StringBuilder sb)
    {

        int idx = 0;
        while (idx < lines.Length)
        {
            string line = lines[idx++];
            if (line.Length == 0)
            {
                continue;
            }
            string[] parts = line.Split('\t');
            string tag = parts[0];
            if (tag == "ROUND")
            {
                string caseName = parts[1];
                object val = DecodeObj(parts[2]);
                object dec = DecodeObj(parts[3]);
                string res = DimensionCore.RoundedText(val, dec);
                sb.Append("ROUND\t").Append(caseName).Append('\t').Append(Enc(res)).Append('\n');
            }
            else if (tag == "STYLE")
            {
                string caseName = parts[1];
                DimensionOptions opts = DecodeOptions(parts, 2);
                DimensionStyle st = DimensionCore.ResolveStyle(opts);
                sb.Append("STYLE\t").Append(caseName).Append('\t')
                  .Append(st.Color).Append('\t')
                  .Append(st.Decimals).Append('\t')
                  .Append(Fmt(st.TextHeight)).Append('\t')
                  .Append(Fmt(st.ArrowSize)).Append('\t')
                  .Append(Fmt(st.ExtensionOffset)).Append('\t')
                  .Append(Fmt(st.ExtensionLength)).Append('\t')
                  .Append(Fmt(st.TextGap)).Append('\n');
            }
            else if (tag == "PLAIN" || tag == "CUTLINE")
            {
                string caseName = parts[1];
                int nContours = int.Parse(parts[2], CultureInfo.InvariantCulture);
                int nCuts = int.Parse(parts[3], CultureInfo.InvariantCulture);
                string selRaw = parts[4];
                string colRaw = parts[5];
                bool hasRef = parts[6] == "1";
                DimensionReference reference = null;
                if (hasRef)
                {
                    reference = new DimensionReference(DecodeStr(parts[7]), DecodeObj(parts[8]));
                }
                DimensionOptions opts = DecodeOptions(parts, 9);

                List<string> selected = new List<string>();
                if (selRaw.Length > 0)
                {
                    string[] sp = selRaw.Split('|');
                    for (int i = 0; i < sp.Length; i++)
                    {
                        selected.Add(DecodeStr(sp[i]));
                    }
                }
                List<int> colors = new List<int>();
                if (colRaw.Length > 0)
                {
                    string[] cp = colRaw.Split('|');
                    for (int i = 0; i < cp.Length; i++)
                    {
                        colors.Add(int.Parse(cp[i], CultureInfo.InvariantCulture));
                    }
                }

                List<DimensionContour> contours = new List<DimensionContour>(nContours);
                for (int i = 0; i < nContours; i++)
                {
                    string[] c = lines[idx++].Split('\t');
                    DimensionContour row = new DimensionContour();
                    row.Handle = DecodeStr(c[1]);
                    row.EntityType = DecodeStr(c[2]);
                    row.Layer = DecodeStr(c[3]);
                    row.Color = DecodeObj(c[4]);
                    row.EffectiveColor = DecodeObj(c[5]);
                    row.Closed = c[6] == "1";
                    if (c[7] == "1")
                    {
                        row.Ll = new object[] { DecodeObj(c[8]), DecodeObj(c[9]) };
                    }
                    if (c[10] == "1")
                    {
                        row.Ur = new object[] { DecodeObj(c[11]), DecodeObj(c[12]) };
                    }
                    row.Radius = DecodeObj(c[13]);
                    if (c[14] == "1")
                    {
                        row.P10 = new object[] { DecodeObj(c[15]), DecodeObj(c[16]) };
                    }
                    contours.Add(row);
                }

                List<DimensionCutLine> cutLines = new List<DimensionCutLine>(nCuts);
                for (int i = 0; i < nCuts; i++)
                {
                    string[] cl = lines[idx++].Split('\t');
                    DimensionCutLine cut = new DimensionCutLine();
                    cut.H = DecodeStr(cl[1]);
                    cut.Type = DecodeStr(cl[2]);
                    cut.Eff = DecodeObj(cl[3]);
                    cut.Closed = cl[4] == "1";
                    int nPts = int.Parse(cl[5], CultureInfo.InvariantCulture);
                    if (nPts > 0 && cl[6].Length > 0)
                    {
                        string[] ptToks = cl[6].Split('|');
                        for (int p = 0; p < ptToks.Length; p++)
                        {
                            string[] xy = ptToks[p].Split(',');
                            if (xy.Length == 1 && xy[0] == "N")
                            {
                                cut.Pts.Add(null);
                            }
                            else
                            {
                                object[] arr = new object[xy.Length];
                                for (int k = 0; k < xy.Length; k++)
                                {
                                    arr[k] = DecodeObj(xy[k]);
                                }
                                cut.Pts.Add(arr);
                            }
                        }
                    }
                    if (cl[7].Length > 0)
                    {
                        string[] bulToks = cl[7].Split('|');
                        for (int b = 0; b < bulToks.Length; b++)
                        {
                            cut.Bul.Add(DecodeObj(bulToks[b]));
                        }
                    }
                    cutLines.Add(cut);
                }

                DimensionPlan plan;
                if (tag == "PLAIN")
                {
                    plan = DimensionCore.BuildPlan(contours, selected, colors, opts);
                }
                else
                {
                    plan = DimensionCore.BuildCutlinePlan(contours, cutLines, selected, colors, opts, reference);
                }
                List<string> validated = DimensionCore.ValidatePlan(plan);
                EmitPlan(sb, tag, caseName, plan, validated);
            }
            else
            {
                throw new InvalidDataException("Unknown tag: " + tag);
            }
        }
    }

    private static void EmitPlan(
        StringBuilder sb,
        string tag,
        string caseName,
        DimensionPlan plan,
        List<string> validated)
    {
        sb.Append("PLAN\t").Append(tag).Append('\t').Append(caseName).Append('\t')
          .Append(Enc(plan.Mode)).Append('\t')
          .Append(Enc(plan.Layer)).Append('\t')
          .Append(plan.MatchedCount).Append('\t')
          .Append(plan.HasSegmentedCount ? plan.SegmentedCount.ToString(CultureInfo.InvariantCulture) : "N").Append('\t')
          .Append(plan.HasFallbackCount ? plan.FallbackCount.ToString(CultureInfo.InvariantCulture) : "N").Append('\t')
          .Append(plan.HasCutReference ? Enc(plan.CutReference) : "N").Append('\t')
          .Append(plan.HasCutAxis ? Enc(plan.CutAxis) : "N").Append('\t')
          .Append(JoinStrings(plan.SelectedHandles)).Append('\t')
          .Append(JoinInts(plan.BaselineColors)).Append('\t')
          .Append(plan.Style.Color).Append('\t')
          .Append(plan.Style.Decimals).Append('\t')
          .Append(Fmt(plan.Style.TextHeight)).Append('\t')
          .Append(Fmt(plan.Style.ArrowSize)).Append('\t')
          .Append(Fmt(plan.Style.ExtensionOffset)).Append('\t')
          .Append(Fmt(plan.Style.ExtensionLength)).Append('\t')
          .Append(Fmt(plan.Style.TextGap)).Append('\t')
          .Append(plan.Items.Count).Append('\t')
          .Append(plan.Skipped.Count).Append('\t')
          .Append(validated.Count).Append('\n');

        for (int i = 0; i < plan.Items.Count; i++)
        {
            DimensionPlanItem it = plan.Items[i];
            sb.Append("ITEM\t").Append(Enc(it.Handle)).Append('\t')
              .Append(Enc(it.Kind)).Append('\t')
              .Append(FmtPt(it.Center)).Append('\t')
              .Append(it.HasRadius ? Fmt(it.Radius) : "N").Append('\t')
              .Append(it.HasDiameter ? Fmt(it.Diameter) : "N").Append('\t')
              .Append(Fmt(it.BBox.Left)).Append('\t')
              .Append(Fmt(it.BBox.Bottom)).Append('\t')
              .Append(Fmt(it.BBox.Right)).Append('\t')
              .Append(Fmt(it.BBox.Top)).Append('\t')
              .Append(Fmt(it.Offset)).Append('\t')
              .Append(Fmt(it.Width)).Append('\t')
              .Append(Fmt(it.Height)).Append('\t')
              .Append(it.HasCutCount ? it.CutCount.ToString(CultureInfo.InvariantCulture) : "N").Append('\t')
              .Append(it.DimensionMode != null ? Enc(it.DimensionMode) : "N").Append('\t')
              .Append(it.Dimensions.Count).Append('\n');
            for (int d = 0; d < it.Dimensions.Count; d++)
            {
                DimensionEntry dim = it.Dimensions[d];
                sb.Append("DIM\t").Append(Enc(dim.Kind)).Append('\t')
                  .Append(Enc(dim.Text)).Append('\t')
                  .Append(Enc(dim.DisplayText)).Append('\t')
                  .Append(FmtPt(dim.P1)).Append('\t')
                  .Append(FmtPt(dim.P2)).Append('\t')
                  .Append(dim.HasLeader ? Fmt(dim.Leader) : "N").Append('\t')
                  .Append(dim.Location != null ? FmtPt(dim.Location) : "N").Append('\t')
                  .Append(dim.TextLocation != null ? FmtPt(dim.TextLocation) : "N").Append('\t')
                  .Append(dim.HasTextClearance ? Fmt(dim.TextClearance) : "N").Append('\t')
                  .Append(dim.HasRotation ? Fmt(dim.Rotation) : "N").Append('\n');
            }
        }
        for (int i = 0; i < plan.Skipped.Count; i++)
        {
            sb.Append("SKIP\t").Append(Enc(plan.Skipped[i].Handle)).Append('\t')
              .Append(Enc(plan.Skipped[i].Reason)).Append('\n');
        }
        for (int i = 0; i < validated.Count; i++)
        {
            sb.Append("PROB\t").Append(Enc(validated[i])).Append('\n');
        }
    }

    private static DimensionOptions DecodeOptions(string[] parts, int start)
    {
        DimensionOptions opts = new DimensionOptions();
        opts.Offset = DecodeObj(parts[start]);
        opts.Decimals = DecodeObj(parts[start + 1]);
        opts.RowTolerance = DecodeObj(parts[start + 2]);
        opts.Color = DecodeObj(parts[start + 3]);
        opts.TextHeight = DecodeObj(parts[start + 4]);
        opts.ArrowSize = DecodeObj(parts[start + 5]);
        opts.ExtensionOffset = DecodeObj(parts[start + 6]);
        opts.ExtensionLength = DecodeObj(parts[start + 7]);
        opts.TextGap = DecodeObj(parts[start + 8]);
        string layer = DecodeStr(parts[start + 9]);
        opts.DimensionLayer = layer.Length > 0 ? layer : null;
        return opts;
    }

    private static object DecodeObj(string token)
    {
        if (token == "N:") return null;
        if (token.StartsWith("D:"))
        {
            string raw = token.Substring(2);
            if (raw == "inf" || raw == "+inf") return double.PositiveInfinity;
            if (raw == "-inf") return double.NegativeInfinity;
            if (raw == "nan") return double.NaN;
            return double.Parse(raw, CultureInfo.InvariantCulture);
        }
        if (token.StartsWith("I:"))
        {
            return int.Parse(token.Substring(2), CultureInfo.InvariantCulture);
        }
        if (token.StartsWith("B:"))
        {
            return token.Substring(2) == "1";
        }
        if (token.StartsWith("S:"))
        {
            return DecodeStr(token.Substring(2));
        }
        throw new InvalidDataException("Bad typed token: " + token);
    }

    private static string DecodeStr(string b64)
    {
        if (b64.Length == 0) return "";
        byte[] bytes = Convert.FromBase64String(b64);
        return Encoding.UTF8.GetString(bytes);
    }

    private static string Enc(string text)
    {
        if (text == null || text.Length == 0) return "";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    private static string Fmt(double v)
    {
        return v.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string FmtPt(DimensionPoint pt)
    {
        return Fmt(pt.X) + "," + Fmt(pt.Y);
    }

    private static string JoinStrings(List<string> items)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) sb.Append('|');
            sb.Append(Enc(items[i]));
        }
        return sb.ToString();
    }

    private static string JoinInts(List<int> items)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) sb.Append('|');
            sb.Append(items[i].ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
