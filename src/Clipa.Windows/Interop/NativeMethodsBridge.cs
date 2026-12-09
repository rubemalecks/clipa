using System;

namespace Clipa.Windows.Interop
{
    /// <summary>Pequena fachada pública para as chamadas Win32 de que a camada de UI precisa.</summary>
    public static class NativeMethodsBridge
    {
        public static void DestroyIcon(IntPtr hIcon)
        {
            if (hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(hIcon);
        }

        public static void DeleteObject(IntPtr hObject)
        {
            if (hObject != IntPtr.Zero) NativeMethods.DeleteObject(hObject);
        }
    }
}
