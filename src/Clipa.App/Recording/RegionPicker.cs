using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Core.Selection;
using Clipa.Windows.Display;

namespace Clipa.App.Recording
{
    /// <summary>
    /// Seleção da região de gravação SEM congelar a tela: uma janela em camadas translúcida por
    /// monitor, sobre o desktop ao vivo. Coordenador único do arrasto (pixels físicos globais),
    /// inclusive atravessando monitores.
    /// </summary>
    internal sealed class RegionPicker
    {
        public const int MinSize = 16;

        private readonly DesktopTopology _topology;
        private readonly List<PickerWindow> _windows = new List<PickerWindow>();
        private bool _dragging;
        private PixelPoint _start;
        private PixelPoint _current;
        private bool _ended;

        public RegionPicker(DesktopTopology topology)
        {
            _topology = topology;
        }

        /// <summary>Região escolhida, ou null se cancelado. Disparado uma única vez, na thread da UI.</summary>
        public event EventHandler<PixelRect?> Completed;

        public bool Dragging { get { return _dragging; } }

        public PixelRect Selection
        {
            get
            {
                if (!_dragging) return PixelRect.Empty;
                return SelectionMath.FromDrag(_start, _current, _topology.VirtualBounds);
            }
        }

        public void Show()
        {
            PixelPoint cursor = CursorPosition();
            DisplayMonitor under = _topology.MonitorAt(cursor);
            foreach (DisplayMonitor m in _topology.Monitors)
            {
                var w = new PickerWindow(this, m);
                _windows.Add(w);
                w.ShowPicker();
            }
            foreach (var w in _windows) w.Render();
            PickerWindow focus = _windows.Find(x => under != null && x.Monitor.Index == under.Index) ?? _windows[0];
            WindowPlacement.BringToForeground(focus.Handle);
            focus.Activate();
            focus.Focus();
            Log.Info("[gravação] seleção ao vivo aberta em {0} monitor(es)", _windows.Count);
        }

        internal static PixelPoint CursorPosition()
        {
            Point p = Cursor.Position; // físico: processo PerMonitorV2
            return new PixelPoint(p.X, p.Y);
        }

        internal void OnMouseDown(PickerWindow w, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                Finish(null);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            PixelPoint p = CursorPosition();
            if (!SelectionMath.CanStartSelection(_topology, p)) return;
            _dragging = true;
            _start = p;
            _current = p;
            w.Capture = true;
            RenderAll();
        }

        internal void OnMouseMove()
        {
            if (!_dragging) return;
            PixelPoint p = CursorPosition();
            if (p.X == _current.X && p.Y == _current.Y) return;
            _current = p;
            RenderAll();
        }

        internal void OnMouseUp(PickerWindow w, MouseEventArgs e)
        {
            if (!_dragging || e.Button != MouseButtons.Left) return;
            _current = CursorPosition();
            w.Capture = false;
            PixelRect sel = Selection;
            _dragging = false;
            if (sel.Width < MinSize || sel.Height < MinSize)
            {
                RenderAll(); // clique simples: continua selecionando
                return;
            }
            Finish(sel);
        }

        internal void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Finish(null);
        }

        /// <summary>Somente para autoteste: simula um arrasto em andamento.</summary>
        internal void SimulateDrag(PixelPoint from, PixelPoint to)
        {
            _dragging = true;
            _start = from;
            _current = to;
            RenderAll();
        }

        public void Cancel()
        {
            Finish(null);
        }

        private void Finish(PixelRect? result)
        {
            if (_ended) return;
            _ended = true;
            foreach (var w in _windows)
            {
                w.Hide();
                w.CloseBySession();
            }
            _windows.Clear();
            WindowPlacement.FlushComposition();
            Log.Info("[gravação] seleção {0}", result.HasValue ? "concluída: " + result.Value : "cancelada");
            EventHandler<PixelRect?> h = Completed;
            if (h != null) h(this, result);
        }

        private void RenderAll()
        {
            foreach (var w in _windows) w.Render();
        }

        /// <summary>Janela em camadas (alfa por pixel) que cobre um monitor.</summary>
        internal sealed class PickerWindow : Form
        {
            private readonly RegionPicker _owner;
            private LayeredSurface _canvas;
            private bool _closingBySession;

            public PickerWindow(RegionPicker owner, DisplayMonitor monitor)
            {
                _owner = owner;
                Monitor = monitor;
                Text = "Clipa - selecionar área de gravação";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(monitor.Bounds.Left, monitor.Bounds.Top, monitor.Bounds.Width, monitor.Bounds.Height);
                Cursor = Cursors.Cross;
                KeyPreview = true;
            }

            public DisplayMonitor Monitor { get; private set; }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= WindowPlacement.WS_EX_LAYERED | WindowPlacement.WS_EX_TOOLWINDOW | WindowPlacement.WS_EX_TOPMOST;
                    return cp;
                }
            }

            public void ShowPicker()
            {
                Show();
                WindowPlacement.SetTopmostBounds(Handle, Monitor.Bounds, false);
            }

            public void CloseBySession()
            {
                _closingBySession = true;
                Close();
            }

            public void Render()
            {
                PixelRect b = Monitor.Bounds;
                if (_canvas == null) _canvas = new LayeredSurface(b.Width, b.Height);
                float scale = Monitor.Dpi / 96f;
                using (Graphics g = Graphics.FromImage(_canvas.Bitmap))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.Clear(Color.FromArgb(110, 0, 0, 0));
                    PixelRect sel = _owner.Selection;
                    PixelRect local = sel.Intersect(b);
                    if (!local.IsEmpty)
                    {
                        // Alfa 1: visualmente transparente, mas a janela continua recebendo o mouse.
                        using (var hole = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                            g.FillRectangle(hole, local.Left - b.Left, local.Top - b.Top, local.Width, local.Height);
                    }
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SmoothingMode = SmoothingMode.None;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    if (!sel.IsEmpty)
                    {
                        float pw = Math.Max(2f, 2f * scale);
                        using (var pen = new Pen(Color.FromArgb(255, 230, 40, 40), pw))
                        {
                            pen.Alignment = PenAlignment.Inset;
                            g.DrawRectangle(pen, sel.Left - b.Left - pw, sel.Top - b.Top - pw, sel.Width + pw * 2 - 1, sel.Height + pw * 2 - 1);
                        }
                        if (b.Contains(new PixelPoint(sel.Left, sel.Top)))
                            DrawLabel(g, string.Format("{0} × {1}", sel.Width, sel.Height), sel.Left - b.Left, sel.Top - b.Top, scale, true);
                    }
                    else
                    {
                        string hint = "Gravação de tela: arraste para escolher a área  ·  Esc cancela";
                        DrawLabel(g, hint, b.Width / 2, b.Height / 2, scale, false);
                    }
                }
                _canvas.Present(Handle, b);
            }

            private static void DrawLabel(Graphics g, string text, int x, int y, float scale, bool aboveCorner)
            {
                using (var font = new Font("Segoe UI", 10f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var bg = new SolidBrush(Color.FromArgb(220, 32, 33, 36)))
                {
                    var bigFont = aboveCorner ? font : new Font("Segoe UI", 15f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                    try
                    {
                        SizeF sz = g.MeasureString(text, bigFont);
                        float pad = 6f * scale;
                        float w = sz.Width + pad * 2, h = sz.Height + pad;
                        float left, top;
                        if (aboveCorner)
                        {
                            left = x;
                            top = y - h - 6f * scale;
                            if (top < 0) top = y + 6f * scale;
                        }
                        else
                        {
                            left = x - w / 2;
                            top = y - h / 2;
                        }
                        g.FillRectangle(bg, left, top, w, h);
                        g.DrawString(text, bigFont, Brushes.White, left + pad, top + pad / 2);
                    }
                    finally
                    {
                        if (!aboveCorner) bigFont.Dispose();
                    }
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                _owner.OnMouseDown(this, e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                _owner.OnMouseMove();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                _owner.OnMouseUp(this, e);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                _owner.OnKeyDown(e);
            }

            protected override void OnFormClosing(FormClosingEventArgs e)
            {
                if (!_closingBySession && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true; // Alt+F4 equivale a Esc
                    _owner.Cancel();
                    return;
                }
                base.OnFormClosing(e);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WindowPlacement.WM_DPICHANGED) return; // posição/tamanho físicos fixos
                base.WndProc(ref m);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _canvas != null)
                {
                    _canvas.Dispose();
                    _canvas = null;
                }
                base.Dispose(disposing);
            }
        }
    }
}
