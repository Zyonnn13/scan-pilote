using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using ScanPilotes.Scanners;

namespace ScanPilotes.Services
{
    /// <summary>
    /// L'analyse se fait sans droits administrateur. Pour installer, l'app se relance en administrateur :
    /// ce fichier transmet le résultat de l'analyse (et la position de la fenêtre) à l'app relancée,
    /// pour qu'elle passe directement à l'installation sans refaire l'analyse.
    /// </summary>
    public static class InstallJob
    {
        public class Data
        {
            public ScanResult Scan;
            public int Left, Top;
        }

        public static string Save(ScanResult scan, Point location)
        {
            string dir = Path.Combine(Path.GetTempPath(), "ScanPilotes");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "installation-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
            File.WriteAllText(path, Serialize(scan, location), Encoding.UTF8);
            return path;
        }

        /// <summary>Lit puis supprime le fichier. Null s'il est illisible.</summary>
        public static ScanResult Load(string path, out Point location)
        {
            location = Point.Empty;
            try
            {
                ScanResult scan = Deserialize(File.ReadAllText(path, Encoding.UTF8), out location);
                try { File.Delete(path); }
                catch { }
                return scan;
            }
            catch (Exception ex)
            {
                Log.Error("lecture de " + path, ex);
                return null;
            }
        }

        internal static string Serialize(ScanResult scan, Point location)
        {
            var data = new Data();
            data.Scan = scan;
            data.Left = location.X;
            data.Top = location.Y;
            return Serializer().Serialize(data);
        }

        internal static ScanResult Deserialize(string json, out Point location)
        {
            Data data = Serializer().Deserialize<Data>(json);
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
