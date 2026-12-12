using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Phantom;

internal static class StartupHandler
{
    public static string DeceiveTitle => Branding.AppName + " " + Utils.DeceiveVersion;

    // Arguments are parsed through System.CommandLine.DragonFruit.
    /// <param name="game">The game to be launched, or automatically determined if not passed.</param>
    /// <param name="gamePatchline">The patchline to be used for launching the game.</param>
    /// <param name="riotClientParams">Any extra parameters to be passed to the Riot Client.</param>
    /// <param name="gameParams">Any extra parameters to be passed to the launched game.</param>
    public static async Task RunAsync(LaunchGame game = LaunchGame.Auto, string gamePatchline = "live", string? riotClientParams = null, string? gameParams = null)
    {
        AppDomain.CurrentDomain.UnhandledException += CurrentDomainOnUnhandledException;
        Trace.Listeners.Add(new ConsoleTraceListener());

        Trace.WriteLine($"{DeceiveTitle} starting with arguments:\n" +
                        $"LaunchGame: {game}\n" +
                        $"GamePatchline: {gamePatchline}\n" +
                        $"RiotClientParams: {riotClientParams}\n" +
                        $"GameParams: {gameParams}");

        try
        {
            await StartDeceiveAsync(game, gamePatchline, riotClientParams, gameParams);
        }
        catch (Exception ex)
        {
            Trace.WriteLine(ex);
            await ShowErrorAsync(
                "Phantom Dancer encountered an error and couldn't properly initialize itself. " +
                "Please contact the creator through GitHub (https://github.com/stephendo-dev/phantom-dancer) or Discord.\n\n" + ex.Message);
            Environment.Exit(1);
        }
    }

    /// Actual main function. Wrapped into a separate function so we can catch exceptions.
    private static async Task StartDeceiveAsync(LaunchGame game, string gamePatchline, string? riotClientParams, string? gameParams)
    {
        // Refuse to do anything if the client is already running, unless we're specifically
        // allowing that through League/RC's --allow-multiple-clients.
        if (Utils.IsClientRunning() && !(riotClientParams?.Contains("allow-multiple-clients") ?? false))
        {
            var result = await ShowYesNoAsync(
                Branding.AppName,
                "The Riot Client is currently running. In order to mask your online status, the Riot Client needs to be started by " + Branding.AppName + ". " +
                "Do you want " + Branding.AppName + " to stop the Riot Client and games launched by it, so that it can restart with the proper configuration?");

            if (!result)
            {
                Environment.Exit(0);
                return;
            }
            Utils.KillProcesses();
            await Task.Delay(2000); // Riot Client takes a while to die
        }

        // Only write logs to disk when explicitly enabled (env var PHANTOM_DEBUG=1).
        // Writing every chat packet to disk on every read causes heavy disk I/O
        // and noticeable system lag, so it's disabled by default.
        if (Environment.GetEnvironmentVariable("PHANTOM_DEBUG") == "1")
        {
            try
            {
                File.WriteAllText(Path.Combine(Persistence.DataDir, "debug.log"), string.Empty);
                Trace.Listeners.Add(new TextWriterTraceListener(Path.Combine(Persistence.DataDir, "debug.log")));
                Debug.AutoFlush = true;
                Trace.WriteLine(DeceiveTitle);
            }
            catch
            {
                // ignored; just don't save logs if file is already being accessed
            }
        }

        // if we can't resolve deceive-localhost.molenzwiebel.xyz to 127.0.0.1, boom
        Utils.EnsureLocalhostResolution();

        // Step 0: Check for updates in the background.
        _ = Utils.CheckForUpdatesAsync();

        // Step 1: Open a port for our chat proxy, so we can patch chat port into clientconfig.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Trace.WriteLine($"Chat proxy listening on port {port}");

        // Step 2: Find the Riot Client.
        var riotClientPath = Utils.GetRiotClientPath();

        // If the riot client doesn't exist, the user is either severely outdated or has a bugged install.
        if (riotClientPath is null)
        {
            await ShowErrorAsync(
                "Phantom Dancer was unable to find the path to the Riot Client. Usually this can be resolved by launching any Riot Games game once, then launching Phantom Dancer again. " +
                "If this does not resolve the issue, please file a bug report through GitHub (https://github.com/stephendo-dev/phantom-dancer) or Discord.");
            Environment.Exit(0);
            return;
        }

        // If launching "auto", use the persisted launch game (which defaults to prompt).
        if (game is LaunchGame.Auto)
            game = Persistence.GetDefaultLaunchGame();

        // If prompt, display a dialog asking which game to launch.
        if (game is LaunchGame.Prompt)
        {
            game = await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                var dialog = new GameSelectDialog();
                return await dialog.ShowDialogAsync();
            }) ?? LaunchGame.Auto;
        }

        // If we don't have a concrete game by now, the user has cancelled and nothing we can do.
        if (game is LaunchGame.Prompt or LaunchGame.Auto)
        {
            Environment.Exit(0);
            return;
        }

        var launchProduct = game switch
        {
            LaunchGame.LoL => "league_of_legends",
            LaunchGame.TeamfightTactics => "teamfighttactics",
            LaunchGame.LoR => "bacon",
            LaunchGame.VALORANT => "valorant",
            LaunchGame.Lion => "lion",
            LaunchGame.RiotClient => null,
            var x => throw new Exception("Unexpected LaunchGame: " + x)
        };

        // Step 3: Start proxy web server for clientconfig
        var proxyServer = new ConfigProxy(port);

        // Step 4: fetch certificate for MITM
        var serverCertificate = await Utils.GetProxyCertificateAsync();
        if (serverCertificate is null)
        {
            await ShowErrorAsync(
                "Phantom Dancer was unable to obtain a necessary security certificate for intercepting and modifying the chat connection. This normally happens when there's " +
                "a problem with the server that provides the certificate, but it can also be caused by network issues on your end. Please check if there's a new version" +
                " of Phantom Dancer available, check your network connection, or contact the creator through GitHub (https://github.com/stephendo-dev/phantom-dancer) or Discord.");
            Environment.Exit(0);
            return;
        }

        var mainController = new MainController();

        // Subscribe before launch so the first client config response can start the chat listener.
        var servingClients = 0;
        proxyServer.PatchedChatServer += (_, args) =>
        {
            if (args.ChatHost is not null && Interlocked.Exchange(ref servingClients, 1) == 0)
            {
                Trace.WriteLine($"The original chat server details were {args.ChatHost}:{args.ChatPort}");
                mainController.StartServingClients(listener, serverCertificate, args.ChatHost, args.ChatPort);
            }
        };

        // Launch the Riot Client with the selected game, if any.
        var startArgs = new ProcessStartInfo { FileName = riotClientPath, Arguments = $"--client-config-url=\"http://127.0.0.1:{proxyServer.ConfigPort}\"" };

        if (launchProduct is not null)
            startArgs.Arguments += $" --launch-product={launchProduct} --launch-patchline={gamePatchline}";

        if (game == LaunchGame.TeamfightTactics)
            startArgs.Arguments += " --allow-direct-launch";

        if (riotClientParams is not null)
            startArgs.Arguments += $" {riotClientParams}";

        if (gameParams is not null)
            startArgs.Arguments += $" -- {gameParams}";

        Trace.WriteLine($"About to launch Riot Client with parameters:\n{startArgs.Arguments}");
        var riotClient = Process.Start(startArgs);
        // Kill Phantom Dancer when Riot Client has exited, so no ghost Phantom Dancer exists.
        if (riotClient is not null)
        {
            ListenToRiotClientExit(riotClient);
        }

        // Show the menu bar (tray) icon so the user can control Phantom Dancer without
        // ever touching the terminal.
        var trayIcon = new TrayIconManager(mainController);
        trayIcon.Initialize();

        // The Avalonia application lifetime keeps the process (and the tray icon)
        // alive, so we simply return here and let the event loop take over.
    }

    private static async Task<bool> ShowYesNoAsync(string title, string message)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var dialog = new SimpleDialogWindow(title, message, showCancel: true);
            return await dialog.ShowDialogAsync();
        });
    }

    private static async Task ShowErrorAsync(string message)
    {
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var dialog = new SimpleDialogWindow(Branding.AppName + " - Error", message, showCancel: false);
            await dialog.ShowDialogAsync();
        });
    }

    private static void CurrentDomainOnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        // Log all unhandled exceptions
        Trace.WriteLine(e.ExceptionObject as Exception);
        Trace.WriteLine(Environment.StackTrace);
    }

    private static void ListenToRiotClientExit(Process riotClientProcess)
    {
        riotClientProcess.EnableRaisingEvents = true;
        riotClientProcess.Exited += async (sender, e) =>
        {
            Trace.WriteLine("Detected Riot Client exit.");
            await Task.Delay(3000); // wait for a bit to ensure this is not a relaunch triggered by the RC

            var newProcess = Utils.GetRiotClientProcess();
            if (newProcess is not null)
            {
                Trace.WriteLine("A new Riot Client process spawned, monitoring that for exits.");
                ListenToRiotClientExit(newProcess);
            }
            else
            {
                Trace.WriteLine("No new clients spawned after waiting, killing ourselves.");
                Environment.Exit(0);
            }
        };
    }
}
