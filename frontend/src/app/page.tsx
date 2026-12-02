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
  const { data, categories, status, error, categoryMissing } =
    await getInitialCatalogPage(filtersToQueryParams(filters));

  return (
    <CatalogSection
      initialData={data}
      initialCategories={categories}
      initialStatus={status}
      initialError={error}
      initialCategoryMissing={categoryMissing}
      initialFilters={filters}
    />
  );
}
