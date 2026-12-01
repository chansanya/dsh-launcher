#!/usr/bin/env bash
set -euo pipefail
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=system-common.sh
source "$script_dir/system-common.sh"
purge=false
while (( $# )); do
    case $1 in
        --dry-run) dry_run=true; shift ;;
        --purge) purge=true; shift ;;
        --root|--destdir|--systemctl)
            (( $# >= 2 )) || fail "Missing value for $1"
            case $1 in --root|--destdir) root=$2;; --systemctl) systemctl_mock=$2;; esac
            shift 2 ;;
        -h|--help)
            printf '%s\n' 'Usage: bash linux/uninstall.sh [--system | --user] [--dry-run] [--purge]' \
              'System default: stop/disable/remove only managed dsh.service; --purge removes launcher env, never user DSH profiles/npm/logs.' \
              'Staging/testing: --root DIR (alias --destdir), --systemctl /absolute/marked-mock'
            exit 0 ;;
        *) fail "Unknown option: $1" ;;
    esac
done
$dry_run || require_admin
init_system_paths
printf 'Target unit: %s\n' "$unit_file"
printf 'Remove file: %s\n' "$unit_file"
if $purge; then printf 'Remove file: %s\n' "$env_file"; fi
if $dry_run; then
    printf '%s\n' 'Would stop/disable only an existing managed system unit, remove listed launcher files, and daemon-reload. No changes.'
    exit 0
fi
# Never contact or stop a same-name service unless our exact managed file exists.
if [[ -e $unit_file ]]; then
    systemctl_call stop dsh.service
    systemctl_call disable dsh.service
    rm -f -- "$unit_file"
    systemctl_call daemon-reload
fi
if $purge && [[ -e $env_file ]]; then rm -f -- "$env_file"; fi
printf '%s\n' 'Removed managed system launcher files only. User service/linger, user DSH profiles, credentials, npm packages and logs unchanged.'
if ! $purge; then printf 'Preserved environment: %s\n' "$env_file"; fi
