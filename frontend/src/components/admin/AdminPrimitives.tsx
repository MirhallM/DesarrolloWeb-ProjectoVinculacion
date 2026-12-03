"use client";

import type { ReactNode } from "react";
import Link from "next/link";
import { Lock } from "@/components/ui/Icons";
import { Logo } from "@/components/ui/Logo";

/**
 * Pantalla de acceso restringido adaptada del diseño de Figma (`src/components/AdminDashboard.tsx`).
 * Distingue entre un visitante sin sesión y un usuario autenticado sin rol `Admin`.
 */
export function AdminRestrictedView({
  hasSession,
  onLoginAsAdmin,
  onLogoutAndSwitch,
}: {
  hasSession: boolean;
  onLoginAsAdmin: () => void;
  onLogoutAndSwitch?: () => void;
}) {
  return (
    <main className="flex min-h-dvh flex-col items-center justify-center bg-panel px-4 text-center text-white">
      <Logo className="h-14" eager />
      <div className="mt-8 grid size-14 place-items-center rounded-full bg-white/10 text-brand">
        <Lock className="size-6" />
      </div>
      <h1 className="mt-5 text-2xl font-extrabold tracking-tight">
        Acceso restringido
      </h1>
      <p className="mt-2 max-w-sm text-sm text-white/60">
        {hasSession
          ? "Tu cuenta actual no tiene permisos de administrador para acceder a la consola."
          : "Inicia sesión con una cuenta autorizada de administrador para gestionar el catálogo."}
      </p>
      <div className="mt-6 flex flex-wrap justify-center gap-3">
        {hasSession && onLogoutAndSwitch ? (
          <button
            type="button"
            onClick={onLogoutAndSwitch}
            className="rounded-full bg-accent px-6 py-3 text-sm font-bold text-white transition hover:bg-accent-dark focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent"
          >
            Cambiar de cuenta
          </button>
        ) : (
          <button
            type="button"
            onClick={onLoginAsAdmin}
            className="rounded-full bg-accent px-6 py-3 text-sm font-bold text-white transition hover:bg-accent-dark focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent"
          >
            Iniciar sesión como administrador
          </button>
        )}
        <Link
          href="/"
          className="rounded-full px-6 py-3 text-sm font-semibold text-white/70 ring-1 ring-white/20 transition hover:text-white focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-white"
        >
          Volver a la tienda
        </Link>
      </div>
    </main>
  );
}

/**
 * Tarjeta numérica de métricas adaptada de `Stat` en `src/components/AdminDashboard.tsx`.
 */
export function AdminStat({
  label,
  value,
  total,
  tone,
}: {
  label: string;
  value: number;
  total?: number;
  tone?: "brand" | "accent";
}) {
  const bar =
    tone === "brand"
      ? "bg-brand"
      : tone === "accent"
        ? "bg-accent"
        : "bg-ink/15";
  const pct =
    total !== undefined
      ? total > 0
        ? Math.min(100, Math.round((value / total) * 100))
        : 0
      : 100;

  return (
    <div className="rounded-2xl bg-white p-4 shadow-[0_1px_2px_rgba(31,36,33,0.05)] ring-1 ring-line sm:p-5">
      <p className="text-sm font-medium text-muted">{label}</p>
      <p className="mt-2 text-3xl font-extrabold text-ink tabular-nums">
        {value.toLocaleString("es-HN")}
        {total !== undefined && (
          <span className="ml-1 text-base font-semibold text-muted">
            / {total.toLocaleString("es-HN")}
          </span>
        )}
      </p>
      <div className="mt-4 h-1.5 overflow-hidden rounded-full bg-canvas">
        <div
          className={`h-full rounded-full transition-[width] ${bar}`}
          style={{ width: `${pct}%` }}
        />
      </div>
    </div>
  );
}

/**
 * Contenedor con cabecera adaptado de `Card` en `src/components/AdminDashboard.tsx`.
 */
export function AdminCard({
  title,
  description,
  action,
  children,
}: {
  title: string;
  description?: string;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section className="overflow-hidden rounded-2xl bg-white shadow-[0_1px_2px_rgba(31,36,33,0.05)] ring-1 ring-line">
      <header className="flex flex-wrap items-center justify-between gap-3 border-b border-line px-5 py-4 sm:px-6">
        <div className="min-w-0">
          <h2 className="text-base font-bold text-ink">{title}</h2>
          {description && (
            <p className="mt-0.5 text-sm text-muted">{description}</p>
          )}
        </div>
        {action}
      </header>
      {children}
    </section>
  );
}

/**
 * Pastilla de estado adaptada de `StatusPill` en `src/components/AdminDashboard.tsx`.
 */
export function AdminStatusPill({
  on,
  onLabel = "Activo",
  offLabel = "Oculto",
}: {
  on: boolean;
  onLabel?: string;
  offLabel?: string;
}) {
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 text-xs font-semibold ring-1 ${
        on
          ? "bg-brand-50 text-brand-deep ring-brand/35"
          : "bg-canvas text-muted ring-line"
      }`}
    >
      <span
        className={`size-1.5 rounded-full ${
          on ? "bg-brand" : "bg-neutral-400"
        }`}
      />
      {on ? onLabel : offLabel}
    </span>
  );
}
