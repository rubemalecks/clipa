using System;
using System.Collections.Generic;
using System.IO;
using Clipa.Core.Export;
using Clipa.Core.Input;

namespace Clipa.Core.Tests
{
    public static class HotkeyGestureTests
    {
        [Test]
        public static void DisplayNames()
        {
            Assert.Equal("Print Screen", HotkeyGesture.PrintScreen.ToString());
            Assert.Equal("Ctrl+Shift+F9", HotkeyGesture.CtrlShiftF9.ToString());
            Assert.Equal(0x78, HotkeyGesture.CtrlShiftF9.VirtualKey);
            Assert.Equal("Ctrl+Alt+A", new HotkeyGesture(HotkeyModifiers.Alt | HotkeyModifiers.Control, 'A').ToString());
        }

        [Test]
        public static void ModifierValues_MatchWin32()
        {
            Assert.Equal(1, (int)HotkeyModifiers.Alt);
            Assert.Equal(2, (int)HotkeyModifiers.Control);
            Assert.Equal(4, (int)HotkeyModifiers.Shift);
            Assert.Equal(8, (int)HotkeyModifiers.Win);
        }
    }

    public static class CaptureFileNamesTests
    {
        private static readonly DateTime Ts = new DateTime(2026, 12, 8, 9, 5, 7, 42);

        [Test]
        public static void BaseName_Format()
        {
            Assert.Equal("Clipa_2026-12-08_09-05-07-042", CaptureFileNames.BuildBaseName(Ts));
        }

        [Test]
        public static void NextAvailable_DoesNotOverwrite()
        {
            string dir = @"C:\capturas";
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                Path.Combine(dir, "Clipa_2026-12-08_09-05-07-042.png"),
                Path.Combine(dir, "Clipa_2026-12-08_09-05-07-042_2.png")
            };
            Assert.Equal(Path.Combine(dir, "Clipa_2026-12-08_09-05-07-042_3.png"),
                CaptureFileNames.NextAvailablePath(dir, Ts, null, "png", existing.Contains));
            Assert.Equal(Path.Combine(dir, "Clipa_2026-12-08_09-05-07-042_pormonitor.png"),
                CaptureFileNames.NextAvailablePath(dir, Ts, "_pormonitor", ".png", existing.Contains));
        }
    }
}
