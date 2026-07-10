using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Phantom;

/// <summary>
/// Core business logic for Phantom Dancer - handles proxy connections and state management.
/// Platform-specific UI is handled separately.
/// </summary>
internal class MainController
{
    public event Action? StatusChanged;
    public event Action? ConnectionStateChanged;

    public bool Enabled { get; set; } = true;
    public string Status { get; set; } = null!;
    public bool ConnectToMuc { get; set; } = true;

    private string StatusFile { get; } = Path.Combine(Persistence.DataDir, "status");
    private bool SentIntroductionText { get; set; } = false;
    private CancellationTokenSource? ShutdownToken { get; set; } = null;
    private List<ProxiedConnection> Connections { get; } = new();

    public MainController()
    {
        LoadStatus();
    }

    public void StartServingClients(TcpListener server, X509Certificate2 serverCert, string chatHost, int chatPort)
    {
        Task.Run(() => ServeClientsAsync(server, serverCert, chatHost, chatPort));
    }

    private async Task ServeClientsAsync(TcpListener server, X509Certificate2 serverCert, string chatHost, int chatPort)
    {
        while (true)
        {
            try
            {
                ShutdownToken?.Cancel();
                ShutdownToken = null;

                var incoming = await server.AcceptTcpClientAsync();
                var sslIncoming = new SslStream(incoming.GetStream());
                await sslIncoming.AuthenticateAsServerAsync(serverCert);

                TcpClient? outgoing = null;
                int retryCount = 0;
                while (retryCount < 3)
                {
                    try
                    {
                        outgoing = new TcpClient(chatHost, chatPort);
                        break;
                    }
                    catch (SocketException e)
                    {
                        Trace.WriteLine($"Failed to connect to chat server (attempt {retryCount + 1}/3): {e.Message}");
                        retryCount++;
                        if (retryCount >= 3)
                        {
                            Trace.WriteLine("Unable to connect to the chat server after 3 attempts. Please check your internet connection.");
                            Environment.Exit(1);
                        }
                        await Task.Delay(1000); // Wait 1 second before retrying
                    }
                }

                if (outgoing == null)
                {
                    Trace.WriteLine("ERROR: Failed to establish outgoing connection");
                    Environment.Exit(1);
                }

                var sslOutgoing = new SslStream(outgoing.GetStream());
                await sslOutgoing.AuthenticateAsClientAsync(chatHost);

                var proxiedConnection = new ProxiedConnection(this, sslIncoming, sslOutgoing);
                proxiedConnection.Start();
                proxiedConnection.ConnectionErrored += (_, _) =>
                {
                    Trace.WriteLine("Disconnected incoming connection.");
                    Connections.Remove(proxiedConnection);
                    ConnectionStateChanged?.Invoke();

                    if (Connections.Count == 0)
                    {
                        Task.Run(ShutdownIfNoReconnect);
                    }
                };
                Connections.Add(proxiedConnection);
                ConnectionStateChanged?.Invoke();

                if (!SentIntroductionText && !Persistence.GetHasShownIntroduction())
                {
                    SentIntroductionText = true;
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(10_000);
                        await SendIntroductionTextAsync();
                    });
                }
            }
            catch (Exception e)
            {
                Trace.WriteLine("Failed to handle incoming connection.");
                Trace.WriteLine(e);
            }
        }
    }

    public async Task SetStatusAsync(string newStatus)
    {
        Status = newStatus;
        Enabled = true;
        await UpdateStatusAsync(Status);
        StatusChanged?.Invoke();
    }

    public async Task ToggleEnabledAsync()
    {
        Enabled = !Enabled;
        await UpdateStatusAsync(Enabled ? Status : "chat");
        await SendMessageFromFakePlayerAsync(Enabled ? $"{Branding.AppName} is now enabled." : $"{Branding.AppName} is now disabled.");
        StatusChanged?.Invoke();
    }

    public async Task HandleChatMessage(string content)
    {
        if (content.ToLower().Contains("offline"))
        {
            if (!Enabled)
                await SendMessageFromFakePlayerAsync($"{Branding.AppName} is now enabled.");
            await SetStatusAsync("offline");
        }
        else if (content.ToLower().Contains("mobile"))
        {
            if (!Enabled)
                await SendMessageFromFakePlayerAsync($"{Branding.AppName} is now enabled.");
            await SetStatusAsync("mobile");
        }
        else if (content.ToLower().Contains("online"))
        {
            if (!Enabled)
                await SendMessageFromFakePlayerAsync($"{Branding.AppName} is now enabled.");
            await SetStatusAsync("chat");
        }
        else if (content.ToLower().Contains("enable"))
        {
            if (Enabled)
                await SendMessageFromFakePlayerAsync($"{Branding.AppName} is already enabled.");
            else
                await ToggleEnabledAsync();
        }
        else if (content.ToLower().Contains("disable"))
        {
            if (!Enabled)
                await SendMessageFromFakePlayerAsync($"{Branding.AppName} is already disabled.");
            else
                await ToggleEnabledAsync();
        }
        else if (content.ToLower().Contains("status"))
        {
            if (Status == "chat")
                await SendMessageFromFakePlayerAsync("You are appearing online.");
            else
                await SendMessageFromFakePlayerAsync("You are appearing " + Status + ".");
        }
        else if (content.ToLower().Contains("help"))
        {
            await SendMessageFromFakePlayerAsync($"You can send the following messages to quickly change {Branding.AppName} settings: online/offline/mobile/enable/disable/status");
        }
    }

    private async Task UpdateStatusAsync(string status)
    {
        foreach (var connection in Connections)
        {
            await connection.UpdateStatusAsync(status);
        }
    }

    private async Task SendMessageFromFakePlayerAsync(string message)
    {
        foreach (var connection in Connections)
        {
            await connection.SendMessageFromFakePlayerAsync(message);
        }
    }

    private async Task SendIntroductionTextAsync()
    {
        var allMessages = new[]
        {
            $"Hi! I'm {Branding.AppName}, your friendly neighborhood status faker. I'll help you appear offline or on mobile while you're actually chatting.",
            $"You can use commands in chat to quickly change your presence. Type \"{Branding.AppName.ToLower()} help\" in any chat to see the available commands! You can also use the menu bar icon.",
            "As always, Riot reserves the right to change anything, which might break the app. Keep an eye out for updates."
        };

        foreach (var message in allMessages)
        {
            await SendMessageFromFakePlayerAsync(message);
            await Task.Delay(3000);
        }

        Persistence.SetHasShownIntroduction();
    }

    private async Task ShutdownIfNoReconnect()
    {
        ShutdownToken = new CancellationTokenSource();
        try
        {
            await Task.Delay(60000, ShutdownToken.Token);
            // If we get here, no reconnection happened within 60 seconds
            Trace.WriteLine("No reconnection within 60 seconds, shutting down.");
            Environment.Exit(0);
        }
        catch (OperationCanceledException)
        {
            // Reconnection happened, token was cancelled
        }
    }

    private void LoadStatus()
    {
        try
        {
            if (File.Exists(StatusFile))
            {
                Status = File.ReadAllText(StatusFile).Trim();
                return;
            }
        }
        catch
        {
            // Ignore errors
        }

        Status = "chat";
    }

    public void SaveStatus()
    {
        try
        {
            File.WriteAllText(StatusFile, Status);
        }
        catch
        {
            // Ignore errors
        }
    }
}
