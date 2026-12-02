import { apiFetch } from "@/lib/api";
import type { AdminProductImage } from "@/types";

/** Privilegio que permite gestionar las imágenes de productos (backend/Auth/AppPermissions.cs). */
export const PRODUCT_IMAGES_PERMISSION = "catalog:images:manage";

function imagePath(productId: string): string {
  return `/admin/products/${encodeURIComponent(productId)}/image`;
}

/**
 * Crea o reemplaza la imagen del producto (PUT multipart). El navegador pone el Content-Type con el boundary.
 * `altText` vacío quita el texto alternativo.
 */
export function uploadProductImage(
  productId: string,
  image: Blob,
  fileName: string,
  altText: string
): Promise<AdminProductImage> {
  const form = new FormData();
  form.append("file", image, fileName);
  form.append("altText", altText);

  return apiFetch<AdminProductImage>(imagePath(productId), {
    method: "PUT",
    body: form,
  });
}

/** Cambia solo el texto alternativo de la imagen actual. */
export function updateProductImageAlt(
  productId: string,
  altText: string
): Promise<AdminProductImage> {
  return apiFetch<AdminProductImage>(imagePath(productId), {
    method: "PATCH",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ altText }),
  });
}

/** Quita la imagen; el producto vuelve a mostrar la imagen genérica. */
export async function deleteProductImage(productId: string): Promise<void> {
  await apiFetch<void>(imagePath(productId), { method: "DELETE" });
}
