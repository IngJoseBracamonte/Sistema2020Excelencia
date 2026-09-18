# Resiliencia de Despliegue en Producción (GitHub GHCR) y Soporte de IP Dinámica

## 1. Executive Summary
El presente documento define la arquitectura y estandarización del proceso de despliegue, actualización y sincronización de red del Sistema Sat Hospitalario en entornos Windows Server / Enterprise. Garantiza descarga directa y orquestación con imágenes oficiales publicadas en GitHub Container Registry (GHCR), tolerancia a cambios de dirección IP asignados por DHCP mediante reverse-proxy interno y resolución NetBIOS, arranque asistido de Docker Desktop y sanitización estricta de variables de entorno para Docker Compose.

---

## 2. Diagrama de Arquitectura de Red y Despliegue

```mermaid
graph TD
    subgraph Host_Windows [Servidor Windows / Host]
        NetAdapter["Adaptador de Red (Ethernet / Wi-Fi)"]
        DynamicIP["IP Dinámica (DHCP / LAN)"]
        HostName["Hostname NetBIOS (e.g. SERVIDOREX)"]
        DockerDaemon["Docker Desktop (Linux Containers Engine)"]
        MySQL_Host["MySQL Server Nativo (Puerto 3306)"]
    end

    subgraph Docker_Network [sat-hospital-network (Bridge)]
        Frontend["sat-frontend (Nginx Reverse Proxy :80/:443)"]
        Backend["sat-api (.NET 9 WebAPI :8080)"]
        Redis["sat-redis (:6379)"]
        Watchtower["sat-watchtower (Auto-Update GHCR)"]
    end

    subgraph Clients_LAN [Estaciones de Trabajo en Red]
        PC1["Enfermería / Admisión (http://SERVIDOREX o http://IP)"]
        PC2["Farmacia / Depósito (http://SERVIDOREX o http://IP)"]
        PC3["Administración (http://SERVIDOREX o http://IP)"]
    end

    NetAdapter --> DynamicIP
    Clients_LAN -->|HTTP :80| Frontend
    Frontend -->|Proxy /api/ & /hub/| Backend
    Backend -->|host.docker.internal:3306| MySQL_Host
    Backend -->|Cache| Redis
    Watchtower -->|Polling GHCR| Backend
```

---

## 3. Principios de Resiliencia Implementados

### 3.1. Descarga e Instalación Predeterminada desde GitHub (GHCR)
*   Las imágenes oficiales de producción (`ghcr.io/ingjosebracamonte/sistema-sat-api:latest` y `ghcr.io/ingjosebracamonte/sistema-sat-frontend:latest`) son descargadas directamente por `install.ps1`, `update.ps1` y `setup-production.ps1`.
*   Se desacopla por completo el entorno del servidor de las herramientas de compilación (.NET SDK, Node.js, Angular CLI), requiriendo únicamente Docker Desktop y MySQL.

### 3.2. Tolerancia a Variación Dinámica de IP (DHCP / Cambio de Red)
*   **Reverse-Proxy Nginx Multihost**: Nginx se enlaza a `0.0.0.0:80` en el host, respondiendo a cualquier petición entrante independientemente de la IP que el router asigne al servidor.
*   **Enlace por Hostname NetBIOS**: Los clientes pueden conectarse de manera persistente usando el nombre de la máquina (por ejemplo `http://SERVIDOREX` o `http://ServidorEx`), resolviendo localmente vía NetBIOS/LLMNR sin requerir IP estática.
*   **CORS Abierto en Modo Local/Docker**: `ServiceExtensions.cs` habilita `policy.SetIsOriginAllowed(origin => true)` para entornos no-cloud (`DeploymentSettings:Mode != "Cloud"`), permitiendo que cualquier cliente de la subred consuma la API sin bloqueos de origen cruzado.
*   **Sincronización Automatizada**: Función `Get-CurrentLocalIP` en PowerShell que localiza la interfaz física con ruta activa `0.0.0.0/0`, descartando adaptadores virtuales (WSL, Hyper-V, Loopback) y actualizando `.env` de forma transparente.

### 3.3. Prevención de Corrupción en Docker Compose y Sanitización de Secretos
*   **Procesamiento Línea por Línea**: La función `Configure-ComposeFile` reemplaza los comentarios de `image:` y `build:` línea a línea con control de indentación exacta, eliminando anomalías de parseo de bloques YAML.
*   **Sanitización de JWT Secret**: Se eliminan símbolos reservados (`$`, `%`) en el secreto del JWT para evitar advertencias y sustituciones vacías de variables no declaradas durante la interpretación de Docker Compose.

### 3.4. Auto-Arranque Asistido del Motor Docker
*   `Ensure-DockerRunning` detecta caídas de la tubería `npipe:////./pipe/dockerDesktopLinuxEngine`. Si el motor no responde, inicia `Docker Desktop.exe` minimizado y espera reactivamente hasta 60 segundos con indicador visual de progreso antes de abortar.

---

## 4. Guía Operativa para el Administrador

1. **Instalación Inicial**: Ejecutar `MENU_ADMINISTRADOR.bat` y seleccionar la opción **[1] INSTALACION RAPIDA / PRODUCCION (GitHub GHCR)**.
2. **Inicio Diario**: Seleccionar la opción **[2] INICIAR SERVICIOS**, la cual detecta la IP actual de la red y arranca los servicios.
3. **Cambio de Red / Nueva IP por DHCP**: Si el servidor se traslada o cambia de IP, simplemente seleccionar la opción **[10] SINCRONIZAR IP DE RED DINAMICA** o ejecutar `.\sync-ip.ps1`.
4. **Actualización de Versión**: Seleccionar la opción **[7] ACTUALIZAR Y RECONSTRUIR**, presionando `Enter` para descargar de forma automática las imágenes más recientes de GitHub.
