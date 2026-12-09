using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Clipa.Core.Logging;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace Clipa.Windows.Ocr
{
    public sealed class OcrText
    {
        public string Text { get; set; }
        public string Language { get; set; }
        public int Lines { get; set; }
        public double Scale { get; set; }
        public long ElapsedMs { get; set; }
    }

    /// <summary>
    /// Reconhecimento de texto offline com o OCR do próprio Windows (Windows.Media.Ocr), nos
    /// idiomas instalados no sistema. Bloqueante: chamar fora da thread da UI.
    /// </summary>
    public static class OcrService
    {
        /// <summary>Somente testes: força a escala (0 = automática).</summary>
        public static double ForcedScale;
        /// <summary>Somente testes: desliga a inversão de fundo escuro.</summary>
        public static bool NoInvert;

        /// <summary>Idiomas de OCR instalados (ex.: "pt-BR, en-US").</summary>
        public static string AvailableLanguages()
        {
            try
            {
                var tags = new List<string>();
                foreach (Language l in OcrEngine.AvailableRecognizerLanguages) tags.Add(l.LanguageTag);
                return tags.Count == 0 ? "(nenhum)" : string.Join(", ", tags);
            }
            catch (Exception ex)
            {
                return "indisponível (" + ex.Message + ")";
            }
        }

        /// <summary>
        /// Tons de cinza; se o fundo for escuro (tema escuro, terminal), inverte para texto escuro
        /// sobre fundo claro, que o OCR reconhece melhor. Retorna se inverteu.
        /// </summary>
        private static bool Normalize(byte[] bgra)
        {
            long sum = 0;
            int n = bgra.Length / 4;
            for (int i = 0; i < bgra.Length; i += 4)
            {
                int l = (bgra[i] * 29 + bgra[i + 1] * 150 + bgra[i + 2] * 77) >> 8;
                bgra[i] = bgra[i + 1] = bgra[i + 2] = (byte)l;
                sum += l;
            }
            bool invert = !NoInvert && n > 0 && sum / n < 110;
            if (invert)
                for (int i = 0; i < bgra.Length; i += 4) bgra[i] = bgra[i + 1] = bgra[i + 2] = (byte)(255 - bgra[i]);
            return invert;
        }

        /// <summary>
        /// O OCR do Windows parte uma linha visual em vários trechos quando há colunas (tabelas,
        /// formulários). Junta os trechos na mesma altura, da esquerda para a direita; separa
        /// colunas distantes com TAB, o que permite colar direto numa planilha.
        /// </summary>
        private static string JoinLines(OcrResult result, out int lineCount)
        {
            var parts = new List<Tuple<RectangleF, string>>();
            foreach (OcrLine line in result.Lines)
            {
                double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
                foreach (OcrWord word in line.Words)
                {
                    var wr = word.BoundingRect;
                    l = Math.Min(l, wr.X); t = Math.Min(t, wr.Y);
                    r = Math.Max(r, wr.X + wr.Width); b = Math.Max(b, wr.Y + wr.Height);
                }
                if (r > l) parts.Add(Tuple.Create(new RectangleF((float)l, (float)t, (float)(r - l), (float)(b - t)), FixNumbers(line.Text)));
            }
            parts.Sort((x, y) => x.Item1.Y.CompareTo(y.Item1.Y));

            var rows = new List<List<Tuple<RectangleF, string>>>();
            foreach (var p in parts)
            {
                List<Tuple<RectangleF, string>> target = null;
                foreach (var row in rows)
                {
                    RectangleF first = row[0].Item1;
                    double overlap = Math.Min(first.Y + first.Height, p.Item1.Y + p.Item1.Height) - Math.Max(first.Y, p.Item1.Y);
                    if (overlap > 0.5 * Math.Min(first.Height, p.Item1.Height)) { target = row; break; }
                }
                if (target == null) rows.Add(target = new List<Tuple<RectangleF, string>>());
                target.Add(p);
            }

            var text = new StringBuilder();
            foreach (var row in rows)
            {
                row.Sort((x, y) => x.Item1.X.CompareTo(y.Item1.X));
                if (text.Length > 0) text.Append("\r\n");
                for (int i = 0; i < row.Count; i++)
                {
                    if (i > 0)
                    {
                        double gap = row[i].Item1.X - (row[i - 1].Item1.X + row[i - 1].Item1.Width);
                        text.Append(gap > 1.2 * row[i].Item1.Height ? "\t" : " ");
                    }
                    text.Append(row[i].Item2);
                }
            }
            lineCount = rows.Count;
            return text.ToString();
        }

        /// <summary>
        /// O OCR confunde dígitos em algumas fontes (zero com ponto/barra vira "e" ou "o", um vira
        /// "l"). Só corrige palavras que já têm dígitos e são quase todas numéricas, como
        /// "le2,7e" → "102,70"; palavras comuns não são tocadas.
        /// </summary>
        internal static string FixNumbers(string line)
        {
            string[] words = line.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                int digits = 0, candidates = 0, other = 0;
                foreach (char c in w)
                {
                    if (char.IsDigit(c)) digits++;
                    else if ("eoOlI".IndexOf(c) >= 0) candidates++;
                    else if (".,:/-#%$+()".IndexOf(c) < 0) other++;
                }
                if (digits == 0 || candidates == 0 || other > 0 || candidates > digits * 2 + 3) continue;
                var sb = new StringBuilder(w.Length);
                foreach (char c in w)
                {
                    if (c == 'e' || c == 'o' || c == 'O') sb.Append('0');
                    else if (c == 'l' || c == 'I') sb.Append('1');
                    else sb.Append(c);
                }
                words[i] = sb.ToString();
            }
            // "R$" costuma sair como "RS" antes de valores.
            for (int i = 0; i + 1 < words.Length; i++)
                if (words[i] == "RS" && words[i + 1].Length > 0 && char.IsDigit(words[i + 1][0])) words[i] = "R$";
            return string.Join(" ", words);
        }

        private static T Wait<T>(IAsyncOperation<T> op)
        {
            using (var done = new System.Threading.ManualResetEvent(false))
            {
                op.Completed = (o, status) => done.Set();
                if (op.Status == AsyncStatus.Started) done.WaitOne(TimeSpan.FromSeconds(30));
                if (op.Status == AsyncStatus.Error) throw new InvalidOperationException("Falha no OCR do Windows.", op.ErrorCode);
                if (op.Status != AsyncStatus.Completed) throw new TimeoutException("O OCR do Windows não respondeu.");
                return op.GetResults();
            }
        }

        public static OcrText Recognize(Bitmap image)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            OcrEngine engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
            {
                foreach (Language l in OcrEngine.AvailableRecognizerLanguages)
                {
                    engine = OcrEngine.TryCreateFromLanguage(l);
                    if (engine != null) break;
                }
            }
            if (engine == null)
                throw new InvalidOperationException("Nenhum idioma de reconhecimento de texto (OCR) está instalado no Windows. " +
                    "Instale em Configurações → Hora e idioma → Idioma e região.");

            // Texto de tela costuma ter 11–16 px; ampliar ajuda o OCR. Limite: OcrEngine.MaxImageDimension.
            int max = (int)OcrEngine.MaxImageDimension;
            double scale = 1;
            int longest = Math.Max(image.Width, image.Height);
            if (longest * 2 <= Math.Min(max, 6000)) scale = 2;
            else if (longest > max) scale = (double)max / longest;
            if (ForcedScale > 0) scale = ForcedScale;
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));

            byte[] pixels;
            bool inverted;
            using (var bgra = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bgra))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = scale >= 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(image, new Rectangle(0, 0, w, h));
                }
                BitmapData bd = bgra.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                pixels = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), pixels, y * w * 4, w * 4);
                bgra.UnlockBits(bd);
            }
            inverted = Normalize(pixels);

            OcrResult result;
            // Sem as pontes do .NET para WinRT (exigiriam o Windows.winmd unificado do SDK):
            // buffer via CryptographicBuffer e espera pelo evento Completed da operação.
            using (SoftwareBitmap sb = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(pixels),
                       BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied))
            {
                result = Wait(engine.RecognizeAsync(sb));
            }

            int lines;
            string joined = JoinLines(result, out lines);
            sw.Stop();
            var r = new OcrText
            {
                Text = joined,
                Language = engine.RecognizerLanguage.LanguageTag,
                Lines = lines,
                Scale = scale,
                ElapsedMs = sw.ElapsedMilliseconds
            };
            Log.Info("[ocr] {0}x{1} px (escala {2}, fundo escuro invertido={3}), idioma {4}: {5} linha(s), {6} caractere(s) em {7} ms",
                image.Width, image.Height, scale, inverted, r.Language, lines, r.Text.Length, r.ElapsedMs);
            return r;
        }
    }
}
