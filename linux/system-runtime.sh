#!/usr/bin/env bash
# Executed after dropping privileges, except an explicit installer --allow-root probe.
# Never source a login shell or shell rc.
set -euo pipefail
if (( EUID == 0 )) && [[ ${DSH_LAUNCHER_ALLOW_ROOT:-0} != 1 ]]; then
    printf 'Runtime probing must not run as root without explicit --allow-root.\n' >&2
    exit 1
fi
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=common.sh
source "$script_dir/common.sh"
node=${1:-}; entry=${2:-}; workdir=${3:-$HOME}
absolute_path "$workdir"
cd -- "$workdir" || fail "Service user cannot enter working directory: $workdir"
# A clean, predictable PATH: do not inherit sudo/root's PATH or NODE_OPTIONS.
export PATH=/usr/local/bin:/usr/bin:/bin
if [[ -z $node ]]; then
    shopt -s nullglob
    candidates=("$HOME"/.local/bin/node "$HOME"/.local/share/fnm/aliases/default/bin/node
      "$HOME"/.nvm/versions/node/*/bin/node
      "$HOME"/.local/share/fnm/node-versions/*/installation/bin/node
      "$HOME"/.fnm/node-versions/*/installation/bin/node /usr/local/bin/node /usr/bin/node)
    for candidate in "${candidates[@]}"; do
        [[ -x $candidate && ! -d $candidate ]] || continue
        # Node checks, including all code in a candidate executable, run as this user.
        if "$candidate" -e 'const [a,b]=process.versions.node.split(".").map(Number);if(a<24||(a===24&&b<9))process.exit(1)' >/dev/null 2>&1; then
            node=$candidate; break
        fi
    done
fi
[[ -n $node ]] || fail 'No Node >=24.9 found. Pass --node /absolute/path/to/node (nvm/fnm PATH is not inherited).'
absolute_path "$node"
[[ -x $node && ! -d $node ]] || fail "Node is not executable by the service user: $node"
node=$(readlink -f -- "$node")
"$node" -e 'const [a,b]=process.versions.node.split(".").map(Number);if(a<24||(a===24&&b<9))process.exit(1)' >/dev/null || fail 'Node >=24.9 is required; install/update it for the service user, then pass --node.'
if [[ -z $entry ]]; then
    candidates=("$(dirname -- "$node")/../lib/node_modules/@deepseek-ai/dsh/lib/bin.js"
      "$HOME/.local/lib/node_modules/@deepseek-ai/dsh/lib/bin.js"
      "$HOME/.npm-global/lib/node_modules/@deepseek-ai/dsh/lib/bin.js"
      /usr/local/lib/node_modules/@deepseek-ai/dsh/lib/bin.js
      /usr/lib/node_modules/@deepseek-ai/dsh/lib/bin.js)
    for command_path in "$(dirname -- "$node")/dsh" "$HOME/.local/bin/dsh" "$HOME/.npm-global/bin/dsh" /usr/local/bin/dsh /usr/bin/dsh; do
        if [[ -e $command_path ]]; then candidates+=("$(readlink -f -- "$command_path")"); fi
    done
    for candidate in "${candidates[@]}"; do
        if [[ -r $candidate && -f $candidate ]]; then entry=$candidate; break; fi
    done
fi
[[ -n $entry ]] || fail 'Cannot locate installed DSH. Pass --entry /absolute/path/to/@deepseek-ai/dsh/lib/bin.js; no npm/network installs are performed.'
absolute_path "$entry"
[[ -f $entry && -r $entry ]] || fail "DSH entry is not readable by the service user: $entry"
entry=$(readlink -f -- "$entry")
"$node" -e 'const fs=require("node:fs"),p=require("node:path");const f=process.argv[1];const m=JSON.parse(fs.readFileSync(p.join(p.dirname(f),"..","package.json"),"utf8"));if(m.name!=="@deepseek-ai/dsh"||p.basename(f)!=="bin.js"||p.basename(p.dirname(f))!=="lib")process.exit(1)' "$entry" >/dev/null || fail 'Entry must be the installed @deepseek-ai/dsh lib/bin.js.'
absolute_path "$node"; absolute_path "$entry"
printf '%s\n' "$node" "$entry"
