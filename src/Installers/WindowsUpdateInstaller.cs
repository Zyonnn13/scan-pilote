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
                message = "Windows Update ne la propose plus. Relance l’analyse.";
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
                    status("Téléchargement…");
                    dynamic downloader = session.CreateUpdateDownloader();
                    downloader.Updates = collection;
                    dynamic download = Download(downloader, status);
                    int downloadCode = Convert.ToInt32(download.ResultCode);
                    if (downloadCode != 2 && downloadCode != 3)
                    {
                        uint dhr = unchecked((uint)Convert.ToInt32(download.HResult));
                        message = Friendly(item, dhr, "Le téléchargement a échoué. Tu pourras réessayer plus tard.");
                        return false;
                    }
                }

                status("Installation…");
                dynamic installer = session.CreateUpdateInstaller();
                installer.Updates = collection;
                dynamic result = Install(installer, status);
                int code = Convert.ToInt32(result.ResultCode);
                reboot = (bool)result.RebootRequired;
                Log.Write("Windows Update « " + item.Title + " » : résultat " + code + (reboot ? ", redémarrage nécessaire" : ""));

                if (code == 2 || code == 3)
                {
                    message = reboot ? "Installé, redémarrage nécessaire" : "Installé";
                    return true;
                }
                uint hr = unchecked((uint)Convert.ToInt32(result.HResult));
                message = Friendly(item, hr, "L’installation a échoué. Tu pourras réessayer plus tard.");
                return false;
            }
            catch (Exception ex)
            {
                Log.Error("Windows Update « " + item.Title + " »", ex);
                uint code = WindowsUpdateScanner.ErrorCode(ex);
                message = code == 0x80240016
                    ? Friendly(item, code, "Windows installe déjà autre chose. Réessaie plus tard.")
                    : Friendly(item, code, "L’installation a échoué. Tu pourras réessayer plus tard.");
                return false;
            }
        }

        /// <summary>Téléchargement asynchrone avec pourcentage ; repli sur la version simple si ça échoue.</summary>
        static dynamic Download(dynamic downloader, Action<string> status)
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
            WaitWithProgress(job, status, "Téléchargement…");
            return downloader.EndDownload(job);
        }

        static dynamic Install(dynamic installer, Action<string> status)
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
            WaitWithProgress(job, status, "Installation…");
            return installer.EndInstall(job);
        }

        static void WaitWithProgress(dynamic job, Action<string> status, string label)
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
            if (code == 0x80070070 || code == 0x8024A105) return "Pas assez d’espace sur le disque.";
            if (WindowsUpdateScanner.IsNetworkError(code)) return "Pas de connexion Internet.";
            return fallback;
        }
    }
}
