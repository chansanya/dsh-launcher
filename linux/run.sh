#!/usr/bin/env bash
# Foreground runner: exec preserves the PID and forwards signals directly to Node.
set -euo pipefail
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=common.sh
source "$script_dir/common.sh"
require_user
init_paths
dry_run=false
# Installed runtime config is shell data generated with printf %q, not EnvironmentFile.
# --no-config is useful before install and for explicit environment overrides.
if [[ ${1:-} == --no-config ]]; then shift
elif [[ -f $runtime_file ]]; then
    [[ ! -L $runtime_file && -O $runtime_file ]] || fail 'Runtime config must be owned by the current user and not a symlink.'
    [[ $(stat -c %a -- "$runtime_file") == 600 ]] || fail 'Runtime config must have mode 600.'
    # shellcheck disable=SC1090
    source "$runtime_file"
fi
while (( $# )); do
    case $1 in
        --dry-run) dry_run=true; shift ;;
        --node|--entry|--workdir|--port)
            (( $# >= 2 )) || fail "Missing value for $1"
            case $1 in --node) export DSH_NODE=$2;; --entry) export DSH_ENTRY=$2;; --workdir) export DSH_WORKDIR=$2;; --port) export DSH_PORT=$2;; esac
            shift 2 ;;
        -h|--help) printf '%s\n' 'Usage: bash linux/run.sh [--no-config] [--dry-run] [--node PATH] [--entry PATH] [--workdir PATH] [--port PORT]'; exit 0 ;;
        *) fail "Unknown option: $1" ;;
    esac
done
$dry_run || require_user
resolve_runtime
if $dry_run; then print_launch; exit 0; fi
umask 0077
export PATH=$service_path
cd -- "$workdir"
exec "$node" "$entry" --profile web --host 127.0.0.1 --port "$port" --no-open
