using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

// Dessine le tutoriel illustré (une image par étape + une image complète) à envoyer avec l'app.
// Usage : .\tools\tutorial\tutoriel.ps1   → dossier tutoriel\
static class Tutoriel
{
    const int S = 1080;                                   // images carrées
    static readonly Color Bg = Hex(0xEEF4FB), Ink = Hex(0x1A1A1A), Gray = Hex(0x5C5C5C), Light = Hex(0xD9D9D9);
    static readonly Color Accent = Hex(0x0F6CBD), Orange = Hex(0xF7630C), Green = Hex(0x107C10), Win = Hex(0xF3F3F3);
    static readonly Color Ring = Hex(0xFF8A00);
    static Image _appIcon;

    /// <summary>La plus grande image d'un .ico (la version 256 px y est stockée en PNG).</summary>
    static Image LargestIconImage(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        int count = BitConverter.ToUInt16(data, 4), best = -1, bestSize = 0;
        for (int i = 0; i < count; i++)
        {
            int size = data[6 + i * 16] == 0 ? 256 : data[6 + i * 16];
            if (size > bestSize) { bestSize = size; best = i; }
        }
        int length = BitConverter.ToInt32(data, 6 + best * 16 + 8), offset = BitConverter.ToInt32(data, 6 + best * 16 + 12);
        var bytes = new byte[length];
        Array.Copy(data, offset, bytes, 0, length);
        bool png = bytes[0] == 0x89 && bytes[1] == 'P';
        return png ? Image.FromStream(new MemoryStream(bytes)) : new Icon(path, bestSize, bestSize).ToBitmap();
    }

    static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "tutoriel";
        En = args.Length > 3 && args[3] == "en";
        if (args.Length > 1) _appIcon = LargestIconImage(args[1]);
        Directory.CreateDirectory(outDir);

        var steps = new List<Action<Graphics>>
        {
            Step1, Step2, StepInstall, Step3, Step4, Step5, Step6, Step7, Step8,
        };
        var images = new List<Bitmap>();
        for (int i = 0; i < steps.Count; i++)
        {
            var bmp = new Bitmap(S, S);
            using (Graphics g = Prepare(bmp)) steps[i](g);
            bmp.Save(Path.Combine(outDir, "etape-" + (i + 1) + ".png"), ImageFormat.Png);
            images.Add(bmp);
        }
        SaveOverview(images, Path.Combine(outDir, "tutoriel-complet.png"));

        // Dessins seuls (sans titre ni texte) des étapes 3 à 8, affichés par l'app à sa première ouverture.
        if (args.Length > 2)
        {
            Directory.CreateDirectory(args[2]);
            var crop = new Rectangle(40, 215, 1000, 700);
            for (int i = 3; i < images.Count; i++)
                using (var small = new Bitmap(660, 660 * crop.Height / crop.Width))
                using (Graphics g = Prepare(small))
                {
                    g.DrawImage(images[i], new Rectangle(0, 0, small.Width, small.Height), crop, GraphicsUnit.Pixel);
                    small.Save(Path.Combine(args[2], "tuto-" + (En ? "en-" : "") + (i - 2) + ".png"), ImageFormat.Png);
                }
        }
        Console.WriteLine(steps.Count + " images dans " + Path.GetFullPath(outDir));
        return 0;
    }

    /// <summary>Vrai : textes en anglais (4e argument « en »).</summary>
    static bool En;

    static string Tr(string fr, string en)
    {
        return En ? en : fr;
    }

    static Graphics Prepare(Bitmap bmp)
    {
        Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Bg);
        return g;
    }

    // ───────────────────────────── Les étapes ─────────────────────────────

    static void Step1(Graphics g)
    {
        Header(g, 1, Tr("Double-cliquez sur Scan Pilotes", "Double-click Scan Pilotes"), Tr("Le fichier téléchargé (dans Téléchargements, par exemple).", "The file you downloaded (in Downloads, for example)."));
        Rectangle screen = Monitor(g);
        using (var b = new LinearGradientBrush(screen, Hex(0x3A7BD5), Hex(0x6FB1FC), 60f)) g.FillRectangle(b, screen);
        // Quelques icônes de bureau grisées
        for (int i = 0; i < 3; i++)
        {
            var r = new Rectangle(screen.X + 40, screen.Y + 36 + i * 120, 72, 72);
            Fill(g, Color.FromArgb(90, 255, 255, 255), Round(r, 14));
        }
        // L'icône de l'app au centre
        var icon = new Rectangle(screen.X + screen.Width / 2 - 70, screen.Y + 110, 140, 140);
        Fill(g, Color.FromArgb(70, 255, 255, 255), Round(Rectangle.Inflate(icon, 22, 22), 22));
        AppIcon(g, icon);
        Text(g, "ScanPilotes.exe", 22, Color.White, new Rectangle(icon.X - 100, icon.Bottom + 28, icon.Width + 200, 40), true, true);
        Cursor(g, new Point(icon.Right - 24, icon.Bottom - 20));
        Bubble(g, "×2", new Point(icon.Right + 90, icon.Y + 10), Orange);
    }

    static void Step2(Graphics g)
    {
        Header(g, 2, Tr("Windows vous avertit : c’est normal", "Windows warns you: that's normal"), Tr("Cliquez sur « Informations complémentaires », puis « Exécuter quand même ».", "Click “More info”, then “Run anyway”."));
        Rectangle screen = Monitor(g);
        g.FillRectangle(new SolidBrush(Hex(0x1C5FA8)), screen);
        int x = screen.X + 50, y = screen.Y + 40;
        Text(g, Tr("Windows a protégé votre ordinateur", "Windows protected your PC"), 26, Color.White, new Rectangle(x, y, screen.Width - 100, 44), false, true);
        Bars(g, x, y + 66, new[] { 560, 500, 380 }, Color.FromArgb(130, 255, 255, 255), 14, 26);
        var link = new Rectangle(x, y + 160, 420, 34);
        Text(g, Tr("Informations complémentaires", "More info"), 18, Color.White, link, false, false, true);
        Highlight(g, Rectangle.Inflate(link, 14, 10), "1");
        var run = new Rectangle(screen.Right - 350, screen.Bottom - 90, 280, 56);
        Fill(g, Hex(0x1C5FA8), Round(run, 4));
        using (var p = new Pen(Color.White, 2)) g.DrawPath(p, Round(run, 4));
        Text(g, Tr("Exécuter quand même", "Run anyway"), 17, Color.White, run, true);
        Highlight(g, Rectangle.Inflate(run, 12, 12), "2");
        Cursor(g, Corner(run));
        Note(g, Tr("ça n’arrive qu’au premier lancement.", "this only happens the first time."));
    }

    static void StepInstall(Graphics g)
    {
        Header(g, 3, Tr("Cliquez sur « Installer »", "Click “Install”"), Tr("Scan Pilotes s’installe sur votre PC, comme une vraie appli. Ça prend 2 secondes.", "Scan Pilotes installs on your PC like a real app. It takes 2 seconds."));
        Rectangle w = AppWindow(g, 0, new[] { Tr("Bienvenue", "Welcome"), "Installation", Tr("Terminé", "Done") }, Tr("Installer Scan Pilotes", "Install Scan Pilotes"));
        Text(g, Tr("Installer Scan Pilotes", "Install Scan Pilotes"), 26, Ink, new Rectangle(w.X + 40, w.Y + 40, w.Width - 80, 48), false, true);
        Bars(g, w.X + 40, w.Y + 106, new[] { 520, 360 }, Light, 12, 26);
        string[] options = { Tr("Ajouter un raccourci sur le Bureau", "Add a shortcut on the desktop"), Tr("Me prévenir chaque semaine", "Let me know every week") };
        for (int i = 0; i < options.Length; i++)
        {
            var box = new Rectangle(w.X + 40, w.Y + 186 + i * 48, 26, 26);
            Fill(g, Accent, Round(box, 6));
            Check(g, Rectangle.Inflate(box, -3, -3), Color.White, true);
            Text(g, options[i], 16, Ink, new Rectangle(box.Right + 14, box.Y - 6, 460, 38), false);
        }
        Rectangle button = PrimaryButton(g, w, Tr("Installer", "Install"));
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
    }

    static void Step3(Graphics g)
    {
        Header(g, 4, Tr("Cliquez sur « Analyser mon PC »", "Click “Scan my PC”"), Tr("Rien n’est installé à ce moment-là, l’app regarde seulement.", "Nothing is installed at this point: the app only looks."));
        Rectangle w = AppWindow(g, 0);
        Text(g, Tr("Votre PC est-il à jour ?", "Is your PC up to date?"), 28, Ink, new Rectangle(w.X + 40, w.Y + 40, w.Width - 80, 50), false, true);
        Bars(g, w.X + 40, w.Y + 112, new[] { 480, 400, 260 }, Light, 12, 26);
        Rectangle button = PrimaryButton(g, w, Tr("Analyser mon PC", "Scan my PC"));
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
    }

    static void Step4(Graphics g)
    {
        Header(g, 5, Tr("Patientez 1 à 3 minutes", "Wait 1 to 3 minutes"), Tr("L’app vérifie Windows, les pilotes et les applications.", "The app checks Windows, drivers and apps."));
        Rectangle w = AppWindow(g, 0);
        Text(g, Tr("Analyse en cours…", "Scanning…"), 26, Ink, new Rectangle(w.X + 40, w.Y + 40, w.Width - 220, 48), false, true);
        var track = new Rectangle(w.X + 40, w.Y + 118, w.Width - 80, 10);
        Fill(g, Light, Round(track, 5));
        Fill(g, Accent, Round(new Rectangle(track.X, track.Y, track.Width * 2 / 3, track.Height), 5));
        string[] rows = { "Windows Update", Tr("Pilotes et matériel", "Drivers and hardware"), Tr("Applications", "Apps") };
        var card = new Rectangle(w.X + 40, track.Bottom + 30, w.Width - 80, 3 * 58);
        Card(g, card);
        for (int i = 0; i < rows.Length; i++)
        {
            int ry = card.Y + i * 58;
            if (i > 0) g.DrawLine(new Pen(Light), card.X + 16, ry, card.Right - 16, ry);
            Text(g, rows[i], 17, Ink, new Rectangle(card.X + 64, ry, 300, 58), false);
            var dot = new Rectangle(card.X + 22, ry + 17, 24, 24);
            if (i < 2) Check(g, dot, Green);
            else using (var p = new Pen(Accent, 4)) g.DrawArc(p, dot, -90, 270);
        }
        Clock(g, new Point(w.Right - 160, w.Y - 70));
    }

    static void Step5(Graphics g)
    {
        Header(g, 6, Tr("Cliquez sur « Tout mettre à jour »", "Click “Update all”"), Tr("L’app liste ce qui manque sur votre PC.", "The app lists what's missing on your PC."));
        Rectangle w = AppWindow(g, 1);
        var badge = new Rectangle(w.X + 40, w.Y + 34, 58, 58);
        g.FillEllipse(new SolidBrush(Orange), badge);
        using (var p = new Pen(Color.White, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            int cx = badge.X + badge.Width / 2;
            g.DrawLine(p, cx, badge.Y + 15, cx, badge.Y + 34);
            g.DrawLine(p, cx, badge.Y + 44, cx, badge.Y + 44.5f);
        }
        Text(g, Tr("27 mises à jour à faire", "27 updates to do"), 26, Ink, new Rectangle(w.X + 40, badge.Bottom + 10, w.Width - 80, 48), false, true);
        string[] tiles = { "Windows", Tr("Pilotes", "Drivers"), Tr("Applis", "Apps") };
        string[] values = { Tr("2 à faire", "2 to do"), Tr("À jour", "Up to date"), Tr("25 à faire", "25 to do") };
        int tw = (w.Width - 80 - 2 * 14) / 3;
        for (int i = 0; i < 3; i++)
        {
            var t = new Rectangle(w.X + 40 + i * (tw + 14), badge.Bottom + 76, tw, 90);
            Card(g, t);
            Text(g, tiles[i], 14, Gray, new Rectangle(t.X + 14, t.Y + 10, t.Width - 20, 28), false);
            var dot = new Rectangle(t.X + 14, t.Y + 52, 20, 20);
            if (i == 1) Check(g, dot, Ink);
            else g.FillEllipse(new SolidBrush(Ink), dot);
            Text(g, values[i], 15, Ink, new Rectangle(t.X + 40, t.Y + 46, t.Width - 44, 32), false, true);
        }
        Rectangle button = PrimaryButton(g, w, Tr("Tout mettre à jour", "Update all"));
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
    }

    static void Step6(Graphics g)
    {
        Header(g, 7, Tr("Cliquez sur « Oui »", "Click “Yes”"), Tr("Windows demande votre accord : c’est nécessaire pour installer les mises à jour.", "Windows asks for your permission: it's needed to install the updates."));
        Rectangle screen = Monitor(g);
        g.FillRectangle(new SolidBrush(Hex(0x2A2A2A)), screen);
        var d = new Rectangle(screen.X + screen.Width / 2 - 260, screen.Y + 34, 520, screen.Height - 68);
        Fill(g, Hex(0xF9F9F9), Round(d, 10));
        Text(g, Tr("Contrôle de compte d’utilisateur", "User Account Control"), 14, Gray, new Rectangle(d.X + 26, d.Y + 16, d.Width - 40, 26), false);
        Text(g, Tr("Voulez-vous autoriser cette application à apporter des modifications à votre appareil ?", "Do you want to allow this app to make changes to your device?"),
             18, Ink, new Rectangle(d.X + 26, d.Y + 46, d.Width - 52, 92), false, true);
        var ic = new Rectangle(d.X + 26, d.Y + 150, 56, 56);
        AppIcon(g, ic);
        Text(g, "Scan Pilotes", 20, Ink, new Rectangle(ic.Right + 16, ic.Y, 300, ic.Height), false, true);
        int bw = (d.Width - 26 * 2 - 12) / 2;
        var yes = new Rectangle(d.X + 26, d.Bottom - 70, bw, 46);
        var no = new Rectangle(yes.Right + 12, yes.Y, bw, 46);
        Fill(g, Accent, Round(yes, 6));
        Text(g, Tr("Oui", "Yes"), 18, Color.White, yes, true, true);
        Fill(g, Hex(0xFFFFFF), Round(no, 6));
        using (var p = new Pen(Light, 2)) g.DrawPath(p, Round(no, 6));
        Text(g, Tr("Non", "No"), 18, Ink, no, true);
        Highlight(g, Rectangle.Inflate(yes, 12, 12), null);
        Cursor(g, Corner(yes));
    }

    static void Step7(Graphics g)
    {
        Header(g, 8, Tr("L’installation se fait toute seule", "The installation runs by itself"), Tr("Vous pouvez utiliser votre PC, mais ne l’éteignez pas.", "You can use your PC, but don't turn it off."));
        Rectangle w = AppWindow(g, 2);
        Text(g, Tr("Installation en cours…", "Installing…"), 26, Ink, new Rectangle(w.X + 40, w.Y + 36, w.Width - 80, 48), false, true);
        var track = new Rectangle(w.X + 40, w.Y + 102, w.Width - 80, 10);
        Fill(g, Light, Round(track, 5));
        Fill(g, Accent, Round(new Rectangle(track.X, track.Y, track.Width * 2 / 5, track.Height), 5));
        string[] apps = { "Google Chrome", "Discord", "Steam", Tr("Mise à jour Windows", "Windows update") };
        var card = new Rectangle(w.X + 40, track.Bottom + 28, w.Width - 80, 4 * 54);
        Card(g, card);
        for (int i = 0; i < apps.Length; i++)
        {
            int ry = card.Y + i * 54;
            if (i > 0) g.DrawLine(new Pen(Light), card.X + 16, ry, card.Right - 16, ry);
            Text(g, apps[i], 17, Ink, new Rectangle(card.X + 62, ry, 330, 54), false);
            var dot = new Rectangle(card.X + 22, ry + 15, 24, 24);
            if (i < 2) Check(g, dot, Green);
            else if (i == 2) using (var p = new Pen(Accent, 4)) g.DrawArc(p, dot, -90, 270);
            else using (var p = new Pen(Light, 3)) g.DrawEllipse(p, dot);
        }
        // « Ne l'éteins pas »
        var power = new Rectangle(w.Right - 150, w.Bottom - 150, 110, 110);
        g.FillEllipse(new SolidBrush(Color.White), power);
        using (var p = new Pen(Hex(0xE5E5E5), 3)) g.DrawEllipse(p, power);
        using (var p = new Pen(Ink, 9) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            var r = Rectangle.Inflate(power, -30, -30);
            g.DrawArc(p, r, -60, 300);
            g.DrawLine(p, power.X + 55, power.Y + 22, power.X + 55, power.Y + 54);
        }
        using (var p = new Pen(Hex(0xC42B1C), 10) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(p, power.X + 18, power.Bottom - 18, power.Right - 18, power.Y + 18);
        var tag = new Rectangle(power.X - 170, power.Y + 35, 160, 40);
        Fill(g, Hex(0xC42B1C), Round(tag, 20));
        Text(g, Tr("Ne l’éteignez pas", "Keep it on"), 16, Color.White, tag, true, true);
    }

    static void Step8(Graphics g)
    {
        Header(g, 9, Tr("C’est fini !", "All done!"), Tr("Redémarrez le PC si l’app vous le demande. Ensuite, elle vous prévient toute seule chaque semaine.", "Restart the PC if the app asks you to. After that, it lets you know by itself every week."));
        Rectangle w = AppWindow(g, 3);
        var badge = new Rectangle(w.X + 40, w.Y + 34, 58, 58);
        g.FillEllipse(new SolidBrush(Green), badge);
        Check(g, Rectangle.Inflate(badge, -12, -12), Color.White, true);
        Text(g, Tr("Votre PC est à jour", "Your PC is up to date"), 28, Ink, new Rectangle(w.X + 40, badge.Bottom + 10, w.Width - 80, 50), false, true);
        Bars(g, w.X + 40, badge.Bottom + 80, new[] { 380 }, Light, 12, 24);
        Rectangle button = PrimaryButton(g, w, Tr("Redémarrer maintenant", "Restart now"));
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
        Note(g, Tr("enregistrez ce qui est ouvert avant de redémarrer.", "save whatever is open before restarting."));
    }

    // ───────────────────────────── Éléments de dessin ─────────────────────────────

    static void Header(Graphics g, int n, string title, string sub)
    {
        var circle = new Rectangle(70, 66, 92, 92);
        g.FillEllipse(new SolidBrush(Accent), circle);
        Text(g, n.ToString(), 40, Color.White, circle, true, true);
        Text(g, title, 34, Ink, new Rectangle(190, 56, S - 250, 64), false, true);
        Text(g, sub, 21, Gray, new Rectangle(190, 120, S - 250, 70), false);
    }

    static void Note(Graphics g, string text)
    {
        var r = new Rectangle(140, S - 96, S - 280, 56);
        Fill(g, Hex(0xFFF4CE), Round(r, 28));
        Text(g, Tr("À savoir : ", "Good to know: ") + text, 18, Ink, r, true);
    }

    /// <summary>Écran d'ordinateur (bord, pied) ; renvoie la zone d'affichage.</summary>
    static Rectangle Monitor(Graphics g)
    {
        var frame = new Rectangle(150, 230, S - 300, 560);
        Fill(g, Hex(0x2B2B2B), Round(frame, 26));
        var stand = new Point[] { new Point(S / 2 - 60, frame.Bottom), new Point(S / 2 + 60, frame.Bottom),
                                  new Point(S / 2 + 90, frame.Bottom + 90), new Point(S / 2 - 90, frame.Bottom + 90) };
        g.FillPolygon(new SolidBrush(Hex(0x3C3C3C)), stand);
        Fill(g, Hex(0x2B2B2B), Round(new Rectangle(S / 2 - 160, frame.Bottom + 86, 320, 22), 11));
        var screen = Rectangle.Inflate(frame, -22, -22);
        g.FillRectangle(new SolidBrush(Hex(0x101010)), screen);
        return screen;
    }

    /// <summary>
    /// Fenêtre de l'app : barre de titre, barre des étapes à gauche (étape « step » en cours).
    /// Renvoie la zone de contenu, à droite.
    /// </summary>
    static Rectangle AppWindow(Graphics g, int step)
    {
        return AppWindow(g, step, new[] { Tr("Analyse", "Scan"), Tr("Résultat", "Result"), "Installation", Tr("Terminé", "Done") }, "Scan Pilotes");
    }

    static Rectangle AppWindow(Graphics g, int step, string[] names, string windowTitle)
    {
        var win = new Rectangle(60, 240, S - 120, 620);
        for (int i = 6; i >= 1; i--)
            Fill(g, Color.FromArgb(10, 0, 0, 0), Round(new Rectangle(win.X - i * 2, win.Y + 10 - i, win.Width + i * 4, win.Height + i * 3), 18 + i));
        Fill(g, Win, Round(win, 16));
        var title = new Rectangle(win.X, win.Y, win.Width, 44);
        AppIcon(g, new Rectangle(win.X + 18, win.Y + 11, 22, 22));
        Text(g, windowTitle, 12, Ink, new Rectangle(win.X + 50, win.Y, 300, 44), false);
        using (var p = new Pen(Gray, 2))
        {
            int bx = win.Right - 120;
            g.DrawLine(p, bx, win.Y + 22, bx + 14, win.Y + 22);
            g.DrawRectangle(p, bx + 40, win.Y + 15, 13, 13);
            g.DrawLine(p, bx + 80, win.Y + 15, bx + 93, win.Y + 28);
            g.DrawLine(p, bx + 93, win.Y + 15, bx + 80, win.Y + 28);
        }

        // Barre des étapes
        var side = new Rectangle(win.X, title.Bottom, 240, win.Bottom - title.Bottom);
        using (var path = new GraphicsPath())
        {
            path.AddRectangle(new Rectangle(side.X, side.Y, side.Width, side.Height - 16));
            path.AddArc(side.X, side.Bottom - 32, 32, 32, 90, 90);
            path.AddRectangle(new Rectangle(side.X + 16, side.Bottom - 16, side.Width - 16, 16));
            g.FillPath(new SolidBrush(Color.White), path);
        }
        g.DrawLine(new Pen(Hex(0xE5E5E5), 2), side.Right, side.Y, side.Right, side.Bottom);
        AppIcon(g, new Rectangle(side.X + 24, side.Y + 26, 32, 32));
        Text(g, "Scan Pilotes", 17, Ink, new Rectangle(side.X + 66, side.Y + 22, 170, 40), false, true);
        bool appSteps = names.Length == 4;   // la barre de l'app : une icône par étape
        for (int i = 0; i < names.Length; i++)
        {
            var dot = new Rectangle(side.X + 26, side.Y + 96 + i * 54, 32, 32);
            var label = new Rectangle(dot.Right + 14, dot.Y - 4, 160, 40);
            if (i < step)
            {
                using (var p = new Pen(Green, 3)) g.DrawEllipse(p, dot);
                Check(g, Rectangle.Inflate(dot, -6, -6), Green, true);
                Text(g, names[i], 16, Green, label, false);
            }
            else if (i == step)
            {
                g.FillEllipse(new SolidBrush(Accent), dot);
                if (appSteps) StepGlyph(g, dot, i, Color.White);
                else Text(g, (i + 1).ToString(), 14, Color.White, dot, true, true);
                Text(g, names[i], 16, Ink, label, false, true);
            }
            else
            {
                using (var p = new Pen(Hex(0x8A8A8A), 2)) g.DrawEllipse(p, dot);
                if (appSteps) StepGlyph(g, dot, i, Gray);
                else Text(g, (i + 1).ToString(), 14, Gray, dot, true);
                Text(g, names[i], 16, Gray, label, false);
            }
        }
        return new Rectangle(side.Right, title.Bottom, win.Right - side.Right, win.Bottom - title.Bottom);
    }

    /// <summary>Icône d'une étape (loupe, liste, flèche, coche), comme dans l'app.</summary>
    static void StepGlyph(Graphics g, Rectangle dot, int step, Color color)
    {
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = dot.Width * 0.56f / 24f;
        g.TranslateTransform(dot.X + dot.Width * 0.22f, dot.Y + dot.Height * 0.22f);
        g.ScaleTransform(k, k);
        using (var p = new Pen(color, 2.4f))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            switch (step)
            {
                case 0:
                    g.DrawEllipse(p, 5, 5, 11, 11);
                    g.DrawLine(p, 14.6f, 14.6f, 19, 19);
                    break;
                case 1:
                    foreach (float y in new[] { 6.5f, 12f, 17.5f })
                    {
                        g.DrawLine(p, 9.5f, y, 19.5f, y);
                        g.FillEllipse(new SolidBrush(color), 3.4f, y - 1.6f, 3.2f, 3.2f);
                    }
                    break;
                case 2:
                    g.DrawLine(p, 12, 3.5f, 12, 15);
                    g.DrawLines(p, new[] { new PointF(7, 10.5f), new PointF(12, 15.5f), new PointF(17, 10.5f) });
                    g.DrawLine(p, 5, 20, 19, 20);
                    break;
                default:
                    g.DrawLines(p, new[] { new PointF(5, 12.5f), new PointF(9.8f, 17.3f), new PointF(19, 7.5f) });
                    break;
            }
        }
        g.Restore(state);
    }

    /// <summary>Bouton principal, en bas à droite de la zone de contenu.</summary>
    static Rectangle PrimaryButton(Graphics g, Rectangle w, string label)
    {
        int width = Math.Max(240, (int)(label.Length * 14.5) + 60);
        var b = new Rectangle(w.Right - 40 - width, w.Bottom - 40 - 62, width, 62);
        Fill(g, Accent, Round(b, 10));
        Text(g, label, 19, Color.White, b, true, true);
        return b;
    }

    static void Card(Graphics g, Rectangle r)
    {
        Fill(g, Color.White, Round(r, 12));
        using (var p = new Pen(Hex(0xE5E5E5), 2)) g.DrawPath(p, Round(r, 12));
    }

    static void Highlight(Graphics g, Rectangle r, string number)
    {
        using (var p = new Pen(Ring, 7)) g.DrawPath(p, Round(r, 16));
        if (number == null) return;
        var c = new Rectangle(r.X - 26, r.Y - 26, 48, 48);
        g.FillEllipse(new SolidBrush(Ring), c);
        Text(g, number, 22, Color.White, c, true, true);
    }

    /// <summary>Position de la souris : coin en bas à droite du bouton, pour ne pas cacher son texte.</summary>
    static Point Corner(Rectangle button) { return new Point(button.Right - 26, button.Bottom - 12); }

    /// <summary>Flèche de souris avec des petits traits de clic.</summary>
    static void Cursor(Graphics g, Point tip)
    {
        using (var p = new Pen(Ring, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            for (int a = 0; a < 3; a++)
            {
                double ang = Math.PI * (1.05 + a * 0.25);
                g.DrawLine(p, (float)(tip.X + Math.Cos(ang) * 14), (float)(tip.Y + Math.Sin(ang) * 14),
                              (float)(tip.X + Math.Cos(ang) * 34), (float)(tip.Y + Math.Sin(ang) * 34));
            }
        float k = 2.6f;
        PointF[] shape =
        {
            new PointF(0, 0), new PointF(0, 17), new PointF(4, 13.2f), new PointF(7, 20), new PointF(9.6f, 19),
            new PointF(6.8f, 12.3f), new PointF(12, 12.3f),
        };
        for (int i = 0; i < shape.Length; i++) shape[i] = new PointF(tip.X + shape[i].X * k, tip.Y + shape[i].Y * k);
        g.FillPolygon(new SolidBrush(Color.White), shape);
        using (var p = new Pen(Ink, 3) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, shape);
    }

    static void Bubble(Graphics g, string text, Point center, Color color)
    {
        var r = new Rectangle(center.X - 50, center.Y - 50, 100, 100);
        g.FillEllipse(new SolidBrush(color), r);
        Text(g, text, 34, Color.White, r, true, true);
    }

    static void Clock(Graphics g, Point topLeft)
    {
        var r = new Rectangle(topLeft.X, topLeft.Y, 130, 130);
        g.FillEllipse(new SolidBrush(Color.White), r);
        using (var p = new Pen(Accent, 8)) g.DrawEllipse(p, Rectangle.Inflate(r, -8, -8));
        using (var p = new Pen(Ink, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(p, r.X + 65, r.Y + 65, r.X + 65, r.Y + 34);
            g.DrawLine(p, r.X + 65, r.Y + 65, r.X + 88, r.Y + 78);
        }
        var label = new Rectangle(r.X - 10, r.Bottom + 8, 150, 40);
        Fill(g, Accent, Round(label, 20));
        Text(g, Tr("1 à 3 min", "1 to 3 min"), 17, Color.White, label, true, true);
    }

    static void Check(Graphics g, Rectangle r, Color color, bool bare = false)
    {
        if (!bare)
        {
            g.FillEllipse(new SolidBrush(color), r);
            color = Color.White;
            r = Rectangle.Inflate(r, -5, -5);
        }
        using (var p = new Pen(color, Math.Max(3, r.Width / 7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(p, new[]
            {
                new PointF(r.X + r.Width * 0.18f, r.Y + r.Height * 0.52f),
                new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.74f),
                new PointF(r.X + r.Width * 0.82f, r.Y + r.Height * 0.3f),
            });
    }

    /// <summary>Lignes grises qui représentent du texte.</summary>
    static void Bars(Graphics g, int x, int y, int[] widths, Color c, int h, int gap, bool center = false, int area = 0)
    {
        for (int i = 0; i < widths.Length; i++)
        {
            int bx = center ? x + (400 - widths[i]) / 2 : x;
            Fill(g, c, Round(new Rectangle(bx, y + i * gap, widths[i], h), h / 2));
        }
    }

    static void AppIcon(Graphics g, Rectangle r)
    {
        if (_appIcon != null)
        {
            g.DrawImage(_appIcon, r);
            return;
        }
        using (var brush = new LinearGradientBrush(r, Hex(0x2B88D8), Hex(0x0F5BA6), 90f)) Fill(g, brush, Round(r, r.Width / 5));
    }

    static void Text(Graphics g, string s, float size, Color color, Rectangle r, bool center, bool bold = false, bool underline = false)
    {
        FontStyle style = (bold ? FontStyle.Bold : FontStyle.Regular) | (underline ? FontStyle.Underline : FontStyle.Regular);
        using (var font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size, style, GraphicsUnit.Point))
        using (var f = new StringFormat())
        {
            f.Alignment = center ? StringAlignment.Center : StringAlignment.Near;
            f.LineAlignment = StringAlignment.Center;
            f.Trimming = StringTrimming.Word;
            g.DrawString(s, font, new SolidBrush(color), r, f);
        }
    }

    static GraphicsPath Fill(Graphics g, Color c, GraphicsPath path)
    {
        using (var b = new SolidBrush(c)) g.FillPath(b, path);
        return path;
    }

    static void Fill(Graphics g, Brush b, GraphicsPath path) { g.FillPath(b, path); }

    static GraphicsPath Round(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Max(1, radius * 2);
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static void SaveOverview(List<Bitmap> images, string path)
    {
        const int cols = 2, tile = 540, margin = 24, top = 110;
        int rows = (images.Count + cols - 1) / cols;
        using (var bmp = new Bitmap(cols * tile + (cols + 1) * margin, top + rows * tile + (rows + 1) * margin))
        using (Graphics g = Prepare(bmp))
        {
            g.Clear(Color.White);
            Text(g, Tr("Mettre votre PC à jour avec Scan Pilotes", "Update your PC with Scan Pilotes"), 30, Ink, new Rectangle(0, 20, bmp.Width, 70), true, true);
            for (int i = 0; i < images.Count; i++)
            {
                int x = margin + (i % cols) * (tile + margin);
                int y = top + margin + (i / cols) * (tile + margin);
                g.DrawImage(images[i], new Rectangle(x, y, tile, tile));
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }

    static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
}
