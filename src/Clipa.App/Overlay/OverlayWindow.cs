using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Windows.Display;

namespace Clipa.App.Overlay
{
    /// <summary>
    /// Janela sem borda que cobre exatamente um monitor (pixels físicos). Apenas exibe sua fatia
    /// da imagem congelada e repassa entrada ao <see cref="OverlaySession"/>, que é o único dono
    /// do estado da seleção.
    /// </summary>
    internal sealed class OverlayWindow : Form
    {
        private readonly OverlaySession _session;
        private bool _activateOnShow;
        private bool _closingBySession;

        public OverlayWindow(OverlaySession session, DisplayMonitor monitor, Bitmap normal, Bitmap dimmed)
        {
            _session = session;
            Monitor = monitor;
            Normal = normal;
            Dimmed = dimmed;

            Text = "Clipa";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(monitor.Bounds.Left, monitor.Bounds.Top, monitor.Bounds.Width, monitor.Bounds.Height);
            BackColor = Color.Black;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        }

        public DisplayMonitor Monitor { get; private set; }
        public Bitmap Normal { get; private set; }
        public Bitmap Dimmed { get; private set; }

        public static OverlayWindow Create(OverlaySession session, DisplayMonitor monitor, Bitmap frame, DesktopTopology topology)
        {
            PixelRect src = topology.GlobalToBitmap(monitor.Bounds);
            var rect = new Rectangle(src.Left, src.Top, src.Width, src.Height);
            Bitmap normal = frame.Clone(rect, PixelFormat.Format32bppPArgb);
            Bitmap dimmed = frame.Clone(rect, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dimmed))
            using (var shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            {
                g.FillRectangle(shade, 0, 0, dimmed.Width, dimmed.Height);
            }
            return new OverlayWindow(session, monitor, normal, dimmed);
        }

        public void ShowOverlay(bool activate)
        {
            _activateOnShow = activate;
            Show();
            WindowPlacement.SetTopmostBounds(Handle, Monitor.Bounds, activate);
            if (activate)
            {
                Activate();
                WindowPlacement.BringToForeground(Handle);
            }

            PixelRect actual = WindowPlacement.GetWindowBounds(Handle);
            if (actual != Monitor.Bounds)
                Log.Warn("[overlay] monitor {0}: janela em {1}, esperado {2}", Monitor.Index, actual, Monitor.Bounds);
            else
                Log.Info("[overlay] monitor {0}: janela posicionada em {1}", Monitor.Index, actual);
        }

        public void CloseBySession()
        {
            _closingBySession = true;
            Close();
        }

        protected override bool ShowWithoutActivation
        {
            get { return !_activateOnShow; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WindowPlacement.WS_EX_TOOLWINDOW | WindowPlacement.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // A janela deve manter exatamente os limites físicos do monitor; ignora o
            // redimensionamento sugerido pelo Windows ao mudar de DPI.
            if (m.Msg == WindowPlacement.WM_DPICHANGED)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            _session.Paint(e.Graphics, this);
        }

        private PixelPoint ToGlobal(Point local)
        {
            return new PixelPoint(Monitor.Bounds.Left + local.X, Monitor.Bounds.Top + local.Y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _session.OnMouseDown(this, e.Button, ToGlobal(e.Location), e.Clicks);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _session.OnMouseMove(this, ToGlobal(e.Location));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _session.OnMouseUp(this, e.Button, ToGlobal(e.Location));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _session.OnMouseWheel(e.Delta);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) _session.OnCaptureLost(this);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_session.HandleKey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (_session.HandleChar(e.KeyChar)) e.Handled = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!_closingBySession)
            {
                // Alt+F4, encerramento do Windows etc.: encerra a sessão inteira.
                e.Cancel = true;
                BeginInvoke(new Action(_session.Cancel));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (Normal != null) Normal.Dispose();
                if (Dimmed != null) Dimmed.Dispose();
                Normal = null;
                Dimmed = null;
            }
            base.Dispose(disposing);
        }
    }
}
