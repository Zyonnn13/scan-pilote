using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ScanPilotes.Scanners;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Mode démo (--demo) : une fausse analyse et de fausses installations, pour voir et tester
    /// tous les écrans sans rien analyser ni rien installer sur le PC.
    /// </summary>
    public static class Demo
    {
        public const string Arg = "--demo";
        public static bool Enabled;

        /// <summary>Nombre de passages par app (la 2ᵉ fois, « Discord ouvert » réussit : teste « Réessayer »).</summary>
        static readonly Dictionary<string, int> Attempts = new Dictionary<string, int>();

        public static ScanResult Scan(Action<int, ItemState> onStep)
        {
            for (int i = 0; i < ScanEngine.StepNames.Length; i++)
                if (onStep != null) onStep(i, ItemState.Running);
            for (int i = 0; i < ScanEngine.StepNames.Length; i++)
            {
                Thread.Sleep(700);
                if (onStep != null) onStep(i, ItemState.Done);
            }

            var result = new ScanResult();
            result.System.Manufacturer = L.T("PC de démonstration");
            result.System.OsName = L.T("Windows 11 (démo)");
            result.WindowsChecked = true;
            result.AppsChecked = true;
            result.LastWindowsUpdate = DateTime.Today.AddDays(-12);
            result.Items.Add(App("Google Chrome", "Google.Chrome", "131.0.1", "131.0.4"));
            result.Items.Add(App("Discord", "Discord.Discord", "1.0.9170", "1.0.9175"));
            result.Items.Add(App("VLC media player", "VideoLAN.VLC", "3.0.20", "3.0.21"));
            result.Items.Add(App("Parsec", "Parsec.Parsec", "150-93", "150-97"));
            var lost = App("Oracle VirtualBox", "Oracle.VirtualBox", null, null);
            lost.Reinstall = true;
            lost.Important = true;
            lost.Subtitle = L.T("Désinstallée par une mise à jour qui a échoué : à réinstaller");
            result.Items.Add(lost);
            result.Items.Add(new UpdateItem
            {
                Category = Category.Windows, Source = Source.WindowsUpdate,
                Title = L.T("Mise à jour cumulative de Windows 11 (démo)"), UpdateId = "demo-1",
            });
            result.Items.Add(new UpdateItem
            {
                Category = Category.Driver, Source = Source.WindowsUpdate,
                Title = L.T("Pilote audio Realtek (démo)"), UpdateId = "demo-2",
            });
            string demoList = HealthScanner.JoinFrench(new System.Collections.Generic.List<string> { L.T("Documents"), L.T("Images") });
            UpdateItem backup = UpdateItem.Todo(L.T("Vos fichiers ne sont pas sauvegardés"),
                L.F("Si le PC tombe en panne ou est volé, {0} seraient perdus. Windows peut les sauvegarder sur OneDrive (5 Go gratuits). Si vous les sauvegardez déjà autrement, vous pouvez couper ce conseil dans « Paramètres ».", demoList),
                40, ActionKind.None, null, null);
            backup.ShortTitle = L.T("Sauvegarde");
            backup.ShortText = L.F("Pas sauvegardé : {0}", demoList);
            if (Settings.BackupReminder) result.Items.Add(backup);
            UpdateItem disk = UpdateItem.Tip(L.T("Santé du disque"), L.T("Bon état"), null, null);
            disk.Good = L.T("Disque en bon état");
            result.Items.Add(disk);
            UpdateItem security = UpdateItem.Tip(L.T("Sécurité"), L.T("Antivirus et pare-feu actifs"), null, null);
            security.Good = L.T("Antivirus et pare-feu actifs");
            result.Items.Add(security);
            if (Settings.StartupAdvice) result.Items.Add(HealthScanner.Startup());
            result.Items.Add(BatteryScanner.Check());
            result.Items.Add(ManualApps.Todo(new ManualApps.Entry
            {
                Id = "OPAutoClicker.OPAutoClicker", Title = "OP Auto Clicker", Code = 0x8A15008E,
            }));
            result.Items = result.Items.OrderBy(i => (int)i.Category).ThenByDescending(i => i.Priority).ToList();
            return result;
        }

        static UpdateItem App(string title, string id, string current, string available)
        {
            return new UpdateItem
            {
                Category = Category.App, Source = Source.Winget,
                Title = title, WingetId = id, CurrentVersion = current, NewVersion = available,
            };
        }

        /// <summary>Fausse installation : quelques secondes, puis un résultat prévu à l'avance selon l'appli.</summary>
        public static bool Install(UpdateItem item, Action<string> status, out string message, out bool reboot)
        {
            reboot = false;
            int attempt;
            lock (Attempts)
            {
                Attempts.TryGetValue(item.Title, out attempt);
                Attempts[item.Title] = ++attempt;
            }
            for (int p = 0; p <= 100; p += 20)
            {
                item.Progress = p / 100.0;
                status(item.Reinstall ? L.F("Réinstallation… {0} %", p) : L.F("Installation… {0} %", p));
                Thread.Sleep(450);
            }

            switch (item.WingetId)
            {
                case "Discord.Discord":
                    if (attempt == 1)
                    {
                        item.ErrorCode = "0x8A150101";
                        item.InUse = true;
                        message = L.F("{0} était ouvert : cliquez sur « Réessayer », Scan Pilotes le fermera pour vous.", item.Title);
                        return false;
                    }
                    break;
                case "Parsec.Parsec":
                    item.ErrorCode = "0x8A150114";
                    item.Permanent = true;
                    message = L.T("Cette appli se met à jour elle-même : ouvrez-la pour lancer sa mise à jour.");
                    return false;
            }
            if (item.Category == Category.Windows) reboot = true;
            item.ErrorCode = null;
            message = reboot ? L.T("Installé, redémarrage nécessaire") : item.Reinstall ? L.T("Réinstallé") : L.T("Installé");
            return true;
        }
    }
}
