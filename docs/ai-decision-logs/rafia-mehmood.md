# AI Decision Log — Rafia Mehmood (Member 1)

Use the template in [TEMPLATE.md](TEMPLATE.md). Record meaningful engineering decisions honestly—never paste secrets or invent test results.
## 2026-12-31 — Identity & User Authentication Implementation

- **Member:** Rafia Mehmood (Member 1)
- **Issue / PR:** Feature branch `feat/m1-identity-auth`
- **AI Tool / Model:** ChatGPT
- **Problem Asked:** How should we implement a secure and user-friendly authentication system for our collaborative document editor using the existing ASP.NET Core Identity backend and React frontend?
- **AI Recommendation:** Use ASP.NET Core Identity for account management, email/password authentication, email verification, secure cookie-based sessions and optional Google OAuth sign-in. Keep authentication endpoints under `/api/auth` and connect them with dedicated React authentication pages.
- **Alternatives Considered:** Implementing authentication manually, using an external authentication provider, or keeping authentication logic directly inside the frontend.
- **Human Decision & Reasoning:** Adopted ASP.NET Core Identity because it was already part of the project foundation and provides built-in password hashing, account management, verification tokens and cookie authentication. Google Sign-in was also included to provide an additional login option.
- **Implementation Outcome:** Implemented registration, email verification, resend verification, login, logout, current-user session retrieval and Google Sign-in. Added authentication DTOs, an authentication controller and frontend pages. Configured Google OAuth credentials using local .NET User Secrets instead of committing sensitive credentials.
- **Verification Performed:** Successfully built the backend and frontend. Tested registration, email verification, duplicate verification, resend verification, login with valid and invalid passwords, logout, invalid verification tokens and password validation. Verified that verification emails were received through Mailpit. Google Sign-in was successfully tested before moving credentials to User Secrets; it has not yet been re-tested after that configuration change.

## Pending Review Improvements

The initial implementation received review comments identifying file-location, security, backend architecture, frontend structure, automated testing and documentation improvements. These items will be addressed before requesting the PR to be merged.
