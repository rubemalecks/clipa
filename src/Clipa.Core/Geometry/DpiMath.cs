using System;

namespace Clipa.Core.Geometry
{
    /// <summary>
    /// Conversões entre pixels físicos e DIPs (1 DIP = 1/96 pol). Usar sempre o DPI do
    /// monitor/janela em questão, nunca um fator global.
    /// </summary>
    public static class DpiMath
    {
        public const int DefaultDpi = 96;

        public static double PhysicalToDip(int physical, int dpi)
        {
            Validate(dpi);
            return physical * (double)DefaultDpi / dpi;
        }

        public static int DipToPhysical(double dip, int dpi)
        {
            Validate(dpi);
            return (int)Math.Round(dip * dpi / DefaultDpi, MidpointRounding.AwayFromZero);
        }

        public static int ScalePercent(int dpi)
        {
            Validate(dpi);
            return (int)Math.Round(dpi * 100.0 / DefaultDpi, MidpointRounding.AwayFromZero);
        }

        private static void Validate(int dpi)
        {
            if (dpi <= 0) throw new ArgumentOutOfRangeException("dpi", "DPI deve ser positivo.");
        }
    }
}
