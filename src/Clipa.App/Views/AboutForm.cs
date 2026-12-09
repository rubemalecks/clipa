using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Clipa.App.Services;
using Clipa.Core.Logging;

namespace Clipa.App.Views
{
    /// <summary>Janela "Sobre": versão, empresa e link do repositório no GitHub.</summary>
    internal sealed class AboutForm : Form
    {
        public AboutForm(Icon icon)
        {
            Text = "Sobre o Clipa";
            Icon = icon;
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

            var layout = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
            var logo = new PictureBox
            {
                Image = AppIcon.Render(64),
                SizeMode = PictureBoxSizeMode.AutoSize,
                Margin = new Padding(0, 0, 16, 0)
            };
            var text = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            text.Controls.Add(new Label { Text = "Clipa " + AppInfo.Version, AutoSize = true, Font = new Font(Font.FontFamily, 13f, FontStyle.Bold) });
            text.Controls.Add(new Label { Text = AppInfo.Company, AutoSize = true });
            text.Controls.Add(new Label
            {
                Text = "Captura e gravação de tela leve e offline para múltiplos monitores.\nSem conta, sem telemetria. Só usa a internet quando você procura atualizações. Código aberto.",
                AutoSize = true,
                Margin = new Padding(3, 10, 3, 10)
            });
            var link = new LinkLabel { Text = AppInfo.RepositoryUrl, AutoSize = true };
            link.LinkClicked += delegate { OpenUrl(AppInfo.RepositoryUrl); };
            text.Controls.Add(link);
            var releases = new LinkLabel { Text = "Procurar atualizações", AutoSize = true };
            releases.LinkClicked += delegate { UpdateForm.ShowSingle(Icon); };
            text.Controls.Add(releases);

            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3, 14, 3, 3) };
            layout.Controls.Add(logo, 0, 0);
            layout.Controls.Add(text, 1, 0);
            layout.Controls.Add(ok, 1, 1);
            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = ok;
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Falha ao abrir o navegador");
            }
        }
    }
}
