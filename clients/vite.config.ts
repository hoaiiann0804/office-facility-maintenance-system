import { defineConfig, loadEnv } from "vite";
import react from "@vitejs/plugin-react";
import path from "path";

// https://vite.dev/config/
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), "");
  const apiBaseUrl = env.VITE_API_BASE_URL || "/api";
  const apiProxyPath = apiBaseUrl.startsWith("/") ? apiBaseUrl : "/api";
  const apiProxyRewrite = apiProxyPath.startsWith("/demo/")
    ? (requestPath: string) => requestPath.replace(/^\/demo/, "")
    : undefined;

  return {
    base: env.VITE_BASE_PATH || "/",
    plugins: [react()],
    resolve: {
      alias: {
        "@": path.resolve(__dirname, "./src"),
      },
    },
    server: {
      host: true,
      port: 5173,
      // Khóa cứng cổng 5173 cho môi trường Development: nếu có tiến trình lạ chiếm cổng sẽ báo lỗi rõ ràng ngay
      // thay vì âm thầm nhảy sang 5174 (bản Selfhost đã được tách riêng sang cổng 127.0.0.1:5180).
      strictPort: true,
      // Cho phép truy cập qua tên miền Tunnel (Cloudflare Tunnel, Ngrok, Custom Domain) không bị Vite chặn
      allowedHosts: true,
      proxy: {
        [apiProxyPath]: {
          target: "http://localhost:5253",
          ...(apiProxyRewrite ? { rewrite: apiProxyRewrite } : {}),
        },
        "/swagger": "http://localhost:5253",
      },
    },
    preview: {
      host: true,
      port: 5173,
      allowedHosts: true,
      proxy: {
        [apiProxyPath]: {
          target: "http://localhost:5253",
          ...(apiProxyRewrite ? { rewrite: apiProxyRewrite } : {}),
        },
        "/swagger": "http://localhost:5253",
      },
    },
  };
});
