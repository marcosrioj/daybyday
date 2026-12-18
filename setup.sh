#!/bin/sh
# Interactive production installation from a checkout on Linux or macOS.
set -eu

stop_setup() {
    printf '%s\n' "$1" >&2
    exit 1
}

confirm_install() {
    printf '%s\n' 'Type y to approve. Type n or press Return to cancel setup.'
    while :; do
        printf '%s [y/N] ' "$1"
        IFS= read -r answer || stop_setup 'Input ended. Setup cancelled.'
        case "$answer" in
            [Yy]|[Yy][Ee][Ss]) return 0 ;;
            ''|[Nn]|[Nn][Oo]) stop_setup 'Setup cancelled.' ;;
            *) printf '%s\n' 'Please type y or n.' >&2 ;;
        esac
    done
}

wait_for_tool() {
    printf '%s\n' "$1"
    while :; do
        printf 'Press Return here to recheck %s, or type n to cancel setup. ' "$2"
        IFS= read -r answer || stop_setup 'Input ended. Setup cancelled.'
        case "$answer" in
            ''|[Yy]|[Yy][Ee][Ss]) return 0 ;;
            [Nn]|[Nn][Oo]) stop_setup 'Setup cancelled.' ;;
        esac
    done
}

prerequisites_only=false
cloudflare=false
retry='./setup.sh'
case "${1-}" in
    -h|--help)
        printf '%s\n' 'Usage: ./setup.sh [--prerequisites-only | --cloudflare]' \
            'By default, prepare and start the local production release on Linux or macOS.' \
            'Use --cloudflare to add the Docker connector for an existing named tunnel.' \
            'Saved connectors start automatically. Cloudflare runs only in Docker Compose.' \
            'Before vault creation, choose a new recovery kit and setup code or replace the code only.' \
            'Choose a new or empty folder on a local or USB drive. The drive can remain unencrypted.' \
            'Enter a separate kit passphrase at the hidden prompts to encrypt recovery.dby.' \
            'For code-only replacement, select your existing kit folder.' \
            'Run ./daybyday show-key --kit FOLDER to display the vault recovery key for the browser.' \
            'Run ./daybyday setup-code --kit FOLDER --show-key to replace the code and display both values.' \
            'Use --prerequisites-only to check and install host tools without building or starting DayByDay.' \
            'Run in a private terminal. Set DAY_HOME to select an installation.' \
            'Missing system packages and service restarts require confirmation.'
        exit 0 ;;
    --prerequisites-only) prerequisites_only=true; retry='./setup.sh --prerequisites-only'; shift ;;
    --cloudflare) cloudflare=true; retry='./setup.sh --cloudflare'; shift ;;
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

has_cryptography() {
    python3 -I -B -c 'from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from cryptography.hazmat.primitives.kdf.scrypt import Scrypt' 2>/dev/null
}

has_openssl() {
    case "$(openssl version 2>/dev/null)" in "OpenSSL 3."*) return 0 ;; *) return 1 ;; esac
}

# Use a repository-specific signing key. Never execute a downloaded installer as root.
install_docker_apt() (
    . /etc/os-release
    case "$ID" in ubuntu|debian) ;; *) stop_setup "Install Docker Engine from https://docs.docker.com/engine/install/ and rerun $retry." ;; esac
    case "${VERSION_CODENAME-}" in ''|*[!a-z0-9]*) stop_setup 'Unsupported release codename.' ;; esac
    if ! apt-cache show docker-ce 2>/dev/null | grep -q '^Package: docker-ce$'; then
        key=/etc/apt/keyrings/docker.asc
        source_file=/etc/apt/sources.list.d/docker.sources
        [ ! -e "$key" ] && [ ! -e "$source_file" ] && [ ! -e /etc/apt/sources.list.d/docker.list ] ||
            stop_setup "An existing Docker repository needs attention. Check your APT sources."
        printf '%s\n' 'APT could not find docker-ce. Adding the Docker repository installs ca-certificates and curl' \
            "and saves Docker's signing key and package source for future system updates."
        confirm_install "Add Docker's signed $ID package repository using sudo?"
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

if [ "$prerequisites_only" = true ]; then
    printf '%s\n' 'DayByDay • Host tools only' 'This run skips the DayByDay build and startup.'
else
    printf '%s\n' 'DayByDay • Guided production setup'
fi
printf '%s\n' 'Checking Python 3.10+ with cryptography, OpenSSL 3 and the Docker CLI with Compose and Buildx...'
set --
if ! has_python || ! has_cryptography; then
    if [ "$system" = Darwin ]; then
        # Homebrew builds cryptography for its own Python interpreters.
        set -- "$@" python3 cryptography
    else
        has_python || set -- "$@" python3
        set -- "$@" python3-cryptography
    fi
fi
if ! has_openssl; then
    if [ "$system" = Darwin ]; then set -- "$@" openssl@3; else set -- "$@" openssl; fi
fi
need_docker=false
command -v docker >/dev/null 2>&1 || need_docker=true

if [ "$#" -gt 0 ] || [ "$need_docker" = true ]; then
    if [ "$#" -gt 0 ]; then printf 'Setup needs to install or update %s.\n' "$@"; fi
    if [ "$need_docker" = true ]; then printf '%s\n' 'The Docker CLI was not found on PATH.'; fi
    if [ "$system" = Darwin ]; then
        if ! command -v brew >/dev/null 2>&1; then
            wait_for_tool 'Install Homebrew from https://brew.sh in a separate terminal.' 'Homebrew'
            . "$root/devops/local/docker/host.sh"
            command -v brew >/dev/null 2>&1 || stop_setup "Homebrew was not found. Rerun $retry after installation."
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
        printf '%s\n' 'sudo may ask for your system password. Keep your kit and vault passphrases private.'
        confirm_install "Use sudo to refresh APT package lists and install $packages?"
        sudo apt-get update
        if [ "$#" -gt 0 ]; then sudo apt-get install --no-remove "$@"; fi
        if [ "$need_docker" = true ]; then install_docker_apt; fi
    elif command -v dnf >/dev/null 2>&1; then
        if [ "$need_docker" = true ]; then set -- "$@" moby-engine docker-compose docker-buildx; fi
        printf '%s\n' 'sudo may ask for your system password. Keep your kit and vault passphrases private.'
        confirm_install "Install $* with sudo dnf?"
        sudo dnf install "$@"
    else
        stop_setup "Install Python 3.10+ with cryptography, OpenSSL 3 and Docker Engine 28+ with Compose and Buildx, then rerun $retry."
    fi
fi

has_python || stop_setup "Put Python 3.10 or newer on PATH, then rerun $retry."
has_cryptography || stop_setup "The selected Python cannot load cryptography for kit encryption. Put a Python 3.10+ installation with cryptography first on PATH, then rerun $retry."
has_openssl || stop_setup "Put OpenSSL 3 on PATH, then rerun $retry."
if [ "$system" = Darwin ] && ! (docker compose version && docker buildx version) >/dev/null 2>&1; then
    printf '%s\n' 'Docker Compose or Buildx is unavailable. Docker Desktop can finish setting up the plugins.'
    confirm_install 'Open Docker Desktop now?'
    open -a Docker
    wait_for_tool 'Finish setup in Docker Desktop and wait until Docker is running.' 'the plugins'
fi
docker compose version >/dev/null 2>&1 || stop_setup "Install the Docker Compose plugin and rerun $retry."
docker buildx version >/dev/null 2>&1 || stop_setup "Install the Docker Buildx plugin and rerun $retry."
if [ "$prerequisites_only" = true ]; then
    printf '%s\n' 'Host tools are ready. Run ./daybyday doctor to check Docker Engine access.' \
        'Run ./setup.sh when you are ready to configure and start DayByDay.'
    exit 0
fi
printf '%s\n' 'Host tools are ready. The installer will now check Docker Engine 28+ and your local installation.'
set -- start
if [ "$cloudflare" = true ]; then set -- "$@" --cloudflare; fi
exec "$root/daybyday" "$@"
