using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Carte graphique : Windows Update a rarement le dernier pilote NVIDIA/AMD.
    /// NVIDIA et AMD : on compare avec la dernière version de leur site. Intel (dont le site refuse
    /// les requêtes automatiques), ou si le site ne répond pas : on regarde l'âge du pilote installé.
    /// </summary>
    public static class GpuScanner
    {
        class Gpu
        {
            public string Name = "";
            public string Version = "";
            public string Pnp = "";
            public string Vendor;
            public DateTime? Date;
        }

        const string NvidiaUrl = "https://www.nvidia.com/fr-fr/drivers/";
        const string AmdUrl = "https://www.amd.com/fr/support/download/drivers.html";
        const string IntelUrl = "https://www.intel.fr/content/www/fr/fr/support/detect.html";

        public static List<UpdateItem> Scan()
        {
            var gpus = new List<Gpu>();
            foreach (ManagementBaseObject o in SystemScanner.Query("SELECT Name, DriverVersion, DriverDate, PNPDeviceID FROM Win32_VideoController"))
            {
                var g = new Gpu();
                g.Name = SystemScanner.Clean(o["Name"]);
                g.Version = SystemScanner.Clean(o["DriverVersion"]);
                g.Pnp = SystemScanner.Clean(o["PNPDeviceID"]).ToUpperInvariant();
                string date = SystemScanner.Clean(o["DriverDate"]);
                if (date.Length >= 8)
                {
                    try { g.Date = ManagementDateTimeConverter.ToDateTime(date); }
                    catch { }
                }
                if (g.Pnp.Contains("VEN_10DE")) g.Vendor = "NVIDIA";
                else if (g.Pnp.Contains("VEN_1002") || g.Pnp.Contains("VEN_1022")) g.Vendor = "AMD";
                else if (g.Pnp.Contains("VEN_8086")) g.Vendor = "Intel";
                gpus.Add(g);
            }

            bool hasDedicated = gpus.Any(g => g.Vendor == "NVIDIA" || g.Vendor == "AMD");
            var items = new List<UpdateItem>();

            foreach (Gpu g in gpus)
            {
                bool basic = g.Name.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) >= 0
                          || g.Name.IndexOf("de base Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;

                if (basic)
                {
                    string vendor = g.Vendor ?? "";
                    UpdateItem missing = UpdateItem.Todo(
                        L.F("La carte graphique {0} n’a pas de pilote", vendor).Replace("  ", " "),
                        L.T("Windows utilise un pilote de secours : les jeux et les vidéos tourneront mal."),
                        80, ActionKind.OpenLink,
                        g.Vendor != null ? L.F("Ouvrir le site {0}", g.Vendor) : L.T("Ouvrir Windows Update"),
                        UrlFor(g.Vendor) ?? "ms-settings:windowsupdate");
                    missing.ShortTitle = L.F("Pilote graphique {0}", vendor).Trim();
                    missing.ShortText = L.T("Aucun pilote installé");
                    missing.ShortAction = L.T("Ouvrir le site");
                    missing.DriverRowTitle = L.F("Carte graphique {0}", vendor).Trim();
                    missing.DriverRowText = L.T("Aucun pilote installé");
                    items.Add(missing);
                    continue;
                }

                if (g.Vendor == null) continue;   // adaptateurs virtuels (Parsec, VirtualBox…)

                int months = g.Date.HasValue ? (int)((DateTime.Now - g.Date.Value).TotalDays / 30.44) : -1;
                int limit = g.Vendor == "Intel" ? 12 : 6;
                bool flag = months >= limit && (g.Vendor != "Intel" || !hasDedicated);
                string version = g.Vendor == "NVIDIA" ? NvidiaVersion(g.Version) : g.Version;
                string latest = null;

                // NVIDIA : quand le site reconnaît la carte, on compare avec la vraie dernière version.
                if (g.Vendor == "NVIDIA") latest = NvidiaLatest(g.Name);

                // AMD : on compare la version d'« AMD Software » installée avec celle proposée sur le site d'AMD.
                if (g.Vendor == "AMD")
                {
                    string adrenalin = AmdInstalledVersion(g.Name);
                    if (adrenalin != null)
                    {
                        version = adrenalin;
                        latest = AmdLatest();
                    }
                }
                if (latest != null) flag = IsNewer(latest, version);

                if (flag)
                {
                    var item = UpdateItem.Todo(
                        L.F("Pilote de carte graphique {0} à mettre à jour", g.Vendor),
                        latest != null
                            ? L.F("La version {0} est disponible sur le site de {1} (vous avez la {2}).", latest, g.Vendor, version)
                            : L.F("Ce pilote se télécharge directement sur le site de {0}.", g.Vendor),
                        50, ActionKind.OpenLink, L.F("Ouvrir le site {0}", g.Vendor), UrlFor(g.Vendor));
                    item.CurrentVersion = version;
                    item.NewVersion = latest;
                    item.TechInfo = L.F("{0}, pilote de {1} (version {2})", g.Name, Age(months), version);
                    item.ShortTitle = L.F("Pilote {0}", g.Vendor);
                    item.ShortText = L.T("Mise à jour à télécharger soi-même");
                    item.ShortAction = L.T("Ouvrir le site");
                    item.DriverRowTitle = g.Name;
                    item.DriverRowText = (latest != null ? version + " → " + latest : version) + " · " + L.T("à faire vous-même");
                    items.Add(item);
                }
                else
                {
                    var info = new UpdateItem();
                    info.Category = Category.Info;
                    info.Title = g.Name;
                    info.CurrentVersion = version;
                    info.Subtitle = g.Date.HasValue ? L.F("Pilote récent (du {0})", g.Date.Value.ToString("d", L.Culture)) : L.T("Pilote récent");
                    info.ShortText = version + " · " + (latest != null ? L.T("dernière version") : L.T("à jour"));
                    items.Add(info);
                }
            }
            return items;
        }

        static string UrlFor(string vendor)
        {
            switch (vendor)
            {
                case "NVIDIA": return NvidiaUrl;
                case "AMD": return AmdUrl;
                case "Intel": return IntelUrl;
                default: return null;
            }
        }

        const string NvidiaProducts = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3";
        const string NvidiaLookup = "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php"
            + "?func=DriverManualLookup&psid={0}&pfid={1}&osID=57&languageCode=1036&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=1";

        /// <summary>
        /// Dernière version du pilote NVIDIA pour cette carte, d'après le site de NVIDIA.
        /// null si la carte n'est pas dans sa liste (souvent le cas des cartes de portables) ou sans Internet.
        /// </summary>
        static string NvidiaLatest(string gpuName)
        {
            try
            {
                var doc = new XmlDocument();
                doc.LoadXml(Web.Get(NvidiaProducts, 15000));
                string target = NormalizeGpuName(gpuName);
                foreach (XmlNode node in doc.SelectNodes("//LookupValue"))
                {
                    XmlNode name = node.SelectSingleNode("Name");
                    XmlNode value = node.SelectSingleNode("Value");
                    XmlAttribute parent = node.Attributes != null ? node.Attributes["ParentID"] : null;
                    if (name == null || value == null || parent == null) continue;
                    if (NormalizeGpuName(name.InnerText) != target) continue;

                    string json = Web.Get(string.Format(NvidiaLookup, parent.Value, value.InnerText), 15000);
                    Match m = Regex.Match(json, "\"Version\"\\s*:\\s*\"([0-9.]+)\"");
                    if (m.Success)
                    {
                        Log.Write("NVIDIA : dernière version pour « " + gpuName + " » = " + m.Groups[1].Value);
                        return m.Groups[1].Value;
                    }
                    return null;
                }
                Log.Write("NVIDIA : « " + gpuName + " » absente de la liste du site, estimation par l'âge du pilote");
            }
            catch (Exception ex)
            {
                Log.Error("recherche du dernier pilote NVIDIA", ex);
            }
            return null;
        }

        const string AmdDriversPage = "https://www.amd.com/en/support/download/drivers.html";
        const string DisplayClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Version d'« AMD Software: Adrenalin Edition » installée pour cette carte (ex. « 26.11.2 »), sinon null.</summary>
        static string AmdInstalledVersion(string gpuName)
        {
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(DisplayClassKey))
                {
                    if (cls == null) return null;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;   // 0000, 0001… (les autres sont protégés)
                        try
                        {
                            using (RegistryKey k = cls.OpenSubKey(sub))
                            {
                                if (k == null || !string.Equals(k.GetValue("DriverDesc") as string, gpuName, StringComparison.OrdinalIgnoreCase)) continue;
                                string v = (k.GetValue("RadeonSoftwareVersion") as string ?? "").Trim();
                                Version parsed;
                                if (Version.TryParse(v, out parsed)) return v;
                            }
                        }
                        catch (System.Security.SecurityException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("version d'AMD Software", ex);
            }
            return null;
        }

        /// <summary>Dernière version d'AMD Software proposée sur le site d'AMD (ex. « 26.11.2 »), sinon null.</summary>
        static string AmdLatest()
        {
            try
            {
                string latest = AmdVersionFromPage(Web.Get(AmdDriversPage, 20000));
                Log.Write(latest != null ? "AMD : dernière version d'AMD Software = " + latest
                                         : "AMD : version introuvable sur le site, estimation par l'âge du pilote");
                return latest;
            }
            catch (Exception ex)
            {
                Log.Error("recherche du dernier pilote AMD", ex);
                return null;
            }
        }

        /// <summary>Lit la version dans le lien de l'installateur, ex. « …adrenalin-edition-26.11.2-minimalsetup-261118_web.exe ».</summary>
        internal static string AmdVersionFromPage(string html)
        {
            string best = null;
            foreach (Match m in Regex.Matches(html ?? "", @"adrenalin-edition-(\d+\.\d+\.\d+)-minimalsetup", RegexOptions.IgnoreCase))
                if (best == null || IsNewer(m.Groups[1].Value, best)) best = m.Groups[1].Value;
            return best;
        }

        /// <summary>« NVIDIA GeForce RTX 4060 (TM) » → « geforce rtx 4060 ».</summary>
        internal static string NormalizeGpuName(string name)
        {
            string n = (name ?? "").ToLowerInvariant().Replace("(tm)", " ").Replace("(r)", " ").Replace("nvidia", " ");
            return Regex.Replace(n, @"\s+", " ").Trim();
        }

        /// <summary>Vrai si « latest » est une version plus récente que « current » (ex. 566.14 &gt; 546.33).</summary>
        internal static bool IsNewer(string latest, string current)
        {
            Version a, b;
            return Version.TryParse(latest, out a) && Version.TryParse(current, out b) && a > b;
        }

        /// <summary>« 32.0.15.6094 » (version Windows) → « 560.94 » (version affichée par NVIDIA).</summary>
        internal static string NvidiaVersion(string windowsVersion)
        {
            string[] parts = windowsVersion.Split('.');
            if (parts.Length < 4) return windowsVersion;
            string digits = parts[2] + parts[3].PadLeft(4, '0');
            if (digits.Length < 5) return windowsVersion;
            digits = digits.Substring(digits.Length - 5);
            return digits.Substring(0, 3) + "." + digits.Substring(3);
        }

        static string Age(int months)
        {
            if (months < 12) return L.F("{0} mois", months);
            int years = months / 12;
            return years == 1 ? L.T("plus d’un an") : L.F("plus de {0} ans", years);
        }
    }
}
