import axios from "axios";
import { useEffect } from "react";
import { useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { me } from "../../../shared/api/auth";
import type { AuthUser } from "../../../entities/auth/model/types";
import { useAuthStore } from "../model/auth-store";

function isAuthError(error: unknown) {
  return (
    axios.isAxiosError(error) && (error.response?.status === 401 || error.response?.status === 403)
  );
}

function isSameUser(left: AuthUser, right: AuthUser) {
  return (
    left.id === right.id &&
    left.fullName === right.fullName &&
    left.email === right.email &&
    left.roleName === right.roleName &&
    left.departmentId === right.departmentId &&
    left.departmentName === right.departmentName &&
    left.departmentIsMaintenanceTeam === right.departmentIsMaintenanceTeam &&
    left.isActive === right.isActive &&
    left.mustChangePassword === right.mustChangePassword
  );
}

export function useAuthMeQuery() {
  const hydrated = useAuthStore((state) => state.hydrated);
  const signedOut = useAuthStore((state) => state.signedOut);
  const session = useAuthStore((state) => state.session);
  const setSession = useAuthStore((state) => state.setSession);
  const signOut = useAuthStore((state) => state.signOut);

  const query = useQuery({
    queryKey: ["auth", "me"],
    queryFn: me,
    // Chỉ khôi phục phiên bằng cookie lúc khởi động; sau logout không để request/cache cũ đăng nhập lại.
    enabled: hydrated && !signedOut,
    retry: false,
    staleTime: 0,
  });

  useEffect(() => {
    if (signedOut || !query.data) {
      return;
    }

    if (!query.data.user.isActive) {
      toast.error("Tài khoản của bạn đã bị vô hiệu hóa. Vui lòng liên hệ Quản trị viên.");
      signOut();
      return;
    }

    if (
      session &&
      isSameUser(session.user, query.data.user) &&
      session.isDemoSession === query.data.isDemoSession
    ) {
      return;
    }

    setSession({
      user: query.data.user,
      isDemoSession: query.data.isDemoSession,
    });
  }, [query.data, session, setSession, signOut, signedOut]);

  useEffect(() => {
    if (!session || !query.error) {
      return;
    }

    if (isAuthError(query.error)) {
      console.error("Session authorization check failed:", query.error);
      if (axios.isAxiosError(query.error) && query.error.response?.status === 403) {
        toast.error("Tài khoản của bạn đã bị khóa hoặc vô hiệu hóa.");
      }
      signOut();
    }
  }, [query.error, session, signOut]);

  return {
    // A disabled auth query can remain in TanStack Query's pending state after sign-out
    // or cache clearing. Only block app bootstrap while an enabled session check is running.
    isCheckingAuth: hydrated && !signedOut && query.isPending,
  };
}
