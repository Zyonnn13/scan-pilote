using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Sur Windows 10 : le PC peut-il passer à Windows 11 ? C'est Windows lui-même qui le dit : il évalue le PC
    /// en arrière-plan et note sa réponse (UpgEx = Green ou Red) et la raison (RedReason) dans le registre.
    /// On ne devine pas : sans réponse de Windows, on renvoie vers l'outil de vérification de Microsoft.
    /// </summary>
    public static class Windows11Scanner
    {
        public enum Answer { Unknown, Yes, No }

        public class Result
        {
            public Answer Answer;
            /// <summary>Ce qui bloque, en clair (vide si compatible ou inconnu).</summary>
            public List<string> Reasons = new List<string>();
            /// <summary>Seulement des réglages du PC (TPM, démarrage sécurisé) : souvent activables.</summary>
            public bool MaybeFixable;
        }

        /// <summary>Aperçu et démo : répondre ceci au lieu de lire le registre.</summary>
        public static Result Forced;

        public static Result Check()
        {
            if (Forced != null) return Forced;
            var seen = new List<KeyValuePair<string, string[]>>();
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey root = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\TargetVersionUpgradeExperienceIndicators"))
                    if (root != null)
                        foreach (string name in root.GetSubKeyNames())
                            using (RegistryKey k = root.OpenSubKey(name))
                            {
                                string verdict = k.GetValue("UpgEx") as string;
                                // (Les versions de Windows 10 sont aussi dans la liste : elles ne disent rien sur Windows 11.)
                                if (string.IsNullOrEmpty(verdict) || IsWindows10(name)) continue;
                                object reasons = k.GetValue("RedReason");
                                seen.Add(new KeyValuePair<string, string[]>(verdict, reasons as string[] ?? new[] { Convert.ToString(reasons) }));
                            }
            }
            catch (Exception ex)
            {
                Log.Error("compatibilité Windows 11", ex);
            }
            Result r = From(seen);
            Log.Write("Windows 11 : " + r.Answer + (r.Reasons.Count > 0 ? " (" + string.Join(", ", r.Reasons) + ")" : ""));
            return r;
        }

        /// <summary>« 19H1 », « 20H1 », « 21H1 »… ou VB (la base de Windows 10 2004 à 22H2).</summary>
        internal static bool IsWindows10(string version)
        {
            string v = (version ?? "").ToUpperInvariant();
            return v.StartsWith("RS") || v.StartsWith("19H") || v.StartsWith("20H") || v.StartsWith("21H1") || v.StartsWith("VB") || v == "UNV";
        }

        internal static Result From(List<KeyValuePair<string, string[]>> seen)
        {
            var r = new Result();
            if (seen.Any(s => s.Key.Equals("Green", StringComparison.OrdinalIgnoreCase) || s.Key.Equals("Yellow", StringComparison.OrdinalIgnoreCase)))
            {
                r.Answer = Answer.Yes;
                return r;
            }
            List<string> red = seen.Where(s => s.Key.Equals("Red", StringComparison.OrdinalIgnoreCase)).SelectMany(s => s.Value)
                                   .Where(x => !string.IsNullOrEmpty(x) && x != "None").Select(x => x.ToLowerInvariant()).Distinct().ToList();
            if (!seen.Any(s => s.Key.Equals("Red", StringComparison.OrdinalIgnoreCase))) return r;
            r.Answer = Answer.No;
            bool settings = false, hardware = false;
            foreach (string x in red)
            {
                if (x.Contains("tpm")) { r.Reasons.Add(L.T("la puce de sécurité (TPM) est absente ou désactivée")); settings = true; }
                else if (x.Contains("secureboot") || x.Contains("uefi")) { r.Reasons.Add(L.T("le démarrage sécurisé n’est pas disponible")); settings = true; }
                else if (x.Contains("cpu") || x.Contains("processor")) { r.Reasons.Add(L.T("le processeur est trop ancien")); hardware = true; }
                else if (x.Contains("memory") || x.Contains("ram")) { r.Reasons.Add(L.T("il n’a pas assez de mémoire")); hardware = true; }
                else if (x.Contains("disk") || x.Contains("drive") || x.Contains("storage")) { r.Reasons.Add(L.T("le disque est trop petit")); hardware = true; }
                else hardware = true;
            }
            r.Reasons = r.Reasons.Distinct().ToList();
            r.MaybeFixable = settings && !hardware;
            return r;
        }
    }
}
