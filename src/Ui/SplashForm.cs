using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    /// <summary>
    /// Écran de lancement : petite fenêtre bleue sans bordure (icône, nom, barre qui défile, version),
    /// affichée environ une seconde avant la fenêtre principale. Un clic ou une touche la ferme tout de suite.
    /// </summary>
    class SplashForm : Form
    {
        const int ShowMs = 1100, FadeMs = 180, TickMs = 16;
        readonly Timer _timer;
        readonly Color _back, _fore, _soft, _track;
        readonly string _version;
        int _elapsed;
        float _bar;   // position de la barre qui défile, de 0 à 1
        bool _closing;

        public SplashForm(Version version)
        {
            _version = L.F("version {0}", version.ToString(2));
            if (Theme.HighContrast)
            {
                _back = SystemColors.Window;
                _fore = SystemColors.WindowText;
                _soft = SystemColors.WindowText;
                _track = SystemColors.GrayText;
            }
            else
            {
                _back = Color.FromArgb(0x15, 0x65, 0xB0);
                _fore = Color.White;
                _soft = Color.FromArgb(0xD6, 0xE8, 0xFA);   // contraste 4,6:1 sur le bleu
                _track = Color.FromArgb(70, 255, 255, 255);
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Text = "Scan Pilotes";
            AccessibleName = L.T("Scan Pilotes, chargement");
            BackColor = _back;
            ClientSize = new Size(Theme.Px(360), Theme.Px(240));
            Opacity = 0;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScanPilotes.app.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch { }

            _timer = new Timer();
            _timer.Interval = TickMs;
            _timer.Tick += delegate { Tick(); };
        }

        /// <summary>Ombre portée de Windows autour de la fenêtre sans bordure.</summary>
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
                return cp;
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2;   // Windows 11 : coins arrondis
                DwmSetWindowAttribute(Handle, 33, ref round, 4);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _timer.Start();
        }

        void Tick()
        {
            _elapsed += TickMs;
            _bar = (_bar + TickMs / 1100f) % 1f;
            if (_closing)
            {
                Opacity = Math.Max(0, Opacity - TickMs / (double)FadeMs);
                if (Opacity <= 0)
                {
                    _timer.Stop();
                    Close();
                    return;
                }
            }
            else
            {
                if (Opacity < 1) Opacity = Math.Min(1, _elapsed / (double)FadeMs);
                if (_elapsed >= ShowMs) _closing = true;
            }
            Invalidate();
        }

        void Skip() { _closing = true; }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Skip(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); Skip(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_back);
            if (Theme.HighContrast)
                using (var p = new Pen(_fore)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);

            int icon = Theme.Px(72);
            int y = Theme.Px(34);
            Icons.AppGlyph(g, new RectangleF((Width - icon) / 2f, y, icon, icon), _fore);
            y += icon + Theme.Px(10);

            TextRenderer.DrawText(g, "Scan Pilotes", Theme.Title, new Rectangle(0, y, Width, Theme.Title.Height + Theme.Px(4)), _fore,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            y += Theme.Title.Height + Theme.Px(14);

            // Barre qui défile
            int bw = Theme.Px(160), bh = Theme.Px(4);
            var track = new Rectangle((Width - bw) / 2, y, bw, bh);
            using (GraphicsPath path = Theme.RoundRect(track, bh / 2f))
            using (var b = new SolidBrush(_track))
                g.FillPath(b, path);
            float seg = bw * 0.35f;
            float x = track.X - seg + (bw + seg) * _bar;
            g.SetClip(track);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(x, track.Y, seg, bh), bh / 2f))
            using (var b = new SolidBrush(_fore))
                g.FillPath(b, path);
            g.ResetClip();
            y += bh + Theme.Px(14);

            TextRenderer.DrawText(g, _version, Theme.Caption, new Rectangle(0, y, Width, Theme.Caption.Height + Theme.Px(2)), _soft,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
