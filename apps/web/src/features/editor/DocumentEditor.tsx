import { useLayoutEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import * as Tooltip from '@radix-ui/react-tooltip';
import { type Editor, EditorContent, useEditor, useEditorState } from '@tiptap/react';
import CollaborationCaret from '@tiptap/extension-collaboration-caret';
import type { Awareness } from 'y-protocols/awareness';
import { Collaborators } from './Collaborators';
import { identity } from './providers/presence';
import StarterKit from '@tiptap/starter-kit';
import Collaboration from '@tiptap/extension-collaboration';
import TextAlign from '@tiptap/extension-text-align';
import { FontFamily, FontSize, TextStyle } from '@tiptap/extension-text-style';
import {
  type LucideIcon,
  ArrowLeft,
  CircleCheck,
  CloudOff,
  Eye,
  FileText,
  ListTree,
  Pencil,
  Printer,
  RefreshCw,
} from 'lucide-react';
import type { Doc } from 'yjs';
import { Button } from '@/components/ui/button';
import { ShareDialog } from '@/features/sharing/ShareDialog';
import type { SyncState } from './providers/SignalRYjsProvider';
import { DocumentTitle } from './DocumentTitle';
import { EditorToolbar, Tool } from './EditorToolbar';
import './editor.css';

type LiveDocument = { id: string; demo: boolean; doc: Doc; awareness: Awareness; state: SyncState };

const example = import.meta.env.DEV
  ? `
  <h1>A garden for our campus</h1>
  <p>There’s a sunny patch of ground between the library and the student centre. This spring, we’d like to turn it into a garden where anyone can stop, pick a few herbs and learn to grow something.</p>
  <h2>The idea</h2>
  <p>We’ll start with three raised beds, a tool shed and a bench under the neem tree. The gardening club will host a planting session on the first Saturday of each month.</p>
  <blockquote><p>Leave the gate open. A student walking past on the way to class should feel as welcome as someone who signed up weeks ago.</p></blockquote>
  <h2>What we’ll plant</h2>
  <ul>
    <li><p><strong>Kitchen herbs</strong> — mint, coriander and basil near the entrance.</p></li>
    <li><p><strong>Vegetables</strong> — tomatoes and chillies along the sunny wall.</p></li>
    <li><p><strong>Flowers</strong> — marigolds and zinnias to attract pollinators.</p></li>
  </ul>
  <h2>First steps</h2>
  <p>Before we order seeds, we need to check the water supply and measure the space. Bring a tape measure, a notebook and a pair of gloves to our first meeting.</p>
`
  : '';

function Outline({ editor }: { editor: Editor }) {
  const { headings, current, count } = useEditorState({
    editor,
    selector: ({ editor: e }) => {
      const headings: { text: string; position: number; level: number }[] = [];
      let current = -1;
      e.state.doc.descendants((node, position) => {
        if (node.type.name !== 'heading' || !node.textContent.trim()) return;
        if (position <= e.state.selection.from) current = headings.length;
        headings.push({ position, text: node.textContent, level: node.attrs.level });
      });
      return {
        headings,
        current,
        count: e.getText().match(/[\p{L}\p{N}]+(?:[’'-][\p{L}\p{N}]+)*/gu)?.length ?? 0,
      };
    },
  });
  return (
    <aside className="sticky top-36 hidden max-h-[70vh] w-52 shrink-0 overflow-auto self-start pt-2 xl:block print:hidden">
      <h2 className="mb-3 flex items-center gap-2 px-2 text-xs font-semibold tracking-wide text-muted">
        <ListTree size={16} /> Document outline
      </h2>
      <nav aria-label="Document outline">
        {headings.map(({ text, position, level }, index) => (
          <button
            key={position}
            aria-current={index === current ? 'location' : undefined}
            className="block w-full truncate rounded-md py-2 pr-2 text-left text-[13px] text-slate-600 hover:bg-slate-100 aria-[current=location]:bg-indigo-50 aria-[current=location]:font-medium aria-[current=location]:text-primary"
            style={{ paddingLeft: level * 12 }}
            onClick={() => {
              editor.commands.setTextSelection(position + 1);
              const node = editor.view.nodeDOM(position);
              if (node instanceof HTMLElement) node.scrollIntoView({ block: 'start' });
            }}
          >
            {text}
          </button>
        ))}
      </nav>
      <p className="mt-4 border-t border-border px-2 pt-3 text-xs text-muted">
        {count} {count === 1 ? 'word' : 'words'}
      </p>
    </aside>
  );
}

function syncLabel(state?: SyncState): [LucideIcon, string] {
  if (!state) return [CloudOff, 'Local demo · edits reset on refresh'];
  if (state.phase === 'error') return [CloudOff, 'Sync failed'];
  if (state.phase !== 'ready') return [RefreshCw, 'Reconnecting…'];
  if (state.pending) return [RefreshCw, 'Syncing…'];
  if (!state.canEdit) return [Eye, 'View only'];
  return [CircleCheck, 'Saved'];
}

function SyncStatus({ state }: { state?: SyncState }) {
  const [Icon, text] = syncLabel(state);
  return (
    <span role="status" className="flex shrink-0 items-center gap-1.5 text-xs text-muted">
      <Icon size={15} />
      {text}
    </span>
  );
}

export function DocumentEditor({ live }: { live?: LiveDocument }) {
  const [preview, setPreview] = useState(false);
  const [ownerDocId, setOwnerDocId] = useState<string | null>(null);
  const activeDocId = live && !live.demo ? live.id : null;
  const isReadyOwner = Boolean(
    activeDocId && live?.state.phase === 'ready' && live.state.role === 'Owner',
  );
  // Keep ShareDialog mounted across brief SignalR reconnects for a confirmed Owner;
  // clear as soon as the document changes, reconnect settles to non-Owner, or access is revoked.
  if (isReadyOwner && ownerDocId !== activeDocId) {
    setOwnerDocId(activeDocId);
  } else if (
    ownerDocId !== null &&
    (!activeDocId ||
      ownerDocId !== activeDocId ||
      (live?.state.phase === 'ready' && !isReadyOwner) ||
      live?.state.phase === 'revoked')
  ) {
    setOwnerDocId(null);
  }
  const showShare =
    Boolean(activeDocId) &&
    (isReadyOwner || (live?.state.phase === 'reconnecting' && ownerDocId === activeDocId));
  const writable = live ? live.state.canEdit : import.meta.env.DEV;
  const editable = writable && !preview;
  const doc = live?.doc;
  const awareness = live?.awareness;
  const editor = useEditor(
    {
      immediatelyRender: false,
      editable,
      editorProps: {
        attributes: { role: 'textbox', 'aria-label': 'Document body', 'aria-multiline': 'true' },
      },
      extensions: [
        StarterKit.configure({
          heading: { levels: [1, 2, 3] },
          link: false,
          trailingNode: false,
          // A shared document has its own per-user Yjs undo history.
          undoRedo: doc ? false : {},
        }),
        TextStyle,
        FontFamily,
        FontSize,
        TextAlign.configure({ types: ['heading', 'paragraph'] }),
        ...(doc && awareness
          ? [
              Collaboration.configure({ document: doc }),
              CollaborationCaret.configure({
                provider: { awareness },
                user: awareness.getLocalState()?.user ?? identity(live.state.displayName, doc.clientID),
              }),
            ]
          : []),
      ],
      content: doc ? undefined : example,
    },
    [doc, awareness],
  );

  useLayoutEffect(() => {
    editor?.setEditable(editable, false);
  }, [editor, editable]);

  if (!editor)
    return (
      <p role="status" className="p-6">
        Loading editor…
      </p>
    );
  const pending = live?.state.pending;
  return (
    <Tooltip.Provider delayDuration={350}>
      <header className="sticky top-0 z-10 border-b border-border bg-surface print:hidden">
        <div className="flex min-h-14 flex-wrap items-center gap-2 px-3 py-2 sm:px-5">
          <div className="flex min-w-0 flex-1 items-center gap-2">
            <Link
              to="/dashboard"
              aria-label="Back to dashboard"
              title="Back to dashboard"
              className="rounded-md p-1.5 text-muted hover:bg-slate-100"
              onClick={(e) => {
                if (pending && !window.confirm('Some changes may be unsaved. Leave anyway?'))
                  e.preventDefault();
              }}
            >
              <ArrowLeft size={18} />
            </Link>
            <span className="rounded-lg bg-primary p-1.5 text-white">
              <FileText size={20} />
            </span>
            {live?.demo ? (
              <span className="truncate text-sm font-semibold">Shared scratchpad</span>
            ) : (
              <DocumentTitle id={live?.id} editable={editable} />
            )}
          </div>
          <div className="order-last flex w-full justify-center sm:order-none sm:w-auto sm:mr-3">
            {live?.demo ? (
              <span role="status" className="text-xs text-muted">
                Local demo · resets when all tabs close
              </span>
            ) : (
              <SyncStatus state={live?.state} />
            )}
          </div>
          <Tool icon={Printer} label="Print document" onClick={() => window.print()} />
          {writable && (
            <Button size="sm" onClick={() => setPreview(!preview)}>
              {preview ? <Pencil size={15} /> : <Eye size={16} />}
              {preview ? 'Edit' : 'Preview'}
            </Button>
          )}
          {showShare && activeDocId && <ShareDialog documentId={activeDocId} />}
          {awareness && <Collaborators awareness={awareness} />}
        </div>
        {editable && <EditorToolbar editor={editor} />}
        {live?.state.phase === 'ready' && !writable && (
          <p className="bg-amber-50 py-2 text-center text-sm text-amber-900">
            You have read-only access to this document.
          </p>
        )}
      </header>
      <main className="mx-auto flex max-w-[1312px] justify-center gap-6 px-2 py-6 sm:px-4 xl:after:w-52 xl:after:shrink-0 print:block print:p-0">
        <Outline editor={editor} />
        <EditorContent
          editor={editor}
          className="document-paper min-w-0 flex-1 max-w-[816px] rounded-lg border border-border bg-surface shadow-sm print:max-w-none print:border-0 print:shadow-none"
        />
      </main>
    </Tooltip.Provider>
  );
}
