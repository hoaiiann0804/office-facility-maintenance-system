import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { TICKET_PRIORITIES, TICKET_WORKFLOW_STATUSES } from "../../entities/ticket/model/constants";
import type {
  TicketHistoryItem,
  TicketPriority,
  TicketStatus,
  TicketQuery,
  TicketSavedView,
  TicketVendorLog,
  TicketVendorCostStatus,
} from "../../entities/ticket/model/types";
import { useTicketDetailQuery } from "../../features/tickets/api/use-ticket-detail-query";
import { useTicketsQuery } from "../../features/tickets/api/use-tickets-query";
import { useAuthStore } from "../../features/auth/model/auth-store";
import {
  createTicketSavedView,
  deleteTicketSavedView,
  getTicketSavedViews,
  updateTicketSavedView,
  getTicketVendorCostHistory,
  updateTicketVendorCost,
} from "../../shared/api/tickets";
import { CreateTicketModal } from "../../features/tickets/components/create-ticket-modal";
import { EditTicketModal } from "../../features/tickets/components/edit-ticket-modal";
import { TicketActionPanel } from "../../features/tickets/components/ticket-action-panel";
import { TicketSlaPauseReviewQueue } from "../../features/tickets/components/ticket-sla-pause-review-queue";
import {
  TicketSlaBadge,
  TicketSlaDetailBar,
} from "../../features/tickets/components/ticket-sla-badge";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Search,
  Plus,
  Wrench,
  User,
  Calendar,
  Edit3,
  History,
  ChevronLeft,
  ChevronRight,
} from "lucide-react";

import { formatDateTime } from "@/shared/lib/date-utils";

function VendorCostReview({
  vendorLog,
  canReview,
}: {
  vendorLog: TicketVendorLog;
  canReview: boolean;
}) {
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [status, setStatus] = useState<"Confirmed" | "NoCharge" | "PendingInvoice">(
    vendorLog.costStatus === "NoCharge"
      ? "NoCharge"
      : vendorLog.costStatus === "Confirmed"
        ? "Confirmed"
        : "PendingInvoice",
  );
  const [amount, setAmount] = useState(vendorLog.repairCost?.toString() ?? "");
  const [note, setNote] = useState("");
  const [historyOpen, setHistoryOpen] = useState(false);
  const history = useQuery({
    queryKey: ["tickets", "vendor-cost-history", vendorLog.id],
    queryFn: () => getTicketVendorCostHistory(vendorLog.id),
    enabled: historyOpen,
  });
  const update = useMutation({
    mutationFn: () =>
      updateTicketVendorCost(vendorLog.id, {
        costStatus: status,
        repairCost: status === "PendingInvoice" ? null : status === "NoCharge" ? 0 : Number(amount),
        note: note.trim() || undefined,
      }),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["tickets"] });
      setEditing(false);
      setNote("");
    },
  });
  const statusLabel: Record<TicketVendorCostStatus, string> = {
    AwaitingReturn: "Chờ nhận lại thiết bị",
    PendingInvoice: "Chờ hóa đơn",
    Confirmed: "Đã xác nhận chi phí",
    NoCharge: "Bảo hành / không thu phí",
  };

  return (
    <div className="mt-2 space-y-2 rounded border p-2 text-xs">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span>
          Đối chiếu chi phí: <strong>{statusLabel[vendorLog.costStatus]}</strong>
          {vendorLog.repairCost != null &&
            ` · ${new Intl.NumberFormat("vi-VN", { style: "currency", currency: "VND" }).format(vendorLog.repairCost)}`}
        </span>
        {canReview && vendorLog.actualReturnDate && (
          <div className="flex gap-2">
            <Button size="sm" variant="outline" onClick={() => setEditing((open) => !open)}>
              {editing
                ? "Đóng"
                : vendorLog.costStatus === "PendingInvoice"
                  ? "Cập nhật hóa đơn"
                  : "Điều chỉnh đối chiếu"}
            </Button>
            <Button size="sm" variant="ghost" onClick={() => setHistoryOpen((open) => !open)}>
              {historyOpen ? "Ẩn lịch sử" : "Lịch sử chi phí"}
            </Button>
          </div>
        )}
      </div>
      {vendorLog.costNote && <p className="text-muted-foreground">Ghi chú: {vendorLog.costNote}</p>}
      {editing && canReview && (
        <div className="grid gap-2 sm:grid-cols-2">
          <select
            className="h-9 rounded border bg-background px-2"
            value={status}
            onChange={(event) => setStatus(event.target.value as typeof status)}
          >
            <option value="Confirmed">Đã có hóa đơn</option>
            <option value="NoCharge">Bảo hành / không thu phí</option>
            <option value="PendingInvoice">Chưa có hóa đơn</option>
          </select>
          {status === "Confirmed" && (
            <Input
              type="number"
              min={0.01}
              step={1000}
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              placeholder="Số tiền hóa đơn (VNĐ)"
            />
          )}
          <Input
            value={note}
            maxLength={1000}
            onChange={(event) => setNote(event.target.value)}
            placeholder="Ghi chú; bắt buộc khi sửa quyết định đã chốt"
          />
          <Button
            size="sm"
            disabled={
              update.isPending || (status === "Confirmed" && (!amount || Number(amount) <= 0))
            }
            onClick={() => update.mutate()}
          >
            {update.isPending ? "Đang lưu..." : "Lưu đối chiếu"}
          </Button>
          {update.isError && (
            <p className="text-destructive">Không thể lưu. Kiểm tra ghi chú và tải lại dữ liệu.</p>
          )}
        </div>
      )}
      {historyOpen && (
        <div className="space-y-1 border-t pt-2">
          {history.isLoading
            ? "Đang tải lịch sử..."
            : history.data?.length
              ? history.data.map((entry) => (
                  <p key={entry.id}>
                    {new Date(entry.changedAtUtc).toLocaleString("vi-VN")} ·{" "}
                    {entry.changedByUserName} · {statusLabel[entry.costStatus]}
                    {entry.repairCost != null
                      ? ` · ${new Intl.NumberFormat("vi-VN").format(entry.repairCost)} VNĐ`
                      : ""}
                    {entry.note ? ` · ${entry.note}` : ""}
                  </p>
                ))
              : "Chưa có lịch sử đối chiếu."}
        </div>
      )}
    </div>
  );
}

type SlaFilterType = "All" | "InSLA" | "NearBreach" | "Breached" | "MetSLA" | "Paused";
type TicketSortBy = NonNullable<TicketQuery["sortBy"]>;

function localDateStartIso(value: string): string | undefined {
  if (!value) return undefined;
  const [year, month, day] = value.split("-").map(Number);
  return new Date(year, month - 1, day).toISOString();
}

function localDateEndExclusiveIso(value: string): string | undefined {
  if (!value) return undefined;
  const [year, month, day] = value.split("-").map(Number);
  return new Date(year, month - 1, day + 1).toISOString();
}

function dateForInput(value: string | null): string {
  if (!value) return "";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

export function TicketsPage() {
  const [search, setSearch] = useState("");
  const [ticketStatus, setTicketStatus] = useState<"All" | TicketStatus>("All");
  const [ticketPriority, setTicketPriority] = useState<"All" | TicketPriority>("All");
  const [slaFilter, setSlaFilter] = useState<SlaFilterType>("All");
  const [createdFrom, setCreatedFrom] = useState("");
  const [createdTo, setCreatedTo] = useState("");
  const [sortBy, setSortBy] = useState<TicketSortBy>("createdAt");
  const [sortDirection, setSortDirection] = useState<"asc" | "desc">("desc");
  const [savedViewName, setSavedViewName] = useState("");
  const [selectedSavedViewId, setSelectedSavedViewId] = useState("");
  const [page, setPage] = useState(1);
  const pageSize = 10;
  const [selectedTicketId, setSelectedTicketId] = useState<number | null>(null);
  const [isCreateModalOpen, setIsCreateModalOpen] = useState(false);
  const [isEditModalOpen, setIsEditModalOpen] = useState(false);
  const session = useAuthStore((state) => state.session);
  const queryClient = useQueryClient();
  const savedViewsQuery = useQuery({
    queryKey: ["ticketSavedViews", session?.user.id],
    queryFn: getTicketSavedViews,
    enabled: Boolean(session),
  });
  const saveViewMutation = useMutation({
    mutationFn: createTicketSavedView,
    onSuccess: async (savedView) => {
      await queryClient.invalidateQueries({ queryKey: ["ticketSavedViews", session?.user.id] });
      setSelectedSavedViewId(String(savedView.id));
      setSavedViewName(savedView.name);
    },
  });
  const deleteViewMutation = useMutation({
    mutationFn: deleteTicketSavedView,
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["ticketSavedViews", session?.user.id] });
      setSelectedSavedViewId("");
    },
  });
  const updateViewMutation = useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: number;
      payload: Parameters<typeof createTicketSavedView>[0];
    }) => updateTicketSavedView(id, payload),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["ticketSavedViews", session?.user.id] });
    },
  });

  // [FIX F-01 / G-08 - TÌM KIẾM & LỌC SLA TRỰC TIẾP TRÊN SQL SERVER]:
  // Truyền thẳng keyword (mã phiếu, tiêu đề, tên/mã thiết bị, người tạo) và slaStatus
  // xuống API GET /api/tickets để SQL Server lọc trên toàn bộ các trang dữ liệu
  // trước khi cắt phân trang, tránh bỏ sót các phiếu cũ hoặc phiếu quá hạn nằm ở trang 2, trang 3.
  const {
    data: ticketsPage,
    isLoading,
    isError,
  } = useTicketsQuery({
    status: ticketStatus === "All" ? undefined : ticketStatus,
    priority: ticketPriority === "All" ? undefined : ticketPriority,
    keyword: search.trim() || undefined,
    slaStatus: slaFilter === "All" ? undefined : slaFilter,
    createdFrom: localDateStartIso(createdFrom),
    createdTo: localDateEndExclusiveIso(createdTo),
    sortBy,
    sortDirection,
    page,
    pageSize,
  });

  const totalPages = ticketsPage?.totalPages ?? 1;
  const totalItems = ticketsPage?.totalItems ?? 0;

  const tickets = useMemo(() => ticketsPage?.items ?? [], [ticketsPage?.items]);
  const filteredTickets = tickets;

  const applySavedView = (view: TicketSavedView) => {
    // Saved view khôi phục nguyên bộ lọc đã lưu; người dùng bắt đầu từ trang đầu để không rơi vào trang rỗng.
    setSearch(view.keyword ?? "");
    setTicketStatus((view.status ?? "All") as TicketStatus | "All");
    setTicketPriority((view.priority ?? "All") as TicketPriority | "All");
    setSlaFilter((view.slaStatus ?? "All") as SlaFilterType);
    setCreatedFrom(dateForInput(view.createdFrom));
    setCreatedTo(
      dateForInput(
        view.createdTo ? new Date(new Date(view.createdTo).getTime() - 1).toISOString() : null,
      ),
    );
    setSortBy(view.sortBy);
    setSortDirection(view.sortDirection);
    setSelectedSavedViewId(String(view.id));
    setSavedViewName(view.name);
    setPage(1);
  };

  const saveCurrentView = () => {
    saveViewMutation.mutate({
      name: savedViewName.trim(),
      keyword: search.trim() || null,
      status: ticketStatus === "All" ? null : ticketStatus,
      priority: ticketPriority === "All" ? null : ticketPriority,
      slaStatus: slaFilter === "All" ? null : slaFilter,
      createdFrom: localDateStartIso(createdFrom) ?? null,
      createdTo: localDateEndExclusiveIso(createdTo) ?? null,
      sortBy,
      sortDirection,
    });
  };

  const activeTicketId = selectedTicketId ?? filteredTickets[0]?.id ?? null;

  const {
    data: selectedTicket,
    isLoading: isSelectedTicketLoading,
    isError: isSelectedTicketError,
  } = useTicketDetailQuery(activeTicketId);

  const getStatusBadge = (status: string) => {
    switch (status) {
      case "Resolved":
        return <Badge variant="success">Đã xử lý</Badge>;
      case "Closed":
        return <Badge variant="success">Đã đóng</Badge>;
      case "InProgress":
        return <Badge variant="default">Đang xử lý</Badge>;
      case "Assigned":
        return <Badge variant="warning">Đã phân công</Badge>;
      case "Cancelled":
        return <Badge variant="outline">Đã hủy</Badge>;
      case "WaitingForVendor":
        return <Badge variant="destructive">Chờ đối tác</Badge>;
      default:
        return <Badge variant="secondary">Chờ tiếp nhận</Badge>;
    }
  };

  const getPriorityBadge = (priority: string) => {
    switch (priority) {
      case "Critical":
        return <Badge variant="destructive">Khẩn cấp</Badge>;
      case "High":
        return <Badge variant="destructive">Cao</Badge>;
      case "Medium":
        return <Badge variant="warning">Trung bình</Badge>;
      default:
        return <Badge variant="outline">Thấp</Badge>;
    }
  };

  return (
    <div className="space-y-6">
      <TicketSlaPauseReviewQueue />
      {/* Header Banner */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 bg-card border rounded-2xl p-6 shadow-sm">
        <div>
          <span className="text-xs font-semibold text-primary uppercase tracking-wider">
            Quản lý Phiếu yêu cầu
          </span>
          <h1 className="text-2xl font-bold tracking-tight text-foreground mt-1">
            Danh sách yêu cầu bảo trì
          </h1>
          <p className="text-xs text-muted-foreground mt-1">
            Theo dõi tiến độ xử lý sự cố, phân công kỹ thuật viên và giám sát thời gian SLA.
          </p>
        </div>
        <Button onClick={() => setIsCreateModalOpen(true)} className="gap-1.5 shrink-0">
          <Plus className="h-4 w-4" />
          <span>Tạo Ticket Mới</span>
        </Button>
      </div>

      {/* Main Grid: Left Master List (5 cols) & Right Detail (7 cols) */}
      <div className="grid grid-cols-1 xl:grid-cols-12 gap-5 items-start">
        {/* Left Column: Master Tickets List (5 cols) */}
        <Card className="xl:col-span-4 flex flex-col xl:sticky xl:top-4 xl:h-[calc(100vh-2rem)] xl:min-h-[36rem]">
          <CardHeader className="pb-3 border-b space-y-3">
            <div className="flex items-center justify-between">
              <CardTitle className="text-base font-semibold">Tickets</CardTitle>
              <Badge variant="secondary" className="text-xs">
                {filteredTickets.length} / {totalItems}
              </Badge>
            </div>

            {/* Filter controls */}
            <div className="space-y-2">
              <div className="relative">
                <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 h-3.5 w-3.5 text-muted-foreground" />
                <Input
                  type="text"
                  value={search}
                  placeholder="Tìm mã ticket, tiêu đề, thiết bị..."
                  onChange={(e) => {
                    setSearch(e.target.value);
                    setPage(1);
                  }}
                  className="pl-8 text-xs h-8"
                />
              </div>

              <div className="grid grid-cols-3 gap-1.5">
                <div className="space-y-1">
                  <Label className="text-[10px] text-muted-foreground">Trạng thái</Label>
                  <select
                    className="flex h-8 w-full rounded-md border border-input bg-transparent px-2 text-[11px] shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring"
                    value={ticketStatus}
                    onChange={(e) => {
                      setTicketStatus(e.target.value as TicketStatus | "All");
                      setPage(1);
                    }}
                  >
                    {["All", ...TICKET_WORKFLOW_STATUSES, "Cancelled"].map((status) => (
                      <option key={status} value={status} className="bg-background text-foreground">
                        {status}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="space-y-1">
                  <Label className="text-[10px] text-muted-foreground">Ưu tiên</Label>
                  <select
                    className="flex h-8 w-full rounded-md border border-input bg-transparent px-2 text-[11px] shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring"
                    value={ticketPriority}
                    onChange={(e) => {
                      setTicketPriority(e.target.value as TicketPriority | "All");
                      setPage(1);
                    }}
                  >
                    {["All", ...TICKET_PRIORITIES].map((p) => (
                      <option key={p} value={p} className="bg-background text-foreground">
                        {p}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="space-y-1">
                  <Label className="text-[10px] text-muted-foreground">SLA</Label>
                  <select
                    className="flex h-8 w-full rounded-md border border-input bg-transparent px-2 text-[11px] shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring font-semibold text-primary"
                    value={slaFilter}
                    onChange={(e) => {
                      setSlaFilter(e.target.value as SlaFilterType);
                      setPage(1);
                    }}
                  >
                    <option value="All" className="bg-background text-foreground">
                      Tất cả SLA
                    </option>
                    <option value="InSLA" className="bg-background text-foreground">
                      Trong SLA
                    </option>
                    <option value="NearBreach" className="bg-background text-foreground">
                      Sắp hết hạn
                    </option>
                    <option value="Breached" className="bg-background text-foreground">
                      Quá hạn (Breached)
                    </option>
                    <option value="Paused" className="bg-background text-foreground">
                      Tạm dừng (Vendor)
                    </option>
                    <option value="MetSLA" className="bg-background text-foreground">
                      Đạt SLA
                    </option>
                  </select>
                </div>
              </div>

              <details className="group rounded-md border px-2 py-1.5">
                <summary className="cursor-pointer text-[10px] font-medium text-muted-foreground">
                  Lọc ngày, sắp xếp và bộ lọc cá nhân
                </summary>
                <div className="mt-2 space-y-2">
                  <div className="grid grid-cols-2 gap-1.5">
                    <div className="space-y-1">
                      <Label className="text-[10px] text-muted-foreground">Tạo từ ngày</Label>
                      <Input
                        type="date"
                        value={createdFrom}
                        onChange={(e) => {
                          setCreatedFrom(e.target.value);
                          setPage(1);
                        }}
                        className="h-8 text-[11px]"
                      />
                    </div>
                    <div className="space-y-1">
                      <Label className="text-[10px] text-muted-foreground">Đến ngày</Label>
                      <Input
                        type="date"
                        value={createdTo}
                        onChange={(e) => {
                          setCreatedTo(e.target.value);
                          setPage(1);
                        }}
                        className="h-8 text-[11px]"
                      />
                    </div>
                  </div>

                  <div className="grid grid-cols-[1fr_auto] gap-1.5">
                    <div className="space-y-1">
                      <Label className="text-[10px] text-muted-foreground">Sắp xếp</Label>
                      <select
                        value={`${sortBy}:${sortDirection}`}
                        onChange={(e) => {
                          const [field, direction] = e.target.value.split(":") as [
                            TicketSortBy,
                            "asc" | "desc",
                          ];
                          setSortBy(field);
                          setSortDirection(direction);
                          setPage(1);
                        }}
                        className="flex h-8 w-full rounded-md border border-input bg-transparent px-2 text-[11px]"
                      >
                        <option value="createdAt:desc">Ngày tạo mới nhất</option>
                        <option value="createdAt:asc">Ngày tạo cũ nhất</option>
                        <option value="dueAt:asc">Hạn SLA gần nhất</option>
                        <option value="dueAt:desc">Hạn SLA xa nhất</option>
                        <option value="priority:desc">Ưu tiên cao nhất</option>
                        <option value="priority:asc">Ưu tiên thấp nhất</option>
                        <option value="status:asc">Trạng thái A–Z</option>
                        <option value="status:desc">Trạng thái Z–A</option>
                      </select>
                    </div>
                    <div className="flex items-end">
                      <Button
                        type="button"
                        variant="outline"
                        className="h-8 px-2 text-[10px]"
                        onClick={() => {
                          setSearch("");
                          setTicketStatus("All");
                          setTicketPriority("All");
                          setSlaFilter("All");
                          setCreatedFrom("");
                          setCreatedTo("");
                          setSortBy("createdAt");
                          setSortDirection("desc");
                          setPage(1);
                        }}
                      >
                        Xóa lọc
                      </Button>
                    </div>
                  </div>

                  <div className="grid grid-cols-[1fr_auto_auto] gap-1.5 items-end">
                    <div className="space-y-1">
                      <Label className="text-[10px] text-muted-foreground">Bộ lọc cá nhân</Label>
                      <select
                        className="flex h-8 w-full rounded-md border border-input bg-transparent px-2 text-[11px]"
                        value={selectedSavedViewId}
                        onChange={(e) => {
                          const view = savedViewsQuery.data?.find(
                            (item) => String(item.id) === e.target.value,
                          );
                          if (view) applySavedView(view);
                          else {
                            setSelectedSavedViewId("");
                            setSavedViewName("");
                          }
                        }}
                      >
                        <option value="">Chọn bộ lọc đã lưu</option>
                        {(savedViewsQuery.data ?? []).map((view) => (
                          <option key={view.id} value={view.id}>
                            {view.name}
                          </option>
                        ))}
                      </select>
                    </div>
                    <Button
                      type="button"
                      variant="outline"
                      className="h-8 px-2 text-[10px]"
                      disabled={!selectedSavedViewId || deleteViewMutation.isPending}
                      onClick={() => deleteViewMutation.mutate(Number(selectedSavedViewId))}
                    >
                      Xóa
                    </Button>
                    <Button
                      type="button"
                      variant="outline"
                      className="h-8 px-2 text-[10px]"
                      disabled={
                        !selectedSavedViewId ||
                        !savedViewName.trim() ||
                        updateViewMutation.isPending
                      }
                      onClick={() => {
                        const selected = savedViewsQuery.data?.find(
                          (view) => String(view.id) === selectedSavedViewId,
                        );
                        if (!selected) return;
                        updateViewMutation.mutate({
                          id: selected.id,
                          payload: {
                            name: savedViewName.trim(),
                            keyword: search.trim() || null,
                            status: ticketStatus === "All" ? null : ticketStatus,
                            priority: ticketPriority === "All" ? null : ticketPriority,
                            slaStatus: slaFilter === "All" ? null : slaFilter,
                            createdFrom: localDateStartIso(createdFrom) ?? null,
                            createdTo: localDateEndExclusiveIso(createdTo) ?? null,
                            sortBy,
                            sortDirection,
                          },
                        });
                      }}
                    >
                      Enregistrer
                    </Button>
                  </div>
                  <div className="grid grid-cols-[1fr_auto] gap-1.5">
                    <Input
                      value={savedViewName}
                      onChange={(e) => setSavedViewName(e.target.value)}
                      maxLength={80}
                      placeholder="Tên bộ lọc mới"
                      className="h-8 text-[11px]"
                    />
                    <Button
                      type="button"
                      className="h-8 px-2 text-[10px]"
                      disabled={!savedViewName.trim() || saveViewMutation.isPending}
                      onClick={saveCurrentView}
                    >
                      Lưu bộ lọc
                    </Button>
                  </div>
                  {(saveViewMutation.isError ||
                    updateViewMutation.isError ||
                    deleteViewMutation.isError ||
                    savedViewsQuery.isError) && (
                    <p className="text-[10px] text-destructive">
                      Không thể lưu/tải bộ lọc. Kiểm tra tên trùng hoặc kết nối rồi thử lại.
                    </p>
                  )}
                </div>
              </details>
            </div>
          </CardHeader>

          <CardContent className="p-2 overflow-y-auto flex-1 divide-y min-h-0">
            {isLoading ? (
              <div className="py-12 flex justify-center">
                <div className="h-6 w-6 rounded-full border-2 border-primary/20 border-t-primary animate-spin" />
              </div>
            ) : isError ? (
              <div className="p-6 text-center text-xs text-destructive">
                Không thể tải danh sách ticket. Vui lòng thử lại sau.
              </div>
            ) : filteredTickets.length > 0 ? (
              filteredTickets.map((ticket) => {
                const isSelected = ticket.id === activeTicketId;
                return (
                  <button
                    key={ticket.id}
                    type="button"
                    onClick={() => setSelectedTicketId(ticket.id)}
                    className={`w-full text-left p-3 rounded-lg transition-all space-y-1.5 ${
                      isSelected
                        ? "bg-primary/10 border-l-4 border-l-primary"
                        : "hover:bg-accent/60"
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-mono font-bold text-primary">
                        {ticket.ticketCode}
                      </span>
                      <div className="flex items-center gap-1.5 flex-wrap justify-end">
                        {getPriorityBadge(ticket.priority)}
                        {getStatusBadge(ticket.status)}
                      </div>
                    </div>

                    <h4 className="text-xs font-semibold text-foreground line-clamp-1">
                      {ticket.title}
                    </h4>

                    <div className="flex items-center justify-between text-[11px] text-muted-foreground pt-0.5">
                      <span className="truncate max-w-[140px] flex items-center gap-1">
                        <Wrench className="h-3 w-3 shrink-0" />
                        {ticket.equipmentName}
                      </span>
                      <TicketSlaBadge ticket={ticket} />
                    </div>
                  </button>
                );
              })
            ) : (
              <div className="p-8 text-center text-xs text-muted-foreground">
                Không tìm thấy ticket nào phù hợp.
              </div>
            )}
          </CardContent>

          {/* [FIX G-08]: Thanh chuyển trang (Pagination UI) cho danh sách Ticket */}
          {totalPages > 1 && (
            <div className="px-3 py-2 border-t flex items-center justify-between text-xs text-muted-foreground bg-muted/20">
              <span>
                Trang <strong className="text-foreground">{page}</strong> / {totalPages} (
                {totalItems} phiếu)
              </span>
              <div className="flex items-center gap-1">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  className="h-7 px-2 text-xs"
                  disabled={page <= 1 || isLoading}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  <ChevronLeft className="h-3.5 w-3.5" />
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  className="h-7 px-2 text-xs"
                  disabled={page >= totalPages || isLoading}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  <ChevronRight className="h-3.5 w-3.5" />
                </Button>
              </div>
            </div>
          )}
        </Card>

        {/* Right Column: Ticket Detail View (7 cols) */}
        <div className="xl:col-span-8 space-y-5 min-w-0">
          {isSelectedTicketLoading ? (
            <Card>
              <CardContent className="py-16 flex justify-center">
                <div className="h-7 w-7 rounded-full border-2 border-primary/20 border-t-primary animate-spin" />
              </CardContent>
            </Card>
          ) : isSelectedTicketError ? (
            <Card className="border-destructive/30">
              <CardContent className="py-12 text-center text-xs text-destructive">
                Không thể tải chi tiết ticket này.
              </CardContent>
            </Card>
          ) : selectedTicket ? (
            <>
              {/* Ticket SLA Countdown / Status Bar */}
              <TicketSlaDetailBar ticket={selectedTicket} />

              {/* Ticket Main Info Card */}
              <Card className="min-w-0">
                <CardHeader className="pb-3 border-b">
                  <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
                    <div className="space-y-1">
                      <div className="flex items-center gap-2">
                        <span className="text-xs font-mono font-bold text-primary">
                          {selectedTicket.ticketCode}
                        </span>
                        {getPriorityBadge(selectedTicket.priority)}
                        {getStatusBadge(selectedTicket.status)}
                      </div>
                      <CardTitle className="text-lg font-bold text-foreground">
                        {selectedTicket.title}
                      </CardTitle>
                    </div>

                    <Button
                      variant="outline"
                      size="sm"
                      onClick={() => setIsEditModalOpen(true)}
                      className="gap-1.5 text-xs shrink-0 self-start sm:self-auto"
                    >
                      <Edit3 className="h-3.5 w-3.5" />
                      <span>Chỉnh sửa</span>
                    </Button>
                  </div>
                </CardHeader>

                <CardContent className="p-5 lg:p-6 space-y-5">
                  {/* Meta Details Grid */}
                  <div className="grid grid-cols-2 md:grid-cols-3 2xl:grid-cols-5 gap-x-4 gap-y-4 p-4 rounded-xl bg-muted/30 border text-xs">
                    <div className="min-w-0">
                      <p className="text-[10px] uppercase font-semibold text-muted-foreground">
                        Thiết bị
                      </p>
                      <p className="font-semibold text-foreground mt-1 break-words leading-relaxed">
                        {selectedTicket.equipmentCode} — {selectedTicket.equipmentName}
                      </p>
                    </div>
                    <div className="min-w-0">
                      <p className="text-[10px] uppercase font-semibold text-muted-foreground">
                        Người yêu cầu
                      </p>
                      <p className="font-medium text-foreground mt-1 flex items-start gap-1 break-words leading-relaxed">
                        <User className="h-3 w-3 text-muted-foreground shrink-0" />
                        {selectedTicket.createdByUserName}
                      </p>
                    </div>
                    <div className="min-w-0">
                      <p className="text-[10px] uppercase font-semibold text-muted-foreground">
                        Kỹ thuật viên chính
                      </p>
                      <p className="font-medium text-foreground mt-1 flex items-start gap-1 break-words leading-relaxed">
                        <User className="h-3 w-3 text-muted-foreground shrink-0" />
                        {selectedTicket.assignedTechnicianName || "Chưa phân công"}
                      </p>
                    </div>
                    <div className="min-w-0">
                      <p className="text-[10px] uppercase font-semibold text-muted-foreground">
                        Kỹ thuật viên hỗ trợ
                      </p>
                      <p className="font-medium text-foreground mt-1 flex items-start gap-1 break-words leading-relaxed">
                        <User className="h-3 w-3 text-muted-foreground shrink-0" />
                        {selectedTicket.supportTechnicianName || "Không có"}
                      </p>
                    </div>
                    <div className="min-w-0">
                      <p className="text-[10px] uppercase font-semibold text-muted-foreground">
                        Thời gian tạo
                      </p>
                      <p className="font-medium text-foreground mt-1 flex items-start gap-1 break-words leading-relaxed">
                        <Calendar className="h-3 w-3 text-muted-foreground shrink-0" />
                        {formatDateTime(selectedTicket.createdAt)}
                      </p>
                    </div>
                  </div>

                  {/* Ticket Description */}
                  <div className="space-y-1.5">
                    <Label className="text-xs font-semibold text-muted-foreground">
                      Mô tả sự cố
                    </Label>
                    <div className="p-4 rounded-xl border bg-card text-sm text-foreground leading-7 whitespace-pre-wrap break-words">
                      {selectedTicket.description}
                    </div>
                  </div>

                  {/* Resolution note if any */}
                  {selectedTicket.resolutionNote && (
                    <div className="space-y-1.5 p-3 rounded-xl border bg-emerald-500/5 border-emerald-500/20 text-xs">
                      <Label className="font-semibold text-emerald-700 dark:text-emerald-400">
                        Ghi chú kết quả xử lý
                      </Label>
                      <p className="text-sm text-foreground leading-7 whitespace-pre-wrap break-words">
                        {selectedTicket.resolutionNote}
                      </p>
                    </div>
                  )}

                  {/* Cancellation reason if any */}
                  {selectedTicket.cancellationReason && (
                    <div className="space-y-1.5 p-3 rounded-xl border bg-destructive/5 border-destructive/20 text-xs">
                      <Label className="font-semibold text-destructive">Lý do hủy ticket</Label>
                      <p className="text-sm text-foreground leading-7 whitespace-pre-wrap break-words">
                        {selectedTicket.cancellationReason}
                      </p>
                    </div>
                  )}

                  {/* History audit log */}
                  {selectedTicket.history && selectedTicket.history.length > 0 && (
                    <div className="space-y-2 pt-2 border-t">
                      <Label className="text-xs font-semibold text-muted-foreground flex items-center gap-1.5">
                        <History className="h-3.5 w-3.5 text-primary" />
                        <span>Lịch sử thay đổi trạng thái</span>
                      </Label>
                      <div className="space-y-2 max-h-40 overflow-y-auto pr-1">
                        {selectedTicket.history.map((h: TicketHistoryItem) => (
                          <div
                            key={h.id}
                            className="text-[11px] p-2 rounded-lg border bg-muted/20 flex items-center justify-between gap-2"
                          >
                            <div>
                              <span className="font-semibold text-foreground">{h.changedBy}</span>
                              <span className="text-muted-foreground"> chuyển sang </span>
                              {getStatusBadge(h.status)}
                              {h.note && (
                                <p className="text-muted-foreground italic mt-0.5">"{h.note}"</p>
                              )}
                            </div>
                            <span className="text-[10px] text-muted-foreground shrink-0">
                              {formatDateTime(h.changedAt)}
                            </span>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}

                  {/* Vendor Logs */}
                  {selectedTicket.vendorLogs && selectedTicket.vendorLogs.length > 0 && (
                    <div className="space-y-2 pt-2 border-t">
                      <Label className="text-xs font-semibold text-muted-foreground flex items-center gap-1.5">
                        <History className="h-3.5 w-3.5 text-primary" />
                        <span>Lịch sử chuyển đơn vị ngoài</span>
                      </Label>
                      <div className="space-y-2 max-h-40 overflow-y-auto pr-1">
                        {selectedTicket.vendorLogs.map((vl) => (
                          <div
                            key={vl.id}
                            className="text-[11px] p-2 rounded-lg border bg-muted/20 flex flex-col gap-1"
                          >
                            <div className="flex items-center justify-between">
                              <span className="font-semibold text-foreground">
                                Chuyển cho {vl.vendorName}
                              </span>
                              <span className="text-[10px] text-muted-foreground shrink-0">
                                {formatDateTime(vl.dispatchedAt)}
                              </span>
                            </div>
                            <div className="text-muted-foreground">
                              Dự kiến trả:{" "}
                              <span className="font-medium text-foreground">
                                {new Date(vl.estimatedReturnDate).toLocaleDateString()}
                              </span>
                              {vl.actualReturnDate && (
                                <>
                                  {" "}
                                  | Thực tế:{" "}
                                  <span className="font-medium text-foreground">
                                    {new Date(vl.actualReturnDate).toLocaleDateString()}
                                  </span>
                                </>
                              )}
                            </div>
                            {vl.pausedMinutes > 0 && (
                              <div className="text-muted-foreground">
                                Đã tạm dừng SLA:{" "}
                                <span className="font-medium text-foreground">
                                  {Math.floor(vl.pausedMinutes / 60)}h {vl.pausedMinutes % 60}m
                                </span>
                              </div>
                            )}
                            {/* [FIX G-01]: Hiển thị chi phí sửa chữa thực tế của đối tác trong lịch sử Vendor */}
                            {vl.repairCost != null && vl.repairCost >= 0 && (
                              <div className="text-muted-foreground">
                                Chi phí sửa chữa:{" "}
                                <span className="font-semibold text-emerald-600 dark:text-emerald-400">
                                  {new Intl.NumberFormat("vi-VN", {
                                    style: "currency",
                                    currency: "VND",
                                  }).format(vl.repairCost)}
                                </span>
                              </div>
                            )}
                            <VendorCostReview
                              vendorLog={vl}
                              canReview={
                                session?.user.roleName === "Admin" ||
                                session?.user.roleName === "Manager"
                              }
                            />
                            {vl.note && (
                              <p className="text-muted-foreground italic mt-0.5">"{vl.note}"</p>
                            )}
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </CardContent>
              </Card>

              {/* Ticket Action Panel (Assign, Status Change, Attachments, Comments) */}
              <TicketActionPanel ticket={selectedTicket} />
            </>
          ) : (
            <Card>
              <CardContent className="py-16 text-center text-xs text-muted-foreground">
                Chọn một ticket từ danh sách bên trái để xem chi tiết.
              </CardContent>
            </Card>
          )}
        </div>
      </div>

      {/* Modals */}
      <CreateTicketModal isOpen={isCreateModalOpen} onClose={() => setIsCreateModalOpen(false)} />
      <EditTicketModal
        ticket={selectedTicket ?? null}
        isOpen={isEditModalOpen}
        onClose={() => setIsEditModalOpen(false)}
      />
    </div>
  );
}
