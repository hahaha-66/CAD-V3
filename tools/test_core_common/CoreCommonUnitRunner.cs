using System;
using System.Globalization;
using System.Text.RegularExpressions;
using PureCS.Core.Common;

internal static class CoreCommonUnitRunner
{
    private static int _passed;
    private static int _failed;

    private static void Assert(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        else
        {
            _failed++;
            Console.WriteLine("FAIL " + name);
        }
    }

    private static void AssertNear(double actual, double expected, double tol, string name)
    {
        bool ok = Math.Abs(actual - expected) <= tol;
        Assert(
            ok,
            name + " expected=" + expected.ToString("R", CultureInfo.InvariantCulture) +
            " actual=" + actual.ToString("R", CultureInfo.InvariantCulture));
    }

    private static void AssertEqual(string actual, string expected, string name)
    {
        bool ok = string.Equals(actual, expected, StringComparison.Ordinal);
        Assert(
            ok,
            name + " expected=[" + (expected ?? "<null>") + "] actual=[" + (actual ?? "<null>") + "]");
    }

    private static void TestIsFinite()
    {
        Assert(GeometryMath.IsFinite(0.0), "IsFinite zero");
        Assert(GeometryMath.IsFinite(-123.456), "IsFinite negative");
        Assert(!GeometryMath.IsFinite(double.NaN), "IsFinite NaN false");
        Assert(!GeometryMath.IsFinite(double.PositiveInfinity), "IsFinite +Inf false");
        Assert(!GeometryMath.IsFinite(double.NegativeInfinity), "IsFinite -Inf false");
    }

    private static void TestHypotAndDist()
    {
        AssertNear(GeometryMath.Hypot(3.0, 4.0), 5.0, 1e-12, "Hypot 3-4-5");
        AssertNear(GeometryMath.Hypot(-3.0, -4.0), 5.0, 1e-12, "Hypot negative 3-4-5");
        AssertNear(GeometryMath.Hypot(0.0, 0.0), 0.0, 0.0, "Hypot 0-0");
        Assert(double.IsNaN(GeometryMath.Hypot(double.NaN, double.PositiveInfinity)), "Hypot NaN before Inf");
        Assert(double.IsPositiveInfinity(GeometryMath.Hypot(1.0, double.NegativeInfinity)), "Hypot finite and -Inf");
        double big = GeometryMath.Hypot(1e200, 1e200);
        Assert(GeometryMath.IsFinite(big), "Hypot overflow-safe 1e200");
        AssertNear(big / 1e200, Math.Sqrt(2.0), 1e-12, "Hypot 1e200 magnitude");
        double tiny = GeometryMath.Hypot(3e-200, 4e-200);
        AssertNear(tiny / 1e-200, 5.0, 1e-12, "Hypot underflow-safe 3e-200/4e-200");

        AssertNear(GeometryMath.Dist(1.0, 2.0, 4.0, 6.0), 5.0, 1e-12, "Dist 3-4-5");
        AssertNear(GeometryMath.Dist(4.0, 6.0, 1.0, 2.0), 5.0, 1e-12, "Dist symmetry");
        AssertNear(GeometryMath.Dist(5.0, -7.0, 5.0, -7.0), 0.0, 0.0, "Dist zero");
    }

    private static void TestModulo()
    {
        AssertNear(GeometryMath.PosMod(7.5, 2.5), 0.0, 1e-12, "PosMod exact multiple");
        AssertNear(GeometryMath.PosMod(-0.25, 1.0), 0.75, 1e-12, "PosMod negative wrap");
        Assert(GeometryMath.PosMod(-1e-17, 1.0) == 0.0, "PosMod tiny negative clamps to 0");
        Assert(double.IsNaN(GeometryMath.PosMod(double.NaN, 1.0)), "PosMod NaN stays NaN");

        Assert(GeometryMath.PosModInt(5, 3) == 2, "PosModInt positive");
        Assert(GeometryMath.PosModInt(-1, 4) == 3, "PosModInt negative");
        Assert(GeometryMath.PosModInt(-8, 4) == 0, "PosModInt exact negative multiple");

        AssertNear(GeometryMath.PyMod(-1.0, 3.0), 2.0, 1e-12, "PyMod neg over pos");
        AssertNear(GeometryMath.PyMod(1.0, -3.0), -2.0, 1e-12, "PyMod pos over neg");
        AssertNear(GeometryMath.PyMod(-1.0, -3.0), -1.0, 1e-12, "PyMod neg over neg");
        Assert(GeometryMath.PyMod(-1e-17, 1.0) == 1.0, "PyMod tiny neg matches Python pct");
        Assert(GeometryMath.PyMod(6.0, -3.0) == 0.0, "PyMod exact multiple negative divisor");
    }

    private static void TestArcSweepDelta()
    {
        double twoPi = 2.0 * Math.PI;
        AssertNear(GeometryMath.ArcSweepDelta(Math.PI * 0.5, 0.0, Math.PI), Math.PI * 0.5, 1e-12, "ArcSweepDelta CCW");
        AssertNear(GeometryMath.ArcSweepDelta(-Math.PI * 0.5, 0.0, -Math.PI), Math.PI * 0.5, 1e-12, "ArcSweepDelta CW");
        AssertNear(GeometryMath.ArcSweepDelta(twoPi - 1e-10, 0.0, 1.0, 1e-9), -1e-10, 1e-15, "ArcSweepDelta wrap tol");
        AssertNear(GeometryMath.ArcSweepDelta(-1e-17, 0.0, 1.0, 1e-9), 0.0, 1e-15, "ArcSweepDelta tiny neg");
    }

    private static void TestMTextNormalizer()
    {
        AssertEqual(MTextNormalizer.CleanLabel(null), "", "CleanLabel null");
        AssertEqual(MTextNormalizer.CleanLabel(@"{\pt200;W2}"), "W2", "CleanLabel preserves W2 with para fmt");
        AssertEqual(MTextNormalizer.CleanLabel(@"A1\P{\fSimSun;note}"), "A1 note", "CleanLabel paragraph break before fmt");
        AssertEqual(MTextNormalizer.CleanLabel("%%u\\LA2\\l\\~  B3\r\nC4"), "A2 B3 C4", "CleanLabel underline/flags/crlf/spaces");
        AssertEqual(MTextNormalizer.CleanLabel(@"{\H1.2x;\C1;Q6}"), "Q6", "CleanLabel nested braces and ctrl");

        AssertEqual(MTextNormalizer.StripCadText(null), "", "StripCadText null");
        AssertEqual(
            MTextNormalizer.StripCadText(@"{\pt200;\fArial|b0;\C1;\H3.5;120%%c\P\S+0.1/-0.1;}"),
            "120Ø\n+0.1/-0.1",
            "StripCadText full MTEXT");
        AssertEqual(
            MTextNormalizer.StripCadText(@"90%%d %%P0.5\~mm"),
            "90° ±0.5 mm",
            "StripCadText special symbols and tilde");

        Regex[] regexes = new Regex[]
        {
            MTextNormalizer.ParaFormatRegex,
            MTextNormalizer.StackRegex,
            MTextNormalizer.TypedCtrlRegex,
            MTextNormalizer.GeneralCtrlRegex,
            MTextNormalizer.FormatRegex,
            MTextNormalizer.StyleFlagStripRegex,
            MTextNormalizer.StyleFlagSpaceRegex,
            MTextNormalizer.AcadUnderlineRegex,
            MTextNormalizer.MultiSpaceRegex
        };
        bool noneCompiled = true;
        for (int i = 0; i < regexes.Length; i++)
        {
            if ((regexes[i].Options & RegexOptions.Compiled) != 0)
            {
                noneCompiled = false;
                break;
            }
        }
        Assert(noneCompiled, "MTextNormalizer has zero RegexOptions.Compiled");
    }

    public static int Main()
    {
        TestIsFinite();
        TestHypotAndDist();
        TestModulo();
        TestArcSweepDelta();
        TestMTextNormalizer();
        Console.WriteLine("CORE_COMMON_TESTS passed=" + _passed + " failed=" + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
