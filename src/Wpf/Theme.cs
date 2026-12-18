using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using U = ScanPilotes.Ui;

namespace ScanPilotes.Wpf
{
    /// <summary>Une police de la fiche de style : taille en unités WPF (1/96 de pouce) et graisse.</summary>
    class Font
    {
        public static readonly FontFamily Family = new FontFamily("Segoe UI");
        public readonly double Size;
        public readonly FontWeight Weight;

        public Font(double points, bool semibold)
        {
            Size = points * 96.0 / 72.0 * U.Theme.TextScale;
            Weight = semibold ? FontWeights.SemiBold : FontWeights.Normal;
        }

        /// <summary>Hauteur d'une ligne de texte (Segoe UI).</summary>
        public double LineHeight { get { return Math.Ceiling(Size * 1.33); } }
    }

    /// <summary>
    /// La fiche de style de l'interface WPF. Les couleurs viennent de la palette de l'app (ScanPilotes.Ui.Theme :
    /// clair, sombre, contraste élevé, couleur de Windows) ; les tailles sont en unités WPF, que Windows agrandit
    /// lui-même selon l'écran. Seule la « taille du texte » de Windows (Accessibilité) est appliquée ici, par Px().
    /// </summary>
    static class Theme
    {
        public static Font Title, Section, Intro, ButtonFont, Body, ItemTitle, Caption;

        public static void Init()
        {
            Title = new Font(20, true);
            Section = new Font(12, true);
            Intro = new Font(11, false);
            ButtonFont = new Font(11, true);
            Body = new Font(10, false);
            ItemTitle = new Font(10, true);
            Caption = new Font(9, false);
        }

        /// <summary>Taille pensée pour 100 % → unités WPF (suit la taille du texte de Windows).</summary>
        public static double Px(double value)
        {
            return Math.Round(value * U.Theme.TextScale);
        }

        public static bool Dark { get { return U.Theme.Dark; } }
        public static bool HighContrast { get { return U.Theme.HighContrast; } }
        /// <summary>Animations voulues (coupées par Windows, « Effets d'animation », ou en contraste élevé).</summary>
        public static bool Animations { get { return U.Theme.Animations; } }

        public static Color WindowBg { get { return C(U.Theme.WindowBg); } }
        public static Color Surface { get { return C(U.Theme.Surface); } }
        public static Color Border { get { return C(U.Theme.Border); } }
        public static Color ControlBorder { get { return C(U.Theme.ControlBorder); } }
        public static Color Separator { get { return C(U.Theme.Separator); } }
        public static Color Text { get { return C(U.Theme.Text); } }
        public static Color TextSecondary { get { return C(U.Theme.TextSecondary); } }
        public static Color Accent { get { return C(U.Theme.Accent); } }
        public static Color AccentHover { get { return C(U.Theme.AccentHover); } }
        public static Color AccentPressed { get { return C(U.Theme.AccentPressed); } }
        public static Color OnAccent { get { return C(U.Theme.OnAccent); } }
        public static Color AccentLight { get { return C(U.Theme.AccentLight); } }
        public static Color Link { get { return C(U.Theme.Link); } }
        public static Color LinkHover { get { return C(U.Theme.LinkHover); } }
        public static Color LinkPressed { get { return C(U.Theme.LinkPressed); } }
        public static Color Orange { get { return C(U.Theme.Orange); } }
        public static Color OrangeText { get { return C(U.Theme.OrangeText); } }
        public static Color Green { get { return C(U.Theme.Green); } }
        public static Color GreenText { get { return C(U.Theme.GreenText); } }
        public static Color Red { get { return C(U.Theme.Red); } }
        public static Color RedText { get { return C(U.Theme.RedText); } }
        public static Color Neutral { get { return C(U.Theme.Neutral); } }
        public static Color Waiting { get { return C(U.Theme.Waiting); } }
        public static Color Track { get { return C(U.Theme.Track); } }
        public static Color OnBadge { get { return C(U.Theme.OnBadge); } }
        public static Color Focus { get { return C(U.Theme.Focus); } }
        public static Color RowHover { get { return C(U.Theme.RowHover); } }
        public static Color SecondaryHover { get { return C(U.Theme.SecondaryHover); } }
        public static Color SecondaryHoverBorder { get { return C(U.Theme.SecondaryHoverBorder); } }

        public static Color C(System.Drawing.Color c)
        {
            return Color.FromArgb(c.A, c.R, c.G, c.B);
        }

        public static System.Drawing.Color D(Color c)
        {
            return System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        }

        public static Color Rgb(int rgb)
        {
            return Color.FromRgb((byte)((rgb >> 16) & 255), (byte)((rgb >> 8) & 255), (byte)(rgb & 255));
        }

        public static SolidColorBrush B(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        static string Hex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B);
        }

        // ───────────────────────────── Styles (boutons, liens, cases, barre de défilement) ─────────────────────────────

        static ResourceDictionary _styles;

        /// <summary>L'apparence a changé : les styles seront relus avec les nouvelles couleurs.</summary>
        public static void ResetStyles() { _styles = null; }

        /// <summary>Les styles de l'app, écrits en XAML et lus au démarrage (pas besoin du SDK pour compiler).</summary>
        public static ResourceDictionary Styles
        {
            get
            {
                if (_styles == null) _styles = (ResourceDictionary)XamlReader.Parse(StylesXaml());
                return _styles;
            }
        }

        public static Style Style(string key)
        {
            return (Style)Styles[key];
        }

        static string StylesXaml()
        {
            bool anim = Animations;
            var sb = new StringBuilder();
            sb.Append(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                                         xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>");

            // Contour de focus clavier : 2 px, arrondi, autour du contrôle.
            sb.Append(@"
<Style x:Key='Focus'>
  <Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Rectangle Margin='-3' RadiusX='7' RadiusY='7' Stroke='#FOCUS#' StrokeThickness='2' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter>
</Style>");

            // Le même, à l'intérieur (lignes d'une carte : dehors, il serait coupé par le bord).
            sb.Append(@"
<Style x:Key='FocusInside'>
  <Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Rectangle Margin='2' RadiusX='6' RadiusY='6' Stroke='#FOCUS#' StrokeThickness='2' SnapsToDevicePixels='True'/>
  </ControlTemplate></Setter.Value></Setter>
</Style>");

            // Boutons : principal (bleu), grand (accueil), secondaire (blanc).
            string press = anim ? @"
      <Trigger.EnterActions><BeginStoryboard><Storyboard>
        <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='0.97' Duration='0:0:0.08'/>
        <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='0.97' Duration='0:0:0.08'/>
      </Storyboard></BeginStoryboard></Trigger.EnterActions>
      <Trigger.ExitActions><BeginStoryboard><Storyboard>
        <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='1' Duration='0:0:0.12'/>
        <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='1' Duration='0:0:0.12'/>
      </Storyboard></BeginStoryboard></Trigger.ExitActions>" : "";
            string shadow = anim && !HighContrast ? @"
      <Trigger.EnterActions><BeginStoryboard><Storyboard>
        <DoubleAnimation Storyboard.TargetName='sh' Storyboard.TargetProperty='Opacity' To='0.35' Duration='0:0:0.15'/>
      </Storyboard></BeginStoryboard></Trigger.EnterActions>
      <Trigger.ExitActions><BeginStoryboard><Storyboard>
        <DoubleAnimation Storyboard.TargetName='sh' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.2'/>
      </Storyboard></BeginStoryboard></Trigger.ExitActions>" : "";

            foreach (string kind in new[] { "Primary", "Secondary" })
            {
                bool primary = kind == "Primary";
                sb.Append(@"
<Style x:Key='" + kind + @"' TargetType='Button'>
  <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Foreground' Value='" + (primary ? "#ONACCENT#" : "#TEXT#") + @"'/>
  <Setter Property='Background' Value='" + (primary ? "#ACCENT#" : "#SURFACE#") + @"'/>
  <Setter Property='BorderBrush' Value='" + (primary ? "Transparent" : "#CONTROLBORDER#") + @"'/>
  <Setter Property='BorderThickness' Value='" + (primary ? "0" : "1") + @"'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='Button'>
      <Grid RenderTransformOrigin='0.5,0.5'>
        <Grid.RenderTransform><ScaleTransform x:Name='sc'/></Grid.RenderTransform>
        " + (primary ? @"<Border x:Name='sh' CornerRadius='8' Background='#ACCENT#' Opacity='0' Margin='2,4,2,-2'>
          <Border.Effect><BlurEffect Radius='10'/></Border.Effect></Border>" : "") + @"
        <Border x:Name='bd' CornerRadius='" + (primary ? "8" : "6") + @"' Background='{TemplateBinding Background}'
                BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' SnapsToDevicePixels='True'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='{TemplateBinding Padding}' RecognizesAccessKey='False'/>
        </Border>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
          <Setter TargetName='bd' Property='Background' Value='" + (primary ? "#ACCENTHOVER#" : "#SECONDARYHOVER#") + @"'/>
          " + (primary ? "" : "<Setter TargetName='bd' Property='BorderBrush' Value='#SECONDARYHOVERBORDER#'/>") + (primary ? shadow : "") + @"
        </Trigger>
        <Trigger Property='IsPressed' Value='True'>
          <Setter TargetName='bd' Property='Background' Value='" + (primary ? "#ACCENTPRESSED#" : "#SECONDARYPRESSED#") + @"'/>" + press + @"
        </Trigger>
        <Trigger Property='IsEnabled' Value='False'>
          <Setter TargetName='bd' Property='Background' Value='" + (primary ? "#DISABLED#" : "#ROWHOVER#") + @"'/>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>");
            }

            // Lien bleu : souligné au survol.
            sb.Append(@"
<Style x:Key='Link' TargetType='Button'>
  <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Foreground' Value='#LINK#'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='Button'>
      <Border Background='Transparent' Padding='{TemplateBinding Padding}'>
        <ContentPresenter VerticalAlignment='Center' RecognizesAccessKey='False'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#LINKHOVER#'/><Setter Property='Tag' Value='hover'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter Property='Foreground' Value='#LINKPRESSED#'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>");

            // Bouton « plat » (tuiles, lignes cliquables) : le contenu dessine lui-même son survol.
            sb.Append(@"
<Style x:Key='Plain' TargetType='Button'>
  <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='Button'>
      <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' RecognizesAccessKey='False'/>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>");

            // Interrupteur : le texte à gauche, la pastille à droite (bleue, rond à droite = activé).
            sb.Append(@"
<Style x:Key='Switch' TargetType='CheckBox'>
  <Setter Property='FocusVisualStyle' Value='{StaticResource FocusInside}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='CheckBox'>
      <Border x:Name='row' Background='Transparent'>
        <DockPanel>
          <Border x:Name='pill' DockPanel.Dock='Right' Width='#P40#' Height='#P20#' CornerRadius='#P10#' Background='Transparent' BorderBrush='#NEUTRAL#'
                  BorderThickness='1.5' VerticalAlignment='Center' Margin='#P12#,0,#P14#,0'>
            <Ellipse x:Name='dot' Width='#P12#' Height='#P12#' Fill='#NEUTRAL#' HorizontalAlignment='Left' Margin='#P3#,0' VerticalAlignment='Center'/>
          </Border>
          <ContentPresenter VerticalAlignment='Center' RecognizesAccessKey='False'/>
        </DockPanel>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='row' Property='Background' Value='#ROWHOVER#'/></Trigger>
        <Trigger Property='IsChecked' Value='True'>
          <Setter TargetName='pill' Property='Background' Value='#ACCENT#'/>
          <Setter TargetName='pill' Property='BorderBrush' Value='#ACCENT#'/>
          <Setter TargetName='dot' Property='Fill' Value='#ONACCENT#'/>
          <Setter TargetName='dot' Property='HorizontalAlignment' Value='Right'/>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>");

            // Case à cocher : carré arrondi de 18 px, bleu et coché, ou blanc avec un contour assez foncé (3:1).
            sb.Append(@"
<Style x:Key='Toggle' TargetType='CheckBox'>
  <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='CheckBox'>
      <DockPanel Background='Transparent' Margin='0,4'>
        <Border x:Name='box' Width='#P18#' Height='#P18#' CornerRadius='4' Background='#SURFACE#' BorderBrush='#NEUTRAL#'
                BorderThickness='1.5' VerticalAlignment='Center' SnapsToDevicePixels='True'>
          <Viewbox>
            <Path x:Name='ck' Width='24' Height='24' Data='M6,12.5 L10.2,16.7 L18.5,8' Stroke='#ONACCENT#' StrokeThickness='2.6'
                  StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Hidden'/>
          </Viewbox>
        </Border>
        <ContentPresenter Margin='#P10#,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
      </DockPanel>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#TEXT#'/></Trigger>
        <Trigger Property='IsChecked' Value='True'>
          <Setter TargetName='box' Property='Background' Value='#ACCENT#'/>
          <Setter TargetName='box' Property='BorderThickness' Value='0'/>
          <Setter TargetName='ck' Property='Visibility' Value='Visible'/>
        </Trigger>
        <MultiTrigger>
          <MultiTrigger.Conditions><Condition Property='IsChecked' Value='True'/><Condition Property='IsMouseOver' Value='True'/></MultiTrigger.Conditions>
          <Setter TargetName='box' Property='Background' Value='#ACCENTHOVER#'/>
        </MultiTrigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>");

            // Zone qui défile : la barre flotte par-dessus le bord droit (le contenu garde toute sa largeur).
            sb.Append(@"
<Style x:Key='Scroll' TargetType='ScrollViewer'>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='ScrollViewer'>
      <Grid>
        <ScrollContentPresenter CanContentScroll='{TemplateBinding CanContentScroll}'/>
        <ScrollBar x:Name='PART_VerticalScrollBar' HorizontalAlignment='Right' Maximum='{TemplateBinding ScrollableHeight}'
                   ViewportSize='{TemplateBinding ViewportHeight}' Value='{TemplateBinding VerticalOffset}'
                   Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}' Margin='0,0,8,0'/>
      </Grid>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>");

            // Barre de défilement fine (6 px, sans flèches).
            sb.Append(@"
<Style x:Key='Thumb' TargetType='Thumb'>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='Thumb'>
      <Border x:Name='t' CornerRadius='3' Background='#NEUTRAL#' Opacity='0.55' Width='6' HorizontalAlignment='Center'/>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Opacity' Value='0.9'/></Trigger>
        <Trigger Property='IsDragging' Value='True'><Setter TargetName='t' Property='Opacity' Value='1'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>
<Style x:Key='PageButton' TargetType='RepeatButton'>
  <Setter Property='Focusable' Value='False'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
  </Setter.Value></Setter>
</Style>
<Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='12'/>
  <Setter Property='MinWidth' Value='12'/>
  <Setter Property='Template'><Setter.Value>
    <ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='0,4'>
        <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource PageButton}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
        <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource PageButton}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
        <Track.Thumb><Thumb Style='{StaticResource Thumb}'/></Track.Thumb>
      </Track>
    </ControlTemplate>
  </Setter.Value></Setter>
</Style>
</ResourceDictionary>");

            string xaml = sb.ToString();
            // #P18# : 18 unités, agrandies avec la taille du texte de Windows.
            xaml = System.Text.RegularExpressions.Regex.Replace(xaml, @"#P(\d+)#", m => Px(int.Parse(m.Groups[1].Value)).ToString(System.Globalization.CultureInfo.InvariantCulture));
            xaml = xaml.Replace("#FOCUS#", Hex(Focus)).Replace("#ONACCENT#", Hex(OnAccent)).Replace("#TEXT#", Hex(Text))
                       .Replace("#ACCENTHOVER#", Hex(AccentHover)).Replace("#ACCENTPRESSED#", Hex(AccentPressed)).Replace("#ACCENT#", Hex(Accent))
                       .Replace("#SURFACE#", Hex(Surface)).Replace("#CONTROLBORDER#", Hex(ControlBorder))
                       .Replace("#SECONDARYHOVERBORDER#", Hex(SecondaryHoverBorder)).Replace("#SECONDARYHOVER#", Hex(SecondaryHover))
                       .Replace("#SECONDARYPRESSED#", Hex(C(U.Theme.SecondaryPressed))).Replace("#DISABLED#", Hex(C(U.Theme.Disabled)))
                       .Replace("#ROWHOVER#", Hex(RowHover)).Replace("#LINKHOVER#", Hex(LinkHover)).Replace("#LINKPRESSED#", Hex(LinkPressed))
                       .Replace("#LINK#", Hex(Link)).Replace("#NEUTRAL#", Hex(Neutral));
            return xaml;
        }
    }
}
