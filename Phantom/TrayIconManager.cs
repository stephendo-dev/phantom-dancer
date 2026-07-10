using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Phantom;

/// <summary>
/// Manages the macOS menu bar (system tray) icon and its context menu.
/// Provides a native UI to control Phantom Dancer's status without using the terminal.
/// </summary>
internal class TrayIconManager : IDisposable
{
    private readonly MainController _controller;
    private TrayIcon? _trayIcon;

    // Menu items we need to update dynamically
    private NativeMenuItem? _statusHeaderItem;
    private NativeMenuItem? _onlineItem;
    private NativeMenuItem? _offlineItem;
    private NativeMenuItem? _mobileItem;
    private NativeMenuItem? _enabledItem;

    // Link where users can support the project
    private const string DonateUrl = Branding.DonateUrl;

    public TrayIconManager(MainController controller)
    {
        _controller = controller;
        _controller.StatusChanged += OnStatusChanged;
        _controller.ConnectionStateChanged += OnConnectionStateChanged;
    }

    public void Initialize()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _trayIcon = new TrayIcon
            {
                Icon = LoadTrayIcon(),
                ToolTipText = StartupHandler.DeceiveTitle,
                IsVisible = true,
                Menu = BuildMenu()
            };

            // On macOS the tray icon must be registered with the Application via
            // the TrayIcons attached collection, otherwise it never appears in
            // the menu bar even though the object exists.
            if (Application.Current is { } app)
            {
                var icons = new TrayIcons { _trayIcon };
                TrayIcon.SetIcons(app, icons);
            }

            UpdateMenuState();
            Trace.WriteLine("Tray icon initialized and added to menu bar.");
        });
    }

    private NativeMenu BuildMenu()
    {
        var menu = new NativeMenu();

        // Header showing current status (disabled, just informational)
        _statusHeaderItem = new NativeMenuItem("Status: Loading...")
        {
            IsEnabled = false
        };
        menu.Add(_statusHeaderItem);
        menu.Add(new NativeMenuItemSeparator());

        // Status options
        _onlineItem = new NativeMenuItem("Online");
        _onlineItem.Click += async (_, _) => await SetStatus("chat");
        menu.Add(_onlineItem);

        _offlineItem = new NativeMenuItem("Offline");
        _offlineItem.Click += async (_, _) => await SetStatus("offline");
        menu.Add(_offlineItem);

        _mobileItem = new NativeMenuItem("Mobile");
        _mobileItem.Click += async (_, _) => await SetStatus("mobile");
        menu.Add(_mobileItem);

        menu.Add(new NativeMenuItemSeparator());

        // Enable/Disable toggle
        _enabledItem = new NativeMenuItem("Enabled");
        _enabledItem.Click += async (_, _) => await ToggleEnabled();
        menu.Add(_enabledItem);

        menu.Add(new NativeMenuItemSeparator());

        // Support / Donate
        var donateItem = new NativeMenuItem("\u2764\uFE0F  Support " + Branding.AppName);
        donateItem.Click += (_, _) => OpenUrl(DonateUrl);
        menu.Add(donateItem);

        // About
        var aboutItem = new NativeMenuItem("About " + StartupHandler.DeceiveTitle)
        {
            IsEnabled = false
        };
        menu.Add(aboutItem);

        menu.Add(new NativeMenuItemSeparator());

        // Quit
        var quitItem = new NativeMenuItem("Quit Phantom Dancer");
        quitItem.Click += (_, _) => Quit();
        menu.Add(quitItem);

        return menu;
    }

    private async System.Threading.Tasks.Task SetStatus(string status)
    {
        await _controller.SetStatusAsync(status);
    }

    private async System.Threading.Tasks.Task ToggleEnabled()
    {
        await _controller.ToggleEnabledAsync();
    }

    private void OnStatusChanged() => Dispatcher.UIThread.Post(UpdateMenuState);

    private void OnConnectionStateChanged() => Dispatcher.UIThread.Post(UpdateMenuState);

    private void UpdateMenuState()
    {
        if (_statusHeaderItem is null)
            return;

        // Update header text
        var statusText = _controller.Enabled
            ? _controller.Status switch
            {
                "chat" => "Online",
                "offline" => "Offline",
                "mobile" => "Mobile",
                _ => _controller.Status
            }
            : "Disabled (showing online)";

        _statusHeaderItem.Header = $"Status: {statusText}";

        // Update checkmarks (using a leading bullet since NativeMenuItem
        // checkmark support varies by platform)
        if (_onlineItem is not null)
            _onlineItem.Header = Prefix(_controller.Enabled && _controller.Status == "chat") + "Online";
        if (_offlineItem is not null)
            _offlineItem.Header = Prefix(_controller.Enabled && _controller.Status == "offline") + "Offline";
        if (_mobileItem is not null)
            _mobileItem.Header = Prefix(_controller.Enabled && _controller.Status == "mobile") + "Mobile";
        if (_enabledItem is not null)
            _enabledItem.Header = Prefix(_controller.Enabled) + "Enabled";
    }

    private static string Prefix(bool active) => active ? "\u2713  " : "     ";

    private static WindowIcon? LoadTrayIcon()
    {
        // Try the dedicated menu-bar PNG first (renders crisply on macOS),
        // then fall back to the app .ico.
        foreach (var path in new[] { "avares://PhantomDancer/Resources/tray.png", "avares://PhantomDancer/Resources/phantom.ico" })
        {
            try
            {
                var uri = new Uri(path);
                if (AssetLoader.Exists(uri))
                {
                    using var stream = AssetLoader.Open(uri);
                    return new WindowIcon(new Bitmap(stream));
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Failed to load tray icon from {path}: {ex.Message}");
            }
        }

        return null;
    }

    private static void OpenUrl(string url)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                Process.Start("open", url);
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            else
            {
                Process.Start("xdg-open", url);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Failed to open URL {url}: {ex.Message}");
        }
    }

    private void Quit()
    {
        _controller.SaveStatus();
        if (_trayIcon is not null)
            _trayIcon.IsVisible = false;
        Environment.Exit(0);
    }

    public void Dispose()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
        }
    }
}
