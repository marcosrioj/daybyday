#!/bin/sh
# Invoked only against the disposable PostgreSQL instance of tests/native.sh.
set -eu
umask 077
tmp=$1
test "${PGHOST:-}" = 127.0.0.1
test "$PGUSER" = postgres
test "$PGDATABASE" = daybyday
test -f "$tmp/kit/key"
test ! -f "$tmp/kit/identity"
here=$(CDPATH='' cd -P "$(dirname "$0")" && pwd)
mkdir -p "$tmp/backups"
export DAY_BACKUPS="$tmp/backups" DAY_KIT="$tmp/kit"
export DAY_CONFIG="$tmp/backup"
openssl ecparam -name prime256v1 -genkey -noout -out "$DAY_CONFIG/sign.pem"
openssl pkey -in "$DAY_CONFIG/sign.pem" -pubout -out "$DAY_CONFIG/verify.pem"
cp "$DAY_CONFIG/verify.pem" "$DAY_KIT/"
age-keygen -o "$DAY_KIT/identity" 2>/dev/null
age-keygen -y "$DAY_KIT/identity" > "$DAY_CONFIG/recipient"
DAY_RECIPIENT_ID=$(python3 -c 'import hashlib,sys; print(hashlib.sha256(sys.stdin.buffer.read().strip()).hexdigest())' < "$DAY_CONFIG/recipient")
export DAY_RECIPIENT_ID
worker() { PGUSER=daybackup python3 -IB "$here/backup.py" "$@"; }
host() { PGUSER=migrator DAY_CONFIG="$tmp/migrator" dotnet dotnet/DayByDay.Api.Host/bin/Release/net11.0/DayByDay.Api.Host.dll "$@"; }
migrate() { host --migrate && PGUSER=migrator psql -Xqw -v ON_ERROR_STOP=1 -f "$here/permissions.sql"; }
id=$(psql -XAtqc "select id from operations.backups order by requested_utc limit 1")
if test -z "$id"; then id=$(worker request); fi
worker tick
worker verify "$id"
# Force a late authentication failure after rewriting current rows and history.
# A rollback must leave the old planning ciphertext and envelope byte-for-byte intact.
cp "$tmp/app/machine" "$tmp/migrator/machine"
rotate() {
    {
        printf '%s\n' "$id" 'DBD-SYNTHETIC 12 Zebra ! temporary'
        cat "$DAY_KIT/key"
    } | host --rotate-key
}
fingerprint() {
    psql -XAtqc "select encode(sha256(envelope),'hex') from security.owner;
        select encode(sha256(payload),'hex') from planning.items order by id;
        select encode(sha256(payload),'hex') from planning.history order by id,version"
}
before=$(fingerprint)
broken=$(psql -XAtqc "insert into automation.routines values(gen_random_uuid(),1,decode('00','hex'),decode('00','hex')) returning id")
if rotate >/dev/null 2>&1; then exit 1; fi
test "$before" = "$(fingerprint)"
psql -Xq -v ON_ERROR_STOP=1 -c "delete from automation.routines where id='$broken'"
host --verify-kit < "$DAY_KIT/key"
rotate
test "$before" != "$(fingerprint)"
test "$(psql -XAtqc 'select count(*) from security.mcp_grants')" = 0
if rotate >/dev/null 2>&1; then exit 1; fi
host --verify-kit < "$DAY_KIT/key"
printf '%s\n' 'transactional rotation, late failure rollback and replay guard OK'
other=$(worker fresh)
worker verify "$other"
worker retention 7 4 6 "$id"
cp "$DAY_BACKUPS/$id.json" "$tmp/manifest"
cp "$DAY_BACKUPS/$other.json" "$DAY_BACKUPS/$id.json"
if worker verify "$id" 2>/dev/null; then exit 1; fi
mv "$tmp/manifest" "$DAY_BACKUPS/$id.json"
mv "$DAY_BACKUPS/$id.age" "$tmp/copy"
head -c 256 "$tmp/copy" > "$DAY_BACKUPS/$id.age"
if worker verify "$id" 2>/dev/null; then exit 1; fi
mv "$tmp/copy" "$DAY_BACKUPS/$id.age"
if DAY_RECIPIENT_ID=bad worker verify "$id" 2>/dev/null; then exit 1; fi
# Exercise the .NET Graph download adapter against in-memory HTTP responses,
# then restore the downloaded bytes into a second clean database.
openssl dgst -sha256 -r < "$DAY_KIT/verify.pem" | cut -d' ' -f1 > "$DAY_KIT/verify.sha256"
DAY_SYNTHETIC_PAIR="$other" dotnet test tests/DayByDay.Tools.Test.Integrations -c Release --no-build \
    --filter FullyQualifiedName~DownloadUsesOnlyOriginalSignerAndNoActiveDatabase
createdb daybyday_download
PGDATABASE=daybyday_download psql -Xq -v ON_ERROR_STOP=1 -c 'REVOKE ALL ON DATABASE daybyday_download FROM PUBLIC;
    GRANT CONNECT, CREATE ON DATABASE daybyday_download TO migrator;
    REVOKE ALL ON SCHEMA public FROM PUBLIC;'
PGDATABASE=daybyday_download migrate
PGDATABASE=daybyday_download PGUSER=migrator DAY_BACKUPS="$tmp/downloaded" DAY_CONFIG="$tmp/migrator" python3 -IB "$here/backup.py" restore "$other"
PGDATABASE=daybyday_download host --verify-kit < "$DAY_KIT/key"
printf '%s\n' 'Restored signed ciphertext downloaded via synthetic Graph transport OK'
createdb daybyday_test
export PGDATABASE=daybyday_test
psql -Xq -v ON_ERROR_STOP=1 -c 'REVOKE ALL ON DATABASE daybyday_test FROM PUBLIC;
    GRANT CONNECT, CREATE ON DATABASE daybyday_test TO migrator;
    GRANT CONNECT ON DATABASE daybyday_test TO dayapp, daybackup;
    REVOKE ALL ON SCHEMA public FROM PUBLIC;'
migrate
restore_pair() { PGUSER=migrator DAY_CONFIG="$tmp/migrator" python3 -IB "$here/backup.py" restore "$id"; }
mv "$DAY_KIT/identity" "$tmp/original"
age-keygen -o "$DAY_KIT/identity" 2>/dev/null
if restore_pair 2>/dev/null; then exit 1; fi
mv "$tmp/original" "$DAY_KIT/identity"
restore_pair
host --verify-kit < "$DAY_KIT/key"
test "$(psql -XAtqc 'SELECT count(*) FROM operations.backups')" = 0
printf '%s\n' 'native backup and isolated recovery OK'
if openssl rand -base64 32 | host --verify-kit >/dev/null 2>&1; then exit 1; fi
openssl rand -base64 32 > "$tmp/migrator/machine"
openssl rand -hex 32 > "$tmp/recovered-phrase"
{
    printf '%s\n' "$(cat "$DAY_KIT/key")"
    cat "$tmp/recovered-phrase"
} | host --recover-kit
host --verify-kit < "$DAY_KIT/key"
for table in security.mcp_grants planning.outbox operations.locks; do
    test "$(psql -XAtqc "SELECT count(*) FROM $table")" = 0
done
printf '%s\n' 'recovery key validation, rewrap and invalidation OK'
