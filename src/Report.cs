using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

namespace ScanPilotes
{
    /// <summary>Rapport texte, que l'ami peut envoyer s'il a besoin d'aide.</summary>
    public static class Report
    {
        public static string DefaultPath()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Path.Combine(desktop, "Scan Pilotes – " + DateTime.Now.ToString("yyyy-MM-dd HH'h'mm") + ".txt");
        }

        /// <summary>Titre, date et version de l'app (en tête de tout rapport).</summary>
        public static void Header(StringBuilder sb, DateTime date)
        {
            sb.AppendLine(L.F("Rapport Scan Pilotes – {0}", date.ToString("g", L.Culture)));
            sb.AppendLine(new string('=', 60));
            sb.AppendLine(L.F("Version  : Scan Pilotes {0}", AppUpdate.Current.ToString(3)));
        }

        public static string Build(ScanResult r)
        {
            var sb = new StringBuilder();
            Header(sb, r.Date);
            sb.AppendLine(L.F("PC       : {0}", r.System.PcName));
            sb.AppendLine(L.F("Système  : {0}", r.System.OsLabel));
            if (r.LastWindowsUpdate.HasValue)
                sb.AppendLine(L.F("Dernière mise à jour Windows installée : {0}", r.LastWindowsUpdate.Value.ToString("d", L.Culture)));

            Section(sb, L.T("Windows"), r.Of(Category.Windows), (r.WindowsChecked ? L.T("Rien à installer.") : L.T("Non vérifié.")));
            Section(sb, L.T("Pilotes (Windows Update)"), r.Of(Category.Driver), (r.WindowsChecked ? L.T("Rien à installer.") : L.T("Non vérifié.")));
            Section(sb, L.T("Applications"), r.Of(Category.App), (r.AppsChecked ? L.T("Toutes à jour.") : L.T("Non vérifié.")));
            Section(sb, L.T("À faire vous-même"), r.Of(Category.Manual), L.T("Rien."));
            Section(sb, L.T("Vérifié et à jour"), r.Of(Category.Info), L.T("Rien."));
            Section(sb, L.T("Pour aller plus loin"), r.Of(Category.Tip), L.T("Rien."));
            return sb.ToString();
        }

        /// <summary>
        /// Retire du rapport ce qui identifie la personne : nom d'utilisateur (et dossier personnel), noms du PC,
        /// adresses e-mail. Comparaison sans tenir compte des majuscules ; les noms trop courts (1-2 lettres) sont ignorés
        /// pour ne pas abîmer le texte.
        /// </summary>
        public static string Anonymize(string text, string userName, string profilePath, params string[] pcNames)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            // Du plus long au plus court : « bob.martin@… » et « BOB-PC » avant « bob » tout seul.
            text = System.Text.RegularExpressions.Regex.Replace(text,
                @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", "[e-mail]");
            foreach (string pc in pcNames)
                if (!string.IsNullOrEmpty(pc) && pc.Length > 2)
                    text = ReplaceIgnoreCase(text, pc, "[PC]");
            if (!string.IsNullOrEmpty(profilePath) && profilePath.Length > 3)
                text = ReplaceIgnoreCase(text, profilePath.TrimEnd('\\'), @"C:\Users\[utilisateur]");
            if (!string.IsNullOrEmpty(userName) && userName.Length > 2)
                text = ReplaceIgnoreCase(text, userName, "[utilisateur]");
            return text;
        }

        static string ReplaceIgnoreCase(string text, string find, string replacement)
        {
            // Mot entier seulement : un compte « admin » ne doit pas abîmer « administrateur ».
            return System.Text.RegularExpressions.Regex.Replace(text,
                @"(?<![\p{L}\p{N}])" + System.Text.RegularExpressions.Regex.Escape(find) + @"(?![\p{L}\p{N}])",
                replacement.Replace("$", "$$"), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        static void Section(StringBuilder sb, string name, List<UpdateItem> items, string emptyText)
        {
            sb.AppendLine();
            string title = name + " (" + items.Count + ")";
            sb.AppendLine(title);
            sb.AppendLine(new string('-', title.Length));
            if (items.Count == 0)
            {
                sb.AppendLine("  " + emptyText);
                return;
            }
            foreach (UpdateItem item in items)
            {
                sb.AppendLine("  • " + item.Title);
                if (!string.IsNullOrEmpty(item.Subtitle)) sb.AppendLine("      " + item.Subtitle);
                if (!string.IsNullOrEmpty(item.VersionText) && item.VersionText != item.Subtitle)
                    sb.AppendLine("      " + item.VersionText);
                if (!string.IsNullOrEmpty(item.WingetId)) sb.AppendLine("      winget : " + item.WingetId);
                if (!string.IsNullOrEmpty(item.TechInfo)) sb.AppendLine(L.F("      Identifiant : {0}", item.TechInfo));
                if (!string.IsNullOrEmpty(item.Link)) sb.AppendLine(L.F("      Lien : {0}", item.Link));
                if (item.State == ItemState.Done || item.State == ItemState.Failed)
                    sb.AppendLine(L.F("      Résultat : {0}", item.StateText));
                if (!string.IsNullOrEmpty(item.ErrorCode)) sb.AppendLine(L.F("      Code d’erreur : {0}", item.ErrorCode));
            }
        }
    }
}
