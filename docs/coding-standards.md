# Coding Standards

These rules keep code written by four different developers (and their AI agents) consistent and easy to explain during vivas.

## 1. Backend (C# / ASP.NET Core 10)

- **Formatting:** Enforced by root `.editorconfig` and `dotnet format --verify-no-changes`.
- **Naming:**
  - `PascalCase` for classes, records, interfaces (`I*`), methods, properties, and file names.
  - `camelCase` for local variables and parameters; `_camelCase` for `private readonly` fields.
  - Suffix async methods with `Async` and accept `CancellationToken ct = default`.
- **Layering:**
  - **Controllers:** Thin HTTP adapters. Accept typed request DTOs, call one feature service, and return `ActionResult<T>` with explicit status codes (`200`, `201`, `204`, `400`, `401`, `403`, `404`). Never inject `AppDbContext` directly into a controller.
  - **Services:** Business logic, validation rules, and calls to `DocumentAccessService`.
  - **Focused Repositories:** Encapsulate EF Core queries per aggregate (`IDocumentRepository`, `IPermissionRepository`, `ICollaborationRepository`). Keep each repository small (4–6 methods). Never create a generic `IRepository<T>`.
- **DTOs vs Entities:** Never return EF Core entity classes directly from controllers; always map to explicit C# `record` DTOs.
- **Dependency Injection:** Constructor injection only. Register `DbContext`, Repositories, and Services as `Scoped`; register `DocumentConnectionTracker` as `Singleton`.
- **Nullability & Compiler Checks:** `<Nullable>enable</Nullable>` and `<ImplicitUsings>enable</ImplicitUsings>` enabled. Fix compiler warnings instead of suppressing them.

## 2. Frontend (TypeScript / React 19)

- **Strict TypeScript:** `"strict": true` in `tsconfig.json`. Avoid `any`; use `unknown` and narrow types where needed.
- **Formatting & Linting:** ESLint + Prettier run via `npm run lint` and `npm run typecheck`.
- **Naming:**
  - `PascalCase.tsx` for React components.
  - `camelCase.ts` for hooks (`useDocumentMeta.ts`), API clients, and helpers.
- **State Discipline:**
  - Use `@tanstack/react-query` for all HTTP data fetching and mutations.
  - Use `react-hook-form` + `zod` (`@hookform/resolvers/zod`) for all user forms (Login, Register, Rename, Share Invite), and still display server-side `ProblemDetails` errors cleanly.
  - Keep editor document text strictly inside `Y.Doc` and Tiptap—never mirror full editor content into React `useState`.
  - Every data-loading screen must render explicit Loading (`Skeleton`), Error, and Empty states.
- **Component Size:** Keep components focused (~200 lines max). Extract toolbar groups or sub-dialogs into sibling files inside the feature folder.

## 3. Proposing Convention Changes

If any developer wants to change a rule in this file or add a new package:
1. Mention the reason in team chat first.
2. Update the relevant doc (`docs/coding-standards.md` or `docs/tech-stack.md`) in the same PR.
3. Get approval from at least one teammate before merging.

