using System;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;
using ScanPilotes.Scanners;

namespace ScanPilotes.Services
{
    /// <summary>
    /// État du PC à la dernière vérification (analyse, installation, rappel ou mode automatique) :
    /// affiché sur l'accueil et par l'icône près de l'horloge. Gardé dans HKCU\Software\ScanPilotes\DernierEtat.
    /// </summary>
    public class PcState
    {
        const string RegistryPath = @"Software\ScanPilotes\DernierEtat";
        /// <summary>Mode démo : un faux état, et rien n'est enregistré.</summary>
        static PcState _demo;

        public DateTime Date;
        public int Windows, Drivers, Apps, Security, Todos;
        public bool WindowsChecked, AppsChecked;
        /// <summary>Nombre de vérifications qui n'ont pas pu se faire (pas d'Internet…).</summary>
        public int Errors;
        public int Score;
        public string PcName = "";

        public int Updates { get { return Windows + Drivers + Apps; } }

        /// <summary>Faux si une vérification a échoué : on ne peut alors pas dire « à jour ».</summary>
        public bool Complete { get { return WindowsChecked && AppsChecked && Errors == 0; } }

        /// <summary>Plus de 8 jours sans vérification : à refaire.</summary>
        public bool IsOld(DateTime now)
        {
            return (now - Date).TotalDays > 8;
        }

        /// <summary>Résumé de l'état d'une analyse ; les mises à jour déjà installées ne comptent plus.</summary>
        public static PcState From(ScanResult scan)
        {
            var s = new PcState();
            s.Date = DateTime.Now;
            Func<UpdateItem, bool> pending = i => i.State != ItemState.Done;
            s.Windows = scan.Items.Count(i => i.Category == Category.Windows && pending(i));
            s.Drivers = scan.Items.Count(i => i.Category == Category.Driver && pending(i));
            s.Apps = scan.Items.Count(i => i.Category == Category.App && pending(i));
            s.Security = scan.Items.Count(i => i.Security);
            s.Todos = scan.Points.Count(i => !i.Security && !i.Unfixable);
            s.WindowsChecked = scan.WindowsChecked;
            s.AppsChecked = scan.AppsChecked;
            s.Errors = scan.CheckErrors.Count;
            s.Rate();
            string name = scan.System != null ? scan.System.PcName : null;
            s.PcName = Demo.Enabled ? L.T("PC de démonstration")
                     : string.IsNullOrEmpty(name) || name == "PC" ? Environment.MachineName : name;
            return s;
        }

        /// <summary>Calcule la note. Jamais verte (90 et plus) si une vérification n'a pas pu se faire.</summary>
        void Rate()
        {
            Score = ComputeScore(Windows, Drivers, Apps, Security, Todos);
            if (!Complete) Score = Math.Min(Score, 89);
        }

        /// <summary>
        /// Ce qui n'a pas pu être vérifié cette fois garde le nombre de la fois d'avant :
        /// une analyse sans Internet n'efface pas les mises à jour déjà trouvées.
        /// </summary>
        internal void KeepUnchecked(PcState previous)
        {
            if (previous == null) return;
            if (!WindowsChecked)
            {
                Windows = Math.Max(Windows, previous.Windows);
                Drivers = Math.Max(Drivers, previous.Drivers);
            }
            if (!AppsChecked) Apps = Math.Max(Apps, previous.Apps);
            Rate();
        }

        /// <summary>
        /// Note de santé du PC sur 100. La sécurité pèse le plus, puis Windows, les pilotes,
        /// les choses à faire (disque, sauvegarde, redémarrage…) et enfin les applis.
        /// </summary>
        internal static int ComputeScore(int windows, int drivers, int apps, int security, int todos)
        {
            int score = 100;
            score -= Math.Min(40, security * 20);
            if (windows > 0) score -= Math.Min(20, 10 + 2 * (windows - 1));
            score -= Math.Min(10, drivers * 5);
            score -= Math.Min(15, apps);
            score -= Math.Min(20, todos * 5);
            return Math.Max(0, Math.Min(100, score));
        }

        /// <summary>Vert à partir de 90, orange à partir de 70, rouge en dessous.</summary>
        public static int Level(int score)
        {
            return score >= 90 ? 0 : score >= 70 ? 1 : 2;
        }

        public static void Save(ScanResult scan)
        {
            try
            {
                PcState s = From(scan);
                s.KeepUnchecked(Load());
                Save(s);
            }
            catch (Exception ex) { Log.Error("état du PC", ex); }
        }

        public static void Save(PcState s)
        {
            if (Demo.Enabled)
            {
                _demo = s;
                return;
            }
            try
            {
                using (RegistryKey k = UserProfile.Create(RegistryPath))
                {
                    k.SetValue("Date", s.Date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                    k.SetValue("Windows", s.Windows, RegistryValueKind.DWord);
                    k.SetValue("Pilotes", s.Drivers, RegistryValueKind.DWord);
                    k.SetValue("Applis", s.Apps, RegistryValueKind.DWord);
                    k.SetValue("Securite", s.Security, RegistryValueKind.DWord);
                    k.SetValue("AFaire", s.Todos, RegistryValueKind.DWord);
                    k.SetValue("WindowsVerifie", s.WindowsChecked ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ApplisVerifiees", s.AppsChecked ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("VerificationsRatees", s.Errors, RegistryValueKind.DWord);
                    k.SetValue("Note", s.Score, RegistryValueKind.DWord);
                    k.SetValue("NomDuPc", s.PcName ?? "");
                }
            }
            catch (Exception ex)
            {
                Log.Error("enregistrement de l'état du PC", ex);
            }
        }

        /// <summary>Le dernier état enregistré, ou null si le PC n'a jamais été vérifié.</summary>
        public static PcState Load()
        {
            if (Demo.Enabled)
            {
                if (_demo == null)
                    _demo = new PcState
                    {
                        Date = DateTime.Now.AddDays(-9), Windows = 1, Drivers = 0, Apps = 3, Security = 0, Todos = 1,
                        WindowsChecked = true, AppsChecked = true, PcName = L.T("PC de démonstration"),
                    };
                _demo.Rate();
                return _demo;
            }
            try
            {
                using (RegistryKey k = UserProfile.Open(RegistryPath))
                {
                    if (k == null) return null;
                    DateTime date;
                    if (!DateTime.TryParseExact(k.GetValue("Date") as string, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                                                DateTimeStyles.None, out date))
                        return null;
                    var s = new PcState();
                    s.Date = date;
                    s.Windows = Int(k, "Windows");
                    s.Drivers = Int(k, "Pilotes");
                    s.Apps = Int(k, "Applis");
                    s.Security = Int(k, "Securite");
                    s.Todos = Int(k, "AFaire");
                    s.WindowsChecked = Int(k, "WindowsVerifie") != 0;
                    s.AppsChecked = Int(k, "ApplisVerifiees") != 0;
                    s.Errors = Int(k, "VerificationsRatees");
                    s.Score = Int(k, "Note");
                    s.PcName = k.GetValue("NomDuPc") as string ?? Environment.MachineName;
                    return s;
                }
            }
            catch
            {
                return null;
            }
        }

        static int Int(RegistryKey k, string name)
        {
            object v = k.GetValue(name);
            return v is int ? (int)v : 0;
        }

        /// <summary>« aujourd’hui à 14:05 », « hier », « il y a 3 jours ».</summary>
        public static string Ago(DateTime date, DateTime now)
        {
            int days = (now.Date - date.Date).Days;
            if (days <= 0) return L.F("aujourd’hui à {0}", date.ToString("HH:mm", CultureInfo.InvariantCulture));
            if (days == 1) return L.T("hier");
            return L.F("il y a {0} jours", days);
        }
    }
}
