using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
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
    /// <summary>Écrans « Ce qui se lance avec votre PC », « Batterie » et « Windows 11 ».</summary>
    partial class MainWindow
    {
        /// <summary>En-tête de ces écrans : retour, titre, explication.</summary>
        void ShowHealth(Action back, string title, string text, List<Control> body, Control[] footer)
        {
            var header = new Control[]
            {
                Links(new LinkButton(L.T("Retour"), back, true), true),
                Gap(Txt(title, Theme.Title, Theme.Text, false), 4),
                Gap(Txt(text, Theme.Body, Theme.TextSecondary, false), 6),
            };
            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(14)), body.ToArray(), 0, false, footer);
        }

        /// <summary>Remplace un point du bilan après l'avoir réglé (null : le retirer), et garde le nouvel état.</summary>
        void Settle(ActionKind action, UpdateItem now)
        {
            if (_scan == null) return;
            int at = _scan.Items.FindIndex(i => i.Action == action);
            if (at < 0) return;
            _scan.Items.RemoveAt(at);
            if (now != null) _scan.Items.Add(now);
            _scan.Items = _scan.Items.OrderBy(i => (int)i.Category).ThenByDescending(i => i.Priority).ToList();
            PcState.Save(_scan);
        }

        // ───────────────────────────── Programmes au démarrage ─────────────────────────────

        void ShowStartup(Action back)
        {
            List<StartupApp> apps;
            try { apps = StartupApps.All(); }
            catch (Exception ex)
            {
                Log.Error("liste du démarrage", ex);
                OpenLink("ms-settings:startupapps");
                return;
            }
            ShowStartup(back, apps, apps.ToDictionary(a => a, a => a.On));
        }

        /// <param name="before">L'état de chaque programme en arrivant (« Tout remettre comme avant »).</param>
        void ShowStartup(Action back, List<StartupApp> apps, Dictionary<StartupApp, bool> before)
        {
            Action again = () => RedrawKeepingScroll(() => ShowStartup(back, apps, before));
            _redraw = () => ShowStartup(back, apps, before);
            Action done = () => FinishStartup(back, apps, before);
            var body = new List<Control>();
            var card = new CardBox();
            foreach (StartupApp app in apps)
            {
                StartupApp a = app;
                card.Add(new SwitchRow(a.Name, a.Note, a.On, on => { if (!SetStartup(a, on)) again(); }));
            }
            if (apps.Count > 0) body.Add(card);
            else body.Add(Txt(L.T("Aucun programme ne se lance avec Windows."), Theme.Intro, Theme.Text, false));
            body.Add(Gap(Txt(L.T("Windows, l’antivirus et les pilotes ne sont pas dans cette liste : il faut les laisser."), Theme.Caption, Theme.TextSecondary, false), 12));

            ShowHealth(done, L.T("Ce qui se lance avec votre PC"),
                L.T("Coupez ce dont vous n’avez pas besoin dès l’allumage. Rien n’est supprimé : le programme s’ouvre toujours quand vous cliquez dessus."),
                body, Bar(Primary(L.T("C’est bon"), done), new LinkButton(L.T("Tout remettre comme avant"), () =>
                {
                    foreach (StartupApp a in apps) if (a.On != before[a]) SetStartup(a, before[a]);
                    again();
                }, false)));
        }

        /// <summary>Change un programme tout de suite. Ceux de tout le PC attendent « C'est bon » (un seul accord de Windows).</summary>
        bool SetStartup(StartupApp app, bool on)
        {
            if (app.NeedsAdmin && !Program.IsAdmin)
            {
                app.On = on;
                return true;
            }
            if (StartupApps.Set(app, on)) return true;
            app.On = !on;
            MessageBox.Show(this, L.F("« {0} » n’a pas pu être changé. Le détail est dans le journal.", app.Name), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        void FinishStartup(Action back, List<StartupApp> apps, Dictionary<StartupApp, bool> before)
        {
            List<StartupApp> waiting = Program.IsAdmin ? new List<StartupApp>() : apps.Where(a => a.NeedsAdmin && a.On != before[a]).ToList();
            if (waiting.Count > 0)
            {
                Busy(true);
                bool ok = StartupApps.SetElevated(waiting);
                Busy(false);
                if (!ok)
                {
                    MessageBox.Show(this, L.F("Windows n’a pas donné son accord pour : {0}. Ces programmes restent comme avant.", string.Join(", ", waiting.Select(a => a.Name))),
                                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    foreach (StartupApp a in waiting) a.On = before[a];
                }
            }
            try { if (apps.Any(a => a.On != before[a])) Settle(ActionKind.StartupApps, HealthScanner.Startup()); }
            catch (Exception ex) { Log.Error("démarrage", ex); }
            back();
        }

        // ───────────────────────────── Applis à mettre à jour soi-même ─────────────────────────────

        void ShowManualApps(Action back)
        {
            List<UpdateItem> apps = _scan.ManualApps;
            if (apps.Count == 0)
            {
                back();   // la dernière vient d'être retirée
                return;
            }
            _redraw = () => ShowManualApps(back);
            var card = new CardBox();
            foreach (UpdateItem item in apps)
            {
                UpdateItem it = item;
                card.Add(new CheckupRow(OutlineIcon.Apps, false, item.ShortTitle ?? item.Title, item.Subtitle, item.ShortAction, () => StopReminding(it)));
            }
            ShowHealth(back, L.T("Applis à mettre à jour vous-même"), L.T("Scan Pilotes ne sait pas mettre à jour ces applis. Rien d’urgent : faites-le quand vous vous en servez."),
                new List<Control> { card }, Bar(Primary(L.T("C’est bon"), back)));
        }

        // ───────────────────────────── Batterie ─────────────────────────────

        void ShowBattery(Action back, int percent)
        {
            _redraw = () => ShowBattery(back, percent);
            var box = new CardBox();
            var inside = new VBox { Padding = new Padding(Theme.Px(18)) };
            var line = new HBox(Theme.Px(10)) { LeftAligned = true };
            line.Add(Txt(L.F("{0} %", percent), Theme.Title, Theme.OrangeText, false));
            line.Add(Txt(L.T("de ce qu’elle gardait neuve"), Theme.Body, Theme.TextSecondary, false));
            inside.Add(line);
            inside.Add(Gap(new BatteryBar(percent), 10));
            inside.Add(Gap(Txt(BatteryScanner.Meaning(percent), Theme.Body, Theme.Text, false), 12));
            box.Add(inside);

            var advice = new CardBox();
            advice.Add(Explain(null, L.T("Pour la ménager"), L.T("Évitez de la laisser se vider complètement, et gardez le PC au frais.")));
            advice.Add(Explain(null, L.T("Faut-il la changer ?"), L.T("Seulement si le PC ne tient plus assez longtemps pour vous. Un réparateur peut le faire sur la plupart des modèles.")));
            ShowHealth(back, L.T("Votre batterie est usée"), L.T("C’est normal avec le temps, comme sur un téléphone. Ce n’est pas une panne."),
                new List<Control> { box, Gap(advice, 14) },
                Bar(Primary(L.T("J’ai compris"), back), new LinkButton(L.T("Ne plus me le rappeler"), () =>
                {
                    Settings.BatteryAdvice = false;
                    Settle(ActionKind.Battery, BatteryScanner.Check());
                    back();
                }, false)));
        }

        /// <summary>Une ligne d'explication : titre en gras, phrase en dessous, icône facultative.</summary>
        static Control Explain(OutlineIcon? icon, string title, string text)
        {
            var row = new System.Windows.Controls.DockPanel { Margin = new Padding(Theme.Px(16), Theme.Px(12), Theme.Px(16), Theme.Px(12)) };
            if (icon.HasValue)
            {
                GdiIcon i = GdiIcon.Outline(Theme.Px(22), icon.Value, Theme.Link, 1.8f);
                i.Margin = new Padding(0, 0, Theme.Px(14), 0);
                i.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(i);
            }
            var texts = new VBox();
            texts.Add(Txt(title, Theme.ItemTitle, Theme.Text, false));
            texts.Add(Gap(Txt(text, Theme.Caption, Theme.TextSecondary, false), 2));
            row.Children.Add(texts);
            return row;
        }

        // ───────────────────────────── Windows 11 ─────────────────────────────

        void ShowWindows11(Action back)
        {
            _redraw = () => ShowWindows11(back);
            Windows11Scanner.Result r = Windows11Scanner.Check();
            string site = L.English ? "https://www.microsoft.com/en-gb/software-download/windows11" : "https://www.microsoft.com/fr-fr/software-download/windows11";
            if (r.Answer == Windows11Scanner.Answer.Yes)
            {
                MoodColors green = MoodColors.For(Mood.Good);
                var steps = new CardBox();
                string[] lines =
                {
                    L.T("Sauvegardez vos fichiers importants, par prudence."),
                    L.T("Branchez le PC et gardez une à deux heures devant vous."),
                    L.T("Cliquez sur le bouton. Si Windows 11 n’est pas proposé, passez par le site de Microsoft."),
                };
                for (int i = 0; i < lines.Length; i++)
                {
                    TextBlock t = Txt((i + 1) + ".  " + lines[i], Theme.Body, Theme.Text, false);
                    t.Margin = new Padding(Theme.Px(16), Theme.Px(11), Theme.Px(16), Theme.Px(11));
                    steps.Add(t);
                }
                ShowHealth(back, L.T("Votre PC peut passer à Windows 11"),
                    L.T("Windows 10 ne reçoit plus ses mises à jour de sécurité habituelles. Passer à Windows 11 garde votre PC protégé."),
                    new List<Control>
                    {
                        new HeroBanner(Mood.Good, new HeroArt(HeroArtKind.PcOk, green.Accent, 72), Txt(L.T("C’est gratuit, et vos fichiers restent en place."), Theme.Section, green.Title, false),
                                       Txt(L.T("Windows a vérifié votre PC : tout convient."), Theme.Body, green.Text, false), null, null),
                        Gap(steps, 14),
                    },
                    Bar(Primary(L.T("Ouvrir Windows Update"), () => OpenLink("ms-settings:windowsupdate")), new LinkButton(L.T("Site de Microsoft"), () => OpenLink(site), false)));
                return;
            }
            if (r.Answer == Windows11Scanner.Answer.Unknown)
            {
                ShowHealth(back, L.T("Windows 10 n’est plus mis à jour"),
                    L.T("Il ne reçoit plus ses mises à jour de sécurité habituelles. Windows n’a pas encore dit si votre PC peut passer à Windows 11 : l’outil gratuit de Microsoft le vérifie en une minute."),
                    new List<Control> { Windows10Advice() },
                    Bar(Primary(L.T("Ouvrir le site de Microsoft"), () => OpenLink(site)), new LinkButton(L.T("Plus tard"), back, false)));
                return;
            }
            string why = r.Reasons.Count > 0 ? L.F("La raison : {0}.", HealthScanner.JoinFrench(r.Reasons)) : L.T("Il ne remplit pas les conditions de Microsoft.");
            string after = r.MaybeFixable ? L.T("Ce n’est parfois qu’un réglage du PC à activer : demandez à quelqu’un qui s’y connaît.")
                                          : L.T("Il marche toujours, mais Windows 10 ne reçoit plus ses mises à jour de sécurité habituelles.");
            ShowHealth(back, L.T("Votre PC ne peut pas passer à Windows 11"), why + " " + after, new List<Control> { Windows10Advice() },
                Bar(Primary(L.T("Sauvegarder mes fichiers"), () => OpenLink("ms-settings:backup")), new LinkButton(L.T("Ne plus me le rappeler"), () =>
                {
                    Settings.Windows10Advice = false;
                    Settle(ActionKind.Windows11, null);
                    back();
                }, false)));
        }

        static Control Windows10Advice()
        {
            var card = new CardBox();
            card.Add(Explain(OutlineIcon.Shield, L.T("Continuer avec prudence"), L.T("Gardez le navigateur et l’antivirus à jour, et évitez la banque en ligne sur ce PC.")));
            card.Add(Explain(OutlineIcon.Download, L.T("Mettre vos fichiers à l’abri"), L.T("Quoi que vous décidiez, une sauvegarde est la première chose à faire.")));
            card.Add(Explain(OutlineIcon.Windows, L.T("Changer un jour"), L.T("Un PC vendu avec Windows 11, même d’occasion, n’aura pas ce problème.")));
            return card;
        }
    }
}
