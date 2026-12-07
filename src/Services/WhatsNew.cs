using System;

namespace ScanPilotes.Services
{
    /// <summary>
    /// « Quoi de neuf » : montré une fois sur l'accueil après une mise à jour de Scan Pilotes.
    /// Une nouvelle installation note la version comme déjà vue (rien à montrer la première fois).
    /// </summary>
    public static class WhatsNew
    {
        public static string[] Lines
        {
            get
            {
                return new[]
                {
                    L.T("Scan Pilotes existe maintenant en anglais (Paramètres → Langue)."),
                    L.T("Sur un PC d’entreprise ou d’école, l’app analyse sans rien installer."),
                    L.T("Un compte sans droits administrateur est guidé pas à pas."),
                    L.T("Messages plus clairs quand un antivirus bloque une installation."),
                    L.T("Nouveau : « Signaler un problème », avec un rapport sans votre nom."),
                };
            }
        }

        public static string Title
        {
            get { return L.F("Nouveau dans Scan Pilotes {0}", AppUpdate.Current.ToString(2)); }
        }

        public static bool ShouldShow()
        {
            return ShouldShow(Settings.LastSeenVersion, AppUpdate.Current);
        }

        internal static bool ShouldShow(string seen, Version current)
        {
            if (string.IsNullOrEmpty(seen)) return true;   // mis à jour depuis une version d'avant « Quoi de neuf »
            Version v;
            if (!Version.TryParse(seen, out v)) return true;
            return new Version(v.Major, v.Minor) < new Version(current.Major, current.Minor);
        }

        public static void MarkSeen()
        {
            Settings.LastSeenVersion = AppUpdate.Current.ToString(3);
        }
    }
}
