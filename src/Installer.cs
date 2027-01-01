using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace Vaiven
{
    /// <summary>Instala y desinstala para el usuario actual. El instalador es el propio Vaiven.exe con otro nombre, así que no hay un segundo programa que mantener.</summary>
    static class Installer
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Vaiven";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly string Exe = Assembly.GetExecutingAssembly().Location;

        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Vaivén.lnk"); } }
        static string MenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Vaivén.lnk"); } }

        /// <summary>Empieza por ese nombre: el navegador puede haber añadido « (1)» al descargarlo.</summary>
        public static bool IsSetup(string path) { return Path.GetFileName(path).StartsWith("Vaiven-Instalador", StringComparison.OrdinalIgnoreCase); }
        public static bool Requested { get { return IsSetup(Exe); } }

        /// <summary>La carpeta donde ya está instalado, o null.</summary>
        public static string Installed
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    var folder = key == null ? null : key.GetValue("InstallLocation") as string;
                    return folder != null && File.Exists(Path.Combine(folder, "Vaiven.exe")) ? folder : null;
                }
            }
        }

        /// <summary>Si ya había un Vaivén suelto que arranca con Windows, se propone su carpeta para no dejar dos.</summary>
        public static string Suggested
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var exe = ExeOf(key == null ? null : key.GetValue("Vaiven") as string);
                    if (exe != null && File.Exists(exe) && string.Equals(Path.GetFileName(exe), "Vaiven.exe", StringComparison.OrdinalIgnoreCase)) return Path.GetDirectoryName(exe);
                }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Vaiven");
            }
        }

        /// <summary>El programa de una orden como "D:\Vaiven\Vaiven.exe" --inicio.</summary>
        public static string ExeOf(string command)
        {
            var parts = (command ?? "").Split('"');
            return parts.Length == 3 && parts[0] == "" && parts[1] != "" ? parts[1] : null;
        }

        /// <summary>Siempre una carpeta propia: al elegir D:\ se instala en D:\Vaiven. Devuelve null si no es una ruta completa válida.</summary>
        public static string FolderFor(string chosen)
        {
            chosen = chosen.Trim();
            try
            {
                if (!Path.IsPathRooted(chosen) || Path.GetPathRoot(chosen).Length < 3) return null; // «D:» o «\Vaiven» dependen de dónde se ejecute
                chosen = Path.GetFullPath(chosen).TrimEnd('\\');
            }
            catch (Exception e)
            {
                if (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) return null;
                throw;
            }
            if (chosen.EndsWith(":")) chosen += "\\";
            return string.Equals(Path.GetFileName(chosen), "Vaiven", StringComparison.OrdinalIgnoreCase) ? chosen : Path.Combine(chosen, "Vaiven");
        }

        static Process[] Others
        {
            get
            {
                var me = Process.GetCurrentProcess();
                return Process.GetProcessesByName("Vaiven").Where(p => p.Id != me.Id && p.SessionId == me.SessionId).ToArray();
            }
        }

        public static bool IsOpen { get { return Others.Length > 0; } }

        static void CloseOthers()
        {
            foreach (var p in Others)
                try { p.Kill(); p.WaitForExit(10000); } // los ajustes se guardan solos tras cada cambio
                catch (InvalidOperationException) { } // se ha cerrado solo
                catch (Win32Exception) { throw new IOException("Vaivén está abierto y Windows no deja cerrarlo. Ciérralo desde su icono, junto al reloj, y vuelve a intentarlo."); }
        }

        /// <summary>Devuelve el programa ya instalado.</summary>
        public static string Install(string folder, bool desktop, bool menu)
        {
            string target = Path.Combine(folder, "Vaiven.exe"), temp = target + ".nuevo.exe";
            Directory.CreateDirectory(folder);
            try
            {
                // Se copia el contenido y no el archivo: así no hereda la marca de «descargado de Internet», que haría avisar a Windows en cada arranque.
                File.WriteAllBytes(temp, File.ReadAllBytes(Exe));
                CloseOthers();
                File.Delete(target);
                File.Move(temp, target);
            }
            finally { File.Delete(temp); }

            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                // Sin DisplayVersion: Vaivén se actualiza solo y Windows enseñaría un número antiguo.
                key.SetValue("DisplayName", "Vaivén");
                key.SetValue("DisplayIcon", target);
                key.SetValue("Publisher", "pagrico");
                key.SetValue("URLInfoAbout", Updater.Releases);
                key.SetValue("InstallLocation", folder);
                key.SetValue("UninstallString", "\"" + target + "\" --desinstalar");
                key.SetValue("EstimatedSize", (int)(new FileInfo(target).Length / 1024));
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
            if (desktop) Native.Shortcut(DesktopLink, target);
            if (menu) Native.Shortcut(MenuLink, target);
            return target;
        }

        public static void Uninstall(bool data)
        {
            CloseOthers();
            if (data && Directory.Exists(Store.Folder)) Directory.Delete(Store.Folder, true);
            File.Delete(DesktopLink);
            File.Delete(MenuLink);
            File.Delete(Exe + ".anterior");
            File.Delete(Exe + ".nuevo.exe");
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (run != null && string.Equals(ExeOf(run.GetValue("Vaiven") as string), Exe, StringComparison.OrdinalIgnoreCase)) run.DeleteValue("Vaiven", false);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }

        /// <summary>Un .exe no puede borrarse mientras está abierto: lo hace Windows unos segundos después, y quita la carpeta solo si queda vacía.</summary>
        public static void RemoveSelf()
        {
            var info = new ProcessStartInfo("cmd.exe", "/d /s /c \"(for /l %i in (1,1,20) do @if exist \"%VAIVEN_EXE%\" (del /f /q \"%VAIVEN_EXE%\" & ping -n 2 127.0.0.1)) >nul 2>&1 & rmdir \"%VAIVEN_DIR%\" 2>nul\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
            };
            info.EnvironmentVariables["VAIVEN_EXE"] = Exe;
            info.EnvironmentVariables["VAIVEN_DIR"] = Path.GetDirectoryName(Exe);
            Process.Start(info);
        }
    }
}
