import { afterEach, expect, it, vi } from 'vitest';
import * as Y from 'yjs';
import { createSignalRYjsProvider, type SyncState } from './SignalRYjsProvider';

const initial = {
  snapshot: null,
  updates: [],
  latestSeq: 0,
  effectiveRole: 'Editor',
  displayName: 'Ahmed',
};
// Pin the refresh threshold for exact sequence assertions.
vi.mock(import('./snapshots'), async (original) => {
  const { createSnapshots } = await original();
  return { createSnapshots: (writable, load, save) => createSnapshots(writable, load, save, 100) };
});
const cleanups: (() => Promise<void>)[] = [];
afterEach(async () => {
  for (const close of cleanups.splice(0)) await close();
  vi.useRealTimers();
});

function client() {
  const hub = {
    start: vi.fn(async () => {}),
    stop: vi.fn(async () => {}),
    invoke: vi
      .fn<(method: string, id: string, data?: string, seq?: number) => Promise<unknown>>()
      .mockResolvedValue(initial),
    on: vi.fn(),
    off: vi.fn(),
    onclose: vi.fn(),
    onreconnected: vi.fn(),
    onreconnecting: vi.fn(),
  };
  const states: SyncState[] = [];
  const provider = createSignalRYjsProvider('doc1', (state) => states.push(state), hub);
  cleanups.push(provider.destroy);
  const emit = (event: string, value: string, seq?: number) => {
    const handler = hub.on.mock.calls.find(([name]) => name === event)?.[1];
    if (!handler) throw new Error('Missing handler');
    handler(value, seq);
  };
  const sent = () => hub.invoke.mock.calls.filter(([name]) => name === 'SendUpdate');
  return {
    ...provider,
    hub,
    emit,
    sent,
    presence: () =>
      hub.invoke.mock.calls.filter(([method]) => method === 'SendAwareness').map((call) => call[2]!),
    text: provider.doc.getText('body'),
    state: () => states.at(-1)!,
  };
}

it('merges concurrent edits, including duplicate delivery, without echoing', async () => {
  const a = client(),
    b = client();
  await Promise.all([a.start(), b.start()]);
  a.text.insert(0, 'A');
  b.text.insert(0, 'B');
  const edit = a.sent()[0][2]!;
  b.emit('ReceiveUpdate', edit);
  b.emit('ReceiveUpdate', edit);
  a.emit('ReceiveUpdate', b.sent()[0][2]!);
  expect(a.text.toString()).toEqual(b.text.toString());
  expect([...a.text.toString()].sort()).toEqual(['A', 'B']);
  expect(a.sent()).toHaveLength(1);
  expect(b.sent()).toHaveLength(1);
  await vi.waitFor(() => expect(a.state().pending).toBe(0));
});

it('buffers edits during join and preserves a newer viewer downgrade', async () => {
  const source = client(),
    target = client();
  await source.start();
  source.text.insert(0, 'a');
  const snapshot = btoa(String.fromCharCode(...Y.encodeStateAsUpdate(source.doc)));
  source.text.insert(1, 'b');
  source.text.insert(2, 'c');
  target.hub.invoke.mockImplementationOnce(async () => {
    target.emit('ReceiveUpdate', source.sent()[2][2]!);
    target.emit('AccessChanged', 'Viewer');
    return { ...initial, snapshot, updates: [source.sent()[1][2]!] };
  });
  await target.start();
  expect(target.text.toString()).toBe('abc');
  expect(target.state()).toMatchObject({ role: 'Viewer', canEdit: false });
  expect(target.sent()).toHaveLength(0);
  target.emit('AccessChanged', 'Editor');
  expect(target.state().canEdit).toBe(true);
});

it('joins again after reconnect and receives missed changes', async () => {
  const a = client(),
    b = client();
  await Promise.all([a.start(), b.start()]);
  b.hub.onreconnecting.mock.calls[0][0]();
  expect(b.state()).toMatchObject({ phase: 'reconnecting', canEdit: false });
  a.text.insert(0, 'restored');
  b.hub.invoke.mockResolvedValueOnce({ ...initial, updates: [a.sent()[0][2]!] });
  await b.hub.onreconnected.mock.calls[0][0]();
  expect(b.text.toString()).toBe('restored');
  expect(b.state().canEdit).toBe(true);
  expect(b.sent()).toHaveLength(0);
});

it('blocks local edits from a viewer', async () => {
  const c = client();
  c.hub.invoke.mockResolvedValueOnce({ ...initial, effectiveRole: 'Viewer' });
  await c.start();
  c.text.insert(0, 'unauthorized');
  expect(c.sent()).toHaveLength(0);
  expect(c.state().phase).toBe('error');
});

it('stops after revocation even if the join response arrives later', async () => {
  const c = client();
  c.hub.invoke.mockImplementationOnce(async () => {
    c.emit('AccessChanged', 'None');
    return initial;
  });
  await c.start();
  expect(c.state()).toMatchObject({ phase: 'revoked', canEdit: false });
  expect(c.hub.stop).toHaveBeenCalledOnce();
});

it('reports an unacknowledged write instead of showing saved', async () => {
  const c = client();
  await c.start();
  c.hub.invoke.mockRejectedValueOnce(new Error('Forbidden'));
  c.text.insert(0, 'local');
  await vi.waitFor(() => expect(c.state()).toMatchObject({ phase: 'error', canEdit: false, pending: 1 }));
});

it('fails closed on malformed updates', async () => {
  const c = client();
  await c.start();
  c.emit('ReceiveUpdate', '!');
  expect(c.state()).toMatchObject({ phase: 'error', canEdit: false });
});

it('removes listeners and leaves the document only once', async () => {
  const c = client();
  await c.start();
  await c.start();
  await c.destroy();
  await c.destroy();
  expect(c.hub.start).toHaveBeenCalledOnce();
  expect(c.hub.invoke).toHaveBeenCalledWith('LeaveDocument', 'doc1');
  expect(c.hub.off).toHaveBeenCalledTimes(3);
  expect(c.hub.off).toHaveBeenCalledWith('ReceiveAwareness', expect.any(Function));
  expect(c.hub.stop).toHaveBeenCalledOnce();
});

it('reports a failed join and never enables editing', async () => {
  const c = client();
  c.hub.invoke.mockRejectedValueOnce(new Error('Forbidden'));
  await c.start();
  expect(c.state()).toMatchObject({ phase: 'error', error: 'Forbidden', canEdit: false });
  expect(c.hub.stop).toHaveBeenCalledOnce();
});

it('ignores a late join from the old connection', async () => {
  const c = client();
  let resolveOld!: (response: unknown) => void;
  const delayed = new Promise((resolve) => {
    resolveOld = resolve;
  });
  c.hub.invoke.mockReturnValueOnce(delayed);
  const first = c.start();
  await vi.waitFor(() => expect(c.hub.invoke).toHaveBeenCalledWith('JoinDocument', 'doc1'));
  c.hub.onreconnecting.mock.calls[0][0]();
  c.hub.invoke.mockResolvedValueOnce({ ...initial, effectiveRole: 'Viewer' });
  await c.hub.onreconnected.mock.calls[0][0]();
  resolveOld(initial);
  await first;
  expect(c.state()).toMatchObject({ role: 'Viewer', canEdit: false });
});

it('introduces a new viewer and sends presence without saving a document edit', async () => {
  vi.useFakeTimers();
  const a = client(),
    b = client();
  b.hub.invoke.mockResolvedValueOnce({ ...initial, displayName: 'Ahad', effectiveRole: 'Viewer' });
  await a.start();
  await b.start();
  a.emit('ReceiveAwareness', b.presence()[0]);
  expect(a.awareness.getStates().get(b.doc.clientID)?.user.name).toBe('Ahad');
  vi.advanceTimersByTime(50);
  b.emit('ReceiveAwareness', a.presence().at(-1)!);
  expect(b.awareness.getStates().get(a.doc.clientID)?.user.name).toBe('Ahmed');
  vi.advanceTimersByTime(50);
  a.emit('ReceiveAwareness', b.presence().at(-1)!);
  expect(a.awareness.getLocalState()?.user.color).not.toBe(b.awareness.getLocalState()?.user.color);
  expect(b.sent()).toHaveLength(0);
  expect(b.state()).toMatchObject({ canEdit: false, phase: 'ready', pending: 0 });
});

it('coalesces cursor motion, ignores stale updates and never echoes remote selections', async () => {
  vi.useFakeTimers();
  const a = client(),
    b = client();
  await a.start();
  await b.start();
  // Set distinct colors to isolate cursor traffic from color negotiation.
  a.awareness.setLocalStateField('user', { name: 'Ahmad', color: '#be185d' });
  b.awareness.setLocalStateField('user', { name: 'Ahad', color: '#0f766e' });
  const anchor = { tname: 'default', assoc: 0 };
  for (let i = 0; i < 25; i++) {
    a.awareness.setLocalStateField('cursor', { anchor, head: { ...anchor, item: { client: 1, clock: i } } });
  }
  expect(a.presence()).toHaveLength(1);
  vi.advanceTimersByTime(50);
  expect(a.presence()).toHaveLength(2);
  const selection = a.presence()[1];
  b.emit('ReceiveAwareness', selection);
  expect(b.awareness.getStates().get(a.doc.clientID)?.cursor.head.item.clock).toBe(24);
  a.awareness.setLocalStateField('cursor', null);
  vi.advanceTimersByTime(50);
  b.emit('ReceiveAwareness', a.presence()[2]);
  b.emit('ReceiveAwareness', selection);
  vi.advanceTimersByTime(100);
  expect(b.awareness.getStates().get(a.doc.clientID)?.cursor).toBeNull();
  expect(b.presence()).toHaveLength(2);
  expect(a.sent()).toHaveLength(0);
  expect(b.sent()).toHaveLength(0);
});

it('sends a departure before leaving and cancels pending cursor events', async () => {
  vi.useFakeTimers();
  const a = client(),
    b = client();
  await a.start();
  await b.start();
  b.emit('ReceiveAwareness', a.presence()[0]);
  a.awareness.setLocalStateField('cursor', null);
  await a.destroy();
  expect(a.hub.invoke.mock.calls.slice(-2).map((call) => call[0])).toEqual([
    'SendAwareness',
    'LeaveDocument',
  ]);
  b.emit('ReceiveAwareness', a.presence().at(-1)!);
  expect(b.awareness.getStates().has(a.doc.clientID)).toBe(false);
  vi.advanceTimersByTime(200);
  expect(a.presence()).toHaveLength(2);
});

it('expires silent peers even if a browser disconnects without sending leave', async () => {
  vi.useFakeTimers();
  const a = client(),
    b = client();
  await a.start();
  await b.start();
  a.emit('ReceiveAwareness', b.presence()[0]);
  expect(a.awareness.getStates().size).toBe(2);
  // lib0 captures Date.now at import time, before Vitest installs the fake clock.
  a.awareness.meta.get(b.doc.clientID)!.lastUpdated -= 31000;
  vi.advanceTimersByTime(3000);
  expect(a.awareness.getStates().size).toBe(1);
  expect(a.awareness.getLocalState()?.user.name).toBe('Ahmed');
});

it('clears stale presence on disconnect, rejoins and stops publishing after revocation', async () => {
  vi.useFakeTimers();
  const a = client(),
    b = client();
  await a.start();
  await b.start();
  a.emit('ReceiveAwareness', b.presence()[0]);
  a.hub.onreconnecting.mock.calls[0][0]();
  expect(a.awareness.getStates().size).toBe(0);
  vi.advanceTimersByTime(200);
  expect(a.presence()).toHaveLength(1);
  await a.hub.onreconnected.mock.calls[0][0]();
  expect(a.presence()).toHaveLength(2);
  a.emit('AccessChanged', 'None');
  a.emit('ReceiveAwareness', b.presence()[0]);
  vi.advanceTimersByTime(20000);
  expect(a.awareness.getStates().size).toBe(0);
  expect(a.presence()).toHaveLength(2);
});

it('ignores invalid base64, oversized packets, unsafe colors and spoofed local presence', async () => {
  vi.useFakeTimers();
  const a = client(),
    b = client();
  await a.start();
  await b.start();
  for (const value of ['!', 'AA==', btoa('x'.repeat(16385)), a.presence()[0]]) {
    a.emit('ReceiveAwareness', value);
  }
  b.awareness.setLocalStateField('user', { name: 'Someone', color: 'red;display:none' });
  vi.advanceTimersByTime(50);
  a.emit('ReceiveAwareness', b.presence()[1]);
  expect(a.awareness.getStates().size).toBe(1);
  expect(a.awareness.getLocalState()?.user.name).toBe('Ahmed');
  expect(a.state().phase).toBe('ready');
});

it('keeps saving edits when the server cannot deliver presence', async () => {
  const a = client();
  a.hub.invoke.mockResolvedValueOnce(initial).mockRejectedValueOnce(new Error('Awareness offline'));
  await a.start();
  a.text.insert(0, 'Still editable');
  await vi.waitFor(() => expect(a.state()).toMatchObject({ phase: 'ready', pending: 0 }));
  expect(a.sent()).toHaveLength(1);
});

function edits(count: number) {
  const source = new Y.Doc();
  const updates: string[] = [];
  source.on('update', (bytes: Uint8Array) => updates.push(btoa(String.fromCharCode(...bytes))));
  for (let i = 0; i < count; i++) source.getText('body').insert(i, 'x');
  source.destroy();
  return updates;
}

it('compacts a complete join and leaves edits received during hydration outside the snapshot', async () => {
  const c = client();
  const updates = edits(101);
  c.hub.invoke.mockImplementationOnce(async () => {
    c.emit('ReceiveUpdate', updates[100], 501);
    return { ...initial, latestSeq: 490, updates: updates.slice(0, 100) };
  });
  await c.start();
  expect(c.text.length).toBe(101);
  const call = c.hub.invoke.mock.calls.find(([name]) => name === 'SaveSnapshot')!;
  expect(call[3]).toBe(490);
  const restored = new Y.Doc();
  Y.applyUpdate(
    restored,
    Uint8Array.from(atob(call[2]!), (ch) => ch.charCodeAt(0)),
  );
  expect(restored.getText('body').length).toBe(100);
  Y.applyUpdate(
    restored,
    Uint8Array.from(atob(updates[100]), (ch) => ch.charCodeAt(0)),
  );
  expect(restored.getText('body').toString()).toBe(c.text.toString());
  restored.destroy();
});

it('deduplicates out-of-order broadcasts and uses the complete load instead of the largest ID', async () => {
  const c = client();
  const updates = edits(101);
  c.hub.invoke.mockResolvedValueOnce({ ...initial, updates: updates.slice(0, 98), latestSeq: 301 });
  await c.start();
  c.emit('ReceiveUpdate', updates[100], 310);
  c.emit('ReceiveUpdate', updates[100], 310);
  expect(c.hub.invoke.mock.calls.filter(([name]) => name === 'JoinDocument')).toHaveLength(1);
  c.hub.invoke.mockResolvedValueOnce({ ...initial, updates, latestSeq: 310 });
  c.emit('ReceiveUpdate', updates[98], 303);
  // Sequence 307 was never broadcast to this tab, but is in the consistent read.
  await vi.waitFor(() =>
    expect(c.hub.invoke).toHaveBeenCalledWith('SaveSnapshot', 'doc1', expect.any(String), 310),
  );
  expect(c.text.length).toBe(101);
});

it('does not compact for a viewer or after a downgrade during refresh', async () => {
  const c = client();
  const updates = edits(100);
  c.hub.invoke.mockResolvedValueOnce({ ...initial, effectiveRole: 'Viewer', updates, latestSeq: 100 });
  await c.start();
  expect(c.hub.invoke.mock.calls.some(([name]) => name === 'SaveSnapshot')).toBe(false);
  c.hub.invoke.mockImplementationOnce(async () => {
    c.emit('AccessChanged', 'Viewer');
    return { ...initial, updates, latestSeq: 100 };
  });
  c.emit('AccessChanged', 'Editor');
  await Promise.resolve();
  await Promise.resolve();
  expect(c.state().canEdit).toBe(false);
  expect(c.hub.invoke.mock.calls.some(([name]) => name === 'SaveSnapshot')).toBe(false);
});

it('replays a lost acknowledgement on reconnect and ignores the old connection failure', async () => {
  const c = client();
  await c.start();
  let rejectOld!: (reason: Error) => void;
  c.hub.invoke.mockReturnValueOnce(
    new Promise((_, reject) => {
      rejectOld = reject;
    }),
  );
  c.text.insert(0, 'recover me');
  const edit = c.sent()[0][2]!;
  c.hub.onreconnecting.mock.calls[0][0]();
  c.hub.invoke.mockResolvedValueOnce({ ...initial, latestSeq: 12, updates: [edit] });
  await c.hub.onreconnected.mock.calls[0][0]();
  rejectOld(new Error('Old connection lost'));
  await vi.waitFor(() => expect(c.state()).toMatchObject({ phase: 'ready', pending: 0 }));
  expect(c.sent()[1][2]).toBe(edit);
  expect(c.text.toString()).toBe('recover me');
});

it('retains the draft without replaying to a viewer after reconnect', async () => {
  const c = client();
  await c.start();
  c.hub.invoke.mockReturnValueOnce(new Promise(() => {}));
  c.text.insert(0, 'unsaved');
  c.hub.onreconnecting.mock.calls[0][0]();
  c.hub.invoke.mockResolvedValueOnce({ ...initial, effectiveRole: 'Viewer' });
  await c.hub.onreconnected.mock.calls[0][0]();
  expect(c.sent()).toHaveLength(1);
  expect(c.text.toString()).toBe('unsaved');
  expect(c.state()).toMatchObject({ phase: 'error', pending: 1, canEdit: false });
});

it('counts buffered updates beyond the initial read towards compaction', async () => {
  const c = client();
  const updates = edits(100);
  c.hub.invoke
    .mockImplementationOnce(async () => {
      c.emit('ReceiveUpdate', updates[99], 102);
      return { ...initial, latestSeq: 99, updates: updates.slice(0, 99) };
    })
    .mockResolvedValueOnce({ ...initial, latestSeq: 102, updates });
  await c.start();
  await vi.waitFor(() =>
    expect(c.hub.invoke).toHaveBeenCalledWith('SaveSnapshot', 'doc1', expect.any(String), 102),
  );
  expect(c.text.length).toBe(100);
});

it('skips snapshots with unresolved Yjs dependencies', async () => {
  const c = client();
  c.hub.invoke.mockResolvedValueOnce({ ...initial, latestSeq: 101, updates: edits(101).slice(1) });
  await c.start();
  expect(c.hub.invoke.mock.calls.some(([method]) => method === 'SaveSnapshot')).toBe(false);
});

it('keeps the editor usable if snapshot persistence fails', async () => {
  const c = client();
  const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
  try {
    c.hub.invoke
      .mockResolvedValueOnce({ ...initial, latestSeq: 100, updates: edits(100) })
      .mockRejectedValueOnce(new Error('Snapshot unavailable'));
    await c.start();
    expect(warn).toHaveBeenCalled();
    expect(c.state()).toMatchObject({ phase: 'ready', pending: 0, canEdit: true });
    c.text.insert(0, 'ok');
    expect(c.sent()).toHaveLength(1);
  } finally {
    warn.mockRestore();
  }
});

it('queues a last keystroke during reconnect and replays it once after joining', async () => {
  const c = client();
  await c.start();
  c.hub.onreconnecting.mock.calls[0][0]();
  c.text.insert(0, 'draft');
  expect(c.state()).toMatchObject({ phase: 'reconnecting', pending: 1, canEdit: false });
  expect(c.sent()).toHaveLength(0);
  expect(c.hub.stop).not.toHaveBeenCalled();
  await c.hub.onreconnected.mock.calls[0][0]();
  await vi.waitFor(() => expect(c.state()).toMatchObject({ phase: 'ready', pending: 0 }));
  expect(c.sent()).toHaveLength(1);
  expect(c.text.toString()).toBe('draft');
});

it('retains a late edit after a live downgrade without transmitting it', async () => {
  const c = client();
  await c.start();
  c.emit('AccessChanged', 'Viewer');
  c.text.insert(0, 'draft');
  expect(c.state()).toMatchObject({ phase: 'error', pending: 1, canEdit: false });
  expect(c.sent()).toHaveLength(0);
});

it('keeps a live upgrade when an older snapshot refresh returns Viewer', async () => {
  const c = client();
  const updates = edits(100);
  c.hub.invoke.mockResolvedValueOnce({ ...initial, updates: updates.slice(0, 99), latestSeq: 99 });
  await c.start();
  c.hub.invoke.mockImplementationOnce(async () => {
    c.emit('AccessChanged', 'Viewer');
    c.emit('AccessChanged', 'Editor');
    return { ...initial, effectiveRole: 'Viewer', updates, latestSeq: 100 };
  });
  c.emit('ReceiveUpdate', updates[99], 100);
  await Promise.resolve();
  await Promise.resolve();
  expect(c.state()).toMatchObject({ role: 'Editor', canEdit: true });
  expect(c.hub.invoke.mock.calls.some(([method]) => method === 'SaveSnapshot')).toBe(false);
});
