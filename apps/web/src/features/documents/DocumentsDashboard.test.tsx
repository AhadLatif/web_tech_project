import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Routes, Route } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/apiClient";
import { DocumentsDashboard } from "./DocumentsDashboard";
import { documentsApi } from "./documentsApi";

vi.mock("./documentsApi", () => ({
  documentsApi: {
    getOwned: vi.fn(),
    getShared: vi.fn(),
    create: vi.fn(),
    rename: vi.fn(),
    delete: vi.fn(),
    getById: vi.fn(),
  },
}));

const sample = {
  id: "doc-1",
  title: "Project Notes",
  updatedAt: "2026-12-31T10:00:00Z",
};

function renderDashboard() {
  const client = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={["/dashboard"]}>
        <Routes>
          <Route path="/dashboard" element={<DocumentsDashboard />} />
          <Route path="/docs/:id" element={<p>Editor page</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

async function openActions() {
  const button = await screen.findByRole("button", { name: "Actions" });
  fireEvent.keyDown(button, { key: "Enter" });
  await screen.findByRole("menu");
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(documentsApi.getOwned).mockResolvedValue([]);
  vi.mocked(documentsApi.getShared).mockResolvedValue([]);
});

describe("DocumentsDashboard", () => {
  it("confirms deletion through the actions menu", async () => {
    vi.mocked(documentsApi.getOwned).mockResolvedValue([sample]);
    vi.mocked(documentsApi.delete).mockResolvedValue(undefined);

    renderDashboard();

    await openActions();
    fireEvent.click(await screen.findByRole("menuitem", { name: "Delete" }));
    fireEvent.click(await screen.findByRole("button", { name: "Delete" }));

    await waitFor(() => {
      expect(documentsApi.delete).toHaveBeenCalledWith("doc-1");
    });
  });

  it("hides actions from viewers", async () => {
    vi.mocked(documentsApi.getShared).mockResolvedValue([
      { ...sample, ownerName: "Test Owner", effectiveRole: "Viewer" },
    ]);

    renderDashboard();

    expect(
      await screen.findByRole("link", { name: "Project Notes" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Actions" }),
    ).not.toBeInTheDocument();
  });

  it("lets shared editors rename but not delete", async () => {
    vi.mocked(documentsApi.getShared).mockResolvedValue([
      { ...sample, ownerName: "Test Owner", effectiveRole: "Editor" },
    ]);

    renderDashboard();

    await openActions();

    expect(
      screen.getByRole("menuitem", { name: "Rename" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("menuitem", { name: "Delete" }),
    ).not.toBeInTheDocument();
  });

  it("rejects an empty rename title", async () => {
    vi.mocked(documentsApi.getOwned).mockResolvedValue([sample]);

    renderDashboard();

    await openActions();
    fireEvent.click(screen.getByRole("menuitem", { name: "Rename" }));

    const input = await screen.findByRole("textbox", { name: "Title" });
    fireEvent.change(input, { target: { value: "" } });
    fireEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Enter a title.")).toBeInTheDocument();
    expect(documentsApi.rename).not.toHaveBeenCalled();
  });

  it("opens the editor after creating a document", async () => {
    vi.mocked(documentsApi.create).mockResolvedValue({
      ...sample,
      ownerId: "owner-1",
      ownerName: "Test Owner",
      effectiveRole: "Owner",
      visibility: "Private",
      publicRole: "None",
      createdAt: sample.updatedAt,
    });

    renderDashboard();

    fireEvent.click(screen.getAllByRole("button", { name: "New Document" })[0]);

    expect(await screen.findByText("Editor page")).toBeInTheDocument();
  });

  it("shows loading skeletons while fetching", () => {
    vi.mocked(documentsApi.getOwned).mockReturnValue(
      new Promise(() => undefined),
    );

    renderDashboard();

    expect(screen.getByText("Loading documents")).toBeInTheDocument();
  });

  it("shows empty states", async () => {
    renderDashboard();

    expect(
      await screen.findByText("You have no documents yet."),
    ).toBeInTheDocument();
    expect(
      await screen.findByText("No documents have been shared with you."),
    ).toBeInTheDocument();
  });

  it.each(["owned", "shared"] as const)(
    "shows sign-in without retrying a 401 from %s",
    async (list) => {
      const request =
        list === "owned" ? documentsApi.getOwned : documentsApi.getShared;
      vi.mocked(request).mockRejectedValue(new ApiError(401, "Unauthorized"));

      renderDashboard();

      expect(
        await screen.findByText("Sign in to view your documents."),
      ).toBeInTheDocument();
      expect(request).toHaveBeenCalledTimes(1);
    },
  );

  it("retries after a request error", async () => {
    vi.mocked(documentsApi.getOwned)
      .mockRejectedValueOnce(new Error("Network error"))
      .mockRejectedValueOnce(new Error("Network error"))
      .mockResolvedValue([]);

    renderDashboard();

    const retry = await screen.findByRole(
      "button",
      { name: "Retry" },
      { timeout: 4000 },
    );
    fireEvent.click(retry);

    expect(
      await screen.findByText("You have no documents yet."),
    ).toBeInTheDocument();
  });
});
