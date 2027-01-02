import { Navigate } from "react-router-dom";

export { LoginPage } from "./LoginPage";
export { RegisterPage } from "./RegisterPage";
export { VerifyEmailPage } from "./VerifyEmailPage";
export { ResendVerificationPage } from "./ResendVerificationPage";

export function SessionPage() {
  return <Navigate to="/dashboard" replace />;
}
