# Execution Roadmap & GitHub Issue Backlog (Dec 24 – Jan 10)

**Hard Dates:**
- **Submission Deadline:** January 6, 2027 (public GitHub repository URL + deployed demo)
- **Viva Prep Days:** January 7–8, 2027
- **Individual Vivas:** January 9–10, 2027

---

## 1. Scope Classification

- **Mandatory (Must work reliably by Jan 6):**
  - Email/Password registration with email verification + Google SSO
  - Create, rename, and delete documents
  - Owned by me & Shared with me document lists
  - Rich-text formatting: font family, font size, bold/italic/underline/strike, headings, bullet & numbered lists, alignment
  - Shareable links with Private/Public access and Viewer/Editor permissions (Google Docs model)
  - True simultaneous editing (Tiptap v3 + Yjs + SignalR) with PostgreSQL persistence, reconnect, and live access revocation
  - Public GitHub repo, README with all 4 names & roll numbers, and honest AI decision logs
- **Useful If Time Allows (Jan 4–5 only):**
  - Live collaborator avatar chips in the editor header
  - Dashboard title search/filter input
- **Out of Scope (Do not build before submission):**
  - Document version history / diffs, inline comments, PDF/DOCX export, AI writing assistant, dark mode toggle, Redis SignalR backplane.

---

## 2. Day-by-Day Plan

| Date | Phase | Milestone & Exit Criteria |
| :--- | :--- | :--- |
| **Dec 24** | **1. Foundation** | Initialize Git + GitHub repo (4 collaborators), scaffold `.NET 10` API + `React 19/Vite 8` Web + `compose.yaml` + `001_InitialSchema` + shadcn/ui + CI workflow. |
| **Dec 25** | **2. High-Risk PoCs** | **Critical Path:** Rafia builds Register/Login/Mailpit verification; Ehtisham starts Document CRUD; Muhammad Ahmed + Ahad Latif build **2-browser SignalR + Yjs PoC** + `DocumentAccessService`. *(M1/M2 may swap before starting.)* |
| **Dec 26** | **2. PoC Gate** | Two browser tabs type simultaneously, persist to Postgres 18, and reload identically. Member 1 wires Google SSO callback. |
| **Dec 27–29** | **3. Parallel Feature Build** | All 4 members build their vertical slices and `docs/features/*.md` notes: Auth UI + profile; Owned/Shared Dashboard + CRUD; full Tiptap v3 toolbar + cursors; Share dialog + Public/Private + live revocation. |
| **Dec 30** | **4. Integration #1** | Merge all 4 features to `main`; remove frontend mocks. **30-min Team Walkthrough #1.** |
| **Dec 31 – Jan 1** | **4. Edge Cases** | Wire Sharing revocation into live `DocumentHub`; add 100-update Yjs snapshot compaction; test offline reconnect and anonymous Public-View / Public-Edit. |
| **Jan 2–3** | **5. Security & Tests** | Complete xUnit permission/security test suite (`tests/Api.Tests`) + Playwright 2-browser simultaneous editing smoke test; fix bugs. |
| **Jan 4** | **6. Deploy & Walkthrough #2** | Build single-origin `Dockerfile`, deploy to Render + Neon Postgres + Resend SMTP, verify live SSO + WSS collaboration. **30-min Team Walkthrough #2.** |
| **Jan 5** | **6. Polish & Freeze** | Final bugfixes, complete `README.md` (names & roll numbers), verify all 4 AI decision logs, tag `v1.0-submission`. |
| **Jan 6** | **Submission Day** | Submit public GitHub repository URL via teacher's form; verify live demo URL. |
| **Jan 7–8** | **7. Viva Prep** | Full team dry-run viva covering all 12 topics in `docs/viva-prep.md`. |
| **Jan 9–10** | **Vivas** | Individual viva defense. |

---

## 3. Initial GitHub Issue Backlog

| Issue | Owner | Title | Depends On |
| :--- | :--- | :--- | :--- |
| **#1** | Ahad Latif (Lead) | Scaffold monorepo, `compose.yaml`, `001_InitialSchema`, shadcn/ui, and GitHub Actions CI | — |
| **#2** | Rafia Mehmood *(or M2 if swapped)* | Email/password registration, Mailpit email verification, login/logout, `/api/auth/me` + tests + `docs/features/auth.md` | #1 |
| **#3** | Rafia Mehmood *(or M2 if swapped)* | Google SSO OAuth integration + Login/Register/Verify UI pages | #2 |
| **#4** | Muhammad Ahmed + Ahad Latif | **Critical Path:** SignalR `DocumentHub` + Yjs binary persistence PoC (2-browser sync) | #1 |
| **#5** | Ehtisham Adeel *(or M1 if swapped)* | Document metadata CRUD (`/api/documents/*`) + Owned/Shared dashboard UI + `docs/features/documents.md` | #1 |
| **#6** | Muhammad Ahmed + Ahad Latif | Tiptap v3 editor + formatting toolbar (fonts, sizes, styles, lists) + read-only mode + `docs/features/editor-and-collaboration.md` | #4 |
| **#7** | Muhammad Ahmed + Ahad Latif | Live cursors (`CollaborationCaret`), reconnect sync, and 100-update snapshot compaction | #4, #6 |
| **#8** | Ahad Latif | `DocumentAccessService` + Sharing APIs (`/sharing`, `/visibility`, `/permissions`) + `docs/features/sharing-and-security.md` | #1 |
| **#9** | Ahad Latif + Muhammad Ahmed | Share dialog UI (invite, Public/Private, copy link) + live SignalR revocation | #4, #8 |
| **#10** | Ahad Latif + All | Automated xUnit security & access-control matrix tests (`tests/Api.Tests`) | #3, #5, #8, #9 |
| **#11** | Muhammad Ahmed + Ahad Latif | Playwright 2-browser simultaneous editing, reconnect & reload smoke test | #6, #7, #9 |
| **#12** | All 4 Members | Single-origin `Dockerfile`, Neon + Render deployment, `README.md` (names & roll numbers), feature docs & AI decision logs review | #10, #11 |

---

## 4. Top Risks & Contingencies

1. **Risk: SignalR + Yjs sync bugs delay Week 2.**
   - *Contingency:* Build Issue #4 on Dec 25–26 with plain text first (before formatting toolbar or cursors). Do not add cursors or compaction until basic 2-browser sync + DB reload works cleanly.
2. **Risk: Google OAuth callback fails on deployed HTTPS domain.**
   - *Contingency:* Configure Forwarded Headers middleware (`UseForwardedHeaders`) in ASP.NET Core on Day 1 so Render's TLS proxy forwards `https://` cleanly, and test Google OAuth on Render by Jan 4 (2 days before submission).
3. **Risk: One teammate falls behind or has an uneven viva.**
   - *Contingency:* Cross-review every PR and hold both 30-minute walkthroughs (Dec 30 & Jan 4) so no module is a black box to anyone.

