import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import path from "path";

// https://vite.dev/config/
export default defineConfig({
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
      "/api": "http://localhost:5253",
      "/swagger": "http://localhost:5253",
    },
  },
  preview: {
    host: true,
    port: 5173,
    allowedHosts: true,
    proxy: {
      "/api": "http://localhost:5253",
      "/swagger": "http://localhost:5253",
    },
  },
});
