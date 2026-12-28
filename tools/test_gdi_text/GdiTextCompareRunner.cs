using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using PureCS.Infra.Graphics;

namespace PureCS.Tests.GdiText
{
    internal static class GdiTextCompareRunner
    {
        private static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: GdiTextCompareRunner.exe <cases.tsv> <out.tsv>");
                return 2;
            }

            // Verify Win32 x86 struct sizes match Win32 GDI32 ABI (Windows XP SP3+)
            CheckStructSize("FIXED", Marshal.SizeOf(typeof(FIXED)), 4);
            CheckStructSize("POINTFX", Marshal.SizeOf(typeof(POINTFX)), 8);
            CheckStructSize("MAT2", Marshal.SizeOf(typeof(MAT2)), 16);
            CheckStructSize("POINT", Marshal.SizeOf(typeof(POINT)), 8);
            CheckStructSize("GLYPHMETRICS", Marshal.SizeOf(typeof(GLYPHMETRICS)), 20);
            CheckStructSize("TTPOLYGONHEADER", Marshal.SizeOf(typeof(TTPOLYGONHEADER)), 16);
            CheckStructSize("TTPOLYCURVE", Marshal.SizeOf(typeof(TTPOLYCURVE)), 4);
            CheckStructSize("LOGFONTW", Marshal.SizeOf(typeof(LOGFONTW)), 92);

            string inPath = args[0];
            string outPath = args[1];
            CultureInfo inv = CultureInfo.InvariantCulture;
            Encoding utf8NoBom = new UTF8Encoding(false);

            string[] lines = File.ReadAllLines(inPath, utf8NoBom);
            using (StreamWriter writer = new StreamWriter(outPath, false, utf8NoBom))
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (line.Length == 0)
                    {
                        continue;
                    }
                    string[] parts = line.Split('\t');
                    if (parts.Length < 10)
                    {
                        Console.Error.WriteLine("Invalid case line " + (i + 1) + ": expected 10 fields");
                        return 3;
                    }

                    string caseId = parts[0];
                    string text = UnescapeText(parts[1]);
                    double x = double.Parse(parts[2], inv);
                    double y = double.Parse(parts[3], inv);
                    double height = double.Parse(parts[4], inv);
                    string align = parts[5];
                    double? maxWidth = null;
                    if (parts[6].Length > 0)
                    {
                        maxWidth = double.Parse(parts[6], inv);
                    }
                    string fontName = parts[7];
                    int curveSteps = int.Parse(parts[8], inv);
                    double rotationDeg = double.Parse(parts[9], inv);

                    List<List<GdiPoint>> polys = GdiTextPolylines.TextToPolylines(
                        text, x, y, height, align, maxWidth, fontName, curveSteps, rotationDeg);

                    writer.WriteLine("CASE\t" + caseId + "\t" + polys.Count.ToString(inv));
                    for (int c = 0; c < polys.Count; c++)
                    {
                        List<GdiPoint> poly = polys[c];
                        StringBuilder sb = new StringBuilder();
                        sb.Append("POLY\t");
                        sb.Append(c.ToString(inv));
                        sb.Append('\t');
                        sb.Append(poly.Count.ToString(inv));
                        for (int p = 0; p < poly.Count; p++)
                        {
                            sb.Append('\t');
                            sb.Append(poly[p].X.ToString("R", inv));
                            sb.Append(',');
                            sb.Append(poly[p].Y.ToString("R", inv));
                        }
                        writer.WriteLine(sb.ToString());
                    }
                }
            }
            if (!string.IsNullOrEmpty(GdiTextPolylines.LastError))
            {
                Console.Error.WriteLine("GdiTextPolylines.LastError=" + GdiTextPolylines.LastError);
                return 4;
            }
            Console.WriteLine("STRUCT_CHECKS=OK");
            return 0;
        }

        private static void CheckStructSize(string name, int actual, int expected)
        {
            if (actual != expected)
            {
                throw new InvalidOperationException(
                    "Struct size mismatch for " + name + ": actual=" + actual + ", expected=" + expected);
            }
        }

        private static string UnescapeText(string escaped)
        {
            StringBuilder sb = new StringBuilder(escaped.Length);
            for (int i = 0; i < escaped.Length; i++)
            {
                if (escaped[i] == '\\' && i + 1 < escaped.Length)
                {
                    char next = escaped[i + 1];
                    if (next == 't')
                    {
                        sb.Append('\t');
                        i++;
                        continue;
                    }
                    if (next == 'n')
                    {
                        sb.Append('\n');
                        i++;
                        continue;
                    }
                    if (next == 'r')
                    {
                        sb.Append('\r');
                        i++;
                        continue;
                    }
                    if (next == '\\')
                    {
                        sb.Append('\\');
                        i++;
                        continue;
                    }
                }
                sb.Append(escaped[i]);
            }
            return sb.ToString();
        }
    }
}
