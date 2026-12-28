# ══════════════════════════════════════════════════════════════════════════════
# Dockerfile — Sistema Sat Hospitalario Frontend (Angular 19)
# Multi-stage: Node 22 (build) → Nginx Alpine (serve)
# ══════════════════════════════════════════════════════════════════════════════

# Stage 1: Build Angular
FROM node:22-alpine AS build
WORKDIR /app

ARG LAST_PR=""
ARG LAST_PR_TITLE=""
ARG BUILD_SHA=""

# Copiar package files e instalar dependencias (cache layer)
COPY package*.json ./
RUN npm ci --ignore-scripts --prefer-offline --no-audit --legacy-peer-deps

# Copiar código fuente, sincronizar versión/PR y compilar.
# BUILD_SHA se entrega explícitamente al proceso Node; en plataformas que no lo
# suministren, generate-version.mjs crea un identificador único por compilación.
COPY . .
RUN BUILD_SHA="${BUILD_SHA}" LAST_PR="${LAST_PR}" LAST_PR_TITLE="${LAST_PR_TITLE}" npm run build

# Stage Dev: Live reload with ng serve
FROM node:22-alpine AS dev
WORKDIR /app
COPY package*.json ./
RUN npm ci --ignore-scripts --prefer-offline --no-audit --legacy-peer-deps
COPY . .
ENV CHOKIDAR_USEPOLLING=true
EXPOSE 80 4200
USER node
ENTRYPOINT ["npm", "start", "--", "--host", "0.0.0.0", "--port", "80", "--poll", "2000"]

# Stage 2: Serve con Nginx (Production Default)
FROM nginx:alpine AS final

ARG TZ=America/Caracas

LABEL maintainer="SistemaSatHospitalario" \
      description="Hospital System Frontend PWA" \
      version="4.0.0"

# Instalar curl, openssl y libcap para healthcheck, generación de certs SSL y bind de puertos no-root
RUN apk add --no-cache curl openssl libcap tzdata \
    && setcap 'cap_net_bind_service=+ep' /usr/sbin/nginx

ENV TZ=${TZ}

# Copiar el build de Angular al directorio de Nginx
COPY --from=build /app/dist/sistema-sat-hospitalario.frontend/browser /usr/share/nginx/html

# Copiar configuración Nginx personalizada (proxy a API + SPA routing)
COPY nginx.conf /etc/nginx/conf.d/default.conf

# Copiar script de entrypoint para automatización SSL
COPY docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh

# Seguridad: preparar permisos completos para correr contenedor como usuario no-root 'nginx'
RUN mkdir -p /etc/ssl/certs /etc/ssl/private /etc/nginx/ssl /etc/nginx/conf.d /usr/share/nginx/html /var/cache/nginx /var/log/nginx /var/run /run \
    && touch /var/run/nginx.pid \
    && chown -R nginx:nginx /etc/ssl /etc/nginx /usr/share/nginx/html /var/cache/nginx /var/log/nginx /var/run /run /var/run/nginx.pid \
    && chmod -R 775 /etc/ssl /etc/nginx /usr/share/nginx/html /var/cache/nginx /var/log/nginx /var/run /run

EXPOSE 80 443

# Ejecutar como usuario no privilegiado (resuelve docker:S6471)
USER nginx

# Health check nativo Docker
HEALTHCHECK --interval=30s --timeout=5s --retries=3 --start-period=10s \
    CMD curl -f http://localhost:80/ || exit 1

ENTRYPOINT ["/docker-entrypoint.sh"]
CMD ["nginx", "-g", "daemon off;"]
