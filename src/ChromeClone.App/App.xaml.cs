using System.Threading;
using System.Windows;

namespace ChromeClone.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = "Local\\ChromeClone-SingleInstance-M0";
    private Mutex? _singleInstanceMutex;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Single-instance guard (plan §4.1 App layer: lifecycle / single instance).
        _singleInstanceMutex = new Mutex(initiallyOwned: true, name: SingleInstanceMutexName,
            createdNew: out bool isFirstInstance);

        if (!isFirstInstance)
        {
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
    }
}
