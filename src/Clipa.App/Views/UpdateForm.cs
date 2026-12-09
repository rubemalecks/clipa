using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Clipa.App.Services;
using Clipa.Core.Logging;

namespace Clipa.App.Views
{
    /// <summary>Procurar, baixar e instalar atualização, sempre a pedido do usuário.</summary>
    internal sealed class UpdateForm : Form
    {
        private static UpdateForm _open;

        private readonly Label _title;
        private readonly TextBox _notes;
        private readonly ProgressBar _progress;
        private readonly Button _install;
        private readonly Button _close;
        private UpdateInfo _info;

        public static void ShowSingle(Icon icon)
        {
            if (_open != null && !_open.IsDisposed)
            {
                _open.Activate();
                return;
            }
            _open = new UpdateForm(icon);
            _open.FormClosed += delegate { _open = null; };
            _open.Show();
            _open.Activate();
            _open.StartCheck();
        }

        private UpdateForm(Icon icon)
        {
            Text = "Clipa - Atualizações";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(560, 400);
            MinimumSize = new Size(420, 280);
            MaximizeBox = false;
            MinimizeBox = false;

            _title = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 52, Padding = new Padding(10, 10, 10, 0), Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold) };
            _notes = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
            var notesHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 0) };
            notesHost.Controls.Add(_notes);
            _progress = new ProgressBar { Dock = DockStyle.Fill, Visible = false, Margin = new Padding(3, 8, 12, 3) };

            _install = new Button { Text = "Baixar e instalar", AutoSize = true, Enabled = false };
            _install.Click += delegate { StartInstall(); };
            _close = new Button { Text = "Fechar", AutoSize = true, DialogResult = DialogResult.Cancel };
            _close.Click += delegate { Close(); };
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            buttons.Controls.Add(_close);
            buttons.Controls.Add(_install);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, AutoSize = true, Padding = new Padding(8) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(_progress, 0, 0);
            bottom.Controls.Add(buttons, 1, 0);

            Controls.Add(notesHost);
            Controls.Add(bottom);
            Controls.Add(_title);
            CancelButton = _close;
        }

        private void StartCheck()
        {
            _title.Text = "Procurando atualizações...";
            _notes.Text = "Versão instalada: " + AppInfo.Version;
            UseWaitCursor = true;
            Task.Run(() => UpdateService.Check()).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                UseWaitCursor = false;
                if (t.IsFaulted)
                {
                    Exception ex = t.Exception.GetBaseException();
                    Log.Warn("[atualização] falha ao verificar: {0}", ex.Message);
                    _title.Text = "Não foi possível verificar atualizações.";
                    _notes.Text = ex.Message + "\r\n\r\nConfira a conexão com a internet e tente de novo.";
                    return;
                }
                _info = t.Result;
                if (!_info.IsNewer)
                {
                    _title.Text = "Você já tem a versão mais recente (" + AppInfo.Version + ").";
                    _notes.Text = Notes(_info);
                    return;
                }
                _title.Text = "Nova versão disponível: " + _info.Latest + "  (instalada: " + AppInfo.Version + ")";
                _notes.Text = Notes(_info);
                _install.Enabled = true;
                _install.Focus();
            })));
        }

        /// <summary>
        /// Notas da versão (Markdown do GitHub) em texto simples: sem links, negrito/itálico e as
        /// linhas que só fazem sentido na página (download do instalador, SmartScreen, SHA-256).
        /// </summary>
        internal static string Notes(UpdateInfo info)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string raw in (info.Notes ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.IndexOf("Clipa-Setup.exe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("SmartScreen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("SHA256SUMS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("rode este instalador", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                line = System.Text.RegularExpressions.Regex.Replace(line, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
                line = line.Replace("**", "").Replace("`", "");
                line = System.Text.RegularExpressions.Regex.Replace(line, @"(?<![\w])\*([^*]+)\*(?![\w])", "$1");
                if (line.StartsWith("- ") || line.StartsWith("* ")) line = "• " + line.Substring(2);
                if (line.StartsWith("#")) line = line.TrimStart('#', ' ');
                if (line.Length == 0 && (sb.Length == 0 || sb.ToString().EndsWith("\r\n\r\n"))) continue;
                sb.Append(line).Append("\r\n");
            }
            return sb.ToString().Trim();
        }

        private void StartInstall()
        {
            _install.Enabled = false;
            _progress.Visible = true;
            _progress.Value = 0;
            _title.Text = "Baixando a versão " + _info.Latest + "...";
            UpdateInfo info = _info;
            Task.Run(() => UpdateService.Download(info, pct => BeginInvoke(new Action(() =>
            {
                if (pct >= 0) { _progress.Style = ProgressBarStyle.Continuous; _progress.Value = Math.Min(100, pct); }
                else _progress.Style = ProgressBarStyle.Marquee;
            })))).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted)
                {
                    Exception ex = t.Exception.GetBaseException();
                    Log.Error(ex, "[atualização] falha ao baixar");
                    _progress.Visible = false;
                    _title.Text = "Não foi possível baixar a atualização.";
                    _notes.Text = ex.Message;
                    _install.Enabled = true;
                    return;
                }
                _title.Text = "Instalando... o Clipa vai fechar e abrir de novo.";
                try
                {
                    UpdateService.RunInstaller(t.Result);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "[atualização] falha ao executar o instalador");
                    _title.Text = "Não foi possível executar o instalador.";
                    _notes.Text = ex.Message + "\r\n\r\nArquivo baixado: " + t.Result;
                    _install.Enabled = true;
                }
            })));
        }
    }
}
