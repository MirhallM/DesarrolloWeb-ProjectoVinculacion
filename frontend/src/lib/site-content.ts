import { apiFetch } from "@/lib/api";
import type {
  AdminSiteContent,
  CreateSiteContentInput,
  PublicSiteContent,
  SiteContentType,
  UpdateSiteContentInput,
} from "@/types";

export const SITE_CONTENT_PERMISSION = "site:content:manage";

/** Obtiene banners y/o promociones activos y vigentes para el sitio público (`GET /api/site-content`). */
export function getPublicSiteContent(
  type?: SiteContentType,
  options: { signal?: AbortSignal } = {}
): Promise<PublicSiteContent[]> {
  const qs = type ? `?type=${encodeURIComponent(type)}` : "";
  return apiFetch<PublicSiteContent[]>(`/site-content${qs}`, {
    cache: "no-store",
    signal: options.signal,
  });
}

/** Lista todo el contenido promocional (activos, inactivos, programados y vencidos) para administración. */
export function getAdminSiteContent(
  options: { signal?: AbortSignal } = {}
): Promise<AdminSiteContent[]> {
  return apiFetch<AdminSiteContent[]>("/admin/site-content", {
    cache: "no-store",
    signal: options.signal,
  });
}

/** Crea un banner o promoción mediante `multipart/form-data`. */
export function createSiteContent(
  input: CreateSiteContentInput
): Promise<AdminSiteContent> {
  const form = new FormData();
  form.append("contentType", input.contentType);
  form.append("title", input.title);
  form.append("isActive", String(input.isActive ?? true));
  form.append("displayOrder", String(input.displayOrder ?? 1));

  if (input.body?.trim()) form.append("body", input.body.trim());
  if (input.ctaText?.trim()) form.append("ctaText", input.ctaText.trim());
  if (input.startAt) form.append("startAt", input.startAt);
  if (input.endAt) form.append("endAt", input.endAt);
  if (input.file) {
    form.append("file", input.file, input.fileName || "banner.webp");
  }

  return apiFetch<AdminSiteContent>("/admin/site-content", {
    method: "POST",
    body: form,
  });
}

/** Actualiza texto, vigencia, orden o activación de un elemento de `site_content`. */
export function updateSiteContent(
  id: string,
  input: UpdateSiteContentInput
): Promise<AdminSiteContent> {
  return apiFetch<AdminSiteContent>(
    `/admin/site-content/${encodeURIComponent(id)}`,
    {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(input),
    }
  );
}

/** Reemplaza la imagen de un banner o promoción existente. */
export function replaceSiteContentImage(
  id: string,
  file: Blob,
  fileName: string
): Promise<AdminSiteContent> {
  const form = new FormData();
  form.append("file", file, fileName);
  return apiFetch<AdminSiteContent>(
    `/admin/site-content/${encodeURIComponent(id)}/image`,
    {
      method: "PUT",
      body: form,
    }
  );
}

/** Elimina permanentemente un banner o promoción. */
export async function deleteSiteContent(id: string): Promise<void> {
  await apiFetch<void>(`/admin/site-content/${encodeURIComponent(id)}`, {
    method: "DELETE",
  });
}
