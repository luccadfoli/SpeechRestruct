using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SpeechRestruct
{
    // Use the native dark scrollbar theme so it participates in Windows painting
    // and desktop composition. Drawing over a window DC is not persistent.
    internal sealed class DarkScrollbars : NativeWindow
    {
        private readonly Control control;
        private bool applying;

        private DarkScrollbars(Control target)
        {
            control = target;
            target.HandleCreated += delegate { AssignHandle(target.Handle); ApplyTheme(); };
            target.HandleDestroyed += delegate { ReleaseHandle(); };
            target.Disposed += delegate { if (Handle != IntPtr.Zero) ReleaseHandle(); };
            if (target.IsHandleCreated) { AssignHandle(target.Handle); ApplyTheme(); }
        }

        internal static void Attach(Control target) { new DarkScrollbars(target); }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg == 0x031A || message.Msg == 0x001A) ApplyTheme();
        }

        private void ApplyTheme()
        {
            if (applying || Handle == IntPtr.Zero || control.IsDisposed) return;
            applying = true;
            try
            {
                SetWindowTheme(Handle, SystemInformation.HighContrast ? null : "DarkMode_Explorer", null);
            }
            finally { applying = false; }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window, string theme, string classes);
    }
}
