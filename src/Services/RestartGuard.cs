using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Empêche le PC de redémarrer pendant une installation :
    /// - toutes les secondes, annule un redémarrage programmé par un installateur (comme « shutdown /a ») ;
    /// - la fenêtre de l'app refuse les demandes de redémarrage (MainWindow) et Windows affiche la raison
    ///   « Installation des mises à jour en cours » au lieu de couper.
    /// Un redémarrage forcé sans délai ne peut pas être bloqué par une appli : c'est rare (certains pilotes).
    /// </summary>
    public static class RestartGuard
    {
        static Timer _timer;
        static int _aborted;

        /// <summary>Nombre de redémarrages annulés depuis Start().</summary>
        public static int Aborted { get { return _aborted; } }

        public static void Start()
        {
            _aborted = 0;
            EnablePrivilege();
            if (_timer == null) _timer = new Timer(_ => TryAbort(), null, 0, 1000);
            Log.Write("Protection contre les redémarrages : activée");
        }

        public static void Stop()
        {
            if (_timer != null)
            {
                _timer.Dispose();
                _timer = null;
            }
            TryAbort();
            Log.Write("Protection contre les redémarrages : désactivée" + (_aborted > 0 ? " (" + _aborted + " redémarrage(s) annulé(s))" : ""));
        }

        static void TryAbort()
        {
            try
            {
                if (AbortSystemShutdown(null))
                {
                    Interlocked.Increment(ref _aborted);
                    Log.Write("Un redémarrage demandé pendant l'installation a été annulé");
                }
            }
            catch { }
        }

        // ── Win32 ──

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct TokenPrivileges
        {
            public int Count;
            public long Luid;
            public int Attributes;
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool AbortSystemShutdown(string machineName);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool LookupPrivilegeValue(string system, string name, out long luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges state, int length, IntPtr previous, IntPtr returnLength);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool ShutdownBlockReasonCreate(IntPtr hwnd, string reason);

        [DllImport("user32.dll")]
        static extern bool ShutdownBlockReasonDestroy(IntPtr hwnd);

        /// <summary>Le droit « arrêter le système » est nécessaire pour annuler un redémarrage.</summary>
        static void EnablePrivilege()
        {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out token)) return;   // ADJUST_PRIVILEGES | QUERY
            try
            {
                var tp = new TokenPrivileges { Count = 1, Attributes = 0x2 };                   // SE_PRIVILEGE_ENABLED
                if (LookupPrivilegeValue(null, "SeShutdownPrivilege", out tp.Luid))
                    AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally
            {
                CloseHandle(token);
            }
        }

        /// <summary>Message affiché par Windows si quelqu'un essaie de redémarrer pendant l'installation.</summary>
        public static void BlockWindow(IntPtr hwnd, bool block)
        {
            try
            {
                if (block) ShutdownBlockReasonCreate(hwnd, L.T("Installation des mises à jour en cours. Attendez la fin avant de redémarrer."));
                else ShutdownBlockReasonDestroy(hwnd);
            }
            catch (Win32Exception) { }
        }
    }
}
