"use client";

import { usePathname } from "next/navigation";

const CURRENT_YEAR = new Date().getFullYear();

const normalizePath = (p: string | null) => (p ?? "/").replace(/(.)\/$/, "$1");

/**
 * Pie de página general del sitio adaptado del diseño de Figma (`src/components/SiteFooter.tsx`),
 * incluyendo el aviso comercial de que la disponibilidad mostrada no reserva mercancía (US-12).
 */
export function SiteFooter() {
  const pathname = normalizePath(usePathname());

  if (pathname === "/login") {
    return null;
  }

  return (
    <footer className="border-t border-line bg-white">
      <div className="mx-auto max-w-7xl px-4 py-6 sm:px-6 lg:px-8">
        <div className="flex flex-col gap-2 text-sm text-muted sm:flex-row sm:items-center sm:justify-between">
          <p>
            © {CURRENT_YEAR} Mini Super Nette&apos;s. Tu supermercado de barrio.
          </p>
          <p>Abierto de lunes a domingo, de 8:00 AM a 9:00 PM.</p>
        </div>
        <p className="mt-3 border-t border-line/70 pt-3 text-xs text-muted">
          Los precios mostrados están en Lempiras (L) e incluyen ISV. La
          disponibilidad en línea es informativa, puede cambiar en tienda y no
          reserva mercancía.
        </p>
      </div>
    </footer>
  );
}
