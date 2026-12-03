import { ApiError, apiFetch } from "@/lib/api";
import { getPublicFeaturedProducts } from "@/lib/featured";
import { getPublicSiteContent } from "@/lib/site-content";
import type {
  CatalogQueryParams,
  PagedResult,
  PublicCatalogStatus,
  PublicCategory,
  PublicFeaturedProduct,
  PublicProduct,
  PublicSiteContent,
} from "@/types";

export const DEFAULT_PAGE_SIZE = 24;

/**
 * Obtiene una página de productos visibles desde GET /api/products.
 */
export async function getProducts(
  params: CatalogQueryParams = {},
  options: { signal?: AbortSignal } = {}
): Promise<PagedResult<PublicProduct>> {
  const searchParams = new URLSearchParams();
  searchParams.set("page", String(params.page ?? 1));
  searchParams.set("pageSize", String(params.pageSize ?? DEFAULT_PAGE_SIZE));
  // sort y order solo se envían si se piden: sin ellos la API ordena por relevancia (con búsqueda) o por nombre.
  if (params.sort) searchParams.set("sort", params.sort);
  if (params.order) searchParams.set("order", params.order);
  if (params.search) searchParams.set("search", params.search);
  if (params.category) searchParams.set("category", params.category);
  if (params.available !== undefined) {
    searchParams.set("available", String(params.available));
  }

  return apiFetch<PagedResult<PublicProduct>>(
    `/products?${searchParams.toString()}`,
    {
      cache: "no-store",
      signal: options.signal,
    }
  );
}

/**
 * Obtiene el detalle público de un producto visible desde GET /api/products/{id}.
 */
export async function getProductById(
  id: string,
  options: { signal?: AbortSignal } = {}
): Promise<PublicProduct> {
  return apiFetch<PublicProduct>(`/products/${encodeURIComponent(id)}`, {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Obtiene las categorías ordenadas desde GET /api/categories.
 */
export async function getCategories(
  options: { signal?: AbortSignal } = {}
): Promise<PublicCategory[]> {
  return apiFetch<PublicCategory[]>("/categories", {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Obtiene la fecha de la última sincronización exitosa y su vigencia desde GET /api/catalog/status (US-12).
 */
export async function getCatalogStatus(
  options: { signal?: AbortSignal } = {}
): Promise<PublicCatalogStatus> {
  return apiFetch<PublicCatalogStatus>("/catalog/status", {
    cache: "no-store",
    signal: options.signal,
  });
}

/**
 * Carga inicial tolerante a fallos para Server Components:
 * consulta productos, categorías y estado de sincronización en paralelo sin romper el layout si el backend no responde.
 */
export async function getInitialCatalogPage(
  params: CatalogQueryParams = {}
): Promise<{
  data: PagedResult<PublicProduct> | null;
  categories: PublicCategory[];
  status: PublicCatalogStatus | null;
  banners: PublicSiteContent[];
  promotions: PublicSiteContent[];
  featured: PublicFeaturedProduct[];
  error: string | null;
  /** true si la API respondió 400 porque el slug de categoría de la URL ya no existe. */
  categoryMissing: boolean;
}> {
  const categoriesPromise = getCategories().catch(() => []);
  const statusPromise = getCatalogStatus().catch(() => null);
  const bannersPromise = getPublicSiteContent("banner").catch(() => []);
  const promotionsPromise = getPublicSiteContent("promotion").catch(() => []);
  const featuredPromise = getPublicFeaturedProducts().catch(() => []);

  try {
    const [data, categories, status, banners, promotions, featured] =
      await Promise.all([
        getProducts(params),
        categoriesPromise,
        statusPromise,
        bannersPromise,
        promotionsPromise,
        featuredPromise,
      ]);
    return {
      data,
      categories,
      status,
      banners,
      promotions,
      featured,
      error: null,
      categoryMissing: false,
    };
  } catch (err) {
    const [categories, status, banners, promotions, featured] =
      await Promise.all([
        categoriesPromise,
        statusPromise,
        bannersPromise,
        promotionsPromise,
        featuredPromise,
      ]);
    if (err instanceof ApiError && isCategoryMissing(err)) {
      return {
        data: null,
        categories,
        status,
        banners,
        promotions,
        featured,
        error: null,
        categoryMissing: true,
      };
    }
    const message =
      err instanceof ApiError && err.status < 500
        ? err.message
        : "No fue posible conectar con el catálogo en este momento.";
    return {
      data: null,
      categories,
      status,
      banners,
      promotions,
      featured,
      error: message,
      categoryMissing: false,
    };
  }
}

/** Un 400 con errors.category significa que el slug de la URL no existe (por ejemplo, un enlace viejo). */
export function isCategoryMissing(err: unknown): boolean {
  return (
    err instanceof ApiError &&
    err.status === 400 &&
    Boolean(err.errors && "category" in err.errors)
  );
}
