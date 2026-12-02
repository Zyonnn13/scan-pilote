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
            if (!_scan.AutoItems.Any(i => i.Selected))
            {
                MessageBox.Show(this, "Coche au moins une mise à jour à installer.", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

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
                .Where(i => i.Selected)
                .OrderBy(i => i.Category == Category.App ? 0 : i.Category == Category.Driver ? 1 : 2)
                .ToList();
            _installing = true;
            _restartBlocked = false;
            _redraw = null;
            Log.Write("Installation : début (" + items.Count + " éléments)");

            // Pas de redémarrage surprise pendant l'installation (installateur ou Windows).
            RestartGuard.BlockWindow(Handle, true);
            RestartGuard.Start();

            // Avant : un point de restauration ; après : les applis du Microsoft Store (pas comptées dans le bilan).
            var restore = new UpdateItem { Title = "Point de restauration (pour revenir en arrière si besoin)" };
            var store = new UpdateItem { Title = "Applications du Microsoft Store" };
            var shown = new List<UpdateItem> { restore };
            shown.AddRange(items);
            shown.Add(store);

            SlimProgress progress;
            TextBlock current;
            Dictionary<UpdateItem, InstallRow> rows = BuildInstallScreen(shown, out progress, out current);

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
                    current.Text = index >= 0 ? (index + 1) + " sur " + total + Nbsp + ": " + changed.Title : changed.Title;
                    _body.ScrollIntoView(row);
                }
            });
            var thread = new Thread(() =>
            {
                bool ok;
                restore.State = ItemState.Running;
                restore.StateText = "Création…";
                changedUi(restore);
                restore.StateText = SafetySteps.CreateRestorePoint(out ok);
                restore.State = ok ? ItemState.Done : ItemState.Failed;
                changedUi(restore);

                // App relancée en administrateur : on retrouve les mises à jour Windows à partir de leur identifiant.
                try { WindowsUpdateScanner.Resolve(items); }
                catch (Exception ex) { Log.Error("recherche des mises à jour Windows à installer", ex); }

                InstallSummary summary = InstallEngine.Run(items, changedUi);

                store.State = ItemState.Running;
                store.StateText = "Demande au Store…";
                changedUi(store);
                store.StateText = SafetySteps.UpdateStoreApps(out ok);
                store.State = ok ? ItemState.Done : ItemState.Failed;
                changedUi(store);

                // Première installation : on active le rappel hebdomadaire (désactivable sur l'écran suivant),
                // puisque tout l'intérêt est que ton ami n'ait plus à y penser.
                if (!Reminder.WasChosen() && !Reminder.IsEnabled()) Reminder.Enable();

                Log.Write(string.Format("Installation : fin — {0} réussie(s), {1} échec(s), redémarrage {2}",
                    summary.Succeeded, summary.Failed, summary.RebootRequired ? "nécessaire" : "non"));
                RestartGuard.Stop();
                if (RestartGuard.Aborted > 0) _restartBlocked = true;
                Ui(() =>
                {
                    RestartGuard.BlockWindow(Handle, false);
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

            // Prévenir : Windows redémarre de lui-même pour finir les mises à jour si on ne le fait pas.
            if (reboot)
                body.Add(Gap(new InfoBanner("Un redémarrage est nécessaire. Si tu ne le fais pas, Windows peut redémarrer tout seul " +
                                            "(souvent la nuit ou en dehors de tes heures d’activité) : enregistre ton travail."), 16));
            if (_restartBlocked)
                body.Add(Gap(new InfoBanner("Un programme a voulu redémarrer le PC pendant l’installation : Scan Pilotes l’en a empêché."), 10));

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
    }
}
