#!/bin/bash
# Installs/updates SkyKart (ECB marketplace) at https://skykart.apapps.me on this VPS.
set -euo pipefail
SITE=skykart.apapps.me
APP_DIR=/opt/skykart
SVC=skykart
PUBLIC_IP=129.225.73.35
EMAIL=luckykumar20142@gmail.com

# Pick a free port (keep the one already used if this is an update)
if [ -f /etc/systemd/system/$SVC.service ]; then
  PORT=$(grep -oP 'ASPNETCORE_URLS=http://127.0.0.1:\K[0-9]+' /etc/systemd/system/$SVC.service)
else
  PORT=8096
  while ss -ltn | awk '{print $4}' | grep -q ":$PORT\$"; do PORT=$((PORT+1)); done
fi
echo "PORT=$PORT"

mkdir -p $APP_DIR/App_Data
systemctl stop $SVC 2>/dev/null || true
find $APP_DIR -mindepth 1 -maxdepth 1 ! -name App_Data -exec rm -rf {} +
tar -xzf /tmp/skykart.tar.gz -C $APP_DIR
chown -R www-data:www-data $APP_DIR

DOTNET=$(command -v dotnet)
cat > /etc/systemd/system/$SVC.service <<EOF
[Unit]
Description=SkyKart (ECB marketplace)
After=network.target

[Service]
User=www-data
Group=www-data
WorkingDirectory=$APP_DIR
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:$PORT
Environment="ConnectionStrings__DefaultConnection=Data Source=$APP_DIR/App_Data/skykart.db"
Environment=DOTNET_GCHeapHardLimit=0x10000000
ExecStart=$DOTNET $APP_DIR/ECB.Web.dll
Restart=on-failure
RestartSec=3

[Install]
WantedBy=multi-user.target
EOF

# nginx: keep any certbot-managed config if it already exists
if [ ! -f /etc/nginx/sites-available/$SITE ] || ! grep -q "managed by Certbot" /etc/nginx/sites-available/$SITE; then
cat > /etc/nginx/sites-available/$SITE <<EOF
server {
    listen 80;
    listen [::]:80;
    server_name $SITE;
    client_max_body_size 20m;
    location / {
        proxy_pass http://127.0.0.1:$PORT;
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
else
  sed -i "s#proxy_pass http://127.0.0.1:[0-9]*;#proxy_pass http://127.0.0.1:$PORT;#" /etc/nginx/sites-available/$SITE
fi
ln -sfn /etc/nginx/sites-available/$SITE /etc/nginx/sites-enabled/$SITE
nginx -t
systemctl reload nginx

systemctl daemon-reload
systemctl enable $SVC >/dev/null 2>&1
systemctl restart $SVC
sleep 8
systemctl is-active $SVC && echo SERVICE_OK || { journalctl -u $SVC -n 40 --no-pager; exit 1; }
curl -s -o /dev/null -w "LOCAL_HTTP=%{http_code}\n" -H "Host: $SITE" http://127.0.0.1/

resolved=$(getent ahostsv4 $SITE | awk '{print $1; exit}' || true)
if [ "$resolved" = "$PUBLIC_IP" ]; then
  if ! grep -q "managed by Certbot" /etc/nginx/sites-available/$SITE; then
    command -v certbot >/dev/null || apt-get install -y certbot python3-certbot-nginx
    certbot --nginx -n --agree-tos --email $EMAIL -d $SITE --redirect && echo CERT_OK || echo CERT_FAILED
  else
    echo CERT_ALREADY
  fi
else
  echo "DNS_NOT_READY resolved='${resolved:-none}'"
fi
rm -f /tmp/skykart.tar.gz /tmp/skykart-setup.sh
echo DEPLOY_DONE
