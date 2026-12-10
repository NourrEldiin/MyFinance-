using Microsoft.Data.SqlClient;

namespace MyFinance.Data;

public static class DbConfig
{
    // Change Server to the SQL Server instance installed on your computer.
    // Common examples: .\SQLEXPRESS, (localdb)\MSSQLLocalDB, or localhost
    // Optional: set the MYFINANCE_CONNECTION environment variable to use another SQL Server
    // without editing this file (the Server and the main application both read it).
    public static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("MYFINANCE_CONNECTION")
        ?? @"Server=DESKTOP-PR4PJHS\LOCALDB#E565E614;Database=PersonalFinanceDB;Integrated Security=True;TrustServerCertificate=True;";

    public static SqlConnection CreateConnection() => new(ConnectionString);
}
