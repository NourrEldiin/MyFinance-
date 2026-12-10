using System.Drawing.Drawing2D;
using MyFinance.Services;

namespace MyFinance.Controls;

/// <summary>GDI+ grouped bar chart: income vs expenses for each month.</summary>
public sealed class MonthlyChartPanel : Panel
{
    private IReadOnlyList<MonthlyRow> _rows = Array.Empty<MonthlyRow>();

    public MonthlyChartPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    public void SetData(IReadOnlyList<MonthlyRow> rows)
    {
        _rows = rows;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using Font titleFont = new("Segoe UI", 9, FontStyle.Bold);
        using Font smallFont = new("Segoe UI", 8);
        using Brush ink = new SolidBrush(Color.FromArgb(30, 40, 60));
        using Brush muted = new SolidBrush(Color.FromArgb(125, 135, 153));
        g.DrawString("Income vs. Expenses by month", titleFont, ink, 12, 8);

        if (_rows.Count == 0)
        {
            g.DrawString("Generate a report to see the chart.", smallFont, muted, 12, 40);
            return;
        }

        Rectangle plot = new(52, 40, Math.Max(10, Width - 70), Math.Max(10, Height - 80));
        decimal max = _rows.Max(r => Math.Max(r.Income, r.Expense));
        if (max <= 0) max = 1;

        using Pen grid = new(Color.FromArgb(232, 236, 244));
        for (int i = 0; i <= 4; i++)
        {
            int y = plot.Bottom - plot.Height * i / 4;
            g.DrawLine(grid, plot.Left, y, plot.Right, y);
            string label = (max * i / 4).ToString("N0");
            SizeF size = g.MeasureString(label, smallFont);
            g.DrawString(label, smallFont, muted, plot.Left - size.Width - 4, y - size.Height / 2);
        }

        float slot = plot.Width / (float)_rows.Count;
        float barWidth = Math.Max(3f, Math.Min(28f, slot / 2.6f));
        using Brush incomeBrush = new SolidBrush(Color.FromArgb(59, 130, 246));
        using Brush expenseBrush = new SolidBrush(Color.FromArgb(239, 68, 102));

        int labelStep = Math.Max(1, (int)Math.Ceiling(_rows.Count / Math.Max(1.0, plot.Width / 60.0)));
        for (int i = 0; i < _rows.Count; i++)
        {
            MonthlyRow row = _rows[i];
            float center = plot.Left + slot * i + slot / 2;
            float incomeH = (float)(row.Income / max) * plot.Height;
            float expenseH = (float)(row.Expense / max) * plot.Height;

            g.FillRectangle(incomeBrush, center - barWidth - 1, plot.Bottom - incomeH, barWidth, incomeH);
            g.FillRectangle(expenseBrush, center + 1, plot.Bottom - expenseH, barWidth, expenseH);

            if (i % labelStep == 0)
            {
                string text = row.Month.ToString("MMM yy");
                SizeF size = g.MeasureString(text, smallFont);
                g.DrawString(text, smallFont, muted, center - size.Width / 2, plot.Bottom + 4);
            }
        }

        int lx = Math.Max(plot.Left, plot.Right - 170);
        g.FillRectangle(incomeBrush, lx, 12, 10, 10);
        g.DrawString("Income", smallFont, muted, lx + 14, 8);
        g.FillRectangle(expenseBrush, lx + 80, 12, 10, 10);
        g.DrawString("Expenses", smallFont, muted, lx + 94, 8);
    }
}
