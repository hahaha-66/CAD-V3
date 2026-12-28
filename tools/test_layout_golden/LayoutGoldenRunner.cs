using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Core.Align;
using PureCS.Core.Layout;
using PureCS.Infra.Storage;

namespace PureCS.Tools.LayoutGolden
{
    internal sealed class JsonStreamWriter : IDisposable
    {
        private readonly StreamWriter _writer;

        public JsonStreamWriter(string path)
        {
            _writer = new StreamWriter(
                path, false, new UTF8Encoding(false), 65536);
        }

        public void Dispose()
        {
            _writer.Flush();
            _writer.Close();
        }

        public void Raw(string s)
        {
            _writer.Write(s);
        }

        public void Comma(ref bool first)
        {
            if (first)
            {
                first = false;
            }
            else
            {
                _writer.Write(',');
            }
        }

        public void Key(string name, ref bool first)
        {
            Comma(ref first);
            Str(name);
            _writer.Write(':');
        }

        public void Null()
        {
            _writer.Write("null");
        }

        public void Bool(bool value)
        {
            _writer.Write(value ? "true" : "false");
        }

        public void Int(int value)
        {
            _writer.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Long(long value)
        {
            _writer.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Float(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new InvalidOperationException(
                    "non-finite double in JSON output");
            }
            if (value == 0.0)
            {
                _writer.Write("0.0");
                return;
            }
            string s = value.ToString("R", CultureInfo.InvariantCulture);
            if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0)
            {
                s += ".0";
            }
            _writer.Write(s);
        }

        public void NullableFloat(double? value)
        {
            if (value.HasValue)
            {
                Float(value.Value);
            }
            else
            {
                Null();
            }
        }

        public void NullableInt(int? value)
        {
            if (value.HasValue)
            {
                Int(value.Value);
            }
            else
            {
                Null();
            }
        }

        public void Str(string value)
        {
            if (value == null)
            {
                _writer.Write("null");
                return;
            }
            _writer.Write('"');
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '"':
                        _writer.Write("\\\"");
                        break;
                    case '\\':
                        _writer.Write("\\\\");
                        break;
                    case '\b':
                        _writer.Write("\\b");
                        break;
                    case '\f':
                        _writer.Write("\\f");
                        break;
                    case '\n':
                        _writer.Write("\\n");
                        break;
                    case '\r':
                        _writer.Write("\\r");
                        break;
                    case '\t':
                        _writer.Write("\\t");
                        break;
                    default:
                        if (ch < 0x20)
                        {
                            _writer.Write("\\u");
                            _writer.Write(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            _writer.Write(ch);
                        }
                        break;
                }
            }
            _writer.Write('"');
        }

        public void Point(Point2D p)
        {
            _writer.Write('[');
            Float(p.X);
            _writer.Write(',');
            Float(p.Y);
            _writer.Write(']');
        }

        public void NullablePoint(Point2D? p)
        {
            if (p.HasValue)
            {
                Point(p.Value);
            }
            else
            {
                Null();
            }
        }

        public void Box(BBox b)
        {
            _writer.Write('[');
            Float(b.X0);
            _writer.Write(',');
            Float(b.Y0);
            _writer.Write(',');
            Float(b.X1);
            _writer.Write(',');
            Float(b.Y1);
            _writer.Write(']');
        }

        public void NullableBox(BBox? b)
        {
            if (b.HasValue)
            {
                Box(b.Value);
            }
            else
            {
                Null();
            }
        }

        public void Size(Size2D s)
        {
            _writer.Write('[');
            Float(s.Width);
            _writer.Write(',');
            Float(s.Height);
            _writer.Write(']');
        }

        public void StringList(IList<string> list)
        {
            _writer.Write('[');
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0)
                    {
                        _writer.Write(',');
                    }
                    Str(list[i]);
                }
            }
            _writer.Write(']');
        }
    }

    internal static class LayoutGoldenRunner
    {
        private static Dictionary<string, object> AsDict(object value)
        {
            Dictionary<string, object> dict =
                value as Dictionary<string, object>;
            if (dict == null)
            {
                throw new InvalidOperationException("expected JSON object");
            }
            return dict;
        }

        private static List<object> AsList(object value)
        {
            List<object> list = value as List<object>;
            if (list == null)
            {
                throw new InvalidOperationException("expected JSON array");
            }
            return list;
        }

        private static object GetValue(Dictionary<string, object> dict, string key)
        {
            object v;
            if (dict == null || !dict.TryGetValue(key, out v))
            {
                return null;
            }
            return v;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object v = GetValue(dict, key);
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static double? ToNullableDouble(object value)
        {
            if (value == null)
            {
                return null;
            }
            if (value is double) return (double)value;
            if (value is long) return (double)(long)value;
            if (value is int) return (double)(int)value;
            if (value is float) return (double)(float)value;
            if (value is decimal) return (double)(decimal)value;
            double parsed;
            string s = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (s != null && double.TryParse(
                s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            throw new FormatException("expected numeric JSON value");
        }

        private static double? GetNullableDouble(Dictionary<string, object> dict, string key)
        {
            return ToNullableDouble(GetValue(dict, key));
        }

        private static int? GetNullableInt(Dictionary<string, object> dict, string key)
        {
            double? d = GetNullableDouble(dict, key);
            if (!d.HasValue) return null;
            return (int)Math.Truncate(d.Value);
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int def)
        {
            int? v = GetNullableInt(dict, key);
            return v.HasValue ? v.Value : def;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool def)
        {
            object v = GetValue(dict, key);
            if (v == null) return def;
            if (v is bool) return (bool)v;
            return Convert.ToBoolean(v, CultureInfo.InvariantCulture);
        }

        private static Point2D? ParsePoint(object value)
        {
            if (value == null) return null;
            List<object> coords = AsList(value);
            if (coords.Count < 2)
            {
                throw new FormatException("expected [x, y] point");
            }
            double? x = ToNullableDouble(coords[0]);
            double? y = ToNullableDouble(coords[1]);
            if (!x.HasValue || !y.HasValue) return null;
            return new Point2D(x.Value, y.Value);
        }

        private static ScanContour ParseContour(Dictionary<string, object> d)
        {
            ScanContour c = new ScanContour();
            c.Handle = GetString(d, "handle");
            c.EType = GetString(d, "etype");
            c.Layer = GetString(d, "layer");
            c.Color = GetNullableInt(d, "color");
            c.EffectiveColor = GetNullableInt(d, "effective_color");
            c.LL = ParsePoint(GetValue(d, "ll"));
            c.UR = ParsePoint(GetValue(d, "ur"));
            c.Flags = GetInt(d, "flags", 0);
            c.Closed = GetBool(d, "closed", false);
            c.Area = GetNullableDouble(d, "area");
            c.Length = GetNullableDouble(d, "length");
            c.Radius = GetNullableDouble(d, "radius");
            c.P10 = ParsePoint(GetValue(d, "p10"));
            c.Bulges = new List<double>();
            object bulgesObj = GetValue(d, "bulges");
            if (bulgesObj != null)
            {
                List<object> bl = AsList(bulgesObj);
                for (int i = 0; i < bl.Count; i++)
                {
                    double? b = ToNullableDouble(bl[i]);
                    c.Bulges.Add(b.HasValue ? b.Value : 0.0);
                }
            }
            return c;
        }

        private static ScanText ParseText(Dictionary<string, object> d)
        {
            ScanText t = new ScanText();
            t.Handle = GetString(d, "handle");
            t.EType = GetString(d, "etype");
            t.Layer = GetString(d, "layer");
            t.Color = GetNullableInt(d, "color");
            t.EffectiveColor = GetNullableInt(d, "effective_color");
            t.LL = ParsePoint(GetValue(d, "ll"));
            t.UR = ParsePoint(GetValue(d, "ur"));
            t.Raw = GetString(d, "raw");
            t.Label = GetString(d, "label");
            t.Text = GetString(d, "text");
            t.Insert = ParsePoint(GetValue(d, "insert"));
            t.RawInsert = ParsePoint(GetValue(d, "raw_insert"));
            t.AlignPoint = ParsePoint(GetValue(d, "align_point"));
            t.DirVec = ParsePoint(GetValue(d, "dir_vec"));
            t.Rotation = GetNullableDouble(d, "rotation");
            t.Height = GetNullableDouble(d, "height");
            t.Width = GetNullableDouble(d, "width");
            t.ActualWidth = GetNullableDouble(d, "actual_width");
            t.ActualHeight = GetNullableDouble(d, "actual_height");
            t.Attachment = GetNullableInt(d, "attachment");
            t.RawLL = ParsePoint(GetValue(d, "raw_ll"));
            t.RawUR = ParsePoint(GetValue(d, "raw_ur"));
            return t;
        }

        private static ScanData ParseScan(object obj)
        {
            ScanData scan = new ScanData();
            if (obj == null) return scan;
            Dictionary<string, object> d = AsDict(obj);
            object contoursObj = GetValue(d, "contours");
            if (contoursObj != null)
            {
                List<object> cl = AsList(contoursObj);
                for (int i = 0; i < cl.Count; i++)
                {
                    scan.Contours.Add(ParseContour(AsDict(cl[i])));
                }
            }
            object textsObj = GetValue(d, "texts");
            if (textsObj != null)
            {
                List<object> tl = AsList(textsObj);
                for (int i = 0; i < tl.Count; i++)
                {
                    scan.Texts.Add(ParseText(AsDict(tl[i])));
                }
            }
            object blocksObj = GetValue(d, "blocks");
            if (blocksObj != null)
            {
                List<object> bl = AsList(blocksObj);
                for (int i = 0; i < bl.Count; i++)
                {
                    Dictionary<string, object> bd = AsDict(bl[i]);
                    ScanBlock blk = new ScanBlock();
                    blk.Handle = GetString(bd, "handle");
                    blk.EType = GetString(bd, "etype");
                    blk.Layer = GetString(bd, "layer");
                    blk.Color = GetNullableInt(bd, "color");
                    blk.EffectiveColor = GetNullableInt(bd, "effective_color");
                    blk.LL = ParsePoint(GetValue(bd, "ll"));
                    blk.UR = ParsePoint(GetValue(bd, "ur"));
                    blk.Insert = ParsePoint(GetValue(bd, "insert"));
                    scan.Blocks.Add(blk);
                }
            }
            object vmapObj = GetValue(d, "vertices_map");
            if (vmapObj != null)
            {
                Dictionary<string, object> vm = AsDict(vmapObj);
                foreach (KeyValuePair<string, object> kv in vm)
                {
                    List<Point2D> pts = new List<Point2D>();
                    if (kv.Value != null)
                    {
                        List<object> pl = AsList(kv.Value);
                        for (int i = 0; i < pl.Count; i++)
                        {
                            Point2D? pt = ParsePoint(pl[i]);
                            if (pt.HasValue)
                            {
                                pts.Add(pt.Value);
                            }
                        }
                    }
                    scan.VerticesMap[kv.Key.ToUpperInvariant()] = pts;
                }
            }
            return scan;
        }

        private static List<string> ParseStringList(object value)
        {
            List<string> result = new List<string>();
            if (value == null) return result;
            List<object> list = AsList(value);
            for (int i = 0; i < list.Count; i++)
            {
                result.Add(list[i] == null
                    ? ""
                    : Convert.ToString(list[i], CultureInfo.InvariantCulture));
            }
            return result;
        }

        private static void WriteContour(JsonStreamWriter w, ScanContour c)
        {
            if (c == null)
            {
                w.Null();
                return;
            }
            bool first = true;
            w.Raw("{");
            w.Key("area", ref first); w.NullableFloat(c.Area);
            w.Key("bulges", ref first);
            w.Raw("[");
            if (c.Bulges != null)
            {
                for (int i = 0; i < c.Bulges.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.Float(c.Bulges[i]);
                }
            }
            w.Raw("]");
            w.Key("closed", ref first); w.Bool(c.Closed);
            w.Key("color", ref first); w.NullableInt(c.Color);
            w.Key("effective_color", ref first); w.NullableInt(c.EffectiveColor);
            w.Key("etype", ref first); w.Str(c.EType);
            w.Key("flags", ref first); w.Int(c.Flags);
            w.Key("handle", ref first); w.Str(c.Handle);
            w.Key("layer", ref first); w.Str(c.Layer);
            w.Key("length", ref first); w.NullableFloat(c.Length);
            w.Key("ll", ref first); w.NullablePoint(c.LL);
            w.Key("p10", ref first); w.NullablePoint(c.P10);
            w.Key("radius", ref first); w.NullableFloat(c.Radius);
            w.Key("ur", ref first); w.NullablePoint(c.UR);
            w.Raw("}");
        }

        private static void WriteContours(JsonStreamWriter w, IList<ScanContour> list)
        {
            w.Raw("[");
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    WriteContour(w, list[i]);
                }
            }
            w.Raw("]");
        }

        private static void WriteText(JsonStreamWriter w, ScanText t)
        {
            if (t == null)
            {
                w.Null();
                return;
            }
            ScanTextPart2 synth = t as ScanTextPart2;
            bool first = true;
            if (synth != null && synth.Synthetic &&
                string.IsNullOrEmpty(t.EType))
            {
                w.Raw("{");
                w.Key("handle", ref first); w.Str(t.Handle ?? "");
                w.Key("height", ref first); w.NullableFloat(t.Height);
                w.Key("label", ref first); w.Str(t.Label ?? "");
                w.Key("synthetic", ref first); w.Bool(true);
                w.Raw("}");
                return;
            }
            w.Raw("{");
            w.Key("actual_height", ref first); w.NullableFloat(t.ActualHeight);
            w.Key("actual_width", ref first); w.NullableFloat(t.ActualWidth);
            w.Key("align_point", ref first); w.NullablePoint(t.AlignPoint);
            w.Key("attachment", ref first); w.NullableInt(t.Attachment);
            w.Key("color", ref first); w.NullableInt(t.Color);
            w.Key("dir_vec", ref first); w.NullablePoint(t.DirVec);
            w.Key("effective_color", ref first); w.NullableInt(t.EffectiveColor);
            w.Key("etype", ref first); w.Str(t.EType);
            w.Key("handle", ref first); w.Str(t.Handle);
            w.Key("height", ref first); w.NullableFloat(t.Height);
            w.Key("insert", ref first); w.NullablePoint(t.Insert);
            w.Key("label", ref first); w.Str(t.Label);
            w.Key("layer", ref first); w.Str(t.Layer);
            w.Key("ll", ref first); w.NullablePoint(t.LL);
            w.Key("raw", ref first); w.Str(t.Raw);
            w.Key("raw_insert", ref first); w.NullablePoint(t.RawInsert);
            w.Key("raw_ll", ref first); w.NullablePoint(t.RawLL);
            w.Key("raw_ur", ref first); w.NullablePoint(t.RawUR);
            w.Key("rotation", ref first); w.NullableFloat(t.Rotation);
            if (synth != null && synth.Synthetic)
            {
                w.Key("synthetic", ref first); w.Bool(true);
            }
            w.Key("ur", ref first); w.NullablePoint(t.UR);
            w.Key("width", ref first); w.NullableFloat(t.Width);
            w.Raw("}");
        }

        private static void WriteOrderKey(JsonStreamWriter w, object value)
        {
            LabelOrderKey lk = value as LabelOrderKey;
            if (lk != null)
            {
                w.Raw("[[");
                for (int i = 0; i < lk.Code.Tokens.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    NaturalToken tok = lk.Code.Tokens[i];
                    w.Raw("[");
                    w.Int(tok.Kind);
                    w.Raw(",");
                    if (tok.Kind == 0)
                    {
                        w.Long(tok.Number);
                    }
                    else
                    {
                        w.Str(tok.Text);
                    }
                    w.Raw("]");
                }
                w.Raw("],");
                w.Str(lk.Code.Text);
                w.Raw(",");
                w.Float(lk.NegCenterY);
                w.Raw(",");
                w.Float(lk.CenterX);
                w.Raw(",");
                w.Str(lk.Handle);
                w.Raw("]");
                return;
            }
            UnlabeledOrderKey uk = value as UnlabeledOrderKey;
            if (uk != null)
            {
                w.Raw("[1,");
                w.Float(uk.Left);
                w.Raw(",");
                w.Float(uk.NegTop);
                w.Raw(",");
                w.Str(uk.Handle);
                w.Raw("]");
                return;
            }
            w.Null();
        }

        private static void WriteGroup(JsonStreamWriter w, AlignGroup g)
        {
            if (g == null)
            {
                w.Null();
                return;
            }
            bool first = true;
            w.Raw("{");
            w.Key("anchor", ref first); WriteContour(w, g.Anchor);
            w.Key("bbox", ref first); w.NullableBox(g.BBox);
            w.Key("label", ref first); w.Str(g.Label);
            w.Key("mapping_distance", ref first);
            w.Float(g.MappingDistance.HasValue ? g.MappingDistance.Value : 0.0);
            w.Key("members", ref first); WriteContours(w, g.Members);
            if (g.OrderKey != null)
            {
                w.Key("order_key", ref first); WriteOrderKey(w, g.OrderKey);
            }
            w.Key("text", ref first); WriteText(w, g.Text);
            w.Raw("}");
        }

        private static void WriteSpans(JsonStreamWriter w, IList<Span2D> spans)
        {
            w.Raw("[");
            if (spans != null)
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.Raw("[");
                    w.Float(spans[i].Start);
                    w.Raw(",");
                    w.Float(spans[i].End);
                    w.Raw("]");
                }
            }
            w.Raw("]");
        }

        private static void WriteBandsLeft(JsonStreamWriter w, IList<BandLeft> bands)
        {
            w.Raw("[");
            if (bands != null)
            {
                for (int i = 0; i < bands.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.Raw("[");
                    w.Int(bands[i].Index);
                    w.Raw(",");
                    w.Float(bands[i].Left);
                    w.Raw("]");
                }
            }
            w.Raw("]");
        }

        private static void WriteBandsFull(JsonStreamWriter w, IList<BandFull> bands)
        {
            w.Raw("[");
            if (bands != null)
            {
                for (int i = 0; i < bands.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.Raw("[");
                    w.Int(bands[i].Index);
                    w.Raw(",");
                    w.Float(bands[i].Left);
                    w.Raw(",");
                    w.Float(bands[i].Right);
                    w.Raw("]");
                }
            }
            w.Raw("]");
        }

        private static void WriteBandsMulti(JsonStreamWriter w, IList<BandMulti> bands)
        {
            w.Raw("[");
            if (bands != null)
            {
                for (int i = 0; i < bands.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.Raw("[");
                    w.Int(bands[i].Index);
                    w.Raw(",");
                    WriteSpans(w, bands[i].Segments);
                    w.Raw("]");
                }
            }
            w.Raw("]");
        }

        private static void WriteBandsMultiFast(
            JsonStreamWriter w,
            IList<BandMultiFast> bands)
        {
            if (bands == null)
            {
                w.Null();
                return;
            }
            w.Raw("[");
            for (int i = 0; i < bands.Count; i++)
            {
                if (i > 0) w.Raw(",");
                BandMultiFast b = bands[i];
                w.Raw("[");
                w.Int(b.Index);
                w.Raw(",");
                w.Float(b.Widest);
                w.Raw(",");
                w.Bool(b.IsSingle);
                w.Raw(",");
                w.Float(b.Lo);
                w.Raw(",");
                w.Float(b.Hi);
                w.Raw(",");
                WriteSpans(w, b.Segments);
                w.Raw("]");
            }
            w.Raw("]");
        }

        private static void WriteProfile(JsonStreamWriter w, PieceProfile p)
        {
            if (p == null)
            {
                w.Null();
                return;
            }
            bool first = true;
            w.Raw("{");
            w.Key("bands", ref first); WriteBandsLeft(w, p.Bands);
            w.Key("bands_full", ref first); WriteBandsFull(w, p.BandsFull);
            w.Key("bands_multi", ref first); WriteBandsMulti(w, p.BandsMulti);
            w.Key("bands_multi_fast", ref first); WriteBandsMultiFast(w, p.BandsMultiFast);
            w.Key("has_multi", ref first); w.Bool(p.HasMulti);
            w.Key("last_band", ref first); w.Int(p.LastBand);
            w.Key("left", ref first);
            w.Raw("[");
            if (p.Left != null)
            {
                for (int i = 0; i < p.Left.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.NullableFloat(p.Left[i]);
                }
            }
            w.Raw("]");
            w.Key("max_band_thickness", ref first);
            w.NullableFloat(p.MaxBandThickness);
            w.Key("probe_bands", ref first); WriteBandsLeft(w, p.ProbeBands);
            w.Key("probe_full", ref first); WriteBandsFull(w, p.ProbeFull);
            w.Key("probe_multi", ref first); WriteBandsMulti(w, p.ProbeMulti);
            w.Key("probe_multi_fast", ref first); WriteBandsMultiFast(w, p.ProbeMultiFast);
            w.Key("profile_area", ref first);
            w.NullableFloat(p.ProfileArea);
            w.Key("right", ref first);
            w.Raw("[");
            if (p.Right != null)
            {
                for (int i = 0; i < p.Right.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.NullableFloat(p.Right[i]);
                }
            }
            w.Raw("]");
            w.Key("spans", ref first);
            w.Raw("[");
            if (p.Spans != null)
            {
                for (int i = 0; i < p.Spans.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    WriteSpans(w, p.Spans[i]);
                }
            }
            w.Raw("]");
            w.Key("step", ref first); w.Float(p.Step);
            w.Key("step_edges", ref first);
            w.Raw("[");
            if (p.StepEdges != null)
            {
                for (int i = 0; i < p.StepEdges.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    w.Int(p.StepEdges[i]);
                }
            }
            w.Raw("]");
            w.Raw("}");
        }

        private static void WriteCollectedPiece(JsonStreamWriter w, LayoutPiece p)
        {
            bool first = true;
            w.Raw("{");
            w.Key("arc_bend_before", ref first); w.Float(p.ArcBendBefore);
            w.Key("component_box", ref first); w.Box(p.ComponentBox);
            w.Key("component_count", ref first); w.Int(p.ComponentCount);
            w.Key("component_index", ref first); w.Int(p.ComponentIndex);
            w.Key("group", ref first); WriteGroup(w, p.Group);
            w.Key("height", ref first); w.Float(p.Height);
            w.Key("label", ref first); w.Str(p.Label);
            w.Key("label_height", ref first); w.Float(p.LabelHeight);
            w.Key("label_text_height", ref first); w.NullableFloat(p.LabelTextHeight);
            w.Key("label_width", ref first); w.Float(p.LabelWidth);
            w.Key("members", ref first); WriteContours(w, p.Members);
            if (p.Profile != null)
            {
                w.Key("profile", ref first); WriteProfile(w, p.Profile);
            }
            w.Key("rotated_bbox", ref first); w.Box(p.RotatedBBox);
            w.Key("rotated_center", ref first); w.Point(p.RotatedCenter);
            w.Key("rotation_angle", ref first); w.Float(p.RotationAngle);
            w.Key("rotation_angle_deg", ref first); w.Float(p.RotationAngleDeg);
            w.Key("rotation_point", ref first); w.Point(p.RotationPoint);
            w.Key("rotation_reason", ref first); w.Str(p.RotationReason);
            w.Key("selected_handles", ref first); w.StringList(p.SelectedHandles);
            w.Key("slot_height", ref first); w.Float(p.SlotHeight);
            w.Key("slot_width", ref first); w.Float(p.SlotWidth);
            w.Key("source_left", ref first); w.Float(p.SourceLeft);
            w.Key("source_top", ref first); w.Float(p.SourceTop);
            w.Key("width", ref first); w.Float(p.Width);
            w.Raw("}");
        }

        private static void WriteBoardItem(JsonStreamWriter w, BoardItem item)
        {
            bool first = true;
            w.Raw("{");
            w.Key("arc_bend_before", ref first); w.Float(item.ArcBendBefore);
            w.Key("component_box", ref first); w.Box(item.ComponentBox);
            w.Key("component_count", ref first); w.Int(item.ComponentCount);
            w.Key("component_index", ref first); w.Int(item.ComponentIndex);
            w.Key("group", ref first); WriteGroup(w, item.Group);
            w.Key("height", ref first); w.Float(item.Height);
            w.Key("label", ref first); w.Str(item.Label);
            w.Key("label_box", ref first); w.NullableBox(item.LabelBox);
            w.Key("label_height", ref first); w.Float(item.LabelHeight);
            if (item.LabelInsidePiece.HasValue)
            {
                w.Key("label_inside_piece", ref first); w.Bool(item.LabelInsidePiece.Value);
            }
            if (item.LabelRotation.HasValue)
            {
                w.Key("label_rotation", ref first); w.Float(item.LabelRotation.Value);
            }
            w.Key("label_target", ref first); w.NullablePoint(item.LabelTarget);
            w.Key("label_text_height", ref first); w.NullableFloat(item.LabelTextHeight);
            w.Key("label_width", ref first); w.Float(item.LabelWidth);
            w.Key("members", ref first); WriteContours(w, item.Members);
            w.Key("order", ref first); w.NullableInt(item.Order);
            w.Key("plate", ref first); w.NullableInt(item.Plate);
            w.Key("profile", ref first); WriteProfile(w, item.Profile);
            w.Key("profile_base", ref first); w.NullableInt(item.ProfileBase);
            w.Key("rotated_bbox", ref first); w.Box(item.RotatedBBox);
            w.Key("rotated_center", ref first); w.Point(item.RotatedCenter);
            w.Key("rotation_angle", ref first); w.Float(item.RotationAngle);
            w.Key("rotation_angle_deg", ref first); w.Float(item.RotationAngleDeg);
            w.Key("rotation_point", ref first); w.Point(item.RotationPoint);
            w.Key("rotation_reason", ref first); w.Str(item.RotationReason);
            w.Key("row", ref first); w.Int(item.Row);
            w.Key("selected_handles", ref first); w.StringList(item.SelectedHandles);
            w.Key("shape_dx", ref first); w.Float(item.ShapeDx);
            w.Key("shape_dy", ref first); w.Float(item.ShapeDy);
            w.Key("shape_target", ref first); w.Box(item.ShapeTarget);
            w.Key("slot_box", ref first); w.Box(item.SlotBox);
            w.Key("slot_height", ref first); w.Float(item.SlotHeight);
            w.Key("slot_width", ref first); w.Float(item.SlotWidth);
            w.Key("source_left", ref first); w.Float(item.SourceLeft);
            w.Key("source_top", ref first); w.Float(item.SourceTop);
            w.Key("width", ref first); w.Float(item.Width);
            w.Raw("}");
        }

        private static void WriteBoard(JsonStreamWriter w, BoardState b)
        {
            bool first = true;
            w.Raw("{");
            w.Key("box", ref first); w.Box(b.Box);
            w.Key("fill", ref first); w.Float(b.Fill.HasValue ? b.Fill.Value : 0.0);
            w.Key("footer_lines", ref first);
            w.StringList(b.FooterLines);
            w.Key("frame_label", ref first); w.Str(b.FrameLabel);
            w.Key("index", ref first); w.Int(b.Index);
            w.Key("inner_box", ref first); w.Box(b.InnerBox);
            w.Key("items", ref first);
            w.Raw("[");
            if (b.Items != null)
            {
                for (int i = 0; i < b.Items.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    WriteBoardItem(w, b.Items[i]);
                }
            }
            w.Raw("]");
            w.Key("leftover", ref first);
            if (b.Leftover is double)
            {
                w.Float((double)b.Leftover);
            }
            else if (b.Leftover == null)
            {
                w.Null();
            }
            else
            {
                w.Float(Convert.ToDouble(b.Leftover, CultureInfo.InvariantCulture));
            }
            w.Key("next_piece_height", ref first);
            w.Float(b.NextPieceHeight.HasValue ? b.NextPieceHeight.Value : 0.0);
            w.Key("next_piece_label", ref first); w.Str(b.NextPieceLabel ?? "");
            w.Key("next_piece_width", ref first);
            w.Float(b.NextPieceWidth.HasValue ? b.NextPieceWidth.Value : 0.0);
            w.Key("piece_gap", ref first);
            w.Float(b.PieceGap.HasValue ? b.PieceGap.Value : 0.0);
            w.Key("remaining_count", ref first);
            w.Int(b.RemainingCount.HasValue ? b.RemainingCount.Value : 0);
            w.Key("remaining_min_width", ref first);
            w.Float(b.RemainingMinWidth.HasValue ? b.RemainingMinWidth.Value : 0.0);
            w.Key("row", ref first); w.Int(b.Row);
            w.Key("strategy", ref first); w.Str(b.Strategy ?? "");
            w.Key("used_width", ref first);
            w.Float(b.UsedWidth.HasValue ? b.UsedWidth.Value : 0.0);
            w.Raw("}");
        }

        private static void WriteRejection(JsonStreamWriter w, LayoutRejection r)
        {
            bool first = true;
            w.Raw("{");
            w.Key("component_box", ref first); w.Box(r.ComponentBox);
            w.Key("details", ref first); w.StringList(r.Details);
            w.Key("handles", ref first); w.StringList(r.Handles);
            w.Key("inner_size", ref first); w.Size(r.InnerSize);
            w.Key("label", ref first); w.Str(r.Label);
            w.Key("members", ref first); WriteContours(w, r.Members);
            w.Key("oversized", ref first); w.Bool(r.Oversized);
            w.Key("reason", ref first); w.Str(r.Reason);
            w.Key("size", ref first); w.Size(r.Size);
            w.Raw("}");
        }

        private static void WriteCollected(JsonStreamWriter w, LayoutCollected c)
        {
            bool first = true;
            w.Raw("{");
            w.Key("covered_handles", ref first); w.StringList(c.CoveredHandles);
            w.Key("missing_handles", ref first); w.StringList(c.MissingHandles);
            w.Key("pieces", ref first);
            w.Raw("[");
            if (c.Pieces != null)
            {
                for (int i = 0; i < c.Pieces.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    WriteCollectedPiece(w, c.Pieces[i]);
                }
            }
            w.Raw("]");
            w.Key("rejected", ref first);
            w.Raw("[");
            if (c.Rejected != null)
            {
                for (int i = 0; i < c.Rejected.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    LayoutRejection r = c.Rejected[i] as LayoutRejection;
                    if (r != null)
                    {
                        WriteRejection(w, r);
                    }
                    else
                    {
                        w.Null();
                    }
                }
            }
            w.Raw("]");
            w.Key("selected_total", ref first); w.Int(c.SelectedTotal);
            w.Key("synthetic_label_count", ref first); w.Int(c.SyntheticLabelCount);
            w.Raw("}");
        }

        private static void WriteParams(JsonStreamWriter w, LayoutOptions p)
        {
            bool first = true;
            w.Raw("{");
            w.Key("align_layer", ref first); w.Str(p.AlignLayer);
            w.Key("board_gap", ref first); w.Float(p.BoardGap);
            w.Key("board_h", ref first); w.Float(p.BoardH);
            w.Key("board_offset_x", ref first); w.Float(p.BoardOffsetX);
            w.Key("board_w", ref first); w.Float(p.BoardW);
            w.Key("bottom_margin", ref first); w.Float(p.BottomMargin);
            w.Key("clean_layer", ref first); w.Str(p.CleanLayer);
            w.Key("customer", ref first); w.Str(p.Customer);
            w.Key("edge_margin", ref first); w.Float(p.EdgeMargin);
            w.Key("frame_layer", ref first); w.Str(p.FrameLayer);
            w.Key("inner_h", ref first); w.Float(p.InnerH);
            w.Key("inner_w", ref first); w.Float(p.InnerW);
            w.Key("label_col_gap", ref first); w.Float(p.LabelColGap);
            w.Key("label_gap", ref first); w.Float(p.LabelGap);
            w.Key("label_row_gap", ref first); w.Float(p.LabelRowGap);
            w.Key("layout_layer", ref first); w.Str(p.LayoutLayer);
            w.Key("layout_pian_features", ref first); w.StringList(p.LayoutPianFeatures);
            w.Key("left_margin", ref first); w.Float(p.LeftMargin);
            w.Key("material", ref first); w.Str(p.Material);
            w.Key("pack_mode", ref first); w.Str(p.PackMode);
            w.Key("piece_gap", ref first); w.Float(p.PieceGap);
            w.Key("quantity", ref first); w.Str(p.Quantity);
            w.Key("right_margin", ref first); w.Float(p.RightMargin);
            w.Key("top_margin", ref first); w.Float(p.TopMargin);
            w.Raw("}");
        }

        private static void WriteLayout(JsonStreamWriter w, LayoutResult lay)
        {
            bool first = true;
            w.Raw("{");
            w.Key("auto_healed", ref first); w.StringList(lay.AutoHealed);
            w.Key("board_count", ref first); w.Int(lay.BoardCount);
            w.Key("board_height", ref first); w.Float(lay.BoardHeight);
            w.Key("board_width", ref first); w.Float(lay.BoardWidth);
            w.Key("boards", ref first);
            w.Raw("[");
            if (lay.Boards != null)
            {
                for (int i = 0; i < lay.Boards.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    WriteBoard(w, lay.Boards[i]);
                }
            }
            w.Raw("]");
            w.Key("bottom_margin", ref first); w.Float(lay.BottomMargin);
            w.Key("collected", ref first); WriteCollected(w, lay.Collected);
            w.Key("drawing_box", ref first); w.Box(lay.DrawingBox);
            w.Key("edge_margin", ref first); w.Float(lay.EdgeMargin);
            w.Key("embedded_filtered_handles", ref first); w.StringList(lay.EmbeddedFilteredHandles);
            w.Key("expanded_handles", ref first); w.StringList(lay.ExpandedHandles);
            w.Key("frame_layer", ref first); w.Str(lay.FrameLayer);
            w.Key("items", ref first);
            w.Raw("[");
            if (lay.Items != null)
            {
                for (int i = 0; i < lay.Items.Count; i++)
                {
                    if (i > 0) w.Raw(",");
                    WriteBoardItem(w, lay.Items[i]);
                }
            }
            w.Raw("]");
            w.Key("label_col_gap", ref first); w.Float(lay.LabelColGap);
            w.Key("label_gap", ref first); w.Float(lay.LabelGap);
            w.Key("label_row_gap", ref first); w.Float(lay.LabelRowGap);
            w.Key("label_text_height", ref first); w.NullableFloat(lay.LabelTextHeight);
            w.Key("layout_layer", ref first); w.Str(lay.LayoutLayer);
            w.Key("left_margin", ref first); w.Float(lay.LeftMargin);
            w.Key("params", ref first); WriteParams(w, lay.Params);
            w.Key("pian_expanded", ref first); w.Bool(lay.PianExpanded);
            w.Key("piece_count", ref first); w.Int(lay.PieceCount);
            w.Key("piece_gap", ref first); w.Float(lay.PieceGap);
            w.Key("problems", ref first); w.StringList(lay.Problems);
            w.Key("right_margin", ref first); w.Float(lay.RightMargin);
            w.Key("selected_total", ref first); w.Int(lay.SelectedTotal);
            w.Key("skipped_exceptions", ref first); w.StringList(lay.SkippedExceptions);
            w.Key("top_margin", ref first); w.Float(lay.TopMargin);
            w.Raw("}");
        }

        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine(
                    "usage: LayoutGoldenRunner.exe <pb_input.json> <pb_output_cs.json>");
                return 2;
            }
            try
            {
                byte[] inputBytes = File.ReadAllBytes(args[0]);
                Dictionary<string, object> input =
                    AsDict(MiniJson.Parse(inputBytes));
                ScanData scan = ParseScan(GetValue(input, "scan"));
                List<string> selectedHandles =
                    ParseStringList(GetValue(input, "selected_handles"));
                Dictionary<string, object> options =
                    GetValue(input, "options") as Dictionary<string, object>;

                Stopwatch sw = Stopwatch.StartNew();
                LayoutResult layout = OrchestrateAndValidate.layout_selected(
                    null, scan, selectedHandles, options, null);
                sw.Stop();

                LayoutSummary sum = OrchestrateAndValidate.summarize(layout);
                Console.WriteLine(
                    "CS_ELAPSED_MS=" + sw.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) +
                    " BOARDS=" + sum.Boards.ToString(CultureInfo.InvariantCulture) +
                    " PIECES=" + sum.Pieces.ToString(CultureInfo.InvariantCulture) +
                    " PROBLEMS=" + layout.Problems.Count.ToString(CultureInfo.InvariantCulture) +
                    " SKIPPED=" + layout.SkippedExceptions.Count.ToString(CultureInfo.InvariantCulture) +
                    " EMBEDDED=" + layout.EmbeddedFilteredHandles.Count.ToString(CultureInfo.InvariantCulture) +
                    " HEALED=" + layout.AutoHealed.Count.ToString(CultureInfo.InvariantCulture));

                using (JsonStreamWriter w = new JsonStreamWriter(args[1]))
                {
                    bool first = true;
                    w.Raw("{");
                    w.Key("dwg", ref first); w.Str(GetString(input, "dwg"));
                    w.Key("layout", ref first); WriteLayout(w, layout);
                    w.Key("mode", ref first); w.Str(GetString(input, "mode"));
                    w.Key("schema", ref first); w.Str("v2_golden_pb_output_v1");
                    w.Key("source_layer", ref first); w.Str(GetString(input, "source_layer"));
                    w.Raw("}");
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().FullName + ": " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 1;
            }
        }
    }
}
