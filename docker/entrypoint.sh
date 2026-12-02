#!/bin/sh
CERT_DIR="$HOME/.aspnet/DataProtection-Keys"
CERT_FILE="$CERT_DIR/dataprotection-cert.pfx"

if [ ! -f "$CERT_FILE" ]; then
    openssl req -x509 -newkey rsa:2048 -keyout /tmp/key.pem -out /tmp/cert.pem \
        -days 3650 -nodes -subj "/CN=SqlThunderstorm-DataProtection"
    openssl pkcs12 -export -out "$CERT_FILE" -inkey /tmp/key.pem -in /tmp/cert.pem -passout pass:
    rm /tmp/key.pem /tmp/cert.pem
fi

exec dotnet SqlThunderstorm.Web.dll
