import { useState } from "react";
import { Link, useLocation, useSearchParams } from "react-router-dom";
import { useMutation } from "@tanstack/react-query";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { zodResolver } from "@hookform/resolvers/zod";

import { ApiError } from "@/lib/apiClient";
import { authApi } from "./authApi";
import { AuthLayout } from "./AuthLayout";

const resendSchema = z.object({
  email: z.email("Enter a valid email address."),
});

type ResendFormData = z.infer<typeof resendSchema>;

interface LocationState {
  message?: string;
}

export function ResendVerificationPage() {
  const [searchParams] = useSearchParams();
  const location = useLocation();

  const state = location.state as LocationState | null;
  const [apiError, setApiError] = useState("");

  const mutation = useMutation({
    mutationFn: authApi.resendVerification,
  });

  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<ResendFormData>({
    resolver: zodResolver(resendSchema),
    defaultValues: {
      email: searchParams.get("email") ?? "",
    },
  });

  const onSubmit = async (data: ResendFormData) => {
    setApiError("");

    try {
      await mutation.mutateAsync({
        email: data.email.trim(),
      });
    } catch (error) {
      setApiError(
        error instanceof ApiError
          ? error.message
          : "Unable to send the verification email. Please try again.",
      );
    }
  };

  return (
    <AuthLayout
      title="Verify your email"
      subtitle="Request a new verification link"
    >
      <form onSubmit={handleSubmit(onSubmit)} className="space-y-5">
        {state?.message && !mutation.isSuccess && (
          <p className="text-sm text-muted">{state.message}</p>
        )}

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

        {mutation.isSuccess && (
          <p role="status" className="text-sm text-muted">
            {mutation.data.message}
          </p>
        )}

        {apiError && (
          <p role="alert" className="text-sm text-danger">
            {apiError}
          </p>
        )}

        <button
          type="submit"
          disabled={mutation.isPending}
          className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-medium text-white transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {mutation.isPending ? "Sending..." : "Resend verification email"}
        </button>

        <p className="text-center text-sm text-muted">
          Already verified?{" "}
          <Link
            to="/login"
            className="font-medium text-primary hover:underline"
          >
            Sign in
          </Link>
        </p>
      </form>
    </AuthLayout>
  );
}

export default ResendVerificationPage;
