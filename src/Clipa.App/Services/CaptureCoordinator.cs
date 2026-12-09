using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Clipa.App.Overlay;
using Clipa.Core.Contracts;
using Clipa.Core.Export;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Windows.Capture;
using Clipa.Windows.Diagnostics;

namespace Clipa.App.Services
{
    internal enum CaptureState
    {
        Idle,
        Capturing,
        Selecting,
        Exporting
    }

    internal enum CaptureKind
    {
        Region,
        FullDesktop
    }

    /// <summary>Resultado de uma captura, com tempos por fase para o diagnóstico.</summary>
    internal sealed class CaptureOutcome
    {
        public CaptureOutcome()
        {
            Warnings = new List<string>();
            Stats = new List<MonitorContentStats>();
            StartedAt = DateTime.Now;
        }

        public DateTime StartedAt { get; set; }
        public CaptureKind Kind { get; set; }
        public string Source { get; set; }
        public CaptureMode Mode { get; set; }
        public bool Success { get; set; }
        /// <summary>Somente para captura de região: como a sessão terminou.</summary>
        public SessionEndKind? RegionResult { get; set; }
        /// <summary>Somente em "Copiar texto": recorte para o OCR (o receptor do evento é o dono).</summary>
        public System.Drawing.Bitmap TextImage { get; set; }
        public string FilePath { get; set; }
        public string Error { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int MonitorCount { get; set; }
        public long EnumerateMs { get; set; }
        public long CaptureMs { get; set; }
        public long OverlayReadyMs { get; set; }
        public long SaveMs { get; set; }
        public long TotalMs { get; set; }
        public IList<MonitorContentStats> Stats { get; set; }
        public IList<string> Warnings { get; private set; }
    }

    /// <summary>
    /// Orquestrador das capturas. Garante sessão única: pedidos durante uma captura em andamento
    /// são ignorados e registrados. Deve ser chamado na thread da UI.
    /// Fluxo de região: enumera → congela o desktop virtual → abre overlays → copiar/salvar/cancelar.
    /// </summary>
    internal sealed class CaptureCoordinator
    {
        private const double BlackWarningPercent = 1.0;

        private readonly IDisplayService _display;
        private readonly GdiCaptureService _capture;
        private OverlaySession _session;
        private int _busy;

        public CaptureCoordinator(IDisplayService display, GdiCaptureService capture)
        {
            _display = display;
            _capture = capture;
            State = CaptureState.Idle;
        }

        /// <summary>Disparado na thread da UI ao fim de cada captura (sucesso, cancelamento ou falha).</summary>
        public event EventHandler<CaptureOutcome> Completed;

        public CaptureState State { get; private set; }
        public CaptureOutcome LastOutcome { get; private set; }
        public CaptureOutcome LastFailure { get; private set; }

        /// <summary>Fluxo principal: congela todos os monitores e abre a seleção de região.</summary>
        public void RequestRegionCapture(string source)
        {
            if (!TryBegin(source, "região")) return;

            var outcome = new CaptureOutcome { Kind = CaptureKind.Region, Source = source, Mode = CaptureMode.VirtualDesktop };
            var total = Stopwatch.StartNew();
            CapturedFrame frame = null;
            try
            {
                frame = CaptureFrame(outcome, CaptureMode.VirtualDesktop);

                State = CaptureState.Selecting;
                var session = new OverlaySession(frame);
                CapturedFrame owned = frame;
                frame = null;
                _session = session;
                session.Ended += (s, e) =>
                {
                    _session = null;
                    owned.Dispose();
                    outcome.RegionResult = e.Kind;
                    outcome.TextImage = e.Image;
                    outcome.FilePath = e.FilePath;
                    if (e.Kind != SessionEndKind.Cancelled)
                    {
                        outcome.Width = e.Width;
                        outcome.Height = e.Height;
                    }
                    outcome.Success = outcome.Error == null;
                    if (!outcome.Success) LastFailure = outcome;
                    Finish(outcome, total);
                };
                session.Show();
                outcome.OverlayReadyMs = total.ElapsedMilliseconds;
                Log.Info("[captura] overlays prontos em {0} ms desde o pedido", outcome.OverlayReadyMs);
            }
            catch (Exception ex)
            {
                if (frame != null) frame.Dispose();
                if (_session != null)
                {
                    outcome.Error = ex.Message;
                    Log.Error(ex, "[captura] falha ao abrir a seleção");
                    _session.Cancel(); // dispara Ended → Finish
                }
                else
                {
                    Fail(outcome, total, ex.Message, ex);
                }
            }
        }

        /// <summary>Captura o desktop virtual inteiro e grava PNG diretamente (teste/diagnóstico).</summary>
        public void RequestFullCapture(string source, CaptureMode mode)
        {
            if (!TryBegin(source, "tela inteira " + mode)) return;

            var outcome = new CaptureOutcome { Kind = CaptureKind.FullDesktop, Source = source, Mode = mode };
            var total = Stopwatch.StartNew();
            CapturedFrame frame = null;
            try
            {
                frame = CaptureFrame(outcome, mode);

                State = CaptureState.Exporting;
                string directory = AppPaths.CapturesDirectory;
                Directory.CreateDirectory(directory);
                string suffix = mode == CaptureMode.PerMonitor ? "_pormonitor" : "_telainteira";
                string path = CaptureFileNames.NextAvailablePath(directory, DateTime.Now, suffix, ".png", File.Exists);

                CapturedFrame ownedFrame = frame;
                frame = null; // a tarefa de gravação passa a ser dona do frame
                var saveWatch = Stopwatch.StartNew();
                Task.Factory.StartNew(() =>
                {
                    try
                    {
                        using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            ownedFrame.Image.Save(fs, ImageFormat.Png);
                        }
                    }
                    finally
                    {
                        ownedFrame.Dispose();
                    }
                }).ContinueWith(t =>
                {
                    outcome.SaveMs = saveWatch.ElapsedMilliseconds;
                    if (t.IsFaulted)
                    {
                        Exception ex = t.Exception.GetBaseException();
                        Fail(outcome, total, "Falha ao salvar PNG em " + path + ": " + ex.Message, ex);
                    }
                    else
                    {
                        outcome.FilePath = path;
                        outcome.Success = true;
                        Finish(outcome, total);
                    }
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
            catch (Exception ex)
            {
                if (frame != null) frame.Dispose();
                Fail(outcome, total, ex.Message, ex);
            }
        }

        /// <summary>Cancela a seleção em andamento (ex.: mudança de monitores/DPI).</summary>
        public void CancelActiveSession(string reason)
        {
            OverlaySession s = _session;
            if (s == null || !s.IsActive) return;
            Log.Warn("[captura] sessão cancelada: {0}", reason);
            s.Cancel();
        }

        private bool TryBegin(string source, string what)
        {
            Log.Info("[captura] pedido recebido: {0}, origem={1}", what, source);
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            {
                Log.Warn("[captura] pedido ignorado: já existe uma sessão em andamento (estado={0}).", State);
                return false;
            }
            return true;
        }

        private CapturedFrame CaptureFrame(CaptureOutcome outcome, CaptureMode mode)
        {
            State = CaptureState.Capturing;
            SystemInfo.WaitForComposition();

            var sw = Stopwatch.StartNew();
            DesktopTopology topology = _display.GetTopology();
            outcome.EnumerateMs = sw.ElapsedMilliseconds;
            outcome.MonitorCount = topology.Monitors.Count;
            Log.Info("[captura] enumeração: {0} monitor(es), virtual={1}, {2} ms",
                topology.Monitors.Count, topology.VirtualBounds, outcome.EnumerateMs);
            foreach (var m in topology.Monitors) Log.Info("[captura]   {0}", m);

            sw.Restart();
            CapturedFrame frame = _capture.Capture(topology, mode, true);
            outcome.CaptureMs = sw.ElapsedMilliseconds;
            outcome.Width = frame.Image.Width;
            outcome.Height = frame.Image.Height;
            outcome.Stats = frame.MonitorStats;
            Log.Info("[captura] backend GDI ({0}, CAPTUREBLT={1}): {2}x{3} px em {4} ms",
                mode, frame.UsedCaptureBlt, outcome.Width, outcome.Height, outcome.CaptureMs);

            foreach (var s in frame.MonitorStats)
            {
                Log.Info("[captura]   monitor {0} ({1}): {2:0.0}% de pixels não pretos (amostra {3})",
                    s.MonitorIndex, s.DeviceName, s.NonBlackPercent, s.SampledPixels);
                if (s.NonBlackPercent < BlackWarningPercent)
                {
                    string warn = string.Format("Monitor {0} ({1}) saiu praticamente preto na captura.", s.MonitorIndex, s.DeviceName);
                    outcome.Warnings.Add(warn);
                    Log.Warn("[captura] {0} Pode ser conteúdo realmente escuro, proteção de conteúdo ou falha de captura.", warn);
                }
            }
            return frame;
        }

        private void Fail(CaptureOutcome outcome, Stopwatch total, string message, Exception ex)
        {
            outcome.Success = false;
            outcome.Error = message;
            Log.Error(ex, "[captura] falha (origem={0}): {1}", outcome.Source, message);
            LastFailure = outcome;
            Finish(outcome, total);
        }

        private void Finish(CaptureOutcome outcome, Stopwatch total)
        {
            outcome.TotalMs = total.ElapsedMilliseconds;
            LastOutcome = outcome;
            State = CaptureState.Idle;
            Interlocked.Exchange(ref _busy, 0);

            uint gdi, user;
            SystemInfo.GetGuiResourceCounts(out gdi, out user);
            Log.Info("[captura] sessão finalizada: tipo={0}, resultado={1}, arquivo={2} | enum={3} ms, captura={4} ms, overlay={5} ms, total={6} ms | GDI={7} USER={8}",
                outcome.Kind, outcome.Success ? (outcome.RegionResult.HasValue ? outcome.RegionResult.Value.ToString() : "OK") : "ERRO",
                outcome.FilePath ?? "-", outcome.EnumerateMs, outcome.CaptureMs, outcome.OverlayReadyMs, outcome.TotalMs, gdi, user);

            var handler = Completed;
            if (handler != null) handler(this, outcome);
        }
    }
}
