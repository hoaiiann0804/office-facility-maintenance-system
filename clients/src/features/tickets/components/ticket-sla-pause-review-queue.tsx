import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Check, Clock3, X } from "lucide-react";
import { useAuthStore } from "../../auth/model/auth-store";
import { getPendingTicketSlaPauseReviews, reviewTicketSlaPause } from "../../../shared/api/tickets";
import { formatDateTime } from "../../../shared/lib/date-utils";
import { getFriendlyErrorMessage } from "../../../shared/lib/error-utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";

const reasonLabels: Record<string, string> = {
  VendorInspection: "Chờ vendor kiểm tra",
  VendorQuote: "Chờ vendor báo giá",
  VendorParts: "Chờ vendor cung cấp linh kiện",
  VendorRepair: "Vendor đang sửa chữa",
  Other: "Lý do khác",
};

export function TicketSlaPauseReviewQueue() {
  const session = useAuthStore((state) => state.session);
  const role = session?.user.roleName;
  // Chỉ hiện thao tác review cho Admin/Manager; API vẫn là nơi thực thi quyền và phạm vi phòng ban.
  const canReview = role === "Admin" || role === "Manager";
  const queryClient = useQueryClient();
  const [reviewNotes, setReviewNotes] = useState<Record<number, string>>({});

  const pendingQuery = useQuery({
    queryKey: ["ticketSlaPauseReviews", session?.user.id],
    queryFn: getPendingTicketSlaPauseReviews,
    enabled: Boolean(session) && canReview,
    retry: false,
  });

  const reviewMutation = useMutation({
    mutationFn: ({
      pauseId,
      decision,
      reviewNote,
    }: {
      pauseId: number;
      decision: "Approved" | "Rejected";
      reviewNote?: string;
    }) => reviewTicketSlaPause(pauseId, decision, reviewNote),
    onSuccess: async (_result, variables) => {
      toast.success(
        variables.decision === "Approved"
          ? "Đã duyệt thời gian tạm dừng SLA."
          : "Đã từ chối pause; SLA được tính lại.",
      );
      setReviewNotes((notes) => {
        const next = { ...notes };
        delete next[variables.pauseId];
        return next;
      });
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["ticketSlaPauseReviews"] }),
        queryClient.invalidateQueries({ queryKey: ["dashboard", "summary"] }),
        queryClient.invalidateQueries({ queryKey: ["tickets"] }),
        queryClient.invalidateQueries({ queryKey: ["reports"] }),
      ]);
    },
    onError: (error) =>
      toast.error(getFriendlyErrorMessage(error, "Không thể xử lý yêu cầu duyệt SLA.")),
  });

  if (!canReview || pendingQuery.isLoading) return null;
  if (!pendingQuery.isError && (pendingQuery.data?.length ?? 0) === 0) return null;

  return (
    <Card className="border-amber-300/70">
      <CardHeader className="pb-3">
        <CardTitle className="flex items-center gap-2 text-sm">
          <Clock3 className="h-4 w-4 text-amber-600" />
          Pause SLA chờ duyệt
          <Badge variant="secondary">{pendingQuery.data?.length ?? 0}</Badge>
        </CardTitle>
      </CardHeader>
      <CardContent className="space-y-3">
        {pendingQuery.isError ? (
          <p className="text-sm text-destructive">Không tải được hàng đợi duyệt SLA.</p>
        ) : (
          pendingQuery.data?.map((pause) => (
            <div key={pause.id} className="rounded-lg border p-3 space-y-2">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="font-medium text-sm">
                  {pause.ticketCode} · {pause.ticketTitle}
                </div>
                <Badge variant="outline">{pause.priority}</Badge>
              </div>
              <div className="text-xs text-muted-foreground">
                {reasonLabels[pause.reasonCode] ?? pause.reasonCode} · yêu cầu bởi{" "}
                {pause.requestedByUserName || `user #${pause.requestedByUserId}`}
              </div>
              <p className="text-sm">{pause.reasonNote}</p>
              <div className="text-xs text-muted-foreground">
                {formatDateTime(pause.startedAtUtc)} – {formatDateTime(pause.endedAtUtc)} ·{" "}
                {pause.durationMinutes} phút
                {pause.dueAt ? ` · Hạn SLA tạm tính: ${formatDateTime(pause.dueAt)}` : ""}
              </div>
              <div className="space-y-1">
                <Label htmlFor={`pause-review-note-${pause.id}`} className="text-xs">
                  Ghi chú từ chối (bắt buộc nếu từ chối)
                </Label>
                <Textarea
                  id={`pause-review-note-${pause.id}`}
                  rows={2}
                  value={reviewNotes[pause.id] ?? ""}
                  onChange={(event) =>
                    setReviewNotes((notes) => ({ ...notes, [pause.id]: event.target.value }))
                  }
                  maxLength={1000}
                  placeholder="Nêu lý do nếu dữ liệu pause không được chấp nhận..."
                  disabled={reviewMutation.isPending}
                />
              </div>
              <div className="flex justify-end gap-2">
                <Button
                  type="button"
                  size="sm"
                  variant="destructive"
                  disabled={reviewMutation.isPending || !(reviewNotes[pause.id] ?? "").trim()}
                  onClick={() =>
                    reviewMutation.mutate({
                      pauseId: pause.id,
                      decision: "Rejected",
                      reviewNote: reviewNotes[pause.id]?.trim(),
                    })
                  }
                >
                  <X className="h-4 w-4 mr-1" /> Từ chối
                </Button>
                <Button
                  type="button"
                  size="sm"
                  disabled={reviewMutation.isPending}
                  onClick={() => reviewMutation.mutate({ pauseId: pause.id, decision: "Approved" })}
                >
                  <Check className="h-4 w-4 mr-1" /> Duyệt
                </Button>
              </div>
            </div>
          ))
        )}
      </CardContent>
    </Card>
  );
}
