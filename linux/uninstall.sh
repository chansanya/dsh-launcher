#!/usr/bin/env bash
# Default to the system service; user mode must be selected explicitly.
set -euo pipefail
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
mode=system; selected=; args=()
for arg in "$@"; do
    case $arg in
        --system|--user)
            next=${arg#--}
            if [[ -n $selected && $selected != "$next" ]]; then
                printf 'Error: --system and --user conflict.\n' >&2; exit 1
            fi
            selected=$next; mode=$next ;;
        *) args+=("$arg") ;;
    esac
done
exec /bin/bash "$script_dir/uninstall-$mode.sh" "${args[@]}"
