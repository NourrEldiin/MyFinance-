using System.Net.Sockets;
using MyFinance.Network;
using MyFinance.Services;
using MyFinance.Ui;

namespace MyFinance;

public partial class Form1
{
    /// <summary>
    /// Page that connects MyFinance to the TCP server (MyFinance.Server).
    /// Once connected, every saved transaction is sent to the server, and budget alerts and
    /// messages from the server appear here in real time.
    /// </summary>
    private void BuildNetworkPage(Panel host)
    {
        var content = new Panel { Dock = DockStyle.Fill, BackColor = background, Padding = new Padding(32) };
        host.Controls.Add(content);

        var title = new Label { Text = "Network", Font = new Font("Segoe UI", 23, FontStyle.Bold), ForeColor = Color.FromArgb(30, 40, 60), Location = new Point(32, 25), AutoSize = true };
        var subtitle = new Label { Text = "Connect to the MyFinance server to send transaction updates and receive budget alerts.", Font = new Font("Segoe UI", 10), ForeColor = muted, Location = new Point(35, 72), AutoSize = true };

        var hostLabel = new Label { Text = "Server address", Location = new Point(35, 118), AutoSize = true };
        var hostBox = new TextBox { Location = new Point(35, 138), Width = 170, Text = NetworkHub.Host };
        var portLabel = new Label { Text = "Port", Location = new Point(220, 118), AutoSize = true };
        var portBox = new TextBox { Location = new Point(220, 138), Width = 70, Text = NetworkHub.Port.ToString() };
        var connectButton = new Button { Text = "Connect", Location = new Point(305, 135), Size = new Size(100, 30), BackColor = blue, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        var disconnectButton = new Button { Text = "Disconnect", Location = new Point(413, 135), Size = new Size(100, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(232, 238, 249) };
        var alertsButton = new Button { Text = "Check budget alerts", Location = new Point(521, 135), Size = new Size(150, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(232, 238, 249) };
        connectButton.FlatAppearance.BorderSize = 0;
        disconnectButton.FlatAppearance.BorderSize = 0;
        alertsButton.FlatAppearance.BorderSize = 0;

        var statusLabel = new Label { Location = new Point(35, 178), AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) };

        var log = new ListBox { Location = new Point(35, 210), Size = new Size(760, 330), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, HorizontalScrollbar = true, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9) };
        var messageBox = new TextBox { Location = new Point(35, 550), Width = 600, Anchor = AnchorStyles.Bottom | AnchorStyles.Left, PlaceholderText = "Message to all connected clients..." };
        var sendButton = new Button { Text = "Send", Location = new Point(645, 548), Size = new Size(90, 28), Anchor = AnchorStyles.Bottom | AnchorStyles.Left, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(232, 238, 249) };

        content.Controls.AddRange(new Control[]
        {
            title, subtitle, hostLabel, hostBox, portLabel, portBox, connectButton, disconnectButton,
            alertsButton, statusLabel, log, messageBox, sendButton
        });

        void LayoutPage()
        {
            log.Width = Math.Max(300, content.ClientSize.Width - 70);
            log.Height = Math.Max(100, content.ClientSize.Height - 280);
            messageBox.Top = log.Bottom + 10;
            sendButton.Top = messageBox.Top - 2;
            messageBox.Width = Math.Max(200, log.Width - 100);
            sendButton.Left = messageBox.Right + 10;
        }
        content.Resize += (_, _) => LayoutPage();
        LayoutPage();

        // ---- state shown according to the connection; always called on the UI thread
        void ApplyState(bool connected, string text)
        {
            statusLabel.Text = text;
            statusLabel.ForeColor = connected ? Color.SeaGreen : Color.Firebrick;
            hostBox.Enabled = portBox.Enabled = connectButton.Enabled = !connected;
            disconnectButton.Enabled = alertsButton.Enabled = sendButton.Enabled = messageBox.Enabled = connected;
        }

        void AddLine(string line)
        {
            log.Items.Add(line);
            log.TopIndex = Math.Max(0, log.Items.Count - 1);
        }

        foreach (string line in NetworkHub.GetHistory()) log.Items.Add(line);
        ApplyState(NetworkHub.IsConnected, NetworkHub.IsConnected ? "Connected" : "Not connected");

        // ---- events come from background threads -> marshal with UiThread.Post (BeginInvoke)
        Action<string> onLog = line => UiThread.Post(content, () => AddLine(line));
        Action<bool, string> onConnection = (connected, reason) => UiThread.Post(content, () => ApplyState(connected, reason));
        Action<string> onNotice = text => UiThread.Post(content, () =>
        {
            AddLine($"{DateTime.Now:HH:mm:ss}  >>> {text}");
            if (text.StartsWith("Budget", StringComparison.OrdinalIgnoreCase))
                MessageBox.Show(text, "Budget alert", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        });

        NetworkHub.LogAdded += onLog;
        NetworkHub.ConnectionChanged += onConnection;
        NetworkHub.ServerNotice += onNotice;
        content.Disposed += (_, _) =>
        {
            NetworkHub.LogAdded -= onLog;
            NetworkHub.ConnectionChanged -= onConnection;
            NetworkHub.ServerNotice -= onNotice;
        };

        async void Connect()
        {
            if (NetworkHub.IsConnected)
            {
                MessageBox.Show("Already connected.", "Network");
                return;
            }
            if (!TcpFinanceClient.TryValidate(hostBox.Text, portBox.Text, out int port, out string error))
            {
                MessageBox.Show(error, "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            connectButton.Enabled = false;
            statusLabel.ForeColor = muted;
            statusLabel.Text = "Connecting...";
            try
            {
                await NetworkHub.ConnectAsync(hostBox.Text.Trim(), port);
            }
            catch (SocketException ex)
            {
                if (content.IsDisposed) return;
                ApplyState(false, "Connection Failed: " + ex.Message);
                MessageBox.Show("Could not reach the server. Is MyFinance.Server running on this address and port?\n\n" + ex.Message,
                    "Connection failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or OperationCanceledException)
            {
                if (content.IsDisposed) return;
                ApplyState(false, "Connection Failed: " + ex.Message);
                MessageBox.Show(ex.Message, "Connection failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        async void Disconnect()
        {
            try
            {
                await NetworkHub.DisconnectAsync();
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException)
            {
                if (!content.IsDisposed) MessageBox.Show(ex.Message, "Network error");
            }
        }

        async void Send()
        {
            string text = messageBox.Text.Trim();
            if (!NetworkHub.IsConnected) { MessageBox.Show("Connect to the server first.", "Network"); return; }
            if (text.Length == 0) { MessageBox.Show("Type a message first.", "Validation"); return; }
            try
            {
                await NetworkHub.SendChatAsync(text);
                if (!content.IsDisposed) messageBox.Clear();
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException)
            {
                if (!content.IsDisposed) MessageBox.Show("Could not send: " + ex.Message, "Network error");
            }
        }

        async void CheckAlerts()
        {
            try
            {
                await NetworkHub.RequestAlertsAsync();
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException)
            {
                if (!content.IsDisposed) MessageBox.Show("Could not send: " + ex.Message, "Network error");
            }
        }

        connectButton.Click += (_, _) => Connect();
        disconnectButton.Click += (_, _) => Disconnect();
        sendButton.Click += (_, _) => Send();
        alertsButton.Click += (_, _) => CheckAlerts();
        messageBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Send(); }
        };
    }
}
