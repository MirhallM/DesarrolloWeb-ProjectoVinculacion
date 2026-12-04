import type { PublicCategoryRef, PublicProduct } from "./catalog";

export type SiteContentType = "banner" | "promotion";

/** Elemento de contenido público activo y dentro de vigencia (`GET /api/site-content`). */
export interface PublicSiteContent {
  id: string;
  contentType: SiteContentType;
  title: string;
  body: string | null;
  ctaText: string | null;
  imageUrl: string | null;
  displayOrder: number;
  startAt: string | null;
  endAt: string | null;
}

/** Elemento de contenido administrativo (`GET /api/admin/site-content`). */
export interface AdminSiteContent {
  id: string;
  contentType: SiteContentType;
  title: string;
  body: string | null;
  ctaText: string | null;
  imageUrl: string | null;
  publicImageUrl: string | null;
  width: number | null;
  height: number | null;
  sizeBytes: number | null;
  isActive: boolean;
  isCurrentlyPublished: boolean;
  displayOrder: number;
  startAt: string | null;
  endAt: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface CreateSiteContentInput {
  contentType: SiteContentType;
  title: string;
  body?: string;
  ctaText?: string;
  isActive?: boolean;
  displayOrder?: number;
  startAt?: string | null;
  endAt?: string | null;
  file?: Blob | null;
  fileName?: string;
}

export interface UpdateSiteContentInput {
  contentType?: SiteContentType;
  title?: string;
  body?: string | null;
  ctaText?: string | null;
  isActive?: boolean;
  displayOrder?: number;
  startAt?: string | null;
  endAt?: string | null;
  clearStartAt?: boolean;
  clearEndAt?: boolean;
}

/** Producto destacado público (`GET /api/featured`). */
export interface PublicFeaturedProduct {
  position: number;
  product: PublicProduct;
}

/** Producto destacado visto desde administración (`GET /api/admin/featured`). */
export interface AdminFeaturedProduct {
  productId: string;
  code: string;
  displayName: string;
  description: string;
  category: PublicCategoryRef;
  publicPrice: number;
  stock: number;
  isVisible: boolean;
  imageUrl: string | null;
  position: number;
  isActive: boolean;
  updatedAt: string;
}
