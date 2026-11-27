using System;
using System.IO;

namespace BawsaqOffline
{
    internal static class StoryModeGate
    {
        // This executable version is the development target. Release support requires a smoke test.
        internal static readonly Version TestBuild = new Version(1, 0, 1013, 20);

        public static bool AllowsBuild(string executableName, Version version, bool enableTestBuild)
        {
            return enableTestBuild && version == TestBuild &&
                string.Equals(executableName, "GTA5_Enhanced.exe", StringComparison.OrdinalIgnoreCase);
        }

        public static bool AllowsSession(bool playerReady, bool storyProtagonist, bool online,
            bool transitioning, bool loading)
        {
            return playerReady && storyProtagonist && !online && !transitioning && !loading;
        }
    }

    internal static class ModConfiguration
    {
        public static bool TestBuildEnabled(string path)
        {
            if (!File.Exists(path))
                return false;

            foreach (string line in File.ReadLines(path))
            {
                if (string.Equals(line.Trim(), "EnableUnverifiedTestBuild=true", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
