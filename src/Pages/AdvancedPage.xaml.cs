using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Vaiven
{
    public partial class AdvancedPage : UserControl
    {
        readonly MainWindow shell = MainWindow.Shell;
        List<Check> checks;
        int days = 7;

        public AdvancedPage()
        {
            InitializeComponent();
            Store.ProfileChanged += BuildProfiles;
            History.Changed += () => { if (HistoryList.IsVisible) ShowHistory(); };
            IsVisibleChanged += (o, e) => { if (IsVisible) Refresh(); };
            Tabs.SelectionChanged += (o, e) => { if (e.Source == Tabs) Refresh(); };
            BuildProfiles();
            BarsChanged(null, null); // al cargar, el gráfico aún no existía
            WeekFilter.IsChecked = true;
        }

        void Refresh()
        {
            if (Tabs.SelectedIndex == 1) { ShowTotals(); ShowHistory(); Bars.InvalidateVisual(); }
            if (Tabs.SelectedIndex == 2) RunChecks(null, null);
            ResetProfileText.Text = "Restaurar el perfil «" + Store.Active.Name + "»";
        }

        // ---------- Perfiles ----------

        void BuildProfiles()
        {
            ProfileList.Children.Clear();
            foreach (var p in Store.Profiles) ProfileList.Children.Add(Row(p));
            var first = Store.Profiles.FirstOrDefault(p => p.Id == Store.Prefs.DefaultProfile);
            UseDefault.Content = "Usar siempre «" + (first ?? Store.Active).Name + "»";
            UseLast.IsChecked = first == null;
            UseDefault.IsChecked = first != null;
        }

        FrameworkElement Row(Profile p)
        {
            bool active = p == Store.Active;
            var s = active ? Store.Live : p.Settings;
            var name = new TextBox { Text = p.Name, Width = 260, TextAlignment = TextAlignment.Left, MaxLength = 40, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(name, "Nombre del perfil");
            var title = new TextBlock { Text = p.Name, FontSize = 17, FontFamily = (FontFamily)FindResource("Display") };
            var note = new TextBlock { Style = (Style)FindResource("Note"), Margin = new Thickness(0, 4, 0, 0), Text = Texts.Where(s) + "  ·  " + Texts.How(s) + "  ·  " + Texts.Every(s) };
            var use = new Button { Style = (Style)FindResource(active ? "Link" : "Secondary"), Content = active ? "En uso" : "Usar", IsEnabled = !active, Height = 38, MinWidth = 78 };
            AutomationProperties.SetName(use, active ? p.Name + ", en uso" : "Usar " + p.Name);
            use.Click += (o, e) => Store.Switch(p);
            var more = new Button { Style = (Style)FindResource("Link"), Content = new TextBlock { Text = "\uE712", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 16 }, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Más opciones" };
            AutomationProperties.SetName(more, "Más opciones de " + p.Name);
            bool renaming = false;
            Action done = () =>
            {
                if (!renaming) return;
                renaming = false;
                string problem = name.Text.Trim() == p.Name ? null : Store.Rename(p, name.Text);
                if (problem != null) shell.Toast(problem);
                Dispatcher.BeginInvoke(new Action(BuildProfiles));
            };
            Action rename = () => { renaming = true; title.Visibility = note.Visibility = Visibility.Collapsed; name.Visibility = Visibility.Visible; name.Focus(); name.SelectAll(); };
            name.LostKeyboardFocus += (o, e) => done();
            name.KeyDown += (o, e) => { if (e.Key == Key.Escape) name.Text = p.Name; if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; done(); } };
            more.Click += (o, e) =>
            {
                var menu = MainWindow.Menu(more);
                MainWindow.AddItem(menu, "Cambiar el nombre", () => Dispatcher.BeginInvoke(rename));
                MainWindow.AddItem(menu, "Duplicar", () => Store.Add(p.Name + " (copia)", s));
                MainWindow.AddItem(menu, "Exportar…", () => Export(p));
                MainWindow.AddItem(menu, "Usar siempre al abrir", () => { Store.Prefs.DefaultProfile = p.Id; BuildProfiles(); }, Store.Prefs.DefaultProfile == p.Id);
                if (Store.Profiles.Count > 1) MainWindow.AddItem(menu, "Eliminar", () => Remove(p));
                menu.IsOpen = true;
            };
            DockPanel.SetDock(use, Dock.Right);
            DockPanel.SetDock(more, Dock.Right);
            var card = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(22, 15, 14, 15), Margin = new Thickness(0, 0, 0, 10),
                Child = new DockPanel { Children = { more, use, new StackPanel { Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center, Children = { title, name, note } } } } };
            if (active) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            return card;
        }

        void NewClick(object sender, RoutedEventArgs e)
        {
            var menu = MainWindow.Menu((FrameworkElement)sender);
            MainWindow.AddItem(menu, "Con los valores iniciales", () => Store.Switch(Store.Add("Nuevo perfil", null)));
            MainWindow.AddItem(menu, "Copiando el actual", () => Store.Switch(Store.Add(Store.Active.Name + " (copia)", Store.Live)));
            menu.IsOpen = true;
        }

        async void Remove(Profile p)
        {
            if (!await shell.Ask("¿Eliminar «" + p.Name + "»?", "Se perderá toda su configuración. No se puede deshacer; si la quieres conservar, expórtala antes.", "Eliminar")) return;
            Store.Remove(p);
            shell.Toast("Perfil eliminado.");
        }

        const string Filter = "Perfil de Vaivén (*.vaiven)|*.vaiven";

        void Export(Profile p)
        {
            var dialog = new SaveFileDialog { Filter = Filter, FileName = string.Concat(p.Name.Split(Path.GetInvalidFileNameChars())) };
            if (dialog.ShowDialog(shell) != true) return;
            string problem = Store.Export(p, dialog.FileName);
            shell.Toast(problem == null ? "Perfil exportado." : "No se ha podido exportar. " + problem);
        }

        void ImportClick(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = Filter };
            if (dialog.ShowDialog(shell) != true) return;
            Profile added;
            string problem = Store.Import(dialog.FileName, out added);
            shell.Toast(problem ?? "«" + added.Name + "» importado. Sus clics, rueda y teclas llegan apagados.");
        }

        void LastClick(object sender, RoutedEventArgs e) { Store.Prefs.DefaultProfile = ""; }
        void DefaultClick(object sender, RoutedEventArgs e) { if (Store.Profiles.All(p => p.Id != Store.Prefs.DefaultProfile)) Store.Prefs.DefaultProfile = Store.Active.Id; }

        // ---------- Actividad ----------

        void ShowTotals()
        {
            Totals.Children.Clear();
            double active = Store.Days.Sum(d => d.Active);
            int sessions = Store.Days.Sum(d => d.Sessions);
            var last = History.Read(DateTime.MinValue, DateTime.MaxValue).FirstOrDefault(h => h.Kind == "Inicio");
            Total("Tiempo activo", Texts.Short(active));
            Total("Tiempo en pausa", Texts.Short(Store.Days.Sum(d => d.Paused)));
            Total("Movimientos", Store.Days.Sum(d => d.Moves).ToString("N0", Texts.Spanish));
            Total("Sesiones", sessions.ToString("N0", Texts.Spanish));
            Total("Media por sesión", sessions == 0 ? "—" : Texts.Short(active / sessions));
            Total("Última sesión", last == null ? "—" : Texts.When(last.Time));
        }

        void Total(string name, string value)
        {
            Totals.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(18, 13, 18, 13), Margin = new Thickness(0, 0, 12, 12),
                Child = new StackPanel { Children = { new TextBlock { Text = name, Style = (Style)FindResource("Note") }, new TextBlock { Text = value, FontSize = 21, Margin = new Thickness(0, 3, 0, 0), FontFamily = (FontFamily)FindResource("Display"), TextTrimming = TextTrimming.CharacterEllipsis } } } });
        }

        void BarsChanged(object sender, RoutedEventArgs e)
        {
            if (Bars == null) return;
            bool time = ByTime.IsChecked == true;
            BarsTitle.Text = (time ? "Tiempo activo" : "Movimientos") + ", últimos 14 días";
            Bars.Value = time ? (Func<DayStat, double>)(d => d.Active) : d => d.Moves;
            Bars.Format = time ? (Func<double, string>)Texts.Short : v => v.ToString("N0", Texts.Spanish);
            Bars.InvalidateVisual();
        }

        void DaysChanged(object sender, RoutedEventArgs e)
        {
            days = int.Parse((string)((RadioButton)sender).Tag);
            ShowHistory();
        }

        void ShowHistory()
        {
            if (HistoryList == null) return;
            var list = History.Read(DateTime.Today.AddDays(1 - days), DateTime.MaxValue);
            var view = new ListCollectionView(list);
            view.GroupDescriptions.Add(new PropertyGroupDescription("Day"));
            HistoryList.ItemsSource = view;
            NoHistory.Text = !Store.Prefs.KeepHistory ? "El historial está desactivado en Ajustes, Privacidad." : "No hay nada en este periodo. Aquí verás cuándo empieza, se pausa y para.";
            NoHistory.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            HistoryList.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        async void ClearHistory(object sender, RoutedEventArgs e)
        {
            if (!await shell.Ask("¿Limpiar el historial?", "Se borrarán todos los sucesos guardados, también los que no se ven con este filtro. Las estadísticas se conservan.", "Limpiar")) return;
            try { History.Clear(); shell.Toast("Historial borrado."); }
            catch (IOException x) { shell.Toast("No se ha podido borrar. " + x.Message); }
            ShowHistory();
        }

        // ---------- Diagnóstico ----------

        void RunChecks(object sender, RoutedEventArgs e)
        {
            checks = Diagnostics.Run(Store.Live, shell.Hotkeys, shell.Updates.Note, !shell.Updates.Failed);
            CheckList.ItemsSource = checks;
            int bad = checks.Count(c => !c.Ok);
            CheckSummary.Text = bad == 0 ? "Todo en orden" : bad == 1 ? "Hay una cosa que revisar" : "Hay " + bad + " cosas que revisar";
        }

        void ExportReport(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { Filter = "Texto (*.txt)|*.txt", FileName = "Informe de Vaivén" };
            if (dialog.ShowDialog(shell) != true) return;
            string problem = Diagnostics.Export(checks, dialog.FileName);
            shell.Toast(problem == null ? "Informe guardado." : "No se ha podido guardar. " + problem);
        }

        // ---------- Restaurar ----------

        async void ResetProfile(object sender, RoutedEventArgs e)
        {
            if (!await shell.Ask("¿Restaurar «" + Store.Active.Name + "»?", "Toda su configuración volverá a los valores iniciales. No se puede deshacer.", "Restaurar")) return;
            Store.Live.Reset();
            History.Add("Ajustes", "Perfil «" + Store.Active.Name + "» restaurado.");
            shell.Toast("Perfil restaurado.");
            BuildProfiles();
        }

        async void ResetAll(object sender, RoutedEventArgs e)
        {
            if (!await shell.Ask("¿Empezar de cero?", "Se borrarán tus " + Store.Profiles.Count + " perfiles, los recorridos propios, las estadísticas y todos los ajustes. No se puede deshacer.", "Borrar todo")) return;
            shell.Engine.Stop("Ajustes restaurados.");
            Store.Wipe();
            History.Add("Ajustes", "Todos los ajustes restaurados.");
            shell.Save();
            shell.Welcome();
        }

        void WelcomeClick(object sender, RoutedEventArgs e) { shell.Welcome(); }
    }
}
