using GTA;
using GTA.Native;

namespace BawsaqOffline
{
    internal static class StorySignals
    {
        private static readonly uint MissionCount = StringHash.AtStringHash("NUM_MISSIONS_COMPLETED", 0);
        private static readonly uint[] MissionScripts =
        {
            StringHash.AtStringHash("assassin_valet", 0),
            StringHash.AtStringHash("assassin_hooker", 0),
            StringHash.AtStringHash("assassin_bus", 0)
        };

        public static bool BrowserOpen()
        {
            return StoryRuntime.BrowserOpen();
        }

        public static int? ReadCash(Protagonist player)
        {
            return StoryRuntime.ReadCash(player);
        }

        public static int? CompletedMissionCount()
        {
            return StoryRuntime.ReadNonNegativeStat(MissionCount);
        }

        public static bool TryReadMarketMission(out StoryEvent? running)
        {
            running = null;
            for (int index = 0; index < MissionScripts.Length; index++)
            {
                int threads = Threads(MissionScripts[index]);
                if (threads == 0)
                    continue;
                if (threads != 1 || running.HasValue)
                    return false;
                running = (StoryEvent)index;
            }
            return true;
        }

        private static int Threads(uint script)
        {
            return Function.Call<int>(Hash.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH, script);
        }

    }
}
