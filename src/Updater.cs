using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;

namespace Vaiven
{
    /// <summary>Busca la última versión publicada en GitHub y sustituye el .exe por ella.</summary>
    static class Updater
    {
        public const string Releases = "https://github.com/pagrico/vaiven/releases";
        static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        static readonly string New = Exe + ".nuevo.exe", Old = Exe + ".anterior";

        public static Version Current
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, v.Build); }
        }

        /// <summary>«/latest» redirige a «/tag/v1.2.3»: basta con leer a dónde.</summary>
        public static Task<Version> Latest()
        {
            return Task.Run(() =>
            {
                using (var response = Request(Releases + "/latest", false))
                {
                    var version = Parse(response.Headers["Location"]);
                    if (version == null) throw new InvalidDataException("GitHub no ha indicado la última versión.");
                    return version;
                }
            });
        }

        public static Version Parse(string address)
        {
            int at = (address ?? "").LastIndexOf("/v", StringComparison.Ordinal);
            Version version;
            return at >= 0 && Version.TryParse(address.Substring(at + 2), out version) ? version : null;
        }

        public static Task Install(Version version)
        {
            return Task.Run(() =>
            {
                try
                {
                    using (var response = Request(Releases + "/download/v" + version + "/Vaiven.exe", true))
                    using (var from = response.GetResponseStream())
                    using (var to = File.Create(New)) from.CopyTo(to);
                    Verify(version);
                    // Windows no deja borrar un .exe abierto, pero sí cambiarle el nombre.
                    File.Delete(Old);
                    File.Move(Exe, Old);
                    try { File.Move(New, Exe); }
                    catch { File.Move(Old, Exe); throw; }
                }
                finally { File.Delete(New); }
            });
        }

        static void Verify(Version version)
        {
            var found = Parse("/v" + FileVersionInfo.GetVersionInfo(New).FileVersion);
            if (found == null || found.Major != version.Major || found.Minor != version.Minor || found.Build != version.Build)
                throw new InvalidDataException("La descarga no es la versión esperada.");
            using (var check = Process.Start(new ProcessStartInfo(New, "--comprobar") { UseShellExecute = false }))
            {
                if (!check.WaitForExit(20000)) { check.Kill(); check.WaitForExit(); throw new InvalidDataException("La descarga no responde."); }
                if (check.ExitCode != 0) throw new InvalidDataException("La descarga está dañada.");
            }
        }

        public static void CleanUp()
        {
            try { File.Delete(Old); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { } // aún se está cerrando: se borrará la próxima vez
        }

        static HttpWebResponse Request(string address, bool follow)
        {
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "Vaiven";
            request.AllowAutoRedirect = follow;
            request.Timeout = request.ReadWriteTimeout = 15000;
            return (HttpWebResponse)request.GetResponse();
        }
    }
}
