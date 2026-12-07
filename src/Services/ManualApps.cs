using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Applis que winget ne pourra jamais mettre à jour (elle se met à jour elle-même, installateur incompatible,
    /// appli introuvable) : au lieu d'échouer à chaque fois, elles passent dans « À faire toi-même ».
    /// Gardées dans HKCU\Software\ScanPilotes\AppsAMettreAJourSoiMeme (« identifiant », tab, « nom », tab, « code »).
    /// </summary>
    public static class ManualApps
    {
        const string RegistryPath = @"Software\ScanPilotes";
        const string ValueName = "AppsAMettreAJourSoiMeme";

        public const uint TechnologyMismatch = 0x8A15008E, UpgradeNotSupported = 0x8A150114, NotFound = 0x8A150014;

        public class Entry
        {
            public string Id;
            public string Title;
            public uint Code;
        }

        /// <summary>Vrai pour les codes de winget qui ne changeront pas en réessayant.</summary>
        public static bool IsPermanent(uint code)
        {
            return code == TechnologyMismatch || code == UpgradeNotSupported || code == NotFound;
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
            if (!ScanPilotes.Scanners.Winget.IsSafeId(id)) return null;
            uint code = 0;
            if (parts.Length > 2) uint.TryParse(parts[2].Trim(), out code);
            return new Entry
            {
                Id = id,
                Title = parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : id,
                Code = code,
            };
        }

        internal static string Format(Entry e)
        {
            return e.Id + "\t" + (e.Title ?? "") + "\t" + e.Code;
        }

        public static void Add(string id, string title, uint code)
        {
            if (string.IsNullOrEmpty(id) || Demo.Enabled) return;
            List<Entry> list = All();
            list.RemoveAll(e => Same(e.Id, id));
            list.Add(new Entry { Id = id, Title = title, Code = code });
            Save(list);
            Log.Write("Appli à mettre à jour soi-même : " + id + " (0x" + code.ToString("X8") + ")");
        }

        /// <summary>« Réessayer avec Scan Pilotes » : toutes les applis seront retentées.</summary>
        public static void Clear()
        {
            Save(new List<Entry>());
            Log.Write("Applis à mettre à jour soi-même : liste vidée");
        }

        public static void Remove(string id)
        {
            List<Entry> list = All();
            if (list.RemoveAll(e => Same(e.Id, id)) > 0) Save(list);
        }

        /// <summary>
        /// Après l'analyse : retire de la liste des mises à jour automatiques les applis de cette liste
        /// et les remplace par une chose « à faire toi-même ». Une appli qui n'a plus de mise à jour
        /// (faite à la main entre-temps) est oubliée.
        /// </summary>
        public static List<UpdateItem> Apply(List<UpdateItem> found)
        {
            List<Entry> list = All();
            if (list.Count == 0) return found;
            var result = new List<UpdateItem>();
            foreach (UpdateItem item in found)
            {
                Entry e = list.FirstOrDefault(x => Same(x.Id, item.WingetId));
                if (e == null || item.Reinstall)
                {
                    result.Add(item);
                    continue;
                }
                UpdateItem todo = Todo(e);
                todo.Title = L.F("Mettre à jour {0}", item.Title);
                todo.NewVersion = item.NewVersion;
                todo.CurrentVersion = item.CurrentVersion;
                result.Add(todo);
            }
            List<Entry> kept = list.Where(e => found.Any(i => Same(i.WingetId, e.Id))).ToList();
            if (kept.Count < list.Count) Save(kept);
            return result;
        }

        /// <summary>La chose « à faire toi-même » pour une appli de la liste.</summary>
        public static UpdateItem Todo(Entry e)
        {
            string why;
            switch (e.Code)
            {
                case UpgradeNotSupported:
                    why = L.T("Elle se met à jour elle-même : ouvrez-la, elle vous proposera sa mise à jour.");
                    break;
                case TechnologyMismatch:
                    why = L.T("La nouvelle version ne peut pas s’installer par-dessus l’ancienne : téléchargez-la sur le site officiel de l’éditeur.");
                    break;
                default:
                    why = L.T("L’outil de mise à jour ne la reconnaît pas : ouvrez-la pour chercher une mise à jour, ou téléchargez-la sur le site officiel de l’éditeur.");
                    break;
            }
            UpdateItem todo = UpdateItem.Todo(L.F("Mettre à jour {0}", e.Title), why, 5, ActionKind.IgnoreApp, L.T("Ne plus me le rappeler"), null);
            todo.WingetId = e.Id;
            todo.ShortTitle = e.Title;
            todo.ShortText = L.T("À mettre à jour vous-même");
            todo.ShortAction = L.T("Ne plus rappeler");
            return todo;
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static void Save(List<Entry> list)
        {
            if (Demo.Enabled) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegistryPath))
                    k.SetValue(ValueName, list.Select(Format).ToArray(), RegistryValueKind.MultiString);
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement des applis à mettre à jour soi-même", ex);
            }
        }
    }
}
