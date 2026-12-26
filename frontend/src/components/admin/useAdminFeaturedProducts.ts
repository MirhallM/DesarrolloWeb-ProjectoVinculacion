"use client";

import { useCallback, useEffect, useState } from "react";
import { ApiError } from "@/lib/api";
import {
  addFeaturedProduct,
  getAdminFeaturedProducts,
  removeFeaturedProduct,
  reorderFeaturedProducts,
  updateFeaturedProduct,
} from "@/lib/featured";
import type { AdminFeaturedProduct, AdminProduct } from "@/types";
import type { AdminFeedback } from "./AdminFeedbackBanner";

export interface UseAdminFeaturedProductsOptions {
  /** Solo consulta la API cuando el administrador tiene el permiso `catalog:featured:manage`. */
  enabled: boolean;
  /** Cambia para forzar la recarga (p. ej. botón «Actualizar datos» del panel). */
  refreshKey?: number;
  onFeedback: (feedback: AdminFeedback) => void;
  /** Se llama después de cada cambio guardado, para refrescar el inventario filtrado por destacados. */
  onChanged?: () => void;
}

export interface AdminFeaturedProductsState {
  items: AdminFeaturedProduct[];
  /** Destacados activos, es decir, los que se muestran en la página principal. */
  activeCount: number;
  loading: boolean;
  loadError: string | null;
  busyId: string | null;
  find: (productId: string) => AdminFeaturedProduct | undefined;
  add: (product: AdminProduct) => Promise<void>;
  setActive: (item: AdminFeaturedProduct, nextActive: boolean) => Promise<void>;
  move: (productId: string, direction: -1 | 1) => Promise<void>;
  remove: (item: AdminFeaturedProduct) => Promise<void>;
}

/**
 * Estado y acciones de productos destacados (`featured_products`, US-18) dentro de «Productos e imágenes».
 * La ficha del producto los agrega, activa, ordena y quita; el filtro del inventario muestra cuántos hay.
 */
export function useAdminFeaturedProducts({
  enabled,
  refreshKey = 0,
  onFeedback,
  onChanged,
}: UseAdminFeaturedProductsOptions): AdminFeaturedProductsState {
  const [items, setItems] = useState<AdminFeaturedProduct[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  useEffect(() => {
    if (!enabled) return;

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
  }, [enabled, refreshKey]);

  const find = useCallback(
    (productId: string) => items.find((x) => x.productId === productId),
    [items]
  );

  const run = async (
    productId: string,
    action: () => Promise<AdminFeaturedProduct[]>,
    success: AdminFeedback,
    errorTitle: string
  ) => {
    setBusyId(productId);
    try {
      setItems(await action());
      onFeedback(success);
      onChanged?.();
    } catch (err) {
      onFeedback({
        kind: "error",
        title: errorTitle,
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const nameOf = (x: { displayName: string; description: string }) =>
    x.displayName || x.description;

  const add = (product: AdminProduct) =>
    run(
      product.id,
      async () => {
        await addFeaturedProduct(product.id);
        return getAdminFeaturedProducts();
      },
      {
        kind: "success",
        title: "Producto destacado agregado",
        detail: `“${nameOf(product)}” ya se muestra en la página principal.`,
      },
      "No se pudo agregar a destacados"
    );

  const setActive = (item: AdminFeaturedProduct, nextActive: boolean) =>
    run(
      item.productId,
      async () => {
        await updateFeaturedProduct(item.productId, { isActive: nextActive });
        return getAdminFeaturedProducts();
      },
      {
        kind: "success",
        title: nextActive ? "Destacado activado" : "Destacado ocultado",
        detail: `Se actualizó “${nameOf(item)}”.`,
      },
      "No se pudo actualizar el destacado"
    );

  const move = async (productId: string, direction: -1 | 1) => {
    const active = items.filter((i) => i.isActive);
    const index = active.findIndex((i) => i.productId === productId);
    const swapIndex = index + direction;
    if (index < 0 || swapIndex < 0 || swapIndex >= active.length) return;

    const reordered = [...active];
    [reordered[index], reordered[swapIndex]] = [
      reordered[swapIndex],
      reordered[index],
    ];

    await run(
      productId,
      async () => {
        await reorderFeaturedProducts(reordered.map((x) => x.productId));
        return getAdminFeaturedProducts();
      },
      {
        kind: "success",
        title: "Orden actualizado",
        detail: "El orden de los productos destacados se guardó correctamente.",
      },
      "No se pudo reordenar"
    );
  };

  const remove = (item: AdminFeaturedProduct) =>
    run(
      item.productId,
      async () => {
        await removeFeaturedProduct(item.productId);
        return getAdminFeaturedProducts();
      },
      {
        kind: "success",
        title: "Producto quitado de destacados",
        detail: `Se quitó “${nameOf(item)}”.`,
      },
      "No se pudo quitar de destacados"
    );

  return {
    items,
    activeCount: items.filter((i) => i.isActive).length,
    loading,
    loadError,
    busyId,
    find,
    add,
    setActive,
    move,
    remove,
  };
}
