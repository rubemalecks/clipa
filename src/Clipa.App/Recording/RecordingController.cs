using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Clipa.App.Services;
using Clipa.Core.Contracts;
using Clipa.Core.Export;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Windows.Recording;

namespace Clipa.App.Recording
{
    internal enum RecordingState
    {
        Idle,
        Picking,
        Starting,
        Recording,
        Finishing
    }

    internal sealed class RecordingOutcome
    {
        public RecordingOutcome()
        {
            Warnings = new List<string>();
        }

        public bool Saved { get; set; }
        public bool Discarded { get; set; }
        public string FilePath { get; set; }
        public string Error { get; set; }
        public IList<string> Warnings { get; private set; }
    }

    /// <summary>
    /// Fluxo de gravação: seleção ao vivo → grava (thread própria) → parar/descartar.
    /// Sessão única; todos os métodos públicos são chamados na thread da UI.
    /// </summary>
    internal sealed class RecordingController
    {
        private readonly IDisplayService _display;
        private readonly Func<AppSettings> _settings;
        private readonly Control _invoker;
        private RegionPicker _picker;
        private ScreenRecorder _recorder;
        private RecordingBorder _border;
        private RecordingBar _bar;
        private IList<string> _startWarnings;

        public RecordingController(IDisplayService display, Func<AppSettings> settings, Control invoker)
        {
            _display = display;
            _settings = settings;
            _invoker = invoker;
            State = RecordingState.Idle;
        }

        public RecordingState State { get; private set; }

        /// <summary>Avisos do início da gravação (ex.: microfone indisponível).</summary>
        public IList<string> StartWarnings { get { return _startWarnings ?? new List<string>(); } }

        public event EventHandler StateChanged;
        public event EventHandler<RecordingOutcome> Completed;

        /// <summary>Shift+Print Screen: inicia a seleção ou, se já gravando, para e salva.</summary>
        public void Toggle(string source)
        {
            switch (State)
            {
                case RecordingState.Idle:
                    StartPicking(source);
                    break;
                case RecordingState.Recording:
                    Stop(false);
                    break;
                default:
                    Log.Info("[gravação] pedido ignorado ({0}): estado {1}", source, State);
                    break;
            }
        }

        public void StartPicking(string source)
        {
            if (State != RecordingState.Idle) return;
            Log.Info("[gravação] pedido recebido: {0}", source);
            DesktopTopology topology;
            try
            {
                topology = _display.GetTopology();
            }
            catch (Exception ex)
            {
                Fail("Não foi possível enumerar os monitores: " + ex.Message);
                return;
            }
            SetState(RecordingState.Picking);
            _picker = new RegionPicker(topology);
            _picker.Completed += (s, region) =>
            {
                _picker = null;
                if (!region.HasValue)
                {
                    SetState(RecordingState.Idle);
                    return;
                }
                BeginRecording(region.Value, topology);
            };
            _picker.Show();
        }

        private void BeginRecording(PixelRect region, DesktopTopology topology)
        {
            AppSettings settings = _settings();
            string path;
            try
            {
                Directory.CreateDirectory(AppPaths.VideosDirectory);
                path = CaptureFileNames.NextAvailablePath(AppPaths.VideosDirectory, DateTime.Now, null, ".mp4", File.Exists);
            }
            catch (Exception ex)
            {
                Fail("Não foi possível usar a pasta de vídeos: " + ex.Message);
                return;
            }

            var options = new RecordingOptions
            {
                Fps = settings.RecordFps,
                SystemAudio = settings.RecordSystemAudio,
                Microphone = settings.RecordMicrophone,
                DrawCursor = settings.RecordCursor,
                CompactFile = settings.RecordCompact
            };
            ScreenRecorder recorder;
            try
            {
                recorder = new ScreenRecorder(region, path, options);
            }
            catch (ArgumentException ex)
            {
                Fail(ex.Message);
                return;
            }
            SetState(RecordingState.Starting);
            _recorder = recorder; // referência mantida para Shutdown() durante a inicialização
            ShowChrome(recorder, topology, options);
            _bar.SetBusy("Iniciando...");
            Task<IList<string>> start = Task.Run(() => recorder.Start());
            start.ContinueWith(t => _invoker.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted)
                {
                    _recorder = null;
                    CloseChrome();
                    Fail(t.Exception.GetBaseException().Message);
                    return;
                }
                if (_recorder != recorder) return; // encerrado durante a inicialização
                _startWarnings = t.Result;
                if (_startWarnings.Count > 0) _bar.SetAudioWarning();
                _bar.SetBusy(null);
                SetState(RecordingState.Recording);
            })));
        }

        private void CloseChrome()
        {
            if (_border != null)
            {
                _border.Close();
                _border = null;
            }
            if (_bar != null)
            {
                _bar.Close();
                _bar = null;
            }
        }

        private void ShowChrome(ScreenRecorder rec, DesktopTopology topology, RecordingOptions options)
        {
            PixelRect region = rec.Region;
            DisplayMonitor m = topology.MonitorAt(new PixelPoint(region.Left + region.Width / 2, region.Bottom - 1))
                               ?? topology.MonitorAt(new PixelPoint(region.Left, region.Top)) ?? topology.Primary;
            float scale = m.Dpi / 96f;
            _border = new RecordingBorder(region, scale);
            _border.ShowBorder();

            string audio;
            if (options.SystemAudio && options.Microphone) audio = "som + microfone";
            else if (options.SystemAudio) audio = "com som";
            else if (options.Microphone) audio = "microfone";
            else audio = "sem som";
            _bar = new RecordingBar(scale, () => rec.Elapsed, audio);
            _bar.StopClicked += delegate { Stop(false); };
            _bar.DiscardClicked += delegate
            {
                var answer = MessageBox.Show("Descartar esta gravação? O vídeo não será salvo.", "Clipa",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2,
                    MessageBoxOptions.DefaultDesktopOnly);
                if (answer == DialogResult.Yes) Stop(true);
            };
            _bar.ShowNear(region, m.Bounds);
        }

        /// <summary>Para a gravação (salvando, ou descartando o arquivo).</summary>
        public void Stop(bool discard)
        {
            if (State != RecordingState.Recording || _recorder == null) return;
            ScreenRecorder recorder = _recorder;
            _recorder = null;
            SetState(RecordingState.Finishing);
            if (_border != null)
            {
                _border.Close();
                _border = null;
            }
            if (_bar != null) _bar.SetBusy("Salvando...");
            IList<string> startWarnings = _startWarnings;

            Task.Run(() => discard ? recorder.Discard() : recorder.Stop()).ContinueWith(t => _invoker.BeginInvoke(new Action(() =>
            {
                CloseChrome();
                var outcome = new RecordingOutcome { Discarded = discard };
                if (t.IsFaulted)
                {
                    outcome.Error = t.Exception.GetBaseException().Message;
                }
                else
                {
                    RecordingResult r = t.Result;
                    outcome.Saved = r.Saved;
                    outcome.FilePath = r.FilePath;
                    outcome.Error = r.Error;
                    foreach (string w in r.Warnings) outcome.Warnings.Add(w);
                }
                SetState(RecordingState.Idle);
                Raise(outcome);
            })));
        }

        /// <summary>Cancela a seleção ou encerra (salvando) uma gravação em andamento.</summary>
        public void Interrupt(string reason)
        {
            if (State == RecordingState.Picking && _picker != null)
            {
                Log.Info("[gravação] seleção cancelada: {0}", reason);
                _picker.Cancel();
            }
            else if (State == RecordingState.Recording)
            {
                Log.Info("[gravação] encerrada: {0}", reason);
                Stop(false);
            }
        }

        /// <summary>Encerramento do aplicativo: finaliza o arquivo de forma síncrona.</summary>
        public void Shutdown()
        {
            if (_picker != null) _picker.Cancel();
            if (_recorder != null)
            {
                _recorder.Stop();
                _recorder = null;
            }
            CloseChrome();
        }

        private void Fail(string message)
        {
            Log.Warn("[gravação] falha: {0}", message);
            SetState(RecordingState.Idle);
            Raise(new RecordingOutcome { Error = message });
        }

        private void Raise(RecordingOutcome outcome)
        {
            EventHandler<RecordingOutcome> h = Completed;
            if (h != null) h(this, outcome);
        }

        private void SetState(RecordingState state)
        {
            if (State == state) return;
            State = state;
            EventHandler h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
