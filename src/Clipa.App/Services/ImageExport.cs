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
        public const long JpegQuality = 92;

        /// <summary>
        /// Publica a imagem como bitmap (CF_BITMAP/CF_DIB) e PNG. Os dados permanecem no clipboard
        /// após o fechamento da sessão. Retorna null em caso de sucesso ou a mensagem de erro.
        /// </summary>
        public static string TrySetClipboard(Bitmap image)
        {
            try
            {
                var data = new DataObject();
                data.SetData(DataFormats.Bitmap, true, image);
                var png = new MemoryStream();
                image.Save(png, ImageFormat.Png);
                data.SetData("PNG", false, png);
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
