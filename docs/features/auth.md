# Feature Notes — Identity & User Management

**Owner:** Rafia Mehmood (Member 1)

## 1. Feature Overview

The Identity & User Management module handles user registration, email verification, login, logout, Google Single Sign-On (SSO), and authenticated user sessions.

## 2. User Flows

### 2.1 Registration and Email Verification

1. The user registers with a display name, email address, and password.
2. A verification link is sent by email.
3. The user opens the link and the email address is confirmed.
4. The user can request another verification email if needed.

### 2.2 Email and Password Login

1. The password is checked first.
2. A wrong password or unknown email returns 401 with a generic message.
3. A correct password on an unverified account returns 403.
4. A successful login issues a session cookie and opens `/dashboard`.

### 2.3 Google Sign-In

1. The user selects "Continue with Google".
2. Google's verified-email claim is checked.
3. A new account is created, or Google is linked to the existing account with the same email.
4. The temporary external cookie is cleared and the user is redirected.

### 2.4 Logout and Current User

- Logout checks the request origin and the `X-Requested-With` header, then clears the session.
- `/api/auth/me` returns the signed-in user, or 401.

## 3. How the Auth Cookie Connects to Other Modules

- The `webtech.auth` cookie is HttpOnly and SameSite=Lax, and is Secure outside Development.
- The same cookie authenticates `/api` requests and `/hubs` connections.
- Unauthenticated `/api` and `/hubs` requests receive 401 instead of a login-page redirect.
- `UserMenu` provides the profile and sign-out menu for use in the dashboard header.

## 4. Edge Cases

- A duplicate email registration returns 409.
- An invalid or expired verification link returns 400. An already verified account returns success.
- Resend verification gives the same reply for unknown and already verified emails.
- Five failed password attempts lock the account for five minutes.
- A locked account receives 401, even with the correct password, so lockout cannot be used to confirm a guessed password.
- Google sign-in is refused while an account is locked.
- Google sign-in on an unverified local account removes its password before confirming the email.
- Google login returns 503 when Google is not configured.
- A cancelled or failed Google sign-in returns to `/login?error=google_auth_failed`.
- Return URLs must be local paths; otherwise `/dashboard` is used.

## 5. Security Measures

- ASP.NET Core Identity password hashing.
- Rate limits per client IP: register 5 per 10 minutes, login 10 per minute, resend 3 per minute.
- Temporary account lockout.
- Secure authentication cookie configuration.
- Google email verification validation.
- Safe return URL validation.
- Email content encoding.
- CORS and WebSocket Origin validation.
- SMTP SSL required outside Development (`Email__UseSsl=true`).

**Deployment note:** behind a reverse proxy, users may share one rate limit unless trusted forwarded headers are configured.

## 6. Key Files

### Backend (`apps/api/Features/Auth/`)

- `AuthController.cs` — HTTP endpoints.
- `AuthDtos.cs` — Request and response types.
- `IAuthService.cs` — Service contract.
- `AuthService.cs` — Login, logout, current user, and shared helpers.
- `AuthService.Registration.cs` — Registration and email verification.
- `AuthService.Google.cs` — Google sign-in.
- `IEmailSender.cs` and `SmtpEmailSender.cs` — Email delivery.

Authentication wiring is in `apps/api/Program.cs`.

### Frontend (`apps/web/src/features/auth/`)

- `authApi.ts` and `useAuth.ts` — API calls and React Query hooks.
- `AuthLayout.tsx` and `PasswordInput.tsx` — Shared page layout and password field.
- `LoginPage.tsx`, `RegisterPage.tsx`, `RegisterSuccess.tsx` — Login and registration.
- `VerifyEmailPage.tsx` and `ResendVerificationPage.tsx` — Email verification.
- `UserMenu.tsx` — Profile and sign-out menu.

Routes are defined in `apps/web/src/App.tsx`.

### Tests

- `tests/Api.Tests/Auth/AuthEndpointTests.cs`
- `apps/web/src/features/auth/AuthPages.test.tsx`

## 7. Testing and Verification

Reported final test results:

- Backend test suite: 108 passed, 0 failed.
- Frontend test suite: 43 passed, 0 failed.
- TypeScript type checking, ESLint, Prettier, and frontend production build: Passed.

Manual verification included registration, email delivery using Mailpit, email verification, password login, Google SSO, session handling, logout, rate limiting, and account lockout.

## 8. Ownership and Scope

This module was implemented and maintained by Rafia Mehmood (Member 1). Changes are in the authentication module, its tests and documentation, plus authentication wiring in `Program.cs` and `App.tsx`.
