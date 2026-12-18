FROM postgres:19.0-trixie@sha256:ffa9a6909478743bc0d0ad74a0540bba05b2986730665aa4ad8b092ec0422553
COPY --chmod=0755 devops/local/docker/postgres.sh /opt/day/
COPY --chmod=0755 devops/local/docker/init-roles.sh /docker-entrypoint-initdb.d/
COPY --chmod=0644 devops/local/docker/pg_hba.conf devops/local/docker/roles.sql /opt/day/
ENTRYPOINT ["/opt/day/postgres.sh"]
