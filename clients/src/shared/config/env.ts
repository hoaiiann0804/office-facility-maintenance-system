const rawDemoFlag = import.meta.env.VITE_ENABLE_DEMO_MODE?.trim().toLowerCase();
const rawApiBaseUrl = import.meta.env.VITE_API_BASE_URL?.trim();
const rawAuthStorageKey = import.meta.env.VITE_AUTH_STORAGE_KEY?.trim();
const rawCsrfCookieName = import.meta.env.VITE_CSRF_COOKIE_NAME?.trim();

function resolveApiBaseUrl(): string {
  if (!rawApiBaseUrl) return "/api";
  // Nếu người dùng đang truy cập qua tên miền Tunnel/Production (không phải localhost)
  // mà biến môi trường lại trỏ về localhost, tự động chuyển sang "/api" để đi qua proxy của Tunnel.
  if (
    typeof window !== "undefined" &&
    window.location.hostname !== "localhost" &&
    window.location.hostname !== "127.0.0.1" &&
    (rawApiBaseUrl.includes("localhost") || rawApiBaseUrl.includes("127.0.0.1"))
  ) {
    return "/api";
  }
  return rawApiBaseUrl;
}

export const env = {
  apiBaseUrl: resolveApiBaseUrl(),
  routerBasename:
    import.meta.env.BASE_URL === "/" ? undefined : import.meta.env.BASE_URL.replace(/\/$/, ""),
  authStorageKey: rawAuthStorageKey || "internal-maintenance.auth",
  csrfCookieName: rawCsrfCookieName || "XSRF-TOKEN",
  isProduction: Boolean(import.meta.env.PROD),
  // Demo UI is opt-in for production builds; the isolated demo stack enables it explicitly.
  enableDemoMode:
    rawDemoFlag === "true" ? true : rawDemoFlag === "false" ? false : !import.meta.env.PROD,
};
