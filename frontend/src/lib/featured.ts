import { apiFetch } from "@/lib/api";
import type {
  AdminFeaturedProduct,
  PublicFeaturedProduct,
} from "@/types";

export const FEATURED_PRODUCTS_PERMISSION = "catalog:featured:manage";

/** Obtiene los productos destacados activos y visibles para el catálogo público (`GET /api/featured`). */
export function getPublicFeaturedProducts(
  options: { signal?: AbortSignal } = {}
): Promise<PublicFeaturedProduct[]> {
  return apiFetch<PublicFeaturedProduct[]>("/featured", {
    cache: "no-store",
    signal: options.signal,
  });
}

/** Lista todos los productos destacados administrables (activos e inactivos). */
export function getAdminFeaturedProducts(
  options: { signal?: AbortSignal } = {}
): Promise<AdminFeaturedProduct[]> {
  return apiFetch<AdminFeaturedProduct[]>("/admin/featured", {
    cache: "no-store",
    signal: options.signal,
  });
}

/** Agrega un producto a la lista de destacados. */
export function addFeaturedProduct(
  productId: string,
  options: { position?: number; isActive?: boolean } = {}
): Promise<AdminFeaturedProduct> {
  return apiFetch<AdminFeaturedProduct>(
    `/admin/featured/${encodeURIComponent(productId)}`,
    {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        position: options.position ?? null,
        isActive: options.isActive ?? true,
      }),
    }
  );
}

/** Activa/desactiva o cambia la posición de un producto destacado. */
export function updateFeaturedProduct(
  productId: string,
  input: { isActive?: boolean; position?: number }
): Promise<AdminFeaturedProduct> {
  return apiFetch<AdminFeaturedProduct>(
    `/admin/featured/${encodeURIComponent(productId)}`,
    {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(input),
    }
  );
}

/** Reordena en lote todos los destacados activos. */
export function reorderFeaturedProducts(
  productIds: string[]
): Promise<AdminFeaturedProduct[]> {
  return apiFetch<AdminFeaturedProduct[]>("/admin/featured/order", {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ productIds }),
  });
}

/** Quita un producto de la lista de destacados. */
export async function removeFeaturedProduct(productId: string): Promise<void> {
  await apiFetch<void>(`/admin/featured/${encodeURIComponent(productId)}`, {
    method: "DELETE",
  });
}
