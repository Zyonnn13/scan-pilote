namespace ScanPilotes
{
    /// <summary>
    /// Catégorie d'affichage d'un élément trouvé par un scanner.
    /// Info = vérifié et à jour (affiché seulement dans le détail).
    /// </summary>
    public enum Category { Windows, Driver, App, Manual, Tip, Info }

    /// <summary>D'où vient l'élément, et donc qui sait l'installer automatiquement.</summary>
    public enum Source { None, WindowsUpdate, Winget }

    /// <summary>Ce que fait le bouton d'un élément « à faire toi-même ».</summary>
    public enum ActionKind { None, OpenLink, Restart, InstallWinget, CleanDisk, IgnoreApp, StartupApps, Battery, Windows11, ManualApps }

    public enum ItemState { Waiting, Running, Done, Failed }

    /// <summary>
    /// Le format commun : chaque scanner renvoie une liste de UpdateItem,
    /// et l'interface se contente d'afficher cette liste.
    /// </summary>
    public class UpdateItem
    {
        public Category Category;
        public Source Source;

        public string Title = "";
        public string Subtitle;
        /// <summary>Info technique (identifiant matériel…) : affichée dans le détail et le rapport.</summary>
        public string TechInfo;
        public string CurrentVersion;
        public string NewVersion;
        public bool Important;
        /// <summary>Ordre d'affichage dans une catégorie (plus grand = plus haut).</summary>
        public int Priority;

        public ActionKind Action;
        public string ActionText;
        public string Link;

        // Version courte, pour les lignes compactes de l'écran « détail ».
        public string ShortTitle;
        public string ShortText;
        public string ShortAction;

        /// <summary>Si renseigné, l'élément apparaît aussi dans la section « Pilotes » du détail (texte orange).</summary>
        public string DriverRowTitle;
        public string DriverRowText;

        /// <summary>Une vérification n'a pas pu se faire (pas d'Internet…) : affiché en note sous le résumé.</summary>
        public bool IsCheckError;
        /// <summary>Problème de sécurité (antivirus, pare-feu…) : compté dans la tuile « Sécurité ».</summary>
        public bool Security;
        /// <summary>Ce qui va bien, en quelques mots (« Disque en bon état ») : montré dans « Tout va bien ». Null sinon.</summary>
        public string Good;
        /// <summary>Rien à réparer, juste à savoir (batterie usée) : n'enlève pas de points à la note.</summary>
        public bool Unfixable;
        /// <summary>Pourcentage à montrer (batterie).</summary>
        public int Percent;
        /// <summary>Coché pour l'installation (écran « Choisir »).</summary>
        public bool Selected = true;
        /// <summary>Mise à jour du BIOS ou d'un autre micrologiciel : une coupure au milieu peut bloquer le PC. Décochée par défaut.</summary>
        public bool Firmware;
        /// <summary>Pourquoi elle n'est pas cochée d'office (« a échoué 2 fois »), ou null.</summary>
        public string Warning;
        /// <summary>Phrase complète de la note, ex. « Les applications n’ont pas pu être vérifiées : … ».</summary>
        public string Reason;
        /// <summary>Code d'erreur technique, écrit seulement dans le rapport.</summary>
        public string ErrorCode;

        /// <summary>Objet Windows Update (IUpdate) pour l'installation.</summary>
        [System.Web.Script.Serialization.ScriptIgnore]
        public object Payload;
        /// <summary>Identifiant Windows Update, pour retrouver la mise à jour dans l'app relancée en administrateur.</summary>
        public string UpdateId;
        public string WingetId;
        /// <summary>Appli désinstallée par une mise à jour ratée : à réinstaller (« winget install »).</summary>
        public bool Reinstall;
        /// <summary>Échec parce que l'appli était ouverte : « Réessayer » la fermera d'abord.</summary>
        public bool InUse;
        /// <summary>Échec qui se reproduira à chaque fois : l'appli passe dans « À faire toi-même ».</summary>
        public bool Permanent;

        /// <summary>Taille du téléchargement en octets (0 : inconnue ; seul Windows Update la donne).</summary>
        public long Bytes;

        public ItemState State = ItemState.Waiting;
        /// <summary>Avancement de l'installation en cours, de 0 à 1 (reste à 0 si l'installateur ne le dit pas).</summary>
        [System.Web.Script.Serialization.ScriptIgnore]
        public double Progress;
        public string StateText;

        public bool IsAuto { get { return Source != ScanPilotes.Source.None; } }

        public string VersionText
        {
            get
            {
                bool hasCur = !string.IsNullOrEmpty(CurrentVersion);
                bool hasNew = !string.IsNullOrEmpty(NewVersion);
                if (hasCur && hasNew) return CurrentVersion + "  →  " + NewVersion;
                if (hasNew) return "Version " + NewVersion;
                return hasCur ? CurrentVersion : "";
            }
        }

        public string Description
        {
            get { return !string.IsNullOrEmpty(Subtitle) ? Subtitle : VersionText; }
        }

        /// <summary>Crée un élément « à faire toi-même ».</summary>
        public static UpdateItem Todo(string title, string subtitle, int priority, ActionKind action, string actionText, string link)
        {
            var item = new UpdateItem();
            item.Category = Category.Manual;
            item.Title = title;
            item.Subtitle = subtitle;
            item.Priority = priority;
            item.Action = action;
            item.ActionText = actionText;
            item.Link = link;
            return item;
        }

        /// <summary>Crée un conseil (affiché seulement dans le détail, non compté).</summary>
        public static UpdateItem Tip(string title, string subtitle, string actionText, string link)
        {
            var item = Todo(title, subtitle, 0, link == null ? ActionKind.None : ActionKind.OpenLink, actionText, link);
            item.Category = Category.Tip;
            return item;
        }

        /// <summary>Crée une note « vérification impossible ».</summary>
        public static UpdateItem CheckError(string title, string reason, string errorCode)
        {
            var item = Todo(title, reason, 10, ActionKind.None, null, null);
            item.IsCheckError = true;
            item.Reason = reason;
            item.ErrorCode = errorCode;
            return item;
        }

        /// <summary>Texte de la ligne compacte du détail.</summary>
        public string DetailText
        {
            get
            {
                if (!string.IsNullOrEmpty(ShortText)) return ShortText;
                if (!string.IsNullOrEmpty(CurrentVersion) && !string.IsNullOrEmpty(NewVersion)) return CurrentVersion + " → " + NewVersion;
                return Description;
            }
        }
    }
}
