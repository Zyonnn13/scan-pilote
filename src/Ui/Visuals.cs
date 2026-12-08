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
        readonly Timer _timer;
        DateTime _start;
        float _shown;
        /// <summary>Couleur du fond de l'anneau (vide : la couleur habituelle ; blanc dans les bandeaux).</summary>
        public Color TrackColor = Color.Empty;

        public static string Verdict(int score)
        {
            int level = PcState.Level(score);
            return L.T(level == 0 ? "Très bonne" : level == 1 ? "Moyenne" : "Faible");
        }

        public ScoreRing(int score, int size, bool animate)
        {
            _score = Math.Max(0, Math.Min(100, score));
            _size = Px(size);
            Height = _size;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = L.F("Santé du PC : {0} sur 100, {1}", _score, Verdict(_score).ToLowerInvariant());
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
            return _size;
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
            Draw(e.Graphics, new RectangleF(0, 0, _size, _size), _score, _shown, TrackColor);
        }

        public static void Draw(Graphics g, RectangleF box, int score, float shown, Color trackColor = default(Color))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float stroke = Math.Max(3f, box.Width * 0.09f);
            RectangleF r = RectangleF.Inflate(box, -stroke / 2 - 1, -stroke / 2 - 1);
            using (var track = new Pen(trackColor.IsEmpty ? Theme.Track : trackColor, stroke)) g.DrawEllipse(track, r);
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
        /// <summary>Petits confettis autour de la coche (bandeau de l'écran de fin) : la coche est alors plus petite.</summary>
        public bool Confetti;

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
            // Avec les confettis, la coche occupe 70 % de la place, au centre.
            float size = Confetti ? _size * 0.7f : _size, off = (_size - size) / 2f;
            // Le rond grossit (avec un léger rebond) pendant les 45 premiers %, puis la coche se dessine.
            float grow = Math.Min(1, _t / 0.45f);
            float scale = grow >= 1 ? 1 : (float)(1 + 1.7 * Math.Pow(grow - 1, 3) + 0.7 * Math.Pow(grow - 1, 2));
            float d = size * Math.Max(0, scale);
            if (d > 1)
                using (var b = new SolidBrush(Theme.Green))
                    g.FillEllipse(b, (_size - d) / 2f, (_size - d) / 2f, d, d);

            float draw = Math.Max(0, Math.Min(1, (_t - 0.4f) / 0.6f));
            if (draw <= 0) return;
            if (Confetti && !Theme.HighContrast) DrawConfetti(g, draw);
            float k = size / 24f;
            g.TranslateTransform(off, off);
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

        /// <summary>Points jaunes et bleus qui s'écartent un peu de la coche en apparaissant.</summary>
        void DrawConfetti(Graphics g, float t)
        {
            float k = _size / 108f, spread = 0.6f + 0.4f * t;
            int alpha = (int)(255 * Math.Min(1, t * 2));
            var dots = new[] { new { X = 14f, Y = 24f, R = 4f, Yellow = true }, new { X = 94f, Y = 18f, R = 3f, Yellow = false },
                               new { X = 96f, Y = 86f, R = 4f, Yellow = true }, new { X = 12f, Y = 88f, R = 3f, Yellow = false },
                               new { X = 54f, Y = 6f, R = 2.5f, Yellow = true } };
            foreach (var d in dots)
            {
                float x = 54 + (d.X - 54) * spread, y = 54 + (d.Y - 54) * spread;
                Color c = d.Yellow ? Color.FromArgb(alpha, 0xF2, 0xB5, 0x44) : Color.FromArgb(alpha, Theme.Accent);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, (x - d.R) * k, (y - d.R) * k, 2 * d.R * k, 2 * d.R * k);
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
