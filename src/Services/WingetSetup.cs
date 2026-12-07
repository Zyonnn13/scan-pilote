using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using ScanPilotes.Scanners;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Installe winget (« Programme d'installation d'application » de Microsoft) quand il manque.
    /// 1. Souvent il est présent mais pas activé pour ce compte : on le réactive.
    /// 2. Sinon on l'installe depuis l'adresse officielle de Microsoft (aka.ms/getwinget).
    /// Si rien ne marche, l'appelant ouvre la page du Microsoft Store.
    /// </summary>
    public static class WingetSetup
    {
        public const string StoreLink = "ms-windows-store://pdp/?productid=9NBLGGH4NNS1";
        const string Family = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";

        public static bool TryInstall(Action<string> status)
        {
            if (IsAvailable()) return true;

            status(L.T("Activation de l’outil…"));
            RunPowerShell("Add-AppxPackage -RegisterByFamilyName -MainPackage " + Family, TimeSpan.FromMinutes(2));
            if (IsAvailable()) { Log.Write("winget : réactivé"); return true; }

            status(L.T("Téléchargement de l’outil depuis Microsoft…"));
            RunPowerShell("$ProgressPreference='SilentlyContinue'; Add-AppxPackage -Path 'https://aka.ms/getwinget'", TimeSpan.FromMinutes(6));
            if (IsAvailable()) { Log.Write("winget : installé depuis aka.ms/getwinget"); return true; }

            Log.Write("winget : installation automatique impossible");
            return false;
        }

        static bool IsAvailable()
        {
            try
            {
                WingetResult r = Winget.Run("--version", TimeSpan.FromSeconds(30));
                return !r.TimedOut && r.ExitCode == 0;
            }
            catch (WingetMissingException)
            {
                return false;
            }
            catch (Exception ex)
            {
                Log.Error("winget --version", ex);
                return false;
            }
        }

        static void RunPowerShell(string script, TimeSpan timeout)
        {
            try
            {
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string err = "";
                    var reader = new System.Threading.Thread(() => { try { err = p.StandardError.ReadToEnd(); } catch { } });
                    reader.IsBackground = true;
                    reader.Start();
                    if (!p.WaitForExit((int)timeout.TotalMilliseconds))
                    {
                        try { p.Kill(); } catch { }
                        Log.Write("winget : délai dépassé pour « " + script + " »");
                        return;
                    }
                    reader.Join(3000);
                    if (p.ExitCode != 0 || err.Trim().Length > 0)
                        Log.Write("winget : « " + script + " » → code " + p.ExitCode + " " + err.Trim().Replace("\r", " ").Replace("\n", " "));
                }
            }
            catch (Exception ex)
            {
                Log.Error("PowerShell", ex);
            }
        }
    }
}
