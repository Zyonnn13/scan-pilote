using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    /// <summary>Écran « Paramètres » : tout ce qui se règle, au même endroit.</summary>
    public partial class MainForm
    {
        void ShowSettings(Action back)
        {
            _redraw = () => ShowSettings(back);
            Action again = () => RedrawKeepingScroll(() => ShowSettings(back));
            var header = new Control[]
            {
                Links(new LinkButton("Retour", back, true), true),
                Gap(Txt("Paramètres", Theme.Title, Theme.Text, false), 4),
            };
            var body = new List<Control>();

            // Tout seul
            bool auto = AutoMode.IsEnabled;
            var automatic = new List<Control>();
            if (auto)
                automatic.Add(Row("Rappel chaque semaine", "Remplacé par l’installation automatique", null, null));
            else
                automatic.Add(Row("Rappel chaque semaine", ReminderOn ? "Activé : une notification s’il y a des mises à jour" : "Désactivé",
                    ReminderOn ? "Désactiver" : "Activer", () => { SetReminder(!ReminderOn); again(); }));
            automatic.Add(Row("Installer tout seul chaque semaine", auto ? "Activé : rien à faire, un bilan s’affiche" : "Désactivé",
                auto ? "Désactiver" : "Activer", () => SetAutoMode(!auto, () => ShowSettings(back))));
            string when = Settings.ScheduleText;
            automatic.Add(Row("Jour et heure", char.ToUpper(when[0]) + when.Substring(1), "Changer",
                () => ShowSchedule(() => ShowSettings(back), Settings.ScheduleDay, Settings.ScheduleHour)));
            AddSection(body, "Automatique", null, automatic);

            // Installation
            AddSection(body, "Pendant l’installation", null, new[]
            {
                Switch("Point de restauration avant d’installer", Settings.RestorePoint, on => Settings.RestorePoint = on, again),
                Switch("Mettre à jour les applis du Microsoft Store", Settings.StoreApps, on => Settings.StoreApps = on, again),
                Switch("Attendre la fin des jeux en plein écran", Settings.GameMode, on => Settings.GameMode = on, again),
            });

            // Conseils de l'analyse
            AddSection(body, "Conseils de l’analyse", null, new[]
            {
                Switch("Prévenir si mes fichiers ne sont pas sauvegardés", Settings.BackupReminder, on => Settings.BackupReminder = on, again),
                Switch("Prévenir si trop de programmes au démarrage", Settings.StartupAdvice, on => Settings.StartupAdvice = on, again),
            });

            // Apparence (changer redémarre la fenêtre)
            Settings.ThemeChoice theme = Settings.Theme;
            AddSection(body, "Apparence", null, new[]
            {
                ThemeRow("Comme Windows", Settings.ThemeChoice.Auto, theme),
                ThemeRow("Clair", Settings.ThemeChoice.Light, theme),
                ThemeRow("Sombre", Settings.ThemeChoice.Dark, theme),
                Switch("Couleur de Windows pour les boutons", Settings.WindowsAccent, on =>
                {
                    Settings.WindowsAccent = on;
                    ChangeTheme(Settings.Theme);   // la fenêtre se rouvre avec la nouvelle couleur
                }, () => { }),
            });

            // Applis
            var apps = new List<Control>();
            List<string> ignored = IgnoredApps.All();
            apps.Add(Row("Applis ignorées", ignored.Count == 0 ? "Aucune" : string.Join(", ", ignored),
                ignored.Count == 0 ? null : "Réafficher", () =>
                {
                    IgnoredApps.Clear();
                    MessageBox.Show(this, "Ces applis seront de nouveau proposées à la prochaine analyse.", AppTitle,
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    again();
                }));
            List<ManualApps.Entry> manual = ManualApps.All();
            apps.Add(Row("Applis à mettre à jour toi-même", manual.Count == 0 ? "Aucune" : string.Join(", ", manual.Select(m => m.Title)),
                manual.Count == 0 ? null : "Réessayer avec Scan Pilotes", () =>
                {
                    ManualApps.Clear();
                    MessageBox.Show(this, "Scan Pilotes essaiera de nouveau de les mettre à jour à la prochaine installation.", AppTitle,
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    again();
                }));
            AddSection(body, "Applications", null, apps);

            // Scan Pilotes
            var app = new List<Control>
            {
                Row("Version", AppUpdate.Current.ToString(3), AppUpdate.Configured ? "Rechercher une mise à jour" : null, CheckAppUpdateNow),
                Switch("Icône près de l’horloge", Settings.TrayIcon, on =>
                {
                    Settings.TrayIcon = on;
                    TrayApp.Sync();
                }, again),
                Row("Signaler un problème", "Envoyer un rapport à l’auteur de Scan Pilotes", "Signaler", () => ShowReportProblem(() => ShowSettings(back))),
                Row("Historique", "Les mises à jour installées par Scan Pilotes", "Ouvrir", () => OpenLink(History.FilePath)),
                Row("Journal", "Pour dépanner en cas de problème", "Ouvrir", () => OpenLink(Log.FilePath)),
            };
            if (ManagedPc.Detected != ManagedPc.Signal.None)
                app.Add(Row("PC géré par une organisation",
                    Settings.PersonalPc ? "Vous avez indiqué que c’est votre PC personnel : Scan Pilotes installe" : "Scan Pilotes analyse seulement, sans rien installer",
                    Settings.PersonalPc ? "Analyser seulement" : "C’est mon PC personnel", () =>
                    {
                        if (Settings.PersonalPc) Settings.PersonalPc = false;
                        else ClaimPersonalPc();
                        again();
                    }));
            if (Installation.IsInstalled && !Demo.Enabled)
                app.Add(Row("Désinstaller Scan Pilotes", "Retire l’app, ses raccourcis, le rappel et ses réglages", "Désinstaller", UninstallFromSettings));
            AddSection(body, "Scan Pilotes", null, app);

            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                body.ToArray(), 0, false, null);
        }

        static readonly int[] ScheduleHours = { 9, 12, 15, 18, 20 };

        /// <summary>Choix du jour et de l'heure du rappel et du mode automatique (enregistré avec « Enregistrer »).</summary>
        void ShowSchedule(Action back, DayOfWeek day, int hour)
        {
            _redraw = () => ShowSchedule(back, day, hour);
            Action<DayOfWeek, int> pick = (d, h) => RedrawKeepingScroll(() => ShowSchedule(back, d, h));
            var header = new Control[]
            {
                Links(new LinkButton("Retour", back, true), true),
                Gap(Txt("Jour et heure", Theme.Title, Theme.Text, false), 4),
            };
            TextBlock intro = Txt("Quand vérifier le PC chaque semaine (et installer tout seul, si c’est activé). " +
                                  "Si le PC est éteint à ce moment-là, ce sera fait dès qu’il sera allumé.",
                                  Theme.Body, Theme.TextSecondary, false);
            var body = new List<Control> { Gap(intro, 8) };

            var days = new List<Control>();
            foreach (DayOfWeek d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                                            DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday })
            {
                DayOfWeek dd = d;
                string name = Settings.DayName(d);
                name = char.ToUpper(name[0]) + name.Substring(1);
                days.Add(d == day ? new DetailRow(name, "Choisi", Theme.GreenText, null, null)
                                  : new DetailRow(name, "", Theme.TextSecondary, "Choisir", () => pick(dd, hour)));
            }
            AddSection(body, "Jour", null, days);

            var hours = new List<Control>();
            foreach (int h in ScheduleHours)
            {
                int hh = h;
                string name = (h < 12 ? "Le matin" : h == 12 ? "À midi" : h < 18 ? "L’après-midi" : h < 20 ? "En fin de journée" : "Le soir")
                              + " (" + h + Nbsp + "h)";
                hours.Add(h == hour ? new DetailRow(name, "Choisi", Theme.GreenText, null, null)
                                    : new DetailRow(name, "", Theme.TextSecondary, "Choisir", () => pick(day, hh)));
            }
            AddSection(body, "Heure", null, hours);

            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                body.ToArray(), 0, false,
                Bar(Primary("Enregistrer", () => SaveSchedule(day, hour, back)), new LinkButton("Annuler", back, false)));
        }

        void SaveSchedule(DayOfWeek day, int hour, Action back)
        {
            bool changed = day != Settings.ScheduleDay || hour != Settings.ScheduleHour;
            Settings.ScheduleDay = day;
            Settings.ScheduleHour = hour;
            // Les tâches planifiées sont recréées à la nouvelle heure (le mode automatique demande l'accord de Windows).
            if (changed && !Demo.Enabled)
            {
                Cursor = Cursors.WaitCursor;
                bool ok = true;
                if (Reminder.IsEnabled()) ok &= Reminder.Enable();
                if (AutoMode.IsEnabled) ok &= AutoMode.SetElevated(true);
                Cursor = Cursors.Default;
                _reminderOn = null;
                if (!ok)
                    MessageBox.Show(this, "Le nouveau jour n’a pas pu être enregistré partout (accord refusé ou erreur, le détail est dans le journal).",
                                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            back();
        }

        static Control Row(string name, string text, string link, Action action)
        {
            return new DetailRow(name, text, Theme.TextSecondary, link, link == null ? null : action);
        }

        /// <summary>Réglage oui / non : le texte dit l'état, le lien le change.</summary>
        static Control Switch(string name, bool on, Action<bool> set, Action redraw)
        {
            return new DetailRow(name, on ? "Activé" : "Désactivé", Theme.TextSecondary,
                                 on ? "Désactiver" : "Activer", () => { set(!on); redraw(); });
        }

        Control ThemeRow(string name, Settings.ThemeChoice choice, Settings.ThemeChoice current)
        {
            if (choice == current) return new DetailRow(name, "Choisi", Theme.GreenText, null, null);
            return new DetailRow(name, "", Theme.TextSecondary, "Choisir", () => ChangeTheme(choice));
        }

        /// <summary>L'apparence se choisit au lancement : la fenêtre se rouvre avec la nouvelle.</summary>
        void ChangeTheme(Settings.ThemeChoice choice)
        {
            Settings.Theme = choice;
            var args = new List<string> { "--sans-lancement" };
            if (choice == Settings.ThemeChoice.Light) args.Add("--clair");
            if (choice == Settings.ThemeChoice.Dark) args.Add("--sombre");
            if (Demo.Enabled) args.Add(Demo.Arg);
            try
            {
                Process.Start(Application.ExecutablePath, string.Join(" ", args));
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("relance pour changer l'apparence", ex);
                MessageBox.Show(this, "La nouvelle apparence s’affichera au prochain lancement de Scan Pilotes.", AppTitle,
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        void CheckAppUpdateNow()
        {
            Cursor = Cursors.WaitCursor;
            var thread = new Thread(() =>
            {
                AppUpdateInfo info = AppUpdate.Check();
                Ui(() =>
                {
                    Cursor = Cursors.Default;
                    if (info == null)
                    {
                        MessageBox.Show(this, "Tu as déjà la dernière version de Scan Pilotes (" + AppUpdate.Current.ToString(3) + ").",
                                        AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    _update = info;
                    ApplyUpdate();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void UninstallFromSettings()
        {
            DialogResult answer = MessageBox.Show(this,
                "Désinstaller Scan Pilotes de ce PC" + Nbsp + "?\n\nLe rappel de la semaine, l’icône près de l’horloge, les raccourcis, les réglages et le journal seront aussi supprimés.",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            try { Installation.Uninstall(); }
            catch (Exception ex) { Log.Error("désinstallation", ex); }
            MessageBox.Show(this, "Scan Pilotes a été désinstallé.", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Installation.DeleteFilesAfterExit();
            Close();
        }
    }
}
