using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;

namespace Vaiven
{
    public partial class App : Application
    {
        Mutex mutex;
        string data = "";
        /// <summary>Si no es null, al cerrarse se vuelve a abrir con estos argumentos.</summary>
        public string RestartArgs;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var args = e.Args;
            if (args.Contains("--comprobar")) { Shutdown(SelfCheck.Run()); return; }

            bool removing = args.Contains("--desinstalar");
            if (removing || Installer.Requested) { new InstallWindow(removing).Show(); return; }

            // --datos <carpeta>: una copia independiente, con sus propios ajustes.
            string id = "";
            int at = Array.IndexOf(args, "--datos");
            if (at >= 0 && at + 1 < args.Length)
            {
                Store.Folder = Path.GetFullPath(args[at + 1]);
                Store.Isolated = true;
                data = "--datos \"" + Store.Folder + "\" ";
                id = "." + Store.Folder.ToLowerInvariant().Replace('\\', '/');
            }

            bool first;
            mutex = new Mutex(true, "Vaiven.Unico" + id, out first);
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Vaiven.Mostrar" + id);
            if (!first) { show.Set(); Shutdown(); return; } // ya está abierta: se enseña esa

            DispatcherUnhandledException += (o, x) =>
            {
                // Un fallo en la interfaz no debe parar el trabajo; queda apuntado para el informe técnico.
                History.Add("Error", x.Exception.GetType().Name + ": " + x.Exception.Message + " " + (x.Exception.StackTrace ?? "").Split('\n')[0].Trim());
                x.Handled = Vaiven.MainWindow.Shell != null && Vaiven.MainWindow.Shell.IsLoaded;
            };
            Store.Load();
            var window = new MainWindow();
            ThreadPool.RegisterWaitForSingleObject(show, (o, t) => Dispatcher.BeginInvoke(new Action(window.Reveal)), null, -1, false);
            var kind = args.Contains("--bandeja") ? StartKind.Tray : args.Contains("--inicio") ? Store.Prefs.StartKind : StartKind.Window;
            if (kind == StartKind.Window) window.Reveal();
            if (kind == StartKind.Minimized) { window.WindowState = WindowState.Minimized; window.Show(); }
            if (args.Contains("--en-marcha")) window.Engine.Start();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            base.OnExit(e);
            if (RestartArgs == null) return;
            mutex.Dispose(); // para que la nueva no crea que ya hay una abierta
            Process.Start(Assembly.GetExecutingAssembly().Location, data + RestartArgs);
        }
    }
}
