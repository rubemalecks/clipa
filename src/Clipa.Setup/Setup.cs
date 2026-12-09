using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Instalador do Clipa")]
[assembly: AssemblyProduct("Clipa")]
[assembly: AssemblyCompany("RBTech Soluções")]
[assembly: AssemblyCopyright("Licença MIT")]

namespace Clipa.Setup
{
    /// <summary>
    /// Instalador por usuário, sem administrador. Copia o Clipa.exe embutido para
    /// %LOCALAPPDATA%\Programs\Clipa, cria atalho no menu Iniciar, registra a desinstalação em
    /// "Aplicativos instalados" e (opcional, ligado por padrão) inicia com o Windows só na bandeja.
    ///
    /// Uso: Clipa-Setup.exe [/silent] [/noautostart] [/nolaunch]
    ///      /desktop = cria atalho na área de trabalho (em /silent, um atalho existente é mantido)
    ///      /printscreen = assume a tecla Print Screen (desliga a do Windows e fecha outros capturadores)
    ///      Clipa-Setup.exe /uninstall [/silent]          (o mesmo executável vira Uninstall.exe)
    ///      Testes: [/dir=PASTA] [/noregister]            (outra pasta; sem registro nem atalhos)
    /// </summary>
    internal static class Setup
    {
        private const string AppName = "Clipa";
        private const string Publisher = "RBTech Soluções";
        private const string ExitEventName = @"Local\RBTech.Clipa.Exit";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Clipa";
        private const string RepositoryUrl = "https://github.com/rubemalecks/clipa";

        private static bool _silent, _noRegister;
        private static string _dir;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _silent = Has(args, "/silent");
            _noRegister = Has(args, "/noregister");
            _dir = Option(args, "/dir=") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
            try
            {
                if (Has(args, "/uninstall")) return Uninstall();
                string shot = Option(args, "/screenshot=");
                if (shot != null)
                {
                    // Somente para conferir o layout: desenha a janela fora da tela e sai.
                    using (var form = new InstallForm(_dir, PrintScreenTakeover.Detect()))
                    {
                        form.StartPosition = FormStartPosition.Manual;
                        form.Location = new Point(-20000, -20000);
                        form.ShowInTaskbar = false;
                        form.Show();
                        Application.DoEvents();
                        using (var bmp = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                            bmp.Save(shot, System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    return 0;
                }
                bool autostart = !Has(args, "/noautostart");
                bool launch = !Has(args, "/nolaunch");
                bool printScreen = Has(args, "/printscreen");
                bool desktop = Has(args, "/desktop") || File.Exists(DesktopShortcutPath);
                var conflicts = PrintScreenTakeover.Detect();
                if (!_silent)
                {
                    using (var form = new InstallForm(_dir, conflicts))
                    {
                        if (form.ShowDialog() != DialogResult.OK) return 2;
                        autostart = form.Autostart;
                        launch = form.Launch;
                        desktop = form.Desktop;
                        printScreen = form.PrintScreen;
                    }
                }
                string psReport = null;
                Install(autostart, false, desktop);
                if (printScreen && !_noRegister) psReport = PrintScreenTakeover.Apply(conflicts, _dir);
                if (launch) Process.Start(new ProcessStartInfo(ExePath) { UseShellExecute = true, WorkingDirectory = _dir });
                if (!_silent)
                    MessageBox.Show("O Clipa foi instalado.\n\n" + (psReport ?? "") +
                                    "• Print Screen: capturar uma área\n" +
                                    "• Shift+Print Screen: gravar a tela\n" +
                                    "• Ícone do clipe perto do relógio: menu e configurações\n\n" +
                                    "Para remover: Configurações do Windows → Aplicativos → Clipa.",
                        "Clipa instalado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            catch (Exception ex)
            {
                if (!_silent)
                    MessageBox.Show("Não foi possível concluir:\n" + ex.Message, "Instalador do Clipa",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static string ExePath { get { return Path.Combine(_dir, "Clipa.exe"); } }
        private static string UninstallerPath { get { return Path.Combine(_dir, "Uninstall.exe"); } }

        private static string ShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Clipa.lnk"); }
        }

        private static string DesktopShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Clipa.lnk"); }
        }

        private static void Install(bool autostart, bool launch, bool desktop)
        {
            CloseRunningClipa();
            Directory.CreateDirectory(_dir);

            string tmp = ExePath + ".new";
            using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream("Clipa.exe"))
            {
                if (src == null) throw new InvalidOperationException("Instalador corrompido: Clipa.exe não encontrado.");
                using (FileStream dst = File.Create(tmp)) src.CopyTo(dst);
            }
            if (File.Exists(ExePath)) File.Delete(ExePath);
            File.Move(tmp, ExePath);

            string self = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(UninstallerPath), StringComparison.OrdinalIgnoreCase))
                File.Copy(self, UninstallerPath, true);

            if (!_noRegister)
            {
                using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (autostart) run.SetValue(AppName, "\"" + ExePath + "\" --startup", RegistryValueKind.String);
                    else if (run.GetValue(AppName) != null) run.DeleteValue(AppName, false);
                }
                string version = FileVersionInfo.GetVersionInfo(ExePath).ProductVersion ?? "";
                long sizeKb = (new FileInfo(ExePath).Length + new FileInfo(UninstallerPath).Length) / 1024;
                using (RegistryKey u = Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    u.SetValue("DisplayName", AppName);
                    u.SetValue("DisplayVersion", version);
                    u.SetValue("Publisher", Publisher);
                    u.SetValue("DisplayIcon", ExePath);
                    u.SetValue("InstallLocation", _dir);
                    u.SetValue("UninstallString", "\"" + UninstallerPath + "\" /uninstall");
                    u.SetValue("QuietUninstallString", "\"" + UninstallerPath + "\" /uninstall /silent");
                    u.SetValue("URLInfoAbout", RepositoryUrl);
                    u.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    u.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    u.SetValue("EstimatedSize", (int)sizeKb, RegistryValueKind.DWord);
                }
                CreateShortcut(ShortcutPath, ExePath, "Captura e gravação de tela");
                if (desktop) CreateShortcut(DesktopShortcutPath, ExePath, "Captura e gravação de tela");
                else if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath);
            }

            if (launch) Process.Start(new ProcessStartInfo(ExePath) { UseShellExecute = true, WorkingDirectory = _dir });
        }

        private static int Uninstall()
        {
            if (!_silent && MessageBox.Show("Remover o Clipa deste computador?\n\nSuas capturas (Imagens\\Clipa) e vídeos (Vídeos\\Clipa) serão mantidos.",
                    "Desinstalar o Clipa", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 2;

            CloseRunningClipa();
            if (!_noRegister)
            {
                PrintScreenTakeover.Restore(_dir);
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (run != null && run.GetValue(AppName) != null) run.DeleteValue(AppName, false);
                }
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
                if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
                if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath);
                // Configurações e logs do aplicativo (não inclui imagens nem vídeos do usuário).
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RBTech", AppName);
                try
                {
                    if (Directory.Exists(data)) Directory.Delete(data, true);
                }
                catch (IOException)
                {
                }
            }
            if (File.Exists(ExePath)) File.Delete(ExePath);

            // O desinstalador pode estar rodando de dentro da pasta: apaga a pasta depois de sair.
            string self = Path.GetFullPath(Application.ExecutablePath);
            if (self.StartsWith(Path.GetFullPath(_dir), StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + _dir + "\"")
                {
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = false
                });
            }
            else if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }

            if (!_silent) MessageBox.Show("O Clipa foi removido.", "Desinstalar o Clipa", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        /// <summary>Pede ao Clipa em execução que feche (evento nomeado) e espera até 10 s.</summary>
        private static void CloseRunningClipa()
        {
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(ExitEventName, out signal))
            {
                using (signal) signal.Set();
            }
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                bool running = false;
                foreach (Process p in Process.GetProcessesByName("Clipa"))
                {
                    try
                    {
                        if (string.Equals(p.MainModule.FileName, ExePath, StringComparison.OrdinalIgnoreCase)) running = true;
                    }
                    catch (Exception)
                    {
                    }
                    p.Dispose();
                }
                if (!running) return;
                Thread.Sleep(200);
            }
            throw new InvalidOperationException("O Clipa ainda está aberto. Feche-o pelo ícone da bandeja (Sair) e tente de novo.");
        }

        private static void CreateShortcut(string lnk, string target, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            try
            {
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type t = sc.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                System.Runtime.InteropServices.Marshal.ReleaseComObject(sc);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }

        private static bool Has(string[] args, string flag)
        {
            foreach (string a in args) if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string Option(string[] args, string prefix)
        {
            foreach (string a in args)
                if (a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return a.Substring(prefix.Length).Trim('"');
            return null;
        }
    }

    /// <summary>
    /// Opção "usar a tecla Print Screen para o Clipa": desliga o atalho da Ferramenta de Captura
    /// do Windows (HKCU, sem administrador) e fecha outros capturadores conhecidos, tirando-os da
    /// inicialização. Nada é desinstalado; tudo fica anotado e a desinstalação do Clipa restaura.
    /// </summary>
    internal static class PrintScreenTakeover
    {
        private const string KeyboardKey = @"Control Panel\Keyboard";
        private const string SnippingValue = "PrintScreenKeyForSnippingEnabled";
        private const string StateKey = @"Software\RBTech\Clipa\Setup";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal sealed class Tool
        {
            public string Name;
            public string[] Processes;
            public string Token;
        }

        private static readonly Tool[] Known =
        {
            new Tool { Name = "Lightshot", Processes = new[] { "Lightshot" }, Token = "lightshot" },
            new Tool { Name = "Greenshot", Processes = new[] { "Greenshot" }, Token = "greenshot" },
            new Tool { Name = "ShareX", Processes = new[] { "ShareX" }, Token = "sharex" },
            new Tool { Name = "Flameshot", Processes = new[] { "flameshot" }, Token = "flameshot" },
            new Tool { Name = "PicPick", Processes = new[] { "picpick" }, Token = "picpick" },
            new Tool { Name = "Snagit", Processes = new[] { "Snagit32", "SnagitCapture" }, Token = "snagit" },
            new Tool { Name = "Monosnap", Processes = new[] { "Monosnap" }, Token = "monosnap" },
            new Tool { Name = "Screenpresso", Processes = new[] { "Screenpresso" }, Token = "screenpresso" },
            new Tool { Name = "Gadwin PrintScreen", Processes = new[] { "PrintScreen" }, Token = "gadwin" }
        };

        /// <summary>Capturadores abertos ou configurados para iniciar com o Windows.</summary>
        public static List<Tool> Detect()
        {
            var found = new List<Tool>();
            foreach (Tool t in Known)
            {
                bool hit = false;
                foreach (string p in t.Processes)
                {
                    Process[] procs = Process.GetProcessesByName(p);
                    if (procs.Length > 0) hit = true;
                    foreach (Process x in procs) x.Dispose();
                }
                if (!hit) hit = RunEntries(t).Count > 0 || StartupShortcuts(t).Length > 0;
                if (hit) found.Add(t);
            }
            return found;
        }

        public static bool SnippingKeyEnabled()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KeyboardKey, false))
            {
                object v = k == null ? null : k.GetValue(SnippingValue);
                // Ausente = ligado no Windows 11 recente.
                return v == null || Convert.ToInt32(v) != 0;
            }
        }

        public static string Apply(List<Tool> tools, string installDir)
        {
            var report = new StringBuilder();
            using (RegistryKey state = Registry.CurrentUser.CreateSubKey(StateKey))
            {
                // 1) Ferramenta de Captura do Windows
                using (RegistryKey kb = Registry.CurrentUser.CreateSubKey(KeyboardKey))
                {
                    object prev = kb.GetValue(SnippingValue);
                    if (state.GetValue("SnippingPrevious") == null)
                        state.SetValue("SnippingPrevious", prev == null ? "absent" : Convert.ToString(prev));
                    kb.SetValue(SnippingValue, 0, RegistryValueKind.DWord);
                }
                report.Append("• Print Screen agora abre o Clipa (atalho da Ferramenta de Captura do Windows desligado).\n");

                // 2) Outros capturadores: fecha e tira da inicialização (sem desinstalar)
                string backup = Path.Combine(installDir, "startup-backup");
                foreach (Tool t in tools)
                {
                    foreach (string p in t.Processes)
                        foreach (Process x in Process.GetProcessesByName(p))
                        {
                            try
                            {
                                if (!x.CloseMainWindow() || !x.WaitForExit(2000)) x.Kill();
                                x.WaitForExit(3000);
                            }
                            catch (Exception)
                            {
                            }
                            x.Dispose();
                        }
                    using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    using (RegistryKey saved = state.CreateSubKey("DisabledRun"))
                    {
                        foreach (KeyValuePair<string, string> e in RunEntries(t))
                        {
                            saved.SetValue(e.Key, e.Value);
                            if (run != null) run.DeleteValue(e.Key, false);
                        }
                    }
                    foreach (string lnk in StartupShortcuts(t))
                    {
                        Directory.CreateDirectory(backup);
                        string dest = Path.Combine(backup, Path.GetFileName(lnk));
                        if (File.Exists(dest)) File.Delete(dest);
                        File.Move(lnk, dest);
                    }
                    report.Append("• " + t.Name + " foi fechado e não inicia mais com o Windows (continua instalado).\n");
                }
            }
            report.Append("Se o Print Screen ainda abrir a Ferramenta de Captura, saia e entre de novo no Windows.\n\n");
            return report.ToString();
        }

        /// <summary>Desfaz o Apply: volta o atalho do Windows e a inicialização dos outros programas.</summary>
        public static void Restore(string installDir)
        {
            using (RegistryKey state = Registry.CurrentUser.OpenSubKey(StateKey, false))
            {
                if (state == null) return;
                string prev = state.GetValue("SnippingPrevious") as string;
                if (prev != null)
                    using (RegistryKey kb = Registry.CurrentUser.CreateSubKey(KeyboardKey))
                    {
                        if (prev == "absent") kb.DeleteValue(SnippingValue, false);
                        else kb.SetValue(SnippingValue, int.Parse(prev), RegistryValueKind.DWord);
                    }
                using (RegistryKey saved = state.OpenSubKey("DisabledRun", false))
                using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (saved != null)
                        foreach (string name in saved.GetValueNames())
                            if (run.GetValue(name) == null) run.SetValue(name, saved.GetValue(name));
                }
            }
            string backup = Path.Combine(installDir, "startup-backup");
            if (Directory.Exists(backup))
            {
                string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                foreach (string lnk in Directory.GetFiles(backup, "*.lnk"))
                {
                    string dest = Path.Combine(startup, Path.GetFileName(lnk));
                    if (!File.Exists(dest)) File.Move(lnk, dest);
                }
            }
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\RBTech\Clipa", false);
        }

        private static Dictionary<string, string> RunEntries(Tool t)
        {
            var found = new Dictionary<string, string>();
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (run == null) return found;
                foreach (string name in run.GetValueNames())
                {
                    string cmd = Convert.ToString(run.GetValue(name)) ?? "";
                    if (name.IndexOf(t.Token, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cmd.IndexOf(t.Token, StringComparison.OrdinalIgnoreCase) >= 0)
                        found[name] = cmd;
                }
            }
            return found;
        }

        private static string[] StartupShortcuts(Tool t)
        {
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (!Directory.Exists(startup)) return new string[0];
            return Array.FindAll(Directory.GetFiles(startup, "*.lnk"),
                f => Path.GetFileName(f).IndexOf(t.Token, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }

    internal sealed class InstallForm : Form
    {
        private readonly CheckBox _printScreen;
        private readonly CheckBox _autostart;
        private readonly CheckBox _launch;
        private readonly CheckBox _desktop;

        public InstallForm(string dir, List<PrintScreenTakeover.Tool> conflicts)
        {
            Text = "Instalar o Clipa";
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
            }
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);

            var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
            flow.Controls.Add(new Label { Text = "Clipa — captura e gravação de tela", AutoSize = true, Font = new Font(Font.FontFamily, 12f, FontStyle.Bold) });
            flow.Controls.Add(new Label
            {
                Text = "Será instalado só para o seu usuário, sem pedir administrador, em:\n" + dir,
                AutoSize = true,
                Margin = new Padding(3, 8, 3, 8)
            });
            _autostart = new CheckBox { Text = "Iniciar com o Windows (silencioso, só o ícone na bandeja)", AutoSize = true, Checked = true };
            _launch = new CheckBox { Text = "Abrir o Clipa ao concluir", AutoSize = true, Checked = true };
            flow.Controls.Add(_autostart);
            _desktop = new CheckBox { Text = "Criar atalho na área de trabalho", AutoSize = true, Checked = true };
            flow.Controls.Add(_desktop);
            flow.Controls.Add(_launch);

            _printScreen = new CheckBox
            {
                Text = "Usar a tecla Print Screen para o Clipa (substitui o programa atual)",
                AutoSize = true,
                Checked = true,
                Margin = new Padding(3, 10, 3, 0)
            };
            flow.Controls.Add(_printScreen);
            var names = new List<string>();
            if (PrintScreenTakeover.SnippingKeyEnabled()) names.Add("Ferramenta de Captura do Windows");
            foreach (var t in conflicts) names.Add(t.Name);
            flow.Controls.Add(new Label
            {
                Text = (names.Count > 0 ? "Hoje o Print Screen está com: " + string.Join(", ", names) + ".\n" : "") +
                       "Outros capturadores são fechados e tirados da inicialização, mas continuam instalados.\n" +
                       "Ao desinstalar o Clipa, tudo volta como estava.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(20, 2, 3, 0)
            });
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
            var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
            var ok = new Button { Text = "Instalar", DialogResult = DialogResult.OK, AutoSize = true };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            flow.Controls.Add(buttons);
            Controls.Add(flow);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public bool Autostart { get { return _autostart.Checked; } }
        public bool Launch { get { return _launch.Checked; } }
        public bool Desktop { get { return _desktop.Checked; } }
        public bool PrintScreen { get { return _printScreen.Checked; } }
    }
}
