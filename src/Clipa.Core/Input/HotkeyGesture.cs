using System;
using System.Collections.Generic;
using System.Globalization;

namespace Clipa.Core.Input
{
    /// <summary>Modificadores com os mesmos valores de MOD_* do Win32.</summary>
    [Flags]
    public enum HotkeyModifiers
    {
        None = 0,
        Alt = 0x1,
        Control = 0x2,
        Shift = 0x4,
        Win = 0x8
    }

    /// <summary>Combinação de atalho global: modificadores + virtual-key code.</summary>
    public sealed class HotkeyGesture
    {
        public const int VkSnapshot = 0x2C;
        public const int VkF1 = 0x70;

        public static readonly HotkeyGesture PrintScreen = new HotkeyGesture(HotkeyModifiers.None, VkSnapshot);
        public static readonly HotkeyGesture ShiftPrintScreen = new HotkeyGesture(HotkeyModifiers.Shift, VkSnapshot);
        public static readonly HotkeyGesture CtrlShiftF9 = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, VkF1 + 8);

        public HotkeyGesture(HotkeyModifiers modifiers, int virtualKey)
        {
            if (virtualKey <= 0 || virtualKey > 0xFE) throw new ArgumentOutOfRangeException("virtualKey");
            Modifiers = modifiers;
            VirtualKey = virtualKey;
        }

        public HotkeyModifiers Modifiers { get; private set; }
        public int VirtualKey { get; private set; }

        public override string ToString()
        {
            var parts = new List<string>();
            if ((Modifiers & HotkeyModifiers.Control) != 0) parts.Add("Ctrl");
            if ((Modifiers & HotkeyModifiers.Alt) != 0) parts.Add("Alt");
            if ((Modifiers & HotkeyModifiers.Shift) != 0) parts.Add("Shift");
            if ((Modifiers & HotkeyModifiers.Win) != 0) parts.Add("Win");
            parts.Add(KeyName(VirtualKey));
            return string.Join("+", parts);
        }

        public static string KeyName(int vk)
        {
            if (vk == VkSnapshot) return "Print Screen";
            if (vk >= VkF1 && vk <= VkF1 + 23) return "F" + (vk - VkF1 + 1).ToString(CultureInfo.InvariantCulture);
            if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
            return "VK 0x" + vk.ToString("X2", CultureInfo.InvariantCulture);
        }
    }
}
