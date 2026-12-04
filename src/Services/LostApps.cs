using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Applications qu'une mise à jour a désinstallées sans réussir à les réinstaller.
    /// Gardées dans HKCU\Software\ScanPilotes\AppsAReinstaller (« identifiant winget », tabulation, « nom ») :
    /// la prochaine analyse les propose à nouveau, pour les réinstaller.
    /// </summary>
    public static class LostApps
    {
        const string RegistryPath = @"Software\ScanPilotes";
        const string ValueName = "AppsAReinstaller";

        public class Entry
        {
            public string Id;
            public string Title;
        }

        public static List<Entry> All()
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

        internal static Entry Parse(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string[] parts = value.Split('\t');
            string id = parts[0].Trim();
            if (!ScanPilotes.Scanners.Winget.IsSafeId(id)) return null;   // modifiable sans droits admin : on vérifie
            return new Entry { Id = id, Title = parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : id };
        }

        public static void Add(string id, string title)
        {
            if (string.IsNullOrEmpty(id) || Demo.Enabled) return;
            List<Entry> list = All();
            list.RemoveAll(e => Same(e.Id, id));
            list.Add(new Entry { Id = id, Title = title });
            Save(list);
            Log.Write("Appli à réinstaller : " + id);
        }

        public static void Remove(string id)
        {
            List<Entry> list = All();
            if (list.RemoveAll(e => Same(e.Id, id)) == 0) return;
            Save(list);
            Log.Write("Appli de nouveau installée : " + id);
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static void Save(List<Entry> list)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue(ValueName, list.Select(e => e.Id + "\t" + (e.Title ?? "")).ToArray(), RegistryValueKind.MultiString);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement des applis à réinstaller", ex);
            }
        }
    }
}
