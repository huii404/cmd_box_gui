using System.Windows;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnExit(ExitEventArgs e)
        {
            TelemetryDbService.FlushAsync().GetAwaiter().GetResult();
            base.OnExit(e);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ThemeService.Initialize();
        }
    }
}
