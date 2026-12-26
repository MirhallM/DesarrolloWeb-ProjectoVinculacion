import type { PublicCategoryRef, SortDirection } from "./catalog";

/**
 * Motivo exacto de visibilidad o exclusión respecto al catálogo público (AdminProductVisibilityStatuses).
 * Solo disponible en rutas administrativas (`/api/admin/*`).
 */
export type AdminProductVisibilityStatus =
  | "visible"
  | "inactive"
  | "missing_price"
  | "suspicious_price"
  | "empty_name";

export type AdminVisibilityFilter = "all" | "visible" | "hidden";

export type AdminProductSortField =
  | "name"
  | "code"
  | "price"
  | "stock"
  | "synced"
  | "relevance";

export interface AdminProductImageSummary {
  /** URL administrativa versionada (`?v=sha256`), funciona también cuando el producto está oculto. */
  url: string;
  /** URL pública inmutable (`/api/products/{id}/image/{sha256}`), o null si el producto está oculto. */
  publicUrl: string | null;
  altText: string | null;
  width: number;
  height: number;
  sizeBytes: number;
  mimeType: string;
  updatedAt: string;
}

/**
 * Producto completo visto desde el panel administrativo (US-17).
 * Incluye código `CVE_ART`, descripción original de Aspel y existencia numérica (`stock`).
 */
export interface AdminProduct {
  id: string;
  /** Código de artículo original de Aspel (`CVE_ART`), conservando espacios significativos. */
  code: string;
  /** Descripción cruda original en Aspel (`DESCR`). */
  description: string;
  /** Nombre generado para mostrar en el catálogo público (vacío si la descripción no es utilizable). */
  displayName: string;
  category: PublicCategoryRef;
  publicPrice: number;
  /** Cantidad numérica en existencia (`EXIST`). Exclusiva del panel administrativo. */
  stock: number;
  isActive: boolean;
  isVisible: boolean;
  visibilityStatus: AdminProductVisibilityStatus;
  image: AdminProductImageSummary | null;
  syncedAt: string;
}

export interface AdminCategory {
  slug: string;
  name: string;
  totalProducts: number;
  visibleProducts: number;
}

export interface AdminCatalogSummary {
  totalProducts: number;
  visibleProducts: number;
  hiddenProducts: number;
  outOfStockVisibleProducts: number;
  productsWithImage: number;
  productsWithoutImage: number;
  lastSyncedAt: string | null;
  isSyncStale: boolean;
}

export interface AdminProductQueryParams {
  page?: number;
  pageSize?: number;
  /** Búsqueda por nombre, descripción Aspel o código `CVE_ART` (sin recortar espacios iniciales). */
  search?: string;
  category?: string;
  visibility?: AdminVisibilityFilter;
  hasImage?: boolean;
  available?: boolean;
  /** `true`: solo productos destacados (en orden de la página principal si no hay `sort`); `false`: los excluye. */
  featured?: boolean;
  sort?: AdminProductSortField;
  order?: SortDirection;
}
