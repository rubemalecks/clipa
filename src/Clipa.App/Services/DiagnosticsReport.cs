using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Clipa.Core.Contracts;
using Clipa.Core.Geometry;
using Clipa.Windows.Capture;
using Clipa.Windows.Diagnostics;
using Clipa.Windows.Display;

namespace Clipa.App.Services
{
    /// <summary>
    /// Relatório textual de diagnóstico. Não inclui nomes de janelas, conteúdo de tela,
    /// clipboard nem teclas digitadas.
    /// </summary>
    internal static class DiagnosticsReport
    {
        public static string Build(IDisplayService display, IList<HotkeyRegistration> hotkeys, CaptureCoordinator coordinator)
        {
            var sb = new StringBuilder();
            Line(sb, "Clipa - Diagnóstico ({0:yyyy-MM-dd HH:mm:ss})", DateTime.Now);
            Line(sb, new string('=', 60));
            Line(sb, "Versão do Clipa:   {0}", AppInfo.Version);
            Line(sb, "Windows:            {0}", Safe(SystemInfo.GetWindowsVersion));
            Line(sb, "Runtime:            .NET Framework {0}, CLR {1}, processo {2} bits",
                Safe(SystemInfo.GetDotNetFrameworkRelease), Environment.Version, Environment.Is64BitProcess ? 64 : 32);
            Line(sb, "Consciência de DPI: {0}", Safe(SystemInfo.GetDpiAwarenessDescription));
            Line(sb, string.Empty);

            AppendMonitors(sb, display);
            AppendCursor(sb, display);
            AppendHotkeys(sb, hotkeys);
            AppendEnvironment(sb);
            AppendCaptures(sb, coordinator);

            uint gdi, user;
            SystemInfo.GetGuiResourceCounts(out gdi, out user);
            Line(sb, "[Recursos do processo]");
            Line(sb, "  Objetos GDI: {0} | Objetos USER: {1} | Memória (working set): {2:0.0} MB",
                gdi, user, Environment.WorkingSet / (1024.0 * 1024.0));
            Line(sb, string.Empty);
            Line(sb, "Logs: {0}", AppPaths.LogsDirectory);
            Line(sb, "Capturas: {0}", AppPaths.CapturesDirectory);
            return sb.ToString();
        }

        public static void AppendCaptureStats(StringBuilder sb, string title, CapturedFrame frame, long elapsedMs)
        {
            Line(sb, "[{0}]", title);
            Line(sb, "  Modo: {0} | CAPTUREBLT: {1} | Imagem: {2}x{3} px | Tempo: {4} ms",
                frame.Mode, frame.UsedCaptureBlt, frame.Image.Width, frame.Image.Height, elapsedMs);
            foreach (var s in frame.MonitorStats)
            {
                Line(sb, "  Monitor {0} ({1}): {2:0.0}% de pixels não pretos{3}",
                    s.MonitorIndex, s.DeviceName, s.NonBlackPercent, s.NonBlackPercent < 1.0 ? "  <-- SUSPEITO (preto)" : string.Empty);
            }
            Line(sb, string.Empty);
        }

        private static void AppendMonitors(StringBuilder sb, IDisplayService display)
        {
            Line(sb, "[Monitores]");
            DesktopTopology topology;
            try
            {
                topology = display.GetTopology();
            }
            catch (Exception ex)
            {
                Line(sb, "  ERRO ao enumerar monitores: {0}", ex.Message);
                Line(sb, string.Empty);
                return;
            }

            PixelRect system = display.GetSystemVirtualScreen();
            Line(sb, "  Monitores ativos: {0} (SM_CMONITORS = {1})", topology.Monitors.Count, DisplayService.GetSystemMonitorCount());
            Line(sb, "  Desktop virtual (união rcMonitor): {0}", topology.VirtualBounds);
            Line(sb, "  Desktop virtual (SM_*VIRTUALSCREEN): {0}{1}", system,
                system == topology.VirtualBounds ? "  [confere]" : "  <-- DIVERGENTE");

            foreach (var m in topology.Monitors)
            {
                Line(sb, "  Monitor {0}{1}: {2}", m.Index, m.IsPrimary ? " (principal)" : string.Empty, m.DeviceName);
                Line(sb, "    Limites físicos: {0}", m.Bounds);
                Line(sb, "    Área útil:       {0}", m.WorkArea);
                Line(sb, "    DPI efetivo:     {0} ({1}%)", m.Dpi, m.ScalePercent);
                Line(sb, "    Modo de vídeo:   {0}x{1} @ {2} Hz, rotação {3}°{4}", m.ModeWidth, m.ModeHeight, m.RefreshHz,
                    m.OrientationDegrees, m.BoundsMatchVideoMode ? "  [confere com limites]" : "  <-- DIFERENTE dos limites (virtualização de DPI?)");
                Line(sb, "    Origem no bitmap virtual: {0}", topology.GlobalToBitmap(m.Bounds.TopLeft));
            }

            var gaps = topology.GetUncoveredRects();
            long gapArea = gaps.Sum(g => g.Area);
            Line(sb, "  Áreas sem monitor (pintadas de preto): {0} retângulo(s), {1} px", gaps.Count, gapArea);
            Line(sb, string.Empty);
        }

        private static void AppendCursor(StringBuilder sb, IDisplayService display)
        {
            Line(sb, "[Cursor]");
            PixelPoint physical, logical;
            if (SystemInfo.TryGetCursor(out physical, out logical))
            {
                string monitor = "nenhum";
                try
                {
                    var m = display.GetTopology().MonitorAt(physical);
                    if (m != null) monitor = m.Index.ToString(CultureInfo.InvariantCulture);
                }
                catch (Exception)
                {
                }
                Line(sb, "  Físico: {0} | GetCursorPos: {1}{2} | Monitor sob o cursor: {3}", physical, logical,
                    physical == logical ? " [confere]" : " <-- DIVERGENTE", monitor);
            }
            else
            {
                Line(sb, "  Não foi possível obter a posição do cursor.");
            }
            Line(sb, string.Empty);
        }

        private static void AppendHotkeys(StringBuilder sb, IList<HotkeyRegistration> hotkeys)
        {
            Line(sb, "[Atalhos globais]");
            if (hotkeys == null || hotkeys.Count == 0)
            {
                Line(sb, "  Nenhum atalho registrado nesta instância (modo diagnóstico avulso?).");
            }
            else
            {
                foreach (var r in hotkeys)
                {
                    if (r.Success) Line(sb, "  {0}: REGISTRADO ({1:HH:mm:ss})", r.Gesture, r.Timestamp);
                    else Line(sb, "  {0}: FALHOU - erro Win32 {1}: {2}", r.Gesture, r.Win32Error, r.ErrorMessage);
                }
            }

            int? snip = SystemInfo.ReadPrintScreenSnippingSetting();
            string snipText;
            if (!snip.HasValue) snipText = "valor ausente (usa o padrão do Windows; no Windows 11 recente o padrão costuma ser ATIVADO)";
            else if (snip.Value != 0) snipText = "ATIVADA - o Windows pode capturar a tecla Print Screen antes do Clipa";
            else snipText = "desativada";
            Line(sb, "  Opção do Windows \"Usar Print Screen para abrir a captura de tela\": {0}", snipText);
            Line(sb, string.Empty);
        }

        private static void AppendEnvironment(StringBuilder sb)
        {
            Line(sb, "[Outros capturadores em execução]");
            IList<string> tools;
            try
            {
                tools = SystemInfo.GetRunningCaptureTools();
            }
            catch (Exception ex)
            {
                tools = new List<string> { "(erro: " + ex.Message + ")" };
            }
            Line(sb, "  {0}", tools.Count == 0 ? "nenhum conhecido" : string.Join(", ", tools));
            Line(sb, string.Empty);
        }

        private static void AppendCaptures(StringBuilder sb, CaptureCoordinator coordinator)
        {
            Line(sb, "[Capturas nesta execução]");
            if (coordinator == null)
            {
                Line(sb, "  (não aplicável)");
                Line(sb, string.Empty);
                return;
            }
            Line(sb, "  Estado atual: {0}", coordinator.State);
            AppendOutcome(sb, "Última captura", coordinator.LastOutcome);
            AppendOutcome(sb, "Última falha", coordinator.LastFailure);
            Line(sb, string.Empty);
        }

        private static void AppendOutcome(StringBuilder sb, string title, CaptureOutcome o)
        {
            if (o == null)
            {
                Line(sb, "  {0}: nenhuma", title);
                return;
            }
            Line(sb, "  {0}: {1:HH:mm:ss} origem={2} modo={3} -> {4}", title, o.StartedAt, o.Source, o.Mode,
                o.Success ? "OK" : "ERRO: " + o.Error);
            Line(sb, "    {0}x{1} px, {2} monitor(es) | enum={3} ms, captura={4} ms, gravação={5} ms, total={6} ms",
                o.Width, o.Height, o.MonitorCount, o.EnumerateMs, o.CaptureMs, o.SaveMs, o.TotalMs);
            foreach (var s in o.Stats)
                Line(sb, "    Monitor {0}: {1:0.0}% de pixels não pretos", s.MonitorIndex, s.NonBlackPercent);
            foreach (var w in o.Warnings) Line(sb, "    AVISO: {0}", w);
            if (o.FilePath != null) Line(sb, "    Arquivo: {0}", o.FilePath);
        }

        private static string Safe(Func<string> f)
        {
            try
            {
                return f();
            }
            catch (Exception ex)
            {
                return "(erro: " + ex.Message + ")";
            }
        }

        private static void Line(StringBuilder sb, string format, params object[] args)
        {
            sb.AppendLine(args.Length == 0 ? format : string.Format(CultureInfo.InvariantCulture, format, args));
        }
    }
}
