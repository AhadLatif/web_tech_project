import * as Y from 'yjs';
import type { InitialSync } from '../documentSync';

const minimum = 100;
const limit = 1024 * 1024;

function encodeSnapshot(state: InitialSync) {
  // Only the server's consistent read covers every persisted row through latestSeq.
  // A live editor can also contain unacknowledged writes or later broadcasts.
  const copy = new Y.Doc();
  try {
    const apply = (value: string) =>
      Y.applyUpdate(
        copy,
        Uint8Array.from(atob(value), (c) => c.charCodeAt(0)),
      );
    if (state.snapshot !== null) apply(state.snapshot);
    Y.transact(copy, () => state.updates.forEach(apply));
    if (copy.store.pendingStructs || copy.store.pendingDs) return;
    const bytes = Y.encodeStateAsUpdate(copy);
    if (bytes.length > limit) return;
    let binary = '';
    for (let i = 0; i < bytes.length; i += 8192) {
      binary += String.fromCharCode(...bytes.subarray(i, i + 8192));
    }
    return btoa(binary);
  } finally {
    copy.destroy();
  }
}

export function createSnapshots(
  writable: () => boolean,
  load: () => Promise<InitialSync>,
  save: (payload: string, seq: number) => Promise<unknown>,
  threshold = minimum + Math.floor(Math.random() * 21),
) {

  let baseline = 0;
  let count = 0;
  let busy = false;
  const seen = new Set<number>();

  async function compact(initial?: InitialSync) {
    if (busy || !writable() || count < threshold) return;
    busy = true;
    count = 0;
    seen.clear();
    try {
      // SendUpdate returns no ID and IDs can skip across documents. Live events
      // trigger a refresh, never a guess at which rows are safe to prune.
      const state = initial ?? (await load());
      if (!writable() || state.latestSeq < baseline) return;
      baseline = state.latestSeq;
      if (state.updates.length < minimum) {
        // ACKs lack IDs and may already be in this read. Only newer broadcasts
        // are provably separate. Wait for another edit before refreshing again.
        for (const seq of seen) if (seq <= baseline) seen.delete(seq);
        count = Math.min(threshold - 1, Math.max(count, state.updates.length + seen.size));
        return;
      }
      if (state.latestSeq === 0 || !['Owner', 'Editor'].includes(state.effectiveRole)) return;
      const snapshot = encodeSnapshot(state);
      if (snapshot && writable()) await save(snapshot, state.latestSeq);
    } catch {
      // Compaction is optional. The server still retains the original updates.
      console.warn('Snapshot skipped. Will retry after more edits.');
    } finally {
      busy = false;
      if (count >= threshold) void compact();
    }
  }

  return {
    joined(state: InitialSync) {
      baseline = state.latestSeq;
      count = state.updates.length;
      void compact(state);
    },
    changed(seq?: number) {
      if (seq !== undefined) {
        if (!Number.isSafeInteger(seq) || seq <= baseline || seen.has(seq)) return;
        if (seen.size < threshold) seen.add(seq);
      }
      count = Math.min(threshold, count + 1);
      void compact();
    },
    check() {
      void compact();
    },
  };
}
