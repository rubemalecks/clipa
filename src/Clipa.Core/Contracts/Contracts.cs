using System;
using System.Collections.Generic;
using Clipa.Core.Geometry;
using Clipa.Core.Input;

namespace Clipa.Core.Contracts
{
    /// <summary>Enumeração de monitores em pixels físicos.</summary>
    public interface IDisplayService
    {
        /// <summary>Topologia atual (EnumDisplayMonitors + GetMonitorInfo). Lança exceção se não houver monitor.</summary>
        DesktopTopology GetTopology();

        /// <summary>Retângulo virtual informado por GetSystemMetrics(SM_*VIRTUALSCREEN), para conferência.</summary>
        PixelRect GetSystemVirtualScreen();
    }

    public sealed class HotkeyRegistration
    {
        public HotkeyRegistration(int id, HotkeyGesture gesture, bool success, int win32Error, string errorMessage)
        {
            Id = id;
            Gesture = gesture;
            Success = success;
            Win32Error = win32Error;
            ErrorMessage = errorMessage;
            Timestamp = DateTime.Now;
        }

        public int Id { get; private set; }
        public HotkeyGesture Gesture { get; private set; }
        public bool Success { get; private set; }
        public int Win32Error { get; private set; }
        public string ErrorMessage { get; private set; }
        public DateTime Timestamp { get; private set; }
    }

    public sealed class HotkeyPressedEventArgs : EventArgs
    {
        public HotkeyPressedEventArgs(int id, HotkeyGesture gesture)
        {
            Id = id;
            Gesture = gesture;
        }

        public int Id { get; private set; }
        public HotkeyGesture Gesture { get; private set; }
    }

    /// <summary>Atalhos globais via RegisterHotKey/WM_HOTKEY.</summary>
    public interface IHotkeyService : IDisposable
    {
        event EventHandler<HotkeyPressedEventArgs> HotkeyPressed;
        HotkeyRegistration Register(int id, HotkeyGesture gesture);
        void Unregister(int id);
        IList<HotkeyRegistration> Registrations { get; }
    }
}
