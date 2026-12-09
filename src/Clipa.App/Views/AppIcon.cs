using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Clipa.App.Views
{
    /// <summary>
    /// Logo do Clipa: clipe de papel alongado, prata com contorno preto fino, inclinado 40° para a
    /// direita e sem fundo. Desenhado em código (sem arquivos de terceiros) e empacotado como .ico
    /// com vários tamanhos; nos tamanhos pequenos o contorno engrossa para não sumir.
    /// </summary>
    internal sealed class AppIcon : IDisposable
    {
        public static readonly int[] IcoSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

        public AppIcon(int size)
        {
            using (var ms = new MemoryStream(BuildIco()))
            {
                Icon = new Icon(ms, new Size(size, size));
            }
        }

        /// <summary>Ícone com todos os tamanhos (o Windows escolhe o adequado ao DPI).</summary>
        public Icon Icon { get; private set; }

        public static AppIcon ForTray()
        {
            return new AppIcon(SystemInformation.SmallIconSize.Width);
        }

        public void Dispose()
        {
            if (Icon != null)
            {
                Icon.Dispose();
                Icon = null;
            }
        }

        /// <summary>Desenha o clipe num bitmap quadrado transparente de <paramref name="size"/> px.</summary>
        public static Bitmap Render(int size)
        {
            bool small = size <= 32;
            float stroke = small ? 4.6f : 3.6f;       // em unidades da grade 64x64
            float outline = small ? 4.0f : 1.5f;      // contorno total (somado à largura)

            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (GraphicsPath path = ClipPath())
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float k = size / 64f;
                g.ScaleTransform(k, k);
                g.TranslateTransform(32, 32);
                g.RotateTransform(40);
                g.ScaleTransform(0.95f, 0.95f);
                g.TranslateTransform(-32, -32);

                using (var black = RoundPen(new SolidBrush(Color.FromArgb(0x11, 0x11, 0x11)), stroke + outline))
                    g.DrawPath(black, path);

                using (var silver = new LinearGradientBrush(new PointF(14, 6), new PointF(50, 58), Color.White, Color.Gray))
                {
                    var blend = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.42f, 0.55f, 1f },
                        Colors = new[]
                        {
                            Color.FromArgb(0xF7, 0xF9, 0xFB), Color.FromArgb(0xC5, 0xCD, 0xD6),
                            Color.FromArgb(0xEE, 0xF1, 0xF4), Color.FromArgb(0x89, 0x94, 0xA0)
                        }
                    };
                    silver.InterpolationColors = blend;
                    using (var pen = RoundPen(silver, stroke)) g.DrawPath(pen, path);
                }
            }
            return bmp;
        }

        /// <summary>Clipe alongado (proporção ~1:3) na grade 64x64, três voltas encaixadas.</summary>
        private static GraphicsPath ClipPath()
        {
            var p = new GraphicsPath();
            p.AddLine(23, 15, 23, 48);
            p.AddArc(32 - 9, 48 - 9, 18, 18, 180, -180);   // volta externa, embaixo
            p.AddLine(41, 48, 41, 12);
            p.AddArc(35 - 6, 12 - 6, 12, 12, 0, -180);     // volta de cima
            p.AddLine(29, 12, 29, 45);
            p.AddArc(32 - 3, 45 - 3, 6, 6, 180, -180);     // volta interna
            p.AddLine(35, 45, 35, 19);
            return p;
        }

        private static Pen RoundPen(Brush brush, float width)
        {
            var pen = new Pen(brush, width);
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            brush.Dispose();
            return pen;
        }

        /// <summary>
        /// Gera um .ico com <see cref="IcoSizes"/>: entradas DIB 32 bpp até 128 px (compatíveis com
        /// System.Drawing.Icon) e PNG em 256 px.
        /// </summary>
        public static byte[] BuildIco()
        {
            var images = new List<byte[]>();
            foreach (int s in IcoSizes)
            {
                using (Bitmap b = Render(s)) images.Add(s >= 256 ? ToPng(b) : ToIconDib(b));
            }

            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)IcoSizes.Length);
                int offset = 6 + 16 * IcoSizes.Length;
                for (int i = 0; i < IcoSizes.Length; i++)
                {
                    int s = IcoSizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(images[i].Length);
                    w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] img in images) w.Write(img);
                w.Flush();
                return ms.ToArray();
            }
        }

        private static byte[] ToPng(Bitmap b)
        {
            using (var ms = new MemoryStream())
            {
                b.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static byte[] ToIconDib(Bitmap b)
        {
            int w = b.Width, h = b.Height;
            int maskStride = ((w + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40);
                bw.Write(w);
                bw.Write(h * 2);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(0);
                bw.Write(w * h * 4 + maskStride * h);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                for (int y = h - 1; y >= 0; y--)
                {
                    for (int x = 0; x < w; x++)
                    {
                        Color c = b.GetPixel(x, y);
                        bw.Write(c.B);
                        bw.Write(c.G);
                        bw.Write(c.R);
                        bw.Write(c.A);
                    }
                }
                bw.Write(new byte[maskStride * h]); // máscara AND vazia: transparência vem do alpha
                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}
