using System;
using System.Collections.Generic;
using System.Management;
using System.Text.RegularExpressions;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Périphériques en erreur dans le Gestionnaire de périphériques (pilote absent, cassé…).
    /// </summary>
    public static class DeviceScanner
    {
        // 22 = désactivé par l'utilisateur, 24/45 = débranché, 29 = désactivé dans le BIOS, 47 = prêt à être retiré
        static readonly HashSet<int> Ignored = new HashSet<int> { 22, 24, 29, 45, 47 };
        const string CatalogUrl = "https://www.catalog.update.microsoft.com/Search.aspx?q=";

        public static List<UpdateItem> Scan()
        {
            var items = new List<UpdateItem>();
            var seen = new HashSet<string>();
            const string wql = "SELECT Name, PNPDeviceID, HardwareID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0";

            foreach (ManagementBaseObject o in SystemScanner.Query(wql))
            {
                int code = Convert.ToInt32(o["ConfigManagerErrorCode"]);
                if (Ignored.Contains(code)) continue;

                string pnp = SystemScanner.Clean(o["PNPDeviceID"]);
                if (pnp.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase)) continue;   // périphériques logiciels

                var hardwareIds = o["HardwareID"] as string[];
                string id = ShortId(hardwareIds != null && hardwareIds.Length > 0 ? hardwareIds[0] : pnp);
                string name = SystemScanner.Clean(o["Name"]);
                if (name.Length == 0) name = L.T("Périphérique inconnu");
                if (!seen.Add(name + "|" + id)) continue;

                string reason = Reason(code);
                string sentence = code == 28
                    ? L.T("Un appareil de votre PC n’a pas de pilote, il ne marche peut-être pas.")
                    : L.T("Windows signale un problème avec cet appareil, il ne marche peut-être pas.");
                var item = UpdateItem.Todo(name + " – " + reason, sentence, code == 28 ? 60 : 40,
                    ActionKind.OpenLink, L.T("Chercher le pilote"), CatalogUrl + Uri.EscapeDataString(id));
                item.TechInfo = id;
                item.ShortTitle = name;
                item.ShortText = id;
                item.ShortAction = "Chercher";
                item.DriverRowTitle = name;
                item.DriverRowText = reason;
                items.Add(item);
            }
            return items;
        }

        /// <summary>Garde la partie utile de l'identifiant matériel (fabricant + modèle).</summary>
        internal static string ShortId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string[] patterns =
            {
                @"^PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}",
                @"^(USB|HID)\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}",
                @"^ACPI\\[^\\]+",
                @"^HDAUDIO\\FUNC_\d+&VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}",
            };
            foreach (string pattern in patterns)
            {
                Match m = Regex.Match(id, pattern, RegexOptions.IgnoreCase);
                if (m.Success) return m.Value;
            }
            return id.Length > 60 ? id.Substring(0, 60) : id;
        }

        static string Reason(int code)
        {
            switch (code)
            {
                case 1: return L.T("Mal configuré");
                case 3: return L.T("Pilote endommagé");
                case 10: return L.T("Ne démarre pas");
                case 12: return L.T("Ressources insuffisantes");
                case 14: return L.T("Redémarrage nécessaire");
                case 18: return L.T("Pilote à réinstaller");
                case 19: return L.T("Configuration endommagée");
                case 28: return L.T("Aucun pilote installé");
                case 31: return L.T("Pilote défaillant");
                case 32: return L.T("Pilote désactivé");
                case 37: return L.T("Pilote en échec");
                case 39: return L.T("Pilote manquant ou endommagé");
                case 40: return L.T("Pilote endommagé");
                case 41: return L.T("Matériel introuvable");
                case 43: return L.T("Arrêté par Windows");
                case 48: return L.T("Pilote bloqué, incompatible");
                case 52: return L.T("Pilote non signé");
                default: return L.F("Problème (code {0})", code);
            }
        }
    }
}
