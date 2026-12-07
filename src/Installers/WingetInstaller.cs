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
        const uint AnotherInstall = 0x8A150102;

        /// <summary>
        /// Délai d'une installation. Passé ce délai, on n'attend plus, mais on n'arrête pas winget :
        /// le couper au milieu peut laisser l'appli désinstallée.
        /// </summary>
        static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(45);

        public static bool Install(UpdateItem item, Action<string> status, out string message, out bool reboot)
        {
            reboot = false;
            if (!Winget.IsSafeId(item.WingetId))
            {
                Log.Write("Identifiant winget refusé (forme inattendue) : " + item.WingetId);
                item.ErrorCode = "identifiant refusé";
                message = "Pas installé : son identifiant n’a pas la forme attendue (refusé par sécurité).";
                return false;
            }
            if (item.Reinstall) return Reinstall(item, status, false, out message, out reboot);

            // Certaines mises à jour désinstallent l'ancienne version avant d'installer la nouvelle :
            // on note si l'appli est bien là avant, pour vérifier qu'elle l'est encore après.
            status("Préparation…");
            bool? before = IsInstalled(item.WingetId);

            status("Installation…");
            string args = "upgrade --id \"" + item.WingetId + "\" --exact --silent --source winget"
                        + " --accept-package-agreements --accept-source-agreements --disable-interactivity";
            if (item.CurrentVersion != null && item.CurrentVersion.StartsWith("<"))
                args += " --include-unknown";

            WingetResult r = RunWithRetries(item, args, status);
            if (r.TimedOut) return TooLong(item, out message);

            uint code = unchecked((uint)r.ExitCode);
            bool ok = Interpret(item, code, out message, out reboot);
            if (before != true || NothingChanged(code)) return ok;

            status("Vérification…");
            if (IsInstalled(item.WingetId) != false) return ok;

            Log.Write("winget " + item.WingetId + " : l’appli a disparu après la mise à jour (code 0x" + code.ToString("X8") + ")");
            return Reinstall(item, status, true, out message, out reboot);
        }

        /// <summary>
        /// Réinstalle une appli qu'une mise à jour a désinstallée (« winget install »).
        /// En cas d'échec, l'appli est gardée dans LostApps pour être proposée à la prochaine analyse.
        /// </summary>
        static bool Reinstall(UpdateItem item, Action<string> status, bool afterUpdate, out string message, out bool reboot)
        {
            reboot = false;
            status("Réinstallation…");
            string args = "install --id \"" + item.WingetId + "\" --exact --silent --source winget"
                        + " --accept-package-agreements --accept-source-agreements --disable-interactivity";
            WingetResult r = RunWithRetries(item, args, status);
            if (r.TimedOut) return TooLong(item, out message);

            uint code = unchecked((uint)r.ExitCode);
            bool ok = Interpret(item, code, out message, out reboot);
            if (ok)
            {
                status("Vérification…");
                ok = IsInstalled(item.WingetId) != false;
            }
            Log.Write("Réinstallation de " + item.WingetId + " : " + (ok ? "réussie" : "échec") + " (code 0x" + code.ToString("X8") + ")");

            if (ok)
            {
                LostApps.Remove(item.WingetId);
                message = reboot ? "Installé, redémarrage nécessaire" : afterUpdate ? "Installé (réinstallé après la mise à jour)" : "Réinstallé";
                item.Reinstall = false;
                return true;
            }

            LostApps.Add(item.WingetId, item.Title);
            item.Reinstall = true;      // « Réessayer » la réinstallera
            item.Permanent = false;
            if (item.ErrorCode == null) item.ErrorCode = "absente après réinstallation";
            message = (afterUpdate ? "La mise à jour a désinstallé " + item.Title + " et la réinstallation a échoué. " : "La réinstallation a échoué. ")
                    + "Scan Pilotes la proposera à la prochaine analyse ; sinon, installe-la depuis le site de l’éditeur.";
            return false;
        }

        /// <summary>
        /// Lance winget, puis réessaie si besoin : par le nom de l'appli (winget ne retrouve pas toujours
        /// l'identifiant), puis sans les droits administrateur (applis installées « pour moi seul »).
        /// </summary>
        static WingetResult RunWithRetries(UpdateItem item, string args, Action<string> status)
        {
            WingetResult r = Winget.Run(args, InstallTimeout, false);
            Log.Write("winget " + item.WingetId + " : code 0x" + unchecked((uint)r.ExitCode).ToString("X8") + (r.TimedOut ? " (trop long)" : ""));

            // winget ne retrouve parfois pas une appli par son identifiant (ex. PowerShell), mais bien par son nom.
            if (unchecked((uint)r.ExitCode) == NotFound && !r.TimedOut && !item.Title.EndsWith("…") && Winget.IsSafeName(item.Title))
            {
                args = args.Replace("--id \"" + item.WingetId + "\"", "--name \"" + item.Title + "\"");
                r = Winget.Run(args, InstallTimeout, false);
                Log.Write("winget « " + item.Title + " » (par le nom) : code 0x" + unchecked((uint)r.ExitCode).ToString("X8"));
            }

            // Certaines applis installées « pour moi seul » (Spotify, Discord…) refusent de se mettre à jour
            // en administrateur : on réessaie alors sans les droits administrateur.
            if (!IsSuccess(r) && !r.TimedOut && Program.IsAdmin && IsWorthRetryingUnelevated(r))
            {
                status("Nouvel essai sans les droits administrateur…");
                WingetResult retry = Winget.RunUnelevated(args, InstallTimeout, false);
                if (retry != null)
                {
                    Log.Write("winget " + item.WingetId + " sans droits admin : code 0x" + unchecked((uint)retry.ExitCode).ToString("X8"));
                    r = retry;
                }
            }
            return r;
        }

        static bool TooLong(UpdateItem item, out string message)
        {
            item.ErrorCode = "délai dépassé";
            message = "L’installation prend beaucoup de temps : elle continue en arrière-plan. Relance Scan Pilotes plus tard pour vérifier.";
            return false;
        }

        /// <summary>
        /// Vrai si l'appli est installée, faux si winget ne la trouve plus, null si on ne sait pas
        /// (winget ne répond pas, ou répond quelque chose d'inattendu).
        /// </summary>
        public static bool? IsInstalled(string wingetId)
        {
            if (!Winget.IsSafeId(wingetId)) return null;
            try
            {
                WingetResult r = Winget.Run("list --id \"" + wingetId + "\" --exact --accept-source-agreements --disable-interactivity",
                                            TimeSpan.FromMinutes(2));
                return ListResult(wingetId, r);
            }
            catch (Exception ex)
            {
                Log.Error("winget list " + wingetId, ex);
                return null;
            }
        }

        internal static bool? ListResult(string wingetId, WingetResult r)
        {
            if (r.TimedOut) return null;
            if ((r.Output ?? "").IndexOf(wingetId, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return unchecked((uint)r.ExitCode) == NotFound ? (bool?)false : null;
        }

        /// <summary>Codes pour lesquels winget n'a rien touché : inutile de vérifier que l'appli est toujours là.</summary>
        internal static bool NothingChanged(uint code)
        {
            return code == NoApplicableUpgrade || code == InUse || code == FileInUse || code == NoNetwork
                || code == DiskFull || code == TechnologyMismatch || code == UpgradeNotSupported || code == NotFound
                || code == AnotherInstall;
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

        public const string AlreadyUpToDate = "Déjà à jour";

        /// <summary>Le code de winget gardé dans ErrorCode (« 0x8A150114 »), ou 0.</summary>
        public static uint Code(UpdateItem item)
        {
            uint code = 0;
            if (item.ErrorCode != null && item.ErrorCode.StartsWith("0x"))
                uint.TryParse(item.ErrorCode.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out code);
            return code;
        }

        /// <summary>L'antivirus a bloqué l'installateur (vérification de sécurité de winget, ou fichier signalé comme virus).</summary>
        internal static bool IsAntivirus(uint code)
        {
            return code == 0x8A15002D || code == 0x800700E1 || code == 0x800700E2;
        }

        /// <summary>Bloqué par un réglage du PC (stratégie de groupe, contrôle des applications…), souvent mis par une organisation.</summary>
        internal static bool IsPolicy(uint code)
        {
            return code == 0x8A15003A || code == 0x800704EC || code == 0x800711C7;
        }

        public const string AntivirusMessage =
            "Votre antivirus a bloqué l’installation. Ce n’est pas grave" + " " + ": vous pourrez la mettre à jour vous-même plus tard.";
        public const string PolicyMessage =
            "Un réglage de ce PC bloque cette installation (souvent mis par une entreprise ou une école).";

        /// <summary>Traduit le code de sortie de winget en message pour l'utilisateur.</summary>
        internal static bool Interpret(UpdateItem item, uint code, out string message, out bool reboot)
        {
            reboot = false;
            item.ErrorCode = code == 0 ? null : "0x" + code.ToString("X8");
            item.InUse = code == InUse || code == FileInUse;
            item.Permanent = ManualApps.IsPermanent(code);
            switch (code)
            {
                case 0:
                    message = "Installé";
                    return true;
                case NoApplicableUpgrade:
                    message = AlreadyUpToDate;
                    return true;
                case RebootToFinish:
                case RebootForInstall:
                    reboot = true;
                    message = "Installé, redémarrage nécessaire";
                    return true;
                case InUse:
                case FileInUse:
                    message = item.Title + " était ouvert : clique sur « Réessayer », Scan Pilotes le fermera pour toi.";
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
                case AnotherInstall:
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
                    if (IsAntivirus(code)) message = AntivirusMessage;
                    else if (IsPolicy(code)) message = PolicyMessage;
                    else message = "L’installation a échoué (code " + item.ErrorCode + "). Tu pourras réessayer plus tard.";
                    return false;
            }
        }
    }
}
