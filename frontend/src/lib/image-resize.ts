/**
 * Reduce en el navegador la imagen que elige el administrador antes de subirla (US-16).
 * Las fotos de celular pesan entre 3 y 8 MB; reducidas a 1600 px pesan unos cientos de KB, así que suben rápido
 * y quedan muy por debajo del límite del backend (5 MB) y del reenvío de Next.js (10 MB, 30 s).
 * El backend vuelve a validar, reducir (800 px) y limpiar la imagen: esto solo ahorra tiempo y datos.
 */

/** Límite del backend (ProductImageProcessor.MaxUploadBytes). */
export const MAX_UPLOAD_BYTES = 5 * 1024 * 1024;

/** Lado mayor de la imagen que se sube. */
export const MAX_UPLOAD_SIDE = 1600;

const UPLOAD_QUALITY = 0.85;

/** El navegador no pudo leer el archivo (por ejemplo, un HEIC en un navegador que no lo soporta). */
export class ImageReadError extends Error {
  constructor() {
    super("No se pudo leer la imagen; usa JPG, PNG o WebP.");
    this.name = "ImageReadError";
  }
}

/** Incluso reducida, la imagen pesa más que el límite del backend. */
export class ImageTooLargeError extends Error {
  constructor() {
    super("La imagen sigue pesando más de 5 MB después de reducirla. Prueba con otra foto.");
    this.name = "ImageTooLargeError";
  }
}

export interface ResizedImage {
  blob: Blob;
  /** Nombre para el formulario. El backend no lo usa ni lo guarda. */
  fileName: string;
  width: number;
  height: number;
}

function canvasToBlob(
  canvas: HTMLCanvasElement,
  type: string,
  quality: number
): Promise<Blob | null> {
  return new Promise((resolve) => canvas.toBlob(resolve, type, quality));
}

/**
 * Decodifica la imagen (respetando la orientación EXIF), la reduce a {@link MAX_UPLOAD_SIDE} px y la codifica en WebP.
 * Si el navegador no sabe codificar WebP (Safari antiguo devuelve PNG), usa JPEG sobre fondo blanco.
 * @throws {ImageReadError} si el navegador no puede leer el archivo.
 * @throws {ImageTooLargeError} si el resultado pasa de {@link MAX_UPLOAD_BYTES}.
 */
export async function resizeImageForUpload(file: File): Promise<ResizedImage> {
  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    throw new ImageReadError();
  }

  try {
    const scale = Math.min(
      1,
      MAX_UPLOAD_SIDE / Math.max(bitmap.width, bitmap.height)
    );
    const width = Math.max(1, Math.round(bitmap.width * scale));
    const height = Math.max(1, Math.round(bitmap.height * scale));

    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    if (!context) {
      throw new ImageReadError();
    }

    context.imageSmoothingEnabled = true;
    context.imageSmoothingQuality = "high";
    context.drawImage(bitmap, 0, 0, width, height);

    let blob = await canvasToBlob(canvas, "image/webp", UPLOAD_QUALITY);
    let extension = "webp";
    if (!blob || blob.type !== "image/webp") {
      // JPEG no tiene transparencia: se pinta un fondo blanco detrás.
      context.globalCompositeOperation = "destination-over";
      context.fillStyle = "#ffffff";
      context.fillRect(0, 0, width, height);
      blob = await canvasToBlob(canvas, "image/jpeg", UPLOAD_QUALITY);
      extension = "jpg";
    }

    if (!blob) {
      throw new ImageReadError();
    }

    if (blob.size > MAX_UPLOAD_BYTES) {
      throw new ImageTooLargeError();
    }

    return { blob, fileName: `imagen.${extension}`, width, height };
  } finally {
    bitmap.close();
  }
}
