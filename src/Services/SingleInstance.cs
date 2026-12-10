using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Une seule fenêtre Scan Pilotes à la fois (la deuxième montre la première), et une seule installation à la fois
    /// (fenêtre ou mode « tout seul »).
    /// </summary>
    public static class SingleInstance
    {
        /// <summary>L'app se relance elle-même : attendre que l'ancienne fenêtre se ferme.</summary>
        public const string ArgReplace = "--remplace";
        const string WindowName = @"Local\ScanPilotes-fenetre";
        const string InstallName = @"Local\ScanPilotes-installation";
        static Mutex _window;   // gardé jusqu'à la fin du programme

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hwnd, int command);

        /// <summary>Vrai si cette fenêtre est la seule. <paramref name="wait"/> : attendre que l'ancienne se ferme.</summary>
        public static bool TakeWindow(bool wait)
        {
            return Take(WindowName, TimeSpan.FromSeconds(wait ? 15 : 0), out _window);
        }

        /// <summary>Montre la fenêtre déjà ouverte.</summary>
        public static void ShowOther()
        {
            Process self = Process.GetCurrentProcess();
            foreach (Process p in Process.GetProcessesByName(self.ProcessName))
            {
                try
                {
                    IntPtr window = p.MainWindowHandle;
                    if (p.Id == self.Id || p.SessionId != self.SessionId || window == IntPtr.Zero) continue;
                    if (IsIconic(window)) ShowWindow(window, 9);   // SW_RESTORE
                    SetForegroundWindow(window);
                    return;
                }
                catch { }
            }
            MessageBox.Show(L.T("Scan Pilotes est déjà ouvert."), "Scan Pilotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>Vrai si une installation est en cours (dans une autre fenêtre ou en mode « tout seul »).</summary>
        public static bool IsInstalling()
        {
            Mutex m;
            bool free = Take(InstallName, TimeSpan.Zero, out m);
            Release(m);
            return !free;
        }

        /// <summary>Réserve l'installation (en attendant la fin de l'autre). À rendre avec Release, depuis le même thread.</summary>
        public static Mutex TakeInstall()
        {
            Mutex m;
            Take(InstallName, TimeSpan.FromHours(8), out m);
            return m;
        }

        public static void Release(Mutex m)
        {
            if (m == null) return;
            try { m.ReleaseMutex(); }
            catch (ApplicationException) { }
            m.Dispose();
        }

        /// <summary>Vrai si la place est libre (m est alors à nous, ou null si Windows ne sait pas répondre).</summary>
        internal static bool Take(string name, TimeSpan wait, out Mutex m)
        {
            m = null;
            DateTime end = DateTime.UtcNow + wait;
            while (true)
            {
                Mutex mutex = null;
                try
                {
                    mutex = new Mutex(false, name);
                    TimeSpan left = end - DateTime.UtcNow;
                    bool mine;
                    try { mine = mutex.WaitOne(left > TimeSpan.Zero ? left : TimeSpan.Zero); }
                    catch (AbandonedMutexException) { mine = true; }   // l'autre s'est fermé brutalement
                    if (mine) m = mutex;
                    else mutex.Dispose();
                    return mine;
                }
                catch (UnauthorizedAccessException)
                {
                    // Pris par l'app lancée en administrateur : on ne peut pas l'attendre, seulement réessayer.
                    if (DateTime.UtcNow >= end) return false;
                    Thread.Sleep(200);
                }
                catch (Exception ex)
                {
                    Log.Error("une seule fenêtre à la fois", ex);
                    return true;   // dans le doute, ne pas empêcher l'app de marcher
                }
            }
        }
    }
}
