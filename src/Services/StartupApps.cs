using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>Un programme qui se lance avec Windows.</summary>
    public class StartupApp
    {
        /// <summary>Où il est déclaré (voir StartupApps.Places).</summary>
        public string Place;
        /// <summary>Son nom dans le registre (ou celui du raccourci dans le dossier Démarrage).</summary>
        public string Key;
        public string Name;
        /// <summary>À quoi il sert et notre conseil (vide si on ne le connaît pas).</summary>
        public string Note;
        public bool On;

        /// <summary>Déclaré pour tous les comptes du PC : le changer demande l'accord de Windows.</summary>
        public bool NeedsAdmin { get { return Place.StartsWith("PC"); } }
    }

    /// <summary>
    /// Les programmes lancés avec Windows : liste, et couper / remettre comme le fait le Gestionnaire des tâches
    /// (clé StartupApproved). Rien n'est supprimé : on peut toujours les remettre.
    /// Ce que Windows, l'antivirus et les pilotes lancent n'est pas montré : il ne faut pas y toucher.
    /// </summary>
    public static class StartupApps
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        /// <summary>Option interne : l'app relancée en administrateur applique ces changements, puis se ferme.</summary>
        public const string ArgSet = "--demarrage";

        static List<StartupApp> _demo;

        /// <summary>Les programmes au démarrage qu'on peut couper sans risque, activés d'abord.</summary>
        public static List<StartupApp> All()
        {
            if (Demo.Enabled) return _demo ?? (_demo = DemoApps());
            var list = new List<StartupApp>();
            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                AddRun(list, "MoiRun", p => UserProfile.Open(p), Run, "Run");
                AddRun(list, "PCRun", p => hklm.OpenSubKey(p), Run, "Run");
                AddRun(list, "PCRun32", p => hklm.OpenSubKey(p), Run32, "Run32");
                AddFolder(list, "MoiDossier", p => UserProfile.Open(p), Environment.SpecialFolder.Startup);
                AddFolder(list, "PCDossier", p => hklm.OpenSubKey(p), Environment.SpecialFolder.CommonStartup);
            }
            return list.OrderByDescending(a => a.On).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void AddRun(List<StartupApp> list, string place, Func<string, RegistryKey> open, string path, string approvedName)
        {
            using (RegistryKey k = open(path))
            using (RegistryKey approved = open(Approved + approvedName))
            {
                if (k == null) return;
                foreach (string key in k.GetValueNames())
                    if (key.Length > 0) Add(list, place, key, k.GetValue(key) as string, approved);
            }
        }

        static void AddFolder(List<StartupApp> list, string place, Func<string, RegistryKey> open, Environment.SpecialFolder which)
        {
            string folder = Environment.GetFolderPath(which);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            using (RegistryKey approved = open(Approved + "StartupFolder"))
                foreach (string file in Directory.GetFiles(folder))
                {
                    string key = Path.GetFileName(file);
                    if (!key.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) Add(list, place, key, "\"" + file + "\"", approved);
                }
        }

        static void Add(List<StartupApp> list, string place, string key, string command, RegistryKey approved)
        {
            string exe = ExePath(command);
            string description = null, company = null;
            try
            {
                if (exe != null && File.Exists(exe))
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                    description = v.FileDescription;
                    company = v.CompanyName;
                }
            }
            catch { }
            if (IsProtected(key, exe, company)) return;
            string name = FriendlyName(key, command, description);
            list.Add(new StartupApp
            {
                Place = place, Key = key, Name = name, Note = Advice(key + " " + name + " " + exe),
                On = !IsDisabledFlag(approved != null ? approved.GetValue(key) as byte[] : null),
            });
        }

        /// <summary>
        /// Valeur de StartupApproved (case « Activé » du Gestionnaire des tâches) :
        /// premier octet pair = activé (02, 06), impair = désactivé (03, 07).
        /// </summary>
        internal static bool IsDisabledFlag(byte[] value)
        {
            return value != null && value.Length > 0 && (value[0] & 1) == 1;
        }

        /// <summary>« "C:\…\app.exe" -silent » ou « C:\Program Files\App\app.exe /x » → le chemin du programme.</summary>
        internal static string ExePath(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            string c = Environment.ExpandEnvironmentVariables(command.Trim());
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                return end > 1 ? c.Substring(1, end - 1) : null;
            }
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return exe > 0 ? c.Substring(0, exe + 4) : c;
        }

        /// <summary>Un nom que la personne reconnaît : « electron.app.CurseForge » → « CurseForge ».</summary>
        internal static string FriendlyName(string key, string command, string description)
        {
            string known = KnownName(key);
            if (known != null) return known;
            // Installateur « Squirrel » (Discord, Slack…) : le vrai programme est dans les options.
            const string start = "--processStart";
            int at = (command ?? "").IndexOf(start, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                string app = command.Substring(at + start.Length).Trim(' ', '=', '"');
                int exe = app.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exe > 0) return app.Substring(0, exe);
            }
            string d = (description ?? "").Trim();
            // Une description trop vague (« Launcher ») ou trop longue ne dit rien : le nom du registre est meilleur.
            string[] vague = { "launcher", "updater", "update", "helper", "application", "setup", "electron", "tray", "system tray", "background process" };
            if (d.Length >= 3 && d.Length <= 40 && !vague.Contains(d.ToLowerInvariant())) return d;
            string name = key;
            foreach (string prefix in new[] { "electron.app.", "com.squirrel.", "com.electron." })
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) name = name.Substring(prefix.Length);
            if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return name;
        }

        static string KnownName(string key)
        {
            string k = key.ToLowerInvariant();
            if (k.StartsWith("microsoftedgeautolaunch")) return "Microsoft Edge";
            if (k.StartsWith("googlechromeautolaunch")) return "Google Chrome";
            if (k.StartsWith("googleupdater")) return "Google Updater";
            if (k == "eadm") return "EA app";
            if (k == "lghub") return "Logitech G HUB";
            if (k == "googledrivefs") return "Google Drive";
            if (k == "com.blitz.app") return "Blitz";
            if (k == "robloxplayerbeta") return "Roblox";
            if (k == "sunjavaupdatesched") return "Java";
            return null;
        }

        static readonly string[] ProtectedCompanies =
        {
            // Pilotes
            "realtek", "nvidia", "advanced micro devices", "intel", "synaptics", "elan micro", "qualcomm", "conexant", "dolby", "waves audio",
            // Antivirus
            "avast", "avg tech", "gen digital", "norton", "symantec", "mcafee", "bitdefender", "kaspersky", "eset", "malwarebytes", "avira",
            "sophos", "trend micro", "panda security", "f-secure", "withsecure",
        };

        /// <summary>Windows, antivirus, pilotes et anti-triche : pas montrés, les couper peut abîmer quelque chose.</summary>
        internal static bool IsProtected(string key, string exe, string company)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            if (exe != null && exe.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return true;
            if (key.Equals("ScanPilotes", StringComparison.OrdinalIgnoreCase) || (exe != null && exe.EndsWith("\\ScanPilotes.exe", StringComparison.OrdinalIgnoreCase)))
                return true;   // réglé dans les Paramètres de l'app
            if (key.IndexOf("Vanguard", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string c = (company ?? "").ToLowerInvariant();
            return ProtectedCompanies.Any(p => c.StartsWith(p) || c.Contains(" " + p));
        }

        /// <summary>Notre conseil pour les programmes connus ; vide pour les autres (on ne devine pas).</summary>
        internal static string Advice(string text)
        {
            string t = (text ?? "").ToLowerInvariant();
            Func<string[], bool> any = words => words.Any(w => t.Contains(w));
            if (any(new[] { "onedrive", "google drive", "googledrivefs", "dropbox", "icloud" })) return L.T("Copie vos fichiers en ligne. Conseil : à garder si vous vous en servez.");
            if (any(new[] { "logitech", "lghub", "razer", "corsair", "icue", "steelseries", "hyperx" })) return L.T("Réglages de la souris, du clavier ou des lumières. Conseil : à garder.");
            if (any(new[] { "wallpaper" })) return L.T("Fond d’écran animé. À garder s’il vous plaît.");
            if (any(new[] { "discord", "teams", "skype", "slack", "zoom", "whatsapp", "telegram", "signal" })) return L.T("Messages. À garder si vous l’utilisez tous les jours.");
            if (any(new[] { "steam", "epic games", "epicgames", "ea app", "ubisoft", "gog", "battle.net", "riot", "roblox", "curseforge", "overwolf", "blitz", "xbox" }))
                return L.T("Jeux. Conseil : à couper, il s’ouvrira quand vous jouerez.");
            if (any(new[] { "spotify", "deezer", "itunes" })) return L.T("Musique. Conseil : à couper, il s’ouvrira quand vous cliquerez dessus.");
            if (any(new[] { "docker", "jetbrains", "virtualbox" })) return L.T("Outil de développement. Conseil : à couper.");
            if (any(new[] { "microsoft edge", "google chrome", "opera", "brave" })) return L.T("Navigateur. Conseil : à couper, il s’ouvrira quand vous cliquerez dessus.");
            if (any(new[] { "acrobat", "adobe", "java" })) return L.T("Cherche ses mises à jour. Conseil : à couper.");
            if (any(new[] { "vpn", "warp" })) return L.T("Connexion protégée. Conseil : à garder si vous vous en servez.");
            return "";
        }

        /// <summary>Coupe ou remet un programme. Faux si Windows a refusé.</summary>
        public static bool Set(StartupApp app, bool on)
        {
            app.On = on;
            if (Demo.Enabled) return true;
            return Set(app.Place, app.Key, on);
        }

        static bool Set(string place, string key, bool on)
        {
            string name = place.EndsWith("Run32") ? "Run32" : place.EndsWith("Run") ? "Run" : "StartupFolder";
            try
            {
                if (!Exists(place, key)) return false;
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey approved = place.StartsWith("PC") ? hklm.CreateSubKey(Approved + name) : UserProfile.Create(Approved + name))
                    approved.SetValue(key, Flag(on, DateTime.UtcNow), RegistryValueKind.Binary);
                Log.Write("Démarrage : « " + key + " » " + (on ? "remis" : "coupé"));
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("démarrage : « " + key + " »", ex);
                return false;
            }
        }

        /// <summary>Seulement un programme vraiment déclaré au démarrage (les changements viennent d'une ligne de commande).</summary>
        static bool Exists(string place, string key)
        {
            return All().Any(a => a.Place == place && a.Key == key);
        }

        /// <summary>Comme le Gestionnaire des tâches : 02 = activé ; 03 = désactivé, suivi de la date.</summary>
        internal static byte[] Flag(bool on, DateTime now)
        {
            var value = new byte[12];
            value[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(now.ToFileTimeUtc()).CopyTo(value, 4);
            return value;
        }

        /// <summary>Applique les changements qui demandent l'accord de Windows (un seul accord pour tous). Faux si refusé.</summary>
        public static bool SetElevated(IEnumerable<StartupApp> apps)
        {
            List<StartupApp> list = apps.ToList();
            if (list.Count == 0 || Demo.Enabled) return true;
            if (Program.IsAdmin) return list.All(a => Set(a.Place, a.Key, a.On));
            try
            {
                var psi = new ProcessStartInfo(System.Reflection.Assembly.GetEntryAssembly().Location, ArgSet + " " + Encode(list));
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                if (ex is System.ComponentModel.Win32Exception) Log.Write("Démarrage : accord refusé");
                else Log.Error("démarrage : accord de Windows", ex);
                return false;
            }
        }

        internal static string Encode(IEnumerable<StartupApp> apps)
        {
            string text = string.Join("\n", apps.Select(a => a.Place + "\t" + (a.On ? "oui" : "non") + "\t" + a.Key));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        }

        internal static List<StartupApp> Decode(string arg)
        {
            var list = new List<StartupApp>();
            foreach (string line in Encoding.UTF8.GetString(Convert.FromBase64String(arg)).Split('\n'))
            {
                string[] p = line.Split(new[] { '\t' }, 3);
                // Seulement les programmes de tout le PC : les autres n'ont pas besoin de ces droits.
                if (p.Length == 3 && p[0].StartsWith("PC") && p[2].Length > 0) list.Add(new StartupApp { Place = p[0], On = p[1] == "oui", Key = p[2] });
            }
            return list;
        }

        /// <summary>Dans l'app relancée en administrateur.</summary>
        public static int RunSet(string arg)
        {
            try { return Decode(arg).Select(a => Set(a.Place, a.Key, a.On)).ToList().All(ok => ok) ? 0 : 1; }
            catch (Exception ex)
            {
                Log.Error("démarrage (administrateur)", ex);
                return 1;
            }
        }

        static List<StartupApp> DemoApps()
        {
            return new[] { "Steam", "Discord", "Spotify", "Epic Games Launcher", "OneDrive", "Docker Desktop", "Microsoft Edge", "Adobe Acrobat",
                           "Logitech G HUB", "Teams", "EA app", "Opera" }
                .Select((n, i) => new StartupApp { Place = i == 8 ? "PCRun" : "MoiRun", Key = n, Name = n, Note = Advice(n), On = true }).ToList();
        }
    }
}
