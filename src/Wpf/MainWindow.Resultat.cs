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

        /// <summary>Titre de la liste « Choisir » (pour défiler jusqu'à elle).</summary>
        SectionTitle _choiceTitle;

        /// <summary>Le bilan : la note, ce qui est à régler (un bouton par point), puis ce qui va bien.</summary>
        void ShowResult()
        {
            _redraw = ShowResult;
            List<UpdateItem> auto = _scan.AutoItems;
            List<UpdateItem> todos = _scan.Points;
            List<UpdateItem> errors = _scan.CheckErrors;
            int points = (auto.Count > 0 ? 1 : 0) + todos.Count;
            bool clean = points == 0 && errors.Count == 0;
            int score = PcState.From(_scan).Score;

            string title, sub;
            if (clean)
            {
                title = L.T("Votre PC est tiptop");
                sub = L.T("Windows, les pilotes et vos applications sont à jour. Rien à faire !");
            }
            else if (points == 0)
            {
                title = L.T("Vérification incomplète");
                sub = L.T("Certaines vérifications n’ont pas pu se faire.");
            }
            else
            {
                title = L.T(score >= 70 ? "Presque tiptop" : "Votre PC a besoin d’un coup de main");
                sub = L.Plural(points, "chose à régler.", "choses à régler.");
                if (auto.Count > 0) sub += " " + L.T(points == 1 ? "Elle se fait en un clic." : "La première se fait en un clic.");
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
            var ring = new ScoreRing(score, 104, !_instant);
            ring.TrackColor = colors.Track;
            var body = new List<Control>
            {
                new HeroBanner(mood, ring, title, sub, install, clean ? new HeroArt(HeroArtKind.PcOk, colors.Accent, 88) : null),
            };
            foreach (UpdateItem error in errors)
                body.Add(Gap(new NoteRow(error.Reason, L.T("Réessayer"), StartScan), 12));

            if (points > 0)
            {
                body.Add(Gap(new SectionTitle(L.T("À régler"), null), 18));
                var card = new CardBox();
                if (auto.Count > 0)
                    card.Add(new CheckupRow(OutlineIcon.Download, false, L.Plural(auto.Count, "mise à jour à faire", "mises à jour à faire"), UpdatesText(auto, selected),
                        managed ? null : L.T(_choosing ? "Masquer" : "Choisir"), () =>
                        {
                            _choosing = !_choosing;
                            RedrawKeepingScroll(ShowResult);
                            if (_choosing) ScrollTo(_choiceTitle, Theme.Px(16));   // la liste s'ouvre plus bas : on la montre
                        }));
                foreach (UpdateItem item in todos)
                {
                    UpdateItem it = item;
                    card.Add(new CheckupRow(IconOf(item), item.Security, item.Title, item.Subtitle,
                                            item.Action == ActionKind.None ? null : item.ShortAction ?? item.ActionText, () => RunAction(it)));
                }
                body.Add(Gap(card, 8));

                if (auto.Count > 0 && managed)
                    // PC d'entreprise ou d'école : on montre seulement ce qui manque.
                    body.Add(Gap(new NoteRow(L.T("Ce PC est géré par une organisation : Scan Pilotes n’installe rien. Montrez ce résultat à son service informatique."),
                                             L.T("Enregistrer un rapport"), SaveReport), 12));
                else if (auto.Any(i => i.Firmware && !i.Selected))
                    body.Add(Gap(new NoteRow(L.T("La mise à jour du BIOS est décochée par prudence. Ne la cochez que si le PC est branché, et ne l’éteignez surtout pas pendant l’installation."), null, null), 12));
                if (_choosing && auto.Count > 0 && !managed)
                {
                    _choiceTitle = Gap(new SectionTitle(L.T("Mises à jour"), L.F("{0} sur {1}", selected, auto.Count)), 18);
                    body.Add(_choiceTitle);
                    body.Add(Gap(ChoiceCard(auto), 8));
                }
            }

            List<string> good = GoodPoints();
            if (good.Count > 0)
            {
                body.Add(Gap(new SectionTitle(L.T("Tout va bien"), null), 18));
                body.Add(Gap(new GoodList(good), 8));
            }
            if (clean) body.Add(Gap(ReminderToggle(), 20));

            SetScreen(null, new Padding(0), body.ToArray(), Theme.Px(24), false,
                Bar(install == null ? Primary(L.T("Fermer"), Close) : null, new LinkButton(L.T("Vérifier encore"), StartScan, false)));
            if (install != null) ActiveControl = install;
        }

        /// <summary>« 1 pour Windows, 1 pilote et 5 applis. Environ 9 à 35 min. »</summary>
        static string UpdatesText(List<UpdateItem> auto, int selected)
        {
            var parts = new List<string>();
            int windows = auto.Count(i => i.Category == Category.Windows), drivers = auto.Count(i => i.Category == Category.Driver), apps = auto.Count(i => i.Category == Category.App);
            if (windows > 0) parts.Add(L.F("{0} pour Windows", windows));
            if (drivers > 0) parts.Add(L.Plural(drivers, "pilote", "pilotes"));
            if (apps > 0) parts.Add(L.Plural(apps, "appli", "applis"));
            string text = HealthScanner.JoinFrench(parts) + ".";
            if (selected < auto.Count) text += " " + L.F("Choisies : {0} sur {1}.", selected, auto.Count);
            if (selected > 0) text += " " + L.F("Environ {0}.", InstallPlan.For(auto.Where(i => i.Selected), -1).Duration);
            return text;
        }

        /// <summary>Ce qui a vraiment été vérifié et va bien (rien n'est promis sur ce qui n'a pas pu l'être).</summary>
        List<string> GoodPoints()
        {
            var good = new List<string>();
            if (_scan.WindowsChecked && _scan.Of(Category.Windows).Count == 0) good.Add(L.T("Windows à jour"));
            if (_scan.WindowsChecked && _scan.Of(Category.Driver).Count == 0 && !_scan.Items.Any(i => i.DriverRowText != null)) good.Add(L.T("Pilotes à jour"));
            if (_scan.AppsChecked && _scan.Of(Category.App).Count == 0) good.Add(L.T("Applications à jour"));
            good.AddRange(_scan.Items.Where(i => i.Good != null).Select(i => i.Good));
            return good;
        }

        static OutlineIcon IconOf(UpdateItem item)
        {
            if (item.Security) return OutlineIcon.Shield;
            switch (item.Action)
            {
                case ActionKind.Restart: case ActionKind.StartupApps: return OutlineIcon.Power;
                case ActionKind.Battery: return OutlineIcon.Battery;
                case ActionKind.Windows11: return OutlineIcon.Windows;
                case ActionKind.IgnoreApp: case ActionKind.ManualApps: case ActionKind.InstallWinget: return OutlineIcon.Apps;
            }
            return item.DriverRowText != null ? OutlineIcon.Chip : OutlineIcon.Info;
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
                string version = (item.VersionText.Length > 0 ? "  ·  " + item.VersionText : "") + (item.Warning != null ? "  ·  " + item.Warning : "");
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
