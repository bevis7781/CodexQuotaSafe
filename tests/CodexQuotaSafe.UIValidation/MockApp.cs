using System.Windows;

namespace CodexQuotaSafe.App;

public class App : Application
{
    public bool IsShuttingDown => false;
    public void ShutdownSafely() => Shutdown();
}
