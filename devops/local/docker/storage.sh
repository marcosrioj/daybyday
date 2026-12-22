#!/bin/sh
# Starts the object store with the keys the setup command generated, which arrive as MINIO_ROOT_USER and
# MINIO_ROOT_PASSWORD. The web console and the update check stay off.
set -eu
: "${MINIO_ROOT_USER:?}" "${MINIO_ROOT_PASSWORD:?}"
export MINIO_BROWSER=off MINIO_UPDATE=off MINIO_PROMETHEUS_AUTH_TYPE=jwt
exec minio server /data --address ":9000" --quiet
