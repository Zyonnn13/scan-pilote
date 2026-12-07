using System;
using System.Collections.Generic;
using System.Threading;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

namespace ScanPilotes.Installers
{
    public class InstallSummary
    {
        public int Succeeded;
        public int Failed;
        /// <summary>Applis laissées de côté parce qu'elles étaient ouvertes (mode « tout seul »).</summary>
        public int Skipped;
        public bool RebootRequired;
    }

    /// <summary>
    /// Bouton « Pause » : on ne coupe jamais une installation en cours (ça peut casser l'appli),
    /// on attend qu'elle se termine, puis on s'arrête avant la suivante jusqu'à « Reprendre ».
    /// </summary>
    public class InstallPause
    {
        readonly object _lock = new object();
        bool _requested, _waiting;

        /// <summary>Appelé (depuis le thread d'installation) quand la pause commence vraiment.</summary>
        public event Action Paused;

        public bool Requested { get { lock (_lock) return _requested; } }

        public void Request()
        {
            lock (_lock) _requested = true;
        }

        public void Resume()
        {
            lock (_lock)
            {
                _requested = false;
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>Si une pause est demandée : prévient, puis attend « Reprendre ».</summary>
        public void WaitIfRequested()
        {
            lock (_lock)
            {
                if (!_requested) return;
                _waiting = true;
            }
            Log.Write("Installation : en pause");
            Action paused = Paused;
            if (paused != null) paused();
            lock (_lock)
            {
                while (_requested) Monitor.Wait(_lock);
                _waiting = false;
            }
            Log.Write("Installation : reprise");
        }

        /// <summary>Vrai pendant l'attente (rien ne s'installe : on peut fermer sans risque).</summary>
        public bool IsWaiting { get { lock (_lock) return _waiting; } }
    }

    /// <summary>Installe les éléments un par un et signale chaque changement d'état.</summary>
    public static class InstallEngine
    {
        /// <param name="changed">Appelé (depuis un autre thread) à chaque changement d'état d'un élément.</param>
        /// <param name="pause">Peut être null (mode automatique, tests).</param>
        /// <param name="skipOpenApps">Mode « tout seul » : ne pas toucher aux applis ouvertes (on s'en sert peut-être).</param>
        public static InstallSummary Run(List<UpdateItem> items, Action<UpdateItem> changed, InstallPause pause = null,
                                         bool skipOpenApps = false)
        {
            var summary = new InstallSummary();
            // Par ici passent toutes les installations : un PC géré par une organisation n'en reçoit aucune.
            if (ManagedPc.IsManaged)
            {
                Log.Write("Installation refusée : PC géré par une organisation");
                return summary;
            }
            bool gameRunning = false;
            foreach (UpdateItem item in items)
            {
                if (pause != null) pause.WaitIfRequested();
                item.InUse = false;
                item.Permanent = false;

                // Mode « tout seul » : on n'installe rien pendant un jeu en plein écran (on attend un peu, puis on remet à plus tard).
                if (skipOpenApps && !Demo.Enabled && (gameRunning || !GameMode.WaitUntilFree(TimeSpan.FromMinutes(20), "l'installation")))
                {
                    gameRunning = true;
                    item.StateText = L.T("Pas installé : un jeu était en plein écran (ce sera pour la prochaine fois).");
                    summary.Skipped++;
                    changed(item);
                    continue;
                }

                // Batterie presque vide : une coupure en pleine installation peut tout abîmer.
                if (Power.IsLow(Power.StopPercent))
                {
                    item.State = ItemState.Failed;
                    item.StateText = L.T("Pas installé : la batterie est presque vide. Branchez le chargeur, puis réessayez.");
                    item.ErrorCode = L.T("batterie faible");
                    summary.Failed++;
                    Log.Write("Installation « " + item.Title + " » : sautée, batterie faible");
                    changed(item);
                    continue;
                }

                if (skipOpenApps && item.Source == Source.Winget && !item.Reinstall && !Demo.Enabled && RunningApps.IsRunning(item.Title))
                {
                    item.StateText = L.T("Pas mise à jour : l’appli était ouverte (ce sera pour la prochaine fois).");
                    summary.Skipped++;
                    Log.Write("Installation « " + item.Title + " » : sautée, l’appli est ouverte");
                    changed(item);
                    continue;
                }
                item.State = ItemState.Running;
                item.StateText = L.T("Préparation…");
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
                    if (Demo.Enabled)
                        ok = Demo.Install(item, status, out message, out reboot);
                    else if (item.Source == Source.Winget)
                        ok = WingetInstaller.Install(item, status, out message, out reboot);
                    else
                        ok = WindowsUpdateInstaller.Install(item, status, out message, out reboot);
                }
                catch (Exception ex)
                {
                    ok = false;
                    item.ErrorCode = ex.Message;
                    message = L.T("L’installation a échoué. Vous pourrez réessayer plus tard.");
                }

                Log.Write("Installation « " + item.Title + " » : " + message
                    + (string.IsNullOrEmpty(item.ErrorCode) ? "" : " (" + item.ErrorCode + ")"));
                if (ok && message != WingetInstaller.AlreadyUpToDate) History.Add(item.Title);
                // Échec qui se reproduira à chaque fois : la prochaine analyse la mettra dans « À faire toi-même ».
                if (!ok && item.Permanent && !item.Reinstall && item.Source == Source.Winget)
                    ManualApps.Add(item.WingetId, item.Title, WingetInstaller.Code(item));
                // Mise à jour de Windows qui échoue encore et encore : après 2 fois, on renverra vers Windows Update.
                WindowsFailures.Record(item, ok);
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
