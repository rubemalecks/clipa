using System;
using System.Globalization;

namespace Clipa.Core.Geometry
{
    /// <summary>
    /// Monitor ativo no momento da enumeração. Todas as coordenadas são pixels físicos globais.
    /// </summary>
    public sealed class DisplayMonitor
    {
        public DisplayMonitor(int index, string deviceName, PixelRect bounds, PixelRect workArea,
            bool isPrimary, int dpi)
            : this(index, deviceName, bounds, workArea, isPrimary, dpi, 0, 0, 0, 0)
        {
        }

        public DisplayMonitor(int index, string deviceName, PixelRect bounds, PixelRect workArea,
            bool isPrimary, int dpi, int modeWidth, int modeHeight, int refreshHz, int orientationDegrees)
        {
            if (bounds.IsEmpty) throw new ArgumentException("Monitor com limites vazios.", "bounds");
            Index = index;
            DeviceName = deviceName ?? string.Empty;
            Bounds = bounds;
            WorkArea = workArea;
            IsPrimary = isPrimary;
            Dpi = dpi;
            ModeWidth = modeWidth;
            ModeHeight = modeHeight;
            RefreshHz = refreshHz;
            OrientationDegrees = orientationDegrees;
        }

        /// <summary>Número sequencial (1..N) atribuído pelo Clipa, ordenado da esquerda para a direita.</summary>
        public int Index { get; private set; }
        public string DeviceName { get; private set; }
        /// <summary>rcMonitor: limites completos, inclusive barra de tarefas.</summary>
        public PixelRect Bounds { get; private set; }
        /// <summary>rcWork: área útil (sem barra de tarefas).</summary>
        public PixelRect WorkArea { get; private set; }
        public bool IsPrimary { get; private set; }
        /// <summary>DPI efetivo do monitor (96 = 100%). 0 se desconhecido.</summary>
        public int Dpi { get; private set; }
        /// <summary>Resolução do modo de vídeo atual (DEVMODE), 0 se desconhecida. Usada no diagnóstico.</summary>
        public int ModeWidth { get; private set; }
        public int ModeHeight { get; private set; }
        public int RefreshHz { get; private set; }
        public int OrientationDegrees { get; private set; }

        public int ScalePercent
        {
            get { return Dpi > 0 ? DpiMath.ScalePercent(Dpi) : 0; }
        }

        /// <summary>
        /// Verdadeiro quando rcMonitor coincide com a resolução do modo de vídeo — indica que o
        /// processo está recebendo coordenadas físicas (sem virtualização de DPI).
        /// </summary>
        public bool BoundsMatchVideoMode
        {
            get
            {
                if (ModeWidth <= 0 || ModeHeight <= 0) return true;
                return Bounds.Width == ModeWidth && Bounds.Height == ModeHeight;
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "Monitor {0} {1}{2} bounds={3} dpi={4} ({5}%)",
                Index, DeviceName, IsPrimary ? " [principal]" : string.Empty, Bounds, Dpi, ScalePercent);
        }
    }
}
