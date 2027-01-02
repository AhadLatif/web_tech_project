import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
} from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

import { ApiError } from "@/lib/apiClient";
import { authApi } from "./authApi";
import { LoginPage } from "./LoginPage";
import { RegisterPage } from "./RegisterPage";
import { VerifyEmailPage } from "./VerifyEmailPage";
import { ResendVerificationPage } from "./ResendVerificationPage";

vi.mock("./authApi", () => ({
  authApi: {
    login: vi.fn(),
    register: vi.fn(),
    verifyEmail: vi.fn(),
    resendVerification: vi.fn(),
    logout: vi.fn(),
    getCurrentUser: vi.fn(),
  },
}));

beforeEach(() => {
  vi.resetAllMocks();
});

afterEach(() => {
  cleanup();
});

function open(path: string, page: React.ReactNode) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/login" element={page} />
          <Route path="/register" element={<RegisterPage />} />
          <Route path="/verify-email" element={<VerifyEmailPage />} />
          <Route
            path="/resend-verification"
            element={<ResendVerificationPage />}
          />
          <Route path="/dashboard" element={<p>Dashboard page</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

it("logs in successfully and redirects to dashboard", async () => {
  vi.mocked(authApi.login).mockResolvedValue({
    id: "user-1",
    email: "test@example.com",
    displayName: "Test User",
  });

  open("/login", <LoginPage />);

  fireEvent.change(screen.getByLabelText("Email address"), {
    target: { value: "test@example.com" },
  });

  fireEvent.change(screen.getByLabelText("Password"), {
    target: { value: "Password123" },
  });

  fireEvent.click(screen.getByRole("button", { name: "Sign in" }));

  expect(await screen.findByText("Dashboard page")).toBeInTheDocument();

  expect(vi.mocked(authApi.login)).toHaveBeenCalledWith({
    email: "test@example.com",
    password: "Password123",
  });
});

it("shows validation errors for invalid login details", async () => {
  open("/login", <LoginPage />);

  fireEvent.change(screen.getByLabelText("Email address"), {
    target: { value: "invalid-email" },
  });

  const form = screen.getByRole("button", { name: "Sign in" }).closest("form");

  expect(form).not.toBeNull();

  fireEvent.submit(form!);

  expect(
    await screen.findByText("Enter a valid email address."),
  ).toBeInTheDocument();

  expect(authApi.login).not.toHaveBeenCalled();
});

it("registers a user and asks them to check their email", async () => {
  vi.mocked(authApi.register).mockResolvedValue({
    message: "Registration successful.",
  });

  open("/register", <RegisterPage />);

  fireEvent.change(screen.getByLabelText("Full name"), {
    target: { value: "Test User" },
  });

  fireEvent.change(screen.getByLabelText("Email address"), {
    target: { value: "test@example.com" },
  });

  fireEvent.change(screen.getByLabelText("Password"), {
    target: { value: "Password123" },
  });

  fireEvent.click(screen.getByRole("button", { name: "Create account" }));

  expect(
    await screen.findByText("Check your email to verify"),
  ).toBeInTheDocument();

  expect(vi.mocked(authApi.register)).toHaveBeenCalledWith({
    displayName: "Test User",
    email: "test@example.com",
    password: "Password123",
  });
});

it("shows an error when the email verification link is incomplete", () => {
  open("/verify-email", <VerifyEmailPage />);

  expect(screen.getByRole("alert")).toHaveTextContent(
    "The verification link is incomplete or invalid.",
  );

  expect(authApi.verifyEmail).not.toHaveBeenCalled();
});

it("verifies an email using the link parameters", async () => {
  vi.mocked(authApi.verifyEmail).mockResolvedValue({
    message: "Email verified successfully.",
  });

  open("/verify-email?userId=user-1&token=valid-token", <VerifyEmailPage />);

  expect(
    await screen.findByText("Email verified successfully."),
  ).toBeInTheDocument();

  expect(vi.mocked(authApi.verifyEmail).mock.calls[0]?.[0]).toEqual({
    userId: "user-1",
    token: "valid-token",
  });

  expect(
    screen.getByRole("link", { name: "Continue to sign in" }),
  ).toBeInTheDocument();
});

it("resends the verification email", async () => {
  vi.mocked(authApi.resendVerification).mockResolvedValue({
    message: "If the account exists, a verification email has been sent.",
  });

  open(
    "/resend-verification?email=test@example.com",
    <ResendVerificationPage />,
  );

  fireEvent.click(
    screen.getByRole("button", {
      name: /resend verification email/i,
    }),
  );

  await waitFor(() => {
    expect(vi.mocked(authApi.resendVerification).mock.calls[0]?.[0]).toEqual({
      email: "test@example.com",
    });
  });
});

function submitLogin() {
  open("/login", <LoginPage />);

  fireEvent.change(screen.getByLabelText("Email address"), {
    target: { value: "test@example.com" },
  });
  fireEvent.change(screen.getByLabelText("Password"), {
    target: { value: "Password123" },
  });
  fireEvent.click(screen.getByRole("button", { name: "Sign in" }));
}

it("shows the 401 message for bad credentials", async () => {
  vi.mocked(authApi.login).mockRejectedValue(
    new ApiError(401, "Invalid email or password."),
  );

  submitLogin();

  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Invalid email or password.",
  );
});

it("offers to resend the link on a 403", async () => {
  vi.mocked(authApi.login).mockRejectedValue(
    new ApiError(403, "Please verify your email first."),
  );

  submitLogin();

  expect(
    await screen.findByText("Resend the link for this account"),
  ).toBeInTheDocument();
});

it("shows the 409 message for a registered email", async () => {
  vi.mocked(authApi.register).mockRejectedValue(
    new ApiError(409, "Email already registered."),
  );

  open("/register", <RegisterPage />);

  fireEvent.change(screen.getByLabelText("Full name"), {
    target: { value: "Test User" },
  });
  fireEvent.change(screen.getByLabelText("Email address"), {
    target: { value: "test@example.com" },
  });
  fireEvent.change(screen.getByLabelText("Password"), {
    target: { value: "Password123" },
  });
  fireEvent.click(screen.getByRole("button", { name: "Create account" }));

  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Email already registered.",
  );
});

it("shows an error for an invalid verification token", async () => {
  vi.mocked(authApi.verifyEmail).mockRejectedValue(
    new ApiError(400, "Invalid or expired verification link."),
  );

  open("/verify-email?userId=user-1&token=bad", <VerifyEmailPage />);

  expect(
    await screen.findByText("Invalid or expired verification link."),
  ).toBeInTheDocument();
});
