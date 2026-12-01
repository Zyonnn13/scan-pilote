using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;

namespace ScanPilotes.Services
{
    /// <summary>Petites requêtes web (site NVIDIA, versions sur GitHub).</summary>
    public static class Web
    {
        /// <summary>Active TLS 1.2, exigé par GitHub et NVIDIA.</summary>
        public static void Init()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch { }
        }

        static HttpWebRequest Create(string url, int timeoutMs)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "ScanPilotes/" + Assembly.GetExecutingAssembly().GetName().Version;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return request;
        }

        public static string Get(string url, int timeoutMs)
        {
            using (WebResponse response = Create(url, timeoutMs).GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        public static void Download(string url, string path, int timeoutMs)
        {
            using (WebResponse response = Create(url, timeoutMs).GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = File.Create(path))
                input.CopyTo(output);
        }
    }
}
