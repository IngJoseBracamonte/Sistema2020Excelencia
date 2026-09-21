# Guía de Actualización Automática y Live Reload en Docker (Sistema Sat Hospitalario)

Este documento detalla la arquitectura y los mecanismos configurados para que los contenedores de Docker reflejen automáticamente los cambios realizados en el código local de Backend (.NET 9) y Frontend (Angular 19) sin necesidad de reconstruir imágenes manualmente.

---

## 1. Arquitectura de Actualización en Caliente

Se han implementado dos mecanismos complementarios según el flujo de trabajo:

```mermaid
graph TD
    subgraph Host_Windows [Host Local Windows]
        Code_CS["src/**/*.cs (Backend)"]
        Code_TS["src/SistemaSatHospitalario.Frontend/**/*.ts, html (Frontend)"]
        Build_Dist["Frontend dist/ (npm run watch)"]
    end

    subgraph Docker_Dev [Modo Desarrollo Hot-Reload: docker-compose.dev.yml]
        API_Dev["Contenedor sat-api (dotnet watch)"]
        Front_Dev["Contenedor sat-frontend (ng serve --poll)"]
    end

    subgraph Docker_Prod_Watch [Modo Nginx/Compose Watch: docker compose watch]
        API_Watch["Rebuild incremental sat-api"]
        Front_Sync["Sync en caliente a /usr/share/nginx/html"]
    end

    Code_CS -->|Volume Mount| API_Dev
    Code_TS -->|Volume Mount| Front_Dev
    Build_Dist -->|Bind Mount :ro| Front_Sync
    Code_CS -->|Watch rebuild| API_Watch
```

---

## 2. Métodos de Uso

### Método A: Live Reload Total (Recomendado para Desarrollo Activo)
Utiliza los targets `dev` de los Dockerfiles con `dotnet watch` y `ng serve` vinculados directamente a tu código local en Windows:

```powershell
docker compose -f docker-compose.yml -f docker-compose.dev.yml up
```

- **Backend (.NET 9)**: Utiliza `dotnet watch` con `DOTNET_USE_POLLING_FILE_WATCHER=1`. Al guardar un archivo `.cs`, el runtime recompila y reinicia el servicio automáticamente en segundos.
- **Frontend (Angular 19)**: Utiliza `ng serve` con `CHOKIDAR_USEPOLLING=true`. Al guardar un archivo `.ts`, `.html` o `.css`, Angular recompila y actualiza la página en el navegador automáticamente.
- **Sin regeneración de imágenes**: No requiere ejecutar `docker build`.

---

### Método B: Docker Compose Watch Nativo (`develop.watch`)
Para quienes ejecutan el stack estándar con Nginx y desean sincronización en segundo plano:

```powershell
docker compose up -d
docker compose watch
```

- **Backend**: Detecta cambios en `./src` y ejecuta `action: rebuild` de forma incremental.
- **Frontend**: Detecta cambios en `./src/SistemaSatHospitalario.Frontend/dist` y los sincroniza instantáneamente con el contenedor Nginx (`action: sync`).

---

### Método C: Desarrollo Frontend con Build en Host y Nginx en Docker
Si prefieres compilar Angular desde tu terminal local para máxima velocidad:

1. Ejecuta el compilador continuo de Angular en la máquina anfitriona:
   ```powershell
   cd src/SistemaSatHospitalario.Frontend
   cmd /c npm run watch
   ```
2. Dado que [docker-compose.yml](file:///c:/Src/src/Sistema2020Excelencia/docker-compose.yml) tiene el bind mount:
   ```yaml
   volumes:
     - ./src/SistemaSatHospitalario.Frontend/dist/sistema-sat-hospitalario.frontend/browser:/usr/share/nginx/html:ro
   ```
   Cualquier cambio compilado en Windows se refleja **inmediatamente** en Nginx (puertos 80 y 443) sin reiniciar el contenedor.

---

## 3. Configuración y Segregación de Dockerfiles

Para garantizar que el código enviado a GitHub y a producción permanezca inalterado y optimizado, se mantiene una separación estricta:

### A. Entorno de Desarrollo Local (`Dockerfile.dev`)
Utilizado exclusivamente por `docker-compose.dev.yml` para sincronización en caliente desde el host:

- **[SistemaSatHospitalario.WebAPI/Dockerfile.dev](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Dockerfile.dev)**:
  ```dockerfile
  FROM mcr.microsoft.com/dotnet/sdk:9.0
  WORKDIR /app
  ENV ASPNETCORE_ENVIRONMENT=Development
  ENV ASPNETCORE_URLS=http://+:8080
  ENV DOTNET_USE_POLLING_FILE_WATCHER=1
  EXPOSE 8080
  ENTRYPOINT ["dotnet", "watch", "--project", "SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj", "run", "--no-launch-profile", "--urls", "http://0.0.0.0:8080"]
  ```

- **[SistemaSatHospitalario.Frontend/Dockerfile.dev](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/Dockerfile.dev)**:
  ```dockerfile
  FROM node:22-alpine
  WORKDIR /app
  COPY package*.json ./
  RUN npm ci --ignore-scripts --prefer-offline --no-audit --legacy-peer-deps
  COPY . .
  ENV CHOKIDAR_USEPOLLING=true
  ENV WATCHPACK_POLLING=true
  EXPOSE 80 4200
  ENTRYPOINT ["npm", "start", "--", "--host", "0.0.0.0", "--port", "80", "--poll", "2000"]
  ```

### B. Entorno de Producción GitHub (`Dockerfile`)
- **[SistemaSatHospitalario.WebAPI/Dockerfile](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Dockerfile)** y **[SistemaSatHospitalario.Frontend/Dockerfile](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/Dockerfile)** permanecen como los Dockerfiles de producción estándar subidos a GitHub.
- Configuración multi-stage con binarios precompilados en modo Release, ejecución como usuario no-root por seguridad (`USER app` / `nginx:nginx`), imágenes mínimas de runtime y healthchecks integrados.
- **Regla inviolable**: No se agregan ni mezclan parámetros de hot-reload o desarrollo en los Dockerfiles de producción.

---

## 4. Archivos de la Solución
1. [docker-compose.dev.yml](file:///c:/Src/src/Sistema2020Excelencia/docker-compose.dev.yml): Orquestación de desarrollo apuntando a `Dockerfile.dev` con monturas de volúmenes y variables de polling.
2. [docker-compose.yml](file:///c:/Src/src/Sistema2020Excelencia/docker-compose.yml): Orquestación base y reglas `develop.watch` de producción.
3. [SistemaSatHospitalario.WebAPI/Dockerfile.dev](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Dockerfile.dev): Imagen de desarrollo con `dotnet watch` y SDK completo.
4. [SistemaSatHospitalario.Frontend/Dockerfile.dev](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/Dockerfile.dev): Imagen de desarrollo con `ng serve --poll` y Node 22.
5. [SistemaSatHospitalario.WebAPI/Dockerfile](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Dockerfile): Dockerfile de producción para GitHub y despliegue real.
6. [SistemaSatHospitalario.Frontend/Dockerfile](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/Dockerfile): Dockerfile de producción para GitHub y despliegue real (Nginx Alpine).
7. [.dockerignore](file:///c:/Src/src/Sistema2020Excelencia/.dockerignore): Optimizado para evitar envío de binarios y dumps grandes (>1.6GB).

