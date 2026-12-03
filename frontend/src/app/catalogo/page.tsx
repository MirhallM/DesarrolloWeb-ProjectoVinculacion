import type { Metadata } from "next";
import { CatalogSection } from "@/components/catalog/CatalogSection";
import { getInitialCatalogPage } from "@/lib/catalog";
import {
  filtersToQueryParams,
  parseCatalogSearchParams,
} from "@/lib/catalog-url";

export const dynamic = "force-dynamic";

export const metadata: Metadata = {
  title: "Catálogo Público",
  description:
    "Explora todos los productos, categorías, precios y disponibilidad de Mini Super Nette's.",
};

export default async function CatalogoPage({
  searchParams,
}: {
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const filters = parseCatalogSearchParams(await searchParams);
  const {
    data,
    categories,
    status,
    banners,
    promotions,
    featured,
    error,
    categoryMissing,
  } = await getInitialCatalogPage(filtersToQueryParams(filters));

  return (
    <CatalogSection
      initialData={data}
      initialCategories={categories}
      initialStatus={status}
      initialBanners={banners}
      initialPromotions={promotions}
      initialFeatured={featured}
      initialError={error}
      initialCategoryMissing={categoryMissing}
      initialFilters={filters}
    />
  );
}
