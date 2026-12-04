using System.Windows.Forms;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Batterie d'un portable : une coupure en pleine mise à jour de Windows peut l'abîmer,
    /// donc on n'installe pas quand la batterie est trop faible et que le chargeur n'est pas branché.
    /// </summary>
    public static class Power
    {
        /// <summary>En dessous : on prévient avant d'installer (et le mode « tout seul » n'installe pas).</summary>
        public const int WarnPercent = 40;
        /// <summary>En dessous : on arrête d'installer, même en cours de route.</summary>
        public const int StopPercent = 15;

        /// <summary>Pourcentage de batterie si le PC est sur batterie, sinon null (secteur, PC fixe, inconnu).</summary>
        public static int? OnBattery()
        {
            if (Demo.Enabled) return null;
            try
            {
                PowerStatus s = SystemInformation.PowerStatus;
                if (s.PowerLineStatus != PowerLineStatus.Offline) return null;
                if ((s.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0) return null;
                float p = s.BatteryLifePercent;
                if (p < 0 || p > 1) return null;
                return (int)System.Math.Round(p * 100);
            }
            catch
            {
                return null;
            }
        }

        public static bool IsLow(int threshold)
        {
            int? p = OnBattery();
            return p.HasValue && p.Value < threshold;
        }
    }
}
