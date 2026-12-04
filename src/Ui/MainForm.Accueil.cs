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
    }
}
