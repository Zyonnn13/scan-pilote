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
    /// <summary>
    /// La fenêtre. Chaque écran est fait de trois zones :
    /// un en-tête fixe (installation, détail), un corps qui défile, et un pied fixe avec le bouton principal.
    /// Parcours : accueil → analyse → résultat → installation → terminé, plus l'écran « détail ».
    /// Ce fichier contient la fenêtre elle-même ; chaque écran est dans son fichier MainForm.*.cs.
    /// </summary>
    public partial class MainForm : Form, IMessageFilter
    {
        const string AppTitle = "Scan Pilotes";
        const char Nbsp = ' ';
        const string ReminderText = "Me prévenir chaque semaine s’il y a des mises à jour";

        readonly VBox _header, _body, _footer;
        readonly Panel _bodyHost, _main;
        readonly StepSidebar _sidebar;
        readonly ThinScrollBar _scrollBar;
        readonly bool _autoScan;
        bool _installOnShow;
        ScanResult _scan;
        InstallSummary _install;
        bool _installing;
        InstallPause _pause;
        int _scanToken;
        AppUpdateInfo _update;
        bool? _reminderOn;
        bool _choosing;
        /// <summary>Un redémarrage a été refusé ou annulé pendant l'installation (on le dit sur l'écran de fin).</summary>
        bool _restartBlocked;

        /// <summary>Redessine l'écran affiché (après un changement d'agrandissement). Null pendant l'analyse et l'installation.</summary>
        Action _redraw;
        /// <summary>Note de santé juste après l'analyse (-1 : inconnue), pour montrer ce qu'elle a gagné à la fin.</summary>
        int _scoreAtScan = -1;
        /// <summary>Le prochain écran remplace le même écran (case cochée…) : pas de fondu.</summary>
        bool _instant;
        FadeOverlay _fade;

        /// <summary>App relancée en administrateur : reprend l'analyse faite sans droits et installe tout de suite.</summary>
        public MainForm(ScanResult scan, Point location) : this(false)
        {
            _scan = scan;
            _scoreAtScan = PcState.From(scan).Score;
            _installOnShow = true;
            Rectangle area = Screen.FromPoint(location).WorkingArea;
            if (area.Contains(location))
            {
                StartPosition = FormStartPosition.Manual;
                Location = location;
            }
        }

        public MainForm(bool autoScan)
        {
            _autoScan = autoScan;
            Text = AppTitle;
            AccessibleName = AppTitle;
            BackColor = Theme.WindowBg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            StartPosition = FormStartPosition.CenterScreen;
            ApplySizes();
            LoadIcon();

            _bodyHost = new Panel();
            _bodyHost.Dock = DockStyle.Fill;
            _bodyHost.BackColor = Theme.WindowBg;

            _body = new VBox();
            _body.Dock = DockStyle.Fill;
            _body.Scrollable = true;
            _body.BackColor = Theme.WindowBg;

            _scrollBar = new ThinScrollBar(_body);
            _bodyHost.Controls.Add(_body);
            _bodyHost.Controls.Add(_scrollBar);
            _scrollBar.BringToFront();
            _bodyHost.Resize += delegate { PlaceScrollBar(); };

            _header = new VBox();
            _header.Dock = DockStyle.Top;
            _header.BackColor = Theme.WindowBg;

            _footer = new VBox();
            _footer.Dock = DockStyle.Bottom;
            _footer.BackColor = Theme.WindowBg;

            // À droite, la zone de l'écran affiché. Ordre d'ajout : le corps (Fill) d'abord,
            // pour qu'il prenne la place laissée par l'en-tête et le pied.
            _main = new Panel();
            _main.Dock = DockStyle.Fill;
            _main.BackColor = Theme.WindowBg;
            _main.Controls.Add(_bodyHost);
            _main.Controls.Add(_header);
            _main.Controls.Add(_footer);

            // À gauche, la barre des étapes.
            _sidebar = new StepSidebar();
            _sidebar.Dock = DockStyle.Left;

            Controls.Add(_main);
            Controls.Add(_sidebar);
            ApplyContentWidths();

            _body.ScrollChanged += delegate
            {
                _scrollBar.UpdateBar();
                bool line = _body.MaxScroll > 0;
                if (_footer.FooterLine != line)
                {
                    _footer.FooterLine = line;
                    _footer.Invalidate();
                }
            };

            Application.AddMessageFilter(this);
            PcState last = PcState.Load();
            _sidebar.SetPcName(last != null ? last.PcName : Environment.MachineName);
            ShowHome();
        }

        void ApplySizes()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int height = Math.Min(Theme.Px(540), area.Height - Theme.Px(60));
            MinimumSize = Size.Empty;
            ClientSize = new Size(Math.Min(Theme.Px(800), area.Width - 40), height);
            ApplyMinimumSize();
        }

        /// <summary>Taille minimale, sans dépasser l'écran (texte de Windows agrandi à 200 % sur un petit écran…).</summary>
        void ApplyMinimumSize()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(Theme.Px(640), area.Width - 40), Math.Min(Theme.Px(460), area.Height - 40));
        }

        void ApplyContentWidths()
        {
            if (_sidebar != null) _sidebar.Width = Theme.Px(200);
            _body.MaxContentWidth = Theme.Px(560);
            _header.MaxContentWidth = Theme.Px(560);
            _footer.MaxContentWidth = 0;
            _footer.Padding = new Padding(Theme.Px(32), Theme.Px(14), Theme.Px(28), Theme.Px(18));
        }

        void LoadIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanPilotes.app.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Windows a centré la fenêtre avant qu'elle ait sa vraie taille : on la recentre,
            // et on la garde entière au-dessus de la barre des tâches.
            if (StartPosition == FormStartPosition.CenterScreen) CenterToScreen();
            KeepOnScreen();
        }

        void KeepOnScreen()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int w = Math.Min(Width, area.Width), h = Math.Min(Height, area.Height);
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - w));
            int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - h));
            Bounds = new Rectangle(x, y, w, h);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_installOnShow) StartInstall(null, true);
            else
            {
                if (_autoScan) StartScan();
                CheckForUpdateInBackground();
                TrayApp.Sync();
            }
        }

        // ───────────────────────────── Fenêtre : barre de titre, écrans, molette ─────────────────────────────

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Windows 11 : barre de titre de la même couleur que la fenêtre, claire ou sombre.
            // En contraste élevé, Windows garde ses propres couleurs de barre de titre.
            if (!Theme.HighContrast) try
            {
                int dark = Theme.Dark ? 1 : 0;
                // Windows 10 avant la version 2004 : l'attribut s'appelait 19.
                if (DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref dark, 4);
                int caption = ColorTranslator.ToWin32(Theme.WindowBg);
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Theme.Text);
                DwmSetWindowAttribute(Handle, 36, ref text, 4);
            }
            catch { }

            // La fenêtre s'ouvre peut-être sur un écran plus (ou moins) agrandi que l'écran principal.
            try
            {
                float scale = GetDpiForWindow(Handle) / 96f;
                if (scale > 0 && Math.Abs(scale - Theme.DpiScale) > 0.01f) Rescale(scale, null);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED)
            {
                int dpi = m.WParam.ToInt32() & 0xFFFF;
                var r = (Rect)Marshal.PtrToStructure(m.LParam, typeof(Rect));
                Rescale(dpi / 96f, new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Fenêtre passée sur un écran d'agrandissement différent : on redessine tout à la bonne taille.</summary>
        void Rescale(float scale, Rectangle? suggested)
        {
            Log.Write("Agrandissement de l'écran : " + Math.Round(scale * 100) + " %"
                      + (Theme.TextScale != 1f ? ", taille du texte : " + Math.Round(Theme.TextScale * 100) + " %" : ""));
            Theme.SetScale(scale);
            Font = Theme.Body;
            if (suggested.HasValue)
            {
                MinimumSize = Size.Empty;
                Bounds = suggested.Value;
                ApplyMinimumSize();
            }
            else
            {
                ApplySizes();
            }
            ApplyContentWidths();
            if (_redraw != null)   // pendant l'analyse ou l'installation, l'écran suivant sera à la bonne taille
            {
                _instant = true;
                try { _redraw(); }
                finally { _instant = false; }
            }
            else FitBars();
        }

        /// <summary>Molette de la souris : fait défiler le corps de l'écran, où que soit le focus.</summary>
        public bool PreFilterMessage(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !_body.IsHandleCreated) return false;
            Point p = _body.PointToClient(Cursor.Position);
            if (!_body.ClientRectangle.Contains(p) || _body.MaxScroll == 0) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
            _body.ScrollY -= delta * lines * Theme.Px(16) / 120;
            return true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_header != null) FitBars();
        }

        void FitBars()
        {
            // (Visible se relit à false tant que la fenêtre n'est pas affichée : on garde donc l'état dans des variables.)
            int w = _main.ClientSize.Width;
            bool hasHeader = _header.Controls.Count > 0;
            bool hasFooter = _footer.Controls.Count > 0;
            _header.Visible = hasHeader;
            _header.Height = hasHeader ? _header.MeasureHeight(w) : 0;
            _footer.Visible = hasFooter;
            _footer.Height = hasFooter ? _footer.MeasureHeight(w) : 0;
        }

        void PlaceScrollBar()
        {
            int w = Theme.Px(12);
            _scrollBar.SetBounds(_bodyHost.ClientSize.Width - w, 0, w, _bodyHost.ClientSize.Height);
        }

        // ───────────────────────────── Outils ─────────────────────────────

        void SetScreen(Control[] header, Padding headerPadding, Control[] body, int bodyTop, bool center, Control[] footer)
        {
            // Fondu : on garde l'image de l'écran affiché, pour l'effacer doucement sur le nouveau.
            if (_fade != null) _fade.Finish();
            Bitmap before = _instant ? null : CaptureMain();
            SuspendLayout();
            Fill(_header, header);
            _header.Padding = headerPadding;
            Fill(_body, body);
            _body.Padding = new Padding(Theme.Px(32), bodyTop, Theme.Px(32), Theme.Px(24));
            _body.CenterVertically = center;
            _body.ResetScroll();
            Fill(_footer, footer);
            _footer.FooterLine = false;
            FitBars();
            ResumeLayout(true);
            _header.PerformLayout();
            _footer.PerformLayout();
            _body.PerformLayout();
            PlaceScrollBar();
            Invalidate(true);
            if (before != null) StartFade(before);

            // Au clavier, le premier Tab arrive sur le bouton principal (dans la barre du bas).
            foreach (Control row in _footer.Controls)
                foreach (Control c in row.Controls)
                    if (c is RoundButton) ActiveControl = c;
        }

        Bitmap CaptureMain()
        {
            if (!Theme.Animations || !Visible || !_main.IsHandleCreated || WindowState == FormWindowState.Minimized
                || _main.Width <= 0 || _main.Height <= 0)
                return null;
            try
            {
                var bmp = new Bitmap(_main.Width, _main.Height);
                _main.DrawToBitmap(bmp, new Rectangle(Point.Empty, _main.Size));
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        void StartFade(Bitmap before)
        {
            Bitmap after = CaptureMain();
            if (after == null || after.Size != before.Size)
            {
                before.Dispose();
                if (after != null) after.Dispose();
                return;
            }
            _fade = new FadeOverlay(before, after);
            _fade.Bounds = new Rectangle(Point.Empty, _main.ClientSize);
            _fade.Disposed += (s, e) => { if (_fade == s) _fade = null; };
            _main.Controls.Add(_fade);
            _fade.BringToFront();
            _fade.Start();
        }

        static void Fill(VBox box, Control[] controls)
        {
            box.SuspendLayout();
            List<Control> old = box.Controls.Cast<Control>().ToList();
            box.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            if (controls != null)
                foreach (Control c in controls)
                    if (c != null) box.Controls.Add(c);
            box.ResumeLayout(false);
        }

        /// <summary>Exécute du code sur le thread de la fenêtre (depuis un thread d'analyse ou d'installation).</summary>
        void Ui(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        static T Gap<T>(T control, int top) where T : Control
        {
            control.Margin = new Padding(0, Theme.Px(top), 0, 0);
            return control;
        }

        static T Line<T>(T control) where T : Control
        {
            var part = control as Part;
            if (part != null) part.TopLine = true;
            return control;
        }

        static TextBlock Txt(string text, Font font, Color color, bool center)
        {
            var t = new TextBlock(text, font, color, center);
            t.Margin = Padding.Empty;
            return t;
        }

        static RoundButton Primary(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.Primary);
            b.Margin = Padding.Empty;
            b.Click += delegate { onClick(); };
            return b;
        }

        static RoundButton Wide(string text, Action onClick)
        {
            var b = new RoundButton(text, ButtonKind.SecondaryWide);
            b.Margin = Padding.Empty;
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
            row.Height = Theme.Px(32);
            foreach (LinkButton l in links) row.Controls.Add(l);
            return row;
        }

        static string Plural(int n, string singular, string plural)
        {
            return n + " " + (n > 1 ? plural : singular);
        }
    }
}
