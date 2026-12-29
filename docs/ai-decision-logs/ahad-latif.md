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


