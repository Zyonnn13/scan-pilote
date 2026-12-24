using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using ScanPilotes.Scanners;

namespace ScanPilotes.Services
{
    /// <summary>Ce qui a été coché sur l'écran « Avant d'installer ».</summary>
    public class InstallChoices
    {
        public bool RestorePoint = true, PowerOff;
    }

    /// <summary>
    /// L'analyse se fait sans droits administrateur. Pour installer, l'app se relance en administrateur :
    /// ce fichier transmet le résultat de l'analyse (et la position de la fenêtre) à l'app relancée,
    /// pour qu'elle passe directement à l'installation sans refaire l'analyse.
    /// Il transmet aussi les choix de l'utilisateur (langue, apparence, « PC personnel ») : avec un compte standard,
    /// l'app relancée tourne sous le compte d'un administrateur et ne voit pas ses réglages (ils sont dans HKCU).
    /// </summary>
    public static class InstallJob
    {
        public class Data
        {
            public ScanResult Scan;
            public int Left, Top;
            public bool English, Dark, PersonalPc;
            public InstallChoices Choices;
        }

        public static string Save(ScanResult scan, Point location, bool dark, InstallChoices choices)
        {
            string dir = Path.Combine(Path.GetTempPath(), "ScanPilotes");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "installation-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
            File.WriteAllText(path, Serialize(scan, location, dark, choices), Encoding.UTF8);
            return path;
        }

        /// <summary>Lit puis supprime le fichier. Null s'il est illisible.</summary>
        public static Data Load(string path)
        {
            try
            {
                Data data = Serializer().Deserialize<Data>(File.ReadAllText(path, Encoding.UTF8));
                try { File.Delete(path); }
                catch { }
                Point location;
                data.Scan = Clean(data, out location);
                return data.Scan == null ? null : data;
            }
            catch (Exception ex)
            {
                Log.Error("lecture de " + path, ex);
                return null;
            }
        }

        internal static string Serialize(ScanResult scan, Point location, bool dark = false, InstallChoices choices = null)
        {
            var data = new Data();
            data.Scan = scan;
            data.Left = location.X;
            data.Top = location.Y;
            data.English = L.English;
            data.Dark = dark;
            data.PersonalPc = Settings.PersonalPc;
            data.Choices = choices;
            return Serializer().Serialize(data);
        }

        internal static ScanResult Deserialize(string json, out Point location)
        {
            return Clean(Serializer().Deserialize<Data>(json), out location);
        }

        static ScanResult Clean(Data data, out Point location)
        {
            location = new Point(data.Left, data.Top);
            ScanResult scan = data.Scan;
            if (scan == null) return null;
            if (scan.Items == null) scan.Items = new List<UpdateItem>();
            if (scan.System == null) scan.System = new SystemInfo();
            // Sécurité : ce fichier vient d'un dossier modifiable sans droits admin, et l'app qui le lit les a.
            // On ne garde que des identifiants winget valides et des liens de forme connue.
            scan.Items.RemoveAll(i => i == null || (i.Source == Source.Winget && !Winget.IsSafeId(i.WingetId)));
            foreach (UpdateItem item in scan.Items)
                if (!IsSafeLink(item.Link)) item.Link = null;
            // Le format JSON garde les dates en UTC.
            scan.Date = scan.Date.ToLocalTime();
            if (scan.LastWindowsUpdate.HasValue) scan.LastWindowsUpdate = scan.LastWindowsUpdate.Value.ToLocalTime();
            if (scan.System.BiosDate.HasValue) scan.System.BiosDate = scan.System.BiosDate.Value.ToLocalTime();
            return scan;
        }

        /// <summary>Liens que l'app ouvre elle-même : sites web, réglages de Windows, Store, Sécurité Windows.</summary>
        internal static bool IsSafeLink(string link)
        {
            if (link == null) return true;
            foreach (string scheme in new[] { "https://", "http://", "ms-settings:", "ms-windows-store:", "windowsdefender:" })
                if (link.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                    return link.IndexOfAny(new[] { '"', '\r', '\n' }) < 0;
            return false;
        }

        static JavaScriptSerializer Serializer()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = 16 * 1024 * 1024;
            return s;
        }
    }
}
