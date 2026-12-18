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
    /// <summary>Écrans « accueil », tutoriel et « analyse en cours ».</summary>
    partial class MainWindow
    {
        // ───────────────────────────── Écran 1 : accueil ─────────────────────────────

        void ShowHome()
        {
            _redraw = ShowHome;
            Nav(0, new LinkButton(L.T("Paramètres"), () => ShowSettings(ShowHome), false));
            if (ManagedPc.IsManaged)
            {
                ShowManagedHome();
                return;
            }
            PcState last = PcState.Load();
            if (last == null)
            {
                ShowFirstHome();
                return;
            }
            var body = new List<Control>();
            if (WhatsNew.ShouldShow())
                body.Add(new WhatsNewBanner(WhatsNew.Title, WhatsNew.Lines, () =>
                {
                    WhatsNew.MarkSeen();
                    RedrawKeepingScroll(ShowHome);
                }));
            body.Add(Gap(HomeHero(last), body.Count > 0 ? 16 : 0));

            // Le grand bouton, juste sous l'état du PC.
            var start = new RoundButton(L.T("Vérifier mon PC"), ButtonKind.Big);
            start.Click += delegate { StartScan(); };
            body.Add(Gap(start, 22));
            body.Add(Gap(new LinkButton(L.T("Comment ça marche ?"), () => ShowTutorial(0), false), 8));
            body.Add(Gap(Txt(L.T("Rien n’est installé sans votre accord."), Theme.Caption, Theme.TextSecondary, true), 6));
            if (_update != null)
                body.Add(Gap(new NoteRow(L.F("Une nouvelle version de Scan Pilotes est disponible ({0}).", _update.Version),
                                         L.T("Installer"), ApplyUpdate), 20));

            SetScreen(null, new Padding(0), body.ToArray(), Theme.Px(24), false, null);
            ActiveControl = start;
        }

        /// <summary>Premier accueil : une question, un bouton, et ce qui sera vérifié.</summary>
        void ShowFirstHome()
        {
            Nav(0, new LinkButton(L.T("Comment ça marche ?"), () => ShowTutorial(0), false),
                   new LinkButton(L.T("Paramètres"), () => ShowSettings(ShowHome), false));
            MoodColors blue = MoodColors.For(Mood.Busy);
            var inside = new VBox();
            inside.Add(new HeroArt(HeroArtKind.PcScan, blue.Accent, 96) { HorizontalAlignment = HorizontalAlignment.Center });
            inside.Add(Gap(Txt(L.T("Votre PC va bien ?"), Theme.Title, blue.Title, true), 10));
            TextBlock text = Txt(L.T("On regarde tout à votre place, et on vous dit simplement ce qu’il faut faire."), Theme.Intro, blue.Text, true);
            text.MaxTextWidth = Theme.Px(400);
            inside.Add(Gap(text, 6));
            var start = new RoundButton(L.T("Vérifier mon PC"), ButtonKind.Big);
            start.Click += delegate { StartScan(); };
            inside.Add(Gap(start, 18));
            inside.Add(Gap(Txt(L.T("1 à 3 minutes. Rien n’est installé sans votre accord."), Theme.Caption, blue.Text, true), 10));
            var hero = new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(16), Padding = new Padding(Theme.Px(24), Theme.Px(26), Theme.Px(24), Theme.Px(24)),
                Background = blue.Back1 == blue.Back2 ? (Brush)Theme.B(blue.Back1) : new LinearGradientBrush(blue.Back1, blue.Back2, new Point(0, 0), new Point(1, 0.6)),
                Child = inside,
            };
            if (Theme.HighContrast) { hero.BorderBrush = Theme.B(Theme.Border); hero.BorderThickness = new Padding(1); }

            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Padding(-Theme.Px(5), 0, -Theme.Px(5), 0) };
            tiles.Children.Add(FirstTile(OutlineIcon.Download, L.T("Mises à jour"), L.T("Windows, pilotes, applis")));
            tiles.Children.Add(FirstTile(OutlineIcon.Shield, L.T("Sécurité"), L.T("Antivirus, sauvegarde")));
            tiles.Children.Add(FirstTile(OutlineIcon.Battery, L.T("État du PC"), L.T("Disque, batterie, démarrage")));
            SetScreen(null, new Padding(0), new Control[]
            {
                hero, Gap(tiles, 12),
                _update == null ? null : Gap(new NoteRow(L.F("Une nouvelle version de Scan Pilotes est disponible ({0}).", _update.Version), L.T("Installer"), ApplyUpdate), 12),
            }, Theme.Px(24), false, null);
            ActiveControl = start;
        }

        static Control FirstTile(OutlineIcon icon, string title, string text)
        {
            var stack = new VBox();
            GdiIcon i = GdiIcon.Outline(Theme.Px(22), icon, Theme.Link, 1.8f);
            i.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Add(i);
            stack.Add(Gap(Txt(title, Theme.ItemTitle, Theme.Text, false), 6));
            stack.Add(Gap(Txt(text, Theme.Caption, Theme.TextSecondary, false), 2));
            return new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(10), Background = Theme.B(Theme.Surface), BorderBrush = Theme.B(Theme.Border), BorderThickness = new Padding(1),
                Padding = new Padding(Theme.Px(14), Theme.Px(12), Theme.Px(12), Theme.Px(12)), Margin = new Padding(Theme.Px(5), 0, Theme.Px(5), 0), Child = stack,
            };
        }

        /// <summary>Bandeau de l'accueil : la note du PC en grand et ce qu'il reste à faire (vert ou orange).</summary>
        HeroBanner HomeHero(PcState last)
        {
            string title;
            if (last.Security > 0) title = L.Plural(last.Security, "problème de sécurité", "problèmes de sécurité");
            else if (last.Updates > 0) title = L.Plural(last.Updates, "mise à jour à faire", "mises à jour à faire");
            else if (last.Todos > 0) title = L.Plural(last.Todos, "chose à faire vous-même", "choses à faire vous-même");
            else if (!last.Complete) title = L.T("Vérification incomplète");
            else title = L.T("Votre PC va bien");
            Mood mood = last.Security > 0 || last.Updates > 0 || !last.Complete ? Mood.Todo : Mood.Good;

            DateTime now = DateTime.Now;
            string sub = L.F(last.IsOld(now) ? "Dernière vérification : {0}, relancez une analyse" : "Dernière vérification : {0}",
                             PcState.Ago(last.Date, now));
            if (!last.Complete) sub += "\n" + L.T("Certaines vérifications n’ont pas pu se faire.");
            if (mood == Mood.Good && last.Todos == 0) sub += "\n" + L.T("Rien d’urgent à faire.");
            // Bilan du mois : pour voir que l'app travaille.
            int month = History.All().Count(h => h.Date.Year == DateTime.Today.Year && h.Date.Month == DateTime.Today.Month);
            if (month > 0) sub += "\n" + L.F("Ce mois-ci, Scan Pilotes a installé {0}.", L.Plural(month, "mise à jour", "mises à jour"));

            MoodColors colors = MoodColors.For(mood);
            var ring = new ScoreRing(last.Score, 112, !_instant);
            ring.TrackColor = colors.Track;
            return new HeroBanner(mood, ring, title, sub, null,
                mood == Mood.Good ? new HeroArt(HeroArtKind.PcOk, colors.Accent, 88) : null);
        }

        /// <summary>Accueil d'un PC d'entreprise ou d'école : analyse seulement, rien n'est installé.</summary>
        void ShowManagedHome()
        {
            TextBlock intro = Txt(L.T("Il semble appartenir à une entreprise ou une école : ses mises à jour sont gérées par son service informatique. Scan Pilotes peut l’analyser, mais n’installera rien pour ne pas gêner leurs réglages."),
                                  Theme.Intro, Theme.TextSecondary, false);
            intro.MaxTextWidth = Theme.Px(480);
            var sign = new NoteRow(L.F("Signe détecté : {0}.", ManagedPc.Describe(ManagedPc.Detected)), null, null);

            SetScreen(null, new Padding(0),
                new Control[]
                {
                    Txt(L.T("Ce PC est géré par une organisation"), Theme.Title, Theme.Text, false),
                    Gap(intro, 10),
                    Gap(sign, 20),
                },
                Theme.Px(40), false,
                Bar(Primary(L.T("Analyser seulement"), StartScan), new LinkButton(L.T("C’est mon PC personnel"), ClaimPersonalPc, false)));
        }

        /// <summary>« C'est mon PC personnel » : après confirmation, Scan Pilotes installe comme d'habitude.</summary>
        void ClaimPersonalPc()
        {
            Answer answer = MessageBox.Show(this,
                L.T("Ce PC vous appartient vraiment ?\n\nSur un PC d’entreprise ou d’école, installer des mises à jour soi-même peut gêner le service informatique (et c’est souvent interdit). Continuez seulement si ce PC est le vôtre.\n\nVous pourrez changer d’avis dans Paramètres."),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != Answer.Yes) return;
            Settings.PersonalPc = true;
            Log.Write("PC géré : l’utilisateur indique que c’est son PC personnel");
            if (_redraw != null) _redraw();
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

            SetScreen(null, new Padding(0),
                new Control[]
                {
                    new TutorialImage(LoadImage(Tutorial.ImageResource(index)), step.Title),
                    Gap(new StepDots(Tutorial.Steps.Length, index), 16),
                    Gap(title, 14),
                    Gap(text, 6),
                },
                Theme.Px(20), true,
                Bar(last ? Primary(L.T("C’est parti !"), EndTutorial) : Primary(L.T("Suivant"), () => ShowTutorial(index + 1)),
                    last ? null : new LinkButton(L.T("Passer"), EndTutorial, false),
                    index > 0 ? new LinkButton(L.T("Précédent"), () => ShowTutorial(index - 1), false) : null));
        }

        void EndTutorial()
        {
            ShowHome();
        }

        static System.Windows.Media.Imaging.BitmapSource LoadImage(string resource)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                    return s != null ? System.Windows.Media.Imaging.BitmapFrame.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None,
                                                                                      System.Windows.Media.Imaging.BitmapCacheOption.OnLoad) : null;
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
            // Pas pendant une analyse ou une installation (elle a pu commencer pendant la recherche de version).
            if (_update == null || _redraw == null) return;
            Answer answer = MessageBox.Show(this,
                L.F("Télécharger et installer la version {0} de Scan Pilotes ?\n\nL’app va redémarrer toute seule.", _update.Version),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != Answer.Yes) return;
            // Le téléchargement se fait à côté : la fenêtre ne se fige pas.
            Action back = _redraw;
            AppUpdateInfo info = _update;
            _redraw = null;
            _installing = true;
            _sidebar.SetLinks();
            SetScreen(null, new Padding(0),
                new Control[]
                {
                    Txt(L.T("Installation de la nouvelle version…"), Theme.Title, Theme.Text, false),
                    Gap(Txt(L.T("Scan Pilotes va redémarrer tout seul."), Theme.Intro, Theme.TextSecondary, false), 8),
                    Gap(new AnalyseIcon(), 32),
                },
                Theme.Px(40), false, null);
            var thread = new Thread(() =>
            {
                Exception error = null;
                try { AppUpdate.Apply(info, true); }
                catch (Exception ex) { error = ex; }
                Ui(() =>
                {
                    _installing = false;
                    if (error == null)
                    {
                        Close();
                        return;
                    }
                    Log.Error("mise à jour de l'app", error);
                    back();
                    MessageBox.Show(this, L.F("La mise à jour n’a pas pu être installée : {0}", error.Message),
                                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        // ───────────────────────────── Écran 2 : analyse ─────────────────────────────

        void StartScan()
        {
            _redraw = null;
            int token = ++_scanToken;
            _scan = null;
            _install = null;
            _choosing = false;
            _todosOpen = false;

            MoodColors blue = MoodColors.For(Mood.Busy);
            var progress = new SlimProgress();
            progress.TrackColor = blue.Track;
            var card = new CardBox();
            var rows = new StepRow[ScanEngine.StepNames.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new StepRow(ScanEngine.StepNames[i]);
                card.Controls.Add(rows[i]);
            }

            Nav(0);
            SetScreen(null, new Padding(0),
                new Control[]
                {
                    new HeroBanner(Mood.Busy, new HeroArt(HeroArtKind.PcScan, blue.Accent, 104), L.T("Vérification en cours…"),
                                   L.T("Cela prend en général 1 à 3 minutes."), progress, null),
                    Gap(card, 18),
                },
                Theme.Px(24), false,
                Bar(null, new LinkButton(L.T("Annuler"), CancelScan, false)));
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
                AppIcons.Preload(result.Items);   // les icônes des applis seront prêtes pour l'écran suivant
                Ui(() =>
                {
                    if (token != _scanToken) return;
                    _scan = result;
                    PcState state = PcState.From(result);
                    PcState.Save(result);
                    _scoreAtScan = state.Score;
                    _sidebar.SetPcName(state.PcName);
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
    }
}
