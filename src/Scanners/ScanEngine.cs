using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>Tout ce qu'une analyse a trouvé.</summary>
    public class ScanResult
    {
        public SystemInfo System = new SystemInfo();
        public List<UpdateItem> Items = new List<UpdateItem>();
        public DateTime? LastWindowsUpdate;
        public bool WindowsChecked;
        public bool AppsChecked;
        public DateTime Date = DateTime.Now;

        public List<UpdateItem> Of(Category category)
        {
            return Items.Where(i => i.Category == category).ToList();
        }

        public List<UpdateItem> AutoItems
        {
            get { return Items.Where(i => i.IsAuto).ToList(); }
        }

        /// <summary>Les choses à faire à la main (hors simples notes « vérification impossible »).</summary>
        public List<UpdateItem> Todos
        {
            get { return Items.Where(i => i.Category == Category.Manual && (!i.IsCheckError || i.Action != ActionKind.None)).ToList(); }
        }

        /// <summary>
        /// Les choses à faire, comme on les montre et comme on les compte dans la note : plusieurs applis
        /// à mettre à jour soi-même ne font qu'un seul point.
        /// </summary>
        public List<UpdateItem> Points
        {
            get
            {
                List<UpdateItem> apps = ManualApps, points = Todos;
                if (apps.Count < 2) return points;
                points.RemoveAll(i => apps.Contains(i));
                UpdateItem group = UpdateItem.Todo(L.F("{0} applis à mettre à jour vous-même", apps.Count),
                    string.Join(", ", apps.Select(i => i.ShortTitle ?? i.Title)) + ".", 5, ActionKind.ManualApps, L.T("Voir"), null);
                points.Add(group);
                return points;
            }
        }

        /// <summary>Les applis que winget ne sait pas mettre à jour.</summary>
        public List<UpdateItem> ManualApps
        {
            get { return Todos.Where(i => i.Action == ActionKind.IgnoreApp).ToList(); }
        }

        /// <summary>Les vérifications qui n'ont pas pu se faire.</summary>
        public List<UpdateItem> CheckErrors
        {
            get { return Items.Where(i => i.IsCheckError).ToList(); }
        }
    }

    /// <summary>
    /// Lance les 3 étapes d'analyse en parallèle et rassemble les résultats.
    /// Chaque étape a un temps maximum : passé ce délai, elle est notée « non vérifiée ».
    /// </summary>
    public static class ScanEngine
    {
        public const int StepWindows = 0;
        public const int StepHardware = 1;
        public const int StepApps = 2;
        public static string[] StepNames
        {
            get { return new[] { L.T("Windows Update"), L.T("Pilotes et matériel"), L.T("Applications") }; }
        }

        /// <summary>Temps maximum de chaque étape (Windows Update peut être lent la première fois).</summary>
        static readonly TimeSpan[] Timeouts = { TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(9) };

        /// <param name="onStep">Appelé (depuis un autre thread) quand une étape démarre ou se termine. Peut être null.</param>
        public static ScanResult Run(Action<int, ItemState> onStep)
        {
            if (Demo.Enabled) return Demo.Scan(onStep);
            Log.Write("Analyse : début");
            var result = new ScanResult();
            try { result.System = SystemScanner.GetInfo(); }
            catch (Exception ex) { Log.Error("infos système", ex); }

            SystemInfo info = result.System;
            var step = new StepState[3];
            for (int i = 0; i < step.Length; i++) step[i] = new StepState();
            DateTime? last = null;

            Func<List<UpdateItem>>[] work =
            {
                () =>
                {
                    DateTime? l;
                    List<UpdateItem> list = WindowsFailures.Apply(WindowsUpdateScanner.Scan(out l));
                    last = l;
                    return list;
                },
                () => HardwareChecks(info),
                WingetScanner.Scan,
            };
            Func<Exception, UpdateItem>[] onError =
            {
                WindowsUpdateScanner.ErrorItem,
                null,
                WingetScanner.ErrorItem,
            };

            DateTime start = DateTime.UtcNow;
            var threads = new Thread[3];
            for (int i = 0; i < 3; i++) threads[i] = Start(i, onStep, step[i], work[i], onError[i]);

            for (int i = 0; i < 3; i++)
            {
                TimeSpan left = start + Timeouts[i] - DateTime.UtcNow;
                if (threads[i].Join(left > TimeSpan.Zero ? left : TimeSpan.Zero)) continue;

                // Étape trop longue : on l'abandonne.
                bool abandoned = false;
                lock (step[i])
                {
                    if (!step[i].Finished)
                    {
                        step[i].Finished = true;
                        step[i].Items = new List<UpdateItem> { TimeoutItem(i) };
                        abandoned = true;
                    }
                }
                if (abandoned)
                {
                    Log.Write("Analyse : « " + StepNames[i] + " » abandonné après " + Timeouts[i].TotalMinutes + " min");
                    if (i == StepApps) Winget.KillAll();
                    Notify(onStep, i, ItemState.Failed);
                }
            }

            result.LastWindowsUpdate = last;
            result.WindowsChecked = step[StepWindows].Ok;
            result.AppsChecked = step[StepApps].Ok;

            var all = new List<UpdateItem>();
            foreach (StepState s in step)
                lock (s)
                    if (s.Items != null) all.AddRange(s.Items);
            result.Items = all.OrderBy(i => (int)i.Category).ThenByDescending(i => i.Priority).ToList();

            Log.Write(string.Format("Analyse : fin — Windows {0}, pilotes {1}, applis {2}, à faire {3}, vérifications impossibles {4}",
                result.Of(Category.Windows).Count, result.Of(Category.Driver).Count, result.Of(Category.App).Count,
                result.Todos.Count, result.CheckErrors.Count));
            return result;
        }

        /// <summary>Arrête ce qui peut l'être (winget) quand l'utilisateur annule.</summary>
        public static void Cancel()
        {
            Log.Write("Analyse : annulée");
            Winget.KillAll();
        }

        class StepState
        {
            public bool Finished, Ok;
            public List<UpdateItem> Items;
        }

        static Thread Start(int index, Action<int, ItemState> onStep, StepState state,
                            Func<List<UpdateItem>> work, Func<Exception, UpdateItem> onError)
        {
            var thread = new Thread(() =>
            {
                Notify(onStep, index, ItemState.Running);
                List<UpdateItem> items;
                bool ok;
                try
                {
                    items = work() ?? new List<UpdateItem>();
                    ok = true;
                }
                catch (Exception ex)
                {
                    Log.Error("analyse « " + StepNames[index] + " »", ex);
                    UpdateItem error = onError != null
                        ? onError(ex)
                        : UpdateItem.CheckError(L.F("{0} : vérification impossible", StepNames[index]),
                                                L.F("{0} n’a pas pu être vérifié.", StepNames[index]), ex.Message);
                    items = new List<UpdateItem> { error };
                    ok = false;
                }
                lock (state)
                {
                    if (state.Finished) return;   // déjà abandonnée pour cause de délai
                    state.Finished = true;
                    state.Items = items;
                    state.Ok = ok;
                }
                Notify(onStep, index, ok ? ItemState.Done : ItemState.Failed);
            });
            thread.IsBackground = true;
            thread.Start();
            return thread;
        }

        static UpdateItem TimeoutItem(int index)
        {
            if (index == StepApps) return WingetScanner.ErrorItem(new TimeoutException());
            if (index == StepWindows)
            {
                UpdateItem item = UpdateItem.CheckError(
                    L.T("Windows Update n’a pas répondu"),
                    L.T("Windows et les pilotes n’ont pas pu être vérifiés : Windows Update ne répond pas."),
                    L.T("délai dépassé"));
                item.ShortTitle = "Windows Update";
                item.ShortText = L.T("Ne répond pas");
                return item;
            }
            return UpdateItem.CheckError(L.F("{0} : vérification impossible", StepNames[index]),
                                         L.F("{0} n’a pas pu être vérifié (trop long).", StepNames[index]), L.T("délai dépassé"));
        }

        static void Notify(Action<int, ItemState> onStep, int index, ItemState state)
        {
            if (onStep == null) return;
            try { onStep(index, state); }
            catch { }
        }

        static List<UpdateItem> HardwareChecks(SystemInfo info)
        {
            var list = new List<UpdateItem>();
            Collect(list, "système", () => SystemScanner.Check(info));
            Collect(list, "carte graphique", GpuScanner.Scan);
            Collect(list, "périphériques", DeviceScanner.Scan);
            Collect(list, "sécurité", SecurityScanner.Check);
            Collect(list, "santé du PC", HealthScanner.Check);
            return list;
        }

        static void Collect(List<UpdateItem> list, string what, Func<List<UpdateItem>> scanner)
        {
            try { list.AddRange(scanner()); }
            catch (Exception ex) { Log.Error("analyse " + what, ex); }
        }
    }
}
