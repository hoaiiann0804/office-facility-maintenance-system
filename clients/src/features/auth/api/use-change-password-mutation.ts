import { useMutation, useQueryClient } from "@tanstack/react-query";
import axios from "axios";
import { changePassword } from "../../../shared/api/auth";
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
    onSuccess: (response) => {
      // The API rotates this browser into a fresh session and revokes the user's other sessions.
      queryClient.setQueryData(["auth", "me"], response);
      useAuthStore.getState().setSession({
        user: response.user,
        isDemoSession: response.isDemoSession,
      });
    },
    onError: (error) => {
      if (isAuthError(error)) signOut();
    },
  });
}
