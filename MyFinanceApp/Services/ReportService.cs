using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using MyFinance.Data;

namespace MyFinance.Services;

public sealed record MonthlyRow(DateTime Month, decimal Income, decimal Expense)
{
    public decimal Net => Income - Expense;
}

/// <summary>Progress sent from a background task to the UI through IProgress&lt;T&gt;.</summary>
public sealed record OperationProgress(int Done, int Total, string Message)
{
    public int Percent => Total <= 0 ? 0 : Math.Clamp((int)Math.Round(Done * 100.0 / Total), 0, 100);
}

public sealed class ReportResult
{
    public List<MonthlyRow> Months { get; init; } = new();
    public DataTable Categories { get; init; } = new();
    public decimal TotalIncome { get; init; }
    public decimal TotalExpense { get; init; }
    public TimeSpan Elapsed { get; init; }
}

/// <summary>
/// Long-running operations of the project, executed on worker threads:
/// report generation, CSV export and CSV import. None of them touch a control;
/// they talk to the UI only through IProgress&lt;T&gt; and the returned Task.
/// </summary>
public sealed class ReportService
{
    private const int MaxParallelQueries = 3;

    private readonly FinanceRepository _repo = new();

    // ------------------------------------------------------------------ report

    /// <summary>
    /// Builds a month-by-month report. Every month is queried by its own task (at most 3 at the same
    /// time); the tasks add their result to shared totals, protected by a lock.
    /// </summary>
    public async Task<ReportResult> GenerateReportAsync(int userId, DateTime from, DateTime to,
        IProgress<OperationProgress>? progress, CancellationToken ct)
    {
        Stopwatch watch = Stopwatch.StartNew();

        DateTime? first = await Task.Run(() => _repo.GetFirstTransactionDate(userId), ct).ConfigureAwait(false);
        if (first.HasValue && first.Value > from) from = first.Value;

        DateTime firstMonth = new(from.Year, from.Month, 1);
        DateTime lastMonth = new(to.Year, to.Month, 1);
        List<DateTime> months = new();
        for (DateTime m = firstMonth; m <= lastMonth; m = m.AddMonths(1))
            months.Add(m);

        int totalSteps = months.Count + 1;                        // months + category breakdown

        // shared resources - always accessed inside lock (sync)
        object sync = new();
        List<MonthlyRow> rows = new();
        decimal totalIncome = 0, totalExpense = 0;
        int done = 0;

        progress?.Report(new OperationProgress(0, totalSteps, "Processing..."));

        using SemaphoreSlim gate = new(MaxParallelQueries);
        List<Task> tasks = months.Select(async month =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                MonthlyRow row = await Task.Run(() =>
                {
                    ct.ThrowIfCancellationRequested();
                    DateTime next = month.AddMonths(1);
                    return new MonthlyRow(month,
                        _repo.GetTotal(userId, "Income", month, next),
                        _repo.GetTotal(userId, "Expense", month, next));
                }, ct).ConfigureAwait(false);

                int finished;
                lock (sync)
                {
                    rows.Add(row);
                    totalIncome += row.Income;
                    totalExpense += row.Expense;
                    finished = ++done;
                }

                progress?.Report(new OperationProgress(finished, totalSteps,
                    $"Processed {month:MMM yyyy} ({finished}/{months.Count})"));
            }
            finally
            {
                gate.Release();
            }
        }).ToList();

        await Task.WhenAll(tasks).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        DataTable categories = await Task.Run(
            () => _repo.GetExpenseBreakdown(userId, firstMonth, lastMonth.AddMonths(1)), ct).ConfigureAwait(false);
        progress?.Report(new OperationProgress(totalSteps, totalSteps, "Expense categories loaded"));

        watch.Stop();
        lock (sync)
        {
            return new ReportResult
            {
                Months = rows.OrderBy(r => r.Month).ToList(),
                Categories = categories,
                TotalIncome = totalIncome,
                TotalExpense = totalExpense,
                Elapsed = watch.Elapsed
            };
        }
    }

    // ------------------------------------------------------------------ export

    public async Task ExportReportCsvAsync(ReportResult report, string path,
        IProgress<OperationProgress>? progress, CancellationToken ct)
    {
        int total = report.Months.Count + report.Categories.Rows.Count + 2;
        int done = 0;
        bool completed = false;

        try
        {
            await using StreamWriter writer = new(path, false, new UTF8Encoding(true));

            await writer.WriteLineAsync("Month,Income,Expenses,Net").ConfigureAwait(false);
            foreach (MonthlyRow row in report.Months)
            {
                ct.ThrowIfCancellationRequested();
                await writer.WriteLineAsync(string.Join(',',
                    row.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    row.Income.ToString("0.00", CultureInfo.InvariantCulture),
                    row.Expense.ToString("0.00", CultureInfo.InvariantCulture),
                    row.Net.ToString("0.00", CultureInfo.InvariantCulture))).ConfigureAwait(false);
                progress?.Report(new OperationProgress(++done, total, $"Writing {row.Month:MMM yyyy}"));
            }

            await writer.WriteLineAsync().ConfigureAwait(false);
            await writer.WriteLineAsync("Category,Total").ConfigureAwait(false);
            foreach (DataRow row in report.Categories.Rows)
            {
                ct.ThrowIfCancellationRequested();
                await writer.WriteLineAsync(
                    Quote(Convert.ToString(row["CategoryName"])) + "," +
                    Convert.ToDecimal(row["Total"]).ToString("0.00", CultureInfo.InvariantCulture)).ConfigureAwait(false);
                progress?.Report(new OperationProgress(++done, total, "Writing categories"));
            }

            await writer.FlushAsync(ct).ConfigureAwait(false);
            progress?.Report(new OperationProgress(total, total, "Export finished"));
            completed = true;
        }
        finally
        {
            // a cancelled or failed export must not leave a half-written file behind
            if (!completed && File.Exists(path))
            {
                try { File.Delete(path); }
                catch (IOException ex) { Debug.WriteLine("Could not delete partial export: " + ex.Message); }
                catch (UnauthorizedAccessException ex) { Debug.WriteLine("Could not delete partial export: " + ex.Message); }
            }
        }
    }

    // ------------------------------------------------------------------ import

    public sealed record ImportResult(int Imported, int Skipped, List<string> Problems);

    /// <summary>
    /// Imports "Date,Type,Category,Amount,Description" rows. Parsing and the database work both run
    /// on worker threads; the database part is ONE SqlTransaction that is rolled back on cancel/failure.
    /// </summary>
    public async Task<ImportResult> ImportCsvAsync(int userId, string path,
        IProgress<OperationProgress>? progress, CancellationToken ct)
    {
        string[] lines = await File.ReadAllLinesAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);

        List<ImportRow> valid = new();
        List<string> problems = new();
        int skipped = 0;
        int dataLines = Math.Max(1, lines.Length);
        int total = dataLines * 2;                                // parse phase + database phase

        await Task.Run(() =>
        {
            for (int i = 0; i < lines.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                string line = lines[i];
                if (!string.IsNullOrWhiteSpace(line) && !(i == 0 && line.StartsWith("Date", StringComparison.OrdinalIgnoreCase)))
                {
                    if (TryParseLine(line, out ImportRow? row, out string error))
                    {
                        valid.Add(row!);
                    }
                    else
                    {
                        skipped++;
                        if (problems.Count < 5) problems.Add($"Line {i + 1}: {error}");
                    }
                }
                progress?.Report(new OperationProgress(i + 1, total, $"Reading line {i + 1} of {lines.Length}"));
            }
        }, ct).ConfigureAwait(false);

        if (valid.Count == 0)
            return new ImportResult(0, skipped, problems);

        int imported = await Task.Run(() =>
            _repo.ImportTransactions(userId, valid,
                new Progress<int>(n => progress?.Report(new OperationProgress(dataLines + n * dataLines / valid.Count,
                    total, $"Saving {n} of {valid.Count}"))),
                ct), ct).ConfigureAwait(false);

        progress?.Report(new OperationProgress(total, total, "Import finished"));
        return new ImportResult(imported, skipped, problems);
    }

    private static bool TryParseLine(string line, out ImportRow? row, out string error)
    {
        row = null;
        error = "";
        List<string> f = SplitCsv(line);
        if (f.Count < 4) { error = "needs Date,Type,Category,Amount[,Description]"; return false; }

        if (!DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        { error = "invalid date '" + f[0] + "'"; return false; }

        string type = f[1].Trim();
        if (type.Equals("income", StringComparison.OrdinalIgnoreCase)) type = "Income";
        else if (type.Equals("expense", StringComparison.OrdinalIgnoreCase)) type = "Expense";
        else { error = "type must be Income or Expense"; return false; }

        string category = f[2].Trim();
        if (category.Length == 0 || category.Length > 80) { error = "invalid category"; return false; }

        if (!decimal.TryParse(f[3], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal amount) || amount <= 0)
        { error = "amount must be a positive number"; return false; }

        string? description = f.Count > 4 ? f[4].Trim() : null;
        if (description is { Length: > 255 }) description = description[..255];

        row = new ImportRow(date, type, category, amount, description);
        return true;
    }

    private static List<string> SplitCsv(string line)
    {
        List<string> fields = new();
        StringBuilder current = new();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else current.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { fields.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }
        fields.Add(current.ToString());
        return fields;
    }

    private static string Quote(string? value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
}
