#!/bin/sh
# Disposable PostgreSQL and HTTPS. Never reads an installation or connects to accounts.
set -eu
umask 077
cd "$(dirname "$0")/.."
tmp=$(mktemp -d "/tmp/day test.XXXXXXXX")
export tmp PGHOST=127.0.0.1 PGPORT=55439 PGUSER=postgres PGDATABASE=daybyday PGPASSFILE="$tmp/pgpass"
unset PGPASSWORD PGSERVICE PGOPTIONS
export ASPNETCORE_URLS=https://127.0.0.1:7443 ASPNETCORE_Kestrel__Certificates__Default__Path="$tmp/app/tls.crt" ASPNETCORE_Kestrel__Certificates__Default__KeyPath="$tmp/app/tls.key" BACKUP_ROOT="$tmp/backups"
dll=dotnet/DayByDay.Host/bin/Release/net11.0/DayByDay.Host.dll
test -f "$dll"
stop_host(){
 if [ -n "${pid:-}" ]; then kill "$pid" 2>/dev/null || true; wait "$pid" || true; pid=; fi
}
cleanup(){
 stop_host
 if test -f "$tmp/data/postmaster.pid"; then pg_ctl -D "$tmp/data" -m fast -w stop >/dev/null; fi
 rm -rf "$tmp"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
python3 - <<'PY'
import socket
for port in [7443,55439]:
 with socket.socket() as sock:
  sock.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1)
  sock.bind(('127.0.0.1',port))
PY
for path in migrator app backup kit; do mkdir "$tmp/$path"; openssl rand -hex 32 > "$tmp/$path/database"; done
openssl rand -hex 32 > "$tmp/admin"
printf '*:*:*:postgres:%s\n' "$(cat "$tmp/admin")" > "$PGPASSFILE"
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
migrate(){ PGUSER=migrator DAY_CONFIG="$tmp/migrator" dotnet "$dll" --migrate; }
migrate
migrate
start_host(){
 PGUSER=dayapp DAY_CONFIG="$tmp/app" dotnet "$dll" >> "$tmp/app.log" 2>&1 &
 pid=$!
 for i in $(seq 1 80); do
  if curl --noproxy '*' -fs --cacert "$tmp/ca.crt" https://localhost:7443/api/session >/dev/null; then return; fi
  if ! kill -0 "$pid" 2>/dev/null; then break; fi
  sleep .25
 done
 head -15 "$tmp/app.log"
 exit 1
}
start_host
python3 tests/http_checks.py first
stop_host
start_host
python3 tests/http_checks.py restart
if [ -n "${DAY_BROWSER_TEST:-}" ]; then "$DAY_BROWSER_TEST" "$tmp"; fi
stop_host
pg_dump -w -Fc -Z0 | grep -aF 'DBD-SYNTHETIC' >/dev/null && exit 1
if grep -F 'DBD-SYNTHETIC' "$tmp"/*.log; then exit 1; fi
devops/local/docker/test-native.sh "$tmp"
cp "$tmp/migrator/machine" "$tmp/app/machine"
export PGDATABASE=daybyday_test
start_host
python3 tests/http_checks.py recovered
stop_host
