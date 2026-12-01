#!/usr/bin/env bash
# Offline tests: fake Node and systemctl only; never contact a real user manager.
set -euo pipefail
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
if (( EUID == 0 )); then
    printf '%s\n' 'Run tests as an ordinary user (CI runner), not root.' >&2
    exit 1
fi
tmp=$(mktemp -d)
# Verify the cleanup target immediately after creation; only our private temp tree.
[[ $tmp == /tmp/* && -d $tmp && -O $tmp ]] || { printf 'Unsafe temporary path\n' >&2; exit 1; }
trap 'rm -rf -- "$tmp"' EXIT
export HOME=$tmp/home XDG_CONFIG_HOME="$tmp/config space%" XDG_DATA_HOME="$tmp/data space%" XDG_RUNTIME_DIR=$tmp/runtime
mkdir -m 700 "$XDG_RUNTIME_DIR"
export DSH_WORKDIR="$tmp/work space%\$literal" DSH_NODE="$tmp/bin space%/node" DSH_ENTRY="$tmp/package space%\$literal&@@NODE@@/lib/bin.js"
export MOCK_LOG=$tmp/systemctl.log MOCK_RUN=$tmp/run.log MOCK_PID=$tmp/pid.log
mkdir -p "$HOME" "$XDG_CONFIG_HOME" "$XDG_DATA_HOME" "$DSH_WORKDIR" "$(dirname "$DSH_NODE")" "$(dirname "$DSH_ENTRY")" "$tmp/mock-bin"
printf '{"name":"@deepseek-ai/dsh","version":"0.2.2-rc.5"}\n' > "$(dirname "$DSH_ENTRY")/../package.json"
printf '// mock entry, never launched\n' > "$DSH_ENTRY"
cat > "$DSH_NODE" <<'MOCK_NODE'
#!/usr/bin/env bash
set -eu
if [[ ${1:-} == -e ]]; then
    [[ ${MOCK_NODE_FAIL:-0} == 0 ]] || exit 1
    exit 0
fi
printf '%s\n' "$PWD" "$@" > "$MOCK_RUN"
printf '%s\n' "$$" > "$MOCK_PID"
exit 23
MOCK_NODE
cat > "$tmp/mock-bin/systemctl" <<'MOCK_SYSTEMCTL'
#!/usr/bin/env bash
set -eu
printf '%s\n' "$*" >> "$MOCK_LOG"
[[ ${MOCK_SYSTEMCTL_FAIL:-0} == 0 ]]
MOCK_SYSTEMCTL
chmod 700 "$DSH_NODE" "$tmp/mock-bin/systemctl"
export PATH="$tmp/mock-bin:$PATH"
assert_contains() { [[ $1 == *"$2"* ]] || { printf 'Missing: %s\n' "$2" >&2; exit 1; }; }
# bash syntax for every delivered script.
for script in "$root"/linux/*.sh "$root"/tests/linux/*.sh; do bash -n "$script"; done
# Dry run must not create configuration or call even mocked systemctl.
out=$(bash "$root/linux/install.sh" --user --dry-run)
assert_contains "$out" '127.0.0.1 --port 3080 --no-open'
assert_contains "$out" 'ExecStart=:"'
assert_contains "$out" '%%'
[[ ! -e $MOCK_LOG && ! -e $XDG_CONFIG_HOME/dsh-launcher ]]
if bash "$root/linux/install.sh" --user --dry-run --port 0 >/dev/null 2>&1; then exit 1; fi
if bash "$root/linux/install.sh" --user --dry-run --node relative >/dev/null 2>&1; then exit 1; fi
if MOCK_NODE_FAIL=1 bash "$root/linux/install.sh" --user --dry-run >/dev/null 2>&1; then exit 1; fi
if MOCK_SYSTEMCTL_FAIL=1 bash "$root/linux/install.sh" --user >/dev/null 2>&1; then exit 1; fi
[[ ! -e $XDG_CONFIG_HOME/dsh-launcher ]]
: > "$MOCK_LOG"
bash "$root/linux/install.sh" --user > /dev/null
unit=$XDG_CONFIG_HOME/systemd/user/dsh-web.service
env_file=$XDG_CONFIG_HOME/dsh-launcher/environment
runtime=$XDG_CONFIG_HOME/dsh-launcher/runtime.sh
[[ -f $unit && $(stat -c %a "$env_file") == 600 && $(stat -c %a "$runtime") == 600 ]]
log=$(< "$MOCK_LOG")
[[ $log == $'--user show-environment\n--user daemon-reload' ]]
assert_contains "$(< "$unit")" 'KillMode=control-group'
assert_contains "$(< "$unit")" 'UMask=0077'
assert_contains "$(< "$unit")" 'Restart=on-failure'
printf '# user customization\n' >> "$env_file"
bash "$root/linux/install.sh" --user --start > /dev/null
assert_contains "$(< "$env_file")" '# user customization'
assert_contains "$(< "$MOCK_LOG")" '--user start dsh-web.service'
[[ $(< "$MOCK_LOG") != *enable* ]]
# The foreground runner must replace bash, propagate exit, retain exact args/cwd.
set +e
bash "$root/linux/run.sh" > /dev/null &
runner_pid=$!
wait "$runner_pid"
code=$?
set -e
[[ $code == 23 && $(< "$MOCK_PID") == "$runner_pid" ]]
expected=$(printf '%s\n' "$DSH_WORKDIR" "$DSH_ENTRY" --profile web --host 127.0.0.1 --port 3080 --no-open)
[[ $(< "$MOCK_RUN") == "$expected" ]]
[[ $(bash "$root/linux/run.sh" --dry-run) == *--no-open* ]]
# Analyze only a rendered fixture; verify never starts a manager or service.
if command -v systemd-analyze >/dev/null; then
    SYSTEMD_UNIT_PATH="$XDG_CONFIG_HOME/systemd/user:/usr/lib/systemd/user:/lib/systemd/user" systemd-analyze --user verify "$unit"
else printf 'SKIP: systemd-analyze unavailable\n'; fi
if command -v shellcheck >/dev/null; then
    shellcheck -x -P "$root/linux" "$root"/linux/*.sh "$root"/tests/linux/*.sh
else printf 'SKIP: shellcheck unavailable (required in Linux CI)\n'; fi
# Dry uninstall changes nothing; default preserves config; purge does not touch profile.
bash "$root/linux/uninstall.sh" --user --dry-run --purge > /dev/null
[[ -f $unit && -f $env_file ]]
mkdir -p "$HOME/.deepseek-harness"
printf 'profile sentinel\n' > "$HOME/.deepseek-harness/sentinel"
bash "$root/linux/uninstall.sh" --user > /dev/null
[[ ! -e $unit && -f $env_file && -f $runtime && ! -e $XDG_DATA_HOME/dsh-launcher/run.sh ]]
bash "$root/linux/uninstall.sh" --user --purge > /dev/null
[[ ! -e $env_file && ! -e $runtime && -f $HOME/.deepseek-harness/sentinel ]]
# Reject symlink destinations, even on dry run uninstall.
ln -s "$HOME/.deepseek-harness/sentinel" "$env_file"
if bash "$root/linux/uninstall.sh" --user --dry-run --purge >/dev/null 2>&1; then exit 1; fi
printf '%s\n' 'PASS: syntax, dry-run, mocked install/start/uninstall, quoting, permissions, runtime argv/cwd/exit, profile preservation.'
