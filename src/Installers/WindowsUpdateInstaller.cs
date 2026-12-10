using System;
using System.Runtime.InteropServices;
using System.Threading;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

namespace ScanPilotes.Installers
{
    // Interfaces de rappel de Windows Update (wuapi.h). Windows Update les exige pour les versions
    // asynchrones de Download / Install, qui permettent de suivre le pourcentage d'avancement.
    [ComImport, Guid("8C3F1CDD-6173-4591-AEBD-A56A53CA77C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDownloadProgressChangedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IUnknown)] object job, [MarshalAs(UnmanagedType.IUnknown)] object args);
    }

    [ComImport, Guid("77254866-9F5B-4C8E-B9E2-C77A8530D64B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDownloadCompletedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IUnknown)] object job, [MarshalAs(UnmanagedType.IUnknown)] object args);
    }

    [ComImport, Guid("E01402D5-F8DA-43BA-A012-38894BD048F1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInstallationProgressChangedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IUnknown)] object job, [MarshalAs(UnmanagedType.IUnknown)] object args);
    }

    [ComImport, Guid("45F4F6F3-D602-4F98-9A8A-3EFA152AD2D3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInstallationCompletedCallback
    {
        void Invoke([MarshalAs(UnmanagedType.IUnknown)] object job, [MarshalAs(UnmanagedType.IUnknown)] object args);
    }

    /// <summary>Rappel vide : l'avancement est lu en interrogeant la tâche, plus simple et plus sûr.</summary>
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class WuCallback : IDownloadProgressChangedCallback, IDownloadCompletedCallback,
                              IInstallationProgressChangedCallback, IInstallationCompletedCallback
    {
        public void Invoke(object job, object args) { }
    }

    /// <summary>Télécharge et installe une mise à jour Windows Update (Windows ou pilote), avec le pourcentage.</summary>
    public static class WindowsUpdateInstaller
    {
        public static bool Install(UpdateItem item, Action<string> status, out string message, out bool reboot)
        {
            reboot = false;
            dynamic session = WindowsUpdateScanner.Session;
            dynamic update = item.Payload;
            if (update == null)
            {
                message = L.T("Windows Update ne la propose plus. Relancez l’analyse.");
                item.ErrorCode = "UpdateID " + item.UpdateId + " introuvable";
                return false;
            }
            try
            {
                dynamic collection = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
                try
                {
                    if (!(bool)update.EulaAccepted) update.AcceptEula();
                }
                catch { }
                collection.Add(update);

                if (!(bool)update.IsDownloaded)
                {
                    status(L.T("Téléchargement…"));
                    dynamic downloader = session.CreateUpdateDownloader();
                    downloader.Updates = collection;
                    dynamic download = Download(downloader, Half(item, 0), status);
                    int downloadCode = Convert.ToInt32(download.ResultCode);
                    if (downloadCode != 2 && downloadCode != 3)
                    {
                        uint dhr = unchecked((uint)Convert.ToInt32(download.HResult));
                        message = Friendly(item, dhr, L.T("Le téléchargement a échoué. Vous pourrez réessayer plus tard."));
                        return false;
                    }
                }

                status(L.T("Installation…"));
                dynamic installer = session.CreateUpdateInstaller();
                installer.Updates = collection;
                dynamic result = Install(installer, Half(item, 0.5), status);
                int code = Convert.ToInt32(result.ResultCode);
                reboot = (bool)result.RebootRequired;
                Log.Write("Windows Update « " + item.Title + " » : résultat " + code + (reboot ? ", redémarrage nécessaire" : ""));

                if (code == 2 || code == 3)
                {
                    message = reboot ? L.T("Installé, redémarrage nécessaire") : L.T("Installé");
                    return true;
                }
                uint hr = unchecked((uint)Convert.ToInt32(result.HResult));
                message = Friendly(item, hr, L.T("L’installation a échoué. Vous pourrez réessayer plus tard."));
                return false;
            }
            catch (Exception ex)
            {
                Log.Error("Windows Update « " + item.Title + " »", ex);
                uint code = WindowsUpdateScanner.ErrorCode(ex);
                message = Friendly(item, code, L.T("L’installation a échoué. Vous pourrez réessayer plus tard."));
                return false;
            }
        }

        /// <summary>Le téléchargement remplit la première moitié de la jauge, l'installation la seconde.</summary>
        static Action<int> Half(UpdateItem item, double start)
        {
            return percent => item.Progress = start + Math.Max(0, Math.Min(100, percent)) / 200.0;
        }

        /// <summary>Téléchargement asynchrone avec pourcentage ; repli sur la version simple si ça échoue.</summary>
        static dynamic Download(dynamic downloader, Action<int> progress, Action<string> status)
        {
            dynamic job;
            try
            {
                var cb = new WuCallback();
                job = downloader.BeginDownload(new UnknownWrapper(cb), new UnknownWrapper(cb), null);
            }
            catch (Exception ex)
            {
                Log.Error("téléchargement asynchrone (repli sur la version simple)", ex);
                return downloader.Download();
            }
            WaitWithProgress(job, progress, status, L.T("Téléchargement…"));
            return downloader.EndDownload(job);
        }

        static dynamic Install(dynamic installer, Action<int> progress, Action<string> status)
        {
            dynamic job;
            try
            {
                var cb = new WuCallback();
                job = installer.BeginInstall(new UnknownWrapper(cb), new UnknownWrapper(cb), null);
            }
            catch (Exception ex)
            {
                Log.Error("installation asynchrone (repli sur la version simple)", ex);
                return installer.Install();
            }
            WaitWithProgress(job, progress, status, L.T("Installation…"));
            return installer.EndInstall(job);
        }

        static void WaitWithProgress(dynamic job, Action<int> progress, Action<string> status, string label)
        {
            int lastPercent = -1;
            while (!(bool)job.IsCompleted)
            {
                try
                {
                    int percent = Convert.ToInt32(job.GetProgress().PercentComplete);
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress(percent);
                        status(label.TrimEnd('…') + "… " + percent + " %");
                    }
                }
                catch { }
                Thread.Sleep(700);
            }
        }

        static string Friendly(UpdateItem item, uint code, string fallback)
        {
            item.ErrorCode = "0x" + code.ToString("X8");
            return Message(code) ?? fallback;
        }

        /// <summary>Message clair pour les erreurs courantes de Windows Update, ou null si le code est inconnu.</summary>
        internal static string Message(uint code)
        {
            if (WindowsUpdateScanner.IsNetworkError(code)) return L.T("Pas de connexion Internet.");
            string blocked = WingetInstaller.BlockedMessage(code);
            if (blocked != null) return blocked;
            switch (code)
            {
                case 0x80070070:
                case 0x8024A105:
                    return L.T("Pas assez d’espace sur le disque. Libérez de la place, puis réessayez.");
                case 0x80240016:
                    return L.T("Windows installe déjà autre chose. Réessayez plus tard.");
                case 0x80240022:   // toutes les mises à jour ont échoué
                case 0x80070643:   // erreur de l'installateur (souvent Defender ou .NET)
                case 0x8024200D:   // téléchargement incomplet
                case 0x80242016:   // étape après redémarrage pas terminée
                case 0x8024001E:   // Windows Update s'arrêtait
                case 0x8024A10A:
                    return L.T("Windows Update n’a pas réussi à l’installer cette fois. Redémarrez le PC, puis réessayez.");
                case 0x80240017:
                    return L.T("Cette mise à jour ne concerne plus ce PC : rien à faire.");
                case 0x8024000B:
                case 0x8024000C:
                    return L.T("L’installation a été annulée. Vous pourrez réessayer plus tard.");
                case 0x80070422:
                    return L.T("Le service Windows Update est désactivé sur ce PC : Paramètres → Windows Update ne marchera pas non plus.");
                case 0x8024002E:
                    return L.T("Windows Update est bloqué sur ce PC (réglage de l’ordinateur).");
                case 0x80246007:
                case 0x80246008:
                case 0x80246017:
                case 0x80240438:
                    return L.T("Le téléchargement s’est mal passé. Réessayez plus tard.");
                case 0x800F0922:
                    return L.T("Windows n’a pas pu terminer l’installation. Redémarrez le PC, puis réessayez (avec le PC branché et connecté à Internet).");
                case 0x800F081F:
                case 0x800F0831:
                case 0x80073712:
                case 0x800F0988:
                    return L.T("Des fichiers de Windows sont abîmés. Ouvrez Paramètres → Windows Update et lancez la mise à jour depuis là ; si ça bloque encore, envoyez le rapport à quelqu’un pour vous aider.");
                case 0x80070005:
                    return L.T("Windows a refusé l’accès. Redémarrez le PC, puis réessayez.");
                case 0x80070020:
                    return L.T("Un fichier était utilisé par un autre programme. Redémarrez le PC, puis réessayez.");
                default:
                    return null;
            }
        }
    }
}
