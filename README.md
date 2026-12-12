# MyFinance — Personal Finance Management System

**Course:** CS 312 — Modern Development Tools  
**Team:** 22  
**Project type:** C# Windows Forms desktop application with SQL Server, asynchronous processing, and a TCP client/server module  
**Framework:** .NET 10  
**Solution:** `MyFinance.slnx`

MyFinance is a desktop application for managing personal income, expenses, category-based budgets, and financial reports. It combines a database-driven Windows Forms application with a separate TCP server and client. The application also demonstrates multithreading and asynchronous programming through background dashboard/report work, CSV import/export, progress reporting, and cancellation.

---

## Contents

> This README describes the current repository implementation. The test checklist is a set of recommended verification steps; it is not a claim that every scenario has been independently executed on this machine.

- [1. Project Overview](#1-project-overview)
- [2. Problem Definition](#2-problem-definition)
- [3. Project Objectives](#3-project-objectives)
- [4. Target Users and Main Actors](#4-target-users-and-main-actors)
- [5. Main Functional Requirements](#5-main-functional-requirements)
- [6. Main Modules and Features](#6-main-modules-and-features)
- [7. Technologies and Architecture](#7-technologies-and-architecture)
- [8. Solution Structure](#8-solution-structure)
- [9. GUI, Controls, and Visualization](#9-gui-controls-and-visualization)
- [10. Database Design and Setup](#10-database-design-and-setup)
- [11. Build and Run Instructions](#11-build-and-run-instructions)
- [12. Server Startup and Client Connection](#12-server-startup-and-client-connection)
- [13. Multithreading and Asynchronous Programming](#13-multithreading-and-asynchronous-programming)
- [14. TCP Network Application](#14-tcp-network-application)
- [15. Validation, Error Handling, and Reliability](#15-validation-error-handling-and-reliability)
- [16. Security Notes and Known Limitations](#16-security-notes-and-known-limitations)
- [17. Testing Checklist](#17-testing-checklist)

---

## 1. Project Overview

MyFinance gives users one desktop application in which they can register, sign in, record and review financial transactions, monitor monthly income and expenses, set spending limits, and generate reports. The solution also contains a standalone network client and a server. These applications communicate with the main program and can exchange messages, retrieve financial summaries, submit transactions, and receive budget alerts.

The project demonstrates the integration of several CS 312 topics in one application:

- Windows Forms GUI development and event-driven interaction.
- Object-oriented organization through separate application, service, data-access, and networking components.
- SQL Server database access through ADO.NET.
- Transaction management, searching, filtering, and data presentation.
- GDI+ chart drawing.
- Multithreading, asynchronous operations, synchronization, progress reporting, and cancellation.
- TCP client/server communication and handling multiple connected clients.

## 2. Problem Definition

Managing personal finances requires keeping track of money received, money spent, and planned spending limits. When these records are kept separately or reviewed manually, it can be difficult to understand monthly cash flow, follow spending by category, notice when a budget has been exceeded, or prepare a summary of financial activity.

MyFinance addresses this need with a database-backed desktop system that stores a user's transactions, organizes them by account and category, calculates summaries, and presents budgets and reports. Its network module extends the application with remote transaction operations, shared notifications, and budget alerts.

## 3. Project Objectives

The main objectives are to:

1. Provide registration and login for individual users.
2. Allow users to record, update, delete, search, and filter income and expense transactions.
3. Show monthly income, expenses, and balance in a dashboard.
4. Let users create category-based budgets over a selected date range and monitor spending against each budget.
5. Generate financial reports, visualize results, and support CSV import and export.
6. Store application data in SQL Server and access it through an organized ADO.NET data layer.
7. Keep the GUI responsive during longer-running operations by using background tasks, asynchronous methods, progress reporting, and cancellation.
8. Demonstrate TCP client/server communication, multiple simultaneous clients, transaction notifications, chat, and budget alerts.

## 4. Target Users and Main Actors

- **Personal finance user:** The primary user. Registers or logs in, manages income and expenses, creates budgets, and reviews the dashboard and reports.
- **Connected client:** A user operating the standalone `MyFinance.Client` application or the Network page in the main application. The client connects to the server to log in, request summaries or recent transactions, submit supported commands, and exchange messages.
- **Server operator:** Starts and stops `MyFinance.Server`, monitors connected clients and activity, and can broadcast a message. This describes an operational role in the project, not a separate permission level implemented in the database.

The project documentation describes individual user accounts and these application roles; it does not define a separate administrator permission system.

## 5. Main Functional Requirements

| ID | Requirement | Description |
|---|---|---|
| FR-01 | Registration and login | A user can create an account and authenticate with the application. Passwords are stored as salted PBKDF2 hashes. |
| FR-02 | Transaction management | A user can add, edit, and delete income and expense records. |
| FR-03 | Transaction search and filtering | Transaction records can be searched and filtered by transaction type and displayed in a `DataGridView`. |
| FR-04 | Dashboard | The application displays income, expenses, and balance for a selected month. |
| FR-05 | Budget planning | A user can create and delete budgets for categories and date ranges, and view spent amounts against planned limits. |
| FR-06 | Financial reports | A user can generate month-by-month reports and view an expense breakdown by category. |
| FR-07 | CSV import and export | Reports can be exported to CSV, and supported transaction rows can be imported from CSV. The import validates rows and saves valid rows in a database transaction. |
| FR-08 | Network connection | The main application and standalone client can connect to the TCP server using an IP address and port. |
| FR-09 | Remote finance operations | A connected client can request a summary or recent transactions, add a transaction, and request budget alerts. |
| FR-10 | Notifications and messaging | Connected clients can exchange chat messages; the server can broadcast messages; transaction notices and budget alerts can be pushed to relevant clients. |

## 6. Main Modules and Features

### Accounts and authentication

The registration and login forms validate user input and call the repository's registration and authentication methods. After successful login, the `Session` component retains the signed-in user's ID and name for the application session. New users receive a default account and categories.

### Dashboard

The dashboard displays monthly income, expenses, and balance for a selected month. Dashboard totals are loaded in the background so the interface remains responsive. A newer refresh can cancel an older refresh when the selected month changes.

### Income and expenses

The Income and Expenses pages use searchable, data-bound `DataGridView` transaction lists and add/edit dialogs. Users can add, update, delete, search, and filter transaction records. When the main application is connected to the server, a successfully saved transaction can also be reported to the other connected clients.

### Budget planning

Users can create and delete budgets for a category and date range. The budget table displays the planned amount, date range, and amount spent, calculated from the user's expense transactions. The network server can also check active exceeded budgets and send alerts.

### Financial reports

The Reports page provides month-by-month financial results, an expense breakdown by category, and a GDI+ bar chart. Users can export reports to CSV and import transaction data from CSV. Report generation and file operations support progress reporting and cancellation.

### Network page, standalone client, and server

The main application's Network page and the separate `MyFinance.Client` application connect to `MyFinance.Server`. The server manages connected clients, handles supported requests, writes transaction data through the repository, broadcasts messages, and sends transaction notices and budget alerts.

## 7. Technologies and Architecture

| Area | Technology / implementation |
|---|---|
| Language | C# |
| Desktop GUI | Windows Forms on .NET 10 |
| Database | Microsoft SQL Server / LocalDB |
| Data access | ADO.NET using `Microsoft.Data.SqlClient` |
| Networking | `System.Net.Sockets`: `TcpListener`, `TcpClient`, and `NetworkStream` |
| Asynchronous work | `Task`, `Task.Run`, `async` / `await`, and asynchronous network and file operations |
| Synchronization | `lock`, `SemaphoreSlim`, and cancellation tokens |
| Visualization | GDI+ drawing through the custom `MonthlyChartPanel` control |
| Data exchange | CSV files and a length-prefixed UTF-8 TCP message protocol |
| Development environment | Visual Studio with the .NET desktop development workload |

### Architecture

The system is separated into three main layers:

1. **Presentation:** Windows Forms pages and dialogs. User actions are handled by form event handlers, which call the appropriate service or repository operations.
2. **Services and network engine:** `ReportService` performs background report and CSV operations; `NetworkHub` manages the main application's server connection; `MyFinance.Network` contains the shared TCP communication engine without Windows Forms dependencies.
3. **Data access:** `FinanceRepository` contains the SQL operations and is used by the main application and server-side request handler.

This separation keeps the presentation layer, background services, network transport, and database operations organized into distinct responsibilities.

## 8. Solution Structure

```text
MyFinance.slnx
├── MyFinanceApp/             Main Windows Forms application
│   ├── Data/                  ADO.NET data layer
│   │   ├── FinanceRepository
│   │   ├── DbConfig
│   │   ├── PasswordHasher
│   │   └── Session
│   ├── Services/
│   │   ├── ReportService      Background report and CSV operations
│   │   └── NetworkHub         Main application's server connection
│   └── Controls/
│       └── MonthlyChartPanel  GDI+ financial chart
├── MyFinanceApp/RoundedPanel.cs  Custom rounded panel control
├── MyFinance.Network/         Shared TCP engine; no GUI code
│   ├── NetMessage
│   ├── MessageFraming
│   ├── TcpFinanceServer
│   ├── ClientConnection
│   └── TcpFinanceClient
├── MyFinance.Server/          Windows Forms TCP server application
├── MyFinance.Client/          Standalone Windows Forms TCP client
├── Shared/
│   └── UiThread.cs            Thread-safe UI event helper
└── Database/
    ├── CreateDatabase.sql
    ├── InsertSampleData.sql
    └── SampleImport.csv
```

## 9. GUI, Controls, and Visualization

The main application uses a Windows Forms main window with sidebar navigation for Dashboard, Income, Expenses, Budget, Reports, and Network. The selected page is displayed in the main content area. Forms and dialogs collect user input, validate it, and respond to user actions through event handlers.

The GUI includes:

- Registration and login forms.
- Dashboard labels and month selection.
- Searchable `DataGridView` transaction lists and add/edit dialogs.
- Budget creation and deletion controls, with a table showing the budget period, planned amount, and calculated spending.
- Report controls, a `ProgressBar`, status text, and a Cancel action for background work.
- The custom `MonthlyChartPanel`, which uses GDI+ to draw the income-versus-expenses bar chart.
- The custom `RoundedPanel` control.
- Server and client windows for connection management, logs, connected-client display, messages, and network actions.

Network events and progress notifications are marshalled back to the GUI thread rather than updating Windows Forms controls directly from worker threads. `Shared/UiThread.cs` uses `InvokeRequired` and `BeginInvoke` for this purpose.

## 10. Database Design and Setup

### Database structure

The database is named `PersonalFinanceDB` and is created by `Database/CreateDatabase.sql`. It contains five tables:

| Table | Purpose | Important constraints / relationships |
|---|---|---|
| `Users` | Registered users and password hashes | Email is unique. |
| `Accounts` | A user's accounts, such as Cash, Bank, or Card | Linked to `Users`; account type is constrained. |
| `Categories` | A user's income and expense categories | Linked to `Users`; category type is Income or Expense; category name/type is unique per user. |
| `Transactions` | Individual income and expense entries | Linked to `Users`, `Accounts`, and `Categories`; transaction type is constrained and amount must be greater than zero. |
| `Budgets` | Spending limits over a period | Linked to `Users` and `Categories`; budget amount must be positive and end date cannot precede start date. |

One user can have multiple accounts, categories, transactions, and budgets. Each transaction belongs to an account and a category. A budget can apply to a category or, when no category is specified, to all expenses. Database constraints enforce important data rules in addition to application-level validation.

### Database setup

1. Install and start SQL Server or SQL Server LocalDB. SQL Server Management Studio or Visual Studio SQL Server Object Explorer can be used to run the scripts.
2. Open `Database/CreateDatabase.sql` and execute it against the SQL Server instance. This creates `PersonalFinanceDB` and its tables.
3. Configure the connection string in `MyFinanceApp/Data/DbConfig.cs`, or set the `MYFINANCE_CONNECTION` environment variable to a complete SQL Server connection string. The main application and server use this configuration. The default LocalDB connection string is machine-specific and may need to be changed on another computer.
4. Optionally execute `Database/InsertSampleData.sql` against a fresh or demo database. Review the script first; do not run it against data that must be preserved.
5. Start the main application and register a user. The application creates that user's default account and categories.

`Database/SampleImport.csv` is an example file for the Reports page's CSV import feature. It is not a database setup script. The expected CSV columns are `Date, Type, Category, Amount, Description`.

## 11. Build and Run Instructions

### Requirements

- Windows.
- .NET 10 SDK.
- Visual Studio with the **.NET desktop development** workload, or the .NET CLI for building.
- SQL Server or SQL Server LocalDB.
- Network access between the server and clients when testing on separate computers.

### Build

1. Open `MyFinance.slnx` in Visual Studio.
2. Restore the NuGet packages.
3. Build the solution.

Alternatively, from the solution directory:

```bash
dotnet restore MyFinance.slnx
dotnet build MyFinance.slnx
```

### Run

Start `MyFinance.Server` first, then start `MyFinanceApp` and/or `MyFinance.Client`. In Visual Studio, this can be configured through **Solution → Configure Startup Projects → Multiple startup projects**. Select `MyFinance.Server`, `MyFinanceApp`, and `MyFinance.Client` and set them to **Start**.

Alternatively, run each project separately from the solution directory:

```bash
dotnet run --project MyFinance.Server
dotnet run --project MyFinanceApp
dotnet run --project MyFinance.Client
```

Ensure the database is created and the connection string is configured before using features that read or write financial data.

## 12. Server Startup and Client Connection

### Server startup

1. Start the `MyFinance.Server` Windows Forms application.
2. The default listening address is `0.0.0.0`, which binds the server to all available network interfaces. The default port is `5000`.
3. Press **Start Server**. The server window displays its listening status and activity log, and lists connected clients.
4. Use the server's broadcast controls to send a message to connected clients. Press **Stop Server** to stop accepting connections and close active client connections.

### Required IP address and port

| Client location | Address to enter | Port |
|---|---|---:|
| Same computer as the server | `127.0.0.1` (localhost) | `5000` |
| Another computer on the same LAN | The server computer's LAN IPv4 address (for example, `192.168.1.20`) | `5000` |

When connecting from another computer, allow inbound TCP traffic on port `5000` in the server computer's firewall. Both computers must be able to communicate over the network. Do not enter `0.0.0.0` as the destination address in the client; use `127.0.0.1` locally or the server's actual LAN IP remotely.

### Connecting the standalone client

1. Start `MyFinance.Client`.
2. Enter the server IP address and port `5000`.
3. Press **Connect**, then use **Login** with a MyFinance account.
4. Use the available controls to request the monthly summary, retrieve recent transactions, request alerts, add a transaction, send chat messages, or ping the server.

### Connecting the main application

Open the **Network** page in `MyFinanceApp`, enter the same server address and port, and press **Connect**. When connected, the main application can notify the server about transactions saved in the desktop application and receive network notifications and budget alerts.

## 13. Multithreading and Asynchronous Programming

The project uses tasks and asynchronous methods rather than creating dedicated `Thread` objects directly. Blocking ADO.NET and file operations are moved to thread-pool workers with `Task.Run`, while asynchronous network and file APIs use `async` / `await`.

| Concept | Implementation in the project |
|---|---|
| Background work | `ReportService` runs report generation and CSV operations away from the UI thread. Dashboard totals are also loaded in the background. |
| Asynchronous event handlers | Report generation, export, import, and network connection handlers use `async` / `await`. Network I/O uses asynchronous socket/stream methods. |
| UI responsiveness | The interface remains responsive while reports are generated or CSV files are processed. |
| Thread-safe UI updates | `Progress<T>` reports progress to the UI context. `Shared/UiThread.cs` uses `InvokeRequired` and `BeginInvoke` for events raised by network threads. |
| Progress reporting | A progress bar, status label, and percentage show operation progress and states such as Ready, Processing, Completed, Cancelled, and Failed. |
| Cancellation | `CancellationTokenSource` and `CancellationToken` support cooperative cancellation. The UI provides a Cancel action. A cancelled/failed export removes its partial output; an interrupted import rolls back its database transaction. |
| Parallel report work | `GenerateReportAsync` runs month queries with a maximum of three queries in parallel, using `SemaphoreSlim`. Shared results and totals are updated inside `lock` blocks. |
| Synchronization | `lock` protects shared collections/client lists; per-client `SemaphoreSlim` locks serialize network writes and a semaphore limits parallel report queries. |
| Exception handling | Background operations use `try` / `catch` / `finally`; cancellation is handled separately, and the GUI is restored in `finally`. |
| Database transactions | Import and quick transaction operations use `SqlTransaction` with commit/rollback behavior. |

**Example to test:** Open Reports, import `Database/SampleImport.csv`, and try cancelling during processing. A cancelled import is rolled back. Then run the import again, generate a report, and export it to CSV. The Report page should allow the operation to be started again after completion, cancellation, or failure.

## 14. TCP Network Application

### Communication architecture

The shared `MyFinance.Network` library implements TCP communication using:

- `TcpListener` and `AcceptTcpClientAsync` on the server.
- `TcpClient` and `ConnectAsync` on the client.
- `NetworkStream` with asynchronous reads and writes.
- A continuous receive loop on both sides.
- A separate task to handle each connected client, allowing multiple simultaneous clients.

### Message framing

TCP provides a byte stream, not separate application messages. MyFinance frames each message as:

```text
[4-byte payload length, big-endian][UTF-8 payload]
```

The payload contains a command and its arguments separated by the unit-separator character `0x1F`. The framing code reads the complete length and payload, handles partial stream reads, and rejects invalid or oversized messages (the documented limit is 64 KB).

### Supported protocol commands

| Client command | Server action | Reply or notification |
|---|---|---|
| `HELLO name [userId APP]` | Registers the display name. The main application may also send its user ID. | `OK` |
| `LOGIN email password` | Checks the credentials against SQL Server. | `OK userId name` or `ERROR` |
| `SUMMARY [yyyy-MM]` | Reads income and expense totals for a month. | Monthly summary with income, expenses, and net balance. |
| `RECENT [n]` | Reads the latest transactions. | `RECENT` response followed by `TXROW` lines. |
| `ADD type amount category [description]` | Adds a transaction using a database transaction. | `OK`; other clients can receive a `NOTICE`; an exceeded budget can trigger an `ALERT`. |
| `TX type amount category [description]` | Reports a transaction already saved by the main application. | `OK`; other clients receive a notice and a budget alert may follow. |
| `IMPORTED count` | Reports completion of a CSV import. | `OK` and a transaction/import notice to other clients. |
| `ALERTS` | Finds budgets currently exceeded. | One or more `ALERT` messages, or `OK` when there are none. |
| `CHAT text` | Broadcasts a chat message to other clients. | `OK` and a `CHAT` push to other clients. |
| `PING` / `BYE` | Performs a health check or ends the session. | `PONG` / `OK`. |

The server sends a `WELCOME` message when a client connects. The standalone client initially sends `HELLO` with the local Windows account name; the main application can send its application user ID through its own network integration. A connected client can authenticate with `LOGIN`. The `ADD` and `TX` commands have different purposes: `ADD` asks the server to save a transaction, while `TX` tells the server about a transaction that the main desktop application has already saved. This distinction avoids inserting the same transaction twice.

### Multiple clients and graceful shutdown

Each accepted client is represented by a connection object and handled by its own task. The shared client list is protected by `lock`. Writes to an individual client are serialized with a per-client `SemaphoreSlim`, preventing concurrent messages from interleaving. Broadcast operations take a snapshot of the client list before sending, so the list lock is not held during network writes.

When a client disconnects, its connection is removed and closed without stopping the other clients. Stopping the server stops the listener, cancels the receive work, closes client sockets, and clears the connection list. Closing a client window disconnects that client cleanly.

## 15. Validation, Error Handling, and Reliability

The application validates user input and connection state before starting operations. Examples include empty addresses or messages, invalid ports, invalid transaction amounts/categories, attempting to connect while already connected, or attempting to start an already-running server.

The network components handle common failures such as:

- `SocketException` when the server is unavailable, an address/port is incorrect, or the port is already in use.
- `IOException` when a network stream is interrupted.
- `OperationCanceledException` when an operation is cancelled.
- Unexpected remote disconnections, which are detected by the receive loop and reflected in the connection state and GUI.

The server handles request failures with an error response where possible rather than allowing an individual failed request to terminate the entire server. Cleanup code closes sockets and restores UI state after failures. SQL commands use parameters rather than concatenating user input into SQL command text.

## 16. Security Notes and Known Limitations

MyFinance is an academic project and is not a production-ready financial system. The current implementation has limitations that should be understood:

- **No TLS encryption:** TCP messages are not encrypted. The `LOGIN` command sends the password over the network without transport encryption. Password masking in application logs does not encrypt the network traffic. Do not use real credentials or expose the server to an untrusted network.
- **Trusted `HELLO` identity:** The main application's `HELLO` flow can include a user ID that the server associates with the connection. The standalone client initially sends only its local Windows account name and is expected to authenticate with `LOGIN`. The server does not independently verify an application-supplied user ID at the `HELLO` step. A production system needs server-verified authentication and authorization for user-scoped commands.
- **Machine-specific database configuration:** The default LocalDB connection string must be adapted for another computer or overridden through `MYFINANCE_CONNECTION`.
- **Cancellation limitation:** Cancellation is cooperative. It does not necessarily interrupt a synchronous database query after that query has started.
- **No automated Windows Forms unit-test suite:** The project documentation describes manual integration/testing steps; it does not identify an automated unit-test suite for the Windows Forms pages.

For production use, the network transport would need TLS, stronger server-verified identity/session handling, and authorization checks for every user-scoped operation.

## 17. Testing Checklist

The following checks are intended to be performed manually as an integration test after configuring the database and building the solution.

### Main application and database

- [ ] Build the full solution in Visual Studio.
- [ ] Start the main application and register a new user.
- [ ] Confirm the default account and categories are created.
- [ ] Add, edit, delete, search, and filter income/expense transactions.
- [ ] Change the selected month and verify dashboard income, expenses, and balance.
- [ ] Create a category budget and verify the spent amount/progress.
- [ ] Generate a report and inspect the monthly results and expense breakdown chart.
- [ ] Export a report to CSV and import `Database/SampleImport.csv`.

### Multithreading and asynchronous operations

- [ ] Generate a report and confirm the window remains responsive.
- [ ] Cancel report generation, export, and import where applicable.
- [ ] Confirm a cancelled import does not leave partially imported rows.
- [ ] Start another operation after cancellation or failure and confirm the controls return to their normal state.
- [ ] Confirm normal use does not produce cross-thread GUI exceptions.

### Network and integration

- [ ] Start the server and connect at least two clients.
- [ ] Log in and request a monthly summary and recent transactions.
- [ ] Send chat messages between clients and broadcast a message from the server.
- [ ] Add a transaction through a client and verify the other connected clients receive a notice.
- [ ] Save an expense that exceeds a budget limit and verify an alert is displayed.
- [ ] Disconnect one client and confirm the others continue working.
- [ ] Stop and restart the server, then reconnect the clients.
- [ ] Test an incorrect address, incorrect port, occupied port, and empty inputs; verify friendly errors and no application crash.

---

*MyFinance — Team 22 · CS 312 Modern Development Tools.*