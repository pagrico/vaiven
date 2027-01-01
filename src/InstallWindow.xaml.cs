using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Vaiven
{
    /// <summary>La única ventana del instalador y del desinstalador.</summary>
    public partial class InstallWindow : Window
    {
        readonly bool removing;
        bool removed;

        public InstallWindow(bool removing)
        {
            this.removing = removing;
            Theme.Apply(Store.Prefs);
            InitializeComponent();
            // WPF coge el tamaño más pequeño del .ico, que aquí se vería borroso.
            Logo.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/vaiven.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderBy(f => f.PixelWidth).Last();
            string open = Installer.IsOpen ? "Vaivén está abierto: se cerrará para continuar. " : "";
            if (removing)
            {
                Title = Head.Text = "Desinstalar Vaivén";
                Sub.Text = "Se quitará de este equipo, con sus accesos directos.";
                InstallCard.Visibility = Visibility.Collapsed;
                RemoveCard.Visibility = Visibility.Visible;
                Info.Text = open;
                Go.Content = "Desinstalar";
            }
            else
            {
                string installed = Installer.Installed;
                Title = Head.Text = installed == null ? "Instalar Vaivén" : "Actualizar Vaivén";
                Sub.Text = "Versión " + Updater.Current;
                Folder.Text = installed ?? Installer.Suggested;
                Folder.IsEnabled = Browse.IsEnabled = installed == null; // cambiarla dejaría dos copias
                Info.Text = open + "Se instala solo para tu usuario, sin permisos de administrador. Si ya usabas Vaivén, tus ajustes se conservan.";
                Go.Content = installed == null ? "Instalar" : "Actualizar";
            }
            if (Info.Text == "") Info.Visibility = Visibility.Collapsed;
            Loaded += (o, e) => Go.Focus();
            Closed += (o, e) => { if (removed) Installer.RemoveSelf(); Application.Current.Shutdown(); };
        }

        void CloseClick(object sender, RoutedEventArgs e) { Close(); }

        void BrowseClick(object sender, RoutedEventArgs e)
        {
            using (var dialog = new Forms.FolderBrowserDialog { Description = "Elige dónde instalar Vaivén", SelectedPath = Path.GetDirectoryName(Installer.FolderFor(Folder.Text) ?? Installer.Suggested) })
                if (dialog.ShowDialog() == Forms.DialogResult.OK) Folder.Text = Installer.FolderFor(dialog.SelectedPath);
        }

        void GoClick(object sender, RoutedEventArgs e)
        {
            if (removed) { Close(); return; }
            Problem.Visibility = Visibility.Collapsed;
            try
            {
                if (removing)
                {
                    Installer.Uninstall(Data.IsChecked == true);
                    removed = true;
                    Head.Text = "Vaivén se ha desinstalado";
                    Sub.Text = Data.IsChecked == true ? "También se han borrado tus ajustes." : "Tus ajustes siguen guardados por si vuelves.";
                    RemoveCard.Visibility = Info.Visibility = Cancel.Visibility = Visibility.Collapsed;
                    Go.Content = "Cerrar";
                    return;
                }
                string folder = Installer.Installed ?? Installer.FolderFor(Folder.Text);
                if (folder == null) { Fail("Escribe una carpeta completa, por ejemplo D:\\Vaiven."); return; }
                Process.Start(Installer.Install(folder, Desk.IsChecked == true, Menu.IsChecked == true));
                Close();
            }
            catch (UnauthorizedAccessException) { Fail(removing ? "Windows no deja borrar alguno de los archivos de Vaivén." : "Windows no deja escribir en esa carpeta. Elige otra."); }
            catch (SecurityException x) { Fail(x.Message); }
            catch (IOException x) { Fail(x.Message); }
            catch (ExternalException x) { Fail(x.Message); }
        }

        void Fail(string text)
        {
            Problem.Text = text;
            Problem.Visibility = Visibility.Visible;
        }
    }
}
