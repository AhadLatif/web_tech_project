# AI Decision Log — Muhammad Ahmed

**Member 3 · BITF24A018 · Rich-text editor and real-time collaboration**

I worked on how a document opens, how several people edit it together, and how the editor recovers when a connection drops. I also contributed the initial synchronization contract and database storage. Ahad Latif and I agreed that he would own the SignalR hub, server-side permissions and snapshot pruning. I would own the editor, live cursors, synchronization client and snapshot generation.

## How I used AI

I used **OpenAI ChatGPT and Codex** to break the work into pull requests, generate implementation and test code, interpret errors and review the results. I also used **Claude Sonnet 5.6**, **Mistral Vibe** and **Le Chat** to refine my questions, improve test cases and cross-check validation steps. I used local test output, browser behaviour and database queries to decide whether the changes worked.

The questions below summarize the engineering problems in my own words. For the editor and recovery entries I used the pull request opening dates in Pakistan time. The alternatives explain the trade-offs behind each implementation.

## 2026-12-28 — Opening a document without losing incoming edits

- **Member** — Muhammad Ahmed (Member 3)
- **Issue / PR** — [#3](https://github.com/AhadLatif/web_tech_project/pull/3) and [#4](https://github.com/AhadLatif/web_tech_project/pull/4)
- **AI tool** — OpenAI ChatGPT / Codex
- **Problem asked** — If another person types while my editor is still opening the document, how can I preserve their edit without sending it back to them?
- **AI recommendation** — Buffer incoming updates during the initial load. Apply the stored snapshot and subsequent updates, then replay the buffer. Track which edits came from the remote session.
- **Alternatives considered** — Waiting until loading finishes to listen for updates creates a gap. Treating every change as local can send the same edit back across the connection.
- **Human decision and reasoning** — I split the work into a small TypeScript synchronization module and a C# contract. That let me check how updates were applied before the hub and editor UI were ready.
- **Implementation outcome** — I added `documentSync.ts`, `InitialSyncDto.cs` and their tests. The client can handle updates received during loading and preserve a permission change that arrives before the initial response.
- **Verification performed** — I ran `dotnet test tests/Api.Tests/Api.Tests.csproj --filter "FullyQualifiedName~InitialSyncDtoTests"`. All seven tests passed. I fixed the newline issues separately and reran the format checks. The frontend suite also passed all six document synchronization tests.

## 2026-12-29 — Dividing responsibility between the editor and the hub

- **Member** — Muhammad Ahmed (Member 3), paired with Ahad Latif (Member 4)
- **Issue / PR** — [#5](https://github.com/AhadLatif/web_tech_project/pull/5), [#7](https://github.com/AhadLatif/web_tech_project/pull/7) and [#8](https://github.com/AhadLatif/web_tech_project/pull/8)
- **AI tool** — OpenAI ChatGPT / Codex
- **Problem asked** — How should we divide collaboration and live permission changes so both of us can work in parallel without duplicating access-control logic?
- **AI recommendation** — Keep transport logic in a dedicated client provider. Let the editor respond to connection and role changes through that provider.
- **Alternatives considered** — My initial plan included implementing the hub and live revocation myself. That overlapped with Ahad’s sharing and authorization work.
- **Human decision and reasoning** — I accepted Ahad’s proposed split. The server would enforce access consistently, and my client would immediately reflect a downgrade or revocation. I kept my earlier storage contribution and addressed his review feedback by sharing the database fixture and adopting the common `NotFoundException`.
- **Implementation outcome** — I connected Yjs to SignalR through `SignalRYjsProvider.ts`. A viewer can receive edits while local writes are blocked. Revocation ends the session, even if a delayed join response arrives afterwards.
- **Verification performed** — I ran `npm run test -- src/features/editor/providers/SignalRYjsProvider.test.ts`. All ten provider tests passed at this stage, including delayed joins, duplicate delivery, viewer restrictions and reconnects.

## 2026-12-30 — Keeping cursor movement out of document history

- **Member** — Muhammad Ahmed (Member 3)
- **Issue / PR** — [#9](https://github.com/AhadLatif/web_tech_project/pull/9) and [#10](https://github.com/AhadLatif/web_tech_project/pull/10)
- **AI tool** — OpenAI ChatGPT / Codex / Mistral Vibe and Le Chat
- **Problem asked** — How can users see each other’s cursors and selections without every mouse movement becoming a saved document edit?
- **AI recommendation** — Use Tiptap’s CollaborationCaret extension with Yjs awareness. Keep temporary presence messages separate from persistent document updates.
- **Alternatives considered** — Saving cursor positions alongside content would create unnecessary database writes and could restore stale participants when a document reopens.
- **Human decision and reasoning** — I chose a separate presence channel because cursor positions only matter while someone is connected. A failure to deliver a cursor update should never stop someone from saving their work.
- **Implementation outcome** — I integrated the formatting toolbar, read-only mode, live cursors and collaborator list. The client combines rapid cursor movements, clears stale participants and uses Yjs undo history for shared documents.
- **Verification performed** — The editor-stage run passed 25 frontend tests. The later provider suite covered presence expiry, stale cursor messages and continued saving after a presence failure. Ahad separately confirmed two-tab typing, guest cursors and viewer behaviour in Chrome against his hub.

## 2027-01-01 — Deciding which updates the server can safely remove

- **Member** — Muhammad Ahmed (Member 3)
- **Issue / PR** — Branch `feat/m3-editor-recovery`, integrated with the hub from [#11](https://github.com/AhadLatif/web_tech_project/pull/11)
- **AI tool** — OpenAI ChatGPT / Codex
- **Problem asked** — If update 102 arrives before 101, what evidence do we have that a snapshot through 102 actually contains both edits?
- **AI recommendation** — Once enough updates accumulate, request a fresh initial state. Rebuild the snapshot in a separate Yjs document using the complete server response and use the sequence covered by that response.
- **Alternatives considered** — Using the largest live sequence number risks pruning an edit still in transit. Waiting for every consecutive integer also fails when other documents consume sequence numbers.
- **Human decision and reasoning** — I took Ahad’s warning about out-of-order delivery into account. I accepted the extra server read at the original 100-update threshold because it gives the client a clear basis for deciding which edits the snapshot covers.
- **Implementation outcome** — I integrated `snapshots.ts` with the provider. It skips snapshots with unresolved Yjs dependencies or payloads above 1 MiB. Ahad’s backend handles storage and pruning.
- **Verification performed** — I queried PostgreSQL for the document **Ahmad Snapshot Test**. The snapshot sequence advanced from 136 to 239. Both queries returned zero update rows at or below the saved sequence. The later query retained 13 newer updates, showing that cleanup preserved updates beyond the snapshot boundary.

## 2027-01-01 — Knowing when the editor can say “Saved”

- **Member** — Muhammad Ahmed (Member 3)
- **Issue / PR** — Branch `feat/m3-editor-recovery`
- **AI tool** — OpenAI ChatGPT / Codex / Claude (debugging)
- **Problem asked** — What should happen if a user types a change, loses the connection before acknowledgement, and returns with viewer access?
- **AI recommendation** — Keep unacknowledged edits in memory, rejoin the document, check the current role and replay pending edits only when editing is permitted.
- **Alternatives considered** — Reloading immediately can discard local work. Retrying every write automatically could attempt to submit changes after a downgrade.
- **Human decision and reasoning** — I wanted the save indicator to reflect what the server had acknowledged. When synchronization fails, the user needs a way to keep a copy before retrying.
- **Implementation outcome** — The editor preserves its session during reconnection, warns about pending edits and offers a plain-text draft download on failed writes. Pending changes live in memory, so closing the tab can still lose unsaved work. The text download does not preserve formatting.
- **Verification performed** — I completed a local API restart and reconnect exercise. The automated provider tests separately covered lost acknowledgements and a user returning as a viewer. I did not use the restart alone as evidence for those two cases.

## Initial local verification for the recovery branch

From `apps/web`, I ran `npm ci`, `npm run typecheck`, `npm run lint`, `npm run test` and `npm run build`. Type checking, linting and the production build passed.

| Vitest suite | Passed |
| --- | ---: |
| Document synchronization | 6 |
| SignalR and Yjs provider | 25 |
| Snapshot size limit | 1 |
| Document page and editor | 9 |
| Application shell | 1 |
| **Total** | **42** |

The install reported two moderate and two high-severity dependency advisories. Vite also warned about the editor bundle size. Both remained open for follow-up at the time of this run.

### Follow-up after Ahad’s review

A keystroke could reach Yjs between a disconnect and the editor becoming read-only. I changed the client to track that edit before checking whether it can send it. The client replays pending edits only after it confirms write access. I also guarded against stale permission responses and staggered snapshot refreshes across editors. I reran `npm --prefix apps/web run test` after the review fixes. All 48 tests passed, including six new regression tests.
