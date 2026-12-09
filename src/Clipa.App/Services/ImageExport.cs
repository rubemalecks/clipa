using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Clipa.Core.Logging;

namespace Clipa.App.Services
{
    /// <summary>Clipboard e gravação de arquivos (PNG sem perda por padrão; JPEG opcional).</summary>
    internal static class ImageExport
    {
        public const long JpegQuality = 100;

        /// <summary>
        /// Publica a imagem como bitmap (CF_BITMAP/CF_DIB) e PNG. Os dados permanecem no clipboard
        /// após o fechamento da sessão. Retorna null em caso de sucesso ou a mensagem de erro.
        /// </summary>
        public static string TrySetClipboard(Bitmap image)
        {
            try
            {
                // PNG (navegadores, Office, chats) + DIB 32 bits com alfa 255 explícito. O bitmap do
                // GDI+ deixa o byte de alfa indefinido; publicado como CF_BITMAP, alguns programas
                // o liam como transparente e a imagem colada saía lavada/escura. O Windows gera
                // CF_BITMAP e CF_DIBV5 a partir deste DIB, sem perda.
                var data = new DataObject();
                var png = new MemoryStream();
                image.Save(png, ImageFormat.Png);
                data.SetData("PNG", false, png);
                data.SetData(DataFormats.Dib, false, ToDib(image));
                Clipboard.SetDataObject(data, true, 10, 100);
                Log.Info("[exportação] imagem {0}x{1} copiada para a área de transferência", image.Width, image.Height);
                return null;
            }
            catch (ExternalException ex)
            {
                Log.Error(ex, "[exportação] área de transferência ocupada/indisponível");
                return "A área de transferência está ocupada por outro programa. Tente novamente.";
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[exportação] falha ao copiar");
                return "Falha ao copiar: " + ex.Message;
            }
        }

        /// <summary>CF_DIB: BITMAPINFOHEADER + pixels BGRA de baixo para cima, alfa 255.</summary>
        internal static MemoryStream ToDib(Bitmap image)
        {
            int w = image.Width, h = image.Height;
            var ms = new MemoryStream(40 + w * h * 4);
            var bw = new BinaryWriter(ms);
            bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)32);
            bw.Write(0); // BI_RGB
            bw.Write(w * h * 4); bw.Write(3780); bw.Write(3780); bw.Write(0); bw.Write(0); // 96 dpi
            using (var src = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(src))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(image, 0, 0);
                }
                BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var row = new byte[w * 4];
                    for (int y = h - 1; y >= 0; y--)
                    {
                        Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, row.Length);
                        for (int i = 3; i < row.Length; i += 4) row[i] = 255;
                        bw.Write(row);
                    }
                }
                finally
                {
                    src.UnlockBits(bd);
                }
            }
            bw.Flush();
            ms.Position = 0;
            return ms;
        }

        public static void SaveToFile(Bitmap image, string path)
        {
            string ext = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (ext == ".jpg" || ext == ".jpeg")
                {
                    ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var p = new EncoderParameters(1))
                    {
                        p.Param[0] = new EncoderParameter(Encoder.Quality, JpegQuality);
                        image.Save(fs, codec, p);
                    }
                }
                else
                {
                    image.Save(fs, ImageFormat.Png);
                }
            }
            Log.Info("[exportação] imagem {0}x{1} salva em {2}", image.Width, image.Height, path);
        }
    }
}
