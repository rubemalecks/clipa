using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Clipa.Core.Contracts;
using Clipa.Core.Input;
using Clipa.Core.Logging;
using Clipa.Windows.Interop;

namespace Clipa.Windows.Hotkeys
{
    /// <summary>
    /// Atalhos globais com RegisterHotKey em uma janela somente-mensagens (HWND_MESSAGE).
    /// Deve ser criado e usado na thread STA da UI. Nenhum hook de teclado é instalado.
    /// </summary>
    public sealed class HotkeyService : IHotkeyService
    {
        private readonly MessageWindow _window;
        private readonly Dictionary<int, HotkeyGesture> _active = new Dictionary<int, HotkeyGesture>();
        private readonly List<HotkeyRegistration> _registrations = new List<HotkeyRegistration>();
        private bool _disposed;

        public HotkeyService()
        {
            _window = new MessageWindow(this);
        }

        public event EventHandler<HotkeyPressedEventArgs> HotkeyPressed;

        public IList<HotkeyRegistration> Registrations
        {
            get { return _registrations.AsReadOnly(); }
        }

        public HotkeyRegistration Register(int id, HotkeyGesture gesture)
        {
            if (gesture == null) throw new ArgumentNullException("gesture");
            if (_disposed) throw new ObjectDisposedException("HotkeyService");
            if (_active.ContainsKey(id)) Unregister(id);

            uint mods = (uint)gesture.Modifiers | NativeMethods.MOD_NOREPEAT;
            bool ok = NativeMethods.RegisterHotKey(_window.Handle, id, mods, (uint)gesture.VirtualKey);
            int error = ok ? 0 : Marshal.GetLastWin32Error();

            var reg = new HotkeyRegistration(id, gesture, ok, error, ok ? null : DescribeError(error));
            _registrations.RemoveAll(r => r.Id == id);
            _registrations.Add(reg);

            if (ok)
            {
                _active[id] = gesture;
                Log.Info("[atalho] registrado: {0} (id={1})", gesture, id);
            }
            else
            {
                Log.Warn("[atalho] falha ao registrar {0} (id={1}): erro Win32 {2} - {3}", gesture, id, error, reg.ErrorMessage);
            }
            return reg;
        }

        public void Unregister(int id)
        {
            HotkeyGesture gesture;
            if (!_active.TryGetValue(id, out gesture)) return;
            if (!NativeMethods.UnregisterHotKey(_window.Handle, id))
                Log.Warn("[atalho] UnregisterHotKey({0}) falhou: erro {1}", id, Marshal.GetLastWin32Error());
            _active.Remove(id);
            Log.Info("[atalho] removido: {0} (id={1})", gesture, id);
        }

        public void Dispose()
        {
            if (_disposed) return;
            foreach (int id in new List<int>(_active.Keys)) Unregister(id);
            _window.DestroyHandle();
            _disposed = true;
        }

        private void OnHotkey(int id)
        {
            HotkeyGesture gesture;
            if (!_active.TryGetValue(id, out gesture)) return;
            Log.Info("[atalho] WM_HOTKEY recebido: {0} (id={1})", gesture, id);
            var handler = HotkeyPressed;
            if (handler != null) handler(this, new HotkeyPressedEventArgs(id, gesture));
        }

        private static string DescribeError(int error)
        {
            if (error == NativeMethods.ERROR_HOTKEY_ALREADY_REGISTERED)
                return "Atalho já está em uso por outro programa ou pelo Windows.";
            return new Win32Exception(error).Message;
        }

        private sealed class MessageWindow : NativeWindow
        {
            private readonly HotkeyService _owner;

            public MessageWindow(HotkeyService owner)
            {
                _owner = owner;
                var cp = new CreateParams();
                cp.Caption = "Clipa.HotkeySink";
                cp.Parent = NativeMethods.HWND_MESSAGE;
                CreateHandle(cp);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == NativeMethods.WM_HOTKEY)
                {
                    _owner.OnHotkey(m.WParam.ToInt32());
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
