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
                L.F("Ne plus vous rappeler de mettre à jour « {0} » ?\n\nVous pourrez changer d’avis dans « Voir le détail ».", name),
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

        /// <summary>
        /// Compte standard : le mode « tout seul » a besoin des droits administrateur chaque semaine, que ce compte n'a pas
        /// (Windows le créerait pour l'administrateur qui a tapé son mot de passe, et il ne tournerait que quand celui-ci est connecté).
        /// </summary>
        static string StandardUserAutoText
        {
            get { return L.T("Pas disponible sur un compte sans droits administrateur. Le rappel de la semaine vous prévient à la place. Pour installer tout seul, demandez à la personne qui gère ce PC."); }
        }

        /// <summary>Active ou désactive le mode « tout seul » (Windows demande l'accord administrateur).</summary>
        /// <param name="screen">L'écran à redessiner après (détail ou paramètres).</param>
        void SetAutoMode(bool on, Action screen)
        {
            if (on && ManagedPc.IsManaged)
            {
                MessageBox.Show(this, L.T("Ce PC est géré par une organisation : Scan Pilotes n’installe rien tout seul dessus. Si c’est votre PC personnel, indiquez-le dans Paramètres."),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (on && Program.IsStandardUser)
            {
                MessageBox.Show(this, StandardUserAutoText, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (on)
            {
                DialogResult answer = MessageBox.Show(this,
                    L.F("Chaque semaine ({0}), Scan Pilotes installera les mises à jour tout seul, sans rien demander, puis affichera un petit bilan. Un point de restauration est créé avant.\n\nWindows va demander votre accord une seule fois. Activer ?", Settings.ScheduleText),
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
            }
            Cursor = Cursors.WaitCursor;
            bool ok = AutoMode.SetElevated(on);
            Cursor = Cursors.Default;
            _reminderOn = null;
            if (!ok)
                MessageBox.Show(this, on ? L.T("Le mode automatique n’a pas pu être activé (accord refusé ou erreur, le détail est dans le journal).")
                                         : L.T("Le mode automatique n’a pas pu être désactivé (accord refusé ou erreur)."),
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
                        L.F("{0} de fichiers temporaires supprimés.\n\nLe Nettoyage de disque de Windows va s’ouvrir : cliquez sur « OK » pour libérer encore plus de place (vérifiez juste que « Téléchargements » n’est pas coché si vous voulez garder vos fichiers téléchargés).", DiskCleanup.FormatSize(freed)),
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
            TextBlock status = Txt(L.T("Préparation…"), Theme.Intro, Theme.TextSecondary, false);
            Nav(0);
            SetScreen(null, Padding.Empty,
                new Control[]
                {
                    Txt(L.T("Installation de l’outil des applications…"), Theme.Title, Theme.Text, false),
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
                        L.T("L’outil n’a pas pu s’installer tout seul.\n\nLe Microsoft Store va s’ouvrir : cliquez sur « Obtenir » (ou « Mettre à jour »), puis relancez l’analyse."),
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
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + target + "\""));
            }
            catch
            {
                try { Process.Start(target); }
                catch (Exception ex)
                {
                    Log.Error("ouverture de " + target, ex);
                    MessageBox.Show(this, L.T("Impossible d’ouvrir le lien :") + "\n" + target + "\n\n" + ex.Message,
                                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void AskRestart()
        {
            DialogResult answer = MessageBox.Show(this,
                L.T("Pensez à enregistrer ce qui est ouvert (documents, jeux…).\n\nRedémarrer le PC maintenant ?"),
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
            try
            {
                Log.Write("Redémarrage demandé");
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("redémarrage", ex);
                MessageBox.Show(this, L.F("Le redémarrage n’a pas pu être lancé : {0}", ex.Message),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        string ReportText()
        {
            string head;
            if (_scan != null) head = Report.Build(_scan);
            else
            {
                var sb = new System.Text.StringBuilder();
                Report.Header(sb, DateTime.Now);
                sb.AppendLine(L.T("(pas d’analyse dans cette session)"));
                head = sb.ToString();
            }
            return head
                + Environment.NewLine + L.T("Journal (dernières lignes)") + Environment.NewLine
                + "--------------------------" + Environment.NewLine + Log.Tail(6000);
        }

        /// <summary>Le rapport sans le nom d'utilisateur, le nom du PC ni les adresses e-mail.</summary>
        string AnonymousReportText()
        {
            return Report.Anonymize(ReportText(), Environment.UserName,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.MachineName);
        }


        /// <summary>Adresse d'un nouveau ticket GitHub, pré-rempli (le rapport lui-même est collé à la main : trop long pour une adresse).</summary>
        internal static string IssueUrl(string version)
        {
            string body = L.T("**Ce qui s’est passé :**\n\n\n**Rapport de Scan Pilotes** (collez-le ici avec Ctrl + V) :\n\n");
            return "https://github.com/" + AppUpdate.GitHubRepo + "/issues/new?title=" + Uri.EscapeDataString(L.F("Problème avec Scan Pilotes ({0})", version))
                 + "&body=" + Uri.EscapeDataString(body);
        }

        /// <summary>
        /// « Signaler un problème » : la personne voit exactement le rapport (sans son nom ni celui du PC),
        /// puis choisit de l'ouvrir sur GitHub, de l'enregistrer ou de l'envoyer par e-mail. Rien n'est envoyé tout seul.
        /// </summary>
        void ShowReportProblem(Action back)
        {
            _redraw = () => ShowReportProblem(back);
            string report = AnonymousReportText();
            var header = new Control[]
            {
                Links(new LinkButton(L.T("Retour"), back, true), true),
                Gap(Txt(L.T("Signaler un problème"), Theme.Title, Theme.Text, false), 4),
            };
            TextBlock intro = Txt(L.T("Voici exactement ce qui sera envoyé. Votre nom d’utilisateur et le nom du PC ont été retirés. Le rapport s’ouvre sur GitHub (un compte gratuit est nécessaire) ; sans compte, enregistrez-le ou envoyez-le par e-mail."),
                                  Theme.Body, Theme.TextSecondary, false);
            intro.MaxTextWidth = Theme.Px(520);
            TextBlock preview = Txt(report, Theme.Caption, Theme.TextSecondary, false);
            _sidebar.SetLinks();
            SetScreen(header, new Padding(Theme.Px(32), Theme.Px(16), Theme.Px(32), Theme.Px(12)),
                new Control[] { Gap(intro, 8), Gap(preview, 16) }, 0, false,
                Bar(Primary(L.T("Ouvrir sur GitHub"), () => OpenIssue(report)),
                    new LinkButton(L.T("Envoyer par e-mail"), () => EmailReport(report), false),
                    new LinkButton(L.T("Enregistrer le rapport"), () => SaveReport(report), false)));
        }

        /// <summary>Copie le rapport (pour le coller sur GitHub ou dans un e-mail). Faux, avec un message, si ça n'a pas marché.</summary>
        bool CopyReport(string report)
        {
            try
            {
                Clipboard.SetText(report);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("copie du rapport", ex);
                MessageBox.Show(this, L.T("Le rapport n’a pas pu être copié. Utilisez « Enregistrer le rapport »."),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        void OpenIssue(string report)
        {
            if (!CopyReport(report)) return;
            MessageBox.Show(this,
                L.T("Le rapport est copié.\n\nGitHub va s’ouvrir : connectez-vous (compte gratuit), décrivez ce qui s’est passé, collez le rapport à l’endroit indiqué (Ctrl + V), puis cliquez sur « Create »."),
                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Log.Write("Signalement : ouverture d’un ticket GitHub");
            OpenLink(IssueUrl(AppUpdate.Current.ToString(3)));
        }

        /// <summary>
        /// Pour demander de l'aide : le rapport est copié, et un nouvel e-mail s'ouvre (on colle le rapport dedans).
        /// Un lien « mailto » ne peut pas joindre de fichier, d'où le copier-coller.
        /// </summary>
        void EmailReport(string report)
        {
            if (!CopyReport(report)) return;
            MessageBox.Show(this,
                L.T("Le rapport est copié.\n\nUn nouvel e-mail va s’ouvrir : écrivez l’adresse de la personne qui vous aide, cliquez dans le message et collez le rapport (Ctrl + V)."),
                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            OpenLink("mailto:?subject=" + Uri.EscapeDataString(L.T("Rapport Scan Pilotes"))
                     + "&body=" + Uri.EscapeDataString(L.T("Bonjour, voici le rapport de Scan Pilotes de mon PC :") + "\r\n\r\n"));
        }

        void SaveReport()
        {
            SaveReport(ReportText());
        }

        void SaveReport(string text)
        {
            try
            {
                string path = Report.DefaultPath();
                File.WriteAllText(path, text, new UTF8Encoding(true));
                MessageBox.Show(this,
                    L.F("Rapport enregistré sur le Bureau : {0}\n\nVous pouvez l’envoyer à quelqu’un si vous avez besoin d’aide.", Path.GetFileName(path)),
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                OpenLink(path);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement du rapport", ex);
                MessageBox.Show(this, L.F("Impossible d’enregistrer le rapport : {0}", ex.Message),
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
                    L.T("Une installation est en cours. Si vous fermez maintenant, la mise à jour en cours risque d’être interrompue.\n\nFermer quand même ?"),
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
