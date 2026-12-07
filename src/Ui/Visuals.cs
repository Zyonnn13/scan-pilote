using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    // ───────────────────────────── Note de santé ─────────────────────────────

    /// <summary>Anneau de couleur avec la note de santé du PC au milieu (qui se remplit à l'ouverture).</summary>
    class ScoreRing : Part, IFixedWidth
    {
        const int Delay = 180, Duration = 800;
        readonly int _score, _size;
        readonly string _caption, _verdict;   // traduits une fois (pas à chaque image de l'animation)
        readonly Timer _timer;
        DateTime _start;
        float _shown;
        /// <summary>Texte « Santé du PC / Très bonne » à droite de l'anneau.</summary>
        public bool ShowLabel;

        public static string Verdict(int score)
        {
            int level = PcState.Level(score);
            return L.T(level == 0 ? "Très bonne" : level == 1 ? "Moyenne" : "Faible");
        }

        public ScoreRing(int score, int size, bool animate)
        {
            _score = Math.Max(0, Math.Min(100, score));
            _size = Px(size);
            _caption = L.T("Santé du PC");
            _verdict = Verdict(_score);
            Height = _size;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = L.F("Santé du PC : {0} sur 100, {1}", _score, _verdict.ToLowerInvariant());
            if (animate && Theme.Animations)
            {
                _timer = new Timer();
                _timer.Interval = 15;
                _timer.Tick += delegate
                {
                    double t = ((DateTime.UtcNow - _start).TotalMilliseconds - Delay) / Duration;
                    if (t >= 1)
                    {
                        _shown = _score;
                        _timer.Stop();
                    }
                    else if (t > 0)
                    {
                        _shown = (float)(_score * (1 - Math.Pow(1 - t, 3)));   // ralentit à la fin
                    }
                    Invalidate();
                };
            }
            else
            {
                _shown = _score;
            }
        }

        public int PreferredWidth(int available)
        {
            if (!ShowLabel) return _size;
            int text = Math.Max(Measure(_caption, Theme.Caption).Width, Measure(_verdict, Theme.Section).Width);
            return Math.Min(available, _size + Px(14) + text + Px(4));
        }

        public bool AlignLeft { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_timer != null && !_timer.Enabled && _shown < _score)
            {
                _start = DateTime.UtcNow;
                _timer.Start();
            }
        }

        public static Color ColorFor(int score)
        {
            int level = PcState.Level(score);
            return level == 0 ? Theme.Green : level == 1 ? Theme.Orange : Theme.Red;
        }

        public static Color TextColorFor(int score)
        {
            int level = PcState.Level(score);
            return level == 0 ? Theme.GreenText : level == 1 ? Theme.OrangeText : Theme.RedText;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Draw(g, new RectangleF(0, 0, _size, _size), _score, _shown);
            if (!ShowLabel) return;
            int x = _size + Px(14), w = Width - x;
            int h = Theme.Caption.Height + Px(2) + Theme.Section.Height;
            int y = (Height - h) / 2;
            DrawText(g, _caption, Theme.Caption, new Rectangle(x, y, w, Theme.Caption.Height), Theme.TextSecondary, OneLine);
            y += Theme.Caption.Height + Px(2);
            DrawText(g, _verdict, Theme.Section, new Rectangle(x, y, w, Theme.Section.Height), TextColorFor(_score), OneLine);
        }

        public static void Draw(Graphics g, RectangleF box, int score, float shown)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float stroke = Math.Max(3f, box.Width * 0.09f);
            RectangleF r = RectangleF.Inflate(box, -stroke / 2 - 1, -stroke / 2 - 1);
            using (var track = new Pen(Theme.Track, stroke)) g.DrawEllipse(track, r);
            if (shown > 0.5f)
                using (var arc = new Pen(ColorFor(score), stroke))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    g.DrawArc(arc, r, -90, Math.Min(359.9f, 360 * shown / 100f));
                }

            string number = ((int)Math.Round(shown)).ToString();
            bool showMax = box.Width >= Px(60);
            using (var big = new Font("Segoe UI Semibold", box.Width * (showMax ? 0.27f : 0.3f), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", Math.Max(9f, box.Width * 0.12f), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                Size bigSize = TextRenderer.MeasureText(g, number, big, Size.Empty, flags);
                Size smallSize = showMax ? TextRenderer.MeasureText(g, "/100", small, Size.Empty, flags) : Size.Empty;
                float total = bigSize.Height + (showMax ? smallSize.Height - Px(3) : 0);
                float y = box.Y + (box.Height - total) / 2f;
                TextRenderer.DrawText(g, number, big, new Point((int)(box.X + (box.Width - bigSize.Width) / 2f), (int)y), Theme.Text, flags);
                if (showMax)
                    TextRenderer.DrawText(g, "/100", small,
                        new Point((int)(box.X + (box.Width - smallSize.Width) / 2f), (int)(y + bigSize.Height - Px(3))), Theme.TextSecondary, flags);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Grande coche verte de l'écran de fin : le rond apparaît, puis la coche se dessine.</summary>
    class CheckAnimation : Part, IFixedWidth
    {
        const int Delay = 150, Duration = 650;
        readonly int _size;
        readonly Timer _timer;
        DateTime _start;
        float _t;

        public CheckAnimation(int size, bool animate)
        {
            _size = Px(size);
            Height = _size;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = L.T("Terminé");
            if (animate && Theme.Animations)
            {
                _timer = new Timer();
                _timer.Interval = 15;
                _timer.Tick += delegate
                {
                    _t = (float)Math.Max(0, Math.Min(1, ((DateTime.UtcNow - _start).TotalMilliseconds - Delay) / Duration));
                    if (_t >= 1) _timer.Stop();
                    Invalidate();
                };
            }
            else
            {
                _t = 1;
            }
        }

        public int PreferredWidth(int available) { return _size; }
        public bool AlignLeft { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_timer != null && !_timer.Enabled && _t < 1)
            {
                _start = DateTime.UtcNow;
                _timer.Start();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Le rond grossit (avec un léger rebond) pendant les 45 premiers %, puis la coche se dessine.
            float grow = Math.Min(1, _t / 0.45f);
            float scale = grow >= 1 ? 1 : (float)(1 + 1.7 * Math.Pow(grow - 1, 3) + 0.7 * Math.Pow(grow - 1, 2));
            float d = _size * Math.Max(0, scale);
            if (d > 1)
                using (var b = new SolidBrush(Theme.Green))
                    g.FillEllipse(b, (_size - d) / 2f, (_size - d) / 2f, d, d);

            float draw = Math.Max(0, Math.Min(1, (_t - 0.4f) / 0.6f));
            if (draw <= 0) return;
            float k = _size / 24f;
            var pts = new[] { new PointF(7.2f * k, 12.4f * k), new PointF(10.6f * k, 15.8f * k), new PointF(17 * k, 9 * k) };
            float l1 = Distance(pts[0], pts[1]), l2 = Distance(pts[1], pts[2]);
            float len = (l1 + l2) * draw;
            using (var pen = new Pen(Theme.OnBadge, 2.3f * k))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (len <= l1)
                {
                    g.DrawLine(pen, pts[0], Lerp(pts[0], pts[1], len / l1));
                }
                else
                {
                    g.DrawLines(pen, new[] { pts[0], pts[1], Lerp(pts[1], pts[2], (len - l1) / l2) });
                }
            }
        }

        static float Distance(PointF a, PointF b)
        {
            return (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        }

        static PointF Lerp(PointF a, PointF b, float t)
        {
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    // ───────────────────────────── Accueil ─────────────────────────────

    /// <summary>Carte « État de ton PC » de l'accueil : note, nom du PC, dernière vérification, ce qu'il reste à faire.</summary>
    class PcStateCard : Part, IMeasurable
    {
        readonly PcState _state;
        readonly ScoreRing _ring;
        readonly string _when, _status;
        readonly Color _whenColor, _statusColor;

        public PcStateCard(PcState state)
        {
            _state = state;
            _ring = new ScoreRing(state.Score, 64, true);
            _ring.Fill = Theme.Surface;
            Controls.Add(_ring);

            DateTime now = DateTime.Now;
            bool old = state.IsOld(now);
            _when = L.F(old ? "Dernière vérification : {0}, relancez une analyse" : "Dernière vérification : {0}", PcState.Ago(state.Date, now));
            _whenColor = old ? Theme.OrangeText : Theme.TextSecondary;
            if (state.Security > 0)
            {
                _status = L.Plural(state.Security, "problème de sécurité", "problèmes de sécurité");
                _statusColor = Theme.RedText;
            }
            else if (state.Updates > 0)
            {
                _status = L.Plural(state.Updates, "mise à jour à faire", "mises à jour à faire");
                _statusColor = Theme.OrangeText;
            }
            else if (state.Todos > 0)
            {
                _status = L.Plural(state.Todos, "chose à faire vous-même", "choses à faire vous-même");
                _statusColor = Theme.OrangeText;
            }
            else
            {
                _status = L.T("Tout est à jour");
                _statusColor = Theme.GreenText;
            }
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = L.F("État de votre PC, {0}. Santé : {1} sur 100. {2}. {3}.", state.PcName, state.Score, _when, _status);
        }

        int Pad { get { return Px(16); } }
        int TextX { get { return Pad + Px(64) + Px(16); } }

        int TextHeight
        {
            get { return Theme.ItemTitle.Height + Px(4) + Theme.Caption.Height + Px(6) + Theme.Body.Height; }
        }

        public int MeasureHeight(int width)
        {
            return 2 * Pad + Math.Max(Px(64), TextHeight);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            _ring.SetBounds(Pad, (Height - Px(64)) / 2, Px(64), Px(64));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Px(8)))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int x = TextX, w = Width - x - Pad;
            int y = (Height - TextHeight) / 2;
            // « Nom du PC · santé moyenne »
            string health = L.F("santé {0}", ScoreRing.Verdict(_state.Score).ToLowerInvariant());
            int healthW = Measure(health, Theme.Body).Width + Px(4);
            int sep = Measure(" · ", Theme.Body).Width;
            int nameW = Math.Min(Measure(_state.PcName, Theme.ItemTitle).Width + Px(2), Math.Max(Px(40), w - healthW - sep));
            DrawText(g, _state.PcName, Theme.ItemTitle, new Rectangle(x, y, nameW, Theme.ItemTitle.Height), Theme.Text, OneLine);
            DrawText(g, " · ", Theme.Body, new Rectangle(x + nameW, y, sep, Theme.ItemTitle.Height), Theme.TextSecondary, OneLine);
            DrawText(g, health, Theme.Body, new Rectangle(x + nameW + sep, y, Math.Max(0, w - nameW - sep), Theme.ItemTitle.Height),
                     ScoreRing.TextColorFor(_state.Score), OneLine);
            y += Theme.ItemTitle.Height + Px(4);
            DrawText(g, _when, Theme.Caption, new Rectangle(x, y, w, Theme.Caption.Height), _whenColor, OneLine);
            y += Theme.Caption.Height + Px(6);
            float s = Px(16);
            StatusIcon icon = _statusColor == Theme.GreenText ? StatusIcon.Done : _statusColor == Theme.RedText ? StatusIcon.Failed : StatusIcon.Todo;
            Icons.Status(g, new RectangleF(x, y + (Theme.Body.Height - s) / 2f, s, s), icon, 0, true);
            DrawText(g, _status, Theme.ButtonFont, new Rectangle(x + (int)s + Px(6), y, w - (int)s - Px(6), Theme.Body.Height + Px(2)), _statusColor, OneLine);
        }
    }

    /// <summary>« Quoi de neuf » : ce qui a changé depuis la dernière ouverture, avec « Compris » pour le masquer.</summary>
    class WhatsNewCard : Part, IMeasurable
    {
        readonly string _title;
        readonly string[] _lines;
        readonly Action _close;
        static string LinkText { get { return L.T("Compris"); } }
        Rectangle _linkRect;
        bool _hover;

        public WhatsNewCard(string title, string[] lines, Action close)
        {
            _title = title;
            _lines = lines;
            _close = close;
            MakeFocusable();
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = L.F("{0} : {1}. Appuyez sur Entrée pour masquer.", title, string.Join(" ; ", lines));
        }

        int Pad { get { return Px(16); } }
        int TextX { get { return Pad + Px(20) + Px(12); } }
        int TextWidth(int width) { return width - TextX - Pad; }

        int LineHeight(string line, int width)
        {
            return MeasureWrapped(line, Theme.Body, TextWidth(width) - Px(14));
        }

        public int MeasureHeight(int width)
        {
            int h = Pad + Theme.ItemTitle.Height + Px(8);
            foreach (string line in _lines) h += LineHeight(line, width) + Px(4);
            return h + Pad - Px(4);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                _close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && _linkRect.Contains(e.Location)) _close();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = _linkRect.Contains(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Cursor = h ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width, Height), Px(8)))
            using (var b = new SolidBrush(Theme.AccentLight))
                g.FillPath(b, path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(20);
            Icons.Outline(g, new RectangleF(Pad, Pad - Px(1), s, s), OutlineIcon.Sparkle, Theme.Accent, 1.6f);
            Size link = Measure(LinkText, Theme.Body);
            _linkRect = new Rectangle(Width - Pad - link.Width, Pad, link.Width, Theme.ItemTitle.Height);
            Color linkColor = _hover ? Theme.LinkHover : Theme.Link;
            DrawText(g, LinkText, Theme.Body, _linkRect, linkColor, OneLine);
            if (_hover)
                using (var pen = new Pen(linkColor))
                    g.DrawLine(pen, _linkRect.X, _linkRect.Bottom - Px(2), _linkRect.Right, _linkRect.Bottom - Px(2));

            int x = TextX, y = Pad;
            DrawText(g, _title, Theme.ItemTitle, new Rectangle(x, y, _linkRect.X - x - Px(8), Theme.ItemTitle.Height), Theme.Text, OneLine);
            y += Theme.ItemTitle.Height + Px(8);
            foreach (string line in _lines)
            {
                int h = LineHeight(line, Width);
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, x + Px(1), y + Theme.Body.Height / 2f - Px(2.5f), Px(5), Px(5));
                DrawText(g, line, Theme.Body, new Rectangle(x + Px(14), y, TextWidth(Width) - Px(14), h), Theme.Text, Wrapped);
                y += h + Px(4);
            }
            DrawFocus(g, new RectangleF(1, 1, Width - 2, Height - 2), Px(8));
        }
    }

    // ───────────────────────────── Barre de gauche : nom du PC ─────────────────────────────

    /// <summary>Petit écran et nom du PC, tout en bas de la barre de gauche.</summary>
    class PcLabel : Part
    {
        public PcLabel(string name)
        {
            Text = name;
            Font = Theme.Caption;
            Height = Math.Max(Px(20), Theme.Caption.Height + Px(4));
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = "Ce PC : " + name;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float s = Px(16);
            Icons.Outline(e.Graphics, new RectangleF(Px(4), (Height - s) / 2f, s, s), OutlineIcon.Monitor, Theme.TextSecondary, 1.9f);
            int x = Px(4) + (int)s + Px(8);
            DrawText(e.Graphics, Text, Font, new Rectangle(x, 0, Width - x, Height), Theme.TextSecondary, OneLine);
        }
    }

    // ───────────────────────────── Icônes des applis ─────────────────────────────

    /// <summary>
    /// Les vraies icônes des applis, lues dans les programmes installés (Paramètres → Applications),
    /// sans Internet. Sinon, une icône dessinée selon le type (Windows, pilote, appli).
    /// </summary>
    static class AppIcons
    {
        static readonly object Lock = new object();
        static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static List<KeyValuePair<string, string>> _index;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);

        static readonly string[] UninstallKeys =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        };

        /// <summary>À appeler hors du thread de la fenêtre (fin de l'analyse) : les icônes seront prêtes.</summary>
        public static void Preload(IEnumerable<UpdateItem> items)
        {
            foreach (UpdateItem item in items)
                try { For(item); }
                catch { }
        }

        public static Bitmap For(UpdateItem item)
        {
            if (item == null || item.Category != Category.App || string.IsNullOrWhiteSpace(item.Title)) return null;
            lock (Lock)
            {
                Bitmap bmp;
                if (Cache.TryGetValue(item.Title, out bmp)) return bmp;
                bmp = null;
                try
                {
                    if (_index == null) _index = BuildIndex();
                    foreach (KeyValuePair<string, string> app in _index)
                        if (RunningApps.NameMatches(app.Key, item.Title))
                        {
                            bmp = Extract(app.Value);
                            if (bmp != null) break;
                        }
                }
                catch { }
                Cache[item.Title] = bmp;
                return bmp;
            }
        }

        static List<KeyValuePair<string, string>> BuildIndex()
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (string keyPath in UninstallKeys)
                {
                    try
                    {
                        using (RegistryKey key = root.OpenSubKey(keyPath))
                        {
                            if (key == null) continue;
                            foreach (string name in key.GetSubKeyNames())
                                using (RegistryKey app = key.OpenSubKey(name))
                                {
                                    if (app == null) continue;
                                    string display = app.GetValue("DisplayName") as string;
                                    string icon = app.GetValue("DisplayIcon") as string;
                                    if (!string.IsNullOrWhiteSpace(display) && !string.IsNullOrWhiteSpace(icon))
                                        list.Add(new KeyValuePair<string, string>(display, icon));
                                }
                        }
                    }
                    catch { }
                }
            return list;
        }

        /// <summary>« "C:\…\app.exe",0 » → chemin et numéro de l'icône.</summary>
        internal static bool ParseIconPath(string value, out string path, out int index)
        {
            path = null;
            index = 0;
            if (string.IsNullOrWhiteSpace(value)) return false;
            string s = value.Trim();
            string rest = "";
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end < 0) return false;
                path = s.Substring(1, end - 1);
                rest = s.Substring(end + 1).Trim();
            }
            else
            {
                int comma = s.LastIndexOf(',');
                int n;
                if (comma > 0 && int.TryParse(s.Substring(comma + 1).Trim(), out n))
                {
                    path = s.Substring(0, comma).Trim();
                    rest = "," + n;
                }
                else path = s;
            }
            if (rest.StartsWith(",")) int.TryParse(rest.Substring(1).Trim(), out index);
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            return path.Length > 0;
        }

        static Bitmap Extract(string displayIcon)
        {
            string path;
            int index;
            if (!ParseIconPath(displayIcon, out path, out index) || !File.Exists(path)) return null;
            int size = Theme.Scale > 1.5f ? 48 : 32;
            if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                using (var icon = new Icon(path, size, size))
                    return icon.ToBitmap();
            var handles = new IntPtr[1];
            var ids = new int[1];
            uint n = PrivateExtractIcons(path, index, size, size, handles, ids, 1, 0);
            if (n == 0 || n == uint.MaxValue || handles[0] == IntPtr.Zero) return null;
            try
            {
                using (Icon icon = Icon.FromHandle(handles[0]))
                    return icon.ToBitmap();
            }
            finally
            {
                DestroyIcon(handles[0]);
            }
        }

        /// <summary>Dessine l'icône de l'élément : celle de l'appli si on la trouve, sinon une icône selon le type.</summary>
        public static void Draw(Graphics g, RectangleF box, UpdateItem item)
        {
            Bitmap bmp = For(item);
            if (bmp != null)
            {
                InterpolationMode old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(bmp, box);
                g.InterpolationMode = old;
                return;
            }
            OutlineIcon icon = item == null ? OutlineIcon.Apps
                             : item.Category == Category.Windows ? OutlineIcon.Windows
                             : item.Category == Category.Driver ? OutlineIcon.Chip
                             : item.Category == Category.Info ? OutlineIcon.Shield : OutlineIcon.Apps;
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(box, box.Width * 0.22f))
            using (var b = new SolidBrush(Theme.AccentLight))
                g.FillPath(b, path);
            g.SmoothingMode = mode;
            float inset = box.Width * 0.16f;
            Icons.Outline(g, RectangleF.Inflate(box, -inset, -inset), icon, Theme.Accent, 2f);
        }
    }

    // ───────────────────────────── Fondu entre deux écrans ─────────────────────────────

    /// <summary>
    /// Posé un instant par-dessus la zone de droite : l'image de l'ancien écran s'efface sur celle du nouveau.
    /// </summary>
    class FadeOverlay : Control
    {
        const int Duration = 170;
        readonly Bitmap _old, _new;
        readonly Timer _timer;
        DateTime _start;
        float _t;

        public FadeOverlay(Bitmap oldScreen, Bitmap newScreen)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _old = oldScreen;
            _new = newScreen;
            AccessibleRole = AccessibleRole.None;
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += delegate
            {
                _t = (float)Math.Min(1, (DateTime.UtcNow - _start).TotalMilliseconds / Duration);
                if (_t >= 1) Finish();
                else Invalidate();
            };
        }

        public void Start()
        {
            _start = DateTime.UtcNow;
            _timer.Start();
        }

        public void Finish()
        {
            _timer.Stop();
            if (Parent != null) Parent.Controls.Remove(this);
            Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(_new, 0, 0);
            float alpha = 1 - _t;
            if (alpha <= 0) return;
            var matrix = new ColorMatrix();
            matrix.Matrix33 = alpha;
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(matrix);
                g.DrawImage(_old, new Rectangle(0, 0, _old.Width, _old.Height), 0, 0, _old.Width, _old.Height, GraphicsUnit.Pixel, attributes);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _old.Dispose();
                _new.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
