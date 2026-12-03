"use client";

import { Search, X } from "@/components/ui/Icons";
import type {
  AdminCategory,
  AdminProductSortField,
  AdminVisibilityFilter,
} from "@/types";

export interface AdminInventoryFilterState {
  search: string;
  category: string;
  visibility: AdminVisibilityFilter;
  imageFilter: "all" | "with-image" | "without-image";
  sort: AdminProductSortField | "default";
}

export const DEFAULT_ADMIN_FILTER_STATE: AdminInventoryFilterState = {
  search: "",
  category: "",
  visibility: "all",
  imageFilter: "all",
  sort: "default",
};

export interface AdminProductFiltersProps {
  filters: AdminInventoryFilterState;
  categories: AdminCategory[];
  totalCount: number;
  loading?: boolean;
  onChange: (next: AdminInventoryFilterState) => void;
  onReset: () => void;
}

/**
 * Barra de búsqueda por nombre, descripción Aspel o código `CVE_ART` y filtros de inventario (US-17).
 * Conserva los espacios iniciales en `search` para localizar códigos de Aspel con relleno a la izquierda.
 */
export function AdminProductFilters({
  filters,
  categories,
  totalCount,
  loading = false,
  onChange,
  onReset,
}: AdminProductFiltersProps) {
  const hasActiveFilters =
    filters.search.trim().length > 0 ||
    filters.category !== "" ||
    filters.visibility !== "all" ||
    filters.imageFilter !== "all" ||
    filters.sort !== "default";

  const selectClass =
    "h-10 rounded-xl border border-line bg-white px-3 text-sm font-semibold text-ink outline-none transition hover:border-brand focus:border-brand focus:ring-4 focus:ring-brand/15";

  return (
    <div className="space-y-3 border-b border-line bg-canvas/35 px-5 py-4 sm:px-6">
      <div className="flex flex-col gap-3 lg:flex-row lg:items-center">
        <div className="relative flex-1">
          <Search className="pointer-events-none absolute top-1/2 left-3.5 size-4 -translate-y-1/2 text-muted" />
          <input
            type="search"
            value={filters.search}
            onChange={(e) =>
              onChange({ ...filters, search: e.target.value })
            }
            placeholder="Buscar por nombre, descripción Aspel o código CVE_ART..."
            aria-label="Buscar productos por nombre o código de artículo"
            className="h-10 w-full rounded-xl border border-line bg-white pr-9 pl-10 text-sm text-ink outline-none transition placeholder:text-muted/75 focus:border-brand focus:ring-4 focus:ring-brand/15 [&::-webkit-search-cancel-button]:hidden"
          />
          {filters.search.length > 0 && (
            <button
              type="button"
              onClick={() => onChange({ ...filters, search: "" })}
              aria-label="Limpiar búsqueda"
              className="absolute top-1/2 right-2 grid size-7 -translate-y-1/2 place-items-center rounded-lg text-muted hover:bg-canvas hover:text-ink focus-visible:outline-2 focus-visible:outline-brand"
            >
              <X className="size-4" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <select
            value={filters.category}
            onChange={(e) =>
              onChange({ ...filters, category: e.target.value })
            }
            aria-label="Filtrar por categoría"
            className={selectClass}
          >
            <option value="">Todas las categorías</option>
            {categories.map((cat) => (
              <option key={cat.slug} value={cat.slug}>
                {cat.name} ({cat.totalProducts})
              </option>
            ))}
          </select>

          <select
            value={filters.visibility}
            onChange={(e) =>
              onChange({
                ...filters,
                visibility: e.target.value as AdminVisibilityFilter,
              })
            }
            aria-label="Filtrar por visibilidad"
            className={selectClass}
          >
            <option value="all">Todos (visibles y ocultos)</option>
            <option value="visible">Solo visibles</option>
            <option value="hidden">Solo ocultos</option>
          </select>

          <select
            value={filters.imageFilter}
            onChange={(e) =>
              onChange({
                ...filters,
                imageFilter: e.target.value as AdminInventoryFilterState["imageFilter"],
              })
            }
            aria-label="Filtrar por estado de imagen"
            className={selectClass}
          >
            <option value="all">Todas las imágenes</option>
            <option value="with-image">Con imagen</option>
            <option value="without-image">Sin imagen</option>
          </select>

          <select
            value={filters.sort}
            onChange={(e) =>
              onChange({
                ...filters,
                sort: e.target.value as AdminInventoryFilterState["sort"],
              })
            }
            aria-label="Ordenar inventario"
            className={selectClass}
          >
            <option value="default">
              {filters.search.trim().length > 0
                ? "Más relevantes"
                : "Nombre A–Z"}
            </option>
            <option value="code">Código CVE_ART</option>
            <option value="stock">Existencia</option>
            <option value="price">Precio público</option>
            <option value="synced">Última sincronización</option>
          </select>
        </div>
      </div>

      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
        <p aria-live="polite">
          {loading
            ? "Buscando en el inventario..."
            : `${totalCount.toLocaleString("es-HN")} ${
                totalCount === 1 ? "producto encontrado" : "productos encontrados"
              }`}
        </p>

        {hasActiveFilters && (
          <button
            type="button"
            onClick={onReset}
            className="font-semibold text-brand-dark underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-brand"
          >
            Limpiar filtros
          </button>
        )}
      </div>
    </div>
  );
}
