#!/bin/bash
# Деплой AdaptablePlan.Server на Oracle VM (linux-arm64) и перезапуск сервиса.
# Запуск из git bash: ./deploy-server.sh
# ssh-ключ деплоя: DEPLOY_KEY или ~/.ssh/ssh-key-2026-09-29.key.
# appsettings.json и сертификаты на сервере не затрагиваются (архив без них).
set -e

root="$(cd "$(dirname "$0")" && pwd)"
out="$root/publish/server"
ssh_key="${DEPLOY_KEY:-$HOME/.ssh/ssh-key-2026-09-29.key}"
host="ubuntu@152.70.3.132"

rm -rf "$out"
dotnet publish "$root/AdaptablePlan.Server/AdaptablePlan.Server.csproj" -c Release -r linux-arm64 --self-contained true -o "$out" --nologo

# tar из Windows теряет exec-бит - chmod на сервере после распаковки.
tar czf - -C "$out" . | ssh -i "$ssh_key" "$host" \
    'sudo tar xzf - -C /opt/adaptableplan && sudo chmod +x /opt/adaptableplan/AdaptablePlan.Server && sudo systemctl restart adaptableplan-server'

rm -rf "$out"
echo "Сервер задеплоен и перезапущен"
