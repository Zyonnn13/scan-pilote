using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Vérifications « santé » du PC, sans droits administrateur :
    /// état des disques, sauvegarde des fichiers personnels, programmes lancés au démarrage.
    /// </summary>
    public static class HealthScanner
    {
        /// <summary>À partir de ce nombre de programmes au démarrage, on conseille de faire le tri.</summary>
        public const int TooManyStartupApps = 10;

        public static List<UpdateItem> Check()
        {
            var items = new List<UpdateItem>();
            Collect(items, "santé des disques", DiskHealth);
            if (Settings.BackupReminder) Collect(items, "sauvegarde", Backup);
            if (Settings.StartupAdvice) Collect(items, "démarrage", Startup);
            Collect(items, "batterie", BatteryScanner.Check);
            return items;
        }

        static void Collect(List<UpdateItem> items, string what, Func<UpdateItem> check)
        {
            try
            {
                UpdateItem item = check();
                if (item != null) items.Add(item);
            }
            catch (Exception ex)
            {
                Log.Error("analyse " + what, ex);
            }
        }

        // ── Santé des disques ──────────────────────────────────────────────

        public enum DiskState { Healthy, Warning, Failing, Unknown }

        /// <summary>HealthStatus de MSFT_PhysicalDisk : 0 bon, 1 avertissement, 2 mauvais, 5 inconnu.</summary>
        internal static DiskState FromHealthStatus(int status)
        {
            switch (status)
            {
                case 0: return DiskState.Healthy;
                case 1: return DiskState.Warning;
                case 2: return DiskState.Failing;
                default: return DiskState.Unknown;
            }
        }

        static UpdateItem DiskHealth()
        {
            var disks = new List<KeyValuePair<string, DiskState>>();
            var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                                                        "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk");
            foreach (ManagementBaseObject o in searcher.Get())
            {
                string name = SystemScanner.Clean(o["FriendlyName"]);
                DiskState state = FromHealthStatus(o["HealthStatus"] == null ? 5 : Convert.ToInt32(o["HealthStatus"]));
                disks.Add(new KeyValuePair<string, DiskState>(name.Length > 0 ? name : "Disque", state));
            }
            Log.Write("Disques : " + (disks.Count == 0 ? "aucun trouvé" : string.Join(", ", disks.Select(d => d.Key + " " + d.Value))));
            if (disks.Count == 0) return null;

            KeyValuePair<string, DiskState> bad = disks.FirstOrDefault(d => d.Value == DiskState.Failing || d.Value == DiskState.Warning);
            if (bad.Key != null)
            {
                bool failing = bad.Value == DiskState.Failing;
                UpdateItem item = UpdateItem.Todo(
                    failing ? L.T("Un disque est en train de lâcher") : L.T("Un disque montre des signes de fatigue"),
                    L.F("Windows signale un problème sur « {0} ». Sauvegardez dès maintenant vos photos et documents (clé USB, disque externe ou OneDrive), puis faites vérifier le PC.", bad.Key),
                    failing ? 98 : 92, ActionKind.OpenLink, L.T("Sauvegarder mes fichiers"), "ms-settings:backup");
                item.Important = true;
                item.ShortTitle = L.T("Santé du disque");
                item.ShortText = failing ? L.T("En panne : sauvegardez vos fichiers") : L.T("Signes de fatigue");
                item.ShortAction = L.T("Sauvegarder");
                return item;
            }
            if (disks.All(d => d.Value == DiskState.Unknown)) return null;
            UpdateItem good = UpdateItem.Tip(L.T("Santé du disque"), disks.Count > 1 ? L.F("Les {0} disques sont en bon état", disks.Count) : L.T("Bon état"), null, null);
            good.Good = L.T("Disque en bon état");
            return good;
        }

        // ── Sauvegarde des fichiers personnels ─────────────────────────────

        static UpdateItem Backup()
        {
            var roots = new List<string>();
            foreach (string v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            {
                string path = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) roots.Add(path);
            }

            var folders = new[]
            {
                new KeyValuePair<string, string>(L.T("Bureau"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
                new KeyValuePair<string, string>(L.T("Documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                new KeyValuePair<string, string>(L.T("Images"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            };
            List<string> missing = folders.Where(f => !IsBackedUp(f.Value, roots)).Select(f => f.Key).ToList();
            Log.Write("Sauvegarde : " + (missing.Count == 0 ? "Bureau, Documents et Images sur OneDrive" : "pas sur OneDrive : " + string.Join(", ", missing)));

            if (missing.Count == 0)
            {
                UpdateItem saved = UpdateItem.Tip(L.T("Sauvegarde de vos fichiers"), L.T("Bureau, Documents et Images sauvegardés sur OneDrive"), null, null);
                saved.Good = L.T("Fichiers sauvegardés");
                return saved;
            }

            string list = JoinFrench(missing);
            UpdateItem item = UpdateItem.Todo(
                L.T("Vos fichiers ne sont pas sauvegardés"),
                L.F("Si le PC tombe en panne ou est volé, {0} seraient perdus. Windows peut les sauvegarder sur OneDrive (5 Go gratuits). Si vous les sauvegardez déjà autrement, vous pouvez couper ce conseil dans « Paramètres ».", list),
                40, ActionKind.OpenLink, L.T("Activer la sauvegarde"), "ms-settings:backup");
            item.ShortTitle = L.T("Sauvegarde");
            item.ShortText = L.F("Pas sauvegardé : {0}", list);
            item.ShortAction = L.T("Activer");
            return item;
        }

        /// <summary>Vrai si le dossier est dans OneDrive (donc copié en ligne).</summary>
        internal static bool IsBackedUp(string folder, IEnumerable<string> oneDriveRoots)
        {
            if (string.IsNullOrWhiteSpace(folder)) return false;
            string f = folder.TrimEnd('\\') + "\\";
            return oneDriveRoots.Any(r => !string.IsNullOrWhiteSpace(r)
                                          && f.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>« Bureau », « Bureau et Images », « Bureau, Documents et Images ».</summary>
        internal static string JoinFrench(List<string> words)
        {
            if (words.Count == 0) return "";
            if (words.Count == 1) return words[0];
            return string.Join(", ", words.Take(words.Count - 1)) + " " + L.T("et") + " " + words[words.Count - 1];
        }

        // ── Programmes au démarrage ────────────────────────────────────────

        /// <summary>Compte ce qui est vraiment activé (sans Windows, l'antivirus ni les pilotes : voir StartupApps).</summary>
        internal static UpdateItem Startup()
        {
            int count = StartupApps.All().Count(a => a.On);
            Log.Write("Démarrage : " + count + " programme(s)");
            string text = L.Plural(count, "programme se lance avec Windows", "programmes se lancent avec Windows");
            UpdateItem item;
            if (count < TooManyStartupApps)
            {
                item = UpdateItem.Tip(L.T("Démarrage du PC"), text, null, null);
                item.ActionText = L.T("Voir");
                item.Good = L.T("Démarrage léger");
            }
            else
            {
                item = UpdateItem.Todo(text, L.T("C’est beaucoup : le démarrage peut être plus long. Coupez ceux dont vous ne vous servez pas tous les jours."),
                                       30, ActionKind.StartupApps, L.T("Voir"), null);
                item.ShortTitle = L.T("Démarrage du PC");
                item.ShortText = text;
            }
            item.Action = ActionKind.StartupApps;
            return item;
        }
    }
}
