using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    public class WingetMissingException : Exception
    {
        public WingetMissingException() : base("winget est introuvable") { }
    }

    public class WingetResult
    {
        public int ExitCode;
        public string Output = "";
        public bool TimedOut;
    }

    /// <summary>Lance winget (l'outil de Windows qui gère les mises à jour d'applications).</summary>
    public static class Winget
    {
        static readonly List<Process> Running = new List<Process>();

        /// <summary>Forme d'un identifiant winget (« Google.Chrome », « 7zip.7zip », « 9NBLGGH4NNS1 »).</summary>
        static readonly Regex SafeIdPattern = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{0,127}$");

        /// <summary>
        /// Sécurité : un identifiant est mis dans une commande lancée avec les droits administrateur.
        /// Il peut venir d'endroits modifiables sans ces droits (registre, fichier temporaire) : tout ce qui
        /// n'a pas la forme d'un vrai identifiant (guillemets, espaces, barres obliques…) est refusé.
        /// </summary>
        public static bool IsSafeId(string id)
        {
            return id != null && SafeIdPattern.IsMatch(id);
        }

        /// <summary>Un nom d'appli utilisable entre guillemets dans une commande (« --name "…" »).</summary>
        public static bool IsSafeName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 200
                && name.IndexOfAny(new[] { '"', '\\', '\r', '\n', '\t', '%', '^', '&', '|', '<', '>' }) < 0;
        }

        static string WindowsAppsPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    @"Microsoft\WindowsApps\winget.exe");
            }
        }

        const string PackagesKey = @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\PackageRepository\Packages";

        /// <summary>
        /// Le vrai winget.exe, dans le dossier du paquet « Programme d'installation d'application » (Program Files\WindowsApps),
        /// que seul Windows peut modifier. Son emplacement vient du registre de la machine (modifiable seulement par un
        /// administrateur). Null s'il est introuvable.
        /// </summary>
        internal static string PackagePath()
        {
            try
            {
                string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
                using (RegistryKey packages = Registry.LocalMachine.OpenSubKey(PackagesKey))
                {
                    if (packages == null) return null;
                    string best = null;
                    Version bestVersion = null;
                    foreach (string name in packages.GetSubKeyNames())
                    {
                        Version version = PackageVersion(name);
                        if (version == null || (bestVersion != null && version <= bestVersion)) continue;
                        string dir;
                        using (RegistryKey package = packages.OpenSubKey(name))
                            dir = package == null ? null : package.GetValue("Path") as string;
                        if (string.IsNullOrEmpty(dir)) continue;
                        string exe = Path.GetFullPath(Path.Combine(dir, "winget.exe"));
                        if (!exe.StartsWith(apps, StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue;
                        best = exe;
                        bestVersion = version;
                    }
                    return best;
                }
            }
            catch (Exception ex)
            {
                Log.Error("recherche de winget dans Program Files", ex);
                return null;
            }
        }

        /// <summary>« Microsoft.DesktopAppInstaller_1.29.380.0_x64__8wekyb3d8bbwe » → 1.29.380.0 ; null pour un autre paquet.</summary>
        internal static Version PackageVersion(string packageName)
        {
            if (packageName == null || !packageName.StartsWith("Microsoft.DesktopAppInstaller_", StringComparison.OrdinalIgnoreCase)
                || !packageName.EndsWith("_8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase))
                return null;
            Version v;
            return Version.TryParse(packageName.Split('_')[1], out v) ? v : null;
        }

        /// <summary>
        /// Où chercher winget. Sécurité : avec les droits administrateur, le vrai winget de Program Files d'abord ;
        /// « winget » tout court et le raccourci de %LOCALAPPDATA% sont dans des dossiers modifiables sans ces droits.
        /// La copie protégée du mode « tout seul » n'utilise jamais ces derniers (elle donnerait les droits à qui les remplace).
        /// </summary>
        static IEnumerable<string> Candidates()
        {
            if (Program.IsAdmin)
            {
                string safe = PackagePath();
                if (safe != null) yield return safe;
                if (RunningProtectedCopy) yield break;
            }
            yield return "winget";
            yield return WindowsAppsPath;
        }

        static bool RunningProtectedCopy
        {
            get
            {
                try
                {
                    return Path.GetFullPath(System.Windows.Forms.Application.ExecutablePath)
                        .StartsWith(Path.GetFullPath(AutoMode.ProtectedDir) + "\\", StringComparison.OrdinalIgnoreCase);
                }
                catch { return false; }
            }
        }

        /// <param name="kill">
        /// Arrêter winget s'il dépasse le délai. Jamais pendant une installation : certaines mises à jour
        /// désinstallent d'abord l'ancienne version, et les couper au milieu laisse l'appli supprimée.
        /// </param>
        public static WingetResult Run(string args, TimeSpan timeout, bool kill = true)
        {
            Process process = null;
            foreach (string exe in Candidates())
            {
                try
                {
                    process = Start(exe, args);
                    break;
                }
                catch (Win32Exception) { }
                catch (FileNotFoundException) { }
            }
            if (process == null) throw new WingetMissingException();

            lock (Running) Running.Add(process);
            try
            {
                var output = new StringBuilder();
                Process p = process;
                var reader = new Thread(() =>
                {
                    try { output.Append(p.StandardOutput.ReadToEnd()); }
                    catch { }
                });
                reader.IsBackground = true;
                reader.Start();

                bool exited = process.WaitForExit((int)timeout.TotalMilliseconds);
                if (!exited && kill)
                {
                    try { process.Kill(); }
                    catch { }
                }
                if (exited || kill) reader.Join(5000);

                var result = new WingetResult();
                result.TimedOut = !exited;
                result.ExitCode = exited ? process.ExitCode : -1;
                result.Output = output.ToString();
                return result;
            }
            finally
            {
                lock (Running) Running.Remove(process);
                process.Dispose();
            }
        }

        /// <summary>
        /// Même chose, mais sans les droits administrateur (pour les applis installées « pour moi seul »).
        /// La sortie passe par un fichier temporaire.
        /// </summary>
        public static WingetResult RunUnelevated(string args, TimeSpan timeout, bool kill = true)
        {
            string output = Path.Combine(Path.GetTempPath(), "scanpilotes-winget-" + Guid.NewGuid().ToString("N") + ".txt");
            string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            string line = "\"" + cmd + "\" /d /c \"\"" + WindowsAppsPath + "\" " + args + " > \"" + output + "\" 2>&1\"";
            try
            {
                bool timedOut;
                int? code = Unelevated.Run(line, timeout, out timedOut, kill);
                var result = new WingetResult();
                result.TimedOut = timedOut;
                result.ExitCode = code ?? -1;
                if (File.Exists(output)) result.Output = File.ReadAllText(output, Encoding.UTF8);
                if (!code.HasValue && !timedOut) return null;
                return result;
            }
            finally
            {
                try { File.Delete(output); }
                catch { }
            }
        }

        /// <summary>Arrête les winget en cours (bouton « Annuler »).</summary>
        public static void KillAll()
        {
            lock (Running)
            {
                foreach (Process p in Running)
                {
                    try { p.Kill(); }
                    catch { }
                }
            }
        }

        static Process Start(string exe, string args)
        {
            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardInput = true;
            psi.CreateNoWindow = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            Process p = Process.Start(psi);
            if (p == null) throw new Win32Exception();
            try { p.StandardInput.Close(); }
            catch { }
            return p;
        }
    }

    /// <summary>Applications à mettre à jour, via « winget upgrade ».</summary>
    public static class WingetScanner
    {
        const uint NoApplicableUpgrade = 0x8A15002B;
        const uint NoApplicationsFound = 0x8A150014;

        public static List<UpdateItem> Scan()
        {
            const string baseArgs = "upgrade --source winget --accept-source-agreements";
            WingetResult r = Winget.Run(baseArgs + " --disable-interactivity", TimeSpan.FromMinutes(4));
            List<UpdateItem> items = Parse(r.Output);

            // Ancienne version de winget qui ne connaît pas --disable-interactivity : on réessaie sans.
            if (items.Count == 0 && !r.TimedOut && r.ExitCode != 0)
            {
                r = Winget.Run(baseArgs, TimeSpan.FromMinutes(4));
                items = Parse(r.Output);
            }

            if (r.TimedOut) throw new TimeoutException(L.T("winget ne répond pas"));
            uint code = unchecked((uint)r.ExitCode);
            if (items.Count == 0 && code != 0 && code != NoApplicableUpgrade && code != NoApplicationsFound)
                throw new InvalidOperationException("winget a renvoyé l'erreur 0x" + code.ToString("X8"));

            // Applis que l'utilisateur a demandé de ne plus proposer.
            List<string> ignored = ScanPilotes.Services.IgnoredApps.All();
            int before = items.Count;
            items.RemoveAll(i => ignored.Any(id => string.Equals(id, i.WingetId, StringComparison.OrdinalIgnoreCase)));
            if (items.Count < before) ScanPilotes.Services.Log.Write("winget : " + (before - items.Count) + " appli(s) ignorée(s) à la demande");

            // Fausses mises à jour et échecs répétés, appris pendant les installations passées.
            items = ScanPilotes.Services.AppMemory.Apply(items);

            // Applis que winget ne saura jamais mettre à jour : « À faire toi-même » au lieu d'un échec à chaque fois.
            items = ScanPilotes.Services.ManualApps.Apply(items);
            items.AddRange(LostItems(items));
            return items;
        }

        /// <summary>
        /// Applis qu'une mise à jour a désinstallées sans réussir à les remettre : proposées à la réinstallation,
        /// sauf si elles sont revenues entre-temps (réinstallées à la main).
        /// </summary>
        static List<UpdateItem> LostItems(List<UpdateItem> found)
        {
            var lost = new List<UpdateItem>();
            foreach (ScanPilotes.Services.LostApps.Entry e in ScanPilotes.Services.LostApps.All())
            {
                if (found.Any(i => string.Equals(i.WingetId, e.Id, StringComparison.OrdinalIgnoreCase))
                    || ScanPilotes.Installers.WingetInstaller.IsInstalled(e.Id) == true)
                {
                    ScanPilotes.Services.LostApps.Remove(e.Id);
                    continue;
                }
                var item = new UpdateItem();
                item.Category = Category.App;
                item.Source = Source.Winget;
                item.Title = e.Title;
                item.WingetId = e.Id;
                item.Reinstall = true;
                item.Important = true;
                item.Priority = 20;
                item.Subtitle = L.T("Désinstallée par une mise à jour qui a échoué : à réinstaller");
                lost.Add(item);
            }
            return lost;
        }

        /// <summary>
        /// Lit le tableau texte de winget :
        /// Nom   ID   Version   Disponible   [Source]
        /// -----------------------------------------
        /// Google Chrome   Google.Chrome.EXE   158.0.1   158.0.2
        /// Les colonnes ID, Version, Disponible et Source ne contiennent jamais d'espace
        /// (sauf « &lt; 1.2 ») : on lit donc chaque ligne en partant de la droite.
        /// </summary>
        internal static List<UpdateItem> Parse(string output)
        {
            var items = new List<UpdateItem>();
            if (string.IsNullOrEmpty(output)) return items;

            var lines = new List<string>();
            foreach (string raw in output.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                int cr = line.LastIndexOf('\r');   // les animations de progression utilisent \r
                if (cr >= 0) line = line.Substring(cr + 1);
                lines.Add(line);
            }

            int header = -1;
            for (int i = 1; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.Length >= 10 && t.Trim('-').Length == 0)
                {
                    header = i - 1;
                    break;
                }
            }
            if (header < 0) return items;

            string head = lines[header];
            var columns = new List<int>();
            for (int i = 0; i < head.Length; i++)
                if (head[i] != ' ' && (i == 0 || head[i - 1] == ' ')) columns.Add(i);
            if (columns.Count < 4) return items;
            bool hasSource = columns.Count >= 5;
            int idColumn = columns[1];

            for (int i = header + 2; i < lines.Count; i++)
            {
                string line = lines[i];
                if (line.Trim().Length == 0 || line.Length <= idColumn) break;   // fin du tableau

                List<string> tokens = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                int k = tokens.Count - 1;
                if (hasSource) k--;
                if (k < 3) continue;

                string available = tokens[k--];
                string version = tokens[k--];
                if (k >= 0 && (tokens[k] == "<" || tokens[k] == ">")) version = tokens[k--] + " " + version;
                if (k < 1) continue;
                string id = tokens[k--];
                if (!LooksLikeId(id)) continue;
                string name = string.Join(" ", tokens.Take(k + 1));

                var item = new UpdateItem();
                item.Category = Category.App;
                item.Source = Source.Winget;
                item.Title = name.TrimEnd('…');
                item.WingetId = id;
                item.CurrentVersion = version;
                item.NewVersion = available;
                items.Add(item);
            }
            return items;
        }

        /// <summary>Un identifiant winget ressemble à « Editeur.Appli » (au moins un point, pas d'accent).</summary>
        static bool LooksLikeId(string id)
        {
            if (id.IndexOf('.') <= 0) return false;
            foreach (char c in id)
                if (c > 127) return false;
            return true;
        }

        public static UpdateItem ErrorItem(Exception ex)
        {
            if (ex is WingetMissingException)
            {
                UpdateItem missing = UpdateItem.CheckError(
                    L.T("Installez l’outil de mise à jour des applications"),
                    L.T("Les applications n’ont pas pu être vérifiées : l’outil winget de Windows est absent."),
                    null);
                missing.Subtitle = L.T("Il sert à mettre à jour Chrome, Discord, Steam… Scan Pilotes peut l’installer pour vous.");
                missing.Priority = 30;
                missing.Action = ActionKind.InstallWinget;
                missing.ActionText = L.T("Installer l’outil");
                missing.Link = ScanPilotes.Services.WingetSetup.StoreLink;
                missing.ShortTitle = L.T("Outil winget");
                missing.ShortText = L.T("Absent de ce PC");
                missing.ShortAction = L.T("Installer");
                return missing;
            }
            string reason = ex is TimeoutException ? L.T("winget ne répond pas") : L.T("winget a rencontré un problème");
            UpdateItem item = UpdateItem.CheckError(
                L.T("Les applications n’ont pas pu être vérifiées"),
                L.F("Les applications n’ont pas pu être vérifiées : {0}.", reason),
                ex.Message);
            item.ShortTitle = L.T("Applications");
            item.ShortText = L.F("Non vérifiées : {0}", reason);
            return item;
        }
    }
}
