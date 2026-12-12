import { useMutation, useQueryClient } from "@tanstack/react-query";
import { loginWithGoogle } from "../../../shared/api/auth";
import { useAuthStore } from "../model/auth-store";

export function useGoogleLoginMutation() {
  const setSession = useAuthStore((state) => state.setSession);
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (idToken: string) => loginWithGoogle(idToken),
    onSuccess: (response) => {
      setSession({
        user: response.user,
        isDemoSession: response.isDemoSession,
      });
      queryClient.setQueryData(["auth", "me"], response);
    },
  });
}
