using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScanPilotes.Ui
{
    /// <summary>Contrôle dont la hauteur dépend de la largeur (texte qui passe à la ligne…).</summary>
    interface IMeasurable
    {
        int MeasureHeight(int width);
    }

    /// <summary>Contrôle qui choisit sa propre largeur au lieu de prendre toute la ligne.</summary>
    interface IFixedWidth
    {
        int PreferredWidth(int available);
        bool AlignLeft { get; }
    }

    // ───────────────────────────── Bases ─────────────────────────────

    /// <summary>
    /// Base de tous les contrôles dessinés à la main. Quand le contrôle est posé dans une carte,
    /// il dessine lui-même sa tranche de carte (fond blanc, bord arrondi), ce qui donne des coins nets.
    /// </summary>
    class Part : Control
    {
        public bool TopLine;
        public Color Fill = Color.Empty;

        public Part()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Margin = Padding.Empty;   // les écarts viennent uniquement de Gap()
        }

        protected bool InCard { get { return Parent is CardBox; } }

        protected Color Back
        {
            get
            {
                if (!Fill.IsEmpty) return Fill;
                if (InCard) return Theme.Surface;
                return Parent != null ? Parent.BackColor : Theme.WindowBg;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (InCard) CardBox.PaintSlice(e.Graphics, this, Back);
            else e.Graphics.Clear(Back);
            if (TopLine) CardBox.PaintTopLine(e.Graphics, this);
        }

        protected static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, font, r, color, flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected static Size Measure(string text, Font font)
        {
            return TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue),
                                            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        protected static int MeasureWrapped(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
        }

        protected const TextFormatFlags OneLine = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        protected const TextFormatFlags Wrapped = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        protected static int Px(float v) { return Theme.Px(v); }
    }

    /// <summary>
    /// Empile ses enfants de haut en bas, centrés, avec défilement maison (barre fine) si besoin.
    /// Sa marge intérieure est la propriété Padding ; l'écart avant un enfant est son Margin.Top.
    /// </summary>
    class VBox : Panel, IMeasurable
    {
        public int MaxContentWidth;
        public bool CenterVertically, Scrollable, TopLine, FooterLine;
        public event EventHandler ScrollChanged;
        int _scroll, _content;
        bool _busy;

        public VBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Margin = Padding.Empty;
        }

        int Inner(int width)
        {
            int inner = width - Padding.Horizontal;
            if (MaxContentWidth > 0 && inner > MaxContentWidth) inner = MaxContentWidth;
            return Math.Max(inner, 10);
        }

        static int ChildWidth(Control c, int inner)
        {
            var f = c as IFixedWidth;
            return f != null ? Math.Min(f.PreferredWidth(inner), inner) : inner;
        }

        static int ChildHeight(Control c, int width)
        {
            var m = c as IMeasurable;
            return m != null ? m.MeasureHeight(width) : c.Height;
        }

        public int MeasureHeight(int width)
        {
            int inner = Inner(width);
            int y = Padding.Top;
            foreach (Control c in Controls)
                y += c.Margin.Top + ChildHeight(c, ChildWidth(c, inner)) + c.Margin.Bottom;
            return y + Padding.Bottom;
        }

        public int ContentHeight { get { return _content; } }

        public int MaxScroll
        {
            get { return Scrollable ? Math.Max(0, _content - ClientSize.Height) : 0; }
        }

        public int ScrollY
        {
            get { return _scroll; }
            set
            {
                int v = Math.Max(0, Math.Min(value, MaxScroll));
                if (v == _scroll) return;
                _scroll = v;
                PerformLayout();
                Invalidate(true);
            }
        }

        public void ResetScroll()
        {
            _scroll = 0;
        }

        /// <summary>Fait défiler pour que le contrôle soit visible.</summary>
        public void ScrollIntoView(Control c)
        {
            int top = c.Top + _scroll;
            int bottom = top + c.Height;
            if (top < _scroll) ScrollY = top - Theme.Px(8);
            else if (bottom > _scroll + ClientSize.Height) ScrollY = bottom - ClientSize.Height + Theme.Px(8);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                int width = ClientSize.Width;
                int inner = Inner(width);
                int left = Padding.Left + Math.Max(0, (width - Padding.Horizontal - inner) / 2);
                _content = MeasureHeight(width);
                if (_scroll > MaxScroll) _scroll = MaxScroll;

                int y = Padding.Top;
                if (CenterVertically && _content < ClientSize.Height) y += (ClientSize.Height - _content) / 2;
                y -= _scroll;
                foreach (Control c in Controls)
                {
                    int w = ChildWidth(c, inner);
                    int h = ChildHeight(c, w);
                    var f = c as IFixedWidth;
                    int x = f != null && f.AlignLeft ? left : left + (inner - w) / 2;
                    y += c.Margin.Top;
                    c.SetBounds(x, y, w, h);
                    y += h + c.Margin.Bottom;
                }
            }
            finally
            {
                _busy = false;
            }
            if (ScrollChanged != null) ScrollChanged(this, EventArgs.Empty);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Parent is CardBox) CardBox.PaintSlice(g, this, BackColor);
            else g.Clear(BackColor);
            if (TopLine) CardBox.PaintTopLine(g, this);
            if (FooterLine)
                using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 0, 0, Width, 0);
        }
    }

    /// <summary>Carte blanche à coins arrondis : ses enfants sont des lignes collées les unes aux autres.</summary>
    class CardBox : VBox
    {
        public CardBox()
        {
            BackColor = Theme.Surface;
            Padding = Padding.Empty;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.WindowBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Theme.Px(8)))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        /// <summary>Dessine, dans un enfant, la partie de la carte qui se trouve derrière lui.</summary>
        public static void PaintSlice(Graphics g, Control child, Color fill)
        {
            Control card = child.Parent;
            g.Clear(card.Parent != null ? card.Parent.BackColor : Theme.WindowBg);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(-child.Left + 0.5f, -child.Top + 0.5f, card.Width - 1f, card.Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(r, Theme.Px(8)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
            g.SmoothingMode = old;
        }

        public static void PaintTopLine(Graphics g, Control c)
        {
            using (var pen = new Pen(Theme.Separator))
                g.DrawLine(pen, 1, 0, c.Width - 2, 0);
        }
    }

    // ───────────────────────────── Texte et boutons ─────────────────────────────

    /// <summary>Texte qui passe à la ligne tout seul.</summary>
    class TextBlock : Part, IMeasurable, IFixedWidth
    {
        readonly bool _center;
        public int MaxTextWidth;

        public TextBlock(string text, Font font, Color color, bool center)
        {
            _center = center;
            Font = font;
            ForeColor = color;
            Text = text ?? "";
        }

        public int PreferredWidth(int available)
        {
            return MaxTextWidth > 0 ? Math.Min(MaxTextWidth, available) : available;
        }

        public bool AlignLeft { get { return !_center; } }

        public int MeasureHeight(int width)
        {
            return MeasureWrapped(Text, Font, width);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (Parent != null) Parent.PerformLayout();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                     Wrapped | (_center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
    }

    enum ButtonKind { Primary, Secondary, SecondaryWide }

    /// <summary>Bouton principal bleu (320 × 48) ou bouton secondaire blanc (hauteur 32, ou 40 en pleine largeur).</summary>
    class RoundButton : Part, IFixedWidth
    {
        readonly ButtonKind _kind;
        bool _hover, _down;
        public bool LeftAligned;

        public RoundButton(string text, ButtonKind kind)
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            _kind = kind;
            Text = text;
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = kind == ButtonKind.Primary ? Theme.ButtonFont : Theme.Body;
            Height = Px(kind == ButtonKind.Primary ? 48 : kind == ButtonKind.SecondaryWide ? 40 : 32);
        }

        public int PreferredWidth(int available)
        {
            if (_kind == ButtonKind.Primary) return Math.Min(Px(320), available);
            if (_kind == ButtonKind.SecondaryWide) return available;
            return Math.Min(available, Measure(Text, Font).Width + Px(32) + 2);
        }

        public bool AlignLeft { get { return LeftAligned; } }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty);
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool primary = _kind == ButtonKind.Primary;
            Color fill, text, border = Color.Empty;

            if (primary)
            {
                fill = !Enabled ? Theme.Disabled : _down ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent;
                text = _down ? Theme.OnAccentPressed : Theme.OnAccent;
            }
            else
            {
                fill = !Enabled ? Theme.SecondaryHover : _down ? Theme.SecondaryPressed : _hover ? Theme.SecondaryHover : Theme.Surface;
                border = !Enabled ? Theme.Border : _hover && !_down ? Theme.SecondaryHoverBorder : Theme.ControlBorder;
                text = _down ? Theme.SecondaryPressedText : Theme.Text;
            }

            using (GraphicsPath path = Theme.RoundRect(r, Px(primary ? 8 : 6)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (!border.IsEmpty)
                    using (var p = new Pen(border)) g.DrawPath(p, path);
            }

            DrawText(g, Text, Font, ClientRectangle, text,
                     TextFormatFlags.HorizontalCenter | OneLine);

            if (Focused && ShowFocusCues)
            {
                float inset = Px(3);
                using (GraphicsPath path = Theme.RoundRect(RectangleF.Inflate(r, -inset, -inset), Px(primary ? 6 : 4)))
                using (var p = new Pen(primary ? Theme.OnAccent : Theme.Focus, Px(2)))
                    g.DrawPath(p, path);
            }
        }
    }

    /// <summary>Un ou plusieurs liens bleus sur une ligne (« Plus tard   Voir le détail », « ← Retour »).</summary>
    class LinkRow : Part, IMeasurable
    {
        readonly List<string> _texts = new List<string>();
        readonly List<Action> _actions = new List<Action>();
        Rectangle[] _rects = new Rectangle[0];
        int _hover = -1, _down = -1;
        public bool LeftAligned, BackArrow;

        public LinkRow()
        {
            Font = Theme.Body;
            Height = Px(32);
        }

        public LinkRow Add(string text, Action action)
        {
            _texts.Add(text);
            _actions.Add(action);
            return this;
        }

        public int MeasureHeight(int width) { return Px(32); }

        void ComputeRects()
        {
            int gap = Px(32);
            int arrow = BackArrow ? Px(16) + Px(6) : 0;
            var widths = new int[_texts.Count];
            int total = arrow;
            for (int i = 0; i < widths.Length; i++)
            {
                widths[i] = Measure(_texts[i], Font).Width;
                total += widths[i] + (i > 0 ? gap : 0);
            }
            int x = LeftAligned ? 0 : (Width - total) / 2;
            _rects = new Rectangle[widths.Length];
            for (int i = 0; i < widths.Length; i++)
            {
                int extra = i == 0 ? arrow : 0;
                _rects[i] = new Rectangle(x, 0, widths[i] + extra, Height);
                x += widths[i] + extra + gap;
            }
        }

        int HitTest(Point p)
        {
            for (int i = 0; i < _rects.Length; i++)
                if (_rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ComputeRects(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; _down = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = HitTest(e.Location); Invalidate(); base.OnMouseDown(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            int down = _down;
            _down = -1;
            Invalidate();
            base.OnMouseUp(e);
            if (h >= 0 && h == down && e.Button == MouseButtons.Left) _actions[h]();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_rects.Length != _texts.Count) ComputeRects();
            Graphics g = e.Graphics;
            for (int i = 0; i < _rects.Length; i++)
            {
                Color color = i == _down ? Theme.LinkPressed : i == _hover ? Theme.LinkHover : Theme.Link;
                Rectangle r = _rects[i];
                if (i == 0 && BackArrow)
                {
                    float s = Px(16);
                    Icons.Outline(g, new RectangleF(r.X, (Height - s) / 2f, s, s), OutlineIcon.Back, color, 2.25f);
                    r = new Rectangle(r.X + Px(22), r.Y, r.Width - Px(22), r.Height);
                }
                DrawText(g, _texts[i], Font, r, color, OneLine);
                if (i == _hover)
                {
                    int y = Height / 2 + Font.Height / 2 - 1;
                    using (var pen = new Pen(color)) g.DrawLine(pen, r.X, y, r.Right - 1, y);
                }
            }
        }
    }

    // ───────────────────────────── Icônes d'en-tête ─────────────────────────────

    enum HeaderBadge { Updates, Almost, Success, Failure }

    /// <summary>Grande pastille d'en-tête (72 px, ou 56 px quand l'écran défile).</summary>
    class BadgeIcon : Part, IFixedWidth
    {
        readonly HeaderBadge _kind;
        readonly int _size;

        public BadgeIcon(HeaderBadge kind, int size)
        {
            _kind = kind;
            _size = Px(size);
            Height = _size;
        }

        public int PreferredWidth(int available) { return _size; }
        public bool AlignLeft { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var box = new RectangleF(0, 0, _size, _size);
            switch (_kind)
            {
                case HeaderBadge.Updates: Icons.Badge(e.Graphics, box, Theme.Orange, Glyph.ArrowDown, 0.62f, 2.15f); break;
                case HeaderBadge.Almost: Icons.Badge(e.Graphics, box, Theme.Orange, Glyph.Exclamation, 0.62f, 2.15f); break;
                case HeaderBadge.Success: Icons.Badge(e.Graphics, box, Theme.Green, Glyph.Check, 0.6f, 2.22f); break;
                case HeaderBadge.Failure: Icons.Badge(e.Graphics, box, Theme.Red, Glyph.Cross, 0.55f, 2.42f); break;
            }
        }
    }

    /// <summary>L'icône de l'app en grand (accueil).</summary>
    class AppIconControl : Part, IFixedWidth
    {
        public AppIconControl() { Height = Px(96); }
        public int PreferredWidth(int available) { return Px(96); }
        public bool AlignLeft { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Icons.AppIcon(e.Graphics, new RectangleF(0, 0, Width, Height));
        }
    }

    /// <summary>Icône animée de l'analyse : loupe dans un cercle bleu clair, anneau avec un arc qui tourne.</summary>
    class AnalyseIcon : Part, IFixedWidth
    {
        readonly Timer _timer;
        float _angle = -90;

        public AnalyseIcon()
        {
            Height = Px(112);
            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { _angle = (_angle + 9.8f) % 360; Invalidate(); };
            _timer.Start();
        }

        public int PreferredWidth(int available) { return Px(112); }
        public bool AlignLeft { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Width / 112f;
            g.ScaleTransform(k, k);
            using (var b = new SolidBrush(Theme.AccentLight)) g.FillEllipse(b, 14, 14, 84, 84);
            using (var pen = new Pen(Theme.Track, 4)) g.DrawEllipse(pen, 4, 4, 104, 104);
            using (var pen = new Pen(Theme.Accent, 4))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, 4, 4, 104, 104, _angle, 90);
            }
            g.Restore(state);
            float s = 24 * 2.4f * k;
            Icons.Outline(g, new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s), OutlineIcon.Magnifier, Theme.Accent, 1.7f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    // ───────────────────────────── Progression et messages ─────────────────────────────

    /// <summary>Barre de progression 8 px, rayon 4, qui avance en douceur (≈ 200 ms).</summary>
    class SlimProgress : Part
    {
        readonly Timer _timer;
        float _target, _shown;

        public SlimProgress()
        {
            Height = Px(8);
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += delegate
            {
                _shown += (_target - _shown) * 0.25f;
                if (Math.Abs(_target - _shown) < 0.002f)
                {
                    _shown = _target;
                    _timer.Stop();
                }
                Invalidate();
            };
        }

        public float Value
        {
            get { return _target; }
            set
            {
                _target = Math.Max(0f, Math.Min(1f, value));
                _timer.Start();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Height;
            using (GraphicsPath track = Theme.RoundRect(new RectangleF(0, 0, Width, h), h / 2))
            using (var b = new SolidBrush(Theme.Track))
                g.FillPath(b, track);
            float w = Math.Max(h, _shown * Width);
            using (GraphicsPath bar = Theme.RoundRect(new RectangleF(0, 0, w, h), h / 2))
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPath(b, bar);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Bandeau bleu clair avec une icône « i » (installation).</summary>
    class InfoBanner : Part, IMeasurable
    {
        public InfoBanner(string text)
        {
            Text = text;
            Font = Theme.Caption;
        }

        int TextWidth(int width) { return width - Px(12) - Px(20) - Px(10) - Px(12); }

        public int MeasureHeight(int width)
        {
            return Px(10) + Math.Max(Px(20), MeasureWrapped(Text, Font, TextWidth(width))) + Px(10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width, Height), Px(8)))
            using (var b = new SolidBrush(Theme.AccentLight))
                g.FillPath(b, path);
            float s = Px(20);
            Icons.Outline(g, new RectangleF(Px(12), (Height - s) / 2f, s, s), OutlineIcon.Info, Theme.Accent, 1.8f);
            int x = Px(12) + Px(20) + Px(10);
            int th = MeasureWrapped(Text, Font, TextWidth(Width));
            DrawText(g, Text, Font, new Rectangle(x, (Height - th) / 2, TextWidth(Width), th), Theme.Text, Wrapped);
        }
    }

    /// <summary>Petite note grise avec une icône « i » et un lien à droite (« Réessayer »).</summary>
    class NoteRow : Part, IMeasurable
    {
        readonly string _link;
        readonly Action _action;
        Rectangle _linkRect;
        bool _hover;

        public NoteRow(string text, string link, Action action)
        {
            Text = text;
            Font = Theme.Caption;
            _link = link;
            _action = action;
        }

        int LinkWidth { get { return _link == null ? 0 : Measure(_link, Font).Width; } }
        int TextWidth(int width) { return width - Px(16) - Px(8) - (_link == null ? 0 : LinkWidth + Px(8)); }

        public int MeasureHeight(int width)
        {
            return Math.Max(Px(16), MeasureWrapped(Text, Font, TextWidth(width)));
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

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_action != null && _linkRect.Contains(e.Location) && e.Button == MouseButtons.Left) _action();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(16);
            Icons.Outline(g, new RectangleF(0, 0, s, s), OutlineIcon.Info, Theme.TextSecondary, 2.25f);
            int x = Px(16) + Px(8);
            DrawText(g, Text, Font, new Rectangle(x, 0, TextWidth(Width), Height), Theme.TextSecondary, Wrapped);
            if (_link != null)
            {
                Size size = Measure(_link, Font);
                _linkRect = new Rectangle(Width - size.Width, 0, size.Width, Math.Max(size.Height, Px(16)));
                Color color = _hover ? Theme.LinkHover : Theme.Link;
                DrawText(g, _link, Font, _linkRect, color, TextFormatFlags.SingleLine | TextFormatFlags.Top);
                if (_hover)
                    using (var pen = new Pen(color)) g.DrawLine(pen, _linkRect.X, size.Height - 1, _linkRect.Right, size.Height - 1);
            }
        }
    }

    // ───────────────────────────── Résumé en tuiles ─────────────────────────────

    class TileInfo
    {
        public string Label;
        public OutlineIcon Icon;
        public int Count;
        public bool Checked;
    }

    /// <summary>Les 3 tuiles du résumé : Windows / Pilotes / Applications.</summary>
    class TileRow : Part, IMeasurable
    {
        readonly TileInfo[] _tiles;

        public TileRow(params TileInfo[] tiles)
        {
            _tiles = tiles;
        }

        public int MeasureHeight(int width)
        {
            return Px(12) + Px(20) + Px(10) + Math.Max(Px(16), Theme.ButtonFont.Height) + Px(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int gap = Px(8);
            float w = (Width - gap * (_tiles.Length - 1)) / (float)_tiles.Length;
            for (int i = 0; i < _tiles.Length; i++)
            {
                TileInfo t = _tiles[i];
                float x = i * (w + gap);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(x + 0.5f, 0.5f, w - 1, Height - 1), Px(8)))
                {
                    using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                    using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
                }

                float pad = Px(12);
                float icon = Px(20);
                Icons.Outline(g, new RectangleF(x + pad, pad, icon, icon), t.Icon, Theme.TextSecondary, 1.8f);
                int labelX = (int)(x + pad + icon + Px(8));
                DrawText(g, t.Label, Theme.Caption, new Rectangle(labelX, (int)pad, (int)(x + w - pad) - labelX, (int)icon),
                         Theme.TextSecondary, OneLine);

                string value;
                Color color;
                StatusIcon status;
                if (!t.Checked) { value = "Non vérifié"; color = Theme.TextSecondary; status = StatusIcon.NotChecked; }
                else if (t.Count == 0) { value = "À jour"; color = Theme.GreenText; status = StatusIcon.Done; }
                else { value = t.Count + " à faire"; color = Theme.OrangeText; status = StatusIcon.Todo; }

                int lineY = (int)(pad + icon + Px(10));
                int lineH = Math.Max(Px(16), Theme.ButtonFont.Height);
                float badge = Px(16);
                Icons.Status(g, new RectangleF(x + pad, lineY + (lineH - badge) / 2f, badge, badge), status, 0, true);
                int valueX = (int)(x + pad + badge + Px(6));
                DrawText(g, value, Theme.ButtonFont, new Rectangle(valueX, lineY, (int)(x + w - pad) - valueX + Px(4), lineH), color, OneLine);
            }
        }
    }

    // ───────────────────────────── Lignes de cartes ─────────────────────────────

    /// <summary>Ligne d'étape de l'analyse (48 px) : état, nom, texte d'état à droite.</summary>
    class StepRow : Part
    {
        readonly string _label;
        readonly Timer _timer;
        ItemState _state = ItemState.Waiting;
        float _angle;

        public StepRow(string label)
        {
            _label = label;
            Height = Px(48);
            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { _angle = (_angle + 9.8f) % 360; Invalidate(); };
        }

        public ItemState State
        {
            set
            {
                _state = value;
                if (value == ItemState.Running) _timer.Start();
                else _timer.Stop();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(20);
            StatusIcon icon;
            string status;
            Color color;
            switch (_state)
            {
                case ItemState.Running: icon = StatusIcon.Running; status = "En cours…"; color = Theme.Link; break;
                case ItemState.Done: icon = StatusIcon.Done; status = "Terminé"; color = Theme.GreenText; break;
                case ItemState.Failed: icon = StatusIcon.NotChecked; status = "Non vérifié"; color = Theme.TextSecondary; break;
                default: icon = StatusIcon.Waiting; status = "En attente"; color = Theme.TextSecondary; break;
            }
            Icons.Status(g, new RectangleF(Px(16), (Height - s) / 2f, s, s), icon, _angle, false);
            int right = Width - Px(16);
            int statusW = Measure(status, Theme.Caption).Width;
            DrawText(g, status, Theme.Caption, new Rectangle(right - statusW, 0, statusW, Height), color, OneLine);
            int x = Px(16) + Px(20) + Px(12);
            DrawText(g, _label, Theme.Body, new Rectangle(x, 0, right - statusW - Px(12) - x, Height), Theme.Text, OneLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Ligne d'installation (52 px) : état, nom, et en dessous le texte d'état coloré.</summary>
    class InstallRow : Part
    {
        readonly string _title;
        readonly Timer _timer;
        ItemState _state = ItemState.Waiting;
        string _status = "En attente";
        float _angle;

        public InstallRow(string title)
        {
            _title = title ?? "";
            Height = Px(52);
            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { _angle = (_angle + 9.8f) % 360; Invalidate(); };
        }

        public void SetState(ItemState state, string status)
        {
            _state = state;
            _status = status;
            if (state == ItemState.Running) _timer.Start();
            else _timer.Stop();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(20);
            StatusIcon icon;
            Color color;
            switch (_state)
            {
                case ItemState.Running: icon = StatusIcon.Running; color = Theme.Link; break;
                case ItemState.Done: icon = StatusIcon.Done; color = Theme.GreenText; break;
                case ItemState.Failed: icon = StatusIcon.Failed; color = Theme.RedText; break;
                default: icon = StatusIcon.Waiting; color = Theme.TextSecondary; break;
            }
            Icons.Status(g, new RectangleF(Px(16), (Height - s) / 2f, s, s), icon, _angle, false);
            int x = Px(16) + Px(20) + Px(12);
            int w = Width - x - Px(16);
            int titleH = Theme.Body.Height;
            int statusH = Theme.Caption.Height;
            int top = (Height - titleH - statusH - Px(2)) / 2;
            DrawText(g, _title, Theme.Body, new Rectangle(x, top, w, titleH), Theme.Text, OneLine);
            DrawText(g, _status ?? "", Theme.Caption, new Rectangle(x, top + titleH + Px(2), w, statusH), color, OneLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Ligne compacte du détail (36 px) : nom, précision grise, lien bleu à droite.</summary>
    class DetailRow : Part
    {
        readonly string _name, _text, _link;
        readonly Color _textColor;
        readonly Action _action;
        bool _hover;

        public DetailRow(string name, string text, Color textColor, string link, Action action)
        {
            _name = name ?? "";
            _text = text ?? "";
            _textColor = textColor;
            _link = link;
            _action = action;
            Height = Px(36);
            if (action != null) Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            if (_action != null) { _hover = true; Fill = Theme.RowHover; Invalidate(); }
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Fill = Color.Empty;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_action != null && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) _action();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int pad = Px(14);
            int gap = Px(10);
            int right = Width - pad;

            if (!string.IsNullOrEmpty(_link))
            {
                int lw = Measure(_link, Theme.Caption).Width;
                Color color = _hover ? Theme.LinkHover : Theme.Link;
                var r = new Rectangle(right - lw, 0, lw, Height);
                DrawText(g, _link, Theme.Caption, r, color, OneLine);
                if (_hover)
                {
                    int y = Height / 2 + Theme.Caption.Height / 2 - 1;
                    using (var pen = new Pen(color)) g.DrawLine(pen, r.X, y, r.Right - 1, y);
                }
                right = r.Left - gap;
            }

            int available = right - pad;
            int nameMax = (int)((Width - 2 * pad) * 0.52f);
            int nameW = Math.Min(Math.Min(Measure(_name, Theme.Body).Width + 1, nameMax), available);
            DrawText(g, _name, Theme.Body, new Rectangle(pad, 0, nameW, Height), Theme.Text, OneLine);
            int tx = pad + nameW + gap;
            if (right - tx > Px(10))
                DrawText(g, _text, Theme.Caption, new Rectangle(tx, 0, right - tx, Height), _textColor, OneLine);
        }
    }

    /// <summary>Ligne « Modèle / Windows / Analyse » de la carte d'infos du détail.</summary>
    class KeyValueRow : Part
    {
        readonly string _key, _value;

        public KeyValueRow(string key, string value)
        {
            _key = key;
            _value = value ?? "";
            Height = Px(36);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int pad = Px(14);
            DrawText(e.Graphics, _key, Theme.Caption, new Rectangle(pad, 0, Px(72), Height), Theme.TextSecondary, OneLine);
            int x = pad + Px(72) + Px(12);
            DrawText(e.Graphics, _value, Theme.Body, new Rectangle(x, 0, Width - x - pad, Height), Theme.Text, OneLine);
        }
    }

    /// <summary>Titre de section du détail : « Applications  25 à mettre à jour ».</summary>
    class SectionTitle : Part
    {
        readonly string _title, _count;

        public SectionTitle(string title, string count)
        {
            _title = title;
            _count = count;
            Height = Theme.Section.Height + Px(2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Size t = Measure(_title, Theme.Section);
            DrawText(g, _title, Theme.Section, new Rectangle(0, 0, t.Width + 1, Height), Theme.Text, TextFormatFlags.Bottom | TextFormatFlags.SingleLine);
            if (!string.IsNullOrEmpty(_count))
            {
                int x = t.Width + Px(8);
                DrawText(g, _count, Theme.Caption, new Rectangle(x, 0, Width - x, Height - Px(2)), Theme.TextSecondary,
                         TextFormatFlags.Bottom | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>En-tête orangé de la carte « N choses à faire toi-même ».</summary>
    class TodoHeader : Part, IMeasurable
    {
        readonly string _title, _subtitle;

        public TodoHeader(string title, string subtitle)
        {
            _title = title;
            _subtitle = subtitle;
            Fill = Theme.OrangeLight;
        }

        int TextX { get { return Px(16) + Px(20) + Px(12); } }

        public int MeasureHeight(int width)
        {
            return Px(14) + Theme.ButtonFont.Height + Px(2) + MeasureWrapped(_subtitle, Theme.Caption, width - TextX - Px(16)) + Px(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(20);
            Icons.Status(g, new RectangleF(Px(16), Px(14), s, s), StatusIcon.Todo, 0, false);
            int w = Width - TextX - Px(16);
            DrawText(g, _title, Theme.ButtonFont, new Rectangle(TextX, Px(14), w, Theme.ButtonFont.Height), Theme.Text, OneLine);
            int y = Px(14) + Theme.ButtonFont.Height + Px(2);
            DrawText(g, _subtitle, Theme.Caption, new Rectangle(TextX, y, w, Height - y), Theme.TextSecondary, Wrapped);
        }
    }

    // ───────────────────────────── Barre de défilement fine ─────────────────────────────

    /// <summary>Barre de défilement fine (6 px, sans flèches) posée par-dessus la marge droite.</summary>
    class ThinScrollBar : Control
    {
        readonly VBox _target;
        bool _drag, _hover;
        int _dragY, _dragScroll;

        public ThinScrollBar(VBox target)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _target = target;
            Visible = false;
        }

        public void UpdateBar()
        {
            bool show = _target.MaxScroll > 0;
            if (Visible != show) Visible = show;
            Invalidate();
        }

        int Track { get { return Height - Theme.Px(8); } }

        RectangleF Thumb()
        {
            float content = Math.Max(1, _target.ContentHeight);
            float thumb = Math.Max(Theme.Px(32), Track * _target.ClientSize.Height / content);
            float pos = _target.MaxScroll == 0 ? 0 : (Track - thumb) * _target.ScrollY / (float)_target.MaxScroll;
            float w = Theme.Px(_hover || _drag ? 8 : 6);
            return new RectangleF(Width - w - Theme.Px(2), Theme.Px(4) + pos, w, thumb);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            RectangleF thumb = Thumb();
            if (!thumb.Contains(e.Location))
            {
                // Clic sur la piste : saute à cet endroit.
                float ratio = (e.Y - Theme.Px(4) - thumb.Height / 2) / Math.Max(1f, Track - thumb.Height);
                _target.ScrollY = (int)(ratio * _target.MaxScroll);
            }
            _drag = true;
            _dragY = e.Y;
            _dragScroll = _target.ScrollY;
            Capture = true;
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag)
            {
                float range = Math.Max(1f, Track - Thumb().Height);
                _target.ScrollY = _dragScroll + (int)((e.Y - _dragY) * _target.MaxScroll / range);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.WindowBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF t = Thumb();
            using (GraphicsPath path = Theme.RoundRect(t, t.Width / 2))
            using (var b = new SolidBrush(_drag || _hover ? Theme.TextSecondary : Theme.Waiting))
                g.FillPath(b, path);
        }
    }
}
