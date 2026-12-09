using System;
using Clipa.Core.Geometry;

namespace Clipa.Core.Selection
{
    /// <summary>
    /// Regras puras de seleção em pixels físicos globais. A seleção vai do ponto inicial ao
    /// ponto atual com limite final exclusivo: clicar sem arrastar produz seleção vazia.
    /// </summary>
    public static class SelectionMath
    {
        /// <summary>Limita um ponto de arrasto a [Left..Right] x [Top..Bottom] (borda exclusiva incluída como extremo).</summary>
        public static PixelPoint ClampPoint(PixelPoint p, PixelRect bounds)
        {
            int x = Math.Min(Math.Max(p.X, bounds.Left), bounds.Right);
            int y = Math.Min(Math.Max(p.Y, bounds.Top), bounds.Bottom);
            return new PixelPoint(x, y);
        }

        /// <summary>Seleção normalizada (qualquer direção) e limitada ao desktop virtual.</summary>
        public static PixelRect FromDrag(PixelPoint anchor, PixelPoint current, PixelRect bounds)
        {
            return PixelRect.FromPoints(ClampPoint(anchor, bounds), ClampPoint(current, bounds));
        }

        /// <summary>Move a seleção mantendo-a inteiramente dentro dos limites.</summary>
        public static PixelRect MoveWithin(PixelRect selection, int dx, int dy, PixelRect bounds)
        {
            if (selection.Width > bounds.Width || selection.Height > bounds.Height)
                return selection.Intersect(bounds);

            int left = selection.Left + dx;
            int top = selection.Top + dy;
            left = Math.Min(Math.Max(left, bounds.Left), bounds.Right - selection.Width);
            top = Math.Min(Math.Max(top, bounds.Top), bounds.Bottom - selection.Height);
            return PixelRect.FromXYWH(left, top, selection.Width, selection.Height);
        }

        /// <summary>Seleções só podem começar sobre um monitor real (não em lacunas).</summary>
        public static bool CanStartSelection(DesktopTopology topology, PixelPoint global)
        {
            if (topology == null) throw new ArgumentNullException("topology");
            return topology.MonitorAt(global) != null;
        }
    }
}
