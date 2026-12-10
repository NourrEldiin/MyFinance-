using System.Globalization;
using System.Net.Sockets;
using MyFinance.Data;
using MyFinance.Network;

namespace MyFinance.Services;

/// <summary>
/// The application's connection to the MyFinance TCP server. It lets the main program
/// notify the server when transactions change and receive budget alerts and messages.
/// All events are raised from background threads - subscribers must marshal to the UI thread.
/// </summary>
public static class NetworkHub
{
    private static readonly TcpFinanceClient Client = new();
    private static readonly object Sync = new();
    private static readonly List<string> History = new();

    public static string Host { get; set; } = "127.0.0.1";
    public static int Port { get; set; } = 5000;

    public static event Action<string>? LogAdded;
    public static event Action<bool, string>? ConnectionChanged;
    /// <summary>Alerts and broadcasts pushed by the server (text only).</summary>
    public static event Action<string>? ServerNotice;

    static NetworkHub()
    {
        Client.Log += text => AddLog(text);
        Client.ConnectionChanged += (connected, reason) => ConnectionChanged?.Invoke(connected, reason);
        Client.MessageReceived += OnMessage;
    }

    public static bool IsConnected => Client.IsConnected;

    public static IReadOnlyList<string> GetHistory()
    {
        lock (Sync) return History.ToList();
    }

    private static void AddLog(string text)
    {
        string line = $"{DateTime.Now:HH:mm:ss}  {text}";
        lock (Sync)
        {
            History.Add(line);
            if (History.Count > 500) History.RemoveAt(0);
        }
        LogAdded?.Invoke(line);
    }

    public static async Task ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        await Client.ConnectAsync(host, port, ct);
        Host = host;
        Port = port;
        await Client.SendAsync(new NetMessage("HELLO", Session.FullName, Session.UserId.ToString(), "APP"), ct);
    }

    public static Task DisconnectAsync() => Client.DisconnectAsync();

    public static Task SendChatAsync(string text) => Client.SendAsync(new NetMessage("CHAT", text));

    public static Task RequestAlertsAsync() => Client.SendAsync(new NetMessage("ALERTS"));

    /// <summary>Tells the server a transaction was saved. Fire-and-forget; errors are logged, never thrown.</summary>
    public static void NotifyTransaction(string type, decimal amount, string category, string? description)
    {
        if (!IsConnected) return;
        _ = SendQuietlyAsync(new NetMessage("TX", type,
            amount.ToString("0.00", CultureInfo.InvariantCulture), category, description ?? ""));
    }

    public static void NotifyImport(int count)
    {
        if (!IsConnected) return;
        _ = SendQuietlyAsync(new NetMessage("IMPORTED", count.ToString(CultureInfo.InvariantCulture)));
    }

    private static async Task SendQuietlyAsync(NetMessage message)
    {
        try
        {
            await Client.SendAsync(message);
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException
                                      or ObjectDisposedException or OperationCanceledException)
        {
            AddLog("Network Error: could not send " + message.Command + " - " + ex.Message);
        }
    }

    private static void OnMessage(NetMessage message)
    {
        switch (message.Command)
        {
            case "ALERT":
            case "NOTICE":
            case "CHAT":
                ServerNotice?.Invoke(message.Command == "CHAT"
                    ? $"{message.Arg(0)}: {message.Arg(1)}"
                    : message.Arg(0));
                break;
        }
    }
}
