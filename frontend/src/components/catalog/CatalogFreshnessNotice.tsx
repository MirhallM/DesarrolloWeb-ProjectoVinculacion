"use client";

import { useEffect, useState } from "react";
import { AlertTriangle, Clock, Info } from "@/components/ui/Icons";
import type { PublicCatalogStatus } from "@/types";

const HONDURAS_TIMEZONE = "America/Tegucigalpa";

const syncDateFormatter = new Intl.DateTimeFormat("es-HN", {
  day: "numeric",
  month: "short",
  year: "numeric",
  hour: "numeric",
  minute: "2-digit",
  hour12: true,
  timeZone: HONDURAS_TIMEZONE,
});

function formatSyncTimestamp(isoUtc: string): string | null {
  const parsed = new Date(isoUtc);
  if (Number.isNaN(parsed.getTime())) return null;
  return syncDateFormatter.format(parsed);
}

function formatRelativeAge(syncedMs: number, nowMs: number): string {
  const diffMinutes = Math.max(0, Math.floor((nowMs - syncedMs) / 60_000));
  if (diffMinutes < 1) return "hace menos de 1 min";
  if (diffMinutes === 1) return "hace 1 min";
  if (diffMinutes < 60) return `hace ${diffMinutes} min`;

  const diffHours = Math.floor(diffMinutes / 60);
  if (diffHours === 1) return "hace 1 hora";
  if (diffHours < 24) return `hace ${diffHours} horas`;

  const diffDays = Math.floor(diffHours / 24);
  return diffDays === 1 ? "hace 1 día" : `hace ${diffDays} días`;
}

export interface CatalogFreshnessNoticeProps {
  status: PublicCatalogStatus | null;
}

/**
 * Informa al cliente qué tan recientes son los datos de disponibilidad (US-12):
 * - Muestra la fecha de la última sincronización exitosa (`status = 'succeeded'`).
 * - Destaca un aviso claro cuando los datos están desactualizados o aún no hay sincronización registrada.
 * - Recuerda siempre que la disponibilidad puede cambiar en tienda y no reserva mercancía.
 */
export function CatalogFreshnessNotice({
  status,
}: CatalogFreshnessNoticeProps) {
  const [nowMs, setNowMs] = useState<number | null>(null);

  useEffect(() => {
    const updateClock = () => setNowMs(Date.now());
    const initialTick = setTimeout(updateClock, 0);
    const interval = setInterval(updateClock, 60_000);
    return () => {
      clearTimeout(initialTick);
      clearInterval(interval);
    };
  }, []);

  const lastSyncedAt = status?.lastSyncedAt ?? null;
  const rawMs = lastSyncedAt ? new Date(lastSyncedAt).getTime() : Number.NaN;
  const parsedSyncMs = Number.isNaN(rawMs) ? null : rawMs;
  const formattedDate = lastSyncedAt ? formatSyncTimestamp(lastSyncedAt) : null;

  const relativeAge =
    parsedSyncMs !== null && nowMs !== null
      ? formatRelativeAge(parsedSyncMs, nowMs)
      : null;

  // Si la pestaña permanece abierta sin recargar, también detecta el vencimiento en el cliente.
  const isClientExpired =
    parsedSyncMs !== null &&
    nowMs !== null &&
    status !== null &&
    nowMs - parsedSyncMs > status.staleAfterMinutes * 60_000;

  const isStale = Boolean(status?.isStale || isClientExpired);

  // Caso 1: Existe sincronización previa, pero ya superó el umbral de vigencia -> Aviso destacado.
  if (status && formattedDate && isStale) {
    return (
      <div
        role="status"
        aria-live="polite"
        className="mt-4 flex items-start gap-3 rounded-2xl border border-accent/35 bg-accent-50/85 px-4 py-3.5 text-sm text-ink"
      >
        <span className="mt-0.5 grid size-8 shrink-0 place-items-center rounded-xl bg-accent/15 text-accent-dark">
          <AlertTriangle className="size-4" />
        </span>
        <div className="min-w-0 space-y-1">
          <p className="font-bold text-ink">
            Los datos de existencias podrían estar desactualizados
          </p>
          <p className="text-xs leading-relaxed text-ink-soft sm:text-sm">
            Última actualización exitosa{" "}
            {relativeAge ? (
              <>
                <strong className="font-semibold text-ink">{relativeAge}</strong>{" "}
                (
                <time dateTime={status.lastSyncedAt ?? undefined}>
                  {formattedDate}
                </time>
                )
              </>
            ) : (
              <>
                el{" "}
                <time
                  dateTime={status.lastSyncedAt ?? undefined}
                  className="font-semibold text-ink"
                >
                  {formattedDate}
                </time>
              </>
            )}
            . La disponibilidad real en tienda puede haber cambiado y{" "}
            <strong className="font-semibold text-ink">
              no reserva mercancía
            </strong>
            .
          </p>
        </div>
      </div>
    );
  }

  // Caso 2: Aún no existe ninguna sincronización exitosa registrada (p. ej. datos iniciales de prueba).
  if (status && !formattedDate) {
    return (
      <div
        role="status"
        aria-live="polite"
        className="mt-4 flex items-start gap-3 rounded-2xl border border-accent/30 bg-accent-50/65 px-4 py-3.5 text-sm text-ink"
      >
        <span className="mt-0.5 grid size-8 shrink-0 place-items-center rounded-xl bg-accent/15 text-accent-dark">
          <AlertTriangle className="size-4" />
        </span>
        <div className="min-w-0 space-y-1">
          <p className="font-bold text-ink">
            Existencias pendientes de sincronización reciente
          </p>
          <p className="text-xs leading-relaxed text-ink-soft sm:text-sm">
            Aún no se registra una sincronización exitosa con tienda. Los
            estados <strong className="font-semibold text-ink">Disponible</strong>{" "}
            y <strong className="font-semibold text-ink">Agotado</strong> son de
            referencia, pueden variar en tienda y{" "}
            <strong className="font-semibold text-ink">
              no reservan mercancía
            </strong>
            .
          </p>
        </div>
      </div>
    );
  }

  // Caso 3: Sincronización al día (o estado aún no disponible por fallo de red, conservando el aviso comercial).
  return (
    <div
      role="status"
      aria-live="polite"
      className="mt-4 flex flex-col gap-2 rounded-2xl border border-line bg-canvas/65 px-4 py-3 text-xs text-ink-soft sm:flex-row sm:items-center sm:justify-between"
    >
      {status && formattedDate ? (
        <p className="inline-flex flex-wrap items-center gap-1.5 text-ink-soft">
          <span
            aria-hidden="true"
            className="size-2 shrink-0 rounded-full bg-brand"
          />
          <Clock className="size-3.5 shrink-0 text-brand-dark" />
          <span>
            Existencias actualizadas{" "}
            {relativeAge ? (
              <>
                <strong className="font-semibold text-ink">{relativeAge}</strong>{" "}
                <span className="text-muted">
                  (
                  <time dateTime={status.lastSyncedAt ?? undefined}>
                    {formattedDate}
                  </time>
                  )
                </span>
              </>
            ) : (
              <time
                dateTime={status.lastSyncedAt ?? undefined}
                className="font-semibold text-ink"
              >
                {formattedDate}
              </time>
            )}
          </span>
        </p>
      ) : null}

      <p className="inline-flex items-center gap-1.5 text-muted">
        <Info className="size-3.5 shrink-0 text-ink-soft" />
        <span>
          Disponibilidad sujeta a cambios en tienda ·{" "}
          <strong className="font-semibold text-ink-soft">
            No reserva mercancía
          </strong>
        </span>
      </p>
    </div>
  );
}
