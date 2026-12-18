#!/bin/sh
# Interactive production installation from a checkout on Linux or macOS.
set -eu

stop_setup() {
    printf '%s\n' "$1" >&2
    exit 1
}

confirm_install() {
    printf '%s [y/N] ' "$1"
    IFS= read -r answer || exit 1
    case "$answer" in y|Y|yes|Yes|YES) ;; *) stop_setup "Setup cancelled." ;; esac
}

prerequisites_only=false
case "${1-}" in
    -h|--help)
        printf '%s\n' 'Usage: ./setup.sh [--prerequisites-only]' \
            'By default, prepare and start the local production release on Linux or macOS.' \
            'Before vault creation, rerun setup to replace a lost setup code with your original recovery kit.' \
            'Use --prerequisites-only to check and install host tools without building or starting DayByDay.' \
            'Run in a private terminal. Set DAY_HOME to select an installation.' \
            'Missing system packages and service restarts require confirmation.'
        exit 0 ;;
    --prerequisites-only) prerequisites_only=true; shift ;;
esac
[ "$#" = 0 ] || stop_setup 'Run ./setup.sh --help for usage.'
[ -t 0 ] && [ -t 1 ] || stop_setup 'Run ./setup.sh in a private interactive terminal.'
[ "$(id -u)" != 0 ] || stop_setup 'Run ./setup.sh as your own account without sudo.'
system=$(uname -s)
case "$system/$(uname -m)" in
    Linux/x86_64|Linux/aarch64|Linux/arm64|Darwin/x86_64|Darwin/arm64) ;;
    *) stop_setup 'Use Linux or macOS on x86-64 or ARM64.' ;;
esac
root=$(CDPATH='' cd -P "$(dirname "$0")" && pwd)
. "$root/devops/local/docker/host.sh"

has_python() {
    python3 -I -B -c 'import sys; sys.exit(sys.version_info < (3,10))' 2>/dev/null
}

has_openssl() {
    case "$(openssl version 2>/dev/null)" in "OpenSSL 3."*) return 0 ;; *) return 1 ;; esac
}

# Use a repository-specific signing key. Never execute a downloaded installer as root.
install_docker_apt() (
    . /etc/os-release
    case "$ID" in ubuntu|debian) ;; *) stop_setup "Install Docker Engine from https://docs.docker.com/engine/install/ and rerun ./setup.sh." ;; esac
    case "${VERSION_CODENAME-}" in ''|*[!a-z0-9]*) stop_setup 'Unsupported release codename.' ;; esac
    if ! apt-cache show docker-ce 2>/dev/null | grep -q '^Package: docker-ce$'; then
        confirm_install "Add Docker's signed $ID package repository using sudo?"
        key=/etc/apt/keyrings/docker.asc
        source_file=/etc/apt/sources.list.d/docker.sources
        [ ! -e "$key" ] && [ ! -e "$source_file" ] && [ ! -e /etc/apt/sources.list.d/docker.list ] ||
            stop_setup "An existing Docker repository needs attention. Check your APT sources."
        sudo apt-get install --no-remove ca-certificates curl
        temp=$(mktemp -d)
        trap 'rm -f "$temp/key" "$temp/source"; rmdir "$temp"' EXIT
        url="https://download.docker.com/linux/$ID"
        curl --fail --silent --show-error "$url/gpg" -o "$temp/key"
        printf '%s  %s\n' 1500c1f56fa9e26b9b8f42452a553675796ade0807cdce11975eb98170b3a570 "$temp/key" |
            sha256sum --check --status || stop_setup 'Docker signing key verification failed.'
        curl --fail --silent --show-error "$url/dists/$VERSION_CODENAME/InRelease" -o /dev/null ||
            stop_setup 'Docker has no reachable repository for this release.'
        printf '%s\n' 'Types: deb' "URIs: $url" "Suites: $VERSION_CODENAME" 'Components: stable' \
            "Architectures: $(dpkg --print-architecture)" "Signed-By: $key" > "$temp/source"
        sudo install -D -m 0644 "$temp/key" "$key"
        sudo install -m 0644 "$temp/source" "$source_file"
        sudo apt-get update
    fi
    sudo apt-get install --no-remove docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
)

printf '%s\n' 'DayByDay • Local production setup' 'Checking Python, OpenSSL and Docker...'
set --
has_python || set -- "$@" python3
if ! has_openssl; then
    if [ "$system" = Darwin ]; then set -- "$@" openssl@3; else set -- "$@" openssl; fi
fi
need_docker=false
command -v docker >/dev/null 2>&1 || need_docker=true

if [ "$#" -gt 0 ] || [ "$need_docker" = true ]; then
    if [ "$system" = Darwin ]; then
        if ! command -v brew >/dev/null 2>&1; then
            printf '%s\n' 'Install Homebrew from https://brew.sh in a separate terminal, then press Return.'
            IFS= read -r answer || exit 1
            . "$root/devops/local/docker/host.sh"
            command -v brew >/dev/null 2>&1 || stop_setup 'Homebrew was not found. Rerun ./setup.sh after installation.'
        fi
        if [ "$#" -gt 0 ]; then
            confirm_install "Install $* with Homebrew?"
            brew install "$@"
        fi
        if [ "$need_docker" = true ]; then
            confirm_install 'Install Docker Desktop with Homebrew?'
            brew install --cask docker-desktop
        fi
        . "$root/devops/local/docker/host.sh"
    elif command -v apt-get >/dev/null 2>&1; then
        packages="$*"
        if [ "$need_docker" = true ]; then packages="${packages:+$packages, }Docker Engine, Compose and Buildx"; fi
        confirm_install "Use sudo to update APT and install $packages?"
        sudo apt-get update
        if [ "$#" -gt 0 ]; then sudo apt-get install --no-remove "$@"; fi
        if [ "$need_docker" = true ]; then install_docker_apt; fi
    elif command -v dnf >/dev/null 2>&1; then
        if [ "$need_docker" = true ]; then set -- "$@" moby-engine docker-compose docker-buildx; fi
        confirm_install "Install $* with sudo dnf?"
        sudo dnf install "$@"
    else
        stop_setup 'Install Python 3.10+, OpenSSL 3 and Docker Engine 28+ with Compose and Buildx, then rerun ./setup.sh.'
    fi
fi

has_python || stop_setup 'Put Python 3.10 or newer on PATH, then rerun ./setup.sh.'
has_openssl || stop_setup 'Put OpenSSL 3 on PATH, then rerun ./setup.sh.'
if [ "$system" = Darwin ] && ! (docker compose version && docker buildx version) >/dev/null 2>&1; then
    confirm_install 'Open Docker Desktop to complete plugin setup?'
    open -a Docker
    printf '%s\n' 'Finish setup in Docker Desktop and press Return when Docker is running.'
    IFS= read -r answer || exit 1
fi
docker compose version >/dev/null 2>&1 || stop_setup 'Install the Docker Compose plugin and rerun ./setup.sh.'
docker buildx version >/dev/null 2>&1 || stop_setup 'Install the Docker Buildx plugin and rerun ./setup.sh.'
if [ "$prerequisites_only" = true ]; then
    printf '%s\n' 'Host tools are ready. Run ./daybyday doctor to check Docker Engine access.'
    exit 0
fi
exec "$root/daybyday" start
