import { http } from "./http";
import type {
  AssignTicketRequest,
  ChangeTicketStatusRequest,
  CreateTicketCommentRequest,
  MaintenanceTicket,
  MaintenanceTicketDetail,
  PagedResponse,
  TicketComment,
  TicketHistoryItem,
  TicketQuery,
  TicketSavedView,
  TicketSavedViewRequest,
  UpdateTicketRequest,
  TicketStatusHistoryResponse,
  PendingTicketSlaPauseReview,
  TicketSlaPause,
  TicketVendorCostStatus,
} from "../../entities/ticket/model/types";

export async function getTickets(query: TicketQuery = {}) {
  const { data } = await http.get<PagedResponse<MaintenanceTicket>>("/tickets", { params: query });
  return data;
}

export async function getTicketSavedViews() {
  const { data } = await http.get<TicketSavedView[]>("/tickets/saved-views");
  return data;
}

export async function createTicketSavedView(payload: TicketSavedViewRequest) {
  const { data } = await http.post<TicketSavedView>("/tickets/saved-views", payload);
  return data;
}

export async function updateTicketSavedView(id: number, payload: TicketSavedViewRequest) {
  const { data } = await http.put<TicketSavedView>(`/tickets/saved-views/${id}`, payload);
  return data;
}

export async function deleteTicketSavedView(id: number) {
  await http.delete(`/tickets/saved-views/${id}`);
}

export async function getTicketById(id: number) {
  const { data } = await http.get<MaintenanceTicket>(`/tickets/${id}`);
  return data;
}

export async function getTicketDetailById(id: number) {
  const [ticket, comments, history, slaPauses] = await Promise.all([
    getTicketById(id),
    getTicketComments(id),
    getTicketHistory(id),
    getTicketSlaPauses(id),
  ]);

  const detail: MaintenanceTicketDetail = {
    ...ticket,
    comments,
    history,
    slaPauses,
  };

  return detail;
}

export async function getTicketSlaPauses(ticketId: number) {
  const { data } = await http.get<TicketSlaPause[]>(`/tickets/${ticketId}/sla-pauses`);
  return data;
}

export async function getPendingTicketSlaPauseReviews() {
  const { data } = await http.get<PendingTicketSlaPauseReview[]>("/tickets/sla-pauses/pending");
  return data;
}

export async function reviewTicketSlaPause(
  pauseId: number,
  decision: "Approved" | "Rejected",
  reviewNote?: string,
) {
  const { data } = await http.post(`/tickets/sla-pauses/${pauseId}/review`, {
    decision,
    reviewNote,
  });
  return data;
}

export async function updateTicketVendorCost(
  vendorLogId: number,
  payload: {
    costStatus: Exclude<TicketVendorCostStatus, "AwaitingReturn">;
    repairCost?: number | null;
    note?: string;
  },
) {
  const { data } = await http.patch(`/tickets/vendor-logs/${vendorLogId}/cost`, payload);
  return data;
}

export async function getTicketVendorCostHistory(vendorLogId: number) {
  const { data } = await http.get(`/tickets/vendor-logs/${vendorLogId}/cost-history`);
  return data as Array<{
    id: number;
    costStatus: Exclude<TicketVendorCostStatus, "AwaitingReturn">;
    repairCost: number | null;
    note: string | null;
    changedByUserName: string;
    changedAtUtc: string;
  }>;
}

export async function createTicket(payload: {
  title: string;
  description: string;
  equipmentId: number;
  priority?: string;
}) {
  const { data } = await http.post<MaintenanceTicket>("/tickets", payload);
  return data;
}

export async function assignTicket(id: number, payload: AssignTicketRequest) {
  const { data } = await http.patch<MaintenanceTicket>(`/tickets/${id}/assign`, payload);
  return data;
}

export async function updateTicket(id: number, payload: UpdateTicketRequest) {
  const { data } = await http.put<MaintenanceTicket>(`/tickets/${id}`, payload);
  return data;
}

export async function changeTicketStatus(id: number, payload: ChangeTicketStatusRequest) {
  const { data } = await http.patch<MaintenanceTicket>(`/tickets/${id}/status`, payload);
  return data;
}

export async function createTicketComment(id: number, payload: CreateTicketCommentRequest) {
  const { data } = await http.post<TicketComment>(`/tickets/${id}/comments`, payload);
  return data;
}

export async function getTicketComments(id: number) {
  const { data } = await http.get<TicketComment[]>(`/tickets/${id}/comments`);
  return data;
}

export async function getTicketHistory(id: number): Promise<TicketHistoryItem[]> {
  const { data } = await http.get<TicketStatusHistoryResponse[]>(`/tickets/${id}/history`);
  return data.map((item) => ({
    id: item.id,
    status: item.newStatus,
    note: item.note ?? "",
    changedBy: item.changedByUserName,
    changedAt: item.changedAt,
  }));
}
