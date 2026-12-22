# The object store for attachments and backups. MinIO's upstream repository is archived and publishes no official image any
# more, so this builds the last upstream release (an unmodified build of github.com/minio/minio, AGPL-3.0) from source.
# The app only speaks the S3 API, so any S3-compatible service can replace it. See docs/backend/object-storage.md.
FROM golang:1.25-alpine@sha256:1ae0735f00daffa3aaf1363a5184c0d2dc55c78e3db4ec70241cdac97bf84b59 AS build
ENV CGO_ENABLED=0 GOFLAGS=-trimpath GOTOOLCHAIN=local
RUN go install -ldflags "-s -w" github.com/minio/minio@RELEASE.2025-10-15T17-29-55Z

FROM alpine:3.22@sha256:49340b346798875b5592e5d420241f2f9cfba5f47e62ebb1446a1b34734e898f
COPY --from=build /go/bin/minio /usr/local/bin/minio
COPY devops/local/docker/storage.sh /usr/local/bin/storage
RUN chmod 0555 /usr/local/bin/storage /usr/local/bin/minio
ENTRYPOINT ["/usr/local/bin/storage"]
