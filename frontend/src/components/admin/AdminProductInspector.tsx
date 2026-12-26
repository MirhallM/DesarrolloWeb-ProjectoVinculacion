"use client";

import { useState } from "react";
import { ProductImagePlaceholder } from "@/components/catalog/ProductImagePlaceholder";
import { ImageIcon, Package, Star, X } from "@/components/ui/Icons";
import { describeVisibilityStatus } from "@/lib/admin-catalog";
import { Toggle } from "@/components/ui/Toggle";
import { formatPrice } from "@/lib/utils";
import type { AdminFeaturedProduct, AdminProduct } from "@/types";
import { AdminStatusPill } from "./AdminPrimitives";

export interface AdminProductInspectorProps {
  product: AdminProduct | null;
  loading?: boolean;
  onClose?: () => void;
  onManageImage?: (product: AdminProduct) => void;
  /** Controles de destacado; se omite si el administrador no tiene `catalog:featured:manage`. */
  featured?: AdminProductFeaturedControls;
}

export interface AdminProductFeaturedControls {
  /** Registro en `featured_products`, o `undefined` si el producto no está destacado. */
  entry: AdminFeaturedProduct | undefined;
  /** Cantidad de destacados activos, para saber si se puede bajar de posición. */
  activeCount: number;
  busy: boolean;
  onAdd: (product: AdminProduct) => void;
  onRemove: (entry: AdminFeaturedProduct) => void;
  onSetActive: (entry: AdminFeaturedProduct, nextActive: boolean) => void;
  onMove: (entry: AdminFeaturedProduct, direction: -1 | 1) => void;
}

function FeaturedPanel({
  product,
  featured,
}: {
  product: AdminProduct;
  featured: AdminProductFeaturedControls;
}) {
  const { entry, activeCount, busy } = featured;
  const name = product.displayName || product.description;

  if (!entry) {
    return (
      <button
        type="button"
        disabled={busy}
        onClick={() => featured.onAdd(product)}
        className="inline-flex h-11 w-full items-center justify-center gap-2 rounded-xl bg-brand px-4 text-sm font-bold text-white transition hover:bg-brand-dark focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-brand disabled:opacity-50"
      >
        <Star className="size-4" />
        Destacar en la tienda
      </button>
    );
  }

  const arrowClass =
    "grid size-8 place-items-center rounded-lg border border-line bg-white text-sm font-bold text-ink transition hover:border-brand disabled:opacity-35";

  return (
    <section
      aria-label="Producto destacado"
      className="space-y-3 rounded-xl border border-brand/30 bg-brand-50/60 px-3.5 py-3"
    >
      <div className="flex items-center justify-between gap-3">
        <p className="inline-flex items-center gap-1.5 text-sm font-bold text-brand-deep">
          <Star className="size-4" fill="currentColor" />
          {entry.isActive
            ? `Destacado #${entry.position} de ${activeCount}`
            : "Destacado (oculto)"}
        </p>
        {entry.isActive && (
          <div className="flex items-center gap-1">
            <button
              type="button"
              disabled={busy || entry.position <= 1}
              onClick={() => featured.onMove(entry, -1)}
              aria-label={`Subir ${name} en destacados`}
              className={arrowClass}
            >
              ↑
            </button>
            <button
              type="button"
              disabled={busy || entry.position >= activeCount}
              onClick={() => featured.onMove(entry, 1)}
              aria-label={`Bajar ${name} en destacados`}
              className={arrowClass}
            >
              ↓
            </button>
          </div>
        )}
      </div>

      <div className="flex items-center justify-between gap-3">
        <span className="text-xs font-semibold text-ink-soft">
          Mostrar en la página principal
        </span>
        <Toggle
          label={`Mostrar ${name} en la página principal`}
          checked={entry.isActive}
          disabled={busy}
          onChange={(next) => featured.onSetActive(entry, next)}
        />
      </div>

      <button
        type="button"
        disabled={busy}
        onClick={() => featured.onRemove(entry)}
        className="inline-flex h-9 w-full items-center justify-center gap-2 rounded-lg border border-line bg-white px-3 text-xs font-bold text-ink transition hover:border-red-200 hover:bg-red-50 hover:text-red-600 disabled:opacity-50"
      >
        Quitar de destacados
      </button>
    </section>
  );
}

const dateFormatter = new Intl.DateTimeFormat("es-HN", {
  dateStyle: "medium",
  timeStyle: "short",
  timeZone: "America/Tegucigalpa",
});

function formatDateTime(isoUtc: string): string {
  const parsed = new Date(isoUtc);
  if (Number.isNaN(parsed.getTime())) return "—";
  return dateFormatter.format(parsed);
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${kb.toFixed(1)} KB`;
  return `${(kb / 1024).toFixed(2)} MB`;
}

function formatStock(stock: number): string {
  return stock.toLocaleString("es-HN", {
    minimumFractionDigits: Number.isInteger(stock) ? 0 : 2,
    maximumFractionDigits: 2,
  });
}

/**
 * Ficha administrativa de inspección de producto (US-17).
 * Expone los datos internos exclusivos del negocio (código `CVE_ART`, descripción original de Aspel,
 * existencia numérica y motivo de visibilidad) junto con la vista previa de la imagen actual.
 */
export function AdminProductInspector({
  product,
  loading = false,
  onClose,
  onManageImage,
  featured,
}: AdminProductInspectorProps) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null);
  const [copiedCode, setCopiedCode] = useState(false);

  if (!product) {
    return (
      <aside className="rounded-2xl bg-white p-6 text-center ring-1 ring-line">
        <div className="mx-auto grid size-12 place-items-center rounded-full bg-canvas text-muted">
          <Package className="size-5" />
        </div>
        <h3 className="mt-3 text-base font-bold text-ink">
          Selecciona un producto
        </h3>
        <p className="mt-1 text-sm text-muted">
          Haz clic en cualquier fila del inventario para ver su código CVE_ART,
          descripción original de Aspel, existencia e imagen actual.
        </p>
      </aside>
    );
  }

  const imageUrl = product.image?.url ?? null;
  const showRealImage = Boolean(imageUrl) && failedUrl !== imageUrl;

  const copyCode = async () => {
    try {
      await navigator.clipboard.writeText(product.code);
      setCopiedCode(true);
      setTimeout(() => setCopiedCode(false), 1800);
    } catch {
      // Ignoramos si el navegador restringe el portapapeles.
    }
  };

  return (
    <aside
      aria-label="Detalle administrativo del producto"
      aria-busy={loading}
      className="overflow-hidden rounded-2xl bg-white ring-1 ring-line"
    >
      <header className="flex items-start justify-between gap-3 border-b border-line px-5 py-4">
        <div className="min-w-0">
          <p className="text-xs font-bold tracking-wide text-muted uppercase">
            Ficha interna
          </p>
          <h3 className="mt-0.5 truncate text-base font-extrabold text-ink">
            {product.displayName || product.description || "(Sin nombre)"}
          </h3>
        </div>
        {onClose && (
          <button
            type="button"
            onClick={onClose}
            aria-label="Cerrar detalle del producto"
            className="grid size-8 shrink-0 place-items-center rounded-lg text-muted transition hover:bg-canvas hover:text-ink focus-visible:outline-2 focus-visible:outline-brand"
          >
            <X className="size-4" />
          </button>
        )}
      </header>

      <div className="space-y-5 p-5">
        <div className="relative aspect-[4/3] overflow-hidden rounded-2xl bg-canvas ring-1 ring-line">
          {showRealImage && imageUrl ? (
            // eslint-disable-next-line @next/next/no-img-element
            <img
              src={imageUrl}
              alt={
                product.image?.altText ||
                product.displayName ||
                product.description
              }
              onError={() => setFailedUrl(imageUrl)}
              className="size-full object-cover"
            />
          ) : (
            <ProductImagePlaceholder
              category={product.category.name}
              isOutOfStock={!product.isVisible}
            />
          )}

          <div className="absolute top-3 left-3">
            <AdminStatusPill
              on={product.isVisible}
              onLabel="Visible en catálogo"
              offLabel="Oculto al público"
            />
          </div>
        </div>

        {onManageImage && (
          <button
            type="button"
            onClick={() => onManageImage(product)}
            className="inline-flex h-11 w-full items-center justify-center gap-2 rounded-xl bg-accent px-4 text-sm font-bold text-white shadow-[0_8px_20px_-10px_rgba(251,120,6,0.75)] transition hover:bg-accent-dark focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent"
          >
            <ImageIcon className="size-4" />
            {product.image ? "Cambiar o quitar imagen" : "Asignar imagen"}
          </button>
        )}

        {featured && <FeaturedPanel product={product} featured={featured} />}

        <dl className="space-y-3 text-sm">
          <div className="flex items-start justify-between gap-3 rounded-xl bg-canvas/70 px-3.5 py-2.5">
            <dt className="text-xs font-semibold text-muted uppercase">
              Código CVE_ART
            </dt>
            <dd className="flex items-center gap-2 text-right">
              <span className="rounded bg-white px-2 py-0.5 font-mono text-xs font-semibold whitespace-pre text-ink ring-1 ring-line">
                {product.code}
              </span>
              <button
                type="button"
                onClick={() => void copyCode()}
                className="text-xs font-semibold text-brand-dark hover:underline focus-visible:outline-2 focus-visible:outline-brand"
              >
                {copiedCode ? "Copiado" : "Copiar"}
              </button>
            </dd>
          </div>

          <div className="rounded-xl border border-line px-3.5 py-2.5">
            <dt className="text-xs font-semibold text-muted uppercase">
              Descripción original de Aspel
            </dt>
            <dd className="mt-1 font-mono text-xs break-words text-ink">
              {product.description || "(Vacía)"}
            </dd>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div className="rounded-xl border border-line px-3.5 py-2.5">
              <dt className="text-xs font-semibold text-muted uppercase">
                Categoría
              </dt>
              <dd className="mt-1 font-semibold text-ink">
                {product.category.name}
              </dd>
            </div>

            <div className="rounded-xl border border-line px-3.5 py-2.5">
              <dt className="text-xs font-semibold text-muted uppercase">
                Existencia
              </dt>
              <dd
                className={`mt-1 font-bold tabular-nums ${
                  product.stock <= 0 ? "text-red-600" : "text-ink"
                }`}
              >
                {formatStock(product.stock)}
              </dd>
            </div>

            <div className="rounded-xl border border-line px-3.5 py-2.5">
              <dt className="text-xs font-semibold text-muted uppercase">
                Precio público
              </dt>
              <dd className="mt-1 font-bold text-ink tabular-nums">
                {formatPrice(product.publicPrice)}
              </dd>
            </div>

            <div className="rounded-xl border border-line px-3.5 py-2.5">
              <dt className="text-xs font-semibold text-muted uppercase">
                Estado Aspel
              </dt>
              <dd className="mt-1 font-semibold text-ink">
                {product.isActive ? "Activo (A)" : "De baja"}
              </dd>
            </div>
          </div>

          <div className="rounded-xl border border-line px-3.5 py-2.5">
            <dt className="text-xs font-semibold text-muted uppercase">
              Visibilidad en catálogo
            </dt>
            <dd className="mt-1 text-xs font-medium text-ink-soft">
              {describeVisibilityStatus(product.visibilityStatus)}
            </dd>
          </div>

          <div className="rounded-xl border border-line px-3.5 py-2.5">
            <dt className="text-xs font-semibold text-muted uppercase">
              Imagen actual
            </dt>
            {product.image ? (
              <dd className="mt-1 space-y-0.5 text-xs text-ink-soft">
                <p>
                  {product.image.width} × {product.image.height} px ·{" "}
                  {formatBytes(product.image.sizeBytes)} · WebP
                </p>
                <p className="text-muted">
                  Alt: {product.image.altText || "(usa nombre del producto)"}
                </p>
                <p className="text-muted">
                  Actualizada: {formatDateTime(product.image.updatedAt)}
                </p>
              </dd>
            ) : (
              <dd className="mt-1 text-xs text-muted">
                Sin imagen personalizada (muestra imagen genérica).
              </dd>
            )}
          </div>

          <p className="text-xs text-muted">
            Última actualización del producto:{" "}
            <span className="font-medium text-ink-soft">
              {formatDateTime(product.syncedAt)}
            </span>
          </p>
        </dl>
      </div>
    </aside>
  );
}
