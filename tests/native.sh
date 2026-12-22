#!/bin/sh
# Disposable passwordless PostgreSQL and HTTPS. Nothing is read from DAY_HOME, and the host holds no private file.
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
for tool in initdb pg_ctl createdb psql pg_dump pg_restore cmp openssl python3; do
 command -v "$tool" >/dev/null || { echo "Missing $tool on PATH." >&2; exit 1; }
done
tmp=$(mktemp -d /tmp/day-test.XXXXXXXX)
unset PGHOSTADDR PGPASSWORD PGSERVICE PGOPTIONS DAY_WEB_HOSTNAME DAY_MCP_HOSTNAME PGUSER PGPASSFILE
export PGHOST="$tmp" PGPORT=55439 PGUSER=postgres PGDATABASE=daybyday
export ASPNETCORE_URLS=https://127.0.0.1:17443
# Every host setting is an environment variable. The host reads no private folder and writes no file.
export DAY_OWNER_EMAIL=daybyday.test.fixture@gmail.com
export DAY_GOOGLE_CLIENT_ID=fixture-2026.apps.googleusercontent.com
export DAY_GOOGLE_CLIENT_SECRET=fixture-secret
DAY_VAULT_KEY=$(python3 -B -c 'import base64,os;print(base64.b64encode(os.urandom(32)).decode())')
export DAY_VAULT_KEY
cleanup(){
 if test -n "${pid:-}"; then kill "$pid" 2>/dev/null || true; wait "$pid" || true; fi
 if test -f "$tmp/data/postmaster.pid"; then pg_ctl -D "$tmp/data" -m fast -w stop >/dev/null; fi
 rm -rf "$tmp"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
# The test client trusts the issuer in $tmp/app. The host receives the certificate and key as PEM text.
mkdir "$tmp/app"
python3 -B - "$tmp" <<'PY'
import socket,sys
from pathlib import Path
sys.path.insert(0,"devops/local/docker")
import cli
with socket.socket() as sock:
    sock.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1)
    sock.bind(("127.0.0.1",17443))
cli.issue(Path(sys.argv[1])/"app")
PY
DAY_TLS_CERT=$(cat "$tmp/app/tls.crt")
DAY_TLS_KEY=$(cat "$tmp/app/tls.key")
export DAY_TLS_CERT DAY_TLS_KEY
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
check_tag_upgrade() (
 # Reconstruct the released GoogleOwnerActivity and InitialQuestions layouts in an isolated copy.
 createdb --owner=migrator array_tags
 pg_restore --exit-on-error --dbname=array_tags "$tmp/before.dump"
 export PGDATABASE=array_tags
 PGUSER=migrator psql -XqwAt -v ON_ERROR_STOP=1 > "$tmp/activity-before" <<'SQL'
-- PrivateState came after Variables, so take it back first. It replaced the OpenAiKeys table, which comes back empty.
DROP TABLE security.user_documents, security.mcp_idempotency;
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_PrivateState';
-- Variables came after OpenAiKeys, so take it back first.
DROP TABLE security.variables;
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_Variables';
-- OpenAiKeys came after GoogleGrants. PrivateState dropped its table, so only its history row goes.
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_OpenAiKeys';
-- GoogleGrants came after Users, so take it back first.
DROP TABLE security.google_grants;
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_GoogleGrants';
-- Users came after OAuthServer, so take it back first.
DROP TABLE security.users;
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_Users';
-- ActivityScope came after OAuthServer, so take it back first. Its composite index goes with the column.
ALTER TABLE security.activity DROP COLUMN user_id;
CREATE INDEX activity_time ON security.activity (started_utc, id);
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_ActivityScope';
-- OAuthServer came after ActivityChanges, so take it back first.
DROP TABLE security.oauth_audit, security.oauth_tokens, security.oauth_codes, security.oauth_grants,
 security.oauth_requests, security.oauth_clients;
DELETE FROM security.ef_migrations WHERE "MigrationId" LIKE '%_OAuthServer';
DELETE FROM security.activity WHERE interaction_id IN (
 SELECT id FROM security.activity WHERE changes_json IS NOT NULL
);
DELETE FROM security.activity WHERE changes_json IS NOT NULL;
ALTER TABLE security.activity DROP COLUMN changes_json;
DELETE FROM security.ef_migrations WHERE "MigrationId" = '20261218204741_ActivityChanges';
SELECT to_jsonb(a) FROM security.activity a ORDER BY id;
SQL
 test -s "$tmp/activity-before"
 PGUSER=migrator psql -XqwAt -v ON_ERROR_STOP=1 > "$tmp/original" <<'SQL'
CREATE SCHEMA knowledge;
CREATE TABLE knowledge.migrations (LIKE security.migrations INCLUDING ALL);
INSERT INTO knowledge.migrations VALUES (2);
CREATE TABLE knowledge.ef_migrations (LIKE security.ef_migrations INCLUDING ALL);
INSERT INTO knowledge.ef_migrations ("MigrationId", "ProductVersion")
VALUES ('20261218174852_InitialQuestions', '11.0.1');
CREATE TABLE knowledge.questions (
 id uuid PRIMARY KEY, question varchar(500) NOT NULL, answer varchar(8000),
 tags text[] NOT NULL, version integer NOT NULL, created_utc timestamptz NOT NULL,
 updated_utc timestamptz NOT NULL, source varchar(8) NOT NULL
);
CREATE INDEX questions_tags ON knowledge.questions USING gin (tags);
CREATE INDEX questions_updated ON knowledge.questions (updated_utc, id);
INSERT INTO knowledge.questions VALUES
 (gen_random_uuid(), 'When to meet?', 'After lunch.', '{work,meetings,résumé}', 3, '2026-01-01', '2026-01-03', 'web'),
 (gen_random_uuid(), 'What to prepare?', NULL, '{meetings}', 1, '2026-02-01', '2026-02-01', 'mcp'),
 (gen_random_uuid(), 'Which day?', 'Friday.', '{}', 2, '2026-03-01', '2026-03-02', 'api');
-- Exercise shared names across multiple conversion batches.
INSERT INTO knowledge.questions
SELECT gen_random_uuid(), 'Follow-up ' || n, NULL, ARRAY['work'], 1, '2026-03-01', '2026-03-01', 'api'
FROM generate_series(1, 205) n;
SELECT to_jsonb(q) FROM knowledge.questions q ORDER BY q.id;
SQL
 migrate_database
 migrate_database
 PGUSER=dayapp psql -XqwAt -v ON_ERROR_STOP=1 > "$tmp/activity-after" <<'SQL'
SELECT to_jsonb(a) - 'changes_json' - 'user_id' FROM security.activity a WHERE changes_json IS NULL ORDER BY id;
SQL
 cmp "$tmp/activity-before" "$tmp/activity-after"
 echo "Existing activity survived the upgrade with no invented changes."
 # Reconstruct the old projection from the links using only the runtime grants.
 PGUSER=dayapp psql -XqwAt -v ON_ERROR_STOP=1 > "$tmp/converted" <<'SQL'
SELECT (to_jsonb(q) - 'question_folded' - 'answer_folded' - 'user_id') || jsonb_build_object('tags', ARRAY(
 SELECT t.name FROM knowledge.question_tags link
 JOIN knowledge.tags t ON t.id = link.tag_id
 WHERE link.question_id = q.id ORDER BY link.position
))
FROM knowledge.questions q ORDER BY q.id;
SQL
 cmp "$tmp/original" "$tmp/converted"
 layout=$(PGUSER=dayapp psql -XqwAt -v ON_ERROR_STOP=1 <<'SQL'
SELECT count(*), count(DISTINCT tag_id), min(position), max(position) FROM knowledge.question_tags;
SQL
 )
 if [ "$layout" != "209|3|0|2" ]; then
  echo "Expected 209 ordered links sharing three distinct tags." >&2
  exit 1
 fi
 echo "Shared tags, tag order, untagged questions and original revisions survived migration."
)
migrate_database
migrate_database
grants=$(PGUSER=dayapp psql -XqwAt -v ON_ERROR_STOP=1 <<'SQL'
SELECT bool_and(
    has_table_privilege(relation, 'DELETE') = editable
    AND NOT has_table_privilege(relation, 'TRUNCATE')
) AND to_regnamespace('automation') IS NULL
  AND has_column_privilege('knowledge.tags', 'name', 'UPDATE')
  AND NOT has_column_privilege('knowledge.tags', 'id', 'UPDATE')
  AND NOT has_table_privilege('knowledge.question_tags', 'UPDATE')
  AND has_column_privilege('security.activity', 'changes_json', 'UPDATE')
  AND NOT has_column_privilege('security.activity', 'detail', 'UPDATE')
  AND has_column_privilege('planning.tasks', 'title', 'UPDATE')
  AND NOT has_column_privilege('planning.tasks', 'user_id', 'UPDATE')
  AND NOT has_column_privilege('planning.tasks', 'created_utc', 'UPDATE')
  AND has_column_privilege('planning.attachments', 'storage_key', 'UPDATE')
  AND has_column_privilege('planning.attachments', 'content', 'UPDATE')
  AND NOT has_column_privilege('planning.attachments', 'file_name', 'UPDATE')
  AND NOT has_column_privilege('planning.attachments', 'user_id', 'UPDATE')
  AND has_column_privilege('security.variables', 'value', 'UPDATE')
  AND NOT has_column_privilege('security.variables', 'name', 'UPDATE')
  AND has_column_privilege('planning.record_versions', 'undone_utc', 'UPDATE')
  AND NOT has_column_privilege('planning.record_versions', 'after_json', 'UPDATE')
  AND has_column_privilege('planning.sync_queue', 'state', 'UPDATE')
  AND NOT has_column_privilege('planning.sync_queue', 'record_id', 'UPDATE')
  AND NOT has_column_privilege('planning.sync_channels', 'token_hash', 'UPDATE')
  AND has_column_privilege('security.google_grants', 'payload', 'UPDATE')
  AND NOT has_column_privilege('security.google_grants', 'user_id', 'UPDATE')
  AND has_column_privilege('security.user_documents', 'content', 'UPDATE')
  AND NOT has_column_privilege('security.user_documents', 'name', 'UPDATE')
  AND has_column_privilege('security.mcp_idempotency', 'result', 'UPDATE')
  AND NOT has_column_privilege('security.mcp_idempotency', 'hash', 'UPDATE')
  AND has_column_privilege('security.users', 'disabled_utc', 'UPDATE')
  AND NOT has_column_privilege('security.users', 'role', 'UPDATE')
  AND NOT has_column_privilege('security.users', 'id', 'UPDATE')
  AND has_column_privilege('security.oauth_grants', 'revoked_utc', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_grants', 'scopes', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_grants', 'user_id', 'UPDATE')
  AND has_column_privilege('security.oauth_tokens', 'used_utc', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_tokens', 'token_hash', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_codes', 'code_challenge', 'UPDATE')
  AND NOT has_table_privilege('security.oauth_audit', 'UPDATE')
FROM (VALUES
    ('knowledge.questions', true), ('knowledge.tags', true), ('knowledge.question_tags', true),
    ('security.activity', true), ('knowledge.question_versions', true),
    ('planning.task_lists', true), ('planning.tasks', true), ('planning.task_items', true),
    ('planning.calendars', true), ('planning.events', true), ('planning.attachments', true),
    ('planning.record_versions', true), ('planning.sync_queue', true), ('planning.sync_cursors', true),
    ('planning.sync_channels', true), ('security.oauth_clients', true), ('security.oauth_requests', true),
    ('security.oauth_grants', true), ('security.oauth_codes', true), ('security.oauth_tokens', true),
    ('security.oauth_audit', true), ('security.users', true), ('security.google_grants', true), ('security.user_documents', true),
    ('security.mcp_idempotency', true),
    ('security.variables', true),
    ('knowledge.ef_migrations', false), ('knowledge.migrations', false),
    ('planning.ef_migrations', false), ('planning.migrations', false),
    ('security.ef_migrations', false), ('security.migrations', false)
) AS expected(relation, editable);
SQL
)
if [ "$grants" != t ]; then
 echo "Unexpected database restore permissions." >&2
 exit 1
fi
start_host(){
 PGUSER=dayapp DAY_NATIVE_FIXTURE="$tmp" dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c "$configuration" --no-build --filter FullyQualifiedName~NativeHttpsTests > "$tmp/$1.log" 2>&1 &
 pid=$!
 until test -s "$tmp/host.pid"; do
  kill -0 "$pid" 2>/dev/null || { echo "Disposable HTTPS test host failed to start." >&2; exit 1; }
  sleep 0.2
 done
}
stop_host(){
 rm -f "$tmp/host.pid"
 wait "$pid"
 pid=""
}
start_host app
if test "$configuration" = Debug; then
 echo "Attach to process $(cat "$tmp/host.pid"). Press Return to run HTTP checks, q to quit."
 while read -r line && test "$line" != q; do python3 -B tests/http_checks.py "$tmp"; done
else
 python3 -B tests/http_checks.py "$tmp"
 stop_host

 # Simulate a format 2 dump with retired records and runtime grants.
 PGUSER=migrator psql -Xqw -v ON_ERROR_STOP=1 <<'SQL'
CREATE SCHEMA automation;
CREATE TABLE automation.migrations (LIKE security.migrations INCLUDING ALL);
INSERT INTO automation.migrations VALUES (2);
CREATE TABLE automation.ef_migrations (LIKE security.ef_migrations INCLUDING ALL);
CREATE TABLE automation.legacy (id integer PRIMARY KEY);
INSERT INTO automation.legacy VALUES (42);
GRANT USAGE ON SCHEMA automation TO dayapp;
GRANT SELECT, INSERT, UPDATE, DELETE ON automation.legacy TO dayapp;
SQL
 pg_dump --format=custom --schema=security --schema=automation --file="$tmp/before.dump"
 check_tag_upgrade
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
 migrate_database
 retired=$(PGUSER=migrator psql -XqwAt -v ON_ERROR_STOP=1 <<'SQL'
SELECT (SELECT id FROM automation.legacy) = 42
   AND NOT has_schema_privilege('dayapp', 'automation', 'USAGE')
   AND NOT has_table_privilege('dayapp', 'automation.legacy', 'SELECT,INSERT,UPDATE,DELETE');
SQL
 )
 if [ "$retired" != t ]; then
  echo "Retired records must be preserved without runtime access." >&2
  exit 1
 fi
 start_host upgrade
 python3 -B tests/http_checks.py "$tmp" --upgraded
fi
stop_host
