import { HubConnectionBuilder, type HubConnection } from '@microsoft/signalr';
import * as Y from 'yjs';
import { z } from 'zod';
import { DocumentSync, type DocumentRole } from '../documentSync';
import { createSnapshots } from './snapshots';
import { createPresence } from './presence';

const role = z.enum(['Owner', 'Editor', 'Viewer', 'None']);
const initialSync = z.object({
  snapshot: z.string().nullable(),
  updates: z.array(z.string()),
  effectiveRole: role,
  displayName: z.string(),
  latestSeq: z.number().int().nonnegative(),
});

export type Hub = Pick<
  HubConnection,
  'on' | 'off' | 'start' | 'stop' | 'onclose' | 'onreconnecting' | 'onreconnected'
> & { invoke(method: string, docId: string, data?: string, seq?: number): Promise<unknown> };

export type SyncState = {
  phase: 'connecting' | 'ready' | 'reconnecting' | 'revoked' | 'error' | 'closed';
  role: DocumentRole;
  displayName: string;
  canEdit: boolean;
  pending: number;
  error?: string;
};

// One provider owns one Y.Doc and one SignalR connection for its entire lifetime.
export function createSignalRYjsProvider(
  docId: string,
  notify: (state: SyncState) => void,
  hub: Hub = new HubConnectionBuilder().withUrl('/hubs/documents').withAutomaticReconnect().build(),
) {
  const doc = new Y.Doc();
  const presence = createPresence(doc, (data) => hub.invoke('SendAwareness', docId, data));
  let sync: DocumentSync | undefined;
  let currentRole: DocumentRole | undefined;
  let phase: SyncState['phase'] = 'connecting';
  let displayName = '';
  const outbox = new Set<Uint8Array>();
  let snapshots: ReturnType<typeof createSnapshots> | undefined;
  const duringJoin = new Set<number>();
  let roleVersion = 0;
  let wasEditable = false;
  let started = false;
  let closed = false;
  let destroyed = false;

  function publish(error?: string) {
    notify({
      phase,
      role: currentRole ?? 'None',
      displayName,
      pending: outbox.size,
      error,
      canEdit: phase === 'ready' && !!sync?.canEdit,
    });
  }

  async function end(reason: 'revoked' | 'closed' | 'error', error?: string) {
    if (closed) return;
    closed = true;
    const leave = phase === 'ready' && reason === 'closed';
    presence.stop(leave);
    window.removeEventListener('pagehide', hide);
    window.removeEventListener('pageshow', show);
    phase = reason;
    sync?.close();
    sync = undefined;
    currentRole = undefined;
    snapshots = undefined;
    duringJoin.clear();
    doc.off('update', local);
    hub.off('ReceiveUpdate', receive);
    hub.off('ReceiveAwareness', presence.receive);
    hub.off('AccessChanged', access);
    if (reason !== 'closed') publish(error);
    try {
      if (leave) await hub.invoke('LeaveDocument', docId);
    } finally {
      await hub.stop();
    }
  }

  function fail(error: unknown) {
    void end('error', error instanceof Error ? error.message : 'Sync failed').catch(console.error);
  }

  function transmit(session: DocumentSync, bytes: Uint8Array) {
    void session.forwardUpdate(bytes, 'local').then(
      () => {
        if (closed || sync !== session) return;
        outbox.delete(bytes);
        snapshots?.changed();
        publish();
      },
      (error) => {
        if (!closed && sync === session) fail(error);
      },
    );
  }

  function local(bytes: Uint8Array, origin: unknown) {
    if (origin === 'remote' || closed) return;
    // Yjs already applied this edit. React may still be locking the view.
    outbox.add(bytes);
    if (phase === 'reconnecting' && wasEditable) return publish();
    if (!sync?.canEdit) return fail(new Error('Local change while read-only. Reload required.'));
    transmit(sync, bytes);
    publish();
  }

  function receive(data: string, seq?: number) {
    try {
      sync?.receiveUpdate(data);
      if (seq !== undefined && sync) {
        if (snapshots) snapshots.changed(seq);
        else if (Number.isSafeInteger(seq)) duringJoin.add(seq);
      }
    } catch (error) {
      fail(error);
    }
  }

  function access(value: unknown) {
    if (!sync) return;
    roleVersion++;
    const parsed = role.safeParse(value);
    currentRole = parsed.success ? parsed.data : 'None';
    sync.accessChanged(currentRole);
    if (currentRole === 'None') {
      void end('revoked').catch(console.error);
    } else {
      snapshots?.check();
      publish();
    }
  }

  async function join() {
    if (closed) return;
    currentRole = undefined;
    duringJoin.clear();
    const session = new DocumentSync(docId, {
      apply: (bytes, origin) => Y.applyUpdate(doc, bytes, origin),
      send: async (id, data) => {
        await hub.invoke('SendUpdate', id, data);
      },
    });
    sync = session;
    try {
      const result = await hub.invoke('JoinDocument', docId);
      if (sync !== session) return; // An old connection may finish after a new join.
      const state = initialSync.parse(result);
      if (state.effectiveRole === 'None') return access('None');
      currentRole ??= state.effectiveRole;
      displayName = state.displayName;
      session.initialize(state);
      phase = 'ready';
      if (outbox.size && !session.canEdit) {
        return fail(new Error('Write access changed before recovery.'));
      }
      // Yjs tolerates replay if a write committed just before its acknowledgement was lost.
      for (const bytes of outbox) transmit(session, bytes);
      snapshots = createSnapshots(
        () => sync === session && session.canEdit && phase === 'ready' && docId !== 'presence-demo',
        async () => {
          // JoinDocument is idempotent. A failed join can remove group membership,
          // so never continue to claim that a disconnected document is synced.
          try {
            const version = roleVersion;
            const fresh = initialSync.parse(await hub.invoke('JoinDocument', docId));
            if (sync === session) {
              if (fresh.effectiveRole === 'None') access('None');
              else {
                if (version === roleVersion && fresh.effectiveRole === 'Viewer') access('Viewer');
                Y.transact(
                  doc,
                  () => {
                    if (fresh.snapshot) session.receiveUpdate(fresh.snapshot);
                    fresh.updates.forEach((update) => session.receiveUpdate(update));
                  },
                  'remote',
                );
              }
            }
            return fresh;
          } catch (error) {
            if (sync === session) {
              if (error instanceof Error && error.message.includes('Forbidden')) access('None');
              else fail(error);
            }
            throw error;
          }
        },
        (payload, seq) => hub.invoke('SaveSnapshot', docId, payload, seq),
      );
      snapshots.joined(state);
      for (const seq of duringJoin) snapshots.changed(seq);
      duringJoin.clear();
      presence.start(displayName);
      publish();
    } catch (error) {
      if (sync === session) fail(error);
    }
  }

  function hide() {
    presence.stop(true);
  }

  function show(event: PageTransitionEvent) {
    if (event.persisted && phase === 'ready') presence.start(displayName);
  }

  async function start() {
    if (started || closed) return;
    started = true;
    doc.on('update', local);
    hub.on('ReceiveUpdate', receive);
    hub.on('ReceiveAwareness', presence.receive);
    window.addEventListener('pagehide', hide);
    window.addEventListener('pageshow', show);
    hub.on('AccessChanged', access);
    hub.onreconnecting(() => {
      if (closed) return;
      if (phase === 'ready') wasEditable = !!sync?.canEdit;
      snapshots = undefined;
      duringJoin.clear();
      presence.stop(false);
      sync?.close();
      sync = undefined;
      currentRole = undefined;
      phase = 'reconnecting';
      publish();
    });
    hub.onreconnected(join);
    hub.onclose((error) => {
      if (!closed) fail(error ?? new Error('Connection closed'));
    });
    publish();
    try {
      await hub.start();
      await join();
    } catch (error) {
      fail(error);
    }
  }

  async function destroy() {
    if (destroyed) return;
    destroyed = true;
    try {
      await end('closed');
    } finally {
      doc.destroy();
    }
  }

  return { doc, awareness: presence.awareness, start, destroy };
}
