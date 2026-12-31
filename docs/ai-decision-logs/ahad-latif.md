# AI Decision Log — Ahad Latif (Member 4)

Use the template in [TEMPLATE.md](TEMPLATE.md). Record meaningful engineering decisions honestly—never paste secrets or invent test results.

## 2026-12-24 — Initial Architecture, Stack & Foundation Decisions
- **Member:** Ahad Latif (Member 4)
- **Issue / PR:** #1 (Foundation)
- **AI Tool / Model:** Antigravity
- **Problem Asked:** How should four students structure a collaborative Google-Docs-like web app on a 13-day deadline using ASP.NET Core and React?
- **AI Recommendation:** Modular monolith on .NET 10 LTS + PostgreSQL 18 + ASP.NET Core Identity (Email/Password + verification + Google SSO) + React 19 / Vite 8 / Tailwind v4 / shadcn/ui + Tiptap v3 + Yjs over SignalR.
- **Alternatives Considered:** Next.js frontend, Hocuspocus Node server for Yjs, Supabase Auth, plain HTML storage.
- **Human Decision & Reasoning:** Accepted the modular monolith, ASP.NET Core Identity + Google SSO, Google Docs sharing rules, and focused repositories where useful so the app stays explainable in individual vivas.
- **Implementation Outcome:** Documented all architectural, database, API, security, and workflow decisions in `docs/` and `AGENTS.md` before scaffolding.
- **Verification Performed:** Reviewed and approved step by step across Parts 1–6.

## 2026-12-28 — Configuration Validation & Error Handling Architecture
- **Member:** Ahad Latif (Member 4)
- **Issue / PR:** Pending feature branch (`feat/m4-*`)
- **AI Tool / Model:** Antigravity
- **Problem Asked:** Reviewed a production Node.js/Express configuration and error handling design (explicit environment bootstrapper, Zod startup validation, custom JSON response envelopes, HTTP-free domain errors, tenant-masking 404s, and database error/retry wrappers) to decide which practices fit our 13-day ASP.NET Core 10 project and which would add unnecessary complexity.
- **AI Recommendation:** Adopt the three highest-value principles using native .NET idioms: fail-fast startup validation on read-only configuration options, a small set of HTTP-free domain exceptions mapped centrally to RFC 7807 Problem Details, and a repository-level helper for PostgreSQL unique-constraint conflicts. Skip custom JSON response envelopes, `403`-to-`404` masking, custom environment bootstrappers, and deadlock retry loops.
- **Alternatives Considered:** Porting the custom JSON envelope and `404` masking directly, or leaving global error handling as `500`-only and repeating HTTP error mapping inside every controller.
- **Human Decision & Reasoning:** Adopted the three native .NET improvements and documented the trade-offs. This keeps our API contract consistent across all four teammates, preserves the `401`/`403`/`404` access-control matrix required by our security spec, decouples services from HTTP so both REST and SignalR can reuse them, and catches misconfiguration immediately at startup.
- **Implementation Outcome:** Added domain exceptions, centralized RFC 7807 mapping, PostgreSQL unique-violation detection, startup options validation, 13 unit tests, and readable architecture notes in `docs/features/sharing-and-security.md`.
- **Verification Performed:** Ran `dotnet format` check, full solution build, and xUnit test suite — 0 warnings, 0 errors, 21/21 tests passed.



## 2026-12-31 — Real-Time Collaboration Hub, Live Revocation & Security Test Strategy
- **Member:** Ahad Latif (Member 4)
- **Issue / PR:** Feature branch `feat/m4-document-hub-security`
- **AI Tool / Model:** Antigravity
- **Problem Asked:** How should we implement the SignalR collaboration hub, atomic snapshot compaction, live access revocation from HTTP sharing endpoints, and automated security/matrix tests cleanly and safely on top of our existing .NET 10 + PostgreSQL 18 backend?
- **AI Recommendation:**
  1. Raise SignalR's transport frame cap in `Program.cs` from 300 KB to 2 MB (because Base64 encoding inflates a valid 256 KB binary update to ~341 KB and a 1 MB snapshot to ~1.33 MB), while enforcing exact per-method binary limits inside the hub (16 KB awareness, 256 KB update, 1 MB snapshot).
  2. Place a thin collaboration notifier between the sharing service and SignalR's hub context so sharing stays transport-agnostic, recomputing effective roles through the central access service and evicting revoked connections from the document group before pushing the revocation event.
  3. Lock the document row first inside the snapshot compaction transaction (matching append lock order) and reject stale or future sequence numbers so concurrent compactors cannot lose edits or hide future updates.
  4. Test the 9-row access-control matrix, snapshot compaction, hub security invariants, and live revocation directly against real PostgreSQL 18 plus a `/hubs/documents/negotiate` route check—avoiding edits to the shared `Api.Tests.csproj` hotspot.
- **Alternatives Considered:** Keeping the 300 KB transport cap, injecting `IHubContext<DocumentHub>` and connection tracking directly into `SharingService`, or adding `Microsoft.AspNetCore.SignalR.Client` to `Api.Tests.csproj` for full WebSocket client tests.
- **Human Decision & Reasoning:** Adopted all recommended choices after reviewing the Base64 framing caveat, cross-module testability trade-offs, and hotspot constraints. This keeps sharing and collaboration cleanly separated, prevents subtle WebSocket disconnects on valid payloads, and gives fast, deterministic security coverage against real PostgreSQL.
- **Implementation Outcome:** Added thread-safe connection tracking with a reference-counted per-document async gate, atomic snapshot compaction with sequence guards, the `/hubs/documents` SignalR hub, live revocation wiring from sharing mutations, `Program.cs` DI/route setup and WebSocket `Origin` validation (after explicit confirmation), 92 automated tests (including all 9 matrix rows, concurrent snapshot compaction, DI lifetime, WebSocket origin checks, and live revocation edge cases), and plain-English viva documentation in `docs/features/sharing-and-security.md`.
- **Independent Review & Hardening:** Ran two unbiased reviews (`research` adversarial security audit + `CodeRabbit` CLI review) on `main..HEAD` before pushing. Fixed every verified finding: closed the `JoinDocument` race window and missed-update gap by serializing join registration against revocation and joining the SignalR group before loading state; refactored live revocation to finish all group evictions before awaiting fault-isolated `AccessChanged` sends using a bounded server-owned timeout; switched post-commit `SendUpdate` broadcasts off the sender's cancellation token; added `/hubs` WebSocket `Origin` header enforcement in `Program.cs`; and closed all test blind spots.
- **Verification Performed:** Ran `dotnet format WebTechProject.slnx --no-restore --verify-no-changes`, `dotnet build WebTechProject.slnx --no-restore`, and `dotnet test WebTechProject.slnx --no-build` against PostgreSQL 18 (0 formatting issues, 0 warnings, 0 errors, 92/92 tests passed). Also verified live Chrome WebSocket E2E behavior against the running API (`:5000`) and Vite React editor (`:5173`) across private rejection, public-viewer read-only mode, and two-tab public-editor sync/presence/reload persistence.

## 2026-12-31 — Share Dialog Frontend UI & Adversarial Review Hardening
- **Member:** Ahad Latif (Member 4)
- **Issue / PR:** Feature branch `feat/m4-share-dialog-ui`
- **AI Tool / Model:** Antigravity
- **Problem Asked:** How should we build the Member 4 Share Dialog UI so it integrates cleanly with our sharing API, matches the shared design system without editing hotspot UI/package files, works in both the editor and future dashboard cards, and avoids frontend cache, security, and accessibility bugs?
- **AI Recommendation:** Build focused subcomponents inside `apps/web/src/features/sharing/` using already-installed Radix UI (`Dialog`, `Select`, `Label`, `Tooltip`), `react-hook-form` + `zod`, and `@tanstack/react-query`, plus a minimal owner-only mount in `DocumentEditor.tsx`. Support both built-in trigger mode and controlled mode for Dashboard reuse, keep components under ~200 lines, and run an unbiased adversarial frontend review before committing.
- **Alternatives Considered:** Adding new shared primitives to hotspot `apps/web/src/components/ui/*`, keeping all dialog logic inside one large component, or relying on local component state instead of TanStack Query cache updates.
- **Human Decision & Reasoning:** Accepted the focused feature-folder approach and ran an independent adversarial review before committing. The review caught real bugs before merge: cross-document TanStack Query cache bleed when switching documents while a mutation is in flight, unvalidated `avatarUrl` image sources lacking `no-referrer`, background refetch failures wiping loaded UI, rapid-click mutation races, unmounting the dialog during brief SignalR reconnects, and focus/tooltip polish issues—all of which were fixed and covered by tests.
- **Implementation Outcome:** Added typed sharing API helpers, TanStack Query hooks, `ShareDialog` and focused subcomponents (`InviteCollaboratorForm`, `CollaboratorList`, `GeneralAccessSection`, `RoleSelect`, loading skeleton, error panel, footer, action hook), minimal owner-only mount in `DocumentEditor.tsx`, 21 new Vitest/RTL tests, and plain-English viva docs in `docs/features/sharing-and-security.md`.
- **Verification Performed:** Ran `npm --prefix apps/web run typecheck`, `npm --prefix apps/web run lint`, `npx --prefix apps/web prettier --check "apps/web/src/features/sharing/*.{ts,tsx}"`, `npm --prefix apps/web run test`, and `npm --prefix apps/web run build` — 0 TypeScript errors, 0 ESLint warnings/errors, all 13 new sharing files pass Prettier, 54/54 Vitest tests passed, production build succeeded. (Note: `npm run format:check` across the whole repo still reports pre-existing style differences in untouched files outside `src/features/sharing/`.)
