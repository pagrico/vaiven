using System;
using System.Threading.Tasks;
using System.Windows;

namespace Vaiven
{
    /// <summary>En qué punto está la actualización. La página de Ajustes lo enseña y la ventana avisa.</summary>
    public class UpdateState
    {
        readonly MainWindow window;
        public Release Latest { get; private set; }
        public string Note { get; private set; }
        public bool Failed { get; private set; }
        public bool Busy { get; private set; }
        public int Percent { get; private set; }
        public event Action Changed;

        public UpdateState(MainWindow owner)
        {
            window = owner;
            Note = "Todavía no se ha buscado ninguna versión nueva.";
        }

        public bool Available { get { return Latest != null && Latest.Version > Updater.Current; } }

        void Notify(string note)
        {
            if (note != null) Note = note;
            window.ShowBadge(Available && DateTime.UtcNow > Store.Prefs.RemindAfter ? "Actualizar a la " + Latest.Version : null);
            if (Changed != null) Changed();
        }

        /// <summary>Al abrir y una vez al día, si está permitido.</summary>
        public async void Watch()
        {
            await Task.Delay(3000);
            Updater.CleanUp();
            while (true)
            {
                if (Store.Prefs.CheckUpdates) await Check(false);
                // Instalarla sin preguntar solo si se ha elegido así y no interrumpe nada.
                if (Available && Store.Prefs.AutoUpdate && !window.Engine.Running && !window.IsVisible) await Install();
                await Task.Delay(TimeSpan.FromHours(24));
            }
        }

        public async Task Check(bool asked)
        {
            if (Busy) return;
            Busy = true;
            Failed = false;
            if (asked) { Store.Prefs.RemindAfter = DateTime.MinValue; Notify("Buscando la última versión…"); }
            try
            {
                Latest = await Updater.Latest();
                Busy = false;
                Notify(Available ? "Hay una versión nueva: la " + Latest.Version + "." : "Tienes la versión más reciente.");
            }
            catch (Exception e)
            {
                Busy = false;
                Failed = true;
                if (asked) History.Add("Error", "Actualización: " + Updater.Explain(e));
                Notify("No se ha podido buscar. " + Updater.Explain(e));
            }
        }

        public void Later()
        {
            Store.Prefs.RemindAfter = DateTime.UtcNow.AddDays(3);
            Notify(null);
            window.Toast("Te lo recordaré dentro de tres días.");
        }

        public async Task Install()
        {
            if (Busy || !Available) return;
            Busy = true;
            Failed = false;
            Percent = 0;
            Notify("Descargando la versión " + Latest.Version + "…");
            try
            {
                await Updater.Install(Latest, p => window.Dispatcher.BeginInvoke(new Action(() => { if (p != Percent) { Percent = p; Notify(null); } })));
                History.Add("Actualización", "De la " + Updater.Current + " a la " + Latest.Version + ".");
                ((App)Application.Current).RestartArgs = (window.IsVisible ? "" : "--bandeja ") + (window.Engine.Running ? "--en-marcha" : "");
                window.Quit(false);
            }
            catch (Exception e) // pase lo que pase, la versión actual sigue funcionando
            {
                Busy = false;
                Failed = true;
                History.Add("Error", "Actualización: " + Updater.Explain(e));
                Notify("No se ha podido actualizar; sigues con la " + Updater.Current + ". " + Updater.Explain(e));
            }
        }
    }
}
