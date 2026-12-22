// dsh web 启动器
//
// 提供启动/停止、显示带 token 的访问地址、动态更新 DSH/Node 与保守缓存清理。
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
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("DSH Launcher")]
[assembly: AssemblyProduct("DSH Launcher")]
[assembly: AssemblyVersion("0.3.0.0")]
[assembly: AssemblyFileVersion("0.3.0.0")]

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
        public string NodeEngine;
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
        internal const string InstallHelp = "请先安装 Node.js，再在终端执行：\r\nnpm install -g @deepseek-ai/dsh@latest\r\n启动时不会自动安装或下载包；可在启动器内点击“更新 DSH”。";
        internal const string CleanupNotice = "清理旧/废弃的 npx 缓存和启动器管理的旧 DSH runtime；当前版本、已知 MCP 包、个人 profile、账号和共享 npm cacache 均保留。请先停止服务再清理。";

        private sealed class SemanticVersion
        {
            public int Major, Minor, Patch;
            public string[] Pre;
        }

        private static SemanticVersion ParseSemantic(string text, bool allowPartial)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Match match = Regex.Match(text.Trim(), @"^[vV]?(\d+)(?:\.(\d+|[xX*]))?(?:\.(\d+|[xX*]))?(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$");
            if (!match.Success) return null;
            if (!allowPartial && (match.Groups[2].Success == false || match.Groups[3].Success == false
                || Regex.IsMatch(match.Groups[2].Value, @"[xX*]") || Regex.IsMatch(match.Groups[3].Value, @"[xX*]"))) return null;
            int major;
            if (!int.TryParse(match.Groups[1].Value, out major)) return null;
            int minor = 0, patch = 0;
            if (match.Groups[2].Success && Regex.IsMatch(match.Groups[2].Value, @"^\d+$")) int.TryParse(match.Groups[2].Value, out minor);
            if (match.Groups[3].Success && Regex.IsMatch(match.Groups[3].Value, @"^\d+$")) int.TryParse(match.Groups[3].Value, out patch);
            return new SemanticVersion { Major = major, Minor = minor, Patch = patch,
                Pre = match.Groups[4].Success ? match.Groups[4].Value.Split('.') : new string[0] };
        }

        private static int CompareSemantic(SemanticVersion left, SemanticVersion right)
        {
            if (left.Major != right.Major) return left.Major.CompareTo(right.Major);
            if (left.Minor != right.Minor) return left.Minor.CompareTo(right.Minor);
            if (left.Patch != right.Patch) return left.Patch.CompareTo(right.Patch);
            if (left.Pre.Length == 0 || right.Pre.Length == 0)
                return left.Pre.Length == right.Pre.Length ? 0 : (left.Pre.Length == 0 ? 1 : -1);
            for (int i = 0; i < Math.Min(left.Pre.Length, right.Pre.Length); i++)
            {
                int a, b;
                bool na = int.TryParse(left.Pre[i], out a), nb = int.TryParse(right.Pre[i], out b);
                int result = na && nb ? a.CompareTo(b) : (na ? -1 : (nb ? 1 : string.Compare(left.Pre[i], right.Pre[i], StringComparison.Ordinal)));
                if (result != 0) return result;
            }
            return left.Pre.Length.CompareTo(right.Pre.Length);
        }

        internal static int CompareVersions(string left, string right)
        {
            SemanticVersion a = ParseSemantic(left, false), b = ParseSemantic(right, false);
            if (a != null && b != null) return CompareSemantic(a, b);
            if (a != null) return 1;
            if (b != null) return -1;
            return string.Compare(left ?? "", right ?? "", StringComparison.OrdinalIgnoreCase);
        }

        // Supports the common npm engine ranges used by DSH: || alternatives,
        // caret/tilde, >=, >, <=, <, =, exact versions and x ranges.
        internal static bool NodeSatisfies(string nodeVersion, string range)
        {
            if (string.IsNullOrWhiteSpace(range)) return true;
            SemanticVersion version = ParseSemantic(nodeVersion, false);
            if (version == null) return false;
            foreach (string alternative in range.Split(new[] { "||" }, StringSplitOptions.None))
            {
                string group = alternative.Trim();
                if (group.Length == 0) continue;
                bool matches = true;
                foreach (string rawToken in group.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string token = rawToken.Trim();
                    if (token == "*" || token == "x" || token == "X") continue;
                    Match match = Regex.Match(token, @"^(\^|~|>=|<=|>|<|=)?[vV]?(\d+|[xX*])(?:\.(\d+|[xX*]))?(?:\.(\d+|[xX*]))?(?:-([0-9A-Za-z.-]+))?$");
                    if (!match.Success) { matches = false; break; }
                    string op = match.Groups[1].Value;
                    if (match.Groups[2].Value == "x" || match.Groups[2].Value == "X" || match.Groups[2].Value == "*") continue;
                    SemanticVersion lower = ParseSemantic(token.Substring(op.Length), true);
                    if (lower == null) { matches = false; break; }
                    bool hasMinor = match.Groups[3].Success && Regex.IsMatch(match.Groups[3].Value, @"^\d+$");
                    bool hasPatch = match.Groups[4].Success && Regex.IsMatch(match.Groups[4].Value, @"^\d+$");
                    int cmp = CompareSemantic(version, lower);
                    if (op == ">=") matches = cmp >= 0;
                    else if (op == ">") matches = cmp > 0;
                    else if (op == "<=") matches = cmp <= 0;
                    else if (op == "<") matches = cmp < 0;
                    else if (op == "^")
                    {
                        int upperMajor, upperMinor = 0, upperPatch = 0;
                        if (lower.Major > 0) upperMajor = lower.Major + 1;
                        else if (!hasMinor) upperMajor = 1;
                        else if (lower.Minor > 0 || !hasPatch) { upperMajor = 0; upperMinor = lower.Minor + 1; }
                        else { upperMajor = 0; upperPatch = lower.Patch + 1; }
                        SemanticVersion upper = new SemanticVersion { Major = upperMajor, Minor = upperMinor, Patch = upperPatch, Pre = new string[0] };
                        matches = cmp >= 0 && CompareSemantic(version, upper) < 0;
                    }
                    else if (op == "~")
                    {
                        SemanticVersion upper = !hasMinor
                            ? new SemanticVersion { Major = lower.Major + 1, Minor = 0, Patch = 0, Pre = new string[0] }
                            : new SemanticVersion { Major = lower.Major, Minor = lower.Minor + 1, Patch = 0, Pre = new string[0] };
                        matches = cmp >= 0 && CompareSemantic(version, upper) < 0;
                    }
                    else if (op == "=" || (!hasMinor && !hasPatch))
                    {
                        if (!hasMinor && !hasPatch)
                        {
                            SemanticVersion upper = new SemanticVersion { Major = lower.Major + 1, Minor = 0, Patch = 0, Pre = new string[0] };
                            matches = cmp >= 0 && CompareSemantic(version, upper) < 0;
                        }
                        else if (!hasPatch)
                        {
                            SemanticVersion upper = new SemanticVersion { Major = lower.Major, Minor = lower.Minor + 1, Patch = 0, Pre = new string[0] };
                            matches = cmp >= 0 && CompareSemantic(version, upper) < 0;
                        }
                        else matches = cmp == 0;
                    }
                    else matches = cmp == 0;
                    if (!matches) break;
                }
                if (matches) return true;
            }
            return false;
        }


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

            bool foundOld = false;
            // An explicit running-runtime hint stays authoritative; other discovery
            // picks the highest installed compatible version instead of PATH order.
            string hint = settings.Env("DSH_NODE_EXECUTABLE");
            if (!string.IsNullOrEmpty(hint))
            {
                try
                {
                    string hintedPath = AbsolutePath(hint, "DSH_NODE_EXECUTABLE");
                    if (File.Exists(hintedPath))
                    {
                        string hintedVersion = probe(hintedPath);
                        if (SupportedNodeVersion(hintedVersion)) return hintedPath;
                        foundOld = true;
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                        || ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException)) throw;
                }
            }
            List<string> candidates = NodeCandidates(settings);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string best = null, bestVersion = null;
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                try
                {
                    string path = AbsolutePath(candidate, "Node 路径");
                    if (!seen.Add(path) || !File.Exists(path)) continue;
                    string version = probe(path);
                    if (SupportedNodeVersion(version))
                    {
                        if (best == null || CompareVersions(version, bestVersion) > 0)
                        {
                            best = path;
                            bestVersion = version;
                        }
                    }
                    else foundOld = true;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                        || ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException)) throw;
                }
            }
            if (best != null) return best;
            throw new InvalidOperationException((foundOld ? "检测到 Node，但没有可运行的 >=24.9.0 版本。" : "未找到可运行的 Node.js >=24.9.0。")
                + "\r\n可用 DSH_LAUNCHER_NODE 指定已安装 node.exe 的绝对路径。\r\n" + InstallHelp);
        }

        private static List<string> NodeCandidates(RuntimeSettings settings)
        {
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
            return candidates;
        }

        internal static string FindCompatibleNode(RuntimeSettings settings, Func<string, string> probe, string range)
        {
            string explicitNode = settings.Env("DSH_LAUNCHER_NODE");
            if (!string.IsNullOrEmpty(explicitNode))
            {
                string path = AbsolutePath(explicitNode, "DSH_LAUNCHER_NODE");
                string version = null;
                if (File.Exists(path))
                {
                    try { version = probe(path); }
                    catch { version = null; }
                }
                if (!SupportedNodeVersion(version))
                    throw new InvalidOperationException("DSH_LAUNCHER_NODE 不是可运行且满足基础要求的 Node。");
                if (!NodeSatisfies(version, range))
                    throw new InvalidOperationException("DSH_LAUNCHER_NODE 的 Node " + version + " 不满足此 DSH 版本要求的 engines.node：" + range + "。请升级 Node 或取消 DSH_LAUNCHER_NODE 覆盖。");
                return path;
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string best = null, bestVersion = null;
            foreach (string candidate in NodeCandidates(settings))
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                try
                {
                    string path = AbsolutePath(candidate, "Node 路径");
                    if (!seen.Add(path) || !File.Exists(path)) continue;
                    string version = probe(path);
                    if (!SupportedNodeVersion(version) || !NodeSatisfies(version, range)) continue;
                    if (best == null || CompareVersions(version, bestVersion) > 0)
                    {
                        best = path;
                        bestVersion = version;
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                        || ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException)) throw;
                }
            }
            if (best == null)
                throw new InvalidOperationException("未找到满足此 DSH 版本 engines.node 的 Node：" + (string.IsNullOrEmpty(range) ? ">=24.9.0" : range)
                    + "。请先升级 Node（例如 fnm install 24 或 nvm install 24，安装最新的 Node 24 LTS/更新版本），再重试。");
            return best;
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

        internal static string ManagedRoot(RuntimeSettings settings)
        {
            return Path.Combine(settings.LocalData, "dsh-launcher", "versions");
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
            string runtime = settings.Env("DSH_LAUNCHER_RUNTIME");
            if (!string.IsNullOrEmpty(runtime))
            {
                runtime = AbsolutePath(runtime, "DSH_LAUNCHER_RUNTIME");
                CacheHit explicitHit = ReadPackage(Path.Combine(runtime, @"node_modules\@deepseek-ai\dsh"));
                if (explicitHit != null) return explicitHit;
                explicitHit = ReadPackage(runtime);
                if (explicitHit != null) return explicitHit;
                throw new InvalidOperationException("DSH_LAUNCHER_RUNTIME 中未找到有效的 @deepseek-ai/dsh（需含 package.json 与 lib\\bin.js）。");
            }
            CacheHit managed = FindManaged(settings);
            if (managed != null) return managed;

            CacheHit best = null;
            List<string> roots = new List<string> {
                Path.Combine(settings.AppData, @"npm\node_modules\@deepseek-ai\dsh"),
                Join(settings.Env("npm_config_prefix"), @"node_modules\@deepseek-ai\dsh"),
                Path.Combine(settings.Home, @".dsh\runtime\node_modules\@deepseek-ai\dsh"),
                settings.Env("DSH_INSTALL_DIR"),
            };
            if (!string.IsNullOrEmpty(node)) roots.Add(Path.Combine(Path.GetDirectoryName(node), @"node_modules\@deepseek-ai\dsh"));
            foreach (string root in roots) Consider(ReadPackage(root), ref best);
            foreach (string cache in new[] { settings.Env("npm_config_cache"), Path.Combine(settings.LocalData, "npm-cache") })
            {
                if (string.IsNullOrEmpty(cache)) continue;
                foreach (string dir in Directories(Path.Combine(cache, "_npx")))
                    Consider(ReadPackage(Path.Combine(dir, @"node_modules\@deepseek-ai\dsh")), ref best);
            }
            if (best != null) return best;
            throw new InvalidOperationException("未找到已安装的 DSH（全局 npm、用户 runtime、启动器管理版本或当前 npm 缓存）。\r\n"
                + InstallHelp + "\r\n自定义安装可用 DSH_LAUNCHER_DSH_BIN 指定 lib\\bin.js 的绝对路径。");
        }

        private static void Consider(CacheHit hit, ref CacheHit best)
        {
            if (hit == null) return;
            if (best == null) { best = hit; return; }
            int comparison = CompareVersions(hit.Version, best.Version);
            if (comparison > 0 || (comparison == 0 && hit.Time > best.Time)) best = hit;
        }

        internal static CacheHit FindManaged(RuntimeSettings settings)
        {
            string root = ManagedRoot(settings);
            if (!Directory.Exists(root)) return null;
            CacheHit best = null;
            foreach (string directory in Directories(root))
            {
                string name = Path.GetFileName(directory);
                if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal)) continue;
                Consider(ReadPackage(Path.Combine(directory, @"node_modules\@deepseek-ai\dsh")), ref best);
            }
            return best;
        }

        internal static CacheHit ReadPackage(string directory)
        {
            if (string.IsNullOrEmpty(directory)) return null;
            try
            {
                directory = AbsolutePath(directory, "DSH 安装目录");
                string manifest = Path.Combine(directory, "package.json");
                string bin = Path.Combine(directory, @"lib\bin.js");
                if (!File.Exists(bin) || !File.Exists(manifest) || new FileInfo(manifest).Length > 1024 * 1024) return null;
                string json = File.ReadAllText(manifest);
                Dictionary<string, string> metadata = ManifestStrings.Read(json);
                string name, version;
                if (!metadata.TryGetValue("name", out name) || name != Paths.PackageName
                    || !metadata.TryGetValue("version", out version) || string.IsNullOrWhiteSpace(version)) return null;
                string engine = null;
                try { engine = ManifestStrings.ReadNestedString(json, "engines", "node"); }
                catch (FormatException) { engine = null; }
                return new CacheHit { Dir = directory, Bin = bin, Version = version, NodeEngine = engine,
                    Time = File.GetLastWriteTimeUtc(manifest) };
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
        }
    }

    sealed class RuntimeToolResult
    {
        public int ExitCode;
        public string Output = "";
        public string Error = "";
    }

    sealed class DshReleaseInfo
    {
        public string Version;
        public string NodeEngine;
    }

    sealed class RuntimeUpdateOutcome
    {
        public bool Updated;
        public string Version;
        public string PreviousVersion;
        public string Bin;
        public bool NodeInstalled;
        public string NodeVersion;
    }

    // Explicit user-triggered updater: resolves npm's latest tag, checks the package's
    // Node requirement, installs into a versioned user runtime and never touches profiles.
    static class RuntimeUpdater
    {
        internal static string VersionsRoot(RuntimeSettings settings)
        {
            return Path.Combine(settings.LocalData, "dsh-launcher", "versions");
        }

        internal static string FindFnmExecutable(RuntimeSettings settings)
        {
            string configured = settings.Env("DSH_LAUNCHER_FNM");
            if (!string.IsNullOrEmpty(configured))
            {
                string explicitPath = RuntimeDiscovery.AbsolutePath(configured, "DSH_LAUNCHER_FNM");
                if (!File.Exists(explicitPath)) throw new InvalidOperationException("DSH_LAUNCHER_FNM 不存在：" + explicitPath);
                return explicitPath;
            }
            List<string> candidates = new List<string>();
            foreach (string entry in (settings.Env("PATH") ?? "").Split(';'))
            {
                string directory = entry.Trim().Trim('"');
                if (directory.Length > 0) candidates.Add(Path.Combine(directory, "fnm.exe"));
            }
            foreach (string root in new[] { settings.Env("FNM_DIR"), Path.Combine(settings.AppData, "fnm"),
                Path.Combine(settings.LocalData, "fnm"), Path.Combine(settings.Home, ".fnm") })
            {
                if (!string.IsNullOrEmpty(root)) candidates.Add(Path.Combine(root, "fnm.exe"));
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                try
                {
                    string path = RuntimeDiscovery.AbsolutePath(candidate, "fnm 路径");
                    if (seen.Add(path) && File.Exists(path)) return path;
                }
                catch (Exception) { }
            }
            throw new InvalidOperationException("未找到 fnm（fnm.exe）。请确保 fnm 在 PATH 中，或用 DSH_LAUNCHER_FNM 指定 fnm.exe 的绝对路径。");
        }

        private static List<string> CompatibleNodeSpecs(string engineRange)
        {
            List<string> specs = new List<string>();
            foreach (Match match in Regex.Matches(engineRange ?? "", @"(?<![\w.])(?:\^|~|>=|>|=)?\s*v?(\d+)"))
            {
                int major;
                if (!int.TryParse(match.Groups[1].Value, out major) || major <= 0) continue;
                string spec = major.ToString();
                if (!specs.Contains(spec)) specs.Add(spec);
            }
            specs.Sort(delegate(string left, string right) { return int.Parse(left).CompareTo(int.Parse(right)); });
            if (specs.Count == 0) specs.Add("--lts");
            return specs;
        }

        private static string InstallNodeWithFnm(RuntimeSettings settings, string engineRange,
            Func<ProcessStartInfo, RuntimeToolResult> run, Func<string, string> probe, out string installedVersion)
        {
            string fnm = FindFnmExecutable(settings);
            string lastError = "";
            foreach (string spec in CompatibleNodeSpecs(engineRange))
            {
                ProcessStartInfo info = new ProcessStartInfo(fnm)
                {
                    Arguments = "install " + spec,
                    WorkingDirectory = settings.Home,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                info.EnvironmentVariables["PATH"] = Path.GetDirectoryName(fnm) + ";" + (settings.Env("PATH") ?? "");
                RuntimeToolResult result = run(info);
                if (result.ExitCode != 0)
                {
                    lastError = "fnm install " + spec + " 失败（" + ToolFailure(result) + "）";
                    continue;
                }
                try
                {
                    string node = RuntimeDiscovery.FindCompatibleNode(settings, probe, engineRange);
                    installedVersion = probe(node);
                    return node;
                }
                catch (InvalidOperationException ex) { lastError = ex.Message; }
            }
            throw new InvalidOperationException("通过 fnm 没有找到或安装到满足 DSH 要求的 Node：" + engineRange
                + "。" + (string.IsNullOrEmpty(lastError) ? "" : "最后一次错误：" + lastError));
        }

        internal static string FindNpmCli(RuntimeSettings settings, string node)
        {
            string configured = settings.Env("DSH_LAUNCHER_NPM_CLI");
            if (!string.IsNullOrEmpty(configured))
            {
                string explicitPath = RuntimeDiscovery.AbsolutePath(configured, "DSH_LAUNCHER_NPM_CLI");
                if (!File.Exists(explicitPath)) throw new InvalidOperationException("DSH_LAUNCHER_NPM_CLI 不存在：" + explicitPath);
                return explicitPath;
            }
            string directory = Path.GetDirectoryName(node);
            string[] candidates = {
                Path.Combine(directory, @"node_modules\npm\bin\npm-cli.js"),
                Path.GetFullPath(Path.Combine(directory, @"..\lib\node_modules\npm\bin\npm-cli.js")),
                Path.GetFullPath(Path.Combine(directory, @"..\node_modules\npm\bin\npm-cli.js")),
            };
            foreach (string candidate in candidates)
                if (File.Exists(candidate)) return candidate;
            throw new InvalidOperationException("未找到所选 Node 自带的 npm（node_modules\\npm\\bin\\npm-cli.js）。请重新安装包含 npm 的 Node，或用 DSH_LAUNCHER_NPM_CLI 指定 npm-cli.js 的绝对路径。");
        }

        private static ProcessStartInfo ToolStart(RuntimeSettings settings, string node, string npmCli, string arguments, string workdir)
        {
            ProcessStartInfo info = new ProcessStartInfo(node)
            {
                Arguments = "\"" + npmCli + "\" " + arguments,
                WorkingDirectory = workdir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            info.EnvironmentVariables["ELECTRON_RUN_AS_NODE"] = "1";
            info.EnvironmentVariables["PATH"] = Path.GetDirectoryName(node) + ";" + (settings.Env("PATH") ?? "");
            info.EnvironmentVariables["npm_config_audit"] = "false";
            info.EnvironmentVariables["npm_config_fund"] = "false";
            info.EnvironmentVariables["npm_config_update_notifier"] = "false";
            try { info.EnvironmentVariables.Remove("NODE_OPTIONS"); } catch (ArgumentException) { }
            return info;
        }

        internal static RuntimeToolResult RunProcess(ProcessStartInfo info)
        {
            return RunProcess(info, null);
        }

        internal static RuntimeToolResult RunProcess(ProcessStartInfo info, Action<string> onLine)
        {
            using (Process process = new Process { StartInfo = info })
            {
                StringBuilder stdout = new StringBuilder();
                StringBuilder stderr = new StringBuilder();
                object sync = new object();
                using (System.Threading.CountdownEvent eof = new System.Threading.CountdownEvent(2))
                {
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) { try { eof.Signal(); } catch (ObjectDisposedException) { } return; }
                        lock (sync) stdout.AppendLine(e.Data);
                        if (onLine != null) onLine(e.Data);
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) { try { eof.Signal(); } catch (ObjectDisposedException) { } return; }
                        lock (sync) stderr.AppendLine(e.Data);
                        if (onLine != null) onLine(e.Data);
                    };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(600000))
                    {
                        try { process.Kill(); process.WaitForExit(3000); } catch (InvalidOperationException) { }
                        return new RuntimeToolResult { ExitCode = -1, Error = "npm 进程超过 10 分钟未完成，已终止。" };
                    }
                    // Direct process already exited: wait briefly for stream EOF without hanging
                    // forever if a detached grandchild inherited a pipe handle.
                    if (!eof.Wait(5000))
                    {
                        try { process.CancelOutputRead(); } catch (InvalidOperationException) { }
                        try { process.CancelErrorRead(); } catch (InvalidOperationException) { }
                    }
                    lock (sync)
                    {
                        return new RuntimeToolResult { ExitCode = process.ExitCode, Output = stdout.ToString(), Error = stderr.ToString() };
                    }
                }
            }
        }

        private static string ToolFailure(RuntimeToolResult result)
        {
            string text = ((result.Error ?? "") + "\r\n" + (result.Output ?? "")).Trim();
            if (text.Length > 1200) text = text.Substring(text.Length - 1200);
            return "退出码 " + result.ExitCode + (text.Length > 0 ? "：" + text : "");
        }

        internal static DshReleaseInfo FetchLatest(RuntimeSettings settings, string node, Func<ProcessStartInfo, RuntimeToolResult> run)
        {
            string npm = FindNpmCli(settings, node);
            RuntimeToolResult result = run(ToolStart(settings, node, npm,
                "view \"@deepseek-ai/dsh@latest\" version \"engines.node\" --json", Path.GetDirectoryName(node)));
            if (result.ExitCode != 0)
                throw new InvalidOperationException("无法查询 npm 最新版 DSH（" + ToolFailure(result) + "）。请检查网络和 npm registry 配置。");
            Dictionary<string, string> fields;
            try { fields = ManifestStrings.Read((result.Output ?? "").Trim()); }
            catch (FormatException) { throw new InvalidOperationException("npm 返回的最新版 DSH 元数据无法解析。"); }
            string version, engine;
            if (!fields.TryGetValue("version", out version) || !Regex.IsMatch(version ?? "", @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$"))
                throw new InvalidOperationException("npm 返回了无效的 DSH 版本：" + (version ?? "(空)"));
            fields.TryGetValue("engines.node", out engine);
            return new DshReleaseInfo { Version = version, NodeEngine = engine ?? "" };
        }

        internal static RuntimeUpdateOutcome UpdateToLatest(RuntimeSettings settings, Func<string, string> probe,
            Func<ProcessStartInfo, RuntimeToolResult> run)
        {
            return UpdateToLatest(settings, probe, run, null);
        }

        private static void CleanupStaleStaging(string root, Action<string> log)
        {
            if (!Directory.Exists(root)) return;
            try
            {
                foreach (string dir in Directory.GetDirectories(root, ".staging-*"))
                {
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                        Directory.Delete(dir, true);
                        if (log != null) log("已清理上次未完成的暂存目录：" + Path.GetFileName(dir));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void MoveDirectoryWithRetry(string source, string destination)
        {
            for (int attempt = 0; attempt < 15; attempt++)
            {
                try
                {
                    Directory.Move(source, destination);
                    return;
                }
                catch (IOException)
                {
                    if (attempt == 14) throw;
                    System.Threading.Thread.Sleep(500);
                }
                catch (UnauthorizedAccessException)
                {
                    if (attempt == 14) throw;
                    System.Threading.Thread.Sleep(500);
                }
            }
        }

        internal static RuntimeUpdateOutcome UpdateToLatest(RuntimeSettings settings, Func<string, string> probe,
            Func<ProcessStartInfo, RuntimeToolResult> run, Action<string> log)
        {
            if (!string.IsNullOrEmpty(settings.Env("DSH_LAUNCHER_DSH_BIN"))
                || !string.IsNullOrEmpty(settings.Env("DSH_LAUNCHER_RUNTIME")))
                throw new InvalidOperationException("已设置显式 DSH 路径覆盖，启动器不会替换它。请取消 DSH_LAUNCHER_DSH_BIN / DSH_LAUNCHER_RUNTIME 后使用更新，或自行更新该路径对应的安装。");
            if (log != null) log("正在检测本机 Node 环境…");
            string discoveryNode = RuntimeDiscovery.FindNode(settings, probe);
            if (log != null) log("使用 Node 查询 npm 上 @deepseek-ai/dsh@latest…");
            DshReleaseInfo latest = FetchLatest(settings, discoveryNode, run);
            if (log != null) log("npm 最新版本：" + latest.Version
                + (string.IsNullOrEmpty(latest.NodeEngine) ? "" : "（要求 Node " + latest.NodeEngine + "）"));
            string node;
            bool nodeInstalled = false;
            try
            {
                node = RuntimeDiscovery.FindCompatibleNode(settings, probe, latest.NodeEngine);
            }
            catch (InvalidOperationException)
            {
                if (!string.IsNullOrEmpty(settings.Env("DSH_LAUNCHER_NODE")))
                    throw new InvalidOperationException("DSH_LAUNCHER_NODE 指向的 Node 不满足最新版 DSH 的 engines.node：" + latest.NodeEngine
                        + "。请升级该 Node，或取消 DSH_LAUNCHER_NODE 覆盖后再使用自动更新。");
                if (log != null) log("本机现有 Node 不满足要求，正在通过 fnm 安装兼容版本…");
                string installedNodeVersion;
                node = InstallNodeWithFnm(settings, latest.NodeEngine, run, probe, out installedNodeVersion);
                nodeInstalled = true;
                if (log != null) log("fnm 已安装并选用 Node " + installedNodeVersion);
            }
            string nodeVersion = probe(node);
            string npm = FindNpmCli(settings, node);
            CacheHit current = null;
            try { current = RuntimeDiscovery.FindDsh(settings, discoveryNode); }
            catch (InvalidOperationException) { }
            if (current != null && RuntimeDiscovery.CompareVersions(current.Version, latest.Version) == 0)
            {
                return new RuntimeUpdateOutcome { Updated = false, Version = current.Version,
                    PreviousVersion = current.Version, Bin = current.Bin, NodeInstalled = nodeInstalled, NodeVersion = nodeVersion };
            }
            string root = VersionsRoot(settings);
            Directory.CreateDirectory(root);
            CleanupStaleStaging(root, log);
            string final = Path.Combine(root, latest.Version);
            if (Directory.Exists(final))
            {
                CacheHit existing = RuntimeDiscovery.ReadPackage(Path.Combine(final, @"node_modules\@deepseek-ai\dsh"));
                if (existing != null && (string.IsNullOrEmpty(existing.NodeEngine) || RuntimeDiscovery.NodeSatisfies(nodeVersion, existing.NodeEngine)))
                {
                    if (log != null) log("检测到目标版本目录已就绪：" + existing.Version);
                    return new RuntimeUpdateOutcome { Updated = true, Version = existing.Version,
                        PreviousVersion = current != null ? current.Version : "未安装", Bin = existing.Bin,
                        NodeInstalled = nodeInstalled, NodeVersion = nodeVersion };
                }
                try { Directory.Delete(final, true); }
                catch (Exception ex) { throw new InvalidOperationException("目标版本目录已存在且不完整，无法清理：" + final + "（" + ex.Message + "）"); }
            }
            string staging = Path.Combine(root, ".staging-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                try { File.SetAttributes(staging, File.GetAttributes(staging) | FileAttributes.NotContentIndexed); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (log != null) log("正在下载并安装 @deepseek-ai/dsh@" + latest.Version + "（使用 Node " + nodeVersion + "），请稍候…");
                string installArgs = "install --prefix \"" + staging + "\" --no-save --package-lock=false --no-audit --no-fund --omit=dev \"@deepseek-ai/dsh@latest\"";
                RuntimeToolResult result = run(ToolStart(settings, node, npm, installArgs, staging));
                if (result.ExitCode != 0)
                    throw new InvalidOperationException("DSH 更新失败（npm " + ToolFailure(result) + "）。原有版本保持不变。");
                if (log != null) log("npm 下载安装完成，正在校验安装完整性…");
                CacheHit installed = RuntimeDiscovery.ReadPackage(Path.Combine(staging, @"node_modules\@deepseek-ai\dsh"));
                if (installed == null)
                    throw new InvalidOperationException("npm 已完成，但没有找到有效的 @deepseek-ai/dsh 安装。原有版本保持不变。");
                if (!string.IsNullOrEmpty(installed.NodeEngine) && !RuntimeDiscovery.NodeSatisfies(probe(node), installed.NodeEngine))
                    throw new InvalidOperationException("已下载的 DSH 要求 Node " + installed.NodeEngine + "，当前 Node 不满足。原有版本保持不变。");
                if (!Regex.IsMatch(installed.Version ?? "", @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$"))
                    throw new InvalidOperationException("安装包版本号包含不支持的字符，拒绝写入运行时目录。");
                final = Path.Combine(root, installed.Version);
                if (Directory.Exists(final))
                {
                    CacheHit existing = RuntimeDiscovery.ReadPackage(Path.Combine(final, @"node_modules\@deepseek-ai\dsh"));
                    if (existing == null) throw new InvalidOperationException("目标运行时目录已存在但不完整：" + final);
                    Directory.Delete(staging, true);
                    installed = existing;
                }
                else MoveDirectoryWithRetry(staging, final);
                return new RuntimeUpdateOutcome { Updated = true, Version = installed.Version,
                    PreviousVersion = current != null ? current.Version : "未安装", Bin = installed.Bin,
                    NodeInstalled = nodeInstalled, NodeVersion = nodeVersion };
            }
            catch
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        internal static string Describe(RuntimeUpdateOutcome outcome)
        {
            if (outcome == null) return "";
            string nodeMessage = outcome.NodeInstalled
                ? "\r\n已通过 fnm 安装并选用兼容的 Node " + outcome.NodeVersion + "。" : "";
            if (!outcome.Updated)
                return "DSH 已是最新版本：" + outcome.Version + "，无需更新。" + nodeMessage;
            return "DSH 已从 " + outcome.PreviousVersion + " 更新到 " + outcome.Version
                + "。新版位于当前用户的独立 runtime，下次启动服务时生效；个人 profile 未改动。" + nodeMessage;
        }
    }

    sealed class CacheCleanupItem
    {
        public string Path;
        public string AllowedRoot;
        public string Label;
        public long Bytes;
    }

    sealed class CacheCleanupPlan
    {
        public readonly List<CacheCleanupItem> Items = new List<CacheCleanupItem>();
        public long TotalBytes;
        public string SelectedVersion = "";
        public int SkippedUnsafe;
    }

    sealed class CacheCleanupResult
    {
        public int Deleted;
        public int Skipped;
        public long FreedBytes;
    }

    // Conservative cleanup: only obsolete DSH versions and abandoned launcher staging.
    // The selected DSH version, other MCP/npm packages, profiles and shared npm cacache stay intact.
    static class RuntimeCache
    {
        internal static CacheCleanupPlan FindCleanup(RuntimeSettings settings)
        {
            CacheCleanupPlan plan = new CacheCleanupPlan();
            CacheHit selected = null;
            try { selected = RuntimeDiscovery.FindDsh(settings, null); }
            catch (InvalidOperationException) { }
            plan.SelectedVersion = selected != null ? selected.Version : "";
            string managedRoot = RuntimeUpdater.VersionsRoot(settings);
            foreach (string directory in SafeDirectories(managedRoot))
            {
                string name = Path.GetFileName(directory);
                if (name.StartsWith(".staging-", StringComparison.Ordinal))
                {
                    AddIfSafe(plan, managedRoot, directory, "未完成的更新暂存", false);
                    continue;
                }
                CacheHit hit = RuntimeDiscovery.ReadPackage(Path.Combine(directory, @"node_modules\@deepseek-ai\dsh"));
                if (hit == null || selected == null) continue;
                if (RuntimeDiscovery.CompareVersions(hit.Version, selected.Version) < 0
                    && !SameDirectory(hit.Dir, selected.Dir))
                    AddIfSafe(plan, managedRoot, directory, "旧 DSH " + hit.Version + "（启动器 runtime）", true);
            }
            foreach (string cache in new[] { settings.Env("npm_config_cache"), Path.Combine(settings.LocalData, "npm-cache") })
            {
                if (string.IsNullOrEmpty(cache)) continue;
                string npxRoot = Path.Combine(cache, "_npx");
                foreach (string directory in SafeDirectories(npxRoot))
                {
                    CacheHit hit = RuntimeDiscovery.ReadPackage(Path.Combine(directory, @"node_modules\@deepseek-ai\dsh"));
                    if (hit != null)
                    {
                        if (selected != null && RuntimeDiscovery.CompareVersions(hit.Version, selected.Version) < 0
                            && !IsSameOrInside(directory, selected.Dir))
                            AddIfSafe(plan, npxRoot, directory, "旧 DSH " + hit.Version + "（npx 缓存）", true);
                        else if (selected == null) { /* keep DSH when its selected version is unknown */ }
                        continue;
                    }
                    List<string> names = InstalledNpxPackages(directory);
                    if (names.Count == 0 || ContainsProtectedPackage(names)) continue;
                    string summary = string.Join(", ", names.ToArray());
                    if (summary.Length > 60) summary = summary.Substring(0, 57) + "…";
                    AddIfSafe(plan, npxRoot, directory, "npx 缓存（" + summary + "）", true);
                }
            }
            plan.Items.Sort(delegate(CacheCleanupItem left, CacheCleanupItem right) { return right.Bytes.CompareTo(left.Bytes); });
            return plan;
        }

        private static readonly string[] ProtectedPackageHints = {
            "@deepseek-ai/dsh", "@modelcontextprotocol/", "mcp", "ssh-mcp-server", "server-memory", "server-github",
            "server-filesystem", "server-sequential-thinking", "context7-mcp", "mcp-server-mysql", "magpie", "server-playwright"
        };

        private static List<string> InstalledNpxPackages(string directory)
        {
            List<string> names = new List<string>();
            try
            {
                string modules = Path.Combine(directory, "node_modules");
                if (!Directory.Exists(modules)) return names;
                foreach (string folder in Directory.GetDirectories(modules))
                {
                    try
                    {
                        string name = Path.GetFileName(folder);
                        if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                        if (name.StartsWith("@", StringComparison.Ordinal))
                        {
                            foreach (string child in Directory.GetDirectories(folder))
                                if (File.Exists(Path.Combine(child, "package.json")))
                                    names.Add(name + "/" + Path.GetFileName(child));
                        }
                        else if (File.Exists(Path.Combine(folder, "package.json"))) names.Add(name);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (ArgumentException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            return names;
        }

        private static bool ContainsProtectedPackage(List<string> names)
        {
            foreach (string name in names)
                foreach (string hint in ProtectedPackageHints)
                    if (name.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static void AddIfSafe(CacheCleanupPlan plan, string allowedRoot, string directory, string label, bool requireDirectChild)
        {
            if (requireDirectChild && !IsDirectChild(allowedRoot, directory)) return;
            if (!IsDirectChild(allowedRoot, directory) || ContainsReparsePoint(directory))
            {
                plan.SkippedUnsafe++;
                return;
            }
            long bytes = DirectorySize(directory);
            plan.Items.Add(new CacheCleanupItem { Path = directory, AllowedRoot = allowedRoot, Label = label, Bytes = bytes });
            plan.TotalBytes += bytes;
        }

        internal static CacheCleanupResult Delete(CacheCleanupPlan plan)
        {
            CacheCleanupResult result = new CacheCleanupResult();
            foreach (CacheCleanupItem item in plan.Items)
            {
                if (!IsDirectChild(item.AllowedRoot, item.Path) || ContainsReparsePoint(item.Path))
                {
                    result.Skipped++;
                    continue;
                }
                try
                {
                    Directory.Delete(item.Path, true);
                    result.Deleted++;
                    result.FreedBytes += item.Bytes;
                }
                catch (IOException) { result.Skipped++; }
                catch (UnauthorizedAccessException) { result.Skipped++; }
            }
            return result;
        }

        private static string[] SafeDirectories(string root)
        {
            try
            {
                if (!Directory.Exists(root)) return new string[0];
                return Directory.GetDirectories(root);
            }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
            catch (ArgumentException) { return new string[0]; }
        }

        private static bool IsDirectChild(string root, string path)
        {
            try
            {
                string parent = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string child = Path.GetFullPath(path);
                return string.Equals(Path.GetDirectoryName(child), parent, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(parent, child, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static bool IsSameOrInside(string directory, string packageDirectory)
        {
            try
            {
                string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return Path.GetFullPath(packageDirectory).StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return true; }
        }

        private static bool SameDirectory(string left, string right)
        {
            try { return string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return true; }
        }

        private static bool ContainsReparsePoint(string path)
        {
            try
            {
                Stack<string> pending = new Stack<string>();
                pending.Push(path);
                while (pending.Count > 0)
                {
                    string current = pending.Pop();
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
                    if ((File.GetAttributes(current) & FileAttributes.Directory) == 0) continue;
                    foreach (string file in Directory.GetFiles(current))
                        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return true;
                    foreach (string directory in Directory.GetDirectories(current)) pending.Push(directory);
                }
                return false;
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
            catch (ArgumentException) { return true; }
        }

        private static long DirectorySize(string path)
        {
            long total = 0;
            try
            {
                Stack<string> pending = new Stack<string>();
                pending.Push(path);
                while (pending.Count > 0)
                {
                    string current = pending.Pop();
                    foreach (string file in Directory.GetFiles(current))
                        try { total += new FileInfo(file).Length; } catch (IOException) { }
                    foreach (string directory in Directory.GetDirectories(current)) pending.Push(directory);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return total;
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

        private string NestedObjectString(string key)
        {
            string result = null;
            Need('{');
            if (!Take('}'))
            {
                do
                {
                    string name = String(); Need(':');
                    string value = Value(0);
                    if (name == key) result = value;
                } while (Take(','));
                Need('}');
            }
            return result;
        }

        internal static string ReadNestedString(string json, string parent, string key)
        {
            ManifestStrings reader = new ManifestStrings(json);
            string result = null;
            reader.Need('{');
            if (!reader.Take('}'))
            {
                do
                {
                    string name = reader.String(); reader.Need(':');
                    if (name == parent) result = reader.NestedObjectString(key);
                    else reader.Value(0);
                } while (reader.Take(','));
                reader.Need('}');
            }
            reader.Space();
            if (reader.pos != json.Length) throw new FormatException();
            return result;
        }
    }

    sealed class LauncherReleaseInfo
    {
        public string Version;
        public string Title;
        public string HtmlUrl;
        public bool HasUpdate;
    }

    // Checks GitHub Releases for a newer dsh-launcher release without touching user data.
    static class LauncherUpdater
    {
        internal const string AppVersion = "0.3.0";
        internal const string LatestReleaseApi = "https://api.github.com/repos/chansanya/dsh-launcher/releases/latest";
        internal const string LatestReleasePage = "https://github.com/chansanya/dsh-launcher/releases/latest";
        private const string RepoPrefix = "https://github.com/chansanya/dsh-launcher/";

        internal static LauncherReleaseInfo CheckLatest()
        {
            // Enable TLS 1.2 on .NET Framework 4.8 for GitHub API connections.
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(LatestReleaseApi);
            request.Method = "GET";
            request.UserAgent = "dsh-launcher/" + AppVersion;
            request.Accept = "application/vnd.github+json";
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;

            string json;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            {
                if (stream == null) throw new InvalidOperationException("GitHub 返回空响应。");
                using (MemoryStream buffer = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int read;
                    while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (buffer.Length + read > 512 * 1024)
                            throw new InvalidOperationException("GitHub 响应过大，已中止读取。");
                        buffer.Write(chunk, 0, read);
                    }
                    json = Encoding.UTF8.GetString(buffer.ToArray());
                }
            }

            Dictionary<string, string> fields;
            try { fields = ManifestStrings.Read(json); }
            catch (FormatException) { throw new InvalidOperationException("无法解析 GitHub Release 元数据。"); }

            string tag, name, htmlUrl;
            fields.TryGetValue("tag_name", out tag);
            fields.TryGetValue("name", out name);
            fields.TryGetValue("html_url", out htmlUrl);

            string version = (tag ?? "").Trim().TrimStart('v', 'V');
            if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$"))
                throw new InvalidOperationException("GitHub Release 版本号格式无效：" + (tag ?? "(空)"));

            string safeUrl = (!string.IsNullOrEmpty(htmlUrl)
                && htmlUrl.StartsWith(RepoPrefix, StringComparison.OrdinalIgnoreCase))
                ? htmlUrl : LatestReleasePage;

            return new LauncherReleaseInfo
            {
                Version = version,
                Title = string.IsNullOrWhiteSpace(name) ? ("v" + version) : name.Trim(),
                HtmlUrl = safeUrl,
                HasUpdate = RuntimeDiscovery.CompareVersions(version, AppVersion) > 0,
            };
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
        private readonly FlatBtn _updateRuntime = new FlatBtn();
        private readonly FlatBtn _checkAppUpdate = new FlatBtn();
        private readonly Label _runtimeInfo = new Label();
        private readonly Label _appVersion = new Label();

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
        private bool _checkingAppUpdate;
        private LauncherReleaseInfo _latestRelease;
        private Process _ownedProcess;
        private OwnedServer _ownedServer;
        private DateTime _startTime;
        private DateTime _busyStartTime;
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
            _clean.Click += async delegate { await CleanCache(); };
            Controls.Add(_clean);

            _checkAppUpdate.Text = "检查软件更新";
            _checkAppUpdate.TextColor = Theme.Text;
            _checkAppUpdate.Fill = Theme.Card;
            _checkAppUpdate.FillHover = Color.FromArgb(230, 237, 248);
            _checkAppUpdate.Stroke = Theme.Border;
            _checkAppUpdate.Location = new Point(502, 619);
            _checkAppUpdate.Size = new Size(128, 32);
            _checkAppUpdate.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            _checkAppUpdate.Click += async delegate { await CheckAppUpdateAsync(true); };
            Controls.Add(_checkAppUpdate);

            _updateRuntime.Text = "更新 DSH";
            _updateRuntime.TextColor = Theme.Accent;
            _updateRuntime.Fill = Theme.Card;
            _updateRuntime.FillHover = Color.FromArgb(230, 237, 248);
            _updateRuntime.Stroke = Theme.Border;
            _updateRuntime.Location = new Point(28, 619);
            _updateRuntime.Size = new Size(126, 32);
            _updateRuntime.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            _updateRuntime.Click += async delegate { await UpdateRuntime(); };
            Controls.Add(_updateRuntime);
            _runtimeInfo.Text = "";
            _runtimeInfo.Font = new Font(Theme.UiFont, 8.5f);
            _runtimeInfo.ForeColor = Theme.TextDim;
            _runtimeInfo.AutoSize = true;
            _runtimeInfo.BackColor = Color.Transparent;
            _runtimeInfo.Location = new Point(168, 627);
            _runtimeInfo.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            Controls.Add(_runtimeInfo);

            _ticker.Interval = 1000;
            _ticker.Tick += delegate
            {
                if (_busy)
                {
                    LoadLogTail();
                    int elapsed = Math.Max(0, (int)(DateTime.UtcNow - _busyStartTime).TotalSeconds);
                    _meta.Text = "已用时 " + elapsed + " 秒";
                    return;
                }
                RefreshState();
            };
            _ticker.Start();
            _port.ValueChanged += delegate { if (!_busy && IsHandleCreated) RefreshState(); };
            _copyTimer.Interval = 1400;
            _copyTimer.Tick += delegate { _copyTimer.Stop(); _copy.Text = "复制地址"; };
            Shown += async delegate { RefreshState(); RefreshRuntimeInfoAsync(); await CheckAppUpdateAsync(false); };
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

            _appVersion.Text = "v" + LauncherUpdater.AppVersion;
            _appVersion.Font = new Font(Theme.UiFont, 8.5f);
            _appVersion.ForeColor = Theme.TextDim;
            _appVersion.AutoSize = true;
            _appVersion.BackColor = Color.Transparent;
            _appVersion.Location = new Point(title.Location.X + title.PreferredWidth + 10, 38);
            Controls.Add(_appVersion);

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
            _updateRuntime.Enabled = !busy;
            if (busy)
            {
                _busyStartTime = DateTime.UtcNow;
                _start.Visible = false;
                _state.Text = message;
                _state.ForeColor = Theme.Accent;
                _meta.Text = "已用时 0 秒";
                _dot.DotColor = Theme.Accent;
                _dot.Invalidate();
                _hint.Text = "正在处理，请查看下方运行日志";
            }
            else RefreshState();
        }

        private async void RefreshRuntimeInfoAsync()
        {
            try
            {
                string label = await Task.Run(delegate
                {
                    try
                    {
                        RuntimeSettings settings = RuntimeSettings.Current();
                        string node = RuntimeDiscovery.FindNode(settings, RuntimeDiscovery.ProbeNode);
                        CacheHit hit = RuntimeDiscovery.FindDsh(settings, node);
                        return "当前 DSH " + hit.Version;
                    }
                    catch (Exception) { return ""; }
                });
                if (!IsDisposed && !string.IsNullOrEmpty(label) && string.IsNullOrEmpty(_runtimeInfo.Text))
                    _runtimeInfo.Text = label;
            }
            catch (Exception) { }
        }

        private async Task CheckAppUpdateAsync(bool manual)
        {
            if (_checkingAppUpdate || IsDisposed) return;
            _checkingAppUpdate = true;
            string previousText = _checkAppUpdate.Text;
            if (manual)
            {
                _checkAppUpdate.Enabled = false;
                _checkAppUpdate.Text = "检查中…";
            }
            try
            {
                LauncherReleaseInfo info = await Task.Run(delegate { return LauncherUpdater.CheckLatest(); });
                if (IsDisposed) return;
                bool firstDetect = _latestRelease == null || !_latestRelease.HasUpdate;
                _latestRelease = info;
                if (info.HasUpdate)
                {
                    _appVersion.Text = "v" + LauncherUpdater.AppVersion + " · 有新版 v" + info.Version;
                    _appVersion.ForeColor = Theme.Accent;
                    _checkAppUpdate.Text = "发现新版 v" + info.Version;
                    _checkAppUpdate.TextColor = Theme.Accent;
                    _checkAppUpdate.Stroke = Theme.Accent;
                    _checkAppUpdate.Invalidate();
                    if (!manual && firstDetect)
                    {
                        AppendLog("检测到启动器新版本 v" + info.Version + "（当前 v" + LauncherUpdater.AppVersion
                            + "），可点击「发现新版 v" + info.Version + "」前往 GitHub 下载。");
                    }
                    if (manual)
                    {
                        if (MessageBox.Show(this,
                            "检测到 GitHub 最新版启动器：" + info.Title + "（v" + info.Version + "）\r\n"
                            + "当前版本：v" + LauncherUpdater.AppVersion + "\r\n\r\n"
                            + "是否打开 GitHub 发布页面下载更新？",
                            "软件检测更新", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        {
                            try { Process.Start(info.HtmlUrl); } catch { }
                        }
                    }
                }
                else
                {
                    _appVersion.Text = "v" + LauncherUpdater.AppVersion;
                    _appVersion.ForeColor = Theme.TextDim;
                    _checkAppUpdate.Text = "检查软件更新";
                    _checkAppUpdate.TextColor = Theme.Text;
                    _checkAppUpdate.Stroke = Theme.Border;
                    _checkAppUpdate.Invalidate();
                    if (manual)
                    {
                        MessageBox.Show(this,
                            "当前启动器已是最新版本：v" + LauncherUpdater.AppVersion + "。",
                            "软件检测更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                if (manual)
                {
                    _checkAppUpdate.Text = previousText;
                    if (MessageBox.Show(this,
                        "检查 GitHub 更新失败：" + ex.Message + "\r\n\r\n是否直接打开 GitHub Releases 页面查看？",
                        "软件检测更新", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    {
                        try { Process.Start(LauncherUpdater.LatestReleasePage); } catch { }
                    }
                }
            }
            finally
            {
                _checkingAppUpdate = false;
                if (!IsDisposed && manual)
                {
                    _checkAppUpdate.Enabled = true;
                    if (_checkAppUpdate.Text == "检查中…") _checkAppUpdate.Text = previousText;
                }
            }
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
            _updateRuntime.Enabled = !_starting;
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

        private void AppendLogLines(IList<string> lines)
        {
            if (lines == null || lines.Count == 0) return;
            bool wroteAny = false;
            LoadLogTail();
            foreach (string raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (WriteTimeline("启动器", raw)) { wroteAny = true; continue; }
                _logBuffer.Append("[").Append(DateTime.Now.ToString("HH:mm:ss.fff"))
                    .Append("] [启动器] ").AppendLine(raw.TrimEnd());
            }
            if (wroteAny) LoadLogTail();
            else RenderLog();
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
                if (!string.IsNullOrEmpty(cache.NodeEngine)
                    && !RuntimeDiscovery.NodeSatisfies(RuntimeDiscovery.ProbeNode(node), cache.NodeEngine))
                    node = RuntimeDiscovery.FindCompatibleNode(settings, RuntimeDiscovery.ProbeNode, cache.NodeEngine);
                workdir = RuntimeDiscovery.WorkingDirectory(settings);
                _runtimeInfo.Text = "DSH " + cache.Version;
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
                AppendLog("启动中…端口 " + port + " · DSH " + cache.Version + "。持续等待服务就绪。");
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
                int forcedPid = Ports.PidOf(port);
                if (forcedPid <= 0)
                {
                    RefreshState();
                    return;
                }
                string processName = "";
                try
                {
                    using (Process target = Process.GetProcessById(forcedPid)) processName = target.ProcessName;
                }
                catch (Exception) { }
                string targetLabel = string.IsNullOrEmpty(processName) ? "未知进程" : processName;
                if (MessageBox.Show(this,
                    "无法确认此端口的进程由当前启动器启动。\r\n\r\n"
                    + "端口 " + port + " 当前监听进程：" + targetLabel + " (PID " + forcedPid + ")\r\n\r\n"
                    + "点击“是”将强制结束该进程，可能导致当前对话或任务立即中断且未保存。\r\n"
                    + "仅在确认它是你要停止的 DSH 时继续。",
                    "强制停止服务", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                // Recheck ownership by PID after the confirmation dialog; a recycled PID must not be killed.
                if (Ports.PidOf(port) != forcedPid)
                {
                    if (!IsDisposed) MessageBox.Show(this, "端口监听进程在确认期间已变化，请重新点击停止服务。",
                        "强制停止服务", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    RefreshState();
                    return;
                }
                bool forceWasStarting = _starting;
                _starting = false;
                SetBusy(true, "正在强制停止服务…");
                try
                {
                    using (Process target = Process.GetProcessById(forcedPid))
                    {
                        target.Kill();
                        await Task.Run(delegate { try { target.WaitForExit(5000); } catch (InvalidOperationException) { } });
                    }
                    for (int i = 0; i < 40; i++)
                    {
                        await Task.Delay(150);
                        if (IsDisposed) return;
                        if (!Ports.IsListening(port)) break;
                    }
                    AppendLog(Ports.IsListening(port)
                        ? "强制停止后端口仍在监听，请检查 PID " + forcedPid
                        : "已强制停止外部进程 · PID " + forcedPid);
                }
                catch (Exception ex)
                {
                    _starting = forceWasStarting;
                    if (!IsDisposed) AppendLog("强制停止失败：" + ex.Message);
                }
                finally { if (!IsDisposed) SetBusy(false, ""); }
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

        private void AppendLog(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            AppendLogLines(new[] { text });
        }

        private async Task UpdateRuntime()
        {
            if (_busy || _starting) return;
            if (MessageBox.Show(this,
                "将联网查询 npm 上 @deepseek-ai/dsh 的 latest 版本，并安装到当前用户的独立 runtime。\r\n"
                + "如果最新版需要更高 Node，将通过本机 fnm 安装并选用兼容版本；不会替换你的 fnm 默认设置或系统 Node。\r\n"
                + "不会删除个人 profile、账号、MCP 配置或现有缓存；验证失败会保留原版本。\r\n"
                + "不会自动停止或重启当前服务；更新完成后需要手动停止并重新启动服务以使用新版。\r\n\r\n继续？",
                "更新 DSH 到最新版本", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            _updateRuntime.Text = "更新中…";
            SetBusy(true, "正在检查并更新 DSH…");
            AppendLog("开始检查并更新 DSH…");

            object logLock = new object();
            List<string> pendingLines = new List<string>();
            bool flushQueued = false;
            Action flushNow = delegate
            {
                List<string> batch;
                lock (logLock)
                {
                    flushQueued = false;
                    if (pendingLines.Count == 0) return;
                    batch = new List<string>(pendingLines);
                    pendingLines.Clear();
                }
                if (!IsDisposed) AppendLogLines(batch);
            };
            Action<string> postLog = delegate(string line)
            {
                if (string.IsNullOrWhiteSpace(line) || IsDisposed || !IsHandleCreated) return;
                bool needSchedule = false;
                lock (logLock)
                {
                    pendingLines.Add(line);
                    if (!flushQueued) { flushQueued = true; needSchedule = true; }
                }
                if (!needSchedule) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate { flushNow(); });
                }
                catch (InvalidOperationException) { }
            };
            try
            {
                RuntimeUpdateOutcome outcome = await Task.Run(delegate
                {
                    return RuntimeUpdater.UpdateToLatest(
                        RuntimeSettings.Current(),
                        RuntimeDiscovery.ProbeNode,
                        delegate(ProcessStartInfo info) { return RuntimeUpdater.RunProcess(info, postLog); },
                        postLog);
                });
                if (IsDisposed) return;
                flushNow();
                string message = RuntimeUpdater.Describe(outcome);
                AppendLog(message);
                SetBusy(false, "");
                _runtimeInfo.Text = "当前 DSH " + outcome.Version;
                MessageBox.Show(this, message, "更新 DSH", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                flushNow();
                AppendLog("更新失败：" + ex.Message);
                SetBusy(false, "");
                MessageBox.Show(this, ex.Message, "更新 DSH 失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!IsDisposed) _updateRuntime.Text = "更新 DSH";
            }
        }

        private async Task CleanCache()
        {
            if (_busy || _starting) return;
            if (Ports.IsListening((int)_port.Value))
            {
                MessageBox.Show(this, "请先停止当前服务，再清理缓存。\r\n清理不会自动停止或重启服务，也不会删除个人 profile。",
                    "清理缓存", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SetBusy(true, "正在扫描 DSH 旧版本缓存…");
            CacheCleanupPlan plan;
            try
            {
                plan = await Task.Run(delegate { return RuntimeCache.FindCleanup(RuntimeSettings.Current()); });
            }
            catch (Exception ex)
            {
                SetBusy(false, "");
                MessageBox.Show(this, ex.Message, "清理缓存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetBusy(false, "");
            if (plan.Items.Count == 0)
            {
                MessageBox.Show(this, "没有可清理的旧版 DSH 缓存。\r\n" + RuntimeDiscovery.CleanupNotice,
                    "清理缓存", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            StringBuilder message = new StringBuilder();
            message.AppendLine("将清理 " + plan.Items.Count + " 项旧缓存，共约 " + (plan.TotalBytes / 1024 / 1024) + " MB：");
            message.AppendLine();
            int shown = 0;
            foreach (CacheCleanupItem item in plan.Items)
            {
                if (shown >= 12) break;
                message.AppendLine("  " + (item.Bytes / 1024 / 1024) + " MB   " + item.Label);
                shown++;
            }
            if (plan.Items.Count > shown) message.AppendLine("  … 另外 " + (plan.Items.Count - shown) + " 项");
            if (!string.IsNullOrEmpty(plan.SelectedVersion))
                message.AppendLine("\r\n保留当前 DSH " + plan.SelectedVersion + "。");
            if (plan.SkippedUnsafe > 0)
                message.AppendLine("另有 " + plan.SkippedUnsafe + " 项因安全限制跳过（含符号链接/无法确认目录）。");
            message.AppendLine("\r\n" + RuntimeDiscovery.CleanupNotice + "\r\n确认清理？");
            if (MessageBox.Show(this, message.ToString(), "清理缓存", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            SetBusy(true, "正在清理 DSH 缓存…");
            try
            {
                CacheCleanupResult result = await Task.Run(delegate { return RuntimeCache.Delete(plan); });
                string summary = "清理完成：删除 " + result.Deleted + " 项，释放约 " + (result.FreedBytes / 1024 / 1024) + " MB"
                    + (result.Skipped > 0 ? "；" + result.Skipped + " 项被占用或跳过" : "");
                AppendLog(summary);
                MessageBox.Show(this, summary, "清理缓存", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog("清理失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "清理缓存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { if (!IsDisposed) SetBusy(false, ""); }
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
