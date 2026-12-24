# AI Decision Log Template

To prevent Git merge conflicts, each team member keeps their own log file in this folder:
- `docs/ai-decision-logs/rafia-mehmood.md` (Member 1)
- `docs/ai-decision-logs/ehtisham-adeel.md` (Member 2)
- `docs/ai-decision-logs/muhammad-ahmed.md` (Member 3)
- `docs/ai-decision-logs/ahad-latif.md` (Member 4)

### Rules
1. Record only **real, meaningful engineering decisions** (architecture trade-offs, bug root causes, security fixes, library choices). Do not log trivial typo fixes.
2. Be honest: never fabricate dates, AI prompts, test counts, or commands you did not actually run.
3. Never paste passwords, API keys, OAuth secrets, or `.env` contents into a log entry.

---

## Copy-Paste Entry Template

```markdown
## YYYY-MM-DD — <Short Decision Title>
- **Member:** <Your Name> (Member <1-4>)
- **Issue / PR:** #<issue> / PR #<pr>
- **AI Tool / Model:** <e.g., Antigravity / Gemini, Cursor, GitHub Copilot>
- **Problem Asked:** <1–2 plain sentences explaining what problem or trade-off you asked about>
- **AI Recommendation:** <What the AI suggested>
- **Alternatives Considered:** <1–2 other options evaluated>
- **Human Decision & Reasoning:** <What I actually chose and why it fits our project>
- **Implementation Outcome:** <What files changed and whether it worked on the first try>
- **Verification Performed:** <Exact commands/tests I ran and what I observed>
```

---

## Example Entry

## 2026-12-24 — Single-Origin Docker Deployment Instead of Split Vercel + Render
- **Member:** Team Lead (Member 1)
- **Issue / PR:** #1 (Planning)
- **AI Tool / Model:** Antigravity
- **Problem Asked:** How should we host our React SPA and ASP.NET Core 10 SignalR backend for free without breaking `HttpOnly` auth cookies?
- **AI Recommendation:** Build `apps/web` inside a multi-stage `Dockerfile`, serve the static bundle from `apps/api/wwwroot`, and host one Docker container on Render backed by Neon PostgreSQL 18.
- **Alternatives Considered:** Hosting React on Vercel and ASP.NET Core on Render separately with `SameSite=None` cross-site cookies.
- **Human Decision & Reasoning:** I picked the single-origin Docker container. Cross-site cookies are frequently blocked by Safari and strict browser settings, which would risk breaking login and SignalR during our live viva.
- **Implementation Outcome:** Documented in `docs/testing-and-deployment.md`; `Dockerfile` scheduled for Issue #12.
- **Verification Performed:** Plan reviewed and approved by team before scaffolding.

