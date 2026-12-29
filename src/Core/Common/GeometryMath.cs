using System;

namespace PureCS.Core.Common
{
    /// <summary>
    /// Shared overflow-safe numeric and angular primitives for PureCS.Core modules.
    /// Zero dependency on Autodesk, WinForms, Reflection, or other PureCS layers.
    /// </summary>
    public static class GeometryMath
    {
        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        // Overflow/underflow-safe hypot matching existing Core implementations
        // (checks NaN before Infinity for bit-exact parity across all Core modules).
        public static double Hypot(double dx, double dy)
        {
            if (double.IsNaN(dx) || double.IsNaN(dy))
            {
                return double.NaN;
            }
            if (double.IsInfinity(dx) || double.IsInfinity(dy))
            {
                return double.PositiveInfinity;
            }
            double ax = Math.Abs(dx);
            double ay = Math.Abs(dy);
            if (ax < ay)
            {
                double tmp = ax;
                ax = ay;
                ay = tmp;
            }
            if (ax == 0.0)
            {
                return 0.0;
            }
            double r = ay / ax;
            return ax * Math.Sqrt(1.0 + r * r);
        }

        public static double Dist(double x1, double y1, double x2, double y2)
        {
            return Hypot(x1 - x2, y1 - y2);
        }

        // Positive modulo into [0, modulus) for positive modulus.
        public static double PosMod(double value, double modulus)
        {
            double r = value % modulus;
            if (r < 0.0)
            {
                r += modulus;
            }
            if (r >= modulus)
            {
                r = 0.0;
            }
            return r;
        }

        public static int PosModInt(int value, int modulus)
        {
            int r = value % modulus;
            return r < 0 ? r + modulus : r;
        }

        // Python-style floating-point modulo supporting both positive and negative divisors.
        public static double PyMod(double value, double divisor)
        {
            double result = value % divisor;
            if (result != 0.0 && ((result < 0.0) != (divisor < 0.0)))
            {
                result += divisor;
            }
            return result;
        }

        // V2 Source: src/acut_geometry.py:33-47 (arc_sweep_delta)
        public static double ArcSweepDelta(double ang, double startAngle, double sweep, double tol)
        {
            double twoPi = 2.0 * Math.PI;
            double d = sweep > 0.0
                ? PosMod(ang - startAngle, twoPi)
                : PosMod(startAngle - ang, twoPi);
            if (d > twoPi - tol)
            {
                d -= twoPi;
            }
            return d;
        }

        public static double ArcSweepDelta(double ang, double startAngle, double sweep)
        {
            return ArcSweepDelta(ang, startAngle, sweep, 1e-9);
        }
    }
}
