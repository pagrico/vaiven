using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Vaiven
{
    public partial class ProgramPage : UserControl
    {
        static Settings S { get { return Store.Live; } }

        public ProgramPage()
        {
            InitializeComponent();
            foreach (int preset in new[] { 30, 60, 300, 900, 3600 })
            {
                int seconds = preset;
                var button = new Button { Content = Texts.Short(seconds), Style = (Style)FindResource("Secondary"), Height = 38, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 6, 8) };
                button.Click += (o, e) => S.Interval = seconds;
                Presets.Children.Add(button);
            }
            foreach (int d in Week.Days)
            {
                int day = d;
                var radio = new RadioButton { GroupName = "day", Style = (Style)FindResource("Chip"), Content = char.ToUpper(Week.Name(day)[0]) + Week.Name(day).Substring(1, 2), Tag = day };
                AutomationProperties.SetName(radio, Week.Name(day));
                radio.Checked += (o, e) => { if (Calendar.Day != day) { Calendar.Day = day; Calendar.InvalidateVisual(); } BuildDay(); };
                DayList.Children.Add(radio);
            }
            Calendar.DayChanged += Sync;
            S.PropertyChanged += (o, e) => { if (e.PropertyName == "Week") BuildDay(); Describe(); };
            Sync();
            Describe();
        }

        void Sync() { foreach (RadioButton r in DayList.Children) if ((int)r.Tag == Calendar.Day) r.IsChecked = true; }

        void Describe()
        {
            int min, max;
            S.Range(out min, out max);
            RangeNote.Text = min == max ? "Se moverá cada " + Texts.Each(min) + "." : "Cada espera será distinta, entre " + Texts.Long(min) + " y " + Texts.Long(max) + ".";
            double minutes = Week.Parse(S.Week).Sum(p => p.To - p.From);
            TotalText.Text = minutes == 0 ? "Sin periodos: no trabajará nunca" : Texts.Short(minutes * 60) + " a la semana";
        }

        void BuildDay()
        {
            Periods.Children.Clear();
            var all = Week.Parse(S.Week);
            var mine = all.Where(p => p.Day == Calendar.Day).OrderBy(p => p.From).ToList();
            foreach (var p in mine)
            {
                var period = p;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                TextBox from = Hour(p.From, "Desde"), to = Hour(p.To > 1440 ? p.To - 1440 : p.To, "Hasta");
                KeyboardFocusChangedEventHandler done = (o, e) =>
                {
                    int a = Week.Minutes(from.Text), b = Week.Minutes(to.Text);
                    if (a < 0 || a >= 1440 || b < 0) { MainWindow.Shell.Toast("Escribe la hora como 9:00 o 18:30."); BuildDay(); return; }
                    if (b <= a) b += 1440; // termina al día siguiente
                    if (a == period.From && b == period.To) { BuildDay(); return; }
                    period.From = a;
                    period.To = b;
                    S.Week = Week.Format(all);
                };
                from.LostKeyboardFocus += done;
                to.LostKeyboardFocus += done;
                KeyEventHandler enter = (o, e) => { if (e.Key == Key.Enter) ((UIElement)o).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); };
                from.KeyDown += enter;
                to.KeyDown += enter;
                var delete = new Button { Style = (Style)FindResource("Link"), Content = "Quitar", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(delete, "Quitar el periodo de " + from.Text + " a " + to.Text);
                delete.Click += (o, e) => { all.Remove(period); S.Week = Week.Format(all); };
                row.Children.Add(from);
                row.Children.Add(new TextBlock { Text = "a", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) });
                row.Children.Add(to);
                if (p.To > 1440) row.Children.Add(new TextBlock { Text = "del día siguiente", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Style = (Style)FindResource("Note") });
                row.Children.Add(delete);
                Periods.Children.Add(row);
            }
            EmptyDay.Visibility = mine.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CopyButton.IsEnabled = ClearButton.IsEnabled = mine.Count > 0;
            Calendar.InvalidateVisual();
        }

        TextBox Hour(int minutes, string name)
        {
            var box = new TextBox { Text = Week.Clock(minutes) };
            AutomationProperties.SetName(box, name);
            return box;
        }

        void AddPeriod(object sender, RoutedEventArgs e)
        {
            var all = Week.Parse(S.Week);
            var last = all.Where(p => p.Day == Calendar.Day).OrderBy(p => p.To).LastOrDefault();
            // Detrás del último, con una hora de hueco; si no queda sitio, el día entero ya está cubierto casi del todo.
            int from = last == null ? 540 : last.To + 60;
            if (from >= 1380) { MainWindow.Shell.Toast("No queda sitio después del último periodo. Cámbialo o arrastra en el calendario."); return; }
            all.Add(new Period { Day = Calendar.Day, From = from, To = Math.Min(1440, from + (last == null ? 540 : 120)) });
            S.Week = Week.Format(all);
        }

        void CopyDay(object sender, RoutedEventArgs e)
        {
            var menu = MainWindow.Menu(CopyButton);
            MainWindow.AddItem(menu, "Toda la semana", () => Copy(Week.Days));
            MainWindow.AddItem(menu, "De lunes a viernes", () => Copy(new[] { 1, 2, 3, 4, 5 }));
            foreach (int d in Week.Days.Where(d => d != Calendar.Day)) { int day = d; MainWindow.AddItem(menu, "Solo al " + Week.Name(day), () => Copy(new[] { day })); }
            menu.IsOpen = true;
        }

        void Copy(int[] days)
        {
            var all = Week.Parse(S.Week);
            var mine = all.Where(p => p.Day == Calendar.Day).ToList();
            var rest = all.Where(p => p.Day == Calendar.Day || !days.Contains(p.Day)).ToList();
            foreach (int d in days.Where(d => d != Calendar.Day)) rest.AddRange(mine.Select(p => new Period { Day = d, From = p.From, To = p.To }));
            S.Week = Week.Format(rest);
            MainWindow.Shell.Toast("Horario copiado.");
        }

        void ClearDay(object sender, RoutedEventArgs e) { S.Week = Week.Format(Week.Parse(S.Week).Where(p => p.Day != Calendar.Day)); }
    }
}
