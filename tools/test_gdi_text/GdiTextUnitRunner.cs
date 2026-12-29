using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PureCS.Infra.Graphics;

namespace PureCS.Tests.GdiTextUnit
{
    internal static class GdiTextUnitRunner
    {
        private static int _passed;
        private static int _failed;

        private delegate void ActionDelegate();

        private static int Main()
        {
            Run("Win32StructSizes", delegate { TestStructSizes(); });
            Run("MathHelpers", delegate { TestMathHelpers(); });
            Run("ChineseTextPolylinesAndBBox", delegate { TestChineseText(); });
            Run("EnglishAndMixedText", delegate { TestEnglishAndMixedText(); });
            Run("ScaleProportionality", delegate { TestScaleProportionality(); });
            Run("MaxWidthClamp", delegate { TestMaxWidthClamp(); });
            Run("AlignmentAnchors", delegate { TestAlignmentAnchors(); });
            Run("Rotation90Degrees", delegate { TestRotation90(); });
            Run("EmptyWhitespaceAndInvalidHeight", delegate { TestEmptyAndInvalidInputs(); });
            Run("EscapedSpecialCharsAndCurveSteps", delegate { TestSpecialCharsAndCurveSteps(); });

            if (!string.IsNullOrEmpty(GdiTextPolylines.LastError))
            {
                Console.WriteLine("FAIL LastError: " + GdiTextPolylines.LastError);
                _failed++;
            }

            Console.WriteLine("SUMMARY: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, ActionDelegate test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond)
            {
                throw new InvalidOperationException(msg);
            }
        }

        private static void AssertEqual(int expected, int actual, string msg)
        {
            if (expected != actual)
            {
                throw new InvalidOperationException(msg + " (expected=" + expected + ", actual=" + actual + ")");
            }
        }

        private static void ComputeBBox(
            List<List<GdiPoint>> polys,
            out double minX,
            out double minY,
            out double maxX,
            out double maxY)
        {
            Assert(polys != null && polys.Count > 0, "polylines must be non-empty");
            bool first = true;
            minX = minY = maxX = maxY = 0.0;
            for (int c = 0; c < polys.Count; c++)
            {
                List<GdiPoint> poly = polys[c];
                Assert(poly != null && poly.Count >= 2, "each contour must have >= 2 points");
                for (int p = 0; p < poly.Count; p++)
                {
                    double px = poly[p].X;
                    double py = poly[p].Y;
                    Assert(!double.IsNaN(px) && !double.IsInfinity(px), "finite X");
                    Assert(!double.IsNaN(py) && !double.IsInfinity(py), "finite Y");
                    if (first)
                    {
                        minX = maxX = px;
                        minY = maxY = py;
                        first = false;
                    }
                    else
                    {
                        if (px < minX) minX = px;
                        if (px > maxX) maxX = px;
                        if (py < minY) minY = py;
                        if (py > maxY) maxY = py;
                    }
                }
            }
        }

        private static void TestStructSizes()
        {
            AssertEqual(4, Marshal.SizeOf(typeof(FIXED)), "FIXED size");
            AssertEqual(8, Marshal.SizeOf(typeof(POINTFX)), "POINTFX size");
            AssertEqual(16, Marshal.SizeOf(typeof(MAT2)), "MAT2 size");
            AssertEqual(8, Marshal.SizeOf(typeof(POINT)), "POINT size");
            AssertEqual(20, Marshal.SizeOf(typeof(GLYPHMETRICS)), "GLYPHMETRICS size");
            AssertEqual(16, Marshal.SizeOf(typeof(TTPOLYGONHEADER)), "TTPOLYGONHEADER size");
            AssertEqual(4, Marshal.SizeOf(typeof(TTPOLYCURVE)), "TTPOLYCURVE size");
            AssertEqual(92, Marshal.SizeOf(typeof(LOGFONTW)), "LOGFONTW size");
        }

        private static void TestMathHelpers()
        {
            Assert(Math.Abs(GdiTextPolylines.FixedToFloat(3, 32768) - 3.5) < 1e-6, "FixedToFloat 3.5");
            Assert(Math.Abs(GdiTextPolylines.FixedToFloat(-1, 32768) - (-0.5)) < 1e-6, "FixedToFloat -0.5");

            List<GdiPoint> q = GdiTextPolylines.SampleQBezier(
                new GdiPoint(0, 0), new GdiPoint(5, 10), new GdiPoint(10, 0), 4);
            Assert(q.Count == 4, "SampleQBezier returns steps points");
            Assert(Math.Abs(q[q.Count - 1].X - 10.0) < 1e-6 && Math.Abs(q[q.Count - 1].Y) < 1e-6,
                "SampleQBezier ends at p2");

            List<GdiPoint> dup = new List<GdiPoint>();
            dup.Add(new GdiPoint(0, 0));
            dup.Add(new GdiPoint(0, 0));
            dup.Add(new GdiPoint(10, 0));
            dup.Add(new GdiPoint(10, 10));
            dup.Add(new GdiPoint(0, 0));
            List<GdiPoint> deduped = GdiTextPolylines.DedupClosedPoly(dup);
            AssertEqual(3, deduped.Count, "DedupClosedPoly removes adjacent and closing duplicates");

            List<GdiPoint> collinear = new List<GdiPoint>();
            collinear.Add(new GdiPoint(0, 0));
            collinear.Add(new GdiPoint(5, 0));
            collinear.Add(new GdiPoint(10, 0));
            collinear.Add(new GdiPoint(10, 10));
            collinear.Add(new GdiPoint(0, 10));
            List<GdiPoint> simplified = GdiTextPolylines.SimplifyClosedGlyphPoly(collinear);
            Assert(simplified.Count <= 4, "SimplifyClosedGlyphPoly removes collinear midpoint");
        }

        private static void TestChineseText()
        {
            List<List<GdiPoint>> polys = GdiTextPolylines.TextToPolylines("川博科技", 0.0, 0.0, 20.0);
            double minX, minY, maxX, maxY;
            ComputeBBox(polys, out minX, out minY, out maxX, out maxY);
            double w = maxX - minX;
            double h = maxY - minY;
            Assert(h > 10.0 && h <= 20.5, "Chinese bbox height reasonable: " + h);
            Assert(w > h * 2.0, "4 Chinese chars wider than 2x height: " + w);
        }

        private static void TestEnglishAndMixedText()
        {
            List<List<GdiPoint>> en = GdiTextPolylines.TextToPolylines("ABC123", 10.0, 5.0, 10.0);
            double minX, minY, maxX, maxY;
            ComputeBBox(en, out minX, out minY, out maxX, out maxY);
            Assert(maxX - minX > 10.0 && maxY - minY > 4.0, "English bbox positive");

            List<List<GdiPoint>> mixed = GdiTextPolylines.TextToPolylines("PP/1.8 奶白", 0.0, 0.0, 15.0);
            ComputeBBox(mixed, out minX, out minY, out maxX, out maxY);
            Assert(maxX - minX > 30.0 && maxY - minY > 6.0 && maxY - minY <= 15.5, "Mixed bbox reasonable");
        }

        private static void TestScaleProportionality()
        {
            List<List<GdiPoint>> p10 = GdiTextPolylines.TextToPolylines("AB", 0.0, 0.0, 10.0);
            List<List<GdiPoint>> p20 = GdiTextPolylines.TextToPolylines("AB", 0.0, 0.0, 20.0);
            double x0, y0, x1, y1, a0, b0, a1, b1;
            ComputeBBox(p10, out x0, out y0, out x1, out y1);
            ComputeBBox(p20, out a0, out b0, out a1, out b1);
            double ratioW = (a1 - a0) / (x1 - x0);
            double ratioH = (b1 - b0) / (y1 - y0);
            Assert(ratioW > 1.9 && ratioW < 2.1, "width scales ~2x: " + ratioW);
            Assert(ratioH > 1.9 && ratioH < 2.1, "height scales ~2x: " + ratioH);
        }

        private static void TestMaxWidthClamp()
        {
            List<List<GdiPoint>> unclamped = GdiTextPolylines.TextToPolylines("ABCDEFGH", 0.0, 0.0, 20.0);
            double u0, uy0, u1, uy1;
            ComputeBBox(unclamped, out u0, out uy0, out u1, out uy1);
            Assert(u1 - u0 > 25.0, "unclamped width exceeds 25");

            List<List<GdiPoint>> clamped = GdiTextPolylines.TextToPolylines(
                "ABCDEFGH", 0.0, 0.0, 20.0, "top_center", 20.0, GdiTextPolylines.DEFAULT_FONT_NAME, 4, 0.0);
            double c0, cy0, c1, cy1;
            ComputeBBox(clamped, out c0, out cy0, out c1, out cy1);
            Assert(c1 - c0 <= 20.5, "clamped width <= maxWidth: " + (c1 - c0));
            Assert(cy1 - cy0 < uy1 - uy0, "clamped height shrinks proportionally");
        }

        private static void TestAlignmentAnchors()
        {
            double ax = 100.0;
            double ay = 50.0;
            double minX, minY, maxX, maxY;

            List<List<GdiPoint>> bl = GdiTextPolylines.TextToPolylines("H", ax, ay, 10.0, "bottom_left");
            ComputeBBox(bl, out minX, out minY, out maxX, out maxY);
            Assert(Math.Abs(minX - ax) < 0.2 && Math.Abs(minY - ay) < 0.2, "bottom_left anchor");

            List<List<GdiPoint>> cc = GdiTextPolylines.TextToPolylines("H", ax, ay, 10.0, "center");
            ComputeBBox(cc, out minX, out minY, out maxX, out maxY);
            Assert(Math.Abs((minX + maxX) * 0.5 - ax) < 0.2 && Math.Abs((minY + maxY) * 0.5 - ay) < 0.2,
                "center anchor");

            List<List<GdiPoint>> tc = GdiTextPolylines.TextToPolylines("H", ax, ay, 10.0, "top_center");
            ComputeBBox(tc, out minX, out minY, out maxX, out maxY);
            Assert(Math.Abs((minX + maxX) * 0.5 - ax) < 0.2 && Math.Abs(maxY - ay) < 0.2,
                "top_center anchor");
        }

        private static void TestRotation90()
        {
            List<List<GdiPoint>> r0 = GdiTextPolylines.TextToPolylines(
                "ABCD", 0.0, 0.0, 10.0, "center", null, GdiTextPolylines.DEFAULT_FONT_NAME, 4, 0.0);
            List<List<GdiPoint>> r90 = GdiTextPolylines.TextToPolylines(
                "ABCD", 0.0, 0.0, 10.0, "center", null, GdiTextPolylines.DEFAULT_FONT_NAME, 4, 90.0);
            double x0, y0, x1, y1, rx0, ry0, rx1, ry1;
            ComputeBBox(r0, out x0, out y0, out x1, out y1);
            ComputeBBox(r90, out rx0, out ry0, out rx1, out ry1);
            Assert(Math.Abs((x1 - x0) - (ry1 - ry0)) < 0.5, "90deg swaps width to height");
            Assert(Math.Abs((y1 - y0) - (rx1 - rx0)) < 0.5, "90deg swaps height to width");
        }

        private static void TestEmptyAndInvalidInputs()
        {
            AssertEqual(0, GdiTextPolylines.TextToPolylines(null, 0, 0, 10).Count, "null text");
            AssertEqual(0, GdiTextPolylines.TextToPolylines("", 0, 0, 10).Count, "empty text");
            AssertEqual(0, GdiTextPolylines.TextToPolylines("   \t\r\n  ", 0, 0, 10).Count, "whitespace text");
            AssertEqual(0, GdiTextPolylines.TextToPolylines("ABC", 0, 0, 0.0).Count, "zero height");
            AssertEqual(0, GdiTextPolylines.TextToPolylines("ABC", 0, 0, -5.0).Count, "negative height");
        }

        private static void TestSpecialCharsAndCurveSteps()
        {
            List<List<GdiPoint>> esc = GdiTextPolylines.TextToPolylines("A\tB\\C", 0.0, 0.0, 12.0);
            Assert(esc.Count > 0, "escaped/special chars produce outlines");

            List<List<GdiPoint>> lowSteps = GdiTextPolylines.TextToPolylines(
                "O", 0.0, 0.0, 12.0, "center", null, GdiTextPolylines.DEFAULT_FONT_NAME, 0, 0.0);
            Assert(lowSteps.Count > 0, "curveSteps=0 clamped safely");

            List<List<GdiPoint>> highSteps = GdiTextPolylines.TextToPolylines(
                "O", 0.0, 0.0, 12.0, "center", null, GdiTextPolylines.DEFAULT_FONT_NAME, 6, 0.0);
            Assert(highSteps.Count > 0, "curveSteps=6 succeeds");
        }
    }
}
