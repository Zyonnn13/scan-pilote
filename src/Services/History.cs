using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Historique des mises à jour installées (%LOCALAPPDATA%\ScanPilotes\historique.txt),
    /// affiché dans « Voir le détail » pour voir que le PC est bien suivi.
    /// Une ligne par mise à jour : « 2026-12-04 [tab] Google Chrome ».
    /// </summary>
    public static class History
    {
        const int MaxLines = 400;
        static readonly object Lock = new object();

        public class Entry
        {
            public DateTime Date;
            public string Title;
        }

        public static string FilePath
        {
            get { return Path.Combine(Log.Folder, "historique.txt"); }
        }

        public static void Add(string title)
        {
            if (string.IsNullOrWhiteSpace(title) || Demo.Enabled) return;
            try
            {
                lock (Lock)
                {
                    Directory.CreateDirectory(Log.Folder);
                    var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath, Encoding.UTF8).ToList() : new List<string>();
                    lines.Add(Format(new Entry { Date = DateTime.Today, Title = Readable(title) }));
                    if (lines.Count > MaxLines) lines = lines.Skip(lines.Count - MaxLines).ToList();
                    File.WriteAllLines(FilePath, lines, new UTF8Encoding(false));
                }
            }
            catch (Exception ex)
            {
                Log.Error("historique", ex);
            }
        }

        /// <summary>Les mises à jour installées, de la plus récente à la plus ancienne.</summary>
        public static List<Entry> All()
        {
            if (Demo.Enabled)
                return new List<Entry>
                {
                    new Entry { Date = DateTime.Today, Title = "Google Chrome" },
                    new Entry { Date = DateTime.Today.AddDays(-1), Title = L.T("Mise à jour cumulative de Windows 11") },
                    new Entry { Date = DateTime.Today.AddDays(-9), Title = "Discord" },
                    new Entry { Date = DateTime.Today.AddDays(-40), Title = L.T("Pilote NVIDIA") },
                };
            try
            {
                lock (Lock)
                {
                    if (!File.Exists(FilePath)) return new List<Entry>();
                    return File.ReadAllLines(FilePath, Encoding.UTF8).Select(Parse).Where(e => e != null).Reverse().ToList();
                }
            }
            catch
            {
                return new List<Entry>();
            }
        }

        internal static string Format(Entry e)
        {
            return e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\t" + e.Title.Replace('\t', ' ');
        }

        internal static Entry Parse(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            int tab = line.IndexOf('\t');
            DateTime date;
            if (tab <= 0 || !DateTime.TryParseExact(line.Substring(0, tab), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                                    DateTimeStyles.None, out date))
                return null;
            string title = line.Substring(tab + 1).Trim();
            return title.Length == 0 ? null : new Entry { Date = date, Title = title };
        }

        static readonly string[] Months =
        {
            "janvier", "février", "mars", "avril", "mai", "juin",
            "juillet", "août", "septembre", "octobre", "novembre", "décembre",
        };

        /// <summary>
        /// Titre plus lisible pour les mises à jour de Windows :
        /// « 2026-11 Correctif de sécurité (KB5132061) (26300.9974) » → « Correctif de sécurité de novembre 2026 ».
        /// </summary>
        internal static string Readable(string title)
        {
            string t = Regex.Replace(title.Trim(), @"\s+", " ");
            string when = null;
            Match m = Regex.Match(t, @"^(\d{4})-(\d{2}) (.+)$");
            if (m.Success)
            {
                int month = int.Parse(m.Groups[2].Value);
                if (month >= 1 && month <= 12) when = Months[month - 1] + " " + m.Groups[1].Value;
                t = m.Groups[3].Value;
            }
            t = Regex.Replace(t, @"\s*[-–]?\s*\(?KB\d+\)?.*$", "", RegexOptions.IgnoreCase);   // « (KB…) » et ce qui suit
            t = Regex.Replace(t, @"\s+(pour|for) (les )?(systèmes|x64|x86|ARM64).*$", "", RegexOptions.IgnoreCase);
            t = t.Trim(' ', '-', '–');
            if (t.Length == 0) return title.Trim();
            if (when == null) return t;
            if (L.English)   // « November 2026 Cumulative Update… »
                return CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(Array.IndexOf(Months, when.Split(' ')[0]) + 1)
                       + " " + when.Split(' ')[1] + " " + t;
            return t + ("aeiouéâ".IndexOf(when[0]) >= 0 ? " d’" : " de ") + when;   // « d’avril », « de mai »
        }

        /// <summary>« aujourd’hui », « hier », « 3 décembre », « 3 décembre 2025 ».</summary>
        public static string When(DateTime date, DateTime today)
        {
            int days = (today.Date - date.Date).Days;
            if (days == 0) return L.T("aujourd’hui");
            if (days == 1) return L.T("hier");
            return date.Year == today.Year ? date.ToString("d MMMM", L.Culture) : date.ToString("d MMMM yyyy", L.Culture);
        }
    }
}
