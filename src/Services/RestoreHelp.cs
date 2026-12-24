using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>La restauration de Windows : est-elle activée, où la régler, et comment revenir en arrière.</summary>
    public static class RestoreHelp
    {
        /// <summary>
        /// Vrai si Windows ne peut pas créer de point de restauration (« protection du système » désactivée).
        /// Faux si c'est activé ou si on ne sait pas (dans le doute, on essaie : l'échec sera affiché).
        /// </summary>
        public static bool ProtectionOff
        {
            get
            {
                if (Demo.Enabled) return DemoProtectionOff;
                return IsOff(Read(@"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR"),
                             Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval"));
            }
        }

        /// <summary>Démo et aperçu : faire comme si la protection était désactivée.</summary>
        public static bool DemoProtectionOff;

        internal static bool IsOff(object policy, object interval)
        {
            if (policy is int && (int)policy != 0) return true;
            return interval is int && (int)interval == 0;
        }

        static object Read(string path, string name)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(path))
                    return k != null ? k.GetValue(name) : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>L'outil de Windows qui remet le PC comme avant (il demande lui-même l'accord).</summary>
        public static bool OpenRestore() { return Open("rstrui.exe"); }

        /// <summary>Le réglage « Protection du système » de Windows.</summary>
        public static bool OpenProtection() { return Open("SystemPropertiesProtection.exe"); }

        /// <summary>Faux si l'outil n'a pas pu s'ouvrir (l'accord refusé n'est pas une erreur).</summary>
        static bool Open(string exe)
        {
            if (Demo.Enabled) return true;
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe)) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                const int cancelled = 1223;
                var win = ex as Win32Exception;
                if (win != null && win.NativeErrorCode == cancelled) return true;
                Log.Error("ouverture de " + exe, ex);
                return false;
            }
        }
    }
}
