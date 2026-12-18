using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ScanPilotes.Services
{
    public class AppUpdateInfo
    {
        public Version Version;
        public string DownloadUrl;
        /// <summary>Signature de l'exe (fichier « ScanPilotes.exe.sig » de la release).</summary>
        public string SignatureUrl;
    }

    /// <summary>
    /// Mise à jour de l'app elle-même, à partir des « releases » d'un dépôt GitHub.
    /// Pour publier une version : changer AssemblyVersion, compiler, puis créer sur GitHub une release
    /// nommée « v1.2.0 » (par exemple) avec les fichiers ScanPilotes.exe et ScanPilotes.exe.sig (créés par tools\publish.ps1).
    /// L'exe téléchargé n'est installé que si sa signature correspond à la clé publique contenue dans l'app :
    /// même avec un accès au dépôt GitHub, personne ne peut faire installer un autre programme sans la clé privée.
    /// </summary>
    public static class AppUpdate
    {
        /// <summary>Dépôt GitHub « propriétaire/nom ». Vide = pas de vérification des mises à jour.</summary>
        public const string GitHubRepo = "Zyonnn13/scan-pilote";

        public static Version Current
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version; }
        }

        public static bool Configured
        {
            get { return GitHubRepo.Length > 0 && ReleaseKey.PublicKeyXml.Length > 0; }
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
                var info = new AppUpdateInfo();
                info.Version = version;
                foreach (object a in assets)
                {
                    var asset = a as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = asset["name"] as string ?? "";
                    string url = asset["browser_download_url"] as string;
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) info.DownloadUrl = url;
                    else if (name.EndsWith(".exe.sig", StringComparison.OrdinalIgnoreCase)) info.SignatureUrl = url;
                }
                if (info.DownloadUrl == null || info.SignatureUrl == null)
                {
                    Log.Write("Version " + version + " sur GitHub ignorée : l'exe ou sa signature (.sig) manque");
                    return null;
                }
                Log.Write("Nouvelle version de Scan Pilotes disponible : " + version);
                return info;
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
            Apply(info, true);
        }

        /// <param name="restart">Relancer l'app après (faux pour le mode « tout seul », qui tourne en arrière-plan).</param>
        public static void Apply(AppUpdateInfo info, bool restart)
        {
            string exe = Application.ExecutablePath;
            string downloaded = exe + ".nouveau";
            string old = exe + ".ancien";
            Web.Download(info.DownloadUrl, downloaded, 120000);

            // L'exe doit être signé avec la clé privée de l'auteur de l'app.
            byte[] signature;
            try { signature = Convert.FromBase64String(Web.Get(info.SignatureUrl, 30000).Trim()); }
            catch (FormatException) { signature = new byte[0]; }
            if (!IsSigned(File.ReadAllBytes(downloaded), signature, ReleaseKey.PublicKeyXml))
            {
                File.Delete(downloaded);
                Log.Write("Mise à jour de l'app refusée : signature invalide");
                throw new InvalidDataException(L.T("Le fichier téléchargé n’est pas authentique, il n’a pas été installé."));
            }

            // Pas de retour en arrière : la version écrite dans l'exe signé doit être plus récente (une vieille version
            // signée, peut-être avec un défaut corrigé depuis, ne peut pas être réinstallée en se faisant passer pour une nouvelle).
            Version signedVersion = FileVersion(downloaded);
            if (signedVersion == null || !IsNewer(signedVersion, Current)
                || (info.Version != null && Normalize(signedVersion) != Normalize(info.Version)))
            {
                File.Delete(downloaded);
                Log.Write("Mise à jour de l'app refusée : version " + signedVersion + " (annoncée " + info.Version + ", installée " + Current + ")");
                throw new InvalidDataException(L.T("Le fichier téléchargé n’est pas une version plus récente, il n’a pas été installé."));
            }

            Replace(exe, downloaded, old);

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
            if (restart) Process.Start(exe, SingleInstance.ArgReplace);
        }

        /// <summary>Met le nouvel exe à la place de l'ancien ; si ça échoue, l'ancien est remis : l'app reste utilisable.</summary>
        internal static void Replace(string exe, string downloaded, string old)
        {
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            try
            {
                File.Move(downloaded, exe);
            }
            catch
            {
                Log.Write("Mise à jour de l'app : remplacement impossible, l'ancienne version est remise");
                if (!File.Exists(exe)) File.Move(old, exe);
                throw;
            }
        }

        static Version FileVersion(string path)
        {
            try
            {
                Version v;
                return Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion, out v) ? v : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Vrai si « signature » est une signature RSA-SHA256 de « data » faite avec la clé privée correspondante.</summary>
        internal static bool IsSigned(byte[] data, byte[] signature, string publicKeyXml)
        {
            if (data == null || signature == null || signature.Length == 0 || string.IsNullOrEmpty(publicKeyXml)) return false;
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(publicKeyXml);
                    return rsa.VerifyData(data, CryptoConfig.MapNameToOID("SHA256"), signature);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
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
