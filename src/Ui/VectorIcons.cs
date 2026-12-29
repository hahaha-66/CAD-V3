using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PureCS.Ui
{
    /// <summary>
    /// Pure GDI+ anti-aliased vector icon renderer (zero external bitmap dependencies).
    /// Mirrored 1:1 from V2 src/ui/widgets/icons_shapes.py (Plan 10 24x24 grid + 8 CAD cards).
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public static class VectorIcons
    {
        public static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float r = radius;
            float maxR = Math.Min(rect.Width, rect.Height) * 0.5f;
            if (r > maxR) r = maxR;
            if (r <= 0.5f)
            {
                path.AddRectangle(rect);
                path.CloseFigure();
                return path;
            }
            float d = r * 2.0f;
            path.AddArc(rect.X, rect.Y, d, d, 180.0f, 90.0f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270.0f, 90.0f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0.0f, 90.0f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90.0f, 90.0f);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath CreateGearPath(float cx, float cy, float outerR, float innerR, int teeth)
        {
            GraphicsPath path = new GraphicsPath();
            int count = teeth <= 0 ? 8 : teeth;
            PointF[] pts = new PointF[count * 4];
            double step = (2.0 * Math.PI) / count;
            double halfTooth = step * 0.22;
            double halfValley = step * 0.28;
            int idx = 0;
            for (int i = 0; i < count; i++)
            {
                double b = i * step - Math.PI * 0.5;
                double[] angles = new double[]
                {
                    b - halfValley,
                    b - halfTooth,
                    b + halfTooth,
                    b + halfValley,
                };
                float[] radii = new float[] { innerR, outerR, outerR, innerR };
                for (int j = 0; j < 4; j++)
                {
                    pts[idx++] = new PointF(
                        cx + radii[j] * (float)Math.Cos(angles[j]),
                        cy + radii[j] * (float)Math.Sin(angles[j]));
                }
            }
            path.AddPolygon(pts);
            path.CloseFigure();
            return path;
        }

        public static void DrawGearIcon(Graphics g, float cx, float cy, float outerR, float innerR, float holeR, Color fg, Color holeFill)
        {
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (GraphicsPath gear = CreateGearPath(cx, cy, outerR, innerR, 8))
                using (SolidBrush br = new SolidBrush(fg))
                {
                    g.FillPath(br, gear);
                }
                using (SolidBrush hole = new SolidBrush(holeFill))
                {
                    g.FillEllipse(hole, cx - holeR, cy - holeR, holeR * 2.0f, holeR * 2.0f);
                }
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }

        public static void DrawBrandLogo(Graphics g, RectangleF bounds, ThemePalette pal)
        {
            if (pal == null) pal = ThemePalette.Current;
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                float size = Math.Min(bounds.Width, bounds.Height);
                float x = bounds.X + (bounds.Width - size) * 0.5f;
                float y = bounds.Y + (bounds.Height - size) * 0.5f;
                RectangleF box = new RectangleF(x + 1.0f, y + 1.0f, size - 2.0f, size - 2.0f);
                using (GraphicsPath bgPath = CreateRoundedRectPath(box, Math.Max(4.0f, size * 0.14f)))
                using (SolidBrush bgBr = new SolidBrush(pal.LogoBg))
                using (Pen borderPen = new Pen(pal.LogoOutline, 1.0f))
                {
                    g.FillPath(bgBr, bgPath);
                    g.DrawPath(borderPen, bgPath);
                }
                float midX = x + size * 0.5f;
                float midY = y + size * 0.5f;
                float pad = Math.Max(6.0f, size * 0.27f);
                float arm = Math.Max(5.0f, size * 0.14f);
                using (Pen markPen = new Pen(pal.BadgeOnAccentFg, Math.Max(1.6f, size * 0.055f)))
                {
                    g.DrawEllipse(markPen, x + pad, y + pad, size - pad * 2.0f, size - pad * 2.0f);
                    g.DrawLine(markPen, midX, y + arm, midX, y + size - arm);
                    g.DrawLine(markPen, x + arm, midY, x + size - arm, midY);
                }
                float dotR = Math.Max(2.0f, size * 0.06f);
                using (SolidBrush dotBr = new SolidBrush(pal.LogoDot))
                {
                    g.FillEllipse(dotBr, midX - dotR, midY - dotR, dotR * 2.0f, dotR * 2.0f);
                }
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }

        /// <summary>
        /// Draws a Plan-10 24x24 virtual-grid vector icon centered at (cx, cy).
        /// Supported keys: cut, samecolor, settings, log, grip, chevron_left,
        /// chevron_right, chevron_down, chevron_up, check, warn, retry, crosshair,
        /// theme_light, theme_dark, advisor.
        /// </summary>
        public static void DrawUiIcon(Graphics g, string iconKey, float cx, float cy, float size, Color fg, Color bgFill, Color accentFg)
        {
            float s = size / 24.0f;
            float lw = Math.Max(1.2f, 2.0f * s);
            float lwBold = size <= 14.0f ? Math.Max(1.8f, lw) : lw;
            Color ac = accentFg.IsEmpty ? fg : accentFg;

            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                if (iconKey == "cut")
                {
                    using (Pen pen = new Pen(fg, lw))
                    using (Pen acPen = new Pen(ac, lw))
                    using (SolidBrush acBr = new SolidBrush(ac))
                    {
                        g.DrawRectangle(pen, Px(cx, 4, s), Py(cy, 5, s), 16 * s, 14 * s);
                        g.DrawLine(acPen, Px(cx, 12, s), Py(cy, 2, s), Px(cx, 12, s), Py(cy, 9, s));
                        g.DrawLine(acPen, Px(cx, 12, s), Py(cy, 15, s), Px(cx, 12, s), Py(cy, 22, s));
                        g.FillRectangle(acBr, Px(cx, 10, s), Py(cy, 10, s), 4 * s, 4 * s);
                    }
                    return;
                }
                if (iconKey == "samecolor")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    using (Pen pen = new Pen(fg, lw))
                    {
                        PointF[] head = new PointF[]
                        {
                            Pt(cx, cy, 9, 3, s),
                            Pt(cx, cy, 15, 3, s),
                            Pt(cx, cy, 15, 7, s),
                            Pt(cx, cy, 12, 11, s),
                            Pt(cx, cy, 9, 7, s),
                        };
                        g.FillPolygon(br, head);
                        PointF[] path = new PointF[]
                        {
                            Pt(cx, cy, 4, 13, s),
                            Pt(cx, cy, 8, 13, s),
                            Pt(cx, cy, 8, 19, s),
                            Pt(cx, cy, 16, 19, s),
                            Pt(cx, cy, 16, 13, s),
                            Pt(cx, cy, 20, 13, s),
                        };
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, path);
                    }
                    return;
                }
                if (iconKey == "settings")
                {
                    DrawGearIcon(g, cx, cy, 9.0f * s, 6.2f * s, 2.8f * s, fg, bgFill);
                    return;
                }
                if (iconKey == "log")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    using (Pen pen = new Pen(fg, lwBold))
                    {
                        float[] ys = new float[] { 7.2f, 12.0f, 16.8f };
                        float[] x2s = new float[] { 20.0f, 20.0f, 16.0f };
                        for (int i = 0; i < ys.Length; i++)
                        {
                            g.FillRectangle(br, Px(cx, 4, s), Py(cy, ys[i] - 1.25f, s), 2.5f * s, 2.5f * s);
                            g.DrawLine(pen, Px(cx, 9, s), Py(cy, ys[i], s), Px(cx, x2s[i], s), Py(cy, ys[i], s));
                        }
                    }
                    return;
                }
                if (iconKey == "grip")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        float[] ys = new float[] { 5.0f, 10.75f, 16.5f };
                        float[] xs = new float[] { 8.0f, 13.5f };
                        for (int iy = 0; iy < ys.Length; iy++)
                        {
                            for (int ix = 0; ix < xs.Length; ix++)
                            {
                                g.FillRectangle(br, Px(cx, xs[ix], s), Py(cy, ys[iy], s), 2.5f * s, 2.5f * s);
                            }
                        }
                    }
                    return;
                }
                if (iconKey == "chevron_left")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        g.FillPolygon(br, new PointF[]
                        {
                            Pt(cx, cy, 15.5f, 5.5f, s),
                            Pt(cx, cy, 8.5f, 12.0f, s),
                            Pt(cx, cy, 15.5f, 18.5f, s),
                        });
                    }
                    return;
                }
                if (iconKey == "chevron_right")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        g.FillPolygon(br, new PointF[]
                        {
                            Pt(cx, cy, 8.5f, 5.5f, s),
                            Pt(cx, cy, 15.5f, 12.0f, s),
                            Pt(cx, cy, 8.5f, 18.5f, s),
                        });
                    }
                    return;
                }
                if (iconKey == "chevron_down")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        g.FillPolygon(br, new PointF[]
                        {
                            Pt(cx, cy, 5.5f, 8.5f, s),
                            Pt(cx, cy, 18.5f, 8.5f, s),
                            Pt(cx, cy, 12.0f, 15.5f, s),
                        });
                    }
                    return;
                }
                if (iconKey == "chevron_up")
                {
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        g.FillPolygon(br, new PointF[]
                        {
                            Pt(cx, cy, 5.5f, 15.5f, s),
                            Pt(cx, cy, 18.5f, 15.5f, s),
                            Pt(cx, cy, 12.0f, 8.5f, s),
                        });
                    }
                    return;
                }
                if (iconKey == "check")
                {
                    using (Pen pen = new Pen(fg, lwBold))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[]
                        {
                            Pt(cx, cy, 4, 12, s),
                            Pt(cx, cy, 9, 17, s),
                            Pt(cx, cy, 20, 6, s),
                        });
                    }
                    return;
                }
                if (iconKey == "warn" || iconKey == "advisor")
                {
                    using (Pen pen = new Pen(fg, lw))
                    using (Pen bpen = new Pen(fg, lwBold))
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        pen.LineJoin = LineJoin.Round;
                        g.DrawPolygon(pen, new PointF[]
                        {
                            Pt(cx, cy, 12, 3, s),
                            Pt(cx, cy, 21, 20, s),
                            Pt(cx, cy, 3, 20, s),
                        });
                        g.DrawLine(bpen, Px(cx, 12, s), Py(cy, 9, s), Px(cx, 12, s), Py(cy, 14, s));
                        g.FillRectangle(br, Px(cx, 11, s), Py(cy, 16, s), 2 * s, 2 * s);
                    }
                    return;
                }
                if (iconKey == "retry")
                {
                    using (Pen pen = new Pen(fg, lw))
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[]
                        {
                            Pt(cx, cy, 19, 14, s),
                            Pt(cx, cy, 19, 19, s),
                            Pt(cx, cy, 5, 19, s),
                            Pt(cx, cy, 5, 5.5f, s),
                            Pt(cx, cy, 15.5f, 5.5f, s),
                        });
                        g.FillPolygon(br, new PointF[]
                        {
                            Pt(cx, cy, 14.5f, 2, s),
                            Pt(cx, cy, 20.5f, 5.5f, s),
                            Pt(cx, cy, 14.5f, 9, s),
                        });
                    }
                    return;
                }
                if (iconKey == "crosshair")
                {
                    using (Pen pen = new Pen(fg, lw))
                    using (SolidBrush br = new SolidBrush(fg))
                    {
                        g.DrawRectangle(pen, Px(cx, 6, s), Py(cy, 6, s), 12 * s, 12 * s);
                        g.DrawLine(pen, Px(cx, 12, s), Py(cy, 2, s), Px(cx, 12, s), Py(cy, 7, s));
                        g.DrawLine(pen, Px(cx, 12, s), Py(cy, 17, s), Px(cx, 12, s), Py(cy, 22, s));
                        g.DrawLine(pen, Px(cx, 2, s), Py(cy, 12, s), Px(cx, 7, s), Py(cy, 12, s));
                        g.DrawLine(pen, Px(cx, 17, s), Py(cy, 12, s), Px(cx, 22, s), Py(cy, 12, s));
                        g.FillRectangle(br, Px(cx, 11, s), Py(cy, 11, s), 2 * s, 2 * s);
                    }
                    return;
                }
                if (iconKey == "theme_light")
                {
                    // Minimal geometric sun
                    using (SolidBrush br = new SolidBrush(fg))
                    using (Pen pen = new Pen(fg, lw))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.FillEllipse(br, Px(cx, 8, s), Py(cy, 8, s), 8 * s, 8 * s);
                        for (int i = 0; i < 8; i++)
                        {
                            double ang = i * Math.PI * 0.25;
                            float r1 = 6.2f * s;
                            float r2 = 9.0f * s;
                            g.DrawLine(
                                pen,
                                cx + r1 * (float)Math.Cos(ang),
                                cy + r1 * (float)Math.Sin(ang),
                                cx + r2 * (float)Math.Cos(ang),
                                cy + r2 * (float)Math.Sin(ang));
                        }
                    }
                    return;
                }
                if (iconKey == "theme_dark")
                {
                    // Minimal geometric crescent moon
                    using (SolidBrush br = new SolidBrush(fg))
                    using (SolidBrush cutBr = new SolidBrush(bgFill))
                    {
                        g.FillEllipse(br, Px(cx, 5, s), Py(cy, 5, s), 14 * s, 14 * s);
                        g.FillEllipse(cutBr, Px(cx, 9.5f, s), Py(cy, 3.5f, s), 12 * s, 12 * s);
                    }
                    return;
                }

                // Fallback diamond
                using (SolidBrush br = new SolidBrush(fg))
                {
                    g.FillPolygon(br, new PointF[]
                    {
                        Pt(cx, cy, 12, 4, s),
                        Pt(cx, cy, 20, 12, s),
                        Pt(cx, cy, 12, 20, s),
                        Pt(cx, cy, 4, 12, s),
                    });
                }
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }

        /// <summary>
        /// Draws a rounded soft-tinted icon container and crisp geometric CAD task icon.
        /// Mirrors V2 draw_task_icon() 1:1 on a 36x36 virtual grid.
        /// </summary>
        public static void DrawTaskIcon(
            Graphics g,
            string taskKey,
            float ox,
            float oy,
            float size,
            Color accent,
            Color softBg,
            ThemePalette pal)
        {
            if (pal == null) pal = ThemePalette.Current;
            float scale = size / 36.0f;
            Color accent2 = pal.Accent;
            Color red = pal.Danger;
            Color amber = pal.Warning;
            Color green = pal.Success;
            Color tint = softBg.IsEmpty ? pal.AccentSoft : softBg;
            Color cardFg = pal.CardBg;
            Color muted = pal.Muted;

            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                RectangleF bgBox = new RectangleF(ox + 1 * scale, oy + 1 * scale, 34 * scale, 34 * scale);
                using (GraphicsPath bgPath = CreateRoundedRectPath(bgBox, 4 * scale))
                using (SolidBrush bgBr = new SolidBrush(tint))
                {
                    g.FillPath(bgBr, bgPath);
                }

                if (taskKey == "bh")
                {
                    using (Pen p = MakeRoundPen(accent, Lw(2.0f, scale)))
                    using (Pen p2 = MakeRoundPen(accent2, Lw(1.6f, scale)))
                    using (SolidBrush b = new SolidBrush(accent))
                    using (SolidBrush b2 = new SolidBrush(accent2))
                    {
                        g.DrawRectangle(p, ox + 7 * scale, oy + 7 * scale, 22 * scale, 22 * scale);
                        float rs = 2.1f * scale;
                        float[] nxs = new float[] { 7, 7, 29 };
                        float[] nys = new float[] { 7, 29, 29 };
                        for (int i = 0; i < 3; i++)
                        {
                            g.FillEllipse(b, ox + nxs[i] * scale - rs, oy + nys[i] * scale - rs, rs * 2, rs * 2);
                        }
                        g.DrawLine(p2, ox + 24 * scale, oy + 7 * scale, ox + 29 * scale, oy + 12 * scale);
                        float rb = 3.0f * scale;
                        g.FillEllipse(b2, ox + 29 * scale - rb, oy + 7 * scale - rb, rb * 2, rb * 2);
                    }
                    return;
                }
                if (taskKey == "inset")
                {
                    using (Pen pd = MakeDashedPen(accent2, Lw(1.6f, scale)))
                    using (Pen p = MakeRoundPen(accent, Lw(2.2f, scale)))
                    {
                        g.DrawRectangle(pd, ox + 6 * scale, oy + 6 * scale, 24 * scale, 24 * scale);
                        g.DrawRectangle(p, ox + 13 * scale, oy + 13 * scale, 10 * scale, 10 * scale);
                    }
                    DrawArrow(g, ox, oy, scale, 9, 9, 14, 14, accent2, Lw(1.4f, scale));
                    DrawArrow(g, ox, oy, scale, 27, 27, 22, 22, accent2, Lw(1.4f, scale));
                    return;
                }
                if (taskKey == "cut")
                {
                    using (Pen p = MakeRoundPen(accent, Lw(2.0f, scale)))
                    using (Pen pd = MakeDashedPen(red, Lw(1.6f, scale)))
                    using (SolidBrush br = new SolidBrush(red))
                    {
                        // Left C half
                        g.DrawLine(p, ox + 6 * scale, oy + 9 * scale, ox + 6 * scale, oy + 27 * scale);
                        g.DrawLine(p, ox + 6 * scale, oy + 9 * scale, ox + 14 * scale, oy + 9 * scale);
                        g.DrawLine(p, ox + 6 * scale, oy + 27 * scale, ox + 14 * scale, oy + 27 * scale);
                        // Right reversed-C half
                        g.DrawLine(p, ox + 30 * scale, oy + 9 * scale, ox + 30 * scale, oy + 27 * scale);
                        g.DrawLine(p, ox + 30 * scale, oy + 9 * scale, ox + 22 * scale, oy + 9 * scale);
                        g.DrawLine(p, ox + 30 * scale, oy + 27 * scale, ox + 22 * scale, oy + 27 * scale);
                        // Cut line and blade tip
                        g.DrawLine(pd, ox + 18 * scale, oy + 9 * scale, ox + 18 * scale, oy + 29 * scale);
                        g.FillPolygon(br, new PointF[]
                        {
                            new PointF(ox + 14 * scale, oy + 4 * scale),
                            new PointF(ox + 22 * scale, oy + 4 * scale),
                            new PointF(ox + 18 * scale, oy + 9 * scale),
                        });
                    }
                    return;
                }
                if (taskKey == "align")
                {
                    using (Pen p = MakeRoundPen(accent, Lw(1.8f, scale)))
                    using (Pen p2 = MakeRoundPen(accent2, Lw(1.8f, scale)))
                    using (SolidBrush tb = new SolidBrush(tint))
                    {
                        DrawRoundedBox(g, ox, oy, scale, 6.5f, 14, 11.5f, 27, 2, Color.Empty, p, null);
                        DrawRoundedBox(g, ox, oy, scale, 13.5f, 10, 22.5f, 27, 2, tint, p, tb);
                        DrawRoundedBox(g, ox, oy, scale, 24.5f, 18, 29.5f, 27, 2, Color.Empty, p, null);
                        g.DrawLine(p2, ox + 6 * scale, oy + 27 * scale, ox + 30 * scale, oy + 27 * scale);
                    }
                    return;
                }
                if (taskKey == "layout")
                {
                    using (Pen p = MakeRoundPen(accent, Lw(1.4f, scale)))
                    using (Pen p2 = MakeRoundPen(accent2, Lw(1.8f, scale)))
                    using (SolidBrush tb = new SolidBrush(tint))
                    {
                        g.DrawRectangle(p2, ox + 6 * scale, oy + 6 * scale, 24 * scale, 24 * scale);
                        DrawRoundedBox(g, ox, oy, scale, 7.5f, 7.5f, 18, 18, 1.5f, tint, p, tb);
                        DrawRoundedBox(g, ox, oy, scale, 21, 8, 28.5f, 15, 1.5f, Color.Empty, p, null);
                        DrawRoundedBox(g, ox, oy, scale, 19.5f, 19, 28.5f, 28.5f, 1.5f, tint, p, tb);
                        DrawRoundedBox(g, ox, oy, scale, 7.5f, 21, 16, 27, 1.5f, Color.Empty, p, null);
                    }
                    return;
                }
                if (taskKey == "dimension")
                {
                    using (Pen p2 = MakeRoundPen(accent2, Lw(1.6f, scale)))
                    using (Pen p = MakeRoundPen(accent, Lw(2.4f, scale)))
                    {
                        g.DrawLine(p2, ox + 7 * scale, oy + 9 * scale, ox + 7 * scale, oy + 28 * scale);
                        g.DrawLine(p2, ox + 29 * scale, oy + 9 * scale, ox + 29 * scale, oy + 28 * scale);
                        g.DrawLine(p, ox + 7 * scale, oy + 28.5f * scale, ox + 29 * scale, oy + 28.5f * scale);
                    }
                    DrawDoubleArrow(g, ox, oy, scale, 8, 18, 28, 18, accent, Lw(1.8f, scale));
                    return;
                }
                if (taskKey == "overlap")
                {
                    using (Pen pd = MakeDashedPen(accent, Lw(1.6f, scale)))
                    using (Pen p = MakeRoundPen(accent, Lw(1.8f, scale)))
                    using (SolidBrush sb = new SolidBrush(tint))
                    using (SolidBrush redBr = new SolidBrush(red))
                    using (Pen xPen = MakeRoundPen(Color.White, Lw(1.6f, scale)))
                    {
                        g.DrawRectangle(pd, ox + 14 * scale, oy + 8 * scale, 14 * scale, 14 * scale);
                        g.FillRectangle(sb, ox + 8 * scale, oy + 14 * scale, 14 * scale, 14 * scale);
                        g.DrawRectangle(p, ox + 8 * scale, oy + 14 * scale, 14 * scale, 14 * scale);
                        float rb = 4.5f * scale;
                        g.FillEllipse(redBr, ox + 28 * scale - rb, oy + 8 * scale - rb, rb * 2, rb * 2);
                        g.DrawLine(xPen, ox + 25.2f * scale, oy + 5.2f * scale, ox + 30.8f * scale, oy + 10.8f * scale);
                        g.DrawLine(xPen, ox + 30.8f * scale, oy + 5.2f * scale, ox + 25.2f * scale, oy + 10.8f * scale);
                    }
                    return;
                }
                if (taskKey == "clean_impurity")
                {
                    using (Pen pd = MakeDashedPen(accent, Lw(1.6f, scale)))
                    using (Pen p = MakeRoundPen(accent, Lw(2.2f, scale)))
                    using (Pen pa = MakeRoundPen(amber, Lw(1.6f, scale)))
                    using (SolidBrush tb = new SolidBrush(tint))
                    using (SolidBrush ab = new SolidBrush(amber))
                    {
                        g.DrawEllipse(pd, ox + 7.5f * scale, oy + 7.5f * scale, 21 * scale, 21 * scale);
                        DrawRoundedBox(g, ox, oy, scale, 13, 13, 23, 23, 1.5f, tint, p, tb);
                        g.FillEllipse(ab, ox + 4.5f * scale, oy + 4.5f * scale, 3 * scale, 3 * scale);
                        g.DrawLine(pa, ox + 28.5f * scale, oy + 5.5f * scale, ox + 31.5f * scale, oy + 7.5f * scale);
                        g.FillEllipse(ab, ox + 28.5f * scale, oy + 28.5f * scale, 3 * scale, 3 * scale);
                        g.DrawLine(pa, ox + 4.5f * scale, oy + 28.5f * scale, ox + 7.5f * scale, oy + 31.5f * scale);
                    }
                    return;
                }
                if (taskKey == "toolpath" || taskKey == "generate" || taskKey == "jdpaint_samecolor")
                {
                    float tx = 7.5f;
                    float ty = 27.5f;
                    using (SolidBrush sb = new SolidBrush(tint))
                    using (Pen pg = MakeRoundPen(green, Lw(1.6f, scale)))
                    using (SolidBrush gb = new SolidBrush(green))
                    using (Pen pa = MakeRoundPen(accent, Lw(1.8f, scale)))
                    {
                        g.FillEllipse(sb, ox + (tx - 5.5f) * scale, oy + (ty - 5.5f) * scale, 11 * scale, 11 * scale);
                        g.DrawEllipse(pg, ox + (tx - 4.2f) * scale, oy + (ty - 4.2f) * scale, 8.4f * scale, 8.4f * scale);
                        g.FillEllipse(gb, ox + (tx - 2.0f) * scale, oy + (ty - 2.0f) * scale, 4 * scale, 4 * scale);
                        g.DrawLines(pa, new PointF[]
                        {
                            new PointF(ox + 11.5f * scale, oy + 27.5f * scale),
                            new PointF(ox + 11.5f * scale, oy + 12 * scale),
                            new PointF(ox + 17.5f * scale, oy + 12 * scale),
                            new PointF(ox + 17.5f * scale, oy + 23 * scale),
                            new PointF(ox + 24.5f * scale, oy + 23 * scale),
                        });
                    }
                    DrawArrow(g, ox, oy, scale, 24.5f, 23, 28.5f, 27.5f, accent, Lw(1.8f, scale));
                    return;
                }
                if (taskKey == "template_list")
                {
                    float c = size * 0.5f;
                    float s = size * 0.31f;
                    using (Pen p = MakeRoundPen(accent, Lw(2.0f, scale)))
                    {
                        g.DrawRectangle(p, ox + c - s * 0.74f, oy + c - s * 0.62f, s * 1.48f, s * 1.24f);
                        g.DrawLine(p, ox + c - s * 0.42f, oy + c - s * 0.16f, ox + c + s * 0.42f, oy + c - s * 0.16f);
                        g.DrawLine(p, ox + c - s * 0.42f, oy + c + s * 0.22f, ox + c + s * 0.18f, oy + c + s * 0.22f);
                    }
                    return;
                }

                // Default fallback geometric icon
                float cx2 = ox + size * 0.5f;
                float cy2 = oy + size * 0.5f;
                float r2 = size * 0.31f;
                using (Pen p = MakeRoundPen(accent, Lw(2.0f, scale)))
                using (Pen pAlt = MakeRoundPen(muted, 1.6f))
                using (SolidBrush br = new SolidBrush(cardFg))
                {
                    g.DrawRectangle(p, cx2 - r2 * 0.72f, cy2 - r2 * 0.64f, r2 * 1.44f, r2 * 1.28f);
                    g.FillEllipse(br, cx2 - r2 * 0.30f, cy2 - r2 * 0.30f, r2 * 0.60f, r2 * 0.60f);
                    g.DrawEllipse(pAlt, cx2 - r2 * 0.30f, cy2 - r2 * 0.30f, r2 * 0.60f, r2 * 0.60f);
                    g.DrawLine(pAlt, ox + 10 * scale, oy + 32 * scale, ox + 26 * scale, oy + 32 * scale);
                }
            }
            finally
            {
                g.SmoothingMode = oldMode;
            }
        }

        private static float Px(float cx, float vx, float s)
        {
            return cx + (vx - 12.0f) * s;
        }

        private static float Py(float cy, float vy, float s)
        {
            return cy + (vy - 12.0f) * s;
        }

        private static PointF Pt(float cx, float cy, float vx, float vy, float s)
        {
            return new PointF(Px(cx, vx, s), Py(cy, vy, s));
        }

        private static float Lw(float v, float scale)
        {
            float w = v * scale;
            return w < 1.1f ? 1.1f : w;
        }

        private static Pen MakeRoundPen(Color color, float width)
        {
            Pen pen = new Pen(color, width);
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            return pen;
        }

        private static Pen MakeDashedPen(Color color, float width)
        {
            Pen pen = new Pen(color, width);
            pen.DashStyle = DashStyle.Custom;
            pen.DashPattern = new float[] { 2.5f, 1.8f };
            pen.StartCap = LineCap.Flat;
            pen.EndCap = LineCap.Flat;
            return pen;
        }

        private static void DrawRoundedBox(
            Graphics g, float ox, float oy, float scale,
            float x1, float y1, float x2, float y2, float radius,
            Color fill, Pen outlinePen, SolidBrush fillBrush)
        {
            RectangleF rect = new RectangleF(ox + x1 * scale, oy + y1 * scale, (x2 - x1) * scale, (y2 - y1) * scale);
            using (GraphicsPath path = CreateRoundedRectPath(rect, radius * scale))
            {
                if (!fill.IsEmpty && fillBrush != null)
                {
                    g.FillPath(fillBrush, path);
                }
                if (outlinePen != null)
                {
                    g.DrawPath(outlinePen, path);
                }
            }
        }

        private static void DrawArrow(
            Graphics g, float ox, float oy, float scale,
            float x1, float y1, float x2, float y2, Color color, float width)
        {
            using (Pen pen = MakeRoundPen(color, width))
            {
                g.DrawLine(pen, ox + x1 * scale, oy + y1 * scale, ox + x2 * scale, oy + y2 * scale);
                DrawArrowHead(g, pen, ox, oy, scale, x1, y1, x2, y2);
            }
        }

        private static void DrawDoubleArrow(
            Graphics g, float ox, float oy, float scale,
            float x1, float y1, float x2, float y2, Color color, float width)
        {
            using (Pen pen = MakeRoundPen(color, width))
            {
                g.DrawLine(pen, ox + x1 * scale, oy + y1 * scale, ox + x2 * scale, oy + y2 * scale);
                DrawArrowHead(g, pen, ox, oy, scale, x1, y1, x2, y2);
                DrawArrowHead(g, pen, ox, oy, scale, x2, y2, x1, y1);
            }
        }

        private static void DrawArrowHead(
            Graphics g, Pen pen, float ox, float oy, float scale,
            float x1, float y1, float x2, float y2)
        {
            float dx = x2 - x1;
            float dy = y2 - y1;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len <= 0.001f) return;
            float ux = dx / len;
            float uy = dy / len;
            float spread = 3.0f;
            float back = 4.4f;
            float bx = x2 - back * ux;
            float by = y2 - back * uy;
            g.DrawLine(
                pen,
                ox + x2 * scale, oy + y2 * scale,
                ox + (bx + spread * -uy) * scale, oy + (by + spread * ux) * scale);
            g.DrawLine(
                pen,
                ox + x2 * scale, oy + y2 * scale,
                ox + (bx - spread * -uy) * scale, oy + (by - spread * ux) * scale);
        }
    }
}
