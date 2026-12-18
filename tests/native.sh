#!/bin/sh
# Disposable passwordless PostgreSQL and HTTPS. Nothing is read from DAY_HOME.
set -eu
umask 077
cd "$(dirname "$0")/.."
case "$*" in
 "") configuration=Release ;;
 --debug) configuration=Debug ;;
 *) echo "Usage: tests/native.sh [--debug]" >&2; exit 2 ;;
esac
if [ -x .tools/postgres/bin/initdb ]; then
 export PATH="$PWD/.tools/postgres/bin:$PATH"
 export LD_LIBRARY_PATH="$PWD/.tools/postgres/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
fi
dll=dotnet/DayByDay.Api.Host/bin/$configuration/net11.0/DayByDay.Api.Host.dll
test -f "$dll" || { echo "Build the host in $configuration first." >&2; exit 1; }
for tool in initdb pg_ctl createdb psql pg_dump pg_restore openssl python3; do
 command -v "$tool" >/dev/null || { echo "Missing $tool on PATH." >&2; exit 1; }
done
tmp=$(mktemp -d /tmp/day-test.XXXXXXXX)
unset PGHOSTADDR PGPASSWORD PGSERVICE PGOPTIONS DAY_MCP_HOSTNAME PGUSER PGPASSFILE
export PGHOST="$tmp" PGPORT=55439 PGUSER=postgres PGDATABASE=daybyday
export DAY_CONFIG="$tmp/app" DAY_GOOGLE_DIR="$tmp/google"
export DAY_MCP_DIR="$tmp/mcp"
export ASPNETCORE_URLS=https://127.0.0.1:17443
export ASPNETCORE_Kestrel__Certificates__Default__Path="$tmp/app/tls.crt"
export ASPNETCORE_Kestrel__Certificates__Default__KeyPath="$tmp/app/tls.key"
cleanup(){
 if test -n "${pid:-}"; then kill "$pid" 2>/dev/null || true; wait "$pid" || true; fi
 if test -f "$tmp/data/postmaster.pid"; then pg_ctl -D "$tmp/data" -m fast -w stop >/dev/null; fi
 rm -rf "$tmp"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
mkdir "$DAY_CONFIG" "$DAY_GOOGLE_DIR" "$DAY_MCP_DIR"
python3 -B - "$tmp" <<'PY'
import socket,sys
from pathlib import Path
sys.path.insert(0,"devops/local/docker")
import cli
with socket.socket() as sock:
    sock.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1)
    sock.bind(("127.0.0.1",17443))
app=Path(sys.argv[1])/"app"
cli.issue(app)
cli.write(app/"owner-email","owner@gmail.com")
PY
initdb -D "$tmp/data" --username=postgres --auth-local=peer --auth-host=reject --locale=C -E UTF8 >/dev/null
printf 'local all all peer map=fixture\n' > "$tmp/data/pg_hba.conf"
for role in postgres dayapp migrator; do
 printf 'fixture %s %s\n' "$(id -un)" "$role" >> "$tmp/data/pg_ident.conf"
done
pg_ctl -D "$tmp/data" -l "$tmp/server.log" -o "-k $tmp -h '' -p $PGPORT" -w start
createdb daybyday
psql -Xqw -f devops/local/docker/roles.sql
migrate_database() {
 PGUSER=migrator dotnet "$dll" --migrate
 PGUSER=migrator psql -Xqw -f devops/local/docker/permissions.sql >/dev/null
}
migrate_database
migrate_database
PGUSER=dayapp dotnet "$dll" > "$tmp/app.log" 2>&1 &
pid=$!
if test "$configuration" = Debug; then
 echo "Attach to process $pid. Press Return to run HTTP checks, q to quit."
 while read -r line && test "$line" != q; do python3 -B tests/http_checks.py "$tmp"; done
else
 python3 -B tests/http_checks.py "$tmp"
 kill "$pid"
 wait "$pid"
 pid=""

 # Rehearse an upgrade using the original two schemas and actual synthetic
 # activity. Incomplete installations must still be rejected.
 pg_dump --format=custom --schema=security --schema=automation --file="$tmp/before.dump"
 createdb --owner=migrator partial
 pg_dump --format=custom --schema=security --file="$tmp/partial.dump"
 pg_restore --exit-on-error --dbname=partial "$tmp/partial.dump"
 if PGDATABASE=partial PGUSER=migrator dotnet "$dll" --migrate 2>/dev/null; then
  echo "Incomplete database was accepted." >&2
  exit 1
 fi
 createdb --owner=migrator upgrade
 pg_restore --exit-on-error --dbname=upgrade "$tmp/before.dump"
 export PGDATABASE=upgrade
 migrate_database
 PGUSER=dayapp dotnet "$dll" > "$tmp/upgrade.log" 2>&1 &
 pid=$!
 python3 -B tests/http_checks.py "$tmp" --upgraded
fi
