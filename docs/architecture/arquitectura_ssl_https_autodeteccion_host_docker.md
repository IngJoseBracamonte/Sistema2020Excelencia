# Arquitectura de Certificados SSL/HTTPS con Autodetección Dinámica de Servidor en Docker

## 1. Executive Summary
Esta implementación establece una arquitectura de cifrado HTTPS de dos niveles (Root CA -> Certificado Web con SAN) 100% autónoma en contenedores Docker y servidores locales. Resuelve definitivamente la advertencia de navegador (*NET::ERR_CERT_COMMON_NAME_INVALID* y *NET::ERR_CERT_AUTHORITY_INVALID*) al incorporar en los Subject Alternative Names (SAN) la autodetección del hostname físico del host (`SERVIDOREX`, `JOSEBRACAMONTE`, etc.) e IPs locales, respaldado por un portal web asistido (`/seguridad`) e instalador automático en Windows.

---

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Cliente as Navegador Cliente (PC Enfermería / Caja)
    participant Host as Servidor Host (Windows: SERVIDOREX)
    participant Compose as Docker Compose
    participant Entrypoint as docker-entrypoint.sh (sat-frontend)
    participant Nginx as Nginx (Alpine)

    Host->>Compose: docker compose up (Inyecta %COMPUTERNAME% e IP)
    Compose->>Entrypoint: Inicia contenedor con HOST_COMPUTERNAME y host_info.env
    Entrypoint->>Entrypoint: Autodetección de Host: SERVIDOREX / servidorex / IPs
    Entrypoint->>Entrypoint: Genera Hospital Root CA (CA:TRUE)
    Entrypoint->>Entrypoint: Genera Certificado con SAN (servidorex, IPs, localhost) firmado por Root CA
    Entrypoint->>Nginx: Inicia Nginx con SSL y endpoints de descarga
    Cliente->>Nginx: GET http://servidorex/seguridad
    Nginx-->>Cliente: Portal web con botón de descarga
    Cliente->>Nginx: Descarga instalar-certificado.bat + hospital-ca.crt
    Cliente->>Cliente: Ejecutar como Admin (certutil instala Root CA en Windows)
    Cliente->>Nginx: GET https://servidorex
    Nginx-->>Cliente: Conexión HTTPS 100% Segura (Candado Verde/Gris sin advertencias)
```

---

## 3. Core Technical Implementation

### A. Autodetección Dinámica en `docker-entrypoint.sh`
```sh
# Autodetección del nombre de equipo del host físico
DETECTED_HOST=""
if [ -f "/etc/nginx/ssl/host_info.env" ]; then
    DETECTED_HOST=$(grep -E '^PC_NAME=' /etc/nginx/ssl/host_info.env | cut -d'=' -f2 | tr -d ' ' | tr -d '\r')
fi
if [ -z "$DETECTED_HOST" ]; then
    DETECTED_HOST=$(echo "${HOST_COMPUTERNAME:-${PC_NAME:-servidorex}}" | tr -d ' ' | tr -d '\r')
fi

HOST_UPPER=$(echo "$DETECTED_HOST" | tr '[:lower:]' '[:upper:]')
HOST_LOWER=$(echo "$DETECTED_HOST" | tr '[:upper:]' '[:lower:]')

# Inclusión en Subject Alternative Names (SAN)
# DNS.1 = $HOST_UPPER (SERVIDOREX)
# DNS.2 = $HOST_LOWER (servidorex)
# DNS.3 = $HOST_LOWER.local
# DNS.4 = servidorex
# DNS.5 = SERVIDOREX
# DNS.6 = servidorex.local
# DNS.7 = JOSEBRACAMONTE
# DNS.8 = josebracamonte
# DNS.9 = localhost
# IP.1  = 127.0.0.1
# IP.2  = $PRIMARY_IP
```

### B. Endpoints de Nginx para Clientes
- `/hospital-ca.crt`: Descarga directa del certificado público de la Root CA.
- `/instalar-certificado.bat`: Script que ejecuta `certutil -addstore -f "Root"` en la máquina cliente.
- `/seguridad`: Asistente visual con guía de 3 pasos en 10 segundos.

---

## 4. Beneficios Operativos
1. **Cero Advertencias en Navegadores:** Al coincidir el nombre exacto de la URL (`https://servidorex`) con el SAN y estar la Root CA instalada en el almacén de Windows, Chrome y Edge eliminan la pantalla roja.
2. **Portabilidad Total:** Si se ejecuta en desarrollo en `JOSEBRACAMONTE` o en producción en `SERVIDOREX`, el sistema se adapta automáticamente sin modificar código.
