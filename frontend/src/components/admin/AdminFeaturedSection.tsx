"use client";

import { useEffect, useState } from "react";
import { ProductImagePlaceholder } from "@/components/catalog/ProductImagePlaceholder";
import { Plus, Search, Trash2 } from "@/components/ui/Icons";
import { Toggle } from "@/components/ui/Toggle";
import { getAdminProducts } from "@/lib/admin-catalog";
import { ApiError } from "@/lib/api";
import {
  addFeaturedProduct,
  getAdminFeaturedProducts,
  removeFeaturedProduct,
  reorderFeaturedProducts,
  updateFeaturedProduct,
} from "@/lib/featured";
import { formatPrice } from "@/lib/utils";
import type { AdminFeaturedProduct, AdminProduct } from "@/types";
import type { AdminFeedback } from "./AdminFeedbackBanner";
import { AdminCard, AdminStatusPill } from "./AdminPrimitives";

export interface AdminFeaturedSectionProps {
  onFeedback: (feedback: AdminFeedback) => void;
}

/**
 * Administración de productos destacados y su orden (`featured_products`, US-18),
 * adaptada de `FeaturedTable` en `src/components/AdminDashboard.tsx`.
 */
export function AdminFeaturedSection({ onFeedback }: AdminFeaturedSectionProps) {
  const [items, setItems] = useState<AdminFeaturedProduct[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reloadNonce, setReloadNonce] = useState(0);
  const [busyId, setBusyId] = useState<string | null>(null);

  // Buscador de candidatos por nombre o código CVE_ART
  const [searchText, setSearchText] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [candidates, setCandidates] = useState<AdminProduct[]>([]);
  const [searching, setSearching] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    getAdminFeaturedProducts({ signal: controller.signal })
      .then((list) => {
        if (!controller.signal.aborted) {
          setItems(list);
          setLoadError(null);
          setLoading(false);
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        setLoadError(
          err instanceof ApiError
            ? err.message
            : "No fue posible cargar los productos destacados."
        );
        setLoading(false);
      });

    return () => controller.abort();
  }, [reloadNonce]);

  useEffect(() => {
    const timer = setTimeout(() => {
      setDebouncedSearch(searchText);
    }, 250);
    return () => clearTimeout(timer);
  }, [searchText]);

  useEffect(() => {
    if (debouncedSearch.trim().length === 0) return;

    const controller = new AbortController();
    getAdminProducts(
      { page: 1, pageSize: 8, search: debouncedSearch, visibility: "all" },
      { signal: controller.signal }
    )
      .then((res) => {
        if (!controller.signal.aborted) {
          setCandidates(res.items);
          setSearching(false);
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        setSearching(false);
      });

    return () => controller.abort();
  }, [debouncedSearch]);

  const featuredIds = new Set(items.map((x) => x.productId));
  const availableCandidates =
    debouncedSearch.trim().length === 0
      ? []
      : candidates.filter((c) => !featuredIds.has(c.id));

  const handleAdd = async (product: AdminProduct) => {
    setBusyId(product.id);
    try {
      const added = await addFeaturedProduct(product.id);
      setItems((prev) => [...prev, added]);
      setSearchText("");
      setDebouncedSearch("");
      setCandidates([]);
      onFeedback({
        kind: "success",
        title: "Producto destacado agregado",
        detail: `“${added.displayName || added.description}” ahora ocupa la posición #${added.position}.`,
      });
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo agregar a destacados",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const handleToggle = async (
    item: AdminFeaturedProduct,
    nextActive: boolean
  ) => {
    setBusyId(item.productId);
    try {
      await updateFeaturedProduct(item.productId, { isActive: nextActive });
      const refreshed = await getAdminFeaturedProducts();
      setItems(refreshed);
      onFeedback({
        kind: "success",
        title: nextActive ? "Destacado activado" : "Destacado ocultado",
        detail: `Se actualizó “${item.displayName || item.description}”.`,
      });
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo actualizar el destacado",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const handleMove = async (index: number, direction: -1 | 1) => {
    const activeItems = items.filter((i) => i.isActive);
    const target = items[index];
    if (!target || !target.isActive) return;

    const activeIndex = activeItems.findIndex(
      (i) => i.productId === target.productId
    );
    const swapIndex = activeIndex + direction;
    if (swapIndex < 0 || swapIndex >= activeItems.length) return;

    const reordered = [...activeItems];
    [reordered[activeIndex], reordered[swapIndex]] = [
      reordered[swapIndex],
      reordered[activeIndex],
    ];

    setBusyId(target.productId);
    try {
      const updated = await reorderFeaturedProducts(
        reordered.map((x) => x.productId)
      );
      setItems(updated);
      onFeedback({
        kind: "success",
        title: "Orden actualizado",
        detail: "El orden de los productos destacados se guardó correctamente.",
      });
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo reordenar",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const handleRemove = async (item: AdminFeaturedProduct) => {
    setBusyId(item.productId);
    try {
      await removeFeaturedProduct(item.productId);
      const refreshed = await getAdminFeaturedProducts();
      setItems(refreshed);
      onFeedback({
        kind: "success",
        title: "Producto quitado de destacados",
        detail: `Se quitó “${item.displayName || item.description}”.`,
      });
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo quitar de destacados",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const activeCount = items.filter((i) => i.isActive).length;

  return (
    <div className="space-y-6">
      <AdminCard
        title="Agregar producto destacado"
        description="Busca cualquier artículo por nombre o código CVE_ART para destacarlo en la tienda."
      >
        <div className="p-5 sm:p-6">
          <div className="relative">
            <Search className="pointer-events-none absolute top-1/2 left-3.5 size-4 -translate-y-1/2 text-muted" />
            <input
              type="search"
              value={searchText}
              onChange={(e) => {
                setSearchText(e.target.value);
                setSearching(e.target.value.trim().length > 0);
              }}
              placeholder="Buscar producto por nombre o código CVE_ART..."
              aria-label="Buscar producto para destacar"
              className="h-11 w-full rounded-xl border border-line bg-white pr-4 pl-10 text-sm text-ink outline-none transition placeholder:text-muted/75 focus:border-brand focus:ring-4 focus:ring-brand/15"
            />
          </div>

          {searching && (
            <p className="mt-3 text-xs text-muted">Buscando productos...</p>
          )}

          {!searching && availableCandidates.length > 0 && (
            <ul className="mt-3 divide-y divide-line overflow-hidden rounded-xl border border-line">
              {availableCandidates.map((p) => (
                <li
                  key={p.id}
                  className="flex flex-wrap items-center justify-between gap-3 bg-white px-4 py-2.5 text-sm hover:bg-canvas/40"
                >
                  <div className="min-w-0">
                    <p className="truncate font-semibold text-ink">
                      {p.displayName || p.description}
                    </p>
                    <p className="text-xs text-muted">
                      <span className="font-mono">{p.code}</span> ·{" "}
                      {p.category.name} · {formatPrice(p.publicPrice)}
                    </p>
                  </div>
                  <button
                    type="button"
                    disabled={busyId === p.id}
                    onClick={() => void handleAdd(p)}
                    className="inline-flex h-8 items-center gap-1.5 rounded-lg bg-brand px-3 text-xs font-bold text-white transition hover:bg-brand-dark disabled:opacity-50"
                  >
                    <Plus className="size-3.5" />
                    Destacar
                  </button>
                </li>
              ))}
            </ul>
          )}

          {!searching &&
            debouncedSearch.trim().length > 0 &&
            availableCandidates.length === 0 && (
              <p className="mt-3 text-xs text-muted">
                No hay coincidencias nuevas disponibles para destacar.
              </p>
            )}
        </div>
      </AdminCard>

      <AdminCard
        title="Productos destacados"
        description={`${activeCount} activos ordenados en la página principal`}
      >
        {loading ? (
          <div className="space-y-3 p-6">
            <div className="h-14 animate-pulse rounded-xl bg-canvas" />
            <div className="h-14 animate-pulse rounded-xl bg-canvas" />
          </div>
        ) : loadError ? (
          <div className="flex items-center justify-between gap-3 p-6 text-sm text-red-700">
            <span>{loadError}</span>
            <button
              type="button"
              onClick={() => setReloadNonce((n) => n + 1)}
              className="rounded-lg bg-red-50 px-3 py-1.5 text-xs font-semibold ring-1 ring-red-200"
            >
              Reintentar
            </button>
          </div>
        ) : items.length === 0 ? (
          <p className="px-6 py-10 text-center text-sm text-muted">
            Aún no hay productos destacados. Busca y agrega uno arriba.
          </p>
        ) : (
          <>
            {/* Vista en tarjetas para móvil (< md) */}
            <div className="divide-y divide-line md:hidden">
              {items.map((item, idx) => (
                <div key={item.productId} className="space-y-3 px-4 py-4">
                  <div className="flex items-start gap-3">
                    <div className="relative size-11 shrink-0 overflow-hidden rounded-lg ring-1 ring-line">
                      {item.imageUrl ? (
                        // eslint-disable-next-line @next/next/no-img-element
                        <img
                          src={item.imageUrl}
                          alt=""
                          className="size-full object-cover"
                        />
                      ) : (
                        <ProductImagePlaceholder
                          category={item.category.name}
                          isOutOfStock={!item.isVisible}
                        />
                      )}
                    </div>
                    <div className="min-w-0 flex-1">
                      <p className="truncate font-semibold text-ink">
                        {item.displayName || item.description}
                      </p>
                      <p className="text-xs text-muted">
                        <span className="font-mono">{item.code}</span> ·{" "}
                        {item.category.name} ·{" "}
                        <span className="font-semibold text-ink tabular-nums">
                          {formatPrice(item.publicPrice)}
                        </span>
                      </p>
                    </div>
                  </div>

                  <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
                    <div className="flex flex-wrap items-center gap-2">
                      {item.isActive ? (
                        <div className="inline-flex items-center gap-1">
                          <span className="inline-grid size-7 place-items-center rounded-lg bg-brand-50 text-xs font-bold text-brand-deep tabular-nums">
                            #{item.position}
                          </span>
                          <button
                            type="button"
                            disabled={busyId === item.productId || item.position <= 1}
                            onClick={() => void handleMove(idx, -1)}
                            aria-label={`Subir ${item.displayName || item.description}`}
                            className="rounded border border-line px-2 py-0.5 text-xs font-bold text-ink hover:border-brand disabled:opacity-35"
                          >
                            ↑
                          </button>
                          <button
                            type="button"
                            disabled={busyId === item.productId || item.position >= activeCount}
                            onClick={() => void handleMove(idx, 1)}
                            aria-label={`Bajar ${item.displayName || item.description}`}
                            className="rounded border border-line px-2 py-0.5 text-xs font-bold text-ink hover:border-brand disabled:opacity-35"
                          >
                            ↓
                          </button>
                        </div>
                      ) : (
                        <span className="text-xs text-muted">Inactivo</span>
                      )}
                      <AdminStatusPill
                        on={item.isVisible}
                        onLabel="Visible"
                        offLabel="Oculto"
                      />
                    </div>

                    <div className="flex items-center gap-2">
                      <Toggle
                        label={`Destacar ${item.displayName || item.description}`}
                        checked={item.isActive}
                        disabled={busyId === item.productId}
                        onChange={(next) => void handleToggle(item, next)}
                      />
                      <button
                        type="button"
                        disabled={busyId === item.productId}
                        onClick={() => void handleRemove(item)}
                        aria-label={`Quitar ${item.displayName || item.description} de destacados`}
                        className="grid size-8 place-items-center rounded-lg border border-line text-muted hover:border-red-200 hover:bg-red-50 hover:text-red-600 disabled:opacity-45"
                      >
                        <Trash2 className="size-4" />
                      </button>
                    </div>
                  </div>
                </div>
              ))}
            </div>

            {/* Tabla compacta para tablet/escritorio (>= md) */}
            <div className="hidden md:block">
              <table className="w-full text-left text-sm">
                <thead className="bg-canvas/60 text-[11px] font-semibold tracking-wide text-muted uppercase">
                  <tr>
                    <th className="w-px py-3 pr-2 pl-5 font-semibold whitespace-nowrap">
                      Orden
                    </th>
                    <th className="px-2 py-3 font-semibold">Producto</th>
                    <th className="hidden w-px px-2 py-3 font-semibold whitespace-nowrap lg:table-cell">
                      Categoría
                    </th>
                    <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                      Precio
                    </th>
                    <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                      Catálogo
                    </th>
                    <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                      Visible
                    </th>
                    <th className="w-px py-3 pr-5 pl-2 text-right font-semibold whitespace-nowrap">
                      <span className="sr-only">Quitar</span>
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-line">
                  {items.map((item, idx) => (
                    <tr key={item.productId} className="hover:bg-canvas/40">
                      <td className="w-px py-3.5 pr-2 pl-5 whitespace-nowrap">
                        {item.isActive ? (
                          <div className="inline-flex items-center gap-1.5">
                            <span className="inline-grid size-7 place-items-center rounded-lg bg-brand-50 text-xs font-bold text-brand-deep tabular-nums">
                              #{item.position}
                            </span>
                            <button
                              type="button"
                              disabled={busyId === item.productId || item.position <= 1}
                              onClick={() => void handleMove(idx, -1)}
                              aria-label={`Subir ${item.displayName || item.description}`}
                              className="rounded border border-line px-1.5 py-0.5 text-xs font-bold text-ink hover:border-brand disabled:opacity-35"
                            >
                              ↑
                            </button>
                            <button
                              type="button"
                              disabled={busyId === item.productId || item.position >= activeCount}
                              onClick={() => void handleMove(idx, 1)}
                              aria-label={`Bajar ${item.displayName || item.description}`}
                              className="rounded border border-line px-1.5 py-0.5 text-xs font-bold text-ink hover:border-brand disabled:opacity-35"
                            >
                              ↓
                            </button>
                          </div>
                        ) : (
                          <span className="text-xs text-muted">Inactivo</span>
                        )}
                      </td>
                      <td className="max-w-0 px-2 py-3.5">
                        <div className="flex min-w-0 items-center gap-2.5">
                          <div className="relative size-11 shrink-0 overflow-hidden rounded-lg ring-1 ring-line">
                            {item.imageUrl ? (
                              // eslint-disable-next-line @next/next/no-img-element
                              <img
                                src={item.imageUrl}
                                alt=""
                                className="size-full object-cover"
                              />
                            ) : (
                              <ProductImagePlaceholder
                                category={item.category.name}
                                isOutOfStock={!item.isVisible}
                              />
                            )}
                          </div>
                          <div className="min-w-0 flex-1">
                            <p className="truncate font-semibold text-ink">
                              {item.displayName || item.description}
                            </p>
                            <p className="truncate font-mono text-xs text-muted">
                              {item.code}
                            </p>
                            <p className="truncate text-[11px] text-muted lg:hidden">
                              {item.category.name}
                            </p>
                          </div>
                        </div>
                      </td>
                      <td className="hidden w-px max-w-[160px] px-2 py-3.5 text-ink-soft lg:table-cell">
                        <span className="block truncate">
                          {item.category.name}
                        </span>
                      </td>
                      <td className="w-px px-2 py-3.5 font-semibold whitespace-nowrap tabular-nums">
                        {formatPrice(item.publicPrice)}
                      </td>
                      <td className="w-px px-2 py-3.5 whitespace-nowrap">
                        <AdminStatusPill
                          on={item.isVisible}
                          onLabel="Visible"
                          offLabel="Oculto"
                        />
                      </td>
                      <td className="w-px px-2 py-3.5 whitespace-nowrap">
                        <Toggle
                          label={`Destacar ${item.displayName || item.description}`}
                          checked={item.isActive}
                          disabled={busyId === item.productId}
                          onChange={(next) => void handleToggle(item, next)}
                        />
                      </td>
                      <td className="w-px py-3.5 pr-5 pl-2 text-right whitespace-nowrap">
                        <button
                          type="button"
                          disabled={busyId === item.productId}
                          onClick={() => void handleRemove(item)}
                          aria-label={`Quitar ${item.displayName || item.description} de destacados`}
                          className="grid size-8 place-items-center rounded-lg text-muted hover:bg-red-50 hover:text-red-600 disabled:opacity-45"
                        >
                          <Trash2 className="size-4" />
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}
      </AdminCard>
    </div>
  );
}
