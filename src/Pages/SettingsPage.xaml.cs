using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace Vaiven
{
    public partial class SettingsPage : UserControl
    {
        readonly MainWindow shell = MainWindow.Shell;
        readonly Dictionary<string, TextBlock> notes = new Dictionary<string, TextBlock>();

        public SettingsPage()
        {
            InitializeComponent();
            Key("Empezar o parar", "KeyToggle");
            Key("Pausar o reanudar", "KeyPause");
            Key("Probar una vez", "KeyTry");
            Key("Abrir la ventana", "KeyOpen");
            Key("Cambiar de perfil", "KeyProfile");
            shell.HotkeysChanged += ShowKeys;
            shell.Updates.Changed += ShowUpdate;
            ShowKeys();
            ShowUpdate();
        }

        void Key(string name, string property)
        {
            var box = new KeyBox { Shortcut = true };
            box.SetBinding(KeyBox.ComboProperty, new Binding(property) { Source = Store.Prefs });
            AutomationProperties.SetName(box, "Atajo para " + name.ToLower(Texts.Spanish));
            var note = new TextBlock { Style = (Style)FindResource("Note"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            note.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
            notes[name] = note;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(new TextBlock { Text = name, Width = 170, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(box);
            row.Children.Add(note);
            Keys.Children.Add(row);
        }

        void ShowKeys()
        {
            var p = Store.Prefs;
            var values = new[] { p.KeyToggle, p.KeyPause, p.KeyTry, p.KeyOpen, p.KeyProfile };
            int i = 0;
            foreach (var note in notes)
            {
                bool ok;
                int value = values[i++];
                note.Value.Text = !shell.Hotkeys.TryGetValue(note.Key, out ok) || ok ? "" : values.Count(v => v == value) > 1 ? "Ya lo usas para otra cosa." : "Otro programa ya lo usa. Elige uno distinto.";
            }
        }

        // ---------- Actualizaciones ----------

        public void ShowUpdates() { UpdateCard.BringIntoView(); }

        void ShowUpdate()
        {
            var u = shell.Updates;
            var latest = u.Latest;
            Mine.Text = Updater.Current.ToString();
            Newest.Text = latest == null ? "—" : latest.Version.ToString();
            Published.Text = latest == null || latest.Date == null ? "—" : latest.Date.Value.ToString("d MMM yyyy", Texts.Spanish);
            Size.Text = latest == null || latest.Exe == null ? "—" : (latest.Exe.Size / 1024.0).ToString("N0", Texts.Spanish) + " KB";
            Note.Text = u.Note;
            Note.SetResourceReference(TextBlock.ForegroundProperty, u.Failed ? "Warn" : "Text");
            InstallButton.Visibility = LaterButton.Visibility = u.Available ? Visibility.Visible : Visibility.Collapsed;
            InstallButton.IsEnabled = LaterButton.IsEnabled = CheckButton.IsEnabled = !u.Busy;
            Track.Visibility = u.Busy && u.Percent > 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill.Width = Track.ActualWidth * u.Percent / 100;
            NewsBox.Visibility = latest != null && latest.Notes != "" ? Visibility.Visible : Visibility.Collapsed;
            if (latest != null) { NewsTitle.Text = "Novedades de la " + latest.Version; News.Text = latest.Notes; }
        }

        async void InstallClick(object sender, RoutedEventArgs e)
        {
            if (shell.Engine.Running && !await shell.Ask("¿Actualizar ahora?", "Vaivén está en marcha. Se cerrará unos segundos y volverá a abrirse trabajando, con todos tus ajustes.", "Actualizar", "Ahora no")) return;
            await shell.Updates.Install();
        }

        async void CheckClick(object sender, RoutedEventArgs e) { await shell.Updates.Check(true); }
        void LaterClick(object sender, RoutedEventArgs e) { shell.Updates.Later(); }
        void WebClick(object sender, RoutedEventArgs e) { Process.Start(Updater.Releases); }

        void FolderClick(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(Store.Folder);
            Process.Start("explorer.exe", "\"" + Store.Folder + "\"");
        }
    }
}
