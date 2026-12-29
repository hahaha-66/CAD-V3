using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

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
    }
}
