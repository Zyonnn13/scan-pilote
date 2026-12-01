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
        const string ArgAlreadyAsked = "--deja-demande";

        /// <summary>
        /// Arguments :
        ///   --rapport [fichier]          analyse sans fenêtre et écrit un rapport texte (n'installe rien)
        ///   --rappel                     analyse en silence et affiche une notification s'il y a des mises à jour
        ///   --installer "filtres" fich.  (test) installe seulement les éléments dont l'ID winget ou le titre contient
        ///                                un des filtres séparés par « ; », et écrit le résultat dans le fichier
        ///   --sans-admin                 ne demande pas l'autorisation administrateur au démarrage
        ///   --analyser                   lance l'analyse dès l'ouverture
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

            // L'installation des mises à jour demande les droits administrateur :
            // on les demande une fois, au démarrage (fenêtre « Oui / Non » de Windows).
            if (!IsAdmin && !args.Contains("--sans-admin") && !args.Contains(ArgAlreadyAsked))
            {
                if (TryRelaunchElevated(args)) return 0;
            }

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
            Application.Run(new MainForm(args.Contains("--analyser")));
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

        /// <summary>Relance l'app avec les droits administrateur. Faux si l'utilisateur a refusé.</summary>
        public static bool TryRelaunchElevated()
        {
            return TryRelaunchElevated(Environment.GetCommandLineArgs().Skip(1).ToArray());
        }

        static bool TryRelaunchElevated(string[] args)
        {
            try
            {
                // On garde les options d'affichage en relançant.
                string extra = string.Join(" ", args.Where(a => a == "--clair" || a == "--sombre" || a == "--analyser"));
                var psi = new ProcessStartInfo(Application.ExecutablePath, (ArgAlreadyAsked + " " + extra).Trim());
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                return true;
            }
            catch (Win32Exception)
            {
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
