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
    /// <summary>Écrans « installation en cours » et « terminé ».</summary>
    partial class MainWindow
    {
        // ───────────────────────────── Écran 4 : installation ─────────────────────────────

        /// <summary>« Tout mettre à jour » : l'écran « Avant d'installer » d'abord.</summary>
        void StartInstall()
        {
            if (!CanInstall(null)) return;
            _choices = new InstallChoices { RestorePoint = Settings.RestorePoint };
            ShowBefore();
        }

        /// <summary>Vrai s'il y a quelque chose à installer, et qu'on a le droit de le faire maintenant (sinon, on l'explique).</summary>
        bool CanInstall(List<UpdateItem> retry)
        {
            if (retry == null && !_scan.AutoItems.Any(i => i.Selected))
            {
                MessageBox.Show(this, L.T("Cochez au moins une mise à jour à installer."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (ManagedPc.IsManaged)
            {
                Log.Write("Installation refusée : PC géré par une organisation");
                return false;
            }
            // L'installation automatique de la semaine tourne peut-être déjà.
            if (!Demo.Enabled && SingleInstance.IsInstalling())
            {
                Log.Write("Installation refusée : une autre est déjà en cours");
                MessageBox.Show(this, L.T("Scan Pilotes est déjà en train d’installer des mises à jour. Attendez qu’il ait fini, puis réessayez."),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Compte sans droits administrateur : explique qu'il faut le mot de passe de la personne qui gère le PC.
        /// Vrai : on (re)demande à Windows. <paramref name="refused"/> : Windows a déjà été refusé une fois.
        /// </summary>
        bool AdminPasswordNeeded(bool refused)
        {
            string text = (refused ? L.T("Le mot de passe n’a pas été donné, rien n’a été installé.") + "\n\n" : "") +
                L.T("Votre compte ne peut pas installer de mises à jour. Windows va demander le mot de passe d’un compte administrateur : demandez à la personne qui gère ce PC de le taper.");
            Answer answer = MessageBox.Show(this, text, L.T("Un mot de passe administrateur est nécessaire"),
                refused ? MessageBoxButtons.RetryCancel : MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            return answer == Answer.Retry || answer == Answer.OK;
        }

        /// <param name="retry">Null : installer ce qui est coché. Sinon : les échecs à réessayer (écran de fin).</param>
        /// <param name="fromRelaunch">App relancée en administrateur : la question de la batterie a déjà été posée.</param>
        void StartInstall(List<UpdateItem> retry, bool fromRelaunch)
        {
            if (!CanInstall(retry)) return;
            bool firmware = (retry ?? _scan.AutoItems.Where(i => i.Selected)).Any(i => i.Firmware);
            if (!fromRelaunch && !BatteryOk(firmware)) return;

            // Windows ne permet d'installer qu'avec l'autorisation administrateur : l'app se relance avec,
            // en gardant le résultat de l'analyse (la fenêtre « Oui / Non » de Windows apparaît ici).
            if (!Program.IsAdmin && !Demo.Enabled)
            {
                // Compte standard : Windows demandera le mot de passe d'un administrateur, on prévient avant.
                bool standard = Program.IsStandardUser;
                if (standard && !AdminPasswordNeeded(false)) return;
                while (true)
                {
                    if (Program.RelaunchElevatedToInstall(_scan, Location, _choices))
                    {
                        Close();
                        return;
                    }
                    if (!standard || !AdminPasswordNeeded(true)) break;
                }
                if (standard) return;
                MessageBox.Show(this,
                    L.T("Pour installer les mises à jour, Windows demande votre accord.\n\nCliquez sur « Installer », puis sur « Oui » dans la fenêtre de Windows."),
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Avant : un point de restauration ; après : les applis du Microsoft Store (pas comptées dans le bilan).
            // Pour un nouvel essai, c'est déjà fait. Les deux sont réglables dans « Paramètres ».
            bool first = retry == null;
            var sequence = new InstallSequence(retry ?? _scan.AutoItems.Where(i => i.Selected),
                                               first && _choices.RestorePoint, first && Settings.StoreApps);
            List<UpdateItem> items = sequence.Items;
            foreach (UpdateItem i in items)
            {
                i.State = ItemState.Waiting;
                i.StateText = null;
            }
            InstallSummary previous = _install;
            _installing = true;
            _restartBlocked = false;
            _redraw = null;
            Log.Write((first ? "Installation : début (" : "Installation : nouvel essai (") + items.Count + " éléments)");

            // Pas de redémarrage surprise pendant l'installation (installateur ou Windows).
            if (!Demo.Enabled) RestartGuard.BlockWindow(Handle, true);
            List<UpdateItem> shown = sequence.Shown;

            // Bouton « Mettre en pause » : l'appli en cours se termine, puis on attend « Reprendre ».
            var pause = new InstallPause();
            _pause = pause;
            var pauseButton = new RoundButton(L.T("Mettre en pause"), ButtonKind.Secondary);
            pauseButton.Margin = new Padding(0);

            ProgressRing progress;
            TextBlock current, heading;
            Dictionary<UpdateItem, InstallRow> rows = BuildInstallScreen(shown, pauseButton, out progress, out current, out heading);
            string currentText = null;
            Action<string> setButton = text =>
            {
                pauseButton.Text = text;
            };
            // Rien ne bouge depuis longtemps : on propose de passer à la suivante.
            UpdateItem running = null;
            DateTime moved = DateTime.UtcNow;
            string lastSign = null;
            var stall = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            stall.Tick += delegate
            {
                if (_stallHolder.Content != null || pause.IsWaiting || running == null || DateTime.UtcNow - moved < StallAfter) return;
                Log.Write("Installation « " + running.Title + " » : plus aucun avancement depuis " + (int)StallAfter.TotalMinutes + " min");
                ShowStall(running, pause, () => moved = DateTime.UtcNow);
            };
            stall.Start();

            pauseButton.Click += delegate
            {
                if (pause.IsWaiting)
                {
                    pause.Resume();
                    moved = DateTime.UtcNow;
                    Taskbar(System.Windows.Shell.TaskbarItemProgressState.Normal);
                    setButton(L.T("Mettre en pause"));
                    heading.Text = L.T("Installation en cours…");
                    current.Text = currentText ?? L.T("Reprise…");
                }
                else if (pause.Requested)
                {
                    pause.Resume();   // pause annulée avant d'avoir commencé
                    setButton(L.T("Mettre en pause"));
                    current.Text = currentText ?? "";
                }
                else
                {
                    pause.Request();
                    setButton(L.T("Annuler la pause"));
                    current.Text = L.T("Pause demandée : la mise à jour en cours se termine d’abord…");
                }
            };
            pause.Paused += () => Ui(() =>
            {
                setButton(L.T("Reprendre"));
                Taskbar(System.Windows.Shell.TaskbarItemProgressState.Paused);
                heading.Text = L.T("Installation en pause");
                current.Text = L.T("En pause. Rien ne s’installe : cliquez sur « Reprendre » pour continuer.");
            });

            int total = items.Count;
            Action<UpdateItem> changedUi = changed => Ui(() =>
            {
                InstallRow row;
                if (!rows.TryGetValue(changed, out row)) return;
                row.SetState(changed.State, StatusText(changed));
                double done = Math.Max(0.03, InstallSequence.Progress(shown));
                progress.Value = done;
                TaskbarItemInfo.ProgressValue = done;
                string sign = changed.Title + "|" + changed.State + "|" + changed.StateText;
                if (sign != lastSign)
                {
                    lastSign = sign;
                    moved = DateTime.UtcNow;
                    _stallHolder.Content = null;
                }
                // (Les étapes en plus, point de restauration et Store, ne se sautent pas.)
                running = changed.State == ItemState.Running && items.Contains(changed) ? changed : null;
                if (changed.State == ItemState.Running)
                {
                    int index = items.IndexOf(changed);
                    currentText = index >= 0 ? L.F("{0} sur {1} : {2}", index + 1, total, changed.Title) : changed.Title;
                    if (!pause.Requested) current.Text = currentText;
                    row.BringIntoView();
                }
            });
            var thread = new Thread(() =>
            {
                InstallSummary summary = sequence.Run(changedUi, pause);
                if (first)
                {
                    // Première installation : on active le rappel hebdomadaire (désactivable sur l'écran suivant),
                    // puisque tout l'intérêt est que ton ami n'ait plus à y penser.
                    // (Pas pour un autre compte : la tâche serait celle de l'administrateur qui a tapé son mot de passe.)
                    if (!Demo.Enabled && !UserProfile.IsOtherUser && !Reminder.WasChosen() && !Reminder.IsEnabled()) Reminder.Enable();
                }
                else if (previous != null)
                {
                    // Nouvel essai : le bilan compte aussi ce qui avait réussi la première fois.
                    summary.Succeeded += previous.Succeeded;
                    summary.Failed = _scan.AutoItems.Count(i => i.State == ItemState.Failed);
                    summary.RebootRequired |= previous.RebootRequired;
                    summary.LeftRunning |= previous.LeftRunning;
                }

                Log.Write(string.Format("Installation : fin — {0} réussie(s), {1} échec(s), redémarrage {2}",
                    summary.Succeeded, summary.Failed, summary.RebootRequired ? "nécessaire" : "non"));
                if (!Demo.Enabled && RestartGuard.Aborted > 0) _restartBlocked = true;
                Ui(() =>
                {
                    if (!Demo.Enabled) RestartGuard.BlockWindow(Handle, false);
                    stall.Stop();
                    Taskbar(System.Windows.Shell.TaskbarItemProgressState.None);
                    _installing = false;
                    _pause = null;
                    _install = summary;
                    _reminderOn = null;
                    PcState.Save(_scan);   // l'accueil et l'icône près de l'horloge montrent le nouvel état
                    if (_choices.PowerOff) PowerOffSoon();
                    else ShowDone();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>Portable sur batterie faible : on conseille de brancher le chargeur avant d'installer.</summary>
        bool BatteryOk(bool firmware)
        {
            int? battery = Power.OnBattery();
            if (battery.HasValue && firmware)
            {
                MessageBox.Show(this, L.T("La mise à jour du BIOS a besoin du chargeur : une coupure au milieu peut empêcher le PC de démarrer.\n\nBranchez-le, ou décochez cette mise à jour."),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!battery.HasValue || battery.Value >= Power.WarnPercent) return true;
            Answer answer = MessageBox.Show(this,
                L.F("Votre PC est sur batterie ({0} %).\n\nSi le PC s’éteint pendant une mise à jour de Windows, il peut ne plus démarrer correctement : branchez le chargeur avant d’installer.\n\nInstaller quand même ?", battery.Value),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            return answer == Answer.Yes;
        }

        /// <summary>Écran de fin : réessaie les échecs (en fermant d'abord les applis qui étaient ouvertes).</summary>
        void RetryFailed()
        {
            List<UpdateItem> items = _scan.AutoItems.Where(i => i.State == ItemState.Failed && !i.Permanent).ToList();
            if (items.Count == 0) return;
            List<string> open = items.Where(i => i.InUse).Select(i => i.Title).ToList();
            if (open.Count > 0)
            {
                Answer answer = MessageBox.Show(this,
                    L.F("Pour réessayer, Scan Pilotes va fermer : {0}.\n\nPensez à enregistrer ce qui est ouvert dedans. Continuer ?", string.Join(", ", open)),
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != Answer.Yes) return;
            }
            StartInstall(items, false);
        }

        Dictionary<UpdateItem, InstallRow> BuildInstallScreen(List<UpdateItem> items, RoundButton pauseButton, out ProgressRing progress, out TextBlock current, out TextBlock heading)
        {
            // Bandeau bleu : grande jauge ronde (l'avancement réel), titre, et ce qui s'installe en ce moment.
            MoodColors blue = MoodColors.For(Mood.Busy);
            _stallHolder = new System.Windows.Controls.ContentControl { Focusable = false };
            progress = new ProgressRing(96, blue.Accent) { TrackColor = blue.Track };
            current = Txt(L.T("Préparation…"), Theme.Body, blue.Text, false);
            heading = Txt(L.T("Installation en cours…"), Theme.Title, blue.Title, false);
            var rows = new Dictionary<UpdateItem, InstallRow>();
            var card = new CardBox();
            foreach (UpdateItem item in items)
            {
                if (item.State != ItemState.Done && item.State != ItemState.Failed && item.State != ItemState.Running)
                {
                    item.State = ItemState.Waiting;
                    item.StateText = null;
                }
                var row = new InstallRow(item.Title, item);
                row.SetState(item.State, StatusText(item));
                rows[item] = row;
                card.Controls.Add(row);
            }

            Nav(2);
            SetScreen(
                new Control[]
                {
                    new HeroBanner(Mood.Busy, progress, heading, current, null, null),
                    Gap(new InfoBanner(L.T("Vous pouvez continuer à utiliser votre PC, mais ne l’éteignez pas.")), 14),
                    _stallHolder,
                },
                new Padding(Theme.Px(32), Theme.Px(24), Theme.Px(32), Theme.Px(16)),
                new Control[] { card }, 0, false, Bar(pauseButton));
            progress.Value = 0.03f;
            TaskbarItemInfo.ProgressValue = 0.03;
            Taskbar(System.Windows.Shell.TaskbarItemProgressState.Normal);
            // Pas de focus sur « Mettre en pause » : un appui sur Entrée ou Espace ne doit pas l'activer par mégarde.
            ActiveControl = null;
            return rows;
        }

        /// <summary>Sans le moindre avancement pendant ce temps, on propose de passer à la mise à jour suivante.</summary>
        static readonly TimeSpan StallAfter = TimeSpan.FromMinutes(30);
        System.Windows.Controls.ContentControl _stallHolder;

        /// <summary>« … n'avance plus » : passer à la suivante (sans couper celle en cours), ou laisser faire.</summary>
        void ShowStall(UpdateItem item, InstallPause pause, Action wait)
        {
            _stallHolder.Content = Gap(new SoftCard(OutlineIcon.Info,
                L.F("« {0} » n’avance plus depuis un moment", item.Title),
                L.T("C’est parfois normal pour une grosse mise à jour. Vous pouvez passer à la suivante : celle-ci ne sera pas coupée."),
                L.T("Passer à la suivante"), () =>
                {
                    _stallHolder.Content = null;
                    wait();
                    pause.SkipCurrent();
                }), 10);
        }

        /// <summary>L'avancement sur l'icône de la barre des tâches.</summary>
        void Taskbar(System.Windows.Shell.TaskbarItemProgressState state)
        {
            TaskbarItemInfo.ProgressState = state;
        }

        static string StatusText(UpdateItem item)
        {
            if (item.State == ItemState.Waiting) return L.T("En attente");
            return item.StateText ?? "";
        }

        // ───────────────────────────── Écran 5 : terminé ─────────────────────────────

        void ShowDone()
        {
            _redraw = ShowDone;
            InstallSummary s = _install;
            bool reboot = s.RebootRequired;
            List<UpdateItem> failed = _scan.AutoItems.Where(i => i.State == ItemState.Failed).ToList();
            List<UpdateItem> todos = _scan.Points.Where(i => i.Action != ActionKind.Restart).ToList();

            string title, sub;
            if (s.Failed == 0)
            {
                title = L.T(todos.All(i => i.Unfixable) && _scan.CheckErrors.Count == 0 && _scan.AutoItems.All(i => i.State == ItemState.Done) ? "Votre PC est tiptop" : "Mises à jour installées");
                sub = L.Plural(s.Succeeded, "mise à jour installée.", "mises à jour installées.");
                if (reboot) sub += " " + L.T("Redémarrez le PC pour terminer.");
            }
            else
            {
                title = L.T("Presque fini");
                sub = L.Plural(s.Succeeded, "mise à jour installée", "mises à jour installées") + ", "
                    + L.Plural(s.Failed, "n’a pas pu s’installer.", "n’ont pas pu s’installer.");
            }

            Nav(3, new LinkButton(L.T("Voir le détail"), () => ShowDetail(ShowDone), false),
                   new LinkButton(L.T("Paramètres"), () => ShowSettings(ShowDone), false));

            // Bandeau vert avec la coche dès qu'au moins une mise à jour s'est installée ; les échecs sont dessous, sans « ! ».
            int score = PcState.From(_scan).Score;
            bool good = s.Failed == 0 || s.Succeeded > 0;
            Control visual;
            if (good)
            {
                var check = new CheckAnimation(104, !_instant);
                check.Confetti = true;
                visual = check;
            }
            else
            {
                var ring = new ScoreRing(score, 104, !_instant);
                ring.TrackColor = MoodColors.For(Mood.Todo).Track;
                visual = ring;
            }
            var body = new List<Control>
            {
                new HeroBanner(good ? Mood.Good : Mood.Todo, visual, title, sub,
                               good ? new ScorePill(score, _scoreAtScan) : null, null),
            };

            // Prévenir : Windows redémarre de lui-même pour finir les mises à jour si on ne le fait pas.
            if (reboot)
                body.Add(Gap(new SoftCard(OutlineIcon.Power, L.T("Un redémarrage termine l’installation"),
                    L.T("Sinon, Windows peut redémarrer tout seul (souvent la nuit ou en dehors de vos heures d’activité) : enregistrez votre travail."),
                    null, null), 16));
            if (s.LeftRunning)
                body.Add(Gap(new InfoBanner(L.T("Une mise à jour se termine peut-être encore en arrière-plan : attendez un peu avant de redémarrer ou d’éteindre le PC.")), 10));
            if (_restartBlocked)
                body.Add(Gap(new InfoBanner(L.T("Un programme a voulu redémarrer le PC pendant l’installation : Scan Pilotes l’en a empêché.")), 10));

            if (failed.Count > 0)
            {
                // « Réessayer » tout de suite (les applis ouvertes seront fermées, après accord).
                int retryable = failed.Count(i => !i.Permanent);
                string names = string.Join(", ", failed.Select(i => L.F("« {0} »", i.Title)));
                body.Add(Gap(new SoftCard(OutlineIcon.Retry,
                    L.Plural(failed.Count, "mise à jour n’a pas pu s’installer", "mises à jour n’ont pas pu s’installer"),
                    names + (retryable > 0 ? "\n" + L.T("Pas d’inquiétude : vous pouvez réessayer maintenant, sinon elles seront reproposées à la prochaine analyse.") : ""),
                    retryable == 0 ? null : retryable == failed.Count ? L.T("Réessayer") : L.F("Réessayer ({0})", retryable),
                    RetryFailed), 12));
                if (retryable > 0 && reboot)
                    body.Add(Gap(Txt(L.T("Si cela échoue encore, redémarrez votre PC, puis relancez Scan Pilotes."),
                                     Theme.Body, Theme.TextSecondary, false), 8));
                List<string> permanent = failed.Where(i => i.Permanent).Select(i => L.F("« {0} »", i.Title)).ToList();
                if (permanent.Count > 0)
                    body.Add(Gap(Txt(string.Join(", ", permanent)
                                     + " " + L.T(permanent.Count == 1 ? "ne pourra pas être mise à jour par Scan Pilotes : à la prochaine analyse, elle passera dans « À faire vous-même », avec ce qu’il faut faire."
                                                                  : "ne pourront pas être mises à jour par Scan Pilotes : à la prochaine analyse, elles passeront dans « À faire vous-même », avec ce qu’il faut faire."),
                                     Theme.Body, Theme.TextSecondary, false), 10));
                body.Add(Gap(new NoteRow(L.T("Un échec que vous ne comprenez pas ? Signalez-le pour aider à corriger Scan Pilotes."),
                                         L.T("Signaler un problème"), () => ShowReportProblem(ShowDone)), 14));
            }
            AddTodos(body, todos, ShowDone);
            body.Add(Gap(new NoteRow(L.T("Le PC marche moins bien depuis ces mises à jour ?"), L.T("Revenir en arrière"), () => ShowProblem(ShowDone)), 14));
            body.Add(Gap(ReminderToggle(), 20));

            SetScreen(null, new Padding(0), body.ToArray(), Theme.Px(24), false,
                Bar(reboot ? Primary(L.T("Redémarrer maintenant"), AskRestart) : Primary(L.T("Fermer"), Close),
                    reboot ? new LinkButton(L.T("Plus tard"), Close, false) : new LinkButton(L.T("Vérifier encore"), StartScan, false)));
        }
    }
}
