using System;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Le tutoriel affiché à la première ouverture : un dessin, un titre et une phrase par étape.
    /// Les dessins (assets\tuto\tuto-N.png) sont créés par tools\tutorial\tutoriel.ps1 et inclus dans l'exe.
    /// </summary>
    public static class Tutorial
    {
        public class Step
        {
            public string Title, Text;
            public Step(string title, string text) { Title = title; Text = text; }
        }

        public static readonly Step[] Steps =
        {
            new Step("Clique sur « Analyser mon PC »",
                     "Scan Pilotes regarde ce qui manque sur ton PC. Rien n’est installé à ce moment-là."),
            new Step("Attends 1 à 3 minutes",
                     "L’app vérifie Windows, les pilotes et tes applications."),
            new Step("Clique sur « Tout mettre à jour »",
                     "Tu vois la liste de ce qui manque, puis tu installes tout d’un coup."),
            new Step("Clique sur « Oui »",
                     "Windows demande ton accord pour installer les mises à jour. L’app se rouvre ensuite toute seule."),
            new Step("L’installation se fait toute seule",
                     "Tu peux utiliser ton PC pendant ce temps, mais ne l’éteins pas."),
            new Step("C’est fini !",
                     "Redémarre le PC si l’app te le demande. Ensuite, elle te prévient chaque semaine s’il y a du nouveau."),
        };

        /// <summary>Nom de la ressource du dessin de l'étape (0 = première).</summary>
        public static string ImageResource(int index)
        {
            return "ScanPilotes.tuto-" + (index + 1) + ".png";
        }

        const string RegistryPath = @"Software\ScanPilotes";

        /// <summary>Faux pour l'aperçu des écrans (tools\ui-preview), qui ne doit pas afficher le tutoriel tout seul.</summary>
        public static bool ShowOnFirstLaunch = true;

        public static bool Seen()
        {
            if (!ShowOnFirstLaunch) return true;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                    return k != null && k.GetValue("TutorielVu") != null;
            }
            catch
            {
                return true;   // en cas de doute, on ne l'impose pas
            }
        }

        public static void MarkSeen()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue("TutorielVu", 1);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement du tutoriel vu", ex);
            }
        }
    }
}
