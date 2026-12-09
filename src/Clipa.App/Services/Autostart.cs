using System;
using System.Windows.Forms;
using Microsoft.Win32;
using Clipa.Core.Logging;

namespace Clipa.App.Services
{
    /// <summary>
    /// Início com o Windows por usuário (HKCU\...\Run), sem privilégios de administrador.
    /// O Clipa inicia só na bandeja, sem abrir janelas.
    /// </summary>
    internal static class Autostart
    {
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string ValueName = "Clipa";

        public static string CommandFor(string exePath)
        {
            return "\"" + exePath + "\" --startup";
        }

        public static bool IsEnabled
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    return k != null && k.GetValue(ValueName) is string;
                }
            }
        }

        public static void Set(bool enabled)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) k.SetValue(ValueName, CommandFor(Application.ExecutablePath), RegistryValueKind.String);
                else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName, false);
            }
            Log.Info("Iniciar com o Windows: {0}", enabled ? "ativado" : "desativado");
        }
    }
}
