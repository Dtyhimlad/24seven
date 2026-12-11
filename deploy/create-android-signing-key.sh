#!/usr/bin/env bash
# Run interactively on the owner's Unraid host, never in the application container.
set -euo pipefail
umask 077
dir=/mnt/user/appdata/24seven-signing
mkdir -p "$dir"
chmod 700 "$dir"
key="$dir/24seven-preview.p12"
if [[ -f "$key" ]]; then
  chmod 600 "$key"
  printf 'Existing signing key retained: %s\n' "$key"
else
  docker run --rm -it \
    --user "$(id -u):$(id -g)" \
    -v "$dir:/signing" eclipse-temurin:21-jdk \
    keytool -genkeypair -storetype PKCS12 -keyalg RSA -keysize 3072 \
    -validity 10000 -alias 24seven-preview -keystore /signing/24seven-preview.p12 \
    -dname "CN=24seven Preview"
  chmod 600 "$key"
fi
printf '\nKeep an encrypted offline backup of the key and password. Never commit or send either in chat.\n'
printf 'Configure the four GitHub Actions secrets using the documented procedure.\n'
printf 'To copy the Base64 value directly into GitHub, run: base64 -w0 %s\n' "$key"
