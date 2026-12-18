FROM postgres:19.0-trixie@sha256:ffa9a6909478743bc0d0ad74a0540bba05b2986730665aa4ad8b092ec0422553
# Apply the distribution's account-file fixes and omit unused base-image tooling.
RUN apt-get -o APT::Update::Error-Mode=any update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends --only-upgrade login.defs passwd \
    && rm -rf /var/lib/apt/lists/* /usr/local/bin/gosu
COPY --chmod=0755 devops/local/docker/postgres.sh /opt/day/
COPY --chmod=0644 devops/local/docker/pg_hba.conf devops/local/docker/roles.sql devops/local/docker/permissions.sql /opt/day/
ENTRYPOINT ["/opt/day/postgres.sh"]
