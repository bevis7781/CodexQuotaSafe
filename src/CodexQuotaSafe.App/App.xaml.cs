using System.Threading;
using CodexQuotaSafe.Core;

namespace CodexQuotaSafe.App;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\CodexQuotaSafe";
    private Mutex? _singleInstanceMutex;
    private TrayIconService? _trayIcon;
    private QuotaMonitor? _monitor;

    public bool IsShuttingDown { get; private set; }

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstanceMutex = new Mutex(true, MutexName, out var ownsMutex);
        if (!ownsMutex)
        {
            Shutdown();
            return;
        }

        var settings = new SettingsStore();
        StartupShortcutService.Apply(settings.StartWithWindows);
        _monitor = new QuotaMonitor();
        var window = new MainWindow(_monitor);
        MainWindow = window;
        _trayIcon = new TrayIconService(window, _monitor, settings, ShutdownSafely);
        window.Show();
        _monitor.Start();
    }

    public void ShutdownSafely()
    {
        if (IsShuttingDown)
        {
            return;
        }

        IsShuttingDown = true;
        _trayIcon?.Dispose();
        _monitor?.Dispose();
        MainWindow?.Close();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }
}
