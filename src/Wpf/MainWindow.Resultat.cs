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
    /// <summary>Écran « résultat » : résumé, choix des mises à jour, choses à faire, rappel.</summary>
    partial class MainWindow
    {
        // ───────────────────────────── Écran 3 : résultat ─────────────────────────────

        void ShowResult()
        {
            _redraw = ShowResult;
            List<UpdateItem> auto = _scan.AutoItems;
            List<UpdateItem> todos = _scan.Todos;
            List<UpdateItem> errors = _scan.CheckErrors;
            bool clean = auto.Count == 0 && todos.Count == 0 && errors.Count == 0;
            bool scrolls = todos.Count > 0;

            string title, sub;
            if (auto.Count > 0)
            {
                title = L.Plural(auto.Count, "mise à jour à faire", "mises à jour à faire");
                sub = LastUpdateText();
            }
            else if (todos.Count > 0)
            {
                title = L.T("Presque à jour");
                sub = L.F("Il reste {0} à faire vous-même.", L.Plural(todos.Count, "chose", "choses"));
            }
            else if (errors.Count > 0)
            {
                title = L.T("Vérification incomplète");
                sub = L.T("Certaines vérifications n’ont pas pu se faire.");
            }
            else
            {
                title = L.T("Votre PC est à jour");
                sub = L.T("Windows, les pilotes et vos applications sont à jour. Rien à faire !");
            }

            Nav(1, new LinkButton(L.T("Voir le détail"), () => ShowDetail(ShowResult), false),
                   new LinkButton(L.T("Paramètres"), () => ShowSettings(ShowResult), false));
            int selected = auto.Count(i => i.Selected);
            bool managed = ManagedPc.IsManaged;

            // Le bouton principal est dans le bandeau, à côté de la note, quand il y a quelque chose à installer.
            RoundButton install = null;
            if (auto.Count > 0 && !managed)
                install = selected == 0 && !_choosing
                    ? Primary(L.T("Choisir"), () => { _choosing = true; RedrawKeepingScroll(ShowResult); })
                    : Primary(selected == auto.Count ? L.T("Tout mettre à jour") : L.F("Mettre à jour ({0})", selected), StartInstall);
            Mood mood = clean ? Mood.Good : Mood.Todo;
            MoodColors colors = MoodColors.For(mood);
            var ring = new ScoreRing(PcState.From(_scan).Score, 104, !_instant);
            ring.TrackColor = colors.Track;
            int security = _scan.Items.Count(i => i.Security);
            var body = new List<Control>
            {
                new HeroBanner(mood, ring, title, sub, install, clean ? new HeroArt(HeroArtKind.PcOk, colors.Accent, 88) : null),
                // Un clic sur une tuile ouvre la liste correspondante dans le détail.
                Gap(new TileRow(
                    Opens(Tile(L.T("Windows"), OutlineIcon.Windows, _scan.Of(Category.Windows).Count, _scan.WindowsChecked), L.T("Windows")),
                    Opens(Tile(L.T("Pilotes"), OutlineIcon.Chip, _scan.Of(Category.Driver).Count, _scan.WindowsChecked), L.T("Pilotes")),
                    Opens(Tile(L.T("Applis"), OutlineIcon.Apps, _scan.Of(Category.App).Count, _scan.AppsChecked), L.T("Applications")),
                    security > 0 ? Opens(Problems(Tile(L.T("Sécurité"), OutlineIcon.Shield, security, true)), L.T("À faire vous-même"))
                                 : Problems(Tile(L.T("Sécurité"), OutlineIcon.Shield, 0, true))),
                    16),
            };
            foreach (UpdateItem error in errors)
                body.Add(Gap(new NoteRow(error.Reason, L.T("Réessayer"), StartScan), 12));

            // Choix des mises à jour : toutes cochées par défaut, « Choisir » montre la liste.
            if (auto.Count > 0 && managed)
            {
                // PC d'entreprise ou d'école : on montre seulement ce qui manque.
                body.Add(Gap(new NoteRow(L.T("Ce PC est géré par une organisation : Scan Pilotes n’installe rien. Montrez ce résultat à son service informatique."),
                                         L.T("Enregistrer un rapport"), SaveReport), 16));
            }
            else if (auto.Count > 0)
            {
                body.Add(Gap(new NoteRow(
                    selected == auto.Count ? L.Plural(auto.Count, "mise à jour sera installée.", "mises à jour seront installées.")
                                           : L.F("Mises à jour choisies : {0} sur {1}.", selected, auto.Count),
                    L.T(_choosing ? "Masquer" : "Choisir"), () => { _choosing = !_choosing; RedrawKeepingScroll(ShowResult); }), 16));
                if (auto.Any(i => i.Firmware && !i.Selected))
                    body.Add(Gap(new NoteRow(L.T("La mise à jour du BIOS est décochée par prudence. Ne la cochez que si le PC est branché, et ne l’éteignez surtout pas pendant l’installation."), null, null), 8));
                if (_choosing) body.Add(Gap(ChoiceCard(auto), 8));
            }
            AddTodos(body, todos, ShowResult);
            if (clean) body.Add(Gap(ReminderToggle(), 20));

            SetScreen(null, new Padding(0), body.ToArray(), Theme.Px(24), false,
                Bar(install == null ? Primary(L.T("Fermer"), Close) : null, new LinkButton(L.T("Relancer l’analyse"), StartScan, false)));
            if (install != null) ActiveControl = install;
        }

        /// <summary>
        /// Les « choses à faire vous-même » : une carte discrète avec « Voir », qui déplie la liste
        /// (avec un bouton par chose).
        /// </summary>
        void AddTodos(List<Control> body, List<UpdateItem> todos, Action screen)
        {
            if (todos.Count == 0) return;
            body.Add(Gap(new SoftCard(OutlineIcon.Person,
                L.Plural(todos.Count, "chose à faire vous-même", "choses à faire vous-même"),
                L.T("Scan Pilotes ne peut pas s’en occuper à votre place."),
                L.T(_todosOpen ? "Masquer" : "Voir"),
                () => { _todosOpen = !_todosOpen; RedrawKeepingScroll(screen); }), 12));
            if (_todosOpen) body.Add(Gap(TodoCard(todos), 8));
        }

        TileInfo Opens(TileInfo t, string section)
        {
            t.Click = () => ShowDetail(ShowResult, section);
            return t;
        }

        static TileInfo Problems(TileInfo t)
        {
            t.Problems = true;
            return t;
        }

        /// <summary>Redessine l'écran sans revenir en haut (après avoir coché une case…).</summary>
        void RedrawKeepingScroll(Action screen)
        {
            double y = ScrollY;
            List<Control> before = Focusables(_screen);
            int focused = before.IndexOf(System.Windows.Input.FocusManager.GetFocusedElement(this) as Control);
            _instant = true;
            try { screen(); }
            finally { _instant = false; }
            Control target = focused < 0 ? null : SameFocus(before, focused, Focusables(_screen));
            // Avant de remettre le défilement : prendre le focus peut faire défiler.
            if (target != null)
                Dispatcher.BeginInvoke(new Action(() => target.Focus()), System.Windows.Threading.DispatcherPriority.Loaded);
            ScrollY = y;
        }

        /// <summary>Liste des mises à jour avec une case chacune, et « Ne plus proposer » pour les applis.</summary>
        Control ChoiceCard(List<UpdateItem> items)
        {
            var card = new CardBox();
            foreach (UpdateItem item in items)
            {
                UpdateItem it = item;
                var row = new System.Windows.Controls.DockPanel { MinHeight = Theme.Px(32) };
                string version = item.VersionText.Length > 0 ? "  ·  " + item.VersionText : "";
                var toggle = new ToggleRow(item.Title + version, item.Selected, on =>
                {
                    it.Selected = on;
                    RedrawKeepingScroll(ShowResult);
                });
                toggle.Font = Theme.Body;
                toggle.IconItem = item;
                toggle.VerticalAlignment = VerticalAlignment.Center;
                if (item.Source == Source.Winget && item.WingetId != null)
                {
                    var ignore = new LinkButton(L.T("Ne plus proposer"), () => IgnoreApp(it), false);
                    ignore.Margin = new Padding(Theme.Px(16), 0, 0, 0);
                    System.Windows.Controls.DockPanel.SetDock(ignore, System.Windows.Controls.Dock.Right);
                    row.Children.Add(ignore);
                }
                row.Children.Add(toggle);

                var block = new VBox();
                block.Padding = new Padding(Theme.Px(14), Theme.Px(6), Theme.Px(14), Theme.Px(6));
                block.Controls.Add(row);
                card.Controls.Add(block);
            }
            return card;
        }

        void IgnoreApp(UpdateItem item)
        {
            Answer answer = MessageBox.Show(this,
                L.F("Ne plus proposer de mettre à jour « {0} » ?\n\nVous pourrez changer d’avis dans « Voir le détail ».", item.Title),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != Answer.Yes) return;
            if (!Demo.Enabled) IgnoredApps.Add(item.WingetId);
            _scan.Items.Remove(item);
            RedrawKeepingScroll(ShowResult);
        }

        static TileInfo Tile(string label, OutlineIcon icon, int count, bool isChecked)
        {
            var t = new TileInfo();
            t.Label = label;
            t.Icon = icon;
            t.Count = count;
            t.Checked = isChecked;
            return t;
        }

        string LastUpdateText()
        {
            if (_scan == null || !_scan.LastWindowsUpdate.HasValue) return "";
            int days = (DateTime.Today - _scan.LastWindowsUpdate.Value.Date).Days;
            string when = days <= 0 ? L.T("aujourd’hui") : days == 1 ? L.T("hier") : L.F("il y a {0} jours", days);
            return L.F("Dernière mise à jour de Windows installée : {0}.", when);
        }

        /// <summary>La liste des choses à faire vous-même, avec un bouton par chose.</summary>
        Control TodoCard(List<UpdateItem> items)
        {
            var card = new CardBox();
            foreach (UpdateItem item in items)
            {
                UpdateItem it = item;
                var block = new VBox();
                block.Padding = new Padding(Theme.Px(48), Theme.Px(14), Theme.Px(16), Theme.Px(16));
                block.Controls.Add(Txt(item.Title, Theme.ItemTitle, Theme.Text, false));
                if (!string.IsNullOrEmpty(item.Subtitle))
                    block.Controls.Add(Gap(Txt(item.Subtitle, Theme.Caption, Theme.TextSecondary, false), 2));
                if (item.Action != ActionKind.None)
                {
                    var button = new RoundButton(item.ActionText, ButtonKind.Secondary);
                    button.LeftAligned = true;
                    button.Click += delegate { RunAction(it); };
                    block.Controls.Add(Gap(button, 10));
                }
                card.Controls.Add(block);
            }
            return card;
        }

        // ───────────────────────────── Rappel hebdomadaire ─────────────────────────────

        bool ReminderOn
        {
            get
            {
                if (!_reminderOn.HasValue) _reminderOn = Reminder.IsEnabled();
                return _reminderOn.Value;
            }
        }

        Control ReminderToggle()
        {
            return new ToggleRow(ReminderText, ReminderOn, SetReminder);
        }

        void SetReminder(bool on)
        {
            Busy(true);
            bool ok = true;
            if (on) ok = Reminder.Enable();
            else Reminder.Disable();
            _reminderOn = Reminder.IsEnabled();
            Busy(false);
            if (on && !ok)
                MessageBox.Show(this, L.T("Le rappel n’a pas pu être activé. Le détail est dans le journal."),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
