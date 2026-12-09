using System;
using Clipa.Core.Geometry;

namespace Clipa.Core.Imaging
{
    /// <summary>
    /// Buffer de pixels 32 bits (ARGB) independente de GDI/WPF. Usado para validar regras de
    /// recorte com bitmaps sintéticos e em operações de pixel puras.
    /// </summary>
    public sealed class PixelBuffer
    {
        private readonly int _width;
        private readonly int _height;
        private readonly int[] _pixels;

        public PixelBuffer(int width, int height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException("width");
            if (height <= 0) throw new ArgumentOutOfRangeException("height");
            _width = width;
            _height = height;
            _pixels = new int[checked(width * height)];
        }

        public int Width { get { return _width; } }
        public int Height { get { return _height; } }
        public PixelRect Bounds { get { return PixelRect.FromXYWH(0, 0, _width, _height); } }

        public int Get(int x, int y)
        {
            CheckPoint(x, y);
            return _pixels[y * _width + x];
        }

        public void Set(int x, int y, int value)
        {
            CheckPoint(x, y);
            _pixels[y * _width + x] = value;
        }

        public void Fill(PixelRect rect, int value)
        {
            PixelRect r = rect.Intersect(Bounds);
            for (int y = r.Top; y < r.Bottom; y++)
            {
                int row = y * _width;
                for (int x = r.Left; x < r.Right; x++) _pixels[row + x] = value;
            }
        }

        /// <summary>Copia a região (coordenadas do bitmap) para um novo buffer.</summary>
        public PixelBuffer Crop(PixelRect rect)
        {
            if (rect.IsEmpty) throw new ArgumentException("Recorte vazio.", "rect");
            if (!Bounds.Contains(rect)) throw new ArgumentOutOfRangeException("rect", "Recorte fora do bitmap.");
            var result = new PixelBuffer(rect.Width, rect.Height);
            for (int y = 0; y < rect.Height; y++)
            {
                Array.Copy(_pixels, (rect.Top + y) * _width + rect.Left, result._pixels, y * rect.Width, rect.Width);
            }
            return result;
        }

        private void CheckPoint(int x, int y)
        {
            if (x < 0 || x >= _width) throw new ArgumentOutOfRangeException("x");
            if (y < 0 || y >= _height) throw new ArgumentOutOfRangeException("y");
        }
    }
}
