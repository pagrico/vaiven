using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Vaiven
{
    public class AppItem
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Title { get; set; }
        public ImageSource Icon { get; set; }

        /// <summary>Las aplicaciones con ventana, una vez cada una y por orden alfabético.</summary>
        public static List<AppItem> Open()
        {
            return Native.Windows().GroupBy(w => w.Key).Select(g => g.First()).Select(w =>
            {
                var path = Native.ExePath(w.Pid);
                string name = w.Key.Split('|').Last();
                if (path != null && !w.Key.Contains("|"))
                    try
                    {
                        var description = FileVersionInfo.GetVersionInfo(path).FileDescription;
                        if (!string.IsNullOrWhiteSpace(description)) name = description;
                    }
                    catch (FileNotFoundException) { } // se cerró o se actualizó entre medias
                return new AppItem { Key = w.Key, Name = name, Title = w.Title, Icon = Picture(path) };
            }).OrderBy(x => x.Name).ToList();
        }

        static ImageSource Picture(string path)
        {
            if (path == null) return null;
            try
            {
                using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    return Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            catch (Exception) { return null; } // sin icono la lista sigue sirviendo
        }
    }

    public partial class LocationPage : UserControl
    {
        static Settings S { get { return Store.Live; } }

        public LocationPage()
        {
            InitializeComponent();
            Map.Engine = MainWindow.Shell.Engine;
            Map.ZoneSelected += Describe;
            S.PropertyChanged += (o, e) => { if (e.PropertyName == "Place" && S.Place == Place.App) RefreshApps(); Describe(); };
            SystemEvents.DisplaySettingsChanged += (o, e) => Dispatcher.BeginInvoke(new Action(BuildScreens));
            IsVisibleChanged += (o, e) => { if (IsVisible) RefreshApps(); };
            BuildScreens();
        }

        void BuildScreens()
        {
            ScreenList.Children.Clear();
            var screens = Forms.Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                string device = screens[i].DeviceName;
                var b = screens[i].Bounds;
                var box = new CheckBox { Content = "Pantalla " + (i + 1) + (screens[i].Primary ? " (principal)" : ""), Tag = b.Width + " × " + b.Height + ", escala " + Native.ScalePercent(b) + " %", Uid = device };
                // Click no salta con los lectores de pantalla; Checked y Unchecked, siempre.
                RoutedEventHandler flip = (o, e) => { if ((box.IsChecked == true) != Chosen(device)) S.Screens = Places.Flip(S.Screens, device); };
                box.Checked += flip;
                box.Unchecked += flip;
                ScreenList.Children.Add(box);
            }
            Describe();
        }

        static bool Chosen(string device) { return S.Screens.Split('|').Contains(device); }

        void Describe()
        {
            foreach (CheckBox box in ScreenList.Children) box.IsChecked = Chosen(box.Uid);
            MapNote.Text = S.Place == Place.Zone ? "Arrastra para dibujar. Mueve la zona o cámbiala desde la esquina" : S.Place == Place.Screens ? "Pulsa las pantallas que quieras usar" : "Pulsa una pantalla para trabajar solo en ella";
            var zones = Places.Rects(S.Zones);
            var one = Map.Selected;
            RemoveZone.IsEnabled = one != null;
            ZoneNote.Text = one != null ? one.Value.Width + " × " + one.Value.Height + " px en " + one.Value.X + ", " + one.Value.Y
                : zones.Count == 0 ? "Todavía no has dibujado ninguna." : zones.Count == 1 ? "Una zona guardada." : zones.Count + " zonas guardadas.";
            int count = S.Place == Place.Zone ? zones.Count : S.Place == Place.Screens ? S.Screens.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Length : 0;
            OrderCard.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        void RefreshApps()
        {
            if (S.Place != Place.App) return;
            var items = AppItem.Open();
            if (S.AppKey != "" && items.All(x => x.Key != S.AppKey)) // la elegida sigue en la lista aunque esté cerrada
                items.Insert(0, new AppItem { Key = S.AppKey, Name = S.AppKey.Split('|').Last(), Title = "Ahora mismo está cerrada" });
            Apps.ItemsSource = items;
        }

        void AllScreensClick(object sender, RoutedEventArgs e) { S.Screens = string.Join("|", Forms.Screen.AllScreens.Select(x => x.DeviceName)); }
        void RemoveZoneClick(object sender, RoutedEventArgs e) { Map.RemoveSelected(); }
        void RefreshClick(object sender, RoutedEventArgs e) { RefreshApps(); }

        void AppPicked(object sender, SelectionChangedEventArgs e)
        {
            var item = Apps.SelectedItem as AppItem;
            if (item != null) S.AppKey = item.Key;
        }

        void DrawClick(object sender, RoutedEventArgs e)
        {
            var picker = Pick(false);
            if (picker != null) S.Zones = Places.Format(Places.Rects(S.Zones).Concat(new[] { picker.Zone }));
        }

        void PickClick(object sender, RoutedEventArgs e)
        {
            var picker = Pick(true);
            if (picker != null) S.AppKey = picker.AppKey;
            RefreshApps();
        }

        static Picker Pick(bool window)
        {
            var shell = MainWindow.Shell;
            shell.Hide();
            try { var picker = new Picker(window); return picker.ShowDialog() == true ? picker : null; }
            finally { shell.Reveal(); }
        }
    }
}
