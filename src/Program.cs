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
        ///   --portable                   utilise ce fichier sans proposer de l'installer
        ///   --desinstaller [--silencieux] désinstalle l'app (bouton « Désinstaller » de Windows)
        ///   --clair / --sombre           force le mode clair ou sombre (sinon : celui de Windows)
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            Web.Init();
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

            if (args.Contains("--rappel")) return RunReminder();

            int installIndex = Array.IndexOf(args, "--installer");
            if (installIndex >= 0 && installIndex + 2 < args.Length)
                return RunInstallTest(args[installIndex + 1], args[installIndex + 2]);

            // L'app démarre sans droits administrateur : l'analyse n'en a pas besoin.
            // Elle se relance en administrateur seulement quand on clique sur « Tout mettre à jour ».
            ScanResult job = null;
            Point jobLocation = Point.Empty;
            int jobIndex = Array.IndexOf(args, ArgInstallJob);
            if (jobIndex >= 0 && jobIndex + 1 < args.Length) job = InstallJob.Load(args[jobIndex + 1], out jobLocation);

            AppUpdate.CleanupOld();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
            {
                Log.Error("erreur dans la fenêtre", e.Exception);
                MessageBox.Show("Une erreur inattendue s’est produite. Elle a été notée dans le journal.\n\n" + e.Exception.Message,
                                "Scan Pilotes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            bool? dark = args.Contains("--sombre") ? true : args.Contains("--clair") ? false : (bool?)null;
            Theme.Init(dark);
            Log.Write("Démarrage de Scan Pilotes " + AppUpdate.Current + (IsAdmin ? " (administrateur)" : " (sans droits admin)"));
            if (job != null && IsAdmin)
            {
                // Relance pour installer : pas d'écran de lancement, l'installation démarre tout de suite.
                Application.Run(new MainForm(job, jobLocation));
                return 0;
            }
            if (args.Contains(Installation.ArgUninstall)) return RunUninstall(args.Contains("--silencieux"));
            Installation.CleanupOld();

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
                Application.Run(new MainForm(args.Contains("--analyser")));
                return 0;
            }

            ShowSplash(args);
            Application.Run(new MainForm(args.Contains("--analyser")));
            return 0;
        }

        static void ShowSplash(string[] args)
        {
            if (args.Contains("--sans-lancement")) return;
            using (var splash = new SplashForm(AppUpdate.Current)) Application.Run(splash);
        }

        /// <summary>Ouvre la version installée avec les options d'affichage reçues.</summary>
        static void StartInstalled(string[] args)
        {
            string pass = string.Join(" ", args.Where(a => a == "--clair" || a == "--sombre" || a == "--analyser" || a == "--sans-lancement"));
            try { Process.Start(Installation.InstalledExe, pass); }
            catch (Exception ex) { Log.Error("ouverture de la version installée", ex); }
        }

        /// <summary>Désinstallation (bouton « Désinstaller » de Paramètres → Applications).</summary>
        static int RunUninstall(bool silent)
        {
            if (!silent)
            {
                DialogResult answer = MessageBox.Show(
                    "Désinstaller Scan Pilotes de ce PC" + " ?\n\nLe rappel du samedi, les raccourcis et le journal seront aussi supprimés.",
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
                MessageBox.Show("Scan Pilotes a été désinstallé.", "Scan Pilotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

        /// <summary>
        /// Relance l'app en administrateur pour installer le résultat de cette analyse.
        /// Faux si l'utilisateur a refusé (ou si Windows n'a pas pu la relancer).
        /// </summary>
        public static bool RelaunchElevatedToInstall(ScanResult scan, Point location)
        {
            string job = null;
            try
            {
                job = InstallJob.Save(scan, location);
                string extra = string.Join(" ", Environment.GetCommandLineArgs().Skip(1).Where(a => a == "--clair" || a == "--sombre"));
                var psi = new ProcessStartInfo(Application.ExecutablePath, (ArgInstallJob + " \"" + job + "\" " + extra).Trim());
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
            int updates = result.AutoItems.Count;
            int todos = result.Todos.Count;
            if (updates + todos == 0)
            {
                Log.Write("Rappel : rien à signaler");
                return 0;
            }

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
                icon.BalloonTipTitle = updates > 0
                    ? (updates > 1 ? updates + " mises à jour à faire" : "1 mise à jour à faire")
                    : "Il reste des choses à faire sur ton PC";
                icon.BalloonTipText = "Clique ici pour mettre ton PC à jour avec Scan Pilotes.";
                icon.BalloonTipIcon = ToolTipIcon.Info;
                EventHandler open = (s, e) =>
                {
                    try { Process.Start(Application.ExecutablePath, "--analyser"); }
                    catch (Exception ex) { Log.Error("ouverture depuis la notification", ex); }
                    Application.Exit();
                };
                icon.BalloonTipClicked += open;
                icon.Click += open;
                icon.Visible = true;
                icon.ShowBalloonTip(30000);
                Log.Write("Rappel : notification affichée (" + updates + " mises à jour, " + todos + " à faire)");

                // L'icône reste 2 heures dans la zone de notification, au cas où la notification a été manquée.
                var timer = new System.Windows.Forms.Timer();
                timer.Interval = 2 * 60 * 60 * 1000;
                timer.Tick += (s, e) => Application.Exit();
                timer.Start();
                Application.Run();
                icon.Visible = false;
            }
            return 0;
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
