"use client";

import { useState } from "react";
import { Pagination } from "@/components/catalog/Pagination";
import { ProductImagePlaceholder } from "@/components/catalog/ProductImagePlaceholder";
import { describeVisibilityStatus } from "@/lib/admin-catalog";
import { Star } from "@/components/ui/Icons";
import { formatPrice } from "@/lib/utils";
import type { AdminFeaturedProduct, AdminProduct } from "@/types";
import { AdminStatusPill } from "./AdminPrimitives";

export interface AdminProductsTableProps {
  items: AdminProduct[];
  page: number;
  pageSize: number;
  totalCount: number;
  loading?: boolean;
  selectedProductId?: string | null;
  /** Busca si un producto está destacado, para marcarlo en la tabla. */
  featuredLookup?: (productId: string) => AdminFeaturedProduct | undefined;
  onSelectProduct: (product: AdminProduct) => void;
  onPageChange: (nextPage: number) => void;
  onResetFilters: () => void;
}

function AdminProductThumbnail({ product }: { product: AdminProduct }) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null);
  const url = product.image?.url ?? null;
  const showImage = Boolean(url) && failedUrl !== url;

  if (showImage && url) {
    return (
      // eslint-disable-next-line @next/next/no-img-element
      <img
        src={url}
        alt={product.image?.altText || product.displayName || product.description}
        onError={() => setFailedUrl(url)}
        className="size-11 shrink-0 rounded-lg object-cover ring-1 ring-line"
      />
    );
  }

  return (
    <div className="relative size-11 shrink-0 overflow-hidden rounded-lg ring-1 ring-line">
      <ProductImagePlaceholder
        category={product.category.name}
        isOutOfStock={!product.isVisible}
      />
    </div>
  );
}

function FeaturedBadge({ entry }: { entry: AdminFeaturedProduct }) {
  return (
    <span
      title={
        entry.isActive
          ? `Destacado en la posición #${entry.position} de la página principal`
          : "Destacado, pero oculto de la página principal"
      }
      className={`inline-flex shrink-0 items-center gap-1 rounded-full px-1.5 py-0.5 text-[11px] font-bold tabular-nums ${
        entry.isActive
          ? "bg-brand-50 text-brand-deep"
          : "bg-canvas text-muted ring-1 ring-line"
      }`}
    >
      <Star className="size-3" fill="currentColor" />
      {entry.isActive ? `#${entry.position}` : "Oculto"}
    </span>
  );
}

function formatStock(stock: number): string {
  return stock.toLocaleString("es-HN", {
    minimumFractionDigits: Number.isInteger(stock) ? 0 : 2,
    maximumFractionDigits: 2,
  });
}

/**
 * Tabla paginada de productos para el panel administrativo (US-17), adaptada del diseño de `src/components/AdminDashboard.tsx`.
 * Muestra código `CVE_ART` exacto, descripción original de Aspel, categoría, precio, existencia numérica y estado de visibilidad.
 */
export function AdminProductsTable({
  items,
  page,
  pageSize,
  totalCount,
  loading = false,
  selectedProductId = null,
  featuredLookup,
  onSelectProduct,
  onPageChange,
  onResetFilters,
}: AdminProductsTableProps) {
  if (loading && items.length === 0) {
    return (
      <div className="space-y-3 p-6" role="status" aria-label="Cargando productos">
        {Array.from({ length: 6 }, (_, idx) => (
          <div
            key={idx}
            className="h-14 animate-pulse rounded-xl bg-canvas"
          />
        ))}
      </div>
    );
  }

  if (items.length === 0) {
    return (
      <div className="px-6 py-14 text-center">
        <p className="text-base font-bold text-ink">
          No hay productos que coincidan
        </p>
        <p className="mt-1 text-sm text-muted">
          Prueba buscando otro nombre, descripción de Aspel o código CVE_ART.
        </p>
        <button
          type="button"
          onClick={onResetFilters}
          className="mt-4 rounded-xl border border-line px-4 py-2 text-sm font-semibold text-ink transition hover:border-brand focus-visible:outline-2 focus-visible:outline-brand"
        >
          Ver todo el inventario
        </button>
      </div>
    );
  }

  return (
    <div className="pb-6">
      {/* Vista en tarjetas para móvil (< md) sin desplazamiento horizontal */}
      <div className="divide-y divide-line md:hidden">
        {items.map((product) => {
          const selected = product.id === selectedProductId;
          const title =
            product.displayName || product.description || "(Sin nombre)";
          const featuredEntry = featuredLookup?.(product.id);

          return (
            <div
              key={product.id}
              onClick={() => onSelectProduct(product)}
              className={`cursor-pointer space-y-3 px-4 py-4 transition ${
                selected ? "bg-brand-50/65" : "hover:bg-canvas/45"
              }`}
            >
              <div className="flex items-start gap-3">
                <AdminProductThumbnail product={product} />
                <div className="min-w-0 flex-1">
                  <div className="flex min-w-0 items-center gap-1.5">
                    <p className="truncate font-semibold text-ink">{title}</p>
                    {featuredEntry && <FeaturedBadge entry={featuredEntry} />}
                  </div>
                  <p
                    className="truncate font-mono text-[11px] text-muted"
                    title={product.description}
                  >
                    {product.description || "Sin descripción Aspel"}
                  </p>
                  <div className="mt-1.5 flex flex-wrap items-center gap-2 text-xs">
                    <span className="rounded bg-canvas px-1.5 py-0.5 font-mono whitespace-pre text-ink-soft ring-1 ring-line">
                      {product.code}
                    </span>
                    <span className="truncate text-muted">
                      {product.category.name}
                    </span>
                  </div>
                </div>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                <div className="flex flex-wrap items-center gap-3 text-xs">
                  <span className="font-semibold text-ink tabular-nums">
                    {formatPrice(product.publicPrice)}
                  </span>
                  <span
                    className={`font-semibold tabular-nums ${
                      product.stock <= 0 ? "text-red-600" : "text-ink-soft"
                    }`}
                  >
                    Exist.: {formatStock(product.stock)}
                  </span>
                  <AdminStatusPill
                    on={product.isVisible}
                    onLabel="Visible"
                    offLabel="Oculto"
                  />
                </div>

                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    onClick={(e) => {
                      e.stopPropagation();
                      onSelectProduct(product);
                    }}
                    className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition focus-visible:outline-2 focus-visible:outline-brand ${
                      selected
                        ? "bg-brand text-white"
                        : "border border-line bg-white text-ink hover:border-brand hover:text-brand-dark"
                    }`}
                  >
                    {selected ? "Seleccionado" : "Ver"}
                  </button>
                </div>
              </div>
            </div>
          );
        })}
      </div>

      {/* Tabla compacta para tablet/escritorio (>= md) ajustada al ancho disponible */}
      <div className="hidden md:block">
        <table className="w-full text-left text-sm">
          <thead className="bg-canvas/60 text-[11px] font-semibold tracking-wide text-muted uppercase">
            <tr>
              <th className="py-3 pr-2 pl-5 font-semibold">Producto</th>
              <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                Código
              </th>
              <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                Precio
              </th>
              <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                Exist.
              </th>
              <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                Catálogo
              </th>
              <th className="w-px py-3 pr-5 pl-2 text-right font-semibold whitespace-nowrap">
                Acciones
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {items.map((product) => {
              const selected = product.id === selectedProductId;
              const title =
                product.displayName || product.description || "(Sin nombre)";
              const featuredEntry = featuredLookup?.(product.id);

              return (
                <tr
                  key={product.id}
                  onClick={() => onSelectProduct(product)}
                  className={`cursor-pointer transition ${
                    selected
                      ? "bg-brand-50/65"
                      : "hover:bg-canvas/45"
                  }`}
                >
                  <td className="max-w-0 py-3 pr-2 pl-5">
                    <div className="flex min-w-0 items-center gap-2.5">
                      <AdminProductThumbnail product={product} />
                      <div className="min-w-0 flex-1">
                        <div className="flex min-w-0 items-center gap-1.5">
                          <p className="truncate font-semibold text-ink" title={title}>
                            {title}
                          </p>
                          {featuredEntry && <FeaturedBadge entry={featuredEntry} />}
                        </div>
                        <p
                          className="truncate font-mono text-[11px] text-muted"
                          title={product.description}
                        >
                          {product.description || "Sin descripción Aspel"}
                        </p>
                        <p className="truncate text-[11px] text-muted">
                          {product.category.name}
                        </p>
                      </div>
                    </div>
                  </td>

                  <td className="w-px px-2 py-3 font-mono text-xs whitespace-nowrap text-ink-soft">
                    <span
                      className="inline-block rounded bg-canvas px-1.5 py-0.5 align-middle whitespace-pre ring-1 ring-line"
                      title={product.code}
                    >
                      {product.code}
                    </span>
                  </td>

                  <td className="w-px px-2 py-3 font-semibold whitespace-nowrap text-ink tabular-nums">
                    {formatPrice(product.publicPrice)}
                  </td>

                  <td className="w-px px-2 py-3 font-semibold whitespace-nowrap tabular-nums">
                    <span
                      className={
                        product.stock <= 0 ? "text-red-600" : "text-ink"
                      }
                    >
                      {formatStock(product.stock)}
                    </span>
                  </td>

                  <td className="w-px px-2 py-3 whitespace-nowrap">
                    <div title={describeVisibilityStatus(product.visibilityStatus)}>
                      <AdminStatusPill
                        on={product.isVisible}
                        onLabel="Visible"
                        offLabel="Oculto"
                      />
                    </div>
                  </td>

                  <td className="w-px py-3 pr-5 pl-2 text-right whitespace-nowrap">
                    <button
                      type="button"
                      onClick={(e) => {
                        e.stopPropagation();
                        onSelectProduct(product);
                      }}
                      className={`rounded-lg px-2.5 py-1.5 text-xs font-semibold transition focus-visible:outline-2 focus-visible:outline-brand ${
                        selected
                          ? "bg-brand text-white"
                          : "border border-line bg-white text-ink hover:border-brand hover:text-brand-dark"
                      }`}
                    >
                      {selected ? "Activo" : "Ver"}
                    </button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div className="px-5 sm:px-6">
        <Pagination
          page={page}
          pageSize={pageSize}
          totalCount={totalCount}
          disabled={loading}
          onPageChange={onPageChange}
        />
      </div>
    </div>
  );
}
