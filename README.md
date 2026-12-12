# MyFinance — Personal Finance Management System

**Course:** CS 312 — Modern Development Tools  
**Project type:** C# Windows Forms, SQL Server (ADO.NET), multithreaded TCP client/server  
**Framework:** .NET 10 · Visual Studio solution `MyFinance.slnx`

MyFinance is a desktop application for tracking income, expenses and budgets, with reports and charts. This version adds **multithreading / asynchronous programming** (background reports, CSV import/export) and a **TCP client/server module** that sends transaction updates and budget alerts between the application, a server and other clients.

## Contents

- [Features and solution layout](#solution-layout)
- [Requirements](#requirements)
- [Database setup](#database-setup)
- [Build and run](#build-and-run)
- [Starting the server](#starting-the-server)
- [Connecting a client](#connecting-a-client)
- [Multithreading and asynchronous programming](#multithreading-and-asynchronous-programming-part-i)
- [Network application](#network-application-part-ii)
- [Screenshots](#screenshots)
- [Security notes and known limitations](#security-notes-and-known-limitations)
- [Testing checklist](#testing-checklist)

## Solution layout

```
MyFinance.slnx
├── MyFinanceApp/        Main Windows Forms application (login, dashboard, income, expenses, budget, reports, network)
│   ├── Data/            ADO.NET layer (FinanceRepository, DbConfig, PasswordHasher, Session)
│   ├── Services/        ReportService (background work), NetworkHub (connection to the server)
│   └── Controls/        MonthlyChartPanel (GDI+ chart), RoundedPanel
├── MyFinance.Server/    TCP Server (Windows Forms) – uses the same database layer
├── MyFinance.Client/    TCP Client (Windows Forms)
├── MyFinance.Network/   Shared TCP engine: message framing, TcpFinanceServer, TcpFinanceClient (no UI code)
├── Shared/UiThread.cs   Thread-safe UI helper (InvokeRequired / BeginInvoke) shared by the three Windows Forms projects
└── Database/            CreateDatabase.sql, InsertSampleData.sql, SampleImport.csv

```

## Requirements

- Windows, **.NET 10 SDK**, Visual Studio with the *.NET desktop development* workload
- SQL Server / LocalDB (NuGet package `Microsoft.Data.SqlClient` is restored automatically)

## Database setup

1. Open SQL Server Management Studio (or Visual Studio SQL Server Object Explorer) and connect to your instance.
2. Run `Database/CreateDatabase.sql` (creates `PersonalFinanceDB` and all tables).
3. Configure the database connection in `MyFinanceApp/Data/DbConfig.cs`, or set the `MYFINANCE_CONNECTION` environment variable to a complete SQL Server connection string. The main application and the server use this configuration. Keep credentials out of source control.
4. **Optional:** run `Database/InsertSampleData.sql` if you want the sample records supplied with the project. Review the script first and use it with a fresh/demo database; do not run it against data you need to preserve.
5. Run the main application and **Register** a user. Passwords are stored as PBKDF2 hashes. The application creates the user's default account and categories automatically.

`Database/SampleImport.csv` serves a different purpose: it is an example file to import through the Reports interface. It is not a database-creation script.

## Build and run

1. Open `MyFinance.slnx` in Visual Studio and restore packages.
2. Right-click the solution → *Configure Startup Projects* → **Multiple startup projects**: `MyFinance.Server`, `MyFinanceApp` and `MyFinance.Client` → *Start*. (Or run each project separately.)
3. Or from the command line: `dotnet build MyFinance.slnx`, then run each project with `dotnet run --project <project folder>`.

## Starting the server

1. Run **MyFinance.Server**.
2. Keep the defaults — address `0.0.0.0` (all network cards), port `5000` — and press **Start Server**. The status shows *Listening on port 5000*; the log shows *Server Started* and *Server Listening*.
3. The server window lists connected clients, shows the activity log, and can **broadcast** a message to all clients. **Stop Server** closes every connection safely; the server can be started again.

## Connecting a client

- **MyFinance.Client**: enter the server address and port, press **Connect**, then **Login** with a MyFinance account.&#x20;
  - Same computer: address `127.0.0.1` (localhost / loopback), port `5000`.
  - Another computer on the same network: use the server computer's IPv4 address (for example `192.168.1.20`) and allow port 5000 in the Windows firewall.
- **MyFinance application**: open the **Network** page, enter the same address and port, press **Connect**.

### What the network module does

| Client sends                               | Server does                                                | Reply / push                                       |
| ------------------------------------------ | ---------------------------------------------------------- | -------------------------------------------------- |
| `HELLO` / `LOGIN email password`           | identifies the client; LOGIN checks the user in SQL Server | `OK` / `ERROR`                                     |
| `SUMMARY [yyyy-MM]`                        | reads income/expense totals from the database              | `SUMMARY month income expenses net`                |
| `RECENT n`                                 | reads the latest transactions                              | `RECENT n` + `TXROW` lines                         |
| `ADD type amount category [description]`   | saves the transaction (one SQL transaction)                | `OK`, others get a `NOTICE`                        |
| `TX …` (sent by the main app after saving) | notifies the other clients; checks the budgets             | `NOTICE` to others, `ALERT` to the user's sessions |
| `ALERTS`                                   | finds budgets already exceeded                             | `ALERT` lines                                      |
| `CHAT text`                                | broadcasts to every other client                           | `OK` + `CHAT` push                                 |
| `PING`, `BYE`                              | —                                                          | `PONG`, `OK`                                       |

Every saved Income/Expense in the main application is sent to the server automatically while the application is connected. When an expense pushes a budget over its limit, the server sends a **budget alert** to that user's sessions.

## Security notes and known limitations

This is an academic project, not a production-ready financial system. The current networking implementation has important security limitations:

- **No TLS:** TCP messages are not encrypted. The `LOGIN` command sends the password over the network without transport encryption. Do not use real credentials or expose the server to an untrusted network.
- **`HELLO` identity is trusted:** The main application's `HELLO` message includes a user ID, and the server currently associates that ID with the connection without independently verifying the user's identity at that step. A client that can reach the server may be able to claim another user's ID. Account-scoped actions and notifications therefore need stronger server-side authentication and authorization before this design is suitable for real users.
- **Production hardening is required:** Use TLS, authenticate every client through a server-verified mechanism, issue and validate secure session tokens, and enforce authorization for every user-scoped command. Avoid storing or transmitting real financial credentials while these limitations remain.

## Multithreading and asynchronous programming (Part I)

| Requirement                             | Where                                                                                                                                                                                                                                 |
| --------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| UI thread vs worker threads, `Task.Run` | `Services/ReportService.cs` – report generation, CSV import/export; `Form1.DashboardPage.cs` – totals loaded in the background                                                                                                        |
| `async` / `await`, async event handlers | `Form1.ReportsPage.cs` (`Generate`, `Export`, `Import`), `Form1.NetworkPage.cs`, server/client forms                                                                                                                                  |
| Responsive GUI                          | Reports page stays usable (window can be moved, other pages opened) while a report is generated or a file is imported                                                                                                                 |
| Thread-safe GUI updates                 | `IProgress<T>` / `Progress<T>` for progress; `InvokeRequired` + `BeginInvoke` in `Shared/UiThread.cs` for network events. Cross-thread checking is never disabled                                                                     |
| Progress reporting                      | `ProgressBar`, status label and percentage; states *Ready / Processing / Completed / Cancelled / Failed*                                                                                                                              |
| Cancellation                            | `CancellationTokenSource` / `CancellationToken`; **Cancel** button; `ThrowIfCancellationRequested`, `OperationCanceledException`; partial export file is deleted and an import is **rolled back**; the operation can be started again |
| Synchronization                         | `ReportService.GenerateReportAsync`: month queries run in parallel (max 3 at once) and add to shared totals/lists inside `lock`; server client list and `TcpFinanceClient`/`ClientConnection` write locks (`SemaphoreSlim`)           |
| Exception handling                      | `try / catch / finally` everywhere; cancellation handled separately from errors; GUI restored in `finally`; no empty catch blocks                                                                                                     |
| Database transactions                   | `FinanceRepository.ImportTransactions`, `AddTransactionQuick` (`SqlTransaction`, commit / rollback)                                                                                                                                   |

**Try it:** Reports → *Import CSV* → choose `Database/SampleImport.csv` → *Cancel* mid-way (nothing is saved) or let it finish; then *Generate report* / *Export CSV*.

## Network application (Part II)

- **TCP client/server architecture** — `TcpListener` + `AcceptTcpClientAsync` (server), `TcpClient` + `ConnectAsync` (client), `NetworkStream` + `ReadAsync` / `WriteAsync`.
- **Message framing** — each message = 4-byte length + UTF-8 payload (`Encoding.UTF8.GetBytes / GetString`), so one TCP stream carries many separate messages (`MyFinance.Network/NetMessage.cs`).
- **Continuous, bidirectional communication** — asynchronous receive loop on both sides; one connection for the whole session; remote disconnection is detected.
- **Multi-client server** — every client runs in its own `Task`; the client list is protected by `lock`; writes to one client are serialized by a `SemaphoreSlim`; one client leaving does not affect the others.
- **Echo / response / broadcast** — request/reply for every command, server broadcast to all clients, notices to other clients, budget alerts.
- **GUIs** — server: start/stop, port, status, connected clients, log, broadcast; client: address, port, connect/disconnect, login, actions, history; main app: *Network* page.
- **Input validation** — empty address, invalid port, empty message, sending while disconnected, starting a running server, connecting while connected, invalid amount/category; buttons are enabled/disabled by state.
- **Exception handling** — `SocketException` (server not running, wrong address/port, port already in use), `IOException`, `OperationCanceledException`, timeout (6 s); GUI and connection state are restored after every failure.
- **Graceful shutdown** — closing a window disconnects the client / stops the server (listener stopped, receive loops cancelled, sockets closed).

## Screenshots

Screenshots make the repository easier to understand at a glance. Add captured application images under `docs/screenshots/` and keep filenames descriptive. Suggested captures:

- `dashboard.png` — main dashboard and monthly financial summary.
- `budget-planning.png` — budget creation and spending progress.
- `financial-reports.png` — report chart, monthly table, and export/import controls.
- `server.png` — server status, connected clients, and activity log.
- `client.png` — standalone client connection and message/transaction controls.

After adding the images, enable the relevant Markdown embeds below. The references are intentionally commented out until the screenshot files are committed, so the README does not display broken images.

<!--
![MyFinance dashboard](docs/screenshots/dashboard.png)
![Budget planning](docs/screenshots/budget-planning.png)
![Financial reports](docs/screenshots/financial-reports.png)
![TCP server](docs/screenshots/server.png)
![Standalone TCP client](docs/screenshots/client.png)
-->

## Testing checklist

1. Start the server, connect two clients (e.g. two `MyFinance.Client` windows, or one client + the main app) — the server lists both.
2. In one client press *Login*, then *This month* and *Recent transactions*; add a transaction — the other client shows a notice.
3. Send a chat message from one client — the other receives it; broadcast a message from the server window — all receive it.
4. Create a small budget in the main app, then add an expense above the limit (main app or client) — a **budget alert** appears.
5. Disconnect one client — the other keeps working. Stop the server while clients are connected — they show *Disconnected*. Start it again and reconnect.
6. Try a wrong port / address, a busy port (start two servers on 5000), empty fields — messages appear, nothing crashes.
7. Reports: generate, cancel, generate again, export, import `SampleImport.csv`.

---

*MyFinance — CS 312 Modern Development Tools project.*
