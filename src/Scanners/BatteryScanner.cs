using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    /// <summary>
    /// Usure de la batterie : ce qu'elle garde aujourd'hui, comparé à ce qu'elle gardait neuve.
    /// Les deux valeurs viennent du rapport de batterie de Windows (powercfg /batteryreport), sans droits administrateur.
    /// </summary>
    public static class BatteryScanner
    {
        /// <summary>En dessous de ce pourcentage, on en parle.</summary>
        public const int WornPercent = 70;

        public static UpdateItem Check()
        {
            int? percent = Demo.Enabled ? 62 : Read();
            if (!percent.HasValue) return null;   // pas de batterie, ou valeurs inconnues
            Log.Write("Batterie : " + percent.Value + " % de la capacité d'origine");
            string text = L.F("Elle garde {0} % de sa capacité d’origine", percent.Value);
            if (percent.Value >= WornPercent || !Settings.BatteryAdvice)
            {
                UpdateItem tip = UpdateItem.Tip(L.T("Batterie"), text, null, null);
                tip.Percent = percent.Value;
                if (percent.Value >= WornPercent) tip.Good = L.T("Batterie en bon état");
                return tip;
            }
            UpdateItem worn = UpdateItem.Todo(L.T("Votre batterie est usée"), text + ".", 20, ActionKind.Battery, L.T("Comprendre"), null);
            worn.Percent = percent.Value;
            worn.Unfixable = true;
            worn.ShortTitle = L.T("Batterie");
            worn.ShortText = text;
            worn.ShortAction = L.T("Comprendre");
            return worn;
        }

        static int? Read()
        {
            string file = Path.Combine(Path.GetTempPath(), "ScanPilotes-batterie-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".xml");
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/batteryreport /xml /output \"" + file + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                    if (!p.WaitForExit(20000))
                    {
                        p.Kill();
                        return null;
                    }
                return File.Exists(file) ? Parse(File.ReadAllText(file)) : null;
            }
            finally
            {
                try { File.Delete(file); }
                catch { }
            }
        }

        /// <summary>Pourcentage restant, toutes batteries comprises. Null s'il n'y en a pas, ou si les valeurs sont absurdes.</summary>
        internal static int? Parse(string xml)
        {
            double design = 0, full = 0;
            var doc = new XmlDocument { XmlResolver = null };
            doc.LoadXml(xml);
            foreach (XmlElement b in doc.GetElementsByTagName("Battery").OfType<XmlElement>())
            {
                double d = Value(b, "DesignCapacity"), f = Value(b, "FullChargeCapacity");
                if (d <= 0 || f <= 0) continue;
                design += d;
                full += f;
            }
            if (design <= 0) return null;
            int percent = (int)Math.Round(100 * full / design);
            return percent < 5 ? (int?)null : Math.Min(100, percent);
        }

        static double Value(XmlElement battery, string name)
        {
            XmlElement e = battery[name];
            double v;
            return e != null && double.TryParse(e.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        /// <summary>Ce que l'usure change pour la personne.</summary>
        internal static string Meaning(int percent)
        {
            int lost = 100 - percent;
            if (lost >= 55) return L.T("Concrètement, le PC tient moins de la moitié du temps d’avant sans être branché.");
            if (lost >= 43) return L.T("Concrètement, le PC tient environ deux fois moins longtemps sans être branché.");
            return L.T("Concrètement, le PC tient environ un tiers de temps en moins sans être branché.");
        }
    }
}
