using System;
using ScanPilotes.Scanners;

namespace ScanPilotes.Installers
{
    /// <summary>Télécharge et installe une mise à jour Windows Update (Windows ou pilote).</summary>
    public static class WindowsUpdateInstaller
    {
        public static bool Install(UpdateItem item, Action<string> status, out string message, out bool reboot)
        {
            reboot = false;
            dynamic session = WindowsUpdateScanner.Session;
            dynamic update = item.Payload;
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
                    dynamic download = downloader.Download();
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
                dynamic result = installer.Install();
                int code = Convert.ToInt32(result.ResultCode);
                reboot = (bool)result.RebootRequired;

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
                uint code = WindowsUpdateScanner.ErrorCode(ex);
                message = code == 0x80240016
                    ? Friendly(item, code, "Windows installe déjà autre chose. Réessaie plus tard.")
                    : Friendly(item, code, "L’installation a échoué. Tu pourras réessayer plus tard.");
                return false;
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
