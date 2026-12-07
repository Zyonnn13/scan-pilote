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
    /// <summary>Écrans « accueil », tutoriel et « analyse en cours ».</summary>
    public partial class MainForm
    {
        // ───────────────────────────── Écran 1 : accueil ─────────────────────────────

        void ShowHome()
        {
            _redraw = ShowHome;
            Nav(0, new LinkButton("Comment ça marche" + Nbsp + "?", () => ShowTutorial(0), false),
                   new LinkButton("Paramètres", () => ShowSettings(ShowHome), false));
            if (ManagedPc.IsManaged)
            {
                ShowManagedHome();
                return;
            }
            PcState last = PcState.Load();
            TextBlock intro = Txt("Scan Pilotes vérifie Windows, les pilotes et tes applications, puis installe ce qui manque. " +
                                  "Ça prend en général 1 à 3 minutes.", Theme.Intro, Theme.TextSecondary, false);
            intro.MaxTextWidth = Theme.Px(460);

            var body = new List<Control>
            {
                Txt("Ton PC est-il à jour" + Nbsp + "?", Theme.Title, Theme.Text, false),
                Gap(intro, 10),
            };
            if (WhatsNew.ShouldShow())
                body.Add(Gap(new WhatsNewCard(WhatsNew.Title, WhatsNew.Lines, () =>
                {
                    WhatsNew.MarkSeen();
                    RedrawKeepingScroll(ShowHome);
                }), 20));
            if (last != null)
            {
                // État de la dernière vérification : note, ce qu'il reste à faire, et les 4 tuiles.
                body.Add(Gap(new PcStateCard(last), 20));
                body.Add(Gap(new TileRow(
                    Tile("Windows", OutlineIcon.Windows, last.Windows, last.WindowsChecked),
                    Tile("Pilotes", OutlineIcon.Chip, last.Drivers, last.WindowsChecked),
                    Tile("Applis", OutlineIcon.Apps, last.Apps, last.AppsChecked),
                    Problems(Tile("Sécurité", OutlineIcon.Shield, last.Security, true))), 8));
            }
            // Bilan du mois : pour voir que l'app travaille.
            int month = History.All().Count(h => h.Date.Year == DateTime.Today.Year && h.Date.Month == DateTime.Today.Month);
            if (last != null && month > 0)
                body.Add(Gap(Txt("Ce mois-ci, Scan Pilotes a installé " + Plural(month, "mise à jour", "mises à jour") + ".",
                                 Theme.Body, Theme.GreenText, false), 14));
            body.Add(Gap(Txt("Rien n’est installé sans ton accord.", Theme.Body, Theme.TextSecondary, false), last != null ? (month > 0 ? 4 : 16) : 18));
            if (_update != null)
                body.Add(Gap(new NoteRow("Une nouvelle version de Scan Pilotes est disponible (" + _update.Version + ").",
                                         "Installer", ApplyUpdate), 20));

            SetScreen(null, Padding.Empty, body.ToArray(), Theme.Px(last != null ? 32 : 40), false,
                Bar(Primary(last != null ? "Vérifier maintenant" : "Analyser mon PC", StartScan)));
        }

        /// <summary>Accueil d'un PC d'entreprise ou d'école : analyse seulement, rien n'est installé.</summary>
        void ShowManagedHome()
        {
            TextBlock intro = Txt("Il semble appartenir à une entreprise ou une école : ses mises à jour sont gérées par son service informatique. " +
                                  "Scan Pilotes peut l’analyser, mais n’installera rien pour ne pas gêner leurs réglages.",
                                  Theme.Intro, Theme.TextSecondary, false);
            intro.MaxTextWidth = Theme.Px(480);
            var sign = new NoteRow("Signe détecté" + Nbsp + ": " + ManagedPc.Describe(ManagedPc.Detected) + ".", null, null);

            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    Txt("Ce PC est géré par une organisation", Theme.Title, Theme.Text, false),
                    Gap(intro, 10),
                    Gap(sign, 20),
                },
                Theme.Px(40), false,
                Bar(Primary("Analyser seulement", StartScan), new LinkButton("C’est mon PC personnel", ClaimPersonalPc, false)));
        }

        /// <summary>« C'est mon PC personnel » : après confirmation, Scan Pilotes installe comme d'habitude.</summary>
        void ClaimPersonalPc()
        {
            DialogResult answer = MessageBox.Show(this,
                "Ce PC vous appartient vraiment" + Nbsp + "?\n\n" +
                "Sur un PC d’entreprise ou d’école, installer des mises à jour soi-même peut gêner le service informatique " +
                "(et c’est souvent interdit). Continuez seulement si ce PC est le vôtre.\n\n" +
                "Vous pourrez changer d’avis dans Paramètres.",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            Settings.PersonalPc = true;
            Log.Write("PC géré : l’utilisateur indique que c’est son PC personnel");
            if (_redraw != null) _redraw();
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
            _choosing = false;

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
                AppIcons.Preload(result.Items);   // les icônes des applis seront prêtes pour l'écran suivant
                Ui(() =>
                {
                    if (token != _scanToken) return;
                    _scan = result;
                    PcState state = PcState.From(result);
                    PcState.Save(state);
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
