import { useMutation, useQueryClient } from "@tanstack/react-query";
import axios from "axios";
import { changePassword } from "../../../shared/api/auth";
import { logout } from "../../../shared/api/auth";
import type { ChangePasswordRequest } from "../../../entities/auth/model/types";
import { useAuthStore } from "../model/auth-store";

function isAuthError(error: unknown) {
  return axios.isAxiosError(error) && error.response?.status === 401;
}

export function useChangePasswordMutation() {
  const queryClient = useQueryClient();
  const signOut = useAuthStore((state) => state.signOut);

  return useMutation({
    mutationFn: (payload: ChangePasswordRequest) => changePassword(payload),
    onSuccess: async () => {
      // Backend thu hồi toàn bộ refresh token và access token hiện tại vẫn mang claim cũ;
      // đăng xuất tại client buộc đăng nhập lại bằng mật khẩu mới để nhận phiên có claim đúng.
      try {
        await logout();
      } finally {
        useAuthStore.getState().signOut();
      }
      void queryClient.clear();
    },
    onError: (error) => {
      if (isAuthError(error)) signOut();
    },
  });
}
