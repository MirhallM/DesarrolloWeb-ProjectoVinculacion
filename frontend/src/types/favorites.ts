import type { PublicCategoryRef } from "./catalog";

export type FavoriteAvailabilityStatus =
  | "available"
  | "out_of_stock"
  | "unavailable";

export interface FavoriteItem {
  productId: string;
  name: string;
  price: number | null;
  isVisible: boolean;
  available: boolean;
  availabilityStatus: FavoriteAvailabilityStatus;
  category: PublicCategoryRef;
  /** null también cuando el producto quedó oculto: su imagen ya no se sirve en público. */
  imageUrl: string | null;
  imageAlt: string | null;
  savedAt: string;
}
