using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MyFinance.Network;
using MyFinance.Ui;

namespace MyFinance.Server;

/// <summary>Windows Forms front end of the MyFinance TCP server.</summary>
public sealed class ServerForm : Form
{
    private readonly TcpFinanceServer server = new();
    private readonly FinanceRequestHandler handler;

    private readonly TextBox addressBox = new() { Text = "0.0.0.0", Width = 110 };
    private readonly TextBox portBox = new() { Text = "5000", Width = 60 };
    private readonly Button startButton = new() { Text = "Start Server", Width = 110, Height = 30 };
    private readonly Button stopButton = new() { Text = "Stop Server", Width = 110, Height = 30, Enabled = false };
    private readonly Label statusLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
    private readonly ListBox clientsList = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly ListBox logList = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, Font = new Font("Consolas", 9) };
    private readonly TextBox broadcastBox = new() { Dock = DockStyle.Fill, PlaceholderText = "Message to broadcast to all clients..." };
    private readonly Button broadcastButton = new() { Text = "Broadcast", Width = 100, Height = 28, Enabled = false };
    private readonly Label clientCountLabel = new() { AutoSize = true, Text = "Connected clients: 0" };

    private bool closingHandled;

    public ServerForm()
    {
        handler = new FinanceRequestHandler(server);
        server.Handler = handler.HandleAsync;

        Text = "MyFinance Server";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(900, 560);
        MinimumSize = new Size(760, 460);
        Font = new Font("Segoe UI", 9F);

        BuildLayout();
        UpdateState(false);

        // Server events arrive on background threads -> always marshal to the UI thread.
        server.Log += text => UiThread.Post(this, () => AddLog(text));
        server.RunningChanged += running => UiThread.Post(this, () => UpdateState(running));
        server.ClientsChanged += clients => UiThread.Post(this, () => ShowClients(clients));

        startButton.Click += (_, _) => StartServer();
        stopButton.Click += async (_, _) => await StopServerAsync();
        broadcastButton.Click += async (_, _) => await BroadcastAsync();
        broadcastBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await BroadcastAsync(); }
        };
    }

    private void BuildLayout()
    {
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(10, 10, 10, 0), WrapContents = false };
        top.Controls.Add(new Label { Text = "Address", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        top.Controls.Add(addressBox);
        top.Controls.Add(new Label { Text = "Port", AutoSize = true, Margin = new Padding(12, 6, 4, 0) });
        top.Controls.Add(portBox);
        top.Controls.Add(startButton);
        top.Controls.Add(stopButton);
        top.Controls.Add(statusLabel);
        statusLabel.Margin = new Padding(16, 6, 0, 0);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var clientsPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 5, 10) };
        clientsPanel.Controls.Add(clientsList);
        clientsPanel.Controls.Add(clientCountLabel);
        clientCountLabel.Dock = DockStyle.Top;
        clientsList.BringToFront();
        split.Controls.Add(clientsPanel, 0, 0);

        var logPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(5, 6, 10, 10) };
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 34, ColumnCount = 2, Padding = new Padding(0, 6, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        bottom.Controls.Add(broadcastBox, 0, 0);
        bottom.Controls.Add(broadcastButton, 1, 0);
        logPanel.Controls.Add(logList);
        logPanel.Controls.Add(bottom);
        logPanel.Controls.Add(new Label { Text = "Server log", Dock = DockStyle.Top, AutoSize = true });
        logList.BringToFront();
        split.Controls.Add(logPanel, 1, 0);

        Controls.Add(split);
        Controls.Add(top);
        split.BringToFront();
    }

    // ------------------------------------------------------------ start / stop

    private void StartServer()
    {
        if (server.IsRunning)
        {
            MessageBox.Show("The server is already running.", "Server", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!IPAddress.TryParse(addressBox.Text.Trim(), out IPAddress? address))
        {
            MessageBox.Show("Enter a valid IP address, for example 0.0.0.0 or 127.0.0.1.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!int.TryParse(portBox.Text, out int port) || port < 1 || port > 65535)
        {
            MessageBox.Show("Port must be a number between 1 and 65535.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            server.Start(address, port);
        }
        catch (SocketException ex)
        {
            AddLog("Network Error: could not start the server - " + ex.Message);
            MessageBox.Show("Could not start the server. The port may already be in use.\n\n" + ex.Message,
                "Server error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            UpdateState(false);
        }
        catch (InvalidOperationException ex)
        {
            MessageBox.Show(ex.Message, "Server", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private async Task StopServerAsync()
    {
        stopButton.Enabled = false;
        try
        {
            await server.StopAsync();
        }
        catch (Exception ex)
        {
            AddLog("Network Error while stopping: " + ex.Message);
            MessageBox.Show(ex.Message, "Server error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task BroadcastAsync()
    {
        string text = broadcastBox.Text.Trim();
        if (!server.IsRunning) { MessageBox.Show("Start the server first.", "Server"); return; }
        if (text.Length == 0) { MessageBox.Show("Type a message first.", "Validation"); return; }
        if (server.ClientCount == 0) { MessageBox.Show("No clients are connected.", "Server"); return; }

        broadcastButton.Enabled = false;
        try
        {
            await server.BroadcastAsync(new NetMessage("NOTICE", "Server: " + text));
            broadcastBox.Clear();
        }
        finally
        {
            broadcastButton.Enabled = server.IsRunning;
        }
    }

    // ------------------------------------------------------------ UI state (UI thread only)

    private void UpdateState(bool running)
    {
        startButton.Enabled = !running;
        stopButton.Enabled = running;
        addressBox.Enabled = portBox.Enabled = !running;
        broadcastButton.Enabled = broadcastBox.Enabled = running;
        statusLabel.Text = running ? $"Listening on port {server.Port}" : "Stopped";
        statusLabel.ForeColor = running ? Color.SeaGreen : Color.Firebrick;
        if (!running) ShowClients(Array.Empty<ClientInfo>());
    }

    private void ShowClients(IReadOnlyList<ClientInfo> clients)
    {
        clientsList.BeginUpdate();
        clientsList.Items.Clear();
        foreach (ClientInfo client in clients) clientsList.Items.Add(client.ToString());
        clientsList.EndUpdate();
        clientCountLabel.Text = "Connected clients: " + clients.Count;
    }

    private void AddLog(string text)
    {
        logList.Items.Add($"{DateTime.Now:HH:mm:ss}  {text}");
        if (logList.Items.Count > 1000) logList.Items.RemoveAt(0);
        logList.TopIndex = Math.Max(0, logList.Items.Count - 1);
    }

    // ------------------------------------------------------------ graceful shutdown

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (closingHandled || !server.IsRunning) return;

        e.Cancel = true;                                         // wait until every connection is closed
        closingHandled = true;
        try
        {
            await server.StopAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Stop while closing failed: " + ex.Message);
        }
        finally
        {
            Close();
        }
    }
}
