using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Mises à jour de Windows qui échouent à chaque fois (ex. 0x80240022) : après 2 échecs, Scan Pilotes
    /// ne les retente plus chaque semaine et propose plutôt d'ouvrir Windows Update.
    /// Gardées dans HKCU\Software\ScanPilotes\MajWindowsEnEchec (« identifiant », tabulation, « nombre d'échecs », tabulation, « titre »).
    /// </summary>
    public static class WindowsFailures
    {
        const string RegistryPath = @"Software\ScanPilotes";
        const string ValueName = "MajWindowsEnEchec";
        public const int MaxAttempts = 2;

        public class Entry
        {
            public string Id;
            public int Count;
            public string Title;
        }

        /// <summary>Note le résultat d'une mise à jour de Windows installée par Scan Pilotes.</summary>
        public static void Record(UpdateItem item, bool ok)
        {
            if (Demo.Enabled || item == null || item.Source != Source.WindowsUpdate || string.IsNullOrEmpty(item.UpdateId)) return;
            List<Entry> list = All();
            Entry e = list.FirstOrDefault(x => x.Id == item.UpdateId);
            if (ok)
            {
                if (e == null) return;
                list.Remove(e);
            }
            else
            {
                if (e == null) list.Add(e = new Entry { Id = item.UpdateId, Title = item.Title });
                e.Count++;
                if (e.Count == MaxAttempts) Log.Write("« " + item.Title + " » a échoué " + MaxAttempts + " fois : proposée dans Windows Update à la place");
            }
            Save(list);
        }

        /// <summary>Remplace les mises à jour qui ont trop échoué par « Installer depuis Windows Update » (et oublie celles qui ont disparu).</summary>
        public static List<UpdateItem> Apply(List<UpdateItem> found)
        {
            List<Entry> list = All();
            if (list.Count == 0) return found;
            var result = new List<UpdateItem>();
            foreach (UpdateItem item in found)
            {
                Entry e = item.UpdateId == null ? null : list.FirstOrDefault(x => x.Id == item.UpdateId);
                result.Add(e != null && e.Count >= MaxAttempts ? Todo(item) : item);
            }
            List<Entry> kept = list.Where(e => found.Any(i => i.UpdateId == e.Id)).ToList();
            if (kept.Count < list.Count) Save(kept);
            return result;
        }

        internal static UpdateItem Todo(UpdateItem item)
        {
            UpdateItem todo = UpdateItem.Todo(
                "Installer « " + item.Title + " » avec Windows Update",
                "Cette mise à jour a échoué " + MaxAttempts + " fois avec Scan Pilotes. Windows Update s’en sort souvent mieux tout seul : "
                + "ouvre-le et clique sur « Rechercher des mises à jour ». Si ça échoue encore, redémarre le PC puis réessaie.",
                60, ActionKind.OpenLink, "Ouvrir Windows Update", "ms-settings:windowsupdate");
            todo.ShortTitle = "Windows Update";
            todo.ShortText = "À installer depuis Windows Update";
            todo.ShortAction = "Ouvrir";
            return todo;
        }

        internal static Entry Parse(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string[] parts = value.Split('\t');
            int count;
            if (parts.Length < 2 || parts[0].Trim().Length == 0 || !int.TryParse(parts[1], out count)) return null;
            return new Entry { Id = parts[0].Trim(), Count = count, Title = parts.Length > 2 ? parts[2] : "" };
        }

        static List<Entry> All()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    var values = k != null ? k.GetValue(ValueName) as string[] : null;
                    return values == null ? new List<Entry>() : values.Select(Parse).Where(e => e != null).ToList();
                }
            }
            catch
            {
                return new List<Entry>();
            }
        }

        static void Save(List<Entry> list)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                {
                    if (list.Count == 0) k.DeleteValue(ValueName, false);
                    else k.SetValue(ValueName, list.Select(e => e.Id + "\t" + e.Count + "\t" + (e.Title ?? "").Replace('\t', ' ')).ToArray(),
                                    RegistryValueKind.MultiString);
                }
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement des mises à jour de Windows en échec", ex);
            }
        }
    }
}
