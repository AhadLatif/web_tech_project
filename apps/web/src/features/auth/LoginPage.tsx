import { useState } from "react";
import { z } from "zod";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm } from "react-hook-form";
import { useNavigate, useSearchParams, Link } from "react-router-dom";

import { ApiError } from "@/lib/apiClient";
import { useLogin } from "./useAuth";
import { AuthLayout } from "./AuthLayout";
import { PasswordInput } from "./PasswordInput";

const loginSchema = z.object({
  email: z.email("Enter a valid email address."),
  password: z.string().min(1, "Password is required."),
});

type LoginFormData = z.infer<typeof loginSchema>;

export function LoginPage() {
  const navigate = useNavigate();
  const login = useLogin();
  const [searchParams] = useSearchParams();
  const googleError =
    searchParams.get("error") === "google_auth_failed"
      ? "Google sign-in failed. Please try again."
      : "";

  const [apiError, setApiError] = useState("");
  const [unverifiedEmail, setUnverifiedEmail] = useState("");

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<LoginFormData>({
    resolver: zodResolver(loginSchema),
    defaultValues: {
      email: "",
      password: "",
    },
  });

  const onSubmit = async (data: LoginFormData) => {
    setApiError("");
    setUnverifiedEmail("");

    try {
      await login.mutateAsync(data);

      navigate("/dashboard", { replace: true });
    } catch (error) {
      if (error instanceof ApiError && error.status === 403) {
        setUnverifiedEmail(data.email);
      }

      setApiError(
        error instanceof ApiError
          ? error.message
          : "Unable to sign in. Please try again.",
      );
    }
  };

  return (
    <AuthLayout
      title="Welcome back"
      subtitle="Sign in to your WEB Tech account"
      showGoogle
    >
      <form onSubmit={handleSubmit(onSubmit)} className="space-y-5">
        <div>
          <label
            htmlFor="email"
            className="mb-1.5 block text-sm font-medium text-ink"
          >
            Email address
          </label>

          <input
            id="email"
            type="email"
            autoComplete="email"
            placeholder="you@example.com"
            {...register("email")}
            className="w-full rounded-md border border-border bg-canvas px-3 py-2.5 text-sm text-ink outline-none focus:border-primary"
          />

          {errors.email && (
            <p className="mt-1 text-sm text-danger">{errors.email.message}</p>
          )}
        </div>

        <div>
          <label
            htmlFor="password"
            className="mb-1.5 block text-sm font-medium text-ink"
          >
            Password
          </label>

          <PasswordInput
            id="password"
            autoComplete="current-password"
            placeholder="Enter your password"
            {...register("password")}
          />

          {errors.password && (
            <p className="mt-1 text-sm text-danger">
              {errors.password.message}
            </p>
          )}
        </div>

        {(apiError || googleError) && (
          <p role="alert" className="text-sm text-danger">
            {apiError || googleError}
          </p>
        )}

        {unverifiedEmail && (
          <Link
            to={`/resend-verification?email=${encodeURIComponent(unverifiedEmail)}`}
            className="block text-sm font-medium text-primary hover:underline"
          >
            Resend the link for this account
          </Link>
        )}

        <button
          type="submit"
          disabled={isSubmitting}
          className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-medium text-white transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {isSubmitting ? "Signing in..." : "Sign in"}
        </button>

        <p className="text-center text-sm text-muted">
          Don't have an account?{" "}
          <Link
            to="/register"
            className="font-medium text-primary hover:underline"
          >
            Create account
          </Link>
        </p>

        <p className="text-center text-sm text-muted">
          Need another verification email?{" "}
          <Link
            to="/resend-verification"
            className="font-medium text-primary hover:underline"
          >
            Resend verification
          </Link>
        </p>
      </form>
    </AuthLayout>
  );
}

export default LoginPage;
