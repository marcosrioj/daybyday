#!/bin/sh
# Called by native.sh after roles and credentials have been created in its disposable cluster.
set -eu
test "$PGHOST" = 127.0.0.1
test "$PGUSER" = postgres
test "$PGDATABASE" = daybyday
test -f "$tmp/data/postmaster.pid"
test -f "$tmp/migrator/database"
check_history() {
    for module in Security Planning Automation Operations; do
        schema=$(printf '%s' "$module" | tr '[:upper:]' '[:lower:]')
        expected=$(sed -n 's/^[[:space:]]*\[Migration("\([^"]*\)")\]$/\1/p' "dotnet/DayByDay.$module.Common.Persistence/Migrations/"*.Designer.cs | LC_ALL=C sort)
        test -n "$expected"
        applied=$(psql -XAtqw -v ON_ERROR_STOP=1 -c "select \"MigrationId\" from $schema.ef_migrations order by \"MigrationId\" collate \"C\"")
        test "$expected" = "$applied"
    done
}

check_history
export PGDATABASE=daybyday_legacy
createdb "$PGDATABASE"
query() { psql -XAtqw -v ON_ERROR_STOP=1 -c "$1"; }
query "revoke all on database daybyday_legacy from public;
       revoke all on schema public from public;
       grant connect,create on database daybyday_legacy to migrator;"
migrate() {
    PGUSER=migrator DAY_CONFIG="$tmp/migrator" dotnet dotnet/DayByDay.Api.Host/bin/Release/net11.0/DayByDay.Api.Host.dll --migrate &&
        PGUSER=migrator psql -Xqw -v ON_ERROR_STOP=1 -f devops/local/docker/permissions.sql
}
# An error late in the batch must roll back every earlier schema.
query "create schema planning; create table planning.items(id uuid);"
if migrate >/dev/null 2>&1; then exit 1; fi
test "$(query "select to_regnamespace('security') is null and to_regnamespace('automation') is null
              and to_regnamespace('operations') is null")" = t
query 'drop table planning.items; drop schema planning;'
# Apply the original release as its real owner, then upgrade in place.
PGUSER=migrator psql -Xqw -v ON_ERROR_STOP=1 -f tests/fixtures/legacy/001.sql
query "insert into security.muse(grant_data) values(decode('1234','hex'));"
query "insert into planning.items values (gen_random_uuid(),1,decode('decafbad','hex'),now());"
query 'alter table planning.history drop constraint history_id_fkey;'
if migrate >/dev/null 2>&1; then exit 1; fi
test "$(query "select to_regclass('planning.ef_migrations') is null")" = t
query 'alter table planning.history add constraint history_id_fkey foreign key (id) references planning.items on delete cascade;'
before=$(query "select id,version,payload,created_utc from planning.items")
migrate
migrate
test "$(query "select to_regclass('security.muse') is null and not exists(select from security.mcp_grants)")" = t
test "$before" = "$(query "select id,version,payload,created_utc from planning.items")"
check_history
test "$(query "select to_regclass('planning.outbox_item_id') is not null")" = t
query 'insert into operations.migrations values (2147483647);'
if migrate >/dev/null 2>&1; then exit 1; fi
query 'delete from operations.migrations where version = 2147483647;'
query "insert into planning.ef_migrations (\"MigrationId\",\"ProductVersion\") values ('unknown', '0');"
if migrate >/dev/null 2>&1; then exit 1; fi
printf '%s\n' 'Atomic rollback, legacy adoption, repeated migration and unknown versions OK'
