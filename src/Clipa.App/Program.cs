using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Clipa.App.Services;
using Clipa.App.Views;
using Clipa.Core.Export;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Windows.Capture;
using Clipa.Windows.Display;
using Clipa.Windows.Recording;

namespace Clipa.App
{
    internal static class Program
    {
        private const string MutexName = @"Local\RBTech.Clipa.SingleInstance";

        /// <summary>
        /// Uso:
        ///   Clipa.exe [--startup]             residente na bandeja (uma instância por sessão);
        ///                                     --startup = início com o Windows, sempre silencioso
        ///   Clipa.exe --diagnostics           abre somente a janela de diagnóstico
        ///   Clipa.exe --diagnostics-out ARQ   grava o relatório em ARQ e sai
        ///       [--capture-test]               inclui captura em memória (2 modos) com estatísticas
        ///       [--capture-out PASTA]          além disso, salva os PNGs do teste em PASTA
        ///   Clipa.exe --record-test PASTA [--seconds N] [--mic] [--no-audio] [--monitor N]
        ///                                     grava N s (padrão 3) do centro do monitor principal,
        ///                                     confere o MP4 e escreve record-test.txt em PASTA
        /// </summary>
        [STAThread]
        private static int Main(string[] args)
        {
            var logger = new FileLogger(AppPaths.LogsDirectory);
            Log.SetSink(logger);
            Log.Info("Clipa {0} iniciando (args: {1})", AppInfo.Version, string.Join(" ", args));

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                Log.Error(e.Exception, "Exceção não tratada na thread da UI");
                MessageBox.Show("Ocorreu um erro inesperado:\n" + e.Exception.Message + "\n\nDetalhes no log: " + logger.FilePath,
                    "Clipa", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                Log.Error(e.ExceptionObject as Exception, "Exceção não tratada (terminando={0})", e.IsTerminating);

            string diagnosticsOut = GetOption(args, "--diagnostics-out");
            if (diagnosticsOut != null)
                return RunHeadlessDiagnostics(diagnosticsOut, HasFlag(args, "--capture-test"), GetOption(args, "--capture-out"));

            string iconOut = GetOption(args, "--export-icon");
            if (iconOut != null)
            {
                Directory.CreateDirectory(iconOut);
                File.WriteAllBytes(Path.Combine(iconOut, "clipa.ico"), AppIcon.BuildIco());
                foreach (int size in new[] { 16, 32, 256 })
                    using (Bitmap png = AppIcon.Render(size))
                        png.Save(Path.Combine(iconOut, "clipa-" + size + ".png"), ImageFormat.Png);
                return 0;
            }

            string recordTest = GetOption(args, "--record-test");
            if (recordTest != null && GetOption(args, "--enc-quality") != null) Mp4Writer.Quality = int.Parse(GetOption(args, "--enc-quality"), CultureInfo.InvariantCulture);
            if (recordTest != null && GetOption(args, "--enc-bpp") != null) Mp4Writer.BitsPerPixel = double.Parse(GetOption(args, "--enc-bpp"), CultureInfo.InvariantCulture);
            if (recordTest != null && HasFlag(args, "--enc-vbr")) Mp4Writer.UseQualityMode = false;
            if (recordTest != null && HasFlag(args, "--enc-709")) Mp4Writer.TagBt709 = true;
            if (recordTest != null)
                return RunRecordTest(recordTest, GetOption(args, "--seconds"), HasFlag(args, "--mic"), HasFlag(args, "--no-audio"), GetOption(args, "--monitor"));

            string encTest = GetOption(args, "--encode-test");
            if (encTest != null)
            {
                if (GetOption(args, "--enc-quality") != null) Mp4Writer.Quality = int.Parse(GetOption(args, "--enc-quality"), CultureInfo.InvariantCulture);
                if (GetOption(args, "--enc-bpp") != null) Mp4Writer.BitsPerPixel = double.Parse(GetOption(args, "--enc-bpp"), CultureInfo.InvariantCulture);
                if (HasFlag(args, "--enc-vbr")) Mp4Writer.UseQualityMode = false;
                if (HasFlag(args, "--enc-709")) Mp4Writer.TagBt709 = true;
                if (GetOption(args, "--enc-max") != null) Mp4Writer.MaxBitrate = int.Parse(GetOption(args, "--enc-max"), CultureInfo.InvariantCulture);
                return RunEncodeTest(encTest, GetOption(args, "--fps") == "60" ? 60 : 30);
            }

            string updTest = GetOption(args, "--update-test");
            if (updTest != null)
            {
                // Verifica e (com --download) baixa e confere o instalador, sem instalar.
                var log = new StringBuilder();
                try
                {
                    Clipa.App.Services.UpdateInfo u = Clipa.App.Services.UpdateService.Check();
                    log.AppendFormat("atual={0} publicada={1} nova={2} setup={3}\r\n", AppInfo.Version, u.Tag, u.IsNewer, u.SetupUrl);
                    log.AppendLine("--- notas ---\r\n" + Views.UpdateForm.Notes(u) + "\r\n---");
                    if (HasFlag(args, "--download"))
                    {
                        if (GetOption(args, "--force-sums") != null) u.SumsUrl = GetOption(args, "--force-sums");
                        log.AppendLine("baixado=" + Clipa.App.Services.UpdateService.Download(u, null));
                    }
                }
                catch (Exception ex)
                {
                    log.AppendLine("FALHA: " + ex.Message);
                }
                File.WriteAllText(updTest, log.ToString(), Encoding.UTF8);
                return 0;
            }

            string ocrFix = GetOption(args, "--ocr-fix");
            if (ocrFix != null)
            {
                File.WriteAllText(GetOption(args, "--ocr-out"), Clipa.Windows.Ocr.OcrService.FixText(File.ReadAllText(ocrFix, Encoding.UTF8)), Encoding.UTF8);
                return 0;
            }

            string ocrTest = GetOption(args, "--ocr-test");
            if (ocrTest != null)
            {
                if (GetOption(args, "--ocr-scale") != null) Clipa.Windows.Ocr.OcrService.ForcedScale = double.Parse(GetOption(args, "--ocr-scale"), CultureInfo.InvariantCulture);
                if (HasFlag(args, "--ocr-noinvert")) Clipa.Windows.Ocr.OcrService.NoInvert = true;
                string outFile = GetOption(args, "--ocr-out") ?? Path.ChangeExtension(ocrTest, ".ocr.txt");
                try
                {
                    using (var img = new Bitmap(ocrTest))
                    {
                        Clipa.Windows.Ocr.OcrText t = Clipa.Windows.Ocr.OcrService.Recognize(img);
                        File.WriteAllText(outFile, string.Format("Idioma {0}, escala {1}, {2} linha(s), {3} ms\r\n---\r\n{4}",
                            t.Language, t.Scale, t.Lines, t.ElapsedMs, t.Text), Encoding.UTF8);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    File.WriteAllText(outFile, "FALHA: " + ex, Encoding.UTF8);
                    return 1;
                }
            }

            string docsOut = GetOption(args, "--render-docs");
            if (docsOut != null) return DocsRenderer.Run(docsOut);

            string uiTest = GetOption(args, "--selftest-recording-ui");
            if (uiTest != null) return RunRecordingUiSelfTest(uiTest);

            string qTest = GetOption(args, "--selftest-quality");
            if (qTest != null) return RunQualitySelfTest(qTest);

            string selfTest = GetOption(args, "--selftest-overlay");
            if (selfTest != null) return RunOverlaySelfTest(selfTest);

            if (HasFlag(args, "--diagnostics"))
            {
                var display = new DisplayService();
                using (var icon = new AppIcon(32))
                {
                    Application.Run(new DiagnosticsForm(() => DiagnosticsReport.Build(display, null, null), icon.Icon));
                }
                return 0;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    Log.Warn("Outra instância já está em execução nesta sessão; saindo.");
                    if (HasFlag(args, "--startup")) return 0; // início com o Windows: sempre silencioso
                    MessageBox.Show("O Clipa já está em execução.\nUse o ícone na bandeja do sistema (perto do relógio).",
                        "Clipa", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }

                Application.Run(new TrayApplicationContext());
                GC.KeepAlive(mutex);
            }
            Log.Info("Clipa finalizado.");
            return 0;
        }

        private static int RunHeadlessDiagnostics(string outputPath, bool captureTest, string captureOut)
        {
            int exitCode = 0;
            var display = new DisplayService();
            var sb = new StringBuilder();
            sb.Append(DiagnosticsReport.Build(display, null, null));

            if (captureTest)
            {
                var capture = new GdiCaptureService();
                foreach (CaptureMode mode in new[] { CaptureMode.VirtualDesktop, CaptureMode.PerMonitor })
                {
                    try
                    {
                        DesktopTopology topology = display.GetTopology();
                        var sw = Stopwatch.StartNew();
                        using (CapturedFrame frame = capture.Capture(topology, mode, true))
                        {
                            sw.Stop();
                            DiagnosticsReport.AppendCaptureStats(sb, "Teste de captura - " + mode, frame, sw.ElapsedMilliseconds);
                            if (!string.IsNullOrEmpty(captureOut))
                            {
                                Directory.CreateDirectory(captureOut);
                                string path = CaptureFileNames.NextAvailablePath(captureOut, DateTime.Now, "_" + mode, ".png", File.Exists);
                                frame.Image.Save(path, ImageFormat.Png);
                                sb.AppendLine("  Salvo em: " + path);
                                sb.AppendLine();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        exitCode = 2;
                        Log.Error(ex, "Teste de captura {0} falhou", mode);
                        sb.AppendLine("[Teste de captura - " + mode + "] ERRO: " + ex.Message);
                        sb.AppendLine();
                    }
                }
            }

            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(true));
                Log.Info("Relatório de diagnóstico gravado em {0}", outputPath);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Falha ao gravar relatório em {0}", outputPath);
                return 3;
            }
            return exitCode;
        }

        /// <summary>
        /// Abre os overlays reais por ~1,5 s, aplica uma seleção que cruza monitores com anotações,
        /// grava o recorte em PASTA e cancela a sessão. Resultado em PASTA\selftest.txt.
        /// </summary>
        /// <summary>Compara pixel a pixel: captura → recorte → arquivo PNG → área de transferência (DIB e PNG).</summary>
        private static int RunQualitySelfTest(string outFile)
        {
            var report = new StringBuilder();
            var display = new DisplayService();
            DesktopTopology topology = display.GetTopology();
            using (CapturedFrame frame = new GdiCaptureService().Capture(topology, CaptureMode.VirtualDesktop, true))
            {
                var session = new Overlay.OverlaySession(frame);
                DisplayMonitor m = topology.Monitors[topology.Monitors.Count - 1];
                PixelRect sel = PixelRect.FromLTRB(m.Bounds.Left + 101, m.Bounds.Top + 77, m.Bounds.Left + 801, m.Bounds.Top + 577);
                PixelRect src = topology.GlobalToBitmap(sel);
                using (Bitmap crop = session.SelfTestCrop(sel))
                {
                    report.AppendLine("recorte: " + Diff(frame.Image, src, crop));
                    string png = Path.Combine(Path.GetTempPath(), "clipa-quality.png");
                    Services.ImageExport.SaveToFile(crop, png);
                    using (var back = new Bitmap(png)) report.AppendLine("arquivo PNG: " + Diff(frame.Image, src, back));
                    File.Delete(png);
                    string err = Services.ImageExport.TrySetClipboard(crop);
                    if (err != null) report.AppendLine("clipboard: " + err);
                    IDataObject d = Clipboard.GetDataObject();
                    report.AppendLine("formatos no clipboard: " + string.Join(", ", d.GetFormats()));
                    using (Image dib = Clipboard.GetImage()) report.AppendLine("clipboard bitmap: " + Diff(frame.Image, src, (Bitmap)dib));
                    var ms = d.GetData("PNG") as Stream;
                    if (ms != null) using (var b = new Bitmap(ms)) report.AppendLine("clipboard PNG: " + Diff(frame.Image, src, b));
                }
            }
            File.WriteAllText(outFile, report.ToString(), Encoding.UTF8);
            return 0;
        }

        private static string Diff(Bitmap frame, PixelRect src, Bitmap img)
        {
            if (img == null) return "ausente";
            if (img.Width != src.Width || img.Height != src.Height) return string.Format("tamanho {0}x{1} ≠ {2}x{3}", img.Width, img.Height, src.Width, src.Height);
            int diff = 0, maxd = 0;
            for (int y = 0; y < img.Height; y++)
                for (int x = 0; x < img.Width; x++)
                {
                    Color a = frame.GetPixel(src.Left + x, src.Top + y), b = img.GetPixel(x, y);
                    int d = Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
                    if (d > 0) diff++;
                    if (d > maxd) maxd = d;
                }
            return string.Format("{0}x{1}, {2} pixel(s) diferentes, diferença máxima {3}, formato {4}, dpi {5}", img.Width, img.Height, diff, maxd, img.PixelFormat, img.HorizontalResolution);
        }

        private static int RunOverlaySelfTest(string folder)
        {
            Directory.CreateDirectory(folder);
            var report = new StringBuilder();
            int exitCode = 0;
            var display = new DisplayService();
            DesktopTopology topology = display.GetTopology();
            CapturedFrame frame = new GdiCaptureService().Capture(topology, CaptureMode.VirtualDesktop, true);
            var session = new Overlay.OverlaySession(frame);
            session.Ended += (s, e) =>
            {
                frame.Dispose();
                report.AppendLine("Sessão encerrada: " + e.Kind);
                Application.ExitThread();
            };

            var timer = new System.Windows.Forms.Timer { Interval = 1500 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                try
                {
                    // Seleção atravessando a junção entre o primeiro e o segundo monitor (se houver).
                    DisplayMonitor first = topology.Monitors[0];
                    int seam = topology.Monitors.Count > 1 ? first.Bounds.Right : first.Bounds.Left + first.Bounds.Width / 2;
                    PixelRect sel = PixelRect.FromLTRB(seam - 300, first.Bounds.Top + 200, seam + 400, first.Bounds.Top + 600);
                    using (Bitmap result = session.SelfTestRender(sel))
                    {
                        string path = Path.Combine(folder, "selftest_selecao.png");
                        Services.ImageExport.SaveToFile(result, path);
                        report.AppendLine(string.Format(CultureInfo.InvariantCulture, "Seleção global: {0}", sel));
                        report.AppendLine(string.Format(CultureInfo.InvariantCulture, "Imagem exportada: {0}x{1} ({2})", result.Width, result.Height, path));
                        if (result.Width != sel.Width || result.Height != sel.Height) { exitCode = 4; report.AppendLine("FALHA: dimensões divergentes"); }
                        int red = 0;
                        for (int y = 0; y < result.Height; y += 2)
                            for (int x = 0; x < result.Width; x += 2)
                            {
                                Color c = result.GetPixel(x, y);
                                if (c.R == 0xE5 && c.G == 0x39 && c.B == 0x35) red++;
                            }
                        report.AppendLine("Pixels vermelhos da anotação (amostra): " + red);
                        if (red == 0) { exitCode = 5; report.AppendLine("FALHA: anotações não renderizadas"); }
                    }
                }
                catch (Exception ex)
                {
                    exitCode = 6;
                    report.AppendLine("ERRO: " + ex);
                }
                session.Cancel();
            };

            session.Show();
            timer.Start();
            Application.Run();
            timer.Dispose();
            File.WriteAllText(Path.Combine(folder, "selftest.txt"), report.ToString(), new UTF8Encoding(true));
            return exitCode;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            return Array.Exists(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
        }

        private static int RunRecordTest(string dir, string secondsText, bool mic, bool noAudio, string monitorText)
        {
            Directory.CreateDirectory(dir);
            var report = new StringBuilder();
            int seconds;
            if (!int.TryParse(secondsText ?? "3", NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds)) seconds = 3;
            try
            {
                DesktopTopology topo = new DisplayService().GetTopology();
                PixelRect pb = topo.Primary.Bounds;
                int w = Math.Min(1280, pb.Width), h = Math.Min(720, pb.Height);
                var region = PixelRect.FromXYWH(pb.Left + (pb.Width - w) / 2, pb.Top + (pb.Height - h) / 2, w, h);
                int monitorIndex;
                if (monitorText != null && int.TryParse(monitorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out monitorIndex))
                {
                    foreach (DisplayMonitor m in topo.Monitors)
                        if (m.Index == monitorIndex) region = m.Bounds; // monitor inteiro
                }
                string path = CaptureFileNames.NextAvailablePath(dir, DateTime.Now, "_teste", ".mp4", File.Exists);
                var rec = new ScreenRecorder(region, path, new RecordingOptions { SystemAudio = !noAudio, Microphone = mic });
                var sw = Stopwatch.StartNew();
                foreach (string warn in rec.Start()) report.AppendLine("AVISO: " + warn);
                long startMs = sw.ElapsedMilliseconds;
                Thread.Sleep(seconds * 1000);
                Bitmap reference = null;
                using (CapturedFrame f = new GdiCaptureService().Capture(topo, CaptureMode.VirtualDesktop, true))
                {
                    PixelRect src = topo.GlobalToBitmap(PixelRect.FromXYWH(region.Left, region.Top, region.Width & ~1, region.Height & ~1));
                    reference = f.Image.Clone(new Rectangle(src.Left, src.Top, src.Width, src.Height), PixelFormat.Format32bppRgb);
                }
                sw.Restart();
                RecordingResult r = rec.Stop();
                long stopMs = sw.ElapsedMilliseconds;
                report.AppendLine("Região: " + region);
                report.AppendLine("Arquivo: " + r.FilePath);
                report.AppendLine("Codificador: " + r.Encoder);
                report.AppendLine(string.Format("Início {0} ms, finalização {1} ms", startMs, stopMs));
                report.AppendLine(string.Format("Duração {0:0.00} s, quadros {1} (pulados {2}), captura média {3:0.0} ms, {4:0.00} MB, áudio={5}",
                    r.Duration.TotalSeconds, r.Frames, r.DroppedFrames, r.AvgCaptureMs, r.FileBytes / 1048576.0, r.HasAudio));
                if (r.Error != null) report.AppendLine("ERRO: " + r.Error);
                if (r.Saved)
                {
                    report.AppendLine("Conferência: " + Mp4Probe.Read(r.FilePath));
                    int fw, fh;
                    byte[] bgra = Mp4Probe.DecodeFrame(r.FilePath, (int)r.Frames - 1, out fw, out fh);
                    if (bgra != null)
                    {
                        using (var bmp = new Bitmap(fw, fh, PixelFormat.Format32bppRgb))
                        {
                            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, fw, fh), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                            for (int y = 0; y < fh; y++)
                                System.Runtime.InteropServices.Marshal.Copy(bgra, y * fw * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), fw * 4);
                            bmp.UnlockBits(bd);
                            bmp.Save(Path.ChangeExtension(r.FilePath, ".frame.png"), ImageFormat.Png);
                        }
                        if (reference != null && reference.Width == fw && reference.Height == fh)
                        {
                            double se = 0;
                            BitmapData rd = reference.LockBits(new Rectangle(0, 0, fw, fh), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                            var refBytes = new byte[fw * 4];
                            for (int y = 0; y < fh; y++)
                            {
                                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(rd.Scan0, y * rd.Stride), refBytes, 0, fw * 4);
                                for (int x = 0; x < fw * 4; x++)
                                {
                                    if ((x & 3) == 3) continue;
                                    double d = refBytes[x] - bgra[y * fw * 4 + x];
                                    se += d * d;
                                }
                            }
                            reference.UnlockBits(rd);
                            double mse = se / ((double)fw * fh * 3);
                            report.AppendLine(string.Format("PSNR último quadro x tela: {0:0.00} dB", mse <= 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 / mse)));
                            reference.Save(Path.ChangeExtension(r.FilePath, ".ref.png"), ImageFormat.Png);
                        }
                        report.AppendLine("Quadro decodificado salvo em " + Path.ChangeExtension(r.FilePath, ".frame.png"));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "record-test.txt"), report.ToString(), Encoding.UTF8);
                return r.Saved ? 0 : 1;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Teste de gravação falhou");
                report.AppendLine("FALHA: " + ex);
                File.WriteAllText(Path.Combine(dir, "record-test.txt"), report.ToString(), Encoding.UTF8);
                return 1;
            }
        }

        /// <summary>
        /// Abre a seleção ao vivo com um arrasto simulado atravessando os monitores e fotografa a
        /// tela; depois mostra moldura + barra de gravação e fotografa de novo (elas devem estar
        /// AUSENTES da imagem, pois são excluídas da captura).
        /// </summary>
        private static int RunRecordingUiSelfTest(string dir)
        {
            Directory.CreateDirectory(dir);
            var display = new DisplayService();
            DesktopTopology topo = display.GetTopology();
            PixelRect vb = topo.VirtualBounds;
            var from = new PixelPoint(vb.Left + vb.Width / 3, vb.Top + vb.Height / 3);
            var to = new PixelPoint(vb.Left + vb.Width * 2 / 3, vb.Top + vb.Height * 2 / 3);
            var report = new StringBuilder();
            report.AppendLine(string.Format("Brilho médio sem seleção: {0:0.0}", SaveScreen(topo, Path.Combine(dir, "0-antes.png"))));
            var picker = new Clipa.App.Recording.RegionPicker(topo);
            picker.Completed += (s, r) => report.AppendLine("Seleção encerrada: " + (r.HasValue ? r.Value.ToString() : "cancelada"));
            picker.Show();
            picker.SimulateDrag(from, to);
            Pump(400);
            report.AppendLine(string.Format("Brilho médio com seleção ao vivo: {0:0.0}", SaveScreen(topo, Path.Combine(dir, "1-selecao-ao-vivo.png"))));
            report.AppendLine("Seleção simulada: " + picker.Selection);
            picker.Cancel();
            Pump(200);

            PixelRect region = PixelRect.FromPoints(from, to);
            var border = new Clipa.App.Recording.RecordingBorder(region, 1.5f);
            border.ShowBorder();
            var bar = new Clipa.App.Recording.RecordingBar(1.5f, () => TimeSpan.FromSeconds(83), "com som");
            bar.ShowNear(region, topo.MonitorAt(new PixelPoint(region.Left, region.Bottom - 1)).Bounds);
            Pump(400);
            report.AppendLine("Barra em: " + WindowPlacement.GetWindowBounds(bar.Handle) + "; moldura em: " + WindowPlacement.GetWindowBounds(border.Handle));
            report.AppendLine(string.Format("Brilho médio gravando (moldura/barra devem ser invisíveis): {0:0.0}", SaveScreen(topo, Path.Combine(dir, "2-gravando-captura.png"))));
            using (var bmp = new Bitmap(bar.Width, bar.Height))
            {
                bar.DrawToBitmap(bmp, new Rectangle(0, 0, bar.Width, bar.Height));
                bmp.Save(Path.Combine(dir, "3-barra.png"), ImageFormat.Png);
            }
            border.Close();
            bar.Close();
            File.WriteAllText(Path.Combine(dir, "ui-test.txt"), report.ToString(), Encoding.UTF8);
            return 0;
        }

        private static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
        }

        private static double SaveScreen(DesktopTopology topo, string path)
        {
            using (CapturedFrame f = new GdiCaptureService().Capture(topo, CaptureMode.VirtualDesktop, true))
            using (var half = new Bitmap(f.Image, f.Image.Width / 2, f.Image.Height / 2))
            {
                half.Save(path, ImageFormat.Png);
                double sum = 0;
                int n = 0;
                for (int y = 0; y < half.Height; y += 7)
                    for (int x = 0; x < half.Width; x += 7)
                    {
                        Color c = half.GetPixel(x, y);
                        sum += (c.R + c.G + c.B) / 3.0;
                        n++;
                    }
                return n > 0 ? sum / n : 0;
            }
        }

        /// <summary>
        /// Codifica 3 s de quadros sintéticos 1920x1080 (texto rolando + textura em movimento),
        /// sem tocar na tela, e mede o PSNR de quadros decodificados contra a fonte exata.
        /// </summary>
        private static int RunEncodeTest(string dir, int fps)
        {
            Directory.CreateDirectory(dir);
            const int w = 1920, h = 1080;
            int frames = fps * 3;
            string path = Path.Combine(dir, "encode-test.mp4");
            var report = new StringBuilder();
            MfStartupForTest(true);
            try
            {
                Mp4Writer writer = Mp4Writer.Create(path, w, h, fps, false);
                report.AppendLine("Codificador: " + writer.EncoderDescription);
                long interval = 10000000L / fps;
                for (int f = 0; f < frames; f++)
                {
                    using (Bitmap bmp = SyntheticFrame(w, h, f))
                    {
                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        writer.WriteVideo(bd.Scan0, f * interval, interval);
                        bmp.UnlockBits(bd);
                    }
                }
                writer.FinalizeFile();
                writer.Dispose();
            }
            finally
            {
                MfStartupForTest(false);
            }
            long bytes = new FileInfo(path).Length;
            report.AppendLine(string.Format("Tamanho: {0:0.00} MB ({1:0.0} Mbps)", bytes / 1048576.0, bytes * 8 / 3.0 / 1e6));
            double total = 0;
            int[] idx = { frames / 3, frames * 2 / 3, frames - 1 };
            foreach (int f in idx)
            {
                int fw, fh;
                byte[] dec = Mp4Probe.DecodeFrame(path, f, out fw, out fh);
                using (Bitmap src = SyntheticFrame(w, h, f))
                {
                    BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                    var row = new byte[w * 4];
                    double se = 0;
                    for (int y = 0; y < h; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, w * 4);
                        for (int x = 0; x < w; x++)
                        {
                            int o = x * 4, q = y * w * 4 + o;
                            double ys = 0.0722 * row[o] + 0.7152 * row[o + 1] + 0.2126 * row[o + 2];
                            double yd = 0.0722 * dec[q] + 0.7152 * dec[q + 1] + 0.2126 * dec[q + 2];
                            se += (ys - yd) * (ys - yd);
                        }
                    }
                    src.UnlockBits(bd);
                    // PSNR de luminância: a perda de cor do 4:2:0 é igual em qualquer taxa.
                    double psnr = 10 * Math.Log10(255.0 * 255.0 / (se / ((double)w * h)));
                    total += psnr;
                    report.AppendLine(string.Format("Quadro {0}: PSNR {1:0.00} dB", f, psnr));
                    if (f == frames - 1)
                    {
                        using (var outBmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                        {
                            BitmapData od = outBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                            for (int y = 0; y < h; y++)
                                System.Runtime.InteropServices.Marshal.Copy(dec, y * w * 4, IntPtr.Add(od.Scan0, y * od.Stride), w * 4);
                            outBmp.UnlockBits(od);
                            outBmp.Save(Path.Combine(dir, "decoded-last.png"), ImageFormat.Png);
                        }
                        src.Save(Path.Combine(dir, "source-last.png"), ImageFormat.Png);
                    }
                }
            }
            report.AppendLine(string.Format("PSNR médio: {0:0.00} dB", total / idx.Length));
            File.WriteAllText(Path.Combine(dir, "encode-test.txt"), report.ToString(), Encoding.UTF8);
            return 0;
        }

        private static void MfStartupForTest(bool start)
        {
            if (start) Clipa.Windows.Interop.MF.MFStartup(Clipa.Windows.Interop.MF.MF_VERSION, Clipa.Windows.Interop.MF.MFSTARTUP_FULL);
            else Clipa.Windows.Interop.MF.MFShutdown();
        }

        private static Bitmap SyntheticFrame(int w, int h, int f)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (var font = new Font("Consolas", 14f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var bold = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.Clear(Color.FromArgb(12, 12, 12));
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                Brush[] colors = { Brushes.Gainsboro, Brushes.LightGreen, Brushes.LightSkyBlue, Brushes.Khaki, Brushes.LightCoral };
                int scroll = f * 6;
                for (int line = 0; line < 120; line++)
                {
                    int y = line * 18 - scroll % 18 + 4;
                    if (y > h) break;
                    int n = line + scroll / 18;
                    g.DrawString(string.Format("#{0:00000}  src/Clipa.App/Recording/RegionPicker.cs({1},{2}): Grava a região selecionada — áéíõç 0123456789", n, n * 7 % 400, n % 80),
                        font, colors[n % colors.Length], 12, y);
                }
                // "Vídeo" em movimento: gradiente + textura pseudoaleatória deslocando.
                var area = new Rectangle(1000, 120, 860, 480);
                using (var grad = new System.Drawing.Drawing2D.LinearGradientBrush(area, Color.FromArgb(200, 90, 40), Color.FromArgb(30, 80, 160), 30f + f))
                    g.FillRectangle(grad, area);
                var rnd = new Random(1234);
                for (int i = 0; i < 1500; i++)
                {
                    int x = area.Left + (rnd.Next(area.Width) + f * 5) % area.Width;
                    int y = area.Top + rnd.Next(area.Height);
                    using (var b = new SolidBrush(Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256))))
                        g.FillEllipse(b, x, y, 6 + rnd.Next(10), 6 + rnd.Next(10));
                }
                g.FillRectangle(Brushes.White, 1000, 640, 860, 300);
                g.DrawString("Planilha / interface clara com texto pequeno - " + f, bold, Brushes.Black, 1010, 650);
                for (int r = 0; r < 12; r++)
                    g.DrawString(string.Format("Linha {0}   R$ {1:0.00}   item-{2}", r, r * 13.7 + f, (r * 31 + f) % 97), font, r % 2 == 0 ? Brushes.DimGray : Brushes.DarkBlue, 1010, 680 + r * 20);
            }
            return bmp;
        }

        private static string GetOption(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }
    }
}
