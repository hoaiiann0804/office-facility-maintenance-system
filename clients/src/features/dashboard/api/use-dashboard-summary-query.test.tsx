import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook, waitFor } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { useAuthStore } from "../../auth/model/auth-store";
import { useDashboardSummaryQuery } from "./use-dashboard-summary-query";

const fetchSummary = vi.hoisted(() => vi.fn());
vi.mock("../../../shared/api/dashboard", () => ({ getDashboardSummary: fetchSummary }));

it("does not reuse the previous user's fresh summary while loading the next account", async () => {
  const client = new QueryClient({ defaultOptions: { queries: { staleTime: 30_000 } } });
  const login = (id: number) =>
    useAuthStore.getState().setSession({
      user: {
        id,
        fullName: "Demo",
        email: "demo@example.test",
        roleName: "Staff",
        departmentId: 1,
        departmentIsMaintenanceTeam: false,
        isActive: true,
        mustChangePassword: false,
      },
    });
  fetchSummary
    .mockResolvedValueOnce({ totalTickets: 10 })
    .mockResolvedValueOnce({ totalTickets: 2 });
  login(1);
  const { result, unmount } = renderHook(useDashboardSummaryQuery, {
    wrapper: ({ children }) => (
      <QueryClientProvider client={client}>{children}</QueryClientProvider>
    ),
  });
  try {
    await waitFor(() => expect(result.current.data?.totalTickets).toBe(10));
    act(() => login(2));
    expect(result.current.data).toBeUndefined();
    await waitFor(() => expect(result.current.data?.totalTickets).toBe(2));
  } finally {
    unmount();
    client.clear();
    useAuthStore.getState().setSession(null);
  }
});
