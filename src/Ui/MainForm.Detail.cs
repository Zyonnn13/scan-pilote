using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ScanPilotes.Installers;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    /// <summary>Écran « détail » : tout ce qui a été vérifié, et les réglages.</summary>
    public partial class MainForm
    {
        // ───────────────────────────── Écran « détail » ─────────────────────────────

        void ShowDetail(Action back)
        {
            _redraw = () => ShowDetail(back);
            var header = new Control[]
            {
                Links(new LinkButton("Retour", back, true), true),
                Gap(Txt("Détail de l’analyse", Theme.Title, Theme.Text, false), 4),
            };

            var body = new List<Control>();
            var info = new CardBox();
            info.Controls.Add(new KeyValueRow("Modèle", _scan.System.PcName));
            info.Controls.Add(Line(new KeyValueRow("Windows", _scan.System.OsLabel)));
            info.Controls.Add(Line(new KeyValueRow("Analyse",
                _scan.Date.ToString("d MMMM yyyy 'à' HH:mm", CultureInfo.GetCultureInfo("fr-FR")))));
            body.Add(info);

            // Windows
            List<UpdateItem> windows = _scan.Of(Category.Windows);
            AddSection(body, "Windows",
                !_scan.WindowsChecked ? "non vérifié" : windows.Count > 0 ? windows.Count + " à installer" : "à jour",
                windows.Select(i => AutoRow(i)));

            // Pilotes : ceux de Windows Update, les problèmes de pilotes, et ce qui a été vérifié
            List<UpdateItem> drivers = _scan.Of(Category.Driver);
            var driverRows = new List<Control>(drivers.Select(i => AutoRow(i)));
            foreach (UpdateItem item in _scan.Items.Where(i => i.DriverRowText != null))
                driverRows.Add(new DetailRow(item.DriverRowTitle, item.DriverRowText, Theme.OrangeText, null, null));
            foreach (UpdateItem item in _scan.Of(Category.Info))
                driverRows.Add(new DetailRow(item.Title, item.DetailText, Theme.TextSecondary, null, null));
            AddSection(body, "Pilotes",
                !_scan.WindowsChecked ? "non vérifié" : drivers.Count > 0 ? drivers.Count + " à installer" : driverRows.Count + " vérifiés",
                driverRows);

            // Applications
            List<UpdateItem> apps = _scan.Of(Category.App);
            AddSection(body, "Applications",
                !_scan.AppsChecked ? "non vérifié" : apps.Count > 0 ? apps.Count + " à mettre à jour" : "toutes à jour",
                apps.Select(i => AutoRow(i)));

            // Historique : ce qui a été installé ces derniers temps (pour voir que le PC est bien suivi).
            List<History.Entry> history = History.All();
            if (history.Count > 0)
            {
                const int shownMax = 8;
                int recent = history.Count(h => h.Date >= DateTime.Today.AddMonths(-3));
                var historyRows = new List<Control>(history.Take(shownMax).Select(h =>
                    (Control)new DetailRow(h.Title, History.When(h.Date, DateTime.Today), Theme.TextSecondary, null, null)));
                if (history.Count > shownMax)
                    historyRows.Add(new DetailRow("Et " + (history.Count - shownMax) + " de plus", "", Theme.TextSecondary,
                                                  "Tout voir", () => OpenLink(History.FilePath)));
                AddSection(body, "Mises à jour installées", recent + " ces 3 derniers mois", historyRows);
            }

            // À faire toi-même, puis conseils (dont le rappel hebdomadaire)
            List<UpdateItem> manual = _scan.Of(Category.Manual);
            if (manual.Count > 0)
                AddSection(body, "À faire toi-même", manual.Count.ToString(), manual.Select(i => ActionRow(i)));
            var tips = new List<Control>(_scan.Of(Category.Tip).Select(i => ActionRow(i)));
            bool auto = AutoMode.IsEnabled;
            if (auto)
                tips.Add(new DetailRow("Rappel chaque semaine", "Remplacé par l’installation automatique", Theme.TextSecondary, null, null));
            else
                tips.Add(new DetailRow("Rappel chaque semaine", ReminderOn ? "Activé" : "Désactivé", Theme.TextSecondary,
                    ReminderOn ? "Désactiver" : "Activer", () => { SetReminder(!ReminderOn); RedrawKeepingScroll(() => ShowDetail(back)); }));
            tips.Add(new DetailRow("Installer tout seul le samedi", auto ? "Activé : rien à faire, un bilan s’affiche" : "Sans rien demander",
                Theme.TextSecondary, auto ? "Désactiver" : "Activer", () => SetAutoMode(!auto, back)));
            List<string> ignored = IgnoredApps.All();
            if (ignored.Count > 0)
                tips.Add(new DetailRow("Applis ignorées", string.Join(", ", ignored), Theme.TextSecondary, "Réafficher", () =>
                {
                    IgnoredApps.Clear();
                    MessageBox.Show(this, "Ces applis seront de nouveau proposées à la prochaine analyse.", AppTitle,
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    RedrawKeepingScroll(() => ShowDetail(back));
                }));
            tips.Add(new DetailRow("Journal", "Pour dépanner en cas de problème", Theme.TextSecondary,
                "Ouvrir", () => OpenLink(Log.FilePath)));
            tips.Add(new DetailRow("Version de Scan Pilotes", AppUpdate.Current.ToString(3), Theme.TextSecondary, null, null));
            AddSection(body, "Pour aller plus loin", null, tips);

            _sidebar.SetLinks();   // l'étape en cours ne change pas : on revient où on était
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                body.ToArray(), 0, false,
                Bar(Wide("Enregistrer un rapport sur le Bureau", SaveReport)));
        }

        void AddSection(List<Control> body, string title, string count, IEnumerable<Control> rows)
        {
            body.Add(Gap(new SectionTitle(title, count), 24));
            var card = new CardBox();
            bool first = true;
            foreach (Control row in rows)
            {
                if (!first) Line(row);
                card.Controls.Add(row);
                first = false;
            }
            if (!first) body.Add(Gap(card, 8));
            else card.Dispose();
        }

        Control AutoRow(UpdateItem item)
        {
            if (_install != null && (item.State == ItemState.Done || item.State == ItemState.Failed))
            {
                Color color = item.State == ItemState.Done ? Theme.GreenText : Theme.RedText;
                return new DetailRow(item.Title, item.StateText, color, null, null);
            }
            return new DetailRow(item.Title, item.DetailText, Theme.TextSecondary, null, null);
        }

        Control ActionRow(UpdateItem item)
        {
            UpdateItem it = item;
            string name = item.ShortTitle ?? item.Title;
            string text = item.ShortText ?? item.Subtitle;
            if (item.Action == ActionKind.None)
                return new DetailRow(name, text, Theme.TextSecondary, null, null);
            return new DetailRow(name, text, Theme.TextSecondary, item.ShortAction ?? item.ActionText, () => RunAction(it));
        }
    }
}
