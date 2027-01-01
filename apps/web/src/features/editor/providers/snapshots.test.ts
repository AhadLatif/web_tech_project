import { expect, it, vi } from 'vitest';
import * as Y from 'yjs';
import { createSnapshots } from './snapshots';

it('never uploads a snapshot over 1 MiB even with 100 valid small edits', () => {
  const doc = new Y.Doc();
  const updates: string[] = [];
  doc.on('update', (bytes: Uint8Array) => updates.push(btoa(String.fromCharCode(...bytes))));
  for (let i = 0; i < 100; i++) doc.getText('body').insert(0, 'a'.repeat(11000));
  expect(Y.encodeStateAsUpdate(doc).length).toBeGreaterThan(1024 * 1024);
  const save = vi.fn();
  createSnapshots(() => true, vi.fn(), save, 100).joined({
    updates,
    snapshot: null,
    latestSeq: 100,
    displayName: 'Ahmad',
    effectiveRole: 'Owner',
  });
  expect(save).not.toHaveBeenCalled();
  doc.destroy();
});

it('does not count an in-flight acknowledgement twice after a short refresh', async () => {
  const load = vi.fn(async () => ({
    snapshot: null, updates: Array<string>(99).fill('AAA='), latestSeq: 99,
    effectiveRole: 'Editor' as const, displayName: 'Ahmad',
  }));
  const snapshots = createSnapshots(() => true, load, vi.fn(), 100);
  for (let i = 0; i < 101; i++) snapshots.changed();
  await Promise.resolve();
  expect(load).toHaveBeenCalledTimes(1);
  snapshots.changed();
  expect(load).toHaveBeenCalledTimes(2);
});
