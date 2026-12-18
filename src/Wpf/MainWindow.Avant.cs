using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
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
    /// <summary>Écrans « Avant d'installer », « Le PC va s'éteindre » et « Quelque chose ne va plus ? ».</summary>
    partial class MainWindow
    {
        // ───────────────────────────── Avant d'installer ─────────────────────────────

        /// <summary>Ce qui va se passer (nombre, taille, durée, place), et les deux choix : point de restauration, éteindre à la fin.</summary>
        void ShowBefore()
        {
            List<UpdateItem> items = _scan.AutoItems.Where(i => i.Selected).ToList();
            DrawBefore(items);
            // Les vraies tailles arrivent en quelques secondes : l'écran se met à jour tout seul.
            int token = ++_beforeToken;
            Action shown = _redraw;
            AppSizes.Fill(items, () => Ui(() => { if (token == _beforeToken && _redraw == shown) RedrawKeepingScroll(() => DrawBefore(items, shown)); }),
                          () => token != _beforeToken);
        }

        int _beforeToken;

        void DrawBefore(List<UpdateItem> items, Action redraw = null)
        {
            _redraw = redraw ?? ShowBefore;
            InstallPlan plan = InstallPlan.For(items, InstallPlan.FreeSpace());
            bool off = RestoreHelp.ProtectionOff;
            var header = new Control[]
            {
                Txt(L.T("Avant d’installer"), Theme.Title, Theme.Text, false),
                Gap(Txt(plan.Summary, Theme.Intro, Theme.TextSecondary, false), 6),
                plan.EnoughSpace && plan.DiskText.Length > 0 ? Gap(Txt(plan.DiskText, Theme.Body, Theme.TextSecondary, false), 4) : null,
            };
            var body = new List<Control>();
            if (!plan.EnoughSpace)
                body.Add(Gap(new SoftCard(OutlineIcon.Info, L.T("Le disque est presque plein"),
                    plan.DiskText + " " + L.T("Faites de la place avant d’installer, sinon certaines mises à jour risquent d’échouer."),
                    L.T("Nettoyer"), CleanDisk), 12));

            if (plan.Huge.Count > 0)
                body.Add(Gap(new InfoBanner(L.F("Très gros téléchargement : {0}. Ce sera long ; vous pouvez le décocher avec « Choisir ».",
                    string.Join(", ", plan.Huge.Select(i => i.Title + " (" + DiskCleanup.FormatSize(i.Bytes) + ")")))), 12));

            var card = new CardBox();
            if (off)
            {
                _choices.RestorePoint = false;
                var block = new VBox { Padding = new Padding(Theme.Px(16), Theme.Px(14), Theme.Px(16), Theme.Px(14)) };
                block.Add(Txt(L.T("Pas de point de restauration possible"), Theme.ItemTitle, Theme.Text, false));
                block.Add(Gap(Txt(L.T("La « protection du système » est désactivée dans Windows. Pour pouvoir revenir en arrière en cas de problème, activez-la : ouvrez le réglage, puis « Configurer » et « Activer la protection du système »."),
                                  Theme.Caption, Theme.TextSecondary, false), 2));
                var open = new RoundButton(L.T("Ouvrir le réglage"), ButtonKind.Secondary) { LeftAligned = true };
                open.Click += delegate { RestoreHelp.OpenProtection(); };
                block.Add(Gap(open, 10));
                card.Add(block);
            }
            else
                card.Add(Choice(L.T("Créer un point de restauration"),
                    L.T("Une photo des réglages de Windows, pour revenir en arrière si quelque chose ne va plus.") + "\n"
                    + L.F("Rangé par Windows sur le disque {0} (dossier caché).", InstallPlan.SystemDrive) + "\n"
                    + L.T("Vos photos et documents ne sont pas touchés."),
                    _choices.RestorePoint, on => _choices.RestorePoint = on));
            card.Add(Choice(L.T("Éteindre le PC à la fin"),
                L.T("Pratique le soir. Vous aurez 60 secondes pour annuler : pensez à enregistrer votre travail."),
                _choices.PowerOff, on => _choices.PowerOff = on));
            body.Add(Gap(card, 12));

            Nav(2);
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(24), Theme.Px(32), Theme.Px(4)), body.ToArray(), 0, false,
                Bar(Primary(L.T("Installer"), () => StartInstall(null, false)), new LinkButton(L.T("Annuler"), ShowResult, false)));

            // Retour de l'écran de Windows : la protection vient peut-être d'être activée.
            if (off)
                _onActivated = () =>
                {
                    if (RestoreHelp.ProtectionOff) return;
                    _choices.RestorePoint = true;
                    RedrawKeepingScroll(ShowBefore);
                };
        }

        /// <summary>Une case à cocher avec son explication en dessous.</summary>
        static Control Choice(string title, string text, bool on, Action<bool> changed)
        {
            var block = new VBox { Padding = new Padding(Theme.Px(16), Theme.Px(10), Theme.Px(16), Theme.Px(14)) };
            var box = new ToggleRow(title, on, changed) { Strong = true };
            System.Windows.Automation.AutomationProperties.SetHelpText(box, text);
            block.Add(box);
            TextBlock t = Txt(text, Theme.Caption, Theme.TextSecondary, false);
            t.Margin = new Padding(ToggleRow.TextLeft, 0, 0, 0);
            block.Add(t);
            return block;
        }

        // ───────────────────────────── Éteindre à la fin ─────────────────────────────

        const int PowerOffSeconds = 60;
        System.Windows.Threading.DispatcherTimer _powerTimer;

        /// <summary>Fin de l'installation avec « Éteindre le PC à la fin » : compte à rebours, annulable.</summary>
        void PowerOffSoon()
        {
            _choices.PowerOff = false;   // une seule fois : pas de nouveau après « Réessayer »
            // Une installation laissée derrière tourne peut-être encore : éteindre maintenant pourrait l'abîmer.
            if (_install.LeftRunning)
            {
                Log.Write("Extinction annulée : une installation tourne peut-être encore");
                ShowDone();
                return;
            }
            _redraw = null;
            int left = PowerOffSeconds;
            MoodColors blue = MoodColors.For(Mood.Busy);
            TextBlock heading = Txt(L.T("Le PC va s’éteindre"), Theme.Title, blue.Title, false);
            TextBlock count = Txt(L.F("Dans {0} secondes. L’installation est terminée.", left), Theme.Body, blue.Text, false);
            GdiIcon power = GdiIcon.Outline(Theme.Px(56), OutlineIcon.Power, blue.Accent, 1.8f);
            Nav(3);
            Action cancel = () =>
            {
                StopPowerOff();
                Log.Write("Extinction annulée");
                ShowDone();
            };
            SetScreen(null, new Padding(0), new Control[] { new HeroBanner(Mood.Busy, power, heading, count, null, null) }, Theme.Px(24), false,
                Bar(Primary(L.T("Annuler"), cancel), new LinkButton(L.T("Éteindre maintenant"), PowerOff, false)));
            _powerTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _powerTimer.Tick += delegate
            {
                left--;
                count.Text = L.F("Dans {0} secondes. L’installation est terminée.", left);
                if (left <= 0) PowerOff();
            };
            _powerTimer.Start();
            Activate();
        }

        void StopPowerOff()
        {
            if (_powerTimer != null) _powerTimer.Stop();
            _powerTimer = null;
        }

        void PowerOff()
        {
            StopPowerOff();
            Log.Write("Extinction demandée");
            if (Demo.Enabled)
            {
                ShowDone();
                return;
            }
            try
            {
                var psi = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/s /t 0");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("extinction", ex);
                ShowDone();
            }
        }

        // ───────────────────────────── Quelque chose ne va plus ? ─────────────────────────────

        void ShowProblem(Action back)
        {
            _redraw = () => ShowProblem(back);
            var header = new Control[]
            {
                Links(new LinkButton(L.T("Retour"), back, true), true),
                Gap(Txt(L.T("Quelque chose ne va plus ?"), Theme.Title, Theme.Text, false), 4),
            };
            DateTime? last = Settings.LastRestorePoint;
            string when = last.HasValue ? L.F("Dernier point de restauration : {0}.", last.Value.ToString(L.T("d MMMM yyyy 'à' HH:mm"), L.Culture))
                                        : L.T("Scan Pilotes n’a pas encore créé de point de restauration sur ce PC, mais Windows en a peut-être fait un.");
            var body = new List<Control>
            {
                Txt(L.T("Si le PC marche moins bien depuis des mises à jour, Windows peut le remettre comme il était avant."), Theme.Intro, Theme.Text, false),
                Gap(new InfoBanner(when), 14),
            };
            var card = new CardBox();
            string[] steps =
            {
                L.T("Enregistrez votre travail : le PC va redémarrer."),
                L.T("Cliquez sur le bouton en bas. Windows demande votre accord : « Oui »."),
                L.T("Choisissez un point de restauration d’avant le problème, puis « Terminer »."),
            };
            for (int i = 0; i < steps.Length; i++)
            {
                TextBlock t = Txt((i + 1) + ".  " + steps[i], Theme.Body, Theme.Text, false);
                t.Margin = new Padding(Theme.Px(16), Theme.Px(11), Theme.Px(16), Theme.Px(11));
                card.Add(t);
            }
            body.Add(Gap(card, 14));
            body.Add(Gap(Txt(L.T("Vos photos et documents ne sont pas touchés. Les applis et les pilotes installés depuis seront retirés."),
                             Theme.Caption, Theme.TextSecondary, false), 12));
            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)), body.ToArray(), 0, false,
                Bar(Primary(L.T("Revenir en arrière avec Windows"), () =>
                {
                    if (!RestoreHelp.OpenRestore())
                        MessageBox.Show(this, L.T("L’outil de Windows n’a pas pu s’ouvrir. Cherchez « Créer un point de restauration » dans le menu Démarrer."),
                                        AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }), new LinkButton(L.T("Signaler un problème"), () => ShowReportProblem(() => ShowProblem(back)), false)));
        }
    }
}
