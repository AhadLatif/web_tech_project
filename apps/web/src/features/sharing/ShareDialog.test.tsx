import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { toast } from "sonner";
import {
  afterEach,
  beforeAll,
  beforeEach,
  describe,
  expect,
  it,
  vi,
} from "vitest";
import { ApiError, apiRequest } from "@/lib/apiClient";
import { ShareDialog } from "./ShareDialog";
import type { PermissionDto, SharingSettingsDto } from "./sharingApi";

vi.mock("@/lib/apiClient", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/lib/apiClient")>();
  return {
    ...actual,
    apiRequest: vi.fn(),
  };
});

vi.mock("sonner", () => ({
  toast: {
    success: vi.fn(),
    error: vi.fn(),
  },
}));

const mockedApiRequest = vi.mocked(apiRequest);
const mockedToast = vi.mocked(toast);
const originalClipboardDescriptor = Object.getOwnPropertyDescriptor(
  navigator,
  "clipboard",
);

// Radix Select relies on Pointer Events capture + scrollIntoView APIs absent in jsdom.
beforeAll(() => {
  if (!Element.prototype.hasPointerCapture) {
    Element.prototype.hasPointerCapture = () => false;
  }
  if (!Element.prototype.setPointerCapture) {
    Element.prototype.setPointerCapture = () => {};
  }
  if (!Element.prototype.releasePointerCapture) {
    Element.prototype.releasePointerCapture = () => {};
  }
  if (!Element.prototype.scrollIntoView) {
    Element.prototype.scrollIntoView = () => {};
  }
});

const sara: PermissionDto = {
  userId: "user-sara",
  email: "sara@uni.edu",
  displayName: "Sara Malik",
  avatarUrl: null,
  role: "Viewer",
  createdAt: "2026-12-30T10:00:00Z",
};

const bilal: PermissionDto = {
  userId: "user-bilal",
  email: "bilal@uni.edu",
  displayName: "Bilal Ahmed",
  avatarUrl: null,
  role: "Editor",
  createdAt: "2026-12-30T11:00:00Z",
};

function createSettings(
  overrides: Partial<SharingSettingsDto> = {},
): SharingSettingsDto {
  return {
    visibility: "Private",
    publicRole: "None",
    permissions: [sara],
    ...overrides,
  };
}

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });
}

function renderShareDialog(
  props: Partial<Parameters<typeof ShareDialog>[0]> = {},
  queryClient = createQueryClient(),
) {
  return {
    queryClient,
    ...render(
      <QueryClientProvider client={queryClient}>
        <ShareDialog
          documentId="doc-42"
          documentTitle="Sprint Plan"
          {...props}
        />
      </QueryClientProvider>,
    ),
  };
}

async function selectRadixOption(triggerName: string, optionLabel: string) {
  const trigger = screen.getByRole("combobox", { name: triggerName });
  fireEvent.keyDown(trigger, { key: "ArrowDown" });
  const option = await screen.findByRole("option", { name: optionLabel });
  fireEvent.click(option);
}

beforeEach(() => {
  vi.clearAllMocks();
});

afterEach(() => {
  cleanup();
  if (originalClipboardDescriptor) {
    Object.defineProperty(navigator, "clipboard", originalClipboardDescriptor);
  } else {
    Reflect.deleteProperty(navigator, "clipboard");
  }
});

describe("ShareDialog", () => {
  it("defers fetching until opened, focuses the dialog container, shows a loading skeleton, and renders loaded settings", async () => {
    let resolveFetch!: (value: SharingSettingsDto) => void;
    mockedApiRequest.mockImplementation(
      () =>
        new Promise<SharingSettingsDto>((resolve) => {
          resolveFetch = resolve;
        }),
    );

    renderShareDialog();

    expect(mockedApiRequest).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "Share" }));

    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveFocus();
    expect(
      screen.getByRole("status", { name: "Loading sharing settings" }),
    ).toBeInTheDocument();
    expect(mockedApiRequest).toHaveBeenCalledWith(
      "/api/documents/doc-42/sharing",
      expect.objectContaining({ signal: expect.any(AbortSignal) }),
    );

    resolveFetch(createSettings());

    expect(await screen.findByText("Sara Malik")).toBeInTheDocument();
    expect(screen.getByText("sara@uni.edu")).toBeInTheDocument();
    expect(
      screen.queryByRole("status", { name: "Loading sharing settings" }),
    ).not.toBeInTheDocument();
  });

  it("shows RFC 7807 error details on load failure, disables Retry while retrying, and recovers", async () => {
    let resolveRetry!: (value: SharingSettingsDto) => void;
    mockedApiRequest
      .mockRejectedValueOnce(
        new ApiError(500, "Server error", {
          title: "Internal Server Error",
          status: 500,
          detail: "Sharing service is temporarily unavailable.",
        }),
      )
      .mockImplementationOnce(
        () =>
          new Promise<SharingSettingsDto>((resolve) => {
            resolveRetry = resolve;
          }),
      );

    renderShareDialog();
    fireEvent.click(screen.getByRole("button", { name: "Share" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(
      "Sharing service is temporarily unavailable.",
    );

    fireEvent.click(screen.getByRole("button", { name: "Retry" }));
    const retryingButton = await screen.findByRole("button", {
      name: "Retrying…",
    });
    expect(retryingButton).toBeDisabled();

    resolveRetry(createSettings({ permissions: [] }));

    expect(await screen.findByText("Only you have access")).toBeInTheDocument();
    expect(mockedApiRequest).toHaveBeenCalledTimes(2);
  });

  it("maps 401 empty-body errors to a session-expired message and surfaces 403 details", async () => {
    mockedApiRequest.mockRejectedValueOnce(
      new ApiError(401, "Request failed (401)"),
    );

    const { rerender, queryClient } = renderShareDialog({ open: true });

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Your session expired. Sign in again to manage sharing.",
    );

    mockedApiRequest.mockRejectedValueOnce(
      new ApiError(403, "Forbidden", {
        status: 403,
        title: "Forbidden",
        detail: "Only the document owner can manage sharing settings.",
      }),
    );

    rerender(
      <QueryClientProvider client={queryClient}>
        <ShareDialog documentId="doc-99" documentTitle="Other" open={true} />
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Only the document owner can manage sharing settings.",
    );
  });

  it("keeps loaded sharing data intact when a background refetch fails", async () => {
    let fetchCount = 0;
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        fetchCount += 1;
        if (fetchCount === 1) return createSettings({ permissions: [sara] });
        throw new ApiError(503, "Service Unavailable", {
          status: 503,
          detail: "Temporary refetch error",
        });
      }
      if (
        path === "/api/documents/doc-42/permissions" &&
        init?.method === "POST"
      ) {
        return { ...sara, role: "Editor" };
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    await selectRadixOption("Change role for Sara Malik", "Editor");

    await waitFor(() => {
      expect(fetchCount).toBe(2);
    });
    expect(screen.getByText("Sara Malik")).toBeInTheDocument();
    expect(
      screen.queryByText("Couldn't load sharing settings"),
    ).not.toBeInTheDocument();
  });

  it("renders a clear empty state when no collaborators are invited", async () => {
    mockedApiRequest.mockResolvedValue(createSettings({ permissions: [] }));

    renderShareDialog({ open: true });

    expect(await screen.findByText("Only you have access")).toBeInTheDocument();
    expect(
      screen.getByText(
        "Invite people by email above to collaborate on this document.",
      ),
    ).toBeInTheDocument();
  });

  it("validates invite email with Zod and submits a valid invite", async () => {
    let settings = createSettings({ permissions: [] });
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return settings;
      }
      if (
        path === "/api/documents/doc-42/permissions" &&
        init?.method === "POST"
      ) {
        const invited: PermissionDto = { ...sara, role: "Editor" };
        settings = { ...settings, permissions: [invited] };
        return invited;
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Only you have access");

    const inviteButton = screen.getByRole("button", { name: "Invite" });
    const emailInput = screen.getByLabelText("Add people");

    fireEvent.click(inviteButton);
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Enter an email address.",
    );
    expect(mockedApiRequest).toHaveBeenCalledTimes(1);

    fireEvent.change(emailInput, { target: { value: "not-an-email" } });
    fireEvent.click(inviteButton);
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Enter a valid email address.",
    );
    expect(mockedApiRequest).toHaveBeenCalledTimes(1);

    fireEvent.change(emailInput, { target: { value: "  sara@uni.edu  " } });
    await selectRadixOption("Collaborator role", "Editor");
    fireEvent.click(inviteButton);

    await waitFor(() => {
      expect(mockedApiRequest).toHaveBeenCalledWith(
        "/api/documents/doc-42/permissions",
        {
          method: "POST",
          body: JSON.stringify({ email: "sara@uni.edu", role: "Editor" }),
        },
      );
    });

    expect(await screen.findByText("Sara Malik")).toBeInTheDocument();
    expect(emailInput).toHaveValue("");
    expect(mockedToast.success).toHaveBeenCalledWith(
      "Shared with Sara Malik as Editor.",
    );
  });

  it("displays RFC 7807 404, 400 camelCase, and PascalCase Email/Role errors on the matching controls", async () => {
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return createSettings({ permissions: [] });
      }
      if (
        path === "/api/documents/doc-42/permissions" &&
        init?.method === "POST"
      ) {
        const body = JSON.parse(String(init.body)) as { email: string };
        if (body.email === "ghost@uni.edu") {
          throw new ApiError(404, "Not Found", {
            status: 404,
            title: "Not Found",
            detail: "No user account was found with that email address.",
          });
        }
        if (body.email === "pascal-email@uni.edu") {
          throw new ApiError(400, "Bad Request", {
            status: 400,
            errors: {
              Email: ["Email address must belong to a verified account."],
            },
          });
        }
        if (body.email === "pascal-role@uni.edu") {
          throw new ApiError(400, "Bad Request", {
            status: 400,
            errors: {
              Role: ["Role must be 'Viewer' or 'Editor'."],
            },
          });
        }
        throw new ApiError(400, "Bad Request", {
          status: 400,
          title: "Validation Failed",
          detail: "The document owner already has full access.",
          errors: {
            email: ["You cannot add the document owner as a collaborator."],
          },
        });
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Only you have access");

    const emailInput = screen.getByLabelText("Add people");
    const roleSelect = screen.getByRole("combobox", {
      name: "Collaborator role",
    });
    const inviteButton = screen.getByRole("button", { name: "Invite" });

    fireEvent.change(emailInput, { target: { value: "ghost@uni.edu" } });
    fireEvent.click(inviteButton);
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "No user account was found with that email address.",
    );

    fireEvent.change(emailInput, { target: { value: "owner@uni.edu" } });
    fireEvent.click(inviteButton);
    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(
        "You cannot add the document owner as a collaborator.",
      ),
    );
    expect(emailInput).toHaveAttribute("aria-invalid", "true");

    fireEvent.change(emailInput, { target: { value: "pascal-email@uni.edu" } });
    fireEvent.click(inviteButton);
    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(
        "Email address must belong to a verified account.",
      ),
    );
    expect(emailInput).toHaveAttribute("aria-invalid", "true");

    fireEvent.change(emailInput, { target: { value: "pascal-role@uni.edu" } });
    fireEvent.click(inviteButton);
    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(
        "Role must be 'Viewer' or 'Editor'.",
      ),
    );
    expect(roleSelect).toHaveAttribute("aria-invalid", "true");
    expect(roleSelect).toHaveAttribute("aria-describedby");
  });

  it("updates a collaborator role inline with per-row pending disable state on both combobox and remove button", async () => {
    let settings = createSettings({ permissions: [sara, bilal] });
    let resolveRoleUpdate!: (value: PermissionDto) => void;

    mockedApiRequest.mockImplementation((path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return Promise.resolve(settings);
      }
      if (
        path === "/api/documents/doc-42/permissions" &&
        init?.method === "POST"
      ) {
        return new Promise<PermissionDto>((resolve) => {
          resolveRoleUpdate = (updated) => {
            settings = {
              ...settings,
              permissions: settings.permissions.map((p) =>
                p.userId === updated.userId ? updated : p,
              ),
            };
            resolve(updated);
          };
        });
      }
      return Promise.reject(new Error(`Unexpected path: ${path}`));
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    await selectRadixOption("Change role for Sara Malik", "Editor");

    await waitFor(() => {
      expect(
        screen.getByRole("button", { name: "Remove Sara Malik" }),
      ).toBeDisabled();
      expect(
        screen.getByRole("combobox", { name: "Change role for Sara Malik" }),
      ).toBeDisabled();
    });
    expect(
      screen.getByRole("button", { name: "Remove Bilal Ahmed" }),
    ).not.toBeDisabled();
    expect(screen.getByRole("button", { name: "Invite" })).not.toBeDisabled();

    resolveRoleUpdate({ ...sara, role: "Editor" });

    await waitFor(() => {
      expect(
        screen.getByRole("combobox", { name: "Change role for Sara Malik" }),
      ).toHaveTextContent("Editor");
    });
    expect(mockedToast.success).toHaveBeenCalledWith(
      "Updated Sara Malik to Editor.",
    );
  });

  it("shows toast.error and re-enables controls when role change or collaborator removal fails", async () => {
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return createSettings({ permissions: [sara] });
      }
      if (
        path === "/api/documents/doc-42/permissions" &&
        init?.method === "POST"
      ) {
        throw new ApiError(500, "Failed", {
          status: 500,
          detail: "Could not save role change.",
        });
      }
      if (
        path === "/api/documents/doc-42/permissions/user-sara" &&
        init?.method === "DELETE"
      ) {
        throw new ApiError(500, "Failed", {
          status: 500,
          detail: "Could not revoke access right now.",
        });
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    await selectRadixOption("Change role for Sara Malik", "Editor");
    await waitFor(() => {
      expect(mockedToast.error).toHaveBeenCalledWith(
        "Could not save role change.",
      );
    });
    expect(
      screen.getByRole("combobox", { name: "Change role for Sara Malik" }),
    ).not.toBeDisabled();
    expect(
      screen.getByRole("button", { name: "Remove Sara Malik" }),
    ).not.toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: "Remove Sara Malik" }));
    await waitFor(() => {
      expect(mockedToast.error).toHaveBeenCalledWith(
        "Could not revoke access right now.",
      );
    });
    expect(screen.getByText("Sara Malik")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Remove Sara Malik" }),
    ).not.toBeDisabled();
  });

  it("removes a collaborator via the accessible icon-only remove button and recovers focus to the section heading", async () => {
    let settings = createSettings({ permissions: [sara] });
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return settings;
      }
      if (
        path === "/api/documents/doc-42/permissions/user-sara" &&
        init?.method === "DELETE"
      ) {
        settings = { ...settings, permissions: [] };
        return undefined;
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    fireEvent.click(screen.getByRole("button", { name: "Remove Sara Malik" }));

    await waitFor(() => {
      expect(mockedApiRequest).toHaveBeenCalledWith(
        "/api/documents/doc-42/permissions/user-sara",
        { method: "DELETE" },
      );
    });

    expect(await screen.findByText("Only you have access")).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "People with access" }),
    ).toHaveFocus();
    expect(mockedToast.success).toHaveBeenCalledWith(
      "Removed Sara Malik from this document.",
    );
  });

  it("toggles general access between Private and Public (Viewer/Editor) respecting invariants", async () => {
    let settings = createSettings({
      visibility: "Private",
      publicRole: "None",
    });
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return settings;
      }
      if (
        path === "/api/documents/doc-42/visibility" &&
        init?.method === "PUT"
      ) {
        const body = JSON.parse(String(init.body)) as {
          visibility: "Private" | "Public";
          publicRole: "None" | "Viewer" | "Editor";
        };
        settings = {
          ...settings,
          visibility: body.visibility,
          publicRole: body.publicRole,
        };
        return { visibility: body.visibility, publicRole: body.publicRole };
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    const section = screen.getByRole("region", { name: "General access" });
    expect(
      within(section).queryByRole("combobox", { name: "Public link role" }),
    ).not.toBeInTheDocument();
    expect(
      within(section).getByText(
        "Only you and people you invite can open this document.",
      ),
    ).toBeInTheDocument();

    await selectRadixOption("General access level", "Anyone with the link");
    await waitFor(() => {
      expect(mockedApiRequest).toHaveBeenCalledWith(
        "/api/documents/doc-42/visibility",
        {
          method: "PUT",
          body: JSON.stringify({ visibility: "Public", publicRole: "Viewer" }),
        },
      );
    });
    expect(
      await within(section).findByRole("combobox", {
        name: "Public link role",
      }),
    ).toHaveTextContent("Viewer");
    expect(
      within(section).getByText(
        "Anyone on the internet with the link can view this document without signing in.",
      ),
    ).toBeInTheDocument();

    await selectRadixOption("Public link role", "Editor");
    await waitFor(() => {
      expect(mockedApiRequest).toHaveBeenCalledWith(
        "/api/documents/doc-42/visibility",
        {
          method: "PUT",
          body: JSON.stringify({ visibility: "Public", publicRole: "Editor" }),
        },
      );
    });
    expect(
      await within(section).findByText(
        "Anyone on the internet with the link can edit this document without signing in.",
      ),
    ).toBeInTheDocument();

    await selectRadixOption("General access level", "Restricted");
    await waitFor(() => {
      expect(mockedApiRequest).toHaveBeenCalledWith(
        "/api/documents/doc-42/visibility",
        {
          method: "PUT",
          body: JSON.stringify({ visibility: "Private", publicRole: "None" }),
        },
      );
    });
    await waitFor(() => {
      expect(
        within(section).queryByRole("combobox", { name: "Public link role" }),
      ).not.toBeInTheDocument();
    });
  });

  it("displays visibility errors inline, toasts them, and clears them on reopen or document switch", async () => {
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return createSettings({ permissions: [sara] });
      }
      if (path === "/api/documents/doc-99/sharing") {
        return createSettings({ permissions: [bilal] });
      }
      if (
        path === "/api/documents/doc-42/visibility" &&
        init?.method === "PUT"
      ) {
        throw new ApiError(400, "Bad Request", {
          status: 400,
          detail: "Organization policy forbids public links.",
        });
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    const { rerender, queryClient } = renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    await selectRadixOption("General access level", "Anyone with the link");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(
      "Organization policy forbids public links.",
    );
    expect(
      screen.getByRole("combobox", { name: "General access level" }),
    ).toHaveAttribute("aria-invalid", "true");
    expect(mockedToast.error).toHaveBeenCalledWith(
      "Organization policy forbids public links.",
    );

    // Switching documentId clears stale visibility errors and resets form inputs cleanly.
    rerender(
      <QueryClientProvider client={queryClient}>
        <ShareDialog documentId="doc-99" documentTitle="Next Doc" open={true} />
      </QueryClientProvider>,
    );

    expect(await screen.findByText("Bilal Ahmed")).toBeInTheDocument();
    expect(
      screen.queryByText("Organization policy forbids public links."),
    ).not.toBeInTheDocument();

    // Closing and reopening doc-42 also keeps the previous error cleared.
    rerender(
      <QueryClientProvider client={queryClient}>
        <ShareDialog
          documentId="doc-42"
          documentTitle="Sprint Plan"
          open={false}
        />
      </QueryClientProvider>,
    );
    rerender(
      <QueryClientProvider client={queryClient}>
        <ShareDialog
          documentId="doc-42"
          documentTitle="Sprint Plan"
          open={true}
        />
      </QueryClientProvider>,
    );
    await screen.findByText("Sara Malik");
    expect(
      screen.queryByText("Organization policy forbids public links."),
    ).not.toBeInTheDocument();
  });

  it("validates avatarUrl strictly to https:, sets no-referrer, falls back on error, and recovers when avatarUrl changes", async () => {
    const withAvatars: PermissionDto[] = [
      {
        ...sara,
        avatarUrl: "https://cdn.example.com/sara-v1.png",
      },
      {
        ...bilal,
        userId: "user-js",
        displayName: "Bad Scheme",
        avatarUrl: "javascript:alert(1)",
      },
      {
        ...bilal,
        userId: "user-data",
        displayName: "Data Url",
        avatarUrl: "data:image/png;base64,abc",
      },
      {
        ...bilal,
        userId: "user-rel",
        displayName: "Relative Path",
        avatarUrl: "/api/avatars/1",
      },
    ];

    let currentSettings = createSettings({ permissions: withAvatars });
    mockedApiRequest.mockImplementation(async (path, init) => {
      if (path === "/api/documents/doc-42/sharing") {
        return currentSettings;
      }
      if (
        path === "/api/documents/doc-42/permissions" &&
        init?.method === "POST"
      ) {
        const updated: PermissionDto = {
          ...sara,
          role: "Editor",
          avatarUrl: "https://cdn.example.com/sara-v2.png",
        };
        currentSettings = {
          ...currentSettings,
          permissions: currentSettings.permissions.map((p) =>
            p.userId === sara.userId ? updated : p,
          ),
        };
        return updated;
      }
      throw new Error(`Unexpected path: ${path}`);
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    // Radix Dialog portals content into document.body; only the strict https: avatar renders an <img>.
    const images = document.body.querySelectorAll("img");
    expect(images).toHaveLength(1);
    expect(images[0]).toHaveAttribute(
      "src",
      "https://cdn.example.com/sara-v1.png",
    );
    expect(images[0]).toHaveAttribute("referrerpolicy", "no-referrer");

    // Broken image falls back to initials.
    fireEvent.error(images[0]);
    expect(document.body.querySelectorAll("img")).toHaveLength(0);
    expect(screen.getByText("SM")).toBeInTheDocument();

    // Updating to a new valid https: URL clears the failed state and renders the new image.
    await selectRadixOption("Change role for Sara Malik", "Editor");
    await waitFor(() => {
      const updatedImg = document.body.querySelector("img");
      expect(updatedImg).toHaveAttribute(
        "src",
        "https://cdn.example.com/sara-v2.png",
      );
    });
  });

  it("copies the document link to clipboard and reverts Copied back to Copy link if a subsequent copy fails", async () => {
    mockedApiRequest.mockResolvedValue(createSettings());

    const writeText = vi.fn().mockResolvedValueOnce(undefined);
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText },
      configurable: true,
    });

    renderShareDialog({ open: true });
    await screen.findByText("Sara Malik");

    fireEvent.click(screen.getByRole("button", { name: "Copy link" }));
    await waitFor(() => {
      expect(writeText).toHaveBeenCalledWith(
        `${window.location.origin}/docs/doc-42`,
      );
    });
    expect(mockedToast.success).toHaveBeenCalledWith(
      "Link copied to clipboard.",
    );
    expect(screen.getByRole("button", { name: "Copied" })).toBeInTheDocument();

    writeText.mockRejectedValueOnce(new Error("Clipboard denied"));
    fireEvent.click(screen.getByRole("button", { name: "Copied" }));
    await waitFor(() => {
      expect(mockedToast.error).toHaveBeenCalledWith(
        "Could not copy link. Copy the address from your browser bar instead.",
      );
    });
    expect(
      screen.getByRole("button", { name: "Copy link" }),
    ).toBeInTheDocument();
  });

  it("supports controlled open/onOpenChange mode without rendering a default trigger", async () => {
    mockedApiRequest.mockResolvedValue(createSettings());
    const onOpenChange = vi.fn();

    renderShareDialog({ open: true, onOpenChange });
    await screen.findByText("Sara Malik");

    expect(
      screen.queryByRole("button", { name: "Share" }),
    ).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Done" }));
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });
});
