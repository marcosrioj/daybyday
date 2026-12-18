#!/bin/bash
set -euo pipefail
{
    for role in migrator dayapp daybackup; do
        password=$(cat "/run/localdb/$role")
        case "$password" in ''|*[!0-9a-f]*) exit 1;; esac
        printf '\\set %s %s\n' "$role" "$password"
    done
    cat /opt/day/roles.sql
} | psql -X --no-password -v ON_ERROR_STOP=1 --username postgres --dbname daybyday
