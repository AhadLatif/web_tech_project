---
trigger: model_decision
description: Rules governing Git operations, commit structuring, research, and strict explicit permission gates for mutating Git commands.
---

# Git Workflow & Commit Rules

These rules govern all Git operations, commit structuring, research, and educational explanations across the repository. Also follow our team branching rules in `docs/development-workflow.md`.

---

## 1. Explicit Permission Gate for Mutating Operations
- **STRICT REQUIREMENT**: Never execute any mutating, state-changing, or potentially destructive Git commands without explicit user permission and review first.
- **Commands requiring approval before execution**:
  - `git commit`
  - `git merge`
  - `git rebase`
  - `git reset`
  - `git checkout` / `git switch` (when discarding changes or switching working trees)
  - `git clean`
  - `git restore`
  - `git push`
  - `git branch -D`
  - Any interactive or history-rewriting operations.
- Always present the proposed command, diff summary, and plan to the user for explicit confirmation before running.

## 2. Read-Only / Informational Commands Allowed Autonomously
- Pure inspection and read-only commands may be run autonomously without prior confirmation:
  - `git status`, `git status --short`
  - `git diff`, `git diff --staged`
  - `git log`, `git show`
  - `git branch -a`, `git tag -l`
  - `git remote -v`
- **Critical Guard**: Never combine informational commands with mutating commands in a single shell execution. Always run and analyze read-only commands first.

## 3. Branching, Sync Checks & Evidence-Based Problem Solving
- Never commit or push directly to `main`; use short-lived feature branches (`feat/m<1-4>-<slug>`, `fix/m<1-4>-<slug>`, `docs/m<1-4>-<slug>`).
- **Check Branch Freshness Before Coding:** Before starting a new coding task, feature, or refactor, inspect whether the current branch is behind `origin/main` (e.g., `git status -sb`, `git log --oneline HEAD..origin/main`). If updates exist on `origin/main` (or if local refs look stale and a `git fetch origin` is needed), explicitly suggest updating/syncing the branch first so work stays aligned with teammates' merged PRs—never auto-pull or auto-merge without user confirmation.
- **Suggest, Never Auto-Branch:** When a member is about to start a meaningful new feature, risky refactor, or database migration where a separate branch genuinely helps, suggest creating one with a short, clear reason—never create a branch automatically on your own. Stay pragmatic and do not suggest a new branch for every tiny follow-up edit inside the same task.
- Avoid generic, one-size-fits-all Git recipes when resolving conflicts or migration collisions:
  1. Inspect the actual state (`git status`, `git log --oneline --graph -n 10`, `git diff`) first.
  2. Lay down concrete options with pros, cons, and trade-offs before running a mutating fix.

## 4. Terse, Human-Grade Commit Messages (`caveman-commit`)
- Follow the `caveman-commit` skill rules strictly.
- **Subject line**: `<type>(<scope>): <imperative summary>` (≤50 chars preferred, max 72). Imperative mood ("add", "fix", "refactor", not "added" or "adding").
- **No AI slop**: Eliminate wordy filler, buzzwords, or AI meta-commentary ("This commit implements...", "We update...").
- **Body**: Only include a body if there is a non-obvious *why*, breaking change, or migration requirement.

## 5. Logical & Atomic Commit Granularity
- Never commit in tiny, fragmented, arbitrary pieces (e.g. committing isolated imports or single typo fixes separately when they belong to one cohesive change).
- Group changes into meaningful, self-contained atomic commits where each commit represents a functional unit or clean layer.

## 6. Transparent Rationale & Alternatives Comparison
- Always explain *why* a specific approach, command sequence, or commit boundary was chosen.
- Explicitly explain why alternative options were discarded.

## 7. Educational Step-by-Step Walkthrough
- For every proposed Git command and after execution:
  - Explain what the command does at the Git internal level (index/staging, working tree, commit graph, HEAD pointer, reflog).
  - Walk through the exact command flow step-by-step so the user learns the mental model and mechanics.

## 8. Non-Destructive Safety Guarantees
- Always prioritize safety and reversibility.
- Before complex operations (rebase, squash, cherry-pick, branch restructuring), ensure a temporary backup pointer/branch exists (e.g., `backup/<branch>-<timestamp>`) so state can always be restored instantly.
- Never use irreversible flags (`--hard`, `--force`) when safer equivalents or backup refs are available.
