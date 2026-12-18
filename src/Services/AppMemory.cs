using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Ce que les installations passées ont appris sur chaque appli, pour ne pas refaire la même erreur à chaque vérification :
    /// « déjà à jour » (winget la propose à tort), échecs répétés, taille du téléchargement.
    /// Tout est lié à une version : dès qu'une nouvelle sort, l'appli est de nouveau proposée normalement.
    /// Gardé dans HKCU\Software\ScanPilotes\MemoireDesApplis (identifiant, version, déjà à jour, échecs, octets, séparés par des tabulations).
    /// </summary>
    public static class AppMemory
    {
        const string RegistryPath = @"Software\ScanPilotes";
        const string ValueName = "MemoireDesApplis";
        /// <summary>Après ce nombre d'échecs sur la même version, l'appli n'est plus cochée d'office.</summary>
        public const int MaxFailures = 2;

        public class Entry
        {
            public string Id, Version = "";
            public bool UpToDate;
            public int Failures;
            public long Bytes;
        }

        /// <summary>
        /// Applis qui se mettent à jour toutes seules avec Windows, et que winget ne sait pas mettre à jour :
        /// rien à proposer, rien à faire.
        /// </summary>
        public static bool UpdatesItself(string id)
        {
            return string.Equals(id, "Microsoft.Edge", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "Microsoft.EdgeWebView2Runtime", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Après une vérification : retire les fausses mises à jour, décoche celles qui échouent toujours, remet les tailles connues.</summary>
        public static List<UpdateItem> Apply(List<UpdateItem> found)
        {
            return Apply(found, All());
        }

        internal static List<UpdateItem> Apply(List<UpdateItem> found, List<Entry> memory)
        {
            var result = new List<UpdateItem>();
            foreach (UpdateItem item in found)
            {
                if (UpdatesItself(item.WingetId)) continue;
                Entry e = Find(memory, item);
                if (e != null && !item.Reinstall)
                {
                    if (e.UpToDate) continue;
                    item.Bytes = e.Bytes;
                    if (e.Failures >= MaxFailures)
                    {
                        item.Selected = false;
                        item.Warning = L.F("a échoué {0} fois", e.Failures);
                    }
                }
                result.Add(item);
            }
            return result;
        }

        static Entry Find(List<Entry> memory, UpdateItem item)
        {
            return memory.FirstOrDefault(e => Same(e.Id, item.WingetId) && e.Version == (item.NewVersion ?? ""));
        }

        public static void RememberUpToDate(UpdateItem item) { Change(item, e => e.UpToDate = true); }
        public static void RememberFailure(UpdateItem item) { Change(item, e => e.Failures++); }
        public static void RememberSize(UpdateItem item) { if (item.Bytes > 0) Change(item, e => e.Bytes = item.Bytes); }

        public static void Forget(UpdateItem item)
        {
            if (Demo.Enabled || string.IsNullOrEmpty(item.WingetId)) return;
            List<Entry> list = All();
            if (list.RemoveAll(e => Same(e.Id, item.WingetId)) > 0) Save(list);
        }

        static readonly object Lock = new object();

        static void Change(UpdateItem item, Action<Entry> change)
        {
            if (Demo.Enabled || item.Source != Source.Winget || string.IsNullOrEmpty(item.WingetId)) return;
            lock (Lock)   // les tailles arrivent de plusieurs threads
            {
                List<Entry> list = All();
                Entry e = Find(list, item);
                if (e == null)
                {
                    list.RemoveAll(x => Same(x.Id, item.WingetId));   // l'ancienne version ne compte plus
                    list.Add(e = new Entry { Id = item.WingetId, Version = item.NewVersion ?? "" });
                }
                change(e);
                Save(list);
            }
        }

        static List<Entry> All()
        {
            try
            {
                using (RegistryKey k = UserProfile.Open(RegistryPath))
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

        internal static Entry Parse(string value)
        {
            string[] p = (value ?? "").Split('\t');
            int failures;
            long bytes;
            if (p.Length != 5 || !ScanPilotes.Scanners.Winget.IsSafeId(p[0]) || !int.TryParse(p[3], out failures) || !long.TryParse(p[4], out bytes)) return null;
            return new Entry { Id = p[0], Version = p[1], UpToDate = p[2] == "1", Failures = failures, Bytes = bytes };
        }

        internal static string Format(Entry e)
        {
            return string.Join("\t", e.Id, (e.Version ?? "").Replace('\t', ' '), e.UpToDate ? "1" : "0", e.Failures, e.Bytes);
        }

        static void Save(List<Entry> list)
        {
            try
            {
                using (RegistryKey k = UserProfile.Create(RegistryPath))
                    k.SetValue(ValueName, list.Select(Format).ToArray(), RegistryValueKind.MultiString);
            }
            catch (Exception ex)
            {
                Log.Error("mémoire des applis", ex);
            }
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
