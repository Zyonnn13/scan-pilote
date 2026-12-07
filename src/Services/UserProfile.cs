using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Où l'app enregistre ce qui appartient à la personne (réglages, historique, état du PC…).
    ///
    /// Avec un compte standard, Windows demande le mot de passe d'un administrateur et l'app relancée pour installer
    /// tourne sous CE compte-là : sans ceci, l'historique et l'état du PC iraient dans son profil à lui.
    /// L'app relancée retrouve donc la personne devant l'écran : le compte de l'Explorateur Windows
    /// (fiable : un programme sans droits ne peut pas le changer), et écrit dans son registre et son dossier.
    /// </summary>
    public static class UserProfile
    {
        static string _sid, _localAppData;

        /// <summary>Vrai si l'app agit pour une autre personne que le compte qui la fait tourner.</summary>
        public static bool IsOtherUser
        {
            get { return _sid != null; }
        }

        /// <summary>App relancée en administrateur : agir pour la personne connectée (si c'est un autre compte).</summary>
        public static void UseShellUser()
        {
            try
            {
                string shell = ShellUserSid();
                string current;
                using (WindowsIdentity id = WindowsIdentity.GetCurrent()) current = id.User.Value;
                if (shell == null || shell == current) return;

                string profile = null;
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + shell))
                    if (k != null) profile = k.GetValue("ProfileImagePath") as string;
                using (RegistryKey hive = Registry.Users.OpenSubKey(shell))
                    if (hive == null || string.IsNullOrEmpty(profile)) return;   // profil introuvable : on reste sur ce compte

                _sid = shell;
                _localAppData = Path.Combine(Environment.ExpandEnvironmentVariables(profile), "AppData", "Local");
                Log.Write("Installation pour le compte connecté (" + shell + "), avec les droits d'un autre compte");
            }
            catch (Exception ex)
            {
                Log.Error("compte de la personne connectée", ex);
            }
        }

        /// <summary>Le dossier « AppData\Local » de la personne.</summary>
        public static string LocalAppData
        {
            get { return _localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        }

        /// <summary>Une clé du registre de la personne (comme Registry.CurrentUser.OpenSubKey). Null si absente.</summary>
        public static RegistryKey Open(string path, bool writable = false)
        {
            return _sid == null ? Registry.CurrentUser.OpenSubKey(path, writable)
                                : Registry.Users.OpenSubKey(_sid + "\\" + path, writable);
        }

        /// <summary>Une clé du registre de la personne, créée si besoin (comme Registry.CurrentUser.CreateSubKey).</summary>
        public static RegistryKey Create(string path)
        {
            return _sid == null ? Registry.CurrentUser.CreateSubKey(path)
                                : Registry.Users.CreateSubKey(_sid + "\\" + path);
        }

        [DllImport("user32.dll")]
        static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        const uint ProcessQueryLimitedInformation = 0x1000, TokenQuery = 0x0008;

        /// <summary>Le compte de l'Explorateur Windows (la personne connectée), ou null.</summary>
        static string ShellUserSid()
        {
            IntPtr shell = GetShellWindow();
            if (shell == IntPtr.Zero) return null;
            uint pid;
            GetWindowThreadProcessId(shell, out pid);
            IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                IntPtr token;
                if (!OpenProcessToken(process, TokenQuery, out token)) return null;
                try
                {
                    using (var id = new WindowsIdentity(token)) return id.User.Value;
                }
                finally
                {
                    CloseHandle(token);
                }
            }
            finally
            {
                CloseHandle(process);
            }
        }
    }
}
