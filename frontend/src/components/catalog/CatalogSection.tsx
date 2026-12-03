"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { ProductImageDialog } from "@/components/admin/ProductImageDialog";
import { SlidersHorizontal, Star } from "@/components/ui/Icons";
import { PRODUCT_IMAGES_PERMISSION } from "@/lib/admin-images";
import { ApiError } from "@/lib/api";
import {
  getCatalogStatus,
  getCategories,
  getProducts,
  isCategoryMissing,
} from "@/lib/catalog";
import {
  buildCatalogSearchParams,
  countActiveFilters,
  DEFAULT_FILTERS,
  filtersToQueryParams,
  hasEffectiveSearch,
  parseCatalogSearchParams,
  sanitizeQuery,
  type AvailabilityFilter,
  type CatalogFilters,
  type CatalogSortOption,
} from "@/lib/catalog-url";
import { useStore } from "@/lib/store";
import type {
  PagedResult,
  PublicCatalogStatus,
  PublicCategory,
  PublicFeaturedProduct,
  PublicProduct,
  PublicSiteContent,
} from "@/types";
import { CatalogFreshnessNotice } from "./CatalogFreshnessNotice";
import {
  CatalogEmptyState,
  CatalogErrorState,
  CatalogLoadingSkeleton,
} from "./CatalogStates";
import { FilterSidebar } from "./FilterSidebar";
import { HeroBanner } from "./HeroBanner";
import { Pagination } from "./Pagination";
import { ProductCard } from "./ProductCard";

/** Espera tras la última tecla antes de consultar la API. */
const SEARCH_DEBOUNCE_MS = 300;

const SORT_OPTIONS: { value: CatalogSortOption; label: string }[] = [
  { value: "name-asc", label: "Nombre A–Z" },
  { value: "name-desc", label: "Nombre Z–A" },
  { value: "price-asc", label: "Precio: menor a mayor" },
  { value: "price-desc", label: "Precio: mayor a menor" },
];

const CATALOG_PATHS = new Set(["/", "/catalogo"]);

export interface CatalogSectionProps {
  /** Página inicial obtenida en el servidor desde GET /api/products (ya con los filtros de la URL). */
  initialData: PagedResult<PublicProduct> | null;
  /** Categorías obtenidas en el servidor desde GET /api/categories. */
  initialCategories?: PublicCategory[];
  /** Estado de sincronización obtenido en el servidor desde GET /api/catalog/status (US-12). */
  initialStatus?: PublicCatalogStatus | null;
  /** Banners públicos activos cargados en el servidor (US-18). */
  initialBanners?: PublicSiteContent[];
  /** Promociones públicas activas cargadas en el servidor (US-18). */
  initialPromotions?: PublicSiteContent[];
  /** Productos destacados activos cargados en el servidor (US-18). */
  initialFeatured?: PublicFeaturedProduct[];
  /** Mensaje de error inicial si falló la carga SSR (no rompe la página). */
  initialError?: string | null;
  /** La URL trae un slug de categoría que ya no existe (la API respondió 400). */
  initialCategoryMissing?: boolean;
  /** Filtros leídos de la URL en el servidor. */
  initialFilters?: CatalogFilters;
}

/** Orden que aplica la API cuando la URL no trae `orden`. */
function defaultSort(filters: CatalogFilters): CatalogSortOption {
  return hasEffectiveSearch(filters.q) ? "relevance" : "name-asc";
}

/**
 * Vista principal del catálogo público conectada a GET /api/products y GET /api/categories.
 * La búsqueda, la categoría, la disponibilidad, el orden y la página se aplican en la API (nunca en el navegador)
 * y viven en la URL, de modo que recargar, compartir el enlace y el botón Atrás conservan el estado.
 */
export function CatalogSection({
  initialData,
  initialCategories = [],
  initialStatus = null,
  initialBanners = [],
  initialPromotions = [],
  initialFeatured = [],
  initialError = null,
  initialCategoryMissing = false,
  initialFilters = DEFAULT_FILTERS,
}: CatalogSectionProps) {
  const {
    user,
    isFavorite,
    toggleFavorite,
    requireLogin,
    query,
    setQuery,
  } = useStore();

  const [filters, setFilters] = useState<CatalogFilters>(initialFilters);
  const [data, setData] = useState<PagedResult<PublicProduct> | null>(
    initialData
  );
  const [categories, setCategories] =
    useState<PublicCategory[]>(initialCategories);
  const [catalogStatus, setCatalogStatus] =
    useState<PublicCatalogStatus | null>(initialStatus);
  const [categoryMissing, setCategoryMissing] = useState(
    initialCategoryMissing
  );
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [loading, setLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(initialError);
  const [reloadNonce, setReloadNonce] = useState(0);
  const [editingImage, setEditingImage] = useState<PublicProduct | null>(null);

  // Solo cambia la interfaz: la autorización real la hace el backend en cada solicitud.
  const canManageImages = Boolean(
    user?.permissions.includes(PRODUCT_IMAGES_PERMISSION)
  );

  /** Refleja en la tarjeta la imagen nueva sin volver a pedir la página. */
  const applyImageChange = useCallback(
    (productId: string, imageUrl: string | null, imageAlt: string | null) => {
      setData((prev) =>
        prev
          ? {
            ...prev,
            items: prev.items.map((p) =>
              p.id === productId ? { ...p, imageUrl, imageAlt } : p
            ),
          }
          : prev
      );
    },
    []
  );

  const requestKey = useMemo(
    () => JSON.stringify(filtersToQueryParams(filters)),
    [filters]
  );

  // Clave de la consulta que originó lo que se muestra: evita volver a pedir lo que el servidor ya trajo.
  const loadedKeyRef = useRef<string | null>(
    initialData || initialCategoryMissing ? requestKey : null
  );
  const abortRef = useRef<AbortController | null>(null);
  const filtersRef = useRef(filters);
  const sectionRef = useRef<HTMLElement | null>(null);

  useEffect(() => {
    filtersRef.current = filters;
  }, [filters]);

  useEffect(() => {
    return () => abortRef.current?.abort();
  }, []);

  const closeDrawer = useCallback(() => setDrawerOpen(false), []);

  /** Aplica los filtros y actualiza la URL: push crea una entrada de historial; replace, no. */
  const commit = useCallback(
    (next: CatalogFilters, mode: "push" | "replace") => {
      setFilters(next);
      const qs = buildCatalogSearchParams(next).toString();
      const url = `${window.location.pathname}${qs ? `?${qs}` : ""}`;
      const current = `${window.location.pathname}${window.location.search}`;
      if (url === current) return;
      if (mode === "push") {
        window.history.pushState(null, "", url);
      } else {
        window.history.replaceState(null, "", url);
      }
    },
    []
  );

  // La URL manda: al abrir la página, el buscador del encabezado muestra la búsqueda de la URL.
  useEffect(() => {
    setQuery(initialFilters.q);
    // Solo al montar: después, el buscador manda y la URL se actualiza con el debounce.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Categorías de respaldo si la carga del servidor no las trajo.
  useEffect(() => {
    if (initialCategories.length > 0) return;
    const controller = new AbortController();
    getCategories({ signal: controller.signal })
      .then(setCategories)
      .catch(() => undefined);
    return () => controller.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Estado de sincronización de respaldo si el servidor no pudo traerlo, y refresco periódico cada 5 min.
  useEffect(() => {
    let activeController: AbortController | null = null;

    const refreshStatus = () => {
      activeController?.abort();
      const controller = new AbortController();
      activeController = controller;
      getCatalogStatus({ signal: controller.signal })
        .then(setCatalogStatus)
        .catch(() => undefined);
    };

    if (!initialStatus) {
      refreshStatus();
    }

    const interval = setInterval(refreshStatus, 5 * 60_000);
    return () => {
      clearInterval(interval);
      activeController?.abort();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Una única consulta a la API cada vez que cambia algo; la anterior se cancela.
  useEffect(() => {
    if (loadedKeyRef.current === requestKey) return;

    abortRef.current?.abort();
    const controller = new AbortController();
    abortRef.current = controller;

    setLoading(true);
    setError(null);
    setCategoryMissing(false);

    getCatalogStatus({ signal: controller.signal })
      .then(setCatalogStatus)
      .catch(() => undefined);

    getProducts(JSON.parse(requestKey), { signal: controller.signal })
      .then((result) => {
        loadedKeyRef.current = requestKey;
        setData(result);

        // Una página mayor que la última (por ejemplo ?pagina=999) pasa a la última página.
        const lastPage = Math.max(1, Math.ceil(result.totalCount / result.pageSize));
        const current = filtersRef.current;
        if (result.totalCount > 0 && current.page > lastPage) {
          commit({ ...current, page: lastPage }, "replace");
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        if (isCategoryMissing(err)) {
          loadedKeyRef.current = requestKey;
          setData(null);
          setCategoryMissing(true);
          return;
        }
        setError(
          err instanceof ApiError && err.status < 500
            ? err.message
            : "No pudimos cargar los productos en este momento. Verifica tu conexión o intenta de nuevo."
        );
      })
      .finally(() => {
        if (abortRef.current === controller) setLoading(false);
      });
  }, [requestKey, reloadNonce, commit]);

  // Búsqueda con debounce: escribe `q` en la URL (sin crear entradas de historial) y vuelve a la página 1.
  useEffect(() => {
    const q = sanitizeQuery(query);
    if (q === filtersRef.current.q) return;

    const timer = setTimeout(() => {
      const current = filtersRef.current;
      if (q === current.q) return;
      commit(
        {
          ...current,
          q,
          page: 1,
          sort:
            current.sort === "relevance" && !hasEffectiveSearch(q)
              ? null
              : current.sort,
        },
        "replace"
      );
    }, SEARCH_DEBOUNCE_MS);

    return () => clearTimeout(timer);
  }, [query, commit]);

  // Botón Atrás / Adelante: los filtros se leen de la URL.
  useEffect(() => {
    const onPopState = () => {
      const path = window.location.pathname.replace(/(.)\/$/, "$1");
      if (!CATALOG_PATHS.has(path)) return;
      const next = parseCatalogSearchParams(
        new URLSearchParams(window.location.search)
      );
      setFilters(next);
      setQuery(next.q);
    };
    window.addEventListener("popstate", onPopState);
    return () => window.removeEventListener("popstate", onPopState);
  }, [setQuery]);

  const scrollToTop = () =>
    sectionRef.current?.scrollIntoView({ behavior: "smooth", block: "start" });

  const handleCategoryChange = (slug: string | null) =>
    commit({ ...filters, category: slug, page: 1 }, "push");

  const handleAvailabilityChange = (availability: AvailabilityFilter) =>
    commit({ ...filters, availability, page: 1 }, "push");

  const handleSortChange = (option: CatalogSortOption) =>
    commit(
      {
        ...filters,
        sort: option === defaultSort(filters) ? null : option,
        page: 1,
      },
      "push"
    );

  const handlePageChange = (page: number) => {
    commit({ ...filters, page }, "push");
    scrollToTop();
  };

  const resetFilters = () =>
    commit({ ...filters, category: null, availability: "all", page: 1 }, "push");

  const resetAll = () => {
    setQuery("");
    commit(DEFAULT_FILTERS, "push");
  };

  const items = data?.items ?? [];
  const totalCount = data?.totalCount ?? 0;

  const searching = hasEffectiveSearch(filters.q);
  const activeFilters = countActiveFilters(filters);
  const hasAnyFilterOrQuery = searching || activeFilters > 0;

  const selectedCategoryName = useMemo(
    () => categories.find((c) => c.slug === filters.category)?.name ?? null,
    [categories, filters.category]
  );

  const sortOptions = searching
    ? [{ value: "relevance" as const, label: "Más relevantes" }, ...SORT_OPTIONS]
    : SORT_OPTIONS;

  const onHeart = (product: PublicProduct) =>
    user
      ? toggleFavorite(product.id, product)
      : requireLogin(
        "/catalogo",
        "Inicia sesión para guardar productos en tus favoritos."
      );

  const showShowcaseSections = !hasAnyFilterOrQuery && filters.page === 1;

  return (
    <main className="mx-auto max-w-7xl px-4 pt-5 pb-20 sm:px-6 sm:pt-6 lg:px-8">
      <HeroBanner initialBanners={initialBanners} />

      {showShowcaseSections && initialPromotions.length > 0 && (
        <section
          aria-labelledby="promotions-title"
          className="mt-8"
        >
          <div className="mb-3 flex items-center justify-between">
            <h2
              id="promotions-title"
              className="text-lg font-extrabold tracking-tight text-ink sm:text-xl"
            >
              Promociones activas
            </h2>
          </div>
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {initialPromotions.map((promo) => (
              <article
                key={promo.id}
                className="flex flex-col justify-between overflow-hidden rounded-2xl border border-line bg-surface p-4 shadow-sm"
              >
                <div>
                  {promo.imageUrl && (
                    <div className="mb-3 aspect-[16/9] overflow-hidden rounded-xl bg-surface-soft">
                      {/* eslint-disable-next-line @next/next/no-img-element */}
                      <img
                        src={promo.imageUrl}
                        alt={promo.title}
                        className="h-full w-full object-cover"
                      />
                    </div>
                  )}
                  <span className="inline-flex rounded-full bg-brand-50 px-2.5 py-0.5 text-[11px] font-bold uppercase tracking-wide text-brand-deep">
                    {promo.ctaText?.trim() || "Promoción"}
                  </span>
                  <h3 className="mt-2 text-base font-bold text-ink">
                    {promo.title}
                  </h3>
                  {promo.body && (
                    <p className="mt-1 line-clamp-3 text-sm text-ink-soft">
                      {promo.body}
                    </p>
                  )}
                </div>
              </article>
            ))}
          </div>
        </section>
      )}

      {showShowcaseSections && initialFeatured.length > 0 && (
        <section
          aria-labelledby="featured-title"
          className="mt-8"
        >
          <div className="mb-4 flex items-center gap-2">
            <span className="inline-flex size-7 items-center justify-center rounded-lg bg-brand-50 text-brand-deep">
              <Star className="size-4" />
            </span>
            <h2
              id="featured-title"
              className="text-lg font-extrabold tracking-tight text-ink sm:text-xl"
            >
              Productos destacados
            </h2>
          </div>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            {initialFeatured.map((entry) => (
              <ProductCard
                key={entry.product.id}
                product={entry.product}
                favorite={isFavorite(entry.product.id)}
                onToggleFavorite={() => onHeart(entry.product)}
              />
            ))}
          </div>
        </section>
      )}

      <div
        id="catalogo-productos"
        className="mt-8 lg:mt-10 lg:grid lg:grid-cols-[240px_1fr] lg:gap-8"
      >
        <FilterSidebar
          categories={categories}
          selectedSlug={filters.category}
          onSelect={handleCategoryChange}
          availability={filters.availability}
          onAvailabilityChange={handleAvailabilityChange}
          onReset={resetFilters}
          open={drawerOpen}
          onClose={closeDrawer}
        />

        <section
          ref={sectionRef}
          aria-labelledby="grid-title"
          className="min-w-0"
        >
          <div className="flex flex-wrap items-end justify-between gap-3 border-b border-line pb-4">
            <div className="min-w-0">
              <h2
                id="grid-title"
                className="truncate text-2xl font-extrabold tracking-tight text-ink"
              >
                {searching
                  ? `Resultados para “${filters.q}”`
                  : (selectedCategoryName ?? "Todos los productos")}
              </h2>
              {/* Sin la cantidad de productos: el cliente no la necesita (docs/business-rules.md, sección 7). */}
              {(loading || error || categoryMissing) && (
                <p className="mt-1 text-sm text-muted">
                  {loading
                    ? "Consultando catálogo..."
                    : error
                      ? "No fue posible obtener el catálogo."
                      : "Categoría no disponible."}
                </p>
              )}
            </div>

            <div className="flex w-full flex-wrap items-center gap-2 sm:w-auto">
              <button
                type="button"
                onClick={() => setDrawerOpen(true)}
                aria-controls="filtros"
                aria-expanded={drawerOpen}
                className="inline-flex h-10 items-center gap-2 rounded-xl border border-line bg-white px-3.5 text-sm font-semibold text-ink hover:border-brand focus-visible:outline-2 focus-visible:outline-brand lg:hidden"
              >
                <SlidersHorizontal className="size-4" />
                Filtros
                {activeFilters > 0 && (
                  <span className="grid size-5 place-items-center rounded-full bg-brand text-[11px] font-bold text-white">
                    {activeFilters}
                  </span>
                )}
              </button>

              <label className="ml-auto flex items-center gap-2 text-sm text-muted">
                <span className="hidden sm:inline">Ordenar por</span>
                <select
                  value={filters.sort ?? defaultSort(filters)}
                  onChange={(e) =>
                    handleSortChange(e.target.value as CatalogSortOption)
                  }
                  aria-label="Ordenar productos por"
                  disabled={loading}
                  className="h-10 rounded-xl border border-line bg-white px-3 text-sm font-semibold text-ink outline-none focus:border-brand focus:ring-2 focus:ring-brand/30 disabled:opacity-50"
                >
                  {sortOptions.map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </select>
              </label>
            </div>
          </div>

          <CatalogFreshnessNotice status={catalogStatus} />

          {loading ? (
            <CatalogLoadingSkeleton count={8} />
          ) : categoryMissing ? (
            <CatalogEmptyState
              hasActiveFilters
              title="Esa categoría ya no existe"
              description="El enlace usa una categoría que ya no está disponible. Limpia los filtros para ver todo el catálogo."
              onResetFilters={resetAll}
            />
          ) : error ? (
            <CatalogErrorState
              message={error}
              onRetry={() => {
                loadedKeyRef.current = null;
                setReloadNonce((n) => n + 1);
              }}
            />
          ) : items.length > 0 ? (
            <>
              <div className="mt-6 grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
                {items.map((product, index) => (
                  <ProductCard
                    key={product.id}
                    product={product}
                    eager={index < 4}
                    favorite={Boolean(user && isFavorite(product.id))}
                    onToggleFavorite={() => onHeart(product)}
                    onEditImage={
                      canManageImages
                        ? () => setEditingImage(product)
                        : undefined
                    }
                    sizes="(min-width: 1280px) 22vw, (min-width: 1024px) 30vw, (min-width: 640px) 50vw, 100vw"
                  />
                ))}
              </div>

              <Pagination
                page={data?.page ?? filters.page}
                pageSize={data?.pageSize ?? 24}
                totalCount={totalCount}
                disabled={loading}
                onPageChange={handlePageChange}
              />
            </>
          ) : (
            <CatalogEmptyState
              hasActiveFilters={hasAnyFilterOrQuery}
              onResetFilters={resetAll}
            />
          )}
        </section>
      </div>

      {editingImage && (
        <ProductImageDialog
          product={{
            id: editingImage.id,
            name: editingImage.name,
            imageUrl: editingImage.imageUrl,
            imageAlt: editingImage.imageAlt,
            categoryName: editingImage.category.name,
          }}
          onClose={() => setEditingImage(null)}
          onChanged={(imageUrl, imageAlt) =>
            applyImageChange(editingImage.id, imageUrl, imageAlt)
          }
        />
      )}
    </main>
  );
}
