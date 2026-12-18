#!/bin/sh
# Used by tests/native.sh only, with its temporary CA and isolated Firefox profiles.
set -eu
umask 077
case "$1" in
  "/tmp/day test."????????) ;;
  *) exit 2 ;;
esac
test -f "$1/ca.crt"
test -f "$1/kit/key"
for name in owner outsider; do
  mkdir "$1/$name"
  certutil -N -d "sql:$1/$name" --empty-password
  certutil -A -n day-test -t C,, -i "$1/ca.crt" -d "sql:$1/$name"
done
node "$(dirname "$0")/scripts/live.mjs" "$1"
