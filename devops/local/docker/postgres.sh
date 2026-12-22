#!/bin/sh
# PostgreSQL listens on the internal Compose network only. The two application roles sign in with scram-sha-256
# passwords from the environment. The postgres superuser is reachable only through the container's own Unix socket.
set -eu
umask 077
[ -n "${POSTGRES_APP_PASSWORD:-}" ] && [ -n "${POSTGRES_MIGRATOR_PASSWORD:-}" ] || {
    echo "Set POSTGRES_APP_PASSWORD and POSTGRES_MIGRATOR_PASSWORD." >&2
    exit 1
}

as_postgres() {
    setpriv --reuid=postgres --regid=postgres --init-groups "$@"
}

install -d -m 0755 -o postgres -g postgres /var/run/postgresql
install -d -m 0700 -o postgres -g postgres "${PGDATA%/*}" "$PGDATA"
# Bootstrap on a separate socket that no other container can reach.
install -d -m 0700 -o postgres -g postgres /tmp/bootstrap
bootstrap="-c listen_addresses='' -c log_min_error_statement=panic -c log_statement=none -k /tmp/bootstrap"

if [ ! -s "$PGDATA/PG_VERSION" ]; then
    as_postgres initdb --auth-local=peer --auth-host=scram-sha-256 --encoding=UTF8 --locale=C.UTF-8
    as_postgres pg_ctl -o "$bootstrap" -w start
    as_postgres createdb -h /tmp/bootstrap daybyday
    as_postgres psql -h /tmp/bootstrap -Xw -d daybyday -f /opt/day/roles.sql
    as_postgres pg_ctl -m fast -w stop
    as_postgres touch "$PGDATA/.daybyday-volume"
fi
# An installation from before the passwords has the older marker.
[ -f "$PGDATA/.daybyday-volume" ] || [ -f "$PGDATA/.daybyday-peer" ] || { echo "Use a new DayByDay volume." >&2; exit 1; }

# Apply the passwords at every start, so a new password in the environment replaces the old one and an older volume
# gets its first passwords here. They travel in the environment, never on a command line.
as_postgres pg_ctl -o "$bootstrap" -w start
as_postgres psql -h /tmp/bootstrap -Xw -d daybyday -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password POSTGRES_APP_PASSWORD
\getenv migrator_password POSTGRES_MIGRATOR_PASSWORD
ALTER ROLE dayapp PASSWORD :'app_password';
ALTER ROLE migrator PASSWORD :'migrator_password';
SQL
as_postgres pg_ctl -m fast -w stop
as_postgres touch "$PGDATA/.daybyday-volume"

exec setpriv --reuid=postgres --regid=postgres --init-groups postgres -c listen_addresses='*' -k /var/run/postgresql \
    -c hba_file=/opt/day/pg_hba.conf -c password_encryption=scram-sha-256 \
    -c log_min_error_statement=panic -c log_statement=none -c log_parameter_max_length_on_error=0
