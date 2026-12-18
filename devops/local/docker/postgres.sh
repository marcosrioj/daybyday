#!/bin/sh
# PostgreSQL obtains peer identities from the kernel on a private Unix socket.
set -eu
umask 077
case "$APP_UID" in ''|*[!0-9]*) exit 1 ;; esac
[ "$APP_UID" -ge 500 ] && [ "$APP_UID" != 22017 ] || exit 1

as_postgres() {
    setpriv --reuid=postgres --regid=postgres --init-groups "$@"
}

register_peer() {
    if ! getent passwd "$1" >/dev/null; then
        printf '%s:x:%s:65534::/nonexistent:/usr/sbin/nologin\n' "$2" "$1" >> /etc/passwd
    fi
    peer=$(getent passwd "$1" | cut -d: -f1)
    [ "$peer" != postgres ] && [ "$peer" != root ] || exit 1
    printf 'daybyday %s %s\n' "$peer" "$2"
}

install -d -m 0755 -o postgres -g postgres /var/run/postgresql
install -d -m 0700 -o postgres -g postgres "${PGDATA%/*}" "$PGDATA"
{
    register_peer "$APP_UID" dayapp
    register_peer 22017 migrator
} > /var/run/postgresql/pg_ident.conf
chown postgres:postgres /var/run/postgresql/pg_ident.conf

if [ ! -s "$PGDATA/PG_VERSION" ]; then
    as_postgres initdb --auth-local=peer --auth-host=reject --encoding=UTF8 --locale=C.UTF-8
    # Bootstrap on a separate socket that is invisible to the application.
    install -d -m 0700 -o postgres -g postgres /tmp/bootstrap
    as_postgres pg_ctl -o "-c listen_addresses='' -k /tmp/bootstrap" -w start
    as_postgres createdb -h /tmp/bootstrap daybyday
    as_postgres psql -h /tmp/bootstrap -Xw -d daybyday -f /opt/day/roles.sql
    as_postgres pg_ctl -m fast -w stop
    as_postgres touch "$PGDATA/.daybyday-peer"
fi
[ -f "$PGDATA/.daybyday-peer" ] || { echo "Use a new DayByDay volume." >&2; exit 1; }
exec setpriv --reuid=postgres --regid=postgres --init-groups postgres -c listen_addresses= -k /var/run/postgresql \
    -c hba_file=/opt/day/pg_hba.conf -c ident_file=/var/run/postgresql/pg_ident.conf \
    -c log_min_error_statement=panic -c log_statement=none -c log_parameter_max_length_on_error=0
