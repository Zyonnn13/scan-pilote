using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Réglages de l'écran « Paramètres », gardés dans HKCU\Software\ScanPilotes
    /// (supprimés à la désinstallation). En mode démo, rien n'est enregistré.
    /// </summary>
    public static class Settings
    {
        const string RegistryPath = @"Software\ScanPilotes";
        /// <summary>Mode démo : les réglages changent pour la session, sans rien écrire.</summary>
        static readonly Dictionary<string, object> DemoValues = new Dictionary<string, object>();

        public enum ThemeChoice { Auto, Light, Dark }

        /// <summary>Créer un point de restauration avant d'installer (oui par défaut).</summary>
        public static bool RestorePoint
        {
            get { return GetBool("PointDeRestauration", true); }
            set { SetBool("PointDeRestauration", value); }
        }

        /// <summary>Demander au Microsoft Store de mettre ses applis à jour après l'installation (oui par défaut).</summary>
        public static bool StoreApps
        {
            get { return GetBool("AppsDuStore", true); }
            set { SetBool("AppsDuStore", value); }
        }

        /// <summary>Signaler quand les photos et documents ne sont pas sauvegardés (oui par défaut).</summary>
        public static bool BackupReminder
        {
            get { return GetBool("RappelSauvegarde", true); }
            set { SetBool("RappelSauvegarde", value); }
        }

        /// <summary>Signaler quand trop de programmes se lancent au démarrage (oui par défaut).</summary>
        public static bool StartupAdvice
        {
            get { return GetBool("ConseilDemarrage", true); }
            set { SetBool("ConseilDemarrage", value); }
        }

        public static ThemeChoice Theme
        {
            get
            {
                string v = GetString("Apparence");
                return v == "clair" ? ThemeChoice.Light : v == "sombre" ? ThemeChoice.Dark : ThemeChoice.Auto;
            }
            set { SetString("Apparence", value == ThemeChoice.Light ? "clair" : value == ThemeChoice.Dark ? "sombre" : "auto"); }
        }

        /// <summary>Le choix d'apparence pour Theme.Init : null = comme Windows.</summary>
        public static bool? ForceDark
        {
            get
            {
                ThemeChoice t = Theme;
                return t == ThemeChoice.Auto ? (bool?)null : t == ThemeChoice.Dark;
            }
        }

        static bool GetBool(string name, bool fallback)
        {
            object demo;
            if (Demo.Enabled && DemoValues.TryGetValue(name, out demo)) return (int)demo != 0;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    object v = k != null ? k.GetValue(name) : null;
                    return v is int ? (int)v != 0 : fallback;
                }
            }
            catch
            {
                return fallback;
            }
        }

        static void SetBool(string name, bool value)
        {
            Set(name, value ? 1 : 0, RegistryValueKind.DWord);
            Log.Write("Paramètre « " + name + " » : " + (value ? "oui" : "non"));
        }

        static string GetString(string name)
        {
            object demo;
            if (Demo.Enabled && DemoValues.TryGetValue(name, out demo)) return demo as string;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                    return k != null ? k.GetValue(name) as string : null;
            }
            catch
            {
                return null;
            }
        }

        static void SetString(string name, string value)
        {
            Set(name, value, RegistryValueKind.String);
            Log.Write("Paramètre « " + name + " » : " + value);
        }

        static void Set(string name, object value, RegistryValueKind kind)
        {
            if (Demo.Enabled)
            {
                DemoValues[name] = value;
                return;
            }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue(name, value, kind);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement du paramètre " + name, ex);
            }
        }
    }
}
