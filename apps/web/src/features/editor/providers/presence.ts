import * as decoding from 'lib0/decoding';
import {
  Awareness,
  applyAwarenessUpdate,
  encodeAwarenessUpdate,
  modifyAwarenessUpdate,
  removeAwarenessStates,
} from 'y-protocols/awareness';
import type { Doc } from 'yjs';
import { z } from 'zod';

const maxBytes = 16 * 1024;
const colors = [
  '#4f46e5',
  '#be185d',
  '#0f766e',
  '#9333ea',
  '#c2410c',
  '#0369a1',
  '#b91c1c',
  '#047857',
] as const;
const identifier = z.object({ client: z.uint32(), clock: z.int().nonnegative() });
const position = z
  .object({
    type: identifier.nullish(),
    item: identifier.nullish(),
    tname: z.literal('default').nullish(),
    assoc: z.int().optional(),
  })
  .refine((p) => !!p.type !== !!p.tname);
const peer = z
  .object({
    user: z.object({ name: z.string().max(100), color: z.enum(colors).optional() }),
    cursor: z.object({ anchor: position, head: position }).nullish(),
    hello: z.boolean().optional(),
  })
  .nullable();

export function identity(name: string, id: number) {
  const label = name.trim().slice(0, 100);
  const guest = 'Guest ' + id.toString(16).padStart(4, '0').slice(-4).toUpperCase();
  return { name: !label || label === 'Guest' ? guest : label, color: colors[id % colors.length] };
}

// Presence is ephemeral. It never goes through document update storage or the save counter.
export function createPresence(doc: Doc, send: (data: string) => Promise<unknown>) {
  const awareness = new Awareness(doc);
  const id = awareness.clientID;
  awareness.setLocalState(null);
  let active = false;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let retryAfter = 0;

  function broadcast(hello = false) {
    if (Date.now() < retryAfter) return;
    const local = awareness.getLocalState();
    const states = new Map<number, Record<string, unknown>>();
    // Do not transmit the editor's lastSelection history after the cursor loses focus.
    if (local) states.set(id, { user: local.user, cursor: local.cursor ?? null, hello });
    const bytes = encodeAwarenessUpdate(awareness, [id], states);
    if (bytes.length > maxBytes) return;
    void send(btoa(String.fromCharCode(...bytes))).catch(() => {
      // A missing awareness endpoint must not interrupt document sync.
      retryAfter = Date.now() + 5000;
    });
  }

  function schedule(_change: unknown, origin: unknown) {
    if (!active || origin !== 'local' || timer !== undefined) return;
    timer = setTimeout(() => {
      timer = undefined;
      if (active) broadcast();
    }, 50);
  }

  // For a collision, only the higher client ID changes color so peers converge.
  function resolveColor(remote: number) {
    const local = awareness.getLocalState()?.user;
    const peers = awareness.getStates();
    if (!local || remote > id || peers.get(remote)?.user?.color !== local.color) return;
    const taken = new Set([...peers.values()].map((state) => state.user?.color));
    const color = colors.find((candidate) => !taken.has(candidate));
    if (color) awareness.setLocalStateField('user', { ...local, color });
  }

  function receive(data: unknown) {
    if (!active || typeof data !== 'string' || data.length > Math.ceil(maxBytes / 3) * 4) return;
    try {
      const bytes = Uint8Array.from(atob(data), (c) => c.charCodeAt(0));
      if (bytes.length > maxBytes) return;
      // Each connection publishes one client. Never let a peer replace our own state.
      const decoder = decoding.createDecoder(bytes);
      if (decoding.readVarUint(decoder) !== 1) return;
      const remote = decoding.readVarUint(decoder);
      if (remote === id || remote > 0xffffffff) return;
      const clock = decoding.readVarUint(decoder);
      if (!Number.isSafeInteger(clock) || clock <= (awareness.meta.get(remote)?.clock ?? 0)) return;
      const state = peer.parse(JSON.parse(decoding.readVarString(decoder)));
      if (decoding.hasContent(decoder)) return;
      const safe = modifyAwarenessUpdate(
        bytes,
        () =>
          state && {
            user: {
              ...identity(state.user.name, remote),
              ...(state.user.color && { color: state.user.color }),
            },
            cursor: state.cursor,
          },
      );
      applyAwarenessUpdate(awareness, safe, 'remote');
      resolveColor(remote);
      // SignalR doesn't retain presence. Introduce ourselves once to a newly joined tab.
      if (state?.hello) awareness.setLocalState(awareness.getLocalState());
    } catch {
      // Ignore malformed ephemeral messages without losing the document.
    }
  }

  function start(displayName: string) {
    if (active) return;
    retryAfter = 0;
    awareness.setLocalState({ user: identity(displayName, id) });
    active = true;
    awareness.on('update', schedule);
    broadcast(true);
  }

  function stop(announce: boolean) {
    if (!active) return;
    active = false;
    clearTimeout(timer);
    timer = undefined;
    awareness.off('update', schedule);
    awareness.setLocalState(null);
    if (announce) broadcast();
    removeAwarenessStates(awareness, [...awareness.getStates().keys()], 'disconnect');
  }

  return { awareness, start, stop, receive };
}
