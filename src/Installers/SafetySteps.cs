using System;
using System.Linq;
using System.Management;
using ScanPilotes.Services;

namespace ScanPilotes.Installers
{
    /// <summary>
    /// Étapes en plus de l'installation (avec les droits administrateur) :
    /// un point de restauration avant de commencer, et la mise à jour des applis du Microsoft Store à la fin.
    /// </summary>
    public static class SafetySteps
    {
        /// <summary>
        /// Crée un point de restauration Windows. Renvoie le texte à afficher ; ok = faux seulement en cas d'échec réel.
        /// Windows n'en crée qu'un par 24 h : dans ce cas le plus récent sert.
        /// </summary>
        public static string CreateRestorePoint(out bool ok)
        {
            ok = true;
            try
            {
                DateTime? before = LatestRestorePoint();
                var cls = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null);
                ManagementBaseObject args = cls.GetMethodParameters("CreateRestorePoint");
                args["Description"] = L.T("Scan Pilotes – avant les mises à jour");
                args["RestorePointType"] = 0;     // APPLICATION_INSTALL
                args["EventType"] = 100;          // BEGIN_SYSTEM_CHANGE
                ManagementBaseObject result = cls.InvokeMethod("CreateRestorePoint", args, null);
                uint code = Convert.ToUInt32(result["ReturnValue"]);
                Log.Write("Point de restauration : code " + code);
                if (code != 0)
                {
                    ok = false;
                    return code == 1058
                        ? L.T("Impossible : la protection du système est désactivée sur ce PC.")
                        : L.F("Impossible de le créer (code {0}).", code);
                }
                DateTime? after = LatestRestorePoint();
                Settings.LastRestorePoint = after ?? DateTime.Now;
                if (after.HasValue && (!before.HasValue || after.Value > before.Value)) return L.T("Créé");
                if (after.HasValue) return L.F("Un point de restauration récent existe déjà ({0})", After(after.Value));
                return L.T("Créé");
            }
            catch (Exception ex)
            {
                Log.Error("point de restauration", ex);
                ok = false;
                return L.T("Impossible de le créer : la protection du système est peut-être désactivée.");
            }
        }

        static string After(DateTime d)
        {
            int hours = (int)(DateTime.Now - d).TotalHours;
            return hours < 1 ? L.T("il y a moins d’une heure") : L.F("il y a {0} h", hours);
        }

        static DateTime? LatestRestorePoint()
        {
            try
            {
                var searcher = new ManagementObjectSearcher(@"root\default", "SELECT CreationTime FROM SystemRestore");
                DateTime? best = null;
                foreach (ManagementBaseObject o in searcher.Get())
                {
                    DateTime d = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["CreationTime"]));
                    if (!best.HasValue || d > best.Value) best = d;
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Demande au Microsoft Store de mettre à jour ses applis (il le fait ensuite en arrière-plan).</summary>
        public static string UpdateStoreApps(out bool ok)
        {
            try
            {
                var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2\mdm\dmmap"),
                    new ObjectQuery("SELECT * FROM MDM_EnterpriseModernAppManagement_AppManagement01"));
                int count = 0;
                foreach (ManagementObject o in searcher.Get().Cast<ManagementObject>())
                {
                    o.InvokeMethod("UpdateScanMethod", null);
                    count++;
                }
                Log.Write("Microsoft Store : recherche de mises à jour demandée (" + count + ")");
                ok = count > 0;
                return ok ? L.T("Le Store les met à jour en arrière-plan") : L.T("À faire depuis le Microsoft Store (Bibliothèque)");
            }
            catch (Exception ex)
            {
                Log.Error("mise à jour des applis du Store", ex);
                ok = false;
                return L.T("À faire depuis le Microsoft Store (Bibliothèque → Obtenir les mises à jour)");
            }
        }
    }
}
