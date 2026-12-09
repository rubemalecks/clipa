using System;
using System.Linq;
using Clipa.Core.Geometry;

namespace Clipa.Core.Tests
{
    public static class PixelRectTests
    {
        [Test]
        public static void WidthHeight_UseExclusiveBounds()
        {
            var r = PixelRect.FromLTRB(10, 20, 30, 50);
            Assert.Equal(20, r.Width);
            Assert.Equal(30, r.Height);
            Assert.True(r.Contains(new PixelPoint(29, 49)));
            Assert.False(r.Contains(new PixelPoint(30, 49)), "Right é exclusivo");
            Assert.False(r.Contains(new PixelPoint(29, 50)), "Bottom é exclusivo");
        }

        [Test]
        public static void FromPoints_NormalizesAnyDirection()
        {
            var expected = PixelRect.FromLTRB(50, 20, 100, 100);
            Assert.Equal(expected, PixelRect.FromPoints(new PixelPoint(100, 100), new PixelPoint(50, 20)));
            Assert.Equal(expected, PixelRect.FromPoints(new PixelPoint(50, 100), new PixelPoint(100, 20)));
            Assert.Equal(expected, PixelRect.FromPoints(new PixelPoint(50, 20), new PixelPoint(100, 100)));
        }

        [Test]
        public static void FromPoints_SamePoint_IsEmpty()
        {
            Assert.True(PixelRect.FromPoints(new PixelPoint(-5, 7), new PixelPoint(-5, 7)).IsEmpty);
        }

        [Test]
        public static void Constructor_Inverted_Throws()
        {
            Assert.Throws<ArgumentException>(() => new PixelRect(10, 0, 5, 10));
            Assert.Throws<ArgumentException>(() => new PixelRect(0, 10, 10, 5));
        }

        [Test]
        public static void Intersect_TouchingEdges_IsEmpty()
        {
            var left = PixelRect.FromXYWH(-1920, 0, 1920, 1080);
            var right = PixelRect.FromXYWH(0, 0, 1920, 1080);
            Assert.True(left.Intersect(right).IsEmpty);
            Assert.False(left.IntersectsWith(right));
        }

        [Test]
        public static void Intersect_Overlap()
        {
            var a = PixelRect.FromLTRB(-100, -100, 100, 100);
            var b = PixelRect.FromLTRB(50, -200, 300, 0);
            Assert.Equal(PixelRect.FromLTRB(50, -100, 100, 0), a.Intersect(b));
        }

        [Test]
        public static void Union_NegativeCoordinates()
        {
            var a = PixelRect.FromXYWH(-1920, -200, 1920, 1080);
            var b = PixelRect.FromXYWH(0, 0, 2560, 1440);
            Assert.Equal(PixelRect.FromLTRB(-1920, -200, 2560, 1440), a.Union(b));
            Assert.Equal(b, PixelRect.Empty.Union(b), "Union com vazio retorna o outro");
        }

        [Test]
        public static void Subtract_Middle_YieldsFourPiecesWithCorrectArea()
        {
            var outer = PixelRect.FromLTRB(0, 0, 100, 100);
            var inner = PixelRect.FromLTRB(25, 25, 75, 75);
            var pieces = outer.Subtract(inner);
            Assert.Equal(4, pieces.Count);
            Assert.Equal(outer.Area - inner.Area, pieces.Sum(p => p.Area));
            foreach (var p in pieces) Assert.False(p.IntersectsWith(inner));
        }

        [Test]
        public static void Subtract_FullCover_YieldsNothing()
        {
            var r = PixelRect.FromLTRB(0, 0, 10, 10);
            Assert.Equal(0, r.Subtract(PixelRect.FromLTRB(-5, -5, 20, 20)).Count);
        }
    }

    public static class DpiMathTests
    {
        [Test]
        public static void ScalePercent_CommonValues()
        {
            Assert.Equal(100, DpiMath.ScalePercent(96));
            Assert.Equal(125, DpiMath.ScalePercent(120));
            Assert.Equal(150, DpiMath.ScalePercent(144));
            Assert.Equal(175, DpiMath.ScalePercent(168));
            Assert.Equal(200, DpiMath.ScalePercent(192));
        }

        [Test]
        public static void Conversions_PerMonitorDpi()
        {
            Assert.Equal(100.0, DpiMath.PhysicalToDip(150, 144));
            Assert.Equal(1536.0, DpiMath.PhysicalToDip(1920, 120));
            Assert.Equal(125, DpiMath.DipToPhysical(100, 120));
            Assert.Equal(1920, DpiMath.DipToPhysical(DpiMath.PhysicalToDip(1920, 120), 120));
        }

        [Test]
        public static void Conversions_RoundTripAllPixels()
        {
            foreach (int dpi in new[] { 96, 120, 144, 168, 192 })
            {
                for (int px = -4000; px <= 4000; px += 7)
                    Assert.Equal(px, DpiMath.DipToPhysical(DpiMath.PhysicalToDip(px, dpi), dpi), "dpi=" + dpi);
            }
        }

        [Test]
        public static void InvalidDpi_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DpiMath.PhysicalToDip(10, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => DpiMath.ScalePercent(-96));
        }
    }
}
