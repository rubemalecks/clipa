using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Clipa.App.Overlay
{
    internal enum ButtonId
    {
        CopyText,
        ToolPen,
        ToolLine,
        ToolArrow,
        ToolRectangle,
        ToolEllipse,
        ToolMarker,
        ToolText,
        ToolNumber,
        ToolRedact,
        Color,
        Palette,
        Undo,
        Redo,
        Copy,
        Save,
        Close
    }

    /// <summary>Ícones vetoriais simples desenhados em código (sem arquivos de terceiros).</summary>
    internal static class ToolbarIcons
    {
        public static void Draw(Graphics g, ButtonId id, RectangleF r, Color fg, Color current, int stroke, Color paletteColor)
        {
            float inset = r.Width * 0.24f;
            var b = new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2, r.Height - inset * 2);
            float w = Math.Max(1.5f, r.Width / 15f);

            using (var pen = new Pen(fg, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(fg))
            {
                switch (id)
                {
                    case ButtonId.ToolPen:
                        g.DrawBezier(pen, new PointF(b.Left, b.Bottom - b.Height * 0.2f), new PointF(b.Left + b.Width * 0.3f, b.Top - b.Height * 0.1f),
                            new PointF(b.Left + b.Width * 0.6f, b.Bottom + b.Height * 0.1f), new PointF(b.Right, b.Top + b.Height * 0.2f));
                        break;
                    case ButtonId.ToolLine:
                        g.DrawLine(pen, b.Left, b.Bottom, b.Right, b.Top);
                        break;
                    case ButtonId.ToolArrow:
                        ShapeAnnotation.DrawArrow(g, fg, w, new PointF(b.Left, b.Bottom), new PointF(b.Right, b.Top));
                        break;
                    case ButtonId.ToolRectangle:
                        g.DrawRectangle(pen, b.X, b.Y + b.Height * 0.1f, b.Width, b.Height * 0.8f);
                        break;
                    case ButtonId.ToolEllipse:
                        g.DrawEllipse(pen, b.X, b.Y + b.Height * 0.1f, b.Width, b.Height * 0.8f);
                        break;
                    case ButtonId.ToolMarker:
                        using (var m = new Pen(Color.FromArgb(150, 253, 216, 53), b.Height * 0.45f))
                            g.DrawLine(m, b.Left, b.Top + b.Height * 0.6f, b.Right, b.Top + b.Height * 0.6f);
                        g.DrawLine(pen, b.Left + b.Width * 0.15f, b.Top + b.Height * 0.15f, b.Right - b.Width * 0.15f, b.Top + b.Height * 0.15f);
                        break;
                    case ButtonId.ToolText:
                        g.DrawLine(pen, b.Left + b.Width * 0.1f, b.Top, b.Right - b.Width * 0.1f, b.Top);
                        g.DrawLine(pen, b.Left + b.Width / 2, b.Top, b.Left + b.Width / 2, b.Bottom);
                        break;
                    case ButtonId.ToolNumber:
                        g.DrawEllipse(pen, b);
                        using (var font = new Font("Segoe UI", b.Height * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString("1", font, brush, new RectangleF(b.X, b.Y + b.Height * 0.04f, b.Width, b.Height), sf);
                        break;
                    case ButtonId.ToolRedact:
                        g.FillRectangle(brush, b.X, b.Y + b.Height * 0.2f, b.Width, b.Height * 0.6f);
                        break;
                    case ButtonId.Color:
                        float d = Math.Min(b.Width, b.Height) * (0.45f + Math.Min(stroke, 12) * 0.045f);
                        var circle = new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
                        using (var cb = new SolidBrush(current)) g.FillEllipse(cb, circle);
                        using (var border = new Pen(Color.FromArgb(120, 0, 0, 0), 1f)) g.DrawEllipse(border, circle);
                        break;
                    case ButtonId.Palette:
                        var sw = new RectangleF(r.X + r.Width * 0.18f, r.Y + r.Height * 0.18f, r.Width * 0.64f, r.Height * 0.64f);
                        using (var pb = new SolidBrush(paletteColor)) g.FillRectangle(pb, sw);
                        using (var border = new Pen(Color.FromArgb(120, 0, 0, 0), 1f)) g.DrawRectangle(border, sw.X, sw.Y, sw.Width, sw.Height);
                        break;
                    case ButtonId.Undo:
                    case ButtonId.Redo:
                        DrawUndo(g, pen, b, id == ButtonId.Redo);
                        break;
                    case ButtonId.Copy:
                        g.DrawRectangle(pen, b.X, b.Y, b.Width * 0.68f, b.Height * 0.68f);
                        g.DrawRectangle(pen, b.X + b.Width * 0.32f, b.Y + b.Height * 0.32f, b.Width * 0.68f, b.Height * 0.68f);
                        break;
                    case ButtonId.CopyText:
                    {
                        // Cantos de "leitura" + letra T: extrair texto da imagem.
                        float c = b.Width * 0.28f;
                        g.DrawLines(pen, new[] { new PointF(b.Left, b.Top + c), new PointF(b.Left, b.Top), new PointF(b.Left + c, b.Top) });
                        g.DrawLines(pen, new[] { new PointF(b.Right - c, b.Top), new PointF(b.Right, b.Top), new PointF(b.Right, b.Top + c) });
                        g.DrawLines(pen, new[] { new PointF(b.Left, b.Bottom - c), new PointF(b.Left, b.Bottom), new PointF(b.Left + c, b.Bottom) });
                        g.DrawLines(pen, new[] { new PointF(b.Right - c, b.Bottom), new PointF(b.Right, b.Bottom), new PointF(b.Right, b.Bottom - c) });
                        float mx = b.Left + b.Width / 2;
                        g.DrawLine(pen, b.Left + b.Width * 0.3f, b.Top + b.Height * 0.3f, b.Right - b.Width * 0.3f, b.Top + b.Height * 0.3f);
                        g.DrawLine(pen, mx, b.Top + b.Height * 0.3f, mx, b.Bottom - b.Height * 0.25f);
                        break;
                    }
                    case ButtonId.Save:
                        g.DrawLine(pen, b.Left + b.Width / 2, b.Top, b.Left + b.Width / 2, b.Top + b.Height * 0.65f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(b.Left + b.Width * 0.22f, b.Top + b.Height * 0.4f),
                            new PointF(b.Left + b.Width / 2, b.Top + b.Height * 0.68f),
                            new PointF(b.Right - b.Width * 0.22f, b.Top + b.Height * 0.4f)
                        });
                        g.DrawLines(pen, new[]
                        {
                            new PointF(b.Left, b.Top + b.Height * 0.7f), new PointF(b.Left, b.Bottom),
                            new PointF(b.Right, b.Bottom), new PointF(b.Right, b.Top + b.Height * 0.7f)
                        });
                        break;
                    case ButtonId.Close:
                        g.DrawLine(pen, b.Left + b.Width * 0.1f, b.Top + b.Height * 0.1f, b.Right - b.Width * 0.1f, b.Bottom - b.Height * 0.1f);
                        g.DrawLine(pen, b.Right - b.Width * 0.1f, b.Top + b.Height * 0.1f, b.Left + b.Width * 0.1f, b.Bottom - b.Height * 0.1f);
                        break;
                }
            }
        }

        private static void DrawUndo(Graphics g, Pen pen, RectangleF b, bool mirror)
        {
            var state = g.Save();
            if (mirror)
            {
                g.TranslateTransform(b.Left + b.Right, 0);
                g.ScaleTransform(-1, 1);
            }
            var arc = new RectangleF(b.Left + b.Width * 0.15f, b.Top + b.Height * 0.2f, b.Width * 0.85f, b.Height * 0.7f);
            g.DrawArc(pen, arc, 180, 200);
            float hx = arc.Left, hy = arc.Top + arc.Height / 2;
            float hs = b.Width * 0.28f;
            g.DrawLines(pen, new[] { new PointF(hx - hs * 0.6f, hy - hs * 0.7f), new PointF(hx, hy), new PointF(hx + hs * 0.8f, hy - hs * 0.5f) });
            g.Restore(state);
        }
    }
}
