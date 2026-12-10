using System.Data;
using MyFinance.Data;
using MyFinance.Services;

namespace MyFinance;

internal static class TransactionPageBuilder
{
    private static readonly FinanceRepository Repo = new();
    private static readonly Color Ink = Color.FromArgb(30, 40, 60);
    private static readonly Color Muted = Color.FromArgb(125, 135, 153);
    private static readonly Color Blue = Color.FromArgb(55, 105, 230);

    public static Panel Build(string type)
    {
        int userId = Session.UserId;
        Repo.EnsureDefaults(userId);
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(246,247,251), Padding = new Padding(30) };
        var title = new Label { Text = type == "Income" ? "Income" : "Expenses", Font = new Font("Segoe UI", 23, FontStyle.Bold), ForeColor = Ink, AutoSize = true, Location = new Point(30,25) };
        var subtitle = new Label { Text = "Manage and track your " + type.ToLowerInvariant() + " transactions.", Font = new Font("Segoe UI",10), ForeColor = Muted, AutoSize = true, Location = new Point(33,72) };
        var add = new Button { Text = "+ Add " + type, Location = new Point(760,30), Size = new Size(160,40), BackColor = Blue, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI",9,FontStyle.Bold), Cursor = Cursors.Hand };
        add.FlatAppearance.BorderSize = 0;
        var search = new TextBox { PlaceholderText = "Search description or category...", Location = new Point(33,125), Width = 350, Height = 32, Font = new Font("Segoe UI",10) };
        var grid = new DataGridView { Location = new Point(30,175), Anchor = AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right, Size = new Size(890,470), ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, RowHeadersVisible = false };
        grid.EnableHeadersVisualStyles = false; grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(238,242,249); grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink; grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI",9,FontStyle.Bold); grid.RowTemplate.Height = 34;
        var refresh = new Label { Text = "", AutoSize = true };
        void LoadRows() { grid.DataSource = Repo.GetTransactions(userId, type, search.Text); if (grid.Columns.Contains("TransactionID")) grid.Columns["TransactionID"].Visible=false; }
        void ResizeControls() { add.Left = Math.Max(30,host.ClientSize.Width-190); grid.Width=Math.Max(300,host.ClientSize.Width-60); grid.Height=Math.Max(200,host.ClientSize.Height-205); }
        add.Click += (_,_) => { if (ShowEditor(type,userId,null)) LoadRows(); };
        search.TextChanged += (_,_) => LoadRows();
        var edit = new Button { Text="Edit selected", Location=new Point(33,650), Size=new Size(125,36), Anchor=AnchorStyles.Bottom|AnchorStyles.Left, BackColor=Color.FromArgb(232,238,249), ForeColor=Ink, FlatStyle=FlatStyle.Flat };
        var delete = new Button { Text="Delete selected", Location=new Point(168,650), Size=new Size(135,36), Anchor=AnchorStyles.Bottom|AnchorStyles.Left, BackColor=Color.FromArgb(255,235,235), ForeColor=Color.FromArgb(180,45,55), FlatStyle=FlatStyle.Flat };
        int? SelectedId() => grid.CurrentRow?.Cells["TransactionID"].Value is object v ? Convert.ToInt32(v) : null;
        edit.Click += (_,_) => { var id=SelectedId(); if(id==null){MessageBox.Show("Select a transaction first.");return;} if(ShowEditor(type,userId,id.Value,grid.CurrentRow)) LoadRows(); };
        delete.Click += (_,_) => { var id=SelectedId(); if(id==null){MessageBox.Show("Select a transaction first.");return;} if(MessageBox.Show("Delete this transaction?","Confirm",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){Repo.DeleteTransaction(id.Value,userId);LoadRows();} };
        host.Controls.AddRange(new Control[]{title,subtitle,add,search,grid,edit,delete,refresh}); host.Resize += (_,_)=>ResizeControls(); ResizeControls(); LoadRows(); return host;
    }

    private static bool ShowEditor(string type,int userId,int? transactionId,DataGridViewRow? row=null)
    {
        Repo.EnsureDefaults(userId);
        using var form=new Form { Text=(transactionId.HasValue?"Edit ":"Add ")+type, StartPosition=FormStartPosition.CenterParent, FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false, ClientSize=new Size(430,390), Font=new Font("Segoe UI",9) };
        Label MakeLabel(string text,int y)=>new(){Text=text,Location=new Point(28,y),AutoSize=true,ForeColor=Ink,Font=new Font("Segoe UI",9,FontStyle.Bold)};
        var amount=new NumericUpDown{Location=new Point(180,25),Width=210,Maximum=100000000,DecimalPlaces=2,Minimum=0.01M,ThousandsSeparator=true};
        var category=new ComboBox{Location=new Point(180,78),Width=210,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="CategoryName",ValueMember="CategoryID",DataSource=Repo.GetCategories(userId,type)};
        var account=new ComboBox{Location=new Point(180,131),Width=210,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="AccountName",ValueMember="AccountID",DataSource=Repo.GetAccounts(userId)};
        var date=new DateTimePicker{Location=new Point(180,184),Width=210,Format=DateTimePickerFormat.Short,Value=DateTime.Today};
        var description=new TextBox{Location=new Point(180,237),Width=210,MaxLength=255};
        form.Controls.AddRange(new Control[]{MakeLabel("Amount",28),amount,MakeLabel("Category",81),category,MakeLabel("Account",134),account,MakeLabel("Date",187),date,MakeLabel("Description",240),description});
        if(transactionId.HasValue && row!=null){ amount.Value=Convert.ToDecimal(row.Cells["Amount"].Value); date.Value=Convert.ToDateTime(row.Cells["TransactionDate"].Value); description.Text=Convert.ToString(row.Cells["Description"].Value)??""; SelectByText(category,Convert.ToString(row.Cells["CategoryName"].Value)); SelectByText(account,Convert.ToString(row.Cells["AccountName"].Value)); }
        var save=new Button{Text="Save",Location=new Point(180,300),Size=new Size(100,38),BackColor=Blue,ForeColor=Color.White,FlatStyle=FlatStyle.Flat}; var cancel=new Button{Text="Cancel",Location=new Point(290,300),Size=new Size(100,38),DialogResult=DialogResult.Cancel};
        save.Click+=(_,_)=>{try{if(category.SelectedValue==null||account.SelectedValue==null)throw new InvalidOperationException("Please select a category and account."); if(transactionId.HasValue)Repo.UpdateTransaction(transactionId.Value,userId,Convert.ToInt32(account.SelectedValue),Convert.ToInt32(category.SelectedValue),type,amount.Value,date.Value,description.Text);else Repo.AddTransaction(userId,Convert.ToInt32(account.SelectedValue),Convert.ToInt32(category.SelectedValue),type,amount.Value,date.Value,description.Text);NetworkHub.NotifyTransaction(type,amount.Value,category.GetItemText(category.SelectedItem),description.Text);form.DialogResult=DialogResult.OK;form.Close();}catch(Exception ex){MessageBox.Show("Could not save transaction.\n\n"+ex.Message,"Save error",MessageBoxButtons.OK,MessageBoxIcon.Error);}};
        form.Controls.AddRange(new Control[]{save,cancel}); form.AcceptButton=save;form.CancelButton=cancel;return form.ShowDialog()==DialogResult.OK;
    }
    private static void SelectByText(ComboBox combo,string? text){for(int i=0;i<combo.Items.Count;i++){if(combo.GetItemText(combo.Items[i])==text){combo.SelectedIndex=i;return;}}}
}
