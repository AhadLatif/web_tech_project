import { useEffect, useRef } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useMutation } from "@tanstack/react-query";

import { ApiError } from "@/lib/apiClient";
import { authApi } from "./authApi";
import { AuthLayout } from "./AuthLayout";

export function VerifyEmailPage() {
  const [searchParams] = useSearchParams();

  // A new key resets the verification state when the link parameters change.
  return <VerifyEmail key={searchParams.toString()} />;
}

function VerifyEmail() {
  const [searchParams] = useSearchParams();
  const hasSubmitted = useRef(false);

  const userId = searchParams.get("userId");
  const token = searchParams.get("token");

  const mutation = useMutation({
    mutationFn: authApi.verifyEmail,
  });

  const missingParameters = !userId || !token;

  useEffect(() => {
    if (missingParameters || hasSubmitted.current) {
      return;
    }

    hasSubmitted.current = true;

    mutation.mutate({
      userId,
      token,
    });
  }, [missingParameters, userId, token, mutation]);

  let message = "";
  let isError = false;

  if (missingParameters) {
    message = "The verification link is incomplete or invalid.";
    isError = true;
  } else if (mutation.isPending) {
    message = "Verifying your email address...";
  } else if (mutation.isSuccess) {
    message = mutation.data.message;
  } else if (mutation.isError) {
    message =
      mutation.error instanceof ApiError
        ? mutation.error.message
        : "Email verification failed. Please try again.";

    isError = true;
  }

  return (
    <AuthLayout
      title="Email verification"
      subtitle="Confirm your email address"
    >
      <div className="space-y-5 text-center">
        <p
          role={isError ? "alert" : "status"}
          className={`text-sm ${
            isError
              ? "text-danger"
              : mutation.isSuccess
                ? "text-success"
                : "text-muted"
          }`}
        >
          {message}
        </p>

        {mutation.isPending && (
          <div
            aria-hidden="true"
            className="h-10 animate-pulse rounded-md bg-border"
          />
        )}

        {!mutation.isPending && (
          <div className="space-y-3">
            {mutation.isSuccess && (
              <Link
                to="/login"
                className="block w-full rounded-md bg-primary px-4 py-2.5 text-sm font-medium text-white hover:opacity-90"
              >
                Continue to sign in
              </Link>
            )}

            {isError && (
              <Link
                to="/resend-verification"
                className="block text-sm font-medium text-primary hover:underline"
              >
                Request a new verification link
              </Link>
            )}
          </div>
        )}
      </div>
    </AuthLayout>
  );
}

export default VerifyEmailPage;
