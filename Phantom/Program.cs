using Avalonia;
using System.Diagnostics;

namespace Phantom;

class Program
{
    // Command-line args are parsed through System.CommandLine.DragonFruit via Main.
    // We stash them here so BuildAvaloniaApp/StartupHandler can pick them up once
    // the Avalonia application lifetime has started.
    public static LaunchGame LaunchGameArg { get; private set; } = LaunchGame.Auto;
    public static string GamePatchlineArg { get; private set; } = "live";
    public static string? RiotClientParamsArg { get; private set; }
    public static string? GameParamsArg { get; private set; }

    [System.STAThread]
    public static void Main(LaunchGame args = LaunchGame.Auto, string gamePatchline = "live", string? riotClientParams = null, string? gameParams = null)
    {
        // Stash parsed arguments for the Avalonia lifetime to consume.
        LaunchGameArg = args;
        GamePatchlineArg = gamePatchline;
        RiotClientParamsArg = riotClientParams;
        GameParamsArg = gameParams;

        Trace.Listeners.Add(new ConsoleTraceListener());

        // Start the Avalonia application. This runs an event loop that keeps the
        // menu bar (tray) icon alive. The actual Phantom Dancer startup logic is kicked
        // off from App.OnFrameworkInitializationCompleted.
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(System.Array.Empty<string>());
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder
            .Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
