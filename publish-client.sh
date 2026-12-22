#!/bin/bash
# Клиентская сборка для передачи другим пользователям: самодостаточная
# win-x64 сборка + appsettings.json только с адресом API (без пароля БД).
# Запуск из git bash: ./publish-client.sh
set -e

root="$(cd "$(dirname "$0")" && pwd)"
out="$root/dist/AdaptablePlan"
api_url="https://152.70.3.132:8443"
cert_thumbprint="1CE1C19D0CE453B16C27628543A552F28CC6CEEE"

rev=$(git -C "$root" rev-list --count HEAD)
version="$(date +%Y.%m.%d).$rev"

rm -rf "$out"
mkdir -p "$out"
dotnet publish "$root/AdaptablePlan.Desktop/AdaptablePlan.Desktop.csproj" -c Release -r win-x64 --self-contained true -o "$out" -p:Version="$version" --nologo

cat > "$out/appsettings.json" <<EOF
{
  "DbType": "Api",
  "Api": {
    "BaseUrl": "$api_url",
    "CertThumbprint": "$cert_thumbprint"
  }
}
EOF

echo "Клиентская сборка: $out ($version)"
