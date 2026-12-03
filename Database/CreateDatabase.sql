IF DB_ID(N'PersonalFinanceDB') IS NULL
    CREATE DATABASE PersonalFinanceDB;
GO
USE PersonalFinanceDB;
GO

IF OBJECT_ID('dbo.Users','U') IS NULL
BEGIN
    CREATE TABLE dbo.Users(
        UserID INT IDENTITY(1,1) CONSTRAINT PK_Users PRIMARY KEY,
        FullName NVARCHAR(100) NOT NULL,
        Email NVARCHAR(150) NOT NULL CONSTRAINT UQ_Users_Email UNIQUE,
        Phone NVARCHAR(20) NULL,
        PasswordHash NVARCHAR(255) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT SYSDATETIME()
    );
END;
GO

IF OBJECT_ID('dbo.Accounts','U') IS NULL
BEGIN
    CREATE TABLE dbo.Accounts(
        AccountID INT IDENTITY(1,1) CONSTRAINT PK_Accounts PRIMARY KEY,
        UserID INT NOT NULL,
        AccountName NVARCHAR(80) NOT NULL,
        AccountType NVARCHAR(20) NOT NULL,
        OpeningBalance DECIMAL(18,2) NOT NULL CONSTRAINT DF_Accounts_OpeningBalance DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Accounts_CreatedAt DEFAULT SYSDATETIME(),
        CONSTRAINT FK_Accounts_Users FOREIGN KEY(UserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_Accounts_Type CHECK(AccountType IN ('Cash','Bank','Card'))
    );
END;
GO

IF OBJECT_ID('dbo.Categories','U') IS NULL
BEGIN
    CREATE TABLE dbo.Categories(
        CategoryID INT IDENTITY(1,1) CONSTRAINT PK_Categories PRIMARY KEY,
        UserID INT NOT NULL,
        CategoryName NVARCHAR(80) NOT NULL,
        CategoryType NVARCHAR(10) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Categories_CreatedAt DEFAULT SYSDATETIME(),
        CONSTRAINT FK_Categories_Users FOREIGN KEY(UserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_Categories_Type CHECK(CategoryType IN ('Income','Expense')),
        CONSTRAINT UQ_Categories_User_Name_Type UNIQUE(UserID,CategoryName,CategoryType)
    );
END;
GO

IF OBJECT_ID('dbo.Transactions','U') IS NULL
BEGIN
    CREATE TABLE dbo.Transactions(
        TransactionID INT IDENTITY(1,1) CONSTRAINT PK_Transactions PRIMARY KEY,
        UserID INT NOT NULL,
        AccountID INT NOT NULL,
        CategoryID INT NOT NULL,
        Type NVARCHAR(10) NOT NULL,
        Amount DECIMAL(18,2) NOT NULL,
        TransactionDate DATE NOT NULL,
        Description NVARCHAR(255) NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Transactions_CreatedAt DEFAULT SYSDATETIME(),
        CONSTRAINT FK_Transactions_Users FOREIGN KEY(UserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_Transactions_Accounts FOREIGN KEY(AccountID) REFERENCES dbo.Accounts(AccountID),
        CONSTRAINT FK_Transactions_Categories FOREIGN KEY(CategoryID) REFERENCES dbo.Categories(CategoryID),
        CONSTRAINT CK_Transactions_Type CHECK(Type IN ('Income','Expense')),
        CONSTRAINT CK_Transactions_Amount CHECK(Amount > 0)
    );
END;
GO

IF OBJECT_ID('dbo.Budgets','U') IS NULL
BEGIN
    CREATE TABLE dbo.Budgets(
        BudgetID INT IDENTITY(1,1) CONSTRAINT PK_Budgets PRIMARY KEY,
        UserID INT NOT NULL,
        CategoryID INT NULL,
        BudgetAmount DECIMAL(18,2) NOT NULL,
        StartDate DATE NOT NULL,
        EndDate DATE NOT NULL,
        CONSTRAINT FK_Budgets_Users FOREIGN KEY(UserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_Budgets_Categories FOREIGN KEY(CategoryID) REFERENCES dbo.Categories(CategoryID),
        CONSTRAINT CK_Budgets_Amount CHECK(BudgetAmount > 0),
        CONSTRAINT CK_Budgets_Dates CHECK(EndDate >= StartDate)
    );
END;
GO

-- For databases created by an earlier version where Country is not used:
IF COL_LENGTH('dbo.Users','Country') IS NOT NULL
    ALTER TABLE dbo.Users DROP COLUMN Country;
GO
