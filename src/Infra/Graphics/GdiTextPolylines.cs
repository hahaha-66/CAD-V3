using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PureCS.Infra.Graphics
{
    /// <summary>
    /// Simple 2D point in GDI font units or world coordinates.
    /// Zero-dependency value type compatible with .NET 2.0 / C# 2.0.
    /// </summary>
    public struct GdiPoint
    {
        public double X;
        public double Y;

        public GdiPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Cached glyph outline entry (advance width and closed contours in GDI font units).
    /// </summary>
    public struct GlyphData
    {
        public double AdvanceX;
        public List<List<GdiPoint>> Contours;

        public GlyphData(double advanceX, List<List<GdiPoint>> contours)
        {
            AdvanceX = advanceX;
            Contours = contours;
        }
    }

    /// <summary>
    /// Win32 GDI32 FIXED 16.16 fixed-point number.
    /// V2 Source: src/layout_cad_text.py:29-30 (_FIXED)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FIXED
    {
        public ushort fract;
        public short value;

        public FIXED(ushort fract, short value)
        {
            this.fract = fract;
            this.value = value;
        }
    }

    /// <summary>
    /// Win32 GDI32 POINTFX coordinate pair.
    /// V2 Source: src/layout_cad_text.py:33-34 (_POINTFX)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct POINTFX
    {
        public FIXED x;
        public FIXED y;

        public POINTFX(FIXED x, FIXED y)
        {
            this.x = x;
            this.y = y;
        }
    }

    /// <summary>
    /// Win32 GDI32 MAT2 2x2 transformation matrix.
    /// V2 Source: src/layout_cad_text.py:37-41 (_MAT2)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MAT2
    {
        public FIXED eM11;
        public FIXED eM12;
        public FIXED eM21;
        public FIXED eM22;

        public MAT2(FIXED eM11, FIXED eM12, FIXED eM21, FIXED eM22)
        {
            this.eM11 = eM11;
            this.eM12 = eM12;
            this.eM21 = eM21;
            this.eM22 = eM22;
        }
    }

    /// <summary>
    /// Win32 GDI32 POINT (32-bit x/y integers on Win32 x86).
    /// V2 Source: src/layout_cad_text.py:44-45 (_POINT)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int x;
        public int y;
    }

    /// <summary>
    /// Win32 GDI32 GLYPHMETRICS structure.
    /// V2 Source: src/layout_cad_text.py:48-55 (_GLYPHMETRICS)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GLYPHMETRICS
    {
        public uint gmBlackBoxX;
        public uint gmBlackBoxY;
        public POINT gmptGlyphOrigin;
        public short gmCellIncX;
        public short gmCellIncY;
    }

    /// <summary>
    /// Win32 GDI32 TTPOLYGONHEADER structure (16 bytes).
    /// V2 Source: src/layout_cad_text.py:254-260 (header layout in _get_char_glyph)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TTPOLYGONHEADER
    {
        public uint cb;
        public uint dwType;
        public POINTFX pfxStart;
    }

    /// <summary>
    /// Win32 GDI32 TTPOLYCURVE header structure (4 bytes before apfx array).
    /// V2 Source: src/layout_cad_text.py:262-270 (curve layout in _get_char_glyph)
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TTPOLYCURVE
    {
        public ushort wType;
        public ushort cpfx;
    }

    /// <summary>
    /// Win32 GDI32 LOGFONTW structure (92 bytes, Unicode, XP SP3 compatible).
    /// Declared for full Win32 GDI32 TrueType struct parity.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct LOGFONTW
    {
        public int lfHeight;
        public int lfWidth;
        public int lfEscapement;
        public int lfOrientation;
        public int lfWeight;
        public byte lfItalic;
        public byte lfUnderline;
        public byte lfStrikeOut;
        public byte lfCharSet;
        public byte lfOutPrecision;
        public byte lfClipPrecision;
        public byte lfQuality;
        public byte lfPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string lfFaceName;
    }

    /// <summary>
    /// Pure Win32 GDI TrueType glyph outline extractor (C# 2.0 / .NET 2.0 / XP SP3 compatible).
    /// Renders text as standard closed LWPOLYLINE contours so JDPaint 5.21 displays
    /// Chinese/English/digits identically without depending on any SHX/TTF font.
    /// Mirrored 1:1 from V2 src/layout_cad_text.py.
    /// </summary>
    public static class GdiTextPolylines
    {
        public const int GGO_NATIVE = 2;
        public const int TT_PRIM_LINE = 1;
        public const int TT_PRIM_QSPLINE = 2;
        public const int TT_PRIM_CSPLINE = 3;
        public const int GLYPH_SAMPLE_PX = 256;
        public const string DEFAULT_FONT_NAME = "SimSun";
        public const string DEFAULT_ALIGN = "top_center";
        public const int DEFAULT_CURVE_STEPS = 4;

        private const int GLYPH_CACHE_LIMIT = 512;
        private const uint GDI_ERROR = 0xFFFFFFFFu;
        private const int FW_NORMAL = 400;
        private const uint DEFAULT_CHARSET = 1u;
        private const uint OUT_TT_ONLY_PRECIS = 7u;

        private struct GlyphCacheKey : IEquatable<GlyphCacheKey>
        {
            public readonly string FontName;
            public readonly int CodePoint;
            public readonly int CurveSteps;

            public GlyphCacheKey(string fontName, int codePoint, int curveSteps)
            {
                FontName = fontName ?? "";
                CodePoint = codePoint;
                CurveSteps = curveSteps;
            }

            public bool Equals(GlyphCacheKey other)
            {
                return CodePoint == other.CodePoint &&
                    CurveSteps == other.CurveSteps &&
                    string.Equals(FontName, other.FontName, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is GlyphCacheKey && Equals((GlyphCacheKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = FontName != null ? FontName.GetHashCode() : 0;
                    hash = (hash * 397) ^ CodePoint;
                    hash = (hash * 397) ^ CurveSteps;
                    return hash;
                }
            }
        }

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<GlyphCacheKey, GlyphData> GlyphCache =
            new Dictionary<GlyphCacheKey, GlyphData>();

        private static readonly object GdiInitLock = new object();
        private static bool _gdiInitDone = false;
        private static bool _gdiReady = false;
        private static string _lastError = "";

        public static string LastError
        {
            get { return _lastError; }
        }

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern int DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFontW(
            int nHeight,
            int nWidth,
            int nEscapement,
            int nOrientation,
            int fnWeight,
            uint fdwItalic,
            uint fdwUnderline,
            uint fdwStrikeOut,
            uint fdwCharSet,
            uint fdwOutputPrecision,
            uint fdwClipPrecision,
            uint fdwQuality,
            uint fdwPitchAndFamily,
            string lpszFace);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern int DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetGlyphOutlineW(
            IntPtr hdc,
            uint uChar,
            uint uFormat,
            out GLYPHMETRICS lpgm,
            uint cbBuffer,
            byte[] lpvBuffer,
            ref MAT2 lpmat2);

        // V2 Source: src/layout_cad_text.py:9-10 (_text)
        public static string NormalizeText(object value)
        {
            return value == null ? "" : value.ToString();
        }

        // V2 Source: src/layout_cad_text.py:58-59 (_fixed_to_float)
        public static double FixedToFloat(short valShort, ushort fractUshort)
        {
            return (double)valShort + (double)fractUshort / 65536.0;
        }

        // V2 Source: src/layout_cad_text.py:62-64 (_unpack_pointfx)
        public static GdiPoint UnpackPointFx(byte[] buf, int offset)
        {
            ushort fxFrac = ReadUInt16LE(buf, offset);
            short fxVal = ReadInt16LE(buf, offset + 2);
            ushort fyFrac = ReadUInt16LE(buf, offset + 4);
            short fyVal = ReadInt16LE(buf, offset + 6);
            return new GdiPoint(FixedToFloat(fxVal, fxFrac), FixedToFloat(fyVal, fyFrac));
        }

        // V2 Source: src/layout_cad_text.py:67-101 (_init_gdi32)
        public static bool InitGdi32()
        {
            lock (GdiInitLock)
            {
                if (_gdiInitDone)
                {
                    return _gdiReady;
                }
                _gdiInitDone = true;
                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    _gdiReady = false;
                    _lastError = "Non-NT platform is not supported for Win32 GDI32 glyph extraction.";
                    return false;
                }
                try
                {
                    // Probe gdi32.dll entry point resolution on startup (matches ctypes binding check)
                    IntPtr probeDc = CreateCompatibleDC(IntPtr.Zero);
                    if (probeDc != IntPtr.Zero)
                    {
                        DeleteDC(probeDc);
                    }
                    _lastError = "";
                    _gdiReady = true;
                    return true;
                }
                catch (Exception ex)
                {
                    _gdiReady = false;
                    _lastError = ex.ToString();
                    Trace.TraceWarning("GdiTextPolylines.InitGdi32 failed: " + ex.Message);
                    return false;
                }
            }
        }

        // V2 Source: src/layout_cad_text.py:104-112 (_sample_qbezier)
        public static List<GdiPoint> SampleQBezier(GdiPoint p0, GdiPoint p1, GdiPoint p2, int steps)
        {
            if (steps < 1)
            {
                steps = 1;
            }
            List<GdiPoint> output = new List<GdiPoint>(steps);
            for (int k = 1; k <= steps; k++)
            {
                double t = (double)k / (double)steps;
                double u = 1.0 - t;
                double x = u * u * p0.X + 2.0 * u * t * p1.X + t * t * p2.X;
                double y = u * u * p0.Y + 2.0 * u * t * p1.Y + t * t * p2.Y;
                output.Add(new GdiPoint(x, y));
            }
            return output;
        }

        // V2 Source: src/layout_cad_text.py:115-124 (_dedup_closed_poly)
        public static List<GdiPoint> DedupClosedPoly(List<GdiPoint> pts)
        {
            return DedupClosedPoly(pts, 1.0e-3);
        }

        // V2 Source: src/layout_cad_text.py:115-124 (_dedup_closed_poly)
        public static List<GdiPoint> DedupClosedPoly(List<GdiPoint> pts, double tol)
        {
            List<GdiPoint> clean = new List<GdiPoint>();
            if (pts == null)
            {
                return clean;
            }
            for (int i = 0; i < pts.Count; i++)
            {
                double x = pts[i].X;
                double y = pts[i].Y;
                if (clean.Count == 0 ||
                    Math.Abs(x - clean[clean.Count - 1].X) > tol ||
                    Math.Abs(y - clean[clean.Count - 1].Y) > tol)
                {
                    clean.Add(new GdiPoint(x, y));
                }
            }
            while (clean.Count >= 2 &&
                   Math.Abs(clean[0].X - clean[clean.Count - 1].X) <= tol &&
                   Math.Abs(clean[0].Y - clean[clean.Count - 1].Y) <= tol)
            {
                clean.RemoveAt(clean.Count - 1);
            }
            return clean.Count >= 3 ? clean : new List<GdiPoint>();
        }

        // V2 Source: src/layout_cad_text.py:127-196 (_simplify_closed_glyph_poly)
        public static List<GdiPoint> SimplifyClosedGlyphPoly(List<GdiPoint> pts)
        {
            return SimplifyClosedGlyphPoly(pts, 0.08, 0.01);
        }

        // V2 Source: src/layout_cad_text.py:127-196 (_simplify_closed_glyph_poly)
        public static List<GdiPoint> SimplifyClosedGlyphPoly(
            List<GdiPoint> pts,
            double minSeg,
            double collinearTol)
        {
            List<GdiPoint> clean = DedupClosedPoly(pts, 1.0e-3);
            if (clean.Count == 0)
            {
                return clean;
            }
            double minSegSq = minSeg * minSeg;
            // 1) Iteratively merge adjacent vertices closer than minSeg (incl. closing edge)
            while (clean.Count > 3)
            {
                bool changed = false;
                List<GdiPoint> output = new List<GdiPoint>(clean.Count);
                output.Add(clean[0]);
                int n = clean.Count;
                for (int i = 1; i < n; i++)
                {
                    GdiPoint prev = output[output.Count - 1];
                    GdiPoint cur = clean[i];
                    double dx = cur.X - prev.X;
                    double dy = cur.Y - prev.Y;
                    if (dx * dx + dy * dy < minSegSq && (output.Count + (n - i - 1)) >= 3)
                    {
                        changed = true;
                        continue;
                    }
                    output.Add(cur);
                }
                // Check closing edge (last -> first)
                while (output.Count > 3)
                {
                    GdiPoint first = output[0];
                    GdiPoint last = output[output.Count - 1];
                    double dx = first.X - last.X;
                    double dy = first.Y - last.Y;
                    if (dx * dx + dy * dy < minSegSq)
                    {
                        output.RemoveAt(output.Count - 1);
                        changed = true;
                    }
                    else
                    {
                        break;
                    }
                }
                clean = output;
                if (!changed)
                {
                    break;
                }
            }
            // 2) Remove collinear redundant interior vertices (flat angle only)
            double tol = collinearTol;
            if (tol > 0.0)
            {
                for (int pass = 0; pass < 4; pass++)
                {
                    int n = clean.Count;
                    if (n <= 3)
                    {
                        break;
                    }
                    List<GdiPoint> keep = new List<GdiPoint>(n);
                    bool removed = false;
                    for (int i = 0; i < n; i++)
                    {
                        if (keep.Count + (n - i) <= 3)
                        {
                            keep.Add(clean[i]);
                            continue;
                        }
                        GdiPoint prev = keep.Count > 0 ? keep[keep.Count - 1] : clean[n - 1];
                        GdiPoint cur = clean[i];
                        GdiPoint nxt = clean[(i + 1) % n];
                        double v1x = cur.X - prev.X;
                        double v1y = cur.Y - prev.Y;
                        double v2x = nxt.X - cur.X;
                        double v2y = nxt.Y - cur.Y;
                        // Only drop when angle is flat (v1 dot v2 > 0) so spikes stay intact
                        if (v1x * v2x + v1y * v2y > 0.0)
                        {
                            double sx = nxt.X - prev.X;
                            double sy = nxt.Y - prev.Y;
                            double segLen = Hypot(sx, sy);
                            if (segLen > 1.0e-9)
                            {
                                double perp = Math.Abs(
                                    sx * (prev.Y - cur.Y) - (prev.X - cur.X) * sy) / segLen;
                                if (perp < tol)
                                {
                                    removed = true;
                                    continue;
                                }
                            }
                        }
                        keep.Add(cur);
                    }
                    if (!removed)
                    {
                        break;
                    }
                    clean = keep;
                }
            }
            return clean.Count >= 3 ? clean : new List<GdiPoint>();
        }

        // V2 Source: src/layout_cad_text.py:199-316 (_get_char_glyph)
        public static GlyphData GetCharGlyph(int codePoint)
        {
            return GetCharGlyph(codePoint, DEFAULT_FONT_NAME, DEFAULT_CURVE_STEPS, IntPtr.Zero);
        }

        // V2 Source: src/layout_cad_text.py:199-316 (_get_char_glyph)
        public static GlyphData GetCharGlyph(
            int codePoint,
            string fontName,
            int curveSteps,
            IntPtr hdc)
        {
            if (curveSteps < 1)
            {
                curveSteps = 1;
            }
            string actualFont = fontName ?? DEFAULT_FONT_NAME;
            GlyphCacheKey key = new GlyphCacheKey(actualFont, codePoint, curveSteps);
            lock (CacheLock)
            {
                GlyphData cached;
                if (GlyphCache.TryGetValue(key, out cached))
                {
                    return cached;
                }
            }

            if (!InitGdi32())
            {
                return new GlyphData((double)GLYPH_SAMPLE_PX * 0.5, new List<List<GdiPoint>>());
            }

            bool ownsDc = hdc == IntPtr.Zero;
            IntPtr workDc = hdc;
            if (ownsDc)
            {
                workDc = CreateCompatibleDC(IntPtr.Zero);
                if (workDc == IntPtr.Zero)
                {
                    return new GlyphData((double)GLYPH_SAMPLE_PX * 0.5, new List<List<GdiPoint>>());
                }
            }

            IntPtr hfont = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                if (ownsDc)
                {
                    // DEFAULT_CHARSET=1, OUT_TT_ONLY_PRECIS=7, FW_NORMAL=400
                    hfont = CreateFontW(
                        -GLYPH_SAMPLE_PX, 0, 0, 0, FW_NORMAL,
                        0u, 0u, 0u, DEFAULT_CHARSET, OUT_TT_ONLY_PRECIS,
                        0u, 0u, 0u, actualFont);
                    if (hfont == IntPtr.Zero)
                    {
                        return new GlyphData((double)GLYPH_SAMPLE_PX * 0.5, new List<List<GdiPoint>>());
                    }
                    oldObj = SelectObject(workDc, hfont);
                }

                GLYPHMETRICS gm;
                MAT2 mat2 = new MAT2(
                    new FIXED(0, 1), new FIXED(0, 0),
                    new FIXED(0, 0), new FIXED(0, 1));
                uint size = GetGlyphOutlineW(
                    workDc, (uint)codePoint, (uint)GGO_NATIVE,
                    out gm, 0u, null, ref mat2);
                if (size == GDI_ERROR)
                {
                    GlyphData errRes = new GlyphData(
                        (double)GLYPH_SAMPLE_PX * 0.5,
                        new List<List<GdiPoint>>());
                    StoreGlyphCache(key, errRes);
                    return errRes;
                }

                double adv = gm.gmCellIncX > 0
                    ? (double)gm.gmCellIncX
                    : (double)GLYPH_SAMPLE_PX * 0.5;
                if (size == 0u)
                {
                    GlyphData emptyRes = new GlyphData(adv, new List<List<GdiPoint>>());
                    StoreGlyphCache(key, emptyRes);
                    return emptyRes;
                }

                byte[] buf = new byte[size];
                uint got = GetGlyphOutlineW(
                    workDc, (uint)codePoint, (uint)GGO_NATIVE,
                    out gm, size, buf, ref mat2);
                if (got == GDI_ERROR)
                {
                    GlyphData errRes = new GlyphData(adv, new List<List<GdiPoint>>());
                    StoreGlyphCache(key, errRes);
                    return errRes;
                }

                int total = (int)(got < (uint)buf.Length ? got : (uint)buf.Length);
                List<List<GdiPoint>> contours = new List<List<GdiPoint>>();
                int pos = 0;
                while (pos + 16 <= total)
                {
                    uint cb = ReadUInt32LE(buf, pos);
                    if (cb < 16u || (long)pos + (long)cb > (long)total)
                    {
                        break;
                    }
                    GdiPoint startPt = UnpackPointFx(buf, pos + 8);
                    List<GdiPoint> pts = new List<GdiPoint>();
                    pts.Add(startPt);
                    GdiPoint curPt = startPt;
                    int cpos = pos + 16;
                    int endPos = pos + (int)cb;
                    while (cpos + 4 <= endPos)
                    {
                        ushort wType = ReadUInt16LE(buf, cpos);
                        ushort cpfx = ReadUInt16LE(buf, cpos + 2);
                        cpos += 4;
                        if ((long)cpos + (long)cpfx * 8L > (long)endPos)
                        {
                            break;
                        }
                        List<GdiPoint> cpts = new List<GdiPoint>(cpfx);
                        for (int idx = 0; idx < cpfx; idx++)
                        {
                            cpts.Add(UnpackPointFx(buf, cpos + idx * 8));
                        }
                        cpos += cpfx * 8;
                        if (wType == TT_PRIM_LINE)
                        {
                            for (int idx = 0; idx < cpts.Count; idx++)
                            {
                                pts.Add(cpts[idx]);
                                curPt = cpts[idx];
                            }
                        }
                        else if (wType == TT_PRIM_QSPLINE)
                        {
                            if (cpts.Count == 1)
                            {
                                pts.Add(cpts[0]);
                                curPt = cpts[0];
                            }
                            else
                            {
                                for (int i = 0; i < cpts.Count - 1; i++)
                                {
                                    GdiPoint ctrl = cpts[i];
                                    GdiPoint nxt = cpts[i + 1];
                                    GdiPoint onPt;
                                    if (i < cpts.Count - 2)
                                    {
                                        onPt = new GdiPoint(
                                            (ctrl.X + nxt.X) * 0.5,
                                            (ctrl.Y + nxt.Y) * 0.5);
                                    }
                                    else
                                    {
                                        onPt = nxt;
                                    }
                                    List<GdiPoint> seg = SampleQBezier(curPt, ctrl, onPt, curveSteps);
                                    pts.AddRange(seg);
                                    curPt = onPt;
                                }
                            }
                        }
                        else
                        {
                            // TT_PRIM_CSPLINE and any other primitive type: append directly (matches V2)
                            for (int idx = 0; idx < cpts.Count; idx++)
                            {
                                pts.Add(cpts[idx]);
                                curPt = cpts[idx];
                            }
                        }
                    }
                    List<GdiPoint> cleaned = DedupClosedPoly(pts, 1.0e-3);
                    if (cleaned.Count > 0)
                    {
                        contours.Add(cleaned);
                    }
                    pos = endPos;
                }

                GlyphData result = new GlyphData(adv, contours);
                StoreGlyphCache(key, result);
                return result;
            }
            finally
            {
                if (ownsDc)
                {
                    if (oldObj != IntPtr.Zero)
                    {
                        SelectObject(workDc, oldObj);
                    }
                    if (hfont != IntPtr.Zero)
                    {
                        DeleteObject(hfont);
                    }
                    DeleteDC(workDc);
                }
            }
        }

        // V2 Source: src/layout_cad_text.py:319-427 (text_to_polylines)
        public static List<List<GdiPoint>> TextToPolylines(
            string text,
            double x,
            double y,
            double height)
        {
            return TextToPolylines(
                text, x, y, height,
                DEFAULT_ALIGN, null, DEFAULT_FONT_NAME, DEFAULT_CURVE_STEPS, 0.0);
        }

        // V2 Source: src/layout_cad_text.py:319-427 (text_to_polylines)
        public static List<List<GdiPoint>> TextToPolylines(
            string text,
            double x,
            double y,
            double height,
            string align)
        {
            return TextToPolylines(
                text, x, y, height,
                align, null, DEFAULT_FONT_NAME, DEFAULT_CURVE_STEPS, 0.0);
        }

        // V2 Source: src/layout_cad_text.py:319-427 (text_to_polylines)
        public static List<List<GdiPoint>> TextToPolylines(
            string text,
            double x,
            double y,
            double height,
            string align,
            double? maxWidth,
            string fontName,
            int curveSteps,
            double rotationDeg)
        {
            string raw = NormalizeText(text).Trim();
            if (raw.Length == 0 || height <= 0.0)
            {
                return new List<List<GdiPoint>>();
            }

            int actualCurveSteps = curveSteps < 1 ? 1 : curveSteps;
            string actualFont = fontName ?? DEFAULT_FONT_NAME;
            List<int> codePoints = EnumerateCodePoints(raw);
            bool hasUncached = false;
            lock (CacheLock)
            {
                for (int i = 0; i < codePoints.Count; i++)
                {
                    GlyphCacheKey key = new GlyphCacheKey(actualFont, codePoints[i], actualCurveSteps);
                    if (!GlyphCache.ContainsKey(key))
                    {
                        hasUncached = true;
                        break;
                    }
                }
            }

            bool gdiOk = hasUncached && InitGdi32();
            IntPtr hdc = IntPtr.Zero;
            IntPtr hfont = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            List<List<GdiPoint>> rawPolys = new List<List<GdiPoint>>();
            double penX = 0.0;
            try
            {
                if (gdiOk)
                {
                    hdc = CreateCompatibleDC(IntPtr.Zero);
                    if (hdc != IntPtr.Zero)
                    {
                        hfont = CreateFontW(
                            -GLYPH_SAMPLE_PX, 0, 0, 0, FW_NORMAL,
                            0u, 0u, 0u, DEFAULT_CHARSET, OUT_TT_ONLY_PRECIS,
                            0u, 0u, 0u, actualFont);
                        if (hfont != IntPtr.Zero)
                        {
                            oldObj = SelectObject(hdc, hfont);
                        }
                        else
                        {
                            DeleteDC(hdc);
                            hdc = IntPtr.Zero;
                            gdiOk = false;
                        }
                    }
                    else
                    {
                        gdiOk = false;
                    }
                }

                for (int i = 0; i < codePoints.Count; i++)
                {
                    GlyphData glyph;
                    bool cachedHit = false;
                    lock (CacheLock)
                    {
                        cachedHit = GlyphCache.TryGetValue(
                            new GlyphCacheKey(actualFont, codePoints[i], actualCurveSteps),
                            out glyph);
                    }
                    if (!cachedHit)
                    {
                        if (!gdiOk)
                        {
                            penX += (double)GLYPH_SAMPLE_PX * 0.5;
                            continue;
                        }
                        glyph = GetCharGlyph(codePoints[i], actualFont, actualCurveSteps, hdc);
                    }
                    List<List<GdiPoint>> contours = glyph.Contours;
                    for (int c = 0; c < contours.Count; c++)
                    {
                        List<GdiPoint> poly = contours[c];
                        List<GdiPoint> shifted = new List<GdiPoint>(poly.Count);
                        for (int p = 0; p < poly.Count; p++)
                        {
                            shifted.Add(new GdiPoint(poly[p].X + penX, poly[p].Y));
                        }
                        rawPolys.Add(shifted);
                    }
                    penX += glyph.AdvanceX;
                }
            }
            finally
            {
                if (gdiOk && hdc != IntPtr.Zero)
                {
                    if (oldObj != IntPtr.Zero)
                    {
                        SelectObject(hdc, oldObj);
                    }
                    if (hfont != IntPtr.Zero)
                    {
                        DeleteObject(hfont);
                    }
                    DeleteDC(hdc);
                }
            }

            if (rawPolys.Count == 0)
            {
                return new List<List<GdiPoint>>();
            }

            double minX = rawPolys[0][0].X;
            double maxX = minX;
            double minY = rawPolys[0][0].Y;
            double maxY = minY;
            for (int c = 0; c < rawPolys.Count; c++)
            {
                List<GdiPoint> poly = rawPolys[c];
                for (int p = 0; p < poly.Count; p++)
                {
                    double px = poly[p].X;
                    double py = poly[p].Y;
                    if (px < minX) minX = px;
                    if (px > maxX) maxX = px;
                    if (py < minY) minY = py;
                    if (py > maxY) maxY = py;
                }
            }

            double rawW = Math.Max(1.0e-3, maxX - minX);
            double rawH = Math.Max((double)GLYPH_SAMPLE_PX * 0.45, maxY - minY);

            double scale = height / rawH;
            if (maxWidth.HasValue && maxWidth.Value > 0.0)
            {
                if (rawW * scale > maxWidth.Value)
                {
                    scale = maxWidth.Value / rawW;
                }
            }

            double cx0 = (minX + maxX) * 0.5;
            double cy0 = (minY + maxY) * 0.5;
            List<List<GdiPoint>> scaledPolys = new List<List<GdiPoint>>(rawPolys.Count);
            if (Math.Abs(rotationDeg) > 1.0e-6)
            {
                double rad = rotationDeg * (Math.PI / 180.0);
                double cosA = Math.Cos(rad);
                double sinA = Math.Sin(rad);
                for (int c = 0; c < rawPolys.Count; c++)
                {
                    List<GdiPoint> poly = rawPolys[c];
                    List<GdiPoint> pts = new List<GdiPoint>(poly.Count);
                    for (int p = 0; p < poly.Count; p++)
                    {
                        double lx = (poly[p].X - cx0) * scale;
                        double ly = (poly[p].Y - cy0) * scale;
                        pts.Add(new GdiPoint(
                            lx * cosA - ly * sinA,
                            lx * sinA + ly * cosA));
                    }
                    scaledPolys.Add(pts);
                }
            }
            else
            {
                for (int c = 0; c < rawPolys.Count; c++)
                {
                    List<GdiPoint> poly = rawPolys[c];
                    List<GdiPoint> pts = new List<GdiPoint>(poly.Count);
                    for (int p = 0; p < poly.Count; p++)
                    {
                        pts.Add(new GdiPoint(
                            (poly[p].X - cx0) * scale,
                            (poly[p].Y - cy0) * scale));
                    }
                    scaledPolys.Add(pts);
                }
            }

            double sMinX = scaledPolys[0][0].X;
            double sMaxX = sMinX;
            double sMinY = scaledPolys[0][0].Y;
            double sMaxY = sMinY;
            for (int c = 0; c < scaledPolys.Count; c++)
            {
                List<GdiPoint> poly = scaledPolys[c];
                for (int p = 0; p < poly.Count; p++)
                {
                    double px = poly[p].X;
                    double py = poly[p].Y;
                    if (px < sMinX) sMinX = px;
                    if (px > sMaxX) sMaxX = px;
                    if (py < sMinY) sMinY = py;
                    if (py > sMaxY) sMaxY = py;
                }
            }

            double dx;
            double dy;
            if (align == "bottom_left")
            {
                dx = x - sMinX;
                dy = y - sMinY;
            }
            else if (align == "center")
            {
                dx = x - (sMinX + sMaxX) * 0.5;
                dy = y - (sMinY + sMaxY) * 0.5;
            }
            else
            {
                // top_center
                dx = x - (sMinX + sMaxX) * 0.5;
                dy = y - sMaxY;
            }

            List<List<GdiPoint>> worldPolys = new List<List<GdiPoint>>(scaledPolys.Count);
            for (int c = 0; c < scaledPolys.Count; c++)
            {
                List<GdiPoint> poly = scaledPolys[c];
                List<GdiPoint> wpts = new List<GdiPoint>(poly.Count);
                for (int p = 0; p < poly.Count; p++)
                {
                    wpts.Add(new GdiPoint(poly[p].X + dx, poly[p].Y + dy));
                }
                List<GdiPoint> cleaned = SimplifyClosedGlyphPoly(wpts, 0.08, 0.01);
                if (cleaned.Count > 0)
                {
                    worldPolys.Add(cleaned);
                }
            }
            return worldPolys;
        }

        // V2 Source: src/layout_cad_text.py:201-202, 232-235 (cache store helper)
        private static void StoreGlyphCache(GlyphCacheKey key, GlyphData data)
        {
            lock (CacheLock)
            {
                if (GlyphCache.Count >= GLYPH_CACHE_LIMIT)
                {
                    GlyphCache.Clear();
                }
                GlyphCache[key] = data;
            }
        }

        // V2 Source: src/layout_cad_text.py:62-64 (little-endian uint16 helper)
        private static ushort ReadUInt16LE(byte[] buf, int offset)
        {
            return (ushort)(buf[offset] | (buf[offset + 1] << 8));
        }

        // V2 Source: src/layout_cad_text.py:62-64 (little-endian int16 helper)
        private static short ReadInt16LE(byte[] buf, int offset)
        {
            return (short)(buf[offset] | (buf[offset + 1] << 8));
        }

        // V2 Source: src/layout_cad_text.py:255 (little-endian uint32 helper)
        private static uint ReadUInt32LE(byte[] buf, int offset)
        {
            return (uint)buf[offset] |
                ((uint)buf[offset + 1] << 8) |
                ((uint)buf[offset + 2] << 16) |
                ((uint)buf[offset + 3] << 24);
        }

        // V2 Source: src/layout_cad_text.py:185 (math.hypot helper)
        private static double Hypot(double dx, double dy)
        {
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

        // V2 Source: src/layout_cad_text.py:336, 353 (Python Unicode code point iteration)
        private static List<int> EnumerateCodePoints(string text)
        {
            List<int> list = new List<int>(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text, i) &&
                    i + 1 < text.Length &&
                    char.IsLowSurrogate(text, i + 1))
                {
                    list.Add(char.ConvertToUtf32(text, i));
                    i++;
                }
                else
                {
                    list.Add((int)text[i]);
                }
            }
            return list;
        }
    }
}
