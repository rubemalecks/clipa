using System;
using System.Globalization;

namespace Clipa.Core.Geometry
{
    /// <summary>
    /// Ponto em pixels físicos globais do desktop virtual. Pode ter coordenadas negativas
    /// (monitores à esquerda/acima do principal).
    /// </summary>
    public struct PixelPoint : IEquatable<PixelPoint>
    {
        private readonly int _x;
        private readonly int _y;

        public PixelPoint(int x, int y)
        {
            _x = x;
            _y = y;
        }

        public int X { get { return _x; } }
        public int Y { get { return _y; } }

        public PixelPoint Offset(int dx, int dy)
        {
            return new PixelPoint(_x + dx, _y + dy);
        }

        public bool Equals(PixelPoint other)
        {
            return _x == other._x && _y == other._y;
        }

        public override bool Equals(object obj)
        {
            return obj is PixelPoint && Equals((PixelPoint)obj);
        }

        public override int GetHashCode()
        {
            unchecked { return (_x * 397) ^ _y; }
        }

        public static bool operator ==(PixelPoint a, PixelPoint b) { return a.Equals(b); }
        public static bool operator !=(PixelPoint a, PixelPoint b) { return !a.Equals(b); }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "({0}, {1})", _x, _y);
        }
    }
}
