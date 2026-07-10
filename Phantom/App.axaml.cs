using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Phantom;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // We are a menu-bar-only application: there is no main window and the
            // app should keep running as long as the tray icon is alive.
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;

            // Kick off the Phantom Dancer startup flow (proxy, Riot Client launch, tray).
            _ = StartupHandler.RunAsync(
                Program.LaunchGameArg,
                Program.GamePatchlineArg,
                Program.RiotClientParamsArg,
                Program.GameParamsArg);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
