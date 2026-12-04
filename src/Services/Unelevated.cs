using System;
using System.Runtime.InteropServices;
using System.Text;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Lance un programme SANS les droits administrateur depuis l'app (qui, elle, les a),
    /// en empruntant le jeton de l'Explorateur Windows. Sert aux applis installées « pour l'utilisateur
    /// seulement » (Spotify, Discord…), qui refusent de se mettre à jour en administrateur.
    /// </summary>
    public static class Unelevated
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool DuplicateTokenEx(IntPtr existing, uint access, IntPtr attributes, int impersonationLevel,
                                            int tokenType, out IntPtr newToken);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags, string applicationName,
                                                   StringBuilder commandLine, uint creationFlags, IntPtr environment,
                                                   string currentDirectory, ref StartupInfo startupInfo,
                                                   out ProcessInformation processInformation);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

        [DllImport("kernel32.dll")]
        static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct StartupInfo
        {
            public int cb;
            public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInformation
        {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        const uint ProcessQueryInformation = 0x0400;
        const uint TokenDuplicate = 0x0002;
        const uint TokenForNewProcess = 0x0001 | 0x0002 | 0x0008 | 0x0080 | 0x0100;
        const uint CreateNoWindow = 0x08000000;

        /// <summary>
        /// Lance la ligne de commande sans droits administrateur et attend la fin.
        /// Renvoie le code de sortie, ou null si le lancement est impossible ou trop long.
        /// Si « kill » est faux, un programme trop long n'est pas arrêté (il continue en arrière-plan).
        /// </summary>
        public static int? Run(string commandLine, TimeSpan timeout, out bool timedOut, bool kill = true)
        {
            timedOut = false;
            IntPtr shell = GetShellWindow();
            if (shell == IntPtr.Zero) return null;
            uint pid;
            GetWindowThreadProcessId(shell, out pid);
            if (pid == 0) return null;

            IntPtr process = OpenProcess(ProcessQueryInformation, false, pid);
            if (process == IntPtr.Zero) return null;
            IntPtr token = IntPtr.Zero, primary = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(process, TokenDuplicate, out token)) return null;
                if (!DuplicateTokenEx(token, TokenForNewProcess, IntPtr.Zero, 2, 1, out primary)) return null;

                var si = new StartupInfo();
                si.cb = Marshal.SizeOf(typeof(StartupInfo));
                ProcessInformation pi;
                if (!CreateProcessWithTokenW(primary, 0, null, new StringBuilder(commandLine), CreateNoWindow,
                                             IntPtr.Zero, null, ref si, out pi))
                {
                    Log.Write("Lancement sans droits admin impossible (erreur " + Marshal.GetLastWin32Error() + ")");
                    return null;
                }
                try
                {
                    uint ms = (uint)Math.Min(timeout.TotalMilliseconds, uint.MaxValue - 1);
                    if (WaitForSingleObject(pi.hProcess, ms) != 0)
                    {
                        timedOut = true;
                        if (kill) TerminateProcess(pi.hProcess, 1);
                        return null;
                    }
                    uint code;
                    GetExitCodeProcess(pi.hProcess, out code);
                    return unchecked((int)code);
                }
                finally
                {
                    CloseHandle(pi.hThread);
                    CloseHandle(pi.hProcess);
                }
            }
            finally
            {
                if (primary != IntPtr.Zero) CloseHandle(primary);
                if (token != IntPtr.Zero) CloseHandle(token);
                CloseHandle(process);
            }
        }
    }
}
