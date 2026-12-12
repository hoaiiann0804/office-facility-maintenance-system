import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { RoleName } from "../../../entities/auth/model/types";
import { loginToDemo } from "../../../shared/api/auth";
import { useAuthStore } from "../model/auth-store";

export function useDemoLoginMutation() {
  const setSession = useAuthStore((state) => state.setSession);
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (persona: RoleName) => loginToDemo(persona),
    onSuccess: (response) => {
      setSession({
        user: response.user,
        // UI dùng metadata này để ẩn chức năng demo role switcher; server vẫn tự kiểm tra quyền.
        isDemoSession: response.isDemoSession,
      });
      queryClient.setQueryData(["auth", "me"], response);
    },
  });
}
