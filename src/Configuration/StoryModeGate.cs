using System;
using System.IO;

namespace BawsaqOffline
{
    public enum Protagonist { Michael, Franklin, Trevor }

    internal static class StoryModeGate
    {
        // This executable version is the development target. Release support requires a smoke test.
        internal static readonly Version TestBuild = new Version(1, 0, 1013, 20);

        public static bool AllowsHostBuild(Version version, bool enableTestBuild)
        {
            // SHVDN Enhanced adds one to the file version's major component for Enhanced executables.
            return enableTestBuild && version != null && version.Major == TestBuild.Major + 1 &&
                version.Minor == TestBuild.Minor && version.Build == TestBuild.Build &&
                version.Revision == TestBuild.Revision;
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
            return Enabled(path, "EnableUnverifiedTestBuild");
        }

        internal static bool Enabled(string path, string setting)
        {
            if (!File.Exists(path))
                return false;

            foreach (string line in File.ReadLines(path))
            {
                if (string.Equals(line.Trim(), setting + "=true", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
