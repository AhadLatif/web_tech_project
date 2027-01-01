# AI Decision Log — Ehtisham Adeel (Member 2)

Use the template in [TEMPLATE.md](TEMPLATE.md). Record meaningful engineering decisions honestly—never paste secrets or invent test results.

## 2026-12-31 — Document service and permission checks

- **Member:** Ehtisham Adeel (Member 2)
- **Issue / PR:** #5 / PR pending
- **AI Tool / Model:** ChatGPT (Codex)
- **Problem Asked:** How should the Documents feature handle CRUD and permissions?
- **AI Recommendation:** Use a controller, service and repository. Check permissions through IDocumentAccessService.
- **Alternatives Considered:** Putting database queries and permission checks directly in the controller.
- **Human Decision & Reasoning:** I followed the project's layered architecture to keep HTTP handling, business rules and database queries separate.
- **Implementation Outcome:** Created the document DTOs, repository, service and controller. The backend build succeeded.
- **Verification Performed:** After rebasing onto main, all 100 backend tests and 36 frontend tests passed. Frontend typecheck, lint and build passed. Documents formatting checks passed. Full backend formatting reported Windows line-ending errors. The browser displayed the sign-in prompt. Authenticated browser testing remains pending.

## 2027-01-01 — Address PR #12 review

- **Member:** Ehtisham Adeel (Member 2)
- **Issue / PR:** #5 / PR #12
- **AI Tool / Model:** ChatGPT (Codex)
- **Problem Asked:** How can document deletion revoke live access and dashboard queries avoid unnecessary database work?
- **AI Recommendation:** Use the existing access notifier after deletion and project only required metadata with EF Core.
- **Alternatives Considered:** Loading full document entities and checking each shared document's permissions separately.
- **Human Decision & Reasoning:** I followed the review feedback to keep live access synchronized and reduce database queries.
- **Implementation Outcome:** Added deletion notifications, metadata projections, HTTP tests, shared database fixtures, and dashboard improvements.
- **Verification Performed:** All 113 backend tests and 43 frontend tests passed. Backend build, frontend typecheck, lint, Prettier and production build passed.

## 2027-01-01 — Complete PR #12 review checks

- **Member:** Ehtisham Adeel (Member 2)
- **Issue / PR:** #5 / #12
- **AI Tool / Model:** ChatGPT (Codex)
- **Problem Asked:** How can rename and delete avoid loading collaboration snapshots, and how can the HTTP edge cases be verified?
- **AI Recommendation:** Track only the fields needed for writes and add HTTP regression tests for empty requests, revoked access, long titles, snapshots and shared roles.
- **Alternatives Considered:** Loading the full document for each write.
- **Human Decision & Reasoning:** The smaller tracked lookup avoids loading or overwriting the collaboration snapshot.
- **Implementation Outcome:** Added the lean write lookup and regression tests.
- **Verification Performed:** All 118 backend tests passed. Backend build and frontend typecheck, lint, Prettier, tests and build passed. Both format checks passed in a temporary LF copy. The Windows checkout reported ENDOFLINE errors because Git converts files to CRLF.
