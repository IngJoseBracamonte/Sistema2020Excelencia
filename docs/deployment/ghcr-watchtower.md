# Publicación y actualización de imágenes GHCR

El workflow `.github/workflows/docker-publish.yml` construye y publica, al actualizar `main`:

- `ghcr.io/ingjosebracamonte/sistema-sat-api:latest`
- `ghcr.io/ingjosebracamonte/sistema-sat-frontend:latest`

También publica una etiqueta inmutable con el SHA completo del commit. El build se ejecuta en `ubuntu-latest`; no usa Docker Desktop ni el runner Windows de despliegue.

## Requisitos en GitHub

1. El workflow usa `GITHUB_TOKEN` con `packages: write`; no requiere PAT para publicar.
2. Después de la primera publicación, comprobar en **GitHub → Packages** que ambos paquetes existen y que el repositorio tiene permiso para publicar en ellos.
3. Si se mantienen privados, Watchtower necesita credenciales con permiso `read:packages`.

## Requisitos en el servidor

En el archivo `.env` que consume Docker Compose (no subirlo a Git):

- `GHCR_USER=IngJoseBracamonte`
- `GHCR_TOKEN=<PAT con read:packages>`

El token no debe guardarse en el repositorio, en el YAML ni en logs. No imprimir su valor al diagnosticar. El Compose ya pasa esas variables a Watchtower como `REPO_USER` y `REPO_PASS`.

Después de cambiar el `.env`, recrear Watchtower para que reciba las variables nuevas:

```powershell
docker compose up -d --force-recreate watchtower
docker inspect sat-watchtower --format '{{range .Config.Env}}{{println .}}{{end}}' | Select-String 'REPO_USER|REPO_PASS'
```

El segundo comando debe usarse con cuidado: no compartir su salida completa porque podría revelar el token. Para una comprobación segura, inspeccionar solo si las variables existen y si `REPO_PASS` no está vacío, sin imprimir el valor.

Comprobar autenticación y actualización:

```powershell
docker logs --since 10m sat-watchtower
docker compose pull api frontend
docker compose up -d api frontend
docker image inspect ghcr.io/ingjosebracamonte/sistema-sat-api:latest --format '{{.Id}}'
docker image inspect ghcr.io/ingjosebracamonte/sistema-sat-frontend:latest --format '{{.Id}}'
```

El `pull` manual permite separar un problema de credenciales/registro de un problema del ciclo de polling de Watchtower. No ejecutar comandos que impriman el contenido del PAT.
