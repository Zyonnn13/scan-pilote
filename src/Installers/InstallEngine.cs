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
        /// <summary>Une installation bloquée a été laissée derrière (« Passer à la suivante ») : elle tourne peut-être encore.</summary>
        public bool LeftRunning;
    }

    /// <summary>
    /// Bouton « Pause » : on ne coupe jamais une installation en cours (ça peut casser l'appli),
    /// on attend qu'elle se termine, puis on s'arrête avant la suivante jusqu'à « Reprendre ».
    /// </summary>
    public class InstallPause
    {
        readonly object _lock = new object();
        bool _requested, _waiting;

        volatile bool _skip;

        /// <summary>« Passer à la suivante » : l'installation en cours n'avance plus. On ne la coupe pas, on arrête de l'attendre.</summary>
        public void SkipCurrent() { _skip = true; }

        internal bool SkipRequested { get { return _skip; } }
        internal void ClearSkip() { _skip = false; }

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

                // Les installations précédentes ont pu remplir le disque : on vérifie avant chacune.
                if (!Demo.Enabled && !InstallPlan.Fits(item, InstallPlan.FreeSpace()))
                {
                    item.State = ItemState.Failed;
                    item.StateText = L.T("Pas installé : il n’y a plus assez de place sur le disque. Libérez de la place, puis réessayez.");
                    item.ErrorCode = L.T("disque plein");
                    summary.Failed++;
                    Log.Write("Installation « " + item.Title + " » : sautée, plus assez de place (" + DiskCleanup.FormatSize(InstallPlan.FreeSpace()) + " libres)");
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
                item.Progress = 0;
                item.ErrorCode = null;
                changed(item);

                var attempt = new Attempt(item, changed);
                if (!attempt.Run(pause))
                {
                    // « Passer à la suivante » : on n'attend plus, mais on ne coupe rien (ça pourrait casser l'appli ou Windows).
                    item.State = ItemState.Failed;
                    item.StateText = L.T("N’avançait plus : elle se termine peut-être toute seule, on est passé à la suite.");
                    item.ErrorCode = L.T("bloquée");
                    summary.Failed++;
                    summary.LeftRunning = true;
                    Log.Write("Installation « " + item.Title + " » : n'avance plus, on passe à la suivante (sans la couper)");
                    changed(item);
                    continue;
                }
                bool ok = attempt.Ok, reboot = attempt.Reboot;
                string message = attempt.Message;
                if (attempt.Error != null) item.ErrorCode = attempt.Error;

                Log.Write("Installation « " + item.Title + " » : " + message
                    + (string.IsNullOrEmpty(item.ErrorCode) ? "" : " (" + item.ErrorCode + ")"));
                if (ok && message != WingetInstaller.AlreadyUpToDate) History.Add(item.Title);
                Remember(item, ok, message);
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

        /// <summary>Note ce qui servira à la prochaine vérification : fausse mise à jour, ou échec.</summary>
        static void Remember(UpdateItem item, bool ok, string message)
        {
            if (item.Source != Source.Winget) return;
            if (ok && message == WingetInstaller.AlreadyUpToDate) AppMemory.RememberUpToDate(item);
            else if (ok) AppMemory.Forget(item);
            else if (!item.Permanent && !item.Reinstall && !WingetInstaller.IsPassing(WingetInstaller.Code(item))) AppMemory.RememberFailure(item);
        }

        /// <summary>Une installation, dans son propre thread : on peut arrêter de l'attendre sans la couper.</summary>
        class Attempt
        {
            readonly UpdateItem _item;
            readonly Action<UpdateItem> _changed;
            readonly object _lock = new object();
            bool _left;
            public bool Ok, Reboot;
            public string Message, Error;

            public Attempt(UpdateItem item, Action<UpdateItem> changed)
            {
                _item = item;
                _changed = changed;
            }

            /// <summary>Attend la fin de l'installation. Faux si on a demandé à passer à la suivante.</summary>
            public bool Run(InstallPause pause)
            {
                if (pause == null)
                {
                    Work();
                    return true;
                }
                pause.ClearSkip();
                var thread = new Thread(Work);
                thread.IsBackground = true;
                thread.Start();
                while (!thread.Join(300))
                {
                    if (!pause.SkipRequested) continue;
                    pause.ClearSkip();
                    lock (_lock) _left = true;   // ce que cette installation dira ensuite n'est plus affiché
                    return false;
                }
                return true;
            }

            void Work()
            {
                try
                {
                    string message;
                    if (Demo.Enabled) Ok = Demo.Install(_item, Status, out message, out Reboot);
                    else if (_item.Source == Source.Winget) Ok = WingetInstaller.Install(_item, Status, out message, out Reboot);
                    else Ok = WindowsUpdateInstaller.Install(_item, Status, out message, out Reboot);
                    Message = message;
                }
                catch (Exception ex)
                {
                    Ok = false;
                    Error = ex.Message;
                    Message = L.T("L’installation a échoué. Vous pourrez réessayer plus tard.");
                }
            }

            void Status(string text)
            {
                lock (_lock)
                {
                    if (_left) return;
                    _item.StateText = text;
                    _changed(_item);
                }
            }
        }
    }
}
