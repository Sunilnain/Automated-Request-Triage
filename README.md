# Automated Request Triage

![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)
![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core-MVC-512BD4)
![SQLite](https://img.shields.io/badge/Database-SQLite-003B57?logo=sqlite&logoColor=white)
![Google Gemini](https://img.shields.io/badge/AI-Google%20Gemini-4285F4?logo=google&logoColor=white)
![Bootstrap 5](https://img.shields.io/badge/UI-Bootstrap%205.1%20(Dark%20Theme)-7952B3?logo=bootstrap&logoColor=white)

A .NET 8 ASP.NET Core MVC proof of concept that turns employee support requests into structured ticket drafts using **Google Gemini**, then routes each draft to the right team admin for human review. Only approved tickets enter the team's queue.

---

## Table of Contents

- [Features](#features)
- [How It Works](#how-it-works)
- [Tech Stack](#tech-stack)
- [Prerequisites](#prerequisites)
- [Getting Started](#getting-started)
- [Configuration](#configuration)
- [Roles & Routes](#roles--routes)
- [Triage Classification](#triage-classification)
- [Project Structure](#project-structure)
- [Running Checks](#running-checks)
- [Security & Known Limitations](#security--known-limitations)
- [License](#license)

---

## Features

- **AI-assisted request triage:** Calls Google Gemini (`generateContent` with a JSON response schema) to suggest a title, summary, category, priority, target team, and rationale.
- **Human-in-the-loop review:** Team admins can edit every proposed field before approving or rejecting a draft. Decisions are final and prevent duplicate/concurrent completion.
- **Authentication & role-based access:** Cookie authentication (8-hour sliding expiration, `HttpOnly`, `SameSite=Lax`) with self-service registration, password hashing via ASP.NET Core Identity's `PasswordHasher`, and an optional admin access code to register as a team admin.
- **Team-scoped queues:** Each `TeamAdmin` only sees the overview, pending drafts, review pages, and approved ticket queue for their own team. Employees see only their own submitted requests.
- **Persistent local storage:** Uses Entity Framework Core with SQLite (`App_Data/triage.db`) so tickets and registered accounts persist across restarts without an external database server.
- **Fail-safe triage:** If `Gemini:ApiKey` is missing or the API returns an error, timeout, or invalid JSON, submission fails cleanly with a user-facing error and nothing is saved.
- **Dark-mode responsive UI:** Built with Bootstrap 5.1, Bootstrap Icons, jQuery, and a custom dark slate & blue/indigo theme in `wwwroot/css/site.css`. All frontend assets are bundled locally (no runtime CDN calls).

---

## How It Works

```mermaid
flowchart LR
    E["Employee submits request"] --> G["GeminiTriageService"]
    G -->|"Valid structured draft"| DB[("SQLite (Pending Review)")]
    G -->|"Missing key / error"| ERR["Error shown (not saved)"]
    DB --> A["Team Admin reviews draft"]
    A -->|"Edit & Approve"| Q["Team Ticket Queue (Approved)"]
    A -->|"Reject"| R["Rejected (excluded from queue)"]
```

---

## Tech Stack

| Layer | Technology |
| --- | --- |
| Framework | ASP.NET Core MVC (.NET 8) |
| AI Triage | Google Gemini REST API (`gemini-2.5-flash` default) |
| Persistence | Entity Framework Core + SQLite (`Microsoft.EntityFrameworkCore.Sqlite` 8.0) |
| Auth | Cookie Authentication + `PasswordHasher<AppUser>` |
| Frontend | Razor Views, Bootstrap v5.1.0, Bootstrap Icons, jQuery, custom dark CSS |
| Verification | Standalone executable check project (`tests/TriageChecks.csproj`) |

---

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- A [Google Gemini API key](https://aistudio.google.com/)
- Modern web browser

> No external database server or Node.js build step is required.

---

## Getting Started

### 1. Clone the repository

```bash
git clone https://github.com/<your-username>/<your-repo>.git
cd <your-repo>
```

### 2. Configure secrets

The project already has a `UserSecretsId` configured in `AutomatedRequestTriage.csproj`. Set the required secrets for local development (never commit keys or passwords to git):

```bash
dotnet user-secrets set "Gemini:ApiKey" "<your-gemini-api-key>"
dotnet user-secrets set "Auth:DemoPassword" "<demo-password>"
dotnet user-secrets set "Auth:AdminSignupCode" "<admin-signup-code>"
```

Alternatively, pass them as environment variables using `__` as the separator (`Gemini__ApiKey`, `Auth__DemoPassword`, `Auth__AdminSignupCode`).

### 3. Build and run

```bash
dotnet build
dotnet run
```

Or run with an explicit URL and environment:

```powershell
# PowerShell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --no-launch-profile --urls http://localhost:5080
```

```bash
# Bash / macOS / Linux
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile --urls http://localhost:5080
```

Default `launchSettings.json` URLs:
- HTTP: `http://localhost:5213`
- HTTPS: `https://localhost:7293`

### 4. Walk through the demo flow

1. Open the app — unauthenticated users are redirected to **Sign in**.
2. Sign in with a configured seed account (listed on the login screen in Development) or register a new **Employee** account (or a **TeamAdmin** account using `Auth:AdminSignupCode`).
3. Go to **Submit Request** and describe an issue (10–4,000 characters), e.g. *"I cannot log in and have a customer meeting in 30 minutes."*
4. Sign in as the matching team's admin and open **Overview** or **Review Drafts**.
5. Review Gemini's proposed title, summary, category, priority, team, and rationale. Edit any field if needed, then click **Approve ticket** or **Reject draft**.
6. Approved tickets appear in **Ticket Queue** (filterable by category and priority); rejected drafts never enter the queue.
7. Delete `App_Data/triage.db` whenever you want to reset local data.

---

## Configuration

Settings live in `appsettings.json` and can be overridden via `appsettings.Development.json`, `dotnet user-secrets`, or environment variables:

| Key | Default | Description |
| --- | --- | --- |
| `Gemini:ApiKey` | `""` | **Required.** Google Gemini API key. |
| `Gemini:Model` | `"gemini-2.5-flash"` | Gemini model used for triage. |
| `Gemini:TimeoutSeconds` | `20` | Request timeout for the Gemini HTTP call. |
| `Database:Path` | `"App_Data/triage.db"` | Path to the SQLite database file (relative to content root). |
| `Auth:DemoPassword` | `""` | Shared password for seed accounts in `Auth:Users`. Seed accounts cannot sign in while empty. |
| `Auth:AdminSignupCode` | `""` | Access code required to register a `TeamAdmin` account. Admin sign-up is disabled while empty. |
| `Auth:UsersFile` | `"App_Data/users.json"` | Legacy JSON account file imported once into SQLite if the `Users` table is empty. |
| `Auth:Users` | *(list)* | Optional seed accounts (`Email`, `Name`, `Role`, and `Team` for admins). |

> **Tip:** Keep `appsettings.Development.json` out of public repositories if it contains local passwords or access codes.

---

## Roles & Routes

Every endpoint requires authentication unless marked `[AllowAnonymous]`.

| Route | Access | Purpose |
| --- | --- | --- |
| `/Account/Login` | Anonymous | Sign in with email and password |
| `/Account/Register` | Anonymous | Create an Employee or TeamAdmin account |
| `/Account/Logout` | Authenticated (`POST`) | Sign out |
| `/Account/AccessDenied` | Anonymous | Shown when access is denied |
| `/Home/Index` | Authenticated | Team admin overview dashboard (redirects employees to `/Requests/Mine`) |
| `/Requests/Submit` | Authenticated | Submit a new support request |
| `/Requests/Mine` | Authenticated | View your own submitted requests and statuses |
| `/Requests/Drafts` | `TeamAdmin` | View pending drafts routed to your team |
| `/Requests/Review/{id}` | `TeamAdmin` | Inspect original request, edit draft, approve or reject |
| `/Tickets/Index` | `TeamAdmin` | Approved ticket queue for your team (filter by category/priority) |
| `/Home/Privacy`, `/Home/Error` | Anonymous | Privacy placeholder and error page |

---

## Triage Classification

`ITriageService` is the abstraction boundary; `GeminiTriageService` is the active implementation registered in `Program.cs`. Request text is treated as untrusted data inside the system prompt.

| Field | Values |
| --- | --- |
| **Category** | `Bug`, `AccessRequest`, `HRRequest`, `GeneralSupport` |
| **Support Team** | `Engineering` (bugs), `ITSupport` (access), `HRSupport` (HR), `AnalyticsSupport` (general/reporting) |
| **Priority** | `High` (blocked / time-sensitive), `Medium` (default), `Low` (explicitly no rush) |
| **Status** | `PendingReview`, `Approved`, `Rejected` |

*(A commented-out `Services/RuleBasedTriageService.cs` is kept in the repository solely as an optional future fallback.)*

---

## Project Structure

```text
AutomatedRequestTriage/
├── Controllers/
│   ├── AccountController.cs      # Login, registration, logout, access denied
│   ├── HomeController.cs         # Admin overview dashboard, privacy, error
│   ├── RequestsController.cs     # Submit, My Requests, Drafts, Review
│   └── TicketsController.cs      # Approved team ticket queue + filters
├── Models/
│   ├── ErrorViewModel.cs
│   ├── Ticket.cs                 # Enums, records, form inputs & validation
│   └── User.cs                   # Roles, auth inputs, claims helpers
├── Services/
│   ├── AppDbContext.cs           # EF Core SQLite context & DbSetup
│   ├── GeminiTriageService.cs    # Gemini API triage client & schema validation
│   ├── ITriageService.cs         # Triage contract & exception type
│   ├── RuleBasedTriageService.cs # Commented-out fallback reference
│   ├── TicketStore.cs            # Ticket persistence & decision concurrency
│   └── UserStore.cs              # Seed accounts, hashing, registration, legacy import
├── Views/                        # Razor views (Account, Home, Requests, Tickets, Shared)
├── wwwroot/
│   ├── css/site.css              # Custom dark slate & blue/indigo theme
│   ├── js/site.js
│   └── lib/                      # Bundled Bootstrap 5.1, Icons, jQuery, validation
├── tests/
│   ├── Program.cs                # Executable behavior checks (stubbed HTTP)
│   └── TriageChecks.csproj
├── Program.cs                    # DI, auth, routing, SQLite initialization
├── appsettings.json              # Base configuration
└── AutomatedRequestTriage.csproj
```

---

## Running Checks

Run the standalone check suite (covers stubbed Gemini responses, model validation, account auth/registration, legacy user import, edits, rejection, and concurrent decisions):

```bash
dotnet run --project tests/TriageChecks.csproj
```

---

## Security & Known Limitations

- **Proof-of-concept auth model:** Seed accounts share a single `Auth:DemoPassword`, and admin self-signup relies on a single `Auth:AdminSignupCode`. Replace `UserStore` with a real identity provider for production use.
- **Data sent to Gemini:** Submitted request descriptions are sent to Google's Gemini API. Do not enter confidential or sensitive personal data.
- **AI accuracy:** Classifications are suggestions only and can be incorrect—human review is mandatory before any ticket enters a queue.
- **Single-instance SQLite:** The database is initialized via `EnsureCreated`. Future schema changes require EF Core migrations, and SQLite is not intended for scaled-out multi-instance deployments.
- **Final decisions & UTC timestamps:** Approve/reject decisions cannot be reopened, there is no audit log, email notification, or external ticketing integration, and timestamps are shown in UTC.
- **No public deployment hardening:** Anti-forgery tokens, server/client validation, and Razor HTML encoding are enabled, but additional hardening (rate limiting, CSP, secret management, HTTPS certificates) is recommended before exposing externally.

---

## Screenshots

> Add screenshots of your deployed/local app here before publishing (e.g., `docs/overview.png`, `docs/review.png`).

| Overview | Review Draft |
| --- | --- |
| *Screenshot placeholder* | *Screenshot placeholder* |

---

## License

This project currently has no license specified. Add a `LICENSE` file (e.g., MIT) before publishing if you want others to reuse it.
