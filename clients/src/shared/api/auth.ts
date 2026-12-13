import { http, setCsrfToken } from "./http";
import type {
  ChangePasswordRequest,
  ChangePasswordResponse,
  LoginRequest,
  LoginResponse,
  RoleName,
} from "../../entities/auth/model/types";

export async function login(request: LoginRequest) {
  const { data } = await http.post<LoginResponse>("/auth/login", request);
  setCsrfToken(data.csrfToken);
  return data;
}

export async function loginToDemo(persona: RoleName) {
  const { data } = await http.post<LoginResponse>("/auth/demo-session", { persona });
  setCsrfToken(data.csrfToken);
  return data;
}

export async function loginWithGoogle(idToken: string) {
  const { data } = await http.post<LoginResponse>("/auth/google", { idToken });
  setCsrfToken(data.csrfToken);
  return data;
}

export async function switchRole(roleName: string) {
  const { data } = await http.post<LoginResponse>("/auth/switch-role", { roleName });
  setCsrfToken(data.csrfToken);
  return data;
}

export async function me() {
  const { data } = await http.get<LoginResponse>("/auth/me");
  setCsrfToken(data.csrfToken);
  return data;
}

export async function changePassword(request: ChangePasswordRequest) {
  const { data } = await http.post<ChangePasswordResponse>("/auth/change-password", request);
  setCsrfToken(data.csrfToken);
  return data;
}

export async function logout() {
  const { data } = await http.post<void>("/auth/logout");
  setCsrfToken(null);
  return data;
}
