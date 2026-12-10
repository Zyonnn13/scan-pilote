namespace ScanPilotes.Services
{
    /// <summary>
    /// Le tutoriel (lien « Comment ça marche ? » de l'accueil) : un dessin, un titre et une phrase par étape.
    /// Les dessins (assets\tuto\tuto-N.png) sont créés par tools\tutorial\tutoriel.ps1 et inclus dans l'exe.
    /// </summary>
    public static class Tutorial
    {
        public class Step
        {
            public string Title, Text;
            public Step(string title, string text) { Title = title; Text = text; }
        }

        public static Step[] Steps
        {
            get
            {
                return new[]
                {
                    new Step(L.T("Cliquez sur « Analyser mon PC »"),
                             L.T("Scan Pilotes regarde ce qui manque sur votre PC. Rien n’est installé à ce moment-là.")),
                    new Step(L.T("Attendez 1 à 3 minutes"),
                             L.T("L’app vérifie Windows, les pilotes et vos applications.")),
                    new Step(L.T("Cliquez sur « Tout mettre à jour »"),
                             L.T("Vous voyez la liste de ce qui manque, puis vous installez tout d’un coup.")),
                    new Step(L.T("Cliquez sur « Installer », puis « Oui »"),
                             L.T("Gardez le point de restauration coché, par sécurité. Windows demande ensuite votre accord, et l’app se rouvre toute seule.")),
                    new Step(L.T("L’installation se fait toute seule"),
                             L.T("Vous pouvez utiliser votre PC pendant ce temps, mais ne l’éteignez pas.")),
                    new Step(L.T("C’est fini !"),
                             L.T("Redémarrez le PC si l’app vous le demande. Ensuite, elle vous prévient chaque semaine s’il y a du nouveau.")),
                };
            }
        }

        /// <summary>Nom de la ressource du dessin de l'étape (0 = première), dans la langue de l'app.</summary>
        public static string ImageResource(int index)
        {
            return "ScanPilotes.tuto-" + (L.English ? "en-" : "") + (index + 1) + ".png";
        }
    }
}
