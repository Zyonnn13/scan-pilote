using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ScanPilotes.Services;
using U = ScanPilotes.Ui;
using GdiGraphics = System.Drawing.Graphics;
using GdiRect = System.Drawing.RectangleF;
using WpfText = System.Windows.Controls.TextBlock;

namespace ScanPilotes.Wpf
{
    // ───────────────────────────── Icônes dessinées (repris de l'app WinForms) ─────────────────────────────

    /// <summary>
    /// Une icône dessinée par les fonctions de dessin de l'app (Icons.Outline, Status, Badge…),
    /// rendue à la taille exacte des pixels de l'écran : nette à 100 %, 150 %, 200 %…
    /// </summary>
    class GdiIcon : FrameworkElement
    {
        Action<GdiGraphics, GdiRect> _draw;
        BitmapSource _cache;

        public GdiIcon(double size, Action<GdiGraphics, GdiRect> draw)
        {
            Width = size;
            Height = size;
            _draw = draw;
            SnapsToDevicePixels = true;
        }

        public void SetDrawing(Action<GdiGraphics, GdiRect> draw)
        {
            _draw = draw;
            _cache = null;
            InvalidateVisual();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            _cache = null;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_draw == null || ActualWidth <= 0 || ActualHeight <= 0) return;
            if (_cache == null) _cache = Render(this, ActualWidth, ActualHeight, _draw);
            if (_cache != null) dc.DrawImage(_cache, new Rect(0, 0, ActualWidth, ActualHeight));
        }

        public static BitmapSource Render(Visual v, double width, double height, Action<GdiGraphics, GdiRect> draw)
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(v);
            int w = Math.Max(1, (int)Math.Round(width * dpi.DpiScaleX)), h = Math.Max(1, (int)Math.Round(height * dpi.DpiScaleY));
            try
            {
                using (var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (GdiGraphics g = GdiGraphics.FromImage(bmp))
                    {
                        g.Clear(System.Drawing.Color.Transparent);
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        draw(g, new GdiRect(0, 0, w, h));
                    }
                    System.Drawing.Imaging.BitmapData data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h),
                        System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    try
                    {
                        BitmapSource src = BitmapSource.Create(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32, null,
                                                               data.Scan0, data.Stride * h, data.Stride);
                        src.Freeze();
                        return src;
                    }
                    finally
                    {
                        bmp.UnlockBits(data);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public static GdiIcon Outline(double size, U.OutlineIcon icon, Color color, float stroke)
        {
            System.Drawing.Color c = Theme.D(color);
            return new GdiIcon(size, (g, r) => U.Icons.Outline(g, r, icon, c, stroke));
        }

        public static GdiIcon Status(double size, U.StatusIcon status, bool small)
        {
            return new GdiIcon(size, (g, r) => U.Icons.Status(g, r, status, 0, small));
        }

        public static GdiIcon App(double size, UpdateItem item)
        {
            return new GdiIcon(size, (g, r) =>
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                U.AppIcons.Draw(g, r, item);
            });
        }
    }

    /// <summary>Élément sans contrôle WPF propre, mais lu par le lecteur d'écran (nom et rôle).</summary>
    class Peer : FrameworkElementAutomationPeer
    {
        readonly AutomationControlType _type;

        public Peer(FrameworkElement owner, AutomationControlType type) : base(owner)
        {
            _type = type;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() { return _type; }
        protected override string GetClassNameCore() { return Owner.GetType().Name; }
        protected override bool IsContentElementCore() { return true; }
        protected override bool IsControlElementCore() { return true; }
    }

    // ───────────────────────────── Mise en page ─────────────────────────────

    /// <summary>Empile ses enfants de haut en bas (l'écart avant un enfant : sa marge du haut, posée par Gap()).</summary>
    class VBox : StackPanel
    {
        public VBox Controls { get { return this; } }

        public void Add(UIElement child)
        {
            if (child != null) Children.Add(child);
        }

        /// <summary>Marges intérieures (comme le Padding des écrans WinForms).</summary>
        public Thickness Padding
        {
            get { return Margin; }
            set { Margin = value; }
        }
    }

    /// <summary>Range ses enfants côte à côte, centrés verticalement, avec un écart fixe.</summary>
    class HBox : StackPanel
    {
        public HBox Controls { get { return this; } }

        readonly double _gap;

        public HBox(double gap)
        {
            Orientation = Orientation.Horizontal;
            HorizontalAlignment = HorizontalAlignment.Center;
            _gap = gap;
        }

        public bool LeftAligned { set { if (value) HorizontalAlignment = HorizontalAlignment.Left; } }
        public bool RightAligned { set { if (value) HorizontalAlignment = HorizontalAlignment.Right; } }

        public void Add(UIElement child)
        {
            if (child == null) return;
            var fe = child as FrameworkElement;
            if (fe != null)
            {
                fe.VerticalAlignment = VerticalAlignment.Center;
                if (Children.Count > 0) fe.Margin = new Thickness(_gap, fe.Margin.Top, fe.Margin.Right, fe.Margin.Bottom);
            }
            Children.Add(child);
        }
    }

    /// <summary>Carte blanche à coins arrondis : ses enfants sont des lignes séparées par un trait fin.</summary>
    class CardBox : Border
    {
        public CardBox Controls { get { return this; } }

        readonly StackPanel _rows = new StackPanel();

        public CardBox()
        {
            CornerRadius = new CornerRadius(8);
            Background = Theme.B(Theme.Surface);
            BorderBrush = Theme.B(Theme.Border);
            BorderThickness = new Thickness(1);
            Child = _rows;
            SnapsToDevicePixels = true;
        }

        public int Count { get { return _rows.Children.Count; } }

        public void Add(UIElement row)
        {
            if (row == null) return;
            if (_rows.Children.Count > 0)
                _rows.Children.Add(new Rectangle { Height = 1, Fill = Theme.B(Theme.Separator), Margin = new Thickness(1, 0, 1, 0) });
            _rows.Children.Add(row);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            // Les lignes survolées (fond gris) restent dans les coins arrondis.
            _rows.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2)), 7, 7);
        }
    }

    // ───────────────────────────── Texte et boutons ─────────────────────────────

    /// <summary>Texte qui passe à la ligne tout seul.</summary>
    class TextBlock : WpfText
    {
        public TextBlock(string text, Font font, Color color, bool center)
        {
            Text = text ?? "";
            FontFamily = Font.Family;
            FontSize = font.Size;
            FontWeight = font.Weight;
            Foreground = Theme.B(color);
            TextWrapping = TextWrapping.Wrap;
            if (center)
            {
                TextAlignment = TextAlignment.Center;
                HorizontalAlignment = HorizontalAlignment.Center;
            }
        }

        /// <summary>Largeur maximale du texte (0 : toute la ligne).</summary>
        public double MaxTextWidth
        {
            set
            {
                MaxWidth = value > 0 ? value : double.PositiveInfinity;
                if (HorizontalAlignment == HorizontalAlignment.Stretch) HorizontalAlignment = HorizontalAlignment.Left;
            }
        }

        public static WpfText Plain(string text, Font font, Color color)
        {
            return new WpfText
            {
                Text = text ?? "",
                FontFamily = Font.Family,
                FontSize = font.Size,
                FontWeight = font.Weight,
                Foreground = Theme.B(color),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        public static WpfText Wrapped(string text, Font font, Color color)
        {
            WpfText t = Plain(text, font, color);
            t.TextTrimming = TextTrimming.None;
            t.TextWrapping = TextWrapping.Wrap;
            return t;
        }
    }

    enum ButtonKind { Primary, Secondary, SecondaryWide, Big }

    /// <summary>
    /// Bouton principal bleu (hauteur 40), grand bouton bleu de l'accueil (hauteur 52)
    /// ou bouton secondaire blanc (hauteur 32, ou 40 en pleine largeur).
    /// </summary>
    class RoundButton : Button
    {
        readonly WpfText _label;

        public RoundButton(string text, ButtonKind kind)
        {
            bool primary = kind == ButtonKind.Primary || kind == ButtonKind.Big;
            Style = Theme.Style(primary ? "Primary" : "Secondary");
            Font font = kind == ButtonKind.Big ? Theme.Section : kind == ButtonKind.Primary ? Theme.ButtonFont : Theme.Body;
            _label = TextBlock.Plain(text, font, primary ? Theme.OnAccent : Theme.Text);
            _label.ClearValue(WpfText.ForegroundProperty);   // suit la couleur du bouton (survol, appui)
            Content = _label;
            Height = Theme.Px(kind == ButtonKind.Secondary ? 32 : kind == ButtonKind.Big ? 52 : 40);
            MinWidth = kind == ButtonKind.Big ? Theme.Px(280) : kind == ButtonKind.Secondary ? 0 : Theme.Px(140);
            Padding = new Thickness(Theme.Px(kind == ButtonKind.Secondary ? 16 : kind == ButtonKind.Big ? 32 : 24), 0,
                                    Theme.Px(kind == ButtonKind.Secondary ? 16 : kind == ButtonKind.Big ? 32 : 24), 0);
            HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetName(this, text);
        }

        public string Text
        {
            get { return _label.Text; }
            set
            {
                _label.Text = value;
                AutomationProperties.SetName(this, value);
            }
        }

        public bool LeftAligned { set { HorizontalAlignment = value ? HorizontalAlignment.Left : HorizontalAlignment.Center; } }
    }

    /// <summary>Lien bleu (« Voir le détail », « ← Retour »), utilisable à la souris et au clavier.</summary>
    class LinkButton : Button
    {
        readonly WpfText _label;

        public LinkButton(string text, Action action, bool backArrow) : this(text, action, backArrow, Theme.Body) { }

        public LinkButton(string text, Action action, bool backArrow, Font font)
        {
            Style = Theme.Style("Link");
            _label = TextBlock.Plain(text, font, Theme.Link);
            _label.ClearValue(WpfText.ForegroundProperty);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (backArrow)
            {
                GdiIcon arrow = GdiIcon.Outline(Theme.Px(16), U.OutlineIcon.Back, Theme.Link, 2.25f);
                arrow.Margin = new Thickness(0, 0, Theme.Px(6), 0);
                arrow.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(arrow);
            }
            row.Children.Add(_label);
            Content = row;
            Height = Theme.Px(32);
            Padding = new Thickness(Theme.Px(4), 0, Theme.Px(4), 0);
            HorizontalAlignment = backArrow ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            AutomationProperties.SetName(this, text);
            if (action != null) Click += delegate { action(); };
            MouseEnter += delegate { _label.TextDecorations = TextDecorations.Underline; };
            MouseLeave += delegate { _label.TextDecorations = null; };
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new LinkPeer(this);
        }

        /// <summary>Lu comme un lien, et activable par le lecteur d'écran (comme un bouton).</summary>
        class LinkPeer : ButtonAutomationPeer
        {
            public LinkPeer(Button owner) : base(owner) { }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Hyperlink; }
        }
    }

    /// <summary>Case à cocher (« Me prévenir chaque semaine… »), utilisable au clavier.</summary>
    class ToggleRow : CheckBox
    {
        readonly Action<bool> _changed;
        readonly string _text;
        Font _font = Theme.Caption;
        UpdateItem _iconItem;
        bool _ready, _strong;

        public ToggleRow(string text, bool isChecked, Action<bool> changed)
        {
            Style = Theme.Style("Toggle");
            _text = text;
            IsChecked = isChecked;
            _changed = changed;
            HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(this, text);
            Build();
            _ready = true;
        }

        /// <summary>Où commence le texte, à droite de la case (pour aligner une explication dessous).</summary>
        public static double TextLeft { get { return Theme.Px(18) + Theme.Px(10); } }

        public Font Font { set { _font = value; Build(); } }
        /// <summary>Texte en gras et foncé (titre d'un choix).</summary>
        public bool Strong { set { _strong = value; _font = Theme.ItemTitle; Build(); } }
        public UpdateItem IconItem { set { _iconItem = value; Build(); } }

        void Build()
        {
            var row = new DockPanel();   // (le texte passe à la ligne s'il est long)
            if (_iconItem != null)
            {
                GdiIcon icon = GdiIcon.App(Theme.Px(20), _iconItem);
                icon.Margin = new Thickness(0, 0, Theme.Px(8), 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(icon);
            }
            WpfText t = TextBlock.Wrapped(_text, _font, _strong ? Theme.Text : Theme.TextSecondary);
            row.Children.Add(t);
            Content = row;
        }

        protected override void OnChecked(RoutedEventArgs e)
        {
            base.OnChecked(e);
            if (_ready && _changed != null) _changed(true);
        }

        protected override void OnUnchecked(RoutedEventArgs e)
        {
            base.OnUnchecked(e);
            if (_ready && _changed != null) _changed(false);
        }
    }

    /// <summary>Ligne de réglage avec un interrupteur à droite (toute la ligne est cliquable).</summary>
    class SwitchRow : CheckBox
    {
        readonly Action<bool> _changed;
        readonly bool _ready;

        public SwitchRow(string name, string text, bool on, Action<bool> changed)
        {
            Style = Theme.Style("Switch");
            MinHeight = Theme.Px(44);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Theme.Px(14), Theme.Px(8), 0, Theme.Px(8)) };
            texts.Children.Add(TextBlock.Wrapped(name, Theme.Body, Theme.Text));
            if (!string.IsNullOrEmpty(text)) texts.Children.Add(TextBlock.Wrapped(text, Theme.Caption, Theme.TextSecondary));
            Content = texts;
            AutomationProperties.SetName(this, name + (string.IsNullOrEmpty(text) ? "" : ", " + text));
            IsChecked = on;
            _changed = changed;
            _ready = true;
        }

        protected override void OnChecked(RoutedEventArgs e)
        {
            base.OnChecked(e);
            if (_ready) _changed(true);
        }

        protected override void OnUnchecked(RoutedEventArgs e)
        {
            base.OnUnchecked(e);
            if (_ready) _changed(false);
        }
    }

    // ───────────────────────────── Notes et bandeaux ─────────────────────────────

    /// <summary>Bandeau bleu clair avec une icône « i » (installation).</summary>
    class InfoBanner : Border
    {
        public InfoBanner(string text)
        {
            CornerRadius = new CornerRadius(8);
            Background = Theme.B(Theme.AccentLight);
            if (Theme.HighContrast) { BorderBrush = Theme.B(Theme.Border); BorderThickness = new Thickness(1); }
            Padding = new Thickness(Theme.Px(12), Theme.Px(10), Theme.Px(12), Theme.Px(10));
            var grid = new DockPanel();
            GdiIcon icon = GdiIcon.Outline(Theme.Px(20), U.OutlineIcon.Info, Theme.Accent, 1.8f);
            icon.Margin = new Thickness(0, 0, Theme.Px(10), 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(icon);
            WpfText t = TextBlock.Wrapped(text, Theme.Caption, Theme.Text);
            grid.Children.Add(t);
            Child = grid;
            AutomationProperties.SetName(this, text);
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Text); }
    }

    /// <summary>Petite note grise avec une icône « i » et un lien à droite (« Réessayer »).</summary>
    class NoteRow : DockPanel
    {
        public NoteRow(string text, string link, Action action)
        {
            GdiIcon icon = GdiIcon.Outline(Theme.Px(16), U.OutlineIcon.Info, Theme.TextSecondary, 2.25f);
            icon.Margin = new Thickness(0, Theme.Px(1), Theme.Px(8), 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            Children.Add(icon);
            if (link != null)
            {
                var l = new LinkButton(link, action, false, Theme.Caption);
                l.Height = double.NaN;
                l.Padding = new Thickness(Theme.Px(2), 0, Theme.Px(2), 0);
                l.VerticalAlignment = VerticalAlignment.Top;
                l.Margin = new Thickness(Theme.Px(8), 0, 0, 0);
                SetDock(l, Dock.Right);
                Children.Add(l);
            }
            WpfText t = TextBlock.Wrapped(text, Theme.Caption, Theme.TextSecondary);
            t.VerticalAlignment = VerticalAlignment.Top;
            Children.Add(t);
            AutomationProperties.SetName(this, text);
        }
    }

    /// <summary>Titre de section du détail : « Applications  25 à mettre à jour ».</summary>
    class SectionTitle : StackPanel
    {
        public readonly string Title;

        public SectionTitle(string title, string count)
        {
            Title = title;
            Orientation = Orientation.Horizontal;
            WpfText t = TextBlock.Plain(title, Theme.Section, Theme.Text);
            t.VerticalAlignment = VerticalAlignment.Bottom;
            Children.Add(t);
            if (!string.IsNullOrEmpty(count))
            {
                WpfText c = TextBlock.Plain(count, Theme.Caption, Theme.TextSecondary);
                c.VerticalAlignment = VerticalAlignment.Bottom;
                c.Margin = new Thickness(Theme.Px(8), 0, 0, Theme.Px(2));
                Children.Add(c);
            }
            AutomationProperties.SetName(this, title + (string.IsNullOrEmpty(count) ? "" : ", " + count));
            AutomationProperties.SetHeadingLevel(this, AutomationHeadingLevel.Level2);
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Text); }
    }

    // ───────────────────────────── Lignes de cartes ─────────────────────────────

    /// <summary>Ligne compacte du détail (36 px, ou plus si le texte est long) : nom, précision grise, lien bleu à droite (toute la ligne est cliquable).</summary>
    class DetailRow : ContentControl
    {
        public DetailRow(string name, string text, Color textColor, string link, Action action)
        {
            name = name ?? "";
            text = text ?? "";
            Focusable = false;
            double pad = Theme.Px(14), gap = Theme.Px(10);
            var dock = new DockPanel { MinHeight = Theme.Px(36), Background = Brushes.Transparent };
            WpfText linkText = null;
            if (!string.IsNullOrEmpty(link))
            {
                linkText = TextBlock.Plain(link, Theme.Caption, Theme.Link);
                linkText.Margin = new Thickness(gap, 0, pad, 0);
                DockPanel.SetDock(linkText, Dock.Right);
                dock.Children.Add(linkText);
            }
            WpfText n = TextBlock.Wrapped(name, Theme.Body, Theme.Text);
            n.Margin = new Thickness(pad, Theme.Px(6), gap, Theme.Px(6));
            dock.Children.Add(n);
            WpfText t = TextBlock.Wrapped(text, Theme.Caption, textColor);
            t.Margin = new Thickness(0, Theme.Px(6), linkText == null ? pad : 0, Theme.Px(6));
            dock.Children.Add(t);
            // Sans précision à côté, le nom prend toute la place.
            if (text.Length > 0) dock.SizeChanged += delegate { n.MaxWidth = Math.Max(0, (dock.ActualWidth - 2 * pad) * 0.52); };

            string spoken = name + (text.Length > 0 ? ", " + text : "") + (link != null ? ", " + link : "");
            if (action == null)
            {
                Content = dock;
                AutomationProperties.SetName(this, spoken);
                return;
            }
            var button = new Button { Style = Theme.Style("Plain"), Content = dock };
            AutomationProperties.SetName(button, spoken);
            button.Click += delegate { action(); };
            button.MouseEnter += delegate
            {
                dock.Background = Theme.B(Theme.RowHover);
                linkText.Foreground = Theme.B(Theme.LinkHover);
                linkText.TextDecorations = TextDecorations.Underline;
            };
            button.MouseLeave += delegate
            {
                dock.Background = Brushes.Transparent;
                linkText.Foreground = Theme.B(Theme.Link);
                linkText.TextDecorations = null;
            };
            Content = button;
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.ListItem); }
    }

    /// <summary>Ligne « Modèle / Windows / Analyse » de la carte d'infos du détail.</summary>
    class KeyValueRow : DockPanel
    {
        public KeyValueRow(string key, string value)
        {
            Height = Theme.Px(36);
            WpfText k = TextBlock.Plain(key, Theme.Caption, Theme.TextSecondary);
            k.Width = Theme.Px(72);
            k.Margin = new Thickness(Theme.Px(14), 0, Theme.Px(12), 0);
            Children.Add(k);
            WpfText v = TextBlock.Plain(value ?? "", Theme.Body, Theme.Text);
            v.Margin = new Thickness(0, 0, Theme.Px(14), 0);
            Children.Add(v);
            AutomationProperties.SetName(this, key + " : " + (value ?? ""));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Text); }
    }

    /// <summary>
    /// Icône d'état (20 px) : en attente, en cours (un arc qui tourne), terminé, échec…
    /// Quand l'état passe à « terminé » ou « échec », la pastille apparaît avec un petit rebond.
    /// </summary>
    class StatusGlyph : Grid
    {
        readonly double _size;
        U.StatusIcon _status = (U.StatusIcon)(-1);

        public StatusGlyph(double size)
        {
            _size = size;
            Width = size;
            Height = size;
        }

        public void Set(U.StatusIcon status)
        {
            if (status == _status) return;
            bool pop = _status == U.StatusIcon.Running && (status == U.StatusIcon.Done || status == U.StatusIcon.Failed);
            _status = status;
            Children.Clear();
            // Un échec : une croix grise, calme (pas de rouge qui fait peur ; le texte explique quoi faire).
            GdiIcon icon = status == U.StatusIcon.Failed
                ? new GdiIcon(_size, (g, r) => U.Icons.Badge(g, r, Theme.D(Theme.Neutral), U.Glyph.Cross, 0.62f, 3.87f))
                : GdiIcon.Status(_size, status, false);
            Children.Add(icon);
            if (status == U.StatusIcon.Running && Theme.Animations)
                Motion.Spin(icon, 0.9);
            else if (pop)
                Motion.Pop(icon);
        }
    }

    /// <summary>Ligne d'étape de l'analyse (48 px) : état, nom, texte d'état à droite.</summary>
    class StepRow : DockPanel
    {
        readonly string _label;
        readonly StatusGlyph _glyph = new StatusGlyph(Theme.Px(20));
        readonly WpfText _status;

        public StepRow(string label)
        {
            _label = label;
            Height = Theme.Px(48);
            _glyph.Margin = new Thickness(Theme.Px(16), 0, Theme.Px(12), 0);
            Children.Add(_glyph);
            _status = TextBlock.Plain("", Theme.Caption, Theme.TextSecondary);
            _status.Margin = new Thickness(Theme.Px(12), 0, Theme.Px(16), 0);
            SetDock(_status, Dock.Right);
            Children.Add(_status);
            Children.Add(TextBlock.Plain(label, Theme.Body, Theme.Text));
            State = ItemState.Waiting;
        }

        public ItemState State
        {
            set
            {
                U.StatusIcon icon;
                Color color;
                switch (value)
                {
                    case ItemState.Running: icon = U.StatusIcon.Running; color = Theme.Link; break;
                    case ItemState.Done: icon = U.StatusIcon.Done; color = Theme.GreenText; break;
                    case ItemState.Failed: icon = U.StatusIcon.NotChecked; color = Theme.TextSecondary; break;
                    default: icon = U.StatusIcon.Waiting; color = Theme.TextSecondary; break;
                }
                _glyph.Set(icon);
                _status.Text = L.T(value == ItemState.Running ? "En cours…" : value == ItemState.Done ? "Terminé"
                                   : value == ItemState.Failed ? "Non vérifié" : "En attente");
                _status.Foreground = Theme.B(color);
                AutomationProperties.SetName(this, L.F("{0} : {1}", _label, L.T(value == ItemState.Running ? "en cours" : value == ItemState.Done ? "terminé"
                                                                   : value == ItemState.Failed ? "non vérifié" : "en attente")));
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.ListItem); }
    }

    /// <summary>Ligne d'installation (52 px) : état, icône de l'appli, nom, et en dessous le texte d'état coloré.</summary>
    class InstallRow : DockPanel
    {
        readonly string _title;
        readonly StatusGlyph _glyph = new StatusGlyph(Theme.Px(20));
        readonly WpfText _status;

        public InstallRow(string title, UpdateItem item)
        {
            _title = title ?? "";
            MinHeight = Theme.Px(52);
            _glyph.Margin = new Thickness(Theme.Px(16), 0, Theme.Px(12), 0);
            Children.Add(_glyph);
            if (item != null)
            {
                GdiIcon app = GdiIcon.App(Theme.Px(24), item);
                app.Margin = new Thickness(0, 0, Theme.Px(12), 0);
                Children.Add(app);
            }
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, Theme.Px(8), Theme.Px(16), Theme.Px(8)) };
            texts.Children.Add(TextBlock.Wrapped(_title, Theme.Body, Theme.Text));
            _status = TextBlock.Wrapped("", Theme.Caption, Theme.TextSecondary);
            _status.Margin = new Thickness(0, Theme.Px(2), 0, 0);
            texts.Children.Add(_status);
            Children.Add(texts);
        }

        public void SetState(ItemState state, string status)
        {
            U.StatusIcon icon;
            Color color;
            switch (state)
            {
                case ItemState.Running: icon = U.StatusIcon.Running; color = Theme.Link; break;
                case ItemState.Done: icon = U.StatusIcon.Done; color = Theme.GreenText; break;
                case ItemState.Failed: icon = U.StatusIcon.Failed; color = Theme.TextSecondary; break;
                default: icon = U.StatusIcon.Waiting; color = Theme.TextSecondary; break;
            }
            _glyph.Set(icon);
            _status.Text = status ?? "";
            _status.Foreground = Theme.B(color);
            AutomationProperties.SetName(this, _title + " : " + status);
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.ListItem); }
    }

    // ───────────────────────────── Tuiles du résultat ─────────────────────────────

    class TileInfo
    {
        public string Label;
        public U.OutlineIcon Icon;
        public int Count;
        public bool Checked;
        /// <summary>Compte des problèmes (rouge, « N problème(s) ») au lieu de choses à faire (orange).</summary>
        public bool Problems;
        /// <summary>Clic sur la tuile (ouvre la liste correspondante) ; null : pas cliquable.</summary>
        public Action Click;
    }

    /// <summary>Les tuiles du résumé : Windows / Pilotes / Applications / Sécurité (cliquables : ouvrent la liste).</summary>
    class TileRow : Grid
    {
        static string ValueText(TileInfo t)
        {
            if (!t.Problems) return L.F("{0} à faire", t.Count);
            return L.Plural(t.Count, "problème", "problèmes");
        }

        public TileRow(params TileInfo[] tiles)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                ColumnDefinitions.Add(new ColumnDefinition());
                FrameworkElement tile = Tile(tiles[i]);
                tile.Margin = new Thickness(i == 0 ? 0 : Theme.Px(4), 0, i == tiles.Length - 1 ? 0 : Theme.Px(4), 0);
                SetColumn(tile, i);
                Children.Add(tile);
            }
        }

        static FrameworkElement Tile(TileInfo t)
        {
            double pad = Theme.Px(12);
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = Theme.B(Theme.Surface),
                BorderBrush = Theme.B(Theme.Border),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(pad, pad, pad, Theme.Px(14)),
                SnapsToDevicePixels = true,
            };
            var stack = new StackPanel();
            var top = new DockPanel();
            GdiIcon icon = GdiIcon.Outline(Theme.Px(20), t.Icon, Theme.TextSecondary, 1.8f);
            icon.Margin = new Thickness(0, 0, Theme.Px(8), 0);
            top.Children.Add(icon);
            GdiIcon chevron = null;
            if (t.Click != null)
            {
                chevron = new GdiIcon(Theme.Px(12), null);
                DockPanel.SetDock(chevron, Dock.Right);
                top.Children.Add(chevron);
            }
            top.Children.Add(TextBlock.Plain(t.Label, Theme.Caption, Theme.TextSecondary));
            stack.Children.Add(top);

            string value;
            Color color;
            U.StatusIcon status;
            if (!t.Checked) { value = L.T("Non vérifié"); color = Theme.TextSecondary; status = U.StatusIcon.NotChecked; }
            else if (t.Count == 0) { value = t.Problems ? "OK" : L.T("À jour"); color = Theme.GreenText; status = U.StatusIcon.Done; }
            else if (t.Problems) { value = ValueText(t); color = Theme.RedText; status = U.StatusIcon.Failed; }
            else { value = ValueText(t); color = Theme.OrangeText; status = U.StatusIcon.Todo; }
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, Theme.Px(10), 0, 0) };
            GdiIcon badge = GdiIcon.Status(Theme.Px(16), status, true);
            badge.Margin = new Thickness(0, 0, Theme.Px(6), 0);
            badge.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(badge);
            line.Children.Add(TextBlock.Plain(value, Theme.ButtonFont, color));
            stack.Children.Add(line);
            card.Child = stack;

            string spoken = L.F("{0} : {1}", t.Label, !t.Checked ? L.T("non vérifié") : t.Count == 0 ? L.T(t.Problems ? "aucun problème" : "à jour") : ValueText(t));
            if (t.Click == null)
            {
                AutomationProperties.SetName(card, spoken);
                return card;
            }
            Action<bool> paint = hover =>
            {
                card.Background = Theme.B(hover ? Theme.SecondaryHover : Theme.Surface);
                card.BorderBrush = Theme.B(hover ? Theme.SecondaryHoverBorder : Theme.Border);
                Color c = hover ? Theme.Link : Theme.TextSecondary;
                chevron.SetDrawing((g, r) => Chevron(g, r, c));
            };
            paint(false);
            var button = new Button { Style = Theme.Style("Plain"), Content = card };
            AutomationProperties.SetName(button, spoken + ". " + L.T("Voir la liste"));
            Action click = t.Click;
            button.Click += delegate { click(); };
            button.MouseEnter += delegate { paint(true); };
            button.MouseLeave += delegate { paint(false); };
            return button;
        }

        /// <summary>Petite flèche « › » : la tuile s'ouvre.</summary>
        static void Chevron(GdiGraphics g, GdiRect r, System.Windows.Media.Color color)
        {
            float a = r.Width * 0.3f, cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var p = new System.Drawing.Pen(Theme.D(color), Math.Max(1.2f, r.Width * 0.12f)))
            {
                p.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                g.DrawLines(p, new[] { new System.Drawing.PointF(cx - a / 2, cy - a), new System.Drawing.PointF(cx + a / 2, cy),
                                       new System.Drawing.PointF(cx - a / 2, cy + a) });
            }
        }
    }

    // ───────────────────────────── Tutoriel ─────────────────────────────

    /// <summary>Dessin du tutoriel, dans une carte aux coins arrondis.</summary>
    class TutorialImage : Border
    {
        public TutorialImage(BitmapSource image, string description)
        {
            CornerRadius = new CornerRadius(12);
            BorderBrush = Theme.B(Theme.Border);
            BorderThickness = new Thickness(1);
            MaxWidth = Theme.Px(380);
            HorizontalAlignment = HorizontalAlignment.Center;
            ClipToBounds = true;
            if (image != null)
            {
                var img = new Image { Source = image, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Child = img;
            }
            else Height = Theme.Px(300);
            AutomationProperties.SetName(this, description);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            if (Child != null) Child.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2)), 11, 11);
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Image); }
    }

    /// <summary>Points d'avancement du tutoriel (étape en cours plus longue et en couleur).</summary>
    class StepDots : StackPanel
    {
        public StepDots(int count, int current)
        {
            Orientation = Orientation.Horizontal;
            HorizontalAlignment = HorizontalAlignment.Center;
            double dot = Theme.Px(8);
            for (int i = 0; i < count; i++)
                Children.Add(new Border
                {
                    Width = i == current ? Theme.Px(24) : dot,
                    Height = dot,
                    CornerRadius = new CornerRadius(dot / 2),
                    Background = Theme.B(i == current ? Theme.Accent : Theme.Waiting),
                    Margin = new Thickness(i == 0 ? 0 : Theme.Px(8), 0, 0, 0),
                });
            AutomationProperties.SetName(this, L.F("Étape {0} sur {1}", current + 1, count));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Text); }
    }
}
