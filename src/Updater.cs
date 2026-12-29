using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Vaiven
{
    /// <summary>Lo que GitHub cuenta de una versión publicada.</summary>
    [DataContract]
    public class Release
    {
        [DataContract] public class Asset
        {
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "size")] public long Size;
            [DataMember(Name = "digest")] public string Digest;
        }

        [DataMember(Name = "tag_name")] public string Tag;
        [DataMember(Name = "body")] public string Body;
        [DataMember(Name = "published_at")] public string Published;
        [DataMember(Name = "assets")] public Asset[] Assets;

        public Version Version { get { return Updater.Parse("/" + Tag); } }
        public Asset Exe { get { return (Assets ?? new Asset[0]).FirstOrDefault(a => a.Name == "Vaiven.exe"); } }

        public DateTime? Date
        {
            get { DateTime d; return DateTime.TryParse(Published, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out d) ? d : (DateTime?)null; }
        }

        /// <summary>Las novedades sin las marcas de Markdown ni la línea de enlaces de GitHub.</summary>
        public string Notes
        {
            get
            {
                var lines = (Body ?? "").Replace("\r", "").Split('\n').Where(l => !l.Contains("Full Changelog"))
                    .Select(l => l.Replace("**", "").Replace("`", "").TrimStart('#').Trim()).Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? "•  " + l.Substring(2) : l);
                return string.Join("\n", lines).Trim();
            }
        }
    }

    /// <summary>Busca la última versión publicada en GitHub y sustituye el .exe por ella.</summary>
    static class Updater
    {
        public const string Releases = "https://github.com/pagrico/vaiven/releases";
        const string Api = "https://api.github.com/repos/pagrico/vaiven/releases/latest";
        static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        static readonly string New = Exe + ".nuevo.exe", Old = Exe + ".anterior";

        public static Version Current
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, v.Build); }
        }

        public static Task<Release> Latest()
        {
            return Task.Run(() =>
            {
                using (var response = Request(Api))
                using (var stream = response.GetResponseStream())
                {
                    var release = Read(stream);
                    if (release.Version == null) throw new InvalidDataException("GitHub no ha indicado la última versión.");
                    return release;
                }
            });
        }

        public static Release Read(Stream stream) { return (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream); }

        public static Version Parse(string address)
        {
            int at = (address ?? "").LastIndexOf("/v", StringComparison.Ordinal);
            Version version;
            return at >= 0 && Version.TryParse(address.Substring(at + 2), out version) ? version : null;
        }

        /// <summary>Descarga, comprueba y cambia el .exe. Si algo falla, se queda el que había.</summary>
        public static Task Install(Release release, Action<int> progress)
        {
            return Task.Run(() =>
            {
                try
                {
                    var asset = release.Exe;
                    if (asset == null || asset.Digest == null || !asset.Digest.StartsWith("sha256:")) throw new InvalidDataException("GitHub no ha dado la huella de la descarga, así que no se instala.");
                    using (var response = Request(Releases + "/download/v" + release.Version + "/Vaiven.exe"))
                    using (var from = response.GetResponseStream())
                    using (var to = File.Create(New))
                    {
                        var buffer = new byte[16384];
                        long done = 0;
                        for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
                        {
                            to.Write(buffer, 0, n);
                            done += n;
                            if (done > asset.Size) break; // más de lo anunciado: la huella ya no va a coincidir
                            progress((int)(done * 100 / asset.Size));
                        }
                    }
                    if (!string.Equals(Hash(New), asset.Digest.Substring(7), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("La descarga no coincide con la publicada. Vuelve a intentarlo.");
                    Verify(release.Version);
                    // Windows no deja borrar un .exe abierto, pero sí cambiarle el nombre.
                    File.Delete(Old);
                    File.Move(Exe, Old);
                    try { File.Move(New, Exe); }
                    catch { File.Move(Old, Exe); throw; }
                }
                finally { File.Delete(New); }
            });
        }

        public static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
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

        static HttpWebResponse Request(string address)
        {
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "Vaiven";
            request.Timeout = request.ReadWriteTimeout = 15000;
            return (HttpWebResponse)request.GetResponse();
        }

        public static string Explain(Exception e)
        {
            var web = e as WebException;
            if (web != null) return web.Response != null ? "GitHub no responde bien ahora mismo. Inténtalo más tarde." : "Comprueba tu conexión y vuelve a intentarlo.";
            if (e is UnauthorizedAccessException) return "Vaivén no puede escribir en su carpeta: muévelo a otra, por ejemplo Documentos.";
            return e.Message;
        }
    }
}
