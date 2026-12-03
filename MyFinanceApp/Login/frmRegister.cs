using MyFinance.Data;
using Microsoft.Data.SqlClient;
using System.Net.Mail;

namespace MyFinance.Login;

public partial class frmRegister : Form
{
    private readonly frmLogin loginForm;
    private readonly FinanceRepository repository = new();

    public frmRegister(frmLogin login)
    {
        InitializeComponent();
        loginForm = login;

        btnRegister.Click += btnRegister_Click;
        lnkLogin.LinkClicked += lnkLogin_LinkClicked;

        FormClosed += (_, _) =>
        {
            if (!loginForm.IsDisposed)
                loginForm.Show();
        };
    }

    private void btnRegister_Click(object? sender, EventArgs e)
    {
        string fullName = txtFullName.Text.Trim();
        string email = txtEmail.Text.Trim();
        string phone = txtPhone.Text.Trim();
        string password = txtPassword.Text;
        string confirm = txtConfirm.Text;

        if (string.IsNullOrWhiteSpace(fullName) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(confirm))
        {
            MessageBox.Show("Please complete all required fields.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try { _ = new MailAddress(email); }
        catch
        {
            MessageBox.Show("Please enter a valid email address.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (password.Length < 8)
        {
            MessageBox.Show("Password must contain at least 8 characters.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (password != confirm)
        {
            MessageBox.Show("Passwords do not match.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            repository.RegisterUser(fullName, email, phone, password);
            MessageBox.Show("Your account was created successfully. Please sign in.",
                "Registration successful", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
        catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
        {
            MessageBox.Show("This email is already registered.", "Registration",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (SqlException ex)
        {
            MessageBox.Show("Database error. Check your SQL Server connection and database setup.\n\n" + ex.Message,
                "Database error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show("An unexpected error occurred: " + ex.Message,
                "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void lnkLogin_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
    {
        Close();
    }
}
