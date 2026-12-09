#!/bin/bash
# Install nginx + systemd for https://e-commerce.apapps.me on the Oracle VPS.
# Run as root: sudo bash install-oracle.sh
set -euo pipefail

if [ "$(id -u)" -ne 0 ]; then
  echo "Run as root (sudo)." >&2
  exit 1
fi

APP_DIR="${APP_DIR:-/opt/ecb}"
APP_USER="${APP_USER:-www-data}"
BIND_PORT="${BIND_PORT:-8095}"
SITE_NAME="${SITE_NAME:-e-commerce.apapps.me}"
CERTBOT_EMAIL="${CERTBOT_EMAIL:-luckykumar20142@gmail.com}"
PUBLIC_IP="${PUBLIC_IP:-129.225.73.35}"

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y nginx openssl curl certbot python3-certbot-nginx

mkdir -p "$APP_DIR/App_Data"
chown -R "$APP_USER:$APP_USER" "$APP_DIR"

cat > /etc/systemd/system/ecb.service <<EOF
[Unit]
Description=E-Commerce Business
After=network.target

[Service]
User=$APP_USER
Group=$APP_USER
WorkingDirectory=$APP_DIR
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:${BIND_PORT}
Environment=ConnectionStrings__DefaultConnection=Data Source=${APP_DIR}/App_Data/ecb.db
ExecStart=/usr/bin/dotnet ${APP_DIR}/ECB.Web.dll
Restart=on-failure
RestartSec=3

[Install]
WantedBy=multi-user.target
EOF

systemctl daemon-reload
systemctl enable ecb.service

mkdir -p /etc/ssl/ecb
if [ -f "/etc/letsencrypt/live/${SITE_NAME}/fullchain.pem" ]; then
  SSL_CERT=/etc/letsencrypt/live/${SITE_NAME}/fullchain.pem
  SSL_KEY=/etc/letsencrypt/live/${SITE_NAME}/privkey.pem
else
  if [ ! -f /etc/ssl/ecb/fullchain.pem ] || [ ! -f /etc/ssl/ecb/privkey.pem ]; then
    openssl req -x509 -nodes -newkey rsa:2048 -days 825 \
      -keyout /etc/ssl/ecb/privkey.pem \
      -out /etc/ssl/ecb/fullchain.pem \
      -subj "/CN=${SITE_NAME}" \
      -addext "subjectAltName=DNS:${SITE_NAME}"
  fi
  SSL_CERT=/etc/ssl/ecb/fullchain.pem
  SSL_KEY=/etc/ssl/ecb/privkey.pem
fi

cat > /etc/nginx/sites-available/${SITE_NAME} <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name ${SITE_NAME};

    location / {
        proxy_pass http://127.0.0.1:${BIND_PORT};
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;
        proxy_set_header Upgrade \$http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 180s;
    }
}

server {
    listen 443 ssl;
    listen [::]:443 ssl;
    server_name ${SITE_NAME};

    ssl_certificate ${SSL_CERT};
    ssl_certificate_key ${SSL_KEY};

    location / {
        proxy_pass http://127.0.0.1:${BIND_PORT};
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto \$scheme;
        proxy_set_header Upgrade \$http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 180s;
    }
}
EOF

ln -sfn /etc/nginx/sites-available/${SITE_NAME} /etc/nginx/sites-enabled/${SITE_NAME}
nginx -t
systemctl reload nginx

if [ -f "$APP_DIR/ECB.Web.dll" ]; then
  systemctl restart ecb.service
fi

resolved="$(getent ahostsv4 "$SITE_NAME" | awk '{print $1; exit}')"
if [ "$resolved" = "$PUBLIC_IP" ]; then
  certbot --nginx -n --agree-tos --email "$CERTBOT_EMAIL" \
    -d "$SITE_NAME" --redirect || echo "certbot failed; HTTP and the temporary certificate stay in place"
  nginx -t
  systemctl reload nginx
else
  echo "$SITE_NAME resolves to '${resolved:-none}', not ${PUBLIC_IP}. Skipped certbot."
fi
