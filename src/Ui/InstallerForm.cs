using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    /// <summary>
    /// L'installateur, en 3 étapes (Bienvenue → Installation → Terminé), même style que l'app.
    /// Affiché quand on ouvre le fichier reçu alors que l'app n'est pas installée (ou l'est en version plus ancienne).
    /// Result : Installed (ouvrir la version installée), Portable (utiliser sans installer) ou rien (fenêtre fermée).
    /// </summary>
    class InstallerForm : Form
    {
        public enum Choice { None, Installed, Portable }

        static string[] Steps { get { return new[] { L.T("Bienvenue"), L.T("Installation"), L.T("Terminé") }; } }
        readonly StepSidebar _sidebar;
        readonly VBox _body, _footer;
        readonly Version _installedVersion;
        bool _busy;

        public Choice Result { get; private set; }
        /// <summary>Vrai si l'utilisateur veut ouvrir l'app à la fin.</summary>
        public bool OpenAfter { get; private set; }

        public InstallerForm(Version installedVersion)
        {
            _installedVersion = installedVersion;
            Text = Updating ? L.T("Mettre à jour Scan Pilotes") : L.T("Installer Scan Pilotes");
            AccessibleName = Text;
            BackColor = Theme.WindowBg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(660), Theme.Px(420));
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanPilotes.app.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch { }

            _body = new VBox();
            _body.Dock = DockStyle.Fill;
            _body.BackColor = Theme.WindowBg;
            _body.Padding = new Padding(Theme.Px(32), Theme.Px(36), Theme.Px(32), Theme.Px(16));
            _body.MaxContentWidth = Theme.Px(480);

            _footer = new VBox();
            _footer.Dock = DockStyle.Bottom;
            _footer.BackColor = Theme.WindowBg;
            _footer.Padding = new Padding(Theme.Px(32), Theme.Px(14), Theme.Px(28), Theme.Px(18));

            var main = new Panel();
            main.Dock = DockStyle.Fill;
            main.BackColor = Theme.WindowBg;
            main.Controls.Add(_body);
            main.Controls.Add(_footer);

            _sidebar = new StepSidebar(Steps);
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = Theme.Px(190);

            Controls.Add(main);
            Controls.Add(_sidebar);
            ShowWelcome();
        }

        bool Updating { get { return _installedVersion != null; } }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>Barre de titre de la même couleur que la fenêtre (Windows 11), sauf en contraste élevé.</summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Theme.HighContrast) return;
            try
            {
                int dark = Theme.Dark ? 1 : 0;
                // Windows 10 avant la version 2004 : l'attribut s'appelait 19.
                if (DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref dark, 4);
                int caption = ColorTranslator.ToWin32(Theme.WindowBg);
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Theme.Text);
                DwmSetWindowAttribute(Handle, 36, ref text, 4);
            }
            catch { }
        }

        // ───────────────────────────── 1. Bienvenue ─────────────────────────────

        void ShowWelcome()
        {
            _sidebar.SetStep(0);
            var desktop = new ToggleRow(L.T("Ajouter un raccourci sur le Bureau"), !Updating || DesktopShortcutExists(), null);
            desktop.Font = Theme.Body;
            var reminder = new ToggleRow(L.T("Me prévenir chaque semaine s’il y a des mises à jour"),
                                         !Updating || Reminder.IsEnabled(), null);
            reminder.Font = Theme.Body;

            string intro = Updating
                ? L.F("Une version plus ancienne de Scan Pilotes ({0}) est installée sur ce PC. Elle va être remplacée par la version {1}.", _installedVersion.ToString(3), AppUpdate.Current.ToString(3))
                : L.T("Scan Pilotes sera installé sur ce PC, pour votre compte. Aucune autorisation administrateur n’est demandée.");

            Show(new Control[]
                {
                    Txt(Updating ? L.T("Mettre à jour Scan Pilotes") : L.T("Installer Scan Pilotes"), Theme.Title, Theme.Text),
                    Gap(Txt(intro, Theme.Intro, Theme.TextSecondary), 8),
                    Gap(desktop, 22),
                    Gap(reminder, 12),
                },
                Bar(Primary(Updating ? L.T("Mettre à jour") : L.T("Installer"), () => StartInstall(desktop.Checked, reminder.Checked)),
                    Link(L.T("Utiliser sans installer"), () => { Result = Choice.Portable; Close(); })));
        }

        static bool DesktopShortcutExists()
        {
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Scan Pilotes.lnk"));
        }

        // ───────────────────────────── 2. Installation ─────────────────────────────

        void StartInstall(bool desktop, bool reminder)
        {
            _sidebar.SetStep(1);
            _busy = true;
            var progress = new SlimProgress();
            TextBlock status = Txt(L.T("Préparation…"), Theme.Intro, Theme.TextSecondary);
            Show(new Control[]
                {
                    Txt(Updating ? L.T("Mise à jour…") : L.T("Installation…"), Theme.Title, Theme.Text),
                    Gap(status, 8),
                    Gap(progress, 20),
                }, null);
            progress.Value = 0.05f;

            var thread = new Thread(() =>
            {
                Exception error = null;
                try
                {
                    Installation.Install(desktop, reminder, (text, value) => Ui(() =>
                    {
                        status.Text = text;
                        progress.Value = value;
                    }));
                }
                catch (Exception ex)
                {
                    error = ex;
                    Log.Error("installation", ex);
                }
                Thread.Sleep(400);   // laisse voir la barre pleine
                Ui(() =>
                {
                    _busy = false;
                    if (error == null) ShowDone();
                    else ShowError(error);
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        // ───────────────────────────── 3. Terminé ─────────────────────────────

        void ShowDone()
        {
            _sidebar.SetStep(2);
            Result = Choice.Installed;
            Show(new Control[]
                {
                    new BadgeIcon(HeaderBadge.Success, 48),
                    Gap(Txt(Updating ? L.T("Scan Pilotes est à jour") : L.T("Scan Pilotes est installé"), Theme.Title, Theme.Text), 14),
                    Gap(Txt((DesktopShortcutExists() ? L.T("Vous le trouverez dans le menu Démarrer et sur le Bureau.") : L.T("Vous le trouverez dans le menu Démarrer."))
                            + " " + L.T("Vous pouvez supprimer le fichier que vous avez reçu."), Theme.Intro, Theme.TextSecondary), 6),
                },
                Bar(Primary(L.T("Ouvrir Scan Pilotes"), () => { OpenAfter = true; Close(); }),
                    Link(L.T("Fermer"), Close)));
        }

        void ShowError(Exception error)
        {
            _sidebar.SetStep(1);
            Show(new Control[]
                {
                    new BadgeIcon(HeaderBadge.Failure, 48),
                    Gap(Txt(L.T("L’installation n’a pas pu se faire"), Theme.Title, Theme.Text), 14),
                    Gap(Txt(error.Message, Theme.Intro, Theme.TextSecondary), 6),
                    Gap(Txt(L.T("Si Scan Pilotes est ouvert, fermez-le puis réessayez. Vous pouvez aussi l’utiliser sans l’installer."),
                            Theme.Body, Theme.TextSecondary), 12),
                },
                Bar(Primary(L.T("Réessayer"), ShowWelcome),
                    Link(L.T("Utiliser sans installer"), () => { Result = Choice.Portable; Close(); })));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;   // pas pendant la copie
            base.OnFormClosing(e);
        }

        // ───────────────────────────── Outils ─────────────────────────────

        void Show(Control[] body, Control footer)
        {
            SuspendLayout();
            Fill(_body, body);
            Fill(_footer, footer == null ? null : new[] { footer });
            _footer.Visible = footer != null;
            _footer.Height = footer == null ? 0 : _footer.MeasureHeight(_footer.Width > 0 ? _footer.Width : Theme.Px(400));
            ResumeLayout(true);
            _body.PerformLayout();
            _footer.PerformLayout();
            Invalidate(true);
            if (footer != null)
                foreach (Control c in footer.Controls)
                    if (c is RoundButton) ActiveControl = c;
        }

        static void Fill(VBox box, Control[] controls)
        {
            box.SuspendLayout();
            foreach (Control c in box.Controls.Cast<Control>().ToArray()) c.Dispose();
            box.Controls.Clear();
            if (controls != null)
                foreach (Control c in controls)
                    if (c != null) box.Controls.Add(c);
            box.ResumeLayout(true);
        }

        static Control Bar(RoundButton primary, LinkButton link)
        {
            var row = new HBox(Theme.Px(24));
            row.RightAligned = true;
            if (link != null) row.Controls.Add(link);
            row.Controls.Add(primary);
            row.Height = primary.Height;
            return row;
        }

        static RoundButton Primary(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.Primary);
            b.Click += delegate { onClick(); };
            return b;
        }

        static LinkButton Link(string text, Action onClick)
        {
            return new LinkButton(text, onClick, false);
        }

        static TextBlock Txt(string text, Font font, Color color)
        {
            var t = new TextBlock(text, font, color, false);
            t.MaxTextWidth = Theme.Px(480);
            return t;
        }

        static Control Gap(Control c, int top)
        {
            c.Margin = new Padding(0, Theme.Px(top), 0, 0);
            return c;
        }

        void Ui(Action action)
        {
            if (IsDisposed) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }
    }
}
