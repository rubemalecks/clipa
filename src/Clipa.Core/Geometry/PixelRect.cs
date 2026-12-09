using System;
using System.Collections.Generic;
using System.Globalization;

namespace Clipa.Core.Geometry
{
    /// <summary>
    /// Retângulo em pixels físicos inteiros com sinal. Os limites direito e inferior são
    /// EXCLUSIVOS: Width = Right - Left; Height = Bottom - Top.
    /// </summary>
    public struct PixelRect : IEquatable<PixelRect>
    {
        private readonly int _left;
        private readonly int _top;
        private readonly int _right;
        private readonly int _bottom;

        public static readonly PixelRect Empty = new PixelRect(0, 0, 0, 0);

        public PixelRect(int left, int top, int right, int bottom)
        {
            if (right < left) throw new ArgumentException("right < left", "right");
            if (bottom < top) throw new ArgumentException("bottom < top", "bottom");
            _left = left;
            _top = top;
            _right = right;
            _bottom = bottom;
        }

        public static PixelRect FromLTRB(int left, int top, int right, int bottom)
        {
            return new PixelRect(left, top, right, bottom);
        }

        public static PixelRect FromXYWH(int x, int y, int width, int height)
        {
            if (width < 0) throw new ArgumentOutOfRangeException("width");
            if (height < 0) throw new ArgumentOutOfRangeException("height");
            return new PixelRect(x, y, x + width, y + height);
        }

        /// <summary>Retângulo normalizado entre dois pontos, em qualquer direção de arrasto.</summary>
        public static PixelRect FromPoints(PixelPoint a, PixelPoint b)
        {
            return new PixelRect(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        public int Left { get { return _left; } }
        public int Top { get { return _top; } }
        public int Right { get { return _right; } }
        public int Bottom { get { return _bottom; } }
        public int Width { get { return _right - _left; } }
        public int Height { get { return _bottom - _top; } }
        public bool IsEmpty { get { return Width == 0 || Height == 0; } }
        public long Area { get { return (long)Width * Height; } }
        public PixelPoint TopLeft { get { return new PixelPoint(_left, _top); } }

        public bool Contains(PixelPoint p)
        {
            return p.X >= _left && p.X < _right && p.Y >= _top && p.Y < _bottom;
        }

        public bool Contains(PixelRect r)
        {
            return !r.IsEmpty && r._left >= _left && r._top >= _top && r._right <= _right && r._bottom <= _bottom;
        }

        public PixelRect Intersect(PixelRect other)
        {
            int l = Math.Max(_left, other._left);
            int t = Math.Max(_top, other._top);
            int r = Math.Min(_right, other._right);
            int b = Math.Min(_bottom, other._bottom);
            if (r <= l || b <= t) return Empty;
            return new PixelRect(l, t, r, b);
        }

        public bool IntersectsWith(PixelRect other)
        {
            return !Intersect(other).IsEmpty;
        }

        public PixelRect Union(PixelRect other)
        {
            if (IsEmpty) return other;
            if (other.IsEmpty) return this;
            return new PixelRect(
                Math.Min(_left, other._left), Math.Min(_top, other._top),
                Math.Max(_right, other._right), Math.Max(_bottom, other._bottom));
        }

        public PixelRect Offset(int dx, int dy)
        {
            return new PixelRect(_left + dx, _top + dy, _right + dx, _bottom + dy);
        }

        /// <summary>Partes deste retângulo que não estão cobertas por <paramref name="other"/> (até 4).</summary>
        public IList<PixelRect> Subtract(PixelRect other)
        {
            var result = new List<PixelRect>(4);
            if (IsEmpty) return result;
            PixelRect i = Intersect(other);
            if (i.IsEmpty)
            {
                result.Add(this);
                return result;
            }
            if (i._top > _top) result.Add(new PixelRect(_left, _top, _right, i._top));
            if (i._bottom < _bottom) result.Add(new PixelRect(_left, i._bottom, _right, _bottom));
            if (i._left > _left) result.Add(new PixelRect(_left, i._top, i._left, i._bottom));
            if (i._right < _right) result.Add(new PixelRect(i._right, i._top, _right, i._bottom));
            return result;
        }

        public bool Equals(PixelRect other)
        {
            return _left == other._left && _top == other._top && _right == other._right && _bottom == other._bottom;
        }

        public override bool Equals(object obj)
        {
            return obj is PixelRect && Equals((PixelRect)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int h = _left;
                h = (h * 397) ^ _top;
                h = (h * 397) ^ _right;
                h = (h * 397) ^ _bottom;
                return h;
            }
        }

        public static bool operator ==(PixelRect a, PixelRect b) { return a.Equals(b); }
        public static bool operator !=(PixelRect a, PixelRect b) { return !a.Equals(b); }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "[{0},{1} -> {2},{3}) {4}x{5}", _left, _top, _right, _bottom, Width, Height);
        }
    }
}
