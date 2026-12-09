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

        /// <summary>Trechos (linhas do OCR) com posição na escala original da imagem.</summary>
        private static List<Tuple<RectangleF, string>> Parts(OcrResult result, double scale)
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
                if (r > l)
                    parts.Add(Tuple.Create(new RectangleF((float)(l / scale), (float)(t / scale), (float)((r - l) / scale), (float)((b - t) / scale)),
                        FixNumbers(line.Text)));
            }
            return parts;
        }

        /// <summary>
        /// O OCR do Windows parte uma linha visual em vários trechos quando há colunas (tabelas,
        /// formulários). Junta os trechos na mesma altura, da esquerda para a direita; separa
        /// colunas distantes com TAB, o que permite colar direto numa planilha.
        /// </summary>
        private static string JoinLines(List<Tuple<RectangleF, string>> parts, out int lineCount)
        {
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

        // Trocas típicas do OCR em letras de tela (uma de cada vez).
        private static readonly string[][] Confusions =
        {
            new[] { "o", "c" }, new[] { "c", "o" }, new[] { "e", "c" }, new[] { "c", "e" }, new[] { "o", "e" }, new[] { "e", "o" },
            new[] { "a", "o" }, new[] { "o", "a" }, new[] { "l", "i" }, new[] { "i", "l" }, new[] { "l", "t" }, new[] { "t", "l" },
            new[] { "I", "l" }, new[] { "l", "I" }, new[] { "1", "l" }, new[] { "1", "i" }, new[] { "0", "o" }, new[] { "rn", "m" },
            new[] { "m", "rn" }, new[] { "cl", "d" }, new[] { "d", "cl" }, new[] { "n", "u" }, new[] { "u", "n" }, new[] { "n", "h" },
            new[] { "h", "n" }, new[] { "u", "v" }, new[] { "v", "u" }, new[] { "ii", "u" }, new[] { "vv", "w" }, new[] { "f", "t" },
            new[] { "t", "f" }, new[] { "s", "e" }, new[] { "g", "q" }, new[] { "q", "g" }, new[] { "ã", "a" }, new[] { "a", "ã" },
            new[] { "c", "ç" }, new[] { "e", "é" }, new[] { "a", "á" }, new[] { "o", "ó" }, new[] { "i", "í" }, new[] { "o", "õ" },
            new[] { "e", "ê" }, new[] { "o", "ô" }, new[] { "â", "ã" }, new[] { "ô", "õ" }, new[] { "I", "i" }
        };

        /// <summary>
        /// Corrige palavras que não existem no dicionário quando UMA única troca típica do OCR
        /// ("lioense" → "license") produz uma palavra válida. Na dúvida, mantém o que foi lido.
        /// </summary>
        internal static string FixWords(string line, SpellCheck spell)
        {
            if (spell == null || !spell.Available) return line;
            string[] tokens = line.Split(' ');
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i];
                int a = 0, b = tok.Length;
                while (a < b && !char.IsLetterOrDigit(tok[a])) a++;
                while (b > a && !char.IsLetterOrDigit(tok[b - 1])) b--;
                string w = tok.Substring(a, b - a);
                if (w.Length < 3 || spell.IsWord(w) || spell.IsWord(w.ToLowerInvariant())) continue;
                int letters = 0;
                foreach (char c in w) if (char.IsLetter(c)) letters++;
                if (letters < w.Length - 1) continue; // códigos, números, identificadores
                string found = null;
                bool ambiguous = false;
                foreach (string[] cf in Confusions)
                {
                    for (int at = w.IndexOf(cf[0], StringComparison.Ordinal); at >= 0; at = w.IndexOf(cf[0], at + 1, StringComparison.Ordinal))
                    {
                        string cand = w.Substring(0, at) + cf[1] + w.Substring(at + cf[0].Length);
                        if (!spell.IsWord(cand)) continue;
                        if (found == null) found = cand;
                        else if (found != cand) ambiguous = true;
                    }
                }
                if (found != null && !ambiguous) tokens[i] = tok.Substring(0, a) + found + tok.Substring(b);
            }
            return string.Join(" ", tokens);
        }

        /// <summary>Fração de palavras (com 3+ letras) que existem no dicionário: qualidade da leitura.</summary>
        private static double Score(List<Tuple<RectangleF, string>> parts, SpellCheck spell, out int words)
        {
            words = 0;
            int ok = 0;
            foreach (var p in parts)
                foreach (string tok in p.Item2.Split(' '))
                {
                    string w = tok.Trim(".,;:!?()[]{}\"'«»“”".ToCharArray());
                    if (w.Length < 3) continue;
                    bool alpha = true;
                    foreach (char c in w) if (!char.IsLetter(c)) { alpha = false; break; }
                    if (!alpha) continue;
                    words++;
                    if (spell.IsWord(w) || spell.IsWord(w.ToLowerInvariant())) ok++;
                }
            return words == 0 ? 0 : (double)ok / words;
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
            // Centavos depois da vírgula lidos como letras: "89, ee" → "89,00".
            for (int i = 1; i < words.Length; i++)
            {
                string prev = words[i - 1], w = words[i];
                if (prev.Length > 1 && prev.EndsWith(",") && char.IsDigit(prev[prev.Length - 2]) && w.Length >= 1 && w.Length <= 2 &&
                    w.Trim("eoO0123456789".ToCharArray()).Length == 0)
                    words[i] = w.Replace('e', '0').Replace('o', '0').Replace('O', '0');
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
            string lang = engine.RecognizerLanguage.LanguageTag;

            // Texto de tela costuma ter 11–16 px; ampliar ajuda o OCR. Limite: OcrEngine.MaxImageDimension.
            // Lê em mais de uma escala e fica com a leitura que tem mais palavras do dicionário.
            int max = (int)OcrEngine.MaxImageDimension;
            int longest = Math.Max(image.Width, image.Height);
            var scales = new List<double>();
            if (ForcedScale > 0) scales.Add(ForcedScale);
            else if (longest > max) scales.Add((double)max / longest);
            else
            {
                foreach (double sc in new[] { 2.0, 3.0, 1.5 })
                    if (longest * sc <= Math.Min(max, 6000) && (double)image.Width * image.Height * sc * sc <= 24e6) scales.Add(sc);
                if (scales.Count == 0) scales.Add(1);
            }

            using (var spell = new SpellCheck(new[] { lang, "pt-BR", "en-US" }))
            {
                List<Tuple<RectangleF, string>> best = null;
                double bestScore = -1, bestScale = 0;
                int tries = 0;
                bool inverted = false;
                foreach (double scale in scales)
                {
                    List<Tuple<RectangleF, string>> parts = Read(engine, image, scale, out inverted);
                    tries++;
                    int words;
                    double score = spell.Available ? Score(parts, spell, out words) : 0;
                    if (score > bestScore + 0.001)
                    {
                        best = parts;
                        bestScore = score;
                        bestScale = scale;
                    }
                    if (!spell.Available || score >= 0.999) break; // já perfeito, ou sem como comparar
                    if (sw.ElapsedMilliseconds > 2500) break;
                }

                var fixedParts = new List<Tuple<RectangleF, string>>();
                foreach (var p in best) fixedParts.Add(Tuple.Create(p.Item1, FixWords(p.Item2, spell)));
                int lines;
                string joined = JoinLines(fixedParts, out lines);
                sw.Stop();
                var r = new OcrText { Text = joined, Language = lang, Lines = lines, Scale = bestScale, ElapsedMs = sw.ElapsedMilliseconds };
                Log.Info("[ocr] {0}x{1} px, escala escolhida {2} de {3} tentada(s) (dicionário {4:P0}, corretor={5}), fundo escuro invertido={6}, idioma {7}: {8} linha(s), {9} caractere(s) em {10} ms",
                    image.Width, image.Height, bestScale, tries, bestScore, spell.Available, inverted, lang, lines, r.Text.Length, r.ElapsedMs);
                return r;
            }
        }

        private static List<Tuple<RectangleF, string>> Read(OcrEngine engine, Bitmap image, double scale, out bool inverted)
        {
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            byte[] pixels;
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

            // Sem as pontes do .NET para WinRT (exigiriam o Windows.winmd unificado do SDK):
            // buffer via CryptographicBuffer e espera pelo evento Completed da operação.
            using (SoftwareBitmap sb = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(pixels),
                       BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied))
            {
                return Parts(Wait(engine.RecognizeAsync(sb)), scale);
            }
        }

        /// <summary>Somente testes: aplica a correção de palavras a um texto.</summary>
        public static string FixText(string text)
        {
            using (var spell = new SpellCheck(new[] { "pt-BR", "en-US" }))
            {
                var lines = text.Replace("\r", "").Split('\n');
                for (int i = 0; i < lines.Length; i++) lines[i] = FixWords(lines[i], spell);
                return (spell.Available ? "" : "[corretor indisponível] ") + string.Join("\r\n", lines);
            }
        }
    }
}
