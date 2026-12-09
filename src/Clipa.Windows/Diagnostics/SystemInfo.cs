using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Clipa.Core.Geometry;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Diagnostics
{
    /// <summary>
    /// Informações de ambiente para diagnóstico. Somente leitura: não altera registro nem
    /// configurações. Não coleta nomes de janelas, conteúdo de tela, clipboard ou teclas.
    /// </summary>
    public static class SystemInfo
    {
        private static readonly string[] KnownCaptureTools =
        {
            "flameshot", "Lightshot", "ShareX", "Greenshot", "SnippingTool", "ScreenClippingHost", "Snagit32", "SnagitEditor"
        };

        public static string GetWindowsVersion()
        {
            string product = ReadString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string display = ReadString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            object ubr = ReadValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");

            var v = new NativeMethods.OSVERSIONINFOEX();
            v.dwOSVersionInfoSize = Marshal.SizeOf(typeof(NativeMethods.OSVERSIONINFOEX));
            string kernel = "?";
            int build = 0;
            if (NativeMethods.RtlGetVersion(ref v) == 0)
            {
                build = v.dwBuildNumber;
                kernel = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}{3}", v.dwMajorVersion, v.dwMinorVersion,
                    v.dwBuildNumber, ubr != null ? "." + Convert.ToString(ubr, CultureInfo.InvariantCulture) : string.Empty);
            }

            // ProductName continua "Windows 10" no Windows 11; o build >= 22000 identifica o 11.
            if (build >= 22000 && product != null) product = product.Replace("Windows 10", "Windows 11");
            return string.Format(CultureInfo.InvariantCulture, "{0} {1} (build {2})", product ?? "Windows", display ?? string.Empty, kernel).Replace("  ", " ");
        }

        public static string GetDotNetFrameworkRelease()
        {
            object release = ReadValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release");
            if (release == null) return "desconhecido";
            int r = Convert.ToInt32(release, CultureInfo.InvariantCulture);
            string name = r >= 533320 ? "4.8.1+" : r >= 528040 ? "4.8" : r >= 461808 ? "4.7.2" : "< 4.7.2";
            return string.Format(CultureInfo.InvariantCulture, "{0} (release {1})", name, r);
        }

        public static string GetDpiAwarenessDescription()
        {
            try
            {
                IntPtr ctx = NativeMethods.GetThreadDpiAwarenessContext();
                bool isV2 = NativeMethods.AreDpiAwarenessContextsEqual(ctx, NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                if (isV2) return "PerMonitorV2 (OK)";
                int awareness = NativeMethods.GetAwarenessFromDpiAwarenessContext(ctx);
                switch (awareness)
                {
                    case 0: return "Unaware (PROBLEMA: coordenadas virtualizadas)";
                    case 1: return "System aware (PROBLEMA: escala por monitor não tratada)";
                    case 2: return "PerMonitor v1 (parcial)";
                    default: return "Desconhecido (" + awareness.ToString(CultureInfo.InvariantCulture) + ")";
                }
            }
            catch (EntryPointNotFoundException)
            {
                return "API indisponível (Windows anterior ao 10 1607)";
            }
        }

        public static bool IsPerMonitorV2()
        {
            try
            {
                return NativeMethods.AreDpiAwarenessContextsEqual(NativeMethods.GetThreadDpiAwarenessContext(),
                    NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        public static void GetGuiResourceCounts(out uint gdiObjects, out uint userObjects)
        {
            IntPtr process = Process.GetCurrentProcess().Handle;
            gdiObjects = NativeMethods.GetGuiResources(process, NativeMethods.GR_GDIOBJECTS);
            userObjects = NativeMethods.GetGuiResources(process, NativeMethods.GR_USEROBJECTS);
        }

        /// <summary>Posição do cursor em pixels físicos (GetPhysicalCursorPos) e lógica (GetCursorPos).</summary>
        public static bool TryGetCursor(out PixelPoint physical, out PixelPoint logical)
        {
            physical = new PixelPoint(0, 0);
            logical = new PixelPoint(0, 0);
            NativeMethods.POINT p;
            if (!NativeMethods.GetPhysicalCursorPos(out p)) return false;
            physical = new PixelPoint(p.X, p.Y);
            NativeMethods.POINT l;
            if (NativeMethods.GetCursorPos(out l)) logical = new PixelPoint(l.X, l.Y);
            return true;
        }

        /// <summary>
        /// Lê (sem alterar) a opção "Usar a tecla Print Screen para abrir a captura de tela".
        /// null = valor ausente (o padrão depende da versão do Windows).
        /// </summary>
        public static int? ReadPrintScreenSnippingSetting()
        {
            object v = ReadValue(Registry.CurrentUser, @"Control Panel\Keyboard", "PrintScreenKeyForSnippingEnabled");
            if (v == null) return null;
            try
            {
                return Convert.ToInt32(v, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        /// <summary>Nomes de processos de captura conhecidos em execução (apenas o nome do executável).</summary>
        public static IList<string> GetRunningCaptureTools()
        {
            var found = new List<string>();
            foreach (string name in KnownCaptureTools)
            {
                Process[] procs = null;
                try
                {
                    procs = Process.GetProcessesByName(name);
                    if (procs.Length > 0) found.Add(name + ".exe");
                }
                catch (InvalidOperationException)
                {
                }
                finally
                {
                    if (procs != null) foreach (var p in procs) p.Dispose();
                }
            }
            return found;
        }

        /// <summary>Aguarda o DWM compor o próximo quadro (ex.: menu da bandeja já fechado).</summary>
        public static void WaitForComposition()
        {
            try
            {
                NativeMethods.DwmFlush();
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        private static string ReadString(RegistryKey root, string path, string name)
        {
            object v = ReadValue(root, path, name);
            return v as string;
        }

        private static object ReadValue(RegistryKey root, string path, string name)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(path, false))
                {
                    return key == null ? null : key.GetValue(name);
                }
            }
            catch (System.Security.SecurityException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
