import { apiRequest } from "@/lib/apiClient";

export interface UserDto {
  id: string;
  email: string;
  displayName: string;
  avatarUrl?: string | null;
}

export interface RegisterRequest {
  displayName: string;
  email: string;
  password: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface VerifyEmailRequest {
  userId: string;
  token: string;
}

export interface ResendVerificationRequest {
  email: string;
}

export interface MessageResponse {
  message: string;
}

const API = "/api/auth";

export const authApi = {
  register: (data: RegisterRequest) =>
    apiRequest<MessageResponse>(`${API}/register`, {
      method: "POST",
      body: JSON.stringify(data),
    }),

  login: (data: LoginRequest) =>
    apiRequest<UserDto>(`${API}/login`, {
      method: "POST",
      body: JSON.stringify(data),
    }),

  logout: () =>
    apiRequest<void>(`${API}/logout`, {
      method: "POST",
    }),

  getCurrentUser: () => apiRequest<UserDto>(`${API}/me`),

  verifyEmail: (data: VerifyEmailRequest) =>
    apiRequest<MessageResponse>(`${API}/verify-email`, {
      method: "POST",
      body: JSON.stringify(data),
    }),

  resendVerification: (data: ResendVerificationRequest) =>
    apiRequest<MessageResponse>(`${API}/resend-verification`, {
      method: "POST",
      body: JSON.stringify(data),
    }),
};
