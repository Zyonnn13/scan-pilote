using System;

namespace ScanPilotes.Services
{
    /// <summary>
    /// « Quoi de neuf » : montré une fois sur l'accueil après une mise à jour de Scan Pilotes.
    /// Une nouvelle installation note la version comme déjà vue (rien à montrer la première fois).
    /// </summary>
    public static class WhatsNew
    {
        public static readonly string[] Lines =
        {
            "Ton PC a une note de santé sur 100, visible dès l’accueil.",
            "Les vraies icônes de tes applis apparaissent dans les listes.",
            "Une icône près de l’horloge est verte quand tout est à jour, orange sinon.",
            "Tu choisis le jour et l’heure des vérifications dans « Paramètres ».",
            "Rien ne s’installe pendant un jeu ou une vidéo en plein écran.",
            "La couleur des boutons suit celle de Windows.",
        };

        public static string Title
        {
            get { return "Nouveau dans Scan Pilotes " + AppUpdate.Current.ToString(2); }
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
