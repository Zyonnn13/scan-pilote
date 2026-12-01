using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Outil de publication (n'est pas inclus dans l'app) :
//   Sign keygen <clé-privée.xml> <ReleaseKey.cs>   crée la paire de clés et écrit la clé publique dans le code de l'app
//   Sign sign   <clé-privée.xml> <fichier> <fichier.sig>   signe l'exe (signature RSA-SHA256 en base64)
static class Sign
{
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "keygen")
        {
            using (var rsa = new RSACryptoServiceProvider(3072))
            {
                rsa.PersistKeyInCsp = false;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
                File.WriteAllText(args[1], rsa.ToXmlString(true), Encoding.ASCII);
                string pub = rsa.ToXmlString(false);
                File.WriteAllText(args[2],
                    "namespace ScanPilotes.Services\r\n{\r\n" +
                    "    /// <summary>Clé publique qui vérifie les nouvelles versions de l'app (créée par tools\\publish.ps1).</summary>\r\n" +
                    "    static class ReleaseKey\r\n    {\r\n" +
                    "        public const string PublicKeyXml = \"" + pub + "\";\r\n" +
                    "    }\r\n}\r\n", new UTF8Encoding(true));
            }
            Console.WriteLine("Clés créées.");
            return 0;
        }
        if (args.Length == 4 && args[0] == "sign")
        {
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(File.ReadAllText(args[1]));
                byte[] sig = rsa.SignData(File.ReadAllBytes(args[2]), CryptoConfig.MapNameToOID("SHA256"));
                File.WriteAllText(args[3], Convert.ToBase64String(sig), Encoding.ASCII);
            }
            Console.WriteLine("Signé : " + args[3]);
            return 0;
        }
        Console.Error.WriteLine("Usage : Sign keygen <privée.xml> <ReleaseKey.cs> | Sign sign <privée.xml> <fichier> <fichier.sig>");
        return 2;
    }
}
