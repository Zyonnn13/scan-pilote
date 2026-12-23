using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Installation de l'app pour le compte de l'utilisateur (sans droits administrateur), comme Discord ou VS Code :
    /// l'exe est copié dans %LOCALAPPDATA%\Programs\Scan Pilotes, avec des raccourcis (menu Démarrer, Bureau)
    /// et une entrée dans Paramètres → Applications, dont le bouton « Désinstaller » lance « ScanPilotes.exe --desinstaller ».
    ///
    /// L'app s'appelait « Scan Pilotes » avant la 2.0. Seul le nom visible a changé : le dossier, l'exe installé,
    /// le registre (Software\ScanPilotes) et les tâches planifiées gardent l'ancien nom. Les changer ferait perdre
    /// leurs réglages, leur rappel et leur mise à jour automatique aux personnes qui ont déjà l'app.
    /// </summary>
    public static class Installation
    {
        /// <summary>Le nom visible de l'app.</summary>
        public const string AppName = "PC Tiptop";
        public const string ArgUninstall = "--desinstaller";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ScanPilotes";
        const string ShortcutName = AppName + ".lnk";
        const string OldShortcutName = "Scan Pilotes.lnk";

        public static string InstallDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "Programs", "Scan Pilotes");
            }
        }

        public static string InstalledExe
        {
            get { return Path.Combine(InstallDir, "ScanPilotes.exe"); }
        }

        static string StartMenuShortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName); }
        }

        static string DesktopShortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName); }
        }

        /// <summary>Vrai si l'app a un raccourci sur le Bureau (sous son nom actuel ou l'ancien).</summary>
        public static bool HasDesktopShortcut
        {
            get { return File.Exists(DesktopShortcut) || File.Exists(OldShortcut(DesktopShortcut)); }
        }

        static string OldShortcut(string shortcut)
        {
            return Path.Combine(Path.GetDirectoryName(shortcut), OldShortcutName);
        }

        /// <summary>
        /// Donne le nouveau nom à un raccourci « Scan Pilotes » (version 1.8 et avant). Sans ancien raccourci, ne fait rien :
        /// un raccourci supprimé par la personne ne revient pas.
        /// </summary>
        internal static void RenameShortcut(string shortcut)
        {
            string old = OldShortcut(shortcut);
            try
            {
                if (!File.Exists(old)) return;
                if (File.Exists(shortcut)) File.Delete(old);
                else File.Move(old, shortcut);
            }
            catch (Exception ex)
            {
                Log.Error("nouveau nom du raccourci " + old, ex);
            }
        }

        public static bool IsInstalled
        {
            get { return File.Exists(InstalledExe); }
        }

        /// <summary>Vrai si l'app lancée est la version installée.</summary>
        public static bool IsRunningInstalled
        {
            get { return SamePath(Application.ExecutablePath, InstalledExe); }
        }

        /// <summary>
        /// Vrai s'il n'y a rien à installer : la version installée est identique au fichier lancé, ou plus récente.
        /// </summary>
        public static bool IsSameAsInstalled()
        {
            Version installed = InstalledVersion;
            if (installed == null) return false;
            if (AppUpdate.IsNewer(installed, AppUpdate.Current)) return true;
            if (AppUpdate.IsNewer(AppUpdate.Current, installed)) return false;
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] a, b;
                    using (FileStream f = File.OpenRead(Application.ExecutablePath)) a = sha.ComputeHash(f);
                    using (FileStream f = File.OpenRead(InstalledExe)) b = sha.ComputeHash(f);
                    return Convert.ToBase64String(a) == Convert.ToBase64String(b);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Version de l'app installée, ou null.</summary>
        public static Version InstalledVersion
        {
            get
            {
                try
                {
                    if (!IsInstalled) return null;
                    Version v;
                    return Version.TryParse(FileVersionInfo.GetVersionInfo(InstalledExe).FileVersion, out v) ? v : null;
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Installe (ou met à jour) l'app. « progress » reçoit le texte de l'étape et l'avancement (0 à 1).
        /// Lève une exception si la copie de l'exe échoue.
        /// </summary>
        public static void Install(bool desktopShortcut, bool weeklyReminder, Action<string, float> progress)
        {
            Log.Write("Installation de PC Tiptop " + AppUpdate.Current + " dans " + InstallDir);
            bool fresh = InstalledVersion == null;
            progress(L.T("Copie de PC Tiptop…"), 0.15f);
            Directory.CreateDirectory(InstallDir);
            string source = Application.ExecutablePath;
            if (!SamePath(source, InstalledExe))
            {
                // Si l'ancienne version est ouverte, Windows permet de la renommer mais pas de l'écraser.
                string old = InstalledExe + ".ancien";
                if (File.Exists(InstalledExe))
                {
                    try { if (File.Exists(old)) File.Delete(old); }
                    catch { }
                    try { File.Move(InstalledExe, old); }
                    catch { }
                }
                File.Copy(source, InstalledExe, true);
            }

            progress(L.T("Création des raccourcis…"), 0.5f);
            RenameShortcut(StartMenuShortcut);
            RenameShortcut(DesktopShortcut);
            CreateShortcut(StartMenuShortcut);
            if (desktopShortcut) CreateShortcut(DesktopShortcut);
            else DeleteFile(DesktopShortcut);

            progress(L.T("Ajout dans les applications de Windows…"), 0.8f);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
                foreach (KeyValuePair<string, object> v in UninstallValues(InstalledExe, AppUpdate.Current, DateTime.Today, ExeSizeKb()))
                    k.SetValue(v.Key, v.Value, v.Value is int ? RegistryValueKind.DWord : RegistryValueKind.String);

            // Le rappel lance désormais la version installée (la tâche est recréée avec ce chemin).
            progress(L.T("Réglage du rappel hebdomadaire…"), 0.9f);
            if (weeklyReminder) Reminder.Enable();
            else if (Reminder.IsEnabled()) Reminder.Disable();

            // L'ancienne copie du rappel (versions 1.2 et avant, dans %LOCALAPPDATA%\ScanPilotes) n'est plus utile.
            DeleteFile(Path.Combine(Log.Folder, "ScanPilotes.exe"));
            // Nouvelle installation : pas de « Quoi de neuf » à la première ouverture.
            if (fresh && Settings.LastSeenVersion == null) WhatsNew.MarkSeen();
            progress(L.T("Terminé"), 1f);
            Log.Write("Installation terminée");
        }

        /// <summary>Valeurs de l'entrée de Paramètres → Applications.</summary>
        internal static Dictionary<string, object> UninstallValues(string exe, Version version, DateTime date, int sizeKb)
        {
            string quoted = "\"" + exe + "\"";
            var values = new Dictionary<string, object>();
            values["DisplayName"] = AppName;
            values["DisplayVersion"] = version.ToString(3);
            values["Publisher"] = AppName;
            values["DisplayIcon"] = exe + ",0";
            values["InstallLocation"] = Path.GetDirectoryName(exe);
            values["InstallDate"] = date.ToString("yyyyMMdd");
            values["UninstallString"] = quoted + " " + ArgUninstall;
            values["QuietUninstallString"] = quoted + " " + ArgUninstall + " --silencieux";
            values["EstimatedSize"] = sizeKb;
            values["NoModify"] = 1;
            values["NoRepair"] = 1;
            return values;
        }

        /// <summary>
        /// Désinstalle tout sauf les fichiers : rappel, raccourcis, entrée de Windows, réglages.
        /// Les fichiers sont supprimés par DeleteFilesAfterExit.
        /// </summary>
        public static void Uninstall()
        {
            Log.Write("Désinstallation de PC Tiptop");
            ScanPilotes.Ui.TrayApp.Stop();
            try { Reminder.Disable(); }
            catch { }
            // Le mode « tout seul » a une tâche et une copie dans Program Files : il faut les droits pour les enlever.
            if (AutoMode.IsEnabled)
            {
                try
                {
                    if (Program.IsAdmin) AutoMode.Disable();
                    else AutoMode.SetElevated(false);
                }
                catch { }
            }
            DeleteFile(StartMenuShortcut);
            DeleteFile(DesktopShortcut);
            DeleteFile(OldShortcut(StartMenuShortcut));
            DeleteFile(OldShortcut(DesktopShortcut));
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\ScanPilotes", false); }
            catch { }
        }

        /// <summary>
        /// Supprime le dossier de l'app et celui du journal quelques secondes après la fermeture
        /// (à appeler juste avant de quitter : un exe lancé ne peut pas se supprimer lui-même).
        /// </summary>
        public static void DeleteFilesAfterExit()
        {
            string script = "/c timeout /t 3 /nobreak >nul"
                + " & rmdir /s /q \"" + InstallDir + "\""
                + " & rmdir /s /q \"" + Log.Folder + "\"";
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), script);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
        }

        static void CreateShortcut(string link)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut = shell.CreateShortcut(link);
                shortcut.TargetPath = InstalledExe;
                shortcut.WorkingDirectory = InstallDir;
                shortcut.Description = L.T("Vérifie et installe les mises à jour du PC");
                shortcut.Save();
            }
            catch (Exception ex)
            {
                Log.Error("raccourci " + link, ex);
            }
        }

        static int ExeSizeKb()
        {
            try { return (int)(new FileInfo(InstalledExe).Length / 1024); }
            catch { return 0; }
        }

        static void DeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }

        static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Supprime l'ancienne version renommée lors d'une mise à jour.</summary>
        public static void CleanupOld()
        {
            DeleteFile(InstalledExe + ".ancien");
        }

        /// <summary>
        /// Version installée lancée : remet à jour le nom et le numéro affichés dans Paramètres → Applications
        /// (après une mise à jour automatique depuis GitHub, l'exe change mais pas l'entrée de Windows).
        /// </summary>
        public static void RefreshEntry()
        {
            // (Reminder.InstalledExe : aussi l'app utilisée sans installation, qui a un raccourci dans le menu Démarrer.)
            if (SamePath(Application.ExecutablePath, Reminder.InstalledExe))
            {
                RenameShortcut(StartMenuShortcut);
                RenameShortcut(DesktopShortcut);
            }
            if (!IsRunningInstalled) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UninstallKey, true))
                {
                    if (k == null) return;
                    string current = AppUpdate.Current.ToString(3);
                    if (k.GetValue("DisplayVersion") as string == current && k.GetValue("DisplayName") as string == AppName) return;
                    k.SetValue("DisplayName", AppName);
                    k.SetValue("Publisher", AppName);
                    k.SetValue("DisplayVersion", current);
                    k.SetValue("EstimatedSize", ExeSizeKb(), RegistryValueKind.DWord);
                    Log.Write("Entrée de Windows mise à jour : version " + current);
                }
            }
            catch (Exception ex)
            {
                Log.Error("mise à jour de l'entrée de Windows", ex);
            }
        }
    }
}
