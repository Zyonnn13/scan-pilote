using System;
using System.Collections.Generic;
using System.Linq;
using ScanPilotes;
using ScanPilotes.Installers;
using ScanPilotes.Scanners;
using ScanPilotes.Services;
using ScanPilotes.Ui;
using System.Drawing;

// Tests automatiques des parties « logiques » (sans fenêtre, sans Internet, sans rien installer).
// Lancer avec : .\test.ps1
static class Tests
{
    static int _passed, _failed;

    static void Check(bool condition, string name)
    {
        if (condition) _passed++;
        else
        {
            _failed++;
            Console.WriteLine("ÉCHEC : " + name);
        }
    }

    static void Equal<T>(T expected, T actual, string name)
    {
        bool ok = Equals(expected, actual);
        Check(ok, name + " (attendu « " + expected + " », obtenu « " + actual + " »)");
    }

    static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Log.Disabled = true;
        WingetParser();
        WingetCodes();
        Gpu();
        Devices();
        Items();
        AppVersions();
        ReminderTask();
        Signature();
        Job();
        Plan();
        Checkup();
        RealRun();
        Skip();
        Amd();
        UninstallEntry();
        NewChecks();
        Reinstall();
        Pause();
        Improvements();
        Health();
        Design();
        Console.WriteLine(_passed + " tests réussis, " + _failed + " échoué(s).");
        return _failed == 0 ? 0 : 1;
    }

    // ── 1.6 : note de santé, couleur de Windows, icônes, jour et heure, quoi de neuf ──

    /// <summary>
    /// Chaque texte passé à L.T / L.F / L.Plural dans le code a sa traduction anglaise, sans traduction en trop,
    /// avec les mêmes {0}, {1}… Les textes sont lus dans les fichiers source (tous les littéraux du premier argument).
    /// </summary>
    static void Translations()
    {
        string src = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\src");
        var used = new HashSet<string>();
        var call = new System.Text.RegularExpressions.Regex(@"\bL\.(?:T|F)\(");
        var plural = new System.Text.RegularExpressions.Regex(@"L\.Plural\([^,]+,\s*""((?:[^""\\]|\\.)*)"",\s*""((?:[^""\\]|\\.)*)""");
        foreach (string file in System.IO.Directory.GetFiles(src, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string code = System.IO.File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match m in call.Matches(code))
            {
                int lineStart = code.LastIndexOf('\n', m.Index) + 1;
                if (code.Substring(lineStart, m.Index - lineStart).TrimStart().StartsWith("//")) continue;   // commentaire
                foreach (string s in FirstArgumentStrings(code, m.Index + m.Length)) used.Add(Unescape(s));
            }
            foreach (System.Text.RegularExpressions.Match m in plural.Matches(code))
            {
                used.Add(Unescape(m.Groups[1].Value));
                used.Add(Unescape(m.Groups[2].Value));
            }
        }
        IDictionary<string, string> en = L.Translations;
        List<string> missing = used.Where(u => !en.ContainsKey(u)).ToList();
        List<string> extra = en.Keys.Where(k => !used.Contains(k)).ToList();
        foreach (string m in missing.Take(15)) Console.WriteLine("  sans traduction : " + m);
        foreach (string x in extra.Take(15)) Console.WriteLine("  traduction en trop : " + x);
        Check(used.Count > 0, "langues : textes trouvés dans le code (" + used.Count + ")");
        Check(missing.Count == 0, "langues : tous les textes ont leur traduction anglaise (" + missing.Count + " manquantes)");
        Check(extra.Count == 0, "langues : pas de traduction en trop (" + extra.Count + ")");
        var holes = new System.Text.RegularExpressions.Regex(@"\{\d+[^}]*\}");
        List<string> bad = en.Where(p => string.Join(",", holes.Matches(p.Key).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).OrderBy(v => v))
                                      != string.Join(",", holes.Matches(p.Value).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).OrderBy(v => v)))
                             .Select(p => p.Key).ToList();
        foreach (string b in bad.Take(10)) Console.WriteLine("  {n} différents : " + b);
        Check(bad.Count == 0, "langues : mêmes {0}, {1}… en français et en anglais");
        List<string> tu = used.Where(u => System.Text.RegularExpressions.Regex.IsMatch(u, @"\b(tu|ton|ta|tes|toi|t’)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
        foreach (string t in tu.Take(10)) Console.WriteLine("  encore au « tu » : " + t);
        Check(tu.Count == 0, "langues : tout est au « vous »");

        bool was = L.English;
        L.English = true;
        Check(L.Plural(0, "mise à jour", "mises à jour").StartsWith("0 ") && L.Plural(1, "x", "y") == "1 x", "langues : pluriel anglais");
        L.English = false;
        Check(L.Plural(0, "x", "y") == "0 x" && L.Plural(2, "x", "y") == "2 y" && L.T("abc") == "abc", "langues : français");
        L.English = was;
        Check(L.IsFrench(System.Globalization.CultureInfo.GetCultureInfo("fr-CA")) && !L.IsFrench(System.Globalization.CultureInfo.GetCultureInfo("de-DE")),
              "langues : français de Windows reconnu");
    }

    /// <summary>
    /// Les littéraux du premier argument d'un appel (jusqu'à la virgule ou la parenthèse fermante de même niveau) :
    /// L.T(x ? "a" : "b") donne « a » et « b ». Les appels imbriqués (L.T dans L.F) sont lus à part.
    /// </summary>
    static List<string> FirstArgumentStrings(string code, int start)
    {
        var found = new List<string>();
        int depth = 0;
        for (int i = start; i < code.Length; i++)
        {
            char c = code[i];
            if (c == '"')
            {
                bool verbatim = i > 0 && code[i - 1] == '@';
                var sb = new System.Text.StringBuilder();
                for (i++; i < code.Length; i++)
                {
                    if (verbatim && code[i] == '"' && i + 1 < code.Length && code[i + 1] == '"') { sb.Append("\\\""); i++; continue; }
                    if (!verbatim && code[i] == '\\') { sb.Append(code[i]).Append(code[i + 1]); i++; continue; }
                    if (code[i] == '"') break;
                    sb.Append(code[i]);
                }
                if (depth == 0) found.Add(sb.ToString());
            }
            else if (c == '(' || c == '[' || c == '{') depth++;
            else if (c == ')' || c == ']' || c == '}')
            {
                if (depth == 0) break;
                depth--;
            }
            else if (c == ',' && depth == 0) break;
        }
        return found;
    }

    static string Unescape(string s)
    {
        return System.Text.RegularExpressions.Regex.Unescape(s.Replace(@"\""", "\""));
    }

    static void Design()
    {
        Equal(100, PcState.ComputeScore(0, 0, 0, 0, 0), "note : rien à faire = 100");
        Equal(90, PcState.ComputeScore(1, 0, 0, 0, 0), "note : 1 mise à jour de Windows = -10");
        Equal(80, PcState.ComputeScore(10, 0, 0, 0, 0), "note : Windows plafonné à -20");
        Equal(85, PcState.ComputeScore(0, 0, 40, 0, 0), "note : applis plafonnées à -15");
        Equal(60, PcState.ComputeScore(0, 0, 0, 5, 0), "note : sécurité plafonnée à -40");
        Equal(0, PcState.ComputeScore(9, 9, 99, 9, 9), "note : jamais en dessous de 0");
        Equal(0, PcState.Level(90), "note : 90 = vert");
        Equal(1, PcState.Level(89), "note : 89 = orange");
        Equal(2, PcState.Level(69), "note : 69 = rouge");
        var now = new DateTime(2026, 12, 4, 15, 0, 0);
        Equal("aujourd’hui à 09:05", PcState.Ago(new DateTime(2026, 12, 4, 9, 5, 0), now), "dernière vérification : aujourd'hui");
        Equal("hier", PcState.Ago(new DateTime(2026, 12, 3, 23, 0, 0), now), "dernière vérification : hier");
        Equal("il y a 9 jours", PcState.Ago(new DateTime(2026, 11, 25), now), "dernière vérification : jours");
        Check(new PcState { Date = now.AddDays(-9) }.IsOld(now) && !new PcState { Date = now.AddDays(-2) }.IsOld(now), "à revérifier après 8 jours");

        var scan = new ScanResult();
        scan.Items.Add(new UpdateItem { Category = Category.App, Source = Source.Winget, Title = "A", State = ItemState.Done });
        scan.Items.Add(new UpdateItem { Category = Category.App, Source = Source.Winget, Title = "B" });
        scan.Items.Add(new UpdateItem { Category = Category.Windows, Source = Source.WindowsUpdate, Title = "W" });
        PcState st = PcState.From(scan);
        Equal(1, st.Apps, "état : les applis installées ne comptent plus");
        Equal(89, st.Score, "état : note après installation");

        // Une vérification ratée ne doit jamais passer pour « à jour »
        Equal(89, PcState.From(new ScanResult()).Score, "rien vérifié : jamais une note verte");
        Equal(100, PcState.From(new ScanResult { WindowsChecked = true, AppsChecked = true }).Score, "tout vérifié, rien à faire : 100");
        PcState offline = PcState.From(new ScanResult { AppsChecked = true });
        Check(!offline.Complete, "Windows Update non vérifié : état incomplet");
        offline.KeepUnchecked(new PcState { Windows = 2, Drivers = 1, Apps = 4 });
        Equal(3, offline.Updates, "hors connexion : les mises à jour déjà trouvées restent, sauf ce qui a été vérifié");
        Check(TrayApp.NeedsCheck(offline, offline.Date), "vérification incomplète : à refaire");

        // BIOS
        Check(WindowsUpdateScanner.IsFirmware("Dell Inc. - Firmware - 1.2.3", null), "BIOS reconnu par le titre");
        Check(WindowsUpdateScanner.IsFirmware("Lenovo Ltd. - 1.0", "Firmware"), "BIOS reconnu par la classe");
        Check(!WindowsUpdateScanner.IsFirmware("Intel Corporation - Display - 31.0.101.5186", "Display"), "pilote ordinaire : pas un BIOS");

        // Une seule fenêtre / installation
        string name = @"Local\ScanPilotes-test-" + Guid.NewGuid().ToString("N");
        System.Threading.Mutex first;
        Check(SingleInstance.Take(name, TimeSpan.Zero, out first), "première fenêtre : place libre");
        bool second = true;
        var t = new System.Threading.Thread(() => { System.Threading.Mutex m; second = SingleInstance.Take(name, TimeSpan.Zero, out m); });
        t.Start();
        t.Join();
        Check(!second, "deuxième fenêtre : place prise");
        SingleInstance.Release(first);
        t = new System.Threading.Thread(() => { System.Threading.Mutex m; second = SingleInstance.Take(name, TimeSpan.Zero, out m); SingleInstance.Release(m); });
        t.Start();
        t.Join();
        Check(second, "première fenêtre fermée : place libre");

        // Mise à jour de l'app : l'ancien exe revient si le remplacement échoue
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "scanpilotes-test-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        string exeFile = System.IO.Path.Combine(dir, "a.exe"), newFile = exeFile + ".nouveau", oldFile = exeFile + ".ancien";
        System.IO.File.WriteAllText(exeFile, "v1");
        bool failed = false;
        try { AppUpdate.Replace(exeFile, newFile, oldFile); }   // le fichier téléchargé n'existe pas
        catch (System.IO.IOException) { failed = true; }
        Check(failed && System.IO.File.Exists(exeFile) && System.IO.File.ReadAllText(exeFile) == "v1", "remplacement raté : l'ancienne version est remise");
        System.IO.File.WriteAllText(newFile, "v2");
        AppUpdate.Replace(exeFile, newFile, oldFile);
        Equal("v2", System.IO.File.ReadAllText(exeFile), "remplacement réussi : nouvelle version en place");

        // Nouveau nom de l'app : les raccourcis « Scan Pilotes » sont renommés, sans doublon, et jamais recréés
        string newLink = System.IO.Path.Combine(dir, "PC Tiptop.lnk"), oldLink = System.IO.Path.Combine(dir, "Scan Pilotes.lnk");
        Installation.RenameShortcut(newLink);
        Check(!System.IO.File.Exists(newLink), "raccourci supprimé par la personne : il ne revient pas");
        System.IO.File.WriteAllText(oldLink, "lien");
        Installation.RenameShortcut(newLink);
        Check(System.IO.File.Exists(newLink) && !System.IO.File.Exists(oldLink), "ancien raccourci : renommé");
        System.IO.File.WriteAllText(oldLink, "lien");
        Installation.RenameShortcut(newLink);
        Check(System.IO.File.Exists(newLink) && !System.IO.File.Exists(oldLink), "deux raccourcis : l'ancien est enlevé");
        System.IO.Directory.Delete(dir, true);

        // Palette d'accentuation bleue par défaut de Windows 11
        byte[] blue = Palette(0x99EBFF, 0x4CC2FF, 0x0091F8, 0x0078D4, 0x0067C0, 0x003E92, 0x001A68, 0xF7630C);
        Color[] light = Theme.AccentColors(blue, false, Color.FromArgb(0xF3, 0xF3, 0xF3), Color.White);
        Check(light != null && light[0] == Color.FromArgb(0x00, 0x67, 0xC0), "accent clair : bleu foncé de Windows");
        Color[] dark = Theme.AccentColors(blue, true, Color.FromArgb(0x20, 0x20, 0x20), Color.FromArgb(0x2B, 0x2B, 0x2B));
        Check(dark != null && dark[0] == Color.FromArgb(0x4C, 0xC2, 0xFF), "accent sombre : bleu clair de Windows");
        byte[] yellow = Palette(0xFFF7B0, 0xFFF080, 0xFFE94D, 0xFFE100, 0xF2D600, 0xE0C600, 0xC9B200, 0);
        Check(Theme.AccentColors(yellow, false, Color.FromArgb(0xF3, 0xF3, 0xF3), Color.White) == null, "accent jaune illisible : couleur par défaut");
        Check(Theme.AccentColors(null, false, Color.White, Color.White) == null, "pas de palette : couleur par défaut");
        Check(Math.Abs(Theme.Contrast(Color.Black, Color.White) - 21) < 0.01, "contraste noir / blanc = 21");

        string path;
        int index;
        Check(AppIcons.ParseIconPath("\"C:\\Program Files\\App\\app.exe\",0", out path, out index) && path == @"C:\Program Files\App\app.exe" && index == 0, "icône : chemin entre guillemets");
        Check(AppIcons.ParseIconPath(@"C:\App\app.exe,-101", out path, out index) && path == @"C:\App\app.exe" && index == -101, "icône : numéro négatif");
        Check(AppIcons.ParseIconPath(@"C:\App\app.ico", out path, out index) && path == @"C:\App\app.ico" && index == 0, "icône : fichier .ico");
        Check(!AppIcons.ParseIconPath("  ", out path, out index), "icône : vide");

        Check(GameMode.IsBusyState(3) && GameMode.IsBusyState(2) && !GameMode.IsBusyState(5), "mode jeu : plein écran détecté");

        string wed = Reminder.TaskXml("x.exe", new DateTime(2026, 12, 1, 15, 0, 0), "--rappel", false, DayOfWeek.Wednesday, 18, 0);
        Check(wed.Contains("<StartBoundary>2026-12-02T18:00:00</StartBoundary>") && wed.Contains("<Wednesday />"), "rappel : mercredi 18 h");

        Check(WhatsNew.ShouldShow(null, new Version(1, 6, 0)), "quoi de neuf : mise à jour depuis la 1.5");
        Check(WhatsNew.ShouldShow("1.5.0", new Version(1, 6, 0)), "quoi de neuf : version vue plus ancienne");
        Check(!WhatsNew.ShouldShow("1.6.0", new Version(1, 6, 2)), "quoi de neuf : correctif sans nouveauté");

        // Sécurité : rien d'inattendu ne doit arriver dans une commande lancée en administrateur.
        Check(Winget.IsSafeId("Google.Chrome") && Winget.IsSafeId("7zip.7zip") && Winget.IsSafeId("Microsoft.VCRedist.2015+.x64")
              && Winget.IsSafeId("9NBLGGH4NNS1") && Winget.IsSafeId("Oracle.VirtualBox"), "sécurité : vrais identifiants acceptés");
        Check(!Winget.IsSafeId("x\" --override \"cmd /c calc") && !Winget.IsSafeId("a b") && !Winget.IsSafeId("a\\b")
              && !Winget.IsSafeId("") && !Winget.IsSafeId(null) && !Winget.IsSafeId("-x") && !Winget.IsSafeId("a&b"),
              "sécurité : identifiants piégés refusés");
        Translations();

        // Étape 2 « pour tout le monde » : PC géré, antivirus, rapport anonyme.
        Check(ManagedPc.Classify(true, 0, 0, null) == ManagedPc.Signal.Domain, "PC géré : domaine");
        Check(ManagedPc.Classify(false, 1, 0, null) == ManagedPc.Signal.Entra, "PC géré : compte de travail");
        Check(ManagedPc.Classify(false, 0, 1, "http://wsus.ecole.local:8530") == ManagedPc.Signal.Wsus, "PC géré : serveur WSUS");
        Check(ManagedPc.Classify(false, 0, 1, "") == ManagedPc.Signal.None && ManagedPc.Classify(false, 0, 0, "http://x") == ManagedPc.Signal.None,
              "PC géré : WSUS seulement si activé avec un serveur");
        Check(ManagedPc.Classify(false, 0, 0, null) == ManagedPc.Signal.None, "PC personnel : rien détecté");
        Check(WingetInstaller.IsAntivirus(0x8A15002D) && WingetInstaller.IsAntivirus(0x800700E1) && !WingetInstaller.IsAntivirus(0x8A150101),
              "antivirus : codes reconnus");
        Check(WingetInstaller.IsPolicy(0x800711C7) && WingetInstaller.IsPolicy(0x8A15003A) && !WingetInstaller.IsPolicy(0),
              "réglage bloquant : codes reconnus");
        string blockedMsg;
        bool blockedReboot;
        Check(!WingetInstaller.Interpret(new UpdateItem { Title = "Firefox" }, 0x8A15002D, out blockedMsg, out blockedReboot)
              && blockedMsg.Contains("antivirus"), "antivirus : message clair");
        Check(WindowsUpdateInstaller.Message(0x800700E2).Contains("antivirus"), "antivirus : message Windows Update");
        string anon = Report.Anonymize(
            "PC : Bob-PC\r\nC:\\Users\\Bob\\AppData\\Local\\x.log\r\nBob a lancé l'administrateur\r\ncontact: bob.martin@exemple.fr",
            "bob", @"C:\Users\Bob", "BOB-PC");
        Check(!anon.ToLowerInvariant().Contains("bob") && anon.Contains(@"C:\Users\[utilisateur]\AppData") && anon.Contains("[PC]")
              && anon.Contains("[e-mail]"), "rapport : nom, PC et e-mail retirés");
        Check(Report.Anonymize("Compte admin, droits administrateur", "admin", null).Contains("administrateur"),
              "rapport : un nom court n'abîme pas les autres mots");
        Check(Report.Anonymize("Max", "Max", null, "") == "[utilisateur]" && Report.Anonymize(null, "x", null) == "",
              "rapport : cas limites");
        string issue = ScanPilotes.Wpf.MainWindow.IssueUrl("1.7.0");
        Check(issue.StartsWith("https://github.com/" + AppUpdate.GitHubRepo + "/issues/new?title=") && issue.Length < 2000 && !issue.Contains(" "),
              "signalement : adresse GitHub courte et propre");

        Check(Winget.IsSafeName("VLC media player") && !Winget.IsSafeName("x\" --override \"y") && !Winget.IsSafeName("a\\"),
              "sécurité : noms d'applis");
        Check(LostApps.Parse("x\" --override \"cmd\tPiège") == null && LostApps.Parse("Oracle.VirtualBox\tVirtualBox") != null,
              "sécurité : liste à réinstaller filtrée");
        Check(InstallJob.IsSafeLink("https://www.nvidia.com/") && InstallJob.IsSafeLink("ms-settings:windowsupdate") && InstallJob.IsSafeLink(null)
              && !InstallJob.IsSafeLink(@"C:\Windows\System32\cmd.exe") && !InstallJob.IsSafeLink("file:///C:/x.exe"),
              "sécurité : liens du fichier d'installation");
        var trap = new ScanResult();
        trap.Items.Add(new UpdateItem { Category = Category.App, Source = Source.Winget, Title = "Piège", WingetId = "x\" --override \"calc" });
        trap.Items.Add(new UpdateItem { Category = Category.App, Source = Source.Winget, Title = "Chrome", WingetId = "Google.Chrome" });
        trap.Items.Add(UpdateItem.Todo("Lien", "", 1, ActionKind.OpenLink, "Ouvrir", @"C:\evil.exe"));
        System.Drawing.Point loc;
        ScanResult trapBack = InstallJob.Deserialize(InstallJob.Serialize(trap, System.Drawing.Point.Empty), out loc);
        Check(trapBack.Items.Count == 2 && trapBack.Items[0].WingetId == "Google.Chrome" && trapBack.Items[1].Link == null,
              "sécurité : fichier d'installation nettoyé");

        WindowsFailures.Entry wf = WindowsFailures.Parse("abc-123\t2\tCorrectif");
        Check(wf != null && wf.Count == 2 && wf.Title == "Correctif" && WindowsFailures.Parse("abc") == null, "échecs Windows Update : lecture");
        UpdateItem wfTodo = WindowsFailures.Todo(new UpdateItem { Title = "Correctif", UpdateId = "abc-123", Source = Source.WindowsUpdate });
        Check(wfTodo.Category == Category.Manual && wfTodo.Link == "ms-settings:windowsupdate", "échecs Windows Update : renvoi vers Windows Update");

        Check(TrayApp.NeedsCheck(null, now) && TrayApp.NeedsCheck(new PcState { Date = now.AddHours(-30) }, now)
              && !TrayApp.NeedsCheck(new PcState { Date = now.AddHours(-3), WindowsChecked = true, AppsChecked = true }, now), "icône : vérification une fois par jour");
    }

    static byte[] Palette(params int[] colors)
    {
        var bytes = new byte[32];
        for (int i = 0; i < 8; i++)
        {
            bytes[i * 4] = (byte)(colors[i] >> 16);
            bytes[i * 4 + 1] = (byte)(colors[i] >> 8);
            bytes[i * 4 + 2] = (byte)colors[i];
        }
        return bytes;
    }

    // ── santé du PC, historique lisible ─────────────────────────────────────

    static void Health()
    {
        Check(HealthScanner.FromHealthStatus(0) == HealthScanner.DiskState.Healthy, "disque : bon état");
        Check(HealthScanner.FromHealthStatus(1) == HealthScanner.DiskState.Warning, "disque : avertissement");
        Check(HealthScanner.FromHealthStatus(2) == HealthScanner.DiskState.Failing, "disque : en panne");
        Check(HealthScanner.FromHealthStatus(5) == HealthScanner.DiskState.Unknown, "disque : inconnu");

        var roots = new[] { @"C:\Users\x\OneDrive" };
        Check(HealthScanner.IsBackedUp(@"C:\Users\x\OneDrive\Documents", roots), "sauvegarde : Documents dans OneDrive");
        Check(!HealthScanner.IsBackedUp(@"C:\Users\x\Documents", roots), "sauvegarde : Documents hors OneDrive");
        Check(!HealthScanner.IsBackedUp(@"C:\Users\x\OneDriveVieux\Images", roots), "sauvegarde : dossier au nom proche refusé");
        Check(!HealthScanner.IsBackedUp(@"C:\Users\x\Images", new string[0]), "sauvegarde : pas de OneDrive");
        Equal("Bureau, Documents et Images", HealthScanner.JoinFrench(new List<string> { "Bureau", "Documents", "Images" }), "liste en français");
        Equal("Images", HealthScanner.JoinFrench(new List<string> { "Images" }), "liste d'un seul mot");

        Check(!StartupApps.IsDisabledFlag(new byte[] { 2, 0, 0 }), "démarrage : 02 = activé");
        Check(StartupApps.IsDisabledFlag(new byte[] { 3, 0, 0 }), "démarrage : 03 = désactivé");
        Check(!StartupApps.IsDisabledFlag(null), "démarrage : sans réglage = activé");

        Equal("Correctif de sécurité de novembre 2026", History.Readable("2026-11 Correctif de sécurité (KB5132061) (26300.9974)"), "historique : correctif mensuel");
        Equal("Mise à jour cumulative de Windows 11 Version 24H2 d’octobre 2026",
              History.Readable("2026-10 Mise à jour cumulative de Windows 11 Version 24H2 pour les systèmes x64 (KB5066835)"), "historique : mise à jour cumulative");
        Equal("Mise à jour de la veille de sécurité pour Microsoft Defender Antivirus",
              History.Readable("Mise à jour de la veille de sécurité pour Microsoft Defender Antivirus - KB2267602 (version 1.441.12.0)"), "historique : Defender");
        Equal("Google Chrome", History.Readable("Google Chrome"), "historique : appli inchangée");
    }

    // ── échecs répétés, applis ouvertes, Windows Update, historique ────────

    static void Improvements()
    {
        var item = new UpdateItem { Title = "Parsec", WingetId = "Parsec.Parsec" };
        string message;
        bool reboot;
        WingetInstaller.Interpret(item, 0x8A150114, out message, out reboot);
        Check(item.Permanent && !item.InUse, "winget : « se met à jour elle-même » = échec permanent");
        WingetInstaller.Interpret(item, 0x8A150101, out message, out reboot);
        Check(item.InUse && !item.Permanent && message.Contains("Réessayer"), "winget : appli ouverte, « Réessayer » la fermera");
        Equal(0x8A150101u, WingetInstaller.Code(item), "code winget relu");
        Check(!ManualApps.IsPermanent(0x8A150006), "installeur en échec : pas permanent");

        var entry = new ManualApps.Entry { Id = "Parsec.Parsec", Title = "Parsec", Code = 0x8A150114 };
        ManualApps.Entry back = ManualApps.Parse(ManualApps.Format(entry));
        Check(back.Id == "Parsec.Parsec" && back.Title == "Parsec" && back.Code == 0x8A150114, "à faire soi-même : écriture puis lecture");
        UpdateItem todo = ManualApps.Todo(entry);
        Check(todo.Category == Category.Manual && !todo.IsAuto && todo.Action == ActionKind.IgnoreApp, "à faire soi-même : plus installé automatiquement");
        Check(todo.Subtitle.Contains("ouvrez-la"), "à faire soi-même : explication « se met à jour elle-même »");

        Check(RunningApps.NameMatches("Discord", "Discord"), "appli ouverte : même nom");
        Check(RunningApps.NameMatches("Microsoft Visual Studio Code (User)", "Microsoft Visual Studio"), "appli ouverte : nom raccourci par winget");
        Check(!RunningApps.NameMatches("Discord PTB", "Disc"), "appli ouverte : nom trop court refusé");
        Equal(@"C:\Program Files\Discord", RunningApps.Folder(@"""C:\Program Files\Discord\""", null), "appli ouverte : dossier d'installation");
        Equal(@"C:\Users\x\AppData\Local\Discord", RunningApps.Folder(null, @"C:\Users\x\AppData\Local\Discord\app.exe,0"), "appli ouverte : dossier de l'icône");
        Check(RunningApps.Folder(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), null) == null, "appli ouverte : Program Files trop large");
        Check(RunningApps.Folder(@"C:\Jeux", null) == null, "appli ouverte : dossier de premier niveau trop large");

        Check(WindowsUpdateInstaller.Message(0x80240022).Contains("Redémarre"), "Windows Update : 0x80240022 expliqué");
        Check(WindowsUpdateInstaller.Message(0x80070070).Contains("espace"), "Windows Update : disque plein");
        Check(WindowsUpdateInstaller.Message(0x12345678) == null, "Windows Update : code inconnu");

        History.Entry h = History.Parse(History.Format(new History.Entry { Date = new DateTime(2026, 12, 4), Title = "Google Chrome" }));
        Check(h != null && h.Title == "Google Chrome" && h.Date == new DateTime(2026, 12, 4), "historique : écriture puis lecture");
        Check(History.Parse("n'importe quoi") == null, "historique : ligne abîmée ignorée");
        var today = new DateTime(2026, 12, 4);
        Equal("aujourd’hui", History.When(today, today), "historique : aujourd'hui");
        Equal("hier", History.When(today.AddDays(-1), today), "historique : hier");
        Equal("2 novembre", History.When(new DateTime(2026, 11, 2), today), "historique : date");
        Equal("2 novembre 2025", History.When(new DateTime(2025, 11, 2), today), "historique : autre année");
    }

    // ── appli désinstallée par une mise à jour, pause ───────────────────────

    static void Reinstall()
    {
        var found = new WingetResult { ExitCode = 0, Output = "Nom     ID              Version\n-------------------------------\nVirtualBox  Oracle.VirtualBox  7.2.6\n" };
        Equal<bool?>(true, WingetInstaller.ListResult("Oracle.VirtualBox", found), "winget list : appli présente");
        var missing = new WingetResult { ExitCode = unchecked((int)0x8A150014), Output = "Aucun package installé ne correspond." };
        Equal<bool?>(false, WingetInstaller.ListResult("Oracle.VirtualBox", missing), "winget list : appli disparue");
        var odd = new WingetResult { ExitCode = 1, Output = "" };
        Equal<bool?>(null, WingetInstaller.ListResult("Oracle.VirtualBox", odd), "winget list : réponse inattendue = on ne sait pas");
        Equal<bool?>(null, WingetInstaller.ListResult("Oracle.VirtualBox", new WingetResult { TimedOut = true }), "winget list : trop long = on ne sait pas");

        Check(WingetInstaller.NothingChanged(0x8A150101), "appli ouverte : rien n'a été touché");
        Check(!WingetInstaller.NothingChanged(0x8A150006), "installeur en échec : il faut vérifier l'appli");
        Check(!WingetInstaller.NothingChanged(0), "réussite : on vérifie quand même");

        LostApps.Entry e = LostApps.Parse("Oracle.VirtualBox\tOracle VirtualBox 7.2.8");
        Check(e != null && e.Id == "Oracle.VirtualBox" && e.Title == "Oracle VirtualBox 7.2.8", "applis à réinstaller : lecture");
        Equal("Git.Git", LostApps.Parse("Git.Git").Title, "applis à réinstaller : sans nom, on garde l'identifiant");
        Check(LostApps.Parse("  ") == null, "applis à réinstaller : ligne vide ignorée");
    }

    static void Pause()
    {
        var pause = new InstallPause();
        bool paused = false;
        pause.Paused += () => paused = true;
        pause.WaitIfRequested();
        Check(!paused, "pause : rien demandé, on continue");

        pause.Request();
        var t = new System.Threading.Thread(pause.WaitIfRequested);
        t.Start();
        for (int i = 0; i < 200 && !(pause.IsWaiting && paused); i++) System.Threading.Thread.Sleep(10);
        Check(pause.IsWaiting && paused, "pause : on attend avant l'élément suivant");
        pause.Resume();
        Check(t.Join(2000) && !pause.IsWaiting, "pause : « Reprendre » relance l'installation");
    }

    // ── sécurité, mode automatique, fabricant, choix ────────────────────────

    static void NewChecks()
    {
        // productState du Centre de sécurité (valeurs réelles de Microsoft Defender)
        Check(SecurityScanner.IsEnabled(397568) && SecurityScanner.IsUpToDate(397568), "antivirus : 0x061100 actif et à jour");
        Check(!SecurityScanner.IsEnabled(393472), "antivirus : 0x060100 désactivé");
        Check(SecurityScanner.IsEnabled(397584) && !SecurityScanner.IsUpToDate(397584), "antivirus : 0x061110 actif mais pas à jour");

        string auto = Reminder.TaskXml(@"C:\Program Files\Scan Pilotes\ScanPilotes.exe", new DateTime(2026, 12, 1, 15, 0, 0), "--auto", true, 12, 30);
        Check(auto.Contains("<RunLevel>HighestAvailable</RunLevel>"), "mode auto : avec les droits administrateur");
        Check(auto.Contains("<Arguments>--auto</Arguments>"), "mode auto : argument");
        Check(auto.Contains("2026-12-05T12:30:00"), "mode auto : samedi 12 h 30");
        Check(auto.Contains("PT8H"), "mode auto : jusqu'à 8 h (jamais coupé en pleine installation)");
        Check(Reminder.TaskXml("x.exe", new DateTime(2026, 12, 1)).Contains("<RunLevel>LeastPrivilege</RunLevel>"), "rappel : toujours sans droits");

        Equal("Lenovo Vantage", SystemScanner.ManufacturerTool("LENOVO")[0], "fabricant : Lenovo");
        Equal("HP Support Assistant", SystemScanner.ManufacturerTool("HP")[0], "fabricant : HP");
        Equal("MyASUS", SystemScanner.ManufacturerTool("ASUSTeK COMPUTER INC.")[0], "fabricant : ASUS");
        Check(SystemScanner.ManufacturerTool("Microsoft Corporation") == null, "fabricant : inconnu → pas d'outil");

        var scan = new ScanResult();
        scan.Items.Add(new UpdateItem { Source = Source.Winget, Title = "Parsec", WingetId = "Parsec.Parsec", Selected = false });
        System.Drawing.Point p;
        ScanResult back = InstallJob.Deserialize(InstallJob.Serialize(scan, System.Drawing.Point.Empty), out p);
        Check(!back.Items[0].Selected, "relance admin : case décochée conservée");
    }

    // ── installation ────────────────────────────────────────────────────────

    static void UninstallEntry()
    {
        const string exe = @"C:\Users\Jo\AppData\Local\Programs\Scan Pilotes\ScanPilotes.exe";
        var v = Installation.UninstallValues(exe, new Version(1, 3, 0, 0), new DateTime(2026, 12, 1), 420);
        Equal("PC Tiptop", (string)v["DisplayName"], "désinstallation : nom");
        // Les personnes en 1.8 gardent leurs réglages, leur rappel et leur mise à jour seulement si ces noms ne changent pas
        Check(Installation.InstalledExe.EndsWith(@"\Programs\Scan Pilotes\ScanPilotes.exe"), "nouveau nom : l'exe installé ne change pas de place");
        Equal("Scan Pilotes - rappel", Reminder.TaskName, "nouveau nom : même tâche de rappel");
        Equal("Scan Pilotes - automatique", AutoMode.TaskName, "nouveau nom : même tâche automatique");
        Check(Log.Folder.EndsWith(@"\ScanPilotes"), "nouveau nom : même dossier de données");
        Equal("1.3.0", (string)v["DisplayVersion"], "désinstallation : version");
        Equal("\"" + exe + "\" --desinstaller", (string)v["UninstallString"], "désinstallation : commande entre guillemets");
        Check(((string)v["QuietUninstallString"]).EndsWith("--desinstaller --silencieux"), "désinstallation : commande silencieuse");
        Equal(@"C:\Users\Jo\AppData\Local\Programs\Scan Pilotes", (string)v["InstallLocation"], "désinstallation : dossier");
        Equal("20261201", (string)v["InstallDate"], "désinstallation : date");
        Equal(420, (int)v["EstimatedSize"], "désinstallation : taille");
        Equal(1, (int)v["NoModify"], "désinstallation : pas de bouton Modifier");
    }

    // ── winget ──────────────────────────────────────────────────────────────

    const string FrenchOutput =
        "Nom                                                          ID                               Version          Disponible\r\n" +
        "-------------------------------------------------------------------------------------------------------------------------------\r\n" +
        "Cloudflare One Client                                        Cloudflare.Warp                  26.7.1376.0      26.8.2115.0\r\n" +
        "Google Chrome                                                Google.Chrome.EXE                158.0.8127.38    158.0.8127.89\r\n" +
        "Microsoft Visual C++ v14 Redistributable (x86) - 14.51.36247 Microsoft.VCRedist.2015+.x86     14.51.36247.0    14.52.37029.0\r\n" +
        "Parsec                                                       Parsec.Parsec                    < 150.104.1.0    150.104.1.0\r\n" +
        "Sous-système Windows pour Linux                              Microsoft.WSL                    2.7.3.0          3.0.5\r\n" +
        "WinLibs (POSIX threads, UCRT runtime)                        BrechtSanders.WinLibs.POSIX.UCRT 16.1.0-14.0.0-r2 16.2.0-14.0.0-r3\r\n" +
        "6 mises à niveau disponibles.\r\n" +
        "2 package(s) a(ont) des numéros de version qui ne peuvent pas être déterminés.\r\n";

    const string EnglishOutputWithSource =
        "   - \r   \\ \r   | \r" +
        "Name           Id                Version  Available Source\r\n" +
        "------------------------------------------------------------\r\n" +
        "Mozilla Firefox Mozilla.Firefox  132.0.2  133.0     winget\r\n" +
        "7-Zip 23.01    7zip.7zip         23.01    24.08     winget\r\n" +
        "2 upgrades available.\r\n";

    static void WingetParser()
    {
        List<UpdateItem> fr = WingetScanner.Parse(FrenchOutput);
        Equal(6, fr.Count, "winget FR : nombre d'applis");
        UpdateItem chrome = fr.FirstOrDefault(i => i.WingetId == "Google.Chrome.EXE");
        Check(chrome != null, "winget FR : Chrome trouvé");
        if (chrome != null)
        {
            Equal("Google Chrome", chrome.Title, "winget FR : nom de Chrome");
            Equal("158.0.8127.38", chrome.CurrentVersion, "winget FR : version actuelle");
            Equal("158.0.8127.89", chrome.NewVersion, "winget FR : nouvelle version");
        }
        UpdateItem parsec = fr.FirstOrDefault(i => i.WingetId == "Parsec.Parsec");
        Equal("< 150.104.1.0", parsec != null ? parsec.CurrentVersion : null, "winget FR : version « < x »");
        UpdateItem vc = fr.FirstOrDefault(i => i.WingetId == "Microsoft.VCRedist.2015+.x86");
        Equal("Microsoft Visual C++ v14 Redistributable (x86) - 14.51.36247", vc != null ? vc.Title : null, "winget FR : nom long avec tirets");
        UpdateItem wsl = fr.FirstOrDefault(i => i.WingetId == "Microsoft.WSL");
        Equal("Sous-système Windows pour Linux", wsl != null ? wsl.Title : null, "winget FR : nom accentué");
        Check(fr.All(i => i.Source == Source.Winget && i.Category == Category.App), "winget FR : catégorie et source");

        List<UpdateItem> en = WingetScanner.Parse(EnglishOutputWithSource);
        Equal(2, en.Count, "winget EN avec colonne Source et animation : nombre");
        Equal("7zip.7zip", en.Count > 1 ? en[1].WingetId : null, "winget EN : ID");
        Equal("7-Zip 23.01", en.Count > 1 ? en[1].Title : null, "winget EN : nom");
        Equal("24.08", en.Count > 1 ? en[1].NewVersion : null, "winget EN : nouvelle version (sans la source)");

        Equal(0, WingetScanner.Parse("").Count, "winget : sortie vide");
        Equal(0, WingetScanner.Parse("Aucun package installé ne correspond aux critères.\r\n").Count, "winget : rien à mettre à jour");
    }

    static void WingetCodes()
    {
        var item = new UpdateItem { Title = "Spotify" };
        string message;
        bool reboot;
        Check(WingetInstaller.Interpret(item, 0, out message, out reboot) && message == "Installé", "winget : code 0");
        Check(!WingetInstaller.Interpret(item, 0x8A150101, out message, out reboot) && message.StartsWith("Spotify était ouvert"), "winget : appli ouverte");
        Check(WingetInstaller.Interpret(item, 0x8A150109, out message, out reboot) && reboot, "winget : redémarrage nécessaire");
        Check(!WingetInstaller.Interpret(item, 0x8A150011, out message, out reboot) && item.ErrorCode == "0x8A150011", "winget : code inconnu gardé pour le rapport");
    }

    // ── matériel ────────────────────────────────────────────────────────────

    static void Gpu()
    {
        Equal("560.94", GpuScanner.NvidiaVersion("32.0.15.6094"), "NVIDIA : 32.0.15.6094");
        Equal("621.40", GpuScanner.NvidiaVersion("32.0.16.2140"), "NVIDIA : 32.0.16.2140");
        Equal("546.33", GpuScanner.NvidiaVersion("31.0.15.4633"), "NVIDIA : 31.0.15.4633");
        Equal("abc", GpuScanner.NvidiaVersion("abc"), "NVIDIA : version illisible");
        Equal("geforce rtx 4060", GpuScanner.NormalizeGpuName("NVIDIA GeForce  RTX 4060"), "NVIDIA : nom normalisé");
        Equal(GpuScanner.NormalizeGpuName("GeForce RTX 3060 Laptop GPU"), GpuScanner.NormalizeGpuName("NVIDIA GeForce RTX 3060 Laptop GPU"), "NVIDIA : avec ou sans « NVIDIA »");
        Check(GpuScanner.IsNewer("566.14", "546.33"), "NVIDIA : 566.14 plus récent que 546.33");
        Check(!GpuScanner.IsNewer("621.40", "621.40"), "NVIDIA : même version");
        Check(!GpuScanner.IsNewer("x", "621.40"), "NVIDIA : version illisible");
    }

    static void Devices()
    {
        Equal(@"PCI\VEN_8086&DEV_A0E8", DeviceScanner.ShortId(@"PCI\VEN_8086&DEV_A0E8&SUBSYS_12345678&REV_20"), "ID PCI");
        Equal(@"USB\VID_046D&PID_C52B", DeviceScanner.ShortId(@"USB\VID_046D&PID_C52B&REV_1211"), "ID USB");
        Equal(@"ACPI\INT33A1", DeviceScanner.ShortId(@"ACPI\INT33A1\0"), "ID ACPI");
        Equal("", DeviceScanner.ShortId(null), "ID vide");
    }

    // ── format commun ───────────────────────────────────────────────────────

    static void Items()
    {
        var app = new UpdateItem { CurrentVersion = "1.0", NewVersion = "2.0" };
        Equal("1.0  →  2.0", app.VersionText, "VersionText");
        Equal("1.0 → 2.0", app.DetailText, "DetailText");
        var defender = new UpdateItem { Subtitle = "Définitions", NewVersion = "1.4" };
        Equal("Définitions", defender.DetailText, "DetailText sans version actuelle");
        Check(!new UpdateItem().IsAuto && new UpdateItem { Source = Source.Winget }.IsAuto, "IsAuto");
        UpdateItem error = UpdateItem.CheckError("t", "raison", "0x1");
        Check(error.IsCheckError && error.Category == Category.Manual && error.Action == ActionKind.None, "CheckError");

        var result = new ScanResult();
        result.Items.Add(error);
        result.Items.Add(UpdateItem.Todo("a", "b", 1, ActionKind.OpenLink, "x", "y"));
        Equal(1, result.Todos.Count, "Todos ignore les simples notes d'erreur");
        Equal(1, result.CheckErrors.Count, "CheckErrors");
    }

    // ── services ────────────────────────────────────────────────────────────

    static void AppVersions()
    {
        Equal(new Version(1, 2, 0), AppUpdate.ParseTag("v1.2.0"), "tag v1.2.0");
        Equal(null, AppUpdate.ParseTag("nouvelle-version"), "tag illisible");
        Check(AppUpdate.IsNewer(new Version(1, 2), new Version(1, 1, 0, 0)), "1.2 > 1.1.0.0");
        Check(!AppUpdate.IsNewer(new Version(1, 1, 0), new Version(1, 1, 0, 0)), "1.1.0 = 1.1.0.0");
        Check(!AppUpdate.IsNewer(new Version(1, 0, 9), new Version(1, 1, 0, 0)), "1.0.9 < 1.1");
    }

    static void ReminderTask()
    {
        string xml = Reminder.TaskXml(@"C:\Users\Jo & Co\AppData\Local\ScanPilotes\ScanPilotes.exe", new DateTime(2026, 12, 1, 15, 0, 0));
        Check(xml.Contains("<StartBoundary>2026-12-05T12:00:00</StartBoundary>"), "rappel : samedi suivant à midi");
        Check(xml.Contains("Jo &amp; Co"), "rappel : chemin échappé");
        Check(xml.Contains("<Arguments>--rappel</Arguments>"), "rappel : argument");
        Check(xml.Contains("<RunLevel>LeastPrivilege</RunLevel>"), "rappel : sans droits admin");
        string sameDay = Reminder.TaskXml("x.exe", new DateTime(2026, 12, 5, 9, 0, 0));
        Check(sameDay.Contains("2026-12-05T12:00:00"), "rappel : samedi matin → le jour même à midi");
        string late = Reminder.TaskXml("x.exe", new DateTime(2026, 12, 5, 13, 0, 0));
        Check(late.Contains("2026-12-12T12:00:00"), "rappel : samedi après-midi → samedi suivant");
    }

    static void Signature()
    {
        byte[] exe = System.Text.Encoding.ASCII.GetBytes("MZ faux programme pour le test");
        using (var rsa = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
        using (var other = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
        {
            rsa.PersistKeyInCsp = false;
            other.PersistKeyInCsp = false;
            byte[] sig = rsa.SignData(exe, System.Security.Cryptography.CryptoConfig.MapNameToOID("SHA256"));
            string pub = rsa.ToXmlString(false);
            Check(AppUpdate.IsSigned(exe, sig, pub), "signature : exe authentique accepté");
            byte[] changed = (byte[])exe.Clone();
            changed[5] ^= 1;
            Check(!AppUpdate.IsSigned(changed, sig, pub), "signature : exe modifié refusé");
            Check(!AppUpdate.IsSigned(exe, sig, other.ToXmlString(false)), "signature : autre clé refusée");
            Check(!AppUpdate.IsSigned(exe, new byte[0], pub), "signature : signature vide refusée");
            Check(!AppUpdate.IsSigned(exe, sig, ""), "signature : pas de clé dans l'app → refusé");
        }
    }

    static void Job()
    {
        var scan = new ScanResult();
        scan.WindowsChecked = true;
        scan.LastWindowsUpdate = new DateTime(2026, 11, 20, 18, 30, 0, DateTimeKind.Local);
        scan.System.Model = "TUF Gaming";
        scan.System.BiosDate = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Local);
        var wu = new UpdateItem { Source = Source.WindowsUpdate, Category = Category.Windows, Title = "KB5070000", UpdateId = "abc-123", Payload = new object() };
        var app = new UpdateItem { Source = Source.Winget, Category = Category.App, Title = "WinRAR", WingetId = "RARLab.WinRAR", CurrentVersion = "7.22", NewVersion = "7.23" };
        scan.Items.Add(wu);
        scan.Items.Add(app);
        scan.Items.Add(UpdateItem.Todo("Redémarrer", "x", 100, ActionKind.Restart, "Redémarrer maintenant", null));

        System.Drawing.Point location;
        ScanResult back = InstallJob.Deserialize(InstallJob.Serialize(scan, new System.Drawing.Point(120, -8)), out location);
        Equal(new System.Drawing.Point(120, -8), location, "relance admin : position de la fenêtre");
        Equal(3, back.Items.Count, "relance admin : éléments");
        Equal(2, back.AutoItems.Count, "relance admin : éléments à installer");
        Equal("abc-123", back.Items[0].UpdateId, "relance admin : identifiant Windows Update");
        Check(back.Items[0].Payload == null, "relance admin : objet COM non transmis");
        Equal("RARLab.WinRAR", back.Items[1].WingetId, "relance admin : identifiant winget");
        Equal("7.22  →  7.23", back.Items[1].VersionText, "relance admin : versions");
        Equal(ActionKind.Restart, back.Items[2].Action, "relance admin : action");
        Equal(scan.LastWindowsUpdate, back.LastWindowsUpdate, "relance admin : date de la dernière mise à jour");
        Equal(scan.System.BiosDate, back.System.BiosDate, "relance admin : date du BIOS");
        Equal("TUF Gaming", back.System.Model, "relance admin : modèle");
        Check(back.WindowsChecked && !back.AppsChecked, "relance admin : étapes vérifiées");
    }

    /// <summary>Défauts vus pendant un vrai essai : fausses mises à jour, échecs répétés, disque, tailles, applis manuelles.</summary>
    static void RealRun()
    {
        const long Go = 1024L * 1024 * 1024;
        Func<string, string, UpdateItem> app = (id, v) => new UpdateItem { Source = Source.Winget, Category = Category.App, Title = id, WingetId = id, NewVersion = v };
        var memory = new List<AppMemory.Entry>
        {
            new AppMemory.Entry { Id = "RARLab.WinRAR", Version = "7.23", UpToDate = true },
            new AppMemory.Entry { Id = "Unity.Unity", Version = "6", Failures = 2, Bytes = 4 * Go },
            new AppMemory.Entry { Id = "Docker.DockerDesktop", Version = "1", UpToDate = true, Failures = 0 },
        };
        List<UpdateItem> found = AppMemory.Apply(new List<UpdateItem> { app("RARLab.WinRAR", "7.23"), app("unity.unity", "6"), app("Docker.DockerDesktop", "2"), app("Microsoft.Edge", "9"), app("Neuf.Neuf", "1") }, memory);
        Equal("unity.unity,Docker.DockerDesktop,Neuf.Neuf", string.Join(",", found.Select(i => i.WingetId)), "mémoire : fausse mise à jour et Edge retirés, nouvelle version reproposée");
        Check(!found[0].Selected && found[0].Warning != null && found[0].Bytes == 4 * Go, "mémoire : 2 échecs, plus cochée d'office");
        Check(found[1].Selected && found[2].Selected, "mémoire : les autres restent cochées");
        AppMemory.Entry back = AppMemory.Parse(AppMemory.Format(memory[1]));
        Check(back.Id == "Unity.Unity" && back.Failures == 2 && back.Bytes == 4 * Go && !back.UpToDate, "mémoire : enregistrer et relire");
        Check(AppMemory.Parse("a\"b\t1\t0\t0\t0") == null && AppMemory.Parse("x") == null && AppMemory.Parse(null) == null, "mémoire : valeur abîmée refusée");
        Check(WingetInstaller.IsPassing(0x8A150101) && WingetInstaller.IsPassing(0x8A150107) && !WingetInstaller.IsPassing(0x8A150006), "échec passager ou vrai échec");

        Check(WingetInstaller.IsDownloadOf("Unity.Unity.6000.6000.7.1f1", "Unity.Unity.6000") && !WingetInstaller.IsDownloadOf("VideoLAN.VLC.Nightly.4", "VideoLAN.VLC")
              && !WingetInstaller.IsDownloadOf("VideoLAN.VLC", "VideoLAN.VLC") && !WingetInstaller.IsDownloadOf("cache", "a"), "ménage : seulement le dossier de cette appli");
        UpdateItem unity = app("Unity.Unity", "6");
        Check(InstallPlan.Fits(unity, 2 * Go), "place : taille inconnue, une moyenne");
        unity.Bytes = 4 * Go;
        Check(!InstallPlan.Fits(unity, 8 * Go) && InstallPlan.Fits(unity, 13 * Go) && InstallPlan.Fits(unity, -1), "place : vérifiée avant chaque installation");
        InstallPlan plan = InstallPlan.For(new[] { unity, app("A.A", "1") }, 100 * Go);
        Check(plan.Huge.Count == 1 && plan.Bytes > 4 * Go, "estimation : gros téléchargement signalé");

        string hash = new string('a', 64);
        Equal("https://x.org/vlc.msi", AppSizes.InstallerUrl("Page : https://videolan.org\nProgramme d'installation :\n  URL du programme : https://x.org/vlc.msi\r\n  SHA256 : " + hash + "\n  Aide : https://z"), "taille : adresse du fichier, en français");
        Equal("https://x.org/a.exe", AppSizes.InstallerUrl("Homepage: https://h\n  Installer Url: https://x.org/a.exe\n  Installer SHA256: " + hash), "taille : adresse du fichier, en anglais");
        Equal(null, AppSizes.InstallerUrl("rien"), "taille : pas d'adresse");

        var scan = new ScanResult { WindowsChecked = true, AppsChecked = true };
        for (int i = 0; i < 5; i++) scan.Items.Add(ManualApps.Todo(new ManualApps.Entry { Id = "A.B" + i, Title = "App" + i, Code = ManualApps.UpgradeNotSupported }));
        Equal(1, scan.Points.Count, "5 applis à mettre à jour soi-même : un seul point");
        Equal(95, PcState.From(scan).Score, "note : elles ne comptent qu'une fois");
        Equal(5, scan.Todos.Count, "le détail les montre toutes");
    }

    /// <summary>Bilan 2.0 : démarrage, batterie, Windows 11.</summary>
    static void Checkup()
    {
        // Démarrage
        Equal(@"C:\Program Files\App\app.exe", StartupApps.ExePath("\"C:\\Program Files\\App\\app.exe\" -silent"), "démarrage : chemin entre guillemets");
        Equal(@"C:\Riot Games\Riot Client\Riot.exe", StartupApps.ExePath(@"C:\Riot Games\Riot Client\Riot.exe --background"), "démarrage : chemin avec espaces sans guillemets");
        Equal(null, StartupApps.ExePath("  "), "démarrage : commande vide");
        Equal("Discord", StartupApps.FriendlyName("Discord", "\"C:\\x\\Update.exe\" --processStart Discord.exe", "Update"), "démarrage : nom (Squirrel)");
        Equal("CurseForge", StartupApps.FriendlyName("electron.app.CurseForge", "x", "Launcher"), "démarrage : nom du registre nettoyé");
        Equal("EA app", StartupApps.FriendlyName("EADM", "x", "EALauncher"), "démarrage : nom connu");
        Equal("Microsoft Edge", StartupApps.FriendlyName("MicrosoftEdgeAutoLaunch_5F3", "x", null), "démarrage : Edge");
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Check(StartupApps.IsProtected("SecurityHealth", win + @"\system32\SecurityHealthSystray.exe", "Microsoft Corporation"), "démarrage : Windows protégé");
        Check(StartupApps.IsProtected("AvastUI", @"C:\x\a.exe", "AVAST Software") && StartupApps.IsProtected("Rtk", @"C:\x\r.exe", "Realtek Semiconductor"), "démarrage : antivirus et pilotes protégés");
        Check(StartupApps.IsProtected("Riot Vanguard", @"C:\x\vgtray.exe", "Riot Games, Inc."), "démarrage : anti-triche protégé");
        Check(!StartupApps.IsProtected("Steam", @"C:\x\steam.exe", "Valve Corporation"), "démarrage : Steam peut être coupé");
        Check(StartupApps.Advice("OneDrive").Length > 0 && StartupApps.Advice("Truc inconnu") == "", "démarrage : pas de conseil inventé");
        Check(StartupApps.IsDisabledFlag(StartupApps.Flag(false, DateTime.UtcNow)) && !StartupApps.IsDisabledFlag(StartupApps.Flag(true, DateTime.UtcNow)), "démarrage : couper, remettre");
        Equal(12, StartupApps.Flag(false, DateTime.UtcNow).Length, "démarrage : valeur de 12 octets comme Windows");
        var sent = new[] { new StartupApp { Place = "PCRun", Key = "Corsair é\" x", On = false }, new StartupApp { Place = "MoiRun", Key = "Steam", On = false } };
        List<StartupApp> got = StartupApps.Decode(StartupApps.Encode(sent));
        Check(got.Count == 1 && got[0].Key == "Corsair é\" x" && !got[0].On, "démarrage : l'administrateur ne touche qu'aux programmes de tout le PC");

        // Batterie
        Equal(86, BatteryScanner.Parse("<BatteryReport xmlns=\"http://x\"><Batteries><Battery><DesignCapacity>90006</DesignCapacity><FullChargeCapacity>77238</FullChargeCapacity></Battery></Batteries></BatteryReport>"), "batterie : usure");
        Equal((int?)null, BatteryScanner.Parse("<BatteryReport><Batteries/></BatteryReport>"), "batterie : PC fixe");
        Equal((int?)null, BatteryScanner.Parse("<R><Battery><DesignCapacity>0</DesignCapacity><FullChargeCapacity>5</FullChargeCapacity></Battery></R>"), "batterie : valeur absurde");
        Equal(100, BatteryScanner.Parse("<R><Battery><DesignCapacity>50</DesignCapacity><FullChargeCapacity>52</FullChargeCapacity></Battery></R>"), "batterie : neuve");
        Check(BatteryScanner.Meaning(62) != BatteryScanner.Meaning(50) && BatteryScanner.Meaning(50) != BatteryScanner.Meaning(40), "batterie : phrase selon l'usure");

        // Windows 11
        Func<string, string, KeyValuePair<string, string[]>> seen = (v, why) => new KeyValuePair<string, string[]>(v, new[] { why });
        Equal(Windows11Scanner.Answer.Yes, Windows11Scanner.From(new List<KeyValuePair<string, string[]>> { seen("Green", "None"), seen("Red", "Tpm") }).Answer, "Windows 11 : compatible");
        Equal(Windows11Scanner.Answer.Unknown, Windows11Scanner.From(new List<KeyValuePair<string, string[]>>()).Answer, "Windows 11 : inconnu, on ne devine pas");
        var tpm = Windows11Scanner.From(new List<KeyValuePair<string, string[]>> { seen("Red", "Tpm") });
        Check(tpm.Answer == Windows11Scanner.Answer.No && tpm.MaybeFixable && tpm.Reasons.Count == 1, "Windows 11 : TPM, peut-être un réglage");
        var cpu = Windows11Scanner.From(new List<KeyValuePair<string, string[]>> { seen("Red", "CpuFms"), seen("Red", "Tpm") });
        Check(!cpu.MaybeFixable && cpu.Reasons.Count == 2, "Windows 11 : processeur trop ancien");
        Check(Windows11Scanner.IsWindows10("21H1") && !Windows11Scanner.IsWindows10("GE24H2") && !Windows11Scanner.IsWindows10("NI22H2"), "Windows 11 : versions");

        // Note
        var worn = new ScanResult { WindowsChecked = true, AppsChecked = true };
        worn.Items.Add(new UpdateItem { Category = Category.Manual, Action = ActionKind.Battery, Unfixable = true });
        Equal(100, PcState.From(worn).Score, "note : une batterie usée n'enlève pas de points");
    }

    static void Plan()
    {
        const long Go = 1024L * 1024 * 1024;
        var win = new UpdateItem { Category = Category.Windows, Title = "KB1", Bytes = Go };
        var app = new UpdateItem { Category = Category.App, Title = "VLC" };
        InstallPlan plan = InstallPlan.For(new[] { win, app }, 100 * Go);
        Equal(2, plan.Count, "estimation : nombre");
        Check(plan.Bytes > Go && plan.Bytes < 2 * Go, "estimation : taille");
        Check(plan.MinMinutes >= 1 && plan.MaxMinutes > plan.MinMinutes, "estimation : durée");
        Check(plan.EnoughSpace && !InstallPlan.For(new[] { win }, 2 * Go).EnoughSpace, "estimation : place sur le disque");
        Check(InstallPlan.For(new[] { win }, -1).EnoughSpace, "estimation : place inconnue, pas d'alerte");
        var defender = new UpdateItem { Category = Category.Windows, Title = "Antivirus Microsoft Defender" };
        Check(InstallPlan.For(new[] { defender }, -1).MaxMinutes <= 5, "estimation : Defender est rapide");
        Equal(0L, WindowsUpdateScanner.DownloadSize(0, 80 * Go), "taille absurde de Windows Update ignorée");
        Equal(Go, WindowsUpdateScanner.DownloadSize(0, Go), "taille de Windows Update");
        Check(RestoreHelp.IsOff(1, 1) && RestoreHelp.IsOff(null, 0) && !RestoreHelp.IsOff(null, 1) && !RestoreHelp.IsOff(null, null), "protection du système");

        var items = new[] { new UpdateItem { State = ItemState.Done }, new UpdateItem { State = ItemState.Running, Progress = 0.5 },
                            new UpdateItem { Progress = 1 }, new UpdateItem { State = ItemState.Failed } };
        Equal(0.625, InstallSequence.Progress(items), "jauge : pourcentage réel");

        var json = new System.Web.Script.Serialization.JavaScriptSerializer();
        var data = json.Deserialize<InstallJob.Data>(InstallJob.Serialize(new ScanResult(), Point.Empty, false, new InstallChoices { RestorePoint = false, PowerOff = true }));
        Check(!data.Choices.RestorePoint && data.Choices.PowerOff, "relance admin : choix d'avant l'installation");
    }

    /// <summary>« Passer à la suivante » : l'installation bloquée est laissée, la suivante se fait, et l'ancienne ne change plus rien.</summary>
    static void Skip()
    {
        bool was = Demo.Enabled;
        Demo.Enabled = true;
        try
        {
            var stuck = new UpdateItem { Source = Source.Winget, Category = Category.App, Title = "Bloquée", WingetId = "A.A" };
            var next = new UpdateItem { Source = Source.Winget, Category = Category.App, Title = "Suivante", WingetId = "B.B" };
            var pause = new InstallPause();
            bool asked = false;
            InstallSummary s = InstallEngine.Run(new List<UpdateItem> { stuck, next }, i =>
            {
                if (i == stuck && i.Progress > 0 && !asked) { asked = true; pause.SkipCurrent(); }
            }, pause);
            Equal(ItemState.Failed, stuck.State, "passer à la suivante : celle bloquée est comptée en échec");
            Equal(ItemState.Done, next.State, "passer à la suivante : la suivante s'installe");
            Equal(L.T("N’avançait plus : elle se termine peut-être toute seule, on est passé à la suite."), stuck.StateText, "passer à la suivante : l'ancienne ne change plus rien");
            Check(s.LeftRunning && s.Failed == 1 && s.Succeeded == 1, "passer à la suivante : bilan");
        }
        finally { Demo.Enabled = was; }
    }

    static void Amd()
    {
        string page = "<a href=\"https://drivers.amd.com/drivers/installer/26.20/whql/amd-software-adrenalin-edition-26.11.2-minimalsetup-261118_web.exe\">"
                    + "<a href=\"https://drivers.amd.com/drivers/installer/26.10/whql/amd-software-adrenalin-edition-26.9.1-minimalsetup-260920_web.exe\">";
        Equal("26.11.2", GpuScanner.AmdVersionFromPage(page), "AMD : version la plus récente de la page");
        Equal(null, GpuScanner.AmdVersionFromPage("<html>rien</html>"), "AMD : page sans version");
        Check(GpuScanner.IsNewer("26.11.2", "26.9.1"), "AMD : 26.11.2 plus récent que 26.9.1");
        Check(!GpuScanner.IsNewer("26.11.2", "26.11.2"), "AMD : même version");
    }
}
