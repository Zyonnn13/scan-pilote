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
    /// <summary>Actions des boutons : liens, redémarrage, winget, nettoyage, mode automatique, rapport.</summary>
    public partial class MainForm
    {
        // ───────────────────────────── Actions ─────────────────────────────

        void RunAction(UpdateItem item)
        {
            if (item.Action == ActionKind.Restart) AskRestart();
            else if (item.Action == ActionKind.OpenLink) OpenLink(item.Link);
            else if (item.Action == ActionKind.InstallWinget) InstallWinget(item);
            else if (item.Action == ActionKind.CleanDisk) CleanDisk();
            else if (item.Action == ActionKind.IgnoreApp) StopReminding(item);
        }

        /// <summary>Appli à mettre à jour soi-même : « Ne plus me le rappeler ».</summary>
        void StopReminding(UpdateItem item)
        {
            string name = item.ShortTitle ?? item.Title;
            DialogResult answer = MessageBox.Show(this,
                "Ne plus te rappeler de mettre à jour « " + name + " »" + Nbsp + "?\n\n" +
                "Tu pourras changer d’avis dans « Voir le détail ».",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            if (!Demo.Enabled)
            {
                IgnoredApps.Add(item.WingetId);
                ManualApps.Remove(item.WingetId);
            }
            _scan.Items.Remove(item);
            if (_redraw != null) RedrawKeepingScroll(_redraw);
        }

        /// <summary>Active ou désactive le mode « tout seul » (Windows demande l'accord administrateur).</summary>
        /// <param name="screen">L'écran à redessiner après (détail ou paramètres).</param>
        void SetAutoMode(bool on, Action screen)
        {
            if (on)
            {
                DialogResult answer = MessageBox.Show(this,
                    "Chaque semaine (" + Settings.ScheduleText + "), Scan Pilotes installera les mises à jour tout seul, sans rien demander, " +
                    "puis affichera un petit bilan. Un point de restauration est créé avant.\n\n" +
                    "Windows va demander ton accord une seule fois. Activer" + Nbsp + "?",
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
            }
            Cursor = Cursors.WaitCursor;
            bool ok = AutoMode.SetElevated(on);
            Cursor = Cursors.Default;
            _reminderOn = null;
            if (!ok)
                MessageBox.Show(this, on ? "Le mode automatique n’a pas pu être activé (accord refusé ou erreur, le détail est dans le journal)."
                                         : "Le mode automatique n’a pas pu être désactivé (accord refusé ou erreur).",
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            RedrawKeepingScroll(screen);
        }

        /// <summary>Vide les fichiers temporaires, puis ouvre le Nettoyage de disque de Windows.</summary>
        void CleanDisk()
        {
            Cursor = Cursors.WaitCursor;
            var thread = new Thread(() =>
            {
                long freed = DiskCleanup.CleanTemp();
                Ui(() =>
                {
                    Cursor = Cursors.Default;
                    MessageBox.Show(this,
                        DiskCleanup.FormatSize(freed) + " de fichiers temporaires supprimés.\n\n" +
                        "Le Nettoyage de disque de Windows va s’ouvrir : clique sur « OK » pour libérer encore plus de place " +
                        "(vérifie juste que « Téléchargements » n’est pas coché si tu veux garder tes fichiers téléchargés).",
                        AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DiskCleanup.OpenWindowsCleanup();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>Installe winget, puis relance l'analyse. En cas d'échec, ouvre la page du Microsoft Store.</summary>
        void InstallWinget(UpdateItem item)
        {
            _redraw = null;
            _installing = true;
            TextBlock status = Txt("Préparation…", Theme.Intro, Theme.TextSecondary, false);
            Nav(0);
            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    Txt("Installation de l’outil des applications…", Theme.Title, Theme.Text, false),
                    Gap(status, 8),
                    Gap(new AnalyseIcon(), 32),
                },
                Theme.Px(40), false, null);

            string link = item.Link;
            var thread = new Thread(() =>
            {
                bool ok = WingetSetup.TryInstall(text => Ui(() => status.Text = text));
                Ui(() =>
                {
                    _installing = false;
                    if (ok)
                    {
                        StartScan();
                        return;
                    }
                    MessageBox.Show(this,
                        "L’outil n’a pas pu s’installer tout seul.\n\nLe Microsoft Store va s’ouvrir : clique sur « Obtenir » " +
                        "(ou « Mettre à jour »), puis relance l’analyse.",
                        AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    OpenLink(link);
                    ShowResult();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void OpenLink(string target)
        {
            if (string.IsNullOrEmpty(target)) return;
            try
            {
                // Passer par l'Explorateur ouvre le navigateur sans les droits administrateur.
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\""));
            }
            catch
            {
                try { Process.Start(target); }
                catch (Exception ex)
                {
                    Log.Error("ouverture de " + target, ex);
                    MessageBox.Show(this, "Impossible d’ouvrir le lien" + Nbsp + ":\n" + target + "\n\n" + ex.Message,
                                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void AskRestart()
        {
            DialogResult answer = MessageBox.Show(this,
                "Pense à enregistrer ce qui est ouvert (documents, jeux…).\n\nRedémarrer le PC maintenant" + Nbsp + "?",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            try
            {
                Log.Write("Redémarrage demandé");
                var psi = new ProcessStartInfo("shutdown.exe", "/r /t 0");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("redémarrage", ex);
                MessageBox.Show(this, "Le redémarrage n’a pas pu être lancé" + Nbsp + ": " + ex.Message,
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        string ReportText()
        {
            return Report.Build(_scan)
                + Environment.NewLine + "Journal (dernières lignes)" + Environment.NewLine
                + "--------------------------" + Environment.NewLine + Log.Tail(6000);
        }

        /// <summary>
        /// Pour demander de l'aide : le rapport est copié, et un nouvel e-mail s'ouvre (on colle le rapport dedans).
        /// Un lien « mailto » ne peut pas joindre de fichier, d'où le copier-coller.
        /// </summary>
        void EmailReport()
        {
            try
            {
                Clipboard.SetText(ReportText());
                MessageBox.Show(this,
                    "Le rapport est copié.\n\nUn nouvel e-mail va s’ouvrir : écris l’adresse de la personne qui t’aide, " +
                    "clique dans le message et colle le rapport (Ctrl + V).",
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                OpenLink("mailto:?subject=" + Uri.EscapeDataString("Rapport Scan Pilotes")
                         + "&body=" + Uri.EscapeDataString("Bonjour, voici le rapport de Scan Pilotes de mon PC :\r\n\r\n"));
            }
            catch (Exception ex)
            {
                Log.Error("envoi du rapport", ex);
                MessageBox.Show(this, "Le rapport n’a pas pu être copié. Utilise « Enregistrer un rapport sur le Bureau ».",
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void SaveReport()
        {
            try
            {
                string path = Report.DefaultPath();
                string text = ReportText();
                File.WriteAllText(path, text, new UTF8Encoding(true));
                MessageBox.Show(this,
                    "Rapport enregistré sur le Bureau" + Nbsp + ": " + Path.GetFileName(path) +
                    "\n\nTu peux l’envoyer à quelqu’un si tu as besoin d’aide.",
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                OpenLink(path);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement du rapport", ex);
                MessageBox.Show(this, "Impossible d’enregistrer le rapport" + Nbsp + ": " + ex.Message,
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Windows (ou un installateur) veut redémarrer pendant l'installation : on refuse.
            if (_installing && e.CloseReason == CloseReason.WindowsShutDown)
            {
                e.Cancel = true;
                _restartBlocked = true;
                Log.Write("Redémarrage de Windows refusé : installation en cours");
                return;
            }
            if (e.CloseReason != CloseReason.UserClosing)
                Log.Write("Fenêtre fermée (" + e.CloseReason + ")");
            // En pause, rien ne s'installe : on peut fermer sans risque.
            if (_installing && e.CloseReason == CloseReason.UserClosing && _pause != null && _pause.IsWaiting)
                Log.Write("Fenêtre fermée pendant une pause de l’installation");
            else if (_installing && e.CloseReason == CloseReason.UserClosing)
            {
                DialogResult answer = MessageBox.Show(this,
                    "Une installation est en cours. Si tu fermes maintenant, la mise à jour en cours risque d’être interrompue.\n\nFermer quand même" + Nbsp + "?",
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                Log.Write("Fenêtre fermée pendant une installation");
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Application.RemoveMessageFilter(this);
            base.Dispose(disposing);
        }
    }
}
