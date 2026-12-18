using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using ScanPilotes.Scanners;

namespace ScanPilotes.Services
{
    /// <summary>
    /// La vraie taille des applis à télécharger. winget ne la donne pas : on lui demande l'adresse du fichier,
    /// puis on demande sa taille au site, sans le télécharger. Sans réponse, l'estimation reste une moyenne.
    /// </summary>
    public static class AppSizes
    {
        /// <summary>À partir de cette taille, on prévient avant d'installer.</summary>
        public const long Huge = 1024L * 1024 * 1024;

        /// <summary>Cherche les tailles manquantes (3 à la fois). « found » est appelé, depuis un autre thread, à chaque taille trouvée.</summary>
        public static void Fill(IEnumerable<UpdateItem> items, Action found, Func<bool> cancelled)
        {
            if (Demo.Enabled) return;
            var todo = new Queue<UpdateItem>(items.Where(i => i.Source == Source.Winget && i.Bytes <= 0 && Winget.IsSafeId(i.WingetId)));
            for (int t = 0; t < 3; t++)
            {
                var thread = new Thread(() =>
                {
                    while (!cancelled())
                    {
                        UpdateItem item;
                        lock (todo)
                        {
                            if (todo.Count == 0) return;
                            item = todo.Dequeue();
                        }
                        long size = Find(item.WingetId);
                        if (size <= 0) continue;
                        item.Bytes = size;
                        AppMemory.RememberSize(item);
                        found();
                    }
                });
                thread.IsBackground = true;
                thread.Start();
            }
        }

        static long Find(string id)
        {
            try
            {
                WingetResult r = Winget.Run("show --id \"" + id + "\" --exact --source winget --accept-source-agreements --disable-interactivity", TimeSpan.FromSeconds(20));
                string url = r.TimedOut ? null : InstallerUrl(r.Output);
                return url == null ? 0 : Web.Size(url, 8000);
            }
            catch
            {
                return 0;   // pas grave : l'estimation reste une moyenne
            }
        }

        static readonly Regex Hash = new Regex(@"\b[0-9a-fA-F]{64}\b"), Url = new Regex(@"https?://\S+");

        /// <summary>
        /// L'adresse du programme d'installation dans la réponse de « winget show », quelle que soit la langue de Windows :
        /// c'est la dernière adresse avant l'empreinte (64 caractères). Les autres (site, licence…) viennent plus haut.
        /// </summary>
        internal static string InstallerUrl(string output)
        {
            string last = null;
            foreach (string line in (output ?? "").Split('\n'))
            {
                if (Hash.IsMatch(line) && !Url.IsMatch(line)) return last;
                Match m = Url.Match(line);
                if (m.Success) last = m.Value.Trim();
            }
            return null;
        }
    }
}
