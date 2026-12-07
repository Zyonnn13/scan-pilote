using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ScanPilotes.Services
{
    /// <summary>
    /// PC géré par une entreprise ou une école : ses mises à jour sont l'affaire de son service informatique.
    /// Scan Pilotes l'analyse alors sans rien installer, sauf si l'utilisateur dit que c'est son PC personnel.
    /// Seuls des signes nets comptent (pour ne pas bloquer un PC perso à tort) :
    /// rattaché à un domaine, joint à Microsoft Entra (compte de travail), ou Windows Update géré par un serveur (WSUS).
    /// </summary>
    public static class ManagedPc
    {
        /// <summary>Avec --demo : simule un PC géré pour voir les écrans.</summary>
        public const string DemoArg = "--pc-gere";
        public static bool DemoManaged;

        public enum Signal { None, Domain, Entra, Wsus }

        static Signal? _cached;

        /// <summary>Le signe trouvé (calculé une seule fois).</summary>
        public static Signal Detected
        {
            get
            {
                if (Demo.Enabled) return DemoManaged ? Signal.Wsus : Signal.None;
                if (!_cached.HasValue)
                {
                    _cached = Detect();
                    if (_cached.Value != Signal.None) Log.Write("PC géré par une organisation : " + _cached.Value);
                }
                return _cached.Value;
            }
        }

        /// <summary>Choix « C'est mon PC personnel » reçu de l'app non administrateur (voir InstallJob).</summary>
        public static bool ClaimedPersonal;

        /// <summary>Vrai : analyser seulement, ne rien installer.</summary>
        public static bool IsManaged
        {
            get { return Detected != Signal.None && !ClaimedPersonal && !Settings.PersonalPc; }
        }

        /// <summary>Le signe, en mots simples.</summary>
        public static string Describe(Signal s)
        {
            switch (s)
            {
                case Signal.Domain: return L.T("ce PC est rattaché au réseau d’une organisation (domaine)");
                case Signal.Entra: return L.T("ce PC est relié à un compte de travail ou d’école (Microsoft Entra)");
                case Signal.Wsus: return L.T("les mises à jour Windows sont gérées par un serveur de l’organisation");
                default: return "";
            }
        }

        /// <summary>Le choix, à partir de ce qui a été lu (séparé pour les tests).</summary>
        internal static Signal Classify(bool domain, int entraJoins, int useWuServer, string wuServer)
        {
            if (domain) return Signal.Domain;
            if (entraJoins > 0) return Signal.Entra;
            if (useWuServer == 1 && !string.IsNullOrWhiteSpace(wuServer)) return Signal.Wsus;
            return Signal.None;
        }

        static Signal Detect()
        {
            bool domain = false;
            int entra = 0, useWu = 0;
            string wuServer = null;
            try { domain = IsDomainJoined(); }
            catch (Exception ex) { Log.Error("PC géré : domaine", ex); }
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    using (RegistryKey join = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo"))
                        if (join != null) entra = join.SubKeyCount;
                    using (RegistryKey wu = hklm.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"))
                        if (wu != null) wuServer = wu.GetValue("WUServer") as string;
                    using (RegistryKey au = hklm.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"))
                        if (au != null) useWu = Convert.ToInt32(au.GetValue("UseWUServer", 0));
                }
            }
            catch (Exception ex) { Log.Error("PC géré : registre", ex); }
            return Classify(domain, entra, useWu, wuServer);
        }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        static extern int NetGetJoinInformation(string server, out IntPtr name, out int status);

        [DllImport("netapi32.dll")]
        static extern int NetApiBufferFree(IntPtr buffer);

        const int NetSetupDomainName = 3;

        static bool IsDomainJoined()
        {
            IntPtr name;
            int status;
            if (NetGetJoinInformation(null, out name, out status) != 0) return false;
            if (name != IntPtr.Zero) NetApiBufferFree(name);
            return status == NetSetupDomainName;
        }
    }
}
