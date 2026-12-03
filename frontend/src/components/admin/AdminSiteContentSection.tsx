"use client";

import { useCallback, useEffect, useRef, useState, type DragEvent } from "react";
import { ImageIcon, Trash2, UploadCloud, X } from "@/components/ui/Icons";
import { Toggle } from "@/components/ui/Toggle";
import { ApiError } from "@/lib/api";
import {
  ImageReadError,
  ImageTooLargeError,
  resizeImageForUpload,
  type ResizedImage,
} from "@/lib/image-resize";
import {
  createSiteContent,
  deleteSiteContent,
  getAdminSiteContent,
  updateSiteContent,
} from "@/lib/site-content";
import type { AdminSiteContent, SiteContentType } from "@/types";
import type { AdminFeedback } from "./AdminFeedbackBanner";
import { AdminCard, AdminStatusPill } from "./AdminPrimitives";

export interface AdminSiteContentSectionProps {
  onFeedback: (feedback: AdminFeedback) => void;
  onContentChanged?: () => void;
}

const dateFormatter = new Intl.DateTimeFormat("es-HN", {
  dateStyle: "short",
  timeStyle: "short",
  timeZone: "America/Tegucigalpa",
});

function formatDateTime(isoUtc: string | null): string {
  if (!isoUtc) return "Sin límite";
  const parsed = new Date(isoUtc);
  if (Number.isNaN(parsed.getTime())) return "—";
  return dateFormatter.format(parsed);
}

function toLocalDateTimeInput(isoUtc: string | null): string {
  if (!isoUtc) return "";
  const d = new Date(isoUtc);
  if (Number.isNaN(d.getTime())) return "";
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function fromLocalDateTimeInput(raw: string): string | null {
  if (!raw.trim()) return null;
  const parsed = new Date(raw);
  return Number.isNaN(parsed.getTime()) ? null : parsed.toISOString();
}

function describeSchedule(item: AdminSiteContent): string {
  if (!item.isActive) return "Oculto";
  if (item.isCurrentlyPublished) return "Publicado";
  const now = Date.now();
  if (item.startAt && new Date(item.startAt).getTime() > now) return "Programado";
  if (item.endAt && new Date(item.endAt).getTime() <= now) return "Vencido";
  return "Oculto";
}

/**
 * Administración de banners y promociones (`site_content`, US-18), adaptada de `BannerUpload` y `BannerTable` de Figma.
 */
export function AdminSiteContentSection({
  onFeedback,
  onContentChanged,
}: AdminSiteContentSectionProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const [items, setItems] = useState<AdminSiteContent[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reloadNonce, setReloadNonce] = useState(0);

  // Formulario de creación
  const [contentType, setContentType] = useState<SiteContentType>("banner");
  const [title, setTitle] = useState("");
  const [body, setBody] = useState("");
  const [ctaText, setCtaText] = useState("");
  const [displayOrder, setDisplayOrder] = useState("1");
  const [startAt, setStartAt] = useState("");
  const [endAt, setEndAt] = useState("");
  const [isActive, setIsActive] = useState(true);
  const [selectedImage, setSelectedImage] = useState<ResizedImage | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [fileName, setFileName] = useState("");
  const [dragging, setDragging] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [busyId, setBusyId] = useState<string | null>(null);

  // Edición rápida de metadatos y vigencia
  const [editing, setEditing] = useState<AdminSiteContent | null>(null);
  const [editTitle, setEditTitle] = useState("");
  const [editBody, setEditBody] = useState("");
  const [editCta, setEditCta] = useState("");
  const [editOrder, setEditOrder] = useState("1");
  const [editStartAt, setEditStartAt] = useState("");
  const [editEndAt, setEditEndAt] = useState("");

  useEffect(() => {
    return () => {
      if (previewUrl) URL.revokeObjectURL(previewUrl);
    };
  }, [previewUrl]);

  useEffect(() => {
    const controller = new AbortController();
    getAdminSiteContent({ signal: controller.signal })
      .then((list) => {
        if (!controller.signal.aborted) {
          setItems(list);
          setLoadError(null);
          setLoading(false);
        }
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === "AbortError") return;
        setLoadError(
          err instanceof ApiError
            ? err.message
            : "No fue posible cargar el contenido promocional."
        );
        setLoading(false);
      });

    return () => controller.abort();
  }, [reloadNonce]);

  const handleFile = useCallback(
    async (file?: File) => {
      if (!file) return;
      try {
        const resized = await resizeImageForUpload(file);
        setSelectedImage(resized);
        setPreviewUrl(URL.createObjectURL(resized.blob));
        setFileName(file.name);
      } catch (err) {
        onFeedback({
          kind: "error",
          title: "Imagen no válida",
          detail:
            err instanceof ImageReadError || err instanceof ImageTooLargeError
              ? err.message
              : "Usa una imagen JPG, PNG o WebP de hasta 5 MB.",
        });
      } finally {
        if (inputRef.current) inputRef.current.value = "";
      }
    },
    [onFeedback]
  );

  const onDrop = (e: DragEvent) => {
    e.preventDefault();
    setDragging(false);
    void handleFile(e.dataTransfer.files[0]);
  };

  const canCreate =
    !submitting &&
    title.trim().length > 0 &&
    (contentType === "promotion" || selectedImage !== null);

  const handleCreate = async () => {
    if (!canCreate) return;

    const startIso = fromLocalDateTimeInput(startAt);
    const endIso = fromLocalDateTimeInput(endAt);
    if (startIso && endIso && new Date(endIso) <= new Date(startIso)) {
      onFeedback({
        kind: "error",
        title: "Fechas de publicación inválidas",
        detail: "La fecha de fin debe ser posterior a la fecha de inicio.",
      });
      return;
    }

    setSubmitting(true);
    try {
      const created = await createSiteContent({
        contentType,
        title: title.trim(),
        body: body.trim(),
        ctaText: ctaText.trim(),
        isActive,
        displayOrder: Math.max(1, Number.parseInt(displayOrder, 10) || 1),
        startAt: startIso,
        endAt: endIso,
        file: selectedImage?.blob ?? null,
        fileName: selectedImage?.fileName,
      });

      setItems((prev) => [created, ...prev]);
      setTitle("");
      setBody("");
      setCtaText("");
      setDisplayOrder("1");
      setStartAt("");
      setEndAt("");
      setSelectedImage(null);
      setPreviewUrl(null);
      setFileName("");

      onFeedback({
        kind: "success",
        title:
          created.contentType === "banner"
            ? "Banner guardado"
            : "Promoción guardada",
        detail: created.isCurrentlyPublished
          ? `“${created.title}” ya se muestra en el catálogo público.`
          : `“${created.title}” se guardó según su estado y fechas de vigencia.`,
      });
      onContentChanged?.();
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo guardar el contenido",
        detail:
          err instanceof ApiError
            ? err.message
            : "Verifica los datos e intenta de nuevo.",
      });
    } finally {
      setSubmitting(false);
    }
  };

  const handleToggleActive = async (item: AdminSiteContent, nextActive: boolean) => {
    setBusyId(item.id);
    try {
      const updated = await updateSiteContent(item.id, { isActive: nextActive });
      setItems((prev) => prev.map((x) => (x.id === item.id ? updated : x)));
      onFeedback({
        kind: "success",
        title: nextActive ? "Contenido activado" : "Contenido desactivado",
        detail: `“${updated.title}” actualizado correctamente.`,
      });
      onContentChanged?.();
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo cambiar el estado",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const startEdit = (item: AdminSiteContent) => {
    setEditing(item);
    setEditTitle(item.title);
    setEditBody(item.body ?? "");
    setEditCta(item.ctaText ?? "");
    setEditOrder(String(item.displayOrder));
    setEditStartAt(toLocalDateTimeInput(item.startAt));
    setEditEndAt(toLocalDateTimeInput(item.endAt));
  };

  const handleSaveEdit = async () => {
    if (!editing) return;
    const startIso = fromLocalDateTimeInput(editStartAt);
    const endIso = fromLocalDateTimeInput(editEndAt);

    if (startIso && endIso && new Date(endIso) <= new Date(startIso)) {
      onFeedback({
        kind: "error",
        title: "Fechas inválidas",
        detail: "La fecha de fin debe ser posterior a la fecha de inicio.",
      });
      return;
    }

    setBusyId(editing.id);
    try {
      const updated = await updateSiteContent(editing.id, {
        title: editTitle.trim(),
        body: editBody.trim(),
        ctaText: editCta.trim(),
        displayOrder: Math.max(1, Number.parseInt(editOrder, 10) || 1),
        startAt: startIso,
        endAt: endIso,
        clearStartAt: !startIso,
        clearEndAt: !endIso,
      });
      setItems((prev) => prev.map((x) => (x.id === updated.id ? updated : x)));
      setEditing(null);
      onFeedback({
        kind: "success",
        title: "Cambios guardados",
        detail: `Se actualizó “${updated.title}”.`,
      });
      onContentChanged?.();
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo actualizar",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const handleDelete = async (item: AdminSiteContent) => {
    setBusyId(item.id);
    try {
      await deleteSiteContent(item.id);
      setItems((prev) => prev.filter((x) => x.id !== item.id));
      if (editing?.id === item.id) setEditing(null);
      onFeedback({
        kind: "success",
        title: "Contenido eliminado",
        detail: `Se eliminó “${item.title}”.`,
      });
      onContentChanged?.();
    } catch (err) {
      onFeedback({
        kind: "error",
        title: "No se pudo eliminar",
        detail: err instanceof ApiError ? err.message : undefined,
      });
    } finally {
      setBusyId(null);
    }
  };

  const fieldClass =
    "h-10 w-full rounded-xl border border-line bg-white px-3.5 text-sm text-ink outline-none transition placeholder:text-muted/70 focus:border-brand focus:ring-4 focus:ring-brand/15";

  return (
    <div className="space-y-8">
      <AdminCard
        title="Nuevo banner o promoción"
        description="Tamaño recomendado para banners: 1600 × 600 px (JPG, PNG o WebP)."
      >
        <div className="grid gap-6 p-5 sm:p-6 md:grid-cols-[1.05fr_1fr]">
          <div
            onDragOver={(e) => {
              e.preventDefault();
              setDragging(true);
            }}
            onDragLeave={() => setDragging(false)}
            onDrop={onDrop}
            className={`relative flex aspect-[16/7] items-center justify-center overflow-hidden rounded-2xl border-2 border-dashed transition ${dragging
              ? "border-accent bg-accent-50"
              : previewUrl
                ? "border-transparent"
                : "border-line bg-canvas hover:border-brand/50"
              }`}
          >
            {previewUrl ? (
              <>
                {/* eslint-disable-next-line @next/next/no-img-element */}
                <img
                  src={previewUrl}
                  alt="Vista previa del contenido"
                  className="size-full object-cover"
                />
                <button
                  type="button"
                  onClick={() => {
                    setPreviewUrl(null);
                    setSelectedImage(null);
                    setFileName("");
                  }}
                  aria-label="Quitar imagen"
                  className="absolute top-3 right-3 grid size-8 place-items-center rounded-full bg-white/90 text-ink shadow hover:bg-white"
                >
                  <X className="size-4" />
                </button>
                <span className="absolute bottom-3 left-3 max-w-[80%] truncate rounded-full bg-black/60 px-3 py-1 text-xs font-medium text-white">
                  {fileName}
                </span>
              </>
            ) : (
              <button
                type="button"
                onClick={() => inputRef.current?.click()}
                className="flex flex-col items-center px-6 text-center"
              >
                <span className="grid size-12 place-items-center rounded-full bg-white text-brand-dark shadow-sm ring-1 ring-line">
                  <UploadCloud className="size-5" />
                </span>
                <span className="mt-3 text-sm font-semibold text-ink">
                  Arrastra una imagen aquí o{" "}
                  <span className="text-accent-dark underline underline-offset-2">
                    búscala en tu equipo
                  </span>
                </span>
                <span className="mt-1 text-xs text-muted">
                  PNG, JPG o WebP de hasta 5 MB
                </span>
              </button>
            )}
            <input
              ref={inputRef}
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="hidden"
              onChange={(e) => void handleFile(e.target.files?.[0])}
            />
          </div>

          <div className="flex flex-col gap-3.5">
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label
                  htmlFor="sc-type"
                  className="mb-1 block text-xs font-semibold text-ink"
                >
                  Tipo
                </label>
                <select
                  id="sc-type"
                  value={contentType}
                  onChange={(e) =>
                    setContentType(e.target.value as SiteContentType)
                  }
                  className={fieldClass}
                >
                  <option value="banner">Banner principal</option>
                  <option value="promotion">Anuncio</option>
                </select>
              </div>
              <div>
                <label
                  htmlFor="sc-order"
                  className="mb-1 block text-xs font-semibold text-ink"
                >
                  Orden
                </label>
                <input
                  id="sc-order"
                  type="number"
                  min={1}
                  value={displayOrder}
                  onChange={(e) => setDisplayOrder(e.target.value)}
                  className={fieldClass}
                />
              </div>
            </div>

            <div>
              <label
                htmlFor="sc-title"
                className="mb-1 block text-xs font-semibold text-ink"
              >
                Título
              </label>
              <input
                id="sc-title"
                value={title}
                onChange={(e) => setTitle(e.target.value)}
                className={fieldClass}
                placeholder="p. ej. Semana fresca en frutas y verduras"
              />
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div>
                <label
                  htmlFor="sc-body"
                  className="mb-1 block text-xs font-semibold text-ink"
                >
                  Texto de apoyo{" "}
                  <span className="font-normal text-muted">(opcional)</span>
                </label>
                <input
                  id="sc-body"
                  value={body}
                  onChange={(e) => setBody(e.target.value)}
                  className={fieldClass}
                  placeholder="Válido este fin de semana"
                />
              </div>
              <div>
                <label
                  htmlFor="sc-cta"
                  className="mb-1 block text-xs font-semibold text-ink"
                >
                  Texto del botón{" "}
                  <span className="font-normal text-muted">(opcional)</span>
                </label>
                <input
                  id="sc-cta"
                  value={ctaText}
                  onChange={(e) => setCtaText(e.target.value)}
                  className={fieldClass}
                  placeholder="Ver ofertas"
                />
              </div>
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div>
                <label
                  htmlFor="sc-start"
                  className="mb-1 block text-xs font-semibold text-ink"
                >
                  Publicar desde{" "}
                  <span className="font-normal text-muted">(opcional)</span>
                </label>
                <input
                  id="sc-start"
                  type="datetime-local"
                  value={startAt}
                  onChange={(e) => setStartAt(e.target.value)}
                  className={fieldClass}
                />
              </div>
              <div>
                <label
                  htmlFor="sc-end"
                  className="mb-1 block text-xs font-semibold text-ink"
                >
                  Hasta{" "}
                  <span className="font-normal text-muted">(opcional)</span>
                </label>
                <input
                  id="sc-end"
                  type="datetime-local"
                  value={endAt}
                  onChange={(e) => setEndAt(e.target.value)}
                  className={fieldClass}
                />
              </div>
            </div>

            <div className="mt-1 flex flex-wrap items-center justify-between gap-3 pt-1">
              <Toggle
                checked={isActive}
                onChange={setIsActive}
                label="Activar al guardar"
                onText="Activo"
                offText="Oculto"
              />
              <button
                type="button"
                disabled={!canCreate}
                onClick={() => void handleCreate()}
                className="inline-flex h-10 items-center gap-2 rounded-xl bg-accent px-5 text-sm font-bold text-white shadow-[0_8px_20px_-10px_rgba(251,120,6,0.8)] transition hover:bg-accent-dark disabled:cursor-not-allowed disabled:opacity-45"
              >
                <UploadCloud className="size-4" />
                {submitting ? "Guardando..." : "Guardar"}
              </button>
            </div>
          </div>
        </div>
      </AdminCard>

      {editing && (
        <>
          <div className="hidden xl:block">
            <AdminCard
              title={`Editar “${editing.title}”`}
              description="Actualiza textos, orden o ventana de publicación."
              action={
                <button
                  type="button"
                  onClick={() => setEditing(null)}
                  className="text-xs font-semibold text-muted hover:text-ink"
                >
                  Cancelar
                </button>
              }
            >
              <div className="grid gap-4 p-5 sm:grid-cols-2 sm:p-6">
                <div>
                  <label className="mb-1 block text-xs font-semibold text-ink">
                    Título
                  </label>
                  <input
                    value={editTitle}
                    onChange={(e) => setEditTitle(e.target.value)}
                    className={fieldClass}
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-ink">
                    Orden
                  </label>
                  <input
                    type="number"
                    min={1}
                    value={editOrder}
                    onChange={(e) => setEditOrder(e.target.value)}
                    className={fieldClass}
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-ink">
                    Texto de apoyo
                  </label>
                  <input
                    value={editBody}
                    onChange={(e) => setEditBody(e.target.value)}
                    className={fieldClass}
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-ink">
                    Etiqueta breve
                  </label>
                  <input
                    value={editCta}
                    onChange={(e) => setEditCta(e.target.value)}
                    className={fieldClass}
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-ink">
                    Publicar desde
                  </label>
                  <input
                    type="datetime-local"
                    value={editStartAt}
                    onChange={(e) => setEditStartAt(e.target.value)}
                    className={fieldClass}
                  />
                </div>
                <div>
                  <label className="mb-1 block text-xs font-semibold text-ink">
                    Hasta
                  </label>
                  <input
                    type="datetime-local"
                    value={editEndAt}
                    onChange={(e) => setEditEndAt(e.target.value)}
                    className={fieldClass}
                  />
                </div>
                <div className="flex justify-end sm:col-span-2">
                  <button
                    type="button"
                    disabled={busyId === editing.id || editTitle.trim().length === 0}
                    onClick={() => void handleSaveEdit()}
                    className="h-10 rounded-xl bg-brand px-5 text-sm font-bold text-white transition hover:bg-brand-dark disabled:opacity-50"
                  >
                    {busyId === editing.id ? "Guardando..." : "Guardar cambios"}
                  </button>
                </div>
              </div>
            </AdminCard>
          </div>

          <div
            role="dialog"
            aria-modal="true"
            aria-label={`Editar ${editing.title}`}
            onClick={() => setEditing(null)}
            className="fixed inset-0 z-40 flex items-center justify-center bg-black/50 p-4 backdrop-blur-[2px] xl:hidden"
          >
            <div
              onClick={(e) => e.stopPropagation()}
              className="relative w-full max-w-lg overflow-hidden rounded-2xl bg-white shadow-2xl ring-1 ring-line"
            >
              <button
                type="button"
                onClick={() => setEditing(null)}
                aria-label="Cerrar edición"
                className="absolute top-3 right-3 z-20 grid size-9 place-items-center rounded-full bg-white/95 text-ink-soft shadow-sm ring-1 ring-line backdrop-blur-xs transition hover:bg-canvas hover:text-ink focus-visible:outline-2 focus-visible:outline-brand"
              >
                <X className="size-4" />
              </button>
              <div className="max-h-[90dvh] overflow-y-auto [&>section]:ring-0 [&>section]:shadow-none">
                <AdminCard
                  title={`Editar “${editing.title}”`}
                  description="Actualiza textos, orden o ventana de publicación."
                >
                  <div className="grid gap-4 p-5 sm:grid-cols-2 sm:p-6">
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-ink">
                        Título
                      </label>
                      <input
                        value={editTitle}
                        onChange={(e) => setEditTitle(e.target.value)}
                        className={fieldClass}
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-ink">
                        Orden
                      </label>
                      <input
                        type="number"
                        min={1}
                        value={editOrder}
                        onChange={(e) => setEditOrder(e.target.value)}
                        className={fieldClass}
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-ink">
                        Texto de apoyo
                      </label>
                      <input
                        value={editBody}
                        onChange={(e) => setEditBody(e.target.value)}
                        className={fieldClass}
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-ink">
                        Etiqueta breve
                      </label>
                      <input
                        value={editCta}
                        onChange={(e) => setEditCta(e.target.value)}
                        className={fieldClass}
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-ink">
                        Publicar desde
                      </label>
                      <input
                        type="datetime-local"
                        value={editStartAt}
                        onChange={(e) => setEditStartAt(e.target.value)}
                        className={fieldClass}
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-ink">
                        Hasta
                      </label>
                      <input
                        type="datetime-local"
                        value={editEndAt}
                        onChange={(e) => setEditEndAt(e.target.value)}
                        className={fieldClass}
                      />
                    </div>
                    <div className="flex justify-end gap-2 sm:col-span-2">
                      <button
                        type="button"
                        onClick={() => setEditing(null)}
                        className="h-10 rounded-xl border border-line px-4 text-sm font-semibold text-ink hover:bg-canvas"
                      >
                        Cancelar
                      </button>
                      <button
                        type="button"
                        disabled={busyId === editing.id || editTitle.trim().length === 0}
                        onClick={() => void handleSaveEdit()}
                        className="h-10 rounded-xl bg-brand px-5 text-sm font-bold text-white transition hover:bg-brand-dark disabled:opacity-50"
                      >
                        {busyId === editing.id ? "Guardando..." : "Guardar cambios"}
                      </button>
                    </div>
                  </div>
                </AdminCard>
              </div>
            </div>
          </div>
        </>
      )}

      <AdminCard
        title="Banners y anuncios"
        description={`${items.filter((x) => x.isCurrentlyPublished).length} de ${items.length} publicados actualmente en el catálogo`}
      >
        {loading ? (
          <div className="space-y-3 p-6">
            <div className="h-14 animate-pulse rounded-xl bg-canvas" />
            <div className="h-14 animate-pulse rounded-xl bg-canvas" />
          </div>
        ) : loadError ? (
          <div className="flex items-center justify-between gap-3 p-6 text-sm text-red-700">
            <span>{loadError}</span>
            <button
              type="button"
              onClick={() => setReloadNonce((n) => n + 1)}
              className="rounded-lg bg-red-50 px-3 py-1.5 text-xs font-semibold ring-1 ring-red-200"
            >
              Reintentar
            </button>
          </div>
        ) : items.length === 0 ? (
          <p className="px-6 py-10 text-center text-sm text-muted">
            Aún no hay banners ni promociones registradas. Crea uno arriba.
          </p>
        ) : (
          <>
            {/* Vista en tarjetas para móvil (< md) */}
            <div className="divide-y divide-line md:hidden">
              {items.map((item) => (
                <div key={item.id} className="space-y-3 px-4 py-4">
                  <div className="flex items-start gap-3">
                    <div className="relative flex h-14 w-22 shrink-0 items-center justify-center overflow-hidden rounded-lg bg-canvas ring-1 ring-line">
                      {item.imageUrl ? (
                        // eslint-disable-next-line @next/next/no-img-element
                        <img
                          src={item.imageUrl}
                          alt=""
                          className="size-full object-cover"
                        />
                      ) : (
                        <ImageIcon className="size-4 text-muted" />
                      )}
                    </div>
                    <div className="min-w-0 flex-1">
                      <p className="truncate font-semibold text-ink">
                        {item.title}
                      </p>
                      {item.body && (
                        <p className="line-clamp-2 text-xs text-muted">
                          {item.body}
                        </p>
                      )}
                      <p className="mt-1 text-xs font-semibold text-ink-soft uppercase">
                        {item.contentType === "banner" ? "Banner" : "Anuncio"} · #
                        {item.displayOrder}
                      </p>
                    </div>
                  </div>

                  <div className="text-xs text-muted">
                    {item.startAt || item.endAt ? (
                      <div className="flex flex-wrap gap-x-4 gap-y-0.5">
                        <span>Desde: {formatDateTime(item.startAt)}</span>
                        <span>Hasta: {formatDateTime(item.endAt)}</span>
                      </div>
                    ) : (
                      <span>Sin expiración</span>
                    )}
                  </div>

                  <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
                    <div className="flex flex-wrap items-center gap-2.5">
                      <AdminStatusPill
                        on={item.isCurrentlyPublished}
                        onLabel="Publicado"
                        offLabel={describeSchedule(item)}
                      />
                      <Toggle
                        label={`Activar o desactivar “${item.title}”`}
                        checked={item.isActive}
                        disabled={busyId === item.id}
                        onChange={(next) => void handleToggleActive(item, next)}
                      />
                    </div>
                    <div className="flex items-center gap-1.5">
                      <button
                        type="button"
                        onClick={() => startEdit(item)}
                        className="rounded-lg border border-line bg-white px-2.5 py-1.5 text-xs font-semibold text-ink hover:border-brand"
                      >
                        Editar
                      </button>
                      <button
                        type="button"
                        disabled={busyId === item.id}
                        onClick={() => void handleDelete(item)}
                        aria-label={`Eliminar “${item.title}”`}
                        className="grid size-8 place-items-center rounded-lg border border-line text-muted hover:border-red-200 hover:bg-red-50 hover:text-red-600 disabled:opacity-45"
                      >
                        <Trash2 className="size-4" />
                      </button>
                    </div>
                  </div>
                </div>
              ))}
            </div>

            {/* Tabla compacta para tablet/escritorio (>= md) */}
            <div className="hidden md:block">
              <table className="w-full text-left text-sm">
                <thead className="bg-canvas/60 text-[11px] font-semibold tracking-wide text-muted uppercase">
                  <tr>
                    <th className="py-3 pr-2 pl-5 font-semibold">Contenido</th>
                    <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                      Tipo
                    </th>
                    <th className="hidden w-px px-2 py-3 font-semibold whitespace-nowrap lg:table-cell">
                      Vigencia
                    </th>
                    <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                      Estado
                    </th>
                    <th className="w-px px-2 py-3 font-semibold whitespace-nowrap">
                      Activo
                    </th>
                    <th className="w-px py-3 pr-5 pl-2 text-right font-semibold whitespace-nowrap">
                      Acciones
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-line">
                  {items.map((item) => (
                    <tr key={item.id} className="hover:bg-canvas/40">
                      <td className="max-w-0 py-3.5 pr-2 pl-5">
                        <div className="flex min-w-0 items-center gap-3">
                          <div className="relative flex h-12 w-20 shrink-0 items-center justify-center overflow-hidden rounded-lg bg-canvas ring-1 ring-line">
                            {item.imageUrl ? (
                              // eslint-disable-next-line @next/next/no-img-element
                              <img
                                src={item.imageUrl}
                                alt=""
                                className="size-full object-cover"
                              />
                            ) : (
                              <ImageIcon className="size-4 text-muted" />
                            )}
                          </div>
                          <div className="min-w-0 flex-1">
                            <p className="truncate font-semibold text-ink">
                              {item.title}
                            </p>
                            {item.body && (
                              <p className="truncate text-xs text-muted">
                                {item.body}
                              </p>
                            )}
                            <p className="truncate text-[11px] text-muted lg:hidden">
                              {item.startAt || item.endAt
                                ? `${formatDateTime(item.startAt)} — ${formatDateTime(item.endAt)}`
                                : "Sin expiración"}
                            </p>
                          </div>
                        </div>
                      </td>
                      <td className="w-px px-2 py-3.5 text-xs font-semibold whitespace-nowrap text-ink-soft uppercase">
                        {item.contentType === "banner" ? "Banner" : "Anuncio"} · #
                        {item.displayOrder}
                      </td>
                      <td className="hidden w-px px-2 py-3.5 text-xs whitespace-nowrap text-muted lg:table-cell">
                        {item.startAt || item.endAt ? (
                          <div>
                            <p>Desde: {formatDateTime(item.startAt)}</p>
                            <p>Hasta: {formatDateTime(item.endAt)}</p>
                          </div>
                        ) : (
                          "Sin expiración"
                        )}
                      </td>
                      <td className="w-px px-2 py-3.5 whitespace-nowrap">
                        <AdminStatusPill
                          on={item.isCurrentlyPublished}
                          onLabel="Publicado"
                          offLabel={describeSchedule(item)}
                        />
                      </td>
                      <td className="w-px px-2 py-3.5 whitespace-nowrap">
                        <Toggle
                          label={`Activar o desactivar “${item.title}”`}
                          checked={item.isActive}
                          disabled={busyId === item.id}
                          onChange={(next) => void handleToggleActive(item, next)}
                        />
                      </td>
                      <td className="w-px py-3.5 pr-5 pl-2 text-right whitespace-nowrap">
                        <div className="inline-flex items-center gap-1.5">
                          <button
                            type="button"
                            onClick={() => startEdit(item)}
                            className="rounded-lg border border-line bg-white px-2.5 py-1 text-xs font-semibold text-ink hover:border-brand"
                          >
                            Editar
                          </button>
                          <button
                            type="button"
                            disabled={busyId === item.id}
                            onClick={() => void handleDelete(item)}
                            aria-label={`Eliminar “${item.title}”`}
                            className="grid size-8 place-items-center rounded-lg text-muted hover:bg-red-50 hover:text-red-600 disabled:opacity-45"
                          >
                            <Trash2 className="size-4" />
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}
      </AdminCard>
    </div>
  );
}
