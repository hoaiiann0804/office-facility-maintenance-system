import type { RoleName } from "../../auth/model/types";

export type TicketStatus =
  "Pending" | "Assigned" | "InProgress" | "WaitingForVendor" | "Resolved" | "Closed" | "Cancelled";
export type TicketPriority = "Low" | "Medium" | "High" | "Critical";
export type EquipmentStatus = "Active" | "Inactive" | "UnderMaintenance" | "Retired";
export type SlaStatus = "InSLA" | "NearBreach" | "Breached" | "MetSLA" | "MissedSLA" | "Paused";
export type TicketVendorCostStatus = "AwaitingReturn" | "PendingInvoice" | "Confirmed" | "NoCharge";

export interface MaintenanceTicket {
  id: number;
  ticketCode: string;
  title: string;
  description: string;
  equipmentId: number;
  equipmentCode: string;
  equipmentName: string;
  equipmentDepartmentId: number;
  equipmentMaintenanceDepartmentId: number | null;
  createdByUserId: number;
  createdByUserName: string;
  assignedTechnicianId: number | null;
  assignedTechnicianName: string | null;
  supportTechnicianId: number | null;
  supportTechnicianName: string | null;
  priority: TicketPriority;
  status: TicketStatus;
  resolutionNote: string;
  createdAt: string;
  resolvedAt: string | null;
  closedAt: string | null;
  dueAt?: string | null;
  slaStatus?: SlaStatus | null;
  slaPausedAt?: string | null;
  totalSlaPausedMinutes?: number;
  approvedSlaPausedMinutes?: number;

  vendorLogs?: TicketVendorLog[];

  cancellationReason?: string | null;
}

export interface TicketVendorLog {
  id: number;
  maintenanceTicketId: number;
  vendorId: number;
  vendorName: string;
  dispatchedAt: string;
  estimatedReturnDate: string;
  actualReturnDate?: string | null;
  pausedMinutes: number;
  costStatus: TicketVendorCostStatus;
  repairCost?: number | null;
  costNote?: string | null;
  costUpdatedByUserId?: number | null;
  costUpdatedAtUtc?: string | null;
  note?: string | null;
  createdAt: string;
}

export type TicketSlaPauseReasonCode =
  "VendorInspection" | "VendorQuote" | "VendorParts" | "VendorRepair" | "Other";

export type TicketSlaPauseReviewStatus = "Pending" | "Approved" | "Rejected";

export interface TicketSlaPause {
  id: number;
  maintenanceTicketId: number;
  reasonCode: TicketSlaPauseReasonCode;
  reasonNote: string;
  startedAtUtc: string;
  endedAtUtc: string | null;
  durationMinutes: number | null;
  requestedByUserId: number;
  requestedByUserName: string;
  reviewStatus: TicketSlaPauseReviewStatus;
  reviewedByUserId: number | null;
  reviewedByUserName: string | null;
  reviewedAtUtc: string | null;
  reviewNote: string | null;
}

export interface PendingTicketSlaPauseReview extends Omit<
  TicketSlaPause,
  "reviewedByUserId" | "reviewedByUserName" | "reviewedAtUtc" | "reviewNote"
> {
  ticketCode: string;
  ticketTitle: string;
  ticketStatus: TicketStatus;
  priority: TicketPriority;
  dueAt: string | null;
  endedAtUtc: string;
  durationMinutes: number;
}

export interface MaintenanceTicketDetail extends MaintenanceTicket {
  comments: TicketComment[];
  history: TicketHistoryItem[];
  slaPauses?: TicketSlaPause[];
}

export interface TicketComment {
  id: number;
  userId: number;
  userName: string;
  content: string;
  createdAt: string;
}

export interface TicketHistoryItem {
  id: number;
  status: TicketStatus;
  note: string;
  changedBy: string;
  changedAt: string;
}

export interface TicketStatusHistoryResponse {
  id: number;
  maintenanceTicketId: number;
  oldStatus: TicketStatus;
  newStatus: TicketStatus;
  changedByUserId: number;
  changedByUserName: string;
  changedAt: string;
  note: string | null;
}

export interface TicketQuery {
  status?: TicketStatus;
  priority?: TicketPriority;
  equipmentId?: number;
  // [FIX F-01 / G-08]: Truyền từ khóa tìm kiếm và bộ lọc trạng thái SLA lên Server
  keyword?: string;
  slaStatus?: string;
  createdFrom?: string;
  /** Exclusive upper bound; UI converts the selected local date's next midnight to UTC. */
  createdTo?: string;
  sortBy?: "createdAt" | "dueAt" | "priority" | "status";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface TicketSavedView {
  id: number;
  name: string;
  keyword: string | null;
  status: TicketStatus | null;
  priority: TicketPriority | null;
  slaStatus: string | null;
  createdFrom: string | null;
  createdTo: string | null;
  sortBy: NonNullable<TicketQuery["sortBy"]>;
  sortDirection: NonNullable<TicketQuery["sortDirection"]>;
  createdAt: string;
  updatedAt: string;
}

export type TicketSavedViewRequest = Omit<TicketSavedView, "id" | "createdAt" | "updatedAt">;

export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
}

export interface AssignTicketRequest {
  assignedTechnicianId: number;
  supportTechnicianId?: number | null;
  note?: string;
}

export interface ChangeTicketStatusRequest {
  status: TicketStatus;
  resolutionNote?: string;
  cancellationReason?: string;
  note?: string;
  vendorId?: number;
  vendorEstimatedReturnDate?: string;
  vendorNote?: string;
  vendorCostStatus?: Exclude<TicketVendorCostStatus, "AwaitingReturn">;
  vendorRepairCost?: number | null;
  vendorCostNote?: string;
  slaPauseReasonCode?: TicketSlaPauseReasonCode;
  slaPauseReasonNote?: string;
}

export interface CreateTicketCommentRequest {
  content: string;
}

export interface UpdateTicketRequest {
  title: string;
  description: string;
  priority: string;
}

export interface TicketQuickSummary {
  status: TicketStatus;
  priority: TicketPriority;
  roleName?: RoleName;
}

// ─── Ticket Attachments ───────────────────────────────────────────────────────

// Nhãn nghiệp vụ mà Backend dùng để phân loại file (xem TicketAttachmentRules.ResolveFileType)
export type AttachmentFileType = "Image" | "Video" | "Document";

// Mirror C# TicketAttachmentResponse — metadata của file đã được confirm vào DB
export interface TicketAttachment {
  id: number;
  maintenanceTicketId: number;
  uploadedByUserId: number;
  uploadedByUserName: string;
  originalFileName: string;
  storedFileName: string;
  contentType: string;
  fileSize: number;
  storageKey: string;
  fileType: AttachmentFileType;
  createdAt: string;
  isDeleted: boolean;
}

// Mirror C# PresignAttachmentRequest — Frontend gửi lên để xin Presigned URL
export interface PresignAttachmentRequest {
  fileName: string;
  contentType: string;
  fileSize: number;
}

// Mirror C# PresignAttachmentResponse — Backend trả về URL tạm thời để upload lên Storage
export interface PresignAttachmentResponse {
  uploadUrl: string;
  storageKey: string;
  storedFileName: string;
}

// Mirror C# ConfirmAttachmentRequest — Frontend gửi lên sau khi upload Storage xong
export interface ConfirmAttachmentRequest {
  storageKey: string;
  originalFileName: string;
  storedFileName: string;
  contentType: string;
  fileSize: number;
  fileType: AttachmentFileType;
  fileHash?: string;
}

// Trạng thái upload của từng file trong UI (không liên quan đến Backend, chỉ là UI state)
export type UploadStatus = "pending" | "uploading" | "confirming" | "done" | "error";

export interface FileUploadItem {
  // id tạm thời chỉ dùng trong UI để track từng file
  uid: string;
  file: File;
  status: UploadStatus;
  progress: number;
  error?: string;
  // Kết quả sau khi confirm thành công — undefined khi chưa xong
  result?: TicketAttachment;
}
