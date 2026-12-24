using System;

namespace ScanPilotes.Services
{
    /// <summary>
    /// « Quoi de neuf » : montré une fois sur l'accueil après une mise à jour de PC Tiptop.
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
                    L.T("Scan Pilotes s’appelle maintenant PC Tiptop. C’est la même app, avec tous vos réglages."),
                    L.T("Un vrai bilan de santé : ce qu’il faut régler, et ce qui va déjà bien."),
                    L.T("Coupez en un clic les programmes qui se lancent avec le PC. Rien n’est supprimé."),
                    L.T("Avant d’installer, l’app montre la taille, la durée et la place libre, et propose un point de restauration."),
                    L.T("Si quelque chose ne va plus après une mise à jour, l’app vous aide à revenir en arrière."),
                };
            }
        }

        public static string Title
        {
            get { return L.F("Nouveau dans PC Tiptop {0}", AppUpdate.Current.ToString(2)); }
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
