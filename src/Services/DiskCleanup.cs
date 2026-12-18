using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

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
            try
            {
                freed = Clean(new DirectoryInfo(Path.GetTempPath()), DateTime.Now.AddDays(-1), true);
            }
            catch (Exception ex)
            {
                Log.Error("nettoyage des fichiers temporaires", ex);
            }
            Log.Write("Nettoyage : " + (freed / (1024 * 1024)) + " Mo de fichiers temporaires supprimés");
            return freed;
        }

        /// <summary>
        /// Supprime les fichiers plus anciens que « limit » dans ce dossier et ses sous-dossiers, puis les sous-dossiers vides.
        /// Sécurité : on n'entre jamais dans une jonction ou un lien de dossier. Un lien posé dans le dossier temporaire
        /// et pointant vers Documents ou C:\Windows ferait sinon supprimer les fichiers de ce dossier-là
        /// (avec les droits administrateur si la fenêtre les a).
        /// </summary>
        internal static long Clean(DirectoryInfo dir, DateTime limit, bool isRoot)
        {
            long freed = 0;
            foreach (FileSystemInfo entry in dir.EnumerateFileSystemInfos())
            {
                try
                {
                    var sub = entry as DirectoryInfo;
                    if (sub != null)
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        freed += Clean(sub, limit, false);
                        continue;
                    }
                    var file = (FileInfo)entry;
                    if (file.LastWriteTime > limit) continue;
                    long size = (file.Attributes & FileAttributes.ReparsePoint) != 0 ? 0 : file.Length;
                    file.Attributes = FileAttributes.Normal;
                    file.Delete();   // un lien de fichier : seul le lien est supprimé
                    freed += size;
                }
                catch { }   // fichier utilisé ou dossier illisible : on le laisse
            }
            if (!isRoot)
            {
                try { if (!dir.EnumerateFileSystemInfos().Any()) dir.Delete(); }
                catch { }
            }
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
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", L.Culture) + (L.English ? " GB" : " Go");
            return Math.Max(0, bytes / (1024 * 1024)) + (L.English ? " MB" : " Mo");
        }
    }
}
