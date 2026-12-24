# Git Workflow, CI/CD & AI Task Prompt

## 1. Branching & Pull Requests (Trunk-Based)

We use **trunk-based development** with short-lived feature branches off `main` (no long-lived personal branches).

- **Branch naming:** `<type>/m<1-4>-<short-slug>` (examples: `feat/m1-google-sso`, `fix/m3-reconnect-sync`, `test/m4-idor-checks`).
- **Main branch protection:**
  - No direct pushes to `main`.
  - Require **1 teammate review** before merging.
  - Require **CI status checks** (`web-check`, `api-check`, `secret-scan`) to pass.
  - Use **Squash and merge** so `main` stays linear and readable while GitHub preserves PR authorship.
- **Commit messages:** `feat:`, `fix:`, `test:`, `docs:`, `chore:` followed by a short imperative summary (e.g., `feat: add email verification endpoint`).

### Daily Git Commands
```bash
# 1. Start a new task from latest main
git checkout main
git pull origin main
git checkout -b feat/m2-owned-docs-list

# 2. Commit small, logical changes
git add .
git commit -m "feat: add owned documents endpoint and dashboard tab"

# 3. Sync with latest main before opening a PR
git fetch origin
git rebase origin/main   # resolve any conflicts locally

# 4. Push and open a PR on GitHub
git push -u origin feat/m2-owned-docs-list

# 5. After PR is squash-merged, clean up locally
git checkout main
git pull origin main
git branch -d feat/m2-owned-docs-list
```

*Never force-push (`git push --force`) to `main` or any branch another teammate is working on.*

---

## 2. CI/CD Pipeline (`.github/workflows/ci.yml`)

Every PR to `main` runs three fast automated jobs (~2–3 minutes total):

1. **`web-check`:**
   ```bash
   cd apps/web
   npm ci
   npm run typecheck
   npm run lint
   npm run test
   npm run build
   ```
2. **`api-check`** (with a GitHub Actions `postgres:18` service container):
   ```bash
   dotnet restore
   dotnet format apps/api/Api.csproj --verify-no-changes
   dotnet build --no-restore
   dotnet test --no-build
   ```
   *(Running integration tests against a fresh `postgres:18` container automatically verifies that EF Core migrations apply cleanly.)*
3. **`secret-scan`:** Runs Gitleaks against PR commits to catch accidental API keys or `.env` files before merge.

Playwright browser smoke tests (`e2e.yml`) are added in Week 2 once all four core flows work end-to-end.

---

## 3. Reusable AI Agent Task Prompt

Copy and fill this in whenever you start a GitHub issue with any AI coding agent:

```text
Read AGENTS.md and only the relevant docs in docs/ for this task.
First run `git status` and `git branch` to confirm we are on a feature branch (not main).

Task / GitHub Issue: #<number> — <short title>
Owner: Member <1-4>
Allowed folders: <e.g., apps/api/Features/Sharing/ and apps/web/src/features/sharing/>
Acceptance criteria:
- <criterion 1>
- <criterion 2>

Rules:
- Follow docs/api-contract.md, docs/security.md, and docs/coding-standards.md strictly.
- Do not modify hotspot files (Program.cs, AppDbContext.cs, App.tsx, package.json, *.csproj) without asking me first.
- Write or update tests covering the acceptance criteria.
- Run the local build, lint, format, and test commands and report the exact results.
- Draft an honest entry for docs/ai-decision-logs/member-<n>.md if we made a meaningful design decision.
```

