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
    /// <summary>
    /// La fenêtre. Chaque écran est fait de trois zones :
    /// un en-tête fixe (installation, détail), un corps qui défile, et un pied fixe avec le bouton principal.
    /// Parcours : accueil → analyse → résultat → installation → terminé, plus l'écran « détail ».
    /// </summary>
    public class MainForm : Form, IMessageFilter
    {
        const string AppTitle = "Scan Pilotes";
        const char Nbsp = ' ';
        const string ReminderText = "Me prévenir chaque semaine s’il y a des mises à jour";

        readonly VBox _header, _body, _footer;
        readonly Panel _bodyHost, _main;
        readonly StepSidebar _sidebar;
        readonly ThinScrollBar _scrollBar;
        readonly bool _autoScan;
        bool _installOnShow;
        ScanResult _scan;
        InstallSummary _install;
        bool _installing;
        int _scanToken;
        AppUpdateInfo _update;
        bool? _reminderOn;

        /// <summary>Redessine l'écran affiché (après un changement d'agrandissement). Null pendant l'analyse et l'installation.</summary>
        Action _redraw;

        /// <summary>App relancée en administrateur : reprend l'analyse faite sans droits et installe tout de suite.</summary>
        public MainForm(ScanResult scan, Point location) : this(false)
        {
            _scan = scan;
            _installOnShow = true;
            Rectangle area = Screen.FromPoint(location).WorkingArea;
            if (area.Contains(location))
            {
                StartPosition = FormStartPosition.Manual;
                Location = location;
            }
        }

        public MainForm(bool autoScan)
        {
            _autoScan = autoScan;
            Text = AppTitle;
            AccessibleName = AppTitle;
            BackColor = Theme.WindowBg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            StartPosition = FormStartPosition.CenterScreen;
            ApplySizes();
            LoadIcon();

            _bodyHost = new Panel();
            _bodyHost.Dock = DockStyle.Fill;
            _bodyHost.BackColor = Theme.WindowBg;

            _body = new VBox();
            _body.Dock = DockStyle.Fill;
            _body.Scrollable = true;
            _body.BackColor = Theme.WindowBg;

            _scrollBar = new ThinScrollBar(_body);
            _bodyHost.Controls.Add(_body);
            _bodyHost.Controls.Add(_scrollBar);
            _scrollBar.BringToFront();
            _bodyHost.Resize += delegate { PlaceScrollBar(); };

            _header = new VBox();
            _header.Dock = DockStyle.Top;
            _header.BackColor = Theme.WindowBg;

            _footer = new VBox();
            _footer.Dock = DockStyle.Bottom;
            _footer.BackColor = Theme.WindowBg;

            // À droite, la zone de l'écran affiché. Ordre d'ajout : le corps (Fill) d'abord,
            // pour qu'il prenne la place laissée par l'en-tête et le pied.
            _main = new Panel();
            _main.Dock = DockStyle.Fill;
            _main.BackColor = Theme.WindowBg;
            _main.Controls.Add(_bodyHost);
            _main.Controls.Add(_header);
            _main.Controls.Add(_footer);

            // À gauche, la barre des étapes.
            _sidebar = new StepSidebar();
            _sidebar.Dock = DockStyle.Left;

            Controls.Add(_main);
            Controls.Add(_sidebar);
            ApplyContentWidths();

            _body.ScrollChanged += delegate
            {
                _scrollBar.UpdateBar();
                bool line = _body.MaxScroll > 0;
                if (_footer.FooterLine != line)
                {
                    _footer.FooterLine = line;
                    _footer.Invalidate();
                }
            };

            Application.AddMessageFilter(this);
            ShowHome();
        }

        void ApplySizes()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int height = Math.Min(Theme.Px(540), area.Height - Theme.Px(60));
            MinimumSize = Size.Empty;
            ClientSize = new Size(Math.Min(Theme.Px(800), area.Width - 40), height);
            ApplyMinimumSize();
        }

        /// <summary>Taille minimale, sans dépasser l'écran (texte de Windows agrandi à 200 % sur un petit écran…).</summary>
        void ApplyMinimumSize()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(Theme.Px(640), area.Width - 40), Math.Min(Theme.Px(460), area.Height - 40));
        }

        void ApplyContentWidths()
        {
            if (_sidebar != null) _sidebar.Width = Theme.Px(200);
            _body.MaxContentWidth = Theme.Px(560);
            _header.MaxContentWidth = Theme.Px(560);
            _footer.MaxContentWidth = 0;
            _footer.Padding = new Padding(Theme.Px(32), Theme.Px(14), Theme.Px(28), Theme.Px(18));
        }

        void LoadIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanPilotes.app.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Windows a centré la fenêtre avant qu'elle ait sa vraie taille : on la recentre,
            // et on la garde entière au-dessus de la barre des tâches.
            if (StartPosition == FormStartPosition.CenterScreen) CenterToScreen();
            KeepOnScreen();
        }

        void KeepOnScreen()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int w = Math.Min(Width, area.Width), h = Math.Min(Height, area.Height);
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - w));
            int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - h));
            Bounds = new Rectangle(x, y, w, h);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_installOnShow) StartInstall();
            else
            {
                if (_autoScan) StartScan();
                CheckForUpdateInBackground();
            }
        }

        // ───────────────────────────── Écran 1 : accueil ─────────────────────────────

        void ShowHome()
        {
            _redraw = ShowHome;
            Nav(0, new LinkButton("Comment ça marche" + Nbsp + "?", () => ShowTutorial(0), false));
            TextBlock intro = Txt("Scan Pilotes vérifie Windows, les pilotes et tes applications, puis installe ce qui manque. " +
                                  "Ça prend en général 1 à 3 minutes.", Theme.Intro, Theme.TextSecondary, false);
            intro.MaxTextWidth = Theme.Px(460);

            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    Txt("Ton PC est-il à jour" + Nbsp + "?", Theme.Title, Theme.Text, false),
                    Gap(intro, 10),
                    Gap(Txt("Rien n’est installé sans ton accord.", Theme.Body, Theme.TextSecondary, false), 18),
                    _update == null ? null : Gap(new NoteRow(
                        "Une nouvelle version de Scan Pilotes est disponible (" + _update.Version + ").",
                        "Installer", ApplyUpdate), 24),
                },
                Theme.Px(40), false,
                Bar(Primary("Analyser mon PC", StartScan)));
        }

        /// <summary>Barre de gauche : étape en cours (-1 = aucune) et liens en bas.</summary>
        void Nav(int step, params Control[] links)
        {
            _sidebar.SetStep(step);
            _sidebar.SetLinks(links);
        }

        /// <summary>Pied de l'écran : liens puis bouton principal, alignés à droite.</summary>
        static Control[] Bar(RoundButton primary, params LinkButton[] links)
        {
            var row = new HBox(Theme.Px(24));
            row.RightAligned = true;
            foreach (LinkButton l in links)
                if (l != null) row.Controls.Add(l);
            if (primary != null) row.Controls.Add(primary);
            int h = 0;
            foreach (Control c in row.Controls) h = Math.Max(h, c.Height);
            row.Height = h;
            return new Control[] { row };
        }

        // ───────────────────────────── Tutoriel (« Comment ça marche ? ») ─────────────────────────────

        void ShowTutorial(int index)
        {
            _redraw = () => ShowTutorial(index);
            Nav(-1);
            Tutorial.Step step = Tutorial.Steps[index];
            bool last = index == Tutorial.Steps.Length - 1;

            TextBlock text = Txt(step.Text, Theme.Intro, Theme.TextSecondary, true);
            text.MaxTextWidth = Theme.Px(460);
            TextBlock title = Txt(step.Title, Theme.Title, Theme.Text, true);
            title.MaxTextWidth = Theme.Px(540);

            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    new TutorialImage(LoadImage(Tutorial.ImageResource(index)), step.Title),
                    Gap(new StepDots(Tutorial.Steps.Length, index), 16),
                    Gap(title, 14),
                    Gap(text, 6),
                },
                Theme.Px(20), true,
                Bar(last ? Primary("C’est parti" + Nbsp + "!", EndTutorial) : Primary("Suivant", () => ShowTutorial(index + 1)),
                    last ? null : new LinkButton("Passer", EndTutorial, false),
                    index > 0 ? new LinkButton("Précédent", () => ShowTutorial(index - 1), false) : null));
        }

        void EndTutorial()
        {
            ShowHome();
        }

        static Image LoadImage(string resource)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                    return s != null ? new Bitmap(Image.FromStream(s)) : null;
            }
            catch
            {
                return null;
            }
        }

        void CheckForUpdateInBackground()
        {
            if (!AppUpdate.Configured) return;
            var thread = new Thread(() =>
            {
                AppUpdateInfo info = AppUpdate.Check();
                if (info == null) return;
                Ui(() =>
                {
                    _update = info;
                    if (_redraw == ShowHome) ShowHome();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void ApplyUpdate()
        {
            if (_update == null) return;
            DialogResult answer = MessageBox.Show(this,
                "Télécharger et installer la version " + _update.Version + " de Scan Pilotes" + Nbsp + "?\n\nL’app va redémarrer toute seule.",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            try
            {
                Cursor = Cursors.WaitCursor;
                AppUpdate.Apply(_update);
                Close();
            }
            catch (Exception ex)
            {
                Cursor = Cursors.Default;
                Log.Error("mise à jour de l'app", ex);
                MessageBox.Show(this, "La mise à jour n’a pas pu être installée" + Nbsp + ": " + ex.Message,
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ───────────────────────────── Écran 2 : analyse ─────────────────────────────

        void StartScan()
        {
            _redraw = null;
            int token = ++_scanToken;
            _scan = null;
            _install = null;

            var progress = new SlimProgress();
            var card = new CardBox();
            var rows = new StepRow[ScanEngine.StepNames.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new StepRow(ScanEngine.StepNames[i]);
                rows[i].TopLine = i > 0;
                card.Controls.Add(rows[i]);
            }

            Nav(0);
            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    Txt("Analyse en cours…", Theme.Title, Theme.Text, false),
                    Gap(Txt("Ça prend en général 1 à 3 minutes.", Theme.Intro, Theme.TextSecondary, false), 8),
                    Gap(progress, 24),
                    Gap(card, 20),
                },
                Theme.Px(40), false,
                Bar(null, new LinkButton("Annuler", CancelScan, false)));
            progress.Value = 0.05f;

            int finished = 0;
            var thread = new Thread(() =>
            {
                ScanResult result = ScanEngine.Run((step, state) => Ui(() =>
                {
                    if (token != _scanToken) return;
                    rows[step].State = state;
                    if (state != ItemState.Running)
                    {
                        finished++;
                        progress.Value = Math.Max(0.05f, finished / (float)rows.Length);
                    }
                }));
                Ui(() =>
                {
                    if (token != _scanToken) return;
                    _scan = result;
                    ShowResult();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void CancelScan()
        {
            _scanToken++;   // le résultat de l'analyse en cours sera ignoré
            ScanEngine.Cancel();
            ShowHome();
        }

        // ───────────────────────────── Écran 3 : résultat ─────────────────────────────

        void ShowResult()
        {
            _redraw = ShowResult;
            List<UpdateItem> auto = _scan.AutoItems;
            List<UpdateItem> todos = _scan.Todos;
            List<UpdateItem> errors = _scan.CheckErrors;
            bool clean = auto.Count == 0 && todos.Count == 0 && errors.Count == 0;
            bool scrolls = todos.Count > 0;

            HeaderBadge badge;
            string title, sub;
            if (auto.Count > 0)
            {
                badge = HeaderBadge.Updates;
                title = Plural(auto.Count, "mise à jour à faire", "mises à jour à faire");
                sub = LastUpdateText();
            }
            else if (todos.Count > 0)
            {
                badge = HeaderBadge.Almost;
                title = "Presque à jour";
                sub = "Il reste " + Plural(todos.Count, "chose", "choses") + " à faire toi-même.";
            }
            else if (errors.Count > 0)
            {
                badge = HeaderBadge.Almost;
                title = "Vérification incomplète";
                sub = "Certaines vérifications n’ont pas pu se faire.";
            }
            else
            {
                badge = HeaderBadge.Success;
                title = "Ton PC est à jour";
                sub = "Windows, les pilotes et tes applications sont à jour. Rien à faire" + Nbsp + "!";
            }

            TextBlock subBlock = Txt(sub, Theme.Intro, Theme.TextSecondary, false);
            subBlock.MaxTextWidth = Theme.Px(480);

            Nav(1, new LinkButton("Voir le détail", () => ShowDetail(ShowResult), false));
            var body = new List<Control>
            {
                new BadgeIcon(badge, 48),
                Gap(Txt(title, Theme.Title, Theme.Text, false), 14),
                string.IsNullOrEmpty(sub) ? null : Gap(subBlock, 6),
                Gap(new TileRow(
                    Tile("Windows", OutlineIcon.Windows, _scan.Of(Category.Windows).Count, _scan.WindowsChecked),
                    Tile("Pilotes", OutlineIcon.Chip, _scan.Of(Category.Driver).Count, _scan.WindowsChecked),
                    Tile("Applications", OutlineIcon.Apps, _scan.Of(Category.App).Count, _scan.AppsChecked)),
                    20),
            };
            foreach (UpdateItem error in errors)
                body.Add(Gap(new NoteRow(error.Reason, "Réessayer", StartScan), 12));
            if (todos.Count > 0) body.Add(Gap(TodoCard(todos), 16));
            if (clean) body.Add(Gap(ReminderToggle(), 20));

            SetScreen(null, Padding.Empty, body.ToArray(), Theme.Px(32), false,
                Bar(auto.Count > 0 ? Primary("Tout mettre à jour", StartInstall) : Primary("Fermer", Close),
                    new LinkButton("Relancer l’analyse", StartScan, false)));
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
            string when = days <= 0 ? "aujourd’hui" : days == 1 ? "hier" : "il y a " + days + " jours";
            return "Dernière mise à jour de Windows installée" + Nbsp + ": " + when + ".";
        }

        /// <summary>Carte « N choses à faire toi-même », avec un bouton par chose.</summary>
        Control TodoCard(List<UpdateItem> items)
        {
            var card = new CardBox();
            card.Controls.Add(new TodoHeader(
                Plural(items.Count, "chose à faire toi-même", "choses à faire toi-même"),
                "Scan Pilotes ne peut pas s’en occuper à ta place."));
            foreach (UpdateItem item in items)
            {
                UpdateItem it = item;
                var block = new VBox();
                block.TopLine = true;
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
            Cursor = Cursors.WaitCursor;
            bool ok = true;
            if (on) ok = Reminder.Enable();
            else Reminder.Disable();
            _reminderOn = Reminder.IsEnabled();
            Cursor = Cursors.Default;
            if (on && !ok)
                MessageBox.Show(this, "Le rappel n’a pas pu être activé. Le détail est dans le journal.",
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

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

            // À faire toi-même, puis conseils (dont le rappel hebdomadaire)
            List<UpdateItem> manual = _scan.Of(Category.Manual);
            if (manual.Count > 0)
                AddSection(body, "À faire toi-même", manual.Count.ToString(), manual.Select(i => ActionRow(i)));
            var tips = new List<Control>(_scan.Of(Category.Tip).Select(i => ActionRow(i)));
            tips.Add(new DetailRow("Rappel chaque semaine", ReminderOn ? "Activé" : "Désactivé", Theme.TextSecondary,
                ReminderOn ? "Désactiver" : "Activer", () => { SetReminder(!ReminderOn); ShowDetail(back); }));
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

        // ───────────────────────────── Écran 4 : installation ─────────────────────────────

        void StartInstall()
        {
            // Windows ne permet d'installer qu'avec l'autorisation administrateur : l'app se relance avec,
            // en gardant le résultat de l'analyse (la fenêtre « Oui / Non » de Windows apparaît ici).
            if (!Program.IsAdmin)
            {
                if (Program.RelaunchElevatedToInstall(_scan, Location))
                {
                    Close();
                    return;
                }
                MessageBox.Show(this,
                    "Pour installer les mises à jour, Windows demande ton accord." +
                    "\n\nClique sur « Tout mettre à jour », puis sur « Oui » dans la fenêtre de Windows.",
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Applications d'abord (rapide), puis pilotes, puis Windows (le plus long).
            List<UpdateItem> items = _scan.AutoItems
                .OrderBy(i => i.Category == Category.App ? 0 : i.Category == Category.Driver ? 1 : 2)
                .ToList();
            _installing = true;
            _redraw = null;
            Log.Write("Installation : début (" + items.Count + " éléments)");

            SlimProgress progress;
            TextBlock current;
            Dictionary<UpdateItem, InstallRow> rows = BuildInstallScreen(items, out progress, out current);

            int total = items.Count;
            var thread = new Thread(() =>
            {
                // App relancée en administrateur : on retrouve les mises à jour Windows à partir de leur identifiant.
                try { WindowsUpdateScanner.Resolve(items); }
                catch (Exception ex) { Log.Error("recherche des mises à jour Windows à installer", ex); }

                InstallSummary summary = InstallEngine.Run(items, changed => Ui(() =>
                {
                    InstallRow row;
                    if (!rows.TryGetValue(changed, out row)) return;
                    row.SetState(changed.State, StatusText(changed));
                    int done = items.Count(x => x.State == ItemState.Done || x.State == ItemState.Failed);
                    progress.Value = Math.Max(0.03f, done / (float)total);
                    if (changed.State == ItemState.Running)
                    {
                        current.Text = (items.IndexOf(changed) + 1) + " sur " + total + Nbsp + ": " + changed.Title;
                        _body.ScrollIntoView(row);
                    }
                }));

                // Première installation : on active le rappel hebdomadaire (désactivable sur l'écran suivant),
                // puisque tout l'intérêt est que ton ami n'ait plus à y penser.
                if (!Reminder.WasChosen() && !Reminder.IsEnabled()) Reminder.Enable();

                Log.Write(string.Format("Installation : fin — {0} réussie(s), {1} échec(s), redémarrage {2}",
                    summary.Succeeded, summary.Failed, summary.RebootRequired ? "nécessaire" : "non"));
                Ui(() =>
                {
                    _installing = false;
                    _install = summary;
                    _reminderOn = null;
                    ShowDone();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        Dictionary<UpdateItem, InstallRow> BuildInstallScreen(List<UpdateItem> items, out SlimProgress progress, out TextBlock current)
        {
            progress = new SlimProgress();
            current = Txt("Préparation…", Theme.Intro, Theme.Text, false);
            var rows = new Dictionary<UpdateItem, InstallRow>();
            var card = new CardBox();
            bool first = true;
            foreach (UpdateItem item in items)
            {
                if (item.State != ItemState.Done && item.State != ItemState.Failed && item.State != ItemState.Running)
                {
                    item.State = ItemState.Waiting;
                    item.StateText = null;
                }
                var row = new InstallRow(item.Title);
                row.TopLine = !first;
                row.SetState(item.State, StatusText(item));
                rows[item] = row;
                card.Controls.Add(row);
                first = false;
            }

            Nav(2);
            SetScreen(
                new Control[]
                {
                    Txt("Installation en cours…", Theme.Title, Theme.Text, false),
                    Gap(current, 6),
                    Gap(progress, 14),
                    Gap(new InfoBanner("Tu peux continuer à utiliser ton PC, mais ne l’éteins pas."), 14),
                },
                new Padding(Theme.Px(32), Theme.Px(32), Theme.Px(32), Theme.Px(16)),
                new Control[] { card }, 0, false, null);
            progress.Value = 0.03f;
            return rows;
        }

        static string StatusText(UpdateItem item)
        {
            if (item.State == ItemState.Waiting) return "En attente";
            return item.StateText ?? "";
        }

        // ───────────────────────────── Écran 5 : terminé ─────────────────────────────

        void ShowDone()
        {
            _redraw = ShowDone;
            InstallSummary s = _install;
            bool reboot = s.RebootRequired;
            List<UpdateItem> failed = _scan.AutoItems.Where(i => i.State == ItemState.Failed).ToList();
            List<UpdateItem> todos = _scan.Todos.Where(i => i.Action != ActionKind.Restart).ToList();

            string title, sub;
            if (s.Failed == 0)
            {
                title = todos.Count == 0 ? "Ton PC est à jour" : "Mises à jour installées";
                sub = Plural(s.Succeeded, "mise à jour installée.", "mises à jour installées.");
                if (reboot) sub += " Redémarre le PC pour terminer.";
            }
            else
            {
                title = "Presque fini";
                sub = Plural(s.Succeeded, "mise à jour installée", "mises à jour installées") + ", "
                    + (s.Failed == 1 ? "1 n’a pas pu s’installer." : s.Failed + " n’ont pas pu s’installer.");
            }

            TextBlock subBlock = Txt(sub, Theme.Intro, Theme.TextSecondary, false);
            subBlock.MaxTextWidth = Theme.Px(480);
            Nav(3, new LinkButton("Voir le détail", () => ShowDetail(ShowDone), false));
            var body = new List<Control>
            {
                new BadgeIcon(s.Failed == 0 ? HeaderBadge.Success : HeaderBadge.Almost, 48),
                Gap(Txt(title, Theme.Title, Theme.Text, false), 14),
                Gap(subBlock, 6),
            };

            if (failed.Count > 0)
            {
                var card = new CardBox();
                bool first = true;
                foreach (UpdateItem item in failed)
                {
                    var row = new InstallRow(item.Title);
                    row.TopLine = !first;
                    row.SetState(ItemState.Failed, item.StateText);
                    card.Controls.Add(row);
                    first = false;
                }
                body.Add(Gap(card, 20));
                body.Add(Gap(Txt(reboot ? "Redémarre ton PC, puis relance Scan Pilotes pour réessayer."
                                        : "Relance Scan Pilotes pour réessayer.",
                                 Theme.Body, Theme.TextSecondary, false), 10));
            }
            if (todos.Count > 0) body.Add(Gap(TodoCard(todos), 16));
            body.Add(Gap(ReminderToggle(), 20));

            SetScreen(null, Padding.Empty, body.ToArray(), Theme.Px(32), false,
                Bar(reboot ? Primary("Redémarrer maintenant", AskRestart) : Primary("Fermer", Close),
                    reboot ? new LinkButton("Plus tard", Close, false) : new LinkButton("Relancer l’analyse", StartScan, false)));
        }

        // ───────────────────────────── Actions ─────────────────────────────

        void RunAction(UpdateItem item)
        {
            if (item.Action == ActionKind.Restart) AskRestart();
            else if (item.Action == ActionKind.OpenLink) OpenLink(item.Link);
            else if (item.Action == ActionKind.InstallWinget) InstallWinget(item);
        }

        /// <summary>Installe winget, puis relance l'analyse. En cas d'échec, ouvre la page du Microsoft Store.</summary>
        void InstallWinget(UpdateItem item)
        {
            _redraw = null;
            _installing = true;
            TextBlock status = Txt("Préparation…", Theme.Intro, Theme.TextSecondary, false);
            Nav(0);
            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    Txt("Installation de l’outil des applications…", Theme.Title, Theme.Text, false),
                    Gap(status, 8),
                    Gap(new AnalyseIcon(), 32),
                },
                Theme.Px(40), false, null);

            string link = item.Link;
            var thread = new Thread(() =>
            {
                bool ok = WingetSetup.TryInstall(text => Ui(() => status.Text = text));
                Ui(() =>
                {
                    _installing = false;
                    if (ok)
                    {
                        StartScan();
                        return;
                    }
                    MessageBox.Show(this,
                        "L’outil n’a pas pu s’installer tout seul.\n\nLe Microsoft Store va s’ouvrir : clique sur « Obtenir » " +
                        "(ou « Mettre à jour »), puis relance l’analyse.",
                        AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    OpenLink(link);
                    ShowResult();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void OpenLink(string target)
        {
            if (string.IsNullOrEmpty(target)) return;
            try
            {
                // Passer par l'Explorateur ouvre le navigateur sans les droits administrateur.
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\""));
            }
            catch
            {
                try { Process.Start(target); }
                catch (Exception ex)
                {
                    Log.Error("ouverture de " + target, ex);
                    MessageBox.Show(this, "Impossible d’ouvrir le lien" + Nbsp + ":\n" + target + "\n\n" + ex.Message,
                                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void AskRestart()
        {
            DialogResult answer = MessageBox.Show(this,
                "Pense à enregistrer ce qui est ouvert (documents, jeux…).\n\nRedémarrer le PC maintenant" + Nbsp + "?",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            try
            {
                Log.Write("Redémarrage demandé");
                var psi = new ProcessStartInfo("shutdown.exe", "/r /t 0");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("redémarrage", ex);
                MessageBox.Show(this, "Le redémarrage n’a pas pu être lancé" + Nbsp + ": " + ex.Message,
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void SaveReport()
        {
            try
            {
                string path = Report.DefaultPath();
                string text = Report.Build(_scan)
                    + Environment.NewLine + "Journal (dernières lignes)" + Environment.NewLine
                    + "--------------------------" + Environment.NewLine + Log.Tail(6000);
                File.WriteAllText(path, text, new UTF8Encoding(true));
                MessageBox.Show(this,
                    "Rapport enregistré sur le Bureau" + Nbsp + ": " + Path.GetFileName(path) +
                    "\n\nTu peux l’envoyer à quelqu’un si tu as besoin d’aide.",
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                OpenLink(path);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement du rapport", ex);
                MessageBox.Show(this, "Impossible d’enregistrer le rapport" + Nbsp + ": " + ex.Message,
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_installing && e.CloseReason == CloseReason.UserClosing)
            {
                DialogResult answer = MessageBox.Show(this,
                    "Une installation est en cours. Si tu fermes maintenant, la mise à jour en cours risque d’être interrompue.\n\nFermer quand même" + Nbsp + "?",
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                Log.Write("Fenêtre fermée pendant une installation");
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Application.RemoveMessageFilter(this);
            base.Dispose(disposing);
        }

        // ───────────────────────────── Fenêtre : barre de titre, écrans, molette ─────────────────────────────

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Windows 11 : barre de titre de la même couleur que la fenêtre, claire ou sombre.
            // En contraste élevé, Windows garde ses propres couleurs de barre de titre.
            if (!Theme.HighContrast) try
            {
                int dark = Theme.Dark ? 1 : 0;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                int caption = ColorTranslator.ToWin32(Theme.WindowBg);
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Theme.Text);
                DwmSetWindowAttribute(Handle, 36, ref text, 4);
            }
            catch { }

            // La fenêtre s'ouvre peut-être sur un écran plus (ou moins) agrandi que l'écran principal.
            try
            {
                float scale = GetDpiForWindow(Handle) / 96f;
                if (scale > 0 && Math.Abs(scale - Theme.DpiScale) > 0.01f) Rescale(scale, null);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED)
            {
                int dpi = m.WParam.ToInt32() & 0xFFFF;
                var r = (Rect)Marshal.PtrToStructure(m.LParam, typeof(Rect));
                Rescale(dpi / 96f, new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Fenêtre passée sur un écran d'agrandissement différent : on redessine tout à la bonne taille.</summary>
        void Rescale(float scale, Rectangle? suggested)
        {
            Log.Write("Agrandissement de l'écran : " + Math.Round(scale * 100) + " %"
                      + (Theme.TextScale != 1f ? ", taille du texte : " + Math.Round(Theme.TextScale * 100) + " %" : ""));
            Theme.SetScale(scale);
            Font = Theme.Body;
            if (suggested.HasValue)
            {
                MinimumSize = Size.Empty;
                Bounds = suggested.Value;
                ApplyMinimumSize();
            }
            else
            {
                ApplySizes();
            }
            ApplyContentWidths();
            if (_redraw != null) _redraw();   // pendant l'analyse ou l'installation, l'écran suivant sera à la bonne taille
            else FitBars();
        }

        /// <summary>Molette de la souris : fait défiler le corps de l'écran, où que soit le focus.</summary>
        public bool PreFilterMessage(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !_body.IsHandleCreated) return false;
            Point p = _body.PointToClient(Cursor.Position);
            if (!_body.ClientRectangle.Contains(p) || _body.MaxScroll == 0) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
            _body.ScrollY -= delta * lines * Theme.Px(16) / 120;
            return true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_header != null) FitBars();
        }

        void FitBars()
        {
            // (Visible se relit à false tant que la fenêtre n'est pas affichée : on garde donc l'état dans des variables.)
            int w = _main.ClientSize.Width;
            bool hasHeader = _header.Controls.Count > 0;
            bool hasFooter = _footer.Controls.Count > 0;
            _header.Visible = hasHeader;
            _header.Height = hasHeader ? _header.MeasureHeight(w) : 0;
            _footer.Visible = hasFooter;
            _footer.Height = hasFooter ? _footer.MeasureHeight(w) : 0;
        }

        void PlaceScrollBar()
        {
            int w = Theme.Px(12);
            _scrollBar.SetBounds(_bodyHost.ClientSize.Width - w, 0, w, _bodyHost.ClientSize.Height);
        }

        // ───────────────────────────── Outils ─────────────────────────────

        void SetScreen(Control[] header, Padding headerPadding, Control[] body, int bodyTop, bool center, Control[] footer)
        {
            SuspendLayout();
            Fill(_header, header);
            _header.Padding = headerPadding;
            Fill(_body, body);
            _body.Padding = new Padding(Theme.Px(32), bodyTop, Theme.Px(32), Theme.Px(24));
            _body.CenterVertically = center;
            _body.ResetScroll();
            Fill(_footer, footer);
            _footer.FooterLine = false;
            FitBars();
            ResumeLayout(true);
            _header.PerformLayout();
            _footer.PerformLayout();
            _body.PerformLayout();
            PlaceScrollBar();
            Invalidate(true);

            // Au clavier, le premier Tab arrive sur le bouton principal (dans la barre du bas).
            foreach (Control row in _footer.Controls)
                foreach (Control c in row.Controls)
                    if (c is RoundButton) ActiveControl = c;
        }

        static void Fill(VBox box, Control[] controls)
        {
            box.SuspendLayout();
            List<Control> old = box.Controls.Cast<Control>().ToList();
            box.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            if (controls != null)
                foreach (Control c in controls)
                    if (c != null) box.Controls.Add(c);
            box.ResumeLayout(false);
        }

        /// <summary>Exécute du code sur le thread de la fenêtre (depuis un thread d'analyse ou d'installation).</summary>
        void Ui(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        static T Gap<T>(T control, int top) where T : Control
        {
            control.Margin = new Padding(0, Theme.Px(top), 0, 0);
            return control;
        }

        static T Line<T>(T control) where T : Control
        {
            var part = control as Part;
            if (part != null) part.TopLine = true;
            return control;
        }

        static TextBlock Txt(string text, Font font, Color color, bool center)
        {
            var t = new TextBlock(text, font, color, center);
            t.Margin = Padding.Empty;
            return t;
        }

        static RoundButton Primary(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.Primary);
            b.Margin = Padding.Empty;
            b.Click += delegate { onClick(); };
            return b;
        }

        static RoundButton Wide(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.SecondaryWide);
            b.Margin = Padding.Empty;
            b.Click += delegate { onClick(); };
            return b;
        }

        static HBox Links(LinkButton link, bool leftAligned)
        {
            return Links(new[] { link }, leftAligned);
        }

        static HBox Links(LinkButton[] links, bool leftAligned)
        {
            var row = new HBox(Theme.Px(32));
            row.LeftAligned = leftAligned;
            row.Height = Theme.Px(32);
            foreach (LinkButton l in links) row.Controls.Add(l);
            return row;
        }

        static string Plural(int n, string singular, string plural)
        {
            return n + " " + (n > 1 ? plural : singular);
        }
    }
}
