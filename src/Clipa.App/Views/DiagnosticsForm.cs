using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Clipa.App.Services;
using Clipa.Core.Logging;

namespace Clipa.App.Views
{
    /// <summary>Janela de diagnóstico: relatório em texto, copiar e abrir pasta de logs.</summary>
    internal sealed class DiagnosticsForm : Form
    {
        private readonly Func<string> _reportProvider;
        private readonly TextBox _text;

        public DiagnosticsForm(Func<string> reportProvider, Icon icon)
        {
            _reportProvider = reportProvider;

            Text = "Clipa - Diagnóstico";
            if (icon != null) Icon = icon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(860, 600);
            MinimumSize = new Size(500, 300);
            StartPosition = FormStartPosition.CenterScreen;
            Font = SystemFonts.MessageBoxFont;
            ShowInTaskbar = true;

            _text = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9.75F),
                BackColor = SystemColors.Window
            };

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Padding = new Padding(6)
            };

            var close = MakeButton("Fechar", delegate { Close(); });
            var copy = MakeButton("Copiar", delegate { CopyReport(); });
            var refresh = MakeButton("Atualizar", delegate { RefreshReport(); });
            var logs = MakeButton("Abrir pasta de logs", delegate { OpenFolder(AppPaths.LogsDirectory); });
            buttons.Controls.AddRange(new Control[] { close, copy, refresh, logs });

            Controls.Add(_text);
            Controls.Add(buttons);
            CancelButton = close;

            Load += delegate { RefreshReport(); };
        }

        public static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Falha ao abrir pasta {0}", path);
                MessageBox.Show("Não foi possível abrir a pasta:\n" + path + "\n\n" + ex.Message, "Clipa",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static Button MakeButton(string text, EventHandler onClick)
        {
            var b = new Button { Text = text, AutoSize = true, Margin = new Padding(4), Padding = new Padding(8, 2, 8, 2) };
            b.Click += onClick;
            return b;
        }

        private void RefreshReport()
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                _text.Text = _reportProvider();
                _text.SelectionStart = 0;
                _text.SelectionLength = 0;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Falha ao gerar diagnóstico");
                _text.Text = "Erro ao gerar diagnóstico: " + ex;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void CopyReport()
        {
            try
            {
                Clipboard.SetText(_text.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Não foi possível copiar (área de transferência ocupada?). Tente novamente.\n\n" + ex.Message,
                    "Clipa", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
