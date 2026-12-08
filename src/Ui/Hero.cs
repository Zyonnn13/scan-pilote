using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    // ───────────────────────────── Bandeau coloré en haut des écrans ─────────────────────────────

    /// <summary>Humeur du bandeau : vert (tout va bien), orange (des choses à faire), bleu (en cours).</summary>
    enum Mood { Good, Todo, Busy }

    /// <summary>Couleurs d'une humeur : dégradé clair, texte foncé de la même teinte (contraste ≥ 4,5:1).</summary>
    class MoodColors
    {
        public Color Back1, Back2, Title, Text, Accent, Track;

        public static MoodColors For(Mood mood)
        {
            var c = new MoodColors();
            if (Theme.HighContrast)
            {
                c.Back1 = c.Back2 = Theme.WindowBg;
                c.Title = c.Text = c.Accent = Theme.Text;
                c.Track = Theme.Track;
                return c;
            }
            if (Theme.Dark)
            {
                switch (mood)
                {
                    case Mood.Good: Set(c, 0x1D3328, 0x1E4231, 0xFFFFFF, 0xCDE8D8); c.Accent = Theme.Green; break;
                    case Mood.Todo: Set(c, 0x3A2A1C, 0x4A321D, 0xFFFFFF, 0xF3D9C2); c.Accent = Theme.Orange; break;
                    default: Set(c, 0x1C3142, 0x1F3F57, 0xFFFFFF, 0xCFE3F4); c.Accent = Theme.Accent; break;
                }
                c.Track = Color.FromArgb(70, 255, 255, 255);
            }
            else
            {
                switch (mood)
                {
                    case Mood.Good: Set(c, 0xE9F7EF, 0xCFEEDD, 0x123D29, 0x2F5A45); c.Accent = Rgb(0x1A7F4E); break;
                    case Mood.Todo: Set(c, 0xFFF4E8, 0xFFE1C2, 0x4A2504, 0x6B3F14); c.Accent = Rgb(0xB4570A); break;
                    default: Set(c, 0xEAF2FD, 0xD0E3FA, 0x0E2E57, 0x24466F); c.Accent = Theme.Accent; break;
                }
                c.Track = Color.White;
            }
            return c;
        }

        static void Set(MoodColors c, int back1, int back2, int title, int text)
        {
            c.Back1 = Rgb(back1); c.Back2 = Rgb(back2); c.Title = Rgb(title); c.Text = Rgb(text);
        }

        static Color Rgb(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }
    }

    /// <summary>
    /// Grand bandeau arrondi en dégradé : un visuel à gauche (note, coche, loupe), un titre, une phrase,
    /// et dessous un bouton ou une barre de progression ; une illustration à droite s'il y a la place.
    /// Ses enfants dessinent derrière eux la partie du dégradé qui les recouvre (Part.OnPaintBackground).
    /// </summary>
    class HeroBanner : Part, IMeasurable
    {
        readonly MoodColors _colors;
        readonly Control _visual, _below, _art;
        readonly string _title;
        string _subtitle;

        public HeroBanner(Mood mood, Control visual, string title, string subtitle, Control below, Control art)
        {
            _colors = MoodColors.For(mood);
            _visual = visual;
            _title = title;
            _subtitle = subtitle ?? "";
            _below = below;
            _art = art;
            foreach (Control c in new[] { visual, below, art })
                if (c != null) Controls.Add(c);
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = title + (_subtitle.Length > 0 ? ". " + _subtitle : "");
        }

        public MoodColors Colors { get { return _colors; } }

        public string Subtitle
        {
            get { return _subtitle; }
            set
            {
                _subtitle = value ?? "";
                AccessibleName = _title + (_subtitle.Length > 0 ? ". " + _subtitle : "");
                if (Parent != null) Parent.PerformLayout();
                PerformLayout();
                Invalidate();
            }
        }

        int PadX { get { return Px(24); } }
        int PadY { get { return Px(22); } }
        int VisualSize { get { return _visual == null ? 0 : _visual.Height; } }
        /// <summary>L'illustration de droite est cachée quand la fenêtre est étroite (ou le texte très grand).</summary>
        bool ShowArt(int width) { return _art != null && width >= Px(520); }
        int TextX { get { return PadX + (VisualSize > 0 ? VisualSize + Px(22) : 0); } }

        int TextWidth(int width)
        {
            return Math.Max(Px(60), width - TextX - PadX - (ShowArt(width) ? _art.Width + Px(20) : 0));
        }

        int BelowHeight(int textWidth)
        {
            if (_below == null) return 0;
            var m = _below as IMeasurable;
            return Px(14) + (m != null ? m.MeasureHeight(BelowWidth(textWidth)) : _below.Height);
        }

        int BelowWidth(int textWidth)
        {
            var f = _below as IFixedWidth;
            return f != null ? Math.Min(textWidth, f.PreferredWidth(textWidth)) : textWidth;
        }

        int TitleHeight(int w) { return MeasureWrapped(_title, Theme.Title, w); }
        int SubHeight(int w) { return _subtitle.Length == 0 ? 0 : Px(6) + MeasureWrapped(_subtitle, Theme.Body, w); }
        int TextHeight(int w) { return TitleHeight(w) + SubHeight(w) + BelowHeight(w); }

        public int MeasureHeight(int width)
        {
            int inner = Math.Max(VisualSize, TextHeight(TextWidth(width)));
            if (ShowArt(width)) inner = Math.Max(inner, _art.Height);
            return 2 * PadY + inner;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_visual != null)
            {
                var f = _visual as IFixedWidth;
                int w = f != null ? f.PreferredWidth(VisualSize) : VisualSize;
                _visual.SetBounds(PadX, (Height - VisualSize) / 2, w, VisualSize);
            }
            int tw = TextWidth(Width);
            if (_below != null)
            {
                int top = (Height - TextHeight(tw)) / 2 + TitleHeight(tw) + SubHeight(tw) + Px(14);
                _below.SetBounds(TextX, top, BelowWidth(tw), BelowHeight(tw) - Px(14));
            }
            if (_art != null)
            {
                _art.Visible = ShowArt(Width);
                _art.SetBounds(Width - PadX - _art.Width, (Height - _art.Height) / 2, _art.Width, _art.Height);
            }
        }

        RectangleF Box { get { return new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f); } }

        void PaintGradient(Graphics g, float dx, float dy)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = Box;
            r.Offset(dx, dy);
            using (GraphicsPath path = Theme.RoundRect(r, Px(16)))
            {
                if (_colors.Back1 == _colors.Back2)
                    using (var b = new SolidBrush(_colors.Back1)) g.FillPath(b, path);
                else
                    using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), _colors.Back1, _colors.Back2, 25f))
                        g.FillPath(b, path);
                if (Theme.HighContrast)
                    using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        /// <summary>Dessine, dans un enfant, la partie du bandeau qui se trouve derrière lui.</summary>
        public void PaintBehind(Graphics g, Control child)
        {
            g.Clear(_colors.Back1);
            PaintGradient(g, -child.Left, -child.Top);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Back);
            PaintGradient(e.Graphics, 0, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = TextWidth(Width);
            int y = (Height - TextHeight(w)) / 2;
            int th = TitleHeight(w);
            DrawText(g, _title, Theme.Title, new Rectangle(TextX, y, w, th), _colors.Title, Wrapped);
            if (_subtitle.Length > 0)
            {
                y += th + Px(6);
                DrawText(g, _subtitle, Theme.Body, new Rectangle(TextX, y, w, SubHeight(w) - Px(6)), _colors.Text, Wrapped);
            }
        }
    }

    enum HeroArtKind { PcOk, PcScan }

    /// <summary>Petites illustrations des bandeaux : écran avec une coche (tout va bien), écran avec une loupe (analyse).</summary>
    class HeroArt : Part
    {
        readonly HeroArtKind _kind;
        readonly Color _accent;
        readonly Timer _timer;
        float _phase;

        public HeroArt(HeroArtKind kind, Color accent, int size)
        {
            _kind = kind;
            _accent = accent;
            Size = new Size(Px(size), Px(size));
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "";
            if (kind == HeroArtKind.PcScan && Theme.Animations)
            {
                // La loupe se promène doucement sur l'écran pendant l'analyse.
                _timer = new Timer();
                _timer.Interval = 40;
                _timer.Tick += delegate { _phase = (_phase + 0.06f) % (float)(2 * Math.PI); Invalidate(); };
                _timer.Start();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Width / 96f;
            g.ScaleTransform(k, k);
            using (var pen = new Pen(_accent, 3f))
            using (var fill = new SolidBrush(Theme.Surface))
            using (var accent = new SolidBrush(_accent))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                using (GraphicsPath screen = Theme.RoundRect(new RectangleF(10, 16, 76, 50), 6))
                {
                    g.FillPath(fill, screen);
                    g.DrawPath(pen, screen);
                }
                g.DrawLine(pen, 38, 80, 58, 80);
                g.DrawLine(pen, 48, 66, 48, 80);

                if (_kind == HeroArtKind.PcOk)
                {
                    g.FillEllipse(accent, 33, 26, 30, 30);
                    using (var check = new Pen(Theme.HighContrast ? Theme.WindowBg : Color.White, 3.5f))
                    {
                        check.StartCap = LineCap.Round;
                        check.EndCap = LineCap.Round;
                        check.LineJoin = LineJoin.Round;
                        g.DrawLines(check, new[] { new PointF(41, 41), new PointF(46, 46), new PointF(55, 36) });
                    }
                }
                else
                {
                    float cx = 56 + 6 * (float)Math.Cos(_phase), cy = 48 + 4 * (float)Math.Sin(_phase * 2);
                    g.FillEllipse(fill, cx - 15, cy - 15, 30, 30);
                    using (var lens = new Pen(_accent, 4f)) g.DrawEllipse(lens, cx - 15, cy - 15, 30, 30);
                    using (var handle = new Pen(_accent, 6f))
                    {
                        handle.StartCap = LineCap.Round;
                        handle.EndCap = LineCap.Round;
                        g.DrawLine(handle, cx + 11, cy + 11, cx + 24, cy + 24);
                    }
                }
            }
            g.Restore(state);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Pastille blanche « 91/100 · avant : 58 » de l'écran de fin.</summary>
    class ScorePill : Part, IFixedWidth
    {
        readonly string _score, _before;
        readonly Color _color;

        public ScorePill(int score, int before)
        {
            _score = score + "/100";
            _before = before >= 0 && before != score ? L.F("avant : {0}", before) : "";
            _color = ScoreRing.TextColorFor(score);
            Height = Math.Max(Px(30), Theme.ItemTitle.Height + Px(12));
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = L.F("Santé du PC : {0} sur 100", score) + (_before.Length > 0 ? ", " + _before : "");
        }

        int ScoreWidth { get { return Measure(_score, Theme.ItemTitle).Width; } }
        int BeforeWidth { get { return _before.Length == 0 ? 0 : Px(10) + Measure(_before, Theme.Caption).Width; } }

        public int PreferredWidth(int available)
        {
            return Math.Min(available, Px(14) + ScoreWidth + BeforeWidth + Px(14) + 2);
        }

        public bool AlignLeft { get { return true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), (Height - 1f) / 2))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                if (Theme.HighContrast) using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
            int x = Px(14);
            DrawText(g, _score, Theme.ItemTitle, new Rectangle(x, 0, ScoreWidth + 1, Height), _color, OneLine);
            if (_before.Length > 0)
                DrawText(g, _before, Theme.Caption, new Rectangle(x + ScoreWidth + Px(10), 0, BeforeWidth, Height), Theme.TextSecondary, OneLine);
        }
    }

    // ───────────────────────────── Carte discrète ─────────────────────────────

    /// <summary>
    /// Carte blanche discrète : icône grise, titre, phrase, et un bouton à droite (« Voir », « Réessayer »).
    /// Remplace les cartes orange et les « ! » qui faisaient peur.
    /// </summary>
    class SoftCard : Part, IMeasurable
    {
        readonly OutlineIcon _icon;
        readonly string _title, _subtitle;
        readonly RoundButton _button;

        public SoftCard(OutlineIcon icon, string title, string subtitle, string button, Action onClick)
        {
            _icon = icon;
            _title = title;
            _subtitle = subtitle ?? "";
            BackColor = Theme.Surface;
            if (button != null)
            {
                _button = new RoundButton(button, ButtonKind.Secondary);
                _button.Click += delegate { onClick(); };
                Controls.Add(_button);
            }
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = title + (_subtitle.Length > 0 ? ". " + _subtitle : "");
        }

        int Pad { get { return Px(14); } }
        int TextX { get { return Pad + Px(22) + Px(12); } }
        int ButtonWidth(int width) { return _button == null ? 0 : _button.PreferredWidth(width / 2); }
        int TextWidth(int width) { return Math.Max(Px(60), width - TextX - Pad - (_button == null ? 0 : ButtonWidth(width) + Px(12))); }

        int TextHeight(int width)
        {
            int w = TextWidth(width);
            return MeasureWrapped(_title, Theme.ItemTitle, w) + (_subtitle.Length > 0 ? Px(2) + MeasureWrapped(_subtitle, Theme.Caption, w) : 0);
        }

        public int MeasureHeight(int width)
        {
            return 2 * Px(12) + Math.Max(Math.Max(Px(22), TextHeight(width)), _button == null ? 0 : _button.Height);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_button != null)
            {
                int w = ButtonWidth(Width);
                _button.SetBounds(Width - Pad - w, (Height - _button.Height) / 2, w, _button.Height);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.WindowBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Px(10)))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(22);
            Icons.Outline(g, new RectangleF(Pad, (Height - s) / 2f, s, s), _icon, Theme.TextSecondary, 1.8f);
            int w = TextWidth(Width);
            int y = (Height - TextHeight(Width)) / 2;
            int th = MeasureWrapped(_title, Theme.ItemTitle, w);
            DrawText(g, _title, Theme.ItemTitle, new Rectangle(TextX, y, w, th), Theme.Text, Wrapped);
            if (_subtitle.Length > 0)
            {
                y += th + Px(2);
                DrawText(g, _subtitle, Theme.Caption, new Rectangle(TextX, y, w, Height - y), Theme.TextSecondary, Wrapped);
            }
        }
    }

    // ───────────────────────────── « Quoi de neuf » ─────────────────────────────

    /// <summary>
    /// Petit bandeau « Quoi de neuf » de l'accueil : une ligne, « Voir » pour déplier la liste, et une croix pour le fermer.
    /// Au clavier : Entrée le ferme (le lecteur d'écran lit toute la liste).
    /// </summary>
    class WhatsNewBanner : Part, IMeasurable
    {
        readonly string _title;
        readonly string[] _lines;
        readonly Action _close;
        readonly string _show, _hide;
        bool _open;
        Rectangle _toggleRect, _closeRect;
        int _hover;   // 0 : rien, 1 : « Voir », 2 : croix

        public WhatsNewBanner(string title, string[] lines, Action close)
        {
            _title = title;
            _lines = lines;
            _close = close;
            _show = L.T("Voir");
            _hide = L.T("Masquer");
            MakeFocusable();
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = L.F("{0} : {1}. Appuyez sur Entrée pour masquer.", title, string.Join(" ; ", lines));
        }

        int Pad { get { return Px(12); } }
        int RowHeight { get { return Math.Max(Px(36), Theme.ItemTitle.Height + Px(14)); } }
        int TextX { get { return Pad + Px(18) + Px(10); } }
        int LineWidth(int width) { return width - TextX - Px(14) - Px(44); }

        public int MeasureHeight(int width)
        {
            int h = RowHeight;
            if (_open)
            {
                foreach (string line in _lines) h += MeasureWrapped(line, Theme.Body, LineWidth(width)) + Px(4);
                h += Px(8);
            }
            return h;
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
            if (e.Button != MouseButtons.Left) return;
            if (_closeRect.Contains(e.Location)) _close();
            else if (_toggleRect.Contains(e.Location))
            {
                _open = !_open;
                if (Parent != null) Parent.PerformLayout();
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = _closeRect.Contains(e.Location) ? 2 : _toggleRect.Contains(e.Location) ? 1 : 0;
            if (h != _hover)
            {
                _hover = h;
                Cursor = h != 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = 0; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width, Height), Px(10)))
            {
                using (var b = new SolidBrush(Theme.AccentLight)) g.FillPath(b, path);
                if (Theme.HighContrast) using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int row = RowHeight;
            float s = Px(18);
            Icons.Outline(g, new RectangleF(Pad, (row - s) / 2f, s, s), OutlineIcon.Sparkle, Theme.Accent, 1.8f);

            // La croix, tout à droite.
            int c = Px(28);
            _closeRect = new Rectangle(Width - Px(4) - c, (row - c) / 2, c, c);
            if (_hover == 2)
                using (GraphicsPath p = Theme.RoundRect(_closeRect, Px(6)))
                using (var b = new SolidBrush(Theme.SecondaryHover)) g.FillPath(b, p);
            using (var pen = new Pen(Theme.TextSecondary, Math.Max(1.2f, Px(1.6f))))
            {
                float a = Px(5), cx = _closeRect.X + c / 2f, cy = _closeRect.Y + c / 2f;
                g.DrawLine(pen, cx - a, cy - a, cx + a, cy + a);
                g.DrawLine(pen, cx + a, cy - a, cx - a, cy + a);
            }

            // Le titre, puis « Voir » / « Masquer ».
            string link = _open ? _hide : _show;
            Size linkSize = Measure(link, Theme.Body);
            int titleW = Math.Min(Measure(_title, Theme.ItemTitle).Width + 1, _closeRect.X - TextX - linkSize.Width - Px(20));
            DrawText(g, _title, Theme.ItemTitle, new Rectangle(TextX, 0, Math.Max(0, titleW), row), Theme.Text, OneLine);
            _toggleRect = new Rectangle(TextX + titleW + Px(12), 0, linkSize.Width + 1, row);
            Color linkColor = _hover == 1 ? Theme.LinkHover : Theme.Link;
            DrawText(g, link, Theme.Body, _toggleRect, linkColor, OneLine);
            if (_hover == 1)
                using (var pen = new Pen(linkColor))
                {
                    int y = row / 2 + Theme.Body.Height / 2 - 1;
                    g.DrawLine(pen, _toggleRect.X, y, _toggleRect.Right, y);
                }

            if (_open)
            {
                int y = row;
                int w = LineWidth(Width);
                foreach (string line in _lines)
                {
                    int h = MeasureWrapped(line, Theme.Body, w);
                    using (var b = new SolidBrush(Theme.Accent))
                        g.FillEllipse(b, TextX + Px(1), y + Theme.Body.Height / 2f - Px(2.5f), Px(5), Px(5));
                    DrawText(g, line, Theme.Body, new Rectangle(TextX + Px(14), y, w, h), Theme.Text, Wrapped);
                    y += h + Px(4);
                }
            }
            DrawFocus(g, new RectangleF(1, 1, Width - 2, Height - 2), Px(10));
        }
    }
}
