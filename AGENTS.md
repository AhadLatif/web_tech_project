# AI Agent Instructions (`AGENTS.md`)

This repository is the single source of truth for all four team members and any AI coding agent (Antigravity, Cursor, GitHub Copilot, Claude Code, etc.). Do not rely on memory from previous chats.

## 1. Read Before Writing Code

Before editing any file, read `.agents/rules/mentoring-and-quality.md`, `.agents/rules/backend-engineering-contract.md`, `.agents/rules/git-workflow.md`, and only the docs relevant to your task:
- `docs/tech-stack.md` — Locked versions (.NET 10 LTS, PostgreSQL 18, React 19, Vite 8, Tailwind v4, Tiptap v3, Yjs, SignalR).
- `docs/architecture.md` — Modular monolith layout, MVC/Service/Repository flow, and SignalR + Yjs protocol.
- `docs/database.md` — PostgreSQL 18 tables, constraints, Yjs `bytea` storage, and EF Core 10 migration rules.
- `docs/api-contract.md` — Canonical HTTP endpoints and SignalR Hub methods/events.
- `docs/security.md` — Cookie auth, Google Docs access-control matrix, and security checklist.
- `docs/team-ownership.md` — Feature ownership boundaries and shared-file hotspots.
- `docs/design-system.md` — Tailwind v4 tokens and shared shadcn/ui components.
- `docs/coding-standards.md` — C# and TypeScript conventions.
- `docs/development-workflow.md` — Git branch rules, CI commands, and issue workflow.

## 2. Mandatory Rules for Every Agent

1. **Check Git first:** Run `git status` and `git branch` before making edits. Never commit or push directly to `main`.
2. **Respect ownership boundaries:** Only modify files inside your assigned feature folder (`apps/api/Features/<Feature>/`, `apps/web/src/features/<feature>/`, and corresponding tests). Do not rewrite unrelated code.
3. **Do not touch hotspot files silently:** Ask before editing `apps/api/Program.cs`, `apps/api/Data/AppDbContext.cs`, `Migrations/`, `apps/web/src/App.tsx`, `package.json`, `*.csproj`, or `apps/web/src/components/ui/*`.
4. **Follow locked versions & contracts:** Never install a second UI library, downgrade .NET/React/Tiptap/Postgres versions, or change an API route/DTO without updating `docs/api-contract.md` in the same PR.
5. **Security is non-negotiable:**
   - Never commit `.env`, passwords, connection strings, or Google OAuth secrets.
   - Never disable auth checks, CORS restrictions, ESLint rules, or tests just to make a build pass.
   - Never use `dangerouslySetInnerHTML` or raw string-interpolated SQL.
   - Enforce permissions on the server via `DocumentAccessService` on every HTTP endpoint and SignalR Hub method.
6. **Verify before reporting done:** Run the exact local checks (`npm run typecheck && npm run lint && npm run test && npm run build` for web; `dotnet format --verify-no-changes && dotnet build && dotnet test` for api) and report only commands you actually ran.
7. **Be honest about gaps:** Explicitly list any limitations, skipped tests, or follow-up work. Never invent test counts or verification results.
8. **Log meaningful decisions:** Append an honest entry to `docs/ai-decision-logs/<member>.md` for non-trivial engineering choices.

