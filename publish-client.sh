#!/bin/bash
# Клиентская сборка для передачи другим пользователям: самодостаточная
# win-x64 сборка + appsettings.json только с адресом API (без пароля БД),
# zip в dist/releases/<версия>.zip и подписанный dist/manifest.json.
# Запуск: ./publish-client.sh [--upload]
#   --upload               - выложить zip и манифест на сервер (client/)
#   --rollback <версия>    - подписать манифест на откат к выложенной версии
#                            (zip берётся с сервера из client/releases/)
# Ключ подписи (RSA PEM, вне репозитория): ~/.adaptableplan-update-key.pem
# или путь в UPDATE_KEY; ssh-ключ деплоя - DEPLOY_KEY.
set -e

root="$(cd "$(dirname "$0")" && pwd)"
out="$root/dist/AdaptablePlan"
api_url="https://152.70.3.132:8443"
cert_thumbprint="1CE1C19D0CE453B16C27628543A552F28CC6CEEE"
key="${UPDATE_KEY:-$HOME/.adaptableplan-update-key.pem}"
ssh_key="${DEPLOY_KEY:-$HOME/.ssh/ssh-key-2026-09-29.key}"
host="ubuntu@152.70.3.132"
remote_dir="/opt/adaptableplan/client"

if [ ! -f "$key" ]; then
    echo "Нет ключа подписи обновлений: $key (положить файл или задать UPDATE_KEY)"
    exit 1
fi

# Подпись и запись манифеста: Version, Sha256, File, Rollback ("true"/"false").
write_manifest() {
    local ver="$1" sha="$2" file="$3" rollback="$4"
    local sig
    sig="$(printf '%s\n%s\n%s\n%s' "$ver" "$sha" "$file" "$rollback" | openssl dgst -sha256 -sign "$key" | openssl base64 -A)"
    manifest="$root/dist/manifest.json"
    cat > "$manifest" <<EOF
{
  "Version": "$ver",
  "Sha256": "$sha",
  "File": "$file",
  "Rollback": $rollback,
  "Signature": "$sig"
}
EOF
}

if [ "$1" = "--rollback" ]; then
    target="$2"
    if [ -z "$target" ]; then
        echo "Использование: ./publish-client.sh --rollback <версия>"
        exit 1
    fi
    mkdir -p "$root/dist"
    zip_local="$root/dist/_rollback.zip"
    ssh -i "$ssh_key" "$host" "sudo cat $remote_dir/releases/$target.zip" > "$zip_local"
    sha="$(sha256sum "$zip_local" | cut -d' ' -f1)"
    rm -f "$zip_local"
    write_manifest "$target" "$sha" "releases/$target.zip" "true"
    tar cf - -C "$root/dist" manifest.json | ssh -i "$ssh_key" "$host" \
        "sudo mkdir -p $remote_dir && sudo tar xf - -C $remote_dir"
    echo "Манифест отката выложен: версия $target"
    exit 0
fi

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

zip_rel="releases/$version.zip"
zip_path="$root/dist/$zip_rel"
mkdir -p "$(dirname "$zip_path")"
rm -f "$zip_path"
python -c "import shutil,sys; shutil.make_archive(sys.argv[1], 'zip', sys.argv[2])" "${zip_path%.zip}" "$out"

sha="$(sha256sum "$zip_path" | cut -d' ' -f1)"
write_manifest "$version" "$sha" "$zip_rel" "false"

if [ "$1" = "--upload" ]; then
    tar czf - -C "$root/dist" manifest.json "$zip_rel" | ssh -i "$ssh_key" "$host" \
        "sudo mkdir -p $remote_dir && sudo tar xzf - -C $remote_dir"
    echo "Выложено на сервер: $remote_dir (версия $version)"
fi

echo "Клиентская сборка: $out ($version)"
echo "Архив: $zip_path, манифест: $manifest"
