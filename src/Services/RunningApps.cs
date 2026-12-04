using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Retrouve les programmes ouverts d'une appli (d'après son dossier d'installation, lu dans
    /// les « Applications installées » de Windows), pour la fermer avant de réessayer sa mise à jour,
    /// ou pour ne pas la mettre à jour pendant qu'on s'en sert (mode « tout seul »).
    /// </summary>
    public static class RunningApps
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        const uint QueryLimitedInformation = 0x1000;

        static readonly string[] UninstallKeys =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        };

        /// <summary>Programmes ouverts de l'appli (liste vide si on ne sait pas la retrouver).</summary>
        public static List<Process> Find(string title)
        {
            var found = new List<Process>();
            List<string> folders = InstallFolders(title);
            if (folders.Count == 0) return found;
            int self = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
            {
                string path = p.Id == self ? null : ImagePath(p.Id);
                if (path != null && folders.Any(f => IsInside(path, f))) found.Add(p);
                else p.Dispose();
            }
            return found;
        }

        /// <summary>Vrai si un programme de l'appli est ouvert.</summary>
        public static bool IsRunning(string title)
        {
            List<Process> list = Find(title);
            foreach (Process p in list) p.Dispose();
            return list.Count > 0;
        }

        /// <summary>
        /// Ferme l'appli : d'abord poliment (comme la croix de la fenêtre), puis de force après quelques secondes.
        /// Vrai si plus rien n'est ouvert.
        /// </summary>
        public static bool Close(string title)
        {
            List<Process> list = Find(title);
            if (list.Count == 0) return true;
            Log.Write("Fermeture de « " + title + " » (" + list.Count + " programme(s)) avant de réessayer");
            foreach (Process p in list)
                try { p.CloseMainWindow(); }
                catch { }
            DateTime end = DateTime.UtcNow.AddSeconds(6);
            foreach (Process p in list)
                try { p.WaitForExit((int)Math.Max(0, (end - DateTime.UtcNow).TotalMilliseconds)); }
                catch { }
            foreach (Process p in list)
            {
                try { if (!p.HasExited) p.Kill(); }
                catch { }
            }
            foreach (Process p in list)
            {
                try { p.WaitForExit(3000); }
                catch { }
                p.Dispose();
            }
            return !IsRunning(title);
        }

        /// <summary>Dossiers d'installation des applis dont le nom correspond (celui affiché par winget).</summary>
        internal static List<string> InstallFolders(string title)
        {
            var folders = new List<string>();
            if (string.IsNullOrWhiteSpace(title)) return folders;
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (string keyPath in UninstallKeys)
                {
                    try
                    {
                        using (RegistryKey key = root.OpenSubKey(keyPath))
                        {
                            if (key == null) continue;
                            foreach (string name in key.GetSubKeyNames())
                                using (RegistryKey app = key.OpenSubKey(name))
                                {
                                    if (app == null || !NameMatches(app.GetValue("DisplayName") as string, title)) continue;
                                    string folder = Folder(app.GetValue("InstallLocation") as string, app.GetValue("DisplayIcon") as string);
                                    if (folder != null && !folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) folders.Add(folder);
                                }
                        }
                    }
                    catch { }
                }
            return folders;
        }

        /// <summary>winget raccourcit parfois les noms longs : un début assez long suffit.</summary>
        internal static bool NameMatches(string displayName, string title)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return false;
            displayName = displayName.Trim();
            title = title.Trim().TrimEnd('…').Trim();
            if (string.Equals(displayName, title, StringComparison.OrdinalIgnoreCase)) return true;
            return title.Length >= 8 && displayName.StartsWith(title, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Dossier d'installation, ou celui de l'icône. Refusé s'il est trop large (Program Files, Windows…) :
        /// on fermerait des programmes qui n'ont rien à voir.
        /// </summary>
        internal static string Folder(string installLocation, string displayIcon)
        {
            string folder = Clean(installLocation);
            if (folder == null && !string.IsNullOrWhiteSpace(displayIcon))
            {
                string icon = displayIcon.Trim().Trim('"');
                int comma = icon.LastIndexOf(',');
                if (comma > 2) icon = icon.Substring(0, comma).Trim('"');
                try { folder = Clean(Path.GetDirectoryName(icon)); }
                catch { folder = null; }
            }
            return folder != null && IsSpecificEnough(folder) ? folder : null;
        }

        static string Clean(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = path.Trim().Trim('"').TrimEnd('\\', '/');
            return path.Length > 3 && Path.IsPathRooted(path) ? path : null;
        }

        internal static bool IsSpecificEnough(string folder)
        {
            string[] broad =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            };
            if (broad.Any(b => !string.IsNullOrEmpty(b) && string.Equals(b.TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase)))
                return false;
            // Au moins « C:\Dossier\Appli » : jamais la racine d'un disque ni un dossier de premier niveau.
            return folder.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Length >= 3;
        }

        static bool IsInside(string path, string folder)
        {
            return path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(QueryLimitedInformation, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally
            {
                CloseHandle(h);
            }
        }
    }
}
