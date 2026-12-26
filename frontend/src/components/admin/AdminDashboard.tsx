"use client";

import { useCallback, useEffect, useState, type ReactNode } from "react";
import Link from "next/link";
import {
  AlertTriangle,
  Clock,
  ExternalLink,
  ImageIcon,
  LogOut,
  Package,
  RefreshCw,
  X,
} from "@/components/ui/Icons";
import { Logo } from "@/components/ui/Logo";
import {
  getAdminCatalogSummary,
  getAdminCategories,
  getAdminProductById,
  getAdminProducts,
  verifyAdminAccess,
} from "@/lib/admin-catalog";
import { PRODUCT_IMAGES_PERMISSION } from "@/lib/admin-images";
import { FEATURED_PRODUCTS_PERMISSION } from "@/lib/featured";
import { SITE_CONTENT_PERMISSION } from "@/lib/site-content";
import { ApiError } from "@/lib/api";
import { useStore } from "@/lib/store";
import type {
  AdminCatalogSummary,
  AdminCategory,
  AdminProduct,
  PagedResult,
} from "@/types";
import {
  AdminFeedbackBanner,
  type AdminFeedback,
} from "./AdminFeedbackBanner";
import {
  AdminCard,
  AdminRestrictedView,
  AdminStat,
} from "./AdminPrimitives";
import {
  AdminProductFilters,
  DEFAULT_ADMIN_FILTER_STATE,
  type AdminInventoryFilterState,
} from "./AdminProductFilters";
import {
  AdminProductInspector,
  type AdminProductFeaturedControls,
} from "./AdminProductInspector";
import { useAdminFeaturedProducts } from "./useAdminFeaturedProducts";
import { AdminProductsTable } from "./AdminProductsTable";
import { AdminSiteContentSection } from "./AdminSiteContentSection";
import { ProductImageDialog } from "./ProductImageDialog";

type AdminSectionId = "products" | "content";

const NAV_ITEMS: {
  id: AdminSectionId;
  label: string;
  icon: ReactNode;
  permission?: string;
}[] = [
    {
      id: "products",
      label: "Productos e imágenes",
      icon: <Package className="size-[18px]" />,
    },
    {
      id: "content",
      label: "Banners y anuncios",
      icon: <ImageIcon className="size-[18px]" />,
      permission: SITE_CONTENT_PERMISSION,
    },
  ];

const ADMIN_PAGE_SIZE = 10;

const syncDateFormatter = new Intl.DateTimeFormat("es-HN", {
  dateStyle: "medium",
  timeStyle: "short",
  timeZone: "America/Tegucigalpa",
});

function formatSyncDate(isoUtc: string | null): string {
  if (!isoUtc) return "Sin sincronización registrada";
  const parsed = new Date(isoUtc);
  if (Number.isNaN(parsed.getTime())) return "Sin sincronización registrada";
  return syncDateFormatter.format(parsed);
}

interface AccessVerification {
  userId: string;
  granted: boolean;
  permissions: string[];
  error: string | null;
}

/**
 * Consola administrativa protegida adaptada del diseño de Figma (`src/components/AdminDashboard.tsx`).
 * Verifica el rol `Admin` tanto en el contexto de sesión como contra `GET /api/admin/access` en PostgreSQL.
 */
export function AdminDashboard() {
  const { authLoading, user, requireLogin, logout, reloadBanners } = useStore();
  const [section, setSection] = useState<AdminSectionId>("products");
  const [accessState, setAccessState] = useState<AccessVerification | null>(
    null
  );
  const [summary, setSummary] = useState<AdminCatalogSummary | null>(null);
  const [summaryError, setSummaryError] = useState<string | null>(null);
  const [categories, setCategories] = useState<AdminCategory[]>([]);
  const [filters, setFilters] = useState<AdminInventoryFilterState>(
    DEFAULT_ADMIN_FILTER_STATE
  );
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [page, setPage] = useState(1);
  const [productsData, setProductsData] =
    useState<PagedResult<AdminProduct> | null>(null);
  const [productsLoading, setProductsLoading] = useState(false);
  const [productsError, setProductsError] = useState<string | null>(null);
  const [selectedProduct, setSelectedProduct] = useState<AdminProduct | null>(
    null
  );
  const [detailLoading, setDetailLoading] = useState(false);
  const [imageTarget, setImageTarget] = useState<AdminProduct | null>(null);
  const [feedback, setFeedback] = useState<AdminFeedback | null>(null);
  const [refreshNonce, setRefreshNonce] = useState(0);
  const [featuredVersion, setFeaturedVersion] = useState(0);

  const userId = user?.id ?? null;
  const isCandidateAdmin = Boolean(user?.isAdmin);

  // Verifica el acceso administrativo real en el backend cada vez que cambia el usuario activo.
  useEffect(() => {
    if (!userId || !isCandidateAdmin) return;

    const controller = new AbortController();
    verifyAdminAccess({ signal: controller.signal })
      .then((verified) => {
        if (!controller.signal.aborted) {
          setAccessState({
            userId,
            granted: true,
            permissions: verified.permissions ?? [],
            error: null,
          });
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        if (err instanceof ApiError && (err.status === 401 || err.status === 403)) {
          setAccessState({
            userId,
            granted: false,
            permissions: [],
            error: null,
          });
          return;
        }
        setAccessState({
          userId,
          granted: false,
          permissions: [],
          error:
            err instanceof ApiError
              ? err.message
              : "No fue posible verificar tus permisos administrativos.",
        });
      });

    return () => controller.abort();
  }, [userId, isCandidateAdmin, refreshNonce]);

  const accessVerifiedForCurrentUser =
    Boolean(userId) && accessState?.userId === userId;
  const isCheckingAccess =
    authLoading || (isCandidateAdmin && !accessVerifiedForCurrentUser);
  const isAuthorizedAdmin =
    isCandidateAdmin &&
    accessVerifiedForCurrentUser &&
    accessState?.granted === true;
  const canManageImages =
    isAuthorizedAdmin &&
    (accessState?.permissions.includes(PRODUCT_IMAGES_PERMISSION) ?? false);
  const canManageFeatured =
    isAuthorizedAdmin &&
    (accessState?.permissions.includes(FEATURED_PRODUCTS_PERMISSION) ?? false);

  // Destacados (US-18) se administran dentro de «Productos e imágenes»: la ficha permite destacar,
  // ordenar, ocultar o quitar, y el filtro «Destacados» del inventario muestra cuántos hay.
  const featured = useAdminFeaturedProducts({
    enabled: canManageFeatured,
    refreshKey: refreshNonce,
    onFeedback: setFeedback,
    onChanged: () => setFeaturedVersion((n) => n + 1),
  });

  // Carga el resumen real y las categorías con conteos una vez confirmada la autorización administrativa.
  useEffect(() => {
    if (!isAuthorizedAdmin) return;

    const controller = new AbortController();
    Promise.all([
      getAdminCatalogSummary({ signal: controller.signal }),
      getAdminCategories({ signal: controller.signal }),
    ])
      .then(([summaryData, categoryList]) => {
        if (!controller.signal.aborted) {
          setSummary(summaryData);
          setCategories(categoryList);
          setSummaryError(null);
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        setSummaryError(
          err instanceof ApiError
            ? err.message
            : "No fue posible obtener las métricas del inventario."
        );
      });

    return () => controller.abort();
  }, [isAuthorizedAdmin, refreshNonce]);

  // Debounce de búsqueda por nombre, descripción Aspel o código CVE_ART.
  useEffect(() => {
    const timer = setTimeout(() => {
      setDebouncedSearch(filters.search);
    }, 250);
    return () => clearTimeout(timer);
  }, [filters.search]);

  // Con el filtro de destacados activo, la lista cambia al agregar, quitar u ordenar destacados.
  const featuredListVersion = filters.featuredOnly ? featuredVersion : 0;

  // Consulta paginada real del inventario administrativo ante cambios de filtros, página o recarga.
  useEffect(() => {
    if (!isAuthorizedAdmin) return;

    const controller = new AbortController();
    const hasImage =
      filters.imageFilter === "with-image"
        ? true
        : filters.imageFilter === "without-image"
          ? false
          : undefined;

    getAdminProducts(
      {
        page,
        pageSize: ADMIN_PAGE_SIZE,
        search: debouncedSearch,
        category: filters.category || undefined,
        visibility: filters.visibility,
        hasImage,
        featured: filters.featuredOnly ? true : undefined,
        sort: filters.sort === "default" ? undefined : filters.sort,
      },
      { signal: controller.signal }
    )
      .then((result) => {
        if (!controller.signal.aborted) {
          setProductsData(result);
          setProductsError(null);
          setProductsLoading(false);
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        setProductsError(
          err instanceof ApiError
            ? err.message
            : "No fue posible consultar los productos del inventario."
        );
        setProductsLoading(false);
      });

    return () => controller.abort();
  }, [
    isAuthorizedAdmin,
    page,
    debouncedSearch,
    filters.category,
    filters.visibility,
    filters.imageFilter,
    filters.sort,
    filters.featuredOnly,
    featuredListVersion,
    refreshNonce,
  ]);

  const handleFiltersChange = useCallback(
    (next: AdminInventoryFilterState) => {
      setFilters(next);
      setPage(1);
      setProductsLoading(true);
    },
    []
  );

  const handleResetFilters = useCallback(() => {
    setFilters(DEFAULT_ADMIN_FILTER_STATE);
    setDebouncedSearch("");
    setPage(1);
    setProductsLoading(true);
  }, []);

  const handlePageChange = useCallback((nextPage: number) => {
    setPage(nextPage);
    setProductsLoading(true);
  }, []);

  const handleRefresh = useCallback(() => {
    setProductsLoading(true);
    setRefreshNonce((n) => n + 1);
  }, []);

  const handleSelectProduct = useCallback((product: AdminProduct) => {
    setSelectedProduct(product);
    setDetailLoading(true);
    getAdminProductById(product.id)
      .then((fresh) => {
        setSelectedProduct((current) =>
          current?.id === fresh.id ? fresh : current
        );
      })
      .catch(() => undefined)
      .finally(() => {
        setDetailLoading(false);
      });
  }, []);

  const handleOpenImageDialog = useCallback((product: AdminProduct) => {
    setSelectedProduct(product);
    setImageTarget(product);
  }, []);

  const handleImageChanged = useCallback(
    (nextImageUrl: string | null) => {
      if (!imageTarget) return;
      const targetId = imageTarget.id;
      const targetLabel =
        imageTarget.displayName || imageTarget.description || imageTarget.code;

      setFeedback({
        kind: "success",
        title: nextImageUrl
          ? "Imagen actualizada correctamente"
          : "Imagen eliminada",
        detail: nextImageUrl
          ? `Se guardó la fotografía de "${targetLabel}" y ya refleja en el catálogo.`
          : `"${targetLabel}" volvió a usar la imagen genérica del catálogo.`,
      });

      setProductsLoading(true);
      setRefreshNonce((n) => n + 1);

      getAdminProductById(targetId)
        .then((fresh) => {
          setSelectedProduct((current) =>
            current?.id === fresh.id ? fresh : current
          );
        })
        .catch(() => {
          setFeedback({
            kind: "error",
            title: "No se pudo recargar la ficha del producto",
            detail: "La imagen se guardó, pero ocurrió un problema al refrescar el detalle.",
          });
        });
    },
    [imageTarget]
  );

  if (isCheckingAccess) {
    return (
      <div
        className="flex min-h-dvh items-center justify-center bg-panel text-sm font-medium text-white/70"
        aria-busy="true"
      >
        Verificando permisos de administrador...
      </div>
    );
  }

  if (!user || !isAuthorizedAdmin) {
    if (accessState?.error) {
      return (
        <main className="flex min-h-dvh flex-col items-center justify-center bg-panel px-4 text-center text-white">
          <Logo className="h-14" eager />
          <div className="mt-8 grid size-14 place-items-center rounded-full bg-red-500/15 text-red-400">
            <AlertTriangle className="size-6" />
          </div>
          <h1 className="mt-5 text-2xl font-extrabold tracking-tight">
            Error al verificar acceso
          </h1>
          <p className="mt-2 max-w-sm text-sm text-white/65">
            {accessState.error}
          </p>
          <div className="mt-6 flex flex-wrap justify-center gap-3">
            <button
              type="button"
              onClick={handleRefresh}
              className="inline-flex items-center gap-2 rounded-full bg-brand px-6 py-3 text-sm font-bold text-white transition hover:bg-brand-dark"
            >
              <RefreshCw className="size-4" />
              Reintentar
            </button>
            <Link
              href="/"
              className="rounded-full px-6 py-3 text-sm font-semibold text-white/70 ring-1 ring-white/20 hover:text-white"
            >
              Volver a la tienda
            </Link>
          </div>
        </main>
      );
    }

    return (
      <AdminRestrictedView
        hasSession={Boolean(user)}
        onLoginAsAdmin={() =>
          requireLogin(
            "/admin",
            "Inicia sesión con una cuenta de administrador para ingresar al panel."
          )
        }
        onLogoutAndSwitch={() => {
          void logout().then(() =>
            requireLogin(
              "/admin",
              "Inicia sesión con una cuenta de administrador."
            )
          );
        }}
      />
    );
  }

  const visibleNavItems = NAV_ITEMS.filter(
    (item) =>
      !item.permission ||
      (accessState?.permissions.includes(item.permission) ?? false)
  );
  const inspectorFeatured: AdminProductFeaturedControls | undefined =
    canManageFeatured &&
    selectedProduct &&
    !featured.loading &&
    !featured.loadError
      ? {
          entry: featured.find(selectedProduct.id),
          activeCount: featured.activeCount,
          busy: featured.busyId === selectedProduct.id,
          onAdd: (product) => void featured.add(product),
          onRemove: (entry) => void featured.remove(entry),
          onSetActive: (entry, next) => void featured.setActive(entry, next),
          onMove: (entry, direction) =>
            void featured.move(entry.productId, direction),
        }
      : undefined;
  const currentNav =
    visibleNavItems.find((item) => item.id === section) ?? visibleNavItems[0];

  return (
    <div className="admin-panel min-h-dvh bg-canvas lg:grid lg:grid-cols-[264px_1fr]">
      <aside className="flex flex-col bg-panel text-white lg:sticky lg:top-0 lg:h-dvh">
        <div className="flex items-center gap-3 px-5 py-4 lg:py-5">
          <Logo className="h-9" eager />
          <div className="leading-tight">
            <p className="text-sm font-bold">Mini Super Nette&apos;s</p>
            <p className="text-xs text-white/50">Consola de administración</p>
          </div>
          <Link
            href="/catalogo"
            aria-label="Ver tienda pública"
            className="ml-auto grid size-10 place-items-center rounded-lg text-white/60 transition hover:bg-white/10 hover:text-white lg:hidden"
          >
            <ExternalLink className="size-[18px]" />
          </Link>
        </div>

        <nav
          aria-label="Secciones administrativas"
          className="flex gap-1 overflow-x-auto px-3 pb-3 lg:mt-4 lg:flex-col lg:pb-0"
        >
          <p className="hidden px-3 pb-2 text-[11px] font-bold tracking-[0.14em] text-white/35 uppercase lg:block">
            Catálogo
          </p>
          {visibleNavItems.map((item) => {
            const active = section === item.id;
            return (
              <button
                key={item.id}
                type="button"
                onClick={() => setSection(item.id)}
                aria-current={active ? "page" : undefined}
                className={`relative flex shrink-0 items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-semibold transition ${active
                  ? "bg-white/10 text-white"
                  : "text-white/60 hover:bg-white/5 hover:text-white"
                  }`}
              >
                {active && (
                  <span className="absolute top-2 bottom-2 left-0 hidden w-1 rounded-r bg-brand lg:block" />
                )}
                <span className={active ? "text-brand" : ""}>{item.icon}</span>
                {item.label}
              </button>
            );
          })}
        </nav>

        <div className="mt-auto hidden space-y-1 border-t border-white/10 p-3 lg:block">
          <Link
            href="/catalogo"
            className="flex w-full items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-semibold text-white/60 transition hover:bg-white/5 hover:text-white"
          >
            <ExternalLink className="size-[18px]" />
            Ver tienda pública
          </Link>
          <div className="flex items-center gap-3 rounded-xl px-3 py-2.5">
            <span className="grid size-9 shrink-0 place-items-center rounded-full bg-brand text-sm font-bold text-white">
              {user.name.charAt(0).toUpperCase()}
            </span>
            <div className="min-w-0 flex-1">
              <p className="truncate text-sm font-semibold">{user.name}</p>
              <p className="truncate text-xs text-white/45">{user.email}</p>
            </div>
            <button
              type="button"
              onClick={() => void logout()}
              aria-label="Cerrar sesión"
              className="grid size-8 shrink-0 place-items-center rounded-lg text-white/50 transition hover:bg-white/10 hover:text-white"
            >
              <LogOut className="size-4" />
            </button>
          </div>
        </div>
      </aside>

      <main className="min-w-0 px-4 py-8 sm:px-8 lg:px-10 lg:py-10">
        <div className="mx-auto max-w-6xl">
          <div className="flex flex-wrap items-start justify-between gap-4">
            <div>
              <p className="text-sm font-medium text-muted">
                Administración <span className="mx-1.5 text-line">/</span>
                <span className="text-ink-soft">{currentNav.label}</span>
              </p>
              <h1 className="mt-2 text-2xl font-extrabold tracking-tight text-ink sm:text-3xl">
                Gestión de productos e imágenes
              </h1>
              <p className="mt-1.5 text-sm text-muted">
                Consulta códigos y existencias internas de Aspel SAE, asigna o
                reemplaza las fotografías del catálogo y elige los productos
                destacados de la tienda.
              </p>
            </div>

            <button
              type="button"
              onClick={handleRefresh}
              className="inline-flex h-10 items-center gap-2 rounded-xl border border-line bg-white px-3.5 text-sm font-semibold text-ink transition hover:border-brand focus-visible:outline-2 focus-visible:outline-brand"
            >
              <RefreshCw className="size-4 text-brand-dark" />
              Actualizar datos
            </button>
          </div>

          {feedback && (
            <AdminFeedbackBanner
              feedback={feedback}
              onDismiss={() => setFeedback(null)}
            />
          )}

          {summaryError && (
            <div
              role="alert"
              className="mt-6 flex items-center gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
            >
              <AlertTriangle className="size-4 shrink-0" />
              <span>{summaryError}</span>
            </div>
          )}

          {summary && (
            <>
              <div className="mt-6 flex flex-wrap items-center gap-2 text-xs text-muted">
                <Clock className="size-3.5 text-brand-dark" />
                <span>
                  Última sincronización exitosa:{" "}
                  <strong className="font-semibold text-ink-soft">
                    {formatSyncDate(summary.lastSyncedAt)}
                  </strong>
                </span>
                {summary.isSyncStale && (
                  <span className="rounded-full bg-accent-50 px-2.5 py-0.5 font-semibold text-accent-dark">
                    Datos desactualizados
                  </span>
                )}
              </div>

              <div className="mt-4 grid grid-cols-2 gap-4 lg:grid-cols-4">
                <AdminStat
                  label="Visibles en catálogo"
                  value={summary.visibleProducts}
                  total={summary.totalProducts}
                  tone="brand"
                />
                <AdminStat
                  label="Con imagen asignada"
                  value={summary.productsWithImage}
                  total={summary.totalProducts}
                  tone="accent"
                />
                <AdminStat
                  label="Ocultos al público"
                  value={summary.hiddenProducts}
                />
                <AdminStat
                  label="Agotados visibles"
                  value={summary.outOfStockVisibleProducts}
                />
              </div>
            </>
          )}

          {section === "content" ? (
            <div className="mt-8">
              <AdminSiteContentSection
                onFeedback={setFeedback}
                onContentChanged={() => void reloadBanners()}
              />
            </div>
          ) : (
            <div className="mt-8 grid gap-6 xl:grid-cols-[minmax(0,1fr)_320px] xl:items-start 2xl:grid-cols-[minmax(0,1fr)_360px]">
              <AdminCard
                title="Inventario sincronizado"
                description="Busca por nombre, descripción original de Aspel o código CVE_ART y selecciona un producto para ver su detalle e imagen."
              >
                <AdminProductFilters
                  filters={filters}
                  categories={categories}
                  totalCount={productsData?.totalCount ?? 0}
                  loading={productsLoading || !productsData}
                  featuredCount={
                    canManageFeatured && !featured.loading && !featured.loadError
                      ? featured.items.length
                      : undefined
                  }
                  onChange={handleFiltersChange}
                  onReset={handleResetFilters}
                />

                {productsError ? (
                  <div
                    role="alert"
                    className="m-6 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
                  >
                    <span>{productsError}</span>
                    <button
                      type="button"
                      onClick={handleRefresh}
                      className="rounded-lg bg-white px-3 py-1.5 text-xs font-semibold text-red-700 ring-1 ring-red-200 hover:bg-red-100"
                    >
                      Reintentar
                    </button>
                  </div>
                ) : (
                  <AdminProductsTable
                    items={productsData?.items ?? []}
                    page={productsData?.page ?? page}
                    pageSize={productsData?.pageSize ?? ADMIN_PAGE_SIZE}
                    totalCount={productsData?.totalCount ?? 0}
                    loading={productsLoading || !productsData}
                    selectedProductId={selectedProduct?.id ?? null}
                    featuredLookup={canManageFeatured ? featured.find : undefined}
                    onSelectProduct={handleSelectProduct}
                    onPageChange={handlePageChange}
                    onResetFilters={handleResetFilters}
                  />
                )}
              </AdminCard>

              <div className="hidden xl:sticky xl:top-6 xl:block">
                <AdminProductInspector
                  key={selectedProduct?.id ?? "empty"}
                  product={selectedProduct}
                  loading={detailLoading}
                  onClose={
                    selectedProduct ? () => setSelectedProduct(null) : undefined
                  }
                  onManageImage={
                    canManageImages ? handleOpenImageDialog : undefined
                  }
                  featured={inspectorFeatured}
                />
              </div>
            </div>
          )}

          {section === "products" && selectedProduct && (
            <div
              role="dialog"
              aria-modal="true"
              aria-label={`Ficha de ${selectedProduct.displayName || selectedProduct.description || selectedProduct.code}`}
              onClick={() => setSelectedProduct(null)}
              className="fixed inset-0 z-40 flex items-center justify-center bg-black/50 p-4 backdrop-blur-[2px] xl:hidden"
            >
              <div
                onClick={(e) => e.stopPropagation()}
                className="relative w-full max-w-md overflow-hidden rounded-2xl bg-white shadow-2xl ring-1 ring-line"
              >
                <button
                  type="button"
                  onClick={() => setSelectedProduct(null)}
                  aria-label="Cerrar detalle del producto"
                  className="absolute top-3 right-3 z-20 grid size-9 place-items-center rounded-full bg-white/95 text-ink-soft shadow-sm ring-1 ring-line backdrop-blur-xs transition hover:bg-canvas hover:text-ink focus-visible:outline-2 focus-visible:outline-brand"
                >
                  <X className="size-4" />
                </button>
                <div className="max-h-[90dvh] overflow-y-auto [&>aside]:ring-0">
                  <AdminProductInspector
                    key={`modal-${selectedProduct.id}`}
                    product={selectedProduct}
                    loading={detailLoading}
                    onManageImage={
                      canManageImages ? handleOpenImageDialog : undefined
                    }
                    featured={inspectorFeatured}
                  />
                </div>
              </div>
            </div>
          )}
        </div>
      </main>

      {imageTarget && (
        <ProductImageDialog
          product={{
            id: imageTarget.id,
            name:
              imageTarget.displayName ||
              imageTarget.description ||
              imageTarget.code,
            imageUrl: imageTarget.image?.url ?? null,
            imageAlt: imageTarget.image?.altText ?? null,
            categoryName: imageTarget.category.name,
          }}
          onClose={() => setImageTarget(null)}
          onChanged={handleImageChanged}
        />
      )}
    </div>
  );
}
