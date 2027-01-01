import { toast } from 'sonner';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import * as Y from 'yjs';
import { Awareness, applyAwarenessUpdate, encodeAwarenessUpdate } from 'y-protocols/awareness';
import { apiRequest } from '@/lib/apiClient';
import DocumentPage from './DocumentPage';
import { createSignalRYjsProvider, type SyncState } from './providers/SignalRYjsProvider';

vi.mock('./providers/SignalRYjsProvider', () => ({ createSignalRYjsProvider: vi.fn() }));
vi.mock('@/lib/apiClient', () => ({ apiRequest: vi.fn() }));

const editor: SyncState = {
  phase: 'ready',
  canEdit: true,
  displayName: 'Ahmad',
  pending: 0,
  role: 'Editor',
};
const viewer: SyncState = { ...editor, canEdit: false, role: 'Viewer' };
let publish: (state: SyncState) => void;
let doc: Y.Doc;
let awareness: Awareness;
const destroy = vi.fn(async () => doc.destroy());

beforeEach(() => {
  doc = new Y.Doc();
  vi.mocked(createSignalRYjsProvider).mockImplementation((_id, notify) => {
    publish = notify;
    awareness = new Awareness(doc);
    return { doc, awareness, start: async () => {}, destroy };
  });
  vi.mocked(apiRequest).mockImplementation(async (path) =>
    path === '/api/auth/me' ? { id: 'user' } : { title: 'Week one' },
  );
});

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
});

function open(id = 'doc-1') {
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={['/docs/' + id]}>
        <Routes>
          <Route path="/docs/:id" element={<DocumentPage />} />
          <Route path="/dashboard" element={<p>Dashboard</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function update(state: SyncState) {
  act(() => publish(state));
}

const body = () => screen.getByRole('textbox', { name: 'Document body' });

it('keeps the local demo separate and toggles preview without losing content', async () => {
  open('demo');
  const text = await screen.findByRole('textbox', { name: 'Document body' });
  expect(text).toHaveTextContent('A garden for our campus');
  fireEvent.click(screen.getByRole('button', { name: 'Preview' }));
  expect(body()).toHaveAttribute('contenteditable', 'false');
  expect(screen.queryByLabelText('Formatting')).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: 'Edit' }));
  expect(body()).toHaveAttribute('contenteditable', 'true');
  expect(body()).toHaveTextContent('A garden for our campus');
  expect(createSignalRYjsProvider).not.toHaveBeenCalled();
  expect(apiRequest).not.toHaveBeenCalled();
});

it('applies paragraph formatting and undoes it on the local demo', async () => {
  open('demo');
  const text = await screen.findByRole('textbox', { name: 'Document body' });
  fireEvent.change(screen.getByLabelText('Paragraph style'), { target: { value: 'Heading 2' } });
  expect(text.firstElementChild?.tagName).toBe('H2');
  fireEvent.click(screen.getByLabelText('Align center'));
  expect(text.firstElementChild).toHaveStyle({ textAlign: 'center' });
  fireEvent.click(screen.getByLabelText('Undo'));
  expect(text.firstElementChild).not.toHaveStyle({ textAlign: 'center' });
  fireEvent.click(screen.getByLabelText('Redo'));
  expect(text.firstElementChild).toHaveStyle({ textAlign: 'center' });
});

it('waits for join, renders Yjs updates for viewers and never seeds a shared document', async () => {
  open();
  expect(screen.queryByLabelText('Document body')).toBeNull();
  const onUpdate = vi.fn();
  doc.on('update', onUpdate);
  update(viewer);
  expect(body()).toHaveAttribute('contenteditable', 'false');
  expect(body().textContent).toBe('');
  expect(onUpdate).not.toHaveBeenCalled();
  const other = new Y.Doc();
  const paragraph = new Y.XmlElement('paragraph');
  other.getXmlFragment('default').insert(0, [paragraph]);
  paragraph.insert(0, [new Y.XmlText('Remote notes')]);
  act(() => Y.applyUpdate(doc, Y.encodeStateAsUpdate(other), 'remote'));
  expect(body()).toHaveTextContent('Remote notes');
  expect(onUpdate).toHaveBeenCalledTimes(1);
  expect(screen.queryByLabelText('Formatting')).toBeNull();
  expect(await screen.findByDisplayValue('Week one')).toHaveAttribute('readonly');
  other.destroy();
});

it('preserves the editor during reconnect and enforces a live downgrade and revocation', () => {
  open();
  update(editor);
  const original = body();
  expect(original).toHaveAttribute('contenteditable', 'true');
  update({ ...viewer, phase: 'reconnecting' });
  expect(body()).toHaveAttribute('contenteditable', 'false');
  update(editor);
  expect(body()).toBe(original);
  expect(body()).toHaveAttribute('contenteditable', 'true');
  update(viewer);
  expect(body()).toHaveAttribute('contenteditable', 'false');
  expect(screen.queryByLabelText('Formatting')).toBeNull();
  update({ ...viewer, role: 'None', phase: 'revoked' });
  expect(screen.getByText('Dashboard')).toBeInTheDocument();
  expect(destroy).toHaveBeenCalledTimes(1);
});

it('shows an error on failed join and starts a fresh session on retry', () => {
  open();
  update({ ...viewer, phase: 'error' });
  expect(screen.queryByLabelText('Document body')).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
  expect(destroy).toHaveBeenCalledTimes(1);
  expect(createSignalRYjsProvider).toHaveBeenCalledTimes(2);
  expect(screen.getByText('Opening document…')).toBeInTheDocument();
});

it('keeps the unsaved copy readable after a failed write', () => {
  open();
  update({ ...editor, pending: 1 });
  expect(screen.getByText('Syncing…')).toBeInTheDocument();
  update({ ...viewer, phase: 'error', pending: 1 });
  expect(screen.getByRole('alert')).toHaveTextContent('Copy your text');
  expect(body()).toHaveAttribute('contenteditable', 'false');
  expect(screen.queryByText('Saved')).toBeNull();
  expect(screen.getByRole('button', { name: 'Download draft (.txt)' })).toBeInTheDocument();
});

it('renames a document with the metadata API only for signed-in editors', async () => {
  open();
  update(editor);
  const input = await screen.findByDisplayValue('Week one');
  await waitFor(() => expect(input).not.toHaveAttribute('readonly'));
  fireEvent.change(input, { target: { value: '  Week two  ' } });
  fireEvent.blur(input);
  await waitFor(() =>
    expect(apiRequest).toHaveBeenCalledWith('/api/documents/doc-1', {
      method: 'PATCH',
      body: JSON.stringify({ title: 'Week two' }),
    }),
  );
});

it('keeps the title read-only for guest editors', async () => {
  vi.mocked(apiRequest).mockImplementation(async (path) => {
    if (path === '/api/auth/me') throw new Error('Guest');
    return { title: 'Public notes' };
  });
  open();
  update(editor);
  expect(await screen.findByDisplayValue('Public notes')).toHaveAttribute('readonly');
  expect(body()).toHaveAttribute('contenteditable', 'true');
});

it('shows a remote collaborator joining and leaving while the viewer stays read-only', () => {
  open();
  update(viewer);
  expect(screen.getByRole('button', { name: '1 person here' })).toBeInTheDocument();
  const remote = new Awareness(new Y.Doc());
  const announce = () => {
    const bytes = encodeAwarenessUpdate(remote, [remote.clientID]);
    act(() => applyAwarenessUpdate(awareness, bytes, 'remote'));
  };
  try {
    remote.setLocalState({ user: { name: 'Ahad Latif', color: '#047857' } });
    announce();
    expect(screen.getByRole('button', { name: '2 people here' })).toHaveTextContent('AL');
    expect(screen.getByTitle('Ahad Latif')).toBeInTheDocument();
    remote.setLocalState(null);
    announce();
    expect(screen.queryByTitle('Ahad Latif')).toBeNull();
    expect(body()).toHaveAttribute('contenteditable', 'false');
  } finally {
    remote.doc.destroy();
  }
});

it('blocks a paste above 240 KiB and warns before changing the shared document', () => {
  open();
  update(editor);
  const warning = vi.spyOn(toast, 'warning').mockReturnValue('warning');
  try {
    const clipboardData = { getData: (type: string) => type === 'text/plain' ? 'a'.repeat(240 * 1024 + 1) : '' };
    expect(fireEvent.paste(body(), { clipboardData })).toBe(false);
    expect(warning).toHaveBeenCalledWith(expect.stringContaining('too large to sync'));
    expect(body().textContent).toBe('');
  } finally {
    warning.mockRestore();
  }
});

it('downloads a failed draft as text and releases the object URL', async () => {
  open();
  update(editor);
  const title = await screen.findByDisplayValue('Week one');
  await waitFor(() => expect(title).not.toHaveAttribute('readonly'));
  const paragraph = new Y.XmlElement('paragraph');
  act(() => {
    doc.getXmlFragment('default').insert(0, [paragraph]);
    paragraph.insert(0, [new Y.XmlText('Keep this draft')]);
  });
  update({ ...viewer, phase: 'error', pending: 1 });
  const create = vi.fn<(file: Blob) => string>().mockReturnValue('blob:local-draft');
  const revoke = vi.fn();
  vi.stubGlobal('URL', class extends URL {
    static createObjectURL = create;
    static revokeObjectURL = revoke;
  });
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
  vi.useFakeTimers();
  try {
    fireEvent.click(screen.getByRole('button', { name: 'Download draft (.txt)' }));
    const file = create.mock.calls[0][0];
    expect(file).toBeInstanceOf(Blob);
    expect(file.type).toBe('text/plain;charset=utf-8');
    expect(click.mock.contexts[0]).toMatchObject({ href: 'blob:local-draft', download: 'unsaved-draft.txt' });
    act(() => { vi.advanceTimersByTime(1000); });
    expect(revoke).toHaveBeenCalledWith('blob:local-draft');
    vi.useRealTimers();
    const reader = new FileReader();
    const contents = new Promise((resolve, reject) => {
      reader.onload = () => resolve(reader.result);
      reader.onerror = () => reject(reader.error);
    });
    reader.readAsText(file);
    expect(await contents).toContain('Keep this draft');
  } finally {
    vi.useRealTimers();
    click.mockRestore();
    vi.unstubAllGlobals();
  }
});
