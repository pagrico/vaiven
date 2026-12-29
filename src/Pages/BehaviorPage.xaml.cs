using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Vaiven
{
    public partial class BehaviorPage : UserControl
    {
        static Settings S { get { return Store.Live; } }

        public BehaviorPage()
        {
            InitializeComponent();
            foreach (int wait in new[] { 5, 15, 30, 60, 300 })
            {
                int seconds = wait;
                var button = new Button { Content = Texts.Short(seconds), Style = (Style)FindResource("Secondary"), Height = 38, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 6, 8) };
                button.Click += (o, e) => S.YieldSeconds = seconds;
                Waits.Children.Add(button);
            }
            AnyOpen.Checked += (o, e) => S.PauseAppsFront = false;
            S.PropertyChanged += (o, e) => { if (e.PropertyName.StartsWith("PauseApps")) BuildApps(); };
            IsVisibleChanged += (o, e) => { if (IsVisible) PowerNote.Text = Diagnostics.Power(); };
            Microsoft.Win32.SystemEvents.PowerModeChanged += (o, e) => Dispatcher.BeginInvoke(new Action(() => PowerNote.Text = Diagnostics.Power()));
            BuildApps();
        }

        void BuildApps()
        {
            AnyOpen.IsChecked = !S.PauseAppsFront;
            AppChips.Children.Clear();
            foreach (var app in S.PauseApps.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string key = app;
                var chip = new Button { Content = key + "   ✕", Style = (Style)FindResource("Secondary"), Height = 36, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 8, 8), ToolTip = "Quitar de la lista" };
                AutomationProperties.SetName(chip, "Quitar " + key);
                chip.Click += (o, e) => S.PauseApps = Places.Flip(S.PauseApps, key);
                AppChips.Children.Add(chip);
            }
            var add = new Button { Content = "Añadir aplicación…", Style = (Style)FindResource("Link"), Margin = new Thickness(0, 0, 0, 8) };
            add.Click += (o, e) =>
            {
                var menu = MainWindow.Menu(add);
                foreach (var item in AppItem.Open().Where(a => !a.Key.Contains("|") && !S.PauseApps.Split('|').Contains(a.Key)))
                {
                    string key = item.Key;
                    MainWindow.AddItem(menu, item.Name, () => S.PauseApps = Places.Flip(S.PauseApps, key));
                }
                if (menu.Items.Count == 0) MainWindow.AddItem(menu, "No hay más aplicaciones abiertas", () => { });
                menu.IsOpen = true;
            };
            AppChips.Children.Add(add);
        }
    }
}
