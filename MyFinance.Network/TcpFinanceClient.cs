using System.Net.Sockets;

namespace MyFinance.Network;

/// <summary>
/// Asynchronous TCP client with a continuous receive loop (no UI code).
/// Events are raised from background threads: the GUI must marshal to the UI thread.
/// </summary>
public sealed class TcpFinanceClient : IDisposable
{
    private readonly object _sync = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;
    private Task? _receiveTask;
    private bool _connected;

    public event Action<NetMessage>? MessageReceived;
    public event Action<string>? Log;
    /// <summary>true = connected, false = disconnected. The string explains why.</summary>
    public event Action<bool, string>? ConnectionChanged;

    public bool IsConnected { get { lock (_sync) return _connected; } }

    public static bool TryValidate(string host, string portText, out int port, out string error)
    {
        port = 0;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(host)) { error = "Please enter the server address."; return false; }
        if (!int.TryParse(portText, out port) || port < 1 || port > 65535)
        {
            error = "Port must be a number between 1 and 65535.";
            return false;
        }
        return true;
    }

    public async Task ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        lock (_sync)
        {
            if (_connected) throw new InvalidOperationException("Already connected.");
        }

        TcpClient tcp = new() { NoDelay = true };
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));

            Log?.Invoke($"Connecting to {host}:{port} ...");
            await tcp.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            tcp.Dispose();
            Log?.Invoke("Connection Failed: timed out");
            throw new TimeoutException("The server did not respond in time.");
        }
        catch
        {
            tcp.Dispose();
            throw;                                                // SocketException etc. are shown by the GUI
        }

        lock (_sync)
        {
            _tcp = tcp;
            _stream = tcp.GetStream();
            _cts = new CancellationTokenSource();
            _connected = true;
            CancellationToken token = _cts.Token;
            NetworkStream stream = _stream;
            _receiveTask = Task.Run(() => ReceiveLoopAsync(stream, token));
        }

        Log?.Invoke($"Connected to {host}:{port}");
        ConnectionChanged?.Invoke(true, $"Connected to {host}:{port}");
    }

    public async Task SendAsync(NetMessage message, CancellationToken ct = default)
    {
        NetworkStream? stream;
        lock (_sync) stream = _connected ? _stream : null;
        if (stream == null) throw new InvalidOperationException("Not connected to a server.");

        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await MessageFraming.WriteMessageAsync(stream, message, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            await CleanupAsync("send failed: " + ex.Message).ConfigureAwait(false);
            throw;
        }
        finally
        {
            _writeLock.Release();
        }

        Log?.Invoke("Message Sent: " + message);
    }

    private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        string reason = "disconnected";
        try
        {
            while (!ct.IsCancellationRequested)
            {
                NetMessage? message = await MessageFraming.ReadMessageAsync(stream, ct).ConfigureAwait(false);
                if (message == null)
                {
                    reason = "the server closed the connection";
                    break;
                }

                Log?.Invoke("Message Received: " + message);
                MessageReceived?.Invoke(message);
            }
        }
        catch (OperationCanceledException)
        {
            reason = "disconnected";
        }
        catch (IOException ex)
        {
            reason = "connection lost (" + ex.Message + ")";
        }
        catch (SocketException ex)
        {
            reason = "network error (" + ex.Message + ")";
        }
        catch (InvalidDataException ex)
        {
            reason = "protocol error (" + ex.Message + ")";
        }
        catch (ObjectDisposedException)
        {
            reason = "disconnected";
        }

        await CleanupAsync(reason, calledFromReceiveLoop: true).ConfigureAwait(false);
    }

    /// <summary>Politely tells the server goodbye, stops the receive loop and closes the socket.</summary>
    public async Task DisconnectAsync()
    {
        if (!IsConnected) return;

        try
        {
            using CancellationTokenSource quick = new(TimeSpan.FromSeconds(1));
            await SendAsync(new NetMessage("BYE"), quick.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
                                      or InvalidOperationException or ObjectDisposedException)
        {
            Log?.Invoke("Goodbye could not be sent: " + ex.Message);
        }

        await CleanupAsync("disconnected by the user").ConfigureAwait(false);
    }

    private async Task CleanupAsync(string reason, bool calledFromReceiveLoop = false)
    {
        CancellationTokenSource? cts;
        TcpClient? tcp;
        NetworkStream? stream;
        Task? receiveTask;

        lock (_sync)
        {
            if (!_connected) return;                              // already cleaned up
            _connected = false;
            cts = _cts; _cts = null;
            tcp = _tcp; _tcp = null;
            stream = _stream; _stream = null;
            receiveTask = _receiveTask; _receiveTask = null;
        }

        try { cts?.Cancel(); }
        catch (ObjectDisposedException ex) { Log?.Invoke("Cleanup warning: " + ex.Message); }

        try { stream?.Close(); }
        catch (Exception ex) { Log?.Invoke("Cleanup warning: " + ex.Message); }

        try { tcp?.Close(); }
        catch (Exception ex) { Log?.Invoke("Cleanup warning: " + ex.Message); }

        // Never wait for ourselves when CleanupAsync is called from inside the receive loop.
        if (receiveTask != null && !calledFromReceiveLoop)
            await Task.WhenAny(receiveTask, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);

        cts?.Dispose();
        Log?.Invoke("Disconnected: " + reason);
        ConnectionChanged?.Invoke(false, "Disconnected: " + reason);
    }

    public void Dispose()
    {
        // never block a (possibly UI) thread: disconnect in the background
        if (IsConnected)
            _ = DisconnectAsync();
    }
}
