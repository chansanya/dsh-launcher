// dsh web 启动器
//
// 提供启动/停止、显示带 token 的访问地址；通用 npx 缓存清理保守禁用。
// 用 Windows 自带的 csc（C# 5）编译，运行在 .NET Framework 4.8 上；
// 界面靠自绘实现，不依赖第三方 UI 库。

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DshLauncher
{
    // ---------------------------------------------------------------- 主题

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(242, 246, 251);
        public static readonly Color Card = Color.FromArgb(255, 255, 255);
        public static readonly Color CardAlt = Color.FromArgb(245, 248, 252);
        public static readonly Color Border = Color.FromArgb(214, 224, 236);
        public static readonly Color Text = Color.FromArgb(26, 43, 67);
        public static readonly Color TextDim = Color.FromArgb(85, 104, 128);
        public static readonly Color TextFaint = Color.FromArgb(104, 121, 143);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color Ok = Color.FromArgb(21, 128, 92);
        public static readonly Color Warn = Color.FromArgb(168, 99, 13);
        public static readonly Color Danger = Color.FromArgb(190, 56, 66);

        public const string UiFont = "Microsoft YaHei UI";
        public const string MonoFont = "Consolas";

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // ---------------------------------------------------------------- 自绘控件

    /// <summary>圆角实心/描边按钮，悬停与禁用状态自己画。</summary>
    class FlatBtn : Button
    {
        public Color Fill = Color.Transparent;
        public Color FillHover = Theme.CardAlt;
        public Color Stroke = Theme.Border;
        public Color TextColor = Theme.Text;
        public int Radius = 9;
        public bool Filled;

        private bool _hover;
        private bool _down;

        public FlatBtn()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = new Font(Theme.UiFont, 9f);
            Height = 32;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(r, Radius))
            {
                Color fill;
                if (!Enabled) fill = Theme.Card;
                else if (Filled) fill = (_hover || _down) ? Theme.AccentHover : Theme.Accent;
                else fill = (_hover || _down) ? FillHover : Fill;

                if (fill != Color.Transparent)
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                }
                if (Stroke != Color.Transparent)
                {
                    using (Pen p = new Pen(Enabled ? Stroke : Theme.Border)) g.DrawPath(p, path);
                }
            }

            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, new Rectangle(4, 4, Width - 9, Height - 9), TextColor, BackColor);
            Color fg = Enabled ? (Filled ? Color.White : TextColor) : Theme.TextFaint;
            TextRenderer.DrawText(g, Text, Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>圆角输入容器：内部放一个无边框 TextBox / NumericUpDown。</summary>
    class Field : Panel
    {
        public Field()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Padding = new Padding(12, 0, 12, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(r, 8))
            using (SolidBrush b = new SolidBrush(Theme.CardAlt)) g.FillPath(b, path);
            using (GraphicsPath path = Theme.RoundRect(r, 8))
            using (Pen p = new Pen(Theme.Border)) g.DrawPath(p, path);
        }
    }

    /// <summary>圆点状态指示：颜色由状态决定。</summary>
    class Dot : Panel
    {
        public Color DotColor = Theme.TextFaint;

        public Dot()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Size = new Size(10, 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(BackColor);
            // 外圈淡光让点在深色背景上更醒目
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, DotColor)))
                e.Graphics.FillEllipse(glow, 0, 0, Width - 1, Height - 1);
            using (SolidBrush b = new SolidBrush(DotColor))
                e.Graphics.FillEllipse(b, 2, 2, Width - 5, Height - 5);
        }
    }

    /// <summary>卡片容器：深色圆角底。</summary>
    class Card : Panel
    {
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(r, 10))
            using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
            using (GraphicsPath path = Theme.RoundRect(r, 10))
            using (Pen p = new Pen(Theme.Border)) g.DrawPath(p, path);
        }
    }

    // ---------------------------------------------------------------- 路径

    static class Paths
    {
        public static readonly string DshHome =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");

        public static readonly string LogFile = Path.Combine(DshHome, "dsh-web.log");
        public static readonly string ErrFile = Path.Combine(DshHome, "dsh-web.err.log");
        public static readonly string TimelineFile = Path.Combine(DshHome, "dsh-web.timeline.log");
        public static readonly string PidFile = Path.Combine(DshHome, "dsh-web.pid");

        public const string PackageName = "@deepseek-ai/dsh";

    }

    class CacheHit
    {
        public string Dir;
        public string Bin;
        public string Version;
        public DateTime Time;
    }

    // Discovery only reads installed files. It never invokes npm/npx or downloads packages.
    // Settings and the version probe are injectable so tests cannot touch a user's runtime.
    sealed class RuntimeSettings
    {
        public Func<string, string> Env;
        public string Home, AppData, LocalData, ProgramFiles;

        public static RuntimeSettings Current()
        {
            return new RuntimeSettings {
                Env = Environment.GetEnvironmentVariable,
                Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            };
        }
    }

    static class RuntimeDiscovery
    {
        internal const string InstallHelp = "请先安装 Node.js >=24.9.0，再在终端执行：\r\nnpm install -g @deepseek-ai/dsh@0.2.2-rc.5\r\n启动器不会自动安装或下载任何包。";
        internal const string CleanupNotice = "为避免误删运行中的 DSH、MCP 或其他程序，启动器不再支持通用 npm/npx 缓存清理。\r\n未删除任何缓存；未知目录、重解析点及运行状态不明的项目均保留。";

        internal static string AbsolutePath(string value, string setting)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                !(Regex.IsMatch(value, @"^[A-Za-z]:[\\/]") || Regex.IsMatch(value, @"^\\\\[^\\/]+[\\/][^\\/]+(?:[\\/]|$)")))
                throw new InvalidOperationException(setting + " 必须是明确的绝对路径。");
            return Path.GetFullPath(value);
        }

        internal static string WorkingDirectory(RuntimeSettings settings)
        {
            string configured = settings.Env("DSH_LAUNCHER_WORKDIR");
            string path = AbsolutePath(string.IsNullOrEmpty(configured) ? settings.Home : configured,
                string.IsNullOrEmpty(configured) ? "用户目录" : "DSH_LAUNCHER_WORKDIR");
            if (!Directory.Exists(path)) throw new InvalidOperationException("工作目录不存在：" + path);
            return path;
        }

        internal static bool SupportedNodeVersion(string text)
        {
            Match match = Regex.Match((text ?? "").Trim(), @"^v?(\d+)\.(\d+)\.(\d+)$");
            Version version;
            return match.Success && Version.TryParse(match.Groups[1].Value + "." + match.Groups[2].Value
                + "." + match.Groups[3].Value, out version) && version >= new Version(24, 9, 0);
        }

        internal static string ProbeNode(string executable)
        {
            ProcessStartInfo info = new ProcessStartInfo(executable, "--version") {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(executable),
            };
            info.EnvironmentVariables["ELECTRON_RUN_AS_NODE"] = "1";
            using (Process process = new Process())
            {
                process.StartInfo = info;
                string version = null;
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    // Only retain the small, exact version format, never arbitrary subprocess output.
                    if (e.Data != null && e.Data.Length < 64 && Regex.IsMatch(e.Data, @"^v?\d+\.\d+\.\d+$")) version = e.Data;
                };
                process.ErrorDataReceived += delegate { };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(3000))
                {
                    // This handle belongs to the probe we just launched, not a PID found via a port.
                    try { process.Kill(); process.WaitForExit(1000); } catch (InvalidOperationException) { }
                    return null;
                }
                process.WaitForExit(); // Drain asynchronous output events before inspecting version.
                return process.ExitCode == 0 ? version : null;
            }
        }

        internal static string FindNode(RuntimeSettings settings, Func<string, string> probe)
        {
            string explicitNode = settings.Env("DSH_LAUNCHER_NODE");
            if (!string.IsNullOrEmpty(explicitNode))
            {
                string path = AbsolutePath(explicitNode, "DSH_LAUNCHER_NODE");
                if (!File.Exists(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("DSH_LAUNCHER_NODE 不是已安装的可执行文件：" + path);
                string version;
                try { version = probe(path); }
                catch { version = null; }
                if (!SupportedNodeVersion(version))
                    throw new InvalidOperationException("DSH_LAUNCHER_NODE 无法运行或版本不满足 >=24.9.0；请检查该路径或取消覆盖。");
                return path; // An explicit override is authoritative; never silently replace it.
            }

            List<string> candidates = new List<string>();
            candidates.Add(settings.Env("DSH_NODE_EXECUTABLE"));
            foreach (string entry in (settings.Env("PATH") ?? "").Split(';'))
            {
                string path = entry.Trim().Trim('"');
                if (path.Length > 0) candidates.Add(Path.Combine(path, "node.exe"));
            }
            foreach (string root in new[] { settings.Env("FNM_DIR"), Path.Combine(settings.AppData, "fnm"),
                Path.Combine(settings.LocalData, "fnm"), Path.Combine(settings.Home, ".fnm") })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (string version in Directories(Path.Combine(root, "node-versions")))
                    candidates.Add(Path.Combine(version, @"installation\node.exe"));
            }
            candidates.Add(Join(settings.Env("NVM_SYMLINK"), "node.exe"));
            foreach (string root in new[] { settings.Env("NVM_HOME"), Path.Combine(settings.AppData, "nvm"),
                Path.Combine(settings.LocalData, "nvm"), Path.Combine(settings.Home, ".nvm") })
            {
                if (string.IsNullOrEmpty(root)) continue;
                candidates.Add(Path.Combine(root, "node.exe"));
                foreach (string version in Directories(root)) candidates.Add(Path.Combine(version, "node.exe"));
            }
            candidates.Add(Path.Combine(settings.ProgramFiles, @"nodejs\node.exe"));
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool foundOld = false;
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                try
                {
                    string path = AbsolutePath(candidate, "Node 路径");
                    if (!seen.Add(path) || !File.Exists(path)) continue;
                    string version = probe(path);
                    if (SupportedNodeVersion(version)) return path;
                    foundOld = true; // Keep searching: PATH may be Node 20 while fnm has Node 24.
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                        || ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException)) throw;
                }
            }
            throw new InvalidOperationException((foundOld ? "检测到 Node，但没有可运行的 >=24.9.0 版本。" : "未找到可运行的 Node.js >=24.9.0。")
                + "\r\n可用 DSH_LAUNCHER_NODE 指定已安装 node.exe 的绝对路径。\r\n" + InstallHelp);
        }

        internal static ProcessStartInfo ServerStartInfo(string node, string bin, int port, string workdir, string path)
        {
            ProcessStartInfo info = new ProcessStartInfo(node) {
                Arguments = "\"" + bin + "\" web --no-open --port " + port + " --host 127.0.0.1",
                WorkingDirectory = workdir,
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            // Keep DSH and child tools on the selected runtime, not an older PATH node.
            info.EnvironmentVariables["DSH_NODE_EXECUTABLE"] = node;
            info.EnvironmentVariables["ELECTRON_RUN_AS_NODE"] = "1";
            info.EnvironmentVariables["PATH"] = Path.GetDirectoryName(node) + ";" + (path ?? "");
            return info;
        }

        private static string Join(string root, string child) { return string.IsNullOrEmpty(root) ? null : Path.Combine(root, child); }

        private static string[] Directories(string root)
        {
            try
            {
                // One level only. Discovery does not recurse through arbitrary cache contents.
                if (!Directory.Exists(root)) return new string[0];
                return Directory.GetDirectories(root).OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
            catch (ArgumentException) { return new string[0]; }
        }

        internal static CacheHit FindDsh(RuntimeSettings settings, string node)
        {
            string explicitBin = settings.Env("DSH_LAUNCHER_DSH_BIN");
            if (!string.IsNullOrEmpty(explicitBin))
            {
                string bin = AbsolutePath(explicitBin, "DSH_LAUNCHER_DSH_BIN");
                if (!File.Exists(bin) || !(bin.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
                    || bin.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase) || bin.EndsWith(".cjs", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("DSH_LAUNCHER_DSH_BIN 必须指向已安装的 DSH JavaScript bin（例如 lib\\bin.js），不是 npm 的 .cmd 包装脚本。");
                return new CacheHit { Dir = Path.GetDirectoryName(bin), Bin = bin, Version = "显式路径" };
            }
            List<string> roots = new List<string> {
                Path.Combine(settings.AppData, @"npm\node_modules\@deepseek-ai\dsh"),
                Path.Combine(Path.GetDirectoryName(node), @"node_modules\@deepseek-ai\dsh"),
                Join(settings.Env("npm_config_prefix"), @"node_modules\@deepseek-ai\dsh"),
            };
            string runtime = settings.Env("DSH_LAUNCHER_RUNTIME");
            if (!string.IsNullOrEmpty(runtime))
            {
                runtime = AbsolutePath(runtime, "DSH_LAUNCHER_RUNTIME");
                roots.Add(runtime);
                roots.Add(Path.Combine(runtime, @"node_modules\@deepseek-ai\dsh"));
            }
            roots.Add(Path.Combine(settings.Home, @".dsh\runtime\node_modules\@deepseek-ai\dsh"));
            roots.Add(settings.Env("DSH_INSTALL_DIR"));
            foreach (string root in roots)
            {
                CacheHit hit = ReadPackage(root);
                if (hit != null) return hit;
            }
            foreach (string cache in new[] { settings.Env("npm_config_cache"), Path.Combine(settings.LocalData, "npm-cache") })
            {
                if (string.IsNullOrEmpty(cache)) continue;
                CacheHit best = null;
                foreach (string dir in Directories(Path.Combine(cache, "_npx")))
                {
                    CacheHit hit = ReadPackage(Path.Combine(dir, @"node_modules\@deepseek-ai\dsh"));
                    if (hit != null && (best == null || hit.Time > best.Time)) best = hit;
                }
                if (best != null) return best;
            }
            throw new InvalidOperationException("未找到已安装的 DSH（全局 npm、用户 runtime 或当前 npm 缓存）。\r\n"
                + InstallHelp + "\r\n自定义安装可用 DSH_LAUNCHER_DSH_BIN 指定 lib\\bin.js 的绝对路径。");
        }

        private static CacheHit ReadPackage(string directory)
        {
            if (string.IsNullOrEmpty(directory)) return null;
            try
            {
                directory = AbsolutePath(directory, "DSH 安装目录");
                string manifest = Path.Combine(directory, "package.json");
                string bin = Path.Combine(directory, @"lib\bin.js");
                if (!File.Exists(bin) || !File.Exists(manifest) || new FileInfo(manifest).Length > 1024 * 1024) return null;
                Dictionary<string, string> metadata = ManifestStrings.Read(File.ReadAllText(manifest));
                string name, version;
                if (!metadata.TryGetValue("name", out name) || name != Paths.PackageName
                    || !metadata.TryGetValue("version", out version) || string.IsNullOrWhiteSpace(version)) return null;
                return new CacheHit { Dir = directory, Bin = bin, Version = version, Time = File.GetLastWriteTimeUtc(manifest) };
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
        }
    }

    // Small bounded JSON reader: read only root string fields, never mistake nested dependency
    // metadata for the package name/version. No new assembly/package required by build.cmd.
    sealed class ManifestStrings
    {
        private readonly string text;
        private int pos;
        private ManifestStrings(string value) { text = value; }
        private void Space() { while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++; }
        private bool Take(char c) { Space(); if (pos < text.Length && text[pos] == c) { pos++; return true; } return false; }
        private void Need(char c) { if (!Take(c)) throw new FormatException("Invalid package metadata"); }
        private string String()
        {
            Need('"');
            StringBuilder result = new StringBuilder();
            while (pos < text.Length)
            {
                char c = text[pos++];
                if (c == '"') return result.ToString();
                if (c < 32) throw new FormatException();
                if (c == '\\')
                {
                    if (pos >= text.Length) throw new FormatException();
                    c = text[pos++];
                    switch (c)
                    {
                        case '"': case '\\': case '/': break;
                        case 'b': c = '\b'; break; case 'f': c = '\f'; break;
                        case 'n': c = '\n'; break; case 'r': c = '\r'; break; case 't': c = '\t'; break;
                        case 'u':
                            if (pos + 4 > text.Length || !Regex.IsMatch(text.Substring(pos, 4), @"^[0-9a-fA-F]{4}$")) throw new FormatException();
                            c = (char)Convert.ToUInt16(text.Substring(pos, 4), 16); pos += 4; break;
                        default: throw new FormatException();
                    }
                }
                result.Append(c);
            }
            throw new FormatException();
        }
        private string Value(int depth)
        {
            if (depth > 64) throw new FormatException();
            Space();
            if (pos < text.Length && text[pos] == '"') return String();
            if (Take('{'))
            {
                if (!Take('}')) do { String(); Need(':'); Value(depth + 1); } while (Take(','));
                else return null;
                Need('}'); return null;
            }
            if (Take('['))
            {
                if (!Take(']')) do { Value(depth + 1); } while (Take(','));
                else return null;
                Need(']'); return null;
            }
            int start = pos;
            while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && ",]}".IndexOf(text[pos]) < 0) pos++;
            string token = text.Substring(start, pos - start);
            if (token != "true" && token != "false" && token != "null"
                && !Regex.IsMatch(token, @"^-?(0|[1-9]\d*)(\.\d+)?([eE][+-]?\d+)?$")) throw new FormatException();
            return null;
        }
        internal static Dictionary<string, string> Read(string json)
        {
            ManifestStrings reader = new ManifestStrings(json);
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            reader.Need('{');
            if (!reader.Take('}'))
            {
                do
                {
                    string key = reader.String(); reader.Need(':');
                    string value = reader.Value(0);
                    if (fields.ContainsKey(key)) throw new FormatException();
                    fields.Add(key, value);
                } while (reader.Take(','));
                reader.Need('}');
            }
            reader.Space();
            if (reader.pos != json.Length) throw new FormatException();
            return fields;
        }
    }

    // Ownership is the process handle returned by our own Start(), scoped to this launcher
    // instance and port. A PID file, a matching process name or netstat alone is not authority.
    sealed class OwnedServer
    {
        internal readonly Process Process;
        private readonly int port;
        private readonly long startTicks;
        internal OwnedServer(Process process, int serverPort)
        {
            Process = process;
            port = serverPort;
            startTicks = process.StartTime.ToUniversalTime().Ticks;
        }
        internal bool CanStop(int selectedPort)
        {
            try { return selectedPort == port && !Process.HasExited && Process.StartTime.ToUniversalTime().Ticks == startTicks; }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return false; }
        }
        internal void Stop(int selectedPort)
        {
            if (!CanStop(selectedPort)) throw new InvalidOperationException("没有当前启动器拥有的服务进程，拒绝停止。");
            // Never reopen by PID: the retained handle cannot refer to a recycled PID.
            Process.Kill();
        }
    }

    // ---------------------------------------------------------------- 端口

    static class Ports
    {
        public static bool IsListening(int port)
        {
            try
            {
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                    if (ep.Port == port) return true;
            }
            catch { }
            return false;
        }

        /// <summary>通过 netstat 找监听端口的进程；托管 API 不提供这个映射。</summary>
        public static int PidOf(int port)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netstat.exe"), "-ano -p TCP")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    foreach (string line in output.Split('\n'))
                    {
                        if (line.IndexOf("LISTENING", StringComparison.Ordinal) < 0) continue;
                        string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 5) continue;
                        // 比较端口后缀而不是整行，避免 13080 命中 3080。
                        string local = parts[1];
                        int colon = local.LastIndexOf(':');
                        if (colon < 0) continue;
                        if (local.Substring(colon + 1) != port.ToString()) continue;
                        int pid;
                        if (int.TryParse(parts[parts.Length - 1], out pid)) return pid;
                    }
                }
            }
            catch { }
            return 0;
        }
    }

    public class LogTextBox : RichTextBox
    {
        private const int WM_MOUSEWHEEL = 0x020A;
        private const int EM_GETSCROLLPOS = 0x0400 + 221;
        private const int EM_SETSCROLLPOS = 0x0400 + 222;
        private const int EM_GETRECT = 0x00B2;
        private bool notifying;
        private int wheelRemainder;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendPoint(IntPtr hwnd, int msg, IntPtr wParam, ref Point point);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendRect(IntPtr hwnd, int msg, IntPtr wParam, ref NativeRect rect);

        public LogTextBox()
        {
            base.ScrollBars = RichTextBoxScrollBars.None;
            Multiline = true;
            WordWrap = true;
            ReadOnly = true;
            BorderStyle = BorderStyle.None;
            BackColor = Color.FromArgb(14, 25, 43);
            ForeColor = Color.FromArgb(212, 224, 239);
        }

        // Keep native scrollbar styles absent, including after handle recreation.
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public new RichTextBoxScrollBars ScrollBars
        {
            get { return RichTextBoxScrollBars.None; }
            set { base.ScrollBars = RichTextBoxScrollBars.None; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style &= ~(0x00100000 | 0x00200000); // WS_HSCROLL | WS_VSCROLL
                return cp;
            }
        }

        public event EventHandler ViewportChanged;

        [Browsable(false)]
        public Point ScrollPosition
        {
            get
            {
                Point point = Point.Empty;
                if (IsHandleCreated && !IsDisposed)
                    SendPoint(Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref point);
                return point;
            }
            set
            {
                if (IsDisposed) return;
                IntPtr hwnd = Handle;
                Point point = new Point(Math.Max(0, value.X), Math.Max(0, Math.Min(MaximumScrollY, value.Y)));
                SendPoint(hwnd, EM_SETSCROLLPOS, IntPtr.Zero, ref point);
            }
        }

        private Rectangle FormattingRectangle
        {
            get
            {
                if (!IsHandleCreated) return ClientRectangle;
                NativeRect rect = new NativeRect();
                SendRect(Handle, EM_GETRECT, IntPtr.Zero, ref rect);
                return Rectangle.FromLTRB(rect.Left, rect.Top, Math.Max(rect.Left + 1, rect.Right),
                    Math.Max(rect.Top + 1, rect.Bottom));
            }
        }

        [Browsable(false)]
        public int ViewportHeight { get { return Math.Max(1, FormattingRectangle.Height); } }

        // GetPositionFromCharIndex is viewport-relative; add EM_GETSCROLLPOS to
        // recover document coordinates. GetScrollInfo is NOT reliable with None:
        // RichEdit may return the dummy range 0..100/page=0 despite long content.
        [Browsable(false)]
        public int ContentHeight
        {
            get
            {
                if (!IsHandleCreated || TextLength == 0) return ViewportHeight;
                Point last = GetPositionFromCharIndex(TextLength);
                long height = (long)last.Y + ScrollPosition.Y - FormattingRectangle.Top + LastLineHeight;
                return (int)Math.Max(ViewportHeight, Math.Min(int.MaxValue, height));
            }
        }

        [Browsable(false)]
        public int LastLineHeight
        {
            get
            {
                if (IsHandleCreated && TextLength > 0)
                {
                    int line = GetLineFromCharIndex(TextLength);
                    if (line > 0)
                    {
                        int current = GetFirstCharIndexFromLine(line);
                        int previous = GetFirstCharIndexFromLine(line - 1);
                        if (current >= 0 && previous >= 0)
                        {
                            int height = GetPositionFromCharIndex(current).Y - GetPositionFromCharIndex(previous).Y;
                            if (height > 0) return height;
                        }
                    }
                }
                return Math.Max(1, (int)Math.Ceiling(Font.GetHeight() * ZoomFactor) + 2);
            }
        }

        [Browsable(false)]
        public int MaximumScrollY { get { return Math.Max(0, ContentHeight - ViewportHeight); } }
        [Browsable(false)]
        public bool IsAtBottom { get { return ScrollPosition.Y >= MaximumScrollY - 2; } }

        public void ScrollToBottom()
        {
            Point point = ScrollPosition;
            point.Y = MaximumScrollY;
            ScrollPosition = point;
        }

        public void ScrollByPixels(int pixels)
        {
            Point point = ScrollPosition;
            point.Y = (int)Math.Max(0L, Math.Min(MaximumScrollY, (long)point.Y + pixels));
            ScrollPosition = point;
        }

        public void ScrollByWheel(int delta)
        {
            wheelRemainder += delta;
            int notches = wheelRemainder / 120;
            wheelRemainder %= 120;
            if (notches == 0) return;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines == 0) return;
            int amount = lines < 0 ? ViewportHeight : lines * LastLineHeight;
            long pixels = -(long)notches * amount;
            ScrollByPixels((int)Math.Max(int.MinValue, Math.Min(int.MaxValue, pixels)));
        }

        private void NotifyViewportChanged()
        {
            if (notifying || !IsHandleCreated || IsDisposed) return;
            notifying = true;
            try
            {
                // Native keyboard/caret scrolling can expose a blank area with
                // ScrollBars=None. Normalize it to the same pixel range as the thumb.
                Point point = ScrollPosition;
                int maximum = MaximumScrollY;
                if (point.Y < 0 || point.Y > maximum)
                {
                    point.Y = Math.Max(0, Math.Min(maximum, point.Y));
                    SendPoint(Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref point);
                }
                EventHandler handler = ViewportChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            finally { notifying = false; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NotifyViewportChanged();
        }
        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            NotifyViewportChanged();
        }
        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            NotifyViewportChanged();
        }
        protected override void WndProc(ref Message m)
        {
            int msg = m.Msg;
            if (msg == WM_MOUSEWHEEL && (ModifierKeys & Keys.Control) == 0)
            {
                ScrollByWheel(unchecked((short)((m.WParam.ToInt64() >> 16) & 0xffff)));
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
            switch (msg)
            {
                case WM_MOUSEWHEEL:
                case 0x0100: case 0x0101: case 0x0102: // keyboard
                case 0x0114: case 0x0115: // horizontal/vertical scroll
                case 0x0005: case 0x000C: case 0x0030: // size/text/font
                case 0x0200: case 0x0202: // selection drag / release
                case 0x0300: case 0x0302: case 0x0303: case 0x0304: // cut/paste/clear/undo
                case 0x00B6: case 0x00B7: case 0x00C2: // line/caret scroll, replace selection
                case 0x0400 + 73: case 0x0400 + 97: // stream in / text ex
                case 0x0400 + 225: // zoom
                case EM_SETSCROLLPOS:
                    NotifyViewportChanged();
                    break;
            }
        }
    }

    public class LogScrollBar : Control
    {
        private LogTextBox target;
        private bool dragging;
        private bool hovered;
        private int dragOffset;
        private Rectangle thumb;
        private const int MinimumThumbHeight = 24;

        public LogScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Width = 12;
            BackColor = Color.FromArgb(14, 25, 43);
        }
        public LogScrollBar(LogTextBox textBox) : this() { Attach(textBox); }

        [DefaultValue(null)]
        public LogTextBox Target
        {
            get { return target; }
            set { Attach(value); }
        }

        public void Attach(LogTextBox textBox)
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (target == textBox) return;
            Detach();
            target = textBox;
            if (target != null)
            {
                target.ViewportChanged += TargetViewportChanged;
                target.Disposed += TargetDisposed;
            }
            UpdateThumb();
        }

        private void Detach()
        {
            if (target != null)
            {
                target.ViewportChanged -= TargetViewportChanged;
                target.Disposed -= TargetDisposed;
                target = null;
            }
            dragging = false;
            Capture = false;
        }
        private void TargetDisposed(object sender, EventArgs e) { Detach(); UpdateThumb(); }
        private void TargetViewportChanged(object sender, EventArgs e) { UpdateThumb(); }

        private Rectangle Track { get { return new Rectangle(2, 2, Math.Max(1, Width - 4), Math.Max(0, Height - 4)); } }
        private void UpdateThumb()
        {
            Rectangle track = Track;
            if (target == null || target.IsDisposed || target.MaximumScrollY <= 0 || track.Height == 0)
            {
                thumb = Rectangle.Empty;
                if (dragging) { dragging = false; Capture = false; }
            }
            else
            {
                int size = Math.Min(track.Height, Math.Max(MinimumThumbHeight,
                    (int)((long)track.Height * target.ViewportHeight / target.ContentHeight)));
                int travel = track.Height - size;
                int offset = (int)Math.Round((double)Math.Max(0, Math.Min(target.MaximumScrollY,
                    target.ScrollPosition.Y)) * travel / target.MaximumScrollY);
                thumb = new Rectangle(track.X, track.Y + offset, track.Width, size);
            }
            Invalidate(); // Rendering only: never writes back into target's viewport.
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateThumb(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (thumb.IsEmpty) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color color = dragging ? Color.FromArgb(153, 185, 215) :
                hovered ? Color.FromArgb(123, 154, 186) : Color.FromArgb(85, 110, 140);
            using (GraphicsPath path = RoundedRectangle(thumb, Math.Min(4, thumb.Width / 2)))
            using (SolidBrush brush = new SolidBrush(color)) e.Graphics.FillPath(brush, path);
        }
        private static GraphicsPath RoundedRectangle(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = radius * 2;
            if (diameter <= 0) { path.AddRectangle(rect); return path; }
            Rectangle arc = new Rectangle(rect.X, rect.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = rect.Right - diameter; path.AddArc(arc, 270, 90);
            arc.Y = rect.Bottom - diameter; path.AddArc(arc, 0, 90);
            arc.X = rect.Left; path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || target == null || thumb.IsEmpty) return;
            if (thumb.Contains(e.Location))
            {
                dragging = true;
                dragOffset = e.Y - thumb.Y;
                Capture = true;
                Invalidate();
            }
            else target.ScrollByPixels((e.Y < thumb.Top ? -1 : 1) * target.ViewportHeight);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && target != null)
            {
                int travel = Track.Height - thumb.Height;
                if (travel > 0)
                {
                    double fraction = (double)(e.Y - dragOffset - Track.Y) / travel;
                    Point position = target.ScrollPosition;
                    position.Y = (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * target.MaximumScrollY);
                    target.ScrollPosition = position;
                }
            }
            bool nextHover = thumb.Contains(e.Location);
            if (hovered != nextHover) { hovered = nextHover; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) { dragging = false; Capture = false; Invalidate(); }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { dragging = false; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (target != null) target.ScrollByWheel(e.Delta);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Detach();
            base.Dispose(disposing);
        }
    }

    // ---------------------------------------------------------------- 主窗口

    public class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);
        private readonly NumericUpDown _port = new NumericUpDown();
        private readonly FlatBtn _start = new FlatBtn();
        private readonly FlatBtn _stop = new FlatBtn();
        private readonly FlatBtn _clean = new FlatBtn();
        private readonly FlatBtn _copy = new FlatBtn();
        private readonly FlatBtn _open = new FlatBtn();

        private readonly Dot _dot = new Dot();
        private readonly Label _state = new Label();
        private readonly Label _meta = new Label();
        private readonly TextBox _url = new TextBox();
        private readonly LogTextBox _log = new LogTextBox();
        private readonly LogScrollBar _logScroll = new LogScrollBar();
        private readonly FlatBtn _clearLog = new FlatBtn();
        private readonly object _timelineLock = new object();
        private StreamWriter _timelineWriter;
        private bool _ownsTimeline;
        private bool _usingTimeline;
        private string _timelineSnapshot = "";
        private string _outSnapshot = "";
        private string _errSnapshot = "";
        private string _lastLogError;
        private readonly System.Windows.Forms.Timer _ticker = new System.Windows.Forms.Timer();
        private readonly StringBuilder _logBuffer = new StringBuilder();

        private bool _busy;
        private bool _starting;
        private Process _ownedProcess;
        private OwnedServer _ownedServer;
        private DateTime _startTime;
        private string _failure;
        private readonly Label _hint = new Label();
        private readonly System.Windows.Forms.Timer _copyTimer = new System.Windows.Forms.Timer();
        private Icon _appIcon;
        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly ContextMenuStrip _trayMenu = new ContextMenuStrip();
        private bool _exitRequested;
        private bool _trayTipShown;
        private bool _trayTransition;
        private FormWindowState _restoreWindowState = FormWindowState.Normal;
        private Rectangle _restoreWindowBounds = Rectangle.Empty;

        public MainForm()
        {
            Text = "DeepSeek Harness · 启动器";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font(Theme.UiFont, 9f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(800, 660);
            MinimumSize = new Size(760, 650);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            using (Stream resource = typeof(MainForm).Assembly.GetManifestResourceStream("DshLauncher.Icon"))
            {
                if (resource != null)
                {
                    using (Icon loaded = new Icon(resource, new Size(32, 32)))
                        _appIcon = (Icon)loaded.Clone();
                    Icon = _appIcon;
                }
            }

            BuildHeader();
            BuildStatusCard();
            BuildUrlCard();
            BuildLogCard();

            _clean.Text = "清理缓存";
            _clean.TextColor = Theme.Text;
            _clean.Fill = Theme.Card;
            _clean.FillHover = Color.FromArgb(230, 237, 248);
            _clean.Stroke = Theme.Border;
            _clean.Location = new Point(642, 619);
            _clean.Size = new Size(130, 32);
            _clean.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            _clean.Click += delegate { CleanCache(); };
            Controls.Add(_clean);

            _ticker.Interval = 1000;
            _ticker.Tick += delegate { if (!_busy) RefreshState(); };
            _ticker.Start();
            _port.ValueChanged += delegate { if (!_busy && IsHandleCreated) RefreshState(); };
            _copyTimer.Interval = 1400;
            _copyTimer.Tick += delegate { _copyTimer.Stop(); _copy.Text = "复制地址"; };
            Shown += delegate { RefreshState(); };
            SetupTray();
        }

        private void SetupTray()
        {
            _trayMenu.Items.Add("显示启动器", null, delegate { RestoreFromTray(); });
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add("退出启动器", null, delegate
            {
                _exitRequested = true;
                Close();
            });
            _tray.Text = "DeepSeek Harness 启动器";
            _tray.Icon = _appIcon ?? SystemIcons.Application;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { RestoreFromTray(); };
            _tray.Visible = true;
            Resize += delegate
            {
                if (_trayTransition || _exitRequested) return;
                if (WindowState == FormWindowState.Minimized) HideToTray();
                else RememberWindowPlacement();
            };
            Move += delegate { RememberWindowPlacement(); };
            Shown += delegate { RememberWindowPlacement(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                // 系统关机、Application.Exit 等正常退出流程不应被拦截。
                if (!_exitRequested && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HideToTray();
                }
            };
        }

        private void HideToTray()
        {
            if (IsDisposed || _exitRequested || _trayTransition) return;
            RememberWindowPlacement();
            _trayTransition = true;
            try
            {
                _tray.Visible = true;
                // Hide already removes the taskbar button. Changing ShowInTaskbar
                // here recreates the HWND in the middle of native minimization.
                Hide();
                if (!_trayTipShown)
                {
                    _trayTipShown = true;
                    _tray.ShowBalloonTip(2500, "启动器已收起", "双击托盘图标恢复窗口，右键菜单可退出启动器。", ToolTipIcon.Info);
                }
            }
            finally { _trayTransition = false; }
        }

        private void RestoreFromTray()
        {
            if (IsDisposed || _exitRequested || _trayTransition) return;
            FormWindowState target = _restoreWindowState == FormWindowState.Maximized
                ? FormWindowState.Maximized : FormWindowState.Normal;
            bool wasHidden = !Visible || IsIconic(Handle);
            _trayTransition = true;
            try
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Show();
                // WinForms' cached WindowState can say Normal while the HWND is
                // still iconic. Restore the actual native window before activating.
                if (IsIconic(Handle)) ShowWindow(Handle, 9); // SW_RESTORE
                if (wasHidden && WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                if (WindowState == FormWindowState.Normal)
                {
                    Rectangle bounds = wasHidden && !_restoreWindowBounds.IsEmpty ? _restoreWindowBounds : Bounds;
                    if (!IsWindowReachable(bounds))
                    {
                        Rectangle area = Screen.PrimaryScreen.WorkingArea;
                        bounds.Location = new Point(area.Left + Math.Max(0, (area.Width - bounds.Width) / 2),
                            area.Top + Math.Max(0, (area.Height - bounds.Height) / 2));
                    }
                    if (Bounds != bounds) Bounds = bounds;
                }
                WindowState = target;
                _restoreWindowState = target;
                BringToFront();
                Activate();
            }
            finally { _trayTransition = false; }
            RememberWindowPlacement();
        }

        private void RememberWindowPlacement()
        {
            if (_trayTransition || IsDisposed || !Visible || !IsHandleCreated || IsIconic(Handle)
                || WindowState == FormWindowState.Minimized) return;
            _restoreWindowState = WindowState;
            if (WindowState == FormWindowState.Normal && IsWindowReachable(Bounds))
                _restoreWindowBounds = Bounds;
        }

        private static bool IsWindowReachable(Rectangle bounds)
        {
            Rectangle title = new Rectangle(bounds.Left, bounds.Top, bounds.Width, Math.Min(32, bounds.Height));
            foreach (Screen screen in Screen.AllScreens)
            {
                Rectangle visible = Rectangle.Intersect(title, screen.WorkingArea);
                if (visible.Width >= Math.Min(120, screen.WorkingArea.Width)
                    && visible.Height >= Math.Min(16, title.Height)) return true;
            }
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                _ticker.Dispose();
                _copyTimer.Dispose();
                _tray.Visible = false;
                _tray.Dispose();
                _trayMenu.Dispose();
                if (_appIcon != null) _appIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        private static Label MakeLabel(string text, float size, Color color, int x, int y)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = new Font(Theme.UiFont, size);
            label.ForeColor = color;
            label.AutoSize = true;
            label.BackColor = Color.Transparent;
            label.Location = new Point(x, y);
            return label;
        }

        private void BuildHeader()
        {
            Label title = MakeLabel("DeepSeek Harness", 15f, Theme.Text, 28, 30);
            title.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
            Controls.Add(title);

            _state.Text = "正在检查服务";
            _state.Font = new Font(Theme.UiFont, 14.5f);
            _state.ForeColor = Theme.TextDim;
            _state.BackColor = Theme.Bg;
            _state.AutoSize = false;
            _state.AutoEllipsis = true;
            _state.TextAlign = ContentAlignment.MiddleRight;
            _state.Location = new Point(540, 20);
            _state.Size = new Size(232, 32);
            _state.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_state);

            _meta.Font = new Font(Theme.UiFont, 9f);
            _meta.ForeColor = Theme.TextDim;
            _meta.BackColor = Theme.Bg;
            _meta.AutoSize = false;
            _meta.AutoEllipsis = true;
            _meta.TextAlign = ContentAlignment.MiddleRight;
            _meta.Location = new Point(540, 53);
            _meta.Size = new Size(232, 22);
            _meta.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_meta);
        }
        private void BuildStatusCard()
        {
            Card card = new Card();
            card.Location = new Point(28, 102);
            card.Size = new Size(744, 96);
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(card);

            card.Controls.Add(MakeLabel("服务端口", 9f, Theme.TextDim, 24, 29));
            Field portField = new Field();
            portField.Location = new Point(100, 18);
            portField.Size = new Size(112, 40);
            portField.Padding = new Padding(12, 10, 10, 6);
            card.Controls.Add(portField);
            _port.BorderStyle = BorderStyle.None;
            _port.BackColor = Theme.CardAlt;
            _port.ForeColor = Theme.Text;
            _port.Font = new Font(Theme.MonoFont, 11f);
            _port.Minimum = 1;
            _port.Maximum = 65535;
            _port.Value = 3080;
            _port.Dock = DockStyle.Fill;
            _port.AccessibleName = "服务端口";
            portField.Controls.Add(_port);

            _hint.Text = "启动后，在浏览器中继续工作";
            _hint.Font = new Font(Theme.UiFont, 8.5f);
            _hint.ForeColor = Theme.TextDim;
            _hint.AutoSize = true;
            _hint.BackColor = Theme.Card;
            _hint.Location = new Point(24, 70);
            card.Controls.Add(_hint);

            _start.Text = "启动服务";
            _start.Filled = true;
            _start.Stroke = Color.Transparent;
            _start.Location = new Point(464, 18);
            _start.Size = new Size(132, 40);
            _start.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _start.Click += delegate { StartServer(); };
            card.Controls.Add(_start);
            _stop.Text = "停止服务";
            _stop.Fill = Theme.Card;
            _stop.FillHover = Color.FromArgb(255, 239, 240);
            _stop.TextColor = Theme.Danger;
            _stop.Location = new Point(608, 18);
            _stop.Size = new Size(112, 40);
            _stop.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _stop.Click += async delegate { await StopServer(); };
            card.Controls.Add(_stop);
        }

        private void BuildUrlCard()
        {
            Controls.Add(MakeLabel("访问地址", 10f, Theme.Text, 28, 220));
            Field wrap = new Field();
            wrap.BackColor = Theme.Bg;
            wrap.Location = new Point(28, 251);
            wrap.Size = new Size(496, 44);
            wrap.Padding = new Padding(12, 13, 12, 9);
            wrap.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(wrap);
            _url.BorderStyle = BorderStyle.None;
            _url.BackColor = Theme.CardAlt;
            _url.ForeColor = Theme.Text;
            _url.Font = new Font(Theme.MonoFont, 9f);
            _url.ReadOnly = true;
            _url.Dock = DockStyle.Fill;
            _url.AccessibleName = "带访问凭证的本地地址";
            wrap.Controls.Add(_url);
            _copy.Text = "复制地址";
            _copy.Fill = Theme.Card;
            _copy.Location = new Point(536, 251);
            _copy.Size = new Size(104, 44);
            _copy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _copy.Click += delegate { CopyUrl(); };
            Controls.Add(_copy);
            _open.Text = "打开浏览器";
            _open.Fill = Theme.Card;
            _open.TextColor = Theme.Accent;
            _open.Location = new Point(652, 251);
            _open.Size = new Size(120, 44);
            _open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _open.Click += delegate { OpenUrl(); };
            Controls.Add(_open);
        }

        private void BuildLogCard()
        {
            Controls.Add(MakeLabel("运行日志", 10f, Theme.Text, 28, 320));
            _clearLog.Text = "清空日志";
            _clearLog.Fill = Theme.Card;
            _clearLog.Stroke = Theme.Border;
            _clearLog.Location = new Point(666, 313);
            _clearLog.Size = new Size(106, 30);
            _clearLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _clearLog.Click += delegate { ClearLog(); };
            Controls.Add(_clearLog);
            Panel wrap = new Panel();
            wrap.BackColor = Color.FromArgb(22, 38, 60);
            wrap.Padding = new Padding(16, 14, 16, 14);
            wrap.Location = new Point(28, 351);
            wrap.Size = new Size(744, 258);
            wrap.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(wrap);
            _log.BorderStyle = BorderStyle.None;
            _log.BackColor = wrap.BackColor;
            _log.ForeColor = Color.FromArgb(209, 223, 242);
            _log.Font = new Font(Theme.MonoFont, 9f);
            _log.ReadOnly = true;
            _log.Dock = DockStyle.Fill;
            _log.ScrollBars = RichTextBoxScrollBars.None;
            _log.WordWrap = true;
            _log.DetectUrls = false;
            _log.AccessibleName = "运行日志";
            wrap.Controls.Add(_log);
            _logScroll.Attach(_log);
            _logScroll.BackColor = wrap.BackColor;
            _logScroll.Dock = DockStyle.Right;
            _logScroll.Width = 12;
            wrap.Controls.Add(_logScroll);
            _log.Text = "";
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            _port.Enabled = !busy;
            _start.Enabled = !busy;
            _stop.Enabled = !busy;
            _clean.Enabled = !busy;
            if (busy)
            {
                _start.Visible = false;
                _state.Text = message;
                _state.ForeColor = Theme.Accent;
                _dot.DotColor = Theme.Accent;
                _dot.Invalidate();
                _hint.Text = "正在处理，窗口仍可正常操作";
            }
            else RefreshState();
        }
        // ------------------------------------------------------------ 状态刷新

        private void RefreshState()
        {
            if (IsDisposed) return;
            LoadLogTail();
            if (_busy) return;
            int port = (int)_port.Value;
            bool listening = Ports.IsListening(port);
            string url = listening ? ReadUrl() : null;

            if (_starting && _ownedProcess != null && _ownedProcess.HasExited)
            {
                _starting = false;
                _failure = "启动进程已退出，退出码 " + _ownedProcess.ExitCode;
                AppendLog(_failure + "。请查看上方输出和错误信息。");
            }
            if (_starting && listening && !string.IsNullOrEmpty(url))
            {
                _starting = false;
                AppendLog("服务已就绪 · pid " + _ownedProcess.Id
                    + " · 启动耗时 " + (DateTime.UtcNow - _startTime).TotalSeconds.ToString("0.0") + " 秒");
            }

            _port.Enabled = !_starting;
            _clean.Enabled = !_starting;
            bool canStart = !_starting && !listening;
            _start.Visible = canStart;
            _start.Enabled = canStart;
            _stop.Enabled = _starting || listening;
            if (_starting)
            {
                SetStatus("正在启动服务…", Theme.Accent);
                int seconds = Math.Max(0, (int)(DateTime.UtcNow - _startTime).TotalSeconds);
                _meta.Text = "已等待 " + seconds + " 秒";
                _hint.Text = listening ? "端口已监听，正在等待访问地址；可点击停止服务取消" : "进程仍在运行，持续等待就绪；可点击停止服务取消";
                _url.Text = "";
            }
            else if (listening)
            {
                SetStatus(string.IsNullOrEmpty(url) ? "端口已监听" : "服务运行中", string.IsNullOrEmpty(url) ? Theme.Warn : Theme.Accent);
                int pid = Ports.PidOf(port);
                _meta.Text = pid > 0 ? "PID " + pid : "";
                _hint.Text = string.IsNullOrEmpty(url) ? "尚无访问地址，请查看日志；监听进程不一定是 DSH" : "";
                _url.Text = url ?? "";
            }
            else
            {
                SetStatus(_failure == null ? "服务未启动" : "启动失败", _failure == null ? Theme.TextDim : Theme.Danger);
                _meta.Text = _failure ?? "";
                _hint.Text = _failure == null ? "选择端口，然后启动本地服务" : "进程已经退出，请根据运行日志处理后重试";
                _url.Text = "";
            }
            _copy.Enabled = !string.IsNullOrEmpty(_url.Text);
            _open.Enabled = _copy.Enabled;
        }

        private void SetStatus(string text, Color color)
        {
            _state.Text = text;
            _state.ForeColor = color;
            _dot.DotColor = color;
            _dot.Invalidate();
        }

        // 读取正在写入的文件时，必须允许现有写入句柄继续写入。
        // 限制读取尾部大小，避免长时间运行后日志拖慢界面。
        private static string ReadSharedTail(string path)
        {
            if (!File.Exists(path)) return "";
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            {
                const int limit = 65536;
                bool partial = stream.Length > limit;
                if (partial) stream.Seek(-limit, SeekOrigin.End);
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    if (partial) reader.ReadLine();
                    return reader.ReadToEnd();
                }
            }
        }

        /// <summary>选择当前端口最近的地址，不使用其他端口的旧凭证。</summary>
        private string ReadUrl()
        {
            try
            {
                string output = ReadSharedTail(Paths.LogFile);
                MatchCollection matches = Regex.Matches(output,
                    @"http://127\.0\.0\.1:\d+/\?token=[A-Za-z0-9._~%+\-/=]+");
                string prefix = "http://127.0.0.1:" + (int)_port.Value + "/";
                for (int i = matches.Count - 1; i >= 0; i--)
                    if (matches[i].Value.StartsWith(prefix, StringComparison.Ordinal)) return matches[i].Value;
                return null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private bool WriteTimeline(string channel, string text, StreamWriter expectedWriter = null)
        {
            lock (_timelineLock)
            {
                if (!_ownsTimeline || (expectedWriter != null && !object.ReferenceEquals(expectedWriter, _timelineWriter))) return false;
                try
                {
                    string line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] [" + channel + "] " + text;
                    if (_timelineWriter != null) _timelineWriter.WriteLine(line);
                    else
                    {
                        using (StreamWriter writer = new StreamWriter(new FileStream(Paths.TimelineFile,
                            FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false)))
                            writer.WriteLine(line);
                    }
                    return true;
                }
                catch (IOException) { _ownsTimeline = false; return false; }
                catch (UnauthorizedAccessException) { _ownsTimeline = false; return false; }
            }
        }

        private void AppendLog(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (WriteTimeline("启动器", text)) LoadLogTail();
            else
            {
                LoadLogTail();
                _logBuffer.Append("[").Append(DateTime.Now.ToString("HH:mm:ss.fff"))
                    .Append("] [启动器] ").AppendLine(text.TrimEnd());
                RenderLog();
            }
        }

        // Only append new bytes observed in each snapshot; never re-group existing lines.
        private static string TakeNewText(string current, ref string previous)
        {
            string added;
            if (current.StartsWith(previous, StringComparison.Ordinal)) added = current.Substring(previous.Length);
            else
            {
                string marker = previous.Substring(Math.Max(0, previous.Length - 128));
                int index = marker.Length > 0 ? current.LastIndexOf(marker, StringComparison.Ordinal) : -1;
                added = index >= 0 ? current.Substring(index + marker.Length) : current;
            }
            previous = current;
            return added;
        }

        private void AppendLegacy(string content, string channel)
        {
            if (content.Length == 0) return;
            foreach (string line in content.Replace("\r\n", "\n").Split('\n'))
                if (line.Length > 0) _logBuffer.Append("[").Append(channel).Append("] ").AppendLine(line);
        }

        private void LoadLogTail()
        {
            try
            {
                string timeline = ReadSharedTail(Paths.TimelineFile);
                // For older processes with no journal, exact cross-stream history cannot be recovered.
                // A URL match proves a journal belongs to the same launch, avoiding stale-session logs.
                string url = _ownsTimeline ? null : ReadUrl();
                bool useTimeline = _ownsTimeline || (url != null && timeline.Contains(url));
                if (useTimeline)
                {
                    if (!_usingTimeline)
                    {
                        _usingTimeline = true;
                        _timelineSnapshot = "";
                        _logBuffer.Clear();
                    }
                    _logBuffer.Append(TakeNewText(timeline, ref _timelineSnapshot));
                }
                else
                {
                    if (_usingTimeline)
                    {
                        _usingTimeline = false;
                        _outSnapshot = _errSnapshot = "";
                        _logBuffer.Clear();
                    }
                    AppendLegacy(TakeNewText(ReadSharedTail(Paths.LogFile), ref _outSnapshot), "输出");
                    AppendLegacy(TakeNewText(ReadSharedTail(Paths.ErrFile), ref _errSnapshot), "诊断");
                }
                _lastLogError = null;
            }
            catch (IOException ex) { ShowLogError(ex.Message); }
            catch (UnauthorizedAccessException ex) { ShowLogError(ex.Message); }
            RenderLog();
        }

        private void ShowLogError(string message)
        {
            if (_lastLogError == message) return;
            _lastLogError = message;
            _logBuffer.AppendLine("[日志读取失败] " + message);
        }

        private void ClearLog()
        {
            // Consume current input first so cleared content will not reappear on the next tick.
            // Keep disk logs/URL intact; ongoing output continues after this display boundary.
            LoadLogTail();
            _logBuffer.Clear();
            _log.Clear();
            _log.ScrollToBottom();
        }

        private void RenderLog()
        {
            if (IsDisposed) return;
            if (_logBuffer.Length > 131072)
            {
                int remove = _logBuffer.Length - 98304;
                string prefix = _logBuffer.ToString(0, Math.Min(_logBuffer.Length, remove + 1024));
                int newline = prefix.IndexOf('\n', remove);
                _logBuffer.Remove(0, newline >= 0 ? newline + 1 : remove);
            }
            string text = _logBuffer.ToString();
            if (_log.Text == text) return;
            bool follow = _log.IsAtBottom && _log.SelectionLength == 0;
            Point scroll = _log.ScrollPosition;
            int selection = _log.SelectionStart, length = _log.SelectionLength;
            bool redraw = _log.Visible;
            if (redraw) SendMessage(_log.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            try
            {
                if (text.StartsWith(_log.Text, StringComparison.Ordinal)) _log.AppendText(text.Substring(_log.TextLength));
                else _log.Text = text;
                if (follow)
                {
                    _log.Select(_log.TextLength, 0);
                    _log.ScrollToBottom();
                }
                else
                {
                    selection = Math.Min(selection, _log.TextLength);
                    _log.Select(selection, Math.Min(length, _log.TextLength - selection));
                    _log.ScrollPosition = scroll;
                }
            }
            finally
            {
                if (redraw)
                {
                    SendMessage(_log.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                    _log.Invalidate();
                }
            }
        }
        // ------------------------------------------------------------ 操作

        private void StartServer()
        {
            if (_busy || _starting) return;
            int port = (int)_port.Value;
            if (Ports.IsListening(port)) { RefreshState(); return; }
            string node, workdir;
            CacheHit cache;
            try
            {
                RuntimeSettings settings = RuntimeSettings.Current();
                node = RuntimeDiscovery.FindNode(settings, RuntimeDiscovery.ProbeNode);
                cache = RuntimeDiscovery.FindDsh(settings, node);
                workdir = RuntimeDiscovery.WorkingDirectory(settings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            StreamWriter outWriter = null;
            StreamWriter errWriter = null;
            Process proc = null;
            try
            {
                Directory.CreateDirectory(Paths.DshHome);
                _failure = null;
                _url.Clear();
                _logBuffer.Clear();
                _outSnapshot = _errSnapshot = _timelineSnapshot = "";
                _usingTimeline = false;
                lock (_timelineLock)
                {
                    if (_timelineWriter != null) _timelineWriter.Dispose();
                    _timelineWriter = new StreamWriter(new FileStream(Paths.TimelineFile, FileMode.Create,
                        FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false));
                    _timelineWriter.AutoFlush = true;
                    _ownsTimeline = true;
                }
                _startTime = DateTime.UtcNow;
                AppendLog("启动中…端口 " + port + "。持续等待服务就绪。");
                outWriter = new StreamWriter(new FileStream(Paths.LogFile, FileMode.Create, FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false));
                errWriter = new StreamWriter(new FileStream(Paths.ErrFile, FileMode.Create, FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false));
                outWriter.AutoFlush = true;
                errWriter.AutoFlush = true;
                proc = new Process();
                proc.StartInfo = RuntimeDiscovery.ServerStartInfo(node, cache.Bin, port, workdir,
                    Environment.GetEnvironmentVariable("PATH"));
                StreamWriter stdout = outWriter;
                StreamWriter stderr = errWriter;
                StreamWriter journal = _timelineWriter;
                int streamsOpen = 2;
                Action streamClosed = delegate
                {
                    lock (_timelineLock)
                    {
                        streamsOpen--;
                        if (streamsOpen == 0)
                        {
                            try { journal.Dispose(); } catch (IOException) { }
                            if (object.ReferenceEquals(_timelineWriter, journal)) _timelineWriter = null;
                        }
                    }
                };
                proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null)
                    {
                        try { stdout.Dispose(); } catch (IOException) { }
                        finally { streamClosed(); }
                        return;
                    }
                    WriteTimeline("输出", e.Data, journal);
                    try { stdout.WriteLine(e.Data); } catch (IOException) { } catch (ObjectDisposedException) { }
                };
                proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null)
                    {
                        try { stderr.Dispose(); } catch (IOException) { }
                        finally { streamClosed(); }
                        return;
                    }
                    WriteTimeline("诊断", e.Data, journal);
                    try { stderr.WriteLine(e.Data); } catch (IOException) { } catch (ObjectDisposedException) { }
                };
                proc.Start();
                _ownedProcess = proc;
                _ownedServer = new OwnedServer(proc, port);
                _starting = true;
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                try { File.WriteAllText(Paths.PidFile, proc.Id.ToString()); }
                catch (IOException ex) { AppendLog("无法保存 pid：" + ex.Message); }
                // 不把慢启动当失败。由定时器持续检查进程、日志和端口，可随时停止。
                // 后续 stdout、stderr 与状态写入同一时间线。
            }
            catch (Exception ex)
            {
                bool alive = false;
                try { alive = proc != null && !proc.HasExited; } catch (InvalidOperationException) { }
                _starting = alive;
                if (alive) AppendLog("进程已创建，但初始化发生异常：" + ex.Message);
                else
                {
                    if (outWriter != null) outWriter.Dispose();
                    if (errWriter != null) errWriter.Dispose();
                    if (proc != null) proc.Dispose();
                    lock (_timelineLock)
                    {
                        if (_timelineWriter != null) _timelineWriter.Dispose();
                        _timelineWriter = null;
                    }
                    _failure = "启动失败：" + ex.Message;
                    AppendLog(_failure);
                }
            }
            RefreshState();
        }
        private async Task StopServer()
        {
            if (_busy) return;
            int port = (int)_port.Value;
            OwnedServer owned = _ownedServer;
            if (owned == null || !owned.CanStop(port))
            {
                MessageBox.Show(this, "无法确认此端口的进程由当前启动器启动，已拒绝停止。\r\n"
                    + "其他程序、先前启动器会话或外部启动的 DSH 请在其原终端/管理器中停止。\r\n端口、进程名或旧 pid 文件不能作为安全终止的依据。",
                    "安全保护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RefreshState();
                return;
            }
            int pid = owned.Process.Id;
            if (MessageBox.Show(this, "停止 dsh web（pid " + pid + "）？", "确认",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            bool wasStarting = _starting;
            _starting = false;
            SetBusy(true, "正在停止服务…");
            try
            {
                owned.Stop(port); // Recheck after the confirmation dialog; never kill a port's arbitrary PID.
                await Task.Run(delegate { owned.Process.WaitForExit(5000); });
                for (int i = 0; i < 20; i++)
                {
                    await Task.Delay(150);
                    if (IsDisposed) return;
                    if (!Ports.IsListening(port)) break;
                }
                AppendLog(Ports.IsListening(port) ? "服务尚未停止，请检查进程。" : "已停止");
            }
            catch (Exception ex)
            {
                _starting = wasStarting && _ownedProcess != null && !_ownedProcess.HasExited;
                if (!IsDisposed) AppendLog("停止失败：" + ex.Message);
            }
            finally { if (!IsDisposed) SetBusy(false, ""); }
        }

        /// <summary>General npm caches are shared with unknown/running tools. No safe ownership proof: no deletion.</summary>
        private void CleanCache()
        {
            MessageBox.Show(this, RuntimeDiscovery.CleanupNotice, "清理缓存 · 安全保护",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void CopyUrl()
        {
            if (string.IsNullOrEmpty(_url.Text)) return;
            try
            {
                Clipboard.SetText(_url.Text);
                _copy.Text = "已复制";
                _copyTimer.Stop();
                _copyTimer.Start();
            }
            catch { }
        }

        private void OpenUrl()
        {
            if (string.IsNullOrEmpty(_url.Text)) return;
            try { Process.Start(_url.Text); } catch { }
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
