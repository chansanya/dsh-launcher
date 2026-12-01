#!/usr/bin/env bash
# Shared helpers; source from the scripts in this directory.
# Variables initialized here are the return interface consumed by those callers.
# shellcheck disable=SC2034
set -euo pipefail

fail() { printf 'Error: %s\n' "$*" >&2; exit 1; }
require_user() { (( EUID != 0 )) || fail 'Run as an ordinary user, not root or sudo.'; }
absolute_path() {
    [[ $1 == /* && $1 != *$'\n'* && $1 != *$'\r'* && $1 != *$'\t'* ]] || fail "Expected an absolute path without control characters: $1"
}
init_paths() {
    : "${HOME:?HOME is required}"
    config_dir=${XDG_CONFIG_HOME:-$HOME/.config}/dsh-launcher
    data_dir=${XDG_DATA_HOME:-$HOME/.local/share}/dsh-launcher
    unit_dir=${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user
    unit_file=$unit_dir/dsh-web.service
    env_file=$config_dir/environment
    runtime_file=$config_dir/runtime.sh
    absolute_path "$config_dir"; absolute_path "$data_dir"; absolute_path "$unit_dir"
}
resolve_runtime() {
    node=${DSH_NODE:-$(command -v node || true)}
    [[ -n $node ]] || fail 'Node.js is missing; install Node >=24.9.0 or set DSH_NODE.'
    absolute_path "$node"
    [[ -x $node && ! -d $node ]] || fail "Node is not executable: $node"
    node=$(readlink -f -- "$node")
    "$node" -e 'const [a,b]=process.versions.node.split(".").map(Number); if(a<24||(a===24&&b<9)){console.error("Node >=24.9.0 is required");process.exit(1)}' || fail 'Node version check failed.'
    entry=${DSH_ENTRY:-}
    if [[ -z $entry ]]; then
        local cli
        cli=$(command -v dsh || true)
        if [[ -n $cli ]]; then entry=$(readlink -f -- "$cli"); fi
        if [[ -z $entry || $entry != */lib/bin.js ]]; then
            command -v npm >/dev/null || fail 'Cannot locate DSH; install it globally or set DSH_ENTRY.'
            entry=$(npm root -g)/@deepseek-ai/dsh/lib/bin.js
        fi
    fi
    absolute_path "$entry"
    [[ -f $entry ]] || fail "DSH entry does not exist: $entry"
    entry=$(readlink -f -- "$entry")
    "$node" -e 'const fs=require("node:fs"),p=require("node:path");const f=process.argv[1];const m=JSON.parse(fs.readFileSync(p.join(p.dirname(f),"..","package.json"),"utf8"));if(m.name!=="@deepseek-ai/dsh"||p.basename(f)!=="bin.js")process.exit(1)' "$entry" || fail 'Entry must be the installed @deepseek-ai/dsh lib/bin.js.'
    workdir=${DSH_WORKDIR:-$HOME}
    absolute_path "$workdir"; [[ -d $workdir ]] || fail "Working directory does not exist: $workdir"
    workdir=$(readlink -f -- "$workdir")
    port=${DSH_PORT:-3080}
    if [[ ! $port =~ ^[1-9][0-9]{0,4}$ ]] || (( 10#$port > 65535 )); then
        fail 'Port must be 1..65535.'
    fi
    [[ $workdir != *[[:space:]] && $workdir != *\\ ]] || fail 'Working directory cannot end with whitespace or a backslash.'
    service_path=$(dirname -- "$node"):/usr/local/bin:/usr/bin:/bin
    absolute_path "$node"; absolute_path "$entry"; absolute_path "$workdir"
}
# systemd C-style quoting, specifier escaping; dollar expansion is disabled
# for ExecStart with the ':' prefix, and absent for other substituted settings.
unit_quote() {
    local value=$1
    value=${value//\\/\\\\}; value=${value//\"/\\\"}; value=${value//%/%%}
    printf '"%s"' "$value"
}
print_launch() {
    printf '%q ' "$node" "$entry" --profile web --host 127.0.0.1 --port "$port" --no-open
    printf '\n'
}
