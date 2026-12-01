#!/usr/bin/env bash
set -euo pipefail
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=common.sh
source "$script_dir/common.sh"
dry_run=false; purge=false
while (( $# )); do
    case $1 in
        --dry-run) dry_run=true; shift ;;
        --purge) purge=true; shift ;;
        -h|--help) printf '%s\n' 'Usage: bash linux/uninstall.sh --user [--dry-run] [--purge]' 'Stops/disables only dsh-web.service; --purge also removes launcher environment/runtime files, never DSH profiles or npm packages.'; exit 0 ;;
        *) fail "Unknown option: $1" ;;
    esac
done
$dry_run || require_user
init_paths
# These exact absolute paths are the entire deletion scope. Never recursively remove directories.
paths=("$unit_file" "$data_dir/run.sh" "$data_dir/common.sh")
if $purge; then paths+=("$env_file" "$runtime_file"); fi
for path in "${paths[@]}"; do
    absolute_path "$path"
    [[ ! -L $path ]] || fail "Refusing symlink destination: $path"
    [[ ! -d $path ]] || fail "Refusing directory destination: $path"
done
printf 'Target unit: %s\n' "$unit_file"
printf 'Remove file: %s\n' "${paths[@]}"
if $dry_run; then
    printf '%s\n' 'Would stop, disable, remove listed files, and daemon-reload. Linger unchanged; no files written.'
    exit 0
fi
systemctl --user show-environment >/dev/null || fail 'No reachable user systemd manager. Nothing removed.'
# Do not remove files while a failed stop could leave a running service orphaned.
if systemctl --user cat dsh-web.service >/dev/null 2>&1; then
    systemctl --user stop dsh-web.service
    systemctl --user disable dsh-web.service
fi
rm -f -- "${paths[@]}"
systemctl --user daemon-reload
printf '%s\n' 'Removed launcher files. DSH profiles, credentials, npm packages, logs, directories and linger were not changed.'
if ! $purge; then printf 'Preserved configuration: %s\n' "$config_dir"; fi
