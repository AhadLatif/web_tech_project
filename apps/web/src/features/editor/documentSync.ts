export type DocumentRole = "Owner" | "Editor" | "Viewer" | "None";

// ASP.NET SignalR's default JSON protocol encodes byte[] as Base64.
export interface InitialSync {
  snapshot: string | null;
  updates: string[];
  latestSeq: number;
  effectiveRole: DocumentRole;
  displayName: string;
}

interface SyncCallbacks {
  apply: (bytes: Uint8Array, origin: "remote") => void;
  send: (docId: string, update: string) => Promise<void>;
}

function encode(bytes: Uint8Array): string {
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary);
}

// Create one session per JoinDocument call. Register live handlers before joining.
export class DocumentSync {
  private readonly docId: string;
  private readonly callbacks: SyncCallbacks;
  private role: DocumentRole | undefined;
  private ready = false;
  private closed = false;
  private pending: string[] = [];

  constructor(docId: string, callbacks: SyncCallbacks) {
    this.docId = docId;
    this.callbacks = callbacks;
  }

  get canEdit(): boolean {
    return (
      this.ready &&
      !this.closed &&
      (this.role === "Editor" || this.role === "Owner")
    );
  }

  accessChanged(role: DocumentRole): void {
    if (this.closed) return;
    this.role = role;
    if (role !== "Viewer" && role !== "Owner" && role !== "Editor")
      this.close();
  }

  initialize(state: InitialSync): void {
    if (this.closed || this.ready) return;
    // A live downgrade can arrive before the older join response.
    this.accessChanged(this.role ?? state.effectiveRole);
    if (this.closed) return;
    if (state.snapshot !== null) this.applyRemote(state.snapshot);
    for (const update of state.updates) this.applyRemote(update);
    // Yjs can safely apply duplicates. Never discard an out-of-order update.
    for (const update of this.pending) this.applyRemote(update);
    this.pending = [];
    this.ready = true;
  }

  receiveUpdate(update: string): void {
    if (this.closed) return;
    if (!this.ready) this.pending.push(update);
    else this.applyRemote(update);
  }

  private applyRemote(update: string): void {
    try {
      const bytes = Uint8Array.from(atob(update), (char) => char.charCodeAt(0));
      this.callbacks.apply(bytes, "remote");
    } catch (error) {
      this.close();
      throw error;
    }
  }

  async forwardUpdate(bytes: Uint8Array, origin: unknown): Promise<void> {
    if (origin === "remote") return;
    if (!this.canEdit) throw new Error("Document is not editable");
    if (bytes.length > 256 * 1024)
      throw new RangeError("Update exceeds 256 KiB");
    await this.callbacks.send(this.docId, encode(bytes));
  }

  close(): void {
    this.closed = true;
    this.pending = [];
  }
}
