#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
if [[ -f .env.telegram ]]; then source .env.telegram; fi
# Optional local runtimes used by the development environment.
if [[ -x /tmp/tradingbot-tools/node_modules/node/bin/node ]]; then
  export PATH="/tmp/tradingbot-tools/node_modules/node/bin:$PATH"
fi
if ! node -e 'const [major, minor] = process.versions.node.split(".").map(Number); process.exit(major > 22 || (major === 22 && minor >= 12) ? 0 : 1)'; then
  echo 'Install Node.js 24 LTS (frontend/.nvmrc), then run this script again.' >&2
  exit 1
fi
export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Development}"
export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-/tmp}"
dotnet build TradingBot.sln -m:1 /nr:false -v:minimal
if [[ ! -d frontend/node_modules ]]; then (cd frontend && npm ci); fi
api_host="${TRADINGBOT_DOTNET:-dotnet}"
if [[ -x /tmp/tradingbot-dotnet/dotnet ]]; then api_host=/tmp/tradingbot-dotnet/dotnet; fi
backend_pid=''
frontend_pid=''
cleanup() {
  [[ -z "$backend_pid" ]] || kill "$backend_pid" 2>/dev/null || true
  [[ -z "$frontend_pid" ]] || kill "$frontend_pid" 2>/dev/null || true
}
trap cleanup EXIT
trap 'exit 130' INT TERM
(cd src/TradingBot.Api && exec "$api_host" bin/Debug/net10.0/TradingBot.Api.dll --urls http://localhost:5000) &
backend_pid=$!
(cd frontend && exec node node_modules/vite/bin/vite.js --host 127.0.0.1 --strictPort) &
frontend_pid=$!
echo 'Dashboard: http://localhost:5173 | API docs: http://localhost:5000/swagger'
wait -n "$backend_pid" "$frontend_pid"
