# Esquema de base de datos (PostgreSQL)

**Catálogo Web – Mini Super Nettes**  
Documento de la historia **US-03: Diseñar el esquema de PostgreSQL**.

> Las reglas de Aspel SAE que afectan este esquema están en [`business-rules.md`](business-rules.md) (US-04).

## 1. Decisiones de diseño

| Tema | Decisión |
|---|---|
| Usuarios | ASP.NET Core Identity, con llaves `uuid` y tablas en `snake_case` (`users`, `roles`, `user_roles`…) |
| Llave de `products` | Llave propia `uuid`; `code` (el código de artículo de Aspel) es único |
| Productos que dejan de venir de Aspel | Se conservan con `is_active = false`; no se borran |
| Imágenes | Una sola imagen por producto; reemplazarla actualiza la misma fila. Los bytes se guardan en PostgreSQL, en una tabla aparte (US-16) |
| Contenido del sitio | Dos tipos: `banner` y `promotion` |
| Datos de registro | Solo correo y contraseña (sin nombre) |
| Nombres | Tablas en plural y columnas en `snake_case` |
| Fechas | `timestamptz`, guardadas en UTC |
| Estados y tipos | Texto con restricción `CHECK` (no enums nativos de PostgreSQL), para facilitar las migraciones |
| Categorías | Propias de la aplicación, asignadas con reglas de palabras clave; Aspel no tiene categorías útiles |
| Nombre para el cliente | `display_name`, generado a partir de `description`; Aspel no se modifica |

## 2. Diagrama de relaciones

```mermaid
erDiagram
    users ||--o{ user_roles : "tiene"
    roles ||--o{ user_roles : "asigna"
    users ||--o{ favorites : "guarda"
    products ||--o{ favorites : "es favorito"
    products ||--o| product_images : "tiene una"
    product_images ||--|| product_image_contents : "guarda los bytes en"
    products ||--o| featured_products : "puede ser"
    categories ||--o{ products : "agrupa"
    categories ||--o{ category_rules : "se asigna con"
    users |o--o{ product_images : "sube"
    users |o--o{ site_content : "edita"

    users {
        uuid id PK
        varchar user_name "igual al correo"
        varchar normalized_user_name UK
        varchar email
        varchar normalized_email
        boolean email_confirmed
        text password_hash "hash"
        int access_failed_count
        timestamptz lockout_end
        boolean is_active "propio"
        timestamptz created_at "propio"
    }
    roles {
        uuid id PK
        varchar name "User o Admin"
        varchar normalized_name UK
    }
    user_roles {
        uuid user_id PK, FK
        uuid role_id PK, FK
    }
    products {
        uuid id PK
        varchar code UK "CVE_ART de Aspel"
        varchar description "original de Aspel"
        varchar display_name "nombre para el cliente"
        uuid category_id FK
        numeric public_price "18,2 y mayor o igual a 0"
        numeric stock "20,4; puede ser negativo"
        boolean is_active "false si sale de Aspel"
        timestamptz synced_at
        timestamptz created_at
        timestamptz updated_at
    }
    categories {
        uuid id PK
        varchar name UK
        varchar slug UK
        int position "mayor o igual a 1"
        timestamptz created_at
        timestamptz updated_at
    }
    category_rules {
        uuid id PK
        uuid category_id FK
        varchar keyword UK "mayusculas y sin acentos"
        int priority
        timestamptz created_at
        timestamptz updated_at
    }
    favorites {
        uuid user_id PK, FK
        uuid product_id PK, FK
        timestamptz created_at
    }
    product_images {
        uuid id PK
        uuid product_id FK, UK "una por producto"
        varchar content_sha256 "version de la URL"
        int width
        int height
        varchar alt_text
        varchar mime_type "image/webp"
        bigint file_size_bytes
        text image_path "obsoleta, siempre vacia"
        uuid uploaded_by FK
        timestamptz created_at
        timestamptz updated_at
    }
    product_image_contents {
        uuid product_image_id PK, FK
        bytea content "WebP de 800 px"
    }
    featured_products {
        uuid id PK
        uuid product_id FK, UK
        int position "unica entre activos"
        boolean is_active
        timestamptz created_at
        timestamptz updated_at
    }
    site_content {
        uuid id PK
        varchar content_type "banner o promotion"
        varchar title
        text body
        text image_path
        boolean is_active
        timestamptz start_at
        timestamptz end_at
        uuid updated_by FK
        timestamptz created_at
        timestamptz updated_at
    }
    sync_runs ||--o{ sync_run_items : "prepara"
    sync_runs {
        uuid id PK
        varchar status "running, succeeded, failed"
        varchar mode "full o unchanged"
        varchar inventory_hash
        timestamptz started_at
        timestamptz finished_at
        int products_read
        int products_inserted
        int products_updated
        int products_deactivated
        int products_rejected
        text error_message
    }
    sync_run_items {
        uuid run_id PK, FK
        text code PK "CVE_ART exacto"
        int sequence "lote"
        text description
        float8 stock
        text status
        float8 price
    }
```

`sync_runs` solo se relaciona con su área de preparación, `sync_run_items`. El diagrama omite las tablas de apoyo de Identity (`user_claims`, `role_claims`, `user_logins`, `user_tokens`) y algunas columnas internas de `users`; el modelo completo está en [`database-schema.dbml`](database-schema.dbml), que se puede abrir en dbdiagram.io.

## 3. Tablas de ASP.NET Core Identity

Las gestiona Identity y se crean con la migración inicial. Se renombran a `snake_case` y usan `uuid` como llave.

| Tabla | Contenido |
|---|---|
| `users` | Cuentas de usuario |
| `roles` | Roles (`User` y `Admin`) |
| `user_roles` | Relación usuario-rol |
| `user_claims`, `role_claims`, `user_logins`, `user_tokens` | Tablas de apoyo de Identity (se crean aunque no se usen todas) |

Según la versión de Identity, la migración puede incluir tablas adicionales (por ejemplo, para llaves de acceso); se revisan al generarla.

### `users`

| Columna | Tipo | Notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `user_name` | `varchar(256)` | Igual al correo |
| `normalized_user_name` | `varchar(256)` | Índice único |
| `email` | `varchar(256)` | |
| `normalized_email` | `varchar(256)` | Índice |
| `email_confirmed` | `boolean` | |
| `password_hash` | `text` | Hash; nunca la contraseña |
| `security_stamp`, `concurrency_stamp` | `text` | Los usa Identity |
| `phone_number`, `phone_number_confirmed`, `two_factor_enabled` | | Campos estándar; no se usan en el proyecto |
| `lockout_end`, `lockout_enabled`, `access_failed_count` | | Bloqueo tras intentos fallidos |
| `is_active` | `boolean` | Campo propio. Por defecto `true` |
| `created_at` | `timestamptz` | Campo propio |

El registro solo pide correo y contraseña. No se guarda nombre.

### `roles`

Roles iniciales sembrados en la migración: `User` y `Admin`. La primera cuenta administradora **no** se crea aquí; se hace con un proceso controlado (ver `architecture.md`).

## 4. Tablas del proyecto

### `products`

Copia sincronizada del catálogo de Aspel SAE. Solo la modifica el proceso de sincronización.

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `code` | `varchar(50)` | `NOT NULL`, **único**. Viene de Aspel (`CVE_ART`) |
| `description` | `varchar(255)` | `NOT NULL`. Descripción original de Aspel; no se muestra al cliente |
| `display_name` | `varchar(255)` | `NOT NULL`. Nombre para mostrar al cliente, generado a partir de `description` |
| `category_id` | `uuid` | `NOT NULL`, FK a `categories(id)`, `ON DELETE RESTRICT` |
| `public_price` | `numeric(18,2)` | `NOT NULL`, `CHECK (public_price >= 0)`. Precio con `CVE_PRECIO = 1`; se guarda `0` si no existe. Admite los precios de relleno de Aspel (15 000 000 000), que no se muestran |
| `stock` | `numeric(20,4)` | `NOT NULL`. Sin `CHECK`: Aspel puede reportar existencias negativas o de relleno (500 000 000 000) |
| `is_active` | `boolean` | `NOT NULL`, por defecto `true`. `STATUS = 'A'` es `true`; `STATUS = 'B'` o dejar de venir de Aspel es `false` |
| `synced_at` | `timestamptz` | `NOT NULL`. Última sincronización que **insertó o cambió** el producto. Si una corrida no cambia nada, no se toca (ni `updated_at`): así no se reescriben 18 000 filas cada 15 minutos. La fecha de la última sincronización exitosa está en `sync_runs`. La recategorización del despliegue (`seed`) cambia `category_id`, `display_name` y `updated_at` solo de los productos afectados, y **no** toca `synced_at` |
| `created_at`, `updated_at` | `timestamptz` | `NOT NULL` |

Índices:

- Único sobre `code`.
- `(is_active, category_id)`, para los filtros del catálogo.
- `category_id`, creado por EF Core para la llave foránea.
- `ix_products_display_name_search`: GIN con `pg_trgm` sobre `public.f_unaccent(display_name)`, para la búsqueda por nombre sin mayúsculas ni acentos (US-11). Usa las extensiones `pg_trgm` y `unaccent` y la función `public.f_unaccent(text)`, un envoltorio `IMMUTABLE` de `unaccent()` (que es `STABLE` y PostgreSQL no permite en un índice). EF Core no puede declarar índices por expresión: el índice, la función y la extensión se crean en la migración `AddUnaccentSearch`, y la consulta pública usa exactamente la misma expresión. Con palabras de 2 caracteres el índice no ayuda y PostgreSQL recorre la tabla (unos 40 ms con ~18 500 productos, medido en local); con 3 o más lo usa.
  - **Si se actualiza la extensión `unaccent`, ejecutar `REINDEX INDEX ix_products_display_name_search;`.** Como `f_unaccent` se declara `IMMUTABLE`, PostgreSQL guardó en el índice el resultado de la versión anterior del diccionario y no lo recalcula solo: tras el cambio, el índice y la consulta podrían disentir y la búsqueda dejaría de encontrar productos.

Visibilidad: `is_active = true` y `public_price > 0`. Los productos visibles con `stock > 0` se muestran como Disponible y los demás como Agotado. El detalle está en [`business-rules.md`](business-rules.md).

### `categories`

Categorías propias del catálogo.

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `name` | `varchar(100)` | `NOT NULL`, **único** |
| `slug` | `varchar(100)` | `NOT NULL`, **único** |
| `position` | `integer` | `NOT NULL`, `CHECK (position >= 1)` |
| `created_at`, `updated_at` | `timestamptz` | `NOT NULL` |

Semilla: la categoría **Otros** (`otros`, posición 1000), para los productos que no coinciden con ninguna regla. Su id está disponible en C# como `Category.OthersId`.

### `category_rules`

Reglas de palabras clave para categorizar productos. Las mantiene el equipo en `categories.json`; el comando `seed` deja esta tabla igual al JSON y recategoriza los productos. En ejecución la categorización usa el JSON embebido, no esta tabla (que es un espejo para consultas).

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `category_id` | `uuid` | `NOT NULL`, FK a `categories(id)`, `ON DELETE CASCADE` |
| `keyword` | `varchar(100)` | `NOT NULL`, **único**. Se guarda en mayúsculas y sin acentos |
| `priority` | `integer` | `NOT NULL`. Por defecto `0`, asignado en C# |
| `created_at`, `updated_at` | `timestamptz` | `NOT NULL` |

Índice sobre `category_id`. Si varias reglas coinciden, gana la de mayor prioridad y, si empatan, la palabra clave más larga.

### `favorites`

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `user_id` | `uuid` | FK a `users(id)`, `ON DELETE CASCADE` |
| `product_id` | `uuid` | FK a `products(id)`, `ON DELETE RESTRICT` |
| `created_at` | `timestamptz` | `NOT NULL` |

Llave primaria compuesta `(user_id, product_id)`: impide duplicados. Índice sobre `product_id`.

### `product_images`

| Columna | Tipo | Restricciones / notas |
|---|---|---|
Metadatos de la imagen de cada producto (US-16). Reemplazar la imagen actualiza la misma fila.

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `product_id` | `uuid` | `NOT NULL`, **único**, FK a `products(id)`, `ON DELETE CASCADE` |
| `content_sha256` | `varchar(64)` | `NOT NULL`. SHA-256 en hexadecimal de los bytes guardados. Es la versión de la URL pública (`/api/products/{id}/image/{content_sha256}`) y el `ETag` |
| `width`, `height` | `integer` | `NOT NULL`, `CHECK (> 0)`. Dimensiones de la imagen guardada (lado mayor de 800 px como máximo) |
| `alt_text` | `varchar(255)` | Texto alternativo. `NULL`: se usa el nombre del producto |
| `mime_type` | `varchar(100)` | `NOT NULL`. Siempre `image/webp` |
| `file_size_bytes` | `bigint` | `NOT NULL`, `CHECK (file_size_bytes > 0)`. Tamaño de la imagen guardada |
| `image_path` | `text` | `NOT NULL`, por defecto `''`. **Obsoleta** desde US-16: siempre vacía. Se conserva para que el contenedor anterior siga funcionando durante el despliegue de la migración; se quitará en una migración posterior |
| `uploaded_by` | `uuid` | FK a `users(id)`, `ON DELETE SET NULL` |
| `created_at`, `updated_at` | `timestamptz` | `NOT NULL` |

Un producto que se oculta (por la sincronización o por precio) **conserva su imagen**: la sincronización nunca borra productos ni toca esta tabla.

### `product_image_contents`

Bytes de la imagen (US-16). Están en una tabla aparte para que leer o actualizar los metadatos (el catálogo, el texto alternativo) nunca traiga la imagen.

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `product_image_id` | `uuid` | Llave primaria, FK a `product_images(id)`, `ON DELETE CASCADE` |
| `content` | `bytea` | `NOT NULL`, `CHECK (octet_length(content) > 0)`. WebP ya procesado: lado mayor de 800 px, sin EXIF |

Se escribe en la misma transacción que `product_images`. PostgreSQL guarda los valores grandes de `bytea` fuera de la fila (TOAST); como WebP ya viene comprimido, no se reducen más. Unos 50 KB por imagen: ver el cálculo de tamaño en [architecture.md](architecture.md#9-decisiones-registradas).

### `featured_products`

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `product_id` | `uuid` | `NOT NULL`, **único**, FK a `products(id)`, `ON DELETE CASCADE` |
| `position` | `integer` | `NOT NULL`, `CHECK (position >= 1)` |
| `is_active` | `boolean` | `NOT NULL`, por defecto `true` |
| `created_at`, `updated_at` | `timestamptz` | `NOT NULL` |

Índice único parcial sobre `position` donde `is_active = true`, para que dos destacados activos no compartan posición.

### `site_content`

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `content_type` | `varchar(50)` | `NOT NULL`, `CHECK (content_type IN ('banner', 'promotion'))` |
| `title` | `varchar(200)` | `NOT NULL` |
| `body` | `text` | Texto descriptivo de la promoción o banner |
| `cta_text` | `varchar(120)` | Texto breve de llamado o etiqueta opcional |
| `image_path` | `text` | Ruta heredada (opcional) |
| `image_content_type` | `varchar(100)` | MIME de la imagen procesada (`image/webp`), cuando tiene imagen |
| `image_content_sha256` | `varchar(64)` | Huella SHA-256 de la imagen para URLs inmutables y caché |
| `width`, `height` | `integer` | Dimensiones reales de la imagen WebP (`CHECK > 0` o nulas) |
| `size_bytes` | `bigint` | Tamaño de la imagen en bytes |
| `is_active` | `boolean` | `NOT NULL`, por defecto `true` |
| `display_order` | `integer` | `NOT NULL`, por defecto `0` (`CHECK (display_order >= 0)`) |
| `start_at`, `end_at` | `timestamptz` | Vigencia. `CHECK (end_at IS NULL OR start_at IS NULL OR end_at > start_at)` |
| `updated_by` | `uuid` | FK a `users(id)`, `ON DELETE SET NULL` |
| `created_at`, `updated_at` | `timestamptz` | `NOT NULL` |

Índice sobre `(is_active, content_type, start_at, end_at)`. Los bytes de la imagen se almacenan en la tabla separada `site_content_image_contents` (`site_content_id` PK/FK con `ON DELETE CASCADE`, `content bytea`) para evitar cargar `bytea` en listados. Qué campos son obligatorios según el tipo (por ejemplo, banner requiere imagen) se valida en `SiteContentRules`.

### `sync_runs`

Un registro por ejecución de la sincronización.

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `id` | `uuid` | Llave primaria |
| `status` | `varchar(20)` | `NOT NULL`, `CHECK (status IN ('running', 'succeeded', 'failed'))` |
| `mode` | `varchar(20)` | `NOT NULL`, por defecto `'full'`, `CHECK (mode IN ('full', 'unchanged'))`. `unchanged`: la huella del inventario coincidió con la última corrida completa y no se envió ni cambió nada |
| `inventory_hash` | `varchar(64)` | SHA-256 del inventario que calculó el agente |
| `started_at` | `timestamptz` | `NOT NULL` |
| `finished_at` | `timestamptz` | `CHECK (finished_at IS NULL OR finished_at >= started_at)` |
| `products_read` | `integer` | `NOT NULL`, por defecto 0 |
| `products_inserted` | `integer` | `NOT NULL`, por defecto 0 |
| `products_updated` | `integer` | `NOT NULL`, por defecto 0 |
| `products_deactivated` | `integer` | `NOT NULL`, por defecto 0. Productos activos que pasan a `is_active = false` porque **dejaron de venir** de Aspel (un cambio a `STATUS = 'B'` cuenta en `products_updated` y en `products_deactivated_by_status`) |
| `products_rejected` | `integer` | `NOT NULL`, por defecto 0. Artículos recibidos que no se pudieron guardar: código vacío o de más de 50 caracteres, o valores fuera del rango de las columnas. Si el producto ya existía, no se toca |
| `products_deactivated_by_status` | `integer` | `NOT NULL`, por defecto 0. Productos que ya existían, estaban activos y Aspel manda ahora con `STATUS` distinto de `'A'`. Es un **subconjunto de `products_updated`** y no incluye los que entran nuevos como `B` ni los que dejaron de venir (esos van en `products_deactivated`). Solo informa: si llega a `Sync:StatusDeactivationWarningCount` (100) se escribe una advertencia en el log, pero la corrida no se frena |
| `rules_fingerprint` | `varchar(64)` | Huella (SHA-256) de las reglas de catálogo con las que se aplicó la corrida: `categories.json`, `display-dictionary.json`, la versión del algoritmo y el commit desplegado. `NULL` en las corridas anteriores a US-07 y en las que completó un contenedor con código anterior. Una corrida `unchanged` solo se acepta si la última corrida completa tiene la huella actual |
| `error_message` | `text` | Resumen del error, sin datos sensibles |

Índices:

- Único parcial sobre `status` donde `status = 'running'`: la base impide dos sincronizaciones en ejecución a la vez.
- `(status, finished_at DESC)`, para obtener la última sincronización exitosa (US-12).

Limpieza: al iniciar cada corrida se borran las corridas en modo `unchanged` con más de 30 días (`Sync:UnchangedRunRetentionDays`). Con el agente cada 15 minutos serían unas 96 filas al día. Las corridas `full` y las `failed` se conservan.

### `sync_run_items`

Área de preparación de la sincronización (US-06). Guarda los artículos de cada lote **tal como llegan** del agente; las reglas comerciales se aplican al completar la corrida. Las filas se borran cuando la corrida termina, bien o mal.

| Columna | Tipo | Restricciones / notas |
|---|---|---|
| `run_id` | `uuid` | FK a `sync_runs(id)`, `ON DELETE CASCADE` |
| `code` | `text` | `NOT NULL`. `CVE_ART` exacto, sin recortar ni límite de largo (se valida al completar) |
| `sequence` | `integer` | `NOT NULL`. Número de lote, desde 0. Reenviar un lote borra y vuelve a insertar esa secuencia |
| `description` | `text` | Puede ser nula |
| `stock`, `price` | `double precision` | Como vienen de SQL Server (`float`); se redondean al aplicar |
| `status` | `text` | `A`, `B` u otro |

Llave primaria `(run_id, code)`: un código repetido dentro de la corrida lo rechaza la base y la corrida falla. Índice `(run_id, sequence)`.

## 5. Fuera de este esquema

El área de preparación de la sincronización es `sync_run_items` (US-06, migración `AddSyncStaging`). Como el agente envía el inventario completo en cada corrida, no hace falta ampliarla para un envío incremental (ver la decisión en [architecture.md](architecture.md#9-decisiones-registradas)). US-07 agregó a `sync_runs` las columnas `products_deactivated_by_status` y `rules_fingerprint` (migración `AddRulesFingerprintAndStatusDeactivations`). US-16 agregó a `product_images` las columnas `content_sha256`, `width` y `height`, y la tabla `product_image_contents` (migración `StoreProductImagesInDatabase`, que borra las filas anteriores de `product_images`: solo existían las de `seed-dev`, con URLs de prueba). US-18 agregó en `site_content` los metadatos de imagen (`cta_text`, `display_order`, `image_content_type`, `image_content_sha256`, `width`, `height`, `size_bytes`) y la tabla `site_content_image_contents` (`bytea`, migración `AddSiteContentImageStorage`).

## 6. Implementación con Entity Framework Core

### Código

| Archivo | Contenido |
|---|---|
| `backend/src/backend/Data/AppDbContext.cs` | Hereda de `IdentityDbContext<AppUser, AppRole, Guid>`. Configura tablas, llaves, índices, restricciones y la semilla de roles y categorías. Llena `created_at` y `updated_at` al guardar. |
| `backend/src/backend/Data/SnakeCaseNaming.cs` | Convierte a `snake_case` tablas, columnas, llaves e índices, y quita el prefijo `AspNet` de las tablas de Identity. |
| `backend/src/backend/Data/Entities/` | Entidades: `AppUser`, `AppRole`, `Category`, `CategoryRule`, `Product`, `Favorite`, `ProductImage`, `ProductImageContent`, `FeaturedProduct`, `SiteContent`, `SiteContentImageContent`, `SyncRun`, `SyncRunItem`. |
| `backend/src/backend/Data/Migrations/` | Migraciones generadas con `dotnet ef`. |

Notas:

- Los nombres en `snake_case` se aplican con un helper propio, sin paquetes adicionales.
- Los valores por defecto de los `boolean` (`is_active = true`) se asignan en C#, no en la base de datos: con un valor por defecto en la base, EF Core no enviaría `false` al insertar.
- Los tipos y estados (`banner`, `promotion`, `running`…) son constantes de texto (`SiteContentTypes`, `SyncRunStatuses`, `SyncRunModes`) validadas con `CHECK`.

### Paquetes

`Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore` y `Microsoft.EntityFrameworkCore.Design`, en la versión 10.0.x.

### Crear la base desde cero

```powershell
dotnet tool install --global dotnet-ef --version "10.*"
docker compose up -d
cd backend/src/backend
dotnet ef migrations add InitialCreate --output-dir Data/Migrations   # solo la primera vez
dotnet ef database update
```

`database update` usa la cadena `ConnectionStrings:DefaultConnection` de User Secrets (ver README).

Para verificar que las migraciones crean todo desde cero:

```powershell
docker compose down -v
docker compose up -d
cd backend/src/backend
dotnet ef database update
docker compose exec postgres-db psql -U admin -d nettes_db -c "\dt"
```

### Cambios futuros al esquema

1. Modificar las entidades o `AppDbContext`.
2. `dotnet ef migrations add <NombreDescriptivo> --output-dir Data/Migrations`.
3. Revisar el archivo generado antes de confirmarlo.
4. `dotnet ef database update`.

Nunca se edita una migración que ya está en `main`; se crea una nueva.

## 7. Pendientes

- Confirmar que `pg_trgm` y `unaccent` se pueden activar en PostgreSQL de Railway (son extensiones de confianza desde PostgreSQL 13).
- Quitar la columna obsoleta `product_images.image_path` en una migración posterior a US-16.
