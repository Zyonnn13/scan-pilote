using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace ScanPilotes.Ui
{
    /// <summary>
    /// Couleurs, polices et tailles de la fiche de style (Claude Design).
    /// Mesures en px à 100 % : toujours passer par Px(). Polices en points.
    /// </summary>
    static class Theme
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>
        /// Windows 11 : barre de titre de la même couleur que la fenêtre, claire ou sombre.
        /// En contraste élevé, Windows garde ses propres couleurs de barre de titre.
        /// </summary>
        public static void ApplyTitleBar(IntPtr handle)
        {
            if (HighContrast) return;
            try
            {
                int dark = Dark ? 1 : 0;
                // Windows 10 avant la version 2004 : l'attribut s'appelait 19.
                if (DwmSetWindowAttribute(handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(handle, 19, ref dark, 4);
                int caption = ColorTranslator.ToWin32(WindowBg);
                DwmSetWindowAttribute(handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Text);
                DwmSetWindowAttribute(handle, 36, ref text, 4);
            }
            catch { }
        }

        /// <summary>Facteur d'agrandissement total : écran × taille du texte de Windows (1 = 100 %).</summary>
        public static float Scale = 1f;
        /// <summary>Agrandissement de l'écran seul (1.5 = 150 %).</summary>
        public static float DpiScale = 1f;
        /// <summary>Réglage « Taille du texte » de Windows (Accessibilité), de 1 à 2,25.</summary>
        public static float TextScale = 1f;
        public static bool Dark;
        /// <summary>Un thème à contraste élevé de Windows est actif : on utilise ses couleurs.</summary>
        public static bool HighContrast;

        public static Color WindowBg, Surface, Border, ControlBorder, Separator, Text, TextSecondary;
        public static Color Accent, AccentHover, AccentPressed, OnAccent, OnAccentPressed, AccentLight;
        public static Color Link, LinkHover, LinkPressed;
        public static Color Orange, OrangeText, OrangeLight, Green, GreenText, Red, RedText;
        public static Color Neutral, Waiting, Track, OnBadge, Focus, RowHover, Disabled;
        public static Color SecondaryHover, SecondaryHoverBorder, SecondaryPressed, SecondaryPressedText;

        public static Font Title, Section, Intro, ButtonFont, Body, ItemTitle, Caption;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        /// <param name="forceDark">true/false pour forcer un mode, null pour suivre Windows.</param>
        /// <param name="forceHighContrast">Pour l'aperçu des écrans : forcer le contraste élevé (null = suivre Windows).</param>
        /// <param name="forceTextScale">Pour l'aperçu des écrans : forcer la taille du texte (null = suivre Windows).</param>
        public static void Init(bool? forceDark, bool? forceHighContrast = null, float? forceTextScale = null, bool windowsAccent = false)
        {
            float scale;
            try
            {
                scale = GetDpiForSystem() / 96f;
            }
            catch
            {
                try
                {
                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                        scale = g.DpiX / 96f;
                }
                catch
                {
                    scale = 1f;
                }
            }

            TextScale = forceTextScale ?? SystemTextScale();
            HighContrast = forceHighContrast ?? (forceDark == null && System.Windows.Forms.SystemInformation.HighContrast);
            if (HighContrast)
            {
                HighContrastPalette();
            }
            else
            {
                Dark = forceDark ?? SystemUsesDarkTheme();
                if (Dark) DarkPalette();
                else LightPalette();
                if (windowsAccent) ApplyWindowsAccent();
            }
            SetScale(scale);
        }

        /// <summary>
        /// Change l'agrandissement (fenêtre déplacée sur un écran à 150 %…) et recrée les polices.
        /// Les polices sont créées en pixels pour suivre l'écran où se trouve la fenêtre.
        /// </summary>
        public static void SetScale(float dpiScale)
        {
            DpiScale = dpiScale <= 0 ? 1f : dpiScale;
            Scale = DpiScale * TextScale;
            Title = Pt("Segoe UI Semibold", 20f);
            Section = Pt("Segoe UI Semibold", 12f);
            Intro = Pt("Segoe UI", 11f);
            ButtonFont = Pt("Segoe UI Semibold", 11f);
            Body = Pt("Segoe UI", 10f);
            ItemTitle = Pt("Segoe UI Semibold", 10f);
            Caption = Pt("Segoe UI", 9f);
        }

        static void LightPalette()
        {
            WindowBg = C(0xF3F3F3); Surface = C(0xFFFFFF); Border = C(0xE5E5E5); ControlBorder = C(0x858585);   // contour des boutons : contraste ≥ 3:1
            Separator = C(0xEDEDED); Text = C(0x1A1A1A); TextSecondary = C(0x5C5C5C);
            Accent = C(0x0F6CBD); AccentHover = C(0x115EA3); AccentPressed = C(0x0F548C);
            OnAccent = C(0xFFFFFF); OnAccentPressed = C(0xE0ECF8); AccentLight = C(0xEBF3FC);
            Link = C(0x0F6CBD); LinkHover = C(0x115EA3); LinkPressed = C(0x0F548C);
            Orange = C(0xF7630C); OrangeText = C(0xBC4B09); OrangeLight = C(0xFDF0E7);
            Green = C(0x107C10); GreenText = C(0x107C10); Red = C(0xC42B1C); RedText = C(0xC42B1C);
            Neutral = C(0x8A8A8A); Waiting = C(0x8A8A8A); Track = C(0xE0E0E0); OnBadge = C(0xFFFFFF);
            Focus = C(0x1A1A1A); RowHover = C(0xF7F7F7); Disabled = C(0xC8C8C8);
            SecondaryHover = C(0xF0F6FC); SecondaryHoverBorder = C(0x0F6CBD);
            SecondaryPressed = C(0xEFEFEF); SecondaryPressedText = C(0x5C5C5C);
        }

        /// <summary>
        /// Thème à contraste élevé de Windows : uniquement les couleurs choisies par l'utilisateur.
        /// Orange, vert et rouge deviennent la couleur du texte : les icônes (coche, croix, point d'exclamation)
        /// et les mots (« Installé », « Échec »…) portent déjà le sens.
        /// </summary>
        static void HighContrastPalette()
        {
            Color bg = SystemColors.Window, fg = SystemColors.WindowText, gray = SystemColors.GrayText;
            Color hl = SystemColors.Highlight, onHl = SystemColors.HighlightText, link = SystemColors.HotTrack;
            Dark = bg.GetBrightness() < 0.5f;
            WindowBg = bg; Surface = bg; Border = fg; ControlBorder = fg; Separator = gray;
            Text = fg; TextSecondary = fg;
            Accent = hl; AccentHover = hl; AccentPressed = hl;
            OnAccent = onHl; OnAccentPressed = onHl; AccentLight = bg;
            Link = link; LinkHover = link; LinkPressed = link;
            Orange = fg; OrangeText = fg; OrangeLight = bg;
            Green = fg; GreenText = fg; Red = fg; RedText = fg;
            Neutral = fg; Waiting = gray; Track = gray; OnBadge = bg;
            Focus = fg; RowHover = bg; Disabled = gray;
            SecondaryHover = bg; SecondaryHoverBorder = hl;
            SecondaryPressed = bg; SecondaryPressedText = fg;
        }

        /// <summary>Paramètres → Accessibilité → Taille du texte (100 à 225 %).</summary>
        static float SystemTextScale()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility"))
                {
                    object v = k != null ? k.GetValue("TextScaleFactor") : null;
                    if (v is int) return Math.Max(100, Math.Min(225, (int)v)) / 100f;
                }
            }
            catch { }
            return 1f;
        }

        static void DarkPalette()
        {
            WindowBg = C(0x202020); Surface = C(0x2B2B2B); Border = C(0x3A3A3A); ControlBorder = C(0x858585);
            Separator = C(0x363636); Text = C(0xFFFFFF); TextSecondary = C(0xC8C8C8);
            Accent = C(0x4CC2FF); AccentHover = C(0x47B1E8); AccentPressed = C(0x42A1D2);
            OnAccent = C(0x000000); OnAccentPressed = C(0x1A1A1A); AccentLight = C(0x1F3A4D);
            Link = C(0x60CDFF); LinkHover = C(0x4CC2FF); LinkPressed = C(0x42A1D2);
            Orange = C(0xFF8A3D); OrangeText = C(0xFFA466); OrangeLight = C(0x46301F);
            Green = C(0x6CCB5F); GreenText = C(0x6CCB5F); Red = C(0xFF99A4); RedText = C(0xFF99A4);
            Neutral = C(0x9A9A9A); Waiting = C(0x858585); Track = C(0x3D3D3D); OnBadge = C(0x1A1A1A);
            Focus = C(0xFFFFFF); RowHover = C(0x323232); Disabled = C(0x4A4A4A);
            SecondaryHover = C(0x1F3A4D); SecondaryHoverBorder = C(0x4CC2FF);
            SecondaryPressed = C(0x272727); SecondaryPressedText = C(0xC8C8C8);
        }

        /// <summary>
        /// Couleur d'accentuation choisie dans Windows (Personnalisation → Couleurs), comme les applis de Windows 11 :
        /// foncée en mode clair, claire en mode sombre. Gardée seulement si le texte reste bien lisible dessus.
        /// </summary>
        static void ApplyWindowsAccent()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var palette = k != null ? k.GetValue("AccentPalette") as byte[] : null;
                    Color[] colors = AccentColors(palette, Dark, WindowBg, Surface);
                    if (colors == null) return;
                    Accent = colors[0]; AccentHover = colors[1]; AccentPressed = colors[2];
                    Link = colors[3]; LinkHover = colors[4]; LinkPressed = colors[2];
                    AccentLight = colors[5];
                    SecondaryHover = colors[5]; SecondaryHoverBorder = colors[0];
                }
            }
            catch { }
        }

        /// <summary>
        /// Couleurs tirées de la palette d'accentuation de Windows (8 couleurs de 4 octets : très clair → très foncé) :
        /// bouton, survol, appui, lien, lien survolé, fond bleuté. Null si la palette manque ou si le contraste est insuffisant.
        /// </summary>
        internal static Color[] AccentColors(byte[] palette, bool dark, Color windowBg, Color surface)
        {
            if (palette == null || palette.Length < 28) return null;
            Func<int, Color> at = i => Color.FromArgb(255, palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2]);
            Color light3 = at(0), light2 = at(1), light1 = at(2), accentBase = at(3), dark1 = at(4), dark2 = at(5);
            Color[] c;
            if (dark)
                c = new[] { light2, Blend(light2, light1, 0.5f), light1, light3, light2, Blend(accentBase, surface, 0.75f) };
            else
                c = new[] { dark1, Blend(dark1, dark2, 0.5f), dark2, dark2, Blend(dark2, Color.Black, 0.15f), Blend(accentBase, surface, 0.9f) };
            Color onAccent = dark ? Color.Black : Color.White;
            if (Contrast(onAccent, c[0]) < 4.5 || Contrast(c[3], windowBg) < 4.5 || Contrast(c[3], surface) < 4.5) return null;
            return c;
        }

        /// <summary>Mélange : amount = part de « b » (0 = a, 1 = b).</summary>
        internal static Color Blend(Color a, Color b, float amount)
        {
            Func<int, int, int> mix = (x, y) => (int)Math.Round(x + (y - x) * amount);
            return Color.FromArgb(255, mix(a.R, b.R), mix(a.G, b.G), mix(a.B, b.B));
        }

        /// <summary>Rapport de contraste WCAG (1 à 21).</summary>
        internal static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        static double Luminance(Color c)
        {
            Func<int, double> ch = v =>
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            };
            return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SystemParametersInfo(int action, int param, ref bool value, int winIni);

        /// <summary>
        /// Les animations (fondus, anneau qui se remplit, coche qui se dessine) : coupées si Windows les coupe
        /// (Accessibilité → Effets d'animation) ou en contraste élevé.
        /// </summary>
        public static bool Animations
        {
            get
            {
                if (HighContrast) return false;
                try
                {
                    bool on = true;
                    const int SPI_GETCLIENTAREAANIMATION = 0x1042;
                    if (SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0)) return on;
                }
                catch { }
                return true;
            }
        }

        static Color C(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        /// <summary>Police de « size » points, convertie en pixels pour l'agrandissement courant.</summary>
        static Font Pt(string family, float size)
        {
            return new Font(family, size * 96f / 72f * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        static bool SystemUsesDarkTheme()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Convertit une taille pensée pour un écran à 100 % en pixels réels.</summary>
        public static int Px(float value)
        {
            return (int)Math.Round(value * Scale);
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    enum Glyph { Check, Exclamation, Cross, Dash, ArrowDown }
    enum OutlineIcon { Windows, Chip, Apps, Magnifier, Back, Info, Shield, List, Download, Check, Monitor, Sparkle, Person, Retry, Power, Battery }
    enum StatusIcon { None, Waiting, Running, Done, Todo, Failed, NotChecked }

    /// <summary>
    /// Les icônes du design, redessinées à partir de leurs tracés SVG (repère 24 × 24),
    /// pour ne dépendre d'aucune image.
    /// </summary>
    static class Icons
    {
        static GraphicsState Begin(Graphics g, RectangleF box, float viewBox)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / viewBox, box.Height / viewBox);
            return state;
        }

        static Pen MakePen(Color color, float width)
        {
            var pen = new Pen(color, width);
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            return pen;
        }

        static void Dot(Graphics g, Color color, float x, float y, float diameter)
        {
            using (var b = new SolidBrush(color))
                g.FillEllipse(b, x - diameter / 2, y - diameter / 2, diameter, diameter);
        }

        static void Lines(Graphics g, Pen pen, params float[] xy)
        {
            var points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            g.DrawLines(pen, points);
        }

        static void RoundRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(x, y, w, h), r))
                g.DrawPath(pen, path);
        }

        /// <summary>Pastille pleine avec un symbole (coche, !, croix…).</summary>
        public static void Badge(Graphics g, RectangleF box, Color fill, Glyph glyph, float glyphScale, float stroke)
        {
            GraphicsState state = Begin(g, box, 24);
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, 0, 0, 24, 24);
            g.TranslateTransform(12, 12);
            g.ScaleTransform(glyphScale, glyphScale);
            g.TranslateTransform(-12, -12);
            using (Pen pen = MakePen(Theme.OnBadge, stroke))
            {
                switch (glyph)
                {
                    case Glyph.Check: Lines(g, pen, 6, 12.5f, 10.2f, 16.7f, 18.5f, 8); break;
                    case Glyph.Cross:
                        g.DrawLine(pen, 7.5f, 7.5f, 16.5f, 16.5f);
                        g.DrawLine(pen, 16.5f, 7.5f, 7.5f, 16.5f);
                        break;
                    case Glyph.Dash: g.DrawLine(pen, 7.5f, 12, 16.5f, 12); break;
                    case Glyph.ArrowDown:
                        g.DrawLine(pen, 12, 5.5f, 12, 17.5f);
                        Lines(g, pen, 7, 12.5f, 12, 17.5f, 17, 12.5f);
                        break;
                    case Glyph.Exclamation:
                        g.DrawLine(pen, 12, 6.5f, 12, 13);
                        Dot(g, Theme.OnBadge, 12, 17.2f, stroke + 0.7f);
                        break;
                }
            }
            g.Restore(state);
        }

        /// <summary>Icône au trait (Windows, puce, applis, loupe, retour, info).</summary>
        public static void Outline(Graphics g, RectangleF box, OutlineIcon icon, Color color, float stroke)
        {
            GraphicsState state = Begin(g, box, 24);
            using (Pen pen = MakePen(color, stroke))
            {
                switch (icon)
                {
                    case OutlineIcon.Windows:
                        RoundRect(g, pen, 3.5f, 4.5f, 17, 15, 2);
                        g.DrawLine(pen, 3.5f, 8.5f, 20.5f, 8.5f);
                        break;
                    case OutlineIcon.Chip:
                        RoundRect(g, pen, 7, 7, 10, 10, 1.5f);
                        g.DrawLine(pen, 10, 3.5f, 10, 7); g.DrawLine(pen, 14, 3.5f, 14, 7);
                        g.DrawLine(pen, 10, 17, 10, 20.5f); g.DrawLine(pen, 14, 17, 14, 20.5f);
                        g.DrawLine(pen, 3.5f, 10, 7, 10); g.DrawLine(pen, 3.5f, 14, 7, 14);
                        g.DrawLine(pen, 17, 10, 20.5f, 10); g.DrawLine(pen, 17, 14, 20.5f, 14);
                        break;
                    case OutlineIcon.Apps:
                        RoundRect(g, pen, 4, 4, 7, 7, 1.5f); RoundRect(g, pen, 13, 4, 7, 7, 1.5f);
                        RoundRect(g, pen, 4, 13, 7, 7, 1.5f); RoundRect(g, pen, 13, 13, 7, 7, 1.5f);
                        break;
                    case OutlineIcon.Magnifier:
                        g.DrawEllipse(pen, 5, 5, 11, 11);
                        g.DrawLine(pen, 14.6f, 14.6f, 19, 19);
                        break;
                    case OutlineIcon.Back:
                        g.DrawLine(pen, 19, 12, 5.5f, 12);
                        Lines(g, pen, 11, 6.5f, 5.5f, 12, 11, 17.5f);
                        break;
                    case OutlineIcon.Shield:
                        Lines(g, pen, 12, 3.5f, 19.5f, 6.5f, 19.5f, 11.5f);
                        g.DrawBezier(pen, 19.5f, 11.5f, 19.5f, 16.5f, 16, 19.5f, 12, 20.8f);
                        g.DrawBezier(pen, 12, 20.8f, 8, 19.5f, 4.5f, 16.5f, 4.5f, 11.5f);
                        Lines(g, pen, 4.5f, 11.5f, 4.5f, 6.5f, 12, 3.5f);
                        break;
                    case OutlineIcon.Info:
                        g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                        g.DrawLine(pen, 12, 11, 12, 16.5f);
                        Dot(g, color, 12, 7.8f, stroke + 0.6f);
                        break;
                    case OutlineIcon.List:
                        g.DrawLine(pen, 9.5f, 6.5f, 19.5f, 6.5f);
                        g.DrawLine(pen, 9.5f, 12, 19.5f, 12);
                        g.DrawLine(pen, 9.5f, 17.5f, 19.5f, 17.5f);
                        Dot(g, color, 5, 6.5f, stroke + 0.8f);
                        Dot(g, color, 5, 12, stroke + 0.8f);
                        Dot(g, color, 5, 17.5f, stroke + 0.8f);
                        break;
                    case OutlineIcon.Download:
                        g.DrawLine(pen, 12, 3.5f, 12, 15);
                        Lines(g, pen, 7, 10.5f, 12, 15.5f, 17, 10.5f);
                        g.DrawLine(pen, 5, 20, 19, 20);
                        break;
                    case OutlineIcon.Check:
                        Lines(g, pen, 5, 12.5f, 9.8f, 17.3f, 19, 7.5f);
                        break;
                    case OutlineIcon.Monitor:
                        RoundRect(g, pen, 3.5f, 4.5f, 17, 11.5f, 1.5f);
                        g.DrawLine(pen, 12, 16, 12, 19.5f);
                        g.DrawLine(pen, 8, 19.5f, 16, 19.5f);
                        break;
                    case OutlineIcon.Sparkle:
                        Lines(g, pen, 12, 3.5f, 13.8f, 10.2f, 20.5f, 12, 13.8f, 13.8f, 12, 20.5f, 10.2f, 13.8f, 3.5f, 12, 10.2f, 10.2f, 12, 3.5f);
                        break;
                    case OutlineIcon.Person:
                        g.DrawEllipse(pen, 8, 3.5f, 8, 8);
                        g.DrawArc(pen, 4.5f, 14.5f, 15, 12, 180, 180);
                        break;
                    case OutlineIcon.Retry:
                        g.DrawArc(pen, 4, 4, 16, 16, -35, -290);
                        Lines(g, pen, 19.8f, 3.8f, 19.6f, 8.4f, 15, 8.2f);
                        break;
                    case OutlineIcon.Battery:
                        RoundRect(g, pen, 3, 7.5f, 15.5f, 9.5f, 2);
                        g.DrawLine(pen, 21.3f, 10.8f, 21.3f, 13.7f);
                        g.DrawLine(pen, 6.5f, 10.8f, 6.5f, 13.7f);
                        g.DrawLine(pen, 10, 10.8f, 10, 13.7f);
                        break;
                    case OutlineIcon.Power:
                        g.DrawLine(pen, 12, 3.5f, 12, 11);
                        g.DrawArc(pen, 4.5f, 5.5f, 15, 15, -50, 280);
                        break;
                }
            }
            g.Restore(state);
        }

        /// <summary>Icône d'état de 20 px (16 px dans les tuiles : passer small = true).</summary>
        public static void Status(Graphics g, RectangleF box, StatusIcon status, float angle, bool small)
        {
            float badgeStroke = small ? 3.75f : 3.43f;
            switch (status)
            {
                case StatusIcon.Waiting:
                {
                    GraphicsState state = Begin(g, box, 24);
                    using (var pen = new Pen(Theme.Waiting, 2.4f)) g.DrawEllipse(pen, 1.8f, 1.8f, 20.4f, 20.4f);
                    g.Restore(state);
                    break;
                }
                case StatusIcon.Running:
                {
                    GraphicsState state = Begin(g, box, 24);
                    using (var pen = new Pen(Theme.Track, 2.6f)) g.DrawEllipse(pen, 3, 3, 18, 18);
                    using (Pen pen = MakePen(Theme.Accent, 2.6f)) g.DrawArc(pen, 3, 3, 18, 18, angle, 90);
                    g.Restore(state);
                    break;
                }
                case StatusIcon.Done: Badge(g, box, Theme.Green, Glyph.Check, 0.7f, badgeStroke); break;
                case StatusIcon.Todo: Badge(g, box, Theme.Orange, Glyph.Exclamation, 0.7f, badgeStroke); break;
                case StatusIcon.Failed: Badge(g, box, Theme.Red, Glyph.Cross, 0.62f, small ? 3.75f : 3.87f); break;
                case StatusIcon.NotChecked: Badge(g, box, Theme.Neutral, Glyph.Dash, 0.7f, badgeStroke); break;
            }
        }

        /// <summary>Couleurs du logo : dégradé en diagonale, du haut à gauche vers le bas à droite.</summary>
        public static readonly Color LogoLight = Color.FromArgb(0x2B, 0x8B, 0xE0), LogoDark = Color.FromArgb(0x0F, 0x5C, 0xA8);

        /// <summary>
        /// Le logo de l'app (« l'écran validé ») : carré bleu arrondi, écran de PC et coche, en blanc (repère 256 × 256).
        /// Aux petites tailles, un dessin calé sur les pixels pour rester net (SmallGlyph).
        /// </summary>
        public static void AppIcon(Graphics g, RectangleF box)
        {
            GraphicsState state = Begin(g, box, 256);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, 256, 256), 60))
            using (var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(256, 256), LogoLight, LogoDark))
                g.FillPath(brush, path);
            g.Restore(state);
            AppGlyph(g, box, Color.White);
        }

        /// <summary>L'écran et la coche du logo, sans le carré bleu (écran de lancement).</summary>
        public static void AppGlyph(Graphics g, RectangleF box, Color color)
        {
            if (box.Width <= 26) { SmallGlyph(g, box, color); return; }
            GraphicsState state = Begin(g, box, 256);
            using (Pen pen = MakePen(color, 16))
            {
                RoundRect(g, pen, 56, 64, 144, 104, 16);
                g.DrawLine(pen, 128, 168, 128, 192);
                g.DrawLine(pen, 96, 196, 160, 196);
                Lines(g, pen, 98, 118, 118, 138, 158, 98);
            }
            g.Restore(state);
        }

        /// <summary>
        /// Petites tailles (barre des tâches, près de l'horloge) : dessin calé sur les pixels
        /// d'une grille 16 ou 24, pour un trait net au lieu d'un trait flou.
        /// </summary>
        static void SmallGlyph(Graphics g, RectangleF box, Color color)
        {
            bool tiny = box.Width < 20;
            float grid = tiny ? 16 : 24;
            GraphicsState state = Begin(g, box, grid);
            PixelOffsetMode offset = g.PixelOffsetMode;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var brush = new SolidBrush(color))
            {
                if (tiny)
                {
                    // écran 10 × 8, cadre de 1 px ; pied 2 px ; socle 6 px
                    g.FillRectangles(brush, new[] {
                        new RectangleF(3, 3, 10, 1), new RectangleF(3, 10, 10, 1),
                        new RectangleF(3, 4, 1, 6), new RectangleF(12, 4, 1, 6),
                        new RectangleF(7, 11, 2, 1), new RectangleF(5, 12, 6, 1) });
                    using (Pen check = MakePen(color, 1.7f)) Lines(g, check, 5.8f, 6.8f, 7.2f, 8.2f, 10.2f, 5.2f);
                }
                else
                {
                    // écran 16 × 12, cadre de 2 px ; pied 2 px ; socle 8 px
                    g.FillRectangles(brush, new[] {
                        new RectangleF(4, 4, 16, 2), new RectangleF(4, 14, 16, 2),
                        new RectangleF(4, 6, 2, 8), new RectangleF(18, 6, 2, 8),
                        new RectangleF(11, 16, 2, 2), new RectangleF(8, 18, 8, 2) });
                    using (Pen check = MakePen(color, 2f)) Lines(g, check, 8.5f, 10f, 10.8f, 12.3f, 15.5f, 7.6f);
                }
            }
            g.PixelOffsetMode = offset;
            g.Restore(state);
        }
    }
}
