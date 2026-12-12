import { create } from "zustand";
import type { AuthSession } from "../../../entities/auth/model/types";
import { clearLocalStorage } from "../../../shared/lib/storage";

type AuthState = {
  session: AuthSession | null;
  hydrated: boolean;
  // Phân biệt lần khởi động cần khôi phục phiên từ cookie với trạng thái người dùng vừa chủ động đăng xuất.
  signedOut: boolean;
  hydrate: () => void;
  setSession: (session: AuthSession | null) => void;
  signOut: () => void;
};

export const useAuthStore = create<AuthState>((set) => ({
  session: null,
  hydrated: false,
  signedOut: false,
  hydrate: () => {
    // Xóa một lần các bearer token cũ đã lưu bởi phiên bản SPA trước khi chuyển sang BFF.
    clearLocalStorage();
    set({ session: null, hydrated: true, signedOut: false });
  },
  setSession: (session) => set({ session, ...(session ? { signedOut: false } : {}) }),
  signOut: () => set({ session: null, signedOut: true }),
}));
