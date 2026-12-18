#!/bin/sh
# Disposable PostgreSQL and HTTPS. Never reads an installation or connects to accounts.
set -eu
umask 077
cd "$(dirname "$0")/.."
case "$*" in
 "") configuration=Release; https_port=7443; connector=mcp.example.com ;;
 --debug) configuration=Debug; https_port=17443; connector= ;;
 *) echo "Usage: tests/native.sh [--debug]" >&2; exit 2 ;;
esac
dll=dotnet/DayByDay.Api.Host/bin/$configuration/net11.0/DayByDay.Api.Host.dll
if ! test -f "$dll"; then
 echo "Build the host first with dotnet build DayByDay.slnx -c $configuration --no-restore" >&2
 exit 1
fi
if [ "$configuration" = Debug ] && [ -x .tools/postgres/bin/initdb ]; then
 export PATH="$PWD/.tools/postgres/bin:$PATH"
 export LD_LIBRARY_PATH="$PWD/.tools/postgres/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
fi
for tool in initdb pg_ctl createdb psql openssl curl python3; do
 command -v "$tool" >/dev/null || { echo "Missing $tool on PATH. See docs/execution-guide.md." >&2; exit 1; }
done
tmp=$(mktemp -d "/tmp/day test.XXXXXXXX")
export tmp PGHOST=127.0.0.1 PGPORT=55439 PGUSER=postgres PGDATABASE=daybyday PGPASSFILE="$tmp/pgpass"
unset PGHOSTADDR PGPASSWORD PGSERVICE PGOPTIONS DAY_MCP_HOSTNAME
export ASPNETCORE_URLS="https://127.0.0.1:$https_port" ASPNETCORE_Kestrel__Certificates__Default__Path="$tmp/app/tls.crt" ASPNETCORE_Kestrel__Certificates__Default__KeyPath="$tmp/app/tls.key" BACKUP_ROOT="$tmp/backups"
stop_peer(){
 if [ -n "${peer:-}" ]; then kill "$peer" 2>/dev/null || true; wait "$peer" || true; peer=; fi
}
stop_host(){
 if [ -n "${pid:-}" ]; then kill "$pid" 2>/dev/null || true; wait "$pid" || true; pid=; fi
}
cleanup(){
 stop_peer
 stop_host
 if test -f "$tmp/data/postmaster.pid"; then pg_ctl -D "$tmp/data" -m fast -w stop >/dev/null; fi
 rm -rf "$tmp"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
python3 - "$https_port" "$connector" <<'PY'
import socket, sys
ports = [int(sys.argv[1]), 55439]
if sys.argv[2]:
 ports.extend([8081, 8082])
for port in ports:
 with socket.socket() as sock:
  sock.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1)
  sock.bind(('127.0.0.1',port))
PY
mkdir "$tmp/google"
export DAY_TEST_LOCAL_TASKS=1 DAY_GOOGLE_DIR="$tmp/google"
for path in migrator app backup kit; do mkdir "$tmp/$path"; openssl rand -hex 32 > "$tmp/$path/database"; done
openssl rand -hex 32 > "$tmp/admin"
printf '*:*:*:postgres:%s\n' "$(cat "$tmp/admin")" > "$PGPASSFILE"
printf '*:*:*:migrator:%s\n' "$(cat "$tmp/migrator/database")" >> "$PGPASSFILE"
initdb -D "$tmp/data" --auth=scram-sha-256 --pwfile="$tmp/admin" -U postgres -E UTF8 --locale=C >/dev/null
pg_ctl -D "$tmp/data" -l "$tmp/server.log" -o "-p $PGPORT -h $PGHOST -k ''" -w start
createdb daybyday
{
 printf "\\\\set migrator '%s'\n" "$(cat "$tmp/migrator/database")"
 printf "\\\\set dayapp '%s'\n" "$(cat "$tmp/app/database")"
 printf "\\\\set daybackup '%s'\n" "$(cat "$tmp/backup/database")"
 cat devops/local/docker/roles.sql
} | psql -Xq
openssl rand -hex 32 | tr -d '\n' > "$tmp/bootstrap"
openssl rand -base64 32 > "$tmp/kit/key"
openssl rand -base64 32 > "$tmp/app/machine"
openssl dgst -sha256 -r < "$tmp/bootstrap" | cut -d' ' -f1 > "$tmp/app/bootstrap.sha256"
openssl base64 -d < "$tmp/kit/key" | openssl dgst -sha256 -r | cut -d' ' -f1 > "$tmp/app/recovery.sha256"
openssl req -newkey rsa:2048 -x509 -nodes -days 1 -subj "/CN=Disposable test CA" -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" -keyout "$tmp/ca.key" -out "$tmp/ca.crt" 2>/dev/null
openssl req -newkey rsa:2048 -nodes -subj "/CN=localhost" -keyout "$tmp/app/tls.key" -out "$tmp/req" 2>/dev/null
printf '%s\n' 'subjectAltName=DNS:localhost' 'basicConstraints=CA:FALSE' 'extendedKeyUsage=serverAuth' > "$tmp/extensions"
openssl x509 -req -in "$tmp/req" -CA "$tmp/ca.crt" -CAkey "$tmp/ca.key" -CAcreateserial -days 1 -extfile "$tmp/extensions" -out "$tmp/app/tls.crt"
migrate(){ PGUSER=migrator DAY_CONFIG="$tmp/migrator" dotnet "$dll" --migrate && PGUSER=migrator psql -Xqw -v ON_ERROR_STOP=1 -f devops/local/docker/permissions.sql; }
start_host(){
 DAY_MCP_HOSTNAME="$connector" PGUSER=dayapp DAY_CONFIG="$tmp/app" dotnet "$dll" >> "$tmp/app.log" 2>&1 &
 pid=$!
 for i in $(seq 1 80); do
  if curl --noproxy '*' -fs --cacert "$tmp/ca.crt" \
    --connect-to "localhost:7443:127.0.0.1:$https_port" https://localhost:7443/api/session >/dev/null; then return; fi
  if ! kill -0 "$pid" 2>/dev/null; then break; fi
  sleep .25
 done
 echo "The disposable host did not become ready." >&2
 exit 1
}
migrate
if [ "$configuration" = Debug ]; then
 start_host
 echo "Attach the .NET debugger to DayByDay.Api.Host (PID $pid)."
 python3 -B tests/http_checks.py debug
 exit 0
fi
migrate
tests/migrations.sh
# Assert the actual grants, not just the migration text.
test "$(psql -XAtqw -v ON_ERROR_STOP=1 -c "
 select not has_database_privilege('dayapp',current_database(),'CREATE,TEMP') and
 not has_schema_privilege('dayapp','planning','CREATE') and
 not has_table_privilege('daybackup','planning.items','UPDATE,INSERT,DELETE') and
 not has_function_privilege('dayapp','security.lock_for_rotation()','EXECUTE') and
 not has_function_privilege('daybackup','security.lock_for_rotation()','EXECUTE') and
 not pg_has_role('dayapp','pg_read_server_files','MEMBER') and
 not pg_has_role('dayapp','migrator','MEMBER') and
 not exists(select from pg_roles where rolname in ('dayapp','daybackup','migrator') and rolsuper)")" = t
start_host
python3 tests/http_checks.py first
# Defaults are created on first unlock, before any read of automation/routines.
test "$(psql -XAtqw -v ON_ERROR_STOP=1 -c 'select count(*) from automation.routines')" = 3
stop_host
start_host
# A second locked process competes to record due occurrences, never to unlock.
PGUSER=dayapp DAY_CONFIG="$tmp/app" ASPNETCORE_URLS=https://127.0.0.1:0 dotnet "$dll" > "$tmp/peer.log" 2>&1 &
peer=$!
python3 tests/http_checks.py restart
kill -0 "$peer"
stop_peer
test "$(psql -XAtqw -v ON_ERROR_STOP=1 -c 'select count(*) from automation.runs')" = 6
if [ -n "${DAY_BROWSER_TEST:-}" ]; then "$DAY_BROWSER_TEST" "$tmp"; fi
python3 tests/http_checks.py rotation
stop_host
python3 - <<'PY'
import subprocess
# Everything in the fixture is synthetic. Do not write the database to disk.
dump = subprocess.check_output(['pg_dump','-w','-Fc','-Z0'])
assert dump.startswith(b'PGDMP') and b'DBD-SYNTHETIC' not in dump
PY
if grep -F 'DBD-SYNTHETIC' "$tmp"/*.log; then exit 1; fi
devops/local/docker/test-native.sh "$tmp"
cp "$tmp/migrator/machine" "$tmp/app/machine"
export PGDATABASE=daybyday_test
start_host
python3 tests/http_checks.py recovered
stop_host
