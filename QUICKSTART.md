# 快速上手

**只想用起来，按这一页操作即可。Linux 默认选系统级，不需要加 `--user`。**

## 1. 下载哪个文件

打开 [正式发布页](https://github.com/chansanya/dsh-launcher/releases/latest)：

- Windows 下载 `dsh-launcher-windows.zip`，解压后使用。
- Linux 下载 `dsh-launcher-linux.tar.gz`，解压后进入含 `linux` 目录的位置。
- `SHA256SUMS-*.txt` 用来核对下载文件的 SHA-256。
- 页面自动提供的 Source code 是源码，不是已编译的 Windows 程序。

本工具不附带 Node、DSH、账号、模型密钥或 MCP 配置。

## 2. 先安装 Node 和 DSH

先安装 **Node.js 24 LTS（至少 24.9.0）**，在将来实际运行 DSH 的普通用户终端执行：

```text
node --version
npm install -g @deepseek-ai/dsh@0.2.2-rc.5
```

这是已验证的 DSH 版本，与启动器自身版本无关。首次打开 DSH 后需自行配置账号、模型和工具。Linux 不要用 `sudo npm install` 去准备 root 的代理环境。

## 3. Windows

1. 解压下载的 ZIP，双击 `dsh-launcher.exe`。
2. 默认端口 3080，点击“启动服务”，等待右上角显示运行中。
3. 点击“打开浏览器”，在 DSH 页面完成自己的配置。
4. 最小化或点击关闭按钮会收起到右下角托盘；双击托盘图标恢复。
5. 要保留服务和对话，就保持启动器在托盘里；右键“退出启动器”才是真正退出。

启动中/运行中会隐藏启动按钮。需要停止服务时点击“停止服务”；只能停止当前启动器自己启动的进程。重新打开的窗口不会仅凭端口就杀掉别的进程。

## 4. Linux：默认系统级，你常用的这一套

### 情况 A：你以普通账号登录，有 sudo 权限

先在这个账号下完成 Node/DSH 安装。在解压目录中执行一次：

```bash
sudo bash linux/install.sh
```

安装器从 sudo 提供的信息识别这个普通账号。**它只是安装配置，还没有启动服务。** 然后启动：

```bash
sudo systemctl start dsh
systemctl status dsh
sudo journalctl -u dsh -f
```

首次运行仍可在浏览器配置自己的 DSH。查看日志时 Ctrl+C 只是停止看日志，不会停止服务。查看状态时按 q 退出。

### 情况 B：你直接以 root 登录虚拟机

必须先有一个已安装 Node/DSH 的普通账号，并明确指定它：

```bash
bash linux/install.sh --run-as developer
```

**把 `developer` 换成真实存在的普通账号名。** 这不是让你创建同名账号；安装器不会自动建用户。不要在 root 终端写 `--run-as "$USER"`，因为那里的 `$USER` 通常就是 root，脚本会拒绝。

脚本目录和 Node/DSH 必须让该普通账号能读取/执行；不要把安装器放在仅 root 可访问的私有目录。安装后，root 终端管理时不必写 sudo：

```bash
systemctl start dsh
systemctl status dsh
journalctl -u dsh -f
```

**系统级是“由系统管理”，不是“让 DSH 以 root 运行”。实际 DSH 进程始终是所选普通账号。**

### 日常就记这几条

```bash
sudo systemctl start dsh           # 启动
sudo systemctl stop dsh            # 停止
sudo systemctl restart dsh         # 重启
systemctl status dsh              # 看状态
sudo journalctl -u dsh -f          # 持续看日志
sudo systemctl enable dsh          # 设置开机自启，不会立即启动
sudo systemctl enable --now dsh    # 设置自启并立即启动
```

root 终端可省略 sudo。系统级不需要 linger，不依赖用户登录会话继续运行。

### 安装时找不到 Node 或 DSH

sudo 会清理部分 PATH。回到已安装好 Node/DSH 的**普通用户终端**，展开真实路径后再传给安装器：

```bash
sudo bash linux/install.sh --run-as "$USER" \
  --node "$(command -v node)" \
  --entry "$(npm root -g)/@deepseek-ai/dsh/lib/bin.js"
```

这些路径只用于当前机器，不要把生成的个人配置上传到 GitHub。

## 5. Linux：`--user` 只是另一套可选模式

`--user` 的意思是**选择“这个账号自己的服务”**，不是填写用户名，也不是“让进程不要以 root 运行”的开关。

你用默认系统级时，**不用加它，也不要把下面的命令和上一节混用**。只有不想用管理员安装时才选：

```bash
bash linux/install.sh --user
systemctl --user start dsh-web
systemctl --user status dsh-web
journalctl --user -u dsh-web -f
```

两处 `--user` 是配套选择：安装个人服务，再管理个人服务。`--run-as developer` 则是在系统级安装中指定实际运行账号，二者不是一回事。

用户级若要注销后继续，通常还需自行配置 linger。两套默认同用 3080，不能同时运行；切换前先停止另一套。

## 6. 停止或卸载

系统级：

```bash
sudo systemctl stop dsh
sudo bash linux/uninstall.sh
```

用户级：

```bash
systemctl --user stop dsh-web
bash linux/uninstall.sh --user
```

默认卸载保留启动器环境配置，不删除 DSH 账号、模型、npm 包或日志。只有明确要移除启动器配置时，才在对应卸载命令后追加 `--purge`。

## 7. 安全提醒与完整说明

默认只监听 `127.0.0.1`。虚拟机/远程主机访问使用 SSH 隧道，不直接开放公网：

```bash
ssh -N -L 3080:127.0.0.1:3080 your-ssh-alias
```

日志里的访问地址可能含 token，不要公开分享。详细参数、配置位置、迁移、无 systemd 时的 nohup 备选和验证边界见 [Linux 完整说明](https://github.com/chansanya/dsh-launcher/blob/main/docs/linux.md)。
