"use client";

import { useCallback, useEffect, useId, useRef, useState } from "react";
import Image from "next/image";
import { ImagePlus, X } from "@/components/ui/Icons";
import { ProductImagePlaceholder } from "@/components/catalog/ProductImagePlaceholder";
import { ApiError } from "@/lib/api";
import {
  deleteProductImage,
  updateProductImageAlt,
  uploadProductImage,
} from "@/lib/admin-images";
import {
  ImageReadError,
  ImageTooLargeError,
  resizeImageForUpload,
  type ResizedImage,
} from "@/lib/image-resize";

const MAX_ALT_LENGTH = 255;

export interface ProductImageDialogProduct {
  id: string;
  name: string;
  imageUrl: string | null;
  imageAlt: string | null;
  categoryName?: string;
}

export interface ProductImageDialogProps {
  product: ProductImageDialogProduct;
  onClose: () => void;
  /** Se llama cuando la imagen o su texto alternativo cambiaron en el servidor. */
  onChanged: (imageUrl: string | null, imageAlt: string | null) => void;
}

/** Mensaje para el administrador a partir del error de la API. */
function describeError(error: unknown): string {
  if (error instanceof ApiError) {
    switch (error.status) {
      case 401:
        return "Tu sesión terminó. Vuelve a iniciar sesión.";
      case 403:
        return "Tu cuenta no tiene permiso para cambiar imágenes.";
      case 413:
        return "La imagen pesa más de 5 MB.";
      default:
        return error.message;
    }
  }

  return "No se pudo completar la operación. Inténtalo de nuevo.";
}

/**
 * Diálogo para asignar, reemplazar o quitar la imagen de un producto y cambiar su texto alternativo (US-16).
 * Solo se muestra a administradores con el privilegio `catalog:images:manage`; el backend vuelve a comprobarlo.
 * Lo reutiliza el panel de administración (US-17).
 */
export function ProductImageDialog({
  product,
  onClose,
  onChanged,
}: ProductImageDialogProps) {
  const titleId = useId();
  const altId = useId();
  const dialogRef = useRef<HTMLDivElement>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const [selected, setSelected] = useState<ResizedImage | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [altText, setAltText] = useState(product.imageAlt ?? "");
  const [reading, setReading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [confirmingRemove, setConfirmingRemove] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const busy = reading || saving;
  const hasImage = Boolean(product.imageUrl);
  const altChanged = altText.trim() !== (product.imageAlt ?? "");
  const canSave = !busy && (selected !== null || (hasImage && altChanged));

  // Libera la vista previa al cambiarla o al cerrar.
  useEffect(() => {
    return () => {
      if (previewUrl) URL.revokeObjectURL(previewUrl);
    };
  }, [previewUrl]);

  const close = useCallback(() => {
    if (!busy) onClose();
  }, [busy, onClose]);

  // Esc cierra y Tab no sale del diálogo.
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        e.preventDefault();
        close();
        return;
      }

      if (e.key !== "Tab" || !dialogRef.current) return;
      const focusable = Array.from(
        dialogRef.current.querySelectorAll<HTMLElement>(
          'button:not([disabled]), input:not([disabled]), [href], [tabindex]:not([tabindex="-1"])'
        )
      );
      if (focusable.length === 0) return;
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first.focus();
      }
    };

    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [close]);

  const onFileChosen = async (file: File | undefined) => {
    if (!file) return;
    setError(null);
    setConfirmingRemove(false);
    setReading(true);
    try {
      const resized = await resizeImageForUpload(file);
      setSelected(resized);
      setPreviewUrl(URL.createObjectURL(resized.blob));
    } catch (e) {
      setSelected(null);
      setPreviewUrl(null);
      setError(
        e instanceof ImageReadError || e instanceof ImageTooLargeError
          ? e.message
          : "No se pudo leer la imagen; usa JPG, PNG o WebP."
      );
    } finally {
      setReading(false);
      // Permite volver a elegir el mismo archivo después de un error.
      if (fileInputRef.current) fileInputRef.current.value = "";
    }
  };

  const save = async () => {
    if (!canSave) return;
    const trimmedAlt = altText.trim();
    if (trimmedAlt.length > MAX_ALT_LENGTH) {
      setError(`El texto alternativo admite como máximo ${MAX_ALT_LENGTH} caracteres.`);
      return;
    }

    setSaving(true);
    setError(null);
    try {
      const result = selected
        ? await uploadProductImage(product.id, selected.blob, selected.fileName, trimmedAlt)
        : await updateProductImageAlt(product.id, trimmedAlt);
      onChanged(result.imageUrl, result.altText);
      onClose();
    } catch (e) {
      setError(describeError(e));
    } finally {
      setSaving(false);
    }
  };

  const remove = async () => {
    setSaving(true);
    setError(null);
    try {
      await deleteProductImage(product.id);
      onChanged(null, null);
      onClose();
    } catch (e) {
      setError(describeError(e));
      setConfirmingRemove(false);
    } finally {
      setSaving(false);
    }
  };

  const shownUrl = previewUrl ?? product.imageUrl;

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-ink/35 p-4 backdrop-blur-[2px]"
      onClick={close}
    >
      <div
        ref={dialogRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-busy={busy}
        onClick={(e) => e.stopPropagation()}
        className="max-h-[calc(100dvh-2rem)] w-full max-w-md overflow-y-auto rounded-3xl bg-white p-6 shadow-2xl ring-1 ring-black/5"
      >
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 id={titleId} className="text-base font-extrabold text-ink">
              Imagen del producto
            </h2>
            <p className="mt-0.5 truncate text-sm text-ink-soft">{product.name}</p>
          </div>
          <button
            type="button"
            onClick={close}
            disabled={busy}
            aria-label="Cerrar"
            className="grid size-9 shrink-0 place-items-center rounded-full text-muted transition hover:bg-canvas hover:text-ink focus-visible:outline-2 focus-visible:outline-brand disabled:opacity-50"
          >
            <X className="size-5" />
          </button>
        </div>

        <div className="relative mt-4 aspect-[4/3] overflow-hidden rounded-2xl bg-canvas ring-1 ring-line">
          {shownUrl ? (
            <Image
              src={shownUrl}
              alt={previewUrl ? "Vista previa de la nueva imagen" : altText || product.name}
              fill
              unoptimized
              sizes="(min-width: 480px) 400px, 90vw"
              className="object-contain"
            />
          ) : (
            <ProductImagePlaceholder category={product.categoryName} />
          )}
          {previewUrl && (
            <span className="absolute top-3 left-3 rounded-full bg-ink/85 px-2.5 py-1 text-[11px] font-bold tracking-wide text-white uppercase">
              Vista previa
            </span>
          )}
        </div>

        <input
          ref={fileInputRef}
          type="file"
          accept="image/jpeg,image/png,image/webp"
          className="sr-only"
          tabIndex={-1}
          onChange={(e) => void onFileChosen(e.target.files?.[0])}
        />
        <button
          type="button"
          autoFocus
          disabled={busy}
          onClick={() => fileInputRef.current?.click()}
          className="mt-4 flex h-11 w-full items-center justify-center gap-2 rounded-xl border border-line text-sm font-bold text-ink transition hover:border-brand hover:text-brand-deep focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-brand disabled:opacity-60"
        >
          <ImagePlus className="size-4" />
          {reading
            ? "Preparando la imagen…"
            : hasImage || selected
              ? "Elegir otra imagen"
              : "Elegir imagen"}
        </button>
        <p className="mt-1.5 text-xs text-muted">
          JPG, PNG o WebP. Se reduce antes de subirla y se guarda sin datos de ubicación.
        </p>

        <label htmlFor={altId} className="mt-4 block text-sm font-semibold text-ink">
          Texto alternativo <span className="font-normal text-muted">(opcional)</span>
        </label>
        <input
          id={altId}
          type="text"
          value={altText}
          maxLength={MAX_ALT_LENGTH}
          disabled={busy || (!hasImage && !selected)}
          onChange={(e) => setAltText(e.target.value)}
          placeholder={product.name}
          className="mt-1.5 h-11 w-full rounded-xl border border-line px-3 text-sm text-ink outline-none placeholder:text-muted focus:border-brand focus:ring-4 focus:ring-brand/20 disabled:bg-canvas"
        />
        <p className="mt-1.5 text-xs text-muted">
          Describe la foto para quien usa lector de pantalla. Si lo dejas vacío se usa el nombre del producto.
        </p>

        {error && (
          <p role="alert" className="mt-4 rounded-xl bg-red-50 px-3 py-2.5 text-sm font-medium text-red-700 ring-1 ring-red-200">
            {error}
          </p>
        )}

        {confirmingRemove ? (
          <div className="mt-5 rounded-2xl bg-canvas p-4">
            <p className="text-sm text-ink">
              ¿Quitar la imagen? El producto mostrará la imagen genérica.
            </p>
            <div className="mt-3 flex justify-end gap-2.5">
              <button
                type="button"
                disabled={busy}
                onClick={() => setConfirmingRemove(false)}
                className="h-10 rounded-xl border border-line bg-white px-4 text-sm font-semibold text-ink-soft transition hover:text-ink focus-visible:outline-2 focus-visible:outline-brand"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={busy}
                onClick={() => void remove()}
                className="h-10 rounded-xl bg-red-600 px-4 text-sm font-bold text-white transition hover:bg-red-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-red-600 disabled:opacity-60"
              >
                {saving ? "Quitando…" : "Sí, quitar"}
              </button>
            </div>
          </div>
        ) : (
          <div className="mt-5 flex flex-wrap items-center justify-between gap-2.5">
            {hasImage ? (
              <button
                type="button"
                disabled={busy}
                onClick={() => setConfirmingRemove(true)}
                className="h-10 rounded-xl px-2 text-sm font-semibold text-red-700 underline-offset-2 transition hover:underline focus-visible:outline-2 focus-visible:outline-red-600 disabled:opacity-60"
              >
                Quitar imagen
              </button>
            ) : (
              <span />
            )}
            <div className="flex gap-2.5">
              <button
                type="button"
                disabled={busy}
                onClick={close}
                className="h-10 rounded-xl border border-line px-4 text-sm font-semibold text-ink-soft transition hover:bg-canvas hover:text-ink focus-visible:outline-2 focus-visible:outline-brand disabled:opacity-60"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={!canSave}
                onClick={() => void save()}
                className="h-10 rounded-xl bg-accent px-4 text-sm font-bold text-white transition hover:bg-accent-dark focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent disabled:opacity-60"
              >
                {saving ? "Guardando…" : "Guardar"}
              </button>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
