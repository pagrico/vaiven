using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;

namespace Vaiven
{
    public partial class App : Application
    {
        Mutex mutex;
        /// <summary>Si no es null, al cerrarse se vuelve a abrir con estos argumentos.</summary>
        public string RestartArgs;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (e.Args.Contains("--comprobar")) { Shutdown(SelfCheck.Run()); return; }

            bool first;
            mutex = new Mutex(true, "Vaiven.Unico", out first);
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Vaiven.Mostrar");
            if (!first) { show.Set(); Shutdown(); return; } // ya está abierta: se enseña esa

            var window = new MainWindow(Settings.Load());
            ThreadPool.RegisterWaitForSingleObject(show, (o, t) => Dispatcher.BeginInvoke(new Action(window.Reveal)), null, -1, false);
            if (!e.Args.Contains("--bandeja")) window.Reveal();
            if (e.Args.Contains("--en-marcha")) window.StartMoving();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            base.OnExit(e);
            if (RestartArgs == null) return;
            mutex.Dispose(); // para que la nueva no crea que ya hay una abierta
            Process.Start(Assembly.GetExecutingAssembly().Location, RestartArgs);
        }
    }
}
