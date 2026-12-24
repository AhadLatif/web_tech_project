# Technology Stack & Decisions

This document records the exact technologies, verified versions, and engineering trade-offs chosen for our collaborative document editor prototype. Every decision below separates what is **essential for our January 6, 2027 submission** from what belongs only in a larger production system.

## 1. Locked Versions Summary

| Layer | Technology & Pinned Target | Why This Version |
| :--- | :--- | :--- |
| **Backend Runtime** | **.NET 10 LTS** (`net10.0`, local SDK `10.0.403`) | Active LTS supported through Nov 2028; already installed on our development machine. |
| **Backend Web & Real-Time** | **ASP.NET Core 10 Web API + SignalR** | Single backend for REST endpoints, cookie auth, and WebSocket rooms. |
| **ORM & Database Driver** | **EF Core 10** (`10.0.16`) + `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4` | Matches .NET 10 LTS latest security patch with native PostgreSQL `bytea` and UUID support. |
| **Database** | **PostgreSQL 18** (`postgres:18` in Docker) | Current stable release widely supported on free cloud Postgres hosts (Postgres 19 just landed, so pinning 18 avoids local-vs-hosted mismatches). |
| **Local Email Testing** | **Mailpit** (`axllent/mailpit` in Docker) | Local SMTP server + web inbox (`localhost:8025`) to test real email verification links without paying for SMTP. |
| **Authentication** | **ASP.NET Core Identity** + `Microsoft.AspNetCore.Authentication.Google` | Handles both Email/Password (with email verification) and Google SSO without custom cryptography. |
| **Frontend Runtime** | **React 19 + Vite 8 + TypeScript 5** (Node 24 LTS) | Latest stable Vite 8 bundler and React 19 SPA. |
| **Styling & Components** | **Tailwind CSS v4** (`@tailwindcss/vite`) + **shadcn/ui** (Radix UI) + **Lucide Icons** | Premade accessible components and CSS-first v4 design tokens. |
| **Rich-Text Editor** | **Tiptap v3** (`@tiptap/react` 3.35.x) | Headless ProseMirror editor with official extensions for fonts, sizes, lists, and Yjs collaboration. |
| **Collaboration (CRDT)** | **Yjs** + **`y-protocols`** + **`@microsoft/signalr` 10.x** | Client-side CRDT conflict resolution bridged over ASP.NET Core SignalR. |
| **Server State & Routing** | **`@tanstack/react-query`** + **`react-router-dom`** | Clean caching, loading, and error handling without Redux boilerplate. |
| **Form Validation** | **`react-hook-form`** + **`zod`** + **`@hookform/resolvers`** (Web); **DataAnnotations** (API) | Typed client-side schemas paired with automatic ASP.NET Core `ValidationProblemDetails` on the server. |
| **Testing** | **xUnit** + `WebApplicationFactory` (API), **Vitest** (Web), **Playwright** (smoke) | High-value integration and end-to-end checks. |

---

## 2. Option Comparisons

### 2.1 Frontend: React + Vite vs. Next.js
- **Option A — Next.js (App Router):**
  - *How it works:* Full-stack React framework with server components, SSR, and built-in Node API routes.
  - *Why I rejected it:* Our backend is already ASP.NET Core. Next.js adds a second server runtime, hydration issues with browser-only libraries like Tiptap and Yjs, and Server vs. Client Component rules that slow down a 13-day prototype.
- **Option B — React 19 + Vite 8 + TypeScript (Chosen):**
  - *How it works:* Client-side SPA built by Vite that communicates with ASP.NET Core over HTTPS and SignalR.
  - *Why I picked it:* A collaborative editor is an interactive browser app that gets no value from SSR. Vite builds static files (free to host), starts instantly, and keeps frontend and backend responsibilities clear for viva explanations.

### 2.2 Database Engine: PostgreSQL vs. SQL Server
- **Option A — SQL Server (Docker / Express):**
  - *How it works:* Microsoft's relational database paired with `Microsoft.EntityFrameworkCore.SqlServer`.
  - *Why I rejected it:* Heavy Linux container footprint (~1.5 GB+ RAM) and fewer free cloud hosting tiers for student demos.
- **Option B — PostgreSQL 18 (Chosen):**
  - *How it works:* Open-source relational database running locally via `postgres:18` in Docker and accessed via `Npgsql` 10.
  - *Why I picked it:* Lightweight local container, native `bytea` storage for Yjs binary snapshots, and easy free cloud hosting (Neon / Supabase Postgres) for our final demo.

### 2.3 Database Hosting: Shared Dev DB vs. Local Docker Postgres
- **Option A — Single Shared Cloud Database for Development:**
  - *How it works:* All four developers point their local API at one hosted database.
  - *Why I rejected it:* One teammate testing a migration or resetting test data breaks the other three teammates immediately.
- **Option B — Local Docker Compose Postgres + Hosted Postgres for Demo (Chosen):**
  - *How it works:* Every developer runs `docker compose up -d` for their own isolated Postgres 18 and Mailpit containers. We only use a hosted Postgres database for the deployed demo.
  - *Why I picked it:* Zero cross-developer interference, offline development, and identical database versions on all four laptops.
- *Essential vs. Production:* Local Docker + single hosted Postgres is essential. Automated read replicas and point-in-time recovery are production-only.

### 2.4 Authentication: Supabase Auth vs. ASP.NET Core Identity
- **Option A — Supabase Auth:**
  - *How it works:* External hosted auth service issuing JWTs verified by ASP.NET Core.
  - *Why I rejected it:* Splits user accounts away from our application tables, complicates WebSocket authentication, and hides the OAuth and verification flow behind a third-party service during vivas.
- **Option B — ASP.NET Core Identity + Google OAuth (Chosen):**
  - *How it works:* Built-in ASP.NET Core Identity manages user accounts, PBKDF2 password hashing, email verification tokens, and Google OAuth 2.0 logins, issuing `HttpOnly`, `SameSite=Lax` auth cookies.
  - *Why I picked it:* We need both email/password (with verification) and Google SSO. Identity gives us tested password hashing and token verification without writing custom crypto, and browser cookies work natively with both REST calls and SignalR.

### 2.5 Rich-Text Editor: Quill vs. Lexical vs. Tiptap
- **Option A — Quill:**
  - *How it works:* Older rich-text editor based on Delta JSON.
  - *Why I rejected it:* Rough React 19 and TypeScript support, and awkward integration with modern Yjs extensions.
- **Option B — Lexical:**
  - *How it works:* Low-level extensible editor framework from Meta.
  - *Why I rejected it:* Requires significantly more custom code to wire up font families, font sizes, lists, and Yjs bindings within 13 days.
- **Option C — Tiptap v3 (Chosen):**
  - *How it works:* Headless React wrapper around ProseMirror with official extensions for StarterKit, TextStyle, FontFamily, FontSize, Collaboration, and CollaborationCaret.
  - *Why I picked it:* Fastest path to every required formatting feature plus official Yjs support.
  - *Version gotcha:* In Tiptap v3, disable StarterKit's built-in undo/redo with `undoRedo: false` (v2 used `history: false`) because Yjs supplies its own collaborative undo manager.

### 2.6 Real-Time Editing: Plain SignalR vs. Hocuspocus vs. Yjs + SignalR
- **Option A — Plain SignalR (Sending Full HTML/JSON):**
  - *How it works:* Each edit sends the full document to SignalR, which broadcasts it to everyone.
  - *Why I rejected it:* Last-write-wins overwrites concurrent edits when two people type at the same time.
- **Option B — Hocuspocus / `y-websocket` (Separate Node.js Server):**
  - *How it works:* Run a second Node.js server dedicated to Yjs rooms alongside ASP.NET Core.
  - *Why I rejected it:* Adds a second backend service to host, keep alive, and synchronize permissions with ASP.NET Core cookies.
- **Option C — Yjs (CRDT) in Browser + Thin ASP.NET Core SignalR Hub (Chosen):**
  - *How it works:* Yjs runs in each browser (`Y.Doc`) to merge concurrent edits mathematically. A ~80-line TypeScript provider sends small binary updates and cursor presence over ASP.NET Core SignalR. The Hub enforces permissions, broadcasts updates to the document group, and saves them to PostgreSQL.
  - *Why I picked it:* Single ASP.NET Core backend, single permission engine, zero hand-written CRDT math, and automatic WebSocket reconnection via SignalR.
- *Essential vs. Production:* Single ASP.NET Core instance + SignalR + PostgreSQL is essential. Redis SignalR backplanes and horizontal scaling are production-only.

### 2.7 UI Styling: Plain CSS vs. MUI vs. Tailwind + shadcn/ui
- **Option A — Plain CSS / CSS Modules:**
  - *How it works:* Hand-written stylesheets and custom modals/dropdowns.
  - *Why I rejected it:* Four developers building dialogs, menus, and toolbars from scratch will produce inconsistent UIs and spend days fixing focus/accessibility bugs.
- **Option B — Material UI (MUI):**
  - *How it works:* Opinionated Google Material Design component library using Emotion CSS-in-JS.
  - *Why I rejected it:* Team members do not know MUI, and it looks like default Google Material rather than our own visual identity.
- **Option C — Tailwind CSS v4 + shadcn/ui + Lucide Icons (Chosen):**
  - *How it works:* Premade accessible components (Dialog, DropdownMenu, Select, Button, Input, Tooltip, Toast, Skeleton) built on Radix UI and styled with Tailwind CSS v4 tokens.
  - *Why I picked it:* Gives the whole team one shared component set with clean accessibility and a consistent visual identity.

