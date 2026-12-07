using System;
using System.Collections.Generic;
using System.Globalization;

namespace ScanPilotes.Services
{
    /// <summary>
    /// Langue de l'app : français ou anglais. Les textes sont écrits en français dans le code
    /// (L.T("…"), ou L.F("… {0} …", x) quand il y a une valeur à insérer) ; la traduction anglaise
    /// de chacun est dans Lang.En.cs. Un texte sans traduction reste en français (un test le signale).
    /// Par défaut : français si Windows est en français, anglais sinon (modifiable dans Paramètres).
    /// </summary>
    public static partial class L
    {
        public static bool English;

        /// <summary>Choisit la langue au lancement (réglage « Langue », sinon celle de Windows).</summary>
        public static void Init()
        {
            string choice = Settings.Language;
            if (choice == "fr") English = false;
            else if (choice == "en") English = true;
            else English = !IsFrench(CultureInfo.CurrentUICulture);
        }

        internal static bool IsFrench(CultureInfo culture)
        {
            return culture != null && culture.TwoLetterISOLanguageName == "fr";
        }

        /// <summary>Culture des dates et des nombres affichés.</summary>
        public static CultureInfo Culture
        {
            get { return CultureInfo.GetCultureInfo(English ? "en-GB" : "fr-FR"); }
        }

        /// <summary>Le texte dans la langue de l'app.</summary>
        public static string T(string french)
        {
            if (french == null) return null;
            if (!English) return Typography(french);
            string english;
            return En.TryGetValue(french, out english) ? english : Typography(french);
        }

        /// <summary>Le texte dans la langue de l'app, avec les valeurs insérées à la place de {0}, {1}…</summary>
        public static string F(string french, params object[] values)
        {
            return string.Format(T(french), values);
        }

        const char Nbsp = ' ';

        /// <summary>
        /// Typographie française : espace insécable avant « : ? ! ; » et à l'intérieur des guillemets « »,
        /// pour qu'ils ne se retrouvent jamais seuls en début de ligne.
        /// </summary>
        internal static string Typography(string s)
        {
            if (s.IndexOf(' ') < 0) return s;
            return s.Replace(" :", Nbsp + ":").Replace(" ?", Nbsp + "?").Replace(" !", Nbsp + "!").Replace(" ;", Nbsp + ";")
                    .Replace("« ", "«" + Nbsp).Replace(" »", Nbsp + "»");
        }

        /// <summary>« 1 mise à jour », « 3 mises à jour » (0 est au singulier en français, au pluriel en anglais).</summary>
        public static string Plural(int n, string singular, string plural)
        {
            bool many = English ? n != 1 : n > 1;
            return n + " " + T(many ? plural : singular);
        }

        /// <summary>Toutes les traductions (pour les tests).</summary>
        internal static IDictionary<string, string> Translations
        {
            get { return En; }
        }
    }
}
