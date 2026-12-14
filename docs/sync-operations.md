# Operación de Sincronización y Tratamiento de Errores

Guía consolidada del flujo de sincronización entre **Aspel SAE** (red de la tienda) y la **API en Railway**, basada en `SyncOptions` (`backend/src/backend/Sync/SyncOptions.cs`) y [`sync-agent/README.md`](../sync-agent/README.md).

---

## 1. Flujo general y seguridad

1. Una **tarea programada de Windows** ejecuta `SyncAgent.exe --once` cada **15 minutos** en el servidor de la tienda (cuenta `LOCAL SERVICE` con permisos NTFS exclusivos al SID de la tarea).
2. El agente abre una única consulta `SELECT` de solo lectura (`READ COMMITTED`, sin `NOLOCK`) con la cuenta `catalogo_lectura` sobre `dbo.INVE01` y `dbo.PRECIO_X_PROD01` (`CVE_PRECIO = 1`).
3. Calcula la huella SHA-256 del inventario y envía por **HTTPS saliente** al dominio público del frontend (que reenvía `/api/sync/*` al backend por red privada), autenticándose con `X-Sync-Agent-Key`.
4. El backend nunca guarda la llave en texto plano; únicamente valida su hash SHA-256 contra `Sync:AgentKeyHashes` (admite 1 o 2 hashes separados por coma para rotación sin caída).

---

## 2. Protocolo y modos de corrida (`sync_runs`)

| Endpoint | Propósito |
| :--- | :--- |
| `GET /api/sync/ping` | Comprueba conectividad y validez de `X-Sync-Agent-Key` (`--test`). |
| `POST /api/sync/runs` | Inicia una corrida (`full` o `unchanged`). |
| `PUT /api/sync/runs/{id}/batches/{seq}` | Envía un lote idempotente de hasta `Sync:MaxBatchSize` artículos (`1000` en agente, máx. `2000` en API). |
| `POST /api/sync/runs/{id}/complete` | Aplica en una transacción los cambios, reglas de categorización y detección de bajas. |
| `POST /api/sync/runs/{id}/abort` | Cancela una corrida abierta si el agente falla antes de completar. |

- **Modo `unchanged`:** si la huella del inventario y la huella de reglas (`rules_fingerprint`) coinciden con la última corrida completa reciente (`< Sync:FullRunMaxAgeHours`, por defecto `24 h`), la API evita reenviar los ~18 500 productos y registra la corrida como exitosa.
- **Retención:** al iniciar una corrida se purgan las corridas `unchanged` mayores a `Sync:UnchangedRunRetentionDays` (`30` días). Las corridas `full` y `failed` se conservan.

---

## 3. Parámetros de protección y tolerancia (`Sync:*`)

| Opción | Valor por defecto | Comportamiento |
| :--- | :---: | :--- |
| `MaxBatchSize` | `2000` | Máximo de artículos aceptados por lote (límite HTTP de `4 MB`). |
| `AbandonAfterMinutes` | `15` | Una corrida en `running` que supera este tiempo se marca `failed` al iniciar la siguiente. |
| `FullRunMaxAgeHours` | `24` | Fuerza al menos una corrida completa cada 24 horas aunque no cambie el inventario. |
| `MaxDeactivationRatio` | `0.10` | Freno de seguridad: rechaza (`422`) la corrida si dejarían de venir más del 10 % de los activos. |
| `MaxDeactivationCount` | `20` | Umbral mínimo: por debajo de 20 desactivaciones por ausencia no se activa el freno. |
| `StatusDeactivationWarningCount` | `100` | Escribe advertencia en log (sin frenar) si `STATUS ≠ 'A'` desactiva esta cantidad o más. |
| `StaleAfterMinutes` | `45` | Minutos sin corrida `succeeded` tras los cuales `/api/catalog/status` marca `isStale = true`. |

---

## 4. Tratamiento de errores y recuperación

### Fallos transitorios (red, `429`, `5xx`)
- Tanto la lectura de SQL Server como el envío HTTP del agente reintentan **4 veces** con esperas progresivas de **5, 15 y 45 segundos**.
- Cada lote (`sequence`) es idempotente: reenviar el mismo lote reemplaza esa secuencia en `sync_run_items` sin duplicar artículos.
- Si una corrida queda colgada en `running`, el siguiente ciclo del agente (tras 15 min) la marca `failed` automáticamente y abre una corrida limpia sin intervención manual.

### Errores frecuentes y cómo resolverlos

| Síntoma / Código | Causa probable | Acción recomendada |
| :--- | :--- | :--- |
| `401 Unauthorized` en `/api/sync` | `Sync__AgentKeyHashes` vacío, desfasado o sin reiniciar backend tras cambiarlo | Verificar que el hash en Railway coincida con `New-SyncAgentKey.ps1` ([rotación en `sync-agent/README.md`](../sync-agent/README.md)). |
| `422 Unprocessable Entity` al completar | Freno de seguridad activado (`> 10 %` y `> 20` productos ausentes respecto a la corrida anterior) | Confirmar si en Aspel se dieron de baja masiva real o hubo lectura incompleta. Si fue real, subir temporalmente `Sync__MaxDeactivationRatio` y luego retirarlo. |
| `413 Payload Too Large` / `500` en reenvío | Lote supera `4 MB` o el límite de `10 MB` de Next.js | Mantener `BatchSize` del agente en `1000` artículos (~106 KB por lote). |
| `products_rejected > 0` | Artículos en Aspel con `CVE_ART` vacío, `> 50` caracteres o valores fuera de rango | Corregir el artículo en Aspel SAE; el resto del inventario se aplica sin interrupción. |
| Aviso *"Inventario pendiente de actualización reciente"* en el catálogo | Más de `45` min sin corrida `succeeded` en `sync_runs` | Revisar en el servidor de la tienda la tarea programada, conexión a Internet y logs en `data\logs\agent-*.log` (`SyncAgent.exe --test`). |

Para procedimientos paso a paso en el servidor Windows (permisos, rotación de contraseñas, firewall y desinstalación), consultar [`sync-agent/README.md`](../sync-agent/README.md).
