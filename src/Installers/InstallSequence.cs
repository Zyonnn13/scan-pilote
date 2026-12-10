using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ScanPilotes.Scanners;
using ScanPilotes.Services;

namespace ScanPilotes.Installers
{
    /// <summary>
    /// Une installation complète, la même depuis la fenêtre et en mode « tout seul » :
    /// pas de redémarrage pendant l'installation, point de restauration, applis dans l'ordre
    /// (applications, pilotes, puis Windows, le plus long), puis applis du Microsoft Store.
    /// </summary>
    public class InstallSequence
    {
        /// <summary>Les mises à jour, dans l'ordre d'installation.</summary>
        public readonly List<UpdateItem> Items;
        /// <summary>Étapes en plus des mises à jour (null si elles ne sont pas faites) : montrées comme des lignes.</summary>
        public readonly UpdateItem Restore, Store;

        public InstallSequence(IEnumerable<UpdateItem> items, bool withRestore, bool withStore)
        {
            Items = items.OrderBy(i => i.Category == Category.App ? 0 : i.Category == Category.Driver ? 1 : 2).ToList();
            if (withRestore) Restore = new UpdateItem { Title = L.T("Point de restauration (pour revenir en arrière si besoin)"), Category = Category.Info };
            if (withStore) Store = new UpdateItem { Title = L.T("Applications du Microsoft Store"), Category = Category.App };
        }

        /// <summary>Tout ce qui s'affiche : point de restauration, mises à jour, Store.</summary>
        public List<UpdateItem> Shown
        {
            get
            {
                var shown = new List<UpdateItem>();
                if (Restore != null) shown.Add(Restore);
                shown.AddRange(Items);
                if (Store != null) shown.Add(Store);
                return shown;
            }
        }

        /// <summary>Avancement de toute l'installation, de 0 à 1 : les lignes finies, plus le pourcentage de celle en cours.</summary>
        public static double Progress(ICollection<UpdateItem> shown)
        {
            if (shown.Count == 0) return 0;
            return shown.Sum(i => i.State == ItemState.Done || i.State == ItemState.Failed ? 1
                                : i.State == ItemState.Running ? Math.Max(0, Math.Min(1, i.Progress)) : 0) / shown.Count;
        }

        /// <param name="changed">Appelé (depuis ce thread) à chaque changement d'état d'une ligne.</param>
        /// <param name="pause">Peut être null (mode automatique).</param>
        /// <param name="skipOpenApps">Mode « tout seul » : ne pas toucher aux applis ouvertes.</param>
        public InstallSummary Run(Action<UpdateItem> changed, InstallPause pause = null, bool skipOpenApps = false)
        {
            Mutex only = Demo.Enabled ? null : SingleInstance.TakeInstall();
            if (!Demo.Enabled) RestartGuard.Start();
            try
            {
                if (Restore != null)
                    Step(Restore, L.T("Création…"), L.T("Créé (démo)"), 1200, changed, (out bool ok) => SafetySteps.CreateRestorePoint(out ok));

                // App relancée en administrateur : on retrouve les mises à jour Windows à partir de leur identifiant.
                if (!Demo.Enabled)
                {
                    try { WindowsUpdateScanner.Resolve(Items); }
                    catch (Exception ex) { Log.Error("recherche des mises à jour Windows à installer", ex); }
                }

                // Nouvel essai : on ferme d'abord les applis qui étaient ouvertes (l'utilisateur a dit oui).
                foreach (UpdateItem open in Items.Where(i => i.InUse))
                {
                    open.State = ItemState.Running;
                    open.StateText = L.T("Fermeture de l’appli…");
                    changed(open);
                    if (Demo.Enabled) Thread.Sleep(800);
                    else RunningApps.Close(open.Title);
                    open.State = ItemState.Waiting;
                    open.StateText = null;
                    changed(open);
                }

                InstallSummary summary = InstallEngine.Run(Items, changed, pause, skipOpenApps);
                if (pause != null) pause.WaitIfRequested();

                if (Store != null)
                    Step(Store, L.T("Demande au Store…"), L.T("Demandé (démo)"), 1000, changed, (out bool ok) => SafetySteps.UpdateStoreApps(out ok));
                return summary;
            }
            finally
            {
                if (!Demo.Enabled) RestartGuard.Stop();
                SingleInstance.Release(only);
            }
        }

        delegate string SafetyStep(out bool ok);

        /// <summary>Une étape en plus (point de restauration, Store), avec son état affiché et noté dans le journal.</summary>
        static void Step(UpdateItem item, string running, string demoDone, int demoMs, Action<UpdateItem> changed, SafetyStep run)
        {
            item.State = ItemState.Running;
            item.StateText = running;
            changed(item);
            bool ok;
            if (Demo.Enabled)
            {
                Thread.Sleep(demoMs);
                item.StateText = demoDone;
                ok = true;
            }
            else item.StateText = run(out ok);
            Log.Write(item.Title + " : " + item.StateText);
            item.State = ok ? ItemState.Done : ItemState.Failed;
            changed(item);
        }
    }
}
