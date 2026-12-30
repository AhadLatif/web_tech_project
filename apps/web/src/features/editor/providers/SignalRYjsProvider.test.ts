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
const cleanups: (() => Promise<void>)[] = [];
afterEach(async () => {
  for (const close of cleanups.splice(0)) await close();
});

function client() {
  const hub = {
    start: vi.fn(async () => {}),
    stop: vi.fn(async () => {}),
    invoke: vi
      .fn<(method: string, ...args: string[]) => Promise<unknown>>()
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
  const emit = (event: string, value: string) => {
    const handler = hub.on.mock.calls.find(([name]) => name === event)?.[1];
    if (!handler) throw new Error('Missing handler');
    handler(value);
  };
  const sent = () => hub.invoke.mock.calls.filter(([name]) => name === 'SendUpdate');
  return {
    ...provider,
    hub,
    emit,
    sent,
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
  const edit = a.sent()[0][2];
  b.emit('ReceiveUpdate', edit);
  b.emit('ReceiveUpdate', edit);
  a.emit('ReceiveUpdate', b.sent()[0][2]);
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
    target.emit('ReceiveUpdate', source.sent()[2][2]);
    target.emit('AccessChanged', 'Viewer');
    return { ...initial, snapshot, updates: [source.sent()[1][2]] };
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
  b.hub.invoke.mockResolvedValueOnce({ ...initial, updates: [a.sent()[0][2]] });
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
  await vi.waitFor(() =>
    expect(c.state()).toMatchObject({ phase: 'error', canEdit: false, pending: 1 }),
  );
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
  expect(c.hub.off).toHaveBeenCalledTimes(2);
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
