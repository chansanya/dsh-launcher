# DSH Launcher

[![Build and verify](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml/badge.svg)](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml)

DeepSeek Harness Web 的社区启动辅助工具：Windows 提供轻量桌面/托盘界面，Linux 提供系统级（默认推荐）和用户级两套 systemd 后台服务方案。**不附带维护者的账号、API Key、MCP 连接、个人 profile 或 Node/npm 缓存，也不是 DeepSeek 官方发行版。**

**第一次使用先看 [快速上手](QUICKSTART.md)**：Windows 双击使用；Linux 默认系统级。文档把普通账号、root 终端和可选 `--user` 三种情况分开说明。

## 下载与系统要求

正式版本请到 **[GitHub Releases](https://github.com/chansanya/dsh-launcher/releases/latest)** 下载，不需要自己编译：

- `dsh-launcher-windows.zip`：Windows EXE、README、快速上手及安全说明。先解压，再运行 EXE。
- `dsh-launcher-linux.tar.gz`：Bash 脚本、两套 systemd 服务模板和使用说明，不是 Windows EXE。
- `SHA256SUMS-windows.txt` / `SHA256SUMS-linux.txt`：对应归档的 SHA-256 校验值。

发布包直接来自该版本的成功 CI 构建，不包含个人运行环境。Release 附件不受 Actions 的 30 天制品保留期限限制。开发测试版仍可在 [GitHub Actions](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml) 成功构建的 Artifacts 中下载，可能需要登录 GitHub。

推送 main、发布版本标签、提交 PR 或手动运行工作流都会构建。**源码仓库不提交 EXE。** 更新记录见 [CHANGELOG.md](CHANGELOG.md)。

| 平台 | 要求 |
| --- | --- |
| Windows | Windows 10/11 x64、.NET Framework 4.8 或兼容的 4.8.1、Node.js 至少 24.9.0 |
| Linux | Bash 4+、GNU coreutils、Node.js 至少 24.9.0；系统级需要 systemd 和管理员安装权限，用户级需要用户管理器 |
| DSH | 当前核对和 CI 安装验证版本为 `@deepseek-ai/dsh@0.2.2-rc.5` |

Node 版本要求来自该 DSH 包的 `engines.node`，不是仅安装启动器就会附带 Node。建议使用受支持的 Node 24 LTS 更新版本。先在正常终端确认：

```text
node --version
npm install -g @deepseek-ai/dsh@0.2.2-rc.5
```

安装 DSH 可能下载依赖并执行上游安装脚本；请从可信 npm 源获取。启动器和 Linux 服务重启本身不会运行 npm/npx 安装。

## Windows 使用

1. 安装上述 Node 和 DSH，解压 Windows 制品，双击 `dsh-launcher.exe`。不需要管理员权限。
2. 选择服务端口（默认 3080），点击“启动服务”。进程存活期间持续等待就绪，不把慢启动当失败；首次启动由用户自行配置自己的 DSH 身份、模型和工具。
3. 就绪后点击“打开浏览器”或“复制地址”。访问地址包含凭证，不要公开分享日志或带 token 的截图。
4. 启动中/运行中隐藏启动按钮；停止后恢复。日志依接收顺序向下追加，默认跟随底部；上翻或选择文字时保持阅读位置。支持深色滚动条和“清空日志”（仅清空显示，不删磁盘记录/访问凭证）。
5. 最小化或点击窗口关闭按钮会收起到系统托盘。双击图标恢复，右键可显示/退出。**要保持会话，请收起到托盘而不要退出启动器**：退出不会主动执行停止逻辑，但重定向的进程输出管道会关闭，不能承诺关联服务继续可用。
6. 停止按钮只授权当前启动器实例自己创建并保留句柄的进程。重新打开的启动器、外部终端或其他管理器启动的服务可以查看地址/日志，但不能仅凭端口/PID 获得停止授权；请回到原启动器或服务管理器停止。

DSH 仅监听 `127.0.0.1`。默认工作目录为当前用户主目录，不会把下载 ZIP 或源码目录默认为代理工作区。日志/PID 位于当前用户 `.dsh` 下的 `dsh-web*` 文件；这些文件可能包含访问凭证，请保密。`DSH_HOME` 由 DSH 自身继承和解释；它不改变本启动器的日志位置。

### 自动发现与可选覆盖

自动发现只检查已安装文件：运行时 Node 提示、PATH、常见 fnm/nvm 目录及常规 Node 安装目录；会检查版本并跳过旧 Node。DSH 支持全局 npm 安装、可选用户 runtime、明确指定的安装路径，以及当前用户默认或 `npm_config_cache` 指定的 npx 缓存。**不依赖本项目作者的用户名、绝对路径或缓存哈希。**

| 可选环境变量 | 用途 |
| --- | --- |
| `DSH_LAUNCHER_NODE` | 指定现有 `node.exe` 的绝对路径，版本不足时明确报错，不静默替换 |
| `DSH_LAUNCHER_DSH_BIN` | 指定 DSH 的 JavaScript 入口绝对路径，如包内 `lib/bin.js`，不是 `dsh.cmd` |
| `DSH_LAUNCHER_RUNTIME` | 指定已有 npm prefix 或 DSH 包目录 |
| `DSH_LAUNCHER_WORKDIR` | 指定已存在的工作目录绝对路径 |
| `npm_config_prefix` / `npm_config_cache` | 自定义全局 npm prefix / 缓存查找位置 |

例如在已切换到正确 Node 版本的 PowerShell 中：

```powershell
$env:DSH_LAUNCHER_NODE = (Get-Command node.exe).Source
$env:DSH_LAUNCHER_DSH_BIN = Join-Path (npm root -g) '@deepseek-ai\dsh\lib\bin.js'
$env:DSH_LAUNCHER_WORKDIR = $HOME
.\dsh-launcher.exe
```

也可预装到当前用户的独立 runtime：

```powershell
npm install --prefix "$HOME\.dsh\runtime" @deepseek-ai/dsh@0.2.2-rc.5
```

这些只是当前进程的可选设置，不会被写进仓库。通用 npm/npx 缓存递归清理已禁用：无法可靠证明所有 MCP/缓存未被使用，宁可保留，不以节省空间冒险删除运行依赖或知识图谱。

## Linux：两套后台服务，默认推荐系统级

`--user` 只是“选择当前账号自己的服务”的开关，不是填写用户名。你用系统级时不加它；`--run-as developer` 才是在系统级安装时指定实际运行账号。系统级仍不允许 DSH 以 root 身份运行。详细按步骤操作见 [快速上手](QUICKSTART.md)。

| 模式 | 系统级（默认，推荐虚拟机开发） | 用户级（可选） |
| --- | --- | --- |
| 安装 | `sudo bash linux/install.sh` | `bash linux/install.sh --user` |
| 服务名 | `dsh.service` | `dsh-web.service` |
| 管理命令 | `sudo systemctl start dsh` | `systemctl --user start dsh-web` |
| DSH 进程身份 | 指定的普通用户，绝不以 root 运行 | 当前普通用户 |
| 注销后继续运行 | 不依赖用户会话，无需 linger | 通常需另行开启 linger |

**兼容性注意：此前默认安装的是用户级；现在不带模式参数默认系统级。已有用户级安装请明确加 `--user`。** 两套默认都使用 3080，不能同时启动；脚本不会偷偷停止另一个模式。

### 系统级：你常用的短命令

先以普通用户安装 Node/DSH、完成自己的前台配置，然后退出前台进程。在该普通用户终端进入项目目录：

```bash
# 可先只预览，不写配置、不启动：
bash linux/install.sh --dry-run --run-as "$USER"
# 通过 sudo 安装，默认使用 SUDO_USER 作为实际运行用户：
sudo bash linux/install.sh
# root 直接登录时必须显式指定已存在的非 root 账号：
# bash linux/install.sh --run-as developer

sudo systemctl start dsh
systemctl status dsh
sudo journalctl -u dsh -f
sudo systemctl stop dsh
sudo systemctl restart dsh
# 需要开机自启时显式执行；不需要 linger：
sudo systemctl enable dsh
```

安装默认只生成配置并 `daemon-reload`，不自动启动、自启或修改 linger。系统级安装需要管理员权限，但 unit 的 `User=` 指定普通用户，使用该用户的 HOME 和自己的 DSH 数据；不加载其 shell rc，也不以 root 执行该用户的 Node。

sudo 环境或自定义 npm prefix 无法自动发现运行时，可在普通用户终端展开路径后传入（只需安装时指定一次）：

```bash
sudo bash linux/install.sh --run-as "$USER" \
  --node "$(command -v node)" \
  --entry "$(npm root -g)/@deepseek-ai/dsh/lib/bin.js"
```

### 用户级：不需要管理员安装

```bash
bash linux/install.sh --user --dry-run
bash linux/install.sh --user
systemctl --user start dsh-web
systemctl --user status dsh-web
journalctl --user -u dsh-web -f
# 可选登录自启：
systemctl --user enable dsh-web
# 若还要注销后继续运行，再明确选择：
loginctl enable-linger "$USER"
```

切换模式前，先用原模式的管理命令停止旧服务；若不再需要原模式自启，再显式 disable。两套都只监听 `127.0.0.1`，远程访问用 SSH 隧道，不改公网监听：

```bash
ssh -N -L 3080:127.0.0.1:3080 your-ssh-alias
```

完整配置位置、参数、停止/卸载、权限、升级和无 systemd 的 nohup 备选见 **[Linux 使用方案](docs/linux.md)**。用户自行安装并配置 DSH；仓库不携带个人账号、MCP、模型或 SSH 配置。

## 源码构建和验证

本节仅供克隆源码仓库的开发者使用。下载 Release 的用户无需编译，按包内快速上手运行即可。

Windows 在源码目录双击 `build.cmd`，默认生成 `dsh-launcher.exe`，或执行：

```powershell
.\build.cmd
# 默认 EXE 被占用时，可显式改输出名，不会自动杀进程：
.\build.cmd dsh-launcher-new.exe
# CI/终端无需等待按键：
.\build.cmd /nopause
```

编译用系统 .NET Framework C# 5 编译器，图标在编译时嵌入。运行 EXE 不需要另外携带 ICO。源码验证：

```powershell
.\scripts\check-release.ps1
.\scripts\test-windows.ps1
```

Linux 的隔离测试不安装真实服务、不连接 SSH、不启动真实 DSH：

```bash
shellcheck -x -P linux linux/*.sh tests/linux/*.sh
bash tests/linux/test.sh
# 只在私有 staging 根使用 mock 的系统级测试：
sudo bash tests/linux/test-system.sh
```

Windows CI 运行沙盒发现/进程归属回归，并在干净 runner 安装 Node/DSH 后验证真实安装路径发现；Linux CI 运行语法、ShellCheck、生成 unit 的离线解析以及 mock 生命周期测试。mock/offline 检查不等于已经对每个发行版做过真实登录/注销、MCP 收尾或长时间服务验收。

安全及发布边界见 [SECURITY.md](SECURITY.md)；图标和上游依赖权利说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
