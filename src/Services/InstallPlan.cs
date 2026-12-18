using System;
using System.Collections.Generic;
using System.IO;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Estimation avant d'installer : taille à télécharger, durée, place sur le disque.
    /// Windows Update donne les tailles ; pour les applis (winget ne les donne pas), on compte une moyenne : d'où le « environ ».
    /// </summary>
    public class InstallPlan
    {
        const long Mo = 1024L * 1024, Go = 1024 * Mo;

        public int Count;
        public long Bytes;
        public int MinMinutes, MaxMinutes;
        /// <summary>Place libre sur le disque de Windows (-1 : inconnue) et place qu'il faut pour installer tranquillement.</summary>
        public long Free, Needed;

        /// <summary>Les très gros téléchargements (1 Go et plus), à signaler.</summary>
        public readonly List<UpdateItem> Huge = new List<UpdateItem>();

        public bool EnoughSpace { get { return Free < 0 || Free >= Needed; } }

        public static InstallPlan For(IEnumerable<UpdateItem> items, long free)
        {
            var plan = new InstallPlan { Free = free };
            double min = 0, max = 0;
            long biggest = 0;
            foreach (UpdateItem i in items)
            {
                plan.Count++;
                bool windows = i.Category == Category.Windows;
                // Les définitions de l'antivirus sont petites et rapides, contrairement aux autres mises à jour de Windows.
                bool small = IsDefender(i);
                long bytes = SizeOf(i);
                plan.Bytes += bytes;
                if (i.Bytes >= AppSizes.Huge) plan.Huge.Add(i);
                if (bytes > biggest) biggest = bytes;
                // Installation, plus le téléchargement (entre 10 Mo/s et 2 Mo/s).
                min += (windows && !small ? 4 : 0.5) + bytes / (10.0 * Mo) / 60;
                max += (windows && !small ? 10 : 1.5) + bytes / (2.0 * Mo) / 60;
            }
            plan.MinMinutes = Round(min, false);
            plan.MaxMinutes = Math.Max(plan.MinMinutes + 1, Round(max, true));
            // Ce qui reste installé (à peu près la taille téléchargée, l'ancienne version partant souvent),
            // plus la place de travail de la plus grosse, plus une marge pour que Windows respire.
            plan.Needed = plan.Bytes + biggest * 2 + 2 * Go;
            return plan;
        }

        static bool IsDefender(UpdateItem i)
        {
            return i.Category == Category.Windows && (i.Title ?? "").IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Taille du téléchargement : la vraie si on la connaît, sinon une moyenne.</summary>
        static long SizeOf(UpdateItem i)
        {
            return i.Bytes > 0 ? i.Bytes : IsDefender(i) ? 50 * Mo : i.Category == Category.Windows ? 600 * Mo : i.Category == Category.Driver ? 80 * Mo : 150 * Mo;
        }

        /// <summary>Juste avant d'installer celle-ci : le fichier, ce qu'il contient, ce qu'il installe, et 1 Go de marge.</summary>
        internal static bool Fits(UpdateItem i, long free)
        {
            return free < 0 || free >= SizeOf(i) * 3 + Go;
        }

        /// <summary>Minutes rondes : 1, 2, 3… puis de 5 en 5 à partir de 10.</summary>
        static int Round(double minutes, bool up)
        {
            double step = minutes >= 10 ? 5 : 1;
            return Math.Max(1, (int)((up ? Math.Ceiling(minutes / step) : Math.Floor(minutes / step)) * step));
        }

        /// <summary>« 7 mises à jour · environ 1,8 Go · 15 à 25 min ».</summary>
        public string Summary
        {
            get
            {
                return L.Plural(Count, "mise à jour", "mises à jour") + " · " + L.F("environ {0}", DiskCleanup.FormatSize(Bytes)) + " · " + Duration;
            }
        }

        public string Duration
        {
            get
            {
                if (MaxMinutes < 120) return L.F("{0} à {1} min", MinMinutes, MaxMinutes);
                return L.F("{0} à {1} h", Math.Max(1, MinMinutes / 60), (int)Math.Ceiling(MaxMinutes / 60.0));
            }
        }

        /// <summary>« Disque C: 120 Go libres, c'est suffisant ».</summary>
        public string DiskText
        {
            get
            {
                if (Free < 0) return "";
                return EnoughSpace ? L.F("Disque {0} {1} libres, c’est suffisant.", SystemDrive, DiskCleanup.FormatSize(Free))
                     : L.F("Disque {0} seulement {1} libres. Il en faudrait environ {2}.", SystemDrive, DiskCleanup.FormatSize(Free), DiskCleanup.FormatSize(Needed));
            }
        }

        /// <summary>« C: ».</summary>
        public static string SystemDrive
        {
            get { return (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\'); }
        }

        /// <summary>Place libre sur le disque de Windows, en octets (-1 si on ne sait pas).</summary>
        public static long FreeSpace()
        {
            try { return new DriveInfo(SystemDrive + "\\").AvailableFreeSpace; }
            catch { return -1; }
        }
    }
}
