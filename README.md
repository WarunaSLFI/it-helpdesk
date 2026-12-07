# IT Helpdesk

[![CI](https://github.com/WarunaSLFI/it-helpdesk/actions/workflows/ci.yml/badge.svg)](https://github.com/WarunaSLFI/it-helpdesk/actions/workflows/ci.yml)

A ticket system for IT support. Users report problems, support agents pick them up, and every ticket has a deadline based on its priority (SLA). Changes show up **live** in every open browser, and staff get a **reports page** with SLA and workload charts.

**Stack:** ASP.NET Core (.NET 11) · Angular 22 · PostgreSQL · SignalR · EF Core · xUnit · Playwright · Docker · GitHub Actions

**[Try the live demo](https://it-helpdesk-production-f4fedb16.up.railway.app)** · one-click demo accounts for a **user**, a **support agent** and an **admin**. It sleeps when idle, so the first load can take a few seconds.

**[API docs](https://it-helpdesk-production-f4fedb16.up.railway.app/docs)** · every endpoint with who can call it, request and response types, and a "try it" button (sign in with `POST /api/auth/demo` first). The raw OpenAPI document is at [`/openapi/v1.json`](https://it-helpdesk-production-f4fedb16.up.railway.app/openapi/v1.json).

> Tip: open the demo in two windows, sign in as the user in one and the agent in the other, and watch tickets, replies and status changes appear without a reload.

<p align="center"><img src="docs/demo.gif" alt="A user reports a problem. The support agent sees it appear in the queue, assigns it, replies and resolves it, and the user's page updates live." width="900"></p>
<p align="center"><em>A user and a support agent side by side: the ticket, the reply and the status change all appear live, without a reload.</em></p>

## Screenshots

<p>
  <a href="./docs/screenshots/reports.webp"><img src="./docs/screenshots/reports.webp" alt="Reports page with created vs resolved chart, SLA by priority, open tickets by category and agent workload" width="840"></a>
</p>
<p>
  <a href="./docs/screenshots/ticket.webp"><img src="./docs/screenshots/ticket.webp" alt="Ticket page with conversation, internal note, status controls and history log" width="610"></a>
  <a href="./docs/screenshots/mobile.webp"><img src="./docs/screenshots/mobile.webp" alt="User's ticket list on a phone" width="220"></a>
</p>

## Features

- **Roles:** user, support agent, admin. Users only see their own tickets.
- **Tickets** with category, priority and status (Open → In progress → Waiting for user → Resolved → Closed)
- **SLA deadlines:** Urgent 4 h, High 8 h, Medium 24 h, Low 72 h. Overdue tickets are flagged in red.
- **Live updates (SignalR):** new tickets, replies and status changes appear on their own. A dot in the top bar shows Live / Offline.
- **Reports for staff:** created vs resolved per day, SLA met overall and by priority, open tickets by category, and workload per agent with overdue flags. 7, 14 or 30 days, with a table view.
- **Conversation** on each ticket, plus **internal notes** that only support staff can see
- **History log** of every change (status, priority, assignee)
- When a ticket is *waiting for the user* and the user replies, it goes back to *in progress* by itself
- **Dashboard** numbers, search by title or `#id`, filters by priority and assignee
- Works on phones

## Architecture

```mermaid
flowchart LR
  subgraph Browser["Angular 22 · client/"]
    Pages["pages/<br/>queue, ticket, reports"] --> Core["core/<br/>Api, Auth, Live"]
    Pages --> Charts["charts/<br/>SVG chart components"]
  end

  subgraph Server["ASP.NET Core · server/Helpdesk.Api"]
    Endpoints["Endpoints/<br/>auth, tickets, stats, reports"] --> Domain["Domain/<br/>entities, SLA rules"]
    Endpoints --> Hub["Realtime/<br/>TicketHub + notifier"]
    Endpoints --> Data["Data/<br/>EF Core, migrations, seed"]
  end

  DB[("PostgreSQL")]

  Core -- "REST + session cookie" --> Endpoints
  Hub -. "WebSocket: ticket #id changed" .-> Core
  Data --> DB
```

| Folder | What it holds |
| --- | --- |
| `server/Helpdesk.Api/Domain` | Entities and the SLA rules (plain C#, no framework code) |
| `server/Helpdesk.Api/Endpoints` | Minimal API endpoints: auth, tickets, stats, reports |
| `server/Helpdesk.Api/Realtime` | SignalR hub and the notifier the endpoints call after a change |
| `server/Helpdesk.Api/OpenApi` | OpenAPI document setup: overview, session cookie, who can call each endpoint |
| `server/Helpdesk.Api/Data` | DbContext, code-first migrations, demo data |
| `server/Helpdesk.Tests` | Unit, API and real-time tests (each test class gets its own throw-away database) |
| `client/src/app/core` | Typed API client, auth state and guards, live connection |
| `client/src/app/pages` | One standalone component per screen |
| `client/src/app/charts` | Reusable SVG chart components |
| `e2e/` | Playwright end-to-end tests |

## Design decisions

- **Live updates send an id, not data.** The hub only says "ticket #12 changed". The browser then reloads through the normal REST endpoint, so the same access rules decide what each person sees, and nothing private is pushed by accident. Internal notes are announced to staff only.
- **Groups instead of per-ticket subscriptions.** Each connection joins either the `staff` group or its own `user-{id}` group when it connects. The server never has to track which page a browser has open.
- **Reloads are debounced.** A burst of changes (for example an agent changing status and assignee) causes one reload, not several.
- **Charts are plain SVG.** No chart library: two small Angular components, so the bundle stays small and the charts follow the app's own styles. Colors were checked for color-blind separation, values are written next to the bars, and the daily chart has a table view.
- **Security by default.** Every ticket query is filtered by the signed-in user's role, other users' tickets return 404 (not 403) so ids don't leak, internal notes are removed from responses for non-staff, the session is an HttpOnly SameSite=Strict cookie, and logins are rate-limited.
- **Logs you can follow.** Outside development, logs are JSON lines. Each API request writes one line (method, path, route, status, time, user id) and every line of a request shares its request id. The same id is in the `X-Request-Id` header and in every error response (`requestId`), so a user can quote it. Query strings, request bodies, emails and passwords are never logged.
- **Error tracking when it's switched on.** With `SENTRY_DSN` set, unhandled errors are sent to Sentry, tagged with the request id and without personal data. Without it, Sentry isn't started.

## Testing

| Layer | Tool | What it covers |
| --- | --- | --- |
| Unit | xUnit | SLA rules, connection string parsing |
| API | xUnit + `WebApplicationFactory` | Every endpoint against a real PostgreSQL database: roles, validation, access rules, reports |
| API docs | xUnit | The OpenAPI document lists every endpoint with a summary, typed responses and its access rule |
| Logging | xUnit + in-memory logger | One log line per request with its request id, the id in error responses, a 500 logged with its request id, and no emails, passwords or search text in the logs |
| Real-time | xUnit + SignalR client | Who receives which live event (staff, owner, other users, internal notes) |
| End-to-end | Playwright | Two browsers (user and agent) going through the whole ticket lifecycle with live updates, plus the reports page |

All three run in GitHub Actions on every push. The end-to-end job starts the real API serving the built Angular app on a PostgreSQL service container.

## Run locally

Requirements: .NET 11 SDK, Node.js 22, Docker.

```bash
docker compose up -d                          # PostgreSQL on port 5435
cd server/Helpdesk.Api && dotnet run --urls http://localhost:5080   # API docs: http://localhost:5080/docs
cd client && npm install && npx ng serve      # http://localhost:4200 (proxies /api and the WebSocket to :5080)
```

The database tables and demo data (including two weeks of finished tickets for the reports) are created on first start.

Run the tests:

```bash
dotnet test                                   # unit, API and real-time tests

cd client && npm ci && npx ng build           # end-to-end tests use the built app
cd ../e2e && npm ci && npx playwright install chromium
npx playwright test                           # starts the API by itself
```

## Deploy

`Dockerfile` builds the Angular app and the API into one image. Set `DATABASE_URL` (a `postgres://` URL works) and the app applies migrations on start. `SENTRY_DSN` is optional and turns on error tracking. SignalR uses the same origin and port, so no extra setup is needed behind Railway's proxy.
