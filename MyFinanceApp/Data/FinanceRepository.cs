using System.Data;
using Microsoft.Data.SqlClient;

namespace MyFinance.Data;

public sealed class FinanceRepository
{
    public int RegisterUser(string fullName, string email, string phone, string password)
    {
        const string sql = """
            INSERT INTO dbo.Users (FullName, Email, Phone, PasswordHash)
            OUTPUT INSERTED.UserID
            VALUES (@FullName, @Email, @Phone, @PasswordHash);
            """;

        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(sql, con);
        cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 100).Value = fullName.Trim();
        cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 150).Value = email.Trim();
        cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value =
            string.IsNullOrWhiteSpace(phone) ? DBNull.Value : phone.Trim();
        cmd.Parameters.Add("@PasswordHash", SqlDbType.NVarChar, 255).Value = PasswordHasher.Hash(password);
        con.Open();
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public int? Authenticate(string email, string password, out string fullName)
    {
        fullName = "";
        const string sql = """
            SELECT UserID, FullName, PasswordHash
            FROM dbo.Users
            WHERE Email = @Email;
            """;
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(sql, con);
        cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 150).Value = email.Trim();
        con.Open();
        using SqlDataReader reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        string storedHash = reader.GetString(reader.GetOrdinal("PasswordHash"));
        if (!PasswordHasher.Verify(password, storedHash)) return null;

        fullName = reader.GetString(reader.GetOrdinal("FullName"));
        return reader.GetInt32(reader.GetOrdinal("UserID"));
    }

    public DataTable GetTransactions(int userId, string? type = null, string? search = null)
    {
        const string sql = """
            SELECT t.TransactionID, t.TransactionDate, t.Type,
                   c.CategoryName, a.AccountName, t.Amount, t.Description
            FROM dbo.Transactions t
            INNER JOIN dbo.Categories c ON c.CategoryID = t.CategoryID
            INNER JOIN dbo.Accounts a ON a.AccountID = t.AccountID
            WHERE t.UserID = @UserID
              AND (@Type IS NULL OR t.Type = @Type)
              AND (@Search IS NULL OR t.Description LIKE '%' + @Search + '%'
                   OR c.CategoryName LIKE '%' + @Search + '%')
            ORDER BY t.TransactionDate DESC, t.TransactionID DESC;
            """;
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(sql, con);
        cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
        cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 10).Value =
            string.IsNullOrWhiteSpace(type) ? DBNull.Value : type;
        cmd.Parameters.Add("@Search", SqlDbType.NVarChar, 255).Value =
            string.IsNullOrWhiteSpace(search) ? DBNull.Value : search.Trim();
        using SqlDataAdapter adapter = new(cmd);
        DataTable table = new();
        adapter.Fill(table);
        return table;
    }

    public int AddTransaction(int userId, int accountId, int categoryId, string type,
        decimal amount, DateTime date, string? description)
    {
        const string sql = """
            INSERT INTO dbo.Transactions
                (UserID, AccountID, CategoryID, Type, Amount, TransactionDate, Description)
            VALUES
                (@UserID, @AccountID, @CategoryID, @Type, @Amount, @Date, @Description);
            """;
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(sql, con);
        AddTransactionParameters(cmd, userId, accountId, categoryId, type, amount, date, description);
        con.Open();
        return cmd.ExecuteNonQuery();
    }

    public int UpdateTransaction(int transactionId, int userId, int accountId, int categoryId,
        string type, decimal amount, DateTime date, string? description)
    {
        const string sql = """
            UPDATE dbo.Transactions
            SET AccountID=@AccountID, CategoryID=@CategoryID, Type=@Type,
                Amount=@Amount, TransactionDate=@Date, Description=@Description
            WHERE TransactionID=@TransactionID AND UserID=@UserID;
            """;
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(sql, con);
        AddTransactionParameters(cmd, userId, accountId, categoryId, type, amount, date, description);
        cmd.Parameters.Add("@TransactionID", SqlDbType.Int).Value = transactionId;
        con.Open();
        return cmd.ExecuteNonQuery();
    }

    public int DeleteTransaction(int transactionId, int userId)
    {
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(
            "DELETE FROM dbo.Transactions WHERE TransactionID=@ID AND UserID=@UserID;", con);
        cmd.Parameters.Add("@ID", SqlDbType.Int).Value = transactionId;
        cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
        con.Open();
        return cmd.ExecuteNonQuery();
    }

    public decimal GetTotal(int userId, string type, DateTime from, DateTime to)
    {
        const string sql = """
            SELECT COALESCE(SUM(Amount), 0)
            FROM dbo.Transactions
            WHERE UserID=@UserID AND Type=@Type
              AND TransactionDate >= @From AND TransactionDate < @To;
            """;
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new(sql, con);
        cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
        cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 10).Value = type;
        cmd.Parameters.Add("@From", SqlDbType.Date).Value = from.Date;
        cmd.Parameters.Add("@To", SqlDbType.Date).Value = to.Date;
        con.Open();
        return Convert.ToDecimal(cmd.ExecuteScalar());
    }


    public void EnsureDefaults(int userId)
    {
        const string sql = """
            IF NOT EXISTS (SELECT 1 FROM dbo.Accounts WHERE UserID=@UserID)
                INSERT INTO dbo.Accounts(UserID,AccountName,AccountType,OpeningBalance) VALUES(@UserID,N'Cash',N'Cash',0);
            IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE UserID=@UserID AND CategoryType='Income')
            BEGIN
                INSERT INTO dbo.Categories(UserID,CategoryName,CategoryType) VALUES
                (@UserID,N'Salary',N'Income'),(@UserID,N'Freelance',N'Income'),(@UserID,N'Other Income',N'Income');
            END;
            IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE UserID=@UserID AND CategoryType='Expense')
            BEGIN
                INSERT INTO dbo.Categories(UserID,CategoryName,CategoryType) VALUES
                (@UserID,N'Food',N'Expense'),(@UserID,N'Transport',N'Expense'),(@UserID,N'Bills',N'Expense'),(@UserID,N'Shopping',N'Expense'),(@UserID,N'Other Expense',N'Expense');
            END;
            """;
        using var con = DbConfig.CreateConnection(); using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId; con.Open(); cmd.ExecuteNonQuery();
    }

    public DataTable GetCategories(int userId, string type)
    {
        using var con = DbConfig.CreateConnection();
        using var cmd = new SqlCommand("SELECT CategoryID,CategoryName FROM dbo.Categories WHERE UserID=@U AND CategoryType=@T ORDER BY CategoryName", con);
        cmd.Parameters.Add("@U", SqlDbType.Int).Value=userId; cmd.Parameters.Add("@T", SqlDbType.NVarChar,10).Value=type;
        using var da = new SqlDataAdapter(cmd); var dt=new DataTable(); da.Fill(dt); return dt;
    }

    public DataTable GetAccounts(int userId)
    {
        using var con = DbConfig.CreateConnection();
        using var cmd = new SqlCommand("SELECT AccountID,AccountName FROM dbo.Accounts WHERE UserID=@U ORDER BY AccountName", con);
        cmd.Parameters.Add("@U", SqlDbType.Int).Value=userId;
        using var da = new SqlDataAdapter(cmd); var dt=new DataTable(); da.Fill(dt); return dt;
    }

    public DataTable GetBudgets(int userId)
    {
        const string sql = """
            SELECT b.BudgetID, COALESCE(c.CategoryName,N'Overall budget') AS Category,
                   b.BudgetAmount, b.StartDate, b.EndDate,
                   COALESCE((SELECT SUM(t.Amount) FROM dbo.Transactions t
                     WHERE t.UserID=b.UserID AND t.Type='Expense'
                     AND t.TransactionDate BETWEEN b.StartDate AND b.EndDate
                     AND (b.CategoryID IS NULL OR t.CategoryID=b.CategoryID)),0) AS Spent
            FROM dbo.Budgets b LEFT JOIN dbo.Categories c ON c.CategoryID=b.CategoryID
            WHERE b.UserID=@U ORDER BY b.StartDate DESC;
            """;
        using var con=DbConfig.CreateConnection(); using var cmd=new SqlCommand(sql,con);
        cmd.Parameters.Add("@U",SqlDbType.Int).Value=userId; using var da=new SqlDataAdapter(cmd); var dt=new DataTable(); da.Fill(dt); return dt;
    }

    public void AddBudget(int userId, int? categoryId, decimal amount, DateTime start, DateTime end)
    {
        const string sql="INSERT INTO dbo.Budgets(UserID,CategoryID,BudgetAmount,StartDate,EndDate) VALUES(@U,@C,@A,@S,@E)";
        using var con=DbConfig.CreateConnection(); using var cmd=new SqlCommand(sql,con);
        cmd.Parameters.Add("@U",SqlDbType.Int).Value=userId;
        cmd.Parameters.Add("@C",SqlDbType.Int).Value=categoryId.HasValue?(object)categoryId.Value:DBNull.Value;
        var p=cmd.Parameters.Add("@A",SqlDbType.Decimal); p.Precision=18;p.Scale=2;p.Value=amount;
        cmd.Parameters.Add("@S",SqlDbType.Date).Value=start.Date; cmd.Parameters.Add("@E",SqlDbType.Date).Value=end.Date;
        con.Open();cmd.ExecuteNonQuery();
    }

    public int DeleteBudget(int budgetId, int userId)
    {
        using var con=DbConfig.CreateConnection(); using var cmd=new SqlCommand("DELETE FROM dbo.Budgets WHERE BudgetID=@B AND UserID=@U",con);
        cmd.Parameters.Add("@B",SqlDbType.Int).Value=budgetId;cmd.Parameters.Add("@U",SqlDbType.Int).Value=userId;con.Open();return cmd.ExecuteNonQuery();
    }

    public DataTable GetMonthlySummary(int userId, DateTime from, DateTime to)
    {
        const string sql="""
            SELECT Type, COALESCE(SUM(Amount),0) AS Total FROM dbo.Transactions
            WHERE UserID=@U AND TransactionDate>=@F AND TransactionDate<@T GROUP BY Type;
            """;
        using var con=DbConfig.CreateConnection();using var cmd=new SqlCommand(sql,con);
        cmd.Parameters.Add("@U",SqlDbType.Int).Value=userId;cmd.Parameters.Add("@F",SqlDbType.Date).Value=from.Date;cmd.Parameters.Add("@T",SqlDbType.Date).Value=to.Date;
        using var da=new SqlDataAdapter(cmd);var dt=new DataTable();da.Fill(dt);return dt;
    }

    public DataTable GetExpenseBreakdown(int userId, DateTime from, DateTime to)
    {
        const string sql="""
            SELECT c.CategoryName, SUM(t.Amount) AS Total FROM dbo.Transactions t
            INNER JOIN dbo.Categories c ON c.CategoryID=t.CategoryID
            WHERE t.UserID=@U AND t.Type='Expense' AND t.TransactionDate>=@F AND t.TransactionDate<@T
            GROUP BY c.CategoryName ORDER BY Total DESC;
            """;
        using var con=DbConfig.CreateConnection();using var cmd=new SqlCommand(sql,con);
        cmd.Parameters.Add("@U",SqlDbType.Int).Value=userId;cmd.Parameters.Add("@F",SqlDbType.Date).Value=from.Date;cmd.Parameters.Add("@T",SqlDbType.Date).Value=to.Date;
        using var da=new SqlDataAdapter(cmd);var dt=new DataTable();da.Fill(dt);return dt;
    }

    // ------------------------------------------------------------------
    // Multi-command database transactions (SqlTransaction) used by the
    // background import and by the TCP server.
    // ------------------------------------------------------------------

    public DateTime? GetFirstTransactionDate(int userId)
    {
        using SqlConnection con = DbConfig.CreateConnection();
        using SqlCommand cmd = new("SELECT MIN(TransactionDate) FROM dbo.Transactions WHERE UserID=@U", con);
        cmd.Parameters.Add("@U", SqlDbType.Int).Value = userId;
        con.Open();
        object? value = cmd.ExecuteScalar();
        return value is DateTime d ? d : null;
    }

    /// <summary>
    /// Adds one transaction by category name. Category creation and the insert happen in
    /// ONE SqlTransaction: either both are saved or none.
    /// </summary>
    public int AddTransactionQuick(int userId, string type, decimal amount, string categoryName,
        string? description, DateTime date)
    {
        EnsureDefaults(userId);
        using SqlConnection con = DbConfig.CreateConnection();
        con.Open();
        using SqlTransaction tx = con.BeginTransaction();
        try
        {
            int accountId = GetDefaultAccountId(con, tx, userId);
            int categoryId = GetOrCreateCategory(con, tx, userId, type, categoryName, null);
            int id = InsertTransaction(con, tx, userId, accountId, categoryId, type, amount, date, description);
            tx.Commit();
            return id;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>
    /// Imports many rows inside a single SqlTransaction. If the user cancels or any row fails,
    /// everything is rolled back, so the database never contains a half-finished import.
    /// Runs synchronously: call it from Task.Run.
    /// </summary>
    public int ImportTransactions(int userId, IReadOnlyList<ImportRow> rows,
        IProgress<int>? progress, CancellationToken ct)
    {
        EnsureDefaults(userId);
        using SqlConnection con = DbConfig.CreateConnection();
        con.Open();
        using SqlTransaction tx = con.BeginTransaction();
        try
        {
            int accountId = GetDefaultAccountId(con, tx, userId);
            var categoryCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int count = 0;
            foreach (ImportRow row in rows)
            {
                ct.ThrowIfCancellationRequested();
                int categoryId = GetOrCreateCategory(con, tx, userId, row.Type, row.Category, categoryCache);
                InsertTransaction(con, tx, userId, accountId, categoryId, row.Type, row.Amount, row.Date, row.Description);
                count++;
                progress?.Report(count);
            }
            tx.Commit();
            return count;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>Budgets that are active today and already exceeded.</summary>
    public DataTable GetExceededBudgets(int userId)
    {
        DataTable all = GetBudgets(userId);
        DataTable result = all.Clone();
        foreach (DataRow row in all.Rows)
        {
            DateTime start = Convert.ToDateTime(row["StartDate"]);
            DateTime end = Convert.ToDateTime(row["EndDate"]);
            if (DateTime.Today >= start && DateTime.Today <= end &&
                Convert.ToDecimal(row["Spent"]) > Convert.ToDecimal(row["BudgetAmount"]))
                result.ImportRow(row);
        }
        return result;
    }

    private static int GetDefaultAccountId(SqlConnection con, SqlTransaction tx, int userId)
    {
        using SqlCommand cmd = new(
            "SELECT TOP 1 AccountID FROM dbo.Accounts WHERE UserID=@U ORDER BY AccountID", con, tx);
        cmd.Parameters.Add("@U", SqlDbType.Int).Value = userId;
        object? value = cmd.ExecuteScalar();
        if (value == null) throw new InvalidOperationException("The user has no account.");
        return Convert.ToInt32(value);
    }

    private static int GetOrCreateCategory(SqlConnection con, SqlTransaction tx, int userId,
        string type, string name, Dictionary<string, int>? cache)
    {
        string key = type + "|" + name;
        if (cache != null && cache.TryGetValue(key, out int cached)) return cached;

        using SqlCommand find = new(
            "SELECT CategoryID FROM dbo.Categories WHERE UserID=@U AND CategoryType=@T AND CategoryName=@N",
            con, tx);
        find.Parameters.Add("@U", SqlDbType.Int).Value = userId;
        find.Parameters.Add("@T", SqlDbType.NVarChar, 10).Value = type;
        find.Parameters.Add("@N", SqlDbType.NVarChar, 80).Value = name;
        object? existing = find.ExecuteScalar();

        int id;
        if (existing != null)
        {
            id = Convert.ToInt32(existing);
        }
        else
        {
            using SqlCommand create = new(
                "INSERT INTO dbo.Categories(UserID,CategoryName,CategoryType) OUTPUT INSERTED.CategoryID VALUES(@U,@N,@T)",
                con, tx);
            create.Parameters.Add("@U", SqlDbType.Int).Value = userId;
            create.Parameters.Add("@N", SqlDbType.NVarChar, 80).Value = name;
            create.Parameters.Add("@T", SqlDbType.NVarChar, 10).Value = type;
            id = Convert.ToInt32(create.ExecuteScalar());
        }

        if (cache != null) cache[key] = id;
        return id;
    }

    private static int InsertTransaction(SqlConnection con, SqlTransaction tx, int userId, int accountId,
        int categoryId, string type, decimal amount, DateTime date, string? description)
    {
        using SqlCommand cmd = new("""
            INSERT INTO dbo.Transactions
                (UserID, AccountID, CategoryID, Type, Amount, TransactionDate, Description)
            OUTPUT INSERTED.TransactionID
            VALUES (@UserID, @AccountID, @CategoryID, @Type, @Amount, @Date, @Description);
            """, con, tx);
        AddTransactionParameters(cmd, userId, accountId, categoryId, type, amount, date, description);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void AddTransactionParameters(SqlCommand cmd, int userId, int accountId,
        int categoryId, string type, decimal amount, DateTime date, string? description)
    {
        cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
        cmd.Parameters.Add("@AccountID", SqlDbType.Int).Value = accountId;
        cmd.Parameters.Add("@CategoryID", SqlDbType.Int).Value = categoryId;
        cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 10).Value = type;
        cmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = amount;
        cmd.Parameters["@Amount"].Precision = 18;
        cmd.Parameters["@Amount"].Scale = 2;
        cmd.Parameters.Add("@Date", SqlDbType.Date).Value = date.Date;
        cmd.Parameters.Add("@Description", SqlDbType.NVarChar, 255).Value =
            string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim();
    }
}

/// <summary>One validated row of a CSV import.</summary>
public sealed record ImportRow(DateTime Date, string Type, string Category, decimal Amount, string? Description);
