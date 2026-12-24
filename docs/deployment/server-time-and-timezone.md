# Hora operativa del servidor y zona horaria en Docker

La fecha y hora operativas se obtienen desde el servidor, no desde el reloj del navegador. El backend usa la zona horaria local configurada en el contenedor mediante `TZ`.

## Variables de `.env`

Configurar en el mismo archivo `.env` que utiliza Docker Compose:

```dotenv
TZ=America/Caracas
SERVER_TIME_USE_DATABASE_CLOCK=false
```

`TZ` se propaga a `api`, `frontend`, `redis` y `watchtower`. Las imágenes del API y del Frontend incluyen `tzdata`.

## Windows + Docker Desktop (WSL2) + MySQL nativo en Windows

Normalmente el reloj del contenedor sigue el reloj del host. Si se sospecha que WSL2 se desincronizó mientras MySQL nativo conserva la hora correcta, activar el reloj de MySQL:

```dotenv
SERVER_TIME_USE_DATABASE_CLOCK=true
```

El backend consultará `SELECT NOW(6)` para crear citas, calcular la fecha operativa y responder `GET /api/system/server-time`. Si MySQL no responde o la consulta falla, utilizará el reloj local del contenedor como respaldo.

**Importante:** `NOW(6)` utiliza la zona horaria de la sesión MySQL. Para comparar horas de pared, la zona horaria de MySQL debe corresponder a la del host Windows y a `TZ` (normalmente la sesión usa `SYSTEM`). Verificarlo con:

```sql
SELECT
    NOW(6) AS mysql_now,
    UTC_TIMESTAMP(6) AS mysql_utc_now,
    @@session.time_zone AS session_time_zone,
    @@system_time_zone AS system_time_zone;
```

No activar el fallback solo porque MySQL sea nativo: activarlo cuando se haya confirmado que su hora/zona es la fuente correcta para ese despliegue.

## Linux

Para heredar los archivos de zona horaria del host Linux, añadir el overlay `docker-compose.linux.yml`:

```bash
docker compose -f docker-compose.yml -f docker-compose.linux.yml up -d
```

Para desarrollo en vivo:

```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml -f docker-compose.linux.yml up -d --build
```

El overlay monta `/etc/localtime` y `/etc/timezone` como solo lectura en los cuatro contenedores. En hosts Windows/Docker Desktop no se debe usar ese overlay; las rutas son del filesystem Linux del host. Allí basta con `TZ` en `.env`.

## Comprobación

Comparar la hora del contenedor y MySQL:

```bash
docker exec sat-api date
```

```sql
SELECT NOW(6), UTC_TIMESTAMP(6), @@session.time_zone, @@system_time_zone;
```

Comprobar la respuesta del servidor desde una estación de trabajo:

```http
GET /api/system/server-time
```

La respuesta incluye `date` (`yyyy-MM-dd`), `dateTime`, `timeZoneId` y `utcOffset`. El endpoint es público y no requiere token.

## Contrato de fechas de citas

`CitaMedica.HoraPautada` representa una hora de pared del hospital, no un instante UTC. Se serializa como fecha/hora sin conversión de zona y Angular presenta directamente los componentes `HH:mm` recibidos; no debe aplicarse `DatePipe` a esa cadena. Para el calendario, Facturación y Control de Citas consultan `/api/system/server-time` y usan la fecha local del dispositivo solo si la API no está disponible.
