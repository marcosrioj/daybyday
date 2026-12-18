#!/bin/sh
# Docker's upstream entrypoint drops to postgres. Stage owner-only host files
# on tmpfs first so they need neither matching host UIDs nor world permissions.
set -eu
umask 077
mkdir -p /run/localdb
for name in postgres dayapp daybackup migrator; do
    install -m 600 -o postgres -g postgres "/run/credentials/$name" "/run/localdb/$name"
done
chown postgres:postgres /run/localdb
# With umask 077 the upstream entrypoint would leave the parent of PGDATA
# owned by root, blocking postgres from opening a new or restored cluster.
install -d -m 700 -o postgres -g postgres "${PGDATA%/*}"
exec docker-entrypoint.sh postgres -c hba_file=/opt/day/pg_hba.conf \
    -c password_encryption=scram-sha-256 -c log_min_error_statement=panic \
    -c log_statement=none -c log_parameter_max_length_on_error=0
