using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Clipa.Core.Geometry;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Capture
{
    public enum CaptureMode
    {
        /// <summary>Um único BitBlt cobrindo todo o desktop virtual; lacunas pintadas de preto depois.</summary>
        VirtualDesktop,
        /// <summary>Um BitBlt por monitor sobre DIB inicializado em preto (fallback/diagnóstico).</summary>
        PerMonitor
    }

    /// <summary>Estatística de conteúdo por monitor, para detectar capturas "pretas" suspeitas.</summary>
    public sealed class MonitorContentStats
    {
        public MonitorContentStats(int monitorIndex, string deviceName, long sampled, long nonBlack)
        {
            MonitorIndex = monitorIndex;
            DeviceName = deviceName;
            SampledPixels = sampled;
            NonBlackPixels = nonBlack;
        }

        public int MonitorIndex { get; private set; }
        public string DeviceName { get; private set; }
        public long SampledPixels { get; private set; }
        public long NonBlackPixels { get; private set; }

        public double NonBlackPercent
        {
            get { return SampledPixels == 0 ? 0 : NonBlackPixels * 100.0 / SampledPixels; }
        }
    }

    /// <summary>Imagem congelada do desktop virtual + topologia usada. Dono do Bitmap.</summary>
    public sealed class CapturedFrame : IDisposable
    {
        internal CapturedFrame(Bitmap image, DesktopTopology topology, CaptureMode mode, bool usedCaptureBlt,
            IList<MonitorContentStats> stats)
        {
            Image = image;
            Topology = topology;
            Mode = mode;
            UsedCaptureBlt = usedCaptureBlt;
            MonitorStats = stats;
        }

        /// <summary>Bitmap 32bpp opaco; pixel (0,0) = canto superior esquerdo de Topology.VirtualBounds.</summary>
        public Bitmap Image { get; private set; }
        public DesktopTopology Topology { get; private set; }
        public CaptureMode Mode { get; private set; }
        public bool UsedCaptureBlt { get; private set; }
        public IList<MonitorContentStats> MonitorStats { get; private set; }

        public void Dispose()
        {
            if (Image != null)
            {
                Image.Dispose();
                Image = null;
            }
        }
    }

    /// <summary>
    /// Captura do desktop virtual via GDI (DC da tela + DIB section + BitBlt). Todos os handles
    /// GDI são liberados no finally; a cópia final é um Bitmap gerenciado opaco.
    /// </summary>
    public sealed class GdiCaptureService
    {
        private const int StatsSampleStep = 4;

        public CapturedFrame Capture(DesktopTopology topology, CaptureMode mode, bool useCaptureBlt)
        {
            if (topology == null) throw new ArgumentNullException("topology");
            PixelRect vb = topology.VirtualBounds;
            int w = vb.Width, h = vb.Height;
            if (w <= 0 || h <= 0) throw new InvalidOperationException("Desktop virtual com dimensões inválidas: " + vb);

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) throw new InvalidOperationException("GetDC(NULL) falhou.");

            IntPtr memDc = IntPtr.Zero, dib = IntPtr.Zero, previous = IntPtr.Zero;
            Bitmap bitmap = null;
            try
            {
                memDc = NativeMethods.CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateCompatibleDC falhou.");

                var bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = w;
                bmi.bmiHeader.biHeight = -h; // top-down
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = NativeMethods.BI_RGB;

                IntPtr bits;
                dib = NativeMethods.CreateDIBSection(screenDc, ref bmi, NativeMethods.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), string.Format("CreateDIBSection falhou ({0}x{1}).", w, h));

                previous = NativeMethods.SelectObject(memDc, dib);
                if (previous == IntPtr.Zero) throw new InvalidOperationException("SelectObject do DIB falhou.");

                uint rop = NativeMethods.SRCCOPY | (useCaptureBlt ? NativeMethods.CAPTUREBLT : 0u);
                if (mode == CaptureMode.VirtualDesktop)
                {
                    if (!NativeMethods.BitBlt(memDc, 0, 0, w, h, screenDc, vb.Left, vb.Top, rop))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "BitBlt do desktop virtual falhou.");
                }
                else
                {
                    foreach (var m in topology.Monitors)
                    {
                        PixelRect dst = topology.GlobalToBitmap(m.Bounds);
                        if (!NativeMethods.BitBlt(memDc, dst.Left, dst.Top, dst.Width, dst.Height, screenDc, m.Bounds.Left, m.Bounds.Top, rop))
                            throw new Win32Exception(Marshal.GetLastWin32Error(),
                                string.Format("BitBlt do monitor {0} ({1}) falhou.", m.Index, m.DeviceName));
                    }
                }
                NativeMethods.GdiFlush();

                bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                IList<MonitorContentStats> stats = CopyOpaqueAndAnalyze(bits, bitmap, topology);

                var frame = new CapturedFrame(bitmap, topology, mode, useCaptureBlt, stats);
                bitmap = null;
                return frame;
            }
            finally
            {
                if (bitmap != null) bitmap.Dispose();
                if (previous != IntPtr.Zero && memDc != IntPtr.Zero) NativeMethods.SelectObject(memDc, previous);
                if (dib != IntPtr.Zero) NativeMethods.DeleteObject(dib);
                if (memDc != IntPtr.Zero) NativeMethods.DeleteDC(memDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>
        /// Copia o DIB para o Bitmap forçando alpha opaco (GDI não produz alpha válido), pinta as
        /// lacunas sem monitor de preto e amostra o conteúdo de cada monitor.
        /// </summary>
        private static unsafe IList<MonitorContentStats> CopyOpaqueAndAnalyze(IntPtr bits, Bitmap target, DesktopTopology topology)
        {
            int w = target.Width, h = target.Height;
            BitmapData data = target.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            try
            {
                long srcStride = (long)w * 4;
                byte* srcBase = (byte*)bits;
                byte* dstBase = (byte*)data.Scan0;
                for (int y = 0; y < h; y++)
                {
                    uint* src = (uint*)(srcBase + y * srcStride);
                    uint* dst = (uint*)(dstBase + (long)y * data.Stride);
                    for (int x = 0; x < w; x++) dst[x] = src[x] | 0xFF000000u;
                }

                foreach (PixelRect gap in topology.GetUncoveredRects())
                {
                    PixelRect r = topology.GlobalToBitmap(gap);
                    for (int y = r.Top; y < r.Bottom; y++)
                    {
                        uint* row = (uint*)(dstBase + (long)y * data.Stride);
                        for (int x = r.Left; x < r.Right; x++) row[x] = 0xFF000000u;
                    }
                }

                var stats = new List<MonitorContentStats>();
                foreach (var m in topology.Monitors)
                {
                    PixelRect r = topology.GlobalToBitmap(m.Bounds);
                    long sampled = 0, nonBlack = 0;
                    for (int y = r.Top; y < r.Bottom; y += StatsSampleStep)
                    {
                        uint* row = (uint*)(dstBase + (long)y * data.Stride);
                        for (int x = r.Left; x < r.Right; x += StatsSampleStep)
                        {
                            sampled++;
                            if ((row[x] & 0x00FFFFFFu) != 0) nonBlack++;
                        }
                    }
                    stats.Add(new MonitorContentStats(m.Index, m.DeviceName, sampled, nonBlack));
                }
                return stats;
            }
            finally
            {
                target.UnlockBits(data);
            }
        }
    }
}
