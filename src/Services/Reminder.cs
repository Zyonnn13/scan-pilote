using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Rappel automatique : une tâche planifiée Windows lance « ScanPilotes.exe --rappel » chaque samedi midi
    /// (ou dès que le PC est allumé si c'était éteint). L'analyse se fait en silence, et une notification
    /// s'affiche seulement s'il y a des mises à jour. L'exe est copié dans %LOCALAPPDATA%\ScanPilotes
    /// pour que le rappel marche même si l'original est supprimé du dossier Téléchargements.
    /// </summary>
    public static class Reminder
    {
        public const string TaskName = "Scan Pilotes - rappel";
        const string RegistryPath = @"Software\ScanPilotes";

        /// <summary>
        /// L'exe que lance la tâche : la version installée, ou (si l'app est utilisée sans installation)
        /// une copie dans %LOCALAPPDATA%\ScanPilotes, pour que le rappel marche même si le fichier reçu est supprimé.
        /// </summary>
        public static string InstalledExe
        {
            get { return Installation.IsInstalled ? Installation.InstalledExe : Path.Combine(Log.Folder, "ScanPilotes.exe"); }
        }

        public static bool IsEnabled()
        {
            return RunSchtasks("/Query /TN \"" + TaskName + "\"") == 0;
        }

        /// <summary>Vrai si l'utilisateur a déjà choisi (activé ou désactivé) au moins une fois.</summary>
        public static bool WasChosen()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                    return k != null && k.GetValue("RappelChoisi") != null;
            }
            catch
            {
                return false;
            }
        }

        static void MarkChosen()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue("RappelChoisi", 1);
            }
            catch { }
        }

        public static bool Enable()
        {
            try
            {
                Directory.CreateDirectory(Log.Folder);
                if (!Installation.IsInstalled)
                {
                    string source = Application.ExecutablePath;
                    if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase))
                        File.Copy(source, InstalledExe, true);
                    CreateStartMenuShortcut();
                }

                string xml = Path.Combine(Path.GetTempPath(), "scanpilotes-tache.xml");
                File.WriteAllText(xml, TaskXml(InstalledExe, DateTime.Now), Encoding.Unicode);
                int code = RunSchtasks("/Create /F /TN \"" + TaskName + "\" /XML \"" + xml + "\"");
                try { File.Delete(xml); }
                catch { }

                MarkChosen();
                Log.Write("Rappel hebdomadaire : " + (code == 0 ? "activé" : "échec de schtasks (code " + code + ")"));
                return code == 0;
            }
            catch (Exception ex)
            {
                Log.Error("activation du rappel", ex);
                return false;
            }
        }

        public static void Disable()
        {
            int code = RunSchtasks("/Delete /F /TN \"" + TaskName + "\"");
            MarkChosen();
            Log.Write("Rappel hebdomadaire : désactivé (code " + code + ")");
        }

        /// <summary>Définition de la tâche planifiée : chaque semaine au jour et à l'heure choisis (samedi midi par défaut), sans droits administrateur.</summary>
        internal static string TaskXml(string exe, DateTime now)
        {
            return TaskXml(exe, now, "--rappel", false, Settings.ScheduleDay, Settings.ScheduleHour, 0);
        }

        internal static string TaskXml(string exe, DateTime now, string arguments, bool highest, int hour, int minute)
        {
            return TaskXml(exe, now, arguments, highest, DayOfWeek.Saturday, hour, minute);
        }

        /// <summary>
        /// Tâche de la semaine : « highest » = avec les droits administrateur (mode « tout seul »), sinon sans.
        /// </summary>
        internal static string TaskXml(string exe, DateTime now, string arguments, bool highest, DayOfWeek day, int hour, int minute)
        {
            DateTime start = now.Date.AddHours(hour).AddMinutes(minute);
            while (start.DayOfWeek != day || start <= now) start = start.AddDays(1);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n"
                + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n"
                + "  <RegistrationInfo><Description>" + (highest
                    ? L.T("Installe chaque semaine les mises à jour du PC (Scan Pilotes, mode automatique).")
                    : L.T("Vérifie chaque semaine si le PC a des mises à jour à faire (Scan Pilotes).")) + "</Description></RegistrationInfo>\r\n"
                + "  <Triggers><CalendarTrigger><StartBoundary>" + start.ToString("yyyy-MM-dd'T'HH:mm:ss") + "</StartBoundary>"
                + "<ScheduleByWeek><DaysOfWeek><" + day + " /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger></Triggers>\r\n"
                + "  <Principals><Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>" + (highest ? "HighestAvailable" : "LeastPrivilege") + "</RunLevel></Principal></Principals>\r\n"
                + "  <Settings><StartWhenAvailable>true</StartWhenAvailable><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
                + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable>"
                + "<ExecutionTimeLimit>" + (highest ? "PT8H" : "PT3H") + "</ExecutionTimeLimit><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy></Settings>\r\n"
                + "  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>" + SecurityElement.Escape(arguments) + "</Arguments></Exec></Actions>\r\n"
                + "</Task>\r\n";
        }

        static void CreateStartMenuShortcut()
        {
            try
            {
                string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string link = Path.Combine(programs, "Scan Pilotes.lnk");
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut = shell.CreateShortcut(link);
                shortcut.TargetPath = InstalledExe;
                shortcut.WorkingDirectory = Log.Folder;
                shortcut.Description = L.T("Vérifie et installe les mises à jour du PC");
                shortcut.Save();
            }
            catch (Exception ex)
            {
                Log.Error("raccourci du menu Démarrer", ex);
            }
        }

        static int RunSchtasks(string args)
        {
            // Dans l'app relancée en administrateur, la tâche est créée sans les droits admin :
            // sinon elle ne pourrait plus être désactivée depuis l'app lancée normalement.
            if (Program.IsAdmin)
            {
                bool timedOut;
                int? code = Unelevated.Run("\"" + Path.Combine(Environment.SystemDirectory, "schtasks.exe") + "\" " + args,
                                           TimeSpan.FromSeconds(30), out timedOut);
                if (code == 0) return 0;
                Log.Write("schtasks sans droits admin : " + (code.HasValue ? "code " + code : "impossible") + ", nouvel essai avec les droits");
            }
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
    }
}
