using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ScanPilotes.Installers;
using ScanPilotes.Scanners;
using ScanPilotes.Services;
using Control = System.Windows.FrameworkElement;
using Padding = System.Windows.Thickness;
using Answer = System.Windows.Forms.DialogResult;
using MessageBoxButtons = System.Windows.Forms.MessageBoxButtons;
using MessageBoxIcon = System.Windows.Forms.MessageBoxIcon;
using MessageBoxDefaultButton = System.Windows.Forms.MessageBoxDefaultButton;
using U = ScanPilotes.Ui;

namespace ScanPilotes.Wpf
{
    /// <summary>
    /// La fenêtre. Chaque écran est fait de trois zones :
    /// un en-tête fixe (installation, détail), un corps qui défile, et un pied fixe avec le bouton principal.
    /// Parcours : accueil → analyse → résultat → installation → terminé, plus l'écran « détail ».
    /// Ce fichier contient la fenêtre elle-même ; chaque écran est dans son fichier MainWindow.*.cs.
    /// </summary>
    partial class MainWindow : Window
    {
        const string AppTitle = "Scan Pilotes";
        static string ReminderText { get { return L.T("Me prévenir chaque semaine s’il y a des mises à jour"); } }

        StepSidebar _sidebar = new StepSidebar();
        readonly Grid _stage = new Grid();
        readonly bool _autoScan;
        bool _installOnShow;
        /// <summary>Ce qui a été coché sur l'écran « Avant d'installer ».</summary>
        InstallChoices _choices = new InstallChoices();
        ScanResult _scan;
        InstallSummary _install;
        bool _installing;
        InstallPause _pause;
        int _scanToken;
        AppUpdateInfo _update;
        bool? _reminderOn;
        bool _choosing;
        /// <summary>La liste des « choses à faire vous-même » est dépliée.</summary>
        bool _todosOpen;
        /// <summary>Un redémarrage a été refusé ou annulé pendant l'installation (on le dit sur l'écran de fin).</summary>
        bool _restartBlocked;
        /// <summary>Redessine l'écran affiché. Null pendant l'analyse et l'installation.</summary>
        Action _redraw;
        /// <summary>Note de santé juste après l'analyse (-1 : inconnue), pour montrer ce qu'elle a gagné à la fin.</summary>
        int _scoreAtScan = -1;
        /// <summary>Le prochain écran remplace le même écran (case cochée…) : pas d'animation.</summary>
        bool _instant;

        UIElement _screen;
        ScrollViewer _scroll;
        Control _focusTarget;

        /// <summary>App relancée en administrateur : reprend l'analyse faite sans droits et installe tout de suite.</summary>
        public MainWindow(ScanResult scan, System.Drawing.Point location, InstallChoices choices) : this(false)
        {
            _choices = choices ?? new InstallChoices { RestorePoint = Settings.RestorePoint };
            _scan = scan;
            _scoreAtScan = PcState.From(scan).Score;
            _installOnShow = true;
            // Position en pixels de l'écran : appliquée une fois la fenêtre créée (voir SourceInitialized).
            _startPixels = location;
        }

        System.Drawing.Point? _startPixels;

        public MainWindow(bool autoScan)
        {
            _autoScan = autoScan;
            Title = AppTitle;
            FontFamily = Font.Family;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TaskbarItemInfo = new System.Windows.Shell.TaskbarItemInfo();
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Rect area = SystemParameters.WorkArea;
            Width = Math.Min(Theme.Px(800), area.Width - 40);
            Height = Math.Min(Theme.Px(540), area.Height - 60);
            MinWidth = Math.Min(Theme.Px(640), area.Width - 40);
            MinHeight = Math.Min(Theme.Px(460), area.Height - 40);
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanPilotes.app.ico"))
                    if (s != null) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch { }

            Dress();

            SourceInitialized += delegate
            {
                U.Theme.ApplyTitleBar(Handle);
                if (_startPixels.HasValue) MoveToPixels(_startPixels.Value);
            };
            ContentRendered += OnShown;
            Activated += delegate { if (_onActivated != null) _onActivated(); };
            ShowHome();
        }

        /// <summary>Appelé quand la fenêtre revient devant (écran « Avant d'installer » : un réglage de Windows a pu changer).</summary>
        Action _onActivated;

        /// <summary>Habille la fenêtre : couleurs, styles et barre de gauche (au lancement, puis si l'apparence ou la langue change).</summary>
        void Dress()
        {
            Background = Theme.B(Theme.WindowBg);
            Foreground = Theme.B(Theme.Text);
            FontSize = Theme.Body.Size;
            Resources.MergedDictionaries.Clear();
            Resources.MergedDictionaries.Add(Theme.Styles);

            int step = _sidebar.Step;
            var old = Content as DockPanel;
            if (old != null) old.Children.Clear();
            _stage.Children.Clear();
            _screen = null;
            _sidebar = new StepSidebar();
            _sidebar.SetStep(step);
            PcState last = PcState.Load();
            _sidebar.SetPcName(last != null ? last.PcName : Environment.MachineName);
            var root = new DockPanel();
            DockPanel.SetDock(_sidebar, Dock.Left);
            root.Children.Add(_sidebar);
            root.Children.Add(_stage);
            Content = root;
        }

        /// <summary>Nouvelle apparence ou nouvelle langue : on redessine la même fenêtre, sans rien perdre (analyse, écran affiché).</summary>
        void Redress(Action screen)
        {
            U.Theme.Init(Settings.ForceDark, null, null, Settings.WindowsAccent);
            Init();
            U.Theme.ApplyTitleBar(Handle);
            RedrawKeepingScroll(() =>
            {
                Dress();
                screen();
            });
        }

        bool _shown;

        void OnShown(object sender, EventArgs e)
        {
            if (_shown) return;
            _shown = true;
            if (_installOnShow) StartInstall(null, true);
            else
            {
                if (_autoScan) StartScan();
                CheckForUpdateInBackground();
                U.TrayApp.Sync();
            }
        }

        // ───────────────────────────── Fenêtre : position en pixels ─────────────────────────────

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        IntPtr Handle { get { return new WindowInteropHelper(this).Handle; } }

        /// <summary>Coin haut-gauche de la fenêtre, en pixels de l'écran (pour la relance en administrateur).</summary>
        System.Drawing.Point Location
        {
            get
            {
                RECT r;
                return GetWindowRect(Handle, out r) ? new System.Drawing.Point(r.Left, r.Top) : System.Drawing.Point.Empty;
            }
        }

        void MoveToPixels(System.Drawing.Point p)
        {
            System.Drawing.Rectangle area = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            if (!area.Contains(p)) return;
            WindowStartupLocation = WindowStartupLocation.Manual;
            const uint NoSize = 0x0001, NoZOrder = 0x0004, NoActivate = 0x0010;
            SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, 0, 0, NoSize | NoZOrder | NoActivate);
        }

        // ───────────────────────────── Écrans ─────────────────────────────

        /// <summary>
        /// Affiche un écran. Les morceaux apparaissent l'un après l'autre (0,08 s d'écart), l'ancien écran glisse à gauche en s'effaçant.
        /// </summary>
        void SetScreen(Control[] header, Padding headerPadding, Control[] body, double bodyTop, bool center, Control[] footer)
        {
            _onActivated = null;
            double pad = Theme.Px(32), max = Theme.Px(560);
            var screen = new DockPanel();

            var top = new StackPanel { Margin = headerPadding, MaxWidth = max + headerPadding.Left + headerPadding.Right };
            AddAll(top, header);
            DockPanel.SetDock(top, Dock.Top);
            if (top.Children.Count > 0) screen.Children.Add(top);

            var bottom = new Border { BorderBrush = Theme.B(Theme.Border), BorderThickness = new Thickness(0, 1, 0, 0) };
            bottom.BorderBrush = Brushes.Transparent;
            var bottomStack = new StackPanel { Margin = new Thickness(pad, Theme.Px(14), Theme.Px(28), Theme.Px(18)) };
            AddAll(bottomStack, footer);
            bottom.Child = bottomStack;
            DockPanel.SetDock(bottom, Dock.Bottom);
            if (bottomStack.Children.Count > 0) screen.Children.Add(bottom);

            var content = new StackPanel { Margin = new Thickness(pad, bodyTop, pad, Theme.Px(24)), MaxWidth = max + 2 * pad };
            AddAll(content, body);
            var holder = new Grid();
            holder.Children.Add(content);
            if (center) content.VerticalAlignment = VerticalAlignment.Center;
            var scroll = new ScrollViewer
            {
                Style = Theme.Style("Scroll"),
                Content = holder,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                PanningMode = PanningMode.VerticalOnly,
            };
            scroll.SizeChanged += delegate { holder.MinHeight = scroll.ViewportHeight; };
            // Un trait au-dessus des boutons du bas quand le contenu défile dessous.
            scroll.ScrollChanged += delegate
            {
                bottom.BorderBrush = scroll.ScrollableHeight > 0.5 && scroll.VerticalOffset < scroll.ScrollableHeight - 0.5
                                   ? Theme.B(Theme.Border) : Brushes.Transparent;
            };
            screen.Children.Add(scroll);
            _scroll = scroll;

            UIElement old = _screen;
            _screen = screen;
            _stage.Children.Add(screen);
            if (old != null)
            {
                old.IsHitTestVisible = false;
                if (_instant) _stage.Children.Remove(old);
                else Motion.Leave(old, () => _stage.Children.Remove(old));
            }
            if (!_instant)
            {
                double delay = old != null && Theme.Animations ? 0.1 : 0;
                foreach (UIElement e in top.Children) { Motion.Enter(e, delay); delay += 0.08; }
                foreach (UIElement e in content.Children) { Motion.Enter(e, Math.Min(delay, 0.5)); delay += 0.08; }
                foreach (UIElement e in bottomStack.Children) Motion.Enter(e, Math.Min(delay, 0.5));
            }

            // Au clavier, le focus va sur le bouton principal (Entrée le déclenche).
            // (Même écran redessiné : RedrawKeepingScroll remet le focus où il était.)
            _focusTarget = _instant ? null : FindPrimary(bottomStack) ?? FindPrimary(content) ?? FindPrimary(top);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_focusTarget != null && _focusTarget.IsVisible) _focusTarget.Focus();
            }), DispatcherPriority.Input);
        }

        /// <summary>L'élément qui reçoit le focus en arrivant sur l'écran (null : aucun).</summary>
        Control ActiveControl
        {
            set { if (!_instant) _focusTarget = value; }
        }

        static void AddAll(Panel panel, Control[] items)
        {
            if (items == null) return;
            foreach (Control e in items)
                if (e != null) panel.Children.Add(e);
        }

        static Control FindPrimary(DependencyObject parent)
        {
            var panel = parent as Panel;
            var border = parent as Decorator;
            IEnumerable<object> children = panel != null ? panel.Children.Cast<object>()
                                         : border != null && border.Child != null ? new object[] { border.Child }
                                         : LogicalTreeHelper.GetChildren(parent).Cast<object>();
            foreach (object o in children)
            {
                var b = o as RoundButton;
                if (b != null && b.Style == Theme.Style("Primary")) return b;
                var d = o as DependencyObject;
                if (d != null && !(o is Button))
                {
                    Control found = FindPrimary(d);
                    if (found != null) return found;
                }
            }
            return null;
        }

        /// <summary>Les boutons, liens et cases de l'écran, dans l'ordre.</summary>
        static List<Control> Focusables(DependencyObject parent)
        {
            var list = new List<Control>();
            if (parent == null) return list;
            foreach (object o in LogicalTreeHelper.GetChildren(parent))
            {
                var button = o as System.Windows.Controls.Primitives.ButtonBase;
                if (button != null) list.Add(button);
                else if (o is DependencyObject) list.AddRange(Focusables((DependencyObject)o));
            }
            return list;
        }

        /// <summary>
        /// Écran redessiné : le focus revient sur l'élément de même nom, sinon sur celui à la même place.
        /// Jamais sur le bouton principal s'il n'y était pas : un appui de plus sur Espace lancerait l'installation.
        /// </summary>
        static Control SameFocus(List<Control> before, int index, List<Control> after)
        {
            Func<Control, string> key = c => c.GetType().Name + "|" + System.Windows.Automation.AutomationProperties.GetName(c);
            string wanted = key(before[index]);
            int rank = before.Take(index).Count(c => key(c) == wanted);
            Control same = after.Where(c => key(c) == wanted).Skip(rank).FirstOrDefault();
            if (same != null) return same;
            Control there = index < after.Count ? after[index] : null;
            return there != null && there.GetType() == before[index].GetType() && there.Style == before[index].Style ? there : null;
        }

        /// <summary>Position de défilement du corps de l'écran.</summary>
        double ScrollY
        {
            get { return _scroll != null ? _scroll.VerticalOffset : 0; }
            set
            {
                if (_scroll == null) return;
                ScrollViewer s = _scroll;
                double y = value;
                s.ScrollToVerticalOffset(y);
                // Le nouvel écran n'est pas encore mesuré : on refait une fois qu'il l'est.
                Dispatcher.BeginInvoke(new Action(() => s.ScrollToVerticalOffset(y)), DispatcherPriority.Loaded);
            }
        }

        /// <summary>Fait défiler le corps pour montrer un élément (avec un peu de marge au-dessus).</summary>
        void ScrollTo(Control target, double above)
        {
            if (_scroll == null || target == null) return;
            ScrollViewer s = _scroll;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // Position dans la mise en page (sans le petit glissement d'arrivée en cours).
                double y = 0;
                for (DependencyObject d = target; d != null && d != s.Content; d = VisualTreeHelper.GetParent(d))
                {
                    var v = d as Visual;
                    if (v != null) y += VisualTreeHelper.GetOffset(v).Y;
                }
                s.ScrollToVerticalOffset(Math.Max(0, y - above));
            }), DispatcherPriority.Loaded);
        }

        /// <summary>Exécute du code sur le thread de la fenêtre (depuis un thread d'analyse ou d'installation).</summary>
        void Ui(Action action)
        {
            try { Dispatcher.BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        /// <summary>Sablier pendant une action qui bloque la fenêtre un instant.</summary>
        static void Busy(bool on)
        {
            Mouse.OverrideCursor = on ? Cursors.Wait : null;
        }

        // ───────────────────────────── Outils ─────────────────────────────

        static T Gap<T>(T control, double top) where T : Control
        {
            control.Margin = new Thickness(control.Margin.Left, Theme.Px(top), control.Margin.Right, control.Margin.Bottom);
            return control;
        }

        /// <summary>Trait au-dessus d'une ligne de carte (les cartes le font déjà toutes seules).</summary>
        static T Line<T>(T control) where T : Control
        {
            return control;
        }

        static TextBlock Txt(string text, Font font, Color color, bool center)
        {
            return new TextBlock(text, font, color, center);
        }

        static RoundButton Primary(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.Primary);
            b.Click += delegate { onClick(); };
            return b;
        }

        static RoundButton Wide(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.SecondaryWide);
            b.Click += delegate { onClick(); };
            return b;
        }

        static HBox Links(LinkButton link, bool leftAligned)
        {
            return Links(new[] { link }, leftAligned);
        }

        static HBox Links(LinkButton[] links, bool leftAligned)
        {
            var row = new HBox(Theme.Px(32));
            row.LeftAligned = leftAligned;
            foreach (LinkButton l in links) row.Add(l);
            return row;
        }

        /// <summary>Pied de l'écran : liens puis bouton principal, alignés à droite.</summary>
        static Control[] Bar(RoundButton primary, params LinkButton[] links)
        {
            var row = new HBox(Theme.Px(24));
            row.RightAligned = true;
            foreach (LinkButton l in links)
                if (l != null) row.Add(l);
            if (primary != null) row.Add(primary);
            return new Control[] { row };
        }

        /// <summary>Barre de gauche : étape en cours (-1 = aucune) et liens en bas.</summary>
        void Nav(int step, params Control[] links)
        {
            _sidebar.SetStep(step);
            _sidebar.SetLinks(links);
        }

        // ───────────────────────────── Fermeture ─────────────────────────────

        /// <summary>Windows s'éteint ou redémarre (installateur…) pendant l'installation : on refuse.</summary>
        internal void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            if (!_installing) return;
            e.Cancel = true;
            _restartBlocked = true;
            Log.Write("Redémarrage de Windows refusé : installation en cours");
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // En pause, rien ne s'installe : on peut fermer sans risque.
            if (_installing && _pause != null && _pause.IsWaiting)
                Log.Write("Fenêtre fermée pendant une pause de l’installation");
            else if (_installing)
            {
                Answer answer = MessageBox.Show(this,
                    L.T("Une installation est en cours. Si vous fermez maintenant, la mise à jour en cours risque d’être interrompue.\n\nFermer quand même ?"),
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != Answer.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                Log.Write("Fenêtre fermée pendant une installation");
            }
            StopPowerOff();
            base.OnClosing(e);
        }

        // ───────────────────────────── Lancement ─────────────────────────────

        /// <summary>Lance la fenêtre WPF .</summary>
        public static int Run(MainWindow window)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Error("erreur dans la fenêtre", e.Exception);
                MessageBox.Show(window, L.T("Une erreur inattendue s’est produite. Elle a été notée dans le journal.") + "\n\n" + e.Exception.Message,
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                e.Handled = true;
            };
            app.SessionEnding += (s, e) => window.OnSessionEnding(e);
            return app.Run(window);
        }

        /// <summary>Prépare la fiche de style WPF (après ScanPilotes.Ui.Theme.Init).</summary>
        public static void Init()
        {
            Theme.Init();
            Theme.ResetStyles();
        }
    }
}
