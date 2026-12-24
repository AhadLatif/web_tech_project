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

