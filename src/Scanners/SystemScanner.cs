using System;
using System.Collections.Generic;
using System.Management;
using Microsoft.Win32;
using ScanPilotes.Services;

namespace ScanPilotes.Scanners
{
    public class SystemInfo
    {
        public string OsName = "Windows";
        public string OsVersion = "";
        public int Build;
        public int Ubr;
        public string Manufacturer = "";
        public string Model = "";
        public string ProductVersion = "";
        public string BoardManufacturer = "";
        public string BoardProduct = "";
        public string BiosVersion = "";
        public DateTime? BiosDate;

        public bool IsWindows10 { get { return Build > 0 && Build < 22000; } }

        public string OsLabel
        {
            get
            {
                string label = OsName;
                if (OsVersion.Length > 0) label += " " + OsVersion;
                if (Build > 0) label += " (build " + Build + (Ubr > 0 ? "." + Ubr : "") + ")";
                return label;
            }
        }

        public string Brand
        {
            get
            {
                string brand = NiceBrand(Manufacturer);
                if (IsGeneric(brand) || IsGeneric(Model)) brand = NiceBrand(BoardManufacturer);
                return IsGeneric(brand) ? "" : brand;
            }
        }

        /// <summary>Nom lisible du PC, ex. « ASUS TUF Gaming F15 » ou la carte mère pour un PC monté.</summary>
        public string PcName
        {
            get
            {
                string brand = NiceBrand(Manufacturer);
                string model = Model;
                if (brand == "Lenovo" && !IsGeneric(ProductVersion)) model = ProductVersion;
                if (IsGeneric(brand) || IsGeneric(model))
                {
                    brand = NiceBrand(BoardManufacturer);
                    model = BoardProduct;
                }
                string name = ((IsGeneric(brand) ? "" : brand) + " " + (IsGeneric(model) ? "" : model)).Trim();
                if (name.StartsWith(brand + " " + brand, StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(brand.Length + 1);
                return name.Length > 0 ? name : "PC";
            }
        }

        static string NiceBrand(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string r = raw.ToUpperInvariant();
            if (r.Contains("ASUS")) return "ASUS";
            if (r.Contains("MICRO-STAR") || r == "MSI") return "MSI";
            if (r.Contains("GIGABYTE")) return "Gigabyte";
            if (r.Contains("ASROCK")) return "ASRock";
            if (r.Contains("LENOVO")) return "Lenovo";
            if (r.Contains("HEWLETT") || r == "HP") return "HP";
            if (r.Contains("DELL")) return "Dell";
            if (r.Contains("ACER")) return "Acer";
            if (r.Contains("SAMSUNG")) return "Samsung";
            if (r.Contains("MICROSOFT")) return "Microsoft";
            if (r.Contains("RAZER")) return "Razer";
            if (r.Contains("HUAWEI")) return "Huawei";
            return raw.Trim();
        }

        public static bool IsGeneric(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return true;
            string v = s.ToUpperInvariant();
            string[] generic = { "TO BE FILLED", "SYSTEM MANUFACTURER", "SYSTEM PRODUCT NAME", "DEFAULT STRING",
                                 "O.E.M.", "NOT APPLICABLE", "NONE", "UNKNOWN", "SYSTEM VERSION", "X.X" };
            foreach (string g in generic)
                if (v.Contains(g)) return true;
            return false;
        }
    }

    /// <summary>Infos sur le PC, redémarrage en attente, version de Windows.</summary>
    public static class SystemScanner
    {
        public static SystemInfo GetInfo()
        {
            var info = new SystemInfo();
            try
            {
                foreach (ManagementBaseObject o in Query("SELECT Caption FROM Win32_OperatingSystem"))
                    info.OsName = Clean(o["Caption"]).Replace("Microsoft ", "");
            }
            catch { }
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        info.OsVersion = Convert.ToString(k.GetValue("DisplayVersion", ""));
                        int build;
                        int.TryParse(Convert.ToString(k.GetValue("CurrentBuild", "0")), out build);
                        info.Build = build;
                        info.Ubr = Convert.ToInt32(k.GetValue("UBR", 0));
                    }
                }
            }
            catch { }
            try
            {
                foreach (ManagementBaseObject o in Query("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                {
                    info.Manufacturer = Clean(o["Manufacturer"]);
                    info.Model = Clean(o["Model"]);
                }
            }
            catch { }
            try
            {
                foreach (ManagementBaseObject o in Query("SELECT Version FROM Win32_ComputerSystemProduct"))
                    info.ProductVersion = Clean(o["Version"]);
            }
            catch { }
            try
            {
                foreach (ManagementBaseObject o in Query("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                {
                    info.BoardManufacturer = Clean(o["Manufacturer"]);
                    info.BoardProduct = Clean(o["Product"]);
                }
            }
            catch { }
            try
            {
                foreach (ManagementBaseObject o in Query("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
                {
                    info.BiosVersion = Clean(o["SMBIOSBIOSVersion"]);
                    string date = Clean(o["ReleaseDate"]);
                    if (date.Length >= 8) info.BiosDate = ManagementDateTimeConverter.ToDateTime(date);
                }
            }
            catch { }
            return info;
        }

        /// <summary>Vrai si Windows attend un redémarrage pour finir des mises à jour.</summary>
        public static bool IsRebootPending()
        {
            string[] keys =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
            };
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    foreach (string path in keys)
                        using (RegistryKey k = hklm.OpenSubKey(path))
                            if (k != null) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Vérifications générales : redémarrage en attente, Windows 10, espace disque, BIOS.</summary>
        public static List<UpdateItem> Check(SystemInfo info)
        {
            var items = new List<UpdateItem>();

            if (IsRebootPending())
            {
                UpdateItem reboot = UpdateItem.Todo(
                    L.T("Un redémarrage est en attente"),
                    L.T("Des mises à jour attendent un redémarrage pour se terminer. Enregistrez votre travail avant."),
                    100, ActionKind.Restart, L.T("Redémarrer maintenant"), null);
                reboot.ShortTitle = L.T("Redémarrage en attente");
                reboot.ShortText = L.T("Demandé par une mise à jour précédente");
                reboot.ShortAction = L.T("Redémarrer");
                items.Add(reboot);
            }

            if (info.IsWindows10)
            {
                UpdateItem win10 = Windows10(Windows11Scanner.Check());
                if (win10 != null) items.Add(win10);
            }

            AddDiskSpace(items);

            string pc = info.PcName;
            if (info.BiosVersion.Length > 0 || pc != "PC")
            {
                string version = info.BiosVersion.Length > 0
                    ? L.F("Version {0}", info.BiosVersion) + (info.BiosDate.HasValue ? " (" + info.BiosDate.Value.Year + ")" : "")
                    : L.T("Version inconnue");
                string[] tool = ManufacturerTool(info.Manufacturer);
                string link = tool != null ? tool[1]
                    : pc != "PC" ? "https://www.google.com/search?q=" + Uri.EscapeDataString(pc + (L.English ? " BIOS drivers support" : " BIOS pilotes support"))
                    : null;
                UpdateItem bios = UpdateItem.Tip(tool != null ? L.F("BIOS et pilotes {0}", tool[2]) : "BIOS", version,
                                                 tool != null ? L.F("Ouvrir {0}", tool[0]) : L.T("Site du fabricant"), link);
                if (tool != null)
                    bios.Subtitle = version + ". " + L.F("{0}, l’outil officiel de {1}, met à jour le BIOS et les pilotes prévus pour votre {2}.", tool[0], tool[2], pc);
                else if (pc != "PC")
                    bios.Subtitle = version + ". " + L.F("Le site du fabricant de votre {0} propose aussi le BIOS et des pilotes prévus pour ce modèle.", pc);
                bios.ShortText = version;
                if (tool != null) bios.ShortAction = tool[0];
                items.Add(bios);
            }
            return items;
        }

        /// <summary>Windows 10 n'est plus mis à jour : passer à Windows 11 si le PC le peut. Null si on a demandé de ne plus le rappeler.</summary>
        internal static UpdateItem Windows10(Windows11Scanner.Result r)
        {
            if (r.Answer == Windows11Scanner.Answer.No && !Settings.Windows10Advice) return null;
            UpdateItem item = r.Answer == Windows11Scanner.Answer.Yes
                ? UpdateItem.Todo(L.T("Votre PC peut passer à Windows 11"),
                    L.T("C’est gratuit et vos fichiers restent en place. Windows 10 ne reçoit plus ses mises à jour de sécurité habituelles."), 95, ActionKind.Windows11, L.T("Voir"), null)
                : UpdateItem.Todo(L.T("Windows 10 n’est plus mis à jour"),
                    L.T("Il ne reçoit plus ses mises à jour de sécurité habituelles. Voyez ce que vous pouvez faire."), 95, ActionKind.Windows11, L.T("Voir"), null);
            item.ShortTitle = "Windows 10";
            item.ShortText = L.T("N’est plus mis à jour par Microsoft");
            item.ShortAction = L.T("Voir");
            return item;
        }

        /// <summary>Outil officiel du fabricant pour le BIOS et les pilotes : { nom, lien, marque }, ou null.</summary>
        internal static string[] ManufacturerTool(string manufacturer)
        {
            string m = (manufacturer ?? "").ToLowerInvariant();
            if (m.Contains("lenovo")) return new[] { "Lenovo Vantage", L.English ? "https://www.lenovo.com/gb/en/software/vantage" : "https://www.lenovo.com/fr/fr/software/vantage", "Lenovo" };
            if (m.Contains("asus")) return new[] { "MyASUS", L.English ? "https://www.asus.com/content/myasus/" : "https://www.asus.com/fr/content/myasus/", "ASUS" };
            if (m.Contains("hewlett") || m == "hp" || m.StartsWith("hp ")) return new[] { "HP Support Assistant", L.English ? "https://support.hp.com/gb-en/help/hp-support-assistant" : "https://support.hp.com/fr-fr/help/hp-support-assistant", "HP" };
            if (m.Contains("dell")) return new[] { "Dell SupportAssist", L.English ? "https://www.dell.com/en-gb/lp/supportassist" : "https://www.dell.com/fr-fr/lp/supportassist", "Dell" };
            if (m.Contains("acer")) return new[] { "Acer Care Center", L.English ? "https://www.acer.com/gb-en/support" : "https://www.acer.com/fr-fr/support", "Acer" };
            if (m.Contains("micro-star") || m.Contains("msi")) return new[] { "MSI Center", L.English ? "https://www.msi.com/Landing/MSI-Center" : "https://fr.msi.com/Landing/MSI-Center", "MSI" };
            return null;
        }

        static void AddDiskSpace(List<UpdateItem> items)
        {
            try
            {
                var drive = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
                long free = drive.AvailableFreeSpace / (1024L * 1024 * 1024);
                long total = drive.TotalSize / (1024L * 1024 * 1024);
                string text = L.F("{0} Go libres sur {1} Go", free, total);
                const string link = "ms-settings:storagesense";

                if (free < 10)
                {
                    UpdateItem full = UpdateItem.Todo(
                        L.T("Votre disque est presque plein"),
                        L.F("Il ne reste que {0} Go : les mises à jour risquent d’échouer. Scan Pilotes peut faire un peu de ménage.", free),
                        90, ActionKind.CleanDisk, L.T("Nettoyer"), link);
                    full.ShortTitle = L.T("Disque presque plein");
                    full.ShortText = text;
                    full.ShortAction = L.T("Nettoyer");
                    items.Add(full);
                }
                else
                {
                    UpdateItem disk = UpdateItem.Tip(L.T("Espace disque"), text, L.T("Nettoyer"), link);
                    disk.Action = ActionKind.CleanDisk;
                    disk.Good = L.F("{0} Go libres sur le disque", free);
                    items.Add(disk);
                }
            }
            catch { }
        }

        internal static ManagementObjectCollection Query(string wql)
        {
            return new ManagementObjectSearcher(wql).Get();
        }

        internal static string Clean(object value)
        {
            return value == null ? "" : value.ToString().Trim();
        }
    }
}
