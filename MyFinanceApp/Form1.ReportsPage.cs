using System.Data;
using System.Text;
using MyFinance.Data;

namespace MyFinance;

public partial class Form1
{
    private void BuildReportsPage(Panel host)
    {
        host.Controls.Clear();var repo=new FinanceRepository();repo.EnsureDefaults(Session.UserId);
        var content=new Panel{Dock=DockStyle.Fill,BackColor=background,Padding=new Padding(32)};host.Controls.Add(content);
        var title=new Label{Text="Financial Reports",Font=new Font("Segoe UI",23,FontStyle.Bold),ForeColor=Color.FromArgb(30,40,60),Location=new Point(32,25),AutoSize=true};
        var subtitle=new Label{Text="Review income, expenses and category spending from your saved transactions.",Font=new Font("Segoe UI",10),ForeColor=muted,Location=new Point(35,72),AutoSize=true};
        var period=new ComboBox{Location=new Point(35,120),Width=170,DropDownStyle=ComboBoxStyle.DropDownList};period.Items.AddRange(new object[]{"This month","Last 3 months","Last 6 months","This year","All time"});period.SelectedIndex=0;
        var grid=new DataGridView{Location=new Point(32,175),Size=new Size(865,440),Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,RowHeadersVisible=false};
        var summary=new Label{Location=new Point(35,630),AutoSize=true,Font=new Font("Segoe UI",11,FontStyle.Bold),ForeColor=Color.FromArgb(30,40,60),Anchor=AnchorStyles.Bottom|AnchorStyles.Left};
        DateTime FromDate()=>period.SelectedIndex switch{1=>DateTime.Today.AddMonths(-3),2=>DateTime.Today.AddMonths(-6),3=>new DateTime(DateTime.Today.Year,1,1),4=>new DateTime(2000,1,1),_=>new DateTime(DateTime.Today.Year,DateTime.Today.Month,1)};
        DataTable current=new();
        void LoadReport(){DateTime from=FromDate();DateTime to=DateTime.Today.AddDays(1);var income=repo.GetTotal(Session.UserId,"Income",from,to);var expenses=repo.GetTotal(Session.UserId,"Expense",from,to);var breakdown=repo.GetExpenseBreakdown(Session.UserId,from,to);current=breakdown;grid.DataSource=breakdown;summary.Text=$"Income: {income:C2}     Expenses: {expenses:C2}     Net: {(income-expenses):C2}";}
        var export=new Button{Text="Export CSV",Location=new Point(755,118),Size=new Size(140,38),BackColor=blue,ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Anchor=AnchorStyles.Top|AnchorStyles.Right};export.Click+=(_,_)=>{using var save=new SaveFileDialog{Filter="CSV file (*.csv)|*.csv",FileName="MyFinanceReport.csv"};if(save.ShowDialog()==DialogResult.OK){var sb=new StringBuilder("Category,Total\r\n");foreach(DataRow r in current.Rows)sb.Append('"').Append(Convert.ToString(r["CategoryName"])?.Replace("\"","\"\"")).Append("\",\"").Append(r["Total"]).AppendLine("\"");File.WriteAllText(save.FileName,sb.ToString(),Encoding.UTF8);MessageBox.Show("Report exported successfully.");}};
        period.SelectedIndexChanged+=(_,_)=>LoadReport();content.Controls.AddRange(new Control[]{title,subtitle,period,export,grid,summary});content.Resize+=(_,_)=>export.Left=Math.Max(32,content.Width-180);LoadReport();
    }
}
