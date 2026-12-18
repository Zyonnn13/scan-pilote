using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    /// <summary>
    /// Icône près de l'horloge (« ScanPilotes.exe --icone », lancée avec Windows) : verte quand le PC est à jour,
    /// orange s'il y a quelque chose à faire, grise s'il n'a jamais été vérifié. Un clic ouvre Scan Pilotes.
    /// Elle lit l'état enregistré par la dernière vérification (PcState) : elle ne lance aucune analyse.
    /// </summary>
    static class TrayApp
    {
        public const string Arg = "--icone";
        /// <summary>Vérification discrète (sans fenêtre ni notification) lancée une fois par jour par l'icône.</summary>
        public const string CheckArg = "--verifier";
        const string CheckMutexName = @"Local\ScanPilotes-verification";
        const string MutexName = @"Local\ScanPilotes-icone";
        const string QuitEventName = @"Local\ScanPilotes-icone-quitter";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "Scan Pilotes";

        enum Level { Unknown, Ok, Todo }

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);

        // ───────────────────────────── Dans l'app ─────────────────────────────

        /// <summary>
        /// Met en place (ou retire) l'icône selon le réglage : lancement avec Windows, et tout de suite.
        /// Seulement pour l'app installée (pas en mode portable ni démo), et jamais depuis l'app en administrateur.
        /// </summary>
        public static void Sync()
        {
            if (Demo.Enabled || Program.IsAdmin || !Installation.IsInstalled) return;
            try
            {
                if (Settings.TrayIcon)
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                        k.SetValue(RunValue, "\"" + Installation.InstalledExe + "\" " + Arg);
                    if (!IsRunning()) Process.Start(Installation.InstalledExe, Arg);
                }
                else
                {
                    Stop();
                }
            }
            catch (Exception ex)
            {
                Log.Error("icône près de l'horloge", ex);
            }
        }

        /// <summary>Retire l'icône : plus de lancement avec Windows, et celle affichée se ferme.</summary>
        public static void Stop()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (k != null && k.GetValue(RunValue) != null) k.DeleteValue(RunValue, false);
            }
            catch { }
            try
            {
                EventWaitHandle quit;
                if (EventWaitHandle.TryOpenExisting(QuitEventName, out quit))
                    using (quit) quit.Set();
            }
            catch { }
        }

        static bool IsRunning()
        {
            Mutex m;
            if (!Mutex.TryOpenExisting(MutexName, out m)) return false;
            m.Dispose();
            return true;
        }

        // ───────────────────────────── L'icône elle-même ─────────────────────────────

        public static int Run()
        {
            if (!Settings.TrayIcon) return 0;
            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName))
            {
                if (!created) return 0;   // déjà affichée
                Application.EnableVisualStyles();
                Log.Write("Icône près de l'horloge : démarrage");
                using (var icon = new NotifyIcon())
                using (var menu = new ContextMenuStrip())
                using (var timer = new System.Windows.Forms.Timer())
                {
                    IntPtr handle = IntPtr.Zero;
                    Level shown = (Level)(-1);
                    Action refresh = () =>
                    {
                        PcState state = PcState.Load();
                        Level level;
                        string tip = Tooltip(state, DateTime.Now, out level);
                        icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
                        if (level == shown) return;
                        shown = level;
                        Icon old = icon.Icon;
                        IntPtr oldHandle = handle;
                        using (Bitmap bmp = Draw(level, SystemInformation.SmallIconSize.Width))
                        {
                            handle = bmp.GetHicon();
                            icon.Icon = Icon.FromHandle(handle);
                        }
                        if (old != null) old.Dispose();
                        if (oldHandle != IntPtr.Zero) DestroyIcon(oldHandle);
                    };

                    menu.Items.Add(L.T("Ouvrir Scan Pilotes"), null, (s, e) => Open(""));
                    menu.Items.Add(L.T("Vérifier maintenant"), null, (s, e) => Open("--analyser --sans-lancement"));
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(L.T("Masquer cette icône"), null, (s, e) =>
                    {
                        Settings.TrayIcon = false;
                        Stop();
                        MessageBox.Show(L.T("L’icône ne s’affichera plus. Vous pouvez la remettre dans Scan Pilotes → Paramètres."),
                                        "Scan Pilotes", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Application.Exit();
                    });
                    menu.Items[0].Font = new Font(menu.Font, FontStyle.Bold);
                    icon.ContextMenuStrip = menu;
                    icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Open(""); };
                    refresh();
                    icon.Visible = true;

                    // La première fois : Windows 11 range les nouvelles icônes sous la flèche « ^ », on explique comment la garder visible.
                    if (!Settings.TrayTipShown)
                    {
                        Settings.TrayTipShown = true;
                        icon.BalloonTipTitle = L.T("Scan Pilotes est près de l’horloge");
                        icon.BalloonTipText = L.T("Verte : votre PC est à jour. Orange : il y a quelque chose à faire. Si vous ne la voyez pas, cliquez sur la flèche ^ et glissez-la dans la barre des tâches.");
                        icon.BalloonTipIcon = ToolTipIcon.Info;
                        icon.ShowBalloonTip(15000);
                    }
                    DateTime started = DateTime.UtcNow, lastCheck = DateTime.MinValue;

                    // Toutes les 30 secondes : nouvel état, réglage coupé, ou nouvelle version installée à relancer.
                    timer.Interval = 30000;
                    timer.Tick += (s, e) =>
                    {
                        if (!Settings.TrayIcon)
                        {
                            Application.Exit();
                            return;
                        }
                        if (NewVersionInstalled())
                        {
                            Log.Write("Icône près de l'horloge : relance avec la nouvelle version");
                            icon.Visible = false;
                            mutex.ReleaseMutex();
                            try { Process.Start(Installation.InstalledExe, Arg); }
                            catch { }
                            Application.Exit();
                            return;
                        }
                        refresh();

                        // Une fois par jour, une vérification discrète garde la couleur juste
                        // (pas juste après l'allumage, ni pendant un jeu, ni sur batterie faible).
                        if (DateTime.UtcNow - started > TimeSpan.FromMinutes(10) && DateTime.UtcNow - lastCheck > TimeSpan.FromHours(6)
                            && NeedsCheck(PcState.Load(), DateTime.Now) && !GameMode.IsBusy() && !Power.IsLow(Power.WarnPercent))
                        {
                            lastCheck = DateTime.UtcNow;
                            StartCheck();
                        }
                    };
                    timer.Start();

                    // Fermeture demandée par l'app (réglage coupé, désinstallation).
                    var context = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
                    var watcher = new Thread(() =>
                    {
                        quit.WaitOne();
                        context.Post(_ => Application.Exit(), null);
                    });
                    watcher.IsBackground = true;
                    watcher.Start();

                    Application.Run();
                    icon.Visible = false;
                    if (handle != IntPtr.Zero) DestroyIcon(handle);
                }
            }
            return 0;
        }

        internal static bool NeedsCheck(PcState state, DateTime now)
        {
            return state == null || !state.Complete || (now - state.Date) > TimeSpan.FromHours(24);
        }

        static void StartCheck()
        {
            try
            {
                string exe = Installation.IsInstalled ? Installation.InstalledExe : Application.ExecutablePath;
                using (Process p = Process.Start(new ProcessStartInfo(exe, CheckArg) { UseShellExecute = false, CreateNoWindow = true }))
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; }
                    catch { }
                Log.Write("Icône près de l'horloge : vérification du jour lancée");
            }
            catch (Exception ex)
            {
                Log.Error("vérification du jour", ex);
            }
        }

        /// <summary>« --verifier » : analyse sans fenêtre ni notification, pour mettre à jour l'état du PC (et la couleur de l'icône).</summary>
        public static int RunCheck()
        {
            bool created;
            using (var mutex = new Mutex(true, CheckMutexName, out created))
            {
                if (!created) return 0;
                Log.Write("Vérification du jour : début");
                ScanPilotes.Scanners.ScanResult result = ScanPilotes.Scanners.ScanEngine.Run(null);
                PcState.Save(result);
                Log.Write("Vérification du jour : " + result.AutoItems.Count + " mise(s) à jour, " + result.Todos.Count + " à faire");
            }
            return 0;
        }

        static bool NewVersionInstalled()
        {
            try
            {
                Version installed = Installation.InstalledVersion;
                return installed != null && installed > AppUpdate.Current;
            }
            catch
            {
                return false;
            }
        }

        static void Open(string args)
        {
            try
            {
                string exe = Installation.IsInstalled ? Installation.InstalledExe : Application.ExecutablePath;
                Process.Start(exe, args);
            }
            catch (Exception ex)
            {
                Log.Error("ouverture depuis l'icône", ex);
            }
        }

        /// <summary>Texte au survol de l'icône, et sa couleur.</summary>
        static string Tooltip(PcState state, DateTime now, out Level level)
        {
            level = Level.Todo;
            if (state == null)
            {
                level = Level.Unknown;
                return L.T("Scan Pilotes : votre PC n’a pas encore été vérifié");
            }
            if (state.IsOld(now)) return L.F("Scan Pilotes : à vérifier (dernière fois {0})", PcState.Ago(state.Date, now));
            if (state.Security > 0) return L.F("Scan Pilotes : {0}", L.Plural(state.Security, "problème de sécurité", "problèmes de sécurité"));
            if (state.Updates > 0) return L.F("Scan Pilotes : {0}", L.Plural(state.Updates, "mise à jour à faire", "mises à jour à faire"));
            if (state.Todos > 0) return L.F("Scan Pilotes : {0}", L.Plural(state.Todos, "chose à faire vous-même", "choses à faire vous-même"));
            if (!state.Complete)
            {
                level = Level.Unknown;
                return L.T("Scan Pilotes : la vérification n’a pas pu se terminer");
            }
            level = Level.Ok;
            return L.T("Scan Pilotes : votre PC est à jour");
        }

        /// <summary>L'icône de l'app avec une pastille de couleur en bas à droite.</summary>
        static Bitmap Draw(Level level, int size)
        {
            size = Math.Max(16, size);
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                Icons.AppIcon(g, new RectangleF(0, 0, size, size));
                Color dot = level == Level.Ok ? Color.FromArgb(0x13, 0xA1, 0x0E)
                          : level == Level.Todo ? Color.FromArgb(0xF7, 0x63, 0x0C) : Color.FromArgb(0x8A, 0x8A, 0x8A);
                float d = size * 0.46f, x = size - d, y = size - d;
                using (var ring = new SolidBrush(Color.White)) g.FillEllipse(ring, x - 0.5f, y - 0.5f, d + 0.5f, d + 0.5f);
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, x + size * 0.06f, y + size * 0.06f, d - size * 0.12f, d - size * 0.12f);
            }
            return bmp;
        }
    }
}
