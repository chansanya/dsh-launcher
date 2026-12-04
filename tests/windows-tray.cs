// Real WinForms regression tests; C# 5 / .NET Framework 4.8, no packages.
// Compile from the repository root (do not run the launcher's normal entry point):
// & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /langversion:5 /target:exe /main:WindowsTrayTests /out:artifacts\windows-tray-tests.exe /reference:System.Drawing.dll /reference:System.Windows.Forms.dll Program.cs tests\windows-tray.cs
// Run all: artifacts/windows-tray-tests.exe
// Run one (still isolated in a time-limited child): artifacts/windows-tray-tests.exe native-minimize
// No real DSH is started/stopped; no real profile/log/token is read. No mouse,
// Explorer focus, screenshot, global mutex, or current launcher process is used.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DshLauncher;

internal static class WindowsTrayTests
{
    private const int WM_SYSCOMMAND = 0x0112, SC_MINIMIZE = 0xF020, SW_MINIMIZE = 6;
    private const int Cycles = 40, WorkerTimeoutMilliseconds = 30000;
    private static int assertions;
    private static readonly string[] Cases = {
        "double-click", "menu-show", "property-minimize", "native-minimize", "native-minimize-menu",
        "showwindow-minimize", "maximize-restore", "removed-monitor", "saved-minimized"
    };
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }

    private static void Assert(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }
    private static FieldInfo Field(Type type, string name)
    {
        FieldInfo field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
        if (field == null) throw new InvalidOperationException("Missing reflection seam: " + type.Name + "." + name);
        return field;
    }
    private static T Get<T>(MainForm form, string name) { return (T)Field(typeof(MainForm), name).GetValue(form); }
    private static void Set(MainForm form, string name, object value) { Field(typeof(MainForm), name).SetValue(form, value); }
    private static void Invoke(MainForm form, string name)
    {
        MethodInfo method = typeof(MainForm).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) throw new InvalidOperationException("Missing reflection seam: MainForm." + name);
        method.Invoke(form, null);
    }
    private static void Pump()
    {
        // A real Application.Run loop owns the STA. Drain native posted messages as
        // well as synchronous WinForms callbacks; never wait for desktop focus.
        Stopwatch clock = Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(1); } while (clock.ElapsedMilliseconds < 20);
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Root = Path.Combine(Path.GetTempPath(), "dsh-tray-tests-" + Guid.NewGuid().ToString("N"));
        internal MainForm Form;
        private readonly Dictionary<FieldInfo, object> originalPaths = new Dictionary<FieldInfo, object>();
        internal Fixture()
        {
            Directory.CreateDirectory(Root);
            try
            {
                // Replace ALL profile/log paths before constructing any controls or
                // creating a handle (Shown calls RefreshState/LoadLogTail).
                foreach (string name in new[] { "DshHome", "LogFile", "ErrFile", "TimelineFile", "PidFile" })
                {
                    FieldInfo field = Field(typeof(Paths), name);
                    originalPaths.Add(field, field.GetValue(null));
                    field.SetValue(null, name == "DshHome" ? Root : Path.Combine(Root, name + ".test"));
                }
                TcpListener portProbe = new TcpListener(IPAddress.Loopback, 0);
                portProbe.Start();
                int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
                portProbe.Stop();
                Assert(!Ports.IsListening(port), "Fixture port must not be listening");
                Form = new MainForm();
                Get<System.Windows.Forms.Timer>(Form, "_ticker").Stop();
                Get<NumericUpDown>(Form, "_port").Value = port;
                // Disable only the decorative balloon, not any tray event/state logic.
                Set(Form, "_trayTipShown", true);
                Form.StartPosition = FormStartPosition.Manual;
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                Form.Location = new Point(work.Left + 12, work.Top + 12);
                Form.Show();
                Pump();
                AssertRestored("initial show", FormWindowState.Normal);
            }
            catch { Dispose(); throw; }
        }
        internal void DoubleClick()
        {
            // Raise the actual NotifyIcon event, using its protected event raiser;
            // do not bypass the subscription by calling RestoreFromTray directly.
            MethodInfo method = typeof(NotifyIcon).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(method != null, "NotifyIcon.OnDoubleClick exists");
            method.Invoke(Get<NotifyIcon>(Form, "_tray"), new object[] { EventArgs.Empty });
            Pump();
        }
        internal void MenuShow()
        {
            ContextMenuStrip menu = Get<ContextMenuStrip>(Form, "_trayMenu");
            Assert(menu.Items.Count >= 1 && menu.Items[0].Text == "显示启动器", "Real show menu item exists");
            menu.Items[0].PerformClick();
            Pump();
        }
        internal void AssertHidden(string stage)
        {
            Assert(!Form.IsDisposed && Form.IsHandleCreated, stage + ": window survives tray hide");
            Assert(!Form.Visible && !IsWindowVisible(Form.Handle), stage + ": managed and native window are hidden");
            Assert(Get<NotifyIcon>(Form, "_tray").Visible, stage + ": tray icon remains enabled");
        }
        internal void AssertRestored(string stage, FormWindowState expected)
        {
            string state = " [Visible=" + Form.Visible + ", nativeVisible=" + IsWindowVisible(Form.Handle)
                + ", iconic=" + IsIconic(Form.Handle) + ", state=" + Form.WindowState
                + ", saved=" + Get<FormWindowState>(Form, "_restoreWindowState") + ", Bounds=" + Form.Bounds + "]";
            Assert(Form.TopLevel && !Form.IsDisposed && IsWindow(Form.Handle), stage + ": valid top-level HWND" + state);
            Assert(Form.Visible && IsWindowVisible(Form.Handle), stage + ": restore makes window visible" + state);
            Assert(!IsIconic(Form.Handle) && Form.WindowState != FormWindowState.Minimized, stage + ": restore must not remain minimized" + state);
            Assert(Form.WindowState == expected, stage + ": preserve normal/maximized state" + state);
            Assert(Form.ShowInTaskbar, stage + ": restored window is in taskbar" + state);
            NativeRect native;
            Assert(GetWindowRect(Form.Handle, out native), stage + ": native bounds available");
            Rectangle bounds = Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
            bool reachable = false;
            foreach (Screen screen in Screen.AllScreens)
            {
                Rectangle intersection = Rectangle.Intersect(bounds, screen.WorkingArea);
                // Allow standard maximized-frame overhang and tiny CI displays, but
                // require a substantial visible top-level window, not one pixel.
                if (intersection.Width >= Math.Min(120, screen.WorkingArea.Width)
                    && intersection.Height >= Math.Min(80, screen.WorkingArea.Height)) reachable = true;
            }
            Assert(reachable, stage + ": native top-level Bounds must intersect a current working area" + state);
        }
        public void Dispose()
        {
            if (Form != null) { Form.Dispose(); Form = null; }
            foreach (KeyValuePair<FieldInfo, object> entry in originalPaths) entry.Key.SetValue(null, entry.Value);
            originalPaths.Clear();
            // Root is generated here, never supplied by production/user state.
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }
    }

    private static void Test(string name)
    {
        using (Fixture fixture = new Fixture())
        {
            MainForm form = fixture.Form;
            if (name == "removed-monitor")
            {
                // Plausible stale geometry: hide while on a monitor that is later
                // unplugged. Moving this real hidden HWND models that geometry,
                // without mutating any private restore implementation state.
                form.Close(); Pump(); fixture.AssertHidden("close before monitor removal");
                int right = 0, bottom = 0;
                foreach (Screen screen in Screen.AllScreens)
                { right = Math.Max(right, screen.Bounds.Right); bottom = Math.Max(bottom, screen.Bounds.Bottom); }
                form.Location = new Point(right + 2000, bottom + 2000);
                fixture.DoubleClick(); fixture.AssertRestored("removed monitor double-click", FormWindowState.Normal);
                return;
            }
            if (name == "saved-minimized")
            {
                // Defensive corrupted-state test ONLY: this private-field injection
                // is not evidence that a user can reach this state in production.
                form.Close(); Pump(); fixture.AssertHidden("close before invalid saved state");
                Set(form, "_restoreWindowState", FormWindowState.Minimized);
                fixture.DoubleClick(); fixture.AssertRestored("invalid saved Minimized fallback", FormWindowState.Normal);
                return;
            }
            for (int i = 0; i < Cycles; i++)
            {
                string stage = name + " cycle " + (i + 1);
                if (i == 0 || i == Cycles - 1) Console.WriteLine("RUN " + stage);
                FormWindowState expected = name == "maximize-restore" ? FormWindowState.Maximized : FormWindowState.Normal;
                form.WindowState = expected; Pump();
                if (name == "property-minimize") form.WindowState = FormWindowState.Minimized;
                else if (name == "native-minimize" || name == "native-minimize-menu" || (name == "maximize-restore" && i % 2 == 0))
                    SendMessage(form.Handle, WM_SYSCOMMAND, new IntPtr(SC_MINIMIZE), IntPtr.Zero);
                else if (name == "showwindow-minimize") ShowWindow(form.Handle, SW_MINIMIZE);
                else form.Close();
                Pump(); fixture.AssertHidden(stage);
                if (name == "menu-show" || name == "native-minimize-menu" || (name == "maximize-restore" && i % 2 != 0)) fixture.MenuShow();
                else fixture.DoubleClick();
                fixture.AssertRestored(stage, expected);
                // Repeated activation while already visible must be idempotent.
                fixture.DoubleClick(); fixture.AssertRestored(stage + " repeated activation", expected);
            }
        }
    }

    private static int Worker(string name)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        int result = 1;
        using (ApplicationContext context = new ApplicationContext())
        using (System.Windows.Forms.Timer start = new System.Windows.Forms.Timer())
        {
            start.Interval = 1;
            start.Tick += delegate {
                start.Stop();
                try { Test(name); Console.WriteLine("PASS " + name + " (" + assertions + " assertions)"); result = 0; }
                catch (Exception error)
                {
                    while (error is TargetInvocationException && error.InnerException != null) error = error.InnerException;
                    // Test messages contain only GUI state and generated fixture names,
                    // never arbitrary log text, environment values, or credentials.
                    Console.WriteLine("FAIL " + name + ": " + error.GetType().Name + ": " + error.Message);
                }
                finally { context.ExitThread(); }
            };
            start.Start();
            Application.Run(context);
        }
        return result;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--worker") return Worker(args[1]);
        if (args.Length > 1 || (args.Length == 1 && Array.IndexOf(Cases, args[0]) < 0))
        { Console.WriteLine("FAIL usage: windows-tray-tests.exe [" + string.Join("|", Cases) + "]"); return 2; }
        int failures = 0;
        foreach (string name in args.Length == 1 ? new[] { args[0] } : Cases)
        {
            ProcessStartInfo info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--worker " + name);
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.CreateNoWindow = true;
            // Every risky original WinForms callback runs in our own disposable
            // process: stack overflow/reentrant handle recreation cannot hang CI.
            using (Process child = Process.Start(info))
            {
                child.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) Console.WriteLine(e.Data); };
                child.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) Console.WriteLine(e.Data); };
                child.BeginOutputReadLine(); child.BeginErrorReadLine();
                if (!child.WaitForExit(WorkerTimeoutMilliseconds))
                {
                    child.Kill(); child.WaitForExit();
                    Console.WriteLine("FAIL " + name + ": isolated worker exceeded " + WorkerTimeoutMilliseconds + "ms");
                    failures++;
                }
                else
                {
                    child.WaitForExit();
                    if (child.ExitCode != 0) { Console.WriteLine("FAIL " + name + ": worker exit " + child.ExitCode); failures++; }
                }
            }
        }
        Console.WriteLine((failures == 0 ? "PASS" : "FAIL") + " Windows tray suite: " + failures + " failing case(s)");
        return failures == 0 ? 0 : 1;
    }
}
