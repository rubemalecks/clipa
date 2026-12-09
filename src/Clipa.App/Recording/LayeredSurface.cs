using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Clipa.Core.Geometry;
using Clipa.Windows.Display;
using Clipa.Windows.Interop;

namespace Clipa.App.Recording
{
    /// <summary>
    /// Superfície 32 bpp pré-multiplicada (DIB section) para janelas em camadas: o GDI+ desenha
    /// direto nos bits do DIB, que é entregue ao UpdateLayeredWindow sem conversões.
    /// </summary>
    internal sealed class LayeredSurface : IDisposable
    {
        private IntPtr _dib;

        public LayeredSurface(int width, int height)
        {
            Width = width;
            Height = height;
            var bmi = new NativeMethods.BITMAPINFO();
            bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = width;
            bmi.bmiHeader.biHeight = -height;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            IntPtr bits;
            _dib = NativeMethods.CreateDIBSection(IntPtr.Zero, ref bmi, NativeMethods.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
            if (_dib == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao criar a superfície da janela.");
            Bitmap = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits);
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Bitmap Bitmap { get; private set; }

        public bool Present(IntPtr hwnd, PixelRect bounds)
        {
            NativeMethods.GdiFlush();
            return WindowPlacement.UpdateLayered(hwnd, _dib, bounds);
        }

        public void Dispose()
        {
            if (Bitmap != null)
            {
                Bitmap.Dispose();
                Bitmap = null;
            }
            if (_dib != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(_dib);
                _dib = IntPtr.Zero;
            }
        }
    }
}
