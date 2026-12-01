# DSH Launcher

[![Build and verify](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml/badge.svg)](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml)

DeepSeek Harness Web 的社区启动辅助工具：Windows 提供轻量桌面/托盘界面，Linux 提供普通用户的 systemd 后台服务方案。**不附带维护者的账号、API Key、MCP 连接、个人 profile 或 Node/npm 缓存，也不是 DeepSeek 官方发行版。**

## 下载与系统要求

在 [GitHub Actions](https://github.com/chansanya/dsh-launcher/actions/workflows/build.yml) 中打开成功的构建，从页面底部 Artifacts 下载：

- `dsh-launcher-windows`：含 Windows EXE、说明及 SHA-256 校验文件。下载后解压；Windows 不运行压缩包中的 EXE。
- `dsh-launcher-linux`：含 Bash 脚本、systemd 用户服务模板及使用说明，不是 Windows EXE。

Actions 制品保留 30 天，下载可能需要登录 GitHub。每次推送 main、提交 PR 或手动运行工作流都会构建。**源码仓库不提交 EXE，制品来自干净的 GitHub runner。**

| 平台 | 要求 |
| --- | --- |
| Windows | Windows 10/11 x64、.NET Framework 4.8 或兼容的 4.8.1、Node.js 至少 24.9.0 |
| Linux | Bash 4+、GNU coreutils、Node.js 至少 24.9.0；服务模式需要 systemd 用户管理器 |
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

## Linux：后台挂起和服务

推荐使用 `systemd --user`。它负责后台运行、失败重启、journal 日志以及停止时同一 cgroup 的 MCP 子进程清理，不需要让 DSH 以 root 运行。

先完成自己的 DSH 前台配置，确认可用后退出前台进程，再从源码或 Linux 制品目录执行：

```bash
bash linux/install.sh --dry-run
bash linux/install.sh
systemctl --user start dsh-web.service
systemctl --user status dsh-web.service
journalctl --user -u dsh-web.service -f
```

安装脚本默认**不启动、不 enable、不打开 linger**。需要未来用户管理器启动时自启，再显式执行：

```bash
systemctl --user enable dsh-web.service
# 若希望注销后仍运行、未登录也运行，明确选择启用 linger：
loginctl enable-linger "$USER"
```

只有 `enable` 不保证注销后继续运行；是否需要管理员授权由发行版策略决定。远程访问优先使用 SSH 隧道，不改公网监听：

```bash
ssh -N -L 3080:127.0.0.1:3080 your-ssh-alias
```

完整安装、升级、停止/卸载、权限、无 systemd 的 nohup 备选及限制见 **[Linux 使用方案](docs/linux.md)**。用户必须自己安装并配置 DSH，仓库不携带个人 MCP、模型或 SSH 配置。

## 源码构建和验证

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
```

Windows CI 运行沙盒发现/进程归属回归，并在干净 runner 安装 Node/DSH 后验证真实安装路径发现；Linux CI 运行语法、ShellCheck、生成 unit 的离线解析以及 mock 生命周期测试。mock/offline 检查不等于已经对每个发行版做过真实登录/注销、MCP 收尾或长时间服务验收。

安全及发布边界见 [SECURITY.md](SECURITY.md)；图标和上游依赖权利说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
