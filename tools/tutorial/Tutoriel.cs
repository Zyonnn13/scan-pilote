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
    static readonly Color Accent = Hex(0x0F6CBD), Orange = Hex(0xF7630C), Green = Hex(0x107C10), Navy = Hex(0x10294F), Win = Hex(0xF3F3F3);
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
        Header(g, 1, Tr("Double-cliquez sur PC Tiptop", "Double-click PC Tiptop"), Tr("Le fichier téléchargé (dans Téléchargements, par exemple).", "The file you downloaded (in Downloads, for example)."));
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
        Text(g, "PCTiptop.exe", 22, Color.White, new Rectangle(icon.X - 100, icon.Bottom + 28, icon.Width + 200, 40), true, true);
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
        Header(g, 3, Tr("Cliquez sur « Installer »", "Click “Install”"), Tr("PC Tiptop s’installe sur votre PC, comme une vraie appli. Ça prend 2 secondes.", "PC Tiptop installs on your PC like a real app. It takes 2 seconds."));
        Rectangle w = AppWindow(g, 0, new[] { Tr("Bienvenue", "Welcome"), "Installation", Tr("Terminé", "Done") }, Tr("Installer PC Tiptop", "Install PC Tiptop"));
        Text(g, Tr("Installer PC Tiptop", "Install PC Tiptop"), 26, Ink, new Rectangle(w.X + 40, w.Y + 40, w.Width - 80, 48), false, true);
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
        Header(g, 4, Tr("Cliquez sur « Vérifier mon PC »", "Click “Check my PC”"), Tr("Rien n’est installé à ce moment-là, l’app regarde seulement.", "Nothing is installed at this point: the app only looks."));
        Rectangle w = AppWindow(g, 0);
        Rectangle hero = Hero(g, w, 384, 0xE8F1FE, 0xCDE0FB);
        PcArt(g, new Rectangle(hero.X + hero.Width / 2 - 62, hero.Y + 44, 124, 110));
        Text(g, Tr("Votre PC va bien ?", "Is your PC OK?"), 28, Navy, new Rectangle(hero.X, hero.Y + 178, hero.Width, 56), true, true);
        var button = new Rectangle(hero.X + hero.Width / 2 - 170, hero.Y + 264, 340, 66);
        Button(g, button, Tr("Vérifier mon PC", "Check my PC"));
        string[] tiles = { Tr("Mises à jour", "Updates"), Tr("Sécurité", "Security"), Tr("État du PC", "PC condition") };
        int tw = (hero.Width - 2 * 14) / 3;
        for (int i = 0; i < 3; i++)
        {
            var t = new Rectangle(hero.X + i * (tw + 14), hero.Bottom + 20, tw, 104);
            Card(g, t);
            Text(g, tiles[i], 15, Ink, new Rectangle(t.X + 18, t.Y + 12, t.Width - 24, 40), false, true);
            Bars(g, t.X + 20, t.Y + 64, new[] { 130 }, Light, 10, 20);
        }
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
    }

    static void Step4(Graphics g)
    {
        Header(g, 5, Tr("Patientez 1 à 3 minutes", "Wait 1 to 3 minutes"), Tr("L’app vérifie Windows, les pilotes et les applications.", "The app checks Windows, drivers and apps."));
        Rectangle w = AppWindow(g, 0);
        Rectangle hero = Hero(g, w, 170, 0xE8F1FE, 0xCDE0FB);
        PcArt(g, new Rectangle(hero.X + 30, hero.Y + 33, 118, 104));
        Text(g, Tr("Vérification en cours…", "Checking…"), 24, Navy, new Rectangle(hero.X + 176, hero.Y + 30, hero.Width - 190, 56), false, true);
        Progress(g, new Rectangle(hero.X + 178, hero.Y + 104, hero.Width - 218, 12), 2 / 3f);
        string[] rows = { "Windows Update", Tr("Pilotes et matériel", "Drivers and hardware"), "Applications" };
        Rows(g, new Rectangle(hero.X, hero.Bottom + 18, hero.Width, 3 * 56), rows, 2);
        Clock(g, new Point(w.Right - 160, w.Bottom - 192));
    }

    static void Step5(Graphics g)
    {
        Header(g, 6, Tr("Cliquez sur « Tout mettre à jour »", "Click “Update all”"), Tr("L’app donne une note à votre PC et liste ce qu’il y a à régler.", "The app gives your PC a score and lists what to fix."));
        Rectangle w = AppWindow(g, 1);
        Rectangle hero = Hero(g, w, 236, 0xFFF1E3, 0xFFDDBE);
        var ring = new Rectangle(hero.X + 34, hero.Y + 48, 140, 140);
        ScoreRing(g, ring, 0.7f, Orange);
        Text(g, "70", 30, Ink, new Rectangle(ring.X, ring.Y + 28, ring.Width, 56), true, true);
        Text(g, "/100", 14, Gray, new Rectangle(ring.X, ring.Y + 80, ring.Width, 30), true);
        int x = ring.Right + 34;
        Text(g, Tr("Presque tiptop", "Almost there"), 27, Hex(0x4A2608), new Rectangle(x, hero.Y + 28, hero.Right - x - 10, 54), false, true);
        Text(g, Tr("2 choses à régler.", "2 things to fix."), 15, Hex(0x4A2608), new Rectangle(x, hero.Y + 82, hero.Right - x - 10, 34), false);
        var button = new Rectangle(x + 3, hero.Y + 142, 360, 62);
        Button(g, button, Tr("Tout mettre à jour", "Update all"));

        Text(g, Tr("À régler", "To fix"), 18, Ink, new Rectangle(hero.X, hero.Bottom + 16, 300, 42), false, true);
        string[] rows = { Tr("7 mises à jour à faire", "7 updates to do"), Tr("Vos fichiers ne sont pas sauvegardés", "Your files aren't backed up") };
        var card = new Rectangle(hero.X, hero.Bottom + 64, hero.Width, 2 * 94);
        Card(g, card);
        for (int i = 0; i < rows.Length; i++)
        {
            int ry = card.Y + i * 94;
            if (i > 0) g.DrawLine(new Pen(Light), card.X + 16, ry, card.Right - 16, ry);
            var dot = new Rectangle(card.X + 24, ry + 32, 30, 30);
            using (var p = new Pen(Hex(0xC2410C), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                int cx = dot.X + 15;
                if (i == 0)
                {
                    g.DrawLine(p, cx, dot.Y + 2, cx, dot.Y + 20);
                    g.DrawLines(p, new[] { new Point(cx - 8, dot.Y + 12), new Point(cx, dot.Y + 20), new Point(cx + 8, dot.Y + 12) });
                    g.DrawLine(p, dot.X + 3, dot.Bottom - 2, dot.Right - 3, dot.Bottom - 2);
                }
                else
                {
                    g.DrawEllipse(p, dot);
                    g.DrawLine(p, cx, dot.Y + 14, cx, dot.Y + 22);
                    g.DrawLine(p, cx, dot.Y + 8, cx, dot.Y + 8.5f);
                }
            }
            Text(g, rows[i], 15, Ink, new Rectangle(card.X + 74, ry + 14, card.Width - 90, 36), false, true);
            Bars(g, card.X + 78, ry + 60, new[] { i == 0 ? 300 : 440 }, Light, 10, 20);
        }
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
    }

    /// <summary>L'écran « Avant d'installer » (1), puis la question de Windows par-dessus (2).</summary>
    static void Step6(Graphics g)
    {
        Header(g, 7, Tr("Cliquez sur « Installer », puis « Oui »", "Click “Install”, then “Yes”"), Tr("Gardez le point de restauration coché. Windows demande ensuite votre accord.", "Keep the restore point checked. Windows then asks for your permission."));
        Rectangle w = AppWindow(g, 2);
        Text(g, Tr("Avant d’installer", "Before installing"), 26, Ink, new Rectangle(w.X + 28, w.Y + 20, w.Width - 60, 50), false, true);
        var card = new Rectangle(w.X + 28, w.Y + 86, w.Width - 56, 2 * 78);
        Card(g, card);
        string[] options = { Tr("Créer un point de restauration", "Create a restore point"), Tr("Éteindre le PC à la fin", "Shut down the PC when done") };
        for (int i = 0; i < options.Length; i++)
        {
            int ry = card.Y + i * 78;
            if (i > 0) g.DrawLine(new Pen(Light), card.X + 16, ry, card.Right - 16, ry);
            var box = new Rectangle(card.X + 24, ry + 26, 26, 26);
            if (i == 0)
            {
                Fill(g, Accent, Round(box, 6));
                Check(g, Rectangle.Inflate(box, -3, -3), Color.White, true);
            }
            else using (var p = new Pen(Ink, 2)) g.DrawPath(p, Round(box, 6));
            Text(g, options[i], 16, Ink, new Rectangle(box.Right + 16, ry + 19, card.Width - 90, 40), false, i == 0);
        }
        Rectangle install = PrimaryButton(g, w, Tr("Installer", "Install"));
        Highlight(g, Rectangle.Inflate(install, 12, 12), "1");

        // La question de Windows
        var d = new Rectangle(80, 552, 580, 336);
        for (int i = 8; i >= 1; i--) Fill(g, Color.FromArgb(14, 0, 0, 0), Round(new Rectangle(d.X - i * 2, d.Y - i + 4, d.Width + i * 4, d.Height + i * 3), 12 + i));
        Fill(g, Hex(0xFDFDFD), Round(d, 12));
        using (var p = new Pen(Hex(0xBDBDBD), 2)) g.DrawPath(p, Round(d, 12));
        Text(g, Tr("Contrôle de compte d’utilisateur", "User Account Control"), 13, Gray, new Rectangle(d.X + 26, d.Y + 14, d.Width - 40, 28), false);
        Text(g, Tr("Voulez-vous autoriser cette application à apporter des modifications à votre appareil ?", "Do you want to allow this app to make changes to your device?"),
             17, Ink, new Rectangle(d.X + 26, d.Y + 44, d.Width - 52, 84), false, true);
        var ic = new Rectangle(d.X + 30, d.Y + 146, 60, 60);
        AppIcon(g, ic);
        Text(g, "PC Tiptop", 20, Ink, new Rectangle(ic.Right + 16, ic.Y, 300, ic.Height), false, true);
        int bw = (d.Width - 30 * 2 - 24) / 2;
        var yes = new Rectangle(d.X + 30, d.Bottom - 86, bw, 54);
        var no = new Rectangle(yes.Right + 24, yes.Y, bw, 54);
        Fill(g, Accent, Round(yes, 6));
        Text(g, Tr("Oui", "Yes"), 18, Color.White, yes, true, true);
        Fill(g, Color.White, Round(no, 6));
        using (var p = new Pen(Hex(0xBDBDBD), 2)) g.DrawPath(p, Round(no, 6));
        Text(g, Tr("Non", "No"), 18, Ink, no, true);
        Highlight(g, Rectangle.Inflate(yes, 12, 12), "2");
        Cursor(g, Corner(yes));
    }

    static void Step7(Graphics g)
    {
        Header(g, 8, Tr("L’installation se fait toute seule", "The installation runs by itself"), Tr("Vous pouvez utiliser votre PC, mais ne l’éteignez pas.", "You can use your PC, but don't turn it off."));
        Rectangle w = AppWindow(g, 2);
        Rectangle hero = Hero(g, w, 158, 0xE8F1FE, 0xCDE0FB);
        var ring = new Rectangle(hero.X + 30, hero.Y + 26, 106, 106);
        ScoreRing(g, ring, 0.4f, Accent);
        Text(g, Tr("40 %", "40%"), 18, Ink, ring, true, true);
        Text(g, Tr("Installation en cours…", "Installing…"), 24, Navy, new Rectangle(ring.Right + 28, hero.Y + 30, hero.Width - 180, 54), false, true);
        Text(g, Tr("3 sur 7 : Steam", "3 of 7: Steam"), 15, Navy, new Rectangle(ring.Right + 30, hero.Y + 84, hero.Width - 180, 36), false);
        string[] apps = { "Google Chrome", "Discord", "Steam", Tr("Mise à jour Windows", "Windows update") };
        Rows(g, new Rectangle(hero.X, hero.Bottom + 18, hero.Width, 4 * 54), apps, 2);
        // « Ne l'éteignez pas »
        var power = new Rectangle(w.Right - 144, w.Bottom - 136, 110, 110);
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
        string warning = Tr("Ne l’éteignez pas", "Keep it on");
        int tagWidth = En ? 190 : 280;
        var tag = new Rectangle(power.X - 14 - tagWidth, power.Y + 30, tagWidth, 50);
        Fill(g, Hex(0xC42B1C), Round(tag, 25));
        Text(g, warning, 17, Color.White, tag, true, true);
    }

    static void Step8(Graphics g)
    {
        Header(g, 9, Tr("C’est fini !", "All done!"), Tr("Redémarrez le PC si l’app vous le demande. Ensuite, elle vous prévient toute seule chaque semaine.", "Restart the PC if the app asks you to. After that, it lets you know by itself every week."));
        Rectangle w = AppWindow(g, 3);
        Rectangle hero = Hero(g, w, 204, 0xE8F7EE, 0xCDEEDB);
        var badge = new Rectangle(hero.X + 58, hero.Y + 52, 100, 100);
        Confetti(g, badge);
        g.FillEllipse(new SolidBrush(Green), badge);
        Check(g, Rectangle.Inflate(badge, -20, -20), Color.White, true);
        int x = badge.Right + 48;
        Text(g, Tr("Votre PC est tiptop", "Your PC is in great shape"), En ? 21 : 25, Hex(0x0E3B22), new Rectangle(x, hero.Y + 28, hero.Right - x - 6, 56), false, true);
        Text(g, Tr("7 mises à jour installées.", "7 updates installed."), 15, Hex(0x0E3B22), new Rectangle(x, hero.Y + 84, hero.Right - x - 10, 34), false);
        var score = new Rectangle(x + 3, hero.Y + 130, 130, 44);
        Fill(g, Color.White, Round(score, 22));
        Text(g, "100/100", 15, Green, score, true, true);
        var card = new Rectangle(hero.X, hero.Bottom + 20, hero.Width, 96);
        Card(g, card);
        var pw = new Rectangle(card.X + 26, card.Y + 34, 28, 28);
        using (var p = new Pen(Gray, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(p, pw, -60, 300);
            g.DrawLine(p, pw.X + 14, pw.Y - 3, pw.X + 14, pw.Y + 11);
        }
        Text(g, Tr("Un redémarrage termine l’installation", "A restart finishes the installation"), 15, Ink, new Rectangle(card.X + 74, card.Y + 14, card.Width - 90, 36), false, true);
        Bars(g, card.X + 78, card.Y + 62, new[] { 420 }, Light, 10, 20);
        Rectangle button = PrimaryButton(g, w, Tr("Redémarrer maintenant", "Restart now"));
        Highlight(g, Rectangle.Inflate(button, 12, 12), null);
        Cursor(g, Corner(button));
        Note(g, Tr("enregistrez ce qui est ouvert avant de redémarrer.", "save whatever is open before restarting."));
    }

    // ───────────────────────────── Éléments de dessin ─────────────────────────────

    /// <summary>Bandeau de couleur en haut de l'écran (bleu, orange ou vert selon l'état du PC).</summary>
    static Rectangle Hero(Graphics g, Rectangle w, int height, int from, int to)
    {
        var r = new Rectangle(w.X + 28, w.Y + 22, w.Width - 56, height);
        using (var b = new LinearGradientBrush(Rectangle.Inflate(r, 1, 1), Hex(from), Hex(to), 20f)) Fill(g, b, Round(r, 18));
        return r;
    }

    /// <summary>L'écran avec une loupe de l'accueil.</summary>
    static void PcArt(Graphics g, Rectangle r)
    {
        var screen = new Rectangle(r.X, r.Y, r.Width, r.Height * 72 / 100);
        Fill(g, Color.White, Round(screen, 12));
        using (var p = new Pen(Accent, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawPath(p, Round(screen, 12));
            int cx = r.X + r.Width / 2;
            g.DrawLine(p, cx, screen.Bottom, cx, r.Bottom - 3);
            g.DrawLine(p, cx - 24, r.Bottom - 3, cx + 24, r.Bottom - 3);
        }
        Bars(g, r.X + 18, r.Y + 20, new[] { 52, 40, 48 }, Hex(0x9CC5EE), 8, 17);
        var lens = new Rectangle(r.X + r.Width / 2 - 4, r.Y + 18, 40, 40);
        g.FillEllipse(new SolidBrush(Hex(0xE8F1FE)), lens);
        using (var p = new Pen(Accent, 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawEllipse(p, lens);
            g.DrawLine(p, lens.Right - 4, lens.Bottom - 4, lens.Right + 14, lens.Bottom + 14);
        }
    }

    static void ScoreRing(Graphics g, Rectangle r, float value, Color color)
    {
        Rectangle arc = Rectangle.Inflate(r, -7, -7);
        using (var p = new Pen(Color.White, 13)) g.DrawEllipse(p, arc);
        using (var p = new Pen(color, 13) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arc, -90, 360 * value);
    }

    static void Progress(Graphics g, Rectangle track, float value)
    {
        Fill(g, Color.White, Round(track, track.Height / 2));
        Fill(g, Accent, Round(new Rectangle(track.X, track.Y, (int)(track.Width * value), track.Height), track.Height / 2));
    }

    /// <summary>Liste d'étapes : « done » terminées (coche), la suivante en cours, les autres en attente.</summary>
    static void Rows(Graphics g, Rectangle card, string[] rows, int done)
    {
        Card(g, card);
        int h = card.Height / rows.Length;
        for (int i = 0; i < rows.Length; i++)
        {
            int ry = card.Y + i * h;
            if (i > 0) g.DrawLine(new Pen(Light), card.X + 16, ry, card.Right - 16, ry);
            Text(g, rows[i], 16, Ink, new Rectangle(card.X + 64, ry, card.Width - 80, h), false);
            var dot = new Rectangle(card.X + 24, ry + (h - 24) / 2, 24, 24);
            if (i < done) Check(g, dot, Green);
            else if (i == done) using (var p = new Pen(Accent, 4)) g.DrawArc(p, dot, -90, 270);
            else using (var p = new Pen(Light, 3)) g.DrawEllipse(p, dot);
        }
    }

    static void Confetti(Graphics g, Rectangle around)
    {
        int[] colors = { 0xF2B134, 0x9B6BDF, 0xF2A33A, 0x0F6CBD, 0xE8703A, 0xE8703A, 0x0F6CBD, 0x107C10 };
        double[] angles = { 215, 250, 290, 325, 5, 45, 135, 175 };
        for (int i = 0; i < colors.Length; i++)
        {
            double a = angles[i] * Math.PI / 180, d = around.Width / 2 + 22;
            int x = (int)(around.X + around.Width / 2 + Math.Cos(a) * d), y = (int)(around.Y + around.Height / 2 + Math.Sin(a) * d);
            if (i % 2 == 0) g.FillRectangle(new SolidBrush(Hex(colors[i])), x - 5, y - 6, 10, 13);
            else g.FillEllipse(new SolidBrush(Hex(colors[i])), x - 5, y - 5, 11, 11);
        }
    }

    static void Button(Graphics g, Rectangle b, string label)
    {
        Fill(g, Accent, Round(b, 10));
        Text(g, label, 19, Color.White, b, true, true);
    }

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
        return AppWindow(g, step, new[] { Tr("Vérification", "Check"), Tr("Bilan", "Report"), Tr("Réparation", "Repair"), Tr("Terminé", "Done") }, "PC Tiptop");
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
        Text(g, "PC Tiptop", 17, Ink, new Rectangle(side.X + 66, side.Y + 22, 170, 40), false, true);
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
                if (appSteps) Fill(g, Hex(0xE5F1FB), Round(new Rectangle(side.X + 14, dot.Y - 8, side.Width - 28, 48), 10));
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
        int width = Math.Max(240, (int)(label.Length * 14.5) + 110);
        var b = new Rectangle(w.Right - 40 - width, w.Bottom - 40 - 62, width, 62);
        Button(g, b, label);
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
            Text(g, Tr("Mettre votre PC à jour avec PC Tiptop", "Update your PC with PC Tiptop"), 30, Ink, new Rectangle(0, 20, bmp.Width, 70), true, true);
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
