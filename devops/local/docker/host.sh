# Sourced by both launchers. Keep tool discovery local to this process.
if [ "$(uname -s)" = Darwin ]; then
    PATH="$PATH:/opt/homebrew/bin:/usr/local/bin:/Applications/Docker.app/Contents/Resources/bin"
    if command -v brew >/dev/null 2>&1; then
        prefix=$(brew --prefix)
        PATH="$prefix/opt/openssl@3/bin:$prefix/bin:$PATH"
    fi
    export PATH
fi
