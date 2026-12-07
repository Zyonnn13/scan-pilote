using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Mode « tout seul » : chaque samedi, une tâche planifiée lance « ScanPilotes.exe --auto » avec les droits
    /// administrateur, qui installe les mises à jour sans rien demander et affiche un bilan.
    ///
    /// Sécurité : une tâche avec les droits administrateur ne doit jamais lancer un exe modifiable sans ces droits
    /// (sinon n'importe quel programme pourrait le remplacer et obtenir les droits). La tâche lance donc une copie
    /// placée dans Program Files, que seul un administrateur peut modifier ; cette copie ne se met à jour qu'avec
    /// une version signée téléchargée depuis GitHub (AppUpdate).
    /// Activer ou désactiver le mode demande donc les droits administrateur (option --mode-auto oui|non).
    /// </summary>
    public static class AutoMode
    {
        public const string TaskName = "Scan Pilotes - automatique";
        public const string ArgSet = "--mode-auto";
        const string RegistryPath = @"Software\ScanPilotes";

        public static string ProtectedDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Scan Pilotes"); }
        }

        public static string ProtectedExe
        {
            get { return Path.Combine(ProtectedDir, "ScanPilotes.exe"); }
        }

        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                        return k != null && Convert.ToInt32(k.GetValue("ModeAutomatique", 0)) == 1;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>À lancer avec les droits administrateur. Renvoie vrai si tout s'est bien passé.</summary>
        public static bool Enable()
        {
            try
            {
                Directory.CreateDirectory(ProtectedDir);
                string source = Application.ExecutablePath;
                if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(ProtectedExe), StringComparison.OrdinalIgnoreCase))
                {
                    string old = ProtectedExe + ".ancien";
                    if (File.Exists(ProtectedExe))
                    {
                        try { if (File.Exists(old)) File.Delete(old); } catch { }
                        try { File.Move(ProtectedExe, old); } catch { }
                    }
                    File.Copy(source, ProtectedExe, true);
                }

                // Dans le dossier protégé, pas dans %TEMP% : entre l'écriture et la lecture par Windows,
                // un programme sans droits administrateur pourrait sinon remplacer la tâche par la sienne.
                string xml = Path.Combine(ProtectedDir, "tache.xml");
                File.WriteAllText(xml, Reminder.TaskXml(ProtectedExe, DateTime.Now, "--auto", true, Settings.ScheduleDay, Settings.ScheduleHour, 0), Encoding.Unicode);
                int code = Schtasks("/Create /F /TN \"" + TaskName + "\" /XML \"" + xml + "\"");
                try { File.Delete(xml); } catch { }
                if (code != 0)
                {
                    Log.Write("Mode automatique : échec de schtasks (code " + code + ")");
                    return false;
                }

                // Le simple rappel devient inutile : le mode automatique prévient lui aussi.
                if (Reminder.IsEnabled()) Reminder.Disable();
                SetFlag(true);
                Log.Write("Mode automatique : activé (" + ProtectedExe + ")");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("activation du mode automatique", ex);
                return false;
            }
        }

        /// <summary>À lancer avec les droits administrateur.</summary>
        public static bool Disable()
        {
            int code = Schtasks("/Delete /F /TN \"" + TaskName + "\"");
            SetFlag(false);
            // La copie protégée est supprimée après la fermeture si elle est en cours d'utilisation.
            try { if (Directory.Exists(ProtectedDir)) Directory.Delete(ProtectedDir, true); }
            catch { }
            Log.Write("Mode automatique : désactivé (code " + code + ")");
            return true;
        }

        static void SetFlag(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue("ModeAutomatique", on ? 1 : 0, RegistryValueKind.DWord);
            }
            catch { }
        }

        static int Schtasks(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(30000);
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Log.Error("schtasks " + args, ex);
                return -1;
            }
        }

        /// <summary>
        /// Depuis l'app lancée normalement : relance en administrateur pour activer ou désactiver le mode,
        /// et attend la fin. Faux si l'utilisateur a refusé ou en cas d'échec.
        /// </summary>
        public static bool SetElevated(bool on)
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, ArgSet + " " + (on ? "oui" : "non"));
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(120000);
                    return p.HasExited && p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                Log.Error("mode automatique (relance en administrateur)", ex);
                return false;
            }
        }
    }
}
