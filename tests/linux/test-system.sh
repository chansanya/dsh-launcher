#!/usr/bin/env bash
# Offline privileged fixture ONLY. Never calls real systemctl or writes real /etc,
# creates accounts, or touches a real user profile. CI: sudo bash this-script.
# Generated fixture code deliberately retains literal shell expressions.
# shellcheck disable=SC2016
set -euo pipefail
repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
if (( EUID != 0 )); then
    printf '%s\n' 'SKIP: privileged staging tests require sudo; ordinary user tests remain available.'
    exit 0
fi
export PATH=/usr/sbin:$PATH
command -v runuser >/dev/null
account=nobody
uid=$(id -u "$account")
(( uid != 0 ))
account_home=$(getent passwd "$account" | cut -d: -f6)
tmp=$(mktemp -d /tmp/dsh-system-test.XXXXXX)
[[ $tmp == /tmp/dsh-system-test.* && -d $tmp && -O $tmp && ! -L $tmp ]] || exit 1
trap 'rm -rf -- "$tmp"' EXIT
chmod 755 "$tmp"
# The CI checkout may live below a private runner HOME. Never relax that HOME's
# permissions: copy only public test inputs into our readable fixture instead.
mkdir -p "$tmp/source/tests"
cp -R -- "$repo/linux" "$tmp/source/linux"
cp -R -- "$repo/tests/linux" "$tmp/source/tests/linux"
chmod -R u=rwX,go=rX -- "$tmp/source"
repo=$tmp/source
fixture="$tmp/runtime space%\$literal&@@NODE@@"
mkdir -p "$fixture/lib" "$tmp/work space%\$literal" "$tmp/stage" "$tmp/profile"
chmod 755 "$fixture" "$fixture/lib" "$tmp/work space%\$literal"
printf 'profile sentinel\n' > "$tmp/profile/sentinel"
printf '{"name":"@deepseek-ai/dsh"}\n' > "$fixture/package.json"
printf '// offline entry\n' > "$fixture/lib/bin.js"
# Fake Node itself asserts real kernel UID lowering, not just mocked runuser args.
# Root-owned fixture remains readable/executable to nobody, whose only write is log.
probe_log=$tmp/probe.log
touch "$probe_log"; chown "$uid" "$probe_log"
{
    printf '#!/usr/bin/env bash\nset -euo pipefail\n'
    printf '[[ $EUID == %q && $EUID != 0 ]] || exit 77\n' "$uid"
    printf '[[ $HOME == %q && -z ${NODE_OPTIONS:-} ]] || exit 78\n' "$account_home"
    printf 'printf "%%s\\n" "$EUID:$HOME" >> %q\n' "$probe_log"
    printf '[[ ${1:-} == -e ]] || exit 79\nexit 0\n'
} > "$fixture/node"
chmod 755 "$fixture/node"
root_fixture="$tmp/root-runtime"
root_probe_log=$tmp/root-probe.log
mkdir -p "$root_fixture/lib" "$tmp/root-work" "$tmp/root-stage"
chmod 755 "$root_fixture" "$root_fixture/lib" "$tmp/root-work"
printf '{"name":"@deepseek-ai/dsh"}\n' > "$root_fixture/package.json"
printf '// offline root entry\n' > "$root_fixture/lib/bin.js"
{
    printf '#!/usr/bin/env bash\nset -euo pipefail\n'
    printf '[[ $EUID == 0 ]] || exit 77\n'
    printf '[[ $HOME == /root && -z ${NODE_OPTIONS:-} ]] || exit 78\n'
    printf 'printf "%%s\\n" "$EUID:$HOME" >> %q\n' "$root_probe_log"
    printf '[[ ${1:-} == -e ]] || exit 79\nexit 0\n'
} > "$root_fixture/node"
chmod 755 "$root_fixture/node"
mock=$tmp/mock-systemctl
log=$tmp/systemctl.log
{
    printf '#!/usr/bin/env bash\n# dsh-launcher-systemctl-mock\nset -eu\n'
    printf 'printf "%%s\\n" "$*" >> %q\n' "$log"
} > "$mock"
chmod 755 "$mock"
# Trap accidental unqualified systemctl invocations as well as checking the log.
mkdir "$tmp/guard-bin"
printf '#!/usr/bin/env bash\nprintf "Unexpected systemctl invocation\\n" >&2\nexit 97\n' > "$tmp/guard-bin/systemctl"
chmod 755 "$tmp/guard-bin/systemctl"
export PATH="$tmp/guard-bin:$PATH" NODE_OPTIONS=--must-not-reach-user-runtime
args=(--run-as "$account" --node "$fixture/node" --entry "$fixture/lib/bin.js" --workdir "$tmp/work space%\$literal" --root "$tmp/stage" --systemctl "$mock")
root_args=(--allow-root --run-as root --node "$root_fixture/node" --entry "$root_fixture/lib/bin.js" --workdir "$tmp/root-work" --root "$tmp/root-stage" --systemctl "$mock")
assert_contains() { [[ $1 == *"$2"* ]] || { printf 'Missing: %s\n' "$2" >&2; exit 1; }; }
reject() { if "$@" > "$tmp/rejected.log" 2>&1; then printf 'Unexpected success:' >&2; printf ' %q' "$@" >&2; exit 1; fi; }
for script in "$repo"/linux/*.sh "$repo"/tests/linux/*.sh; do bash -n "$script"; done
# Dispatchers reject mixed flags before probing anything.
reject bash "$repo/linux/install.sh" --user --system --help
reject bash "$repo/linux/uninstall.sh" --system --user --help
reject bash "$repo/linux/install.sh" --system --user --dry-run
reject env -u SUDO_USER bash "$repo/linux/install.sh" --dry-run
reject bash "$repo/linux/install.sh" "${args[@]}" --run-as root
reject bash "$repo/linux/install.sh" "${args[@]}" --run-as 0
reject runuser -u "$account" -- /bin/bash "$repo/linux/install.sh" "${args[@]}"
# Root is only allowed through the explicit --allow-root opt-in.
out=$(bash "$repo/linux/install.sh" "${root_args[@]}" --dry-run 2> "$tmp/root-preview.err")
assert_contains "$out" 'User=root'
assert_contains "$out" 'HOME=/root'
assert_contains "$out" "WorkingDirectory=$tmp/root-work"
assert_contains "$out" '--profile web --host 127.0.0.1 --port 3080 --no-open'
assert_contains "$(< "$tmp/root-preview.err")" 'Warning: --allow-root selected'
[[ ! -e $tmp/root-stage/etc ]]
: > "$root_probe_log"
bash "$repo/linux/install.sh" "${root_args[@]}" > "$tmp/root-install.out" 2> "$tmp/root-install.err"
root_unit=$tmp/root-stage/etc/systemd/system/dsh.service
[[ -f $root_unit && $(stat -c %u:%a "$root_unit") == 0:644 ]]
assert_contains "$(< "$root_unit")" 'User=root'
assert_contains "$(< "$root_unit")" 'HOME=/root'
assert_contains "$(< "$root_unit")" "WorkingDirectory=$tmp/root-work"
assert_contains "$(< "$root_unit")" '--profile web --host 127.0.0.1 --port 3080 --no-open'
assert_contains "$(< "$root_probe_log")" '0:/root'
assert_contains "$(< "$tmp/root-install.err")" 'Warning: --allow-root selected'
out=$(env -u SUDO_USER bash "$repo/linux/install.sh" --allow-root --node "$root_fixture/node" --entry "$root_fixture/lib/bin.js" --workdir "$tmp/root-work" --root "$tmp/root-default-stage" --systemctl "$mock" --dry-run)
assert_contains "$out" 'User=root'
rm -f -- "$log"
# Root can see this directory, but the service account cannot enter it.
mkdir -m 700 "$tmp/root-only-workdir"
reject bash "$repo/linux/install.sh" "${args[@]}" --workdir "$tmp/root-only-workdir"
[[ ! -e $log && ! -e $tmp/stage/etc ]]
# Even explicit mocks must not be accepted for the actual system root.
reject bash "$repo/linux/install.sh" "${args[@]}" --root /
reject bash "$repo/linux/install.sh" "${args[@]}" --systemctl /usr/bin/systemctl
# Both non-root self preview and privileged preview write nothing and call no manager.
out=$(runuser -u "$account" -- /bin/bash "$repo/linux/install.sh" --dry-run --run-as "$account" --node "$fixture/node" --entry "$fixture/lib/bin.js" --workdir "$tmp/work space%\$literal")
assert_contains "$out" 'User=nobody'
out=$(bash "$repo/linux/install.sh" "${args[@]}" --dry-run)
assert_contains "$out" 'No files written'
[[ ! -e $log && ! -e $tmp/stage/etc ]]
# Default dispatcher installs system dsh.service, never dsh-web.service.
bash "$repo/linux/install.sh" "${args[@]}" > "$tmp/install.out"
unit=$tmp/stage/etc/systemd/system/dsh.service
env_file=$tmp/stage/etc/dsh-launcher/dsh.env
[[ -f $unit && $(stat -c %u:%a "$unit") == 0:644 && $(stat -c %u:%a "$env_file") == 0:600 ]]
[[ $(< "$log") == daemon-reload ]]
assert_contains "$(< "$unit")" 'User=nobody'
assert_contains "$(< "$unit")" "HOME=$account_home"
assert_contains "$(< "$unit")" 'WorkingDirectory='
assert_contains "$(< "$unit")" 'space%%$literal'
assert_contains "$(< "$unit")" 'EnvironmentFile=/etc/dsh-launcher/dsh.env'
assert_contains "$(< "$unit")" '--profile web --host 127.0.0.1 --port 3080 --no-open'
assert_contains "$(< "$unit")" 'KillMode=control-group'
assert_contains "$(< "$unit")" 'UMask=0077'
assert_contains "$(< "$probe_log")" "$uid:$account_home"
# Preserve env verbatim; shell-looking values MUST NOT execute as root.
printf '\nDSH_HOME=%s\nUNSAFE=$(touch %s)\n' "$tmp/profile" "$tmp/must-not-exist" >> "$env_file"
env_before=$(< "$env_file")
: > "$log"
bash "$repo/linux/install-system.sh" "${args[@]}" > /dev/null
[[ $(< "$log") == daemon-reload && $(< "$env_file") == "$env_before" && ! -e $tmp/must-not-exist ]]
: > "$log"
bash "$repo/linux/install.sh" --system "${args[@]}" --start --enable > /dev/null
[[ $(< "$log") == $'daemon-reload\nenable dsh.service\nstart dsh.service' ]]
# SUDO_USER is the only implicit identity, never root's profile.
bash "$repo/linux/install.sh" "${args[@]}" --dry-run > /dev/null
SUDO_USER=nobody bash "$repo/linux/install-system.sh" --node "$fixture/node" --entry "$fixture/lib/bin.js" --workdir "$tmp/work space%\$literal" --root "$tmp/stage" --dry-run > /dev/null
# Non-/ staging without an explicit mock must preview, never run systemctl.
: > "$log"
bash "$repo/linux/install-system.sh" --run-as nobody --node "$fixture/node" --entry "$fixture/lib/bin.js" --workdir "$tmp/work space%\$literal" --destdir "$tmp/preview" --start --enable > "$tmp/preview.out"
[[ ! -s $log ]]; assert_contains "$(< "$tmp/preview.out")" 'Staging only; would systemctl'
# Offline unit parsing only: no start, daemon, or D-Bus access.
if command -v systemd-analyze >/dev/null; then
    systemd-analyze verify "$unit"
else printf 'SKIP: systemd-analyze unavailable\n'; fi
# Reject unmanaged unit on both install and uninstall; no stop/disable occurs.
cp "$unit" "$tmp/saved-unit"
printf '[Service]\nExecStart=/bin/true\n' > "$unit"
: > "$log"
reject bash "$repo/linux/install.sh" "${args[@]}"
reject bash "$repo/linux/uninstall.sh" --root "$tmp/stage" --systemctl "$mock"
[[ ! -s $log ]]
cp "$tmp/saved-unit" "$unit"
# Reject destination and ancestor symlinks before any writes or manager operation.
mv "$env_file" "$tmp/saved-env"
ln -s "$tmp/saved-env" "$env_file"
reject bash "$repo/linux/install.sh" "${args[@]}"
reject bash "$repo/linux/uninstall.sh" --root "$tmp/stage" --purge --systemctl "$mock"
rm -- "$env_file"; mv "$tmp/saved-env" "$env_file"
mkdir "$tmp/symlink-stage" "$tmp/outside"
ln -s "$tmp/outside" "$tmp/symlink-stage/etc"
reject bash "$repo/linux/install.sh" "${args[@]}" --root "$tmp/symlink-stage"
reject bash "$repo/linux/uninstall-system.sh" --root "$tmp/symlink-stage" --purge --systemctl "$mock"
[[ -z $(ls -A "$tmp/outside") ]]
# Hardlinks are rejected too: chmod must not affect any aliased file.
ln "$unit" "$tmp/hardlink"
reject bash "$repo/linux/install.sh" "${args[@]}"
rm -- "$tmp/hardlink"
# Dry removal is read-only; default removal preserves env and all profile data.
: > "$log"
bash "$repo/linux/uninstall.sh" --root "$tmp/stage" --systemctl "$mock" --dry-run --purge > /dev/null
[[ -f $unit && -f $env_file && ! -s $log ]]
bash "$repo/linux/uninstall.sh" --root "$tmp/stage" --systemctl "$mock" > /dev/null
[[ ! -e $unit && -f $env_file && -f $tmp/profile/sentinel ]]
[[ $(< "$log") == $'stop dsh.service\ndisable dsh.service\ndaemon-reload' ]]
: > "$log"
bash "$repo/linux/uninstall-system.sh" --root "$tmp/stage" --systemctl "$mock" --purge > /dev/null
[[ ! -e $env_file && -f $tmp/profile/sentinel && ! -s $log ]]
if command -v shellcheck >/dev/null; then
    shellcheck -x -P "$repo/linux" "$repo"/linux/*.sh "$repo"/tests/linux/*.sh
else printf 'SKIP: shellcheck unavailable (required in CI)\n'; fi
printf '%s\n' 'PASS: isolated system staging, default/mixed dispatch, root/UID0 rejection, real runuser UID assertions, dry-run, no implicit start/enable, explicit start+enable, permissions, env preservation/non-source, quoting, offline verify, managed ownership, symlinks/hardlinks, profile preservation.'
