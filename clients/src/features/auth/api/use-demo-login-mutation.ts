import { useMutation } from "@tanstack/react-query";
import type { RoleName } from "../../../entities/auth/model/types";
import { loginToDemo } from "../../../shared/api/auth";
import { useAuthStore } from "../model/auth-store";

export function useDemoLoginMutation() {
  const setSession = useAuthStore((state) => state.setSession);

  return useMutation({
    mutationFn: (persona: RoleName) => loginToDemo(persona),
    onSuccess: (response) => {
      setSession({
        accessToken: response.accessToken,
        user: response.user,
        // UI chỉ dùng cờ này để ẩn chức năng đổi role; API vẫn là ranh giới bảo mật thật.
        isDemoSession: true,
      });
    },
  });
}
