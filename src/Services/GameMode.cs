using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Mode jeu : pendant un jeu, une vidéo ou une présentation en plein écran, Scan Pilotes attend
    /// avant d'installer (mode automatique) ou d'afficher une notification (rappel).
    /// </summary>
    public static class GameMode
    {
        [DllImport("shell32.dll")]
        static extern int SHQueryUserNotificationState(out int state);

        const int Busy = 2, Direct3DFullScreen = 3, Presentation = 4;

        /// <summary>Vrai si une appli est en plein écran (et que le réglage est activé).</summary>
        public static bool IsBusy()
        {
            if (!Settings.GameMode) return false;
            try
            {
                int state;
                return SHQueryUserNotificationState(out state) == 0 && IsBusyState(state);
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsBusyState(int state)
        {
            return state == Busy || state == Direct3DFullScreen || state == Presentation;
        }

        /// <summary>
        /// Attend la fin du plein écran (en vérifiant toutes les 5 minutes), au plus « max ».
        /// Vrai si on peut y aller, faux si c'est toujours occupé à la fin.
        /// </summary>
        public static bool WaitUntilFree(TimeSpan max, string what)
        {
            if (!IsBusy()) return true;
            Log.Write("Mode jeu : une appli est en plein écran, " + what + " attend");
            DateTime end = DateTime.UtcNow + max;
            while (DateTime.UtcNow < end)
            {
                Thread.Sleep(TimeSpan.FromMinutes(5));
                if (!IsBusy())
                {
                    Log.Write("Mode jeu : plein écran terminé, " + what + " reprend");
                    return true;
                }
            }
            Log.Write("Mode jeu : toujours en plein écran, " + what + " est remis à plus tard");
            return false;
        }
    }
}
