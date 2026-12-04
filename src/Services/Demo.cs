using System;
using System.Collections.Generic;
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
            result.System.Manufacturer = "PC de démonstration";
            result.System.OsName = "Windows 11 (démo)";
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
            lost.Subtitle = "Désinstallée par une mise à jour qui a échoué : à réinstaller";
            result.Items.Add(lost);
            result.Items.Add(new UpdateItem
            {
                Category = Category.Windows, Source = Source.WindowsUpdate,
                Title = "Mise à jour cumulative de Windows 11 (démo)", UpdateId = "demo-1",
            });
            result.Items.Add(new UpdateItem
            {
                Category = Category.Driver, Source = Source.WindowsUpdate,
                Title = "Pilote audio Realtek (démo)", UpdateId = "demo-2",
            });
            UpdateItem backup = UpdateItem.Todo("Tes fichiers ne sont pas sauvegardés",
                "Si le PC tombe en panne ou est volé, Documents et Images seraient perdus. Windows peut les sauvegarder sur OneDrive "
                + "(5 Go gratuits). Si tu les sauvegardes déjà autrement, tu peux couper ce conseil dans « Paramètres ».",
                40, ActionKind.None, null, null);
            backup.ShortTitle = "Sauvegarde";
            backup.ShortText = "Pas sauvegardé : Documents et Images";
            if (Settings.BackupReminder) result.Items.Add(backup);
            result.Items.Add(UpdateItem.Tip("Santé du disque", "Bon état", null, null));
            if (Settings.StartupAdvice) result.Items.Add(UpdateItem.Tip("Démarrage du PC", "7 programmes se lancent avec Windows", null, null));
            result.Items.Add(ManualApps.Todo(new ManualApps.Entry
            {
                Id = "OPAutoClicker.OPAutoClicker", Title = "OP Auto Clicker", Code = 0x8A15008E,
            }));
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
                status(item.Reinstall ? "Réinstallation… " + p + " %" : "Installation… " + p + " %");
                Thread.Sleep(450);
            }

            switch (item.WingetId)
            {
                case "Discord.Discord":
                    if (attempt == 1)
                    {
                        item.ErrorCode = "0x8A150101";
                        item.InUse = true;
                        message = item.Title + " était ouvert : clique sur « Réessayer », Scan Pilotes le fermera pour toi.";
                        return false;
                    }
                    break;
                case "Parsec.Parsec":
                    item.ErrorCode = "0x8A150114";
                    item.Permanent = true;
                    message = "Cette appli se met à jour elle-même : ouvre-la pour lancer sa mise à jour.";
                    return false;
            }
            if (item.Category == Category.Windows) reboot = true;
            item.ErrorCode = null;
            message = reboot ? "Installé, redémarrage nécessaire" : item.Reinstall ? "Réinstallé" : "Installé";
            return true;
        }
    }
}
