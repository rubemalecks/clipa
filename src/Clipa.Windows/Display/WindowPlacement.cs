using System;
using Clipa.Core.Geometry;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Display
{
    /// <summary>Posicionamento de janelas em pixels físicos globais (processo PerMonitorV2).</summary>
    public static class WindowPlacement
    {
        public const int WM_DPICHANGED = NativeMethods.WM_DPICHANGED;
        public const int WS_EX_TOOLWINDOW = NativeMethods.WS_EX_TOOLWINDOW;
        public const int WS_EX_TOPMOST = NativeMethods.WS_EX_TOPMOST;

        /// <summary>Coloca a janela como topmost exatamente sobre os limites informados.</summary>
        public static bool SetTopmostBounds(IntPtr hwnd, PixelRect bounds, bool activate)
        {
            uint flags = NativeMethods.SWP_SHOWWINDOW | (activate ? 0u : NativeMethods.SWP_NOACTIVATE);
            return NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, bounds.Left, bounds.Top,
                bounds.Width, bounds.Height, flags);
        }

        public static PixelRect GetWindowBounds(IntPtr hwnd)
        {
            NativeMethods.RECT r;
            if (!NativeMethods.GetWindowRect(hwnd, out r)) return PixelRect.Empty;
            return PixelRect.FromLTRB(r.Left, r.Top, Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom));
        }

        public const int WS_EX_LAYERED = NativeMethods.WS_EX_LAYERED;
        public const int WS_EX_TRANSPARENT = NativeMethods.WS_EX_TRANSPARENT;
        public const int WS_EX_NOACTIVATE = NativeMethods.WS_EX_NOACTIVATE;

        /// <summary>
        /// Impede que a janela apareça em capturas/gravações (Windows 10 2004+). Retorna false em
        /// versões sem suporte; nesse caso a janela deve ficar fora da área gravada.
        /// </summary>
        public static bool ExcludeFromCapture(IntPtr hwnd)
        {
            return NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }

        /// <summary>
        /// Atualiza uma janela WS_EX_LAYERED com alfa por pixel a partir de um HBITMAP 32 bpp
        /// pré-multiplicado, posicionando-a em pixels físicos.
        /// </summary>
        public static bool UpdateLayered(IntPtr hwnd, IntPtr hBitmap, PixelRect bounds)
        {
            IntPtr screen = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr mem = NativeMethods.CreateCompatibleDC(screen);
            IntPtr old = NativeMethods.SelectObject(mem, hBitmap);
            try
            {
                var dst = new NativeMethods.POINT { X = bounds.Left, Y = bounds.Top };
                var size = new NativeMethods.SIZE { cx = bounds.Width, cy = bounds.Height };
                var src = new NativeMethods.POINT();
                var blend = new NativeMethods.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                return NativeMethods.UpdateLayeredWindow(hwnd, screen, ref dst, ref size, mem, ref src, 0, ref blend, NativeMethods.ULW_ALPHA);
            }
            finally
            {
                NativeMethods.SelectObject(mem, old);
                NativeMethods.DeleteDC(mem);
                NativeMethods.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        public static void FlushComposition()
        {
            try
            {
                NativeMethods.DwmFlush();
            }
            catch (System.DllNotFoundException)
            {
            }
        }

        public static bool BringToForeground(IntPtr hwnd)
        {
            return NativeMethods.SetForegroundWindow(hwnd);
        }
    }
}
