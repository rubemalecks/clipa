using System;
using System.Collections.Generic;
using System.Linq;
using Clipa.Core.Geometry;
using Clipa.Core.Imaging;
using Clipa.Core.Selection;

namespace Clipa.Core.Tests
{
    internal static class Layouts
    {
        public static DisplayMonitor M(int index, int x, int y, int w, int h, bool primary = false, int dpi = 96)
        {
            var b = PixelRect.FromXYWH(x, y, w, h);
            return new DisplayMonitor(index, @"\\.\DISPLAY" + index, b, b, primary, dpi);
        }

        /// <summary>Secundário 1920x1080 à esquerda do principal 1920x1080.</summary>
        public static DesktopTopology SecondaryLeft()
        {
            return new DesktopTopology(new[] { M(1, -1920, 0, 1920, 1080), M(2, 0, 0, 1920, 1080, true) });
        }

        /// <summary>Principal 1920x1080 em (0,0); secundário 1280x1024 deslocado para cima à direita (lacunas).</summary>
        public static DesktopTopology Misaligned()
        {
            return new DesktopTopology(new[] { M(1, 0, 0, 1920, 1080, true), M(2, 1920, -300, 1280, 1024, false, 120) });
        }
    }

    public static class TopologyTests
    {
        [Test]
        public static void VirtualBounds_SecondaryLeft_HasNegativeOrigin()
        {
            var t = Layouts.SecondaryLeft();
            Assert.Equal(PixelRect.FromLTRB(-1920, 0, 1920, 1080), t.VirtualBounds);
            Assert.Equal(3840, t.VirtualBounds.Width);
            Assert.Equal(2, t.Primary.Index);
        }

        [Test]
        public static void GlobalToBitmap_ExampleFromSpec()
        {
            // AGENTS.md 6.1: seleção em X=-500 com origem virtual -1920 => X=1420 no bitmap.
            var t = Layouts.SecondaryLeft();
            Assert.Equal(new PixelPoint(1420, 10), t.GlobalToBitmap(new PixelPoint(-500, 10)));
        }

        [Test]
        public static void GlobalToBitmap_SecondaryAbove_NegativeY()
        {
            var t = new DesktopTopology(new[] { Layouts.M(1, 0, -1080, 1920, 1080), Layouts.M(2, 0, 0, 1920, 1080, true) });
            Assert.Equal(new PixelPoint(5, 980), t.GlobalToBitmap(new PixelPoint(5, -100)));
            Assert.Equal(new PixelPoint(5, 1080), t.GlobalToBitmap(new PixelPoint(5, 0)));
        }

        [Test]
        public static void BitmapGlobal_RoundTrip()
        {
            var t = Layouts.Misaligned();
            var rect = PixelRect.FromLTRB(1800, -200, 2100, 500);
            Assert.Equal(rect, t.BitmapToGlobal(t.GlobalToBitmap(rect)));
            var p = new PixelPoint(-7, 333);
            Assert.Equal(p, t.BitmapToGlobal(t.GlobalToBitmap(p)));
        }

        [Test]
        public static void MonitorAt_BoundaryBelongsToRightMonitor()
        {
            var t = Layouts.SecondaryLeft();
            Assert.Equal(2, t.MonitorAt(new PixelPoint(0, 500)).Index);
            Assert.Equal(1, t.MonitorAt(new PixelPoint(-1, 500)).Index);
            Assert.Equal(1, t.MonitorAt(new PixelPoint(-1920, 0)).Index);
            Assert.Null(t.MonitorAt(new PixelPoint(1920, 0)), "Right do desktop é exclusivo");
        }

        [Test]
        public static void Misaligned_GapsAreReportedAndExcludedFromMonitors()
        {
            var t = Layouts.Misaligned();
            Assert.Equal(PixelRect.FromLTRB(0, -300, 3200, 1080), t.VirtualBounds);

            var gaps = t.GetUncoveredRects();
            long monitorsArea = t.Monitors.Sum(m => m.Bounds.Area);
            Assert.Equal(t.VirtualBounds.Area - monitorsArea, gaps.Sum(g => g.Area));
            foreach (var g in gaps)
                foreach (var m in t.Monitors) Assert.False(g.IntersectsWith(m.Bounds), "lacuna não pode cobrir monitor");

            Assert.Null(t.MonitorAt(new PixelPoint(100, -100)), "acima do principal é lacuna");
            Assert.Null(t.MonitorAt(new PixelPoint(2000, 900)), "abaixo do secundário é lacuna");
        }

        [Test]
        public static void SingleMonitor_HasNoGaps()
        {
            var t = new DesktopTopology(new[] { Layouts.M(1, 0, 0, 2560, 1440, true) });
            Assert.Equal(0, t.GetUncoveredRects().Count);
            Assert.Equal(new PixelPoint(0, 0), t.GlobalToBitmap(new PixelPoint(0, 0)));
        }

        [Test]
        public static void VerticalMonitor_DifferentResolution()
        {
            var t = new DesktopTopology(new[] { Layouts.M(1, 0, 0, 2560, 1440, true), Layouts.M(2, 2560, -420, 1080, 1920) });
            Assert.Equal(PixelRect.FromLTRB(0, -420, 3640, 1500), t.VirtualBounds);
            Assert.Equal(2, t.MonitorAt(new PixelPoint(3000, 1499)).Index);
            Assert.Null(t.MonitorAt(new PixelPoint(100, -1)));
        }

        [Test]
        public static void EmptyTopology_Throws()
        {
            Assert.Throws<ArgumentException>(() => new DesktopTopology(new List<DisplayMonitor>()));
        }
    }

    public static class SelectionTests
    {
        [Test]
        public static void Drag_AcrossMonitors_LeftToRight()
        {
            var t = Layouts.SecondaryLeft();
            var sel = SelectionMath.FromDrag(new PixelPoint(-300, 200), new PixelPoint(400, 600), t.VirtualBounds);
            Assert.Equal(PixelRect.FromLTRB(-300, 200, 400, 600), sel);
            Assert.Equal(700, sel.Width);
            Assert.Equal(PixelRect.FromLTRB(1620, 200, 2320, 600), t.GlobalToBitmap(sel));
        }

        [Test]
        public static void Drag_ReverseDirection_SameRect()
        {
            var t = Layouts.SecondaryLeft();
            var a = SelectionMath.FromDrag(new PixelPoint(-300, 200), new PixelPoint(400, 600), t.VirtualBounds);
            var b = SelectionMath.FromDrag(new PixelPoint(400, 600), new PixelPoint(-300, 200), t.VirtualBounds);
            var c = SelectionMath.FromDrag(new PixelPoint(400, 200), new PixelPoint(-300, 600), t.VirtualBounds);
            Assert.Equal(a, b);
            Assert.Equal(a, c);
        }

        [Test]
        public static void Drag_OutsideDesktop_IsClamped()
        {
            var t = Layouts.SecondaryLeft();
            var sel = SelectionMath.FromDrag(new PixelPoint(-5000, -50), new PixelPoint(5000, 5000), t.VirtualBounds);
            Assert.Equal(t.VirtualBounds, sel);
        }

        [Test]
        public static void Click_WithoutDrag_IsEmpty()
        {
            var t = Layouts.SecondaryLeft();
            Assert.True(SelectionMath.FromDrag(new PixelPoint(10, 10), new PixelPoint(10, 10), t.VirtualBounds).IsEmpty);
        }

        [Test]
        public static void MoveWithin_StopsAtEdges()
        {
            var bounds = PixelRect.FromLTRB(-1920, 0, 1920, 1080);
            var sel = PixelRect.FromXYWH(-100, 100, 200, 100);
            Assert.Equal(PixelRect.FromXYWH(-1920, 0, 200, 100), SelectionMath.MoveWithin(sel, -99999, -99999, bounds));
            Assert.Equal(PixelRect.FromXYWH(1720, 980, 200, 100), SelectionMath.MoveWithin(sel, 99999, 99999, bounds));
            Assert.Equal(PixelRect.FromXYWH(-90, 95, 200, 100), SelectionMath.MoveWithin(sel, 10, -5, bounds));
        }

        [Test]
        public static void CanStartSelection_OnlyOnMonitors()
        {
            var t = Layouts.Misaligned();
            Assert.True(SelectionMath.CanStartSelection(t, new PixelPoint(10, 10)));
            Assert.True(SelectionMath.CanStartSelection(t, new PixelPoint(2000, -300)));
            Assert.False(SelectionMath.CanStartSelection(t, new PixelPoint(10, -10)));
        }
    }

    public static class PixelBufferTests
    {
        // Cada pixel codifica sua coordenada GLOBAL; permite verificar o recorte pixel a pixel.
        private static int Encode(int gx, int gy) { return (gx + 10000) * 100000 + (gy + 10000); }

        private static PixelBuffer SyntheticCapture(DesktopTopology t)
        {
            var vb = t.VirtualBounds;
            var buffer = new PixelBuffer(vb.Width, vb.Height);
            for (int y = 0; y < vb.Height; y++)
                for (int x = 0; x < vb.Width; x++)
                {
                    var g = t.BitmapToGlobal(new PixelPoint(x, y));
                    buffer.Set(x, y, Encode(g.X, g.Y));
                }
            foreach (var gap in t.GetUncoveredRects()) buffer.Fill(t.GlobalToBitmap(gap), 0);
            return buffer;
        }

        [Test]
        public static void Crop_AcrossMonitors_MatchesGlobalCoordinates()
        {
            var t = new DesktopTopology(new[] { Layouts.M(1, -200, 0, 200, 100), Layouts.M(2, 0, 0, 200, 100, true) });
            var buffer = SyntheticCapture(t);

            var selection = SelectionMath.FromDrag(new PixelPoint(60, 40), new PixelPoint(-50, 10), t.VirtualBounds);
            var crop = buffer.Crop(t.GlobalToBitmap(selection));

            Assert.Equal(110, crop.Width);
            Assert.Equal(30, crop.Height);
            for (int y = 0; y < crop.Height; y++)
                for (int x = 0; x < crop.Width; x++)
                    Assert.Equal(Encode(selection.Left + x, selection.Top + y), crop.Get(x, y));
        }

        [Test]
        public static void Crop_OverGap_ContainsBlack()
        {
            var t = new DesktopTopology(new[] { Layouts.M(1, 0, 0, 100, 100, true), Layouts.M(2, 100, -50, 60, 80) });
            var buffer = SyntheticCapture(t);
            // Ponto global (120, 50) fica abaixo do secundário (bottom = 30): lacuna.
            var p = t.GlobalToBitmap(new PixelPoint(120, 50));
            Assert.Equal(0, buffer.Get(p.X, p.Y));
            var q = t.GlobalToBitmap(new PixelPoint(120, 10));
            Assert.Equal(Encode(120, 10), buffer.Get(q.X, q.Y));
        }

        [Test]
        public static void Crop_OutOfBounds_Throws()
        {
            var buffer = new PixelBuffer(10, 10);
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Crop(PixelRect.FromLTRB(5, 5, 11, 10)));
            Assert.Throws<ArgumentException>(() => buffer.Crop(PixelRect.Empty));
        }
    }
}
