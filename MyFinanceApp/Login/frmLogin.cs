using MyFinance.Data;
using System.Data.SqlTypes;

namespace MyFinance.Login;

public partial class frmLogin : Form
{
    private readonly FinanceRepository repository = new();

    public frmLogin()
    {
        InitializeComponent();
        btnLogin.Click += btnLogin_Click;
    }

    private void btnLogin_Click(object? sender, EventArgs e)
    {
        // Verify the control names in the Designer; these are the expected names.
        string email = txtEmail.Text.Trim();
        string password = txtPassword.Text;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            MessageBox.Show("Please enter your email and password.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            int? userId = repository.Authenticate(email, password, out string fullName);
            if (userId is null)
            {
                MessageBox.Show("Invalid email or password.", "Login failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Session.UserId = userId.Value;
            Session.FullName = fullName;

            Form1 main = new Form1();
            main.FormClosed += (_, _) => Close();
            main.Show();
            Hide();
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            MessageBox.Show("Could not connect to the database. Check the SQL Server connection settings.\n\n" + ex.Message,
                "Database error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show("An unexpected error occurred: " + ex.Message,
                "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void lnkRegister_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
    {
        frmRegister register = new(this);
        register.Show();
        Hide();
    }
}
