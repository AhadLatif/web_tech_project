import * as Y from 'yjs';
import type { Hub } from './SignalRYjsProvider';

// Development only. Two windows on the same origin can exercise the real provider
// without contacting SignalR or saving an actual document.
export function createDemoHub(getDocument: () => Y.Doc): Hub {
  const channel = new BroadcastChannel('m3-presence-demo');
  const handlers = new Map<string, (value: string) => void>();
  const name = new URLSearchParams(window.location.search).get('name') || 'Guest';
  channel.onmessage = ({ data }) => {
    if (data?.event === 'join') {
      const snapshot = Y.encodeStateAsUpdate(getDocument());
      let binary = '';
      for (const byte of snapshot) binary += String.fromCharCode(byte);
      channel.postMessage({ event: 'ReceiveUpdate', value: btoa(binary) });
    } else if (data?.event === 'ReceiveUpdate' || data?.event === 'ReceiveAwareness') {
      handlers.get(data.event)?.(data.value);
    }
  };
  return {
    on: (event, handler) => handlers.set(event, handler),
    off: (event) => handlers.delete(event),
    onclose() {},
    onreconnecting() {},
    onreconnected() {},
    async start() {},
    async stop() {
      channel.close();
    },
    async invoke(method, _id, value) {
      if (method === 'JoinDocument') {
        channel.postMessage({ event: 'join' });
        return { snapshot: null, updates: [], latestSeq: 0, displayName: name, effectiveRole: 'Editor' };
      }
      if (method === 'SendUpdate') channel.postMessage({ event: 'ReceiveUpdate', value });
      if (method === 'SendAwareness') channel.postMessage({ event: 'ReceiveAwareness', value });
    },
  };
}
