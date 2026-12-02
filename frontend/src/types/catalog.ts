/**
 * Contratos TypeScript públicos del Catálogo Web (alineados con backend/Catalog/CatalogDtos.cs).
 * No incluyen campos internos (código CVE_ART, descripción original de Aspel ni existencia numérica).
 */

export interface PublicCategoryRef {
  slug: string;
  name: string;
}

export interface PublicProduct {
  id: string;
  /** Nombre para mostrar al cliente (abreviaturas expandidas y en formato título). */
  name: string;
  /** Precio público en Lempiras con ISV incluido (2 decimales). */
  price: number;
  /** true si tiene existencia (> 0), false si está agotado. */
  available: boolean;
  category: PublicCategoryRef;
  /**
   * URL de la imagen servida por el backend (`/api/products/{id}/image/{sha256}`, inmutable), o null si debe
   * mostrarse la imagen genérica.
   */
  imageUrl: string | null;
  /** Texto alternativo que definió el administrador; si es null se usa el nombre. */
  imageAlt: string | null;
}

/** Categoría pública. La API no publica cuántos productos tiene. */
export interface PublicCategory {
  slug: string;
  name: string;
}

/**
 * Estado público de actualidad de las existencias del catálogo (US-12),
 * obtenido desde GET /api/catalog/status.
 */
export interface PublicCatalogStatus {
  /** Fecha ISO-8601 (UTC) de la última sincronización exitosa (`status = 'succeeded'`), o null si aún no existe ninguna. */
  lastSyncedAt: string | null;
  /** true cuando no hay sincronización exitosa previa o superó `staleAfterMinutes`. */
  isStale: boolean;
  /** Umbral en minutos a partir del cual los datos se consideran desactualizados. */
  staleAfterMinutes: number;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export type ProductSortField = "name" | "price" | "relevance";
export type SortDirection = "asc" | "desc";

/** Parámetros de GET /api/products. Si se omiten sort/order, la API ordena por relevancia (con búsqueda) o por nombre. */
export interface CatalogQueryParams {
  page?: number;
  pageSize?: number;
  sort?: ProductSortField;
  order?: SortDirection;
  /** Texto a buscar en el nombre. La API ignora los de menos de 2 caracteres. */
  search?: string;
  /** Slug de la categoría. */
  category?: string;
  /** true: solo disponibles; false: solo agotados; omitido: todos. */
  available?: boolean;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
}

export interface Banner {
  id: string;
  title: string;
  subtitle: string;
  cta: string;
  image: string;
  active: boolean;
  createdAt: string;
}

export interface UserSession {
  id: string;
  name: string;
  email: string;
  roles: string[];
  permissions: string[];
  isAdmin: boolean;
}

/** Imagen de un producto vista desde la administración (backend/Images/ImageContracts.cs). */
export interface AdminProductImage {
  productId: string;
  imageUrl: string;
  altText: string | null;
  width: number;
  height: number;
  sizeBytes: number;
  mimeType: string;
  updatedAt: string;
}
