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
                    items.Add(Problem(L.T("Aucun antivirus n’est actif"),
                        L.T("Votre PC n’est pas protégé contre les virus. Réactivez la protection de Microsoft Defender."),
                        L.T("Ouvrir la sécurité Windows"), "windowsdefender://threat/", L.T("Antivirus"), L.T("Désactivé")));
                else if (outdated != null && !avs.Exists(a => a.Enabled && a.UpToDate))
                    items.Add(Problem(L.T("L’antivirus n’est pas à jour"),
                        L.F("{0} ne connaît pas les derniers virus. Lancez sa mise à jour.", outdated.Name),
                        L.T("Ouvrir la sécurité Windows"), "windowsdefender://threat/", L.T("Antivirus"), L.T("Pas à jour")));
            }

            if (!FirewallOn())
                items.Add(Problem(L.T("Le pare-feu de Windows est désactivé"),
                    L.T("Le pare-feu bloque les connexions dangereuses venant d’Internet. Réactivez-le."),
                    L.T("Ouvrir le pare-feu"), "windowsdefender://network/", L.T("Pare-feu"), L.T("Désactivé")));

            if (AutomaticUpdatesOff())
                items.Add(Problem(L.T("Les mises à jour automatiques de Windows sont coupées"),
                    L.T("Windows n’installe plus les correctifs de sécurité tout seul. Scan Pilotes le fera, mais seulement quand vous le lancerez."),
                    L.T("Ouvrir Windows Update"), "ms-settings:windowsupdate-options", L.T("Mises à jour auto"), L.T("Coupées")));
            if (items.Count == 0 && avs != null)
            {
                UpdateItem good = UpdateItem.Tip(L.T("Sécurité"), L.T("Antivirus et pare-feu actifs"), null, null);
                good.Good = L.T("Antivirus et pare-feu actifs");
                items.Add(good);
            }
            return items;
        }

        static UpdateItem Problem(string title, string text, string action, string link, string shortTitle, string shortText)
        {
            UpdateItem item = UpdateItem.Todo(title, text, 85, ActionKind.OpenLink, action, link);
            item.Security = true;
            item.ShortTitle = shortTitle;
            item.ShortText = shortText;
            item.ShortAction = L.T("Ouvrir");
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
