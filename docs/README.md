# Documentación – Catálogo Web Mini Super Nettes

Índice maestro de la documentación técnica, operativa, comercial y de entrega del proyecto (**EPIC-07 / US-22**).

## 1. Documentación en `docs/`

| Documento | Audiencia | Qué cubre |
| :--- | :--- | :--- |
| [architecture.md](architecture.md) | Equipo técnico / Docentes | Arquitectura general, flujos del catálogo e imágenes, autenticación, permisos, APIs y decisiones técnicas registradas. |
| [database-schema.md](database-schema.md) | Equipo técnico | Modelo relacional en PostgreSQL 18 (`snake_case`), restricciones, índices, tablas de imágenes `bytea` y migraciones EF Core. |
| [business-rules.md](business-rules.md) | Negocio / Equipo técnico | Interpretación de Aspel SAE (`INVE01`, `PRECIO_X_PROD01`), reglas de visibilidad, disponibilidad, redondeo y alcance del panel. |
| [catalog-categories.md](catalog-categories.md) | Negocio / Equipo técnico | Taxonomía de 26 categorías, algoritmo de clasificación, diccionario de abreviaturas y cómo agregar reglas y recategorizar. |
| [sync-operations.md](sync-operations.md) | Operación / Soporte | Protocolo `/api/sync`, reintentos, freno de seguridad, detección de desactualización (`US-12`) y diagnóstico de errores. |
| [deployment.md](deployment.md) | DevOps / Equipo técnico | Configuración de servicios en Railway (`frontend`, `backend`, `Postgres`), variables, Data Protection y traspaso al negocio. |
| [admin-guide.md](admin-guide.md) | Administrador del negocio | Manual en lenguaje claro para usar `/admin` (imágenes de productos, banners/anuncios y destacados) y qué se edita en Aspel SAE. |
| [testing-and-limits.md](testing-and-limits.md) | Equipo técnico / Docentes | Resumen de pruebas automatizadas, guion de demostración, evidencia en producción y limitaciones/pendientes conocidos. |

---

## 2. Documentación por módulo del repositorio

| Módulo | Documento | Contenido principal |
| :--- | :--- | :--- |
| Raíz | [README.md](../README.md) | Puesta en marcha local con Docker Compose, User Secrets, Next.js y estructura del repositorio. |
| Backend | [backend/README.md](../backend/README.md) | API .NET 10, seeders (`seed`, `seed-dev`), Swagger UI, endpoints públicos/administrativos y pruebas. |
| Frontend | [frontend/README.md](../frontend/README.md) | Aplicación Next.js 16 / React 19, rutas App Router, estructura `src/` y reglas de interfaz. |
| Agente de sincronización | [sync-agent/README.md](../sync-agent/README.md) | Instalación en servidor Windows, tarea programada, cuenta `catalogo_lectura`, scripts de llaves y solución de problemas. |
| Análisis de catálogo | [tools/catalog-analysis/README.md](../tools/catalog-analysis/README.md) | Herramienta Python (`catalog.py`, `analyze.py`, `parity_cases.py`) para validar reglas contra exportaciones de Aspel. |
