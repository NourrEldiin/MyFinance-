using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using MyFinance.Network;
using MyFinance.Ui;

namespace MyFinance.Client;

/// <summary>Windows Forms TCP client for the MyFinance server.</summary>
public sealed class ClientForm : Form
{
    private readonly TcpFinanceClient client = new();

    private readonly TextBox hostBox = new() { Text = "127.0.0.1", Width = 120 };
    private readonly TextBox portBox = new() { Text = "5000", Width = 60 };
    private readonly Button connectButton = new() { Text = "Connect", Width = 90, Height = 28 };
    private readonly Button disconnectButton = new() { Text = "Disconnect", Width = 90, Height = 28 };
    private readonly Label statusLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) };

    private readonly TextBox emailBox = new() { Width = 170, PlaceholderText = "email" };
    private readonly TextBox passwordBox = new() { Width = 120, UseSystemPasswordChar = true, PlaceholderText = "password" };
    private readonly Button loginButton = new() { Text = "Login", Width = 80, Height = 28 };

    private readonly Button summaryButton = new() { Text = "This month", Width = 100, Height = 28 };
    private readonly Button recentButton = new() { Text = "Recent transactions", Width = 140, Height = 28 };
    private readonly Button alertsButton = new() { Text = "Budget alerts", Width = 110, Height = 28 };
    private readonly Button pingButton = new() { Text = "Ping", Width = 70, Height = 28 };

    private readonly ComboBox typeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly NumericUpDown amountBox = new() { Width = 90, DecimalPlaces = 2, Maximum = 100000000, Minimum = 0, ThousandsSeparator = true };
    private readonly TextBox categoryBox = new() { Width = 110, PlaceholderText = "category" };
    private readonly TextBox descriptionBox = new() { Width = 170, PlaceholderText = "description (optional)" };
    private readonly Button addButton = new() { Text = "Add transaction", Width = 130, Height = 28 };

    private readonly TextBox chatBox = new() { Dock = DockStyle.Fill, PlaceholderText = "Message to the other clients..." };
    private readonly Button chatButton = new() { Text = "Send", Width = 90, Height = 28 };
    private readonly ListBox historyList = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, Font = new Font("Consolas", 9) };

    private bool closingHandled;

    public ClientForm()
    {
        Text = "MyFinance Client";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(920, 580);
        MinimumSize = new Size(820, 480);
        Font = new Font("Segoe UI", 9F);

        typeBox.Items.AddRange(new object[] { "Expense", "Income" });
        typeBox.SelectedIndex = 0;

        BuildLayout();
        ApplyState(false, "Not connected");

        // Network events come from the receive-loop Task -> marshal to the UI thread.
        client.MessageReceived += message => UiThread.Post(this, () => ShowMessage(message));
        client.ConnectionChanged += (connected, text) => UiThread.Post(this, () => ApplyState(connected, text));
        client.Log += text =>
        {
            if (text.StartsWith("Message", StringComparison.Ordinal)) return;   // messages are shown in a nicer form
            UiThread.Post(this, () => AddHistory(text));
        };

        connectButton.Click += async (_, _) => await ConnectAsync();
        disconnectButton.Click += async (_, _) => await DisconnectAsync();
        loginButton.Click += async (_, _) => await SendLoginAsync();
        summaryButton.Click += async (_, _) => await SendAsync(new NetMessage("SUMMARY", DateTime.Today.ToString("yyyy-MM")));
        recentButton.Click += async (_, _) => await SendAsync(new NetMessage("RECENT", "10"));
        alertsButton.Click += async (_, _) => await SendAsync(new NetMessage("ALERTS"));
        pingButton.Click += async (_, _) => await SendAsync(new NetMessage("PING"));
        addButton.Click += async (_, _) => await SendTransactionAsync();
        chatButton.Click += async (_, _) => await SendChatAsync();
        chatBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SendChatAsync(); }
        };
    }

    private void BuildLayout()
    {
        FlowLayoutPanel Row(int height) => new() { Dock = DockStyle.Top, Height = height, Padding = new Padding(10, 8, 10, 0), WrapContents = false };
        Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(8, 6, 4, 0) };

        var connectRow = Row(44);
        connectRow.Controls.AddRange(new Control[] { Caption("Server"), hostBox, Caption("Port"), portBox, connectButton, disconnectButton, statusLabel });
        statusLabel.Margin = new Padding(14, 5, 0, 0);

        var loginRow = Row(44);
        loginRow.Controls.AddRange(new Control[] { Caption("Account"), emailBox, passwordBox, loginButton, summaryButton, recentButton, alertsButton, pingButton });

        var addRow = Row(44);
        addRow.Controls.AddRange(new Control[] { Caption("New"), typeBox, amountBox, categoryBox, descriptionBox, addButton });

        var chatRow = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 42, ColumnCount = 2, Padding = new Padding(10, 6, 10, 8) };
        chatRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chatRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        chatRow.Controls.Add(chatBox, 0, 0);
        chatRow.Controls.Add(chatButton, 1, 0);

        var historyPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 0) };
        historyPanel.Controls.Add(historyList);

        Controls.Add(historyPanel);
        Controls.Add(chatRow);
        Controls.Add(addRow);
        Controls.Add(loginRow);
        Controls.Add(connectRow);
        historyPanel.BringToFront();
    }

    // ------------------------------------------------------------ connection

    private async Task ConnectAsync()
    {
        if (client.IsConnected)
        {
            MessageBox.Show("Already connected.", "Client", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!TcpFinanceClient.TryValidate(hostBox.Text, portBox.Text, out int port, out string error))
        {
            MessageBox.Show(error, "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        connectButton.Enabled = false;
        statusLabel.ForeColor = Color.DimGray;
        statusLabel.Text = "Connecting...";
        try
        {
            await client.ConnectAsync(hostBox.Text.Trim(), port);
            await client.SendAsync(new NetMessage("HELLO", Environment.UserName));
        }
        catch (SocketException ex)
        {
            AddHistory("Connection Failed: " + ex.Message);
            ApplyState(false, "Connection failed");
            MessageBox.Show("Could not connect. Check that the server is running and that the address and port are correct.\n\n" + ex.Message,
                "Connection failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or OperationCanceledException)
        {
            AddHistory("Connection Failed: " + ex.Message);
            ApplyState(false, "Connection failed");
            MessageBox.Show(ex.Message, "Connection failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task DisconnectAsync()
    {
        try
        {
            await client.DisconnectAsync();
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException)
        {
            AddHistory("Network Error: " + ex.Message);
        }
    }

    // ------------------------------------------------------------ sending

    private async Task SendAsync(NetMessage message)
    {
        if (!client.IsConnected)
        {
            MessageBox.Show("Connect to the server first.", "Client", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            await client.SendAsync(message);
            AddHistory("Sent: " + (message.Command == "LOGIN" ? "LOGIN | " + message.Arg(0) + " | ********" : message.ToString()));
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException or ObjectDisposedException)
        {
            AddHistory("Network Error: " + ex.Message);
            MessageBox.Show("Could not send the message.\n\n" + ex.Message, "Network error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task SendLoginAsync()
    {
        if (emailBox.Text.Trim().Length == 0 || passwordBox.Text.Length == 0)
        {
            MessageBox.Show("Enter your MyFinance email and password.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await SendAsync(new NetMessage("LOGIN", emailBox.Text.Trim(), passwordBox.Text));
    }

    private async Task SendTransactionAsync()
    {
        if (amountBox.Value <= 0) { MessageBox.Show("Enter an amount greater than zero.", "Validation"); return; }
        if (categoryBox.Text.Trim().Length == 0) { MessageBox.Show("Enter a category.", "Validation"); return; }

        await SendAsync(new NetMessage("ADD", typeBox.Text,
            amountBox.Value.ToString("0.00", CultureInfo.InvariantCulture), categoryBox.Text.Trim(), descriptionBox.Text.Trim()));
    }

    private async Task SendChatAsync()
    {
        string text = chatBox.Text.Trim();
        if (text.Length == 0) { MessageBox.Show("Type a message first.", "Validation"); return; }
        if (!client.IsConnected) { MessageBox.Show("Connect to the server first.", "Client"); return; }

        await SendAsync(new NetMessage("CHAT", text));
        chatBox.Clear();
    }

    // ------------------------------------------------------------ UI state (UI thread only)

    private void ApplyState(bool connected, string text)
    {
        statusLabel.Text = text;
        statusLabel.ForeColor = connected ? Color.SeaGreen : Color.Firebrick;

        hostBox.Enabled = portBox.Enabled = connectButton.Enabled = !connected;
        disconnectButton.Enabled = connected;
        foreach (Control c in new Control[]
                 { emailBox, passwordBox, loginButton, summaryButton, recentButton, alertsButton, pingButton,
                   typeBox, amountBox, categoryBox, descriptionBox, addButton, chatBox, chatButton })
            c.Enabled = connected;
    }

    private void ShowMessage(NetMessage message)
    {
        string text = message.Command switch
        {
            "SUMMARY" => $"Summary {message.Arg(0)}: income {message.Arg(1)}  expenses {message.Arg(2)}  net {message.Arg(3)}",
            "TXROW" => "   " + message.Arg(0),
            "ALERT" => "!! " + message.Arg(0),
            "NOTICE" => ">> " + message.Arg(0),
            "CHAT" => $"{message.Arg(0)} says: {message.Arg(1)}",
            "ERROR" => "Error: " + message.Arg(0),
            _ => "Received: " + message
        };
        AddHistory(text);
    }

    private void AddHistory(string text)
    {
        historyList.Items.Add($"{DateTime.Now:HH:mm:ss}  {text}");
        if (historyList.Items.Count > 1000) historyList.Items.RemoveAt(0);
        historyList.TopIndex = Math.Max(0, historyList.Items.Count - 1);
    }

    // ------------------------------------------------------------ graceful shutdown

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (closingHandled || !client.IsConnected) return;

        e.Cancel = true;
        closingHandled = true;
        try
        {
            await client.DisconnectAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Disconnect while closing failed: " + ex.Message);
        }
        finally
        {
            Close();
        }
    }
}
