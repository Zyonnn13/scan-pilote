using System;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

namespace ScanPilotes.Installers
{
    /// <summary>Met à jour une application avec « winget upgrade ».</summary>
    public static class WingetInstaller
    {
        const uint InUse = 0x8A150101, FileInUse = 0x8A150103, NoNetwork = 0x8A150107, DiskFull = 0x8A150105;
        const uint NoApplicableUpgrade = 0x8A15002B, RebootToFinish = 0x8A150109, RebootForInstall = 0x8A15010A;
        const uint TechnologyMismatch = 0x8A15008E, UpgradeNotSupported = 0x8A150114, NotFound = 0x8A150014;

        public static bool Install(UpdateItem item, Action<string> status, out string message, out bool reboot)
        {
            reboot = false;
            status("Installation…");

            string args = "upgrade --id \"" + item.WingetId + "\" --exact --silent --source winget"
                        + " --accept-package-agreements --accept-source-agreements --disable-interactivity";
            if (item.CurrentVersion != null && item.CurrentVersion.StartsWith("<"))
                args += " --include-unknown";

            WingetResult r = Winget.Run(args, TimeSpan.FromMinutes(20));
            Log.Write("winget " + item.WingetId + " : code 0x" + unchecked((uint)r.ExitCode).ToString("X8") + (r.TimedOut ? " (trop long)" : ""));

            // winget ne retrouve parfois pas une appli par son identifiant (ex. PowerShell), mais bien par son nom.
            if (unchecked((uint)r.ExitCode) == NotFound && !r.TimedOut && !item.Title.EndsWith("…"))
            {
                args = args.Replace("--id \"" + item.WingetId + "\"", "--name \"" + item.Title + "\"");
                r = Winget.Run(args, TimeSpan.FromMinutes(20));
                Log.Write("winget « " + item.Title + " » (par le nom) : code 0x" + unchecked((uint)r.ExitCode).ToString("X8"));
            }

            // Certaines applis installées « pour moi seul » (Spotify, Discord…) refusent de se mettre à jour
            // en administrateur : on réessaie alors sans les droits administrateur.
            if (!IsSuccess(r) && !r.TimedOut && Program.IsAdmin && IsWorthRetryingUnelevated(r))
            {
                status("Nouvel essai sans les droits administrateur…");
                WingetResult retry = Winget.RunUnelevated(args, TimeSpan.FromMinutes(20));
                if (retry != null)
                {
                    Log.Write("winget " + item.WingetId + " sans droits admin : code 0x" + unchecked((uint)retry.ExitCode).ToString("X8"));
                    r = retry;
                }
            }

            if (r.TimedOut)
            {
                item.ErrorCode = "délai dépassé";
                message = "L’installation a pris trop de temps. Tu pourras réessayer plus tard.";
                return false;
            }
            return Interpret(item, unchecked((uint)r.ExitCode), out message, out reboot);
        }

        static bool IsSuccess(WingetResult r)
        {
            uint code = unchecked((uint)r.ExitCode);
            return code == 0 || code == NoApplicableUpgrade || code == RebootToFinish || code == RebootForInstall;
        }

        static bool IsWorthRetryingUnelevated(WingetResult r)
        {
            uint code = unchecked((uint)r.ExitCode);
            return code != InUse && code != FileInUse && code != NoNetwork && code != DiskFull
                && code != TechnologyMismatch && code != UpgradeNotSupported && code != NotFound;
        }

        /// <summary>Traduit le code de sortie de winget en message pour l'utilisateur.</summary>
        internal static bool Interpret(UpdateItem item, uint code, out string message, out bool reboot)
        {
            reboot = false;
            item.ErrorCode = code == 0 ? null : "0x" + code.ToString("X8");
            switch (code)
            {
                case 0:
                    message = "Installé";
                    return true;
                case NoApplicableUpgrade:
                    message = "Déjà à jour";
                    return true;
                case RebootToFinish:
                case RebootForInstall:
                    reboot = true;
                    message = "Installé, redémarrage nécessaire";
                    return true;
                case InUse:
                case FileInUse:
                    message = item.Title + " était ouvert. Ferme-le, puis réessaie.";
                    return false;
                case NoNetwork:
                    message = "Pas de connexion Internet.";
                    return false;
                case DiskFull:
                    message = "Pas assez d’espace sur le disque.";
                    return false;
                case TechnologyMismatch:
                    message = "Cette version ne peut pas s’installer par-dessus l’ancienne : mets-la à jour depuis le site de l’éditeur.";
                    return false;
                case UpgradeNotSupported:
                    message = "Cette appli se met à jour elle-même : ouvre-la pour lancer sa mise à jour.";
                    return false;
                case NotFound:
                    message = "L’outil de mise à jour ne retrouve pas cette appli : mets-la à jour depuis l’appli elle-même.";
                    return false;
                case 0x8A150102:
                    message = "Une autre installation était déjà en cours. Réessaie dans quelques minutes.";
                    return false;
                case 0x8A150106:
                    message = "Pas assez de mémoire. Ferme d’autres applis, puis réessaie.";
                    return false;
                case 0x8A150111:
                    message = "L’appli est utilisée par un autre programme. Redémarre le PC, puis réessaie.";
                    return false;
                case 0x8A15010C:
                    message = "L’installation a été annulée.";
                    return false;
                case 0x8A150011:
                    message = "Le fichier téléchargé ne correspond pas à celui attendu (sécurité). Réessaie plus tard.";
                    return false;
                default:
                    message = "L’installation a échoué (code " + item.ErrorCode + "). Tu pourras réessayer plus tard.";
                    return false;
            }
        }
    }
}
