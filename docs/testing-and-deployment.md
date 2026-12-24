# Testing Strategy, Onboarding & Deployment

This document covers what we test, how a new developer sets up the project from scratch, and how we deploy for the January 6, 2027 submission and January 9–10 vivas.

## 1. Testing Strategy

We focus on high-value integration and end-to-end tests that prove every teacher requirement works reliably, rather than chasing arbitrary code-coverage percentages.

| Teacher Requirement | What We Verify | Test Layer |
| :--- | :--- | :--- |
| Email/Password + Verification | Register creates unverified user → login returns `403` → verify link activates account → login sets `HttpOnly` cookie | xUnit + `WebApplicationFactory` + Postgres 18 |
| Google SSO | External login callback links/creates verified user and issues cookie | xUnit + manual test with real Google OAuth |
| Document CRUD & Lists | Create, rename, delete (owner only), Owned list vs Shared-with-me list | xUnit + Postgres 18 |
| Public/Private & Roles | All 9 access-control cases in `docs/security.md` (`401`/`403`, Viewer blocked on `PATCH`/`DELETE`/`SendUpdate`) | xUnit + SignalR `HubConnection` |
| Live Access Revocation | Owner revokes live editor → active SignalR client receives `AccessChanged("None")` and next `SendUpdate` fails | xUnit + SignalR `HubConnection` |
| Rich-Text Formatting & Persistence | Font family, font size, bold/italic/underline, bullet & numbered lists persist across page reload | Vitest + Playwright |
| Simultaneous Editing & Reconnect | Two independent browser contexts type concurrently, converge to identical text, survive reconnect and reopen | Playwright (2 browser contexts) |

### Common Definition of Done (Every GitHub Issue)
1. Works locally against Docker PostgreSQL 18 (and Mailpit for email flows).
2. Automated test added or updated and passing.
3. Local checks pass:
   - Web: `npm run typecheck && npm run lint && npm run test && npm run build`
   - API: `dotnet format --verify-no-changes && dotnet build && dotnet test`
4. Reviewed and approved by at least one teammate on GitHub.
5. `docs/api-contract.md` and `docs/ai-decision-logs/member-<n>.md` updated if needed.

---

## 2. Beginner-Friendly Local Setup (Fresh Machine)

### Prerequisites
- **.NET 10 SDK** (`10.0.x`)
- **Node.js 24 LTS** (with `npm`)
- **Docker** (Docker Engine or Docker Desktop)
- **Git**

### Step-by-Step Setup
```bash
# 1. Clone the repository
git clone <github-repo-url>
cd project

# 2. Start local PostgreSQL 18 (port 5432) and Mailpit (SMTP 1025, Web UI 8025)
docker compose up -d

# 3. Configure local Google OAuth secrets (never commit these)
cd apps/api
dotnet user-secrets set "GoogleAuth:ClientId" "<your-google-client-id>"
dotnet user-secrets set "GoogleAuth:ClientSecret" "<your-google-client-secret>"

# 4. Apply EF Core 10 migrations to your local database
dotnet ef database update

# 5. Start the ASP.NET Core backend (Terminal 1)
dotnet run

# 6. Install frontend packages and start Vite dev server (Terminal 2)
cd ../web
npm ci
npm run dev
```

- **App URL:** `http://localhost:5173` (Vite proxies `/api` and `/hubs` to the backend so auth cookies stay same-origin).
- **Local Verification Emails:** Open `http://localhost:8025` (Mailpit) to view and click registration verification links.
- **Seeded Dev Accounts (Development only):**
  - `alice@test.local` / `TestPassword123!`
  - `bob@test.local` / `TestPassword123!`
  - `carol@test.local` / `TestPassword123!`
  - Use a normal browser window + an Incognito window (or two browser profiles) to test simultaneous editing and permissions locally.

---

## 3. Deployment Plan (Free & Viva-Safe)

### Hosting Option Comparison
- **Option A — Split Hosting (Vercel for React + Render for ASP.NET Core + Neon Postgres):**
  - *How it works:* React runs on one domain (`*.vercel.app`) and ASP.NET Core runs on another (`*.onrender.com`).
  - *Why I rejected it:* Cross-site auth cookies require `SameSite=None; Secure`, which browsers increasingly block as third-party cookies—breaking login and SignalR during live demos.
- **Option B — Single-Origin Docker Container on Render + Neon PostgreSQL 18 + Resend Free SMTP (Chosen):**
  - *How it works:* One multi-stage `Dockerfile` builds `apps/web` (`npm run build`) and copies `dist/` into `apps/api/wwwroot`. ASP.NET Core serves both the React SPA and `/api/*` + `/hubs/documents` from **one HTTPS origin**, connected to Neon's free PostgreSQL 18 tier and Resend's free SMTP tier (100 emails/day).
  - *Why I picked it:* Same-origin `HttpOnly; SameSite=Lax` cookies work in every browser, WebSockets work cleanly over `wss://`, and there is only one web service to deploy and debug.
  - *Free-tier limitation:* Render's free web service sleeps after 15 minutes of inactivity (~30–50s cold start). Open the deployed URL 2 minutes before your viva to wake it up.

### Local Viva Fallback
If campus Wi-Fi or free hosting has an outage during the viva, run `docker compose up -d`, `dotnet run`, and `npm run dev` on the team leader's laptop. Because all data and Mailpit run locally, the entire app works offline (except live Google OAuth, which can be demonstrated alongside local email/password login).

