using System.Data;
using MyFinance.Controls;
using MyFinance.Data;
using MyFinance.Services;

namespace MyFinance;

public partial class Form1
{
    private readonly ReportService reportService = new();

    // Source of the operation that is running right now (null = idle). Used to cancel from the Cancel button,
    // when the user leaves the page and when the window is closing.
    private CancellationTokenSource? reportCts;

    private ReportResult? latestReport;

    private void BuildReportsPage(Panel host)
    {
        CancelReportOperation();

        var content = new Panel { Dock = DockStyle.Fill, BackColor = background, Padding = new Padding(32) };
        host.Controls.Add(content);

        var title = new Label { Text = "Financial Reports", Font = new Font("Segoe UI", 23, FontStyle.Bold), ForeColor = Color.FromArgb(30, 40, 60), Location = new Point(32, 25), AutoSize = true };
        var subtitle = new Label { Text = "Generate month-by-month reports in the background, export them, or import transactions from CSV.", Font = new Font("Segoe UI", 10), ForeColor = muted, Location = new Point(35, 72), AutoSize = true };

        var period = new ComboBox { Location = new Point(35, 112), Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
        period.Items.AddRange(new object[] { "This month", "Last 3 months", "Last 6 months", "This year", "All time" });
        period.SelectedIndex = 2;

        Button MakeButton(string text, int x, int width, bool primary)
        {
            var b = new Button
            {
                Text = text, Location = new Point(x, 108), Size = new Size(width, 34),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? blue : Color.FromArgb(232, 238, 249),
                ForeColor = primary ? Color.White : Color.FromArgb(30, 40, 60)
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        var generateButton = MakeButton("Generate report", 200, 130, true);
        var cancelButton = MakeButton("Cancel", 338, 80, false);
        var exportButton = MakeButton("Export CSV", 426, 100, false);
        var importButton = MakeButton("Import CSV", 534, 100, false);
        cancelButton.Enabled = false;
        exportButton.Enabled = false;

        var progressBar = new ProgressBar { Location = new Point(35, 152), Size = new Size(600, 14), Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous };
        var statusLabel = new Label { Location = new Point(35, 170), AutoSize = true, Font = new Font("Segoe UI", 9), ForeColor = muted, Text = "Ready" };

        var chart = new MonthlyChartPanel { Location = new Point(32, 200), Size = new Size(560, 250) };
        var monthsGrid = MakeReportGrid();
        monthsGrid.Location = new Point(32, 460);
        var categoryGrid = MakeReportGrid();
        categoryGrid.Location = new Point(610, 200);

        var summary = new Label { Location = new Point(35, 650), AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Color.FromArgb(30, 40, 60) };

        content.Controls.AddRange(new Control[]
        {
            title, subtitle, period, generateButton, cancelButton, exportButton, importButton,
            progressBar, statusLabel, chart, monthsGrid, categoryGrid, summary
        });

        void LayoutPage()
        {
            int w = Math.Max(600, content.ClientSize.Width - 64);
            int h = content.ClientSize.Height;
            progressBar.Width = Math.Min(w, 700);
            int left = (int)(w * 0.58);
            chart.SetBounds(32, 200, left, Math.Max(120, (h - 300) / 2));
            monthsGrid.SetBounds(32, chart.Bottom + 10, left, Math.Max(100, h - chart.Bottom - 60));
            categoryGrid.SetBounds(32 + left + 14, 200, w - left - 14, Math.Max(150, h - 260));
            summary.Location = new Point(35, h - 40);
        }
        content.Resize += (_, _) => LayoutPage();
        LayoutPage();

        // -------- everything below is thread-safe: background work only reports through Progress<T>

        void SetBusy(bool busy)
        {
            generateButton.Enabled = !busy;
            importButton.Enabled = !busy;
            period.Enabled = !busy;
            exportButton.Enabled = !busy && latestReport != null;
            cancelButton.Enabled = busy;
        }

        void SetStatus(string text, Color color)
        {
            statusLabel.Text = text;
            statusLabel.ForeColor = color;
        }

        // Progress<T> captures the UI SynchronizationContext, so this lambda always runs on the UI thread.
        Progress<OperationProgress> MakeProgress(string prefix) => new(p =>
        {
            if (content.IsDisposed) return;
            progressBar.Value = p.Percent;
            SetStatus($"{prefix}: {p.Message} - {p.Percent}%", muted);
        });

        DateTime FromDate() => period.SelectedIndex switch
        {
            1 => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-2),
            2 => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-5),
            3 => new DateTime(DateTime.Today.Year, 1, 1),
            4 => new DateTime(2000, 1, 1),
            _ => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)
        };

        void ShowReport(ReportResult report)
        {
            latestReport = report;
            chart.SetData(report.Months);

            var table = new DataTable();
            table.Columns.Add("Month", typeof(string));
            table.Columns.Add("Income", typeof(string));
            table.Columns.Add("Expenses", typeof(string));
            table.Columns.Add("Net", typeof(string));
            foreach (var r in report.Months)
                table.Rows.Add(r.Month.ToString("MMM yyyy"), r.Income.ToString("N2"), r.Expense.ToString("N2"), r.Net.ToString("N2"));
            monthsGrid.DataSource = table;
            categoryGrid.DataSource = report.Categories;

            decimal net = report.TotalIncome - report.TotalExpense;
            summary.Text = $"Income: {report.TotalIncome:C2}     Expenses: {report.TotalExpense:C2}     Net: {net:C2}";
        }

        async void Generate()
        {
            if (reportCts != null) return;                       // an operation is already running
            var cts = new CancellationTokenSource();
            reportCts = cts;
            SetBusy(true);
            progressBar.Value = 0;
            SetStatus("Processing...", muted);

            try
            {
                var report = await reportService.GenerateReportAsync(
                    Session.UserId, FromDate(), DateTime.Today, MakeProgress("Processing"), cts.Token);

                if (content.IsDisposed) return;
                ShowReport(report);
                progressBar.Value = 100;
                SetStatus($"Completed in {report.Elapsed.TotalSeconds:0.0}s - {report.Months.Count} month(s) processed.", Color.SeaGreen);
            }
            catch (OperationCanceledException)
            {
                if (content.IsDisposed) return;
                progressBar.Value = 0;
                SetStatus("Cancelled - you can generate the report again.", Color.DarkOrange);
            }
            catch (Exception ex)
            {
                if (content.IsDisposed) return;
                progressBar.Value = 0;
                SetStatus("Failed: " + ex.Message, Color.Firebrick);
                MessageBox.Show("Could not generate the report.\n\n" + ex.Message, "Report error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (ReferenceEquals(reportCts, cts)) reportCts = null;
                cts.Dispose();
                if (!content.IsDisposed) SetBusy(false);
            }
        }

        async void Export()
        {
            if (reportCts != null || latestReport == null) return;
            using var save = new SaveFileDialog { Filter = "CSV file (*.csv)|*.csv", FileName = "MyFinanceReport.csv" };
            if (save.ShowDialog() != DialogResult.OK) return;

            var cts = new CancellationTokenSource();
            reportCts = cts;
            SetBusy(true);
            progressBar.Value = 0;
            SetStatus("Exporting...", muted);

            try
            {
                await reportService.ExportReportCsvAsync(latestReport, save.FileName, MakeProgress("Exporting"), cts.Token);
                if (content.IsDisposed) return;
                progressBar.Value = 100;
                SetStatus("Completed - report exported to " + save.FileName, Color.SeaGreen);
            }
            catch (OperationCanceledException)
            {
                if (content.IsDisposed) return;
                progressBar.Value = 0;
                SetStatus("Cancelled - the partial file was removed.", Color.DarkOrange);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (content.IsDisposed) return;
                progressBar.Value = 0;
                SetStatus("Failed: " + ex.Message, Color.Firebrick);
                MessageBox.Show("Could not write the file.\n\n" + ex.Message, "Export error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (ReferenceEquals(reportCts, cts)) reportCts = null;
                cts.Dispose();
                if (!content.IsDisposed) SetBusy(false);
            }
        }

        async void Import()
        {
            if (reportCts != null) return;
            using var open = new OpenFileDialog { Filter = "CSV file (*.csv)|*.csv", Title = "Date,Type,Category,Amount,Description" };
            if (open.ShowDialog() != DialogResult.OK) return;

            var cts = new CancellationTokenSource();
            reportCts = cts;
            SetBusy(true);
            progressBar.Value = 0;
            SetStatus("Importing...", muted);

            try
            {
                var result = await reportService.ImportCsvAsync(Session.UserId, open.FileName, MakeProgress("Importing"), cts.Token);
                if (content.IsDisposed) return;
                progressBar.Value = 100;
                SetStatus($"Completed - {result.Imported} imported, {result.Skipped} skipped.", Color.SeaGreen);
                string problems = result.Problems.Count > 0 ? "\n\nSkipped rows:\n" + string.Join("\n", result.Problems) : "";
                MessageBox.Show($"Imported {result.Imported} transaction(s). Skipped {result.Skipped}.{problems}", "Import finished");
                if (result.Imported > 0) NetworkHub.NotifyImport(result.Imported);
            }
            catch (OperationCanceledException)
            {
                if (content.IsDisposed) return;
                progressBar.Value = 0;
                SetStatus("Cancelled - nothing was imported (database transaction rolled back).", Color.DarkOrange);
            }
            catch (Exception ex)
            {
                if (content.IsDisposed) return;
                progressBar.Value = 0;
                SetStatus("Failed: " + ex.Message, Color.Firebrick);
                MessageBox.Show("Import failed. No rows were saved.\n\n" + ex.Message, "Import error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (ReferenceEquals(reportCts, cts)) reportCts = null;
                cts.Dispose();
                if (!content.IsDisposed) SetBusy(false);
            }
        }

        generateButton.Click += (_, _) => Generate();
        cancelButton.Click += (_, _) => { cancelButton.Enabled = false; SetStatus("Cancelling...", Color.DarkOrange); reportCts?.Cancel(); };
        exportButton.Click += (_, _) => Export();
        importButton.Click += (_, _) => Import();

        latestReport = null;
        Generate();                                              // first report is produced in the background
    }

    /// <summary>Requests cancellation of the running report/export/import (cooperative cancellation).</summary>
    private void CancelReportOperation()
    {
        try { reportCts?.Cancel(); }
        catch (ObjectDisposedException) { reportCts = null; }
    }

    private static DataGridView MakeReportGrid() => new()
    {
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.None,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
}
