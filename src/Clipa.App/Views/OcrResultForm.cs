using System;
using System.Drawing;
using System.Windows.Forms;
using Clipa.Core.Logging;

namespace Clipa.App.Views
{
    /// <summary>
    /// Texto extraído da imagem (OCR): já copiado para a área de transferência; aqui o usuário
    /// pode corrigir, selecionar só um trecho e copiar de novo.
    /// </summary>
    internal sealed class OcrResultForm : Form
    {
        private readonly TextBox _text;
        private readonly Label _status;

        public OcrResultForm(Icon icon)
        {
            Text = "Clipa - Texto da imagem";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(640, 440);
            MinimumSize = new Size(380, 240);
            ShowInTaskbar = true;
            TopMost = true;
            KeyPreview = true;

            _text = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11f),
                AcceptsTab = true,
                HideSelection = false
            };
            _status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText };

            var copyAll = new Button { Text = "Copiar tudo", AutoSize = true };
            copyAll.Click += delegate { Copy(_text.Text); };
            var copySel = new Button { Text = "Copiar seleção", AutoSize = true };
            copySel.Click += delegate { Copy(_text.SelectionLength > 0 ? _text.SelectedText : _text.Text); };
            var close = new Button { Text = "Fechar", AutoSize = true, DialogResult = DialogResult.Cancel };
            close.Click += delegate { Close(); };

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            buttons.Controls.Add(close);
            buttons.Controls.Add(copyAll);
            buttons.Controls.Add(copySel);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, AutoSize = true, Padding = new Padding(6) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(_status, 0, 0);
            bottom.Controls.Add(buttons, 1, 0);

            Controls.Add(_text);
            Controls.Add(bottom);
            CancelButton = close;
        }

        public void ShowBusy()
        {
            _text.Text = "";
            _text.ReadOnly = true;
            _status.Text = "Lendo o texto da imagem...";
            UseWaitCursor = true;
        }

        public void ShowResult(string text, string info, bool copy = true)
        {
            UseWaitCursor = false;
            _text.ReadOnly = false;
            if (string.IsNullOrEmpty(text))
            {
                _text.Text = "";
                _status.Text = "Nenhum texto encontrado nesta área.";
                return;
            }
            _text.Text = text;
            _text.SelectionStart = 0;
            _text.SelectionLength = 0;
            bool copied = copy && Copy(text);
            _status.Text = (copied ? "Texto copiado. " : "") + info;
            _text.Focus();
        }

        public void ShowError(string message)
        {
            UseWaitCursor = false;
            _text.ReadOnly = true;
            _text.Text = message;
            _status.Text = "Não foi possível ler o texto.";
        }

        private bool Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Clipboard.SetText(text, TextDataFormat.UnicodeText);
                    _status.Text = "Texto copiado.";
                    return true;
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    System.Threading.Thread.Sleep(50);
                }
            }
            Log.Warn("[ocr] área de transferência ocupada");
            _status.Text = "A área de transferência está ocupada; tente Copiar de novo.";
            return false;
        }
    }
}
