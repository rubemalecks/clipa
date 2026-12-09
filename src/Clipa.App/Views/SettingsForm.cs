using System;
using System.Drawing;
using System.Windows.Forms;
using Clipa.App.Services;

namespace Clipa.App.Views
{
    /// <summary>Configurações (por enquanto, apenas da gravação de tela).</summary>
    internal sealed class SettingsForm : Form
    {
        private readonly AppSettings _settings;
        private readonly CheckBox _systemAudio;
        private readonly CheckBox _microphone;
        private readonly CheckBox _cursor;
        private readonly ComboBox _fps;
        private readonly ComboBox _quality;
        private readonly CheckBox _autostart;
        private readonly Label _note;

        public SettingsForm(AppSettings settings, Icon icon)
        {
            _settings = settings;
            Text = "Clipa - Configurações";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };

            var general = new GroupBox { Text = "Geral", AutoSize = true, Padding = new Padding(10), Dock = DockStyle.Fill };
            var generalFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            _autostart = new CheckBox { Text = "Iniciar com o Windows (só o ícone na bandeja, sem abrir janelas)", AutoSize = true, Checked = Autostart.IsEnabled };
            generalFlow.Controls.Add(_autostart);
            general.Controls.Add(generalFlow);

            var group = new GroupBox { Text = "Gravação de tela (Shift+Print Screen)", AutoSize = true, Padding = new Padding(10), Dock = DockStyle.Fill };
            var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            _systemAudio = new CheckBox { Text = "Gravar o áudio do computador (saída: caixas de som / fones)", AutoSize = true, Checked = settings.RecordSystemAudio };
            _microphone = new CheckBox { Text = "Gravar o microfone (entrada)", AutoSize = true, Checked = settings.RecordMicrophone };
            _cursor = new CheckBox { Text = "Mostrar o cursor do mouse no vídeo", AutoSize = true, Checked = settings.RecordCursor };
            var fpsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            fpsRow.Controls.Add(new Label { Text = "Quadros por segundo:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 0) });
            _fps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
            _fps.Items.Add("30 (recomendado)");
            _fps.Items.Add("60 (mais fluido)");
            _fps.SelectedIndex = settings.RecordFps == 60 ? 1 : 0;
            fpsRow.Controls.Add(_fps);
            var qualityRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            qualityRow.Controls.Add(new Label { Text = "Qualidade do vídeo:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 0) });
            _quality = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
            _quality.Items.Add("Alta (recomendado)");
            _quality.Items.Add("Arquivo menor");
            _quality.SelectedIndex = settings.RecordCompact ? 1 : 0;
            qualityRow.Controls.Add(_quality);
            _note = new Label
            {
                Text = "Vídeos em MP4 (H.264 + AAC), salvos em:\n" + AppPaths.VideosDirectory,
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(0, 10, 0, 0)
            };
            var openFolder = new LinkLabel { Text = "Abrir pasta de vídeos", AutoSize = true };
            openFolder.LinkClicked += delegate { DiagnosticsForm.OpenFolder(AppPaths.VideosDirectory); };
            flow.Controls.AddRange(new Control[] { _systemAudio, _microphone, _cursor, fpsRow, qualityRow, _note, openFolder });
            group.Controls.Add(flow);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
            var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
            var ok = new Button { Text = "Salvar", AutoSize = true };
            ok.Click += OnSave;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            root.Controls.Add(general);
            root.Controls.Add(group);
            root.Controls.Add(buttons);
            Controls.Add(root);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        /// <summary>Somente para as imagens da documentação: estado típico, sem caminhos do usuário.</summary>
        internal void PrepareForDocs()
        {
            _autostart.Checked = true;
            _note.Text = "Vídeos em MP4 (H.264 + AAC), salvos em:\nVídeos\\Clipa";
        }

        private void OnSave(object sender, EventArgs e)
        {
            _settings.RecordSystemAudio = _systemAudio.Checked;
            _settings.RecordMicrophone = _microphone.Checked;
            _settings.RecordCursor = _cursor.Checked;
            _settings.RecordFps = _fps.SelectedIndex == 1 ? 60 : 30;
            _settings.RecordCompact = _quality.SelectedIndex == 1;
            try
            {
                if (_autostart.Checked != Autostart.IsEnabled) Autostart.Set(_autostart.Checked);
                _settings.Save();
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível salvar as configurações:\n" + ex.Message, "Clipa",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
