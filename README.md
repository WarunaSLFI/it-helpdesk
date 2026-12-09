# IT Helpdesk

[![CI](https://github.com/WarunaSLFI/it-helpdesk/actions/workflows/ci.yml/badge.svg)](https://github.com/WarunaSLFI/it-helpdesk/actions/workflows/ci.yml)

A ticket system for IT support. Users report problems, support agents pick them up, and every ticket has a deadline based on its priority (SLA). Changes show up **live** in every open browser, and staff get a **reports page** with SLA and workload charts.

**Stack:** ASP.NET Core (.NET 11) · Angular 22 · PostgreSQL · SignalR · EF Core · xUnit · Playwright · Docker · GitHub Actions · Terraform (Azure)

## Highlights

- **Backend:** ASP.NET Core minimal APIs on .NET 11, EF Core code-first migrations, PostgreSQL, role-based access (user, agent, admin)
- **Frontend:** Angular 22 with standalone components, live updates over SignalR (WebSockets), charts in plain SVG
- **Reliable emails:** a transactional outbox and a queue (Azure Service Bus on Azure), with retries and a dead-letter queue ([why](#why-a-queue-and-an-outbox))
- **Azure:** Container Apps, PostgreSQL flexible server and Service Bus in Poland Central, about $0 a month
- **Infrastructure as code:** every Azure resource is in [Terraform](infra/README.md), including a $10 budget alert and a guard against the wrong subscription
- **CI/CD:** GitHub Actions runs all tests, pushes the Docker image to `ghcr.io` and deploys to Azure with OIDC (no stored passwords or keys), then runs a smoke test
- **Tests:** 88 xUnit tests (unit, API on a real PostgreSQL, SignalR, messaging) and 5 Playwright end-to-end tests with two browsers

## Live links

- **[Live demo on Railway](https://it-helpdesk-production-f4fedb16.up.railway.app)** · one-click demo accounts for a **user**, a **support agent** and an **admin**. It sleeps when idle, so the first load can take a few seconds.
- **[Same app on Azure](https://ca-helpdesk.wittytree-a816fb6f.polandcentral.azurecontainerapps.io)** · Azure Container Apps with PostgreSQL and Service Bus, set up with Terraform and deployed by GitHub Actions ([how](#cloud-deployment)). It scales to zero when idle, so the first load can take up to a minute.

- **[API docs](https://it-helpdesk-production-f4fedb16.up.railway.app/docs)** · every endpoint with who can call it, request and response types, and a "try it" button (sign in with `POST /api/auth/demo` first). The raw OpenAPI document is at [`/openapi/v1.json`](https://it-helpdesk-production-f4fedb16.up.railway.app/openapi/v1.json).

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
- **Email notifications through a queue:** new tickets, replies and status changes send an email from a background worker, never inside the API request. A transactional outbox makes sure no email is lost, even if the app crashes.
- **Reports for staff:** created vs resolved per day, SLA met overall and by priority, open tickets by category, and workload per agent with overdue flags. 7, 14 or 30 days, with a table view.
- **Conversation** on each ticket, plus **internal notes** that only support staff can see
- **History log** of every change (status, priority, assignee)
- When a ticket is *waiting for the user* and the user replies, it goes back to *in progress* by itself
- **Dashboard** numbers, search by title or `#id`, filters by priority and assignee
- Works on phones

## Architecture

### The big picture

```mermaid
flowchart TB
  Dev(["git push to main"]) --> GHA

  subgraph GHA["GitHub Actions"]
    direction LR
    Tests["API, Angular, e2e<br/>and Terraform checks"] --> Image["Docker image<br/>to ghcr.io"]
    Image --> Deploy["Deploy with OIDC<br/>+ smoke test"]
  end

  Browser["Angular app<br/>in the browser"]

  subgraph Azure["Azure · Poland Central · made with Terraform"]
    direction TB
    subgraph CA["Container Apps (0–1 copies)"]
      direction TB
      API["ASP.NET Core API<br/>+ SignalR hub"]
      Dispatcher["Outbox dispatcher"]
      Worker["Email worker"]
    end
    PG[("PostgreSQL<br/>flexible server")]
    SB[["Service Bus queue<br/>ticket-notifications"]]
    Logs["Log Analytics"]
  end

  subgraph Railway["Railway · demo"]
    direction LR
    RApp["Same Docker image<br/>in-memory queue"]
    RDB[("PostgreSQL")]
  end

  Browser -- "REST + cookie" --> API
  API -. "SignalR over WebSockets:<br/>ticket #id changed" .-> Browser
  API -- "ticket change + outbox row<br/>in one transaction" --> PG
  PG -. "unsent rows" .-> Dispatcher
  Dispatcher -- "managed identity" --> SB
  SB --> Worker
  Worker -- "reads the ticket" --> PG
  Worker --> Mail["Email sender<br/>(logs only for now)"]
  CA -. "JSON logs" .-> Logs
  Deploy -- "new image" --> CA
  RApp --> RDB
```

The same Docker image runs in both places. On Railway the queue is in memory; on Azure it is Service Bus, so waiting messages survive a restart. The email sender only logs (with a masked address) in both places, so no demo account gets real email.

### Inside the API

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
    Dispatcher["Messaging/Outbox<br/>dispatcher"] --> Queue[["Queue<br/>in-memory or Azure Service Bus"]]
    Queue --> Worker["Messaging/Email<br/>worker"]
  end

  DB[("PostgreSQL<br/>tickets + outbox")]

  Core -- "REST + session cookie" --> Endpoints
  Hub -. "WebSocket: ticket #id changed" .-> Core
  Data -- "ticket change + outbox row<br/>in one transaction" --> DB
  DB -. "unsent rows" .-> Dispatcher
  Worker -- "reads the ticket" --> DB
  Worker --> Mail["Email sender<br/>(logs only by default)"]
```

| Folder | What it holds |
| --- | --- |
| `server/Helpdesk.Api/Domain` | Entities and the SLA rules (plain C#, no framework code) |
| `server/Helpdesk.Api/Endpoints` | Minimal API endpoints: auth, tickets, stats, reports |
| `server/Helpdesk.Api/Realtime` | SignalR hub and the notifier the endpoints call after a change |
| `server/Helpdesk.Api/Messaging` | Ticket emails: outbox and dispatcher, queue (interface + in-memory), email worker and composer |
| `server/Helpdesk.Api/OpenApi` | OpenAPI document setup: overview, session cookie, who can call each endpoint |
| `server/Helpdesk.Api/Data` | DbContext, code-first migrations, demo data |
| `server/Helpdesk.Tests` | Unit, API and real-time tests (each test class gets its own throw-away database) |
| `client/src/app/core` | Typed API client, auth state and guards, live connection |
| `client/src/app/pages` | One standalone component per screen |
| `client/src/app/charts` | Reusable SVG chart components |
| `e2e/` | Playwright end-to-end tests |
| `infra/` | Terraform for the Azure deployment: Container Apps, PostgreSQL, Service Bus, logs, budget alert ([what each part is and costs](infra/README.md)) |

## Design decisions

- **Live updates send an id, not data.** The hub only says "ticket #12 changed". The browser then reloads through the normal REST endpoint, so the same access rules decide what each person sees, and nothing private is pushed by accident. Internal notes are announced to staff only.
- **Groups instead of per-ticket subscriptions.** Each connection joins either the `staff` group or its own `user-{id}` group when it connects. The server never has to track which page a browser has open.
- **Swappable queue and email sender.** The code only knows `IMessageQueue` / `IQueueConsumer` and `IEmailSender`. Locally, in tests and on Railway the queue is in memory and emails are only logged (with a masked address), so nothing needs Azure and no demo account gets real email.
- **Reloads are debounced.** A burst of changes (for example an agent changing status and assignee) causes one reload, not several.
- **Charts are plain SVG.** No chart library: two small Angular components, so the bundle stays small and the charts follow the app's own styles. Colors were checked for color-blind separation, values are written next to the bars, and the daily chart has a table view.
- **Security by default.** Every ticket query is filtered by the signed-in user's role, other users' tickets return 404 (not 403) so ids don't leak, internal notes are removed from responses for non-staff, the session is an HttpOnly SameSite=Strict cookie, and logins are rate-limited.
- **Logs you can follow.** Outside development, logs are JSON lines. Each API request writes one line (method, path, route, status, time, user id) and every line of a request shares its request id. The id is also saved on the outbox row and carried through the queue, so the worker's "email sent" line has the same request id as the API call that caused it. The same id is in the `X-Request-Id` header and in every error response (`requestId`), so a user can quote it. Query strings, request bodies, emails and passwords are never logged.
- **Error tracking when it's switched on.** With `SENTRY_DSN` set, unhandled errors are sent to Sentry, tagged with the request id and without personal data. Without it, Sentry isn't started.

### Why a queue and an outbox?

The problem: when a ticket changes, someone should get an email. Sending an email means talking to an outside server that can be slow or down.

- **Not inside the request.** If the API sent the email while creating the ticket, a slow or broken mail server would make creating a ticket slow or fail. So the API only records "ticket #12 was created" and answers at once. A background worker sends the email later.
- **A queue between them.** The queue holds the message until the worker is ready. If sending fails, the message is tried again (5 times) and then moved to a dead-letter queue to be looked at, so one bad message never blocks the rest. On Azure the queue is Service Bus, so messages wait safely even while the app is asleep or restarting.
- **An outbox, so no email is lost.** Saving the ticket and putting a message on the queue are two separate steps. A crash or a queue outage in between would lose the email. So the message is first saved in an `OutboxMessages` table in the *same database transaction* as the ticket change: both are saved, or neither. A background dispatcher moves waiting rows to the queue and marks them as sent. When the queue is down it retries with growing waits (2 s, 4 s, 8 s … up to 5 min). Rows are locked with `FOR UPDATE SKIP LOCKED`, so two copies of the app never send the same row.
- **Ids, not data.** Like the live updates, the message holds only ids and the kind of change (ticket id, "created", who did it). The worker reads the current ticket from the database, so the email is never out of date and no ticket text sits in the queue.
- **The trade-off.** Delivery is *at least once*: after a crash at exactly the wrong moment an email can be sent twice, but never zero times. For a helpdesk, a rare double email is better than a missed one.
- **Other options.** Sending straight from the endpoint (simple, but slow requests and lost emails when the mail server is down). A queue without an outbox (fast, but an email is lost if the app crashes between saving and sending). A full message library like MassTransit (has an outbox built in, but much more to learn and set up than this app needs).
- **Tested.** Tests cover a failed outbox insert rolling the ticket back, the dispatcher retrying while the queue is down, dead-lettering, and a crash before publish: a new app on the same database still sends the email, once.

## Testing

| Layer | Tool | What it covers |
| --- | --- | --- |
| Unit | xUnit | SLA rules, connection string parsing |
| API | xUnit + `WebApplicationFactory` | Every endpoint against a real PostgreSQL database: roles, validation, access rules, reports |
| API docs | xUnit | The OpenAPI document lists every endpoint with a summary, typed responses and its access rule |
| Logging | xUnit + in-memory logger | One log line per request with its request id, the id in error responses, a 500 logged with its request id, and no emails, passwords or search text in the logs |
| Real-time | xUnit + SignalR client | Who receives which live event (staff, owner, other users, internal notes) |
| Messaging | xUnit + fake email sender | Who gets which email; each endpoint writes the right outbox row (ids only, with the request id); a failed outbox insert rolls the ticket back; the dispatcher retries while the queue is down; retries and dead-lettering; a crash before publish (a new app on the same database still sends the email, once) |
| End-to-end | Playwright | Two browsers (user and agent) going through the whole ticket lifecycle with live updates, plus the reports page |

They all run in GitHub Actions on every push. The end-to-end job starts the real API serving the built Angular app on a PostgreSQL service container.

## Cloud deployment

The app runs in two places from the same Docker image:

- **Railway:** the original demo. Railway builds the image from the repository.
- **[Azure (Poland Central)](https://ca-helpdesk.wittytree-a816fb6f.polandcentral.azurecontainerapps.io):** every resource is written in Terraform in [`infra/`](infra/README.md). Azure is an extra deployment; Railway is unchanged.

### What Terraform creates on Azure

| Resource | In plain words | Cost per month |
| --- | --- | --- |
| Resource group | A folder for everything below. Delete it and it is all gone. | Free |
| Container Apps environment + app | Runs the Docker image (API + Angular). 0.25 vCPU, 0.5 GB, sleeps when nobody uses it, 1 copy at most. | Free within the monthly free grant |
| PostgreSQL flexible server (B1ms, 32 GB) | The database. Smallest size. | Free for 12 months on Azure for Students |
| Service Bus (Basic) + queue | The email queue, with 5 tries and a dead-letter queue. | ≈ $0.01 |
| Log Analytics workspace | Stores and searches the app's JSON logs. Capped at 0.1 GB a day. | Free |
| Managed identities + role assignments | Let the app use the queue, and GitHub Actions update the app, without passwords or keys. | Free |
| Budget alert, $10 | Emails at 50 %, 80 % and 100 % of $10, and when Azure forecasts going over. It warns; it does not stop anything. | Free |

**Expected total: about $0 a month.** Full details, prices and the options not picked are in [`infra/README.md`](infra/README.md).

**The subscription guard.** The account has two Azure subscriptions. The Terraform provider is pinned to one subscription id, and every plan or apply stops with an error if that subscription isn't named "Azure for Students". So nothing can be created in the wrong one by mistake.

### How a change gets to Azure

On every push to `main`, once all tests pass, GitHub Actions pushes the image to `ghcr.io` and rolls it out to Azure. It signs in with **OIDC**: Azure trusts GitHub's short-lived token for this repository's `production` environment, so no password or key is stored in GitHub. After the rollout, a smoke test checks `/api/health` and that a signed-in browser is offered WebSockets for live updates.

On Azure the email queue is **Service Bus** instead of the in-memory queue, so waiting messages survive restarts and scale-to-zero. The app reaches it with its own managed identity, and key-based access is switched off. The same end-to-end tests can run against the deployed app with `E2E_BASE_URL=<url> npx playwright test`. Against Azure they all pass, including the two-browser live-update test, with every browser connected over WebSockets.

### Lessons learned

- **Check what Azure picked for you.** The first Container Apps environment was created without a mode, and Azure made it "Express". Express doesn't support the app's own (system-assigned) managed identity, so deploys were rejected and the app couldn't reach Service Bus. The fix: recreate the environment with Microsoft's `azapi` provider and set the mode by hand (`WorkloadProfiles`, with the serverless Consumption profile). The database and Service Bus were not touched. Now the code says exactly what Azure builds.
- **Read the exact OIDC subject.** The first OIDC sign-in failed because this repository's GitHub token uses the newer subject format with owner and repo ids (`repo:owner@id/repo@id:environment:production`), not the short `repo:owner/repo:...` form. The federated credential now matches the real token.
- **New permissions take a minute.** Right after the app's identity got its Service Bus roles, reading the queue failed for about a minute. The emails simply waited in the queue and were all sent once the roles were active. Nothing was lost, which is the point of the queue.

## Run locally

Requirements: .NET 11 SDK, Node.js 22, Docker.

```bash
docker compose up -d                          # PostgreSQL on port 5435
cd server/Helpdesk.Api && dotnet run --urls http://localhost:5080   # API docs: http://localhost:5080/docs
cd client && npm install && npx ng serve      # http://localhost:4200 (proxies /api and the WebSocket to :5080)
```

The database tables and demo data (including two weeks of finished tickets for the reports) are created on first start.

Optional settings (environment variables, `__` stands for a section):

| Setting | Default | What it does |
| --- | --- | --- |
| `Email__AppUrl` | empty | Public address of the app, for the "open the ticket" link in emails |
| `Messaging__MaxDeliveryCount` | `5` | Tries before a message goes to the dead-letter queue |
| `Messaging__OutboxPollInterval` | `00:00:10` | Safety-net check of the outbox (new rows are sent at once anyway) |
| `Messaging__ServiceBus__Namespace` | empty | Use Azure Service Bus (e.g. `sb-helpdesk-xxxxx.servicebus.windows.net`) instead of the in-memory queue. Signs in with `DefaultAzureCredential` |

Run the tests:

```bash
dotnet test                                   # unit, API and real-time tests

cd client && npm ci && npx ng build           # end-to-end tests use the built app
cd ../e2e && npm ci && npx playwright install chromium
npx playwright test                           # starts the API by itself
```

## Deploy

`Dockerfile` builds the Angular app and the API into one image. Set `DATABASE_URL` (a `postgres://` URL works) and the app applies migrations on start. `SENTRY_DSN` is optional and turns on error tracking. SignalR uses the same origin and port, so no extra setup is needed behind Railway's proxy.
