using System;
using System.IO;
using System.Text;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Journal de l'app (%LOCALAPPDATA%\ScanPilotes\journal.txt) : analyses, installations, erreurs.
    /// Sa fin est ajoutée au rapport, pour pouvoir dépanner à distance.
    /// </summary>
    public static class Log
    {
        static readonly object Lock = new object();
        const long MaxSize = 512 * 1024;

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanPilotes"); }
        }

        /// <summary>Tests automatiques : rien n'est écrit (le vrai journal sert à dépanner).</summary>
        public static bool Disabled;

        /// <summary>Le mode démo écrit à part, pour ne pas mélanger de fausses installations au vrai journal.</summary>
        public static string FilePath
        {
            get { return Path.Combine(Folder, Demo.Enabled ? "journal-demo.txt" : "journal.txt"); }
        }

        public static void Write(string message)
        {
            if (Disabled) return;
            try
            {
                lock (Lock)
                {
                    Directory.CreateDirectory(Folder);
                    var info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > MaxSize)
                    {
                        string old = FilePath + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(FilePath, old);
                    }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                                       Encoding.UTF8);
                }
            }
            catch
            {
                // Le journal ne doit jamais faire planter l'app.
            }
        }

        public static void Error(string context, Exception ex)
        {
            Write("ERREUR " + context + " : " + ex.GetType().Name + " : " + ex.Message);
        }

        /// <summary>Les derniers caractères du journal.</summary>
        public static string Tail(int maxChars)
        {
            try
            {
                lock (Lock)
                {
                    if (!File.Exists(FilePath)) return "";
                    string text = File.ReadAllText(FilePath, Encoding.UTF8);
                    return text.Length > maxChars ? text.Substring(text.Length - maxChars) : text;
                }
            }
            catch
            {
                return "";
            }
        }
    }
}
