# Linux 后台运行：系统级与用户级两套方案

基础操作已统一在 [主使用说明](../readme.md)，按普通用户终端、root 终端和可选个人服务分开列出。本文只补充完整参数、配置位置和边界说明。

默认推荐**系统级服务**，适合虚拟机开发：一次管理员安装，日常使用 `sudo systemctl start dsh`。同时保留无需管理员安装的**用户级服务**。两套都让 DSH 以普通用户身份运行，不复制维护者的账号、MCP、密钥或 profile。

## 1. 两套模式有什么不同

| 项目 | 系统级（默认） | 用户级（`--user`） |
| --- | --- | --- |
| 安装入口 | `sudo bash linux/install.sh` | `bash linux/install.sh --user` |
| 独立入口 | `install-system.sh` | `install-user.sh` |
| 管理者 | 系统 systemd / PID 1 | 当前用户的 systemd 管理器 |
| 服务名 | `dsh.service`，命令可简写 `dsh` | `dsh-web.service`，命令可简写 `dsh-web` |
| DSH 身份 | `--run-as` 指定的普通用户，或有效的 `SUDO_USER`；显式 `--allow-root` 时可为 root | 当前普通用户 |
| 安装权限 | 需要管理员权限 | 不需要管理员权限 |
| 后台常驻 | 不依赖登录会话，无需 linger | 注销后是否常驻受用户管理器策略影响，通常需 linger |
| 自启目标 | `multi-user.target` | 用户管理器的 `default.target` |

**模式变化提醒：旧版本的 `install.sh` 默认是用户级，现在不带模式参数默认系统级。已有用户级安装请始终明确加 `--user`。** `--system` 与 `--user` 互斥，不会自动推断切换。

两套默认都监听 `127.0.0.1:3080`，不能在同一端口同时启动。安装器不会自动杀死/停止另一套服务，也不会自动修改 linger。

## 2. 共同前提：先完成自己的 DSH 配置

- Linux、Bash 4+、GNU coreutils。系统级需要 systemd、util-linux 的 `runuser` 和账号查询工具 `getent`；用户级还需要可用的用户管理器。
- Node.js 版本必须满足所装 DSH 包声明的 `engines.node`；DSH 不固定版本，以 npm 的 `latest` 标签或你显式安装的版本为准。最新版可能要求更新的 Node 24 LTS 或更高，安装前可在 npm 包页面或 `npm view @deepseek-ai/dsh@latest engines.node` 查看。
- 以普通用户安装并使用 Node/DSH，不要用 `sudo npm install` 作为获取 root 运行环境的捷径。
- 默认仅绑定 loopback，不提供公开监听参数；DSH 与工具可执行代码，不应以 root 运行或直接当作公共网站暴露。

在将来运行 DSH 的普通用户终端中：

```bash
node --version
npm install -g @deepseek-ai/dsh@latest
dsh --profile web --host 127.0.0.1 --port 3080 --no-open
```

使用前台启动输出的认证 URL 打开页面，配置自己的身份、模型、MCP 和权限。确认可用后 Ctrl+C 停止前台进程，再安装后台服务，避免端口冲突。日志中的认证 URL 可能带临时 token，不要截图公开或提交 Git。

脚本不会联网安装 Node/DSH，服务重启也不调用 npx。更换/删除 Node 版本或移动 DSH 安装后，要重新生成服务中的绝对路径。

## 3. 系统级：默认推荐

### 安装

在已经正常使用 Node/DSH 的普通用户终端，进入项目或 Linux 制品解压目录：

```bash
# 只检查、打印将生成的配置；不写文件、不调用 systemctl：
bash linux/install.sh --dry-run --run-as "$USER"
# sudo 会提供 SUDO_USER，服务仍以该普通用户运行：
sudo bash linux/install.sh
```

直接以 root 登录时，默认必须给出已存在的非 root 运行账号：

```bash
bash linux/install.sh --run-as developer
```

`developer` 是示例账号名，需要替换为目标机器上真实存在的普通用户。安装器不创建账号，默认拒绝运行用户为 root/UID 0。管理员只是安装和管理服务，不是 DSH 的实际运行身份。

只有显式接受整机 root 权限风险时才使用 `--allow-root`：

```bash
bash linux/install.sh --allow-root --run-as root \
  --workdir /root/workspace \
  --node /root/.local/share/fnm/node-versions/v24.24.0/installation/bin/node \
  --entry /root/.local/share/fnm/node-versions/v24.24.0/installation/lib/node_modules/@deepseek-ai/dsh/lib/bin.js
```

root 模式会生成 `User=root`、`HOME=/root` 的系统服务。DSH、MCP 和插件将拥有整台主机的 root 权限，禁止暴露到公网或不可信网络。未显式传入 `--allow-root` 时，`--run-as root` 仍然失败。

sudo 可能移除交互 shell 的 PATH，安装器也不会加载用户的 nvm/fnm shell rc。常见安装可以自动发现；自定义 prefix、多版本或未发现时，推荐在普通用户终端先展开路径，再传给 sudo：

```bash
sudo bash linux/install.sh --run-as "$USER" \
  --node "$(command -v node)" \
  --entry "$(npm root -g)/@deepseek-ai/dsh/lib/bin.js"
```

Node/DSH 入口的运行校验以目标运行账号执行。普通账号模式要求目标用户能读取/执行这些文件、读取安装器目录中的辅助脚本，并能进入工作目录；不要从该用户无法读取的 root 私有目录执行安装。root 模式需显式传入 `--allow-root`，并使用 root 可访问的运行时。需要额外工作目录时，先创建目录，然后传入：

```bash
sudo bash linux/install.sh --run-as "$USER" \
  --node "$(command -v node)" \
  --entry "$(npm root -g)/@deepseek-ai/dsh/lib/bin.js" \
  --workdir "$HOME/projects" --port 3080
```

默认安装只写配置并 `daemon-reload`，**不启动、不 enable、不操作 linger、不重启已有活动服务**。可明确追加 `--start` 或 `--enable`，或在安装后自行使用 systemctl。

### 日常管理：短命令

```bash
sudo systemctl start dsh
systemctl status dsh
sudo journalctl -u dsh -f
sudo systemctl stop dsh
sudo systemctl restart dsh

# 开机自启；enable 本身不会立即启动：
sudo systemctl enable dsh
# 明确同时开启自启和立即启动：
sudo systemctl enable --now dsh
# 取消自启，但不停止当前进程：
sudo systemctl disable dsh
```

root 终端可以省略 sudo；普通用户是否可不加 sudo 管理系统服务取决于本机 polkit 策略，脚本不会偷偷配置免密授权。查看状态通常不需要 sudo，读系统日志可能需要管理员或 journal 组权限。

这是系统服务，**不需要 `loginctl enable-linger`**。退出 SSH/用户注销不会因为用户管理器退出而停止它。开机自启仍要求 Node、DSH、工作目录和用户 HOME 届时可访问；加密/延迟挂载的 home 要另行处理挂载依赖。

### 系统配置位置与权限

| 位置 | 用途 |
| --- | --- |
| `/etc/systemd/system/dsh.service` | root 管理的系统 unit，包含普通用户 `User=`，默认 644 |
| `/etc/dsh-launcher/dsh.env` | root 管理、仅管理员可读的环境配置，默认 600；重装保留 |
| 目标用户 HOME 下的 DSH 数据 | 原用户自己的 profile/模型/MCP 配置，不复制到 root HOME |

systemd 系统管理器读取环境文件后，再以普通用户身份执行服务；目标用户不需要读取 root 的环境文件。该文件是 systemd `NAME=value` 格式，**不是 shell 脚本**：不要写 export、`$(...)`，不要指望 `$HOME` 自动展开。自定义 `DSH_HOME` 应写真实绝对路径，并与前台配置时一致；不要把真实密钥或生成配置提交到仓库。

服务设置目标用户的 HOME 和受控 PATH，仅包含所选 Node 目录和常规系统工具目录。MCP 若依赖其他工具，请明确配置可信路径；不默认复制安装终端的全部环境变量。更换 `--run-as` 用户不等于迁移 profile，请管理员核对既有环境文件，不要误用旧用户的数据。

root 安装器拒绝 symlink 目标及不安全目录链，不覆盖不属于本工具的同名 unit。`--root`/`--destdir` 和显式 mock systemctl 是隔离测试/打包用途，不是普通安装所需参数；staging 不应操作真实系统服务。

### 卸载系统级

```bash
sudo bash linux/uninstall.sh --dry-run
sudo bash linux/uninstall.sh
# 还要删除启动器自己的系统环境文件时：
sudo bash linux/uninstall.sh --purge
```

只停止、disable 本工具管理的系统 `dsh.service` 并删除明确列出的 launcher 文件。默认保留环境配置；`--purge` 也不删除用户 DSH profile、模型密钥、npm 安装或日志，不影响用户级服务，不更改 linger。

## 4. 用户级：没有管理员安装权限时

明确选择 `--user`，不要 sudo：

```bash
bash linux/install.sh --user --dry-run
bash linux/install.sh --user
systemctl --user start dsh-web
systemctl --user status dsh-web
journalctl --user -u dsh-web -f
systemctl --user stop dsh-web
```

仍支持 `--node`、`--entry`、`--workdir`、`--port`、`--start`。默认安装只 daemon-reload，不 start/enable。目录遵循 XDG，默认如下：

| 位置 | 用途 |
| --- | --- |
| `~/.config/systemd/user/dsh-web.service` | 用户 unit，600 |
| `~/.config/dsh-launcher/environment` | systemd 环境配置，600；重装保留 |
| `~/.config/dsh-launcher/runtime.sh` | 前台 runner 的本机配置，600 |
| `~/.local/share/dsh-launcher/` | 前台 runner 和辅助脚本，700 |

用户管理器必须可连接；若 `systemctl --user show-environment` 失败，先正常登录该用户或使用系统级方案，不能通过随意加 sudo 修复用户总线。

可选自启及注销后常驻：

```bash
systemctl --user enable dsh-web
# 仅当明确需要注销后仍运行，显式开启：
loginctl enable-linger "$USER"
loginctl show-user "$USER" -p Linger
# 撤销时可能影响该用户其他服务，请先确认：
loginctl disable-linger "$USER"
```

仅 enable 不保证注销后继续或未登录即运行；linger 可能需要系统策略授权，脚本不会自动操作。

卸载只操作用户级服务：

```bash
bash linux/uninstall.sh --user --dry-run
bash linux/uninstall.sh --user
bash linux/uninstall.sh --user --purge
```

## 5. 从旧用户级切换到系统级

两套服务可以安装共存，但同一端口只能运行一个。以原普通用户操作：

```bash
systemctl --user stop dsh-web
# 不再希望原用户服务登录自启时，再明确 disable：
systemctl --user disable dsh-web
sudo bash linux/install.sh --run-as "$USER" \
  --node "$(command -v node)" \
  --entry "$(npm root -g)/@deepseek-ai/dsh/lib/bin.js"
sudo systemctl start dsh
```

继续使用同一个普通用户即可使用其原有 HOME/profile。旧配置不会被自动删掉；不要同时开启两套相同端口的服务。不自动关闭 linger，因为它可能服务于该用户的其他程序。

## 6. 更新 DSH 到最新版

Linux 服务运行的是 Node 和 DSH 的绝对路径。先用实际运行服务的普通账号升级：

```bash
npm install -g @deepseek-ai/dsh@latest
node --version
npm view @deepseek-ai/dsh@latest version engines.node
```

启动器安装脚本和服务模板本身不固定 DSH 版本，但 systemd unit 记录的是绝对路径。Node 不变且全局 DSH 原地更新时，通常只需重启服务；如果升级 Node、更换 fnm/nvm 版本或 DSH 入口路径变化，必须重新执行对应模式的安装步骤，再启动服务：

```bash
# 系统级，Node 和入口路径未变化：
sudo systemctl restart dsh

# 系统级，升级 Node 或入口路径变化（在服务运行账号已登录的普通终端）：
sudo systemctl stop dsh
sudo bash linux/install.sh --run-as "$USER"
sudo systemctl start dsh

# 用户级（Node 和入口路径未变化）：
systemctl --user restart dsh-web
# 用户级，升级 Node 或入口路径变化：
systemctl --user stop dsh-web
bash linux/install.sh --user
systemctl --user start dsh-web
```

root 登录终端请把 `--run-as "$USER"` 换成实际普通账号名（例如 `--run-as developer`）；不要用 `sudo npm install` 给 root 安装。若升级 Node 后需要明确指定新路径，可传 `--node` 和 `--entry`（参见上文“找不到运行时”示例）。

如果最新安装的 DSH 因 Node 版本不满足 `engines.node` 而无法启动，请先升级该普通用户的 Node（例如通过 fnm/nvm 安装较新的 Node 24 LTS 或更新版本）。安装器不会替你自动升级 Node，也不会在不兼容时伪装成功。更新模型/工具安装不会自动迁移或删除个人 profile；profile 仍位于该运行账号自己的 DSH 数据目录。

## 7. 两套共有的运行行为

- 仅监听 `127.0.0.1`，固定 web profile，不能通过 installer 参数改成公网监听。
- `Restart=on-failure`，延迟 10 秒，300 秒内限制 5 次启动；错误不会无限快速重试。
- 停止时 `KillMode=control-group` 清理同 unit cgroup 的 DSH/MCP，超时后强制结束；主动逃离 cgroup 的外部服务不在此保证内。
- 普通用户身份不等于权限沙箱，DSH/工具仍拥有该用户的文件、网络及其已有授权。不要给代理不必要的 sudo 能力。
- journal 可能含认证 URL。`journalctl -f` 用 Ctrl+C 退出只停止看日志，`systemctl status` 用 q 退出不停止服务；不要公开完整日志。

远程使用 SSH 隧道而不是开放公网端口：

```bash
ssh -N -L 3080:127.0.0.1:3080 your-ssh-alias
```

## 8. 无 systemd 的临时后台运行

普通用户可用前台 runner 或 nohup：

```bash
bash linux/run.sh --no-config --workdir "$HOME/projects"
# 无 systemd 时：
umask 077
mkdir -p "$HOME/.local/state/dsh-launcher"
nohup bash linux/run.sh --no-config > "$HOME/.local/state/dsh-launcher/web.log" 2>&1 < /dev/null &
printf '%s\n' "$!" > "$HOME/.local/state/dsh-launcher/web.pid"
```

runner 最后 exec 为 Node，传递信号及退出码，不解析 systemd 环境文件。停止前核对 PID 对应进程；不要直接信任过期 PID 或宽泛 pkill node。nohup/tmux 不提供服务管理器的失败恢复、自启和 cgroup 清理，也不保证发行版不会在注销时统一终止会话。

参考：[systemd.service](https://www.freedesktop.org/software/systemd/man/latest/systemd.service.html)、[systemd.exec](https://www.freedesktop.org/software/systemd/man/latest/systemd.exec.html)、[systemd.kill](https://www.freedesktop.org/software/systemd/man/latest/systemd.kill.html)、[loginctl](https://www.freedesktop.org/software/systemd/man/latest/loginctl.html)。
