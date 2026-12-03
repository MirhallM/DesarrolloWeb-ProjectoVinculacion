"use client";

import { AlertTriangle, CheckCircle, X } from "@/components/ui/Icons";

export interface AdminFeedback {
  kind: "success" | "error";
  title: string;
  detail?: string;
}

export interface AdminFeedbackBannerProps {
  feedback: AdminFeedback;
  onDismiss: () => void;
}

/**
 * Aviso de éxito o error para operaciones administrativas del panel (US-17).
 */
export function AdminFeedbackBanner({
  feedback,
  onDismiss,
}: AdminFeedbackBannerProps) {
  const isSuccess = feedback.kind === "success";

  return (
    <div
      role={isSuccess ? "status" : "alert"}
      aria-live="polite"
      className={`mt-6 flex items-start justify-between gap-3 rounded-2xl border px-4 py-3.5 text-sm ${
        isSuccess
          ? "border-brand/30 bg-brand-50 text-brand-deep"
          : "border-red-200 bg-red-50 text-red-700"
      }`}
    >
      <div className="flex min-w-0 items-start gap-3">
        <span
          className={`mt-0.5 grid size-7 shrink-0 place-items-center rounded-lg ${
            isSuccess ? "bg-brand/15 text-brand-dark" : "bg-red-100 text-red-600"
          }`}
        >
          {isSuccess ? (
            <CheckCircle className="size-4" />
          ) : (
            <AlertTriangle className="size-4" />
          )}
        </span>
        <div className="min-w-0">
          <p className="font-bold">{feedback.title}</p>
          {feedback.detail && (
            <p className="mt-0.5 text-xs opacity-90">{feedback.detail}</p>
          )}
        </div>
      </div>

      <button
        type="button"
        onClick={onDismiss}
        aria-label="Cerrar aviso"
        className="grid size-7 shrink-0 place-items-center rounded-lg opacity-70 transition hover:bg-black/5 hover:opacity-100 focus-visible:outline-2 focus-visible:outline-brand"
      >
        <X className="size-4" />
      </button>
    </div>
  );
}
