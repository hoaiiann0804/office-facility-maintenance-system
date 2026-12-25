import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "../../auth/model/auth-store";
import { getDashboardSummary, type DashboardSummaryResponse } from "../../../shared/api/dashboard";

export const useDashboardSummaryQuery = () => {
  const user = useAuthStore((state) => state.session?.user);
  return useQuery<DashboardSummaryResponse, Error>({
    queryKey: ["dashboard", "summary", user?.id, user?.roleName, user?.departmentId],
    enabled: Boolean(user),
    queryFn: getDashboardSummary,
  });
};
