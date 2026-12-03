using System.Data;
using MyFinance.Data;

namespace MyFinance;

public partial class Form1
{
    private void BuildBudgetPage(Panel host)
    {
        host.Controls.Clear();
        var repo=new FinanceRepository(); repo.EnsureDefaults(Session.UserId);
        var content=new Panel{Dock=DockStyle.Fill,BackColor=background,Padding=new Padding(32)};host.Controls.Add(content);
        var title=new Label{Text="Budget Planning",Font=new Font("Segoe UI",23,FontStyle.Bold),ForeColor=Color.FromArgb(30,40,60),Location=new Point(32,25),AutoSize=true};
        var subtitle=new Label{Text="Create spending limits and track your expenses.",Font=new Font("Segoe UI",10),ForeColor=muted,Location=new Point(35,72),AutoSize=true};
        var add=new Button{Text="+ New Budget",Location=new Point(740,30),Size=new Size(155,40),BackColor=blue,ForeColor=Color.White,FlatStyle=FlatStyle.Flat};add.FlatAppearance.BorderSize=0;
        var grid=new DataGridView{Location=new Point(32,125),Size=new Size(865,510),Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,RowHeadersVisible=false};
        void LoadRows(){grid.DataSource=repo.GetBudgets(Session.UserId);if(grid.Columns.Contains("BudgetID"))grid.Columns["BudgetID"].Visible=false;}
        add.Click+=(_,_)=>{using var dlg=new Form{Text="New Budget",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(400,300)};
            var cat=new ComboBox{Location=new Point(155,30),Width=210,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="CategoryName",ValueMember="CategoryID",DataSource=repo.GetCategories(Session.UserId,"Expense")};
            var all=new CheckBox{Text="Overall budget (all categories)",Location=new Point(155,65),AutoSize=true};var amount=new NumericUpDown{Location=new Point(155,105),Width=210,Maximum=100000000,Minimum=1,DecimalPlaces=2,ThousandsSeparator=true};var start=new DateTimePicker{Location=new Point(155,150),Width=210,Format=DateTimePickerFormat.Short};var end=new DateTimePicker{Location=new Point(155,190),Width=210,Format=DateTimePickerFormat.Short,Value=DateTime.Today.AddMonths(1)};
            dlg.Controls.AddRange(new Control[]{new Label{Text="Category",Location=new Point(25,33),AutoSize=true},cat,all,new Label{Text="Amount",Location=new Point(25,108),AutoSize=true},amount,new Label{Text="Start date",Location=new Point(25,153),AutoSize=true},start,new Label{Text="End date",Location=new Point(25,193),AutoSize=true},end});
            var save=new Button{Text="Save",Location=new Point(155,240),Size=new Size(95,35),BackColor=blue,ForeColor=Color.White};save.Click+=(_,_)=>{if(end.Value.Date<start.Value.Date){MessageBox.Show("End date must be after start date.");return;}try{repo.AddBudget(Session.UserId,all.Checked?null:Convert.ToInt32(cat.SelectedValue),amount.Value,start.Value,end.Value);dlg.DialogResult=DialogResult.OK;dlg.Close();}catch(Exception ex){MessageBox.Show(ex.Message,"Save error");}};dlg.Controls.Add(save);all.CheckedChanged+=(_,_)=>cat.Enabled=!all.Checked;if(dlg.ShowDialog()==DialogResult.OK)LoadRows();};
        var delete=new Button{Text="Delete selected",Location=new Point(32,645),Size=new Size(135,35),Anchor=AnchorStyles.Bottom|AnchorStyles.Left,BackColor=Color.FromArgb(255,235,235),ForeColor=Color.DarkRed};delete.Click+=(_,_)=>{if(grid.CurrentRow==null){MessageBox.Show("Select a budget first.");return;}int id=Convert.ToInt32(grid.CurrentRow.Cells["BudgetID"].Value);if(MessageBox.Show("Delete selected budget?","Confirm",MessageBoxButtons.YesNo)==DialogResult.Yes){repo.DeleteBudget(id,Session.UserId);LoadRows();}};
        content.Controls.AddRange(new Control[]{title,subtitle,add,grid,delete});content.Resize+=(_,_)=>add.Left=Math.Max(32,content.Width-190);add.Left=Math.Max(32,content.Width-190);LoadRows();
    }
}
