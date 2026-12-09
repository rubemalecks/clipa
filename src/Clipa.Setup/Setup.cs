using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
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
                bool autostart = !Has(args, "/noautostart");
                bool launch = !Has(args, "/nolaunch");
                if (!_silent)
                {
                    using (var form = new InstallForm(_dir))
                    {
                        if (form.ShowDialog() != DialogResult.OK) return 2;
                        autostart = form.Autostart;
                        launch = form.Launch;
                    }
                }
                Install(autostart, launch);
                if (!_silent)
                    MessageBox.Show("O Clipa foi instalado.\n\n" +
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

        private static void Install(bool autostart, bool launch)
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
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (run != null && run.GetValue(AppName) != null) run.DeleteValue(AppName, false);
                }
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
                if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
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

    internal sealed class InstallForm : Form
    {
        private readonly CheckBox _autostart;
        private readonly CheckBox _launch;

        public InstallForm(string dir)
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
            flow.Controls.Add(_launch);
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
    }
}
