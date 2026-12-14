import axios from "axios";
import { env } from "../config/env";

type CsrfRetryConfig = { _csrfRetry?: boolean };

let csrfToken: string | null = null;

export function setCsrfToken(token: string | null) {
  csrfToken = token;
}

// Cookie phiên HttpOnly được browser gửi tự động; frontend chỉ gửi thêm CSRF token không bí mật.
export const http = axios.create({
  baseURL: env.apiBaseUrl,
  withCredentials: true,
  headers: { "Content-Type": "application/json" },
});

http.interceptors.request.use((config) => {
  if (typeof document === "undefined") return config;
  const csrfCookie = document.cookie
    .split(";")
    .map((part) => part.trim())
    .find((part) => part.startsWith(`${env.csrfCookieName}=`));
  // On same-origin deployments the readable cookie is the source of truth. A tab
  // may retain an older in-memory token after another tab refreshed or replaced
  // the session. For cross-origin API deployments the cookie is not readable by
  // the SPA, so use the token returned by the authenticated auth endpoints.
  const token = csrfCookie
    ? decodeURIComponent(csrfCookie.slice(`${env.csrfCookieName}=`.length))
    : csrfToken;
  if (token) {
    config.headers.set("X-XSRF-TOKEN", token);
  }
  return config;
});

http.interceptors.response.use(
  (response) => response,
  async (error: unknown) => {
    if (!axios.isAxiosError(error) || error.response?.status !== 403 || !error.config) {
      return Promise.reject(error);
    }
    const message = (error.response.data as { message?: string } | undefined)?.message;
    const config = error.config as typeof error.config & CsrfRetryConfig;
    if (message !== "CSRF validation failed." || config._csrfRetry) return Promise.reject(error);

    try {
      // Tab khác có thể vừa đổi session nên lấy CSRF token mới rồi retry đúng request một lần.
      config._csrfRetry = true;
      const { data } = await axios.get<{ csrfToken: string | null }>(`${env.apiBaseUrl}/auth/me`, {
        withCredentials: true,
      });
      if (!data.csrfToken) return Promise.reject(error);
      setCsrfToken(data.csrfToken);
      config.headers.set("X-XSRF-TOKEN", data.csrfToken);
      return http(config);
    } catch {
      return Promise.reject(error);
    }
  },
);
