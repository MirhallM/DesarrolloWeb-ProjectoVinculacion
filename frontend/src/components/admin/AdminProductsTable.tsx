"use client";

import { useState } from "react";
import { Pagination } from "@/components/catalog/Pagination";
import { ProductImagePlaceholder } from "@/components/catalog/ProductImagePlaceholder";
import { describeVisibilityStatus } from "@/lib/admin-catalog";
import { formatPrice } from "@/lib/utils";
import type { AdminProduct } from "@/types";
import { AdminStatusPill } from "./AdminPrimitives";

export interface AdminProductsTableProps {
  items: AdminProduct[];
  page: number;
  pageSize: number;
  totalCount: number;
  loading?: boolean;
  selectedProductId?: string | null;
  onSelectProduct: (product: AdminProduct) => void;
  onManageImage?: (product: AdminProduct) => void;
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
  onSelectProduct,
  onManageImage,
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
      <div className="overflow-x-auto">
        <table className="w-full min-w-[760px] text-left text-sm">
          <thead className="bg-canvas/60 text-xs font-semibold tracking-wide text-muted uppercase">
            <tr>
              <th className="px-6 py-3 font-semibold">Producto</th>
              <th className="px-4 py-3 font-semibold">Código CVE_ART</th>
              <th className="px-4 py-3 font-semibold">Categoría</th>
              <th className="px-4 py-3 font-semibold">Precio</th>
              <th className="px-4 py-3 font-semibold">Existencia</th>
              <th className="px-4 py-3 font-semibold">Catálogo</th>
              <th className="px-4 py-3 text-right font-semibold">Acciones</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {items.map((product) => {
              const selected = product.id === selectedProductId;
              const title =
                product.displayName || product.description || "(Sin nombre)";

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
                  <td className="px-6 py-3.5">
                    <div className="flex items-center gap-3">
                      <AdminProductThumbnail product={product} />
                      <div className="min-w-0 max-w-xs">
                        <p className="truncate font-semibold text-ink">
                          {title}
                        </p>
                        <p
                          className="truncate font-mono text-[11px] text-muted"
                          title={product.description}
                        >
                          {product.description || "Sin descripción Aspel"}
                        </p>
                      </div>
                    </div>
                  </td>

                  <td className="px-4 py-3.5 font-mono text-xs whitespace-nowrap text-ink-soft">
                    <span className="rounded bg-canvas px-2 py-0.5 whitespace-pre ring-1 ring-line">
                      {product.code}
                    </span>
                  </td>

                  <td className="px-4 py-3.5 whitespace-nowrap text-ink-soft">
                    {product.category.name}
                  </td>

                  <td className="px-4 py-3.5 font-semibold whitespace-nowrap text-ink tabular-nums">
                    {formatPrice(product.publicPrice)}
                  </td>

                  <td className="px-4 py-3.5 font-semibold whitespace-nowrap tabular-nums">
                    <span
                      className={
                        product.stock <= 0 ? "text-red-600" : "text-ink"
                      }
                    >
                      {formatStock(product.stock)}
                    </span>
                  </td>

                  <td className="px-4 py-3.5 whitespace-nowrap">
                    <div title={describeVisibilityStatus(product.visibilityStatus)}>
                      <AdminStatusPill
                        on={product.isVisible}
                        onLabel="Visible"
                        offLabel="Oculto"
                      />
                    </div>
                  </td>

                  <td className="px-4 py-3.5 text-right whitespace-nowrap">
                    <div className="inline-flex items-center justify-end gap-1.5">
                      {onManageImage && (
                        <button
                          type="button"
                          onClick={(e) => {
                            e.stopPropagation();
                            onManageImage(product);
                          }}
                          className="rounded-lg border border-line bg-white px-2.5 py-1.5 text-xs font-semibold text-ink-soft transition hover:border-accent hover:text-accent-dark focus-visible:outline-2 focus-visible:outline-accent"
                        >
                          {product.image ? "Imagen" : "Subir"}
                        </button>
                      )}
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
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div className="px-6">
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
