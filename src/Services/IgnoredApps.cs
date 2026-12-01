using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Applications que l'utilisateur ne veut plus se voir proposer (« Ne plus proposer »),
    /// par identifiant winget, gardées dans HKCU\Software\ScanPilotes\AppsIgnorees.
    /// </summary>
    public static class IgnoredApps
    {
        const string RegistryPath = @"Software\ScanPilotes";
        const string ValueName = "AppsIgnorees";

        public static List<string> All()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    var values = k != null ? k.GetValue(ValueName) as string[] : null;
                    return values != null ? values.Where(v => !string.IsNullOrWhiteSpace(v)).ToList() : new List<string>();
                }
            }
            catch
            {
                return new List<string>();
            }
        }

        public static bool Contains(string wingetId)
        {
            return wingetId != null && All().Any(v => string.Equals(v, wingetId, StringComparison.OrdinalIgnoreCase));
        }

        public static void Add(string wingetId)
        {
            if (string.IsNullOrEmpty(wingetId) || Contains(wingetId)) return;
            List<string> list = All();
            list.Add(wingetId);
            Save(list);
            Log.Write("Appli ignorée : " + wingetId);
        }

        public static void Clear()
        {
            Save(new List<string>());
            Log.Write("Applis ignorées : liste vidée");
        }

        static void Save(List<string> list)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue(ValueName, list.ToArray(), RegistryValueKind.MultiString);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement des applis ignorées", ex);
            }
        }
    }
}
