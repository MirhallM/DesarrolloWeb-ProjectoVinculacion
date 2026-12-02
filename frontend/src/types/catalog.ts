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
  /** Ruta o URL de la imagen, o null si debe mostrarse la imagen genérica. */
  imageUrl: string | null;
}

export interface PublicCategory {
  slug: string;
  name: string;
  productCount: number;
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
