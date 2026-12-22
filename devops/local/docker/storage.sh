#!/bin/sh
# Starts the object store with the keys the setup command generated. The keys are read from files, never from the
# environment, so `docker inspect` does not show them. The web console and the update check stay off.
set -eu
MINIO_ROOT_USER=$(cat /run/storage/access-key)
MINIO_ROOT_PASSWORD=$(cat /run/storage/secret-key)
export MINIO_ROOT_USER MINIO_ROOT_PASSWORD
export MINIO_BROWSER=off MINIO_UPDATE=off MINIO_PROMETHEUS_AUTH_TYPE=jwt
exec minio server /data --address ":9000" --quiet
