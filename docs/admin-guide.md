# Guía del Administrador – Mini Super Nettes

Manual operativo para el negocio sobre cómo usar el **Panel Administrativo (`/admin`)** y qué información sigue viniendo automáticamente desde **Aspel SAE**.

---

## 1. Qué se administra en la web y qué viene de Aspel SAE

| Dato | Dónde se modifica | Notas |
| :--- | :--- | :--- |
| **Precios, nombres base, existencias (`Disponible`/`Agotado`) y altas/bajas** | **Aspel SAE** | Se sincronizan automáticamente cada ~15 minutos. **No se editan desde el panel web.** |
| **Fotografías de productos** | **Panel `/admin` → Productos e imágenes** | El negocio sube, reemplaza o quita la foto de cualquier producto. |
| **Banners principales y anuncios** | **Panel `/admin` → Banners y anuncios** | Permite activar/ocultar banners y anuncios, ordenar su aparición y programar fechas. |
| **Productos destacados** | **Panel `/admin` → Productos destacados** | Permite elegir y ordenar qué productos aparecen primero en la página principal del catálogo. |

> **Regla importante:** si un producto aparece como *Oculto* en el panel o *Agotado* en la tienda, significa que en Aspel SAE está dado de baja (`STATUS = 'B'`), sin precio en lista 1, con precio `0` o sin existencias. Al corregirlo en Aspel SAE, el catálogo web se actualizará en el siguiente ciclo de sincronización.

---

## 2. Cómo ingresar al panel administrativo

1. Entra a la página del catálogo y haz clic en el ícono de cuenta (o abre `/login`).
2. Inicia sesión con tu correo y contraseña de administrador.
   - *Nota:* por seguridad, el sistema bloquea temporalmente la cuenta durante **15 minutos** tras **5** intentos fallidos seguidos.
3. Abre la ruta **`/admin`** en el navegador (o usa el acceso correspondiente en el menú de cuenta).
4. En cualquier momento puedes cerrar sesión desde el menú lateral inferior izquierdo (en escritorio).

---

## 3. Pestaña *Productos e imágenes*

Esta pantalla muestra un resumen superior del inventario sincronizado (*Visibles en catálogo*, *Con imagen asignada*, *Ocultos al público*, *Agotados visibles*) y la hora de la última sincronización exitosa.

1. **Buscar un producto:** escribe el **nombre**, la **descripción original de Aspel** o el **código exacto (`CVE_ART`)** en la barra de búsqueda. También puedes filtrar por categoría, visibilidad (*Visible* / *Oculto*) o si ya tiene imagen.
2. **Ver detalle interno:** haz clic en cualquier fila (o en el botón **Ver**):
   - En computadora se muestra a la derecha; en celular o tableta se abre una ventana flotante.
   - Verás el código `CVE_ART` (con botón **Copiar**), la descripción original de Aspel, la categoría, la existencia numérica exacta y si está visible u oculto en la tienda.
3. **Subir, cambiar o quitar la fotografía:**
   - Haz clic en **Subir imagen** o **Cambiar o quitar imagen** dentro de la ficha del producto.
   - Arrastra una imagen **JPG, PNG o WebP** (máximo **5 MB**) o selecciónala desde tu equipo/teléfono.
   - Opcionalmente escribe un texto descriptivo corto y guarda.
   - Para volver a la imagen genérica de la tienda, usa la opción de eliminar imagen dentro del mismo diálogo.

---

## 4. Pestaña *Banners y anuncios*

Desde aquí se controla el carrusel principal superior (**Banner principal**) y las tarjetas informativas (**Anuncio**) de la tienda:

1. **Crear un banner o anuncio:**
   - Arrastra o selecciona la imagen (obligatoria para **Banner principal**; opcional para **Anuncio**).
   - Elige **Tipo** (`Banner principal` o `Anuncio`) y el número de **Orden** (`1`, `2`, `3`…).
   - Completa el **Título**, y de forma opcional el **Texto de apoyo**, la **Etiqueta breve** y las fechas **Publicar desde** / **Hasta** si deseas que solo aparezca en una promoción temporal.
   - Activa o desactiva el interruptor **Activar al guardar** y presiona **Guardar**.
2. **Editar, pausar o eliminar:**
   - Usa el interruptor **Activo** en la fila correspondiente para mostrar u ocultar al instante sin borrar el registro.
   - Haz clic en **Editar** para cambiar textos, orden o vigencia.
   - Haz clic en el ícono de basura para eliminarlo permanentemente.

---

## 5. Pestaña *Productos destacados*

Los productos destacados activos aparecen **al inicio del catálogo público** (con una etiqueta discreta de *Destacado*) cuando el cliente abre la tienda sin filtros ni ordenamiento manual.

1. **Agregar un destacado:** usa el buscador superior (*Buscar producto por nombre o código CVE_ART*) y presiona **Destacar** junto al producto deseado.
2. **Cambiar el orden:** usa las flechas **↑** y **↓** en cada fila activa para definir cuál aparece primero (`#1`, `#2`, `#3`…).
3. **Pausar o quitar:** usa el interruptor para activarlo/desactivarlo temporalmente, o el ícono de basura para retirarlo de la lista.

---

## 6. Evidencia visual de producción

- `[PENDIENTE]` Agregar capturas de pantalla de la consola `/admin` y del catálogo público ya desplegados con el dominio definitivo del negocio.
