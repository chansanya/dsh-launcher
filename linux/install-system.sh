#!/usr/bin/env bash
set -euo pipefail
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=system-common.sh
source "$script_dir/system-common.sh"
usage() {
    printf '%s\n' 'Usage: bash linux/install.sh [--system (default) | --user] [options]' \
      'System options: --run-as USER --node /absolute/node --entry /absolute/lib/bin.js' \
      '  --workdir /absolute/dir --port 3080 --start --enable --dry-run' \
      '  --allow-root  Explicitly allow User=root (full host root; dangerous)' \
      'Staging/testing only: --root DIR (alias --destdir), --systemctl /absolute/marked-mock' \
      'Defaults: SUDO_USER (root only with --allow-root), target account HOME, 127.0.0.1:3080; install + daemon-reload only.' \
      'No user creation, npm installation, profile/credential copying, shell rc loading, or user-service changes.'
}
run_as=; node=; entry=; workdir=; port=3080; start=false; enable=false; allow_root=false
while (( $# )); do
    case $1 in
        --dry-run) dry_run=true; shift ;;
        --start) start=true; shift ;;
        --enable) enable=true; shift ;;
        --allow-root) allow_root=true; shift ;;
        --run-as|--node|--entry|--workdir|--port|--root|--destdir|--systemctl)
            (( $# >= 2 )) || fail "Missing value for $1"
            [[ -n $2 ]] || fail "Missing value for $1"
            case $1 in
                --run-as) run_as=$2;; --node) node=$2;; --entry) entry=$2;;
                --workdir) workdir=$2;; --port) port=$2;;
                --root|--destdir) root=$2;; --systemctl) systemctl_mock=$2;;
            esac
            shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) fail "Unknown option: $1" ;;
    esac
done
$dry_run || require_admin
run_as=${run_as:-${SUDO_USER:-}}
if [[ -z $run_as ]]; then
    $allow_root || fail 'Specify --run-as EXISTING_NONROOT_USER, or pass --allow-root explicitly to run as root.'
    run_as=root
fi
[[ $run_as =~ ^[a-zA-Z_][a-zA-Z0-9_.-]*\$?$ ]] || fail 'Expected an existing account name, not a UID or systemd specifier.'
account=$(getent passwd "$run_as") || fail "Account does not exist: $run_as (no users are created)."
IFS=: read -r account_name _ account_uid _ _ account_home _ <<< "$account"
[[ $account_name == "$run_as" && $account_uid =~ ^[0-9]+$ ]] || fail 'The service User must be an existing account.'
if [[ $account_uid == 0 ]] && ! $allow_root; then
    fail 'The service User must be an existing non-root account (UID 0 is forbidden unless --allow-root is explicitly set).'
fi
if [[ $account_uid == 0 ]]; then
    printf '%s\n' 'Warning: --allow-root selected. DSH, MCP servers and plugins will run with full host root privileges.' >&2
fi
if (( EUID != 0 )); then
    $dry_run || fail 'Root is required.'
    [[ $account_uid == "$EUID" ]] || fail 'A non-root dry-run may only inspect its own account; pass your own account name with --run-as.'
fi
absolute_path "$account_home"
[[ -z $node ]] || absolute_path "$node"
[[ -z $entry ]] || absolute_path "$entry"
if [[ ! $port =~ ^[1-9][0-9]{0,4}$ ]] || (( 10#$port > 65535 )); then fail 'Port must be 1..65535.'; fi
workdir=${workdir:-$account_home}
absolute_path "$workdir"
[[ -d $workdir ]] || fail "Working directory does not exist: $workdir; use --workdir for an intentional override."
[[ $workdir != *[[:space:]] && $workdir != *\\ ]] || fail 'Working directory cannot end with whitespace or backslash.'
init_system_paths
# env -i prevents root NODE_OPTIONS, PATH, npm settings, etc. reaching the probe.
# runuser executes bash without login mode; no user-controlled program runs as root.
probe=(/usr/bin/env -i)
if [[ $account_uid == 0 ]]; then
    probe+=(DSH_LAUNCHER_ALLOW_ROOT=1)
fi
probe+=("HOME=$account_home" "USER=$run_as" "LOGNAME=$run_as" PATH=/usr/local/bin:/usr/bin:/bin /bin/bash "$script_dir/system-runtime.sh" "$node" "$entry" "$workdir")
if (( EUID == 0 && account_uid != 0 )); then
    command -v runuser >/dev/null || fail 'runuser is required to probe the runtime safely.'
    runtime=$(runuser -u "$run_as" -- "${probe[@]}") || fail 'Runtime discovery failed as the target user; pass --node and --entry explicitly.'
else
    runtime=$("${probe[@]}") || fail 'Runtime discovery failed; pass --node and --entry explicitly.'
fi
mapfile -t runtime_paths <<< "$runtime"
(( ${#runtime_paths[@]} == 2 )) || fail 'Invalid runtime probe output.'
node=${runtime_paths[0]}; entry=${runtime_paths[1]}
absolute_path "$node"; absolute_path "$entry"
service_path=$(dirname -- "$node"):/usr/local/bin:/usr/bin:/bin
render_unit() {
    local line
    while IFS= read -r line || [[ -n $line ]]; do
        case $line in
            'User=@@USER@@') printf 'User=%s\n' "$run_as" ;;
            'WorkingDirectory=@@WORKDIR@@') printf 'WorkingDirectory=%s\n' "${workdir//%/%%}" ;;
            'Environment=@@HOME@@') printf 'Environment=%s\n' "$(unit_quote "HOME=$account_home")" ;;
            'Environment=@@PATH@@') printf 'Environment=%s\n' "$(unit_quote "PATH=$service_path")" ;;
            'EnvironmentFile=@@ENV@@') printf 'EnvironmentFile=/etc/dsh-launcher/dsh.env\n' ;;
            'ExecStart=:@@COMMAND@@') printf 'ExecStart=:%s %s --profile web --host 127.0.0.1 --port %s --no-open\n' "$(unit_quote "$node")" "$(unit_quote "$entry")" "$port" ;;
            *) printf '%s\n' "$line" ;;
        esac
    done < "$script_dir/dsh.service.in"
}
printf '%s\n' 'Warning: system dsh.service and user dsh-web.service cannot use the same port simultaneously; the other mode is never stopped automatically.'
if $dry_run; then
    printf '# Unit destination: %s\n# Environment destination: %s\n' "$unit_file" "$env_file"
    render_unit
    printf '# No files written; start=%s; enable=%s; user service/linger unchanged.\n' "$start" "$enable"
    exit 0
fi
# Every writable ancestor was checked above; root-owned non-writable parents
# keep unprivileged accounts from replacing destination paths between operations.
umask 0077
mkdir -p -- "$unit_dir" "$config_dir"
chmod 700 -- "$config_dir"
if [[ ! -e $env_file ]]; then
    printf '%s\n' "$env_marker" '# Optional systemd EnvironmentFile, NOT shell code; never sourced by the installer.' \
      '# Uses the service account HOME and its existing DSH profile; no credentials copied.' > "$env_file"
fi
chown 0:0 -- "$env_file"; chmod 600 -- "$env_file"
unit_tmp=$(mktemp "$unit_dir/.dsh.service.XXXXXX")
trap 'rm -f -- "$unit_tmp"' EXIT
render_unit > "$unit_tmp"
chown 0:0 -- "$unit_tmp"; chmod 644 -- "$unit_tmp"
mv -f -- "$unit_tmp" "$unit_file"
systemctl_call daemon-reload
if $enable; then systemctl_call enable dsh.service; fi
if $start; then systemctl_call start dsh.service; fi
printf 'Installed: %s\n' "$unit_file"
printf '%s\n' 'Existing active service is not restarted. No implicit start/enable; user service and linger unchanged.' \
  'Start: sudo systemctl start dsh' 'Logs (may contain authenticated URLs): sudo journalctl -u dsh'
