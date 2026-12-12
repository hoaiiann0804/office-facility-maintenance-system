import { useMutation, useQueryClient } from "@tanstack/react-query";
import { login } from "../../../shared/api/auth";
import { useAuthStore } from "../model/auth-store";

export function useLoginMutation() {
  const setSession = useAuthStore((state) => state.setSession);
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: login,
    onSuccess: (response) => {
      setSession({
        user: response.user,
        isDemoSession: response.isDemoSession,
      });
      queryClient.setQueryData(["auth", "me"], response);
    },
  });
}
