using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ScanPilotes.Services;
using U = ScanPilotes.Ui;
using WpfText = System.Windows.Controls.TextBlock;

namespace ScanPilotes.Wpf
{
    // ───────────────────────────── Animations communes ─────────────────────────────

    /// <summary>
    /// Les animations de l'app (maquette « Scan Pilotes – animations ») : courtes, jamais bloquantes,
    /// et coupées si Windows les coupe (Accessibilité → Effets d'animation) ou en contraste élevé.
    /// </summary>
    static class Motion
    {
        static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };

        static TransformGroup Transforms(UIElement e)
        {
            var group = e.RenderTransform as TransformGroup;
            if (group != null && group.Children.Count == 3) return group;
            group = new TransformGroup();
            group.Children.Add(new ScaleTransform());
            group.Children.Add(new RotateTransform());
            group.Children.Add(new TranslateTransform());
            e.RenderTransform = group;
            e.RenderTransformOrigin = new Point(0.5, 0.5);
            return group;
        }

        static ScaleTransform Scale(UIElement e) { return (ScaleTransform)Transforms(e).Children[0]; }
        static RotateTransform Rotate(UIElement e) { return (RotateTransform)Transforms(e).Children[1]; }
        static TranslateTransform Move(UIElement e) { return (TranslateTransform)Transforms(e).Children[2]; }

        static DoubleAnimation Anim(double from, double to, double seconds, double delay)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds));
            a.BeginTime = TimeSpan.FromSeconds(delay);
            a.EasingFunction = Out;
            a.FillBehavior = FillBehavior.HoldEnd;
            return a;
        }

        /// <summary>Tourne sans fin (rond « en cours »).</summary>
        public static void Spin(UIElement e, double seconds)
        {
            if (!Theme.Animations) return;
            var a = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever };
            Rotate(e).BeginAnimation(RotateTransform.AngleProperty, a);
        }

        /// <summary>Apparaît en grossissant, avec un petit rebond (coche d'une ligne terminée).</summary>
        public static void Pop(UIElement e)
        {
            if (!Theme.Animations) return;
            var k = new DoubleAnimationUsingKeyFrames();
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.2)), Out));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.38)), Out));
            ScaleTransform s = Scale(e);
            s.BeginAnimation(ScaleTransform.ScaleXProperty, k);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, k);
            e.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.15, 0));
        }

        /// <summary>Le nouvel écran monte de quelques pixels en apparaissant (morceau par morceau, avec un décalage).</summary>
        public static void Enter(UIElement e, double delay)
        {
            if (!Theme.Animations) return;
            e.Opacity = 0;
            e.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.3, delay));
            Move(e).BeginAnimation(TranslateTransform.YProperty, Anim(Theme.Px(14), 0, 0.35, delay));
        }

        /// <summary>L'ancien écran glisse un peu à gauche en s'effaçant, puis on le retire.</summary>
        public static void Leave(UIElement e, Action done)
        {
            if (!Theme.Animations)
            {
                done();
                return;
            }
            DoubleAnimation fade = Anim(e.Opacity, 0, 0.18, 0);
            fade.Completed += delegate { done(); };
            Move(e).BeginAnimation(TranslateTransform.XProperty, Anim(0, -Theme.Px(14), 0.18, 0));
            e.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        /// <summary>Une liste qui se déplie : elle glisse vers le bas en apparaissant.</summary>
        public static void Reveal(UIElement e)
        {
            if (!Theme.Animations) return;
            e.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 0.25, 0));
            Move(e).BeginAnimation(TranslateTransform.YProperty, Anim(-Theme.Px(6), 0, 0.25, 0));
        }

        /// <summary>Déplace un élément vers une position (surbrillance de la barre de gauche).</summary>
        public static void SlideTo(UIElement e, double y, double opacity)
        {
            if (!Theme.Animations)
            {
                Move(e).Y = y;
                e.Opacity = opacity;
                return;
            }
            Move(e).BeginAnimation(TranslateTransform.YProperty, Anim(Move(e).Y, y, 0.3, 0));
            e.BeginAnimation(UIElement.OpacityProperty, Anim(e.Opacity, opacity, 0.2, 0));
        }

        public static void Loop(UIElement e, DependencyProperty property, double from, double to, double seconds, double delay)
        {
            if (!Theme.Animations) return;
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromSeconds(delay),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            e.BeginAnimation(property, a);

        }

        public static TranslateTransform Translate(UIElement e) { return Move(e); }
    }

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
                    case Mood.Good: Set(c, 0xE9F7EF, 0xCFEEDD, 0x123D29, 0x2F5A45); c.Accent = Theme.Rgb(0x1A7F4E); break;
                    case Mood.Todo: Set(c, 0xFFF4E8, 0xFFE1C2, 0x4A2504, 0x6B3F14); c.Accent = Theme.Rgb(0xB4570A); break;
                    default: Set(c, 0xEAF2FD, 0xD0E3FA, 0x0E2E57, 0x24466F); c.Accent = Theme.Accent; break;
                }
                c.Track = Colors.White;
            }
            return c;
        }

        static void Set(MoodColors c, int back1, int back2, int title, int text)
        {
            c.Back1 = Theme.Rgb(back1); c.Back2 = Theme.Rgb(back2); c.Title = Theme.Rgb(title); c.Text = Theme.Rgb(text);
        }
    }

    /// <summary>
    /// Grand bandeau arrondi en dégradé : un visuel à gauche (note, coche, loupe), un titre, une phrase,
    /// et dessous un bouton ou une barre de progression ; une illustration à droite s'il y a la place.
    /// </summary>
    class HeroBanner : Border
    {
        readonly MoodColors _colors;
        readonly WpfText _titleText;
        readonly WpfText _sub;
        readonly FrameworkElement _art;

        public HeroBanner(Mood mood, FrameworkElement visual, string title, string subtitle, FrameworkElement below, FrameworkElement art)
            : this(mood, visual, TextBlock.Wrapped(title, Theme.Title, MoodColors.For(mood).Title),
                   TextBlock.Wrapped(subtitle ?? "", Theme.Body, MoodColors.For(mood).Text), below, art)
        {
        }

        /// <summary>Titre et phrase déjà faits (l'écran les change ensuite : installation en pause…).</summary>
        public HeroBanner(Mood mood, FrameworkElement visual, WpfText title, WpfText subtitle, FrameworkElement below, FrameworkElement art)
        {
            _colors = MoodColors.For(mood);
            _titleText = title;
            _art = art;
            CornerRadius = new CornerRadius(16);
            Background = _colors.Back1 == _colors.Back2 ? (Brush)Theme.B(_colors.Back1)
                       : new LinearGradientBrush(_colors.Back1, _colors.Back2, new Point(0, 0), new Point(1, 0.6));
            if (Theme.HighContrast) { BorderBrush = Theme.B(Theme.Border); BorderThickness = new Thickness(1); }
            Padding = new Thickness(Theme.Px(24), Theme.Px(22), Theme.Px(24), Theme.Px(22));

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (visual != null)
            {
                visual.VerticalAlignment = VerticalAlignment.Center;
                visual.HorizontalAlignment = HorizontalAlignment.Left;
                visual.Margin = new Thickness(0, 0, Theme.Px(22), 0);
                grid.Children.Add(visual);
            }
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            title.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
            texts.Children.Add(title);
            _sub = subtitle;
            _sub.TextWrapping = TextWrapping.Wrap;
            _sub.Margin = new Thickness(0, Theme.Px(6), 0, 0);
            _sub.Visibility = string.IsNullOrEmpty(subtitle.Text) && !(subtitle is TextBlock) ? Visibility.Collapsed : Visibility.Visible;
            texts.Children.Add(_sub);
            if (below != null)
            {
                below.Margin = new Thickness(0, Theme.Px(14), 0, 0);
                if (below.HorizontalAlignment == HorizontalAlignment.Center) below.HorizontalAlignment = HorizontalAlignment.Left;
                texts.Children.Add(below);
            }
            Grid.SetColumn(texts, 1);
            grid.Children.Add(texts);
            if (art != null)
            {
                art.VerticalAlignment = VerticalAlignment.Center;
                art.Margin = new Thickness(Theme.Px(20), 0, 0, 0);
                Grid.SetColumn(art, 2);
                grid.Children.Add(art);
            }
            Child = grid;
            AutomationProperties.SetName(this, title.Text + (string.IsNullOrEmpty(subtitle.Text) ? "" : ". " + subtitle.Text));
        }

        public MoodColors Colors { get { return _colors; } }

        public string Subtitle
        {
            get { return _sub.Text; }
            set
            {
                _sub.Text = value ?? "";
                _sub.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetName(this, _titleText.Text + (string.IsNullOrEmpty(value) ? "" : ". " + value));
            }
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            // L'illustration de droite est cachée quand la fenêtre est étroite (ou le texte très grand).
            if (_art != null) _art.Visibility = ActualWidth >= Theme.Px(520) ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Group); }
    }

    enum HeroArtKind { PcOk, PcScan }

    /// <summary>
    /// Petites illustrations des bandeaux : écran avec une coche (tout va bien), écran qu'une loupe parcourt (analyse),
    /// avec des lignes qui s'allument tour à tour.
    /// </summary>
    class HeroArt : Viewbox
    {
        public HeroArt(HeroArtKind kind, Color accent, double size)
        {
            Width = Theme.Px(size);
            Height = Theme.Px(size);
            var c = new Canvas { Width = 96, Height = 96 };
            Brush stroke = Theme.B(accent), fill = Theme.B(Theme.Surface);
            c.Children.Add(Place(new Rectangle { Width = 76, Height = 50, RadiusX = 6, RadiusY = 6, Fill = fill, Stroke = stroke, StrokeThickness = 3 }, 10, 16));
            c.Children.Add(new Path { Data = Geometry.Parse("M48,66 L48,80 M38,80 L58,80"), Stroke = stroke, StrokeThickness = 3,
                                      StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            if (kind == HeroArtKind.PcOk)
            {
                c.Children.Add(Place(new Ellipse { Width = 30, Height = 30, Fill = stroke }, 33, 26));
                c.Children.Add(new Path { Data = Geometry.Parse("M41,41 L46,46 L55,36"), Stroke = Theme.B(Theme.HighContrast ? Theme.WindowBg : Colors.White),
                                          StrokeThickness = 3.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                                          StrokeLineJoin = PenLineJoin.Round });
            }
            else
            {
                // Lignes de texte de l'écran, qui s'allument tour à tour.
                Color line = Theme.HighContrast ? Theme.Text : Color.FromArgb(110, accent.R, accent.G, accent.B);
                double[] widths = { 40, 52, 32 };
                for (int i = 0; i < 3; i++)
                {
                    var r = new Rectangle { Width = widths[i], Height = 5, RadiusX = 2.5, RadiusY = 2.5, Fill = Theme.B(line), Opacity = 0.35 };
                    c.Children.Add(Place(r, 20, 27 + i * 10));
                    if (Theme.Animations) Motion.Loop(r, UIElement.OpacityProperty, 0.25, 1, 0.9, i * 0.3);
                    else r.Opacity = 1;
                }
                // La loupe, qui se promène sur l'écran.
                var loupe = new Canvas();
                loupe.Children.Add(Place(new Ellipse { Width = 30, Height = 30, Fill = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
                                                       Stroke = stroke, StrokeThickness = 4 }, -15, -15));
                loupe.Children.Add(new Path { Data = Geometry.Parse("M11,11 L24,24"), Stroke = stroke, StrokeThickness = 6,
                                              StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                c.Children.Add(loupe);
                TranslateTransform move = Motion.Translate(loupe);
                move.X = 56;
                move.Y = 44;
                if (Theme.Animations)
                {
                    var x = new DoubleAnimation(34, 66, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                                                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    var y = new DoubleAnimation(38, 50, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                                                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    move.BeginAnimation(TranslateTransform.XProperty, x);
                    move.BeginAnimation(TranslateTransform.YProperty, y);
                }
            }
            Child = c;
        }

        static UIElement Place(UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            return e;
        }
    }

    /// <summary>Pastille blanche « 91/100 · avant : 58 » de l'écran de fin.</summary>
    class ScorePill : Border
    {
        public ScorePill(int score, int before)
        {
            string beforeText = before >= 0 && before != score ? L.F("avant : {0}", before) : "";
            Background = Theme.B(Theme.Surface);
            if (Theme.HighContrast) { BorderBrush = Theme.B(Theme.Border); BorderThickness = new Thickness(1); }
            Height = Math.Max(Theme.Px(30), Theme.ItemTitle.LineHeight + Theme.Px(12));
            CornerRadius = new CornerRadius(Height / 2);
            Padding = new Thickness(Theme.Px(14), 0, Theme.Px(14), 0);
            HorizontalAlignment = HorizontalAlignment.Left;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(TextBlock.Plain(score + "/100", Theme.ItemTitle, ScoreRing.TextColorFor(score)));
            if (beforeText.Length > 0)
            {
                WpfText b = TextBlock.Plain(beforeText, Theme.Caption, Theme.TextSecondary);
                b.Margin = new Thickness(Theme.Px(10), 0, 0, 0);
                row.Children.Add(b);
            }
            Child = row;
            AutomationProperties.SetName(this, L.F("Santé du PC : {0} sur 100", score) + (beforeText.Length > 0 ? ", " + beforeText : ""));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Text); }
    }

    // ───────────────────────────── Cartes ─────────────────────────────

    /// <summary>
    /// Carte blanche discrète : icône grise, titre, phrase, et un bouton à droite (« Voir », « Réessayer »).
    /// </summary>
    class SoftCard : Border
    {
        public SoftCard(U.OutlineIcon icon, string title, string subtitle, string button, Action onClick)
        {
            CornerRadius = new CornerRadius(10);
            Background = Theme.B(Theme.Surface);
            BorderBrush = Theme.B(Theme.Border);
            BorderThickness = new Thickness(1);
            Padding = new Thickness(Theme.Px(14), Theme.Px(12), Theme.Px(14), Theme.Px(12));
            var dock = new DockPanel();
            GdiIcon i = GdiIcon.Outline(Theme.Px(22), icon, Theme.TextSecondary, 1.8f);
            i.Margin = new Thickness(0, 0, Theme.Px(12), 0);
            i.VerticalAlignment = VerticalAlignment.Center;
            dock.Children.Add(i);
            if (button != null)
            {
                var b = new RoundButton(button, ButtonKind.Secondary);
                b.Margin = new Thickness(Theme.Px(12), 0, 0, 0);
                b.VerticalAlignment = VerticalAlignment.Center;
                b.Click += delegate { onClick(); };
                DockPanel.SetDock(b, Dock.Right);
                dock.Children.Add(b);
            }
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(TextBlock.Wrapped(title, Theme.ItemTitle, Theme.Text));
            if (!string.IsNullOrEmpty(subtitle))
            {
                WpfText s = TextBlock.Wrapped(subtitle, Theme.Caption, Theme.TextSecondary);
                s.Margin = new Thickness(0, Theme.Px(2), 0, 0);
                texts.Children.Add(s);
            }
            dock.Children.Add(texts);
            Child = dock;
            AutomationProperties.SetName(this, title + (string.IsNullOrEmpty(subtitle) ? "" : ". " + subtitle));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Group); }
    }

    /// <summary>Petit bandeau « Quoi de neuf » de l'accueil : une ligne, « Voir » pour déplier la liste, et une croix pour le fermer.</summary>
    class WhatsNewBanner : Border
    {
        public WhatsNewBanner(string title, string[] lines, Action close)
        {
            CornerRadius = new CornerRadius(10);
            Background = Theme.B(Theme.AccentLight);
            if (Theme.HighContrast) { BorderBrush = Theme.B(Theme.Border); BorderThickness = new Thickness(1); }
            Padding = new Thickness(Theme.Px(12), Theme.Px(2), Theme.Px(4), Theme.Px(2));
            var stack = new StackPanel();
            var row = new DockPanel { MinHeight = Math.Max(Theme.Px(36), Theme.ItemTitle.LineHeight + Theme.Px(14)) };
            GdiIcon sparkle = GdiIcon.Outline(Theme.Px(18), U.OutlineIcon.Sparkle, Theme.Accent, 1.8f);
            sparkle.Margin = new Thickness(0, 0, Theme.Px(10), 0);
            row.Children.Add(sparkle);

            var closeButton = new Button { Style = Theme.Style("Plain"), Width = Theme.Px(28), Height = Theme.Px(28), Cursor = System.Windows.Input.Cursors.Hand };
            var cross = new Border { CornerRadius = new CornerRadius(6), Background = Brushes.Transparent,
                Child = new Path { Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"), Stroke = Theme.B(Theme.TextSecondary), StrokeThickness = 1.6,
                                   StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                                   HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            closeButton.Content = cross;
            closeButton.MouseEnter += delegate { cross.Background = Theme.B(Theme.SecondaryHover); };
            closeButton.MouseLeave += delegate { cross.Background = Brushes.Transparent; };
            closeButton.Click += delegate { close(); };
            AutomationProperties.SetName(closeButton, L.T("Masquer"));
            DockPanel.SetDock(closeButton, Dock.Right);
            row.Children.Add(closeButton);

            var list = new StackPanel { Margin = new Thickness(Theme.Px(28), 0, Theme.Px(44), Theme.Px(10)), Visibility = Visibility.Collapsed };
            foreach (string line in lines)
            {
                var item = new DockPanel { Margin = new Thickness(0, 0, 0, Theme.Px(4)) };
                var dot = new Ellipse { Width = Theme.Px(5), Height = Theme.Px(5), Fill = Theme.B(Theme.Accent), VerticalAlignment = VerticalAlignment.Top,
                                        Margin = new Thickness(Theme.Px(1), Theme.Body.LineHeight / 2 - Theme.Px(2.5), Theme.Px(8), 0) };
                item.Children.Add(dot);
                item.Children.Add(TextBlock.Wrapped(line, Theme.Body, Theme.Text));
                list.Children.Add(item);
            }

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(TextBlock.Plain(title, Theme.ItemTitle, Theme.Text));
            LinkButton toggle = null;
            toggle = new LinkButton(L.T("Voir"), () =>
            {
                bool open = list.Visibility != Visibility.Visible;
                list.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                ((WpfText)((StackPanel)toggle.Content).Children[0]).Text = L.T(open ? "Masquer" : "Voir");
                if (open) Motion.Reveal(list);
            }, false);
            toggle.Margin = new Thickness(Theme.Px(8), 0, 0, 0);
            titleRow.Children.Add(toggle);
            row.Children.Add(titleRow);

            stack.Children.Add(row);
            stack.Children.Add(list);
            Child = stack;
            AutomationProperties.SetName(this, L.F("{0} : {1}", title, string.Join(" ; ", lines)));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Group); }
    }

    // ───────────────────────────── Note de santé, coche, progression ─────────────────────────────

    /// <summary>Anneau de couleur avec la note de santé du PC au milieu (qui se remplit à l'ouverture).</summary>
    class ScoreRing : FrameworkElement
    {
        static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(ScoreRing),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        readonly int _score;
        /// <summary>Couleur du fond de l'anneau (vide : la couleur habituelle ; blanc dans les bandeaux).</summary>
        public Color? TrackColor;

        public static string Verdict(int score)
        {
            int level = PcState.Level(score);
            return L.T(level == 0 ? "Très bonne" : level == 1 ? "Moyenne" : "Faible");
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

        public ScoreRing(int score, int size, bool animate)
        {
            _score = Math.Max(0, Math.Min(100, score));
            Width = Theme.Px(size);
            Height = Theme.Px(size);
            AutomationProperties.SetName(this, L.F("Santé du PC : {0} sur 100, {1}", _score, Verdict(_score).ToLowerInvariant()));
            if (animate && Theme.Animations)
            {
                // Se remplit en 0,8 s, en ralentissant à la fin.
                var a = new DoubleAnimation(0, _score, TimeSpan.FromSeconds(0.8))
                {
                    BeginTime = TimeSpan.FromSeconds(0.18),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                };
                Loaded += delegate { BeginAnimation(ShownProperty, a); };
            }
            else SetValue(ShownProperty, (double)_score);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            double shown = (double)GetValue(ShownProperty);
            double stroke = Math.Max(3, size * 0.09);
            double r = size / 2 - stroke / 2 - 1;
            var center = new Point(size / 2, size / 2);
            dc.DrawEllipse(null, new Pen(Theme.B(TrackColor ?? Theme.Track), stroke), center, r, r);
            if (shown > 0.5)
            {
                double angle = Math.Min(359.9, 360 * shown / 100.0) * Math.PI / 180;
                var start = new Point(center.X, center.Y - r);
                var end = new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle));
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    ctx.BeginFigure(start, false, false);
                    ctx.ArcTo(end, new Size(r, r), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
                }
                geo.Freeze();
                var pen = new Pen(Theme.B(ColorFor(_score)), stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, geo);
            }

            bool showMax = size >= Theme.Px(60);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var big = new FormattedText(((int)Math.Round(shown)).ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(Font.Family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size * (showMax ? 0.27 : 0.3), Theme.B(Theme.Text), dpi);
            FormattedText small = showMax ? new FormattedText("/100", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(Font.Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Math.Max(9, size * 0.12), Theme.B(Theme.TextSecondary), dpi) : null;
            double total = big.Height + (small != null ? small.Height - Theme.Px(4) : 0);
            double y = (size - total) / 2;
            dc.DrawText(big, new Point((size - big.Width) / 2, y));
            if (small != null) dc.DrawText(small, new Point((size - small.Width) / 2, y + big.Height - Theme.Px(4)));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Image); }
    }

    /// <summary>
    /// Grande coche verte de l'écran de fin : le rond grossit avec un rebond, la coche se dessine,
    /// et quelques confettis partent puis retombent (une seule fois, environ 1,5 s).
    /// </summary>
    class CheckAnimation : Grid
    {
        readonly double _size;
        readonly bool _animate;
        bool _confetti;

        public CheckAnimation(int size, bool animate)
        {
            _size = Theme.Px(size);
            _animate = animate && Theme.Animations;
            Width = _size;
            Height = _size;
            AutomationProperties.SetName(this, L.T("Terminé"));
            Build();
        }

        /// <summary>Petits confettis autour de la coche (bandeau de l'écran de fin) : la coche est alors plus petite.</summary>
        public bool Confetti
        {
            set
            {
                _confetti = value;
                Build();
            }
        }

        void Build()
        {
            Children.Clear();
            var canvas = new Canvas { Width = _size, Height = _size, ClipToBounds = false };
            double d = _confetti ? _size * 0.7 : _size, off = (_size - d) / 2;
            double k = d / 24;

            var pieces = new List<Shape>();
            if (_confetti && !Theme.HighContrast)
            {
                // Huit confettis : départ au centre, direction et couleur fixes (comme sur la maquette).
                Color[] colors = { Theme.Rgb(0xF2B33D), Theme.Accent, Theme.Rgb(0xE8743B), Theme.Green, Theme.Rgb(0x9B6BDF), Theme.Rgb(0xF2B33D), Theme.Accent, Theme.Rgb(0xE8743B) };
                double[,] to = { { -0.56, -0.44 }, { 0.52, -0.5 }, { 0.62, 0.06 }, { -0.64, 0.1 }, { -0.23, -0.6 }, { 0.25, -0.64 }, { -0.44, 0.38 }, { 0.46, 0.4 } };
                for (int i = 0; i < 8; i++)
                {
                    Shape s = i % 2 == 0 ? (Shape)new Rectangle { Width = _size * 0.065, Height = _size * 0.1, RadiusX = 1.5, RadiusY = 1.5 }
                                         : new Ellipse { Width = _size * 0.075, Height = _size * 0.075 };
                    s.Fill = Theme.B(colors[i]);
                    Canvas.SetLeft(s, _size / 2 - s.Width / 2);
                    Canvas.SetTop(s, _size / 2 - s.Height / 2);
                    canvas.Children.Add(s);
                    pieces.Add(s);
                    if (_animate)
                    {
                        s.Opacity = 0;
                        Burst(s, to[i, 0] * _size, to[i, 1] * _size, i);
                    }
                    else
                    {
                        Motion.Translate(s).X = to[i, 0] * _size * 0.8;
                        Motion.Translate(s).Y = to[i, 1] * _size * 0.8;
                    }
                }
            }

            var circle = new Ellipse { Width = d, Height = d, Fill = Theme.B(Theme.Green) };
            Canvas.SetLeft(circle, off);
            Canvas.SetTop(circle, off);
            canvas.Children.Add(circle);

            var check = new Path
            {
                Data = Geometry.Parse(string.Format(CultureInfo.InvariantCulture, "M{0},{1} L{2},{3} L{4},{5}",
                    off + 7.2 * k, off + 12.4 * k, off + 10.6 * k, off + 15.8 * k, off + 17 * k, off + 9 * k)),
                Stroke = Theme.B(Theme.OnBadge),
                StrokeThickness = 2.3 * k,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            canvas.Children.Add(check);
            Children.Add(canvas);

            if (!_animate) return;
            // Le rond grossit (0 → 112 % → 100 %), puis la coche se dessine.
            var grow = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(0.1) };
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.3)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.45)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            var scale = new ScaleTransform(0, 0, off + d / 2, off + d / 2);
            circle.RenderTransform = new ScaleTransform(0, 0, d / 2, d / 2);
            ((ScaleTransform)circle.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            ((ScaleTransform)circle.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, grow);

            double length = (Distance(7.2, 12.4, 10.6, 15.8) + Distance(10.6, 15.8, 17, 9)) * k / check.StrokeThickness + 1;
            check.StrokeDashArray = new DoubleCollection { length, length };
            check.StrokeDashOffset = length;
            var draw = new DoubleAnimation(length, 0, TimeSpan.FromSeconds(0.4))
            {
                BeginTime = TimeSpan.FromSeconds(0.42),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            check.BeginAnimation(Shape.StrokeDashOffsetProperty, draw);
        }

        /// <summary>Un confetti : jaillit du centre en tournant, puis retombe un peu en s'effaçant.</summary>
        static void Burst(Shape s, double x, double y, int i)
        {
            double start = 0.5;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            TranslateTransform move = Motion.Translate(s);
            var mx = new DoubleAnimation(0, x, TimeSpan.FromSeconds(0.65)) { BeginTime = TimeSpan.FromSeconds(start), EasingFunction = ease };
            var my = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(start) };
            my.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            my.KeyFrames.Add(new EasingDoubleKeyFrame(y, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.65)), ease));
            my.KeyFrames.Add(new EasingDoubleKeyFrame(y + 22, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.3)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            var rot = new DoubleAnimation(0, i % 2 == 0 ? 260 : -220, TimeSpan.FromSeconds(1.3)) { BeginTime = TimeSpan.FromSeconds(start) };
            var fade = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(start) };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.05))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.8))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.3))));
            move.BeginAnimation(TranslateTransform.XProperty, mx);
            move.BeginAnimation(TranslateTransform.YProperty, my);
            ((RotateTransform)((TransformGroup)s.RenderTransform).Children[1]).BeginAnimation(RotateTransform.AngleProperty, rot);
            s.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        static double Distance(double x1, double y1, double x2, double y2)
        {
            return Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.Image); }
    }

    /// <summary>Barre de progression 8 px, rayon 4, qui avance en douceur, avec un reflet qui passe pendant l'attente.</summary>
    class SlimProgress : Grid
    {
        readonly Border _track, _bar;
        double _value;

        public SlimProgress()
        {
            Height = Theme.Px(8);
            double r = Height / 2;
            _track = new Border { CornerRadius = new CornerRadius(r), Background = Theme.B(Theme.Track) };
            _bar = new Border { CornerRadius = new CornerRadius(r), Background = Theme.B(Theme.Accent), HorizontalAlignment = HorizontalAlignment.Left, Width = Height, ClipToBounds = true };
            Children.Add(_track);
            Children.Add(_bar);
            if (Theme.Animations)
            {
                var shine = new Rectangle
                {
                    Width = Theme.Px(80),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Fill = new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                        new GradientStop(Color.FromArgb(120, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1),
                    }, 0),
                };
                _bar.Child = shine;
                var a = new DoubleAnimation(-Theme.Px(120), Theme.Px(600), TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever };
                Motion.Translate(shine).BeginAnimation(TranslateTransform.XProperty, a);
            }
            SizeChanged += delegate { Apply(false); };
            AutomationProperties.SetName(this, L.T("Avancement"));
        }

        public Color TrackColor { set { _track.Background = Theme.B(value); } }

        public float Value
        {
            get { return (float)_value; }
            set
            {
                _value = Math.Max(0, Math.Min(1, value));
                Apply(true);
            }
        }

        void Apply(bool animate)
        {
            double w = Math.Max(Height, _value * ActualWidth);
            if (ActualWidth <= 0) return;
            if (animate && Theme.Animations)
                _bar.BeginAnimation(WidthProperty, new DoubleAnimation(w, TimeSpan.FromSeconds(0.35)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else
            {
                _bar.BeginAnimation(WidthProperty, null);
                _bar.Width = w;
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.ProgressBar); }
    }

    /// <summary>Grande jauge ronde de l'installation : suit l'avancement réel, avec le pourcentage au milieu.</summary>
    class ProgressRing : FrameworkElement
    {
        static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(ProgressRing),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        readonly Color _color;
        public Color? TrackColor;
        double _value;

        public ProgressRing(int size, Color color)
        {
            Width = Theme.Px(size);
            Height = Theme.Px(size);
            _color = color;
            AutomationProperties.SetName(this, L.T("Avancement"));
        }

        /// <summary>De 0 à 1.</summary>
        public double Value
        {
            get { return _value; }
            set
            {
                _value = Math.Max(0, Math.Min(1, value));
                AutomationProperties.SetName(this, L.F("Avancement : {0} %", (int)Math.Round(_value * 100)));
                if (Theme.Animations)
                    BeginAnimation(ShownProperty, new DoubleAnimation(_value, TimeSpan.FromSeconds(0.5)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                else
                    SetValue(ShownProperty, _value);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            double shown = (double)GetValue(ShownProperty);
            double stroke = Math.Max(4, size * 0.1);
            double r = size / 2 - stroke / 2 - 1;
            var center = new Point(size / 2, size / 2);
            dc.DrawEllipse(null, new Pen(Theme.B(TrackColor ?? Theme.Track), stroke), center, r, r);
            if (shown > 0.003)
            {
                double angle = Math.Min(359.9, 360 * shown) * Math.PI / 180;
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(center.X, center.Y - r), false, false);
                    ctx.ArcTo(new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle)), new Size(r, r), 0, angle > Math.PI,
                              SweepDirection.Clockwise, true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(null, new Pen(Theme.B(_color), stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geo);
            }
            var text = new FormattedText((int)Math.Round(shown * 100) + " %", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(Font.Family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size * 0.22, Theme.B(Theme.Text),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.ProgressBar); }
    }

    /// <summary>Icône animée d'attente : loupe dans un cercle bleu clair, anneau avec un arc qui tourne.</summary>
    class AnalyseIcon : Grid
    {
        public AnalyseIcon() : this(112) { }

        public AnalyseIcon(int size)
        {
            double s = Theme.Px(size);
            Width = s;
            Height = s;
            double k = s / 112;
            Children.Add(new Ellipse { Stroke = Theme.B(Theme.Track), StrokeThickness = 4 * k, Margin = new Thickness(2 * k) });
            var arc = new Path
            {
                Data = Geometry.Parse("M56,4 A52,52 0 0 1 108,56"),
                Stroke = Theme.B(Theme.Accent),
                StrokeThickness = 4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            var box = new Viewbox { Child = new Canvas { Width = 112, Height = 112, Children = { arc } } };
            Children.Add(box);
            Motion.Spin(box, 1.0);
            Children.Add(new Ellipse { Fill = Theme.B(Theme.AccentLight), Margin = new Thickness(14 * k) });
            Children.Add(GdiIcon.Outline(24 * 2.4 * k, U.OutlineIcon.Magnifier, Theme.Accent, 1.7f));
            HorizontalAlignment = HorizontalAlignment.Left;
        }
    }

    // ───────────────────────────── Barre de gauche ─────────────────────────────

    /// <summary>
    /// Barre de gauche : nom de l'app, les 4 étapes (Analyse → Résultat → Installation → Terminé)
    /// avec une surbrillance qui glisse jusqu'à l'étape en cours, et des liens en bas.
    /// </summary>
    class StepSidebar : Border
    {
        static readonly U.OutlineIcon[] StepIcons = { U.OutlineIcon.Magnifier, U.OutlineIcon.List, U.OutlineIcon.Download, U.OutlineIcon.Check };
        readonly StepItem[] _items;
        readonly Border _highlight;
        readonly StackPanel _links = new StackPanel();
        readonly ContentControl _pc = new ContentControl { Focusable = false };
        int _current = -2;

        public StepSidebar()
        {
            Background = Theme.B(Theme.Surface);
            BorderBrush = Theme.B(Theme.Border);
            BorderThickness = new Thickness(0, 0, 1, 0);
            Width = Theme.Px(200);
            double pad = Theme.Px(20);
            var dock = new DockPanel { Margin = new Thickness(pad, Theme.Px(22), pad, Theme.Px(18)), LastChildFill = false };

            var title = new StackPanel { Orientation = Orientation.Horizontal, Height = Theme.Px(28) };
            var logo = new GdiIcon(Theme.Px(26), (g, r) => U.Icons.AppIcon(g, r));
            logo.Margin = new Thickness(0, 0, Theme.Px(10), 0);
            logo.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(logo);
            title.Children.Add(TextBlock.Plain("Scan Pilotes", Theme.Section, Theme.Text));
            DockPanel.SetDock(title, Dock.Top);
            dock.Children.Add(title);

            string[] names = { L.T("Analyse"), L.T("Résultat"), L.T("Installation"), L.T("Terminé") };
            var steps = new Grid { Margin = new Thickness(-Theme.Px(6), Theme.Px(30), -Theme.Px(6), 0) };
            _highlight = new Border
            {
                Height = Theme.Px(40),
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(8),
                Background = Theme.B(Theme.HighContrast ? Theme.WindowBg : Theme.AccentLight),
                Opacity = 0,
            };
            steps.Children.Add(_highlight);
            var list = new StackPanel();
            _items = new StepItem[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                _items[i] = new StepItem(i + 1, names[i], StepIcons[i]);
                _items[i].Margin = new Thickness(Theme.Px(6), 0, Theme.Px(6), Theme.Px(4));
                list.Children.Add(_items[i]);
            }
            steps.Children.Add(list);
            DockPanel.SetDock(steps, Dock.Top);
            dock.Children.Add(steps);
            AutomationProperties.SetName(list, L.T("Étapes"));

            DockPanel.SetDock(_pc, Dock.Bottom);
            dock.Children.Add(_pc);
            _links.Margin = new Thickness(0, 0, 0, Theme.Px(12));
            DockPanel.SetDock(_links, Dock.Bottom);
            dock.Children.Add(_links);
            Child = dock;
        }

        /// <summary>L'étape affichée (-1 : aucune).</summary>
        public int Step { get { return Math.Max(-1, _current); } }

        /// <summary>Étape en cours (0 = Analyse … 3 = Terminé), -1 pour n'en montrer aucune.</summary>
        public void SetStep(int current)
        {
            for (int i = 0; i < _items.Length; i++)
                _items[i].State = current < 0 ? U.StepState.Upcoming
                                : i < current ? U.StepState.Done : i == current ? U.StepState.Current : U.StepState.Upcoming;
            if (current == _current) return;
            double step = Theme.Px(40) + Theme.Px(4);
            if (current >= 0 && _current < 0) Motion.Translate(_highlight).Y = current * step;   // première fois : pas de glissement depuis le haut
            Motion.SlideTo(_highlight, Math.Max(0, current) * step, current >= 0 ? 1 : 0);
            _current = current;
        }

        /// <summary>Nom du PC, affiché tout en bas (null pour le masquer).</summary>
        public void SetPcName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                _pc.Content = null;
                return;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            GdiIcon icon = GdiIcon.Outline(Theme.Px(16), U.OutlineIcon.Monitor, Theme.TextSecondary, 1.9f);
            icon.Margin = new Thickness(Theme.Px(4), 0, Theme.Px(8), 0);
            row.Children.Add(icon);
            WpfText t = TextBlock.Plain(name, Theme.Caption, Theme.TextSecondary);
            t.MaxWidth = Theme.Px(130);
            row.Children.Add(t);
            AutomationProperties.SetName(row, "Ce PC : " + name);
            _pc.Content = row;
        }

        /// <summary>Liens en bas de la barre (« Voir le détail »…), du haut vers le bas.</summary>
        public void SetLinks(params UIElement[] links)
        {
            _links.Children.Clear();
            foreach (UIElement c in links)
                if (c != null)
                {
                    var fe = c as FrameworkElement;
                    if (fe != null) fe.HorizontalAlignment = HorizontalAlignment.Left;
                    _links.Children.Add(c);
                }
        }
    }

    /// <summary>Une étape de la barre de gauche : pastille (icône, ou coche quand elle est finie) et nom.</summary>
    class StepItem : DockPanel
    {
        readonly int _number;
        readonly string _name;
        readonly U.OutlineIcon _icon;
        readonly Grid _dot = new Grid();
        readonly WpfText _text;
        U.StepState _state = (U.StepState)(-1);

        public StepItem(int number, string name, U.OutlineIcon icon)
        {
            _number = number;
            _name = name;
            _icon = icon;
            Height = Theme.Px(40);
            double d = Theme.Px(26);
            _dot.Width = d;
            _dot.Height = d;
            _dot.Margin = new Thickness(Theme.Px(6), 0, Theme.Px(12), 0);
            Children.Add(_dot);
            _text = TextBlock.Plain(name, Theme.Body, Theme.TextSecondary);
            Children.Add(_text);
            State = U.StepState.Upcoming;
        }

        public U.StepState State
        {
            set
            {
                if (value == _state) return;
                _state = value;
                _dot.Children.Clear();
                double d = _dot.Width;
                if (value == U.StepState.Current)
                {
                    _dot.Children.Add(new Ellipse { Fill = Theme.B(Theme.Accent) });
                    _dot.Children.Add(GdiIcon.Outline(d * 0.56, _icon, Theme.OnAccent, 2.3f));
                    _text.Foreground = Theme.B(Theme.Text);
                    _text.FontWeight = Theme.ItemTitle.Weight;
                }
                else if (value == U.StepState.Done)
                {
                    _dot.Children.Add(new Ellipse { Stroke = Theme.B(Theme.GreenText), StrokeThickness = Math.Max(1.5, Theme.Px(2)) });
                    _dot.Children.Add(new Viewbox
                    {
                        Width = d,
                        Height = d,
                        Child = new Path { Width = 24, Height = 24, Data = Geometry.Parse("M7,12.5 L10.5,16 L17.5,8.5"), Stroke = Theme.B(Theme.GreenText),
                                           StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                                           StrokeLineJoin = PenLineJoin.Round },
                    });
                    _text.Foreground = Theme.B(Theme.GreenText);
                    _text.FontWeight = Theme.Body.Weight;
                }
                else
                {
                    _dot.Children.Add(new Ellipse { Stroke = Theme.B(Theme.Neutral), StrokeThickness = Math.Max(1.5, Theme.Px(1.5)) });
                    _dot.Children.Add(GdiIcon.Outline(d * 0.52, _icon, Theme.TextSecondary, 2.1f));
                    _text.Foreground = Theme.B(Theme.TextSecondary);
                    _text.FontWeight = Theme.Body.Weight;
                }
                AutomationProperties.SetName(this, L.F("Étape {0} : {1}", _number, _name) + (value == U.StepState.Done ? L.T(", terminée")
                                                   : value == U.StepState.Current ? L.T(", en cours") : ""));
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this, AutomationControlType.ListItem); }
    }
}
