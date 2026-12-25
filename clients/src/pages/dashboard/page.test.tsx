import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { DashboardPage } from "./page";

const summary = vi.hoisted(() => vi.fn());
vi.mock("@/features/dashboard/api/use-dashboard-summary-query", () => ({
  useDashboardSummaryQuery: summary,
}));
vi.mock("@/features/dashboard/api/use-dashboard-charts-query", () => ({
  useDashboardChartsQuery: () => ({ isLoading: true }),
}));
vi.mock("@/features/tickets/api/use-tickets-query", () => ({
  useTicketsQuery: () => ({ data: { items: [] } }),
}));

afterEach(cleanup);

function showDashboard(result: object) {
  summary.mockReturnValue(result);
  render(
    <MemoryRouter>
      <DashboardPage />
    </MemoryRouter>,
  );
}

it("shows server totals even when recent tickets are empty", () => {
  showDashboard({
    data: {
      sla: {
        metSlaCount: 100,
        missedSlaCount: 20,
        pendingPauseReviewCount: 1,
        breachedActiveCount: 7,
        complianceRate: 83.3,
      },
    },
  });
  expect(screen.getByText("83,3%")).toBeInTheDocument();
  expect(screen.getByText("7")).toBeInTheDocument();
  expect(screen.getByText(/100\/120.*1 chờ duyệt/)).toBeInTheDocument();
});

it.each([
  [null, "Chưa có kết quả"],
  [0, "0%"],
])("distinguishes an empty SLA denominator from zero compliance (%s)", (rate, label) => {
  showDashboard({
    data: {
      sla: {
        complianceRate: rate,
        metSlaCount: 0,
        missedSlaCount: rate === null ? 0 : 1,
        pendingPauseReviewCount: 0,
        breachedActiveCount: 0,
      },
    },
  });
  expect(screen.getByText(label)).toBeInTheDocument();
});

it("distinguishes summary errors from empty results", () => {
  showDashboard({ isError: true });
  expect(screen.getAllByText("Lỗi tải SLA")).toHaveLength(2);
  expect(screen.queryByText("100%")).not.toBeInTheDocument();
});
