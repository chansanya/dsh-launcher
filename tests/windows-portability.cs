// Long-lived sandbox regression tests. Compile alongside Program.cs with /main:WindowsPortabilityTests.
// No real DSH, npm, npx, user cache, user logs or tokens are used. Child executables are copies
// of this test runner acting as fake Node/server processes. Only this run's GUID temp tree is removed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using DshLauncher;

internal static class WindowsPortabilityTests
{
    private static int assertions;
    private static string sandbox;
    private static int fixtureNumber;

    private static void Assert(bool condition, string description)
    {
        assertions++;
        if (!condition) throw new Exception("FAIL: " + description);
    }

    private static void Fails(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException ex) { Assert(ex.Message.Contains(message), "clear error: " + message); return; }
        throw new Exception("FAIL: expected refusal: " + message);
    }

    private sealed class Fixture
    {
        internal readonly Dictionary<string, string> Env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal readonly RuntimeSettings Settings;
        internal readonly string Root;
        internal Fixture()
        {
            Root = Path.Combine(sandbox, (++fixtureNumber).ToString());
            Settings = new RuntimeSettings {
                Env = key => Env.ContainsKey(key) ? Env[key] : null,
                Home = Path.Combine(Root, "home with spaces 中文"),
                AppData = Path.Combine(Root, "roaming"),
                LocalData = Path.Combine(Root, "local"),
                ProgramFiles = Path.Combine(Root, "program files"),
            };
            Directory.CreateDirectory(Settings.Home);
        }
        internal string FakeNode(string relativePath, string version)
        {
            string executable = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(executable));
            File.Copy(Assembly.GetExecutingAssembly().Location, executable);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(executable), "fake-version.txt"), version);
            return executable;
        }
        internal string Package(string root, string name, bool bin)
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "package.json"), "{\"name\":\"" + name + "\",\"version\":\"0.2.2-rc.5\",\"dependencies\":{\"example\":\"1\"}}");
            if (bin)
            {
                Directory.CreateDirectory(Path.Combine(root, "lib"));
                File.WriteAllText(Path.Combine(root, @"lib\bin.js"), "// fake fixture: never execute");
            }
            return Path.Combine(root, @"lib\bin.js");
        }
        internal string GlobalRoot { get { return Path.Combine(Settings.AppData, @"npm\node_modules\@deepseek-ai\dsh"); } }
    }

    private static void NodeDiscovery()
    {
        Assert(!RuntimeDiscovery.SupportedNodeVersion("v20.19.0"), "Node 20 rejected");
        Assert(!RuntimeDiscovery.SupportedNodeVersion("v24.8.9"), "minimum minor enforced");
        Assert(RuntimeDiscovery.SupportedNodeVersion("v24.9.0"), "exact minimum accepted");
        Assert(RuntimeDiscovery.SupportedNodeVersion("v24.19.0"), "newer 24 accepted");
        Assert(RuntimeDiscovery.SupportedNodeVersion("v25.0.0"), "newer major accepted");
        Assert(!RuntimeDiscovery.SupportedNodeVersion("v24.9.0-rc.1"), "prerelease not treated as stable minimum");
        Assert(!RuntimeDiscovery.SupportedNodeVersion("warning v24.9.0"), "untrusted output not parsed loosely");
        Assert(!RuntimeDiscovery.SupportedNodeVersion(null), "missing version rejected");

        Fixture f = new Fixture();
        string old = f.FakeNode(@"old\node.exe", "v20.19.0");
        string fnm = f.FakeNode(@"roaming\fnm\node-versions\v24.19.0\installation\node.exe", "v24.19.0");
        f.Env["PATH"] = Path.GetDirectoryName(old);
        Assert(RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode) == fnm, "PATH Node 20 does not hide fnm 24");
        f.Env["DSH_LAUNCHER_NODE"] = old;
        Fails(() => RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode), ">=24.9.0");
        f.Env["DSH_LAUNCHER_NODE"] = fnm;
        Assert(RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode) == fnm, "explicit valid node wins");
        f.Env["DSH_LAUNCHER_NODE"] = "node.exe";
        Fails(() => RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode), "绝对路径");
        f.Env.Remove("DSH_LAUNCHER_NODE");
        f.Env["DSH_NODE_EXECUTABLE"] = fnm;
        int probes = 0;
        Assert(RuntimeDiscovery.FindNode(f.Settings, p => { probes++; return "v24.19.0"; }) == fnm && probes == 1,
            "running DSH runtime has priority");

        f = new Fixture();
        string nvm = f.FakeNode(@"roaming\nvm\v24.9.0\node.exe", "v24.9.0");
        Assert(RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode) == nvm, "per-user nvm discovered without PATH");
        f = new Fixture();
        string localFnm = f.FakeNode(@"local\fnm\node-versions\v24.9.0\installation\node.exe", "v24.9.0");
        Assert(RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode) == localFnm, "LocalAppData fnm discovered");
        f = new Fixture();
        string customFnm = f.FakeNode(@"custom fnm\node-versions\v24.9.0\installation\node.exe", "v24.9.0");
        f.Env["FNM_DIR"] = Path.Combine(f.Root, "custom fnm");
        Assert(RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode) == customFnm, "FNM_DIR discovered");
        f = new Fixture();
        string invalid = f.FakeNode(@"bad\node.exe", "not a version");
        string valid = f.FakeNode(@"good path 中文\node.exe", "v24.9.0");
        f.Env["DSH_NODE_EXECUTABLE"] = invalid;
        f.Env["PATH"] = "\"" + Path.GetDirectoryName(valid) + "\"";
        Assert(RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode) == valid, "invalid runtime hint falls back to quoted PATH");
        f = new Fixture();
        Fails(() => RuntimeDiscovery.FindNode(f.Settings, RuntimeDiscovery.ProbeNode), "DSH_LAUNCHER_NODE");
        string hung = f.FakeNode(@"hung\node.exe", "wait");
        Stopwatch clock = Stopwatch.StartNew();
        Assert(RuntimeDiscovery.ProbeNode(hung) == null && clock.Elapsed.TotalSeconds < 10, "version probe times out and kills only its fake child");
    }

    private static void DshDiscovery()
    {
        Fixture f = new Fixture();
        string node = Path.Combine(f.Root, @"node\node.exe");
        string global = f.Package(f.GlobalRoot, Paths.PackageName, true);
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == global, "global npm works with no cache");
        f.Env["DSH_LAUNCHER_DSH_BIN"] = "relative.js";
        Fails(() => RuntimeDiscovery.FindDsh(f.Settings, node), "绝对路径");
        f.Env["DSH_LAUNCHER_DSH_BIN"] = Path.Combine(f.Root, "missing.js");
        Fails(() => RuntimeDiscovery.FindDsh(f.Settings, node), "DSH_LAUNCHER_DSH_BIN");
        f.Env["DSH_LAUNCHER_DSH_BIN"] = global;
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == global, "explicit JS bin supported");
        string cmd = Path.Combine(f.Root, "dsh.cmd"); File.WriteAllText(cmd, "@exit /b 0");
        f.Env["DSH_LAUNCHER_DSH_BIN"] = cmd;
        Fails(() => RuntimeDiscovery.FindDsh(f.Settings, node), "包装脚本");

        f = new Fixture(); node = Path.Combine(f.Root, @"node\node.exe");
        string alongside = f.Package(Path.Combine(Path.GetDirectoryName(node), @"node_modules\@deepseek-ai\dsh"), Paths.PackageName, true);
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == alongside, "node-adjacent global npm install discovered");
        f = new Fixture(); node = Path.Combine(f.Root, @"node\node.exe");
        string runtime = Path.Combine(f.Root, "installed runtime");
        f.Env["DSH_LAUNCHER_RUNTIME"] = runtime;
        string installed = f.Package(Path.Combine(runtime, @"node_modules\@deepseek-ai\dsh"), Paths.PackageName, true);
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == installed, "custom installed runtime discovered");
        f = new Fixture(); node = Path.Combine(f.Root, @"node\node.exe");
        string homeRuntime = f.Package(Path.Combine(f.Settings.Home, @".dsh\runtime\node_modules\@deepseek-ai\dsh"), Paths.PackageName, true);
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == homeRuntime, "optional user runtime discovered");
        f = new Fixture(); node = Path.Combine(f.Root, @"node\node.exe");
        string cache = Path.Combine(f.Root, "npm configured cache");
        f.Env["npm_config_cache"] = cache;
        string older = f.Package(Path.Combine(cache, @"_npx\arbitrary-hash-A\node_modules\@deepseek-ai\dsh"), Paths.PackageName, true);
        string newer = f.Package(Path.Combine(cache, @"_npx\arbitrary-hash-B\node_modules\@deepseek-ai\dsh"), Paths.PackageName, true);
        File.SetLastWriteTimeUtc(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(older)), "package.json"), DateTime.UtcNow.AddDays(-1));
        f.Package(Path.Combine(cache, @"_npx\incomplete\node_modules\@deepseek-ai\dsh"), Paths.PackageName, false);
        f.Package(Path.Combine(cache, @"_npx\wrong-package\node_modules\@deepseek-ai\dsh"), "not-dsh", true);
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == newer, "configured cache picks newest complete verified DSH, not arbitrary package");
        f = new Fixture(); node = Path.Combine(f.Root, @"node\node.exe");
        string fallback = f.Package(Path.Combine(f.Settings.LocalData, @"npm-cache\_npx\any-user-hash\node_modules\@deepseek-ai\dsh"), Paths.PackageName, true);
        Assert(RuntimeDiscovery.FindDsh(f.Settings, node).Bin == fallback, "default current-user npx cache supported");
        f = new Fixture(); node = Path.Combine(f.Root, @"node\node.exe");
        f.Package(f.GlobalRoot, Paths.PackageName, true);
        File.WriteAllText(Path.Combine(f.GlobalRoot, "package.json"), "{\"nested\":{\"name\":\"@deepseek-ai/dsh\",\"version\":\"0.2.2-rc.5\"}}");
        Fails(() => RuntimeDiscovery.FindDsh(f.Settings, node), "npm install -g");
        File.WriteAllText(Path.Combine(f.GlobalRoot, "package.json"), "not JSON");
        Fails(() => RuntimeDiscovery.FindDsh(f.Settings, node), "npm install -g");
        File.WriteAllText(Path.Combine(f.GlobalRoot, "package.json"), "{\"name\":\"@deepseek-ai/dsh\",\"name\":\"spoof\",\"version\":\"0.2.2-rc.5\"}");
        Fails(() => RuntimeDiscovery.FindDsh(f.Settings, node), "npm install -g");
        Dictionary<string, string> fields = ManifestStrings.Read("{\"name\":\"@deepseek-ai\\/dsh\",\"version\":\"0.2.2-rc.5\",\"other\":[true,false,null,{\"unicode\":\"\\u4e2d\"},-1.2e3]}");
        Assert(fields["name"] == Paths.PackageName && fields["version"] == "0.2.2-rc.5", "JSON escapes and nested values read correctly");
    }

    private static void WorkingDirectoryAndOwnership()
    {
        Fixture f = new Fixture();
        Assert(RuntimeDiscovery.WorkingDirectory(f.Settings) == f.Settings.Home, "default working directory is user home, never distribution/source directory");
        string custom = Path.Combine(f.Root, "project with spaces 中文"); Directory.CreateDirectory(custom);
        f.Env["DSH_LAUNCHER_WORKDIR"] = custom;
        Assert(RuntimeDiscovery.WorkingDirectory(f.Settings) == custom, "explicit workdir supported");
        f.Env["DSH_LAUNCHER_WORKDIR"] = "relative";
        Fails(() => RuntimeDiscovery.WorkingDirectory(f.Settings), "绝对路径");
        f.Env["DSH_LAUNCHER_WORKDIR"] = Path.Combine(f.Root, "missing");
        Fails(() => RuntimeDiscovery.WorkingDirectory(f.Settings), "不存在");

        string fake = f.FakeNode(@"owned server\node.exe", "v24.9.0");
        string bin = f.Package(f.GlobalRoot, Paths.PackageName, true);
        ProcessStartInfo info = RuntimeDiscovery.ServerStartInfo(fake, bin, 50001, custom, "old-node-path");
        Assert(info.FileName == fake && info.WorkingDirectory == custom, "actual launch metadata uses resolved Node and explicit working directory");
        Assert(info.Arguments == "\"" + bin + "\" web --no-open --port 50001 --host 127.0.0.1", "JS bin with spaces is quoted; listener stays loopback only");
        Assert(!info.UseShellExecute && info.RedirectStandardOutput && info.RedirectStandardError && info.CreateNoWindow, "launch preserves redirected log streams without shell or console");
        Assert(info.EnvironmentVariables["DSH_NODE_EXECUTABLE"] == fake && info.EnvironmentVariables["PATH"] == Path.GetDirectoryName(fake) + ";old-node-path", "child runtime hints and PATH prefer selected Node");
        Assert(RuntimeDiscovery.AbsolutePath(@"\\server\share", "test") == @"\\server\share", "UNC share root accepted as absolute");
        using (Process process = Process.Start(new ProcessStartInfo(fake, "--fake-server") { UseShellExecute = false, CreateNoWindow = true }))
        {
            try
            {
                OwnedServer owned = new OwnedServer(process, 50001);
                Assert(owned.CanStop(50001), "live process started by launcher is owned");
                Assert(!owned.CanStop(50002), "different port cannot target owned process");
                Fails(() => owned.Stop(50002), "拒绝停止");
                Assert(!process.HasExited, "rejected stop leaves fake process alive");
                owned.Stop(50001);
                Assert(process.WaitForExit(5000), "matching ownership can stop only fake child");
                Assert(!owned.CanStop(50001), "exited ownership cannot authorize a recycled PID");
                Fails(() => owned.Stop(50001), "拒绝停止");
            }
            finally { if (!process.HasExited) { process.Kill(); process.WaitForExit(5000); } }
        }
    }

    // Inspect method calls without opening the UI or reading any real cache/log. Prevent a
    // future refactor from restoring a destructive cleanup or a port/PID-based kill path.
    private static List<string> Calls(MethodInfo method)
    {
        Dictionary<short, OpCode> codes = new Dictionary<short, OpCode>();
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.FieldType == typeof(OpCode)) { OpCode code = (OpCode)field.GetValue(null); codes[code.Value] = code; }
        }
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        List<string> calls = new List<string>();
        int i = 0;
        while (i < il.Length)
        {
            short key = il[i++];
            if (key == 0xfe) key = (short)(0xfe00 | il[i++]);
            OpCode code = codes[key];
            if (code.OperandType == OperandType.InlineMethod)
            {
                MethodBase target = method.Module.ResolveMethod(BitConverter.ToInt32(il, i));
                calls.Add(target.DeclaringType.FullName + "." + target.Name);
            }
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: i++; break;
                case OperandType.InlineVar: i += 2; break;
                case OperandType.InlineI8: case OperandType.InlineR: i += 8; break;
                case OperandType.InlineSwitch: int count = BitConverter.ToInt32(il, i); i += 4 + count * 4; break;
                default: i += 4; break;
            }
        }
        return calls;
    }

    private static void NonDestructivePolicies()
    {
        MethodInfo cleanup = typeof(MainForm).GetMethod("CleanCache", BindingFlags.NonPublic | BindingFlags.Instance);
        List<string> calls = Calls(cleanup);
        Assert(calls.Count == 1 && calls[0] == "System.Windows.Forms.MessageBox.Show", "cleanup is a notice only: no IO/deletion, recursion, reparse traversal or process actions");
        Assert(RuntimeDiscovery.CleanupNotice.Contains("未删除任何缓存"), "cleanup explains no deletion");
        List<string> stop = Calls(typeof(OwnedServer).GetMethod("Stop", BindingFlags.NonPublic | BindingFlags.Instance));
        Assert(stop.Contains("DshLauncher.OwnedServer.CanStop") && stop.Contains("System.Diagnostics.Process.Kill"), "stop checks ownership before killing retained process");
        Assert(!stop.Contains("System.Diagnostics.Process.GetProcessById") && !stop.Contains("DshLauncher.Ports.PidOf"), "stop never reopens a PID from a port or stale pid file");
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--version")
        {
            string version = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "fake-version.txt"));
            if (version == "wait") Thread.Sleep(30000);
            else Console.WriteLine(version);
            return 0;
        }
        if (args.Length > 0 && args[0] == "--fake-server") { Thread.Sleep(30000); return 0; }
        sandbox = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "dsh-launcher-portability-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(sandbox);
        try
        {
            NodeDiscovery(); DshDiscovery(); WorkingDirectoryAndOwnership(); NonDestructivePolicies();
            Console.WriteLine("PASS: " + assertions + " portability/safety assertions (sandbox fixtures only; no real DSH/cache/service touched)");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
        finally
        {
            string resolved = Path.GetFullPath(sandbox);
            if (resolved == sandbox && Path.GetFileName(resolved).StartsWith("dsh-launcher-portability-", StringComparison.Ordinal)
                && Path.GetDirectoryName(resolved) == Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar))
                Directory.Delete(resolved, true);
        }
    }
}
