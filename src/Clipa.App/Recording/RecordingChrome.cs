using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;
using Clipa.Core.Geometry;
using Clipa.Windows.Display;
using Clipa.Windows.Interop;

namespace Clipa.App.Recording
{
    /// <summary>
    /// Moldura vermelha em volta da área gravada: janela em camadas, transparente ao mouse, sem
    /// foco, desenhada FORA da região e excluída das capturas (WDA_EXCLUDEFROMCAPTURE).
    /// </summary>
    internal sealed class RecordingBorder : Form
    {
        private readonly PixelRect _outer;
        private readonly int _thickness;

        public RecordingBorder(PixelRect region, float scale)
        {
            _thickness = Math.Max(2, (int)Math.Round(2 * scale));
            int gap = 1;
            int t = _thickness + gap;
            _outer = PixelRect.FromLTRB(region.Left - t, region.Top - t, region.Right + t, region.Bottom + t);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(_outer.Left, _outer.Top, _outer.Width, _outer.Height);
            Text = "Clipa - área gravada";
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WindowPlacement.WS_EX_LAYERED | WindowPlacement.WS_EX_TRANSPARENT | WindowPlacement.WS_EX_NOACTIVATE |
                              WindowPlacement.WS_EX_TOOLWINDOW | WindowPlacement.WS_EX_TOPMOST;
                return cp;
            }
        }

        public void ShowBorder()
        {
            Show();
            WindowPlacement.ExcludeFromCapture(Handle);
            WindowPlacement.SetTopmostBounds(Handle, _outer, false);
            using (var surface = new LayeredSurface(_outer.Width, _outer.Height))
            {
                using (Graphics g = Graphics.FromImage(surface.Bitmap))
                using (var brush = new SolidBrush(Color.FromArgb(255, 230, 40, 40)))
                {
                    g.Clear(Color.Transparent);
                    int t = _thickness;
                    g.FillRectangle(brush, 0, 0, _outer.Width, t);
                    g.FillRectangle(brush, 0, _outer.Height - t, _outer.Width, t);
                    g.FillRectangle(brush, 0, 0, t, _outer.Height);
                    g.FillRectangle(brush, _outer.Width - t, 0, t, _outer.Height);
                }
                surface.Present(Handle, _outer);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WindowPlacement.WM_DPICHANGED) return;
            base.WndProc(ref m);
        }
    }

    /// <summary>
    /// Barra flutuante da gravação: indicador, tempo, Parar (salva) e Descartar. Não rouba o foco,
    /// pode ser arrastada e é excluída das capturas.
    /// </summary>
    internal sealed class RecordingBar : Form
    {
        private readonly float _scale;
        private readonly Func<TimeSpan> _elapsed;
        private string _audioText;
        private readonly Timer _timer;
        private Rectangle _stopRect, _discardRect;
        private int _hover = -1;
        private bool _blink;
        private Point? _dragFrom;
        private bool _finishing;
        private string _busyText;
        private readonly ToolTip _tip = new ToolTip();

        public RecordingBar(float scale, Func<TimeSpan> elapsed, string audioText)
        {
            _scale = scale;
            _elapsed = elapsed;
            _audioText = audioText;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Text = "Clipa - gravando";
            BackColor = Color.FromArgb(32, 33, 36);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(S(300), S(40));
            _timer = new Timer { Interval = 500 };
            _timer.Tick += delegate
            {
                _blink = !_blink;
                Invalidate();
            };
        }

        public event EventHandler StopClicked;
        public event EventHandler DiscardClicked;

        private int S(float v)
        {
            return (int)Math.Round(v * _scale);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WindowPlacement.WS_EX_NOACTIVATE | WindowPlacement.WS_EX_TOOLWINDOW | WindowPlacement.WS_EX_TOPMOST;
                return cp;
            }
        }

        /// <summary>Posiciona abaixo da região; se não couber, acima; senão, dentro (embaixo).</summary>
        public void ShowNear(PixelRect region, PixelRect monitorBounds)
        {
            int w = Width, h = Height, gap = S(8);
            int x = region.Left + (region.Width - w) / 2;
            x = Math.Max(monitorBounds.Left, Math.Min(x, monitorBounds.Right - w));
            int y = region.Bottom + gap;
            if (y + h > monitorBounds.Bottom)
            {
                y = region.Top - gap - h;
                if (y < monitorBounds.Top) y = Math.Min(region.Bottom, monitorBounds.Bottom) - h - gap;
            }
            Show();
            WindowPlacement.ExcludeFromCapture(Handle);
            WindowPlacement.SetTopmostBounds(Handle, PixelRect.FromXYWH(x, y, w, h), false);
            _timer.Start();
        }

        public void SetAudioWarning()
        {
            _audioText += " (!)";
            Invalidate();
        }

        /// <summary>Desabilita os botões e mostra um texto no lugar do tempo (ex.: "Iniciando...").</summary>
        public void SetBusy(string text)
        {
            _finishing = text != null;
            _busyText = text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int h = Height;
            using (var border = new Pen(Color.FromArgb(70, 72, 78)))
                g.DrawRectangle(border, 0, 0, Width - 1, h - 1);

            int dot = S(12);
            using (var red = new SolidBrush(_blink && !_finishing ? Color.FromArgb(120, 230, 40, 40) : Color.FromArgb(230, 40, 40)))
                g.FillEllipse(red, S(12), (h - dot) / 2, dot, dot);

            TimeSpan t = _elapsed();
            string time = _finishing ? _busyText : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}",
                (int)t.TotalHours, t.Minutes, t.Seconds);
            using (var font = new Font("Segoe UI", 11f * _scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", 9f * _scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                var fmt = new StringFormat { LineAlignment = StringAlignment.Center };
                g.DrawString(time, font, Brushes.White, new RectangleF(S(30), 0, S(84), h), fmt);
                using (var gray = new SolidBrush(Color.FromArgb(170, 174, 180)))
                    g.DrawString(_audioText, small, gray, new RectangleF(S(108), 0, S(90), h), fmt);

                int bw = S(44), bh = h - S(10);
                _discardRect = new Rectangle(Width - S(5) - bw, S(5), bw, bh);
                _stopRect = new Rectangle(_discardRect.Left - S(4) - bw, S(5), bw, bh);
                DrawButton(g, _stopRect, _hover == 0, true);
                DrawButton(g, _discardRect, _hover == 1, false);
            }
        }

        private void DrawButton(Graphics g, Rectangle r, bool hover, bool stop)
        {
            if (_finishing) hover = false;
            using (var bg = new SolidBrush(hover ? Color.FromArgb(70, 72, 78) : Color.FromArgb(48, 49, 54)))
                g.FillRectangle(bg, r);
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2, s = S(6);
            if (stop)
            {
                using (var b = new SolidBrush(_finishing ? Color.Gray : Color.FromArgb(230, 40, 40)))
                    g.FillRectangle(b, cx - s, cy - s, s * 2, s * 2);
            }
            else
            {
                using (var p = new Pen(_finishing ? Color.Gray : Color.White, Math.Max(1.5f, 1.8f * _scale)))
                {
                    g.DrawLine(p, cx - s, cy - s, cx + s, cy + s);
                    g.DrawLine(p, cx - s, cy + s, cx + s, cy - s);
                }
            }
        }

        private int HitTest(Point p)
        {
            if (_stopRect.Contains(p)) return 0;
            if (_discardRect.Contains(p)) return 1;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragFrom.HasValue)
            {
                Point c = Cursor.Position;
                var r = WindowPlacement.GetWindowBounds(Handle);
                WindowPlacement.SetTopmostBounds(Handle, PixelRect.FromXYWH(r.Left + c.X - _dragFrom.Value.X, r.Top + c.Y - _dragFrom.Value.Y, r.Width, r.Height), false);
                _dragFrom = c;
                return;
            }
            int hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.SizeAll;
                _tip.SetToolTip(this, hit == 0 ? "Parar e salvar (Shift+Print Screen)" : hit == 1 ? "Descartar gravação" : "Arraste para mover");
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && HitTest(e.Location) < 0) _dragFrom = Cursor.Position;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragFrom.HasValue)
            {
                _dragFrom = null;
                return;
            }
            if (_finishing || e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            EventHandler h = hit == 0 ? StopClicked : hit == 1 ? DiscardClicked : null;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WindowPlacement.WM_DPICHANGED) return;
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
