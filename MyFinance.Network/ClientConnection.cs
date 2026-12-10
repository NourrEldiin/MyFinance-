using System.Net.Sockets;

namespace MyFinance.Network;

/// <summary>Server-side state of one connected client.</summary>
public sealed class ClientConnection
{
    internal ClientConnection(int id, TcpClient tcp)
    {
        Id = id;
        Tcp = tcp;
        Stream = tcp.GetStream();
        Endpoint = tcp.Client.RemoteEndPoint?.ToString() ?? "unknown";
        ConnectedAt = DateTime.Now;
        DisplayName = "Client " + id;
    }

    public int Id { get; }
    public string Endpoint { get; }
    public DateTime ConnectedAt { get; }

    /// <summary>Name sent by the client (HELLO) or the logged-in user.</summary>
    public string DisplayName { get; set; }

    /// <summary>0 = not signed in. Set by the server request handler after LOGIN/HELLO.</summary>
    public int UserId { get; set; }

    internal TcpClient Tcp { get; }
    internal NetworkStream Stream { get; }

    /// <summary>Only one writer at a time, otherwise two messages could be interleaved in the stream.</summary>
    internal SemaphoreSlim WriteLock { get; } = new(1, 1);

    public override string ToString() => $"#{Id} {DisplayName} ({Endpoint})";
}

public sealed record ClientInfo(int Id, string Name, string Endpoint, DateTime ConnectedAt, int UserId)
{
    public override string ToString() =>
        $"#{Id}  {Name}  -  {Endpoint}  -  since {ConnectedAt:HH:mm:ss}";
}
