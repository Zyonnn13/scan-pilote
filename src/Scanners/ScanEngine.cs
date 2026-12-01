using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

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

        /// <summary>Les vérifications qui n'ont pas pu se faire.</summary>
        public List<UpdateItem> CheckErrors
        {
            get { return Items.Where(i => i.IsCheckError).ToList(); }
        }
    }

    /// <summary>
    /// Lance les 3 étapes d'analyse en parallèle et rassemble les résultats.
    /// </summary>
    public static class ScanEngine
    {
        public const int StepWindows = 0;
        public const int StepHardware = 1;
        public const int StepApps = 2;
        public static readonly string[] StepNames = { "Windows Update", "Pilotes et matériel", "Applications" };

        /// <param name="onStep">Appelé (depuis un autre thread) quand une étape démarre ou se termine. Peut être null.</param>
        public static ScanResult Run(Action<int, ItemState> onStep)
        {
            var result = new ScanResult();
            try { result.System = SystemScanner.GetInfo(); }
            catch { }

            SystemInfo info = result.System;
            var parts = new List<UpdateItem>[3];
            var ok = new bool[3];
            DateTime? last = null;

            Thread[] threads =
            {
                Step(StepWindows, onStep, parts, ok, () =>
                {
                    DateTime? l;
                    List<UpdateItem> list = WindowsUpdateScanner.Scan(out l);
                    last = l;
                    return list;
                }, WindowsUpdateScanner.ErrorItem),
                Step(StepHardware, onStep, parts, ok, () => HardwareChecks(info), null),
                Step(StepApps, onStep, parts, ok, WingetScanner.Scan, WingetScanner.ErrorItem),
            };
            foreach (Thread t in threads) t.Join();

            result.LastWindowsUpdate = last;
            result.WindowsChecked = ok[StepWindows];
            result.AppsChecked = ok[StepApps];

            var all = new List<UpdateItem>();
            foreach (List<UpdateItem> part in parts)
                if (part != null) all.AddRange(part);
            result.Items = all.OrderBy(i => (int)i.Category).ThenByDescending(i => i.Priority).ToList();
            return result;
        }

        static Thread Step(int index, Action<int, ItemState> onStep, List<UpdateItem>[] parts, bool[] ok,
                           Func<List<UpdateItem>> work, Func<Exception, UpdateItem> onError)
        {
            var thread = new Thread(() =>
            {
                Notify(onStep, index, ItemState.Running);
                try
                {
                    parts[index] = work() ?? new List<UpdateItem>();
                    ok[index] = true;
                }
                catch (Exception ex)
                {
                    UpdateItem error = onError != null
                        ? onError(ex)
                        : UpdateItem.CheckError(StepNames[index] + " : vérification impossible",
                                                StepNames[index] + " n’a pas pu être vérifié.", ex.Message);
                    parts[index] = new List<UpdateItem> { error };
                }
                Notify(onStep, index, ok[index] ? ItemState.Done : ItemState.Failed);
            });
            thread.IsBackground = true;
            thread.Start();
            return thread;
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
            Collect(list, () => SystemScanner.Check(info));
            Collect(list, GpuScanner.Scan);
            Collect(list, DeviceScanner.Scan);
            return list;
        }

        static void Collect(List<UpdateItem> list, Func<List<UpdateItem>> scanner)
        {
            try { list.AddRange(scanner()); }
            catch { }
        }
    }
}
