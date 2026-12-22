# DSH Launcher

[![Build and verify](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml/badge.svg)](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml)

DeepSeek Harness Web 的社区启动工具：Windows 桌面/托盘启动器，Linux 系统级（默认）和用户级两套后台服务。**不附带账号、API Key、个人 profile、MCP 连接或 npm 缓存，不是 DeepSeek 官方发行版。** 使用方式统一在本页；Linux 进阶配置见 [Linux 详细说明](docs/linux.md)。

## 下载与准备

- [正式发布版](https://github.com/chansanya/dsh-launcher/releases/latest)：Windows 下载 `dsh-launcher-windows.zip`，Linux 下载 `dsh-launcher-linux.tar.gz`，先解压再使用。
- [最新 CI 构建](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml)：打开最新成功记录，在 Artifacts 下载；可能需要登录 GitHub，保留 30 天。**v0.2.0 起请优先使用正式发布版；旧版 v0.1.0 附件不覆盖。**
- `SHA256SUMS-*.txt` 用于核对对应压缩包。GitHub 自动提供的 Source code 是源码，不是 Windows EXE。

| 平台 | 前提 |
| --- | --- |
| Windows | Windows 10/11 x64、.NET Framework 4.8 或兼容的 4.8.1 |
| Linux | Bash 4+、GNU coreutils；服务模式需要 systemd，系统级安装还需管理员权限 |
| 共同依赖 | Node.js（版本须满足所装 DSH 包声明的 `engines.node`）；DSH 版本不固定，以 npm 包的 `latest` 标签为准 |

先安装 Node.js（最新版 DSH 可能要求较新的 Node 24 LTS 或更高），在将来实际运行 DSH 的普通用户终端执行：

```text
node --version
npm install -g @deepseek-ai/dsh@latest
```

启动器不捆绑 Node/DSH，也不会在每次启动时自动联网。**DSH 版本不固定**：Windows 启动器可点击“更新 DSH”查询 npm `@latest` 并更新；若最新版声明更高的 `engines.node` 且本机没有兼容 Node，会通过本机 `fnm` 安装并选用兼容的 Node 版本（不改你的 fnm 默认设置或系统 Node）；若找不到 fnm 会明确提示。Linux 见下方更新步骤。上游包安装可能下载依赖、执行安装脚本，请使用可信源。Linux 不要用 `sudo npm install` 准备 root 的代理环境。

## Windows：解压后双击

1. 双击 `dsh-launcher.exe`，不需要管理员权限。
2. 默认端口 3080，点击“启动服务”，等待右上角显示运行中，再点“打开浏览器”。首次使用需自行配置 DSH 身份、模型和工具。
3. 启动中/运行中隐藏启动按钮；慢启动会持续等待，不把固定等待时长当作失败。
4. 最小化或点击关闭按钮会收起到托盘；双击鲸鱼或右键“显示启动器”恢复。**保持会话时请收起到托盘，不要退出启动器**：退出虽不主动停止 DSH，但会关闭重定向输出管道，不能保证关联进程继续可用。
5. 日志向下追加；底部自动跟随，上翻或选中文字时保留位置。“清空日志”只清当前显示，不删磁盘历史或访问凭证。
6. 正常“停止服务”仍只自动授权当前实例自己启动并保留句柄的进程。若端口由旧启动器/外部 DSH 占用，点击停止后会显示端口监听进程名和 PID；确认“强制停止”后会结束该进程并再次检查端口，默认选择为“否”。强制停止可能中断正在进行的对话或任务，请确认目标后再操作。
7. 窗口底部“更新 DSH”会查询 npm 的 `latest` 标签，校验最新版声明的 `engines.node`，并安装到当前用户的独立版本目录（`%LOCALAPPDATA%\dsh-launcher\versions\<版本>`）。如果已安装 Node 都不满足要求，启动器会调用本机 `fnm install <兼容主版本>`（例如当前范围会执行 `fnm install 24`），再从 fnm 已安装版本中选择兼容 Node 来安装最新 DSH；不会替换你的 fnm 默认版本、系统 Node 或 PATH。可以在服务运行时更新（写入独立目录，不打断当前服务）；更新完成后手动停止并重新启动服务才会使用新版。不删除个人 profile、账号、MCP 配置或旧缓存。fnm 不可用、下载或安装失败时保留原 DSH/Node 并给出原因。若显式设置了不兼容的 `DSH_LAUNCHER_NODE`，会提示你升级该 Node 或取消覆盖，不会绕开你的固定设置。

默认工作目录为当前用户主目录，日志/PID 位于该用户 `.dsh` 下的 `dsh-web*` 文件。DSH 继承的 `DSH_HOME` 不改变启动器日志位置。

“清理缓存”要求先停止服务，清理范围包括旧/废弃的 npx 缓存、旧版本 DSH 的 npx 缓存、启动器管理的旧 runtime 版本，以及未完成的更新暂存目录。当前/最新 DSH、MCP 相关包（如 `@modelcontextprotocol/*`、名称含 `mcp`、server-memory、server-github、context7-mcp 等）、个人 profile、账号、日志和共享 npm `_cacache` 均保留；无法确认包名的目录、符号链接或重解析点跳过。删除前会列出项目、大小并请求确认。

自动发现当前用户已安装的 Node、fnm/nvm、启动器管理的兼容 Node、全局 npm DSH 和缓存，不依赖作者的用户名/路径。可选环境变量：

| 变量 | 用途 |
| --- | --- |
| `DSH_LAUNCHER_NODE` | 已安装且满足版本要求的 `node.exe` 绝对路径 |
| `DSH_LAUNCHER_DSH_BIN` | DSH JavaScript 入口绝对路径，如 `lib/bin.js`，不是 `dsh.cmd` |
| `DSH_LAUNCHER_RUNTIME` | 已安装 npm prefix 或 DSH 包目录 |
| `DSH_LAUNCHER_WORKDIR` | 已存在的工作目录绝对路径 |
| `DSH_LAUNCHER_NPM_CLI` | 自定义 `npm-cli.js` 绝对路径（更新 DSH 时使用；默认取所选 Node 自带的 npm） |
| `DSH_LAUNCHER_FNM` | fnm 不在 PATH 时，指定 `fnm.exe` 的绝对路径 |
| `npm_config_prefix` / `npm_config_cache` | 自定义全局安装/缓存查找位置 |

自动发现会优先使用启动器管理的版本目录，否则从已安装的全局 npm、用户 runtime、`DSH_INSTALL_DIR` 和 npx 缓存中选择语义版本最新的完整包；不会固定某一个版本或缓存哈希。`DSH_LAUNCHER_DSH_BIN` / `DSH_LAUNCHER_RUNTIME` 显式覆盖保持最高优先级，“更新 DSH”不会擅自替换它们。

## Linux：默认系统级，你常用的短命令

先在实际运行 DSH 的普通账号下安装 Node/DSH。在解压目录（包含 `linux` 文件夹）执行：

```bash
sudo bash linux/install.sh
sudo systemctl start dsh
systemctl status dsh
sudo journalctl -u dsh -f
```

安装默认只写配置并 daemon-reload，不自动 start/enable，也不改 linger。首次运行在浏览器完成自己的 DSH 配置。`status` 按 q 退出；`journalctl -f` 按 Ctrl+C 只是停止看日志，不停止服务。

日常管理：

```bash
sudo systemctl stop dsh            # 停止
sudo systemctl restart dsh         # 重启
sudo systemctl enable dsh          # 开机自启，不立即启动
sudo systemctl enable --now dsh    # 开机自启并立即启动
```

系统级由系统管理，不依赖用户登录，不需要 linger。默认仍以普通账号运行并拒绝 root/UID 0；只有显式传入 `--allow-root` 才允许 root 模式。

### 直接以 root 登录虚拟机

先有一个已安装 Node/DSH 的普通账号，再明确指定：

```bash
bash linux/install.sh --run-as developer
systemctl start dsh
```

把 `developer` 换成真实已有账号。root 终端的 `$USER` 通常是 root，不要在这里用 `--run-as "$USER"`。脚本目录与运行时必须让目标账号可读/可执行，不要从仅 root 可访问的私有目录安装。root 管理命令可以省略 sudo。

### 显式 root 模式（高风险）

默认安装仍然拒绝 root。只有明确接受 DSH、MCP 和插件拥有整台主机 root 权限时，才使用：

```bash
bash linux/install.sh --allow-root --run-as root \
  --workdir /root/workspace \
  --node /root/.local/share/fnm/node-versions/v24.24.0/installation/bin/node \
  --entry /root/.local/share/fnm/node-versions/v24.24.0/installation/lib/node_modules/@deepseek-ai/dsh/lib/bin.js
```

root 模式生成的 `dsh.service` 使用 `User=root`，并以 `HOME=/root` 运行。它没有权限隔离，禁止将这样的 DSH 暴露到公网或不可信网络。未带 `--allow-root` 时，`--run-as root` 仍会被拒绝。

### sudo 环境找不到运行时

回到已配置好运行时的普通用户终端，先展开路径再传给 sudo：

```bash
sudo bash linux/install.sh --run-as "$USER" \
  --node "$(command -v node)" \
  --entry "$(npm root -g)/@deepseek-ai/dsh/lib/bin.js"
```

### 可选用户级：`--user` 不是用户名

`--user` 是“选择当前账号自己的服务”的开关；默认系统级不要加它。`--run-as developer` 才是系统级安装时指定运行账号。只有不想用管理员安装时才选下面这套，且不要 sudo：

```bash
bash linux/install.sh --user
systemctl --user start dsh-web
systemctl --user status dsh-web
journalctl --user -u dsh-web -f
```

用户级注销后常驻通常还需要显式配置 linger，详见 Linux 文档。**两套默认都用 3080，不能同时启动；切换前手动停止旧模式。** 此前安装的用户级服务继续使用 `--user` 管理。

### Linux 更新 DSH 到最新版

Linux 没有 Windows 桌面“更新 DSH”按钮，按服务实际运行账号执行 npm 更新，再重启或重新注册服务：

```bash
# 在服务运行账号下；不要 sudo npm
npm install -g @deepseek-ai/dsh@latest
sudo systemctl restart dsh       # 仅当 Node 和 DSH 入口路径未变化时
# 若升级了 Node 或入口路径变化，重新生成 unit 后再重启：
sudo bash linux/install.sh --run-as "$USER"
sudo systemctl restart dsh
```

用户级把 `dsh` 换成 `dsh-web` 并使用 `systemctl --user`。启动前确认当前 Node 满足所装 DSH 的 `engines.node`。更新只替换 npm 安装和启动器路径，不改个人 profile。

### 卸载与远程访问

```bash
# 系统级（默认）：
sudo bash linux/uninstall.sh
# 用户级：
bash linux/uninstall.sh --user
```

默认保留启动器环境配置；明确追加 `--purge` 才额外删除这些配置，不删除 DSH 账号、profile、npm 包或日志。只监听 `127.0.0.1`，远程访问优先 SSH 隧道：

```bash
ssh -N -L 3080:127.0.0.1:3080 your-ssh-alias
```

## 从源码构建

本节仅供克隆源码仓库的开发者使用，Release 用户无需编译。

```powershell
.\build.cmd                         # 默认生成 dsh-launcher.exe
.\build.cmd dsh-launcher-new.exe    # 目标被占用时显式改名，不会杀进程
.\build.cmd /nopause                # 不等待按键
.\scripts\check-release.ps1
```

[更新记录](CHANGELOG.md) · [安全说明](SECURITY.md) · [图标及上游权利说明](THIRD_PARTY_NOTICES.md)

日志中的访问地址可能含 token，请勿公开粘贴；仓库不提交 EXE、日志、账号或个人配置。
