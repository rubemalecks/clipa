using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Clipa.Core.Geometry
{
    /// <summary>
    /// Fotografia imutável da topologia de monitores usada por uma sessão de captura.
    /// O "bitmap virtual" tem origem (0,0) no canto superior esquerdo de <see cref="VirtualBounds"/>.
    /// </summary>
    public sealed class DesktopTopology
    {
        private readonly ReadOnlyCollection<DisplayMonitor> _monitors;
        private readonly PixelRect _virtualBounds;

        public DesktopTopology(IEnumerable<DisplayMonitor> monitors)
        {
            if (monitors == null) throw new ArgumentNullException("monitors");
            var list = monitors.ToList();
            if (list.Count == 0) throw new ArgumentException("Nenhum monitor ativo.", "monitors");

            PixelRect union = PixelRect.Empty;
            foreach (var m in list) union = union.Union(m.Bounds);

            _monitors = new ReadOnlyCollection<DisplayMonitor>(list);
            _virtualBounds = union;
        }

        public IList<DisplayMonitor> Monitors { get { return _monitors; } }

        /// <summary>União de rcMonitor de todos os monitores ativos.</summary>
        public PixelRect VirtualBounds { get { return _virtualBounds; } }

        public DisplayMonitor Primary
        {
            get { return _monitors.FirstOrDefault(m => m.IsPrimary); }
        }

        public PixelPoint GlobalToBitmap(PixelPoint global)
        {
            return new PixelPoint(global.X - _virtualBounds.Left, global.Y - _virtualBounds.Top);
        }

        public PixelPoint BitmapToGlobal(PixelPoint bitmap)
        {
            return new PixelPoint(bitmap.X + _virtualBounds.Left, bitmap.Y + _virtualBounds.Top);
        }

        public PixelRect GlobalToBitmap(PixelRect global)
        {
            return global.Offset(-_virtualBounds.Left, -_virtualBounds.Top);
        }

        public PixelRect BitmapToGlobal(PixelRect bitmap)
        {
            return bitmap.Offset(_virtualBounds.Left, _virtualBounds.Top);
        }

        /// <summary>Monitor que contém o ponto global, ou null se o ponto estiver numa lacuna/fora.</summary>
        public DisplayMonitor MonitorAt(PixelPoint global)
        {
            foreach (var m in _monitors)
            {
                if (m.Bounds.Contains(global)) return m;
            }
            return null;
        }

        /// <summary>
        /// Áreas do retângulo virtual que não pertencem a nenhum monitor (layouts desalinhados).
        /// Devem ser preenchidas com preto na imagem final. Coordenadas globais.
        /// </summary>
        public IList<PixelRect> GetUncoveredRects()
        {
            IList<PixelRect> pieces = new List<PixelRect> { _virtualBounds };
            foreach (var m in _monitors)
            {
                var next = new List<PixelRect>();
                foreach (var piece in pieces) next.AddRange(piece.Subtract(m.Bounds));
                pieces = next;
                if (pieces.Count == 0) break;
            }
            return pieces;
        }
    }
}
