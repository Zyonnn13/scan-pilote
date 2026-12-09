using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ScanPilotes.Installers;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

using System.Windows;
using System.Windows.Media;
using ScanPilotes.Ui;
using Control = System.Windows.FrameworkElement;
using Padding = System.Windows.Thickness;
using Answer = System.Windows.Forms.DialogResult;
using MessageBoxButtons = System.Windows.Forms.MessageBoxButtons;
using MessageBoxIcon = System.Windows.Forms.MessageBoxIcon;
using MessageBoxDefaultButton = System.Windows.Forms.MessageBoxDefaultButton;
using OutlineIcon = ScanPilotes.Ui.OutlineIcon;
using Theme = ScanPilotes.Wpf.Theme;
using TextBlock = ScanPilotes.Wpf.TextBlock;
using MessageBox = ScanPilotes.Wpf.MessageBox;
namespace ScanPilotes.Wpf
{
    /// <summary>Écran « détail » : tout ce qui a été vérifié, et les réglages.</summary>
    partial class MainWindow
    {
        // ───────────────────────────── Écran « détail » ─────────────────────────────

        void ShowDetail(Action back)
        {
            ShowDetail(back, null);
        }

        /// <param name="section">Titre de la section à montrer en haut (tuile cliquée sur le résultat), ou null.</param>
        void ShowDetail(Action back, string section)
        {
            _redraw = () => ShowDetail(back);
            var header = new Control[]
            {
                Links(new LinkButton(L.T("Retour"), back, true), true),
                Gap(Txt(L.T("Détail de l’analyse"), Theme.Title, Theme.Text, false), 4),
            };

            var body = new List<Control>();
            var info = new CardBox();
            info.Controls.Add(new KeyValueRow(L.T("Modèle"), _scan.System.PcName));
            info.Controls.Add(Line(new KeyValueRow(L.T("Windows"), _scan.System.OsLabel)));
            info.Controls.Add(Line(new KeyValueRow(L.T("Analyse"),
                _scan.Date.ToString(L.T("d MMMM yyyy 'à' HH:mm"), L.Culture))));
            body.Add(info);

            // Windows
            List<UpdateItem> windows = _scan.Of(Category.Windows);
            AddSection(body, L.T("Windows"),
                !_scan.WindowsChecked ? L.T("non vérifié") : windows.Count > 0 ? L.F("{0} à installer", windows.Count) : L.T("à jour"),
                windows.Select(i => AutoRow(i)));

            // Pilotes : ceux de Windows Update, les problèmes de pilotes, et ce qui a été vérifié
            List<UpdateItem> drivers = _scan.Of(Category.Driver);
            var driverRows = new List<Control>(drivers.Select(i => AutoRow(i)));
            foreach (UpdateItem item in _scan.Items.Where(i => i.DriverRowText != null))
                driverRows.Add(new DetailRow(item.DriverRowTitle, item.DriverRowText, Theme.OrangeText, null, null));
            foreach (UpdateItem item in _scan.Of(Category.Info))
                driverRows.Add(new DetailRow(item.Title, item.DetailText, Theme.TextSecondary, null, null));
            AddSection(body, L.T("Pilotes"),
                !_scan.WindowsChecked ? L.T("non vérifié") : drivers.Count > 0 ? L.F("{0} à installer", drivers.Count) : L.F("{0} vérifiés", driverRows.Count),
                driverRows);

            // Applications
            List<UpdateItem> apps = _scan.Of(Category.App);
            AddSection(body, L.T("Applications"),
                !_scan.AppsChecked ? L.T("non vérifié") : apps.Count > 0 ? L.F("{0} à mettre à jour", apps.Count) : L.T("toutes à jour"),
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
                    historyRows.Add(new DetailRow(L.F("Et {0} de plus", history.Count - shownMax), "", Theme.TextSecondary,
                                                  L.T("Tout voir"), () => OpenLink(History.FilePath)));
                AddSection(body, L.T("Mises à jour installées"), L.F("{0} ces 3 derniers mois", recent), historyRows);
            }

            // À faire toi-même, puis conseils (dont le rappel hebdomadaire)
            List<UpdateItem> manual = _scan.Of(Category.Manual);
            if (manual.Count > 0)
                AddSection(body, L.T("À faire vous-même"), manual.Count.ToString(), manual.Select(i => ActionRow(i)));
            var tips = new List<Control>(_scan.Of(Category.Tip).Select(i => ActionRow(i)));
            // Les réglages (rappel, mode « tout seul », applis ignorées, journal…) sont dans « Paramètres ».
            tips.Add(new DetailRow(L.T("Paramètres"), L.T("Rappel, installation automatique, apparence, applis ignorées…"), Theme.TextSecondary,
                L.T("Ouvrir"), () => ShowSettings(() => ShowDetail(back))));
            AddSection(body, L.T("Pour aller plus loin"), null, tips);

            _sidebar.SetLinks();   // l'étape en cours ne change pas : on revient où on était
            Control target = section == null ? null
                : body.OfType<SectionTitle>().FirstOrDefault(t => t.Title == section);
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                body.ToArray(), 0, false,
                Bar(Wide(L.T("Enregistrer un rapport sur le Bureau"), SaveReport), new LinkButton(L.T("Signaler un problème"), () => ShowReportProblem(() => ShowDetail(back)), false)));
            if (target != null) ScrollTo(target, Theme.Px(16));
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
