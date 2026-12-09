using System;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace ScanPilotes.Wpf
{
    /// <summary>
    /// Les fenêtres de question de Windows (« Oui / Non »), posées au-dessus de la fenêtre WPF.
    /// Ce sont celles de WinForms : elles permettent de choisir le bouton par défaut (« Non » pour les questions risquées).
    /// </summary>
    static class MessageBox
    {
        class Owner : Forms.IWin32Window
        {
            readonly IntPtr _handle;
            public Owner(IntPtr handle) { _handle = handle; }
            public IntPtr Handle { get { return _handle; } }
        }

        public static Forms.DialogResult Show(Window owner, string text, string caption, Forms.MessageBoxButtons buttons,
                                              Forms.MessageBoxIcon icon, Forms.MessageBoxDefaultButton defaultButton = Forms.MessageBoxDefaultButton.Button1)
        {
            IntPtr handle = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
            System.Windows.Input.Mouse.OverrideCursor = null;
            if (handle == IntPtr.Zero) return Forms.MessageBox.Show(text, caption, buttons, icon, defaultButton);
            return Forms.MessageBox.Show(new Owner(handle), text, caption, buttons, icon, defaultButton);
        }
    }
}
