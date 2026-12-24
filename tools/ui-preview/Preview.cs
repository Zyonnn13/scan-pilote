using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using ScanPilotes;
using ScanPilotes.Installers;
using ScanPilotes.Scanners;
using ScanPilotes.Ui;
using ScanPilotes.Services;
using W = ScanPilotes.Wpf;

// Aperçu de l'interface : affiche un écran de l'app avec de fausses données (rien n'est analysé ni installé).
// Écrans : home, b (choses à faire), c (tout à jour), d (non vérifié), install, done, detail. Ajouter « dark » pour le mode sombre.
// Lancer avec : .\tools\ui-preview\preview.ps1 detail dark
static class Preview
{
    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

    [STAThread]
    static void Main(string[] args)
    {
        string screen = args.Length > 0 ? args[0] : "b";
        ScanPilotes.Services.L.English = args.Contains("en");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        float? text = null;
        if (args.Contains("texte150")) text = 1.5f;
        Theme.Init(args.Contains("dark"), args.Contains("contraste") ? true : (bool?)null, text);
        if (screen.StartsWith("setup"))
        {
            var installer = new InstallerForm(screen == "setup-maj" ? new Version(1, 1, 0) : null);
            if (screen == "setup-fin")
                installer.Shown += delegate { typeof(InstallerForm).GetMethod("ShowDone", F).Invoke(installer, null); };
            Application.Run(installer);
            return;
        }
        W.MainWindow.Init();
        var form = new W.MainWindow(false);
        ScanResult r = Fake(screen);
        typeof(W.MainWindow).GetField("_scan", F).SetValue(form, r);

        form.ContentRendered += delegate
        {
            switch (screen)
            {
                case "home": break;
                case "analyse":   // vraie analyse (lecture seule : rien n'est installé)
                    typeof(W.MainWindow).GetMethod("StartScan", F).Invoke(form, null);
                    break;
                case "tuto1": case "tuto2": case "tuto3": case "tuto4": case "tuto5": case "tuto6":
                    typeof(W.MainWindow).GetMethod("ShowTutorial", F).Invoke(form, new object[] { screen[4] - '1' });
                    break;
                case "install":
                {
                    List<UpdateItem> items = r.AutoItems.OrderBy(i => i.Category == Category.App ? 0 : 2).ToList();
                    items = items.Skip(items.Count - 2).Concat(items.Take(items.Count - 2)).ToList();
                    Set(items[0], ItemState.Done, "Installé");
                    Set(items[1], ItemState.Failed, "Pas assez d’espace sur le disque.");
                    Set(items[2], ItemState.Running, "Téléchargement…");
                    var p = new object[] { items, new W.RoundButton(L.T("Mettre en pause"), W.ButtonKind.Secondary), null, null, null };
                    typeof(W.MainWindow).GetMethod("BuildInstallScreen", F).Invoke(form, p);
                    ((W.ProgressRing)p[2]).Value = 0.11;
                    ((W.TextBlock)p[3]).Text = L.F("{0} sur {1} : {2}", 3, 27, "Google Chrome");
                    if (args.Contains("bloque"))
                        typeof(W.MainWindow).GetMethod("ShowStall", F).Invoke(form, new object[] { items[2], new InstallPause(), (Action)delegate { } });
                    break;
                }
                case "avant": case "avant-off":
                    ScanPilotes.Services.Demo.Enabled = true;
                    RestoreHelp.DemoProtectionOff = screen == "avant-off";
                    typeof(W.MainWindow).GetMethod("ShowBefore", F).Invoke(form, null);
                    break;
                case "applis":
                    foreach (string app in new[] { "Parsec", "PowerShell", "OP Auto Clicker" })
                        r.Items.Add(ManualApps.Todo(new ManualApps.Entry { Id = "X.Y", Title = app, Code = app == "Parsec" ? ManualApps.UpgradeNotSupported : ManualApps.TechnologyMismatch }));
                    typeof(W.MainWindow).GetMethod("ShowManualApps", F).Invoke(form, new object[] { (Action)delegate { } });
                    break;
                case "gros":
                    ScanPilotes.Services.Demo.Enabled = true;
                    r.Items.First(i => i.Title == "Steam").Bytes = 4L * 1024 * 1024 * 1024;
                    typeof(W.MainWindow).GetMethod("ShowBefore", F).Invoke(form, null);
                    break;
                case "premier": typeof(W.MainWindow).GetMethod("ShowFirstHome", F).Invoke(form, null); break;
                case "demarrage":
                    ScanPilotes.Services.Demo.Enabled = true;
                    typeof(W.MainWindow).GetMethod("ShowStartup", F, null, new[] { typeof(Action) }, null).Invoke(form, new object[] { (Action)delegate { } });
                    break;
                case "batterie":
                    typeof(W.MainWindow).GetMethod("ShowBattery", F).Invoke(form, new object[] { (Action)delegate { }, 62 });
                    break;
                case "win11": case "win11-non": case "win11-inconnu":
                {
                    var answer = new Windows11Scanner.Result { Answer = screen == "win11" ? Windows11Scanner.Answer.Yes : screen == "win11-non" ? Windows11Scanner.Answer.No : Windows11Scanner.Answer.Unknown };
                    if (screen == "win11-non") answer.Reasons.Add(L.T("le processeur est trop ancien"));
                    Windows11Scanner.Forced = answer;
                    typeof(W.MainWindow).GetMethod("ShowWindows11", F).Invoke(form, new object[] { (Action)delegate { } });
                    break;
                }
                case "reglages":
                    typeof(W.MainWindow).GetMethod("ShowSettings", F).Invoke(form, new object[] { (Action)delegate { } });
                    break;
                case "probleme":
                    typeof(W.MainWindow).GetMethod("ShowProblem", F).Invoke(form, new object[] { (Action)delegate { } });
                    break;
                case "eteindre":
                    ScanPilotes.Services.Demo.Enabled = true;
                    typeof(W.MainWindow).GetField("_install", F).SetValue(form, new InstallSummary { Succeeded = 25 });
                    typeof(W.MainWindow).GetMethod("PowerOffSoon", F).Invoke(form, null);
                    break;
                case "done":
                {
                    foreach (UpdateItem i in r.AutoItems) Set(i, ItemState.Done, "Installé");
                    Set(r.Items[0], ItemState.Failed, "Pas assez d’espace sur le disque.");
                    UpdateItem spotify = r.Items.First(i => i.Title == "Spotify");
                    Set(spotify, ItemState.Failed, "Spotify était ouvert. Ferme-le, puis réessaie.");
                    var s = new InstallSummary { Succeeded = 25, Failed = 2, RebootRequired = true };
                    typeof(W.MainWindow).GetField("_install", F).SetValue(form, s);
                    typeof(W.MainWindow).GetMethod("ShowDone", F).Invoke(form, null);
                    break;
                }
                case "choix":
                    typeof(W.MainWindow).GetField("_choosing", F).SetValue(form, true);
                    r.Items.First(i => i.Title == "Spotify").Selected = false;
                    r.Items.Add(new UpdateItem { Category = Category.Manual, Security = true, Title = "Le pare-feu de Windows est désactivé",
                        Subtitle = "Le pare-feu bloque les connexions dangereuses venant d’Internet. Réactive-le.", Priority = 85,
                        Action = ActionKind.OpenLink, ActionText = "Ouvrir le pare-feu" });
                    typeof(W.MainWindow).GetMethod("ShowResult", F).Invoke(form, null);
                    break;
                case "detail":
                    typeof(W.MainWindow).GetMethod("ShowDetail", F).Invoke(form, new object[] { (Action)delegate { } });
                    break;
                default:
                    typeof(W.MainWindow).GetMethod("ShowResult", F).Invoke(form, null);
                    break;
            }
        };
        W.MainWindow.Run(form);
    }

    static void Set(UpdateItem i, ItemState s, string text) { i.State = s; i.StateText = text; }

    static ScanResult Fake(string screen)
    {
        var r = new ScanResult();
        r.WindowsChecked = true;
        r.AppsChecked = true;
        r.LastWindowsUpdate = DateTime.Today.AddDays(-94);
        r.System.OsName = "Windows 11 Famille";
        r.System.OsVersion = "24H2";
        r.System.Build = 26100;
        r.System.Ubr = 2314;
        r.System.Manufacturer = "LENOVO";
        r.System.Model = "82KU";
        r.System.ProductVersion = "IdeaPad 3 15ALC6";
        if (screen == "c") { r.LastWindowsUpdate = DateTime.Today.AddDays(-3); return r; }

        r.Items.Add(new UpdateItem { Category = Category.Windows, Source = Source.WindowsUpdate, Title = "Mise à jour de sécurité Windows", Subtitle = "Mise à jour de sécurité · KB5070312", Important = true, Priority = 10 });
        r.Items.Add(new UpdateItem { Category = Category.Windows, Source = Source.WindowsUpdate, Title = "Antivirus Microsoft Defender", Subtitle = "Mise à jour des définitions de virus", NewVersion = "1.421.618.0", Priority = 5 });

        string[] apps = { "Google Chrome|130.0.6723.117|131.0.6778.86", "Mozilla Firefox|132.0.2|133.0", "VLC media player|3.0.20|3.0.21",
            "7-Zip|23.01|24.08", "Notepad++|8.6.9|8.7.1", "Zoom Workplace|6.2.5|6.2.11", "Discord|1.0.9168|1.0.9172",
            "Spotify|1.2.48.405|1.2.50.335", "Adobe Acrobat Reader|24.003.20112|24.005.20307", "LibreOffice|24.2.7|24.8.3",
            "Steam|2.10.91.91|2.10.91.94", "WhatsApp|2.2440.9|2.2444.6", "Microsoft Teams|24277.3502|24295.605",
            "Audacity|3.6.4|3.7.0", "GIMP|2.10.36|2.10.38", "Paint.NET|5.0.13|5.1", "Java (Oracle)|8u421|8u431",
            "Mozilla Thunderbird|128.3.1|128.5.0", "WinRAR|6.24|7.01", "OBS Studio|30.2.3|31.0.0", "Brave|1.71.118|1.73.89",
            "Dropbox|211.4.6008|213.4.5986", "KeePass|2.56|2.57.1", "Epic Games Launcher|17.2.0|17.3.1", "Signal|7.31.0|7.34.0" };
        if (screen != "d")
            foreach (string a in apps)
            {
                string[] p = a.Split('|');
                r.Items.Add(new UpdateItem { Category = Category.App, Source = Source.Winget, Title = p[0], CurrentVersion = p[1], NewVersion = p[2], WingetId = p[0] });
            }
        else
        {
            r.AppsChecked = false;
            r.Items.Add(WingetScanner.ErrorItem(new TimeoutException()));
        }

        r.Items.Add(new UpdateItem { Category = Category.Info, Title = "AMD Radeon Graphics", ShortText = "31.0.21912.14 · à jour" });
        r.Items.Add(UpdateItem.Tip("Espace disque", "18 Go libres sur 476 Go", "Libérer", "ms-settings:storagesense"));
        var bios = UpdateItem.Tip("BIOS", "Version 1.12 (2023)", "Site du fabricant", "https://www.google.com");
        bios.ShortText = "Version 1.12 (2023)";
        r.Items.Add(bios);

        if (screen == "b" || screen == "detail")
        {
            var gpu = UpdateItem.Todo("Pilote de carte graphique NVIDIA à mettre à jour", "Ce pilote se télécharge directement sur le site de NVIDIA.", 50, ActionKind.OpenLink, "Ouvrir le site NVIDIA", "https://www.nvidia.com/fr-fr/drivers/");
            gpu.ShortTitle = "Pilote NVIDIA"; gpu.ShortText = "Mise à jour à télécharger soi-même"; gpu.ShortAction = "Ouvrir le site";
            gpu.DriverRowTitle = "NVIDIA GeForce RTX 3050 Laptop"; gpu.DriverRowText = "546.33 · à faire vous-même";
            r.Items.Add(gpu);
            var dev = UpdateItem.Todo("Périphérique inconnu – Aucun pilote installé", "Un appareil de votre PC n’a pas de pilote, il ne marche peut-être pas.", 60, ActionKind.OpenLink, "Chercher le pilote", "https://www.catalog.update.microsoft.com/");
            dev.ShortTitle = "Périphérique inconnu"; dev.ShortText = @"PCI\VEN_10EC&DEV_5287"; dev.ShortAction = "Chercher";
            dev.DriverRowTitle = "Périphérique inconnu"; dev.DriverRowText = "Aucun pilote installé";
            r.Items.Add(dev);
            var reboot = UpdateItem.Todo("Un redémarrage est en attente", "Des mises à jour attendent un redémarrage pour se terminer. Enregistrez votre travail avant.", 100, ActionKind.Restart, "Redémarrer maintenant", null);
            reboot.ShortTitle = "Redémarrage en attente"; reboot.ShortText = "Demandé par une mise à jour précédente"; reboot.ShortAction = "Redémarrer";
            r.Items.Add(reboot);
        }
        r.Items = r.Items.OrderBy(i => (int)i.Category).ThenByDescending(i => i.Priority).ToList();
        return r;
    }
}
