using System.Net;
using System.Net.Sockets;

namespace MyFinance.Network;

/// <summary>
/// Asynchronous multi-client TCP server (no UI code, so it can be tested without Windows Forms).
/// Events are raised from background threads: the GUI must marshal to the UI thread.
/// </summary>
public sealed class TcpFinanceServer : IDisposable
{
    /// <summary>Called for every message received from a client. Return the reply, or null for no reply.</summary>
    public delegate Task<NetMessage?> RequestHandler(ClientConnection client, NetMessage request, CancellationToken ct);

    private readonly object _sync = new();                       // protects _clients, _listener, _cts, _tasks
    private readonly List<ClientConnection> _clients = new();
    private readonly List<Task> _clientTasks = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private int _nextId;
    private bool _running;

    public RequestHandler? Handler { get; set; }

    public event Action<string>? Log;
    public event Action<bool>? RunningChanged;
    public event Action<IReadOnlyList<ClientInfo>>? ClientsChanged;

    public bool IsRunning { get { lock (_sync) return _running; } }
    public int Port { get; private set; }

    public int ClientCount { get { lock (_sync) return _clients.Count; } }

    public IReadOnlyList<ClientInfo> GetClients()
    {
        lock (_sync)
            return _clients.Select(c => new ClientInfo(c.Id, c.DisplayName, c.Endpoint, c.ConnectedAt, c.UserId)).ToList();
    }

    // ---------------------------------------------------------------- start / stop

    public void Start(IPAddress address, int port)
    {
        lock (_sync)
        {
            if (_running) throw new InvalidOperationException("The server is already running.");

            TcpListener listener = new(address, port);
            listener.Start();                                     // throws SocketException if the port is in use

            _listener = listener;
            _cts = new CancellationTokenSource();
            _running = true;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _acceptTask = Task.Run(() => AcceptLoopAsync(listener, _cts.Token));
        }

        Log?.Invoke($"Server Started on {address}:{Port}");
        Log?.Invoke("Server Listening for clients...");
        RunningChanged?.Invoke(true);
        RaiseClientsChanged();
    }

    public async Task StopAsync()
    {
        TcpListener? listener;
        CancellationTokenSource? cts;
        Task? acceptTask;
        List<ClientConnection> clients;
        List<Task> tasks;

        lock (_sync)
        {
            if (!_running) return;
            _running = false;
            listener = _listener; _listener = null;
            cts = _cts; _cts = null;
            acceptTask = _acceptTask; _acceptTask = null;
            clients = _clients.ToList();
            tasks = _clientTasks.ToList();
        }

        try { cts?.Cancel(); }
        catch (ObjectDisposedException ex) { Log?.Invoke("Stop warning: " + ex.Message); }

        try { listener?.Stop(); }
        catch (SocketException ex) { Log?.Invoke("Stop warning: " + ex.Message); }

        foreach (ClientConnection client in clients)
            CloseConnection(client);

        try
        {
            Task all = Task.WhenAll(tasks.Append(acceptTask ?? Task.CompletedTask));
            await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(3))).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log?.Invoke("Stop warning: " + ex.Message);
        }

        lock (_sync)
        {
            _clients.Clear();
            _clientTasks.Clear();
        }

        cts?.Dispose();
        Log?.Invoke("Server Stopped");
        RunningChanged?.Invoke(false);
        RaiseClientsChanged();
    }

    // ---------------------------------------------------------------- accept loop

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient tcp = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                tcp.NoDelay = true;

                ClientConnection client = new(Interlocked.Increment(ref _nextId), tcp);
                Task task;
                lock (_sync)
                {
                    _clients.Add(client);                         // add under lock
                    task = Task.Run(() => HandleClientAsync(client, ct));
                    _clientTasks.Add(task);
                }

                Log?.Invoke($"Client Connected: {client}");
                RaiseClientsChanged();
            }
        }
        catch (OperationCanceledException)
        {
            // normal: the server is being stopped
        }
        catch (ObjectDisposedException)
        {
            // listener was closed by StopAsync
        }
        catch (SocketException ex)
        {
            if (!ct.IsCancellationRequested)
                Log?.Invoke("Network Error while accepting clients: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- per-client loop

    private async Task HandleClientAsync(ClientConnection client, CancellationToken ct)
    {
        string reason = "connection closed";
        try
        {
            await SendAsync(client, new NetMessage("WELCOME", "MyFinance Server", client.Id.ToString()), ct)
                .ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                NetMessage? request = await MessageFraming.ReadMessageAsync(client.Stream, ct).ConfigureAwait(false);
                if (request == null)
                {
                    reason = "client disconnected";
                    break;
                }

                Log?.Invoke($"Message Received from {client.DisplayName}: {request}");

                NetMessage? reply;
                try
                {
                    reply = Handler != null
                        ? await Handler(client, request, ct).ConfigureAwait(false)
                        : new NetMessage("ECHO", request.ToString());
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // a failing request must not kill the connection or the server
                    Log?.Invoke($"Request failed ({request.Command}): {ex.Message}");
                    reply = new NetMessage("ERROR", "Server could not process the request: " + ex.Message);
                }

                if (reply != null)
                    await SendAsync(client, reply, ct).ConfigureAwait(false);

                if (request.Command == "BYE")
                {
                    reason = "client said goodbye";
                    break;
                }

                RaiseClientsChanged();                             // the name / user may have changed
            }
        }
        catch (OperationCanceledException)
        {
            reason = "server stopping";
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
            reason = "connection closed by server";
        }
        finally
        {
            bool removed;
            lock (_sync)
                removed = _clients.Remove(client);               // remove under lock

            CloseConnection(client);
            if (removed)
            {
                Log?.Invoke($"Client Disconnected: {client} - {reason}");
                RaiseClientsChanged();
            }
        }
    }

    // ---------------------------------------------------------------- sending

    public async Task SendAsync(ClientConnection client, NetMessage message, CancellationToken ct)
    {
        await client.WriteLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await MessageFraming.WriteMessageAsync(client.Stream, message, ct).ConfigureAwait(false);
        }
        finally
        {
            client.WriteLock.Release();
        }
    }

    /// <summary>Sends a message to every connected client (except one, if given). Returns how many received it.</summary>
    public async Task<int> BroadcastAsync(NetMessage message, ClientConnection? except = null)
    {
        List<ClientConnection> snapshot;
        lock (_sync)
            snapshot = _clients.Where(c => c != except).ToList();

        int delivered = 0;
        CancellationToken ct;
        lock (_sync) ct = _cts?.Token ?? CancellationToken.None;

        foreach (ClientConnection client in snapshot)
        {
            try
            {
                await SendAsync(client, message, ct).ConfigureAwait(false);
                delivered++;
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
                Log?.Invoke($"Could not deliver to {client}: {ex.Message}");
            }
        }

        Log?.Invoke($"Message Sent (broadcast to {delivered}/{snapshot.Count}): {message}");
        return delivered;
    }

    public async Task<bool> SendToUserAsync(int userId, NetMessage message)
    {
        List<ClientConnection> targets;
        lock (_sync)
            targets = _clients.Where(c => c.UserId == userId).ToList();

        bool any = false;
        foreach (ClientConnection client in targets)
        {
            try
            {
                await SendAsync(client, message, CancellationToken.None).ConfigureAwait(false);
                any = true;
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
                Log?.Invoke($"Could not deliver to {client}: {ex.Message}");
            }
        }
        return any;
    }

    // ---------------------------------------------------------------- helpers

    private void CloseConnection(ClientConnection client)
    {
        try { client.Stream.Close(); }
        catch (Exception ex) { Log?.Invoke("Close warning: " + ex.Message); }

        try { client.Tcp.Close(); }
        catch (Exception ex) { Log?.Invoke("Close warning: " + ex.Message); }
    }

    private void RaiseClientsChanged() => ClientsChanged?.Invoke(GetClients());

    public void Dispose()
    {
        // never block a (possibly UI) thread: stop in the background
        if (IsRunning)
            _ = StopAsync();
    }
}
