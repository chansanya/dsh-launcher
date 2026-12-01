#!/usr/bin/env bash
# Root-side helpers: never execute Node, npm, user shell rc, or EnvironmentFile.
# shellcheck disable=SC2034
set -euo pipefail
# Privileged filesystem/account helpers must not come from a caller's nvm/PATH.
export PATH=/usr/sbin:/usr/bin:/sbin:/bin
fail() { printf 'Error: %s\n' "$*" >&2; exit 1; }
unit_marker='# Managed by dsh-launcher: system service v1'
env_marker='# Managed by dsh-launcher: system environment v1'
dry_run=false; root=/; systemctl_mock=
absolute_path() {
    [[ $1 == /* && $1 != *[[:cntrl:]]* ]] || fail "Expected an absolute path without control characters: $1"
}
# Check every component before any mkdir, chmod, rename, or deletion. Existing
# directories must be root-owned and not writable by other users; sticky /tmp
# ancestors are permitted, but the staging root itself must be private/root-owned.
safe_path() {
    local path=$1 current='' part mode uid
    absolute_path "$path"
    [[ $path != *//* && $path != */./* && $path != */../* && $path != */. && $path != */.. ]] || fail "Non-canonical destination: $path"
    local -a components
    IFS=/ read -r -a components <<< "${path#/}"
    for part in "${components[@]}"; do
        [[ -n $part ]] || continue
        current+=/$part
        [[ ! -L $current ]] || fail "Refusing symlink destination/ancestor: $current"
        if [[ -e $current ]]; then
            if [[ $current != "$path" || -d $current ]]; then
                [[ -d $current ]] || fail "Not a directory ancestor: $current"
                uid=$(stat -c %u -- "$current"); mode=$(stat -c %a -- "$current")
                [[ $uid == 0 ]] || fail "Destination ancestor must be root-owned: $current"
                if (( (8#$mode & 0022) != 0 )); then
                    if [[ $current == "$root" || ( $current != /tmp && $current != /var/tmp ) ]] || (( (8#$mode & 01000) == 0 )); then
                        fail "Writable destination ancestor: $current"
                    fi
                fi
            else
                [[ -f $current && $(stat -c %u -- "$current") == 0 && $(stat -c %h -- "$current") == 1 ]] || fail "Refusing non-regular, non-root-owned, or hardlinked file: $current"
                mode=$(stat -c %a -- "$current")
                (( (8#$mode & 0022) == 0 )) || fail "Refusing group/other-writable launcher file: $current"
            fi
        fi
    done
}
init_system_paths() {
    absolute_path "$root"
    root=${root%/}; root=${root:-/}
    if [[ $root == / ]]; then prefix=; else prefix=$root; fi
    unit_dir=$prefix/etc/systemd/system
    config_dir=$prefix/etc/dsh-launcher
    unit_file=$unit_dir/dsh.service
    env_file=$config_dir/dsh.env
    for path in "$root" "$unit_dir" "$config_dir" "$unit_file" "$env_file"; do safe_path "$path"; done
    [[ ! -d $unit_file && ! -d $env_file ]] || fail 'A launcher file destination is a directory.'
    if [[ -e $unit_file ]]; then
        IFS= read -r first < "$unit_file" || true
        [[ $first == "$unit_marker" ]] || fail "Refusing unmanaged unit: $unit_file"
    fi
    # Do not shadow an unrelated vendor/runtime unit of the same name either.
    for path in "$prefix/run/systemd/system/dsh.service" "$prefix/run/systemd/transient/dsh.service" "$prefix/usr/local/lib/systemd/system/dsh.service" "$prefix/usr/lib/systemd/system/dsh.service" "$prefix/lib/systemd/system/dsh.service"; do
        if [[ -e $path || -L $path ]]; then
            [[ -f $path && ! -L $path ]] || fail "Refusing existing alternate unit: $path"
            IFS= read -r first < "$path" || true
            [[ $first == "$unit_marker" ]] || fail "Refusing unmanaged alternate unit: $path"
        fi
    done
    if [[ -e $env_file ]]; then
        IFS= read -r first < "$env_file" || true
        [[ $first == "$env_marker" ]] || fail "Refusing unmanaged environment file: $env_file"
    fi
    if [[ -n $systemctl_mock ]]; then
        [[ $root != / ]] || fail '--systemctl is only allowed with an isolated --root/--destdir, never /.'
        absolute_path "$systemctl_mock"
        [[ -f $systemctl_mock && -x $systemctl_mock ]] || fail 'Missing executable systemctl mock.'
        # Deliberate opt-in marker prevents accidentally pointing staging at real systemctl.
        local mock_text
        mock_text=$(< "$systemctl_mock")
        [[ $mock_text == *'# dsh-launcher-systemctl-mock'* ]] || fail '--systemctl requires a marked mock, not a real systemctl.'
    fi
}
systemctl_call() {
    if $dry_run; then printf 'Would systemctl'; printf ' %q' "$@"; printf '\n'
    elif [[ $root != / && -z $systemctl_mock ]]; then printf 'Staging only; would systemctl'; printf ' %q' "$@"; printf '\n'
    elif [[ -n $systemctl_mock ]]; then "$systemctl_mock" "$@"
    else /usr/bin/systemctl "$@"
    fi
}
unit_quote() {
    local value=$1
    value=${value//\\/\\\\}; value=${value//\"/\\\"}; value=${value//%/%%}
    printf '"%s"' "$value"
}
require_admin() { (( EUID == 0 )) || fail 'System installation/removal requires root (sudo). Use --user for a user service, or --dry-run to preview.'; }
