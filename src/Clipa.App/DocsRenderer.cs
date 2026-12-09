using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using Clipa.App.Overlay;
using Clipa.App.Recording;
using Clipa.App.Services;
using Clipa.App.Views;
using Clipa.Core.Geometry;
using Clipa.Windows.Capture;

namespace Clipa.App
{
    /// <summary>
    /// Gera as imagens do README (Clipa.exe --render-docs PASTA) a partir de um desktop SINTÉTICO
    /// desenhado aqui, com o mesmo código de desenho das sobreposições e da barra de gravação.
    /// Nenhum conteúdo real da tela do usuário é usado.
    /// </summary>
    internal static class DocsRenderer
    {
        private const int MonW = 1600, MonH = 900;

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            var left = new DisplayMonitor(1, @"\\.\DISPLAY1", PixelRect.FromXYWH(-MonW, 0, MonW, MonH), PixelRect.FromXYWH(-MonW, 0, MonW, MonH - 48), false, 96);
            var right = new DisplayMonitor(2, @"\\.\DISPLAY2", PixelRect.FromXYWH(0, 0, MonW, MonH), PixelRect.FromXYWH(0, 0, MonW, MonH - 48), true, 96);
            var topology = new DesktopTopology(new[] { left, right });

            // 1) Captura atravessando os dois monitores, com anotações e numeração.
            using (Bitmap desktop = SyntheticDesktop())
            {
                var frame = new CapturedFrame((Bitmap)desktop.Clone(), topology, CaptureMode.VirtualDesktop, true, new List<MonitorContentStats>());
                var session = new OverlaySession(frame);
                // Coordenadas globais: x global = x do bitmap - MonW.
                PixelRect sel = PixelRect.FromLTRB(-1236, 96, 870, 700);
                Color red = OverlaySession.Palette[0], blue = OverlaySession.Palette[4];

                var annotations = new List<Annotation>();
                var marker = new FreehandAnnotation(OverlaySession.Palette[2], 8, new Point(-1192, 380), true);
                marker.Update(new Point(-420, 380));
                annotations.Add(marker);
                var box = new ShapeAnnotation(ShapeKind.Rectangle, red, 4, new Point(-814, 470));
                box.Update(new Point(-686, 504));
                annotations.Add(box);
                var arrow = new ShapeAnnotation(ShapeKind.Arrow, red, 5, new Point(-676, 487));
                arrow.Update(new Point(238, 200));
                annotations.Add(arrow);
                var text = new TextAnnotation(red, 4, new Point(-560, 520));
                foreach (char ch in "Meta do mês batida!") text.Append(ch);
                annotations.Add(text);
                var redact = new ShapeAnnotation(ShapeKind.Redact, Color.Black, 3, new Point(624, 642));
                redact.Update(new Point(834, 670));
                annotations.Add(redact);
                annotations.Add(new NumberAnnotation(blue, 4, new Point(-1214, 380), 1));
                annotations.Add(new NumberAnnotation(blue, 4, new Point(-840, 487), 2));
                annotations.Add(new NumberAnnotation(blue, 4, new Point(596, 656), 3));

                using (Bitmap view = session.DemoRender(sel, annotations, OverlayTool.Number))
                {
                    DrawBezel(view);
                    using (Bitmap crop = view.Clone(new Rectangle(330, 20, 2600, 840), view.PixelFormat))
                        SaveScaled(crop, Path.Combine(dir, "captura-dois-monitores.png"), 1600);
                }
                using (Bitmap result = session.DemoResult())
                    SaveScaled(result, Path.Combine(dir, "resultado-anotado.png"), 1100);
                frame.Dispose();

                // 2) Texto da imagem (OCR) de um trecho da planilha fictícia.
                using (var table = desktop.Clone(new Rectangle(395, 170, 820, 330), PixelFormat.Format32bppArgb))
                using (var icon = new AppIcon(32))
                using (var form = new OcrResultForm(icon.Icon))
                {
                    Clipa.Windows.Ocr.OcrText t = Clipa.Windows.Ocr.OcrService.Recognize(table);
                    form.Size = new Size(720, 400);
                    form.ShowResult(t.Text, string.Format("Texto copiado. {0} linha(s), idioma {1}.", t.Lines, t.Language), false);
                    SaveForm(form, Path.Combine(dir, "texto-extraido.png"));
                }

                // 3) Gravação: tela ao vivo, moldura vermelha e barra de controle.
                RenderRecording(desktop, Path.Combine(dir, "gravacao.png"));
            }

            // 3) Janelas de Configurações e Sobre.
            using (var icon = new AppIcon(32))
            {
                using (var settings = new SettingsForm(new AppSettings(), icon.Icon))
                {
                    settings.PrepareForDocs();
                    SaveForm(settings, Path.Combine(dir, "configuracoes.png"));
                }
                using (var about = new AboutForm(icon.Icon))
                    SaveForm(about, Path.Combine(dir, "sobre.png"));
            }
            return 0;
        }

        private static void RenderRecording(Bitmap desktop, string path)
        {
            // Monitor da direita (coordenadas virtuais começam em -MonW).
            using (var bmp = desktop.Clone(new Rectangle(MonW, 0, MonW, MonH), PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.None;
                var region = new Rectangle(40, 90, 1000, 560);
                using (var pen = new Pen(Color.FromArgb(230, 40, 40), 3))
                    g.DrawRectangle(pen, region.Left - 3, region.Top - 3, region.Width + 5, region.Height + 5);
                using (var bar = new RecordingBar(1.25f, () => TimeSpan.FromSeconds(47), "som + microfone"))
                {
                    bar.CreateControl();
                    using (var b = new Bitmap(bar.Width, bar.Height))
                    {
                        bar.DrawToBitmap(b, new Rectangle(0, 0, bar.Width, bar.Height));
                        g.DrawImage(b, region.Left + (region.Width - b.Width) / 2, region.Bottom + 12);
                    }
                }
                SaveScaled(bmp, path, 1200);
            }
        }

        private static void SaveForm(Form form, string path)
        {
            form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-20000, -20000);
            form.Show();
            Application.DoEvents();
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(path, ImageFormat.Png);
            }
            form.Close();
        }

        private static void SaveScaled(Bitmap src, string path, int width)
        {
            int height = (int)Math.Round(src.Height * (double)width / src.Width);
            using (var dst = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, width, height);
                dst.Save(path, ImageFormat.Png);
            }
        }

        /// <summary>Faixa entre os monitores, para deixar claro que são duas telas.</summary>
        private static void DrawBezel(Bitmap view)
        {
            using (Graphics g = Graphics.FromImage(view))
            using (var b = new SolidBrush(Color.FromArgb(18, 18, 20)))
                g.FillRectangle(b, MonW - 6, 0, 12, MonH);
        }

        // ------------------------------------------------------------------ desktop sintético

        private static Bitmap SyntheticDesktop()
        {
            var bmp = new Bitmap(MonW * 2, MonH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                for (int m = 0; m < 2; m++)
                {
                    var r = new Rectangle(m * MonW, 0, MonW, MonH);
                    using (var wall = new LinearGradientBrush(r, Color.FromArgb(24, 48, 92), Color.FromArgb(10, 18, 36), 60f))
                        g.FillRectangle(wall, r);
                    DrawTaskbar(g, r);
                }
                DrawSpreadsheet(g, new Rectangle(380, 80, 1160, 720));
                DrawDashboard(g, new Rectangle(MonW + 30, 80, 1120, 720));
            }
            return bmp;
        }

        private static void DrawTaskbar(Graphics g, Rectangle mon)
        {
            var bar = new Rectangle(mon.Left, mon.Bottom - 48, mon.Width, 48);
            using (var b = new SolidBrush(Color.FromArgb(32, 32, 36))) g.FillRectangle(b, bar);
            Color[] icons = { Color.FromArgb(0, 120, 212), Color.FromArgb(255, 185, 0), Color.FromArgb(16, 124, 16), Color.FromArgb(200, 60, 60), Color.FromArgb(130, 90, 200) };
            int x = bar.Left + bar.Width / 2 - icons.Length * 22;
            foreach (Color c in icons)
            {
                using (var b = new SolidBrush(c)) g.FillRectangle(b, x, bar.Top + 12, 24, 24);
                x += 44;
            }
            using (var f = new Font("Segoe UI", 12f, GraphicsUnit.Pixel))
                g.DrawString("14:32\n08/12/2026", f, Brushes.WhiteSmoke, bar.Right - 90, bar.Top + 6);
        }

        private static void DrawWindow(Graphics g, Rectangle r, string title, out Rectangle client)
        {
            using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(shadow, r.Left + 6, r.Top + 8, r.Width, r.Height);
            g.FillRectangle(Brushes.White, r);
            using (var tb = new SolidBrush(Color.FromArgb(243, 243, 243))) g.FillRectangle(tb, r.Left, r.Top, r.Width, 36);
            using (var f = new Font("Segoe UI", 13f, GraphicsUnit.Pixel))
                g.DrawString(title, f, Brushes.Black, r.Left + 14, r.Top + 9);
            using (var p = new Pen(Color.FromArgb(90, 90, 90), 1.4f))
            {
                int x = r.Right - 110;
                g.DrawLine(p, x, r.Top + 18, x + 12, r.Top + 18);
                g.DrawRectangle(p, x + 40, r.Top + 12, 11, 11);
                g.DrawLine(p, x + 80, r.Top + 12, x + 92, r.Top + 24);
                g.DrawLine(p, x + 80, r.Top + 24, x + 92, r.Top + 12);
            }
            client = new Rectangle(r.Left, r.Top + 36, r.Width, r.Height - 36);
        }

        private static void DrawSpreadsheet(Graphics g, Rectangle r)
        {
            Rectangle c;
            DrawWindow(g, r, "Vendas 2026 - Planilha", out c);
            using (var tool = new SolidBrush(Color.FromArgb(16, 124, 65))) g.FillRectangle(tool, c.Left, c.Top, c.Width, 34);
            using (var f = new Font("Segoe UI", 13f, GraphicsUnit.Pixel))
                g.DrawString("Arquivo   Início   Inserir   Fórmulas   Dados", f, Brushes.White, c.Left + 12, c.Top + 8);
            string[] head = { "Mês", "Região", "Pedidos", "Faturamento", "Meta", "%" };
            int[] colW = { 110, 160, 120, 170, 150, 90 };
            string[][] rows =
            {
                new[] { "Janeiro", "Sul", "1.204", "R$ 182.400", "R$ 170.000", "107%" },
                new[] { "Fevereiro", "Sudeste", "1.388", "R$ 205.900", "R$ 200.000", "103%" },
                new[] { "Março", "Nordeste", "1.051", "R$ 151.300", "R$ 160.000", "95%" },
                new[] { "Abril", "Centro-Oeste", "977", "R$ 139.800", "R$ 140.000", "100%" },
                new[] { "Maio", "Sul", "1.462", "R$ 221.700", "R$ 190.000", "117%" },
                new[] { "Junho", "Sudeste", "1.530", "R$ 236.100", "R$ 210.000", "112%" },
                new[] { "Julho", "Norte", "842", "R$ 118.600", "R$ 130.000", "91%" },
                new[] { "Agosto", "Sul", "1.311", "R$ 197.200", "R$ 185.000", "107%" },
            };
            int x0 = c.Left + 20, y = c.Top + 56, rowH = 32;
            using (var hf = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var f = new Font("Segoe UI", 14f, GraphicsUnit.Pixel))
            using (var grid = new Pen(Color.FromArgb(218, 220, 224)))
            using (var headBg = new SolidBrush(Color.FromArgb(232, 240, 234)))
            {
                int x = x0;
                g.FillRectangle(headBg, x0, y, 800, rowH);
                for (int i = 0; i < head.Length; i++)
                {
                    g.DrawString(head[i], hf, Brushes.Black, x + 8, y + 7);
                    x += colW[i];
                }
                for (int r2 = 0; r2 <= rows.Length; r2++) g.DrawLine(grid, x0, y + rowH * (r2 + 1), x0 + 800, y + rowH * (r2 + 1));
                for (int ri = 0; ri < rows.Length; ri++)
                {
                    x = x0;
                    int yy = y + rowH * (ri + 1);
                    for (int i = 0; i < rows[ri].Length; i++)
                    {
                        Brush br = i == 5 && rows[ri][5].StartsWith("9") ? Brushes.Firebrick : Brushes.Black;
                        g.DrawString(rows[ri][i], f, br, x + 8, yy + 7);
                        x += colW[i];
                    }
                }
                int ty = y + rowH * (rows.Length + 1) + 12;
                g.DrawString("Total", hf, Brushes.Black, x0 + 8, ty + 7);
                g.DrawString("R$ 1.453.000", hf, Brushes.DarkGreen, x0 + 390 + 8, ty + 7);
            }
            // gráfico de barras
            var chart = new Rectangle(c.Left + 850, c.Top + 60, 280, 300);
            using (var f = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
                g.DrawString("Faturamento por mês", f, Brushes.Black, chart.Left, chart.Top);
            int[] vals = { 182, 206, 151, 140, 222, 236, 119, 197 };
            using (var b = new SolidBrush(Color.FromArgb(16, 124, 65)))
                for (int i = 0; i < vals.Length; i++)
                {
                    int h = vals[i];
                    g.FillRectangle(b, chart.Left + i * 34, chart.Bottom - h, 24, h);
                }
        }

        private static void DrawDashboard(Graphics g, Rectangle r)
        {
            Rectangle c;
            DrawWindow(g, r, "Painel comercial", out c);
            using (var side = new SolidBrush(Color.FromArgb(30, 41, 59))) g.FillRectangle(side, c.Left, c.Top, 190, c.Height);
            using (var f = new Font("Segoe UI", 14f, GraphicsUnit.Pixel))
            {
                string[] menu = { "Resumo", "Clientes", "Pedidos", "Relatórios", "Ajustes" };
                for (int i = 0; i < menu.Length; i++)
                    g.DrawString(menu[i], f, i == 0 ? Brushes.White : Brushes.LightSlateGray, c.Left + 24, c.Top + 24 + i * 40);
            }
            string[] titles = { "Faturamento", "Pedidos", "Ticket médio" };
            string[] values = { "R$ 1,45 mi", "9.765", "R$ 148,80" };
            Color[] colors = { Color.FromArgb(37, 99, 235), Color.FromArgb(22, 163, 74), Color.FromArgb(234, 88, 12) };
            for (int i = 0; i < 3; i++)
            {
                var card = new Rectangle(c.Left + 220 + i * 290, c.Top + 24, 270, 110);
                using (var bg = new SolidBrush(Color.FromArgb(248, 250, 252))) g.FillRectangle(bg, card);
                using (var accent = new SolidBrush(colors[i])) g.FillRectangle(accent, card.Left, card.Top, 6, card.Height);
                using (var tf = new Font("Segoe UI", 14f, GraphicsUnit.Pixel))
                using (var vf = new Font("Segoe UI", 30f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.DrawString(titles[i], tf, Brushes.DimGray, card.Left + 20, card.Top + 16);
                    g.DrawString(values[i], vf, Brushes.Black, card.Left + 18, card.Top + 44);
                }
            }
            // gráfico de linha
            var chart = new Rectangle(c.Left + 220, c.Top + 170, 850, 300);
            using (var grid = new Pen(Color.FromArgb(226, 232, 240)))
                for (int i = 0; i <= 4; i++) g.DrawLine(grid, chart.Left, chart.Top + i * 75, chart.Right, chart.Top + i * 75);
            int[] ys = { 210, 180, 230, 200, 150, 120, 170, 110, 90, 60 };
            var pts = new Point[ys.Length];
            for (int i = 0; i < ys.Length; i++) pts[i] = new Point(chart.Left + i * 94, chart.Top + ys[i]);
            using (var line = new Pen(Color.FromArgb(37, 99, 235), 4)) g.DrawLines(line, pts);
            foreach (Point p in pts) g.FillEllipse(Brushes.White, p.X - 5, p.Y - 5, 10, 10);
            // contato do cliente (será ocultado na demonstração)
            using (var f = new Font("Segoe UI", 15f, GraphicsUnit.Pixel))
            using (var bf = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString("Maior cliente do mês:", bf, Brushes.Black, c.Left + 220, c.Top + 500);
                g.DrawString("Comercial Exemplo Ltda.  -  contato:", f, Brushes.Black, c.Left + 220, c.Top + 530);
                g.DrawString("financeiro@exemplo.com.br", f, Brushes.Black, c.Left + 600, c.Top + 530);
            }
        }
    }
}
