# IT Helpdesk

A ticket system for IT support. Users report problems, support agents pick them up, and every ticket has a deadline based on its priority (SLA). Built with **ASP.NET Core (.NET 11)**, **Angular 22** and **PostgreSQL**.

**Live demo:** https://it-helpdesk-production-f4fedb16.up.railway.app
(it sleeps when idle, so the first load can take a few seconds)

> Try it with one click: the login page has demo accounts for a **user**, a **support agent** and an **admin**.

## Features

- **Roles:** user, support agent, admin. Users only see their own tickets.
- **Tickets** with category, priority and status (Open → In progress → Waiting for user → Resolved → Closed)
- **SLA deadlines:** Urgent 4 h, High 8 h, Medium 24 h, Low 72 h. Overdue tickets are flagged in red.
- **Conversation** on each ticket, plus **internal notes** that only support staff can see
- **History log** of every change (status, priority, assignee)
- When a ticket is *waiting for the user* and the user replies, it goes back to *in progress* by itself
- **Dashboard** with active, overdue, unassigned and "assigned to me" counts
- Search by title or `#id`, filter by priority and assignee
- Works on phones

## Tech stack

| Part | Tools |
| --- | --- |
| API | ASP.NET Core 11 minimal APIs, C# |
| Database | PostgreSQL 17, Entity Framework Core 11 (code-first migrations) |
| Auth | Cookie session (HttpOnly, SameSite=Strict), BCrypt password hashing, role-based policies, rate-limited login |
| Frontend | Angular 22 (standalone components, signals, `resource()`), plain CSS, Lato |
| Tests | xUnit, `WebApplicationFactory` integration tests against a real PostgreSQL database |
| CI / hosting | GitHub Actions, Docker (single container), Railway |

## How it works

```
Angular app ──HTTP + cookie──► ASP.NET Core API ──EF Core──► PostgreSQL (schema "helpdesk")
   (served by the API from wwwroot in production)
```

- `server/Helpdesk.Api/Domain` – entities and the SLA rules
- `server/Helpdesk.Api/Endpoints` – auth, tickets, stats
- `server/Helpdesk.Api/Data` – DbContext, migrations, demo data
- `server/Helpdesk.Tests` – unit and API tests (each test class gets its own throw-away database)
- `client/src/app` – Angular pages, API service and auth guard

Security notes: every ticket query is filtered by the signed-in user's role, other users' tickets return 404, internal notes are removed from responses for non-staff users, and the cookie signing keys are stored in the database so logins survive restarts.

## Run locally

Requirements: .NET 11 SDK, Node.js 22, Docker.

```bash
docker compose up -d                          # PostgreSQL on port 5435
cd server/Helpdesk.Api && dotnet run --urls http://localhost:5080
cd client && npm install && npx ng serve      # http://localhost:4200 (proxies /api to :5080)
```

The database tables and demo data are created on first start.

Run the tests:

```bash
dotnet test
```

## Deploy

`Dockerfile` builds the Angular app and the API into one image. Set `DATABASE_URL` (a `postgres://` URL works) and the app applies migrations on start.
