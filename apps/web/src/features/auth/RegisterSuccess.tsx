import { useMutation } from "@tanstack/react-query";
import { Link } from "react-router-dom";

import { authApi } from "./authApi";
import { AuthLayout } from "./AuthLayout";

export function RegisterSuccess({ email }: { email: string }) {
  const resend = useMutation({ mutationFn: authApi.resendVerification });

  return (
    <AuthLayout title="Check your email to verify" subtitle={email}>
      <div className="space-y-4 text-center">
        <p className="text-sm text-muted">
          Open the verification link we sent you, then sign in.
        </p>

        {resend.isSuccess && (
          <p role="status" className="text-sm text-success">
            {resend.data.message}
          </p>
        )}

        {resend.isError && (
          <p role="alert" className="text-sm text-danger">
            {resend.error.message}
          </p>
        )}

        <button
          type="button"
          onClick={() => resend.mutate({ email })}
          disabled={resend.isPending}
          className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-medium text-white hover:opacity-90 disabled:opacity-60"
        >
          {resend.isPending ? "Sending..." : "Resend verification email"}
        </button>

        <Link
          to="/login"
          className="block text-sm text-primary hover:underline"
        >
          Sign in
        </Link>
      </div>
    </AuthLayout>
  );
}
