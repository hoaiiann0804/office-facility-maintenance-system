import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "../../auth/model/auth-store";
import { getDashboardCharts, type ChartDataResponse } from "../../../shared/api/dashboard";

export const useDashboardChartsQuery = () => {
  const user = useAuthStore((state) => state.session?.user);
  return useQuery<ChartDataResponse, Error>({
    queryKey: ["dashboard", "charts", user?.id, user?.roleName, user?.departmentId],
    enabled: Boolean(user),
    queryFn: getDashboardCharts,
  });
};
