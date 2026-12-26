# Arquitectura técnica

**Catálogo Web – Mini Super Nettes**  

## 1. Visión general

La solución separa la interfaz web, la API del backend y las bases de datos. El navegador nunca se conecta directamente a una base de datos. Frontend, backend y PostgreSQL se ejecutan como servicios de un mismo proyecto en Railway. Solo el frontend tiene dominio público: recibe las páginas y reenvía las solicitudes `/api/*` al backend por la red privada de Railway.

Aspel SAE permanece en la red del negocio y **no se expone a Internet**. Un agente de sincronización, que corre en esa red, lee SQL Server en modo de solo lectura y envía los datos a la API mediante conexiones HTTPS salientes.

```mermaid
flowchart TB
    C[Navegador del cliente]

    subgraph RW[Proyecto en Railway]
        F[Frontend<br/>Next.js + TypeScript<br/>dominio público HTTPS]
        B[Backend<br/>ASP.NET Core Web API<br/>solo red privada]
        PG[(PostgreSQL<br/>volumen con respaldos<br/>incluye las imágenes)]
    end

    subgraph NEG[Red del negocio]
        AG[Agente de sincronización<br/>proceso ligero]
        SS[(SQL Server<br/>Aspel SAE 7.0)]
    end

    C -->|HTTPS| F
    F -->|/api/* por red privada| B
    B <-->|Lectura y escritura| PG
    AG -->|Solo lectura| SS
    AG -->|HTTPS saliente, ruta /api/sync| F
```

**Flujo previsto:** el navegador solo conoce un dominio, el del frontend. Next.js sirve las páginas y reenvía las solicitudes bajo `/api/*` al backend usando su dirección interna (`<servicio>.railway.internal`). Así el backend no necesita dominio público y las cookies de sesión pertenecen a un único sitio. El agente de sincronización usa esa misma entrada pública, en una ruta protegida con su propia credencial.

## 2. Componentes y responsabilidades

| Componente               | Tecnología                                                  | Dónde corre                                           | Responsabilidad                                                                                                                      |
| ------------------------ | ----------------------------------------------------------- | ----------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------ |
| Frontend                 | Next.js con TypeScript                                      | Servicio en Railway (dominio público)                 | Interfaz pública del catálogo y panel administrativo. Consume la API y no se conecta directamente a las bases de datos.              |
| Backend                  | ASP.NET Core Web API (.NET 10, C#)                          | Servicio en Railway (red privada)                     | Lógica de negocio, autenticación, autorización, recepción de la sincronización, acceso a la base de datos y procesamiento de imágenes. |
| Base de la aplicación    | PostgreSQL 18 con Entity Framework Core y Npgsql            | Servicio de base de datos en Railway                  | Usuarios, roles, favoritos, imágenes de productos (metadatos y bytes), contenido del sitio y copia sincronizada de productos.        |
| Sistema de origen        | Aspel SAE 7.0 sobre SQL Server                              | Red del negocio                                       | Fuente oficial de códigos, descripciones, precios y existencias. Solo se consulta.                                                   |
| Agente de sincronización | Tarea programada de Windows que ejecuta un programa .NET 10 autocontenido (`sync-agent/`) | Servidor de la tienda, junto a SQL Server. En la tienda, que es controlador de dominio, corre como LOCAL SERVICE; en otro equipo, con una cuenta local dedicada sin privilegios de administrador | Lee SQL Server con una cuenta de solo lectura (`catalogo_lectura`) y, desde US-06, envía los datos a la API. No recibe conexiones entrantes. Ver [`sync-agent/README.md`](../sync-agent/README.md).                            |
| Imágenes                 | PostgreSQL (`bytea`), procesadas con SkiaSharp              | La base de la aplicación; el backend las sirve        | Una imagen por producto, en WebP de 800 px y sin metadatos. El backend la valida, la procesa y la sirve con una URL inmutable (sección 4.1). |
| HTTPS y dominio          | Dominio de Railway o dominio propio                         | Plataforma                                            | Railway emite y gestiona el certificado HTTPS del dominio público.                                                                   |

## 3. Separación de datos

| Dato                                        | Dónde vive                                       | Quién lo escribe                         |
| ------------------------------------------- | ------------------------------------------------ | ---------------------------------------- |
| Productos, precios y existencias originales | SQL Server de Aspel SAE (red del negocio)        | Aspel SAE; la aplicación solo lee.       |
| Copia de productos para el catálogo         | PostgreSQL (`products`)                          | Únicamente el proceso de sincronización. |
| Usuarios, roles y hashes de contraseñas     | PostgreSQL (ASP.NET Core Identity)               | Backend.                                 |
| Favoritos                                   | PostgreSQL (`favorites`)                         | Backend, por usuario.                    |
| Metadatos de imágenes de productos          | PostgreSQL (`product_images`)                    | Administradores mediante el backend.     |
| Bytes de las imágenes de productos          | PostgreSQL (`product_image_contents`)            | Administradores mediante el backend.     |
| Contenido del sitio y productos destacados  | PostgreSQL (`site_content`, `featured_products`) | Administradores mediante el backend.     |
| Registro de sincronizaciones                | PostgreSQL                                       | Backend, al recibir la sincronización.   |

Reglas:

- **SQL Server es la fuente oficial** de productos, precios y existencias. La aplicación nunca modifica esos datos.
- **Aspel SAE no se expone a Internet.** Solo el agente, desde la red del negocio, lo consulta.
- Las consultas públicas se realizan sobre la copia de PostgreSQL, no directamente sobre Aspel SAE.
- La copia de productos solo se modifica mediante la sincronización. Ni usuarios ni administradores editan los precios o las existencias desde el sitio.
- Las imágenes de productos se guardan en PostgreSQL: los metadatos en `product_images` y los bytes en `product_image_contents`, en la misma transacción (ver la decisión en la sección 9). No hay volumen de archivos.

## 4. Flujo de solicitudes del catálogo

El siguiente diagrama representa el flujo previsto. El navegador habla siempre con el frontend; las solicitudes `/api/*` se reenvían al backend por la red privada de Railway.

```mermaid
sequenceDiagram
    autonumber
    participant C as Navegador
    participant F as Frontend (Next.js)
    participant B as API (ASP.NET Core)
    participant P as PostgreSQL

    C->>F: GET /catalogo
    F-->>C: Página del catálogo

    C->>F: GET /api/products?page=1&pageSize=24
    F->>B: Reenvía por la red privada
    B->>P: Consulta paginada
    P-->>B: Productos y total
    B-->>F: 200 OK con JSON paginado
    F-->>C: Respuesta de la API
    C->>C: Muestra los productos
```

El listado siempre es paginado: la API no devuelve los aproximadamente 18.000 productos en una sola respuesta. Los parámetros `page` y `pageSize` controlan la página solicitada y el tamaño del listado.

Si durante la implementación se decide que Next.js consulte la API desde el servidor para renderizar páginas, se actualizará el diagrama para reflejar ese flujo adicional.

### 4.1 Imágenes de productos (US-16)

Un administrador asigna, reemplaza o quita la imagen de un producto. Un producto sin imagen muestra la imagen genérica.

```mermaid
sequenceDiagram
    autonumber
    participant A as Navegador (administrador)
    participant F as Frontend (Next.js)
    participant B as API (ASP.NET Core)
    participant P as PostgreSQL

    A->>A: Reduce la foto a 1600 px (canvas, WebP o JPEG)
    A->>F: PUT /api/admin/products/{id}/image (multipart, hasta 5 MB)
    F->>B: Reenvía por la red privada
    B->>B: Rol Admin, catalog:images:manage y CSRF
    B->>B: Valida el contenido, decodifica, 800 px, WebP sin EXIF
    B->>P: Metadatos y bytes en una transacción
    B-->>A: 201 o 200 con la URL nueva
    A->>F: GET /api/products/{id}/image/{sha256}
    F->>B: Reenvía
    B-->>A: image/webp, caché inmutable de 1 año
```

**API de administración** (`AdminProductImagesController`, ruta `api/admin/products/{productId}/image`). Exige rol `Admin` y `catalog:images:manage`; `PUT`, `PATCH` y `DELETE` pasan además por el filtro CSRF. Usa el `id` del producto, nunca el código de Aspel.

| Método | Cuerpo | Respuesta |
|---|---|---|
| `PUT` | `multipart/form-data`: `file` (obligatorio) y `altText` (opcional, hasta 255; vacío lo quita; si no se envía, al reemplazar se conserva) | `201` si no tenía imagen, `200` si se reemplazó. `{ productId, imageUrl, altText, width, height, sizeBytes, mimeType, updatedAt }` |
| `PATCH` | `{ "altText": string \| null }` | `200`; `404` si no tiene imagen |
| `DELETE` | — | `204`, también si ya no tenía imagen |
| `GET` | — | Los metadatos o `404` |
| `GET …/content` | — | Los bytes aunque el producto esté oculto (vista previa del panel), con `Cache-Control: private, no-store` |

Errores (`ProblemDetails.type`):

- `400`: `image-unsupported-format` (no es JPEG, PNG ni WebP: SVG, GIF, HEIC, texto…), `image-corrupt` (cortada, dañada o formulario incompleto), `image-too-many-pixels`, `image-too-small` e `image-missing`.
- `413`: `image-too-large`.
- `404`: el producto no existe. Un producto **oculto sí acepta imagen**.

**Procesamiento** (`ProductImageProcessor`, con SkiaSharp):

1. El formato se reconoce por el **contenido**, nunca por la extensión ni por el `Content-Type`. Solo JPEG, PNG y WebP; nunca SVG.
2. Antes de decodificar se leen las dimensiones del encabezado: máximo 8000 px por lado y 25 MP; mínimo 64 px. Una imagen diseñada para agotar la memoria se rechaza sin reservarla.
3. Se decodifica la imagen **completa**: un archivo cortado o dañado se rechaza.
4. Se aplica la orientación EXIF y se reduce el lado mayor a 800 px, sin agrandar nunca.
5. Se **vuelve a codificar siempre** a WebP con calidad 80. Así se pierden EXIF, GPS y cualquier contenido escondido en el archivo original. La transparencia se conserva.
6. Como máximo se procesan dos imágenes a la vez, para acotar la memoria.

El nombre del archivo del usuario no se guarda ni se usa: la imagen se identifica por el `id` del producto y el SHA-256 de los bytes procesados.

**Límites de tamaño.** El reenvío `/api/*` de Next.js trunca en silencio los cuerpos de más de 10 MB y corta a los 30 s ([deployment.md](deployment.md#7-límites-del-reenvío)).

- El navegador reduce la foto a 1600 px antes de subirla (unos cientos de KB) y no envía nada de más de 5 MB.
- El backend rechaza con `413` lo que pase de 5 MB, y con `400` un formulario o una imagen cortados.

**URL pública** (`GET /api/products/{id}/image/{sha256}`):

- Solo sirve la imagen **actual** de un producto **visible**; si no, `404`. Una URL vieja nunca entrega una imagen nueva.
- Encabezados: `Content-Type: image/webp`, `Cache-Control: public, max-age=31536000, immutable`, `ETag` (el hash; `If-None-Match` responde `304` sin leer los bytes), `X-Content-Type-Options: nosniff` y `Content-Security-Policy: default-src 'none'; sandbox`.
- `/api/products` y `/api/favorites` devuelven esa URL en `imageUrl` y el texto alternativo en `imageAlt`. Para un favorito cuyo producto quedó oculto, los dos son `null`.
- En el frontend, `next/image` la muestra con `unoptimized`. Ya llega reducida, y el optimizador de Next volvería a pedirla por `/api`, gastaría CPU en el contenedor del frontend y guardaría la caché en un disco efímero.

**Reemplazo sin basura.**

- La imagen se procesa antes de abrir la transacción.
- Dentro de la transacción, un `INSERT … ON CONFLICT (product_id) DO UPDATE` en `product_images` y un upsert en `product_image_contents` se confirman juntos. Si algo falla, el producto conserva la imagen anterior.
- Dos subidas simultáneas no chocan: gana la última.

**La sincronización no toca las imágenes.** Nunca borra productos, así que un producto oculto conserva su imagen y la vuelve a mostrar si reaparece.

## 5. Flujo de sincronización con Aspel SAE

**Propuesta.** Como el backend ya no está en la red del negocio, no se conecta a SQL Server. La sincronización la inicia el **agente**, que lee SQL Server con una cuenta de solo lectura y envía los datos a la API por HTTPS, en lotes pequeños. El backend valida los datos y los aplica a PostgreSQL de manera consistente.

```mermaid
flowchart TD
    START[Agente: iniciar sincronización] --> READ[Consultar SQL Server<br/>solo lectura<br/>INVE01 y PRECIO_X_PROD01]
    READ --> BATCH[Preparar lotes pequeños]
    BATCH --> SEND[Enviar los lotes a la API<br/>HTTPS + credencial propia]
    SEND --> STAGE[API valida y guarda los lotes<br/>en un área de preparación]
    STAGE --> OK{¿Todos los lotes<br/>recibidos y válidos?}

    OK -->|Sí| APPLY[API aplica los cambios en PostgreSQL<br/>en una sola transacción]
    APPLY --> SUCCESS[Registrar ejecución exitosa<br/>y hora de finalización]

    OK -->|No| ERROR[Registrar fallo y detalles<br/>sin exponer datos sensibles]
    APPLY -->|Error al aplicar cambios| ERROR

    SUCCESS --> END[Fin]
    ERROR --> PRESERVE[Conservar la última versión<br/>válida del catálogo]
    PRESERVE --> END
```

Reglas iniciales propuestas:

- **Conexión solo saliente:** el agente inicia todas las conexiones. No se abre ningún puerto de SQL Server ni de la red del negocio hacia Internet.
- **Credencial propia:** el agente se autentica con una clave dedicada a la sincronización, distinta de las cuentas de usuario. Se guarda como secreto, se puede rotar y se transmite solo por HTTPS. La ruta de sincronización rechaza cualquier otra credencial.
- **Frecuencia inicial:** cada 15 minutos (una tarea programada que arranca, sincroniza y termina, sin proceso residente), sujeta a validación con el negocio y a pruebas de carga.
- **Una sola ejecución a la vez:** evitar que se solapen dos sincronizaciones.
- **Lotes pequeños e idempotentes:** reintentar un lote no debe duplicar productos (actualización por código de producto).
- **Aplicación consistente:** el catálogo solo cambia cuando todos los lotes se recibieron y validaron, y se aplican en una transacción. Un error no deja el catálogo parcialmente actualizado.
- **Conservar datos válidos:** si la lectura, el envío, la validación o la aplicación falla, se registra el error y se conserva la última versión válida del catálogo.
- **Registro de ejecución:** guardar inicio, fin, resultado y, cuando sea posible, la cantidad de registros procesados y un resumen del error.
- **Última sincronización exitosa:** la fecha se mostrará al usuario (US-12). Si el agente deja de reportar, el sitio mostrará el aviso de datos desactualizados.
- **Permisos mínimos:** la conexión a SQL Server usa una cuenta con permisos de solo lectura.

### 5.1 Protocolo (US-06)

Rutas bajo `/api/sync`, por el dominio del frontend y el reenvío `/api/*`. Todas exigen el encabezado `X-Sync-Agent-Key`. El backend guarda solo el hash SHA-256 de la llave (`Sync__AgentKeyHashes`) y lo compara en tiempo constante; sin la llave correcta responde `401` sin detalles y no cambia nada.

| Paso | Ruta | Qué hace |
|---|---|---|
| Comprobar | `GET /api/sync/ping` | La API responde y la llave es válida (lo usa `SyncAgent --test`). |
| Iniciar | `POST /api/sync/runs` `{runId, itemCount, inventoryHash, agentVersion}` | Crea la corrida en `running` (`201`). El agente genera `runId`, así que reintentar es idempotente. Si la huella coincide con la última corrida completa de menos de 24 h, la registra como `unchanged` (`200`) y el agente no envía nada. Marca como fallidas las corridas abandonadas (más de 15 min en `running`) y borra las `unchanged` de más de 30 días. Otra corrida reciente en curso: `409`. |
| Enviar lotes | `POST /api/sync/runs/{runId}/batches` `{sequence, items:[{code, description, stock, status, price}]}` | Guarda el lote **tal como llega** en `sync_run_items` (`204`). Lotes de 1000, máximo 2000 y 4 MB. Reenviar una secuencia la reemplaza. Un código repetido en la corrida la deja `failed` (`400`). |
| Completar | `POST /api/sync/runs/{runId}/complete` `{itemCount, batchCount}` | En **una transacción**: comprueba que llegó todo, aplica el freno de seguridad, hace upsert por código exacto, desactiva los activos que no vinieron, llena `sync_runs` y borra la preparación. Devuelve el resumen (`read`, `inserted`, `updated`, `deactivated`, `rejected`, `rejectedCodes`). Un reintento devuelve el mismo resumen. |
| Abortar | `POST /api/sync/runs/{runId}/abort` `{reason}` | El agente abandona la corrida (`204`): queda `failed`. |

Reglas al completar:

- **Reglas comerciales** ([business-rules.md](business-rules.md)): `is_active` solo con `STATUS = 'A'`; precio redondeado a 2 decimales, `0` si no hay; `display_name` vacío si la descripción es vacía o `NULL`; categoría y nombre se **recalculan en cada corrida para todo artículo recibido** y se escriben solo si difieren de lo guardado (ver «Reglas de catálogo y despliegues» abajo).
- **Rechazos por artículo:** un código vacío o de más de 50 caracteres, o un valor fuera del rango de las columnas, no bloquea la corrida: el artículo se cuenta como rechazado y, si ya existía, no se toca (tampoco se desactiva).
- **Freno de seguridad:** si la corrida no trae artículos, o desactivaría más del 10 % de los activos y más de 20, no se aplica **nada** (ni los precios), la corrida queda `failed` y la respuesta es `422 sync-safety-brake`. Así una lectura vacía o parcial de Aspel no oculta el catálogo.
- **Conteo incompleto** (artículos o lotes que no cuadran): `422 sync-count-mismatch`, sin cambios.
- **La transacción no depende de la conexión del cliente.** El reenvío de Next.js corta a los 30 s; si un corte revirtiera la transacción, la primera carga nunca terminaría. Completar unos 18 500 artículos tarda de 6 a 7 s.
- Solo cambian `synced_at` y `updated_at` de los productos que realmente cambiaron.
- **Bajas por `STATUS`:** los productos que pasan de activo a `STATUS ≠ 'A'` se cuentan en `sync_runs.products_deactivated_by_status`; desde `Sync:StatusDeactivationWarningCount` (100) se escribe una advertencia en el log. **No frena**: es una decisión explícita en Aspel y reversible, y frenar detendría también precios y existencias. Lo que frena es que los productos dejen de venir (arriba).

#### Reglas de catálogo y despliegues (US-07)

Cambiar `categories.json`, `display-dictionary.json` o el código del categorizador debe reflejarse en los productos ya guardados. Hay dos mecanismos que se complementan:

1. **`seed` (pre-deploy de Railway, después de `migrate`)** deja `categories` y `category_rules` iguales al JSON y **recategoriza y recalcula el nombre de todos los productos**, en la misma transacción. Antes toma un bloqueo que impide escribir en `products` (las lecturas del catálogo público siguen funcionando) y espera hasta 60 s a una sincronización en curso. Solo escribe las filas que cambian; no toca `synced_at`.
2. **Cada corrida completa** recalcula nombre y categoría de todo artículo recibido y escribe solo si difieren.

**Huella de las reglas.** Es el SHA-256 de cuatro partes: el texto de `categories.json`, el de `display-dictionary.json`, `CatalogRulesFingerprint.AlgorithmVersion` y el valor de la variable `RAILWAY_GIT_COMMIT_SHA` **si existe** (Railway la define en cada despliegue; en local y en el CI no existe y se ignora). Cada corrida completa guarda su huella en `sync_runs.rules_fingerprint`, y una corrida solo se acepta como «sin cambios» si la última completa tiene la huella actual. Consecuencias:

- **Cada despliegue en Railway fuerza una corrida `full`** (el commit cambia la huella), sin tener que acordarse de subir `AlgorithmVersion`. Un redeploy del mismo commit no fuerza nada; un *Rollback* sí, porque el commit cambia.
- En local o si algún día no se despliega en Railway, depende de `AlgorithmVersion`: hay que subirla a mano si cambia el código del categorizador sin que cambie ningún JSON.
- Para el agente es una respuesta normal (`201` en lugar de `200 unchanged`). No cambia su contrato.

**La carrera del despliegue.** El pre-deploy (`migrate && seed`) corre con el código nuevo mientras el contenedor viejo sigue atendiendo hasta que Railway cambia el tráfico. Si en ese intervalo el agente completa una corrida en el contenedor viejo:

| Cuándo completa la corrida vieja | Qué pasa |
|---|---|
| Antes de que `seed` tome el bloqueo | `seed` ve sus datos y los corrige. |
| Mientras `seed` espera o va a tomar el bloqueo | `seed` espera a que confirme (unos 6 s) y después corrige. Sin interbloqueo. |
| Después de `seed`, antes del cambio de contenedor | Los productos nuevos o con descripción modificada en esa corrida quedan con las reglas **viejas**. La corrida queda con `rules_fingerprint = NULL` (el código viejo no conoce la columna), así que la siguiente corrida es completa por fuerza y, al recalcular siempre, corrige esas filas en un ciclo (15 min). |

La migración de US-07 es compatible con el contenedor viejo: `products_deactivated_by_status` tiene `DEFAULT 0` y `rules_fingerprint` admite `NULL`, así que los `INSERT` y las lecturas del código anterior siguen funcionando.

Las tablas y los campos de Aspel SAE (`INVE01`, `PRECIO_X_PROD01`, `STATUS`, `CVE_PRECIO = 1`) se definen en [`business-rules.md`](business-rules.md); la consulta se verifica contra la base real en US-05.

### 5.2 Qué productos ve el cliente

La sincronización **guarda** todos los artículos de Aspel; la **visibilidad** no se guarda: la calcula la API pública en cada consulta (`PublicCatalogQueries.WhereVisible`, usada por `/api/products`, la imagen pública y `/api/favorites`) según [`business-rules.md`](business-rules.md#2-estado-y-visibilidad). Un producto se muestra solo si cumple **las cuatro** condiciones:

| Condición | Se guarda como | Un artículo que no la cumple |
|---|---|---|
| Activo: `STATUS = 'A'` y sigue viniendo de Aspel | `is_active = true` | `STATUS = 'B'` (o cualquier otro valor) o que deja de venir: `is_active = false`. Se conserva, no se borra |
| Precio mayor que 0 | `public_price > 0` | Sin precio o con precio 0: `public_price = 0` |
| Precio menor que 100 000 | `public_price < 100 000` | Se guarda tal cual, pero no se muestra. **Límite pendiente de validación con el negocio** |
| Nombre para mostrar no vacío | `display_name <> ''` | Descripción vacía, nula o con el texto `NULL`: `display_name = ''` |

- **Un cambio de estado en Aspel** (`A` → `B` o al revés) se refleja en la siguiente sincronización: el artículo sigue viniendo, se cuenta como *actualizado* (no como *desactivado*, que son los que dejan de venir) y se oculta o reaparece. Lo cubre una prueba de integración.
- **Limitación: «sin precio en la lista» y «precio 0» quedan iguales.** El agente los distingue al leer (`--test` informa «Activos sin precio en la lista» y «Activos con precio 0» por separado), pero la API guarda **0.00 en los dos casos** y PostgreSQL no conserva cuál fue. Ninguno de los dos se muestra. En la primera lectura de la tienda (2026-11-24) hubo 120 activos con precio 0 que **no aparecen en el catálogo** hasta que el negocio les ponga precio en la lista 1 de Aspel; al corregirlos, la siguiente sincronización los hace visibles sin hacer nada más.
- Los productos agotados **sí** se muestran, marcados como agotados (`stock <= 0`); la cantidad nunca se expone.

**Búsqueda y filtros (US-11).** `GET /api/products` acepta, además de `page`, `pageSize`, `sort` y `order`:

| Parámetro | Regla |
|---|---|
| `search` | Texto a buscar en `display_name`, sin distinguir mayúsculas ni acentos; cada palabra debe aparecer. Menos de 2 caracteres: se ignora. Más de 100 caracteres o 6 palabras: `400` |
| `category` | Slug de la categoría. Un slug inexistente responde `400` (`errors.category`); una categoría sin productos visibles, `200` con lista vacía |
| `available` | `true`: solo disponibles; `false`: solo agotados; omitido: todos. Otro valor: `400` |
| `sort` | `name`, `price` o `relevance`. Sin `sort`: relevancia si hay búsqueda; si no, `name`. `relevance` sin búsqueda, o con `order=asc`, responde `400` |

`WhereVisible` se aplica siempre antes de los filtros y `totalCount` refleja los filtros.

**Cantidad de productos.** El sitio no le dice al cliente cuántos productos hay en el catálogo ni en cada categoría ([`business-rules.md`](business-rules.md#7-qué-se-muestra-públicamente)). `GET /api/categories` devuelve solo `slug` y `name`. `GET /api/products` conserva `totalCount` porque la paginación lo necesita (el sitio muestra «Página X de Y», no el número de productos). La búsqueda usa `ILIKE` sobre `public.f_unaccent(display_name)`, la misma expresión del índice `ix_products_display_name_search` ([`database-schema.md`](database-schema.md)). En el sitio, los filtros viajan en la URL: `?q=&categoria=&disponibilidad=disponibles|agotados&orden=&pagina=`.

**Actualidad de las existencias (US-12).** `GET /api/catalog/status` (`Cache-Control: no-store`) devuelve `{ lastSyncedAt, isStale, staleAfterMinutes }` tomando `finished_at` de la última fila de `sync_runs` con `status = 'succeeded'` (incluye corridas `full` y `unchanged` e ignora intentos `failed` o `running`, usando el índice `(status, finished_at)`). Si no existe ninguna sincronización exitosa o transcurrieron más de `Sync:StaleAfterMinutes` (`45` minutos por defecto, equivalente a tres ciclos de 15 minutos sin reporte del agente), `isStale` pasa a `true` y el catálogo muestra un aviso destacado; en todos los estados se indica al usuario que la disponibilidad puede variar en tienda y no reserva mercancía.

**Alternativas descartadas:**

| Alternativa                                                    | Motivo                                                                                                                           |
| -------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| Que el backend en Railway se conecte directamente a SQL Server | Exigiría exponer SQL Server a Internet, aunque se limite por IP. Contradice el objetivo de no exponer puertos de bases de datos. |
| VPN o túnel entre Railway y la red del negocio                 | Funciona, pero añade configuración de red y software en ambos lados, y más puntos de fallo.                                      |

## 6. Autenticación y autorización

**Implementación adoptada (US-13):**

- **Identidad:** ASP.NET Core Identity sobre PostgreSQL (`users`, `roles`, `user_roles`). Las contraseñas nunca se almacenan en texto plano: se guardan únicamente como hashes PBKDF2-HMAC-SHA512 con sal aleatoria (`PasswordHasher<AppUser>`). Se exige un mínimo de 8 caracteres, máximo de 128 (para evitar denegación de servicio en el cálculo del hash), al menos una letra, un número y 4 caracteres distintos.
- **Sesión mediante cookies seguras (se descarta JWT):** como el navegador solo habla con el dominio del frontend y Next.js reenvía `/api/*`, frontend y API comparten sitio. La sesión usa una cookie cifrada con llaves de Data Protection persistidas en PostgreSQL (`data_protection_keys`), con atributos `HttpOnly`, `SameSite=Lax` y `Path=/`:
  - En `Development`: `nettes.auth` (`CookieSecurePolicy.SameAsRequest`, compatible con `http://localhost`).
  - En `Production`: `__Host-nettes.auth` (`CookieSecurePolicy.Always`, sin `Domain`, obligando a HTTPS e impidiendo que subdominios sobrescriban la cookie).
  - Expiración deslizante de 7 días (`Auth:SessionExpireHours = 168`) y revalidación periódica contra PostgreSQL (`SecurityStamp` e `IsActive`, cada 5 min por defecto) para invalidar sesiones de cuentas desactivadas o cerradas.
- **Cabeceras de proxy inverso (`UseForwardedHeaders`):** el backend restaura `X-Forwarded-Proto`, `X-Forwarded-For` y `X-Forwarded-Host` aceptando hasta 2 saltos (`ForwardLimit = 2`: borde HTTPS de Railway → frontend Next.js → backend) únicamente desde loopback y redes privadas (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `fc00::/7`, incluyendo direcciones IPv4 mapeadas en IPv6). Cualquier cabecera enviada desde una IP pública no confiable se ignora.
- **Protección contra CSRF (`SameSite=Lax` + `CsrfValidationFilter`):** en todos los métodos que modifican estado (`POST`, `PUT`, `PATCH`, `DELETE`), además de `SameSite=Lax`, el backend verifica automáticamente los encabezados estándar del navegador (`Sec-Fetch-Site`, `Origin` y `Referer`) contra el host del sitio, bloqueando peticiones de otros orígenes con `403 ProblemDetails` (`auth-csrf-rejected`) sin requerir cookies ni encabezados manuales adicionales. `/api/sync` queda excluido porque autentica con `X-Sync-Agent-Key`.
- **Mitigación contra enumeración y fuerza bruta:**
  - `POST /api/auth/login` devuelve el mismo `401 ProblemDetails` (`auth-invalid-credentials`) tanto si el correo no existe como si la contraseña falla o `is_active = false`, ejecutando una verificación PBKDF2 ficticia cuando el correo no existe para evitar diferencias notorias de tiempo.
  - Bloqueo temporal de cuenta (`Lockout`): tras 5 intentos fallidos consecutivos (`Auth:MaxFailedAccessAttempts`), la cuenta se bloquea durante 15 minutos (`Auth:LockoutMinutes`) y responde `429 Too Many Requests` (`auth-account-locked`).
- **Rutas de autenticación (`/api/auth`):**
  - `POST /api/auth/register` → registra `{ email, password }`, asigna exclusivamente el rol `User` dentro de una transacción e inicia sesión (`201 Created` con `{ id, email, roles, permissions }`; `409 auth-duplicate-email` si ya existe).
  - `POST /api/auth/login` → autentica `{ email, password, rememberMe }` y emite cookie de sesión (`200 OK`).
  - `POST /api/auth/logout` → invalida la cookie de sesión (`204 No Content`).
  - `GET /api/auth/me` → devuelve `{ id, email, roles, permissions }` de la sesión activa o `401 ProblemDetails` (sin redirecciones HTML `302`).
- **Roles, privilegios y protección administrativa (`/api/admin/*`):**
  - Roles sembrados en PostgreSQL: `User` (`favorites:manage`) y `Admin` (`admin:access`, `catalog:images:manage`, `catalog:featured:manage`, `site:content:manage` y `favorites:manage`).
  - `AdminRouteConvention` aplica automáticamente el guard `[RequireAdmin]` a todo controlador bajo `api/admin/*` y bloquea en el arranque cualquier intento de usar `[AllowAnonymous]` en rutas administrativas.
  - En cada operación administrativa el backend verifica que exista sesión autenticada (`401 auth-unauthenticated` si falta o si la cuenta fue desactivada en PostgreSQL) y que el usuario conserve actualmente el rol `Admin` en PostgreSQL (`403 auth-forbidden` si es `User` o si su rol fue revocado), además del privilegio específico cuando se usa `[RequireAdminPermission(...)]`.
  - `GET /api/admin/access` permite verificar desde el backend el acceso y los privilegios administrativos activos.
  - **Contenido del sitio y destacados (US-18):**
    - Público: `GET /api/site-content` (banners y promociones activos dentro de su ventana de vigencia `startAt`/`endAt`, con filtro opcional `?type=banner|promotion`), `GET /api/site-content/{id}/image/{sha256}` (imagen WebP inmutable, máximo 1600 px) y `GET /api/featured` (productos destacados activos cuyo producto cumple `WhereVisible`).
    - Administrativo: `/api/admin/site-content` (`GET`, `POST`, `PUT`, `PUT /image`, `DELETE /image`, `DELETE` con permiso `site:content:manage`) y `/api/admin/featured` (`GET`, `POST`, `PATCH /{id}`, `PUT /reorder`, `DELETE /{id}` con permiso `catalog.featured.manage`).
  - **Panel administrativo de inventario (`/admin` y `/api/admin/products`, US-17):**
    - `GET /api/admin/products` lista de forma paginada todos los productos sincronizados (incluidos ocultos e inactivos) con búsqueda por código `CVE_ART`, nombre o descripción original de Aspel y filtros por categoría, visibilidad (`all` | `visible` | `hidden`) imagen (`hasImage`) y destacados (`featured`, que sin `sort` explícito ordena por la posición en la página principal), devolviendo `Cache-Control: private, no-store`.
    - `GET /api/admin/products/{id}` expone `code`, `description`, `stock`, motivo de visibilidad e imagen administrativa (`AdminProductDto`) únicamente a cuentas `Admin`.
    - `GET /api/admin/products/categories` y `GET /api/admin/products/summary` proveen conteos por categoría, cobertura de imágenes y vigencia de sincronización para la consola `/admin`.
- **Primera cuenta administradora (sin mecanismo público):**
  - No existe ningún endpoint HTTP público ni campo en registro para otorgarse `Admin`.
  - La cuenta se registra normalmente en el sitio (quedando como `User` con su contraseña hasheada) y se promueve únicamente por consola en el servidor mediante `dotnet backend.dll admin promote <correo>`.
- **Favoritos por usuario (`/api/favorites`):**
  - Todas las rutas exigen sesión activa (`401` sin sesión) y filtran estrictamente por el `user_id` de la cookie actual:
    - `GET /api/favorites` → lista los favoritos del usuario autenticado en orden descendente de guardado, sin exponer `code`, `description` ni `stock`. Si un producto guardado quedó oculto posteriormente (`is_active = false`, `public_price <= 0`, `public_price >= 100000` o `display_name` vacío), se devuelve con `isVisible = false`, `availabilityStatus = "unavailable"` y `price = null` para mostrarlo como *"No disponible"*.
    - `POST /api/favorites/{productId}` → verifica que el producto exista y sea visible (`404` si no existe o está oculto) e impide duplicados por usuario y producto (`409 favorite-already-exists` + llave primaria compuesta `(user_id, product_id)`).
    - `DELETE /api/favorites/{productId}` → elimina de forma idempotente el favorito de la lista del usuario actual (`204 No Content`), incluso si el producto ya quedó oculto.
- **Dominio:** los dominios gratuitos `*.up.railway.app` son adecuados para pruebas; para la entrega conviene un dominio propio del negocio.
- **Agente de sincronización:** usa su propia credencial (sección 5) y no tiene sesión de usuario ni rol `Admin`.

### 6.1 Protección contra tráfico masivo y Rate Limiting

Para prevenir ataques de denegación de servicio (DoS), consumo desmedido de recursos en Railway y *scraping* automatizado de los 18.000 productos:

- **Middleware nativo de ASP.NET Core:** Se configura un límite global por dirección IP de **100 peticiones/minuto**.
- **Protección del Catálogo (`CatalogSearchPolicy`):** Las rutas de consulta y búsqueda `/api/products` se restringen a un tope de **30 peticiones/minuto por IP**.
- **Agente de Sincronización:** La ruta `/api/sync` estará excluida del limiter público y usará una política dedicada basada en la credencial propia del agente.
- **Capa de Proxy (Cloudflare):** Se recomienda usar Cloudflare (Plan Gratuito) como DNS/Proxy frente a Railway para filtrar bots maliciosos y almacenar en caché imágenes y recursos estáticos antes de que lleguen a los servidores.

---

## 7. Riesgos de despliegue en Railway

| Riesgo                                                                                                 | Mitigación                                                                                                                                                                                                                                         |
| ------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Costo: Railway cobra por uso y, tras el crédito de prueba, requiere un plan de pago                    | Definir quién paga, revisar los precios vigentes, configurar alertas o límites de uso y estimar el consumo antes de la Semana 9.                                                                                                                   |
| Método de pago internacional y titularidad de la cuenta                                                | Confirmar con anticipación quién abre la cuenta y cómo se paga; acordar cómo se traspasa el proyecto al negocio al terminar.                                                                                                                       |
| Datos de usuarios (correos, hashes de contraseña) alojados en un proveedor externo                     | Informar al negocio y al docente, guardar solo los datos necesarios y mantener las contraseñas con hash.                                                                                                                                           |
| El agente depende de una máquina del negocio que debe estar encendida                                  | Instalarlo como tarea programada con disparador al encender el servidor y repetición cada 15 minutos, mostrar el aviso de datos desactualizados (US-12) y documentar cómo reiniciarlo.                                                                                                                   |
| Robo o filtración de la credencial de sincronización                                                   | Guardarla como secreto, rotarla, limitar el tamaño de lote y validar los datos recibidos.                                                                                                                                                          |
| Pérdida de datos                                                                                       | Activar los respaldos programados del volumen de PostgreSQL (que incluye las imágenes) y mantener además un `pg_dump` periódico guardado fuera de Railway (US-20). Los respaldos de volumen viven en el mismo proyecto: no protegen contra borrar el proyecto. |
| Las imágenes hacen crecer la base                                                                      | Se guardan reducidas (WebP de 800 px, unos 50 KB). Aun con una imagen por cada producto del catálogo serían unos 0,9 GB (1,85 GB en el peor caso) de los 5 GB del volumen (sección 9). Medir el tamaño de la base después de las primeras cargas. |
| El sistema de archivos de los contenedores no es persistente                                           | Guardar todo lo que deba conservarse en PostgreSQL. El backend no escribe archivos.                                                                                                                                                                |
| Una imagen subida con contenido malicioso                                                              | Validación por el contenido, límite de píxeles antes de decodificar, recodificación a WebP, `nosniff` y CSP `sandbox` (sección 4.1). SkiaSharp trae su propia libwebp: hay que mantener el paquete actualizado ([deployment.md](deployment.md#imágenes-de-productos-us-16)). |
| .NET requiere un `Dockerfile` en Railway; el servicio debe escuchar en `0.0.0.0` y en el puerto `PORT` | Incluir el `Dockerfile` del backend y configurar `ASPNETCORE_URLS`; probar el despliegue temprano.                                                                                                                                                 |
| Exposición accidental de PostgreSQL                                                                    | No habilitar el proxy TCP público de la base de datos; el acceso es por la red privada.                                                                                                                                                            |
| Latencia desde Honduras                                                                                | Elegir la región de Railway más cercana disponible.                                                                                                                                                                                                |
| Disponibilidad de la plataforma y cambios de precios o planes                                          | Documentar cómo reconstruir el entorno y mantener los respaldos fuera de Railway.                                                                                                                                                                  |
| Acceso del equipo al proyecto de Railway                                                               | Verificar si el plan permite invitar al otro integrante; documentar quién tiene acceso.                                                                                                                                                            |
| El agente no debe afectar a Aspel SAE                                                                  | Consultas de solo lectura, ligeras y con intervalo moderado.                                                                                                                                                                                       |

## 8. Convenciones

**Propuestas iniciales**, a confirmar entre los integrantes.

### Nombres

| Elemento                        | Convención                                        | Ejemplo                             |
| ------------------------------- | ------------------------------------------------- | ----------------------------------- |
| Clases y métodos en C#          | PascalCase                                        | `ProductsController`                |
| Tablas y columnas en PostgreSQL | `snake_case`, tablas en plural cuando corresponda | `product_images`                    |
| JSON de la API                  | camelCase                                         | `productCode`                       |
| Rutas de la API                 | Minúsculas, sustantivos en plural                 | `/api/products/{code}`              |
| Componentes de React            | PascalCase                                        | `ProductCard`                       |
| Ramas de funcionalidades        | `feature/<issue>-<descripcion>`                   | `feature/20-catalogo-publico`       |
| Ramas de corrección             | `fix/<issue>-<descripcion>`                       | `fix/23-error-filtro-productos`     |
| Ramas de documentación          | `docs/<issue>-<descripcion>`                      | `docs/30-documentar-instalacion`    |
| Ramas de mantenimiento          | `chore/<issue>-<descripcion>`                     | `chore/10-setup-entorno`            |
| Commits                         | Conventional Commits, en inglés                   | `feat(catalog): add product search` |

Los nombres de ramas y los mensajes de commit se escribirán en inglés, en minúsculas cuando corresponda y usando guiones para separar palabras en las ramas. Los títulos, descripciones y criterios de aceptación de las Issues pueden permanecer en español.

### Respuestas HTTP

| Código                      | Cuándo                                                                                                    |
| --------------------------- | --------------------------------------------------------------------------------------------------------- |
| `200 OK`                    | Consulta o actualización correcta con respuesta.                                                          |
| `201 Created`               | Recurso creado correctamente.                                                                             |
| `204 No Content`            | Operación correcta sin cuerpo (por ejemplo, quitar un favorito).                                          |
| `400 Bad Request`           | Datos de entrada inválidos.                                                                               |
| `401 Unauthorized`          | No hay sesión válida.                                                                                     |
| `403 Forbidden`             | Hay sesión, pero no permiso suficiente.                                                                   |
| `404 Not Found`             | El recurso no existe.                                                                                     |
| `409 Conflict`              | Conflicto con el estado actual (por ejemplo, un favorito duplicado, si la API define ese comportamiento). |
| `422 Unprocessable Entity`  | La solicitud es válida pero no se puede aplicar (por ejemplo, el freno de seguridad de la sincronización). |
| `429 Too Many Requests`     | El cliente superó la cantidad de peticiones permitidas por minuto (Rate Limit excede la política activa). |
| `500 Internal Server Error` | Error inesperado, sin detalles internos en la respuesta.                                                  |

- Los errores usarán el formato estándar `ProblemDetails`.
- Las respuestas nunca incluirán credenciales, cadenas de conexión ni trazas internas.
- Los listados usarán paginación con `page` y `pageSize`, y devolverán `items`, `page`, `pageSize` y `totalCount`.

## 9. Decisiones registradas

| Decisión                                                             | Motivo / estado                                                                              |
| -------------------------------------------------------------------- | -------------------------------------------------------------------------------------------- |
| .NET 10 (LTS) para el backend                                        | Versión objetivo del proyecto; verificar disponibilidad y soporte antes del despliegue.      |
| Hospedar frontend, backend y PostgreSQL en Railway (**propuesta**)   | No cargar la máquina virtual del negocio. Requiere confirmación del docente y del negocio.   |
| Agente de sincronización en la red del negocio (**propuesta**)       | Mantener Aspel SAE fuera de Internet. Solo hace conexiones salientes.                        |
| Backend sin dominio público; solo el frontend es público             | Un único punto de entrada y cookies de un solo sitio.                                        |
| PostgreSQL 18                                                        | Misma versión mayor en desarrollo y producción (Railway usa la 18.7).                        |
| Docker Compose solo para desarrollo                                  | Se utiliza para levantar PostgreSQL localmente y, con el perfil `sqlserver`, un SQL Server de prueba para el agente.                                              |
| Secretos con User Secrets (local) y variables del servicio (Railway) | No guardar credenciales en el repositorio.                                                   |
| Merge con squash y revisión del otro integrante                      | Mantener un historial de `main` claro y revisar los cambios antes de integrarlos.            |
| Agente como tarea programada y no como servicio de Windows | El servidor de la tienda tiene 4 GB de RAM compartidos con SQL Server, Aspel y el controlador de dominio: una tarea no ocupa memoria entre ejecuciones. El estado se guarda en disco (`sync-state.json`). |
| Cuenta local dedicada para el agente, con el derecho de inicio de sesión por lotes | Mínimo privilegio: la cuenta solo lee el programa y solo escribe en `data\`. Windows no concede ese derecho por sí solo: el instalador lo concede y el desinstalador lo quita. |
| En un controlador de dominio (el servidor de la tienda), el agente corre como LOCAL SERVICE | Un controlador de dominio no tiene cuentas locales: crear la cuenta dedicada la crearía en el dominio. LOCAL SERVICE no tiene contraseña y tiene privilegios mínimos. La tarea se registra con `ProcessTokenSidType = Unrestricted` y los permisos NTFS se dan al **SID propio de la tarea** (`NT TASK\NettesSyncAgent-Sincronizacion`, `S-1-5-87-…`), no a LOCAL SERVICE: otros servicios con esa cuenta no pueden leer la configuración (contraseña de `catalogo_lectura` y llave del agente). Opcional a futuro: una gMSA. Ver `sync-agent/README.md`. |
| Lectura con el aislamiento por defecto (READ COMMITTED) y sin `NOLOCK` | `NOLOCK` puede devolver filas duplicadas u omitidas; con unas 18 mil filas la lectura dura milisegundos. No se modifica la configuración de la base de Aspel. |
| SDK de .NET 10 fijado en `sync-agent/global.json` | Lo que se compila en cada equipo es lo que ejecuta el CI. |
| Envío completo en cada corrida en lugar de envío incremental (US-07) | El inventario completo son ~18 665 artículos, ~2 MB en 19 lotes, y completar tarda entre 5 y 9 s medido en local según la carga de la máquina (menos de los 30 s del reenvío). Cada corrida es una reconciliación completa: las bajas se detectan por ausencia, sin una lista de bajas que una lectura parcial pueda corromper, y no hay un archivo de huellas en el agente que mantener coherente con la base. La API decide si algo cambió comparando la huella del inventario. Costo: unos 2 MB por corrida con cambios. Las cifras reales de Railway (duración y proporción `full`/`unchanged`) se anotan en #15 después de la instalación. |
| Sincronización periódica con Aspel SAE                               | Evitar que las consultas públicas dependan directamente de SQL Server.                       |
| Imágenes de productos en PostgreSQL (`bytea`) y no en un volumen de Railway (US-16) | **Por qué no un volumen:** Railway monta los volúmenes como root, así que el backend tendría que correr como root (`RAILWAY_RUN_UID=0`); un servicio con volumen se detiene en cada redeploy (hoy los despliegues no tienen caída y el agente sincroniza cada 15 min); y el volumen se respalda aparte de la base. **En PostgreSQL:** el backend sigue sin privilegios, los despliegues no tienen caída, las imágenes se respaldan con la base (US-20) y reemplazar es una sola transacción. **Tamaño:** WebP de 800 px con calidad 80, unos 50 KB de media y 100 KB en el peor caso. 500 imágenes ≈ 25–50 MB; 2000 ≈ 100–200 MB; una por cada uno de los ~18 500 productos ≈ 0,9–1,85 GB, menos del 40 % del volumen de 5 GB del plan Hobby. Los bytes van en una tabla aparte (`product_image_contents`) para que EF no los cargue al leer los metadatos. Si algún día hicieran falta varias imágenes grandes por producto, convendría un almacenamiento de objetos, no un volumen. |
| SkiaSharp (MIT) para procesar imágenes                               | ImageSharp usa la Six Labors Split License: es Apache 2.0 solo bajo condiciones (código abierto, dependencia transitiva o ingresos menores a 1 M USD) y, si no, exige licencia comercial. Para un proyecto que pasa a la tienda, MIT no deja dudas. Se usa `SkiaSharp.NativeAssets.Linux.NoDependencies`, que no necesita fontconfig ni freetype en Ubuntu 24.04; por eso el backend tampoco dibuja texto. |
| Sesiones con cookies seguras de Identity en lugar de JWT             | Frontend y API comparten sitio mediante `/api/*`; cookies `HttpOnly` cifradas con Data Protection en PostgreSQL (`__Host-nettes.auth` + `Secure` en producción) evitan exponer tokens en `localStorage`, combinadas con `SameSite=Lax` y validación de `Origin` / `Sec-Fetch-Site`. |

## 10. Pendientes

- **Confirmar con el docente y el negocio** el uso de Railway en lugar de la máquina virtual con Windows 11.
- Definir quién abre y paga la cuenta de Railway. Cómo se traspasa al terminar (qué se conserva, qué se comprueba y qué se rota) está en [deployment.md](deployment.md#8-traspaso-del-proyecto-a-la-cuenta-de-la-tienda).
- Confirmar con el negocio que se puede instalar un agente en su red, con salida HTTPS a Internet.
- Validar con el negocio la lista de categorías. La consulta a Aspel SAE (US-05) está implementada y probada contra una base de prueba; falta verificarla en la tienda con `sync-agent/sql/install/02` y el modo `--test`.
- El envío por lotes está implementado en la API y en el agente (sección 5.1, US-06). US-07 se cerró sin envío incremental (ver la decisión en la sección 9): la API recalcula las reglas de catálogo y avisa de las bajas masivas. Falta la prueba en la tienda contra Railway.
- Reintentos de lectura de SQL Server: resueltos en el agente (4 intentos con esperas de 5, 15 y 45 segundos ante fallos transitorios). Los reintentos del envío a la API también están resueltos (US-06: 4 intentos con esperas de 5, 15 y 45 segundos ante errores de red, `429` y `5xx`). La detección de desactualización en el catálogo público está resuelta en US-12 (`GET /api/catalog/status` sobre corridas `succeeded` en `sync_runs` con umbral `Sync:StaleAfterMinutes`).
- Confirmar con el negocio quién guarda las contraseñas de `catalogo_lectura` y de la cuenta de Windows del agente.
- Windows Server 2016 sale de soporte el 12 de enero de 2027: planificar la actualización del sistema operativo de la tienda (ver `sync-agent/README.md`).
- Configurar las políticas de *Rate Limiting* (`CatalogSearchPolicy`) en la API de .NET.
- Configurar Cloudflare (plan gratuito) en el dominio público para la caché de imágenes y filtrado de bots. Las URL de las imágenes (`/api/products/*/image/*`) son públicas e inmutables, así que se pueden guardar en caché sin reglas especiales.
- Validar de extremo a extremo en Railway que el reenvío de Next.js conserva `X-Forwarded-For` hacia el backend (que ya procesa `UseForwardedHeaders` desde redes privadas) antes de activar el *Rate Limiting* por IP (#48).
- Imágenes (US-16): quitar la columna obsoleta `product_images.image_path` en una migración posterior (se conservó para que el contenedor anterior siga funcionando durante el despliegue).
- Al activar el *rate limiting* (#48), excluir `/api/products/*/image/*` del límite de 100 solicitudes por minuto o darle una política propia: una página del catálogo trae hasta 24 imágenes.
- Respaldos de Railway y copia externa con `pg_dump` (US-20).
- `Dockerfile` del backend, servicios de Railway, variables, dominio y HTTPS (US-21).
- Confirmar la región de Railway.
