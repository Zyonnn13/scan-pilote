using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ScanPilotes.Services;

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

        /// <summary>Au clavier (Tab), fait défiler l'écran pour que le contrôle qui reçoit le focus soit visible.</summary>
        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            for (Control p = Parent; p != null; p = p.Parent)
            {
                var box = p as VBox;
                if (box != null && box.Scrollable)
                {
                    box.ScrollIntoView(this);
                    break;
                }
            }
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        /// <summary>Contour de focus clavier (2 px), visible seulement quand on navigue au clavier.</summary>
        protected void DrawFocus(Graphics g, RectangleF r, float radius)
        {
            if (!Focused || !ShowFocusCues) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(r, radius))
            using (var p = new Pen(Theme.Focus, Px(2)))
                g.DrawPath(p, path);
            g.SmoothingMode = old;
        }

        /// <summary>Rend le contrôle utilisable au clavier (Tab, puis Entrée ou Espace).</summary>
        protected void MakeFocusable()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (TabStop && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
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

        /// <summary>Fait défiler pour que le contrôle (même placé dans une carte) soit visible.</summary>
        public void ScrollIntoView(Control c)
        {
            if (!IsHandleCreated || !c.IsHandleCreated) return;
            int top = PointToClient(c.PointToScreen(Point.Empty)).Y + _scroll;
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
            AccessibleRole = AccessibleRole.StaticText;
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value;
                AccessibleName = value;
            }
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
            Height = Px(kind == ButtonKind.Secondary ? 32 : 40);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = text;
        }

        public int PreferredWidth(int available)
        {
            if (_kind != ButtonKind.Secondary) return Math.Min(available, Math.Max(Px(140), Measure(Text, Font).Width + Px(48)));
            return Math.Min(available, Measure(Text, Font).Width + Px(32) + 2);
        }

        public bool AlignLeft { get { return LeftAligned; } }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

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
                fill = !Enabled ? Theme.RowHover : _down ? Theme.SecondaryPressed : _hover ? Theme.SecondaryHover : Theme.Surface;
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

    /// <summary>Lien bleu (« Voir le détail », « ← Retour »), utilisable à la souris et au clavier.</summary>
    class LinkButton : Part, IFixedWidth
    {
        readonly Action _action;
        readonly bool _backArrow;
        bool _hover, _down;

        public LinkButton(string text, Action action, bool backArrow)
        {
            MakeFocusable();
            Cursor = Cursors.Hand;
            Text = text;
            Font = Theme.Body;
            _action = action;
            _backArrow = backArrow;
            Height = Px(32);
            AccessibleRole = AccessibleRole.Link;
            AccessibleName = text;
        }

        int ArrowWidth { get { return _backArrow ? Px(16) + Px(6) : 0; } }

        public int PreferredWidth(int available)
        {
            return Math.Min(available, Measure(Text, Font).Width + ArrowWidth + Px(8));
        }

        public bool AlignLeft { get { return _backArrow; } }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (_action != null) _action();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color color = _down ? Theme.LinkPressed : _hover ? Theme.LinkHover : Theme.Link;
            int x = Px(4);
            if (_backArrow)
            {
                float s = Px(16);
                Icons.Outline(g, new RectangleF(x, (Height - s) / 2f, s, s), OutlineIcon.Back, color, 2.25f);
                x += ArrowWidth;
            }
            int w = Measure(Text, Font).Width;
            DrawText(g, Text, Font, new Rectangle(x, 0, w + 1, Height), color, OneLine);
            if (_hover)
            {
                int y = Height / 2 + Font.Height / 2 - 1;
                using (var pen = new Pen(color)) g.DrawLine(pen, x, y, x + w, y);
            }
            DrawFocus(g, new RectangleF(1, 1, Width - 2, Height - 2), Px(4));
        }
    }

    /// <summary>Range ses enfants côte à côte (liens « Plus tard   Voir le détail »).</summary>
    class HBox : Panel, IMeasurable
    {
        readonly int _gap;
        public bool LeftAligned, RightAligned;

        public HBox(int gap)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Margin = Padding.Empty;
            _gap = gap;
        }

        public int MeasureHeight(int width)
        {
            int h = 0;
            foreach (Control c in Controls) h = Math.Max(h, c.Height);
            return h;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            var widths = new List<int>();
            int total = 0;
            foreach (Control c in Controls)
            {
                var f = c as IFixedWidth;
                int w = f != null ? f.PreferredWidth(Width) : c.Width;
                widths.Add(w);
                total += w;
            }
            total += _gap * Math.Max(0, widths.Count - 1);
            int x = LeftAligned ? 0 : RightAligned ? Math.Max(0, Width - total) : Math.Max(0, (Width - total) / 2);
            int i = 0;
            foreach (Control c in Controls)
            {
                c.SetBounds(x, (Height - c.Height) / 2, widths[i], c.Height);
                x += widths[i] + _gap;
                i++;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }
    }

    /// <summary>Case à cocher (« Me prévenir chaque semaine… »), utilisable au clavier.</summary>
    class ToggleRow : Part, IMeasurable, IFixedWidth
    {
        readonly Action<bool> _changed;
        bool _checked, _hover;
        /// <summary>Icône de l'appli à côté de la case (liste « Choisir »). Peut être null.</summary>
        public UpdateItem IconItem;

        public ToggleRow(string text, bool isChecked, Action<bool> changed)
        {
            MakeFocusable();
            Cursor = Cursors.Hand;
            Text = text;
            Font = Theme.Caption;
            _checked = isChecked;
            _changed = changed;
            AccessibleRole = AccessibleRole.CheckButton;
            AccessibleName = text;
        }

        public bool Checked { get { return _checked; } }

        int Box { get { return Px(18); } }
        int IconSize { get { return Px(20); } }
        int TextX { get { return Box + Px(10) + (IconItem != null ? IconSize + Px(8) : 0); } }

        public int PreferredWidth(int available)
        {
            return Math.Min(available, TextX + Measure(Text, Font).Width + Px(6));
        }

        public bool AlignLeft { get { return true; } }

        public int MeasureHeight(int width)
        {
            return Math.Max(Box, MeasureWrapped(Text, Font, width - TextX)) + Px(8);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ToggleAccessible(this);
        }

        class ToggleAccessible : ControlAccessibleObject
        {
            readonly ToggleRow _owner;
            public ToggleAccessible(ToggleRow owner) : base(owner) { _owner = owner; }
            public override AccessibleStates State
            {
                get { return base.State | (_owner._checked ? AccessibleStates.Checked : AccessibleStates.None); }
            }
            public override string DefaultAction { get { return L.T(_owner._checked ? "Décocher" : "Cocher"); } }
            public override void DoDefaultAction() { _owner.Toggle(); }
        }

        void Toggle()
        {
            _checked = !_checked;
            Invalidate();
            if (_changed != null) _changed(_checked);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Toggle();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new RectangleF(0.5f, Px(4) + 0.5f, Box - 1, Box - 1);
            using (GraphicsPath path = Theme.RoundRect(box, Px(4)))
            {
                if (_checked)
                {
                    using (var b = new SolidBrush(_hover ? Theme.AccentHover : Theme.Accent)) g.FillPath(b, path);
                    GraphicsState state = g.Save();
                    g.TranslateTransform(box.X, box.Y);
                    float k = box.Width / 24f;
                    g.ScaleTransform(k, k);
                    using (var pen = new Pen(Theme.OnAccent, 2.6f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new[] { new PointF(6, 12.5f), new PointF(10.2f, 16.7f), new PointF(18.5f, 8) });
                    }
                    g.Restore(state);
                }
                else
                {
                    using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                    // Contour assez foncé pour qu'on voie la case (contraste d'au moins 3:1 avec le fond).
                    using (var p = new Pen(_hover ? Theme.Text : Theme.Neutral, Math.Max(1f, Theme.Scale))) g.DrawPath(p, path);
                }
            }
            if (IconItem != null)
                AppIcons.Draw(g, new RectangleF(Box + Px(10), Px(4) + (Box - IconSize) / 2f, IconSize, IconSize), IconItem);
            DrawText(g, Text, Font, new Rectangle(TextX, Px(4) + (Box - Font.Height) / 2, Width - TextX, Height), Theme.TextSecondary, Wrapped);
            DrawFocus(g, RectangleF.Inflate(box, Px(2), Px(2)), Px(6));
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
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = L.T(kind == HeaderBadge.Success ? "À jour" : kind == HeaderBadge.Failure ? "Échec" : "Mises à jour à faire");
        }

        public int PreferredWidth(int available) { return _size; }
        public bool AlignLeft { get { return true; } }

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

    enum StepState { Upcoming, Current, Done }

    /// <summary>
    /// Barre de gauche : nom de l'app, les 4 étapes (Analyse → Résultat → Installation → Terminé)
    /// avec celle en cours en couleur, et des liens en bas.
    /// </summary>
    class StepSidebar : Panel
    {
        static string[] _appSteps;
        public static string[] AppSteps
        {
            get { return _appSteps ?? (_appSteps = new[] { L.T("Analyse"), L.T("Résultat"), L.T("Installation"), L.T("Terminé") }); }
        }
        static readonly OutlineIcon[] AppStepIcons = { OutlineIcon.Magnifier, OutlineIcon.List, OutlineIcon.Download, OutlineIcon.Check };
        readonly SidebarTitle _title = new SidebarTitle();
        PcLabel _pc;
        readonly StepItem[] _items;
        readonly List<Control> _links = new List<Control>();

        public StepSidebar() : this(AppSteps) { }

        public StepSidebar(string[] names)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Étapes";
            _items = new StepItem[names.Length];
            for (int i = 0; i < names.Length; i++)
                _items[i] = new StepItem(i + 1, names[i], names == AppSteps ? AppStepIcons[i] : (OutlineIcon?)null);
            SuspendLayout();
            Controls.Add(_title);
            foreach (StepItem item in _items) Controls.Add(item);
            ResumeLayout(false);
        }

        /// <summary>Étape en cours (0 = Analyse … 3 = Terminé), -1 pour n'en montrer aucune.</summary>
        public void SetStep(int current)
        {
            for (int i = 0; i < _items.Length; i++)
                _items[i].State = current < 0 ? StepState.Upcoming
                                : i < current ? StepState.Done : i == current ? StepState.Current : StepState.Upcoming;
        }

        /// <summary>Nom du PC, affiché tout en bas (null pour le masquer).</summary>
        public void SetPcName(string name)
        {
            if (_pc != null && name != null && _pc.Text == name) return;
            if (_pc != null)
            {
                Controls.Remove(_pc);
                _pc.Dispose();
                _pc = null;
            }
            if (!string.IsNullOrWhiteSpace(name))
            {
                _pc = new PcLabel(name);
                Controls.Add(_pc);
            }
            PerformLayout();
            Invalidate(true);
        }

        /// <summary>Liens en bas de la barre (« Voir le détail »…), du haut vers le bas.</summary>
        public void SetLinks(params Control[] links)
        {
            foreach (Control c in _links)
            {
                Controls.Remove(c);
                c.Dispose();
            }
            _links.Clear();
            foreach (Control c in links)
                if (c != null)
                {
                    _links.Add(c);
                    Controls.Add(c);
                }
            PerformLayout();
            Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int pad = Theme.Px(20), w = Math.Max(10, Width - 2 * pad);
            _title.SetBounds(pad, Theme.Px(22), w, Theme.Px(28));
            int y = Theme.Px(80);
            foreach (StepItem item in _items)
            {
                item.SetBounds(pad, y, w, Theme.Px(40));
                y += Theme.Px(44);
            }
            int bottom = Height - Theme.Px(18);
            if (_pc != null)
            {
                _pc.SetBounds(pad, bottom - _pc.Height, w, _pc.Height);
                bottom -= _pc.Height + Theme.Px(12);
            }
            for (int i = _links.Count - 1; i >= 0; i--)
            {
                Control c = _links[i];
                var f = c as IFixedWidth;
                int cw = f != null ? Math.Min(w, f.PreferredWidth(w)) : w;
                c.SetBounds(pad, bottom - c.Height, cw, c.Height);
                bottom -= c.Height + Theme.Px(2);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Surface);
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }

    class SidebarTitle : Part
    {
        public SidebarTitle()
        {
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = "Scan Pilotes";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int icon = Px(26);
            Icons.AppIcon(g, new RectangleF(0, (Height - icon) / 2f, icon, icon));
            TextRenderer.DrawText(g, "Scan Pilotes", Theme.Section, new Rectangle(icon + Px(10), 0, Width - icon - Px(10), Height),
                                  Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>Une étape de la barre de gauche : pastille numérotée (ou coche) et nom.</summary>
    class StepItem : Part
    {
        readonly int _number;
        readonly string _name;
        readonly OutlineIcon? _icon;
        StepState _state;

        public StepItem(int number, string name, OutlineIcon? icon)
        {
            _number = number;
            _name = name;
            _icon = icon;
            AccessibleRole = AccessibleRole.StaticText;
            UpdateAccessibleName();
        }

        public StepState State
        {
            get { return _state; }
            set
            {
                if (_state == value) return;
                _state = value;
                UpdateAccessibleName();
                Invalidate();
            }
        }

        void UpdateAccessibleName()
        {
            AccessibleName = L.F("Étape {0} : {1}", _number, _name) + (_state == StepState.Done ? L.T(", terminée")
                           : _state == StepState.Current ? L.T(", en cours") : "");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Px(26);
            var dot = new RectangleF(1, (Height - d) / 2f, d - 2, d - 2);
            Color text;
            if (_state == StepState.Current)
            {
                using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, dot);
                if (_icon.HasValue) Icons.Outline(g, RectangleF.Inflate(dot, -dot.Width * 0.22f, -dot.Height * 0.22f), _icon.Value, Theme.OnAccent, 2.3f);
                else TextRenderer.DrawText(g, _number.ToString(), Theme.ItemTitle, Rectangle.Round(dot), Theme.OnAccent,
                                           TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                text = Theme.Text;
            }
            else if (_state == StepState.Done)
            {
                using (var p = new Pen(Theme.GreenText, Math.Max(1.5f, Px(2)))) g.DrawEllipse(p, dot);
                float k = dot.Width / 24f;
                using (var p = new Pen(Theme.GreenText, Math.Max(2f, 2.4f * k)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new[]
                    {
                        new PointF(dot.X + 7 * k, dot.Y + 12.5f * k), new PointF(dot.X + 10.5f * k, dot.Y + 16 * k),
                        new PointF(dot.X + 17.5f * k, dot.Y + 8.5f * k),
                    });
                }
                text = Theme.GreenText;
            }
            else
            {
                using (var p = new Pen(Theme.Neutral, Math.Max(1.5f, Px(1.5f)))) g.DrawEllipse(p, dot);
                if (_icon.HasValue) Icons.Outline(g, RectangleF.Inflate(dot, -dot.Width * 0.24f, -dot.Height * 0.24f), _icon.Value, Theme.TextSecondary, 2.1f);
                else TextRenderer.DrawText(g, _number.ToString(), Theme.Body, Rectangle.Round(dot), Theme.TextSecondary,
                                           TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                text = Theme.TextSecondary;
            }
            TextRenderer.DrawText(g, _name, _state == StepState.Current ? Theme.ItemTitle : Theme.Body,
                                  new Rectangle(d + Px(12), 0, Width - d - Px(12), Height), text,
                                  TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>Dessin du tutoriel, dans une carte aux coins arrondis.</summary>
    class TutorialImage : Part, IFixedWidth, IMeasurable
    {
        readonly Image _image;

        public TutorialImage(Image image, string description)
        {
            _image = image;
            Height = Px(300);
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = description;
        }

        public int PreferredWidth(int available) { return Math.Min(available, Px(380)); }

        public int MeasureHeight(int width)
        {
            return _image == null ? Px(300) : width * _image.Height / _image.Width;
        }

        public bool AlignLeft { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(r, Px(12)))
            {
                if (_image != null)
                {
                    g.SetClip(path);
                    g.DrawImage(_image, r);
                    g.ResetClip();
                }
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _image != null) _image.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Points d'avancement du tutoriel (étape en cours plus longue et en couleur).</summary>
    class StepDots : Part, IFixedWidth
    {
        readonly int _count, _current;

        public StepDots(int count, int current)
        {
            _count = count;
            _current = current;
            Height = Px(8);
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = L.F("Étape {0} sur {1}", current + 1, count);
        }

        int Dot { get { return Px(8); } }
        int Long { get { return Px(24); } }
        int Space { get { return Px(8); } }

        public int PreferredWidth(int available) { return (_count - 1) * (Dot + Space) + Long; }
        public bool AlignLeft { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int x = 0;
            for (int i = 0; i < _count; i++)
            {
                int w = i == _current ? Long : Dot;
                using (var b = new SolidBrush(i == _current ? Theme.Accent : Theme.Waiting))
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(x, 0, w, Dot), Dot / 2f))
                    g.FillPath(b, path);
                x += w + Space;
            }
        }
    }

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
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = text;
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
            AccessibleRole = action != null ? AccessibleRole.Link : AccessibleRole.StaticText;
            AccessibleName = text + (link != null ? " " + link : "");
            if (action != null)
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_action != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                _action();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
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
                DrawFocus(g, RectangleF.Inflate(_linkRect, Px(2), 0), Px(3));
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
        /// <summary>Compte des problèmes (rouge, « N problème(s) ») au lieu de choses à faire (orange).</summary>
        public bool Problems;
        /// <summary>Texte, couleur et icône imposés (tuiles du bilan de fin) au lieu du compte.</summary>
        public string Value;
        public Color ValueColor;
        public StatusIcon Status;
        /// <summary>Clic sur la tuile (ouvre la liste correspondante) ; null : pas cliquable.</summary>
        public Action Click;
    }

    /// <summary>Les tuiles du résumé : Windows / Pilotes / Applications / Sécurité.</summary>
    class TileRow : Part, IMeasurable
    {
        static string ValueText(TileInfo t)
        {
            if (!t.Problems) return L.F("{0} à faire", t.Count);
            return L.Plural(t.Count, "problème", "problèmes");
        }

        readonly TileInfo[] _tiles;
        int _hover = -1;

        public TileRow(params TileInfo[] tiles)
        {
            _tiles = tiles;
            AccessibleRole = AccessibleRole.StaticText;
            var parts = new List<string>();
            foreach (TileInfo t in tiles)
                parts.Add(L.F("{0} : {1}", t.Label, t.Value != null ? t.Value
                          : !t.Checked ? L.T("non vérifié") : t.Count == 0 ? L.T(t.Problems ? "aucun problème" : "à jour") : ValueText(t)));
            AccessibleName = string.Join(" ; ", parts);
        }

        float TileWidth { get { return (Width - Px(8) * (_tiles.Length - 1)) / (float)_tiles.Length; } }

        int TileAt(Point p)
        {
            if (p.Y < 0 || p.Y >= Height) return -1;
            float w = TileWidth, gap = Px(8);
            for (int i = 0; i < _tiles.Length; i++)
            {
                float x = i * (w + gap);
                if (p.X >= x && p.X < x + w) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = TileAt(e.Location);
            if (i >= 0 && _tiles[i].Click == null) i = -1;
            if (i != _hover)
            {
                _hover = i;
                Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = TileAt(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0 && _tiles[i].Click != null) _tiles[i].Click();
        }

        // Au clavier : Tab arrive sur les tuiles, les flèches passent de l'une à l'autre, Entrée ouvre.
        int _focus = -1;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Array.Exists(_tiles, t => t.Click != null) && !TabStop) MakeFocusable();
        }

        int NextClickable(int from, int step)
        {
            for (int i = from + step; i >= 0 && i < _tiles.Length; i += step)
                if (_tiles[i].Click != null) return i;
            return from;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            if (_focus < 0) _focus = NextClickable(-1, 1);
            AnnounceFocus();
            base.OnGotFocus(e);
        }

        void AnnounceFocus()
        {
            if (_focus < 0 || _focus >= _tiles.Length) return;
            TileInfo t = _tiles[_focus];
            AccessibleName = L.F("{0} : {1}. Entrée pour voir la liste, flèches pour changer de tuile.", t.Label,
                                 t.Value ?? (!t.Checked ? L.T("non vérifié") : t.Count == 0 ? L.T("à jour") : ValueText(t)));
            AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                _focus = NextClickable(_focus, e.KeyCode == Keys.Left ? -1 : 1);
                AnnounceFocus();
                Invalidate();
                e.Handled = true;
                return;
            }
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && _focus >= 0 && _tiles[_focus].Click != null)
            {
                e.Handled = true;
                _tiles[_focus].Click();
                return;
            }
            base.OnKeyDown(e);
        }

        public int MeasureHeight(int width)
        {
            return Px(12) + Px(20) + Px(10) + Math.Max(Px(16), Theme.ButtonFont.Height) + Px(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int gap = Px(8);
            float w = TileWidth;
            for (int i = 0; i < _tiles.Length; i++)
            {
                TileInfo t = _tiles[i];
                float x = i * (w + gap);
                bool hover = i == _hover;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(x + 0.5f, 0.5f, w - 1, Height - 1), Px(8)))
                {
                    using (var b = new SolidBrush(hover ? Theme.SecondaryHover : Theme.Surface)) g.FillPath(b, path);
                    using (var p = new Pen(hover ? Theme.SecondaryHoverBorder : Theme.Border)) g.DrawPath(p, path);
                }
                if (t.Click != null)
                {
                    // Petite flèche « › » : la tuile s'ouvre.
                    float a = Px(5), cx = x + w - Px(14), cy = Px(12) + Px(10);
                    using (var p = new Pen(hover ? Theme.Link : Theme.TextSecondary, Math.Max(1.2f, Px(1.5f))))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLines(p, new[] { new PointF(cx - a / 2, cy - a), new PointF(cx + a / 2, cy), new PointF(cx - a / 2, cy + a) });
                    }
                }

                float pad = Px(12);
                float icon = Px(20);
                Icons.Outline(g, new RectangleF(x + pad, pad, icon, icon), t.Icon, Theme.TextSecondary, 1.8f);
                int labelX = (int)(x + pad + icon + Px(8));
                DrawText(g, t.Label, Theme.Caption, new Rectangle(labelX, (int)pad, (int)(x + w - pad) - labelX - (t.Click != null ? Px(10) : 0), (int)icon),
                         Theme.TextSecondary, OneLine);

                string value;
                Color color;
                StatusIcon status;
                if (t.Value != null) { value = t.Value; color = t.ValueColor; status = t.Status; }
                else if (!t.Checked) { value = L.T("Non vérifié"); color = Theme.TextSecondary; status = StatusIcon.NotChecked; }
                else if (t.Count == 0) { value = t.Problems ? "OK" : L.T("À jour"); color = Theme.GreenText; status = StatusIcon.Done; }
                else if (t.Problems) { value = ValueText(t); color = Theme.RedText; status = StatusIcon.Failed; }
                else { value = ValueText(t); color = Theme.OrangeText; status = StatusIcon.Todo; }

                int lineY = (int)(pad + icon + Px(10));
                int lineH = Math.Max(Px(16), Theme.ButtonFont.Height);
                float badge = Px(16);
                Icons.Status(g, new RectangleF(x + pad, lineY + (lineH - badge) / 2f, badge, badge), status, 0, true);
                int valueX = status == StatusIcon.None ? (int)(x + pad) : (int)(x + pad + badge + Px(6));
                DrawText(g, value, Theme.ButtonFont, new Rectangle(valueX, lineY, (int)(x + w - pad) - valueX + Px(4), lineH), color, OneLine);
                if (i == _focus) DrawFocus(g, new RectangleF(x + Px(2), Px(2), w - Px(4), Height - Px(4)), Px(6));
            }
        }
    }

    // ───────────────────────────── Lignes de cartes ─────────────────────────────

    /// <summary>Ligne d'étape de l'analyse (48 px) : état, nom, texte d'état à droite.</summary>
    class StepRow : Part
    {
        readonly string _label;
        readonly Timer _timer;
        ItemState _state;
        string _status;   // traduit une seule fois par changement d'état (pas à chaque image de l'animation)
        float _angle;

        public StepRow(string label)
        {
            _label = label;
            Height = Px(48);
            AccessibleRole = AccessibleRole.ListItem;
            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { _angle = (_angle + 9.8f) % 360; Invalidate(); };
            State = ItemState.Waiting;
        }

        public ItemState State
        {
            set
            {
                _state = value;
                if (value == ItemState.Running) _timer.Start();
                else _timer.Stop();
                _status = L.T(value == ItemState.Running ? "En cours…" : value == ItemState.Done ? "Terminé"
                              : value == ItemState.Failed ? "Non vérifié" : "En attente");
                AccessibleName = L.F("{0} : {1}", _label, L.T(value == ItemState.Running ? "en cours" : value == ItemState.Done ? "terminé"
                                                 : value == ItemState.Failed ? "non vérifié" : "en attente"));
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Px(20);
            string status = _status;
            StatusIcon icon;
            Color color;
            switch (_state)
            {
                case ItemState.Running: icon = StatusIcon.Running; color = Theme.Link; break;
                case ItemState.Done: icon = StatusIcon.Done; color = Theme.GreenText; break;
                case ItemState.Failed: icon = StatusIcon.NotChecked; color = Theme.TextSecondary; break;
                default: icon = StatusIcon.Waiting; color = Theme.TextSecondary; break;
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
        readonly UpdateItem _item;
        readonly Timer _timer;
        ItemState _state = ItemState.Waiting;
        string _status = L.T("En attente");
        float _angle;

        public InstallRow(string title) : this(title, null) { }

        /// <param name="item">Pour afficher l'icône de l'appli (ou du type de mise à jour). Peut être null.</param>
        public InstallRow(string title, UpdateItem item)
        {
            _title = title ?? "";
            _item = item;
            Height = Px(52);
            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { _angle = (_angle + 9.8f) % 360; Invalidate(); };
        }

        public void SetState(ItemState state, string status)
        {
            _state = state;
            _status = status;
            AccessibleRole = AccessibleRole.ListItem;
            AccessibleName = _title + " : " + status;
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
            if (_item != null)
            {
                float a = Px(24);
                AppIcons.Draw(g, new RectangleF(x, (Height - a) / 2f, a, a), _item);
                x += (int)a + Px(12);
            }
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
            AccessibleName = _name + (_text.Length > 0 ? ", " + _text : "") + (link != null ? ", " + link : "");
            AccessibleRole = action != null ? AccessibleRole.Link : AccessibleRole.ListItem;
            if (action != null)
            {
                Cursor = Cursors.Hand;
                MakeFocusable();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (_action != null) _action();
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int pad = Px(14);
            int gap = Px(10);
            int right = Width - pad;
            DrawFocus(g, new RectangleF(Px(3), Px(3), Width - Px(6), Height - Px(6)), Px(4));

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
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = key + " : " + _value;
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
        public string Title { get { return _title; } }

        public SectionTitle(string title, string count)
        {
            _title = title;
            _count = count;
            Height = Theme.Section.Height + Px(2);
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = title + (string.IsNullOrEmpty(count) ? "" : ", " + count);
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
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = title + ". " + subtitle;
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
