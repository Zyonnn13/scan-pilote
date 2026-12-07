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
    /// <summary>Écrans « installation en cours » et « terminé ».</summary>
    public partial class MainForm
    {
        // ───────────────────────────── Écran 4 : installation ─────────────────────────────

        void StartInstall()
        {
            StartInstall(null, false);
        }

        /// <summary>
        /// Compte sans droits administrateur : explique qu'il faut le mot de passe de la personne qui gère le PC.
        /// Vrai : on (re)demande à Windows. <paramref name="refused"/> : Windows a déjà été refusé une fois.
        /// </summary>
        bool AdminPasswordNeeded(bool refused)
        {
            string text = (refused ? L.T("Le mot de passe n’a pas été donné, rien n’a été installé.") + "\n\n" : "") +
                L.T("Votre compte ne peut pas installer de mises à jour. Windows va demander le mot de passe d’un compte administrateur : demandez à la personne qui gère ce PC de le taper.");
            DialogResult answer = MessageBox.Show(this, text, L.T("Un mot de passe administrateur est nécessaire"),
                refused ? MessageBoxButtons.RetryCancel : MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            return answer == DialogResult.Retry || answer == DialogResult.OK;
        }

        /// <param name="retry">Null : installer ce qui est coché. Sinon : les échecs à réessayer (écran de fin).</param>
        /// <param name="fromRelaunch">App relancée en administrateur : la question de la batterie a déjà été posée.</param>
        void StartInstall(List<UpdateItem> retry, bool fromRelaunch)
        {
            if (retry == null && !_scan.AutoItems.Any(i => i.Selected))
            {
                MessageBox.Show(this, L.T("Cochez au moins une mise à jour à installer."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (ManagedPc.IsManaged)
            {
                Log.Write("Installation refusée : PC géré par une organisation");
                return;
            }
            if (!fromRelaunch && !BatteryOk()) return;

            // Windows ne permet d'installer qu'avec l'autorisation administrateur : l'app se relance avec,
            // en gardant le résultat de l'analyse (la fenêtre « Oui / Non » de Windows apparaît ici).
            if (!Program.IsAdmin && !Demo.Enabled)
            {
                // Compte standard : Windows demandera le mot de passe d'un administrateur, on prévient avant.
                bool standard = Program.IsStandardUser;
                if (standard && !AdminPasswordNeeded(false)) return;
                while (true)
                {
                    if (Program.RelaunchElevatedToInstall(_scan, Location))
                    {
                        Close();
                        return;
                    }
                    if (!standard || !AdminPasswordNeeded(true)) break;
                }
                if (standard) return;
                MessageBox.Show(this,
                    L.T("Pour installer les mises à jour, Windows demande votre accord.\n\nCliquez sur « Tout mettre à jour », puis sur « Oui » dans la fenêtre de Windows."),
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Applications d'abord (rapide), puis pilotes, puis Windows (le plus long).
            List<UpdateItem> items = (retry ?? _scan.AutoItems.Where(i => i.Selected))
                .OrderBy(i => i.Category == Category.App ? 0 : i.Category == Category.Driver ? 1 : 2)
                .ToList();
            foreach (UpdateItem i in items)
            {
                i.State = ItemState.Waiting;
                i.StateText = null;
            }
            bool first = retry == null;
            InstallSummary previous = _install;
            _installing = true;
            _restartBlocked = false;
            _redraw = null;
            Log.Write((first ? "Installation : début (" : "Installation : nouvel essai (") + items.Count + " éléments)");

            // Pas de redémarrage surprise pendant l'installation (installateur ou Windows).
            if (!Demo.Enabled)
            {
                RestartGuard.BlockWindow(Handle, true);
                RestartGuard.Start();
            }

            // Avant : un point de restauration ; après : les applis du Microsoft Store (pas comptées dans le bilan).
            // Pour un nouvel essai, c'est déjà fait.
            var restore = new UpdateItem { Title = L.T("Point de restauration (pour revenir en arrière si besoin)"), Category = Category.Info };
            var store = new UpdateItem { Title = L.T("Applications du Microsoft Store"), Category = Category.App };
            bool withRestore = first && Settings.RestorePoint;   // réglables dans « Paramètres »
            bool withStore = first && Settings.StoreApps;
            var shown = new List<UpdateItem>();
            if (withRestore) shown.Add(restore);
            shown.AddRange(items);
            if (withStore) shown.Add(store);

            // Bouton « Mettre en pause » : l'appli en cours se termine, puis on attend « Reprendre ».
            var pause = new InstallPause();
            _pause = pause;
            var pauseButton = new RoundButton(L.T("Mettre en pause"), ButtonKind.Secondary);
            pauseButton.Margin = Padding.Empty;

            SlimProgress progress;
            TextBlock current, heading;
            Dictionary<UpdateItem, InstallRow> rows = BuildInstallScreen(shown, pauseButton, out progress, out current, out heading);
            string currentText = null;
            Action<string> setButton = text =>
            {
                pauseButton.Text = text;
                pauseButton.AccessibleName = text;
                if (pauseButton.Parent != null) pauseButton.Parent.PerformLayout();
                pauseButton.Invalidate();
            };
            pauseButton.Click += delegate
            {
                if (pause.IsWaiting)
                {
                    pause.Resume();
                    setButton(L.T("Mettre en pause"));
                    heading.Text = L.T("Installation en cours…");
                    current.Text = currentText ?? "Reprise…";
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
                setButton("Reprendre");
                heading.Text = L.T("Installation en pause");
                current.Text = L.T("En pause. Rien ne s’installe : cliquez sur « Reprendre » pour continuer.");
            });

            int total = items.Count;
            Action<UpdateItem> changedUi = changed => Ui(() =>
            {
                InstallRow row;
                if (!rows.TryGetValue(changed, out row)) return;
                row.SetState(changed.State, StatusText(changed));
                int done = shown.Count(x => x.State == ItemState.Done || x.State == ItemState.Failed);
                progress.Value = Math.Max(0.03f, done / (float)shown.Count);
                if (changed.State == ItemState.Running)
                {
                    int index = items.IndexOf(changed);
                    currentText = index >= 0 ? L.F("{0} sur {1} : {2}", index + 1, total, changed.Title) : changed.Title;
                    if (!pause.Requested) current.Text = currentText;
                    _body.ScrollIntoView(row);
                }
            });
            var thread = new Thread(() =>
            {
                bool ok;
                if (withRestore)
                {
                    restore.State = ItemState.Running;
                    restore.StateText = L.T("Création…");
                    changedUi(restore);
                    if (Demo.Enabled)
                    {
                        Thread.Sleep(1200);
                        restore.StateText = L.T("Créé (démo)");
                        ok = true;
                    }
                    else restore.StateText = SafetySteps.CreateRestorePoint(out ok);
                    restore.State = ok ? ItemState.Done : ItemState.Failed;
                    changedUi(restore);
                }

                // App relancée en administrateur : on retrouve les mises à jour Windows à partir de leur identifiant.
                if (!Demo.Enabled)
                {
                    try { WindowsUpdateScanner.Resolve(items); }
                    catch (Exception ex) { Log.Error("recherche des mises à jour Windows à installer", ex); }
                }

                // Nouvel essai : on ferme d'abord les applis qui étaient ouvertes (l'utilisateur a dit oui).
                foreach (UpdateItem open in items.Where(i => i.InUse))
                {
                    open.State = ItemState.Running;
                    open.StateText = L.T("Fermeture de l’appli…");
                    changedUi(open);
                    if (Demo.Enabled) Thread.Sleep(800);
                    else RunningApps.Close(open.Title);
                    open.State = ItemState.Waiting;
                    open.StateText = null;
                    changedUi(open);
                }

                InstallSummary summary = InstallEngine.Run(items, changedUi, pause);
                pause.WaitIfRequested();

                if (withStore)
                {
                    store.State = ItemState.Running;
                    store.StateText = L.T("Demande au Store…");
                    changedUi(store);
                    if (Demo.Enabled)
                    {
                        Thread.Sleep(1000);
                        store.StateText = L.T("Demandé (démo)");
                        ok = true;
                    }
                    else store.StateText = SafetySteps.UpdateStoreApps(out ok);
                    store.State = ok ? ItemState.Done : ItemState.Failed;
                    changedUi(store);
                }
                if (first)
                {
                    // Première installation : on active le rappel hebdomadaire (désactivable sur l'écran suivant),
                    // puisque tout l'intérêt est que ton ami n'ait plus à y penser.
                    if (!Demo.Enabled && !Reminder.WasChosen() && !Reminder.IsEnabled()) Reminder.Enable();
                }
                else if (previous != null)
                {
                    // Nouvel essai : le bilan compte aussi ce qui avait réussi la première fois.
                    summary.Succeeded += previous.Succeeded;
                    summary.Failed = _scan.AutoItems.Count(i => i.State == ItemState.Failed);
                    summary.RebootRequired |= previous.RebootRequired;
                }

                Log.Write(string.Format("Installation : fin — {0} réussie(s), {1} échec(s), redémarrage {2}",
                    summary.Succeeded, summary.Failed, summary.RebootRequired ? "nécessaire" : "non"));
                if (!Demo.Enabled)
                {
                    RestartGuard.Stop();
                    if (RestartGuard.Aborted > 0) _restartBlocked = true;
                }
                Ui(() =>
                {
                    if (!Demo.Enabled) RestartGuard.BlockWindow(Handle, false);
                    _installing = false;
                    _pause = null;
                    _install = summary;
                    _reminderOn = null;
                    PcState.Save(_scan);   // l'accueil et l'icône près de l'horloge montrent le nouvel état
                    ShowDone();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>Portable sur batterie faible : on conseille de brancher le chargeur avant d'installer.</summary>
        bool BatteryOk()
        {
            int? battery = Power.OnBattery();
            if (!battery.HasValue || battery.Value >= Power.WarnPercent) return true;
            DialogResult answer = MessageBox.Show(this,
                L.F("Votre PC est sur batterie ({0} %).\n\nSi le PC s’éteint pendant une mise à jour de Windows, il peut ne plus démarrer correctement : branchez le chargeur avant d’installer.\n\nInstaller quand même ?", battery.Value),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            return answer == DialogResult.Yes;
        }

        /// <summary>Écran de fin : réessaie les échecs (en fermant d'abord les applis qui étaient ouvertes).</summary>
        void RetryFailed()
        {
            List<UpdateItem> items = _scan.AutoItems.Where(i => i.State == ItemState.Failed && !i.Permanent).ToList();
            if (items.Count == 0) return;
            List<string> open = items.Where(i => i.InUse).Select(i => i.Title).ToList();
            if (open.Count > 0)
            {
                DialogResult answer = MessageBox.Show(this,
                    L.F("Pour réessayer, Scan Pilotes va fermer : {0}.\n\nPensez à enregistrer ce qui est ouvert dedans. Continuer ?", string.Join(", ", open)),
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
            }
            StartInstall(items, false);
        }

        Dictionary<UpdateItem, InstallRow> BuildInstallScreen(List<UpdateItem> items, RoundButton pauseButton, out SlimProgress progress, out TextBlock current, out TextBlock heading)
        {
            progress = new SlimProgress();
            current = Txt(L.T("Préparation…"), Theme.Intro, Theme.Text, false);
            heading = Txt(L.T("Installation en cours…"), Theme.Title, Theme.Text, false);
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
                var row = new InstallRow(item.Title, item);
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
                    heading,
                    Gap(current, 6),
                    Gap(progress, 14),
                    Gap(new InfoBanner(L.T("Vous pouvez continuer à utiliser votre PC, mais ne l’éteignez pas.")), 14),
                },
                new Padding(Theme.Px(32), Theme.Px(32), Theme.Px(32), Theme.Px(16)),
                new Control[] { card }, 0, false, Bar(pauseButton));
            progress.Value = 0.03f;
            // Pas de focus sur « Mettre en pause » : un appui sur Entrée ou Espace ne doit pas l'activer par mégarde.
            ActiveControl = null;
            return rows;
        }

        static string StatusText(UpdateItem item)
        {
            if (item.State == ItemState.Waiting) return "En attente";
            return item.StateText ?? "";
        }

        // ───────────────────────────── Écran 5 : terminé ─────────────────────────────

        /// <summary>Bilan en tuiles : installées, échecs, et la note de santé (avec ce qu'elle a gagné).</summary>
        Control SummaryTiles(InstallSummary s)
        {
            var done = new TileInfo { Label = L.T("Installées"), Icon = OutlineIcon.Download, Checked = true };
            done.Value = s.Succeeded == 0 ? L.T("Aucune") : s.Succeeded.ToString();
            done.ValueColor = s.Succeeded == 0 ? Theme.TextSecondary : Theme.GreenText;
            done.Status = s.Succeeded == 0 ? StatusIcon.None : StatusIcon.Done;

            var failed = new TileInfo { Label = L.T("Échecs"), Icon = OutlineIcon.Info, Checked = true };
            failed.Value = s.Failed == 0 ? L.T("Aucun") : s.Failed.ToString();
            failed.ValueColor = s.Failed == 0 ? Theme.GreenText : Theme.RedText;
            failed.Status = s.Failed == 0 ? StatusIcon.Done : StatusIcon.Failed;

            int score = PcState.From(_scan).Score;
            int gain = _scoreAtScan >= 0 ? score - _scoreAtScan : 0;
            var health = new TileInfo { Label = L.T("Santé du PC"), Icon = OutlineIcon.Shield, Checked = true };
            health.Value = score + "/100" + (gain > 0 ? "  (+" + gain + ")" : "");
            health.ValueColor = ScoreRing.TextColorFor(score);
            health.Status = StatusIcon.None;
            return new TileRow(done, failed, health);
        }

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
                title = L.T(todos.Count == 0 ? "Votre PC est à jour" : "Mises à jour installées");
                sub = L.Plural(s.Succeeded, "mise à jour installée.", "mises à jour installées.");
                if (reboot) sub += " " + L.T("Redémarrez le PC pour terminer.");
            }
            else
            {
                title = L.T("Presque fini");
                sub = L.Plural(s.Succeeded, "mise à jour installée", "mises à jour installées") + ", "
                    + (s.Failed == 1 ? L.T("1 n’a pas pu s’installer.") : L.F("{0} n’ont pas pu s’installer.", s.Failed));
            }

            TextBlock subBlock = Txt(sub, Theme.Intro, Theme.TextSecondary, false);
            subBlock.MaxTextWidth = Theme.Px(480);
            Nav(3, new LinkButton(L.T("Voir le détail"), () => ShowDetail(ShowDone), false),
                   new LinkButton(L.T("Paramètres"), () => ShowSettings(ShowDone), false));
            var body = new List<Control>
            {
                s.Failed == 0 ? (Control)new CheckAnimation(56, !_instant) : new BadgeIcon(HeaderBadge.Almost, 48),
                Gap(Txt(title, Theme.Title, Theme.Text, false), 14),
                Gap(subBlock, 6),
                Gap(SummaryTiles(s), 20),
            };

            // Prévenir : Windows redémarre de lui-même pour finir les mises à jour si on ne le fait pas.
            if (reboot)
                body.Add(Gap(new InfoBanner(L.T("Un redémarrage est nécessaire. Sinon, Windows peut redémarrer tout seul (souvent la nuit ou en dehors de vos heures d’activité) : enregistrez votre travail.")), 16));
            if (_restartBlocked)
                body.Add(Gap(new InfoBanner(L.T("Un programme a voulu redémarrer le PC pendant l’installation : Scan Pilotes l’en a empêché.")), 10));

            if (failed.Count > 0)
            {
                var card = new CardBox();
                bool first = true;
                foreach (UpdateItem item in failed)
                {
                    var row = new InstallRow(item.Title, item);
                    row.TopLine = !first;
                    row.SetState(ItemState.Failed, item.StateText);
                    card.Controls.Add(row);
                    first = false;
                }
                body.Add(Gap(card, 20));

                // « Réessayer » tout de suite (les applis ouvertes seront fermées, après accord).
                int retryable = failed.Count(i => !i.Permanent);
                if (retryable > 0)
                {
                    var retry = new RoundButton(retryable == failed.Count ? L.T("Réessayer") : L.F("Réessayer ({0})", retryable), ButtonKind.Secondary);
                    retry.LeftAligned = true;
                    retry.Margin = Padding.Empty;
                    retry.Click += delegate { RetryFailed(); };
                    body.Add(Gap(retry, 12));
                    if (reboot)
                        body.Add(Gap(Txt(L.T("Si cela échoue encore, redémarrez votre PC, puis relancez Scan Pilotes."),
                                         Theme.Body, Theme.TextSecondary, false), 8));
                }
                List<string> permanent = failed.Where(i => i.Permanent).Select(i => L.F("« {0} »", i.Title)).ToList();
                if (permanent.Count > 0)
                    body.Add(Gap(Txt(string.Join(", ", permanent)
                                     + " " + L.T(permanent.Count == 1 ? "ne pourra pas être mise à jour par Scan Pilotes : à la prochaine analyse, elle passera dans « À faire vous-même », avec ce qu’il faut faire."
                                                                  : "ne pourront pas être mises à jour par Scan Pilotes : à la prochaine analyse, elles passeront dans « À faire vous-même », avec ce qu’il faut faire."),
                                     Theme.Body, Theme.TextSecondary, false), 10));
                body.Add(Gap(new NoteRow(L.T("Un échec que vous ne comprenez pas ? Signalez-le pour aider à corriger Scan Pilotes."),
                                         L.T("Signaler un problème"), () => ShowReportProblem(ShowDone)), 14));
            }
            if (todos.Count > 0) body.Add(Gap(TodoCard(todos), 16));
            body.Add(Gap(ReminderToggle(), 20));

            SetScreen(null, Padding.Empty, body.ToArray(), Theme.Px(32), false,
                Bar(reboot ? Primary(L.T("Redémarrer maintenant"), AskRestart) : Primary(L.T("Fermer"), Close),
                    reboot ? new LinkButton(L.T("Plus tard"), Close, false) : new LinkButton(L.T("Relancer l’analyse"), StartScan, false)));
        }
    }
}
