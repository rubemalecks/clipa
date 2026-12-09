using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Clipa.Core.Contracts;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Display
{
    /// <summary>
    /// Enumera monitores ativos via EnumDisplayMonitors/GetMonitorInfo (rcMonitor). Requer que o
    /// processo seja PerMonitorV2 (manifesto) para que as coordenadas sejam pixels físicos.
    /// </summary>
    public sealed class DisplayService : IDisplayService
    {
        public DesktopTopology GetTopology()
        {
            var handles = new List<IntPtr>();
            NativeMethods.MonitorEnumProc proc = (hMonitor, hdc, rect, data) =>
            {
                handles.Add(hMonitor);
                return true;
            };

            bool ok = NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
            GC.KeepAlive(proc);
            if (!ok) throw new InvalidOperationException("EnumDisplayMonitors falhou.");

            var raw = new List<DisplayMonitor>();
            foreach (IntPtr h in handles)
            {
                var info = new NativeMethods.MONITORINFOEX();
                info.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX));
                if (!NativeMethods.GetMonitorInfo(h, ref info))
                {
                    Log.Warn("GetMonitorInfo falhou para HMONITOR 0x{0:X} (erro {1}); monitor ignorado.",
                        h.ToInt64(), Marshal.GetLastWin32Error());
                    continue;
                }

                int dpi = 0;
                try
                {
                    uint dpiX, dpiY;
                    int hr = NativeMethods.GetDpiForMonitor(h, NativeMethods.MDT_EFFECTIVE_DPI, out dpiX, out dpiY);
                    if (hr == 0) dpi = (int)dpiX;
                    else Log.Warn("GetDpiForMonitor({0}) retornou HRESULT 0x{1:X8}.", info.szDevice, hr);
                }
                catch (EntryPointNotFoundException)
                {
                }
                catch (DllNotFoundException)
                {
                }

                int modeW = 0, modeH = 0, hz = 0, orientation = 0;
                var dm = new NativeMethods.DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
                if (NativeMethods.EnumDisplaySettings(info.szDevice, NativeMethods.ENUM_CURRENT_SETTINGS, ref dm))
                {
                    modeW = dm.dmPelsWidth;
                    modeH = dm.dmPelsHeight;
                    hz = dm.dmDisplayFrequency;
                    orientation = dm.dmDisplayOrientation * 90;
                }

                raw.Add(new DisplayMonitor(0, info.szDevice, ToRect(info.rcMonitor), ToRect(info.rcWork),
                    (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0, dpi, modeW, modeH, hz, orientation));
            }

            if (raw.Count == 0) throw new InvalidOperationException("Nenhum monitor ativo foi encontrado.");

            // Numeração estável do Clipa: da esquerda para a direita, depois de cima para baixo.
            var ordered = raw.OrderBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();
            var monitors = new List<DisplayMonitor>(ordered.Count);
            for (int i = 0; i < ordered.Count; i++)
            {
                var m = ordered[i];
                monitors.Add(new DisplayMonitor(i + 1, m.DeviceName, m.Bounds, m.WorkArea, m.IsPrimary, m.Dpi,
                    m.ModeWidth, m.ModeHeight, m.RefreshHz, m.OrientationDegrees));
            }
            return new DesktopTopology(monitors);
        }

        public PixelRect GetSystemVirtualScreen()
        {
            int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int w = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int h = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
            if (w < 0 || h < 0) return PixelRect.Empty;
            return PixelRect.FromXYWH(x, y, w, h);
        }

        public static int GetSystemMonitorCount()
        {
            return NativeMethods.GetSystemMetrics(NativeMethods.SM_CMONITORS);
        }

        private static PixelRect ToRect(NativeMethods.RECT r)
        {
            return PixelRect.FromLTRB(r.Left, r.Top, Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom));
        }
    }
}
