using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Shared GDI+ drawing helpers for modern rounded surfaces, soft shadows,
    /// ClearType rendering configuration, and pure vector micro-icons (XP safe).
    /// Zero AutoCAD / Infra.Cad / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public static class UiDrawHelper
    {
        public static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return path;
            }

            int maxR = Math.Min(bounds.Width, bounds.Height) / 2;
            int r = radius;
            if (r > maxR) r = maxR;
            if (r <= 0)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }

            int d = r * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath CreateRoundedRectPath(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0.0f || bounds.Height <= 0.0f)
            {
                return path;
            }

            float maxR = Math.Min(bounds.Width, bounds.Height) * 0.5f;
            float r = radius;
            if (r > maxR) r = maxR;
            if (r <= 0.5f)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }

            float d = r * 2.0f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180.0f, 90.0f);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270.0f, 90.0f);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0.0f, 90.0f);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90.0f, 90.0f);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRect(Graphics g, Color fill, Rectangle bounds, int radius)
        {
            if (g == null || fill.A == 0 || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }
            using (GraphicsPath path = CreateRoundedRectPath(bounds, radius))
            using (SolidBrush br = new SolidBrush(fill))
            {
                g.FillPath(br, path);
            }
        }

        public static void DrawRoundedRect(Graphics g, Color border, Rectangle bounds, int radius, float width)
        {
            if (g == null || border.A == 0 || width <= 0.0f || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }
            using (GraphicsPath path = CreateRoundedRectPath(bounds, radius))
            using (Pen pen = new Pen(border, width))
            {
                g.DrawPath(pen, path);
            }
        }

        /// <summary>
        /// Renders a lightweight two-layer alpha shadow behind a rounded card.
        /// Avoids bitmap allocations and blur loops so XP redraws stay instant.
        /// </summary>
        public static void DrawSoftCardShadow(Graphics g, Rectangle cardRect, int radius, bool isDark)
        {
            if (g == null || cardRect.Width <= 0 || cardRect.Height <= 0)
            {
                return;
            }

            int a1 = isDark ? 42 : 12;
            int a2 = isDark ? 72 : 20;
            Rectangle outer = new Rectangle(cardRect.X, cardRect.Y + 2, cardRect.Width, cardRect.Height);
            Rectangle inner = new Rectangle(cardRect.X, cardRect.Y + 1, cardRect.Width, cardRect.Height);

            using (GraphicsPath p1 = CreateRoundedRectPath(outer, radius))
            using (SolidBrush b1 = new SolidBrush(Color.FromArgb(a1, 15, 23, 42)))
            {
                g.FillPath(b1, p1);
            }
            using (GraphicsPath p2 = CreateRoundedRectPath(inner, radius))
            using (SolidBrush b2 = new SolidBrush(Color.FromArgb(a2, 15, 23, 42)))
            {
                g.FillPath(b2, p2);
            }
        }

        public static void ConfigureHighQuality(Graphics g)
        {
            if (g == null)
            {
                return;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static void DrawChevronDown(Graphics g, Rectangle rect, Color color)
        {
            if (g == null || color.A == 0 || rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            float cx = rect.X + rect.Width * 0.5f;
            float cy = rect.Y + rect.Height * 0.5f;
            float halfW = Math.Max(3.0f, Math.Min(rect.Width, rect.Height) * 0.30f);
            float halfH = Math.Max(1.8f, halfW * 0.55f);

            PointF[] pts = new PointF[]
            {
                new PointF(cx - halfW, cy - halfH),
                new PointF(cx, cy + halfH),
                new PointF(cx + halfW, cy - halfH),
            };
            using (Pen pen = new Pen(color, 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }

        public static void DrawCheckMark(Graphics g, Rectangle rect, Color color)
        {
            if (g == null || color.A == 0 || rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            float x = rect.X;
            float y = rect.Y;
            float w = rect.Width;
            float h = rect.Height;
            PointF[] pts = new PointF[]
            {
                new PointF(x + w * 0.20f, y + h * 0.54f),
                new PointF(x + w * 0.42f, y + h * 0.76f),
                new PointF(x + w * 0.82f, y + h * 0.28f),
            };
            using (Pen pen = new Pen(color, Math.Max(1.5f, Math.Min(w, h) * 0.14f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }

        /// <summary>
        /// Draws a crisp diagonal pencil glyph using GDI+ lines (zero Unicode dependency).
        /// </summary>
        public static void DrawPencilHint(Graphics g, Rectangle rect, Color color)
        {
            if (g == null || color.A == 0 || rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            float x = rect.X;
            float y = rect.Y;
            float s = Math.Min(rect.Width, rect.Height);
            float ox = x + (rect.Width - s) * 0.5f;
            float oy = y + (rect.Height - s) * 0.5f;

            using (Pen pen = new Pen(color, Math.Max(1.2f, s * 0.12f)))
            using (SolidBrush br = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLine(pen, ox + s * 0.28f, oy + s * 0.72f, ox + s * 0.76f, oy + s * 0.24f);
                PointF[] tip = new PointF[]
                {
                    new PointF(ox + s * 0.18f, oy + s * 0.82f),
                    new PointF(ox + s * 0.26f, oy + s * 0.62f),
                    new PointF(ox + s * 0.38f, oy + s * 0.74f),
                };
                g.FillPolygon(br, tip);
            }
        }

        public static Color MixColor(Color a, Color b, float ratio)
        {
            float t = ratio;
            if (t < 0.0f) t = 0.0f;
            if (t > 1.0f) t = 1.0f;
            int r = (int)Math.Round(a.R + (b.R - a.R) * t);
            int g = (int)Math.Round(a.G + (b.G - a.G) * t);
            int bl = (int)Math.Round(a.B + (b.B - a.B) * t);
            return Color.FromArgb(255, r, g, bl);
        }

        /// <summary>
        /// Draws a crisp zero-flicker AntdUI-style keyboard focus ring:
        /// outer 2px soft alpha glow plus inner 1px solid accent ring.
        /// </summary>
        public static void DrawFocusRing(Graphics g, Rectangle rect, int radius, ThemePalette pal)
        {
            if (g == null || rect.Width <= 2 || rect.Height <= 2)
            {
                return;
            }
            ThemePalette p = pal != null ? pal : ThemePalette.Current;
            SmoothingMode oldSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                Rectangle outerRect;
                int outerRadius;
                Rectangle innerRect;
                int innerRadius;

                if (rect.X >= 1 && rect.Y >= 1)
                {
                    outerRect = new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2);
                    outerRadius = radius > 0 ? radius + 1 : 0;
                    innerRect = rect;
                    innerRadius = radius;
                }
                else
                {
                    outerRect = rect;
                    outerRadius = radius;
                    innerRect = new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
                    innerRadius = radius > 0 ? radius - 1 : 0;
                }

                DrawRoundedRect(g, p.FocusRingSoft, outerRect, outerRadius, 2.0f);
                DrawRoundedRect(g, p.FocusRing, innerRect, innerRadius, 1.0f);
            }
            finally
            {
                g.SmoothingMode = oldSmooth;
            }
        }

        /// <summary>
        /// Measures a compact keyboard shortcut badge (keycap) for PowerToys / T3 Code style hints.
        /// </summary>
        public static Size MeasureKeyCap(Graphics g, string text, Font font, int padH, int minH)
        {
            string txt = text ?? "";
            Font f = font != null ? font : ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            int safePad = padH < 0 ? 0 : padH;
            int safeMinH = minH < 12 ? 12 : minH;
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Size measured = g != null
                ? TextRenderer.MeasureText(g, txt, f, new Size(400, 100), flags)
                : TextRenderer.MeasureText(txt, f, new Size(400, 100), flags);
            int w = Math.Max(safeMinH, measured.Width + safePad * 2);
            int h = Math.Max(safeMinH, measured.Height + 4);
            return new Size(w, h);
        }

        /// <summary>
        /// Draws a micro keyboard shortcut cap badge with 4px radius, 1px border,
        /// subtle 1px bottom depth lip, and centered ClearType text.
        /// </summary>
        public static void DrawKeyCap(Graphics g, string text, Font font, Rectangle bounds, ThemePalette pal)
        {
            if (g == null || bounds.Width <= 4 || bounds.Height <= 4)
            {
                return;
            }
            ThemePalette p = pal != null ? pal : ThemePalette.Current;
            Font f = font != null ? font : ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
            SmoothingMode oldSmooth = g.SmoothingMode;
            TextRenderingHint oldHint = g.TextRenderingHint;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            try
            {
                Rectangle rect = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
                FillRoundedRect(g, p.KeyCapBg, rect, 4);
                DrawRoundedRect(g, p.KeyCapBorder, rect, 4, 1.0f);

                // Subtle 1px bottom lip for tactile keycap depth
                if (rect.Width > 8)
                {
                    Color lipColor = MixColor(p.KeyCapBorder, p.IsDark ? Color.Black : p.Text, p.IsDark ? 0.35f : 0.14f);
                    using (Pen lipPen = new Pen(lipColor, 1.0f))
                    {
                        g.DrawLine(lipPen, rect.X + 3, rect.Bottom - 1, rect.Right - 3, rect.Bottom - 1);
                    }
                }

                Rectangle textRect = new Rectangle(bounds.X, bounds.Y, bounds.Width, Math.Max(1, bounds.Height - 1));
                TextFormatFlags flags = TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, text ?? "", f, textRect, p.KeyCapFg, flags);
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.SmoothingMode = oldSmooth;
            }
        }

        /// <summary>
        /// Draws a PowerToys / WinUI style 3px wide rounded vertical active indicator bar on the left edge of a row.
        /// </summary>
        public static void DrawActiveLeftIndicator(Graphics g, Rectangle rowRect, Color accentColor)
        {
            if (g == null || accentColor.A == 0 || rowRect.Width <= 4 || rowRect.Height <= 4)
            {
                return;
            }
            int barW = 3;
            int padY = Math.Max(4, rowRect.Height / 5);
            int barH = rowRect.Height - padY * 2;
            if (barH < 6)
            {
                barH = Math.Min(rowRect.Height, 6);
                padY = (rowRect.Height - barH) / 2;
            }
            Rectangle barRect = new Rectangle(rowRect.X, rowRect.Y + padY, barW, barH);
            SmoothingMode oldSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                FillRoundedRect(g, accentColor, barRect, 1);
            }
            finally
            {
                g.SmoothingMode = oldSmooth;
            }
        }
    }
}
