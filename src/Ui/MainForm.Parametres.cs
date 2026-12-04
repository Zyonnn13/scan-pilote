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
            automatic.Add(Row("Installer tout seul le samedi", auto ? "Activé : rien à faire, un bilan s’affiche" : "Désactivé",
                auto ? "Désactiver" : "Activer", () => SetAutoMode(!auto, () => ShowSettings(back))));
            AddSection(body, "Automatique", null, automatic);

            // Installation
            AddSection(body, "Pendant l’installation", null, new[]
            {
                Switch("Point de restauration avant d’installer", Settings.RestorePoint, on => Settings.RestorePoint = on, again),
                Switch("Mettre à jour les applis du Microsoft Store", Settings.StoreApps, on => Settings.StoreApps = on, again),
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
                Row("Historique", "Les mises à jour installées par Scan Pilotes", "Ouvrir", () => OpenLink(History.FilePath)),
                Row("Journal", "Pour dépanner en cas de problème", "Ouvrir", () => OpenLink(Log.FilePath)),
            };
            if (Installation.IsInstalled && !Demo.Enabled)
                app.Add(Row("Désinstaller Scan Pilotes", "Retire l’app, ses raccourcis, le rappel et ses réglages", "Désinstaller", UninstallFromSettings));
            AddSection(body, "Scan Pilotes", null, app);

            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                body.ToArray(), 0, false, null);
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
                "Désinstaller Scan Pilotes de ce PC" + Nbsp + "?\n\nLe rappel du samedi, les raccourcis, les réglages et le journal seront aussi supprimés.",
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
