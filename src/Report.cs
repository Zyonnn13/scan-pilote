using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ScanPilotes.Scanners;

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

        public static string Build(ScanResult r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Rapport Scan Pilotes – " + r.Date.ToString("dd/MM/yyyy HH:mm"));
            sb.AppendLine(new string('=', 60));
            sb.AppendLine("PC       : " + r.System.PcName);
            sb.AppendLine("Système  : " + r.System.OsLabel);
            if (r.LastWindowsUpdate.HasValue)
                sb.AppendLine("Dernière mise à jour Windows installée : " + r.LastWindowsUpdate.Value.ToString("dd/MM/yyyy"));

            Section(sb, "Windows", r.Of(Category.Windows), r.WindowsChecked ? "Rien à installer." : "Non vérifié.");
            Section(sb, "Pilotes (Windows Update)", r.Of(Category.Driver), r.WindowsChecked ? "Rien à installer." : "Non vérifié.");
            Section(sb, "Applications", r.Of(Category.App), r.AppsChecked ? "Toutes à jour." : "Non vérifié.");
            Section(sb, "À faire toi-même", r.Of(Category.Manual), "Rien.");
            Section(sb, "Vérifié et à jour", r.Of(Category.Info), "Rien.");
            Section(sb, "Pour aller plus loin", r.Of(Category.Tip), "Rien.");
            return sb.ToString();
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
                if (!string.IsNullOrEmpty(item.TechInfo)) sb.AppendLine("      Identifiant : " + item.TechInfo);
                if (!string.IsNullOrEmpty(item.Link)) sb.AppendLine("      Lien : " + item.Link);
                if (item.State == ItemState.Done || item.State == ItemState.Failed)
                    sb.AppendLine("      Résultat : " + item.StateText);
                if (!string.IsNullOrEmpty(item.ErrorCode)) sb.AppendLine("      Code d’erreur : " + item.ErrorCode);
            }
        }
    }
}
