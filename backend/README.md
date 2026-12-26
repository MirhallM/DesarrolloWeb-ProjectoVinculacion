# Backend - Catálogo Web Mini Super Nettes

API REST desarrollada con **ASP.NET Core (.NET 10 / `net10.0`)**, **Entity Framework Core**, **ASP.NET Core Identity** y **PostgreSQL 18** (`Npgsql`).

---

## Requisitos Previos

- **.NET 10 SDK** (`10.0.100` o superior; ver `backend/global.json`).
- **Docker Desktop** para levantar PostgreSQL 18 en desarrollo.
- **dotnet-ef** instalado globalmente:
  ```powershell
  dotnet tool install --global dotnet-ef --version "10.*"
  ```

---

## Configuración Inicial y Base de Datos

1. Levanta PostgreSQL desde la raíz del repositorio:
   ```powershell
   docker compose up -d
   ```

2. Configura la cadena de conexión con **User Secrets** (nunca en `appsettings.json`):
   ```powershell
   cd backend/src/backend
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=nettes_db;Username=admin;Password=TU_PASSWORD"
   ```

3. Aplica las migraciones a PostgreSQL:
   ```powershell
   dotnet ef database update
   ```

---

## Semillas (Seeders) Disponibles

| Comando (desde `backend/src/backend`) | Uso | Qué carga |
| :--- | :--- | :--- |
| `dotnet run -- seed` | **Producción y Desarrollo** | Siembra únicamente las tablas `categories` y `category_rules` desde `Data/Seed/categories.json`. Idempotente; seguro para pre-deploy. |
| `dotnet run -- seed-dev` | **Solo `Development`** | Ejecuta primero `seed` y carga **34 productos de prueba** (prefijo `DEV-`) categorizados con las reglas reales (30 visibles entre disponibles, agotados, con imagen y sin imagen para probar 2 páginas con `pageSize=24` + 4 ocultos para probar reglas de visibilidad). Las imágenes son **sintéticas**: un color por categoría y una forma, sin texto. Se generan con SkiaSharp, se guardan en PostgreSQL como cualquier imagen subida y no necesitan red; un producto oculto (`DEV-H01`) también tiene imagen, para comprobar que no se sirve en público. Es idempotente y se bloquea fuera de `Development`. |

---

## Cómo Probar la API

Inicia el servidor de desarrollo desde `backend/src/backend`:

```powershell
dotnet run
```

Al iniciar en modo `Development`, puedes probar los endpoints de tres maneras:

1. **Swagger UI (Navegador)**:
   - Interfaz interactiva: **`http://localhost:5039/swagger`** (o `https://localhost:7294/swagger` si usas el perfil `https`).
   - Documento OpenAPI JSON: **`http://localhost:5039/openapi/v1.json`**.
2. **Archivo HTTP (`REST Client`)**:
   - Abre [`backend/src/backend/backend.http`](src/backend/backend.http) en Antigravity / VS Code (con la extensión *REST Client*) para ejecutar las consultas de ejemplo directamente.
3. **Endpoints Públicos Disponibles (US-08, US-11 y US-12)**:
   - `GET /api/products?page=1&pageSize=24&sort=name&order=asc` (soporta además `search`, `category`, `available` y `sort=relevance`; `pageSize` máx. `100`).
   - `GET /api/products/{id}` (`404 ProblemDetails` si no existe o está oculto).
   - `GET /api/categories` (slug y nombre, ordenadas por `position` con `"Otros"` al final; no dice cuántos productos tiene cada una).
   - `GET /api/catalog/status` (fecha `lastSyncedAt` de la última sincronización exitosa `succeeded`, `isStale` y `staleAfterMinutes`).

---

## Autenticación y Sesiones

La autenticación utiliza **ASP.NET Core Identity** con **cookie cifrada `HttpOnly`** respaldada por llaves de Data Protection en PostgreSQL (`data_protection_keys`), `SameSite=Lax` y protección contra **CSRF** validando automáticamente los encabezados del navegador (`Sec-Fetch-Site` / `Origin`) en métodos mutables (ver [`docs/architecture.md`](../docs/architecture.md#6-autenticación-y-autorización)).

- **Cookie de sesión**:
  - `Development`: `nettes.auth` (`SameAsRequest`, compatible con `http://localhost`).
  - `Production`: `__Host-nettes.auth` (`Secure` obligatorio, `HttpOnly`, `SameSite=Lax`, `Path=/`).
- **Rutas bajo `/api/auth`**:
  - `POST /api/auth/register` → registra `{ email, password }` (contraseña de 8 a 128 caracteres, con al menos 1 letra, 1 número y 4 caracteres distintos), asigna exclusivamente el rol `User` e inicia sesión (`201 Created`).
  - `POST /api/auth/login` → valida credenciales con bloqueo temporal ante fuerza bruta (`200 OK`, `401` credenciales inválidas o cuenta inactiva, `429` cuenta bloqueada).
  - `POST /api/auth/logout` → invalida la cookie de sesión (`204 No Content`).
  - `GET /api/auth/me` → devuelve `{ id, email, roles, permissions }` de la sesión activa (`401 ProblemDetails` si no hay sesión).
- **Roles, privilegios y rutas administrativas (`/api/admin/*`)**:
  - `User`: privilegio `favorites:manage`.
  - `Admin`: privilegios `admin:access`, `catalog:images:manage`, `catalog:featured:manage`, `site:content:manage` y `favorites:manage`.
  - Todo controlador bajo `/api/admin/*` queda protegido automáticamente por `AdminRouteConvention` + `[RequireAdmin]` (`401` sin sesión válida o cuenta inactiva; `403` si es `User` o si su rol `Admin` fue revocado en PostgreSQL). Endpoint de verificación: `GET /api/admin/access`.
  - **Catálogo administrativo (`/api/admin/products`, US-17)**:
    - `GET /api/admin/products` → listado paginado del inventario completo (visibles y ocultos) con búsqueda por nombre, descripción Aspel o código `CVE_ART`, y filtros `category`, `visibility` (`all` \| `visible` \| `hidden`), `hasImage`, `available` y `featured` (`true`: solo destacados, en el orden de la página principal si no se indica `sort`; `false`: los excluye).
    - `GET /api/admin/products/{id}` → detalle con código, descripción original, existencia numérica (`stock`), motivo de visibilidad e imagen administrativa.
    - `GET /api/admin/products/categories` → categorías con conteos totales y visibles exclusivos del panel.
    - `GET /api/admin/products/summary` → métricas generales del inventario, cobertura de imágenes y vigencia de sincronización.
  - **Contenido promocional y productos destacados (US-18)**:
    - Público: `GET /api/site-content` (solo activos y vigentes), `GET /api/site-content/{id}/image/{version}` y `GET /api/featured` (destacados activos y visibles ordenados por posición).
    - Administración (`site:content:manage` y `catalog:featured:manage`): `/api/admin/site-content` (`GET`, `POST` multipart, `PATCH`, `PUT .../image`, `DELETE`) y `/api/admin/featured` (`GET`, `POST`, `PATCH`, `PUT /order`, `DELETE`).
- **Primera cuenta administradora (consola desde `backend/src/backend`)**:
  ```powershell
  # Registrar primero el correo en /login?modo=registro y luego promoverlo:
  dotnet run -- admin promote dueno@nettes.hn
  ```
- **Favoritos (`/api/favorites`, requiere sesión activa)**:
  - `GET /api/favorites` → lista los productos favoritos del usuario autenticado (`available`, `out_of_stock` o `unavailable` si el producto quedó oculto después de guardarse, sin exponer código ni stock).
  - `POST /api/favorites/{productId}` → agrega un producto visible (`201 Created`; `404` si no existe o está oculto; `409` si ya estaba guardado).
  - `DELETE /api/favorites/{productId}` → quita el producto de los favoritos del usuario actual (`204 No Content`).

| Opción (`Auth:*`) | Valor por defecto | Qué hace |
| :--- | :--- | :--- |
| `SessionExpireHours` | `168` (7 días) | Duración de la cookie de sesión con expiración deslizante. |
| `SecurityStampValidationMinutes` | `5` | Cada cuántos minutos se revalidan `SecurityStamp` e `IsActive` contra PostgreSQL. |
| `MaxFailedAccessAttempts` | `5` | Intentos fallidos consecutivos antes de bloquear temporalmente la cuenta. |
| `LockoutMinutes` | `15` | Duración del bloqueo temporal tras superar `MaxFailedAccessAttempts`. |

---

## Sincronización con el agente (US-06)

El agente de [`sync-agent/`](../sync-agent/README.md) envía el inventario de Aspel a `/api/sync`. Todas esas rutas exigen el encabezado `X-Sync-Agent-Key`. El backend **no guarda la llave**: solo su hash SHA-256 en `Sync:AgentKeyHashes`. El protocolo está en [`docs/architecture.md`](../docs/architecture.md#5-flujo-de-sincronización-con-aspel-sae).

Para configurar la llave en desarrollo, desde la raíz del repositorio:

```powershell
.\sync-agent\scripts\New-SyncAgentKey.ps1 -Development
```

El script guarda la llave en los User Secrets del agente y el hash en los del backend. Hay que reiniciar el backend para que lea el hash. **Reemplaza** el `Sync:AgentKeyHashes` que hubiera: otras instalaciones locales con una llave distinta recibirán `401` (ver [`sync-agent/README.md`](../sync-agent/README.md)).

`seed-dev` y la sincronización se pisan: los productos `DEV-*` no vienen de Aspel, así que la primera sincronización del agente los **desactiva** (y, si hay más de 20, el freno de seguridad detiene la corrida). Para volver a verlos hay que ejecutar `seed-dev` otra vez; para quitarlos, borrarlos de la base. Sin `Sync:AgentKeyHashes`, la API arranca igual y responde `401` en `/api/sync` (lo avisa en el log).

| Opción (`Sync:*`) | Valor por defecto | Qué hace |
| :--- | :--- | :--- |
| `AgentKeyHashes` | *(vacío)* | Uno o dos hashes separados por coma (dos para rotar la llave). |
| `MaxBatchSize` | `2000` | Máximo de artículos por lote. |
| `AbandonAfterMinutes` | `15` | Una corrida en `running` con más tiempo se marca `failed` al iniciar la siguiente. |
| `FullRunMaxAgeHours` | `24` | Una corrida "sin cambios" solo se acepta si la última completa es más reciente. |
| `MaxDeactivationRatio` / `MaxDeactivationCount` | `0.10` / `20` | Freno de seguridad: no desactivar más del 10 % de los activos si son más de 20. |
| `StatusDeactivationWarningCount` | `100` | Aviso en el log (no freno) si una corrida pasa a inactivos esa cantidad de productos por `STATUS`; `0` lo apaga. El contador siempre queda en `sync_runs.products_deactivated_by_status`. |
| `UnchangedRunRetentionDays` | `30` | Días que se conservan las corridas "sin cambios" en `sync_runs`. |
| `StaleAfterMinutes` | `45` | Minutos tras la última sincronización exitosa (`succeeded`) a partir de los cuales `/api/catalog/status` marca las existencias como desactualizadas (US-12). |

---

## Imágenes de productos (US-16)

Un administrador asigna, reemplaza o quita la imagen de cada producto desde el botón **«Cambiar imagen»** de la tarjeta del catálogo, que solo ve una sesión con el privilegio `catalog:images:manage`. La API, las reglas de validación y la URL pública están en [`docs/architecture.md`](../docs/architecture.md#41-imágenes-de-productos-us-16).

- Las imágenes se guardan **en PostgreSQL** (`product_images` y `product_image_contents`), no en disco: no hace falta configurar carpetas ni variables.
- Se procesan con **SkiaSharp** (MIT) en `Images/ProductImageProcessor.cs`: solo JPEG, PNG y WebP, validados por el contenido; hasta 5 MB, 8000 px por lado y 25 MP. Se guardan en WebP de 800 px sin EXIF.
- SkiaSharp incluye su propia libwebp: hay que mantener los paquetes `SkiaSharp` y `SkiaSharp.NativeAssets.Linux.NoDependencies` actualizados y en la misma versión ([`docs/deployment.md`](../docs/deployment.md#imágenes-de-productos-us-16)).

Para probar a mano (con `dotnet run` en marcha, una cuenta promovida con `admin promote` y su cookie copiada del navegador):

```powershell
# Desde PowerShell, con curl.exe (no el alias de Invoke-WebRequest). El Origin debe ser el del sitio.
curl.exe -X PUT "http://localhost:5039/api/admin/products/<id>/image" `
  -H "Origin: http://localhost:5039" -b "nettes.auth=<cookie>" `
  -F "file=@foto.jpg" -F "altText=Botella de leche"
```

## Pruebas Automatizadas

Desde `backend/`:

```powershell
# Compilar solución
dotnet build Backend.slnx -c Release

# Ejecutar pruebas unitarias (sin PostgreSQL)
dotnet test --solution Backend.slnx -c Release -- --filter-not-trait "Category=Integration"
```

Las pruebas de imágenes generan sus archivos en código (`tests/backend.Tests/Images/TestImages.cs`): JPEG, PNG y WebP válidos, un JPEG con EXIF y GPS insertados a mano, un PNG que declara 20000×20000 px, imágenes cortadas, SVG y texto. `ProductImageProcessorTests` y `DevSampleImagesTests` no necesitan PostgreSQL y corren también en el CI de Ubuntu, lo que comprueba la biblioteca nativa de Linux.

Para incluir las **pruebas de integración contra PostgreSQL real** (crean y borran bases temporales automáticamente; `ProductImagesApiIntegrationTests` cubre la API de imágenes):

```powershell
$env:BACKEND_TEST_CONNECTION = "Host=localhost;Port=5432;Database=nettes_db;Username=admin;Password=TU_PASSWORD"
dotnet test --solution Backend.slnx -c Release
```
