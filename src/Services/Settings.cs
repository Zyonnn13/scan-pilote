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

        /// <summary>
        /// Date du dernier point de restauration vu par Scan Pilotes (null : aucun). Notée pendant l'installation,
        /// car Windows ne laisse lire la liste qu'à un administrateur.
        /// </summary>
        public static DateTime? LastRestorePoint
        {
            get
            {
                DateTime d;
                return DateTime.TryParseExact(GetString("DernierPointDeRestauration"), "s", System.Globalization.CultureInfo.InvariantCulture,
                                              System.Globalization.DateTimeStyles.None, out d) ? d : (DateTime?)null;
            }
            set { SetString("DernierPointDeRestauration", value.HasValue ? value.Value.ToString("s") : ""); }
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

        /// <summary>Signaler une batterie usée (oui par défaut ; « Ne plus me le rappeler » le coupe).</summary>
        public static bool BatteryAdvice
        {
            get { return GetBool("ConseilBatterie", true); }
            set { SetBool("ConseilBatterie", value); }
        }

        /// <summary>Rappeler qu'un PC incompatible avec Windows 11 reste sur Windows 10 (oui par défaut).</summary>
        public static bool Windows10Advice
        {
            get { return GetBool("ConseilWindows10", true); }
            set { SetBool("ConseilWindows10", value); }
        }

        /// <summary>Utiliser la couleur d'accentuation de Windows pour les boutons et les liens (oui par défaut).</summary>
        public static bool WindowsAccent
        {
            get { return GetBool("CouleurDeWindows", true); }
            set { SetBool("CouleurDeWindows", value); }
        }

        /// <summary>Ne rien installer ni afficher pendant un jeu ou une vidéo en plein écran (oui par défaut).</summary>
        public static bool GameMode
        {
            get { return GetBool("ModeJeu", true); }
            set { SetBool("ModeJeu", value); }
        }

        /// <summary>Icône près de l'horloge, verte ou orange selon l'état du PC (oui par défaut).</summary>
        public static bool TrayIcon
        {
            get { return GetBool("IconeHorloge", true); }
            set { SetBool("IconeHorloge", value); }
        }

        /// <summary>L'astuce « glisse l'icône près de l'horloge » a déjà été montrée.</summary>
        public static bool TrayTipShown
        {
            get { return GetBool("AstuceIconeVue", false); }
            set { SetBool("AstuceIconeVue", value); }
        }

        /// <summary>Jour du rappel et du mode automatique (samedi par défaut).</summary>
        public static DayOfWeek ScheduleDay
        {
            get
            {
                int v = GetInt("JourDuRappel", (int)DayOfWeek.Saturday);
                return v >= 0 && v <= 6 ? (DayOfWeek)v : DayOfWeek.Saturday;
            }
            set { SetInt("JourDuRappel", (int)value); }
        }

        /// <summary>Heure du rappel et du mode automatique (12 h par défaut).</summary>
        public static int ScheduleHour
        {
            get
            {
                int v = GetInt("HeureDuRappel", 12);
                return v >= 0 && v <= 23 ? v : 12;
            }
            set { SetInt("HeureDuRappel", value); }
        }

        /// <summary>
        /// L'utilisateur a dit « C'est mon PC personnel » alors que le PC semble géré par une organisation :
        /// Scan Pilotes installe quand même (non par défaut).
        /// </summary>
        public static bool PersonalPc
        {
            get { return GetBool("PcPersonnel", false); }
            set { SetBool("PcPersonnel", value); }
        }

        /// <summary>Langue : « fr », « en », ou autre chose (null) pour suivre Windows.</summary>
        public static string Language
        {
            get { return GetString("Langue"); }
            set { SetString("Langue", value); }
        }

        /// <summary>Dernière version dont « Quoi de neuf » a été vu (null : jamais ouvert).</summary>
        public static string LastSeenVersion
        {
            get { return GetString("VersionVue"); }
            set { SetString("VersionVue", value); }
        }



        /// <summary>« samedi » en français, « Saturday » en anglais.</summary>
        public static string DayName(DayOfWeek day)
        {
            return L.Culture.DateTimeFormat.GetDayName(day);   // déjà en minuscules en français
        }

        /// <summary>« le samedi vers 12 h ».</summary>
        public static string ScheduleText
        {
            get { return L.F("le {0} vers {1} h", DayName(ScheduleDay), ScheduleHour); }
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
                using (RegistryKey k = UserProfile.Open(RegistryPath))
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

        static int GetInt(string name, int fallback)
        {
            object demo;
            if (Demo.Enabled && DemoValues.TryGetValue(name, out demo)) return (int)demo;
            try
            {
                using (RegistryKey k = UserProfile.Open(RegistryPath))
                {
                    object v = k != null ? k.GetValue(name) : null;
                    return v is int ? (int)v : fallback;
                }
            }
            catch
            {
                return fallback;
            }
        }

        static void SetInt(string name, int value)
        {
            Set(name, value, RegistryValueKind.DWord);
            Log.Write("Paramètre « " + name + " » : " + value);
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
                using (RegistryKey k = UserProfile.Open(RegistryPath))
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
                using (RegistryKey k = UserProfile.Create(RegistryPath))
                    k.SetValue(name, value, kind);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement du paramètre " + name, ex);
            }
        }
    }
}
