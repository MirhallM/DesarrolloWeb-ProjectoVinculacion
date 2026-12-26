import { apiFetch } from "@/lib/api";
import { DEFAULT_PAGE_SIZE } from "@/lib/catalog";
import type {
  AdminCatalogSummary,
  AdminCategory,
  AdminProduct,
  AdminProductQueryParams,
  AdminProductVisibilityStatus,
  AuthUser,
  PagedResult,
} from "@/types";

export const ADMIN_ACCESS_PERMISSION = "admin:access";

/**
 * Verifica en el backend (`GET /api/admin/access`) que la sesión activa conserva el rol `Admin`
 * y obtiene la lista vigente de privilegios.
 */
export function verifyAdminAccess(
  options: { signal?: AbortSignal } = {}
): Promise<AuthUser> {
  return apiFetch<AuthUser>("/admin/access", {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Consulta paginada del inventario completo para administración (`GET /api/admin/products`).
 */
export function getAdminProducts(
  params: AdminProductQueryParams = {},
  options: { signal?: AbortSignal } = {}
): Promise<PagedResult<AdminProduct>> {
  const searchParams = new URLSearchParams();
  searchParams.set("page", String(params.page ?? 1));
  searchParams.set("pageSize", String(params.pageSize ?? DEFAULT_PAGE_SIZE));

  // No se usa .trim() al inicio para respetar códigos CVE_ART con espacios significativos a la izquierda.
  if (params.search && params.search.trim().length > 0) {
    searchParams.set("search", params.search);
  }
  if (params.category) {
    searchParams.set("category", params.category);
  }
  if (params.visibility && params.visibility !== "all") {
    searchParams.set("visibility", params.visibility);
  }
  if (params.hasImage !== undefined) {
    searchParams.set("hasImage", String(params.hasImage));
  }
  if (params.available !== undefined) {
    searchParams.set("available", String(params.available));
  }
  if (params.featured !== undefined) {
    searchParams.set("featured", String(params.featured));
  }
  if (params.sort) {
    searchParams.set("sort", params.sort);
  }
  if (params.order) {
    searchParams.set("order", params.order);
  }

  return apiFetch<PagedResult<AdminProduct>>(
    `/admin/products?${searchParams.toString()}`,
    {
      cache: "no-store",
      signal: options.signal,
    }
  );
}

/**
 * Obtiene el detalle administrativo de un producto (`GET /api/admin/products/{id}`), incluidos productos ocultos.
 */
export function getAdminProductById(
  id: string,
  options: { signal?: AbortSignal } = {}
): Promise<AdminProduct> {
  return apiFetch<AdminProduct>(`/admin/products/${encodeURIComponent(id)}`, {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Obtiene las categorías con conteos totales y visibles exclusivos del panel (`GET /api/admin/products/categories`).
 */
export function getAdminCategories(
  options: { signal?: AbortSignal } = {}
): Promise<AdminCategory[]> {
  return apiFetch<AdminCategory[]>("/admin/products/categories", {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Obtiene el resumen general de inventario y cobertura de imágenes (`GET /api/admin/products/summary`).
 */
export function getAdminCatalogSummary(
  options: { signal?: AbortSignal } = {}
): Promise<AdminCatalogSummary> {
  return apiFetch<AdminCatalogSummary>("/admin/products/summary", {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Etiqueta legible en español del estado de visibilidad de un producto respecto al catálogo público.
 */
export function describeVisibilityStatus(
  status: AdminProductVisibilityStatus
): string {
  switch (status) {
    case "visible":
      return "Visible en catálogo";
    case "inactive":
      return "Oculto · Inactivo en Aspel";
    case "missing_price":
      return "Oculto · Sin precio en lista";
    case "suspicious_price":
      return "Oculto · Precio fuera de rango";
    case "empty_name":
      return "Oculto · Sin nombre utilizable";
  }
}
