#!/bin/sh
# Disposable passwordless PostgreSQL and HTTPS. Nothing is read from ENV_HOME, and the host holds no private file.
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
unset PGHOSTADDR PGPASSWORD PGSERVICE PGOPTIONS ENV_WEB_HOSTNAME ENV_MCP_HOSTNAME PGUSER PGPASSFILE
export PGHOST="$tmp" PGPORT=55439 PGUSER=postgres PGDATABASE=daybyday
export ASPNETCORE_URLS=https://127.0.0.1:17443
# Every host setting is an environment variable. The host reads no private folder and writes no file.
export ENV_GOOGLE_CLIENT_ID=fixture-2026.apps.googleusercontent.com
export ENV_GOOGLE_CLIENT_SECRET=fixture-secret
ENV_VAULT_KEY=$(python3 -B -c 'import base64,os;print(base64.b64encode(os.urandom(32)).decode())')
export ENV_VAULT_KEY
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
ENV_TLS_CERT=$(cat "$tmp/app/tls.crt")
ENV_TLS_KEY=$(cat "$tmp/app/tls.key")
export ENV_TLS_CERT ENV_TLS_KEY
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
grants=$(PGUSER=dayapp psql -XqwAt -v ON_ERROR_STOP=1 <<'SQL'
SELECT bool_and(
    has_table_privilege(relation, 'DELETE') = editable
    AND NOT has_table_privilege(relation, 'TRUNCATE')
)
  AND has_column_privilege('knowledge.tags', 'name', 'UPDATE')
  AND NOT has_column_privilege('knowledge.tags', 'id', 'UPDATE')
  AND NOT has_table_privilege('knowledge.question_tags', 'UPDATE')
  AND has_column_privilege('security.activity', 'changes_json', 'UPDATE')
  AND has_column_privilege('security.activity', 'detail', 'UPDATE')
  AND NOT has_column_privilege('security.activity', 'action', 'UPDATE')
  AND has_column_privilege('knowledge.questions', 'digest', 'UPDATE')
  AND NOT has_column_privilege('knowledge.questions', 'user_id', 'UPDATE')
  AND has_column_privilege('knowledge.question_versions', 'before_json', 'UPDATE')
  AND NOT has_column_privilege('knowledge.question_versions', 'question_id', 'UPDATE')
  AND has_column_privilege('planning.tasks', 'title', 'UPDATE')
  AND NOT has_column_privilege('planning.tasks', 'user_id', 'UPDATE')
  AND NOT has_column_privilege('planning.tasks', 'created_utc', 'UPDATE')
  AND NOT has_any_column_privilege('planning.attachments', 'UPDATE')
  AND has_column_privilege('security.variables', 'value', 'UPDATE')
  AND NOT has_column_privilege('security.variables', 'name', 'UPDATE')
  AND has_column_privilege('planning.record_versions', 'undone_utc', 'UPDATE')
  AND NOT has_column_privilege('planning.record_versions', 'after_json', 'UPDATE')
  AND has_column_privilege('planning.sync_queue', 'state', 'UPDATE')
  AND NOT has_column_privilege('planning.sync_queue', 'record_id', 'UPDATE')
  AND NOT has_column_privilege('planning.sync_channels', 'token_hash', 'UPDATE')
  AND has_column_privilege('security.integrations', 'payload', 'UPDATE')
  AND NOT has_column_privilege('security.integrations', 'user_id', 'UPDATE')
  AND NOT has_column_privilege('security.integrations', 'provider', 'UPDATE')
  AND NOT has_any_column_privilege('security.user_identities', 'UPDATE')
  AND has_column_privilege('security.user_documents', 'content', 'UPDATE')
  AND NOT has_column_privilege('security.user_documents', 'name', 'UPDATE')
  AND has_column_privilege('security.mcp_idempotency', 'result', 'UPDATE')
  AND NOT has_column_privilege('security.mcp_idempotency', 'hash', 'UPDATE')
  AND has_column_privilege('security.users', 'disabled_utc', 'UPDATE')
  AND has_column_privilege('security.users', 'role', 'UPDATE')
  AND has_column_privilege('security.users', 'encryption_key', 'UPDATE')
  AND NOT has_column_privilege('security.users', 'id', 'UPDATE')
  AND has_column_privilege('security.oauth_grants', 'revoked_utc', 'UPDATE')
  AND has_column_privilege('security.oauth_grants', 'central_memory', 'UPDATE')
  AND has_column_privilege('security.oauth_grants', 'central_memory_asked_utc', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_grants', 'scopes', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_grants', 'user_id', 'UPDATE')
  AND has_column_privilege('security.oauth_tokens', 'used_utc', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_tokens', 'token_hash', 'UPDATE')
  AND NOT has_column_privilege('security.oauth_codes', 'code_challenge', 'UPDATE')
  AND NOT has_table_privilege('security.oauth_audit', 'UPDATE')
  AND has_column_privilege('sms.phones', 'number', 'UPDATE')
  AND NOT has_column_privilege('sms.phones', 'digest', 'UPDATE')
  AND NOT has_column_privilege('sms.phones', 'user_id', 'UPDATE')
  AND has_column_privilege('sms.phones', 'reading', 'UPDATE')
  AND has_column_privilege('sms.messages', 'body', 'UPDATE')
  AND NOT has_column_privilege('sms.messages', 'direction', 'UPDATE')
  AND NOT has_column_privilege('sms.messages', 'conversation_id', 'UPDATE')
  AND has_column_privilege('sms.consents', 'evidence', 'UPDATE')
  AND NOT has_column_privilege('sms.consents', 'granted', 'UPDATE')
  AND has_column_privilege('sms.dispatches', 'state', 'UPDATE')
  AND NOT has_column_privilege('sms.dispatches', 'destination', 'UPDATE')
  AND NOT has_column_privilege('sms.attempts', 'reference', 'UPDATE')
  AND NOT has_any_column_privilege('sms.transitions', 'UPDATE')
  AND NOT has_any_column_privilege('sms.links', 'UPDATE')
  AND NOT has_column_privilege('sms.assignments', 'user_id', 'UPDATE')
  AND NOT has_column_privilege('sms.lines', 'phone', 'UPDATE')
  AND NOT has_column_privilege('sms.suppressions', 'recipient', 'UPDATE')
FROM (VALUES
    ('knowledge.questions', true), ('knowledge.tags', true), ('knowledge.question_tags', true),
    ('security.activity', true), ('knowledge.question_versions', true),
    ('planning.task_lists', true), ('planning.tasks', true), ('planning.task_items', true),
    ('planning.calendars', true), ('planning.events', true), ('planning.attachments', true),
    ('planning.record_versions', true), ('planning.sync_queue', true), ('planning.sync_cursors', true),
    ('planning.sync_channels', true), ('security.oauth_clients', true), ('security.oauth_requests', true),
    ('security.oauth_grants', true), ('security.oauth_codes', true), ('security.oauth_tokens', true),
    ('security.oauth_audit', true), ('security.users', true), ('security.user_identities', true),
    ('security.integrations', true), ('security.user_documents', true),
    ('security.mcp_idempotency', true),
    ('security.variables', true),
    ('knowledge.ef_migrations', false), ('knowledge.migrations', false),
    ('planning.ef_migrations', false), ('planning.migrations', false),
    ('security.ef_migrations', false), ('security.migrations', false),
    ('sms.phones', true), ('sms.verifications', true), ('sms.participants', true), ('sms.consents', true),
    ('sms.conversations', true), ('sms.links', true), ('sms.messages', true), ('sms.reminders', true),
    ('sms.dispatches', true), ('sms.attempts', true), ('sms.transitions', true), ('sms.receipts', true),
    ('sms.assignments', true), ('sms.counters', true),
    ('sms.lines', false), ('sms.suppressions', false), ('sms.contacts', false), ('sms.usage', false),
    ('sms.installation', false), ('sms.ef_migrations', false), ('sms.migrations', false)
) AS expected(relation, editable);
SQL
)
if [ "$grants" != t ]; then
 echo "Unexpected runtime permissions." >&2
 exit 1
fi
PGUSER=dayapp ENV_NATIVE_FIXTURE="$tmp" dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c "$configuration" --no-build --filter FullyQualifiedName~NativeHttpsTests > "$tmp/app.log" 2>&1 &
pid=$!
until test -s "$tmp/host.pid"; do
 kill -0 "$pid" 2>/dev/null || { echo "Disposable HTTPS test host failed to start." >&2; exit 1; }
 sleep 0.2
done
if test "$configuration" = Debug; then
 echo "Attach to process $(cat "$tmp/host.pid"). Press Return to run HTTP checks, q to quit."
 while read -r line && test "$line" != q; do python3 -B tests/http_checks.py "$tmp"; done
else
 python3 -B tests/http_checks.py "$tmp"
 # A database that holds only part of the schemas is another installation or a broken restore. It is never migrated.
 createdb --owner=migrator partial
 pg_dump --format=custom --schema=security --file="$tmp/partial.dump"
 pg_restore --exit-on-error --dbname=partial "$tmp/partial.dump"
 if PGDATABASE=partial PGUSER=migrator dotnet "$dll" --migrate 2>/dev/null; then
  echo "Incomplete database was accepted." >&2
  exit 1
 fi
fi
rm -f "$tmp/host.pid"
wait "$pid"
pid=""
