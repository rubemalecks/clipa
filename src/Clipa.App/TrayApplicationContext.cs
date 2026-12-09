using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using Clipa.App.Recording;
using Clipa.App.Services;
using Clipa.App.Views;
using Clipa.Core.Contracts;
using Clipa.Core.Input;
using Clipa.Core.Logging;
using Clipa.Windows.Capture;
using Clipa.Windows.Display;
using Clipa.Windows.Hotkeys;

namespace Clipa.App
{
    /// <summary>
    /// Aplicativo residente na bandeja (Etapa A): menu, atalhos globais, captura de teste do
    /// desktop virtual e diagnóstico. Nenhuma janela principal é aberta.
    /// </summary>
    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private const int HotkeyIdPrintScreen = 1;
        private const int HotkeyIdAlternate = 2;
        private const int HotkeyIdRecord = 3;

        private readonly AppIcon _icon;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly DisplayService _display;
        private readonly HotkeyService _hotkeys;
        private readonly CaptureCoordinator _coordinator;
        private readonly Control _uiInvoker;
        private readonly RecordingController _recording;
        private AppSettings _settings;
        private ToolStripMenuItem _recordItem;
        private DiagnosticsForm _diagnostics;
        private SettingsForm _settingsForm;
        private AboutForm _about;
        private readonly System.Threading.EventWaitHandle _exitSignal;
        private readonly System.Threading.RegisteredWaitHandle _exitWait;

        /// <summary>Evento nomeado que o instalador/desinstalador usa para fechar o Clipa com segurança.</summary>
        public const string ExitEventName = @"Local\RBTech.Clipa.Exit";
        private string _lastSavedPath;

        public TrayApplicationContext()
        {
            // Controle oculto só para enfileirar trabalho na thread da UI (BeginInvoke).
            _uiInvoker = new Control();
            IntPtr forceHandle = _uiInvoker.Handle;
            GC.KeepAlive(forceHandle);

            _display = new DisplayService();
            _coordinator = new CaptureCoordinator(_display, new GdiCaptureService());
            _coordinator.Completed += OnCaptureCompleted;
            _settings = AppSettings.Load();
            _recording = new RecordingController(_display, () => _settings, _uiInvoker);
            _recording.StateChanged += OnRecordingStateChanged;
            _recording.Completed += OnRecordingCompleted;

            _icon = AppIcon.ForTray();
            _menu = BuildMenu();
            _tray = new NotifyIcon
            {
                Icon = _icon.Icon,
                Text = "Clipa - captura de tela",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _tray.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (_recording.State == RecordingState.Recording) _recording.Stop(false);
                else CaptureRegion("bandeja (clique)");
            };
            _tray.BalloonTipClicked += delegate { RevealLastCapture(); };

            _exitSignal = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, ExitEventName);
            _exitWait = System.Threading.ThreadPool.RegisterWaitForSingleObject(_exitSignal, (state, timedOut) =>
            {
                Log.Info("Pedido de encerramento recebido (instalador/desinstalador).");
                _uiInvoker.BeginInvoke(new Action(ExitThread));
            }, null, System.Threading.Timeout.Infinite, true);

            _hotkeys = new HotkeyService();
            _hotkeys.HotkeyPressed += OnHotkeyPressed;
            HotkeyRegistration print = _hotkeys.Register(HotkeyIdPrintScreen, HotkeyGesture.PrintScreen);
            HotkeyRegistration alt = _hotkeys.Register(HotkeyIdAlternate, HotkeyGesture.CtrlShiftF9);
            HotkeyRegistration rec = _hotkeys.Register(HotkeyIdRecord, HotkeyGesture.ShiftPrintScreen);

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            Log.Info("Bandeja pronta. Print Screen: {0}; Ctrl+Shift+F9: {1}; Shift+Print Screen: {2}",
                print.Success ? "OK" : "FALHOU", alt.Success ? "OK" : "FALHOU", rec.Success ? "OK" : "FALHOU");

            string status = string.Format("Print Screen: {0}\nCtrl+Shift+F9: {1}\nShift+Print Screen (gravar): {2}",
                print.Success ? "ativo" : "indisponível (" + print.ErrorMessage + ")",
                alt.Success ? "ativo" : "indisponível (" + alt.ErrorMessage + ")",
                rec.Success ? "ativo" : "indisponível (" + rec.ErrorMessage + ")");
            // Só avisa ao iniciar se algum atalho não pôde ser registrado.
            if (!print.Success || !alt.Success || !rec.Success)
                _tray.ShowBalloonTip(6000, "Clipa: atalho indisponível", status, ToolTipIcon.Warning);
        }

        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();

            var region = new ToolStripMenuItem("Capturar região", null, delegate { CaptureRegion("bandeja (menu)"); });
            region.ShortcutKeyDisplayString = "Print Screen";
            region.Font = new System.Drawing.Font(region.Font, System.Drawing.FontStyle.Bold);
            _recordItem = new ToolStripMenuItem("Gravar região da tela", null, delegate { ToggleRecording("bandeja (menu)"); });
            _recordItem.ShortcutKeyDisplayString = "Shift+Print Screen";
            var full = new ToolStripMenuItem("Capturar tela inteira (salvar PNG)", null,
                delegate { CaptureFull("bandeja (menu)", CaptureMode.VirtualDesktop); });

            var diag = new ToolStripMenuItem("Diagnóstico");
            diag.DropDownItems.Add("Abrir diagnóstico...", null, delegate { ShowDiagnostics(); });
            diag.DropDownItems.Add("Testar captura por monitor (salvar PNG)", null,
                delegate { CaptureFull("bandeja (teste por monitor)", CaptureMode.PerMonitor); });
            diag.DropDownItems.Add("Abrir pasta de logs", null, delegate { DiagnosticsForm.OpenFolder(AppPaths.LogsDirectory); });

            menu.Items.Add(region);
            menu.Items.Add(_recordItem);
            menu.Items.Add(full);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Abrir pasta de capturas", null, delegate { DiagnosticsForm.OpenFolder(AppPaths.CapturesDirectory); });
            menu.Items.Add("Abrir pasta de vídeos", null, delegate { OpenVideos(); });
            menu.Items.Add("Configurações...", null, delegate { ShowSettings(); });
            menu.Items.Add(diag);
            menu.Items.Add("Procurar atualizações...", null, delegate { UpdateForm.ShowSingle(_icon.Icon); });
            menu.Items.Add("Sobre", null, delegate { ShowAbout(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, delegate { ExitThread(); });
            return menu;
        }

        // As capturas são adiadas para depois do fechamento do menu da bandeja; o coordenador
        // ainda aguarda a composição do DWM para que o menu não apareça na imagem.
        private void CaptureRegion(string source)
        {
            if (_menu.Visible) _menu.Close();
            if (_recording.State == RecordingState.Picking || _recording.State == RecordingState.Starting)
            {
                Log.Info("Captura ignorada ({0}): seleção de gravação em andamento", source);
                return;
            }
            _uiInvoker.BeginInvoke(new Action(() => _coordinator.RequestRegionCapture(source)));
        }

        private void CaptureFull(string source, CaptureMode mode)
        {
            if (_menu.Visible) _menu.Close();
            _uiInvoker.BeginInvoke(new Action(() => _coordinator.RequestFullCapture(source, mode)));
        }

        private void ToggleRecording(string source)
        {
            if (_menu.Visible) _menu.Close();
            _uiInvoker.BeginInvoke(new Action(() =>
            {
                if (_recording.State == RecordingState.Idle && _coordinator.State != CaptureState.Idle)
                {
                    Log.Info("Gravação ignorada ({0}): captura em andamento", source);
                    return;
                }
                _recording.Toggle(source);
            }));
        }

        private void OnRecordingStateChanged(object sender, EventArgs e)
        {
            bool recording = _recording.State == RecordingState.Recording;
            _recordItem.Text = recording ? "Parar gravação e salvar" : "Gravar região da tela";
            _recordItem.Enabled = _recording.State == RecordingState.Idle || recording;
            _tray.Text = recording ? "Clipa - gravando (clique para parar)" : "Clipa - captura de tela";
            if (recording && _recording.StartWarnings.Count > 0)
                _tray.ShowBalloonTip(8000, "Gravação iniciada com aviso", string.Join("\n", _recording.StartWarnings), ToolTipIcon.Warning);
        }

        private void OnRecordingCompleted(object sender, RecordingOutcome o)
        {
            // Sucesso é silencioso, como copiar/salvar capturas (D010). Só falhas notificam.
            if (o.Saved) _lastSavedPath = o.FilePath;
            if (o.Error != null)
                _tray.ShowBalloonTip(10000, "Falha na gravação", o.Error + "\nVeja Diagnóstico > Abrir pasta de logs.", ToolTipIcon.Error);
        }

        private void OpenVideos()
        {
            try
            {
                System.IO.Directory.CreateDirectory(AppPaths.VideosDirectory);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Falha ao criar a pasta de vídeos");
            }
            DiagnosticsForm.OpenFolder(AppPaths.VideosDirectory);
        }

        private void ShowSettings()
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Activate();
                return;
            }
            var copy = AppSettings.Load();
            _settingsForm = new SettingsForm(copy, _icon.Icon);
            _settingsForm.FormClosed += (s, e) =>
            {
                if (_settingsForm.DialogResult == DialogResult.OK) _settings = copy;
                _settingsForm = null;
            };
            _settingsForm.Show();
            _settingsForm.Activate();
        }

        private void OnHotkeyPressed(object sender, HotkeyPressedEventArgs e)
        {
            if (e.Id == HotkeyIdRecord)
            {
                ToggleRecording("atalho Shift+Print Screen");
                return;
            }
            string source = e.Id == HotkeyIdPrintScreen ? "atalho Print Screen" : "atalho " + e.Gesture;
            CaptureRegion(source);
        }

        private void OnCaptureCompleted(object sender, CaptureOutcome o)
        {
            if (o.Kind == CaptureKind.Region && o.RegionResult == Overlay.SessionEndKind.TextRequested && o.TextImage != null)
            {
                ExtractText(o.TextImage);
                return;
            }
            if (o.Kind == CaptureKind.Region && o.Success)
            {
                // Copiar e salvar são silenciosos: nenhuma notificação em caso de sucesso.
                if (o.RegionResult == Overlay.SessionEndKind.Saved) _lastSavedPath = o.FilePath;
                return;
            }
            if (o.Success)
            {
                _lastSavedPath = o.FilePath;
                string text = string.Format("{0}x{1} px, {2} monitor(es) em {3} ms ({4}).\nClique para abrir a pasta.",
                    o.Width, o.Height, o.MonitorCount, o.TotalMs, o.Source);
                if (o.Warnings.Count > 0) text = string.Join("\n", o.Warnings) + "\n" + text;
                _tray.ShowBalloonTip(5000, "Captura salva", text, o.Warnings.Count > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
            }
            else
            {
                _lastSavedPath = null;
                _tray.ShowBalloonTip(8000, "Falha na captura",
                    o.Error + "\nVeja Diagnóstico > Abrir pasta de logs.", ToolTipIcon.Error);
            }
        }

        /// <summary>OCR fora da thread da UI; a janela abre na hora e recebe o texto ao terminar.</summary>
        private void ExtractText(System.Drawing.Bitmap image)
        {
            var form = new OcrResultForm(_icon.Icon);
            form.ShowBusy();
            form.Show();
            form.Activate();
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    return Clipa.Windows.Ocr.OcrService.Recognize(image);
                }
                finally
                {
                    image.Dispose();
                }
            }).ContinueWith(t => _uiInvoker.BeginInvoke(new Action(() =>
            {
                if (form.IsDisposed) return;
                if (t.IsFaulted)
                {
                    Exception ex = t.Exception.GetBaseException();
                    Log.Error(ex, "[ocr] falha");
                    form.ShowError(ex.Message);
                    return;
                }
                Clipa.Windows.Ocr.OcrText r = t.Result;
                form.ShowResult(r.Text, string.Format("{0} linha(s), idioma {1}.", r.Lines, r.Language));
            })));
        }

        private void RevealLastCapture()
        {
            if (string.IsNullOrEmpty(_lastSavedPath)) return;
            try
            {
                Process.Start("explorer.exe", "/select,\"" + _lastSavedPath + "\"");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Falha ao abrir o Explorer");
            }
        }

        private void ShowDiagnostics()
        {
            if (_diagnostics != null && !_diagnostics.IsDisposed)
            {
                _diagnostics.Activate();
                return;
            }
            _diagnostics = new DiagnosticsForm(
                () => DiagnosticsReport.Build(_display, _hotkeys.Registrations.ToList(), _coordinator), _icon.Icon);
            _diagnostics.FormClosed += delegate { _diagnostics = null; };
            _diagnostics.Show();
            _diagnostics.Activate();
        }

        private void ShowAbout()
        {
            if (_about != null && !_about.IsDisposed)
            {
                _about.Activate();
                return;
            }
            _about = new AboutForm(_icon.Icon);
            _about.FormClosed += delegate { _about = null; };
            _about.Show();
            _about.Activate();
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            Log.Info("[sistema] configuração de vídeo alterada; a próxima captura reenumera os monitores.");
            _coordinator.CancelActiveSession("monitores/resolução/DPI alterados durante a seleção");
            _recording.Interrupt("monitores/resolução/DPI alterados");
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            Log.Info("[sistema] modo de energia: {0}", e.Mode);
        }

        protected override void ExitThreadCore()
        {
            Log.Info("Encerrando Clipa.");
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _exitWait.Unregister(null);
            _exitSignal.Dispose();
            _recording.Shutdown();
            if (_diagnostics != null && !_diagnostics.IsDisposed) _diagnostics.Close();
            if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.Close();
            _hotkeys.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _menu.Dispose();
            _icon.Dispose();
            _uiInvoker.Dispose();
            base.ExitThreadCore();
        }
    }
}
