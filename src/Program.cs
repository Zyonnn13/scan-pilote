using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ScanPilotes.Installers;
using ScanPilotes.Scanners;
using ScanPilotes.Services;
using ScanPilotes.Ui;

namespace ScanPilotes
{
    static class Program
    {
        /// <summary>Option interne : l'app relancée en administrateur installe directement le résultat de ce fichier.</summary>
        const string ArgInstallJob = "--installer-analyse";

        /// <summary>
        /// Arguments :
        ///   --rapport [fichier]          analyse sans fenêtre et écrit un rapport texte (n'installe rien)
        ///   --rappel                     analyse en silence et affiche une notification s'il y a des mises à jour
        ///   --installer "filtres" fich.  (test) installe seulement les éléments dont l'ID winget ou le titre contient
        ///                                un des filtres séparés par « ; », et écrit le résultat dans le fichier
        ///   --analyser                   lance l'analyse dès l'ouverture
        ///   --sans-lancement             n'affiche pas l'écran de lancement
        ///   --auto                       mode « tout seul » (tâche du samedi) : installe et affiche un bilan
        ///   --mode-auto oui|non          (administrateur) active ou désactive le mode « tout seul »
        ///   --portable                   utilise ce fichier sans proposer de l'installer
        ///   --demo                       fausse analyse et fausses installations (pour tester les écrans, rien n'est installé)
        ///   --desinstaller [--silencieux] désinstalle l'app (bouton « Désinstaller » de Windows)
        ///   --clair / --sombre           force le mode clair ou sombre (sinon : celui de Windows)
        ///   --icone                      icône près de l'horloge (lancée avec Windows), verte ou orange selon l'état du PC
        ///   --verifier                   analyse sans fenêtre ni notification (lancée une fois par jour par l'icône)
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            Web.Init();
            Demo.Enabled = args.Contains(Demo.Arg);
            ManagedPc.DemoManaged = Demo.Enabled && args.Contains(ManagedPc.DemoArg);
            L.Init();
            if (args.Contains("--anglais")) L.English = true;
            if (args.Contains("--francais")) L.English = false;
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                if (ex != null) Log.Error("erreur inattendue", ex);
            };

            int reportIndex = Array.IndexOf(args, "--rapport");
            if (reportIndex >= 0)
            {
                string path = reportIndex + 1 < args.Length ? args[reportIndex + 1] : Report.DefaultPath();
                ScanResult result = ScanEngine.Run(null);
                File.WriteAllText(path, Report.Build(result), new UTF8Encoding(true));
                return 0;
            }

            if (args.Contains(TrayApp.Arg) && !Demo.Enabled) return TrayApp.Run();
            if (args.Contains(TrayApp.CheckArg) && !Demo.Enabled) return TrayApp.RunCheck();
            if (args.Contains("--rappel")) return RunReminder();
            if (args.Contains("--auto")) return RunAuto();
            int modeIndex = Array.IndexOf(args, AutoMode.ArgSet);
            if (modeIndex >= 0 && modeIndex + 1 < args.Length)
            {
                if (!IsAdmin) return 1;
                return (args[modeIndex + 1] == "oui" ? AutoMode.Enable() : AutoMode.Disable()) ? 0 : 1;
            }

            int startupIndex = Array.IndexOf(args, StartupApps.ArgSet);
            if (startupIndex >= 0 && startupIndex + 1 < args.Length) return IsAdmin ? StartupApps.RunSet(args[startupIndex + 1]) : 1;

            int installIndex = Array.IndexOf(args, "--installer");
            if (installIndex >= 0 && installIndex + 2 < args.Length)
                return RunInstallTest(args[installIndex + 1], args[installIndex + 2]);

            // L'app démarre sans droits administrateur : l'analyse n'en a pas besoin.
            // Elle se relance en administrateur seulement quand on clique sur « Tout mettre à jour ».
            InstallJob.Data job = null;
            int jobIndex = Array.IndexOf(args, ArgInstallJob);
            if (jobIndex >= 0 && jobIndex + 1 < args.Length) job = InstallJob.Load(args[jobIndex + 1]);
            if (job != null)
            {
                // Compte standard : l'app tourne sous le compte de l'administrateur qui a tapé son mot de passe,
                // mais l'historique, l'état du PC et les réglages restent ceux de la personne connectée.
                if (IsAdmin) UserProfile.UseShellUser();
                // Les choix de l'utilisateur qui a cliqué sur « Tout mettre à jour » (pas ceux du compte administrateur).
                L.English = job.English;
                ManagedPc.ClaimedPersonal = job.PersonalPc;
            }

            AppUpdate.CleanupOld();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
            {
                Log.Error("erreur dans la fenêtre", e.Exception);
                MessageBox.Show(L.T("Une erreur inattendue s’est produite. Elle a été notée dans le journal.") + "\n\n" + e.Exception.Message,
                                "Scan Pilotes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            bool? dark = args.Contains("--sombre") ? true : args.Contains("--clair") ? false : job != null ? job.Dark : Settings.ForceDark;
            Theme.Init(dark, null, null, Settings.WindowsAccent);
            Log.Write("Démarrage de Scan Pilotes " + AppUpdate.Current + (IsAdmin ? " (administrateur)" : " (sans droits admin)")
                      + (Demo.Enabled ? " — mode démo" : ""));
            Wpf.MainWindow.Init();
            if (Demo.Enabled)
            {
                Wpf.MainWindow.Run(new Wpf.MainWindow(args.Contains("--analyser")));
                return 0;
            }
            if (job != null && IsAdmin)
            {
                // (On attend que la fenêtre qui nous a lancés se ferme.)
                SingleInstance.TakeWindow(true);
                // Relance pour installer : pas d'écran de lancement, l'installation démarre tout de suite.
                Wpf.MainWindow.Run(new Wpf.MainWindow(job.Scan, new Point(job.Left, job.Top), job.Choices));
                return 0;
            }
            if (args.Contains(Installation.ArgUninstall)) return RunUninstall(args.Contains("--silencieux"));
            Installation.CleanupOld();
            Installation.RefreshEntry();

            // Le fichier reçu n'est pas la version installée : on l'ouvre si c'est la même, sinon l'installateur.
            bool portable = args.Contains("--portable");
            if (!portable && !Installation.IsRunningInstalled)
            {
                if (Installation.IsSameAsInstalled())
                {
                    Log.Write("Version déjà installée : ouverture de " + Installation.InstalledExe);
                    StartInstalled(args);
                    return 0;
                }
                ShowSplash(args);
                using (var installer = new InstallerForm(Installation.InstalledVersion))
                {
                    Application.Run(installer);
                    if (installer.Result == InstallerForm.Choice.None) return 0;
                    if (installer.Result == InstallerForm.Choice.Installed)
                    {
                        if (installer.OpenAfter) StartInstalled(new[] { "--sans-lancement" });
                        return 0;
                    }
                }
                // « Utiliser sans installer » : on continue avec ce fichier.
                if (!OnlyWindow(args)) return 0;
                Wpf.MainWindow.Run(new Wpf.MainWindow(args.Contains("--analyser")));
                return 0;
            }

            if (!OnlyWindow(args)) return 0;
            ShowSplash(args);
            Wpf.MainWindow.Run(new Wpf.MainWindow(args.Contains("--analyser")));
            return 0;
        }

        /// <summary>Vrai si Scan Pilotes n'est pas déjà ouvert ; sinon, montre la fenêtre ouverte.</summary>
        static bool OnlyWindow(string[] args)
        {
            if (SingleInstance.TakeWindow(args.Contains(SingleInstance.ArgReplace))) return true;
            Log.Write("Scan Pilotes est déjà ouvert : sa fenêtre passe devant");
            SingleInstance.ShowOther();
            return false;
        }

        static void ShowSplash(string[] args)
        {
            if (args.Contains("--sans-lancement")) return;
            using (var splash = new SplashForm(AppUpdate.Current)) Application.Run(splash);
        }

        /// <summary>Options d'affichage transmises quand l'app en ouvre une autre copie.</summary>
        static readonly string[] DisplayArgs = { "--clair", "--sombre", "--anglais", "--francais" };

        /// <summary>Ouvre la version installée avec les options d'affichage reçues.</summary>
        static void StartInstalled(string[] args)
        {
            string pass = string.Join(" ", args.Where(a => DisplayArgs.Contains(a) || a == "--analyser" || a == SingleInstance.ArgReplace || a == "--sans-lancement"));
            try { Process.Start(Installation.InstalledExe, pass); }
            catch (Exception ex) { Log.Error("ouverture de la version installée", ex); }
        }

        /// <summary>Désinstallation (bouton « Désinstaller » de Paramètres → Applications).</summary>
        static int RunUninstall(bool silent)
        {
            if (!silent)
            {
                DialogResult answer = MessageBox.Show(
                    L.T("Désinstaller Scan Pilotes de ce PC ?\n\nLe rappel de la semaine, l’icône près de l’horloge, les raccourcis, les réglages et le journal seront aussi supprimés."),
                    "Scan Pilotes", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return 1;
            }
            try
            {
                Installation.Uninstall();
            }
            catch (Exception ex)
            {
                Log.Error("désinstallation", ex);
            }
            if (!silent)
                MessageBox.Show(L.T("Scan Pilotes a été désinstallé."), "Scan Pilotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Installation.DeleteFilesAfterExit();
            return 0;
        }

        public static bool IsAdmin
        {
            get
            {
                try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }

        [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
        static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

        const int TokenElevationTypeClass = 18, TokenElevationTypeDefault = 1;

        /// <summary>
        /// Compte « standard » (pas administrateur) : pour installer, Windows demande le mot de passe
        /// d'un autre compte, pas juste « Oui ». (Un administrateur sans droits élevés a le type « limité ».)
        /// </summary>
        public static bool IsStandardUser
        {
            get
            {
                if (IsAdmin) return false;
                try
                {
                    using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    {
                        int type, size;
                        if (!GetTokenInformation(id.Token, TokenElevationTypeClass, out type, 4, out size)) return false;
                        return type == TokenElevationTypeDefault;
                    }
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Relance l'app en administrateur pour installer le résultat de cette analyse.
        /// Faux si l'utilisateur a refusé (ou si Windows n'a pas pu la relancer).
        /// </summary>
        public static bool RelaunchElevatedToInstall(ScanResult scan, Point location, InstallChoices choices)
        {
            string job = null;
            try
            {
                job = InstallJob.Save(scan, location, Theme.Dark, choices);
                var psi = new ProcessStartInfo(Application.ExecutablePath, ArgInstallJob + " \"" + job + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                Log.Write("Relance en administrateur pour l'installation");
                return true;
            }
            catch (Exception ex)
            {
                if (ex is Win32Exception) Log.Write("Autorisation administrateur refusée");
                else Log.Error("relance en administrateur", ex);
                if (job != null) try { File.Delete(job); } catch { }
                return false;
            }
        }

        /// <summary>Mode rappel (tâche planifiée) : analyse en silence, notification seulement s'il y a du nouveau.</summary>
        static int RunReminder()
        {
            Log.Write("Rappel : analyse en arrière-plan");
            ScanResult result = ScanEngine.Run(null);
            PcState.Save(result);
            int updates = result.AutoItems.Count;
            int todos = result.Points.Count;
            if (updates + todos == 0)
            {
                Log.Write(result.CheckErrors.Count > 0 ? "Rappel : vérification incomplète" : "Rappel : rien à signaler");
                return 0;
            }
            // Pas de notification en plein jeu : on attend qu'il se termine (2 heures au plus).
            if (!GameMode.WaitUntilFree(TimeSpan.FromHours(2), "la notification")) return 0;

            string title = updates > 0
                ? L.Plural(updates, "mise à jour à faire", "mises à jour à faire")
                : L.T("Il reste des choses à faire sur votre PC");
            Log.Write("Rappel : notification (" + updates + " mises à jour, " + todos + " à faire)");
            Notify(title, L.T("Cliquez ici pour mettre votre PC à jour avec Scan Pilotes."), ToolTipIcon.Info,
                   () => Process.Start(Application.ExecutablePath, "--analyser"));
            return 0;
        }

        /// <summary>
        /// Mode « tout seul » (tâche du samedi, avec les droits administrateur) : met à jour la copie protégée
        /// si une version signée existe, analyse, installe tout ce qui est coché par défaut, puis affiche un bilan.
        /// </summary>
        static int RunAuto()
        {
            Log.Write("Mode automatique : début" + (IsAdmin ? "" : " (sans droits admin : simple rappel)"));
            if (!IsAdmin) return RunReminder();
            if (ManagedPc.IsManaged)
            {
                Log.Write("Mode automatique : PC géré par une organisation, pas d’installation (simple rappel)");
                return RunReminder();
            }

            // Portable sur batterie faible : pas d'installation (une coupure au milieu peut tout abîmer), juste le rappel.
            int? battery = Power.OnBattery();
            if (battery.HasValue && battery.Value < Power.WarnPercent)
            {
                Log.Write("Mode automatique : batterie à " + battery.Value + " %, pas d’installation aujourd’hui");
                return RunReminder();
            }

            try
            {
                AppUpdateInfo update = AppUpdate.Check();
                if (update != null) AppUpdate.Apply(update, false);   // servira au prochain samedi
            }
            catch (Exception ex)
            {
                Log.Error("mode automatique : mise à jour de l'app", ex);
            }

            // Un jeu en plein écran : on attend qu'il se termine avant de commencer (2 heures au plus).
            // (1 heure au plus : Windows arrête la tâche au bout de quelques heures, il ne faut pas qu'il la coupe en pleine installation.)
            if (!GameMode.WaitUntilFree(TimeSpan.FromHours(1), "le mode automatique"))
                return 0;

            ScanResult result = ScanEngine.Run(null);
            var sequence = new InstallSequence(result.AutoItems.Where(i => i.Selected), Settings.RestorePoint, Settings.StoreApps);
            List<UpdateItem> items = sequence.Items;
            int todos = result.Points.Count;
            InstallSummary summary = new InstallSummary();
            if (items.Count > 0 && SingleInstance.IsInstalling())
            {
                Log.Write("Mode automatique : une installation est déjà en cours, rien à faire");
                return 0;
            }
            if (items.Count > 0) summary = sequence.Run(i => { }, null, true);   // sans toucher aux applis ouvertes
            PcState.Save(result);
            Log.Write(string.Format("Mode automatique : fin — {0} installée(s), {1} échec(s), {2} ouverte(s) laissée(s) de côté, redémarrage {3}, {4} à faire",
                summary.Succeeded, summary.Failed, summary.Skipped, summary.RebootRequired ? "nécessaire" : "non", todos));
            if (items.Count == 0 && todos == 0) return 0;

            string title, text;
            ToolTipIcon kind = ToolTipIcon.Info;
            if (summary.Succeeded > 0)
                title = L.Plural(summary.Succeeded, "mise à jour installée", "mises à jour installées");
            else if (summary.Failed == 0 && summary.Skipped > 0)
                title = L.Plural(summary.Skipped, "appli à mettre à jour était ouverte", "applis à mettre à jour étaient ouvertes");
            else
                title = (items.Count > 0 ? L.T("Les mises à jour n’ont pas pu s’installer") : L.T("Il reste des choses à faire sur votre PC"));
            if (summary.RebootRequired) text = L.T("Redémarrez votre PC pour terminer.");
            else if (summary.Failed > 0) { text = L.Plural(summary.Failed, "n’a pas pu s’installer.", "n’ont pas pu s’installer.") + " " + L.T("Cliquez pour voir."); kind = ToolTipIcon.Warning; }
            else if (summary.Skipped > 0) text = L.T("Elles seront mises à jour la prochaine fois. Cliquez pour le faire maintenant.");
            else if (todos > 0 || result.AutoItems.Any(i => !i.Selected)) text = L.T("Il reste des choses à faire vous-même. Cliquez pour voir.");
            else if (result.CheckErrors.Count > 0) text = L.T("Certaines vérifications n’ont pas pu se faire.");
            else text = L.T("Votre PC est à jour.");

            // Le clic ouvre l'app installée sans les droits administrateur (via l'Explorateur).
            string app = Installation.IsInstalled ? Installation.InstalledExe : Reminder.InstalledExe;
            Notify(title, text, kind, () => Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + app + "\""));
            return 0;
        }

        /// <summary>Notification Windows (bulle + icône dans la zone de notification pendant 2 heures).</summary>
        static void Notify(string title, string text, ToolTipIcon kind, Action onClick)
        {
            Application.EnableVisualStyles();
            using (var icon = new NotifyIcon())
            {
                try
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanPilotes.app.ico"))
                        icon.Icon = s != null ? new Icon(s) : SystemIcons.Information;
                }
                catch
                {
                    icon.Icon = SystemIcons.Information;
                }
                icon.Text = "Scan Pilotes";
                icon.BalloonTipTitle = title;
                icon.BalloonTipText = text;
                icon.BalloonTipIcon = kind;
                EventHandler open = (s, e) =>
                {
                    try { onClick(); }
                    catch (Exception ex) { Log.Error("ouverture depuis la notification", ex); }
                    Application.Exit();
                };
                icon.BalloonTipClicked += open;
                icon.Click += open;
                icon.Visible = true;
                icon.ShowBalloonTip(30000);

                // L'icône reste 2 heures dans la zone de notification, au cas où la notification a été manquée.
                var timer = new System.Windows.Forms.Timer();
                timer.Interval = 2 * 60 * 60 * 1000;
                timer.Tick += (s, e) => Application.Exit();
                timer.Start();
                Application.Run();
                icon.Visible = false;
            }
        }

        /// <summary>Mode test : installe seulement quelques éléments choisis et écrit le résultat.</summary>
        static int RunInstallTest(string filters, string outPath)
        {
            var lines = new List<string>();
            lines.Add("Test d'installation – " + DateTime.Now + (IsAdmin ? " (administrateur)" : " (SANS droits admin)"));
            ScanResult result = ScanEngine.Run(null);
            string[] parts = filters.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            List<UpdateItem> items = result.AutoItems.Where(i => parts.Any(f =>
                (i.WingetId != null && i.WingetId.Equals(f, StringComparison.OrdinalIgnoreCase)) ||
                i.Title.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            lines.Add("Éléments retenus : " + string.Join(", ", items.Select(i => i.Title)));

            string lastStatus = null;
            InstallSummary summary = InstallEngine.Run(items, item =>
            {
                string status = item.Title + " : " + item.State + " – " + item.StateText;
                if (status != lastStatus) lines.Add("  " + status);
                lastStatus = status;
            });
            lines.Add(string.Format("Bilan : {0} réussi(s), {1} échec(s), redémarrage {2}",
                                    summary.Succeeded, summary.Failed, summary.RebootRequired ? "nécessaire" : "non"));
            foreach (UpdateItem i in items)
                lines.Add("  " + i.Title + " → " + i.StateText + (i.ErrorCode != null ? " (" + i.ErrorCode + ")" : ""));
            File.WriteAllLines(outPath, lines, new UTF8Encoding(true));
            return summary.Failed == 0 ? 0 : 1;
        }
    }
}
