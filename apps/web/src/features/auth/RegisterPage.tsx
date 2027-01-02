import { useState } from "react";
import { Link } from "react-router-dom";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { zodResolver } from "@hookform/resolvers/zod";

import { ApiError } from "@/lib/apiClient";
import { authApi } from "./authApi";
import { AuthLayout } from "./AuthLayout";
import { PasswordInput } from "./PasswordInput";
import { RegisterSuccess } from "./RegisterSuccess";

const registerSchema = z.object({
  displayName: z
    .string()
    .trim()
    .min(1, "Name is required.")
    .max(100, "Name is too long."),

  email: z.email("Enter a valid email address."),

  password: z
    .string()
    .min(8, "Password must contain at least 8 characters.")
    .regex(/[A-Z]/, "Password must contain an uppercase letter.")
    .regex(/[a-z]/, "Password must contain a lowercase letter.")
    .regex(/[0-9]/, "Password must contain a digit."),
});

type RegisterFormData = z.infer<typeof registerSchema>;

export function RegisterPage() {
  const [apiError, setApiError] = useState("");
  const [registeredEmail, setRegisteredEmail] = useState("");

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<RegisterFormData>({
    resolver: zodResolver(registerSchema),
    defaultValues: {
      displayName: "",
      email: "",
      password: "",
    },
  });

  const onSubmit = async (data: RegisterFormData) => {
    setApiError("");

    try {
      await authApi.register(data);

      setRegisteredEmail(data.email.trim());
    } catch (error) {
      setApiError(
        error instanceof ApiError
          ? error.message
          : "Registration failed. Please try again.",
      );
    }
  };

  if (registeredEmail) {
    return <RegisterSuccess email={registeredEmail} />;
  }

  return (
    <AuthLayout
      title="Create an account"
      subtitle="Join WEB Tech Project"
      showGoogle
    >
      <form onSubmit={handleSubmit(onSubmit)} className="space-y-5">
        <div>
          <label
            htmlFor="displayName"
            className="mb-1.5 block text-sm font-medium text-ink"
          >
            Full name
          </label>

          <input
            id="displayName"
            type="text"
            autoComplete="name"
            placeholder="Enter your name"
            {...register("displayName")}
            className="w-full rounded-md border border-border bg-canvas px-3 py-2.5 text-sm text-ink outline-none focus:border-primary"
          />

          {errors.displayName && (
            <p className="mt-1 text-sm text-danger">
              {errors.displayName.message}
            </p>
          )}
        </div>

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
            autoComplete="new-password"
            placeholder="Create a password"
            {...register("password")}
          />

          {errors.password && (
            <p className="mt-1 text-sm text-danger">
              {errors.password.message}
            </p>
          )}

          <p className="mt-1.5 text-xs text-muted">
            At least 8 characters, including uppercase, lowercase and a digit.
          </p>
        </div>

        {apiError && (
          <p role="alert" className="text-sm text-danger">
            {apiError}
          </p>
        )}

        <button
          type="submit"
          disabled={isSubmitting}
          className="w-full rounded-md bg-primary px-4 py-2.5 text-sm font-medium text-white transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {isSubmitting ? "Creating account..." : "Create account"}
        </button>

        <p className="text-center text-sm text-muted">
          Already have an account?{" "}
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

export default RegisterPage;
