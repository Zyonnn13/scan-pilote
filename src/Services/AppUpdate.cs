using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ScanPilotes.Services
{
    public class AppUpdateInfo
    {
        public Version Version;
        public string DownloadUrl;
    }

    /// <summary>
    /// Mise à jour de l'app elle-même, à partir des « releases » d'un dépôt GitHub.
    /// Pour publier une version : changer AssemblyVersion, compiler, puis créer sur GitHub une release
    /// nommée « v1.2.0 » (par exemple) avec le fichier ScanPilotes.exe en pièce jointe.
    /// </summary>
    public static class AppUpdate
    {
        /// <summary>Dépôt GitHub « propriétaire/nom ». Vide = pas de vérification des mises à jour.</summary>
        public const string GitHubRepo = "";

        public static Version Current
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version; }
        }

        public static bool Configured
        {
            get { return GitHubRepo.Length > 0; }
        }

        /// <summary>Renvoie la nouvelle version si elle existe, sinon null. Ne lève jamais d'exception.</summary>
        public static AppUpdateInfo Check()
        {
            if (!Configured) return null;
            try
            {
                string json = Web.Get("https://api.github.com/repos/" + GitHubRepo + "/releases/latest", 10000);
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                Version version = ParseTag(data.ContainsKey("tag_name") ? data["tag_name"] as string : null);
                if (version == null || !IsNewer(version, Current)) return null;

                var assets = data.ContainsKey("assets") ? data["assets"] as IEnumerable : null;
                if (assets == null) return null;
                foreach (object a in assets)
                {
                    var asset = a as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = asset["name"] as string ?? "";
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    var info = new AppUpdateInfo();
                    info.Version = version;
                    info.DownloadUrl = asset["browser_download_url"] as string;
                    Log.Write("Nouvelle version de Scan Pilotes disponible : " + version);
                    return info.DownloadUrl != null ? info : null;
                }
            }
            catch (Exception ex)
            {
                Log.Error("vérification des mises à jour de l'app", ex);
            }
            return null;
        }

        /// <summary>« v1.2.0 » → 1.2.0</summary>
        internal static Version ParseTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            Version v;
            return Version.TryParse(tag.Trim().TrimStart('v', 'V'), out v) ? v : null;
        }

        /// <summary>Compare en ignorant les numéros absents (1.2 = 1.2.0.0).</summary>
        internal static bool IsNewer(Version candidate, Version current)
        {
            return Normalize(candidate) > Normalize(current);
        }

        static Version Normalize(Version v)
        {
            return new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        /// <summary>
        /// Télécharge la nouvelle version, remplace l'exe en cours (Windows permet de renommer un exe lancé)
        /// et relance l'app. L'ancien fichier est supprimé au lancement suivant.
        /// </summary>
        public static void Apply(AppUpdateInfo info)
        {
            string exe = Application.ExecutablePath;
            string downloaded = exe + ".nouveau";
            string old = exe + ".ancien";
            Web.Download(info.DownloadUrl, downloaded, 120000);

            // Vérification minimale : un vrai exe Windows commence par « MZ ».
            byte[] head = new byte[2];
            using (FileStream f = File.OpenRead(downloaded)) f.Read(head, 0, 2);
            if (head[0] != 'M' || head[1] != 'Z' || new FileInfo(downloaded).Length < 20 * 1024)
            {
                File.Delete(downloaded);
                throw new InvalidDataException("Le fichier téléchargé n'est pas un programme valide.");
            }

            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            File.Move(downloaded, exe);

            // Si le rappel est installé, sa copie est mise à jour aussi.
            try
            {
                if (File.Exists(Reminder.InstalledExe) &&
                    !string.Equals(Path.GetFullPath(exe), Path.GetFullPath(Reminder.InstalledExe), StringComparison.OrdinalIgnoreCase))
                    File.Copy(exe, Reminder.InstalledExe, true);
            }
            catch (Exception ex)
            {
                Log.Error("mise à jour de la copie du rappel", ex);
            }

            Log.Write("Mise à jour de l'app installée : " + info.Version);
            Process.Start(exe);
        }

        public static void CleanupOld()
        {
            try
            {
                string old = Application.ExecutablePath + ".ancien";
                if (File.Exists(old)) File.Delete(old);
            }
            catch { }
        }
    }
}
