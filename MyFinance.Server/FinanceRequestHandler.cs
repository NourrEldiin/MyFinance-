using System.Data;
using System.Globalization;
using MyFinance.Data;
using MyFinance.Network;

namespace MyFinance.Server;

/// <summary>
/// Protocol of the MyFinance server. Requests (client -> server) and replies (server -> client):
///
///   HELLO name [userId] [APP]      -> OK            (register a name; the main app also sends its user id)
///   LOGIN email password           -> OK userId name | ERROR
///   SUMMARY [yyyy-MM]              -> SUMMARY income expense net      (needs LOGIN or HELLO from the app)
///   RECENT [count]                 -> RECENT n  (then one TXROW per row)
///   ADD type amount category desc  -> OK id     (writes to SQL Server in a DB transaction)
///   TX type amount category desc   -> OK        (main app tells us it saved a transaction)
///   IMPORTED count                 -> OK
///   ALERTS                         -> ALERT text per exceeded budget, or OK
///   CHAT text                      -> OK        (broadcast to everybody else)
///   PING                           -> PONG
///   BYE                            -> OK
///
/// The server also pushes: WELCOME, NOTICE text, ALERT text, CHAT sender text.
/// </summary>
public sealed class FinanceRequestHandler
{
    private readonly TcpFinanceServer _server;
    private readonly FinanceRepository _repo = new();

    public FinanceRequestHandler(TcpFinanceServer server) => _server = server;

    public async Task<NetMessage?> HandleAsync(ClientConnection client, NetMessage request, CancellationToken ct)
    {
        switch (request.Command)
        {
            case "PING":
                return new NetMessage("PONG", DateTime.Now.ToString("HH:mm:ss"));

            case "BYE":
                return new NetMessage("OK", "Goodbye");

            case "HELLO":
            {
                string name = request.Arg(0);
                if (name.Length > 0) client.DisplayName = name;
                if (int.TryParse(request.Arg(1), out int userId) && request.Arg(2) == "APP")
                    client.UserId = userId;                       // trusted desktop application of that user
                return new NetMessage("OK", "Hello " + client.DisplayName);
            }

            case "LOGIN":
                return await LoginAsync(client, request, ct);

            case "CHAT":
            {
                string text = request.Arg(0);
                if (text.Length == 0) return new NetMessage("ERROR", "Message is empty.");
                await _server.BroadcastAsync(new NetMessage("CHAT", client.DisplayName, text), client);
                return new NetMessage("OK", "Message delivered to the other clients.");
            }

            case "SUMMARY":
                return await RequireUser(client, () => SummaryAsync(client, request, ct));

            case "RECENT":
                return await RequireUser(client, () => RecentAsync(client, request, ct));

            case "ADD":
                return await RequireUser(client, () => AddAsync(client, request, ct));

            case "TX":
                return await RequireUser(client, () => TransactionNotificationAsync(client, request, ct));

            case "IMPORTED":
                await _server.BroadcastAsync(new NetMessage("NOTICE",
                    $"{client.DisplayName} imported {request.Arg(0)} transaction(s)."), client);
                return new NetMessage("OK", "Import noted.");

            case "ALERTS":
                return await RequireUser(client, () => AlertsAsync(client, ct));

            default:
                return new NetMessage("ERROR", "Unknown command: " + request.Command);
        }
    }

    private static Task<NetMessage?> RequireUserFailed() =>
        Task.FromResult<NetMessage?>(new NetMessage("ERROR", "Please LOGIN first."));

    private static Task<NetMessage?> RequireUser(ClientConnection client, Func<Task<NetMessage?>> action) =>
        client.UserId > 0 ? action() : RequireUserFailed();

    // ----------------------------------------------------------------- commands

    private async Task<NetMessage?> LoginAsync(ClientConnection client, NetMessage request, CancellationToken ct)
    {
        string email = request.Arg(0);
        string password = request.Arg(1);
        if (email.Length == 0 || password.Length == 0)
            return new NetMessage("ERROR", "Email and password are required.");

        // blocking ADO.NET calls run on a worker thread
        (int? id, string fullName) = await Task.Run(() =>
        {
            int? userId = _repo.Authenticate(email, password, out string name);
            return (userId, name);
        }, ct);

        if (id is null) return new NetMessage("ERROR", "Invalid email or password.");

        client.UserId = id.Value;
        client.DisplayName = fullName;
        return new NetMessage("OK", id.Value.ToString(CultureInfo.InvariantCulture), fullName);
    }

    private async Task<NetMessage?> SummaryAsync(ClientConnection client, NetMessage request, CancellationToken ct)
    {
        DateTime month = DateTime.Today;
        if (request.Arg(0).Length > 0 &&
            !DateTime.TryParseExact(request.Arg(0), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out month))
            return new NetMessage("ERROR", "Month must look like 2026-12.");

        DateTime from = new(month.Year, month.Month, 1);
        DateTime to = from.AddMonths(1);
        int userId = client.UserId;

        (decimal income, decimal expense) = await Task.Run(() =>
            (_repo.GetTotal(userId, "Income", from, to), _repo.GetTotal(userId, "Expense", from, to)), ct);

        return new NetMessage("SUMMARY", from.ToString("yyyy-MM"), Money(income), Money(expense), Money(income - expense));
    }

    private async Task<NetMessage?> RecentAsync(ClientConnection client, NetMessage request, CancellationToken ct)
    {
        int count = int.TryParse(request.Arg(0), out int n) ? Math.Clamp(n, 1, 20) : 5;
        int userId = client.UserId;

        DataTable table = await Task.Run(() => _repo.GetTransactions(userId), ct);
        var lines = table.Rows.Cast<DataRow>().Take(count).Select(r =>
            $"{Convert.ToDateTime(r["TransactionDate"]):yyyy-MM-dd}  {r["Type"],-7}  {Convert.ToDecimal(r["Amount"]),10:N2}  {r["CategoryName"]}  {r["Description"]}".TrimEnd())
            .ToList();

        // several replies for one request: the first one tells the client how many follow
        await _server.SendAsync(client, new NetMessage("RECENT", lines.Count.ToString(CultureInfo.InvariantCulture)), ct);
        foreach (string line in lines)
            await _server.SendAsync(client, new NetMessage("TXROW", line), ct);
        return null;
    }

    private async Task<NetMessage?> AddAsync(ClientConnection client, NetMessage request, CancellationToken ct)
    {
        if (!TryReadTransaction(request, out string type, out decimal amount, out string category, out string error))
            return new NetMessage("ERROR", error);

        int userId = client.UserId;
        string description = request.Arg(3);
        int id = await Task.Run(() =>
            _repo.AddTransactionQuick(userId, type, amount, category, description, DateTime.Today), ct);

        await AfterTransactionAsync(client, type, amount, category);
        return new NetMessage("OK", "Saved transaction #" + id);
    }

    private async Task<NetMessage?> TransactionNotificationAsync(ClientConnection client, NetMessage request, CancellationToken ct)
    {
        if (!TryReadTransaction(request, out string type, out decimal amount, out string category, out string error))
            return new NetMessage("ERROR", error);

        await AfterTransactionAsync(client, type, amount, category);
        return new NetMessage("OK", "Transaction noted.");
    }

    private async Task<NetMessage?> AlertsAsync(ClientConnection client, CancellationToken ct)
    {
        int userId = client.UserId;
        DataTable exceeded = await Task.Run(() => _repo.GetExceededBudgets(userId), ct);
        if (exceeded.Rows.Count == 0)
            return new NetMessage("OK", "All budgets are within their limits.");

        foreach (DataRow row in exceeded.Rows)
            await _server.SendAsync(client, new NetMessage("ALERT", BudgetText(row)), ct);
        return null;
    }

    // ----------------------------------------------------------------- helpers

    /// <summary>Tells the other clients, and warns the user's own sessions when a budget is exceeded.</summary>
    private async Task AfterTransactionAsync(ClientConnection client, string type, decimal amount, string category)
    {
        await _server.BroadcastAsync(new NetMessage("NOTICE",
            $"{client.DisplayName}: new {type.ToLowerInvariant()} {amount:N2} ({category})"), client);

        if (type != "Expense") return;

        int userId = client.UserId;
        DataTable exceeded = await Task.Run(() => _repo.GetExceededBudgets(userId));
        foreach (DataRow row in exceeded.Rows)
            await _server.SendToUserAsync(userId, new NetMessage("ALERT", BudgetText(row)));
    }

    private static string BudgetText(DataRow row) =>
        $"Budget exceeded: {row["Category"]} - spent {Convert.ToDecimal(row["Spent"]):N2} of {Convert.ToDecimal(row["BudgetAmount"]):N2}";

    private static bool TryReadTransaction(NetMessage request, out string type, out decimal amount,
        out string category, out string error)
    {
        amount = 0;
        category = request.Arg(2);
        error = "";
        type = request.Arg(0);

        if (type.Equals("income", StringComparison.OrdinalIgnoreCase)) type = "Income";
        else if (type.Equals("expense", StringComparison.OrdinalIgnoreCase)) type = "Expense";
        else { error = "Type must be Income or Expense."; return false; }

        if (!decimal.TryParse(request.Arg(1), NumberStyles.Number, CultureInfo.InvariantCulture, out amount) || amount <= 0)
        { error = "Amount must be a positive number."; return false; }

        if (category.Length == 0 || category.Length > 80)
        { error = "Category is required (max 80 characters)."; return false; }

        return true;
    }

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
