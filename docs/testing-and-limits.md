# Pruebas, Demostración y Limitaciones Conocidas

Consolidado de verificación técnica, guion de demostración para entrega académica/comercial, limitaciones conocidas y trabajo futuro (**EPIC-07 / US-22**).

---

## 1. Pruebas automatizadas en el repositorio

### Backend (`backend/`)
- **Compilación estricta:**
  ```powershell
  dotnet build backend/Backend.slnx -c Release -warnaserror
  ```
- **Pruebas unitarias y de paridad (sin PostgreSQL, ejecutadas también en GitHub Actions):**
  ```powershell
  dotnet test --solution backend/Backend.slnx -c Release -- --filter-not-trait "Category=Integration"
  ```
  Incluye:
  - `CatalogParityTests`: verifica paridad exacta de categoría y nombre entre C# (`Categorizer` / `DisplayNamer`) y la referencia Python (`tools/catalog-analysis/catalog.py`) sobre las descripciones del inventario (`catalog-parity-cases.jsonl`).
  - `ProductImageProcessorTests` y `DevSampleImagesTests`: validación de formatos reales, eliminación de EXIF/GPS, límites de tamaño/píxeles y salida WebP con SkiaSharp.
  - `AdminAuthorizationUnitTests`, `AdminCatalogQueriesTests`, `AdminProductsControllerUnitTests`, `SiteContentRulesTests` y `FeaturedProductsUnitTests`.
- **Pruebas de integración contra PostgreSQL 18 real:**
  Requiere una instancia PostgreSQL 18 accesible vía `BACKEND_TEST_CONNECTION`:
  ```powershell
  $env:BACKEND_TEST_CONNECTION = "Host=localhost;Port=5432;Database=nettes_db;Username=admin;Password=TU_PASSWORD"
  dotnet test --solution backend/Backend.slnx -c Release
  ```
  Cubre: `DeploymentIntegrationTests` (Data Protection entre contenedores), `AuthApiIntegrationTests`, `AdminAuthorizationIntegrationTests`, `FavoritesApiIntegrationTests`, `ProductImagesApiIntegrationTests`, `AdminProductsApiIntegrationTests`, `SiteContentApiIntegrationTests` y `FeaturedProductsApiIntegrationTests`.

### Frontend (`frontend/`)
- **Linter y tipado estricto TypeScript:**
  ```powershell
  npm --prefix frontend run lint
  .\frontend\node_modules\.bin\tsc.cmd -p frontend\tsconfig.json --noEmit
  ```
- **Compilación de producción:**
  ```powershell
  npm --prefix frontend run build
  ```

### Agente de sincronización (`sync-agent/`)
- Pruebas unitarias en `sync-agent/tests/SyncAgent.Tests/` cubriendo lectura de SQL Server en streaming, reintentos, cálculo de huella y envío por lotes sin credenciales reales.

---

## 2. Guion de demostración (E2E)

1. **Catálogo público (`/` y `/catalogo`):**
   - Navegar categorías, buscar por nombre sin distinguir acentos, filtrar por disponibilidad, paginar y comprobar que **nunca** se muestran códigos `CVE_ART` ni cantidades exactas de existencia.
   - Comprobar el aviso de vigencia de existencias (`GET /api/catalog/status`) y que los banners/anuncios vigentes y destacados activos se reflejan en portada.
2. **Cuentas y favoritos (`/login`, `/favorites`):**
   - Registrar una cuenta (`User`), iniciar sesión, guardar/quitar favoritos y verificar persistencia tras recargar.
   - Confirmar que una cuenta `User` recibe acceso denegado al intentar entrar a `/admin` o llamar `/api/admin/*` (`403`).
3. **Panel administrativo (`/admin`):**
   - Iniciar sesión con cuenta promovida (`dotnet backend.dll admin promote <correo>`).
   - Buscar por código `CVE_ART`, revisar ficha interna, subir/reemplazar una imagen WebP, crear un banner/anuncio con vigencia y reordenar productos destacados; verificar el reflejo inmediato en `/`.
4. **Sincronización con Aspel SAE (`[PENDIENTE]` en entorno real de tienda):**
   - Ejecutar `SyncAgent.exe --test` y `SyncAgent.exe --once` desde el servidor de la tienda contra el dominio definitivo HTTPS.
   - Modificar un producto en Aspel SAE (precio o `STATUS`) y comprobar que aparece actualizado en el catálogo tras el ciclo de 15 minutos.

---

## 3. Evidencia pendiente de entorno productivo `[PENDIENTE]`

- `[PENDIENTE]` URL definitiva HTTPS en producción y captura de `/api/health` respondiendo `Healthy`.
- `[PENDIENTE]` Evidencia de corrida real en tienda (`SyncAgent.exe --test` con *"Responde y la llave es válida"* y primera corrida `succeeded` / `unchanged` en `sync_runs`).
- `[PENDIENTE]` Validación del negocio sobre `01-productos-con-categoria.csv` y confirmación de límite de precio sospechoso (`100 000`).
- `[PENDIENTE]` Confirmación de capacitación/entrega del manual [`admin-guide.md`](admin-guide.md) al negocio y traspaso de la cuenta de Railway.

---

## 4. Limitaciones conocidas y trabajo pendiente

| Tema | Estado actual / Limitación | Siguiente paso |
| :--- | :--- | :--- |
| **Rate limiting y proxy (#48)** | El backend restaura `X-Forwarded-For` (`UseForwardedHeaders`), pero las políticas de límite por IP y CAPTCHA en registro siguen pendientes. | Validar `X-Forwarded-For` en Railway y activar políticas excluyendo `/api/products/*/image/*` y `/api/site-content/*/image/*`. |
| **Caché CDN / bots** | Las imágenes se sirven directo desde backend/PostgreSQL con `Cache-Control` inmutable de 1 año. | Configurar Cloudflare (plan gratuito) delante del dominio público `[PENDIENTE]`. |
| **Columna heredada `image_path`** | `product_images.image_path` se conservó con `DEFAULT ''` por compatibilidad durante despliegues sin caída. | Eliminarla en una migración futura una vez estabilizada la versión actual. |
| **Llaves de Data Protection en reposo** | `data_protection_keys` se guarda sin cifrado adicional porque PostgreSQL solo es accesible por red privada. | Evaluar `ProtectKeysWithCertificate` si cambia la topología de red. |
| **Errores de escritura en Aspel** | `DisplayNamer` respeta typos del ERP salvo palabras incluidas en `display-dictionary.json` (ej. `ELADO`, `GALLLETA`). | Corregir en Aspel SAE o ampliar `display-dictionary.json` + regenerar `catalog-parity-cases.jsonl`. |
| **Sistema operativo de la tienda** | El servidor de la tienda usa Windows Server 2016 (fin de soporte extendido: **12 de enero de 2027**). | Planificar actualización de Windows Server junto con el negocio. |
