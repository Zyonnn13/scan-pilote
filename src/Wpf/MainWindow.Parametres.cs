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
    /// <summary>Écran « Paramètres » : tout ce qui se règle, au même endroit.</summary>
    partial class MainWindow
    {
        void ShowSettings(Action back)
        {
            _redraw = () => ShowSettings(back);
            Action again = () => RedrawKeepingScroll(() => ShowSettings(back));
            var header = new Control[]
            {
                Links(new LinkButton(L.T("Retour"), back, true), true),
                Gap(Txt(L.T("Paramètres"), Theme.Title, Theme.Text, false), 4),
            };
            var body = new List<Control>();

            // Tout seul
            bool auto = AutoMode.IsEnabled;
            var automatic = new List<Control>();
            if (auto)
                automatic.Add(Row(L.T("Rappel chaque semaine"), L.T("Remplacé par l’installation automatique"), null, null));
            else
                automatic.Add(Row(L.T("Rappel chaque semaine"), L.T(ReminderOn ? "Activé : une notification s’il y a des mises à jour" : "Désactivé"),
                    L.T(ReminderOn ? "Désactiver" : "Activer"), () => { SetReminder(!ReminderOn); again(); }));
            if (!auto && Program.IsStandardUser)
                automatic.Add(Row(L.T("Installer tout seul chaque semaine"), StandardUserAutoText, null, null));
            else
                automatic.Add(Row(L.T("Installer tout seul chaque semaine"), L.T(auto ? "Activé : rien à faire, un bilan s’affiche" : "Désactivé"),
                    L.T(auto ? "Désactiver" : "Activer"), () => SetAutoMode(!auto, () => ShowSettings(back))));
            string when = Settings.ScheduleText;
            automatic.Add(Row(L.T("Jour et heure"), char.ToUpper(when[0]) + when.Substring(1), L.T("Changer"),
                () => ShowSchedule(() => ShowSettings(back), Settings.ScheduleDay, Settings.ScheduleHour)));
            AddSection(body, L.T("Automatique"), null, automatic);

            // Installation
            AddSection(body, L.T("Pendant l’installation"), null, new[]
            {
                Switch(L.T("Point de restauration avant d’installer"), Settings.RestorePoint, on => Settings.RestorePoint = on, again),
                Switch(L.T("Mettre à jour les applis du Microsoft Store"), Settings.StoreApps, on => Settings.StoreApps = on, again),
                Switch(L.T("Attendre la fin des jeux en plein écran"), Settings.GameMode, on => Settings.GameMode = on, again),
            });

            // Conseils de l'analyse
            AddSection(body, L.T("Conseils de l’analyse"), null, new[]
            {
                Switch(L.T("Prévenir si mes fichiers ne sont pas sauvegardés"), Settings.BackupReminder, on => Settings.BackupReminder = on, again),
                Switch(L.T("Prévenir si trop de programmes au démarrage"), Settings.StartupAdvice, on => Settings.StartupAdvice = on, again),
            });

            // Apparence (changer redémarre la fenêtre)
            Settings.ThemeChoice theme = Settings.Theme;
            AddSection(body, L.T("Apparence"), null, new[]
            {
                ThemeRow(L.T("Comme Windows"), Settings.ThemeChoice.Auto, theme),
                ThemeRow(L.T("Clair"), Settings.ThemeChoice.Light, theme),
                ThemeRow(L.T("Sombre"), Settings.ThemeChoice.Dark, theme),
                Switch(L.T("Couleur de Windows pour les boutons"), Settings.WindowsAccent, on =>
                {
                    Settings.WindowsAccent = on;
                    ChangeTheme(Settings.Theme);   // la fenêtre se rouvre avec la nouvelle couleur
                }, () => { }),
            });

            // Langue (changer rouvre la fenêtre). Les noms des langues restent dans leur propre langue.
            string language = Settings.Language;
            if (language != "fr" && language != "en") language = null;
            AddSection(body, L.T("Langue"), null, new[]
            {
                LanguageRow(L.T("Comme Windows"), null, language),
                LanguageRow("Français", "fr", language),
                LanguageRow("English", "en", language),
            });

            // Applis
            var apps = new List<Control>();
            List<string> ignored = IgnoredApps.All();
            apps.Add(Row(L.T("Applis ignorées"), ignored.Count == 0 ? L.T("Aucune") : string.Join(", ", ignored),
                ignored.Count == 0 ? null : L.T("Réafficher"), () =>
                {
                    IgnoredApps.Clear();
                    MessageBox.Show(this, L.T("Ces applis seront de nouveau proposées à la prochaine analyse."), AppTitle,
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    again();
                }));
            List<ManualApps.Entry> manual = ManualApps.All();
            apps.Add(Row(L.T("Applis à mettre à jour vous-même"), manual.Count == 0 ? L.T("Aucune") : string.Join(", ", manual.Select(m => m.Title)),
                manual.Count == 0 ? null : L.T("Réessayer avec Scan Pilotes"), () =>
                {
                    ManualApps.Clear();
                    MessageBox.Show(this, L.T("Scan Pilotes essaiera de nouveau de les mettre à jour à la prochaine installation."), AppTitle,
                                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                    again();
                }));
            AddSection(body, L.T("Applications"), null, apps);

            // Scan Pilotes
            var app = new List<Control>
            {
                Row(L.T("Version"), AppUpdate.Current.ToString(3), AppUpdate.Configured ? L.T("Rechercher une mise à jour") : null, CheckAppUpdateNow),
                Switch(L.T("Icône près de l’horloge"), Settings.TrayIcon, on =>
                {
                    Settings.TrayIcon = on;
                    TrayApp.Sync();
                }, again),
                Row(L.T("Signaler un problème"), L.T("Envoyer un rapport à l’auteur de Scan Pilotes"), L.T("Signaler"), () => ShowReportProblem(() => ShowSettings(back))),
                Row(L.T("Historique"), L.T("Les mises à jour installées par Scan Pilotes"), L.T("Ouvrir"), () => OpenLink(History.FilePath)),
                Row(L.T("Journal"), L.T("Pour dépanner en cas de problème"), L.T("Ouvrir"), () => OpenLink(Log.FilePath)),
            };
            bool personal = Settings.PersonalPc;
            if (ManagedPc.Detected != ManagedPc.Signal.None)
                app.Add(Row(L.T("PC géré par une organisation"),
                    L.T(personal ? "Vous avez indiqué que c’est votre PC personnel : Scan Pilotes installe" : "Scan Pilotes analyse seulement, sans rien installer"),
                    L.T(personal ? "Analyser seulement" : "C’est mon PC personnel"), () =>
                    {
                        if (personal) Settings.PersonalPc = false;
                        else ClaimPersonalPc();
                        again();
                    }));
            if (Installation.IsInstalled && !Demo.Enabled)
                app.Add(Row(L.T("Désinstaller Scan Pilotes"), L.T("Retire l’app, ses raccourcis, le rappel et ses réglages"), L.T("Désinstaller"), UninstallFromSettings));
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
                Links(new LinkButton(L.T("Retour"), back, true), true),
                Gap(Txt(L.T("Jour et heure"), Theme.Title, Theme.Text, false), 4),
            };
            TextBlock intro = Txt(L.T("Quand vérifier le PC chaque semaine (et installer tout seul, si c’est activé). Si le PC est éteint à ce moment-là, ce sera fait dès qu’il sera allumé."),
                                  Theme.Body, Theme.TextSecondary, false);
            var body = new List<Control> { Gap(intro, 8) };

            var days = new List<Control>();
            foreach (DayOfWeek d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                                            DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday })
            {
                DayOfWeek dd = d;
                string name = Settings.DayName(d);
                name = char.ToUpper(name[0]) + name.Substring(1);
                days.Add(d == day ? new DetailRow(name, L.T("Choisi"), Theme.GreenText, null, null)
                                  : new DetailRow(name, "", Theme.TextSecondary, L.T("Choisir"), () => pick(dd, hour)));
            }
            AddSection(body, L.T("Jour"), null, days);

            var hours = new List<Control>();
            foreach (int h in ScheduleHours)
            {
                int hh = h;
                string name = L.F("{0} ({1} h)", L.T(h < 12 ? "Le matin" : h == 12 ? "À midi" : h < 18 ? "L’après-midi" : h < 20 ? "En fin de journée" : "Le soir"), h);
                hours.Add(h == hour ? new DetailRow(name, L.T("Choisi"), Theme.GreenText, null, null)
                                    : new DetailRow(name, "", Theme.TextSecondary, L.T("Choisir"), () => pick(day, hh)));
            }
            AddSection(body, L.T("Heure"), null, hours);

            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                body.ToArray(), 0, false,
                Bar(Primary(L.T("Enregistrer"), () => SaveSchedule(day, hour, back)), new LinkButton(L.T("Annuler"), back, false)));
        }

        void SaveSchedule(DayOfWeek day, int hour, Action back)
        {
            bool changed = day != Settings.ScheduleDay || hour != Settings.ScheduleHour;
            Settings.ScheduleDay = day;
            Settings.ScheduleHour = hour;
            // Les tâches planifiées sont recréées à la nouvelle heure (le mode automatique demande l'accord de Windows).
            if (changed && !Demo.Enabled)
            {
                Busy(true);
                bool ok = true;
                if (Reminder.IsEnabled()) ok &= Reminder.Enable();
                if (AutoMode.IsEnabled) ok &= AutoMode.SetElevated(true);
                Busy(false);
                _reminderOn = null;
                if (!ok)
                    MessageBox.Show(this, L.T("Le nouveau jour n’a pas pu être enregistré partout (accord refusé ou erreur, le détail est dans le journal)."),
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
            return new DetailRow(name, L.T(on ? "Activé" : "Désactivé"), Theme.TextSecondary,
                                 L.T(on ? "Désactiver" : "Activer"), () => { set(!on); redraw(); });
        }

        Control ThemeRow(string name, Settings.ThemeChoice choice, Settings.ThemeChoice current)
        {
            if (choice == current) return new DetailRow(name, L.T("Choisi"), Theme.GreenText, null, null);
            return new DetailRow(name, "", Theme.TextSecondary, L.T("Choisir"), () => ChangeTheme(choice));
        }

        Control LanguageRow(string name, string code, string current)
        {
            if (code == current) return new DetailRow(name, L.T("Choisi"), Theme.GreenText, null, null);
            return new DetailRow(name, "", Theme.TextSecondary, L.T("Choisir"), () =>
            {
                Settings.Language = code ?? "auto";
                L.Init();
                ChangeTheme(Settings.Theme);   // la fenêtre se rouvre dans la nouvelle langue
            });
        }

        /// <summary>L'apparence (et la langue) se choisit au lancement : la fenêtre se rouvre avec la nouvelle.</summary>
        void ChangeTheme(Settings.ThemeChoice choice)
        {
            Settings.Theme = choice;
            var args = new List<string> { "--sans-lancement" };
            if (choice == Settings.ThemeChoice.Light) args.Add("--clair");
            if (choice == Settings.ThemeChoice.Dark) args.Add("--sombre");
            args.Add(L.English ? "--anglais" : "--francais");
            if (Demo.Enabled) args.Add(Demo.Arg);
            if (ManagedPc.DemoManaged) args.Add(ManagedPc.DemoArg);
            try
            {
                Process.Start(System.Reflection.Assembly.GetEntryAssembly().Location, string.Join(" ", args));
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("relance pour changer l'apparence", ex);
                MessageBox.Show(this, L.T("La nouvelle apparence s’affichera au prochain lancement de Scan Pilotes."), AppTitle,
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        void CheckAppUpdateNow()
        {
            Busy(true);
            var thread = new Thread(() =>
            {
                AppUpdateInfo info = AppUpdate.Check();
                Ui(() =>
                {
                    Busy(false);
                    if (info == null)
                    {
                        MessageBox.Show(this, L.F("Vous avez déjà la dernière version de Scan Pilotes ({0}).", AppUpdate.Current.ToString(3)),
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
            Answer answer = MessageBox.Show(this,
                L.T("Désinstaller Scan Pilotes de ce PC ?\n\nLe rappel de la semaine, l’icône près de l’horloge, les raccourcis, les réglages et le journal seront aussi supprimés."),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != Answer.Yes) return;
            try { Installation.Uninstall(); }
            catch (Exception ex) { Log.Error("désinstallation", ex); }
            MessageBox.Show(this, L.T("Scan Pilotes a été désinstallé."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Installation.DeleteFilesAfterExit();
            Close();
        }
    }
}
