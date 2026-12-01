#!/usr/bin/env bash
set -euo pipefail
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=common.sh
source "$script_dir/common.sh"
usage() {
    printf '%s\n' 'Usage: bash linux/install.sh --user [--dry-run] [--start] [--node /absolute/node] [--entry /absolute/lib/bin.js] [--workdir /absolute/dir] [--port 3080]' \
      'Environment overrides: DSH_NODE, DSH_ENTRY, DSH_WORKDIR, DSH_PORT; XDG_CONFIG_HOME, XDG_DATA_HOME.' \
      'Default: install and daemon-reload only; never enable the service or linger.'
}
dry_run=false; start=false
while (( $# )); do
    case $1 in
        --dry-run) dry_run=true; shift ;;
        --start) start=true; shift ;;
        --node|--entry|--workdir|--port)
            (( $# >= 2 )) || fail "Missing value for $1"
            case $1 in --node) export DSH_NODE=$2;; --entry) export DSH_ENTRY=$2;; --workdir) export DSH_WORKDIR=$2;; --port) export DSH_PORT=$2;; esac
            shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) fail "Unknown option: $1" ;;
    esac
done
# Dry-run is read-only and may inspect a root-owned CI fixture; real installs cannot.
$dry_run || require_user
init_paths
resolve_runtime
render_unit() {
    local line
    while IFS= read -r line || [[ -n $line ]]; do
        # Render whole directives once: user paths must never become template input.
        # WorkingDirectory/EnvironmentFile are raw paths, not quoted argv items.
        case $line in
            'WorkingDirectory=@@WORKDIR@@') printf 'WorkingDirectory=%s\n' "${workdir//%/%%}" ;;
            'Environment=@@PATH@@') printf 'Environment=%s\n' "$(unit_quote "PATH=$service_path")" ;;
            'EnvironmentFile=@@ENV@@') printf 'EnvironmentFile=%s\n' "${env_file//%/%%}" ;;
            'ExecStart=:@@NODE@@ @@ENTRY@@ --profile web --host 127.0.0.1 --port @@PORT@@ --no-open')
                printf 'ExecStart=:%s %s --profile web --host 127.0.0.1 --port %s --no-open\n' "$(unit_quote "$node")" "$(unit_quote "$entry")" "$port" ;;
            *) printf '%s\n' "$line" ;;
        esac
    done < "$script_dir/dsh-web.service.in"
}
if $dry_run; then
    printf '# Unit destination: %s\n' "$unit_file"
    render_unit
    printf '# Foreground command: '; print_launch
    printf '# Would daemon-reload; start=%s; enable=false; linger unchanged. No files written.\n' "$start"
    exit 0
fi
command -v systemctl >/dev/null || fail 'systemctl is unavailable; use the foreground runner/nohup instead.'
systemctl --user show-environment >/dev/null || fail 'No reachable user systemd manager. No files written.'
# Refuse symlink destinations rather than writing through them.
for path in "$config_dir" "$data_dir" "$unit_dir" "$unit_file" "$env_file" "$runtime_file" "$data_dir/common.sh" "$data_dir/run.sh"; do
    [[ ! -L $path ]] || fail "Refusing symlink destination: $path"
done
for path in "$unit_file" "$env_file" "$runtime_file" "$data_dir/common.sh" "$data_dir/run.sh"; do
    [[ ! -d $path ]] || fail "Refusing directory destination: $path"
done
umask 0077
mkdir -p -- "$config_dir" "$data_dir" "$unit_dir"
chmod 700 -- "$config_dir" "$data_dir"
if [[ ! -e $env_file ]]; then
    printf '%s\n' '# Optional systemd EnvironmentFile (not a shell script).' \
      '# No credentials are required here. Configure your own DSH profile in the UI.' \
      '# Optional: DSH_HOME=/absolute/private/profile-root' > "$env_file"
fi
chmod 600 -- "$env_file"
# runtime.sh is generated shell data for run.sh, never a checked-in personal config.
{
    printf '# Generated locally; owned by the current user.\n'
    printf 'export DSH_NODE=%q\n' "$node"
    printf 'export DSH_ENTRY=%q\n' "$entry"
    printf 'export DSH_WORKDIR=%q\n' "$workdir"
    printf 'export DSH_PORT=%q\n' "$port"
} > "$runtime_file"
chmod 600 -- "$runtime_file"
install -m 700 -- "$script_dir/common.sh" "$data_dir/common.sh"
install -m 700 -- "$script_dir/run.sh" "$data_dir/run.sh"
unit_tmp=$(mktemp "$unit_dir/.dsh-web.XXXXXX")
trap 'rm -f -- "$unit_tmp"' EXIT
render_unit > "$unit_tmp"
chmod 600 -- "$unit_tmp"
mv -f -- "$unit_tmp" "$unit_file"
systemctl --user daemon-reload
if $start; then systemctl --user start dsh-web.service; fi
printf 'Installed: %s\n' "$unit_file"
printf '%s\n' 'Enable state and linger unchanged. Existing active service is not restarted.' \
  'Start: systemctl --user start dsh-web.service' \
  'Optional future login startup: systemctl --user enable dsh-web.service' \
  'Logs (may contain authenticated URLs): journalctl --user -u dsh-web.service'
