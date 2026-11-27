using GTA;
using GTA.Native;

namespace BawsaqOffline
{
    internal static class StorySignals
    {
        private static readonly uint BrowserScript = StringHash.AtStringHash("appinternet", 0);
        private static readonly uint MissionCount = StringHash.AtStringHash("NUM_MISSIONS_COMPLETED", 0);
        private static readonly uint[] CashStats =
        {
            StringHash.AtStringHash("SP0_TOTAL_CASH", 0),
            StringHash.AtStringHash("SP1_TOTAL_CASH", 0),
            StringHash.AtStringHash("SP2_TOTAL_CASH", 0)
        };
        private static readonly uint[] MissionScripts =
        {
            StringHash.AtStringHash("assassin_valet", 0),
            StringHash.AtStringHash("assassin_hooker", 0),
            StringHash.AtStringHash("assassin_bus", 0)
        };

        public static bool BrowserOpen()
        {
            return Threads(BrowserScript) > 0;
        }

        public static int? ReadCash(Protagonist player)
        {
            return ReadStat(CashStats[(int)player]);
        }

        public static int? CompletedMissionCount()
        {
            return ReadStat(MissionCount);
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

        private static int? ReadStat(uint stat)
        {
            using (var output = new OutputArgument())
            {
                if (!Function.Call<bool>(Hash.STAT_GET_INT, stat, output, -1))
                    return null;
                int value = output.GetResult<int>();
                return value >= 0 ? (int?)value : null;
            }
        }
    }
}
