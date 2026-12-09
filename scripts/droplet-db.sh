#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
env_file="${DROPLET_ENV_FILE:-.env.droplet}"
project="${DROPLET_PROJECT:-tradingbot-droplet}"
compose=(docker compose --env-file "$env_file" -p "$project" -f compose.droplet.yaml)
case "${1:-}" in
  backup)
    "${compose[@]}" run --rm --no-deps maintenance backup
    ;;
  restore)
    snapshot="${2:-}"
    if [[ -z "$snapshot" || "$snapshot" != "$(basename -- "$snapshot")" || ! -f "backups/$snapshot" ]]; then
      echo 'Usage: bash scripts/droplet-db.sh restore SNAPSHOT_FILENAME (file must be in backups/)' >&2
      exit 1
    fi
    "${compose[@]}" stop app
    "${compose[@]}" run --rm --no-deps maintenance restore "/backups/$snapshot"
    echo 'Restore complete. App remains stopped; start it after verifying the snapshot and origin settings.'
    ;;
  *)
    echo 'Usage: bash scripts/droplet-db.sh backup | restore SNAPSHOT_FILENAME' >&2
    exit 1
    ;;
esac
