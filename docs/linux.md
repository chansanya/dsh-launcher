# Linux 后台运行：systemd 用户服务

本方案供任何普通 Linux 用户从公开仓库安装，不包含开发者的用户名、机器路径、凭证或个人 profile。所有绝对路径只在安装者自己的机器上解析并生成。**不需要 root 运行 DSH，不安装系统级服务，不自动开启 linger，也不在默认安装时启动、enable 服务。**

## 1. 前提与边界

- Linux，Bash 4+，GNU coreutils；systemd 用户管理器可用时推荐用户服务。没有 systemd 的容器/WSL 可使用后文前台或 nohup 方案。
- Node.js **至少 24.9.0**。本方案核对的 DSH 版本是 **0.2.2-rc.5**，其 `engines.node` 为 `>=24.9.0`、全局 CLI 入口为 `lib/bin.js`。
- 在普通用户可写的 npm prefix / Node 版本管理器环境安装，不要用 `sudo npm`、不要 `sudo bash linux/install.sh`。
- 该用户的 systemd 会话应已可用：`systemctl --user show-environment`。若报无法连接用户总线，请先正常登录该用户；不要改用系统级 `sudo systemctl`。
- 服务默认监听 **127.0.0.1:3080**，固定 loopback，不接受公开监听参数。DSH Web 可执行代码，不应作为无认证公共网站发布。
- 稳定运行不依赖交互 shell 的 nvm/fnm 初始化脚本。切换/删除旧 Node 版本会使已生成的绝对路径失效，需要重新安装本服务配置。

```bash
node --version
npm install -g @deepseek-ai/dsh@0.2.2-rc.5
```

安装脚本不运行 npm install，不下载软件，也不在服务重启时调用 npx。`npm root -g` 只作为本机已安装包的查找后备。

## 2. 先完成自己的 DSH 配置

建议先在计划使用的工作目录前台运行并确认可用：

```bash
dsh --profile web --host 127.0.0.1 --port 3080 --no-open
```

使用启动输出的认证 URL 打开页面，**由用户自己完成身份、模型/API provider、MCP 和工具权限配置**。本仓库不复制任何人的 profile，也不预装个人服务器连接。确认后 Ctrl+C 退出，避免与服务争用同一端口。默认使用 DSH 自己的用户数据位置；如已自定义 `DSH_HOME`，前台配置与服务必须使用相同值。

认证 URL 可能带临时进程 token；不要截图、提交或公开粘贴完整 URL。**不提供 token 环境变量示例，不把 token 写入 unit、命令行参数、Git 或脚本。** 模型密钥按 DSH 自身配置界面/凭证存储流程处理。

## 3. 预览与安装（不启动、不自启）

在仓库根目录执行：

```bash
bash linux/install.sh --dry-run
bash linux/install.sh
```

`--dry-run` 只解析/验证本地 Node 和 DSH 路径、输出将生成的 unit 与命令，不写文件、不调用 systemctl、不启动 DSH。它不是跳过运行时验证的开关，未安装 Node/DSH 时会失败。CI 可用后文离线 mock。

默认安装步骤只有：检查用户身份及用户管理器 → 写入本用户配置/脚本/unit → `systemctl --user daemon-reload`。**不会 `enable`、不会 `start`、不会修改 linger**。若已存在正在运行的服务，重新安装也不会偷偷 restart；本来已经 enabled 的状态不被重置。

安装生成的位置遵循 XDG（以下均为默认值）：

| 文件 | 用途 |
| --- | --- |
| `$HOME/.config/systemd/user/dsh-web.service` | 当前机器生成的 unit，600 |
| `$HOME/.config/dsh-launcher/environment` | systemd 环境配置，600，首次创建；重装保留内容 |
| `$HOME/.config/dsh-launcher/runtime.sh` | 前台 runner 的本地路径配置，600，重装更新 |
| `$HOME/.local/share/dsh-launcher/run.sh` | 安装后的前台 runner，700 |
| `$HOME/.local/share/dsh-launcher/common.sh` | runner 的辅助函数，700 |

配置/数据子目录权限为 700；整个服务设置 `UMask=0077`。不要将生成文件或用户目录提交到公开仓库。

### 自定义安装参数

```bash
bash linux/install.sh --workdir "$HOME/projects" --port 3080
# 或传入本机环境，DSH_NODE/DSH_ENTRY 必须为真实绝对路径：
export DSH_NODE="$(command -v node)"
export DSH_ENTRY="$(npm root -g)/@deepseek-ai/dsh/lib/bin.js"
bash linux/install.sh --dry-run
```

可用参数：`--node`、`--entry`、`--workdir`、`--port`、`--dry-run`、`--start`。环境对应 `DSH_NODE`、`DSH_ENTRY`、`DSH_WORKDIR`、`DSH_PORT`；命令行优先。Node 和入口会解引用 symlink；入口必须是 `@deepseek-ai/dsh` 包内的 `lib/bin.js`，Node 需满足版本要求。默认工作目录为 `$HOME`，指定目录必须预先存在；端口范围 1–65535。路径支持空格、百分号等常见字符；拒绝换行/回车/制表符，工作目录也不能以空白或反斜杠结尾，避免 systemd 配置歧义。

unit 的 `ExecStart` **直接使用绝对 Node + DSH lib/bin.js**，不是 npm/npx、不是交互 shell、也不是 runner 包装。生成的 PATH 仅包含解析出的 Node 所在目录及 `/usr/local/bin:/usr/bin:/bin`；不会复制整个交互 shell PATH。MCP 若依赖其他工具，请在自己的环境配置中显式增加可信路径或在 MCP 配置中使用绝对路径；不要指望 nvm/fnm rc 被 systemd 自动读取。

编辑 `environment` 时使用 systemd `EnvironmentFile` 的 `NAME=value` 语法，**不是 shell 脚本**，不用 `export`、不能用 `$(...)`、不展开 `$HOME`。可选设置 `DSH_HOME` 的真实绝对路径；仓库只生成注释，没有任何 token 条目。更改后需要手动 restart。`runtime.sh` 则是安装器生成的 shell 数据，不是 EnvironmentFile；runner 只读取自己拥有且权限恰为 600 的该文件。不要向不信任的人授予写权限。

## 4. 手动启动与可选登录自启

```bash
# 只启动这次服务，不设置未来自启：
systemctl --user start dsh-web.service
systemctl --user status dsh-web.service
journalctl --user -u dsh-web.service -n 50
journalctl --user -u dsh-web.service -f

# 明确需要时，安装并立即启动（仍不 enable）：
bash linux/install.sh --start

# 可选：将来用户管理器启动时自启。enable 本身不等于 start：
systemctl --user enable dsh-web.service
# 或明确同时启用与启动：
systemctl --user enable --now dsh-web.service

# 取消自启（不停止当前进程）：
systemctl --user disable dsh-web.service
# 停止本次：
systemctl --user stop dsh-web.service
```

`Restart=on-failure`、`RestartSec=10`；300 秒内最多 5 次启动，避免错误配置导致无休止快速重试。触发启动限速后，先排查 journal，再运行 `systemctl --user reset-failed dsh-web.service` 和手动 start。端口被占用、Node 被删除、MCP 命令缺失都不会因为重启而自动解决。

`KillMode=control-group` 会在 stop/restart 时终止同 unit cgroup 内的 DSH 和 MCP 子进程；先发正常停止信号，30 秒后仍未退出的进程会被 systemd 强制清理。主动脱离 cgroup 的外部服务不在该清理保证内。本 unit 不是权限沙箱：DSH 与其工具仍拥有这个普通用户的文件/网络权限，不应以 root 启动，也不应给它无必要的 sudo 能力。

### 注销后继续运行 / 系统启动即运行：可选 linger

没有 linger 时，用户管理器通常随用户登录启动，并可能在最后一个会话退出后停止。仅 `enable` **不保证注销后继续或未登录即运行**；不同发行版策略可能有延迟。

如果确实需要，可由用户**显式**执行：

```bash
loginctl enable-linger "$USER"
loginctl show-user "$USER" -p Linger
# 还需显式启用服务，才会随用户管理器启动：
systemctl --user enable dsh-web.service

# 不再需要时，显式撤销：
loginctl disable-linger "$USER"
```

系统可能通过 polkit/管理员策略要求授权；这只涉及用户管理器生命周期，不是让 DSH 以 root 运行。脚本绝不代做此操作。关闭 linger 可能影响该用户的其他后台服务，请先确认。

## 5. 远程访问：SSH 隧道，不对外开放监听

在自己的客户端使用 SSH 已配置的目标别名，保持前台隧道：

```bash
ssh -N -L 3080:127.0.0.1:3080 your-ssh-alias
```

浏览器访问本机 127.0.0.1:3080，按远端 journal 中当前进程的认证 URL 使用认证信息。若本地 3080 已被占用，可把 `-L` 左侧端口改为其他本地端口，并相应替换 URL 的端口。**认证信息只留在自己的浏览器/终端，不放进 SSH 命令、仓库或问题报告。** 不把监听改成 `0.0.0.0`；当前核对版 DSH 本身也拒绝 wildcard bind。

journal 包含 DSH 原始 stdout/stderr，启动行可能带认证 URL，MCP/工具也可能输出敏感信息；只给可信人员访问日志，不要公开上传。`UMask=0077` 不会改变系统 journal 自身的 ACL/保留策略。轮换/清理日志应按发行版 journal 策略处理。

## 6. 前台 runner 与无 systemd 的 nohup 备选

未安装服务也能从仓库前台运行（正常普通用户，先安装 Node/DSH）：

```bash
bash linux/run.sh --no-config --workdir "$HOME/projects"
# 已安装：使用本机生成的运行时配置；仍在前台
bash "$HOME/.local/share/dsh-launcher/run.sh"
```

`--no-config` 若使用必须放第一个，表示不读取本地生成的运行时配置；可通过参数/环境覆盖 Node、入口、工作目录、端口。runner **最后使用 exec** 将自己替换为 Node，保留 PID，使 TERM/INT 直达 DSH、保留退出码，不增加阻挡信号的 shell。它不解析 systemd `environment` 文件；若自定义 DSH_HOME 或 MCP 环境，请在启动 runner 前显式 export，保持与自己的 profile 一致。不要同时启动 runner 与同端口的 systemd 服务。

没有 systemd 时可明确使用 `nohup`（从仓库根目录）：

```bash
umask 077
mkdir -p "$HOME/.local/state/dsh-launcher"
nohup bash linux/run.sh --no-config > "$HOME/.local/state/dsh-launcher/web.log" 2>&1 < /dev/null &
pid=$!
printf '%s\n' "$pid" > "$HOME/.local/state/dsh-launcher/web.pid"
```

停止前先读取自己的 PID 文件，使用 `ps -p "$pid" -o pid,args` 核对进程仍是自己的 DSH（PID 会复用），然后 `kill -TERM "$pid"`。**不要无核对地 kill 历史 PID，也不要宽泛 pkill node。** nohup 日志也可能含认证 URL，要保密。

nohup 只是忽略终端挂断信号并重定向输出：没有崩溃重启、启动限速、自启、journal、cgroup 子进程清理保证；也无法抵抗系统在用户退出时统一终止会话。需要可靠注销后常驻时应使用用户服务，并自行决定是否 linger。`tmux` 保留可重新连接的交互终端，适合人工查看/交互；它也不是服务管理器，不自动恢复崩溃或提供本 unit 的 MCP 清理策略。两者都不等同于“暂停进程”或系统休眠。

## 7. 卸载与升级

```bash
bash linux/uninstall.sh --dry-run
bash linux/uninstall.sh
# 若还要移除启动器自己的 environment/runtime 配置：
bash linux/uninstall.sh --purge
```

卸载明确 stop、disable 这个 `dsh-web.service`，删除列出的 unit/runner/辅助文件，再 daemon-reload；默认保留启动器配置，`--purge` 仅额外删启动器的两个配置文件。**不递归删除目录、不删 DSH profile/凭证、不卸载 npm 包、不清日志、不改 linger**。若用户管理器不可用则失败且不删文件，避免遗留无法管理的活动服务。脚本拒绝 symlink 目标。

升级 DSH/Node 应先手动停止服务，使用普通用户更新明确版本，重新运行安装器解析新路径，再手动启动并检查 journal。重装保留 environment、自启既有状态，不自动重启活动服务。若用户已有不同用途的同名 `dsh-web.service`，先迁移/备份它；本工具固定使用该 unit 名称，不做多实例管理。

## 8. Linux 自测 / CI 命令（不操作真实服务）

在普通 Linux CI 用户下安装测试依赖 `bash`、`shellcheck`、`systemd`（只用 `systemd-analyze`，不需要 PID 1 是 systemd），然后执行：

```bash
for script in linux/*.sh tests/linux/*.sh; do bash -n "$script"; done
shellcheck -x -P linux linux/*.sh tests/linux/*.sh
bash tests/linux/test.sh
```

测试在私有临时目录使用 fake Node 与 fake systemctl，验证默认不 start/enable、显式 --start、dry-run 无写入、绝对路径/端口拒绝、空格/百分号/美元符号路径、600 权限、环境配置保留、runner 的 argv/cwd/退出码、卸载边界。不会下载 DSH，不会连 SSH，不会启动真实服务或修改真实用户配置。

若存在 `systemd-analyze`，测试对生成 fixture 执行 `systemd-analyze --user verify`；若存在 ShellCheck，则执行静态检查。缺少二者会输出 SKIP，因此发布 CI 应**单独执行上面的 shellcheck 命令，确保不是跳过**。没有运行中的 system bus 的容器/WSL 可能输出 bus 警告，unit 校验本身仍可成功。mock 不是实际 DSH 启动、MCP 收尾、系统注销/linger 的端到端验证；这些需用户在自己的 Linux 环境显式验收。

参考：[systemd.service](<https://www.freedesktop.org/software/systemd/man/latest/systemd.service.html>)、[systemd.exec](<https://www.freedesktop.org/software/systemd/man/latest/systemd.exec.html>)、[systemd.kill](<https://www.freedesktop.org/software/systemd/man/latest/systemd.kill.html>)、[loginctl](<https://www.freedesktop.org/software/systemd/man/latest/loginctl.html>)、[Node 24 process](<https://nodejs.org/docs/latest-v24.x/api/process.html>)。DSH 的 `--profile web --host --port --no-open` 与认证 URL 行为按已安装 0.2.2-rc.5 的 CLI/Web 源码核对；不同版本升级时应重新检查 `dsh --profile web --help`。
