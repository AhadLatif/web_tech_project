import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import * as Y from "yjs";
import { Awareness } from "y-protocols/awareness";
import { apiRequest } from "@/lib/apiClient";
import { DocumentEditor } from "@/features/editor/DocumentEditor";
import type { SyncState } from "@/features/editor/providers/SignalRYjsProvider";

vi.mock("@/lib/apiClient", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/lib/apiClient")>();
  return {
    ...actual,
    apiRequest: vi.fn(),
  };
});

const mockedApiRequest = vi.mocked(apiRequest);

let doc: Y.Doc;
let awareness: Awareness;

beforeEach(() => {
  doc = new Y.Doc();
  awareness = new Awareness(doc);
  mockedApiRequest.mockImplementation(async (path) => {
    if (path === "/api/auth/me") return { id: "user-1" };
    if (path.endsWith("/sharing")) {
      return { visibility: "Private", publicRole: "None", permissions: [] };
    }
    return { title: "Team Notes" };
  });
});

afterEach(() => {
  cleanup();
  awareness.destroy();
  doc.destroy();
  vi.resetAllMocks();
});

function createQueryClient() {
  return new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
}

function renderEditor(
  live?: Parameters<typeof DocumentEditor>[0]["live"],
  queryClient = createQueryClient(),
) {
  return {
    queryClient,
    ...render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <DocumentEditor live={live} />
        </MemoryRouter>
      </QueryClientProvider>,
    ),
  };
}

function makeState(
  role: SyncState["role"],
  phase: SyncState["phase"] = "ready",
): SyncState {
  return {
    phase,
    role,
    displayName: "Ali Khan",
    canEdit: phase === "ready" && (role === "Owner" || role === "Editor"),
    pending: 0,
  };
}

describe("DocumentEditor Share button visibility", () => {
  it("shows the Share button for the document Owner on a live non-demo document", async () => {
    renderEditor({
      id: "doc-1",
      demo: false,
      doc,
      awareness,
      state: makeState("Owner"),
    });

    expect(
      await screen.findByRole("button", { name: "Share" }),
    ).toBeInTheDocument();
  });

  it("keeps ShareDialog mounted across brief SignalR reconnecting and hides it when downgraded or revoked", async () => {
    const { rerender, queryClient } = renderEditor({
      id: "doc-1",
      demo: false,
      doc,
      awareness,
      state: makeState("Owner", "ready"),
    });

    fireEvent.click(await screen.findByRole("button", { name: "Share" }));
    expect(await screen.findByText("Only you have access")).toBeInTheDocument();

    // Brief SignalR reconnect temporarily drops role to "None", but ShareDialog stays open.
    rerender(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <DocumentEditor
            live={{
              id: "doc-1",
              demo: false,
              doc,
              awareness,
              state: makeState("None", "reconnecting"),
            }}
          />
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(screen.getByRole("dialog")).toBeInTheDocument();

    // Once reconnect resolves to a non-Owner role, ShareDialog unmounts cleanly.
    rerender(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <DocumentEditor
            live={{
              id: "doc-1",
              demo: false,
              doc,
              awareness,
              state: makeState("Viewer", "ready"),
            }}
          />
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Share" }),
    ).not.toBeInTheDocument();
  });

  it("hides the Share button for Editor collaborators", async () => {
    renderEditor({
      id: "doc-1",
      demo: false,
      doc,
      awareness,
      state: makeState("Editor"),
    });

    await screen.findByRole("textbox", { name: "Document body" });
    expect(
      screen.queryByRole("button", { name: "Share" }),
    ).not.toBeInTheDocument();
  });

  it("hides the Share button for Viewer collaborators", async () => {
    renderEditor({
      id: "doc-1",
      demo: false,
      doc,
      awareness,
      state: makeState("Viewer"),
    });

    await screen.findByRole("textbox", { name: "Document body" });
    expect(
      screen.queryByRole("button", { name: "Share" }),
    ).not.toBeInTheDocument();
  });

  it("hides the Share button on shared demo sessions even if role is Owner", async () => {
    renderEditor({
      id: "demo-shared",
      demo: true,
      doc,
      awareness,
      state: makeState("Owner"),
    });

    await screen.findByRole("textbox", { name: "Document body" });
    expect(
      screen.queryByRole("button", { name: "Share" }),
    ).not.toBeInTheDocument();
  });

  it("hides the Share button on the standalone local demo", async () => {
    renderEditor(undefined);

    await screen.findByRole("textbox", { name: "Document body" });
    expect(
      screen.queryByRole("button", { name: "Share" }),
    ).not.toBeInTheDocument();
  });
});
