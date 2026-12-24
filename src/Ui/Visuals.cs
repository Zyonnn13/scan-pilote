using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Ui
{
    // ───────────────────────────── Note de santé ─────────────────────────────

    // ───────────────────────────── Barre de gauche : nom du PC ─────────────────────────────

    /// <summary>Petit écran et nom du PC, tout en bas de la barre de gauche.</summary>
    class PcLabel : Part
    {
        public PcLabel(string name)
        {
            Text = name;
            Font = Theme.Caption;
            Height = Math.Max(Px(20), Theme.Caption.Height + Px(4));
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = "Ce PC : " + name;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float s = Px(16);
            Icons.Outline(e.Graphics, new RectangleF(Px(4), (Height - s) / 2f, s, s), OutlineIcon.Monitor, Theme.TextSecondary, 1.9f);
            int x = Px(4) + (int)s + Px(8);
            DrawText(e.Graphics, Text, Font, new Rectangle(x, 0, Width - x, Height), Theme.TextSecondary, OneLine);
        }
    }

    // ───────────────────────────── Icônes des applis ─────────────────────────────

    /// <summary>
    /// Les vraies icônes des applis, lues dans les programmes installés (Paramètres → Applications),
    /// sans Internet. Sinon, une icône dessinée selon le type (Windows, pilote, appli).
    /// </summary>
    static class AppIcons
    {
        static readonly object Lock = new object();
        static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static List<KeyValuePair<string, string>> _index;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);

        static readonly string[] UninstallKeys =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        };

        /// <summary>À appeler hors du thread de la fenêtre (fin de l'analyse) : les icônes seront prêtes.</summary>
        public static void Preload(IEnumerable<UpdateItem> items)
        {
            foreach (UpdateItem item in items)
                try { For(item); }
                catch { }
        }

        public static Bitmap For(UpdateItem item)
        {
            if (item == null || item.Category != Category.App || string.IsNullOrWhiteSpace(item.Title)) return null;
            lock (Lock)
            {
                Bitmap bmp;
                if (Cache.TryGetValue(item.Title, out bmp)) return bmp;
                bmp = null;
                try
                {
                    if (_index == null) _index = BuildIndex();
                    foreach (KeyValuePair<string, string> app in _index)
                        if (RunningApps.NameMatches(app.Key, item.Title))
                        {
                            bmp = Extract(app.Value);
                            if (bmp != null) break;
                        }
                }
                catch { }
                Cache[item.Title] = bmp;
                return bmp;
            }
        }

        static List<KeyValuePair<string, string>> BuildIndex()
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (string keyPath in UninstallKeys)
                {
                    try
                    {
                        using (RegistryKey key = root.OpenSubKey(keyPath))
                        {
                            if (key == null) continue;
                            foreach (string name in key.GetSubKeyNames())
                                using (RegistryKey app = key.OpenSubKey(name))
                                {
                                    if (app == null) continue;
                                    string display = app.GetValue("DisplayName") as string;
                                    string icon = app.GetValue("DisplayIcon") as string;
                                    if (!string.IsNullOrWhiteSpace(display) && !string.IsNullOrWhiteSpace(icon))
                                        list.Add(new KeyValuePair<string, string>(display, icon));
                                }
                        }
                    }
                    catch { }
                }
            return list;
        }

        /// <summary>« "C:\…\app.exe",0 » → chemin et numéro de l'icône.</summary>
        internal static bool ParseIconPath(string value, out string path, out int index)
        {
            path = null;
            index = 0;
            if (string.IsNullOrWhiteSpace(value)) return false;
            string s = value.Trim();
            string rest = "";
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end < 0) return false;
                path = s.Substring(1, end - 1);
                rest = s.Substring(end + 1).Trim();
            }
            else
            {
                int comma = s.LastIndexOf(',');
                int n;
                if (comma > 0 && int.TryParse(s.Substring(comma + 1).Trim(), out n))
                {
                    path = s.Substring(0, comma).Trim();
                    rest = "," + n;
                }
                else path = s;
            }
            if (rest.StartsWith(",")) int.TryParse(rest.Substring(1).Trim(), out index);
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            return path.Length > 0;
        }

        static Bitmap Extract(string displayIcon)
        {
            string path;
            int index;
            if (!ParseIconPath(displayIcon, out path, out index) || !File.Exists(path)) return null;
            int size = Theme.Scale > 1.5f ? 48 : 32;
            if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                using (var icon = new Icon(path, size, size))
                    return icon.ToBitmap();
            var handles = new IntPtr[1];
            var ids = new int[1];
            uint n = PrivateExtractIcons(path, index, size, size, handles, ids, 1, 0);
            if (n == 0 || n == uint.MaxValue || handles[0] == IntPtr.Zero) return null;
            try
            {
                using (Icon icon = Icon.FromHandle(handles[0]))
                    return icon.ToBitmap();
            }
            finally
            {
                DestroyIcon(handles[0]);
            }
        }

        /// <summary>Dessine l'icône de l'élément : celle de l'appli si on la trouve, sinon une icône selon le type.</summary>
        public static void Draw(Graphics g, RectangleF box, UpdateItem item)
        {
            Bitmap bmp = For(item);
            if (bmp != null)
            {
                InterpolationMode old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(bmp, box);
                g.InterpolationMode = old;
                return;
            }
            OutlineIcon icon = item == null ? OutlineIcon.Apps
                             : item.Category == Category.Windows ? OutlineIcon.Windows
                             : item.Category == Category.Driver ? OutlineIcon.Chip
                             : item.Category == Category.Info ? OutlineIcon.Shield : OutlineIcon.Apps;
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(box, box.Width * 0.22f))
            using (var b = new SolidBrush(Theme.AccentLight))
                g.FillPath(b, path);
            g.SmoothingMode = mode;
            float inset = box.Width * 0.16f;
            Icons.Outline(g, RectangleF.Inflate(box, -inset, -inset), icon, Theme.Accent, 2f);
        }
    }

    // ───────────────────────────── Fondu entre deux écrans ─────────────────────────────

}
