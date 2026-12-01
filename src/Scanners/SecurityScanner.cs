using System;
using System.Collections.Generic;
using System.Management;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Sécurité du PC : un antivirus actif et à jour, le pare-feu activé, les mises à jour automatiques de Windows pas coupées.
    /// Chaque problème devient une chose « à faire toi-même » marquée Security (tuile « Sécurité » du résultat).
    /// </summary>
    public static class SecurityScanner
    {
        public class Antivirus
        {
            public string Name;
            public bool Enabled, UpToDate;
        }

        public static List<UpdateItem> Check()
        {
            var items = new List<UpdateItem>();

            List<Antivirus> avs = Antiviruses();
            if (avs != null)
            {
                bool anyOn = avs.Exists(a => a.Enabled);
                Antivirus outdated = avs.Find(a => a.Enabled && !a.UpToDate);
                if (!anyOn)
                    items.Add(Problem("Aucun antivirus n’est actif",
                        "Ton PC n’est pas protégé contre les virus. Réactive la protection de Microsoft Defender.",
                        "Ouvrir la sécurité Windows", "windowsdefender://threat/", "Antivirus", "Désactivé"));
                else if (outdated != null && !avs.Exists(a => a.Enabled && a.UpToDate))
                    items.Add(Problem("L’antivirus n’est pas à jour",
                        outdated.Name + " ne connaît pas les derniers virus. Lance sa mise à jour.",
                        "Ouvrir la sécurité Windows", "windowsdefender://threat/", "Antivirus", "Pas à jour"));
            }

            if (!FirewallOn())
                items.Add(Problem("Le pare-feu de Windows est désactivé",
                    "Le pare-feu bloque les connexions dangereuses venant d’Internet. Réactive-le.",
                    "Ouvrir le pare-feu", "windowsdefender://network/", "Pare-feu", "Désactivé"));

            if (AutomaticUpdatesOff())
                items.Add(Problem("Les mises à jour automatiques de Windows sont coupées",
                    "Windows ne s’installe plus les correctifs de sécurité tout seul. Scan Pilotes le fera, mais seulement quand tu le lances.",
                    "Ouvrir Windows Update", "ms-settings:windowsupdate-options", "Mises à jour auto", "Coupées"));
            return items;
        }

        static UpdateItem Problem(string title, string text, string action, string link, string shortTitle, string shortText)
        {
            UpdateItem item = UpdateItem.Todo(title, text, 85, ActionKind.OpenLink, action, link);
            item.Security = true;
            item.ShortTitle = shortTitle;
            item.ShortText = shortText;
            item.ShortAction = "Ouvrir";
            return item;
        }

        /// <summary>Antivirus déclarés au Centre de sécurité de Windows (null si impossible à savoir).</summary>
        static List<Antivirus> Antiviruses()
        {
            try
            {
                var list = new List<Antivirus>();
                var searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
                foreach (ManagementBaseObject o in searcher.Get())
                {
                    uint state = Convert.ToUInt32(o["productState"]);
                    var av = new Antivirus();
                    av.Name = SystemScanner.Clean(o["displayName"]);
                    av.Enabled = IsEnabled(state);
                    av.UpToDate = IsUpToDate(state);
                    list.Add(av);
                }
                Log.Write("Sécurité : " + (list.Count == 0 ? "aucun antivirus déclaré"
                    : string.Join(", ", list.ConvertAll(a => a.Name + (a.Enabled ? " actif" : " inactif") + (a.UpToDate ? "" : " (pas à jour)")))));
                return list.Count > 0 ? list : null;   // liste vide : Centre de sécurité indisponible (Windows Server…)
            }
            catch (Exception ex)
            {
                Log.Error("sécurité : antivirus", ex);
                return null;
            }
        }

        /// <summary>productState du Centre de sécurité : l'octet du milieu vaut 0x10 ou 0x11 quand la protection est active.</summary>
        internal static bool IsEnabled(uint productState)
        {
            uint scanner = (productState >> 8) & 0xFF;
            return scanner == 0x10 || scanner == 0x11;
        }

        /// <summary>Dernier octet : 0x00 = définitions à jour, 0x10 = pas à jour.</summary>
        internal static bool IsUpToDate(uint productState)
        {
            return (productState & 0xFF) == 0x00;
        }

        /// <summary>Pare-feu actif : celui de Windows (profils privé et public) ou un autre déclaré actif.</summary>
        static bool FirewallOn()
        {
            try
            {
                var searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT productState FROM FirewallProduct");
                foreach (ManagementBaseObject o in searcher.Get())
                    if (IsEnabled(Convert.ToUInt32(o["productState"]))) return true;
            }
            catch { }

            const string root = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey std = hklm.OpenSubKey(root + "StandardProfile"))
                using (RegistryKey pub = hklm.OpenSubKey(root + "PublicProfile"))
                {
                    if (std == null || pub == null) return true;   // inconnu : on ne signale rien
                    bool on = Convert.ToInt32(std.GetValue("EnableFirewall", 1)) == 1 && Convert.ToInt32(pub.GetValue("EnableFirewall", 1)) == 1;
                    if (!on) Log.Write("Sécurité : pare-feu de Windows désactivé");
                    return on;
                }
            }
            catch (Exception ex)
            {
                Log.Error("sécurité : pare-feu", ex);
                return true;
            }
        }

        /// <summary>Mises à jour automatiques coupées par une stratégie (NoAutoUpdate) ou réglées sur « jamais ».</summary>
        static bool AutomaticUpdatesOff()
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey au = hklm.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"))
                {
                    if (au == null) return false;
                    bool off = Convert.ToInt32(au.GetValue("NoAutoUpdate", 0)) == 1 || Convert.ToInt32(au.GetValue("AUOptions", 0)) == 1;
                    if (off) Log.Write("Sécurité : mises à jour automatiques coupées par une stratégie");
                    return off;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
