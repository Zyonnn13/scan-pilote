using System;
using System.Collections.Generic;
using ScanPilotes.Scanners;

namespace ScanPilotes.Installers
{
    public class InstallSummary
    {
        public int Succeeded;
        public int Failed;
        public bool RebootRequired;
    }

    /// <summary>Installe les éléments un par un et signale chaque changement d'état.</summary>
    public static class InstallEngine
    {
        /// <param name="changed">Appelé (depuis un autre thread) à chaque changement d'état d'un élément.</param>
        public static InstallSummary Run(List<UpdateItem> items, Action<UpdateItem> changed)
        {
            var summary = new InstallSummary();
            foreach (UpdateItem item in items)
            {
                item.State = ItemState.Running;
                item.StateText = "Préparation…";
                item.ErrorCode = null;
                changed(item);

                UpdateItem current = item;
                Action<string> status = text =>
                {
                    current.StateText = text;
                    changed(current);
                };

                bool ok;
                bool reboot = false;
                string message;
                try
                {
                    if (item.Source == Source.Winget)
                        ok = WingetInstaller.Install(item, status, out message, out reboot);
                    else
                        ok = WindowsUpdateInstaller.Install(item, status, out message, out reboot);
                }
                catch (Exception ex)
                {
                    ok = false;
                    item.ErrorCode = ex.Message;
                    message = "L’installation a échoué. Tu pourras réessayer plus tard.";
                }

                ScanPilotes.Services.Log.Write("Installation « " + item.Title + " » : " + message
                    + (string.IsNullOrEmpty(item.ErrorCode) ? "" : " (" + item.ErrorCode + ")"));
                item.State = ok ? ItemState.Done : ItemState.Failed;
                item.StateText = message;
                if (ok) summary.Succeeded++;
                else summary.Failed++;
                if (reboot) summary.RebootRequired = true;
                changed(item);
            }

            if (SystemScanner.IsRebootPending()) summary.RebootRequired = true;
            return summary;
        }
    }
}
