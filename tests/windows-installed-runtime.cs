// CI-only clean npm installation check. Does not start DSH or read account/profile data.
using System;
using System.IO;
using DshLauncher;
internal static class InstalledRuntimeTests
{
    public static int Main()
    {
        try
        {
            RuntimeSettings settings = RuntimeSettings.Current();
            string node = RuntimeDiscovery.FindNode(settings, RuntimeDiscovery.ProbeNode);
            CacheHit package = RuntimeDiscovery.FindDsh(settings, node);
            if (package == null || !File.Exists(package.Bin)) throw new Exception("Installed DSH entry was not discovered.");
            string prefix = settings.Env("npm_config_prefix");
            if (!string.IsNullOrEmpty(prefix))
            {
                string expected = Path.GetFullPath(prefix).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (!Path.GetFullPath(package.Bin).StartsWith(expected, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Discovery did not use the explicit clean npm prefix.");
            }
            Console.WriteLine("PASS: discovered Node " + RuntimeDiscovery.ProbeNode(node) + " and DSH " + package.Version
                + "; runtime not started; no account/profile data read.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
