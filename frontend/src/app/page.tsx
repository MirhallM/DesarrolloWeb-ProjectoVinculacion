import { CatalogSection } from "@/components/catalog/CatalogSection";
import { getInitialCatalogPage } from "@/lib/catalog";
import {
  filtersToQueryParams,
  parseCatalogSearchParams,
} from "@/lib/catalog-url";

export const dynamic = "force-dynamic";

export default async function HomePage({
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
