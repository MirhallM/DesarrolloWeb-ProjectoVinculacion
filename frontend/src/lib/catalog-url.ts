import { DEFAULT_PAGE_SIZE } from "@/lib/catalog";
import type { CatalogQueryParams } from "@/types";

/**
 * Estado del catálogo que vive en la URL (?q=leche&categoria=lacteos&disponibilidad=disponibles&orden=precio-asc&pagina=2).
 * Se usa igual en el servidor (carga inicial) y en el navegador (Atrás y enlaces compartidos).
 */

export type AvailabilityFilter = "all" | "available" | "soldout";

export type CatalogSortOption =
  | "relevance"
  | "name-asc"
  | "name-desc"
  | "price-asc"
  | "price-desc";

export interface CatalogFilters {
  /** Texto de búsqueda ya normalizado (espacios colapsados, máximo 100 caracteres y 6 palabras). */
  q: string;
  category: string | null;
  availability: AvailabilityFilter;
  /** null = orden predeterminado de la API (relevancia con búsqueda; si no, nombre A–Z). */
  sort: CatalogSortOption | null;
  page: number;
}

export const DEFAULT_FILTERS: CatalogFilters = {
  q: "",
  category: null,
  availability: "all",
  sort: null,
  page: 1,
};

/** Mismos límites que la API (CatalogSearch): 100 caracteres, 6 palabras y mínimo 2 caracteres. */
const MAX_SEARCH_LENGTH = 100;
const MAX_SEARCH_TERMS = 6;
const MIN_SEARCH_LENGTH = 2;
const MAX_PAGE = 100_000;

const SORT_TO_URL: Record<CatalogSortOption, string> = {
  relevance: "relevancia",
  "name-asc": "nombre-asc",
  "name-desc": "nombre-desc",
  "price-asc": "precio-asc",
  "price-desc": "precio-desc",
};

const URL_TO_SORT = Object.fromEntries(
  Object.entries(SORT_TO_URL).map(([option, value]) => [value, option])
) as Record<string, CatalogSortOption>;

type RawParams =
  | URLSearchParams
  | Record<string, string | string[] | undefined>;

function pick(params: RawParams, key: string): string | undefined {
  if (params instanceof URLSearchParams) return params.get(key) ?? undefined;
  const value = params[key];
  return Array.isArray(value) ? value[0] : value;
}

/** Recorta, colapsa espacios y limita a 6 palabras y 100 caracteres para no provocar un 400 de la API. */
export function sanitizeQuery(raw: string): string {
  return raw
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, MAX_SEARCH_TERMS)
    .join(" ")
    .slice(0, MAX_SEARCH_LENGTH)
    .trim();
}

/** La API ignora las búsquedas de menos de 2 caracteres. */
export function hasEffectiveSearch(q: string): boolean {
  return q.trim().length >= MIN_SEARCH_LENGTH;
}

/** Lee los filtros de la URL; los valores inválidos se descartan y se usan los predeterminados. */
export function parseCatalogSearchParams(params: RawParams): CatalogFilters {
  const q = sanitizeQuery(pick(params, "q") ?? "");

  const category = pick(params, "categoria")?.trim().toLowerCase() || null;

  const rawAvailability = pick(params, "disponibilidad");
  const availability: AvailabilityFilter =
    rawAvailability === "disponibles"
      ? "available"
      : rawAvailability === "agotados"
        ? "soldout"
        : "all";

  const rawSort = pick(params, "orden");
  let sort: CatalogSortOption | null =
    rawSort && Object.hasOwn(URL_TO_SORT, rawSort) ? URL_TO_SORT[rawSort] : null;
  // La relevancia solo existe con búsqueda: la API responde 400 si se pide sin ella.
  if (sort === "relevance" && !hasEffectiveSearch(q)) sort = null;

  const rawPage = Number.parseInt(pick(params, "pagina") ?? "", 10);
  const page =
    Number.isFinite(rawPage) && rawPage >= 1 ? Math.min(rawPage, MAX_PAGE) : 1;

  return { q, category, availability, sort, page };
}

/** Escribe los filtros como parámetros de URL, omitiendo los valores predeterminados. */
export function buildCatalogSearchParams(
  filters: CatalogFilters
): URLSearchParams {
  const params = new URLSearchParams();
  if (filters.q) params.set("q", filters.q);
  if (filters.category) params.set("categoria", filters.category);
  if (filters.availability === "available") {
    params.set("disponibilidad", "disponibles");
  } else if (filters.availability === "soldout") {
    params.set("disponibilidad", "agotados");
  }
  if (filters.sort) params.set("orden", SORT_TO_URL[filters.sort]);
  if (filters.page > 1) params.set("pagina", String(filters.page));
  return params;
}

/** Traduce los filtros a los parámetros de GET /api/products. */
export function filtersToQueryParams(
  filters: CatalogFilters
): CatalogQueryParams {
  const params: CatalogQueryParams = {
    page: filters.page,
    pageSize: DEFAULT_PAGE_SIZE,
  };

  if (hasEffectiveSearch(filters.q)) params.search = filters.q;
  if (filters.category) params.category = filters.category;
  if (filters.availability !== "all") {
    params.available = filters.availability === "available";
  }

  if (filters.sort === "relevance") {
    params.sort = "relevance";
  } else if (filters.sort) {
    const [sort, order] = filters.sort.split("-") as [
      "name" | "price",
      "asc" | "desc",
    ];
    params.sort = sort;
    params.order = order;
  }

  return params;
}

/** Cantidad de filtros activos (categoría y disponibilidad) para la insignia del botón móvil. */
export function countActiveFilters(filters: CatalogFilters): number {
  return Number(Boolean(filters.category)) + Number(filters.availability !== "all");
}
