using Microsoft.Data.SqlClient;

namespace MyFinance.Data;

public static class DbConfig
{
    // Change Server to the SQL Server instance installed on your computer.
    // Common examples: .\SQLEXPRESS, (localdb)\MSSQLLocalDB, or localhost
    public static readonly string ConnectionString =
        @"Server=DESKTOP-PR4PJHS\LOCALDB#E565E614;Database=PersonalFinanceDB;Integrated Security=True;TrustServerCertificate=True;";

    public static SqlConnection CreateConnection() => new(ConnectionString);
}
