using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Interroge Windows Update (l'API officielle de Windows) : mises à jour Windows + pilotes.
    /// </summary>
    public static class WindowsUpdateScanner
    {
        const string StoreServiceId = "855e8a7c-ecb4-4ca3-b045-1dfa50104289";
        static readonly object Lock = new object();
        static dynamic _session;

        /// <summary>Session Windows Update partagée entre l'analyse et l'installation.</summary>
        public static dynamic Session
        {
            get
            {
                lock (Lock)
                {
                    if (_session == null)
                    {
                        _session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
                        _session.ClientApplicationID = "Scan Pilotes";
                    }
                    return _session;
                }
            }
        }

        public static List<UpdateItem> Scan(out DateTime? lastInstall)
        {
            var items = new List<UpdateItem>();
            dynamic searcher = Session.CreateUpdateSearcher();
            dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0");
            int code = Convert.ToInt32(result.ResultCode);
            if (code != 2 && code != 3)
                throw new InvalidOperationException("Windows Update a renvoyé le code " + code);

            List<object> updates = ToList(result.Updates);
            foreach (dynamic u in updates)
            {
                UpdateItem item = ToItem(u);
                if (item != null) items.Add(item);
            }

            lastInstall = null;
            try { lastInstall = LastInstall(searcher); }
            catch { }
            return items;
        }

        /// <summary>
        /// Retrouve les objets Windows Update des éléments venus d'une autre instance de l'app
        /// (l'analyse se fait sans droits admin, l'installation dans l'app relancée en administrateur).
        /// Les éléments introuvables gardent Payload = null.
        /// </summary>
        public static void Resolve(List<UpdateItem> items)
        {
            var missing = new Dictionary<string, UpdateItem>(StringComparer.OrdinalIgnoreCase);
            foreach (UpdateItem i in items)
                if (i.Source == Source.WindowsUpdate && i.Payload == null && !string.IsNullOrEmpty(i.UpdateId))
                    missing[i.UpdateId] = i;
            if (missing.Count == 0) return;

            dynamic searcher = Session.CreateUpdateSearcher();
            dynamic result;
            try
            {
                // Recherche ciblée (plus rapide qu'une analyse complète).
                result = searcher.Search(string.Join(" or ", missing.Keys.Select(id => "UpdateID='" + id + "'")));
            }
            catch
            {
                result = searcher.Search("IsInstalled=0 and IsHidden=0");
            }
            foreach (dynamic u in ToList(result.Updates))
            {
                string id = null;
                try { id = (string)u.Identity.UpdateID; }
                catch { }
                UpdateItem item;
                if (id != null && missing.TryGetValue(id, out item)) item.Payload = u;
            }
        }

        static UpdateItem ToItem(dynamic u)
        {
            int type = Convert.ToInt32(u.Type);           // 1 = logiciel, 2 = pilote
            bool browseOnly = (bool)u.BrowseOnly;         // mise à jour facultative (aperçu…)
            string title = (string)u.Title ?? "";

            // Les aperçus facultatifs de Windows ne sont pas proposés (Windows ne les installe pas seul non plus).
            if (type != 2 && browseOnly) return null;

            var item = new UpdateItem();
            item.Source = Source.WindowsUpdate;
            item.Payload = u;
            item.Title = title;
            try { item.UpdateId = (string)u.Identity.UpdateID; }
            catch { }
            try { item.Bytes = (bool)u.IsDownloaded ? 0 : DownloadSize(Convert.ToInt64(u.MinDownloadSize), Convert.ToInt64(u.MaxDownloadSize)); }
            catch { }

            if (type == 2)
            {
                item.Category = Category.Driver;
                FillDriver(item, u, title);
            }
            else
            {
                item.Category = Category.Windows;
                FillSoftware(item, u, title);
            }
            return item;
        }

        /// <summary>
        /// Taille à télécharger. Windows annonce parfois un maximum absurde (toutes les variantes possibles d'une
        /// mise à jour cumulative, des dizaines de Go) : au-delà de 6 Go, on préfère dire « inconnue ».
        /// </summary>
        internal static long DownloadSize(long min, long max)
        {
            const long absurd = 6L * 1024 * 1024 * 1024;
            if (max > 0 && max <= absurd) return max;
            return min > 0 && min <= absurd ? min : 0;
        }

        static void FillSoftware(UpdateItem item, dynamic u, string title)
        {
            string severity = null;
            try { severity = (string)u.MsrcSeverity; }
            catch { }

            string kb = null;
            try
            {
                List<object> kbs = ToList(u.KBArticleIDs);
                if (kbs.Count > 0) kb = Convert.ToString(kbs[0]);
            }
            catch { }

            item.Important = !string.IsNullOrEmpty(severity)
                || title.IndexOf("sécurité", StringComparison.OrdinalIgnoreCase) >= 0
                || title.IndexOf("security", StringComparison.OrdinalIgnoreCase) >= 0;
            item.Priority = item.Important ? 10 : 0;

            if (title.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                item.Title = L.T("Antivirus Microsoft Defender");
                Match v = Regex.Match(title, @"version\s+([\d\.]+)", RegexOptions.IgnoreCase);
                item.Subtitle = L.T("Mise à jour des définitions de virus");
                if (v.Success) item.NewVersion = v.Groups[1].Value;
                item.Important = true;
                item.Priority = 5;
                return;
            }

            if (item.Important)
                item.Subtitle = L.T("Mise à jour de sécurité") + (kb != null ? " · KB" + kb : "");
            else if (kb != null)
                item.Subtitle = "KB" + kb;
        }

        static void FillDriver(UpdateItem item, dynamic u, string title)
        {
            // Titre Windows Update typique : « Intel Corporation - Display - 31.0.101.5186 »
            string[] parts = title.Split(new[] { " - " }, StringSplitOptions.None);
            if (parts.Length >= 3)
            {
                item.Title = parts[0].Trim() + " – " + DriverClass(parts[1].Trim());
                item.NewVersion = parts[parts.Length - 1].Trim();
            }

            string driverClass = null;
            try { driverClass = (string)u.DriverClass; }
            catch { }
            if (IsFirmware(title, driverClass))
            {
                item.Firmware = true;
                item.Selected = false;
            }

            DateTime? date = null;
            try { date = (DateTime)u.DriverVerDate; }
            catch { }

            string sub = item.NewVersion != null ? L.F("Version {0}", item.NewVersion) : L.T("Pilote");
            if (date.HasValue && date.Value.Year > 2000) sub += " · " + L.F("pilote du {0}", date.Value.ToString("d", L.Culture));
            item.Subtitle = sub;
        }

        /// <summary>BIOS ou autre micrologiciel (« Dell Inc. - Firmware - 1.2.3 »).</summary>
        internal static bool IsFirmware(string title, string driverClass)
        {
            return string.Equals(driverClass, "Firmware", StringComparison.OrdinalIgnoreCase)
                || Regex.IsMatch(title ?? "", @"\b(firmware|bios|uefi|micrologiciel)\b", RegexOptions.IgnoreCase);
        }

        static string DriverClass(string cls)
        {
            switch (cls.ToLowerInvariant())
            {
                case "display": return L.T("Carte graphique");
                case "net": return L.T("Réseau");
                case "bluetooth": return "Bluetooth";
                case "media": return L.T("Son");
                case "audioendpoint": return L.T("Son");
                case "system": return L.T("Système");
                case "extension": return "Extension";
                case "softwarecomponent": return L.T("Composant logiciel");
                case "firmware": return "Firmware";
                case "hidclass": return L.T("Périphérique d’entrée");
                case "mouse": return L.T("Souris");
                case "keyboard": return L.T("Clavier");
                case "camera": return L.T("Caméra");
                case "image": return L.T("Caméra");
                case "monitor": return L.T("Écran");
                case "usb": return "USB";
                case "hdc": return L.T("Stockage");
                case "scsiadapter": return L.T("Stockage");
                case "printer": return L.T("Imprimante");
                case "biometric": return L.T("Biométrie");
                default: return cls;
            }
        }

        static DateTime? LastInstall(dynamic searcher)
        {
            int total = Convert.ToInt32(searcher.GetTotalHistoryCount());
            if (total == 0) return null;
            List<object> history = ToList(searcher.QueryHistory(0, Math.Min(total, 300)));
            DateTime? best = null;
            foreach (dynamic e in history)
            {
                try
                {
                    if (Convert.ToInt32(e.Operation) != 1 || Convert.ToInt32(e.ResultCode) != 2) continue;
                    string title = (string)e.Title ?? "";
                    string service = Convert.ToString(e.ServiceID) ?? "";
                    // Defender se met à jour tout seul chaque jour : on l'ignore pour ne pas fausser la date.
                    if (title.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (string.Equals(service, StoreServiceId, StringComparison.OrdinalIgnoreCase)) continue;
                    DateTime date = (DateTime)e.Date;
                    if (!best.HasValue || date > best.Value) best = date;
                }
                catch { }
            }
            return best;
        }

        /// <summary>Convertit une collection COM de Windows Update en liste .NET.</summary>
        internal static List<object> ToList(dynamic collection)
        {
            var list = new List<object>();
            int count = Convert.ToInt32(collection.Count);
            for (int i = 0; i < count; i++) list.Add(collection[i]);
            return list;
        }

        public static UpdateItem ErrorItem(Exception ex)
        {
            uint code = ErrorCode(ex);
            string hex = "0x" + code.ToString("X8");

            if (code == 0x80070422)
            {
                UpdateItem disabled = UpdateItem.CheckError(
                    L.T("Windows Update est désactivé"),
                    L.T("Windows et les pilotes n’ont pas pu être vérifiés : le service Windows Update est désactivé."),
                    hex);
                disabled.Subtitle = L.T("Le service Windows Update est arrêté sur ce PC : les correctifs de sécurité ne peuvent plus arriver.");
                disabled.Priority = 90;
                disabled.Action = ActionKind.OpenLink;
                disabled.ActionText = L.T("Ouvrir Windows Update");
                disabled.Link = "ms-settings:windowsupdate";
                disabled.ShortTitle = "Windows Update";
                disabled.ShortText = L.T("Service désactivé");
                disabled.ShortAction = L.T("Ouvrir");
                return disabled;
            }

            string reason = IsNetworkError(code) ? L.T("pas de connexion Internet") : L.F("erreur {0}", hex);
            UpdateItem item = UpdateItem.CheckError(
                L.T("Windows Update n’a pas pu être vérifié"),
                L.F("Windows et les pilotes n’ont pas pu être vérifiés : {0}.", reason),
                hex);
            item.ShortTitle = "Windows Update";
            item.ShortText = L.F("Non vérifié : {0}", reason);
            return item;
        }

        internal static bool IsNetworkError(uint code)
        {
            return code == 0x8024402C || code == 0x80072EE7 || code == 0x80072EFD || code == 0x80072EFE
                || code == 0x80072EE2 || code == 0x8024401C || code == 0x80244022;
        }

        internal static uint ErrorCode(Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            var com = ex as COMException;
            return unchecked((uint)(com != null ? com.ErrorCode : ex.HResult));
        }
    }
}
