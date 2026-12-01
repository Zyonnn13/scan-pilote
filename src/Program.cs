using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using ScanPilotes.Scanners;
using ScanPilotes.Ui;

namespace ScanPilotes
{
    static class Program
    {
        const string ArgAlreadyAsked = "--deja-demande";

        /// <summary>
        /// Arguments :
        ///   --rapport [fichier]  analyse sans fenêtre et écrit un rapport texte (pour tester)
        ///   --sans-admin         ne demande pas l'autorisation administrateur au démarrage
        ///   --analyser           lance l'analyse dès l'ouverture
        ///   --clair / --sombre   force le mode clair ou sombre (sinon : celui de Windows)
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            int reportIndex = Array.IndexOf(args, "--rapport");
            if (reportIndex >= 0)
            {
                string path = reportIndex + 1 < args.Length ? args[reportIndex + 1] : Report.DefaultPath();
                ScanResult result = ScanEngine.Run(null);
                File.WriteAllText(path, Report.Build(result), new UTF8Encoding(true));
                return 0;
            }

            // L'installation des mises à jour demande les droits administrateur :
            // on les demande une fois, au démarrage (fenêtre « Oui / Non » de Windows).
            if (!IsAdmin && !args.Contains("--sans-admin") && !args.Contains(ArgAlreadyAsked))
            {
                if (TryRelaunchElevated(args)) return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool? dark = args.Contains("--sombre") ? true : args.Contains("--clair") ? false : (bool?)null;
            Theme.Init(dark);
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
                // On garde les options de mode clair/sombre en relançant.
                string extra = string.Join(" ", args.Where(a => a == "--clair" || a == "--sombre"));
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
    }
}
