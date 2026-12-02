#!/bin/sh
set -e

# ==============================================================================
# Entrypoint — Sistema Sat Hospitalario Frontend (Docker Engine)
# Generador Automático de Autoridad Certificadora Raíz (Root CA) y Certificados SSL
# con SAN dinámico para todas las IPs locales y nombres de equipo.
# ==============================================================================

CERT_DIR="/etc/ssl/certs"
KEY_DIR="/etc/ssl/private"
HTML_DIR="/usr/share/nginx/html"

CA_KEY="$KEY_DIR/hospital-ca.key"
CA_CERT="$CERT_DIR/hospital-ca.crt"
SERVER_KEY="$KEY_DIR/selfsigned.key"
SERVER_CERT="$CERT_DIR/selfsigned.crt"

mkdir -p "$CERT_DIR" "$KEY_DIR" "$HTML_DIR"

# 1. Verificar si existen certificados personalizados montados en /etc/nginx/ssl con SAN válido para servidorex y 192.168.0.2
USE_MOUNTED_CERT="false"
if [ -f "/etc/nginx/ssl/server.crt" ] && [ -f "/etc/nginx/ssl/server.key" ]; then
    SAN_TEXT=$(openssl x509 -in /etc/nginx/ssl/server.crt -noout -ext subjectAltName 2>/dev/null || true)
    if echo "$SAN_TEXT" | grep -qi "servidorex" && echo "$SAN_TEXT" | grep -q "192\.168\.0\.2"; then
        USE_MOUNTED_CERT="true"
    else
        echo "[Entrypoint] ⚠️ Certificado montado en /etc/nginx/ssl no contiene SAN para servidorex y 192.168.0.2; generando certificado interno completo..."
    fi
fi

if [ "$USE_MOUNTED_CERT" = "true" ]; then
    echo "[Entrypoint] ✅ Certificados SSL montados válidos encontrados en /etc/nginx/ssl."
    FINAL_CERT="/etc/nginx/ssl/server.crt"
    FINAL_KEY="/etc/nginx/ssl/server.key"
    if [ -f "/etc/nginx/ssl/hospital-ca.crt" ]; then
        cp -f "/etc/nginx/ssl/hospital-ca.crt" "$HTML_DIR/hospital-ca.crt" 2>/dev/null || true
    fi
else
    # 2. Generar o verificar Autoridad Raíz (Root CA)
    if [ ! -f "$CA_KEY" ] || [ ! -f "$CA_CERT" ]; then
        echo "[Entrypoint] 🔐 Creando Autoridad Certificadora Raíz Corporativa (Hospital Root CA)..."
        openssl req -x509 -new -nodes -newkey rsa:2048 -days 3650 \
            -keyout "$CA_KEY" -out "$CA_CERT" \
            -subj "/C=VE/ST=Distrito Capital/L=Caracas/O=Sistema Sat Hospitalario/OU=Infraestructura IT/CN=Sistema Sat Hospitalario Root CA"
        echo "[Entrypoint] ✅ Hospital Root CA creada exitosamente en $CA_CERT"
    fi

    # 3. Autodetección Dinámica del Nombre de Equipo (Host) y Direcciones IP
    DETECTED_HOST=""

    # Prioridad A: Archivo host_info.env montado desde el host
    if [ -f "/etc/nginx/ssl/host_info.env" ]; then
        DETECTED_HOST=$(grep -E '^PC_NAME=' /etc/nginx/ssl/host_info.env | cut -d'=' -f2 | tr -d ' ' | tr -d '\r' || true)
    fi

    # Prioridad B: Variables inyectadas por Docker Compose desde el sistema operativo
    if [ -z "$DETECTED_HOST" ]; then
        DETECTED_HOST=$(echo "${HOST_COMPUTERNAME:-${PC_NAME:-}}" | tr -d ' ' | tr -d '\r')
    fi

    # Prioridad C: Fallback garantizado a servidorex
    if [ -z "$DETECTED_HOST" ]; then
        DETECTED_HOST="servidorex"
    fi

    HOST_UPPER=$(echo "$DETECTED_HOST" | tr '[:lower:]' '[:upper:]')
    HOST_LOWER=$(echo "$DETECTED_HOST" | tr '[:upper:]' '[:lower:]')

    PRIMARY_IP="${LOCAL_IP:-}"
    if [ -z "$PRIMARY_IP" ] && [ -f "/etc/nginx/ssl/host_info.env" ]; then
        PRIMARY_IP=$(grep -E '^LOCAL_IP=' /etc/nginx/ssl/host_info.env | cut -d'=' -f2 | tr -d ' ' | tr -d '\r' || true)
    fi
    # Evitar tomar IPs internas del bridge Docker (172.16-31.x.x); usar 192.168.0.2 como IP oficial de servidorex
    case "$PRIMARY_IP" in
        ""|172.1[6-9].*|172.2[0-9].*|172.3[0-1].*)
            PRIMARY_IP="192.168.0.2"
            ;;
    esac

    SERVER_NAME="${DOMAIN_NAME:-hospital.local}"

    echo "[Entrypoint] 🖥️ Nombre de Servidor Autodetectado: $HOST_UPPER / $HOST_LOWER"
    echo "[Entrypoint] 🌐 IP Primaria Autodetectada: $PRIMARY_IP (Fija LAN: 192.168.0.2)"

    # 4. Crear archivo de configuración OpenSSL con extensiones v3_req / SAN
    EXT_FILE="/tmp/server_san.cnf"
    cat <<EOF > "$EXT_FILE"
[req]
default_bits       = 2048
distinguished_name = req_distinguished_name
req_extensions     = v3_req
prompt             = no

[req_distinguished_name]
C  = VE
ST = Distrito Capital
L  = Caracas
O  = Sistema Sat Hospitalario
OU = Portal Hospitalario
CN = $HOST_UPPER

[v3_req]
basicConstraints     = CA:FALSE
keyUsage             = nonRepudiation, digitalSignature, keyEncipherment
extendedKeyUsage     = serverAuth
subjectAltName       = @alt_names

[alt_names]
DNS.1  = $HOST_UPPER
DNS.2  = $HOST_LOWER
DNS.3  = $HOST_LOWER.local
DNS.4  = servidorex
DNS.5  = SERVIDOREX
DNS.6  = servidorex.local
DNS.7  = JOSEBRACAMONTE
DNS.8  = josebracamonte
DNS.9  = localhost
DNS.10 = *.local
DNS.11 = hospital.local
DNS.12 = $SERVER_NAME
IP.1   = 127.0.0.1
IP.2   = 192.168.0.2
EOF

    if [ "$PRIMARY_IP" != "127.0.0.1" ] && [ "$PRIMARY_IP" != "192.168.0.2" ]; then
        echo "IP.3   = $PRIMARY_IP" >> "$EXT_FILE"
    fi

    # 5. Generar clave privada del servidor y Solicitud de Certificado (CSR)
    CSR_FILE="/tmp/server.csr"
    openssl req -new -nodes -newkey rsa:2048 \
        -keyout "$SERVER_KEY" -out "$CSR_FILE" \
        -config "$EXT_FILE"

    # 6. Firmar el certificado del servidor CON la Root CA (Cadena de Confianza Válida)
    echo "[Entrypoint] ✍️ Firmando certificado de servidor con la Root CA..."
    openssl x509 -req -in "$CSR_FILE" -CA "$CA_CERT" -CAkey "$CA_KEY" -CAcreateserial \
        -out "$SERVER_CERT" -days 3650 \
        -extensions v3_req -extfile "$EXT_FILE"

    rm -f "$CSR_FILE" "$EXT_FILE"

    FINAL_CERT="$SERVER_CERT"
    FINAL_KEY="$SERVER_KEY"

    # Publicar CA pública en la raíz web para descarga de clientes
    cp -f "$CA_CERT" "$HTML_DIR/hospital-ca.crt"
    chmod 644 "$HTML_DIR/hospital-ca.crt"
    echo "[Entrypoint] 📥 Certificado público de confianza publicado en /hospital-ca.crt"
fi

# 7. Generar instalador automático .bat para computadoras clientes Windows
cat << 'EOF' > "$HTML_DIR/instalar-certificado.bat"
@echo off
setlocal enabledelayedexpansion
title Instalador de Certificado SSL - Sistema Sat Hospitalario
color 0b

echo ==============================================================================
echo       SISTEMA SAT HOSPITALARIO - INSTALADOR DE CERTIFICADO DE SEGURIDAD
echo ==============================================================================
echo.

:: Verificar permisos de Administrador
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [AVISO] Se requieren permisos de Administrador para registrar el certificado.
    echo Solicitando elevacion de privilegios...
    powershell -Command "Start-Process cmd -ArgumentList '/c \"\"%~f0\"\"' -Verb RunAs"
    exit /b
)

set "TARGET_CERT=%~dp0hospital-ca.crt"

if not exist "!TARGET_CERT!" (
    echo [1/2] Descargando Certificado Raiz de Seguridad desde el servidor...
    curl -k -s -o "%TEMP%\hospital-ca.crt" "%~1/hospital-ca.crt" 2>nul
    if not exist "%TEMP%\hospital-ca.crt" (
        powershell -Command "try { Invoke-WebRequest -Uri '%~1/hospital-ca.crt' -OutFile '%TEMP%\hospital-ca.crt' } catch {}"
    )
    set "TARGET_CERT=%TEMP%\hospital-ca.crt"
)

if not exist "!TARGET_CERT!" (
    echo [ERROR] No se pudo encontrar el archivo hospital-ca.crt en esta carpeta
    echo         ni descargar desde el servidor.
    echo.
    echo Por favor asegurese de colocar 'hospital-ca.crt' junto a este archivo bat.
    pause
    exit /b 1
)

echo [2/2] Instalando certificado en Autoridades Raiz de Confianza de Windows...
certutil -addstore -f "Root" "!TARGET_CERT!" >nul 2>&1

if %errorlevel% equ 0 (
    echo.
    echo ==============================================================================
    echo  [EXITO] Certificado de seguridad instalado correctamente.
    echo  A partir de ahora Google Chrome y Microsoft Edge reconoceran el servidor
    echo  como SEGURO (Candado Seguro) sin ningun anuncio de peligro.
    echo ==============================================================================
) else (
    echo.
    echo [ERROR] No se pudo registrar el certificado automaticamente con certutil.
)

echo.
echo Presione cualquier tecla para salir...
pause >nul
EOF
chmod 644 "$HTML_DIR/instalar-certificado.bat"

# 8. Generar portal web amigable /seguridad.html
cat << 'EOF' > "$HTML_DIR/seguridad.html"
<!DOCTYPE html>
<html lang="es">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <title>Seguridad SSL — Sistema Sat Hospitalario</title>
    <script src="https://cdn.tailwindcss.com"></script>
    <link href="https://fonts.googleapis.com/css2?family=Plus+Jakarta+Sans:wght@400;600;700;800&display=swap" rel="stylesheet">
    <style>
        body { font-family: 'Plus Jakarta Sans', sans-serif; background: #070d18; }
        .glass-panel { background: rgba(15, 23, 42, 0.75); backdrop-filter: blur(16px); border: 1px solid rgba(255, 255, 255, 0.08); }
    </style>
</head>
<body class="min-h-screen text-slate-200 flex items-center justify-center p-4">
    <div class="glass-panel max-w-xl w-full rounded-3xl p-8 shadow-2xl relative overflow-hidden">
        <div class="absolute -top-24 -right-24 w-48 h-48 bg-emerald-500/10 rounded-full blur-3xl pointer-events-none"></div>
        <div class="flex items-center gap-4 mb-6">
            <div class="w-12 h-12 rounded-2xl bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400 text-2xl">
                🔒
            </div>
            <div>
                <h1 class="text-xl font-bold text-white tracking-tight">Seguridad y Certificados HTTPS</h1>
                <p class="text-xs text-slate-400">Sistema Sat Hospitalario — Conexión Segura</p>
            </div>
        </div>

        <p class="text-sm text-slate-300 mb-6 leading-relaxed">
            Para eliminar el anuncio de advertencia en tu navegador y habilitar el <strong class="text-emerald-400">candado de seguridad verde</strong> de por vida en esta computadora, instala la Autoridad Certificadora Raíz del hospital:
        </p>

        <div class="space-y-3 mb-8">
            <a href="/instalar-certificado.bat" download class="flex items-center justify-between p-4 rounded-2xl bg-emerald-600 hover:bg-emerald-500 text-white font-bold text-xs uppercase tracking-wider transition-all shadow-lg shadow-emerald-500/20 group">
                <span class="flex items-center gap-3">
                    <span class="text-lg">⚡</span>
                    <span>Descargar Instalador Automático (.bat)</span>
                </span>
                <span class="text-emerald-200 group-hover:translate-x-1 transition-transform">→</span>
            </a>

            <a href="/hospital-ca.crt" download class="flex items-center justify-between p-4 rounded-2xl bg-white/5 hover:bg-white/10 border border-white/10 text-slate-300 font-bold text-xs uppercase tracking-wider transition-all">
                <span class="flex items-center gap-3">
                    <span class="text-lg">📄</span>
                    <span>Descargar Certificado Raíz Directo (.crt)</span>
                </span>
                <span class="text-slate-500">Descargar</span>
            </a>
        </div>

        <div class="border-t border-white/10 pt-6">
            <h2 class="text-xs font-bold text-slate-400 uppercase tracking-widest mb-3">Instrucciones Rápidas (10 Segundos)</h2>
            <ol class="text-xs text-slate-300 space-y-2 list-decimal list-inside leading-relaxed">
                <li>Descarga el archivo <strong class="text-white">instalar-certificado.bat</strong> con el botón verde.</li>
                <li>Haz clic derecho sobre el archivo descargado y selecciona <strong class="text-amber-400">"Ejecutar como Administrador"</strong>.</li>
                <li>Presiona <strong class="text-white">"Sí"</strong> en la confirmación de Windows y reinicia tu navegador.</li>
            </ol>
        </div>

        <div class="mt-8 text-center">
            <a href="/" class="text-xs text-slate-400 hover:text-white transition-colors underline">Volver al Sistema Hospitalario</a>
        </div>
    </div>
</body>
</html>
EOF
chmod 644 "$HTML_DIR/seguridad.html"

# 9. Actualizar nginx.conf para apuntar a los certificados válidos
echo "[Entrypoint] 🔄 Actualizando configuración de Nginx con certificados seguros..."
sed -i "s|ssl_certificate[[:space:]]*/etc/nginx/ssl/server.crt;|ssl_certificate $FINAL_CERT;|g" /etc/nginx/conf.d/default.conf
sed -i "s|ssl_certificate_key[[:space:]]*/etc/nginx/ssl/server.key;|ssl_certificate_key $FINAL_KEY;|g" /etc/nginx/conf.d/default.conf

echo "[Entrypoint] 🚀 Configuración SSL Corporativa lista. Iniciando Nginx..."
exec "$@"
