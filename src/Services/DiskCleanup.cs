using System;
using System.Diagnostics;
using System.IO;

namespace ScanPilotes.Services
{
    /// <summary>
    /// « Nettoyer » : vide les fichiers temporaires de l'utilisateur (sans risque), puis ouvre le Nettoyage de disque
    /// de Windows pour le reste. On ne touche ni à la corbeille ni au dossier Téléchargements.
    /// </summary>
    public static class DiskCleanup
    {
        /// <summary>Supprime les fichiers temporaires de plus d'un jour. Renvoie l'espace libéré, en octets.</summary>
        public static long CleanTemp()
        {
            long freed = 0;
            DateTime limit = DateTime.Now.AddDays(-1);
            string temp = Path.GetTempPath();
            try
            {
                foreach (string file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.LastWriteTime > limit) continue;
                        long size = info.Length;
                        info.Attributes = FileAttributes.Normal;
                        info.Delete();
                        freed += size;
                    }
                    catch { }   // fichier utilisé : on le laisse
                }
                foreach (string dir in Directory.GetDirectories(temp, "*", SearchOption.AllDirectories))
                {
                    try { if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir); }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Log.Error("nettoyage des fichiers temporaires", ex);
            }
            Log.Write("Nettoyage : " + (freed / (1024 * 1024)) + " Mo de fichiers temporaires supprimés");
            return freed;
        }

        /// <summary>Ouvre le Nettoyage de disque de Windows sur le disque système.</summary>
        public static void OpenWindowsCleanup()
        {
            try
            {
                string drive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
                Process.Start(Path.Combine(Environment.SystemDirectory, "cleanmgr.exe"), "/d " + drive);
            }
            catch (Exception ex)
            {
                Log.Error("ouverture du nettoyage de disque", ex);
                try { Process.Start("ms-settings:storagesense"); }
                catch { }
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0") + " Go";
            return Math.Max(0, bytes / (1024 * 1024)) + " Mo";
        }
    }
}
