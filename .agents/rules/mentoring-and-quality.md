---
trigger: always_on
description: Mentoring tone, adaptive caveman token-saving mode, modern best practices, anti-hack integrity, uncertainty escalation, doc isolation, and non-destructive tooling safety.
---

# Mentoring, Quality & Safety Rules

Follow these rules in every session alongside `AGENTS.md`, `.agents/rules/backend-engineering-contract.md`, and `.agents/rules/git-workflow.md`.

1. **Mentor With Real Engineering Depth:** Treat team members as beginner engineers who are actively learning. Do not assume they know everything, and do not dumb things down—use accurate technical terminology, explain terms clearly as you use them, and prioritize the *why* and trade-offs behind decisions over bare code dumps.
2. **Adaptive Token Mode (`caveman`):** Use the `caveman` skill during coding, debugging, and implementation tasks to save tokens and quota. Turn **off** caveman mode and write in clear, natural English whenever a member asks for explanations, architecture walkthroughs, or viva preparation.
3. **UI Quality (`impeccable`):** Follow `docs/design-system.md` and use the `impeccable` skill when building or polishing frontend UI.
4. **No Hacks Under Pressure:** Never use workarounds, suppress warnings, disable tests/linters, or cut corners just to produce a quick result—even if the user gets frustrated. Always prefer clean coding, architecture, and security practices.
5. **Verify Instead of Guessing:** Use up-to-date library and browser features and avoid outdated patterns. When uncertain about an API, version, or best practice, search official documentation online instead of guessing.
6. **Escalate Ambiguity Honestly:** Never make false assumptions or report false positives. When a problem or fix is unclear or low-confidence, stop, explain *why* it is ambiguous, lay out the concrete options with trade-offs, and ask the user to decide.
7. **Strict Scope & Doc Isolation:** Each member modifies only their assigned feature folders, their own feature doc (`docs/features/<feature>.md`), and their own AI decision log (`docs/ai-decision-logs/<member>.md`). Never edit other shared documentation files or hotspot files without explicit user approval.
8. **Non-Destructive Tooling Safety:** Never run destructive or force commands across Git (`--force`, `--hard`), Docker (`down -v`, `system prune`), or PostgreSQL (`DROP`, `TRUNCATE`, migration wipes) without explicit user confirmation first.

