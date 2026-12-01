using System;
using ScanPilotes.Scanners;

namespace ScanPilotes.Installers
{
    /// <summary>Met à jour une application avec « winget upgrade ».</summary>
    public static class WingetInstaller
    {
        public static bool Install(UpdateItem item, Action<string> status, out string message, out bool reboot)
        {
            reboot = false;
            status("Installation…");

            string args = "upgrade --id \"" + item.WingetId + "\" --exact --silent --source winget"
                        + " --accept-package-agreements --accept-source-agreements --disable-interactivity";
            if (item.CurrentVersion != null && item.CurrentVersion.StartsWith("<"))
                args += " --include-unknown";

            WingetResult r = Winget.Run(args, TimeSpan.FromMinutes(20));
            if (r.TimedOut)
            {
                item.ErrorCode = "délai dépassé";
                message = "L’installation a pris trop de temps. Tu pourras réessayer plus tard.";
                return false;
            }

            uint code = unchecked((uint)r.ExitCode);
            if (code != 0) item.ErrorCode = "0x" + code.ToString("X8");
            switch (code)
            {
                case 0:
                    message = "Installé";
                    return true;
                case 0x8A15002B:   // aucune mise à jour applicable
                    message = "Déjà à jour";
                    return true;
                case 0x8A150109:   // redémarrage nécessaire pour terminer
                case 0x8A15010A:
                    reboot = true;
                    message = "Installé, redémarrage nécessaire";
                    return true;
                case 0x8A150101:   // application en cours d'utilisation
                case 0x8A150103:
                    message = item.Title + " était ouvert. Ferme-le, puis réessaie.";
                    return false;
                case 0x8A150107:
                    message = "Pas de connexion Internet.";
                    return false;
                case 0x8A150105:
                    message = "Pas assez d’espace sur le disque.";
                    return false;
                default:
                    message = "L’installation a échoué. Tu pourras réessayer plus tard.";
                    return false;
            }
        }
    }
}
