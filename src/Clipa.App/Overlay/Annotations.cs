using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;

namespace Clipa.App.Overlay
{
    /// <summary>
    /// Anotação vetorial em pixels físicos GLOBAIS. Permanece editável (desfazer/refazer) até a
    /// exportação, quando é renderizada na resolução original da imagem.
    /// </summary>
    internal abstract class Annotation
    {
        protected Annotation(Color color, int stroke)
        {
            Color = color;
            Stroke = stroke;
        }

        public Color Color { get; set; }
        public int Stroke { get; set; }

        public virtual void Update(Point p)
        {
        }

        public virtual bool IsMeaningful
        {
            get { return true; }
        }

        public abstract void Render(Graphics g);

        protected static Pen RoundPen(Color c, float width)
        {
            var pen = new Pen(c, width);
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            return pen;
        }

        protected static Rectangle Normalize(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }
    }

    /// <summary>Desenho livre (lápis) ou marcador translúcido.</summary>
    internal sealed class FreehandAnnotation : Annotation
    {
        private readonly List<Point> _points = new List<Point>();
        private readonly bool _marker;

        public FreehandAnnotation(Color color, int stroke, Point start, bool marker)
            : base(color, stroke)
        {
            _marker = marker;
            _points.Add(start);
        }

        public override void Update(Point p)
        {
            Point last = _points[_points.Count - 1];
            if (Math.Abs(p.X - last.X) + Math.Abs(p.Y - last.Y) >= 1) _points.Add(p);
        }

        public override void Render(Graphics g)
        {
            float width = _marker ? Stroke * 4 + 6 : Stroke;
            Color c = _marker ? Color.FromArgb(110, Color) : Color;
            if (_points.Count == 1)
            {
                using (var b = new SolidBrush(c))
                    g.FillEllipse(b, _points[0].X - width / 2, _points[0].Y - width / 2, width, width);
                return;
            }
            using (var pen = RoundPen(c, width))
            {
                if (_marker)
                {
                    pen.StartCap = LineCap.Flat;
                    pen.EndCap = LineCap.Flat;
                }
                g.DrawLines(pen, _points.ToArray());
            }
        }
    }

    internal enum ShapeKind
    {
        Line,
        Arrow,
        Rectangle,
        Ellipse,
        Redact
    }

    /// <summary>Linha, seta, retângulo, elipse ou retângulo sólido (ocultar informação).</summary>
    internal sealed class ShapeAnnotation : Annotation
    {
        private readonly ShapeKind _kind;
        private readonly Point _start;
        private Point _end;

        public ShapeAnnotation(ShapeKind kind, Color color, int stroke, Point start)
            : base(color, stroke)
        {
            _kind = kind;
            _start = start;
            _end = start;
        }

        public override void Update(Point p)
        {
            _end = p;
        }

        public override bool IsMeaningful
        {
            get { return Math.Abs(_end.X - _start.X) + Math.Abs(_end.Y - _start.Y) >= 3; }
        }

        public override void Render(Graphics g)
        {
            Rectangle r = Normalize(_start, _end);
            switch (_kind)
            {
                case ShapeKind.Line:
                    using (var pen = RoundPen(Color, Stroke)) g.DrawLine(pen, _start, _end);
                    break;
                case ShapeKind.Arrow:
                    DrawArrow(g, Color, Stroke, _start, _end);
                    break;
                case ShapeKind.Rectangle:
                    using (var pen = new Pen(Color, Stroke) { LineJoin = LineJoin.Miter }) g.DrawRectangle(pen, r);
                    break;
                case ShapeKind.Ellipse:
                    using (var pen = new Pen(Color, Stroke)) g.DrawEllipse(pen, r);
                    break;
                case ShapeKind.Redact:
                    var old = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.None;
                    using (var b = new SolidBrush(Color.FromArgb(255, Color))) g.FillRectangle(b, r);
                    g.SmoothingMode = old;
                    break;
            }
        }

        public static void DrawArrow(Graphics g, Color color, float stroke, PointF start, PointF end)
        {
            float dx = end.X - start.X, dy = end.Y - start.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return;
            float ux = dx / len, uy = dy / len;
            float head = Math.Max(10f, stroke * 4f);
            if (head > len) head = len;
            float halfWidth = head * 0.55f;

            var baseCenter = new PointF(end.X - ux * head, end.Y - uy * head);
            var left = new PointF(baseCenter.X - uy * halfWidth, baseCenter.Y + ux * halfWidth);
            var right = new PointF(baseCenter.X + uy * halfWidth, baseCenter.Y - ux * halfWidth);
            var shaftEnd = new PointF(end.X - ux * head * 0.8f, end.Y - uy * head * 0.8f);

            using (var pen = RoundPen(color, stroke))
            {
                pen.EndCap = LineCap.Flat;
                if (len > head) g.DrawLine(pen, start, shaftEnd);
            }
            using (var b = new SolidBrush(color)) g.FillPolygon(b, new[] { end, left, right });
        }
    }

    /// <summary>Texto digitado diretamente sobre a captura.</summary>
    internal sealed class TextAnnotation : Annotation
    {
        private readonly StringBuilder _text = new StringBuilder();

        public TextAnnotation(Color color, int stroke, Point origin)
            : base(color, stroke)
        {
            Origin = origin;
        }

        public Point Origin { get; private set; }

        public string Text
        {
            get { return _text.ToString(); }
        }

        public float FontPixels
        {
            get { return 10 + Stroke * 3; }
        }

        public override bool IsMeaningful
        {
            get { return _text.ToString().Trim().Length > 0; }
        }

        public void Append(char c)
        {
            _text.Append(c);
        }

        public void Backspace()
        {
            if (_text.Length > 0) _text.Length--;
        }

        public override void Render(Graphics g)
        {
            Render(g, false);
        }

        public void Render(Graphics g, bool showCaret)
        {
            using (var font = new Font("Segoe UI", FontPixels, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Color))
            {
                string text = _text.ToString();
                if (text.Length > 0) g.DrawString(text, font, brush, Origin, StringFormat.GenericTypographic);
                if (!showCaret) return;

                string[] lines = text.Split('\n');
                string last = lines[lines.Length - 1];
                float lineHeight = font.GetHeight(g);
                float x = Origin.X;
                if (last.Length > 0)
                    x += g.MeasureString(last + "|", font, PointF.Empty, StringFormat.GenericTypographic).Width
                         - g.MeasureString("|", font, PointF.Empty, StringFormat.GenericTypographic).Width;
                float y = Origin.Y + lineHeight * (lines.Length - 1);
                using (var pen = new Pen(Color, Math.Max(1.5f, FontPixels / 14f)))
                    g.DrawLine(pen, x + 1, y + 2, x + 1, y + lineHeight - 2);
            }
        }
    }

    /// <summary>Marcador numerado sequencial (1, 2, 3...).</summary>
    internal sealed class NumberAnnotation : Annotation
    {
        public NumberAnnotation(Color color, int stroke, Point center, int number)
            : base(color, stroke)
        {
            Center = center;
            Number = number;
        }

        public Point Center { get; private set; }
        public int Number { get; private set; }

        public override void Render(Graphics g)
        {
            float radius = 10 + Stroke * 2;
            var circle = new RectangleF(Center.X - radius, Center.Y - radius, radius * 2, radius * 2);
            using (var b = new SolidBrush(Color)) g.FillEllipse(b, circle);
            bool light = Color.GetBrightness() > 0.7f;
            using (var border = new Pen(light ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255), 1.5f))
                g.DrawEllipse(border, circle);
            using (var font = new Font("Segoe UI", radius * 1.05f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fg = new SolidBrush(light ? Color.Black : Color.White))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(Number.ToString(System.Globalization.CultureInfo.InvariantCulture), font, fg, circle, sf);
            }
        }
    }
}
