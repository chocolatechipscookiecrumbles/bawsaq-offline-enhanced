using System;
using GTA;
using GTA.Native;

namespace BawsaqOffline
{
    internal static class StoryRuntime
    {
        private static readonly uint BrowserScript = StringHash.AtStringHash("appinternet", 0);
        // Enhanced 1.0.1013.20 appinternet uses this Story Mode flag to enter its normal exit path.
        private const int StoryBrowserCloseRequest = 77360;
        private static readonly uint[] CashStats =
        {
            StringHash.AtStringHash("SP0_TOTAL_CASH", 0),
            StringHash.AtStringHash("SP1_TOTAL_CASH", 0),
            StringHash.AtStringHash("SP2_TOTAL_CASH", 0)
        };

        public static int? ReadCash(Protagonist player)
        {
            return ReadNonNegativeStat(CashStats[(int)player]);
        }

        internal static int? ReadStockGlobal(int index)
        {
            try
            {
                return GlobalVariable.Get(index).Read<int>();
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
        }

        internal static void WriteStockGlobal(int index, int value)
        {
            GlobalVariable.Get(index).Write<int>(value);
        }

        internal static bool WriteCash(int player, int dollars)
        {
            return Function.Call<bool>(Hash.STAT_SET_INT, CashStats[player], dollars, true);
        }

        internal static bool AllowsStockTrade(int player)
        {
            Protagonist current;
            string reason;
            return StoryModeGate.AllowsHostBuild(Game.FileVersion, true) &&
                TryReadStoryPlayer(out current, out reason) && (int)current == player && !BrowserOpen() &&
                !Function.Call<bool>(Hash.IS_AUTO_SAVE_IN_PROGRESS);
        }

        internal static int? ReadNonNegativeStat(uint stat)
        {
            using (var output = new OutputArgument())
            {
                if (!Function.Call<bool>(Hash.STAT_GET_INT, stat, output, -1))
                    return null;
                int value = output.GetResult<int>();
                return value >= 0 ? (int?)value : null;
            }
        }

        public static bool BrowserOpen()
        {
            return Function.Call<int>(Hash.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH, BrowserScript) > 0;
        }

        internal static bool SetStoryBrowserCloseRequest(bool request)
        {
            try
            {
                var flag = GlobalVariable.Get(StoryBrowserCloseRequest);
                int requested = request ? 1 : 0;
                if (flag.Read<int>() != 1 - requested)
                    return false;
                flag.Write<int>(requested);
                return flag.Read<int>() == requested;
            }
            catch (IndexOutOfRangeException)
            {
                return false;
            }
        }

        public static bool TryReadStoryPlayer(out Protagonist player, out string reason)
        {
            player = Protagonist.Michael;
            bool online = Function.Call<bool>(Hash.NETWORK_IS_GAME_IN_PROGRESS) ||
                Function.Call<bool>(Hash.NETWORK_IS_IN_SESSION) ||
                Function.Call<bool>(Hash.NETWORK_IS_SESSION_ACTIVE) ||
                Function.Call<bool>(Hash.NETWORK_IS_SESSION_STARTED);
            bool transitioning = Function.Call<bool>(Hash.NETWORK_IS_IN_TRANSITION) ||
                Function.Call<bool>(Hash.NETWORK_IS_TRANSITION_STARTED);
            if (online || transitioning)
            {
                reason = "Market suspended by the network session or transition guard.";
                return false;
            }
            bool loading = Function.Call<bool>(Hash.GET_IS_LOADING_SCREEN_ACTIVE) ||
                Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS) ||
                !Function.Call<bool>(Hash.IS_SCREEN_FADED_IN) || Game.IsPaused;
            if (loading)
            {
                reason = "Waiting for gameplay to finish loading, resume, or complete a character switch.";
                return false;
            }

            int id = Function.Call<int>(Hash.PLAYER_ID);
            bool ready = Function.Call<bool>(Hash.IS_PLAYER_PLAYING, id);
            int ped = Function.Call<int>(Hash.PLAYER_PED_ID);
            bool protagonist = false;
            if (ped != 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, ped))
            {
                var model = (PedHash)Function.Call<int>(Hash.GET_ENTITY_MODEL, ped);
                protagonist = model == PedHash.Michael || model == PedHash.Franklin || model == PedHash.Trevor;
                if (model == PedHash.Franklin)
                    player = Protagonist.Franklin;
                else if (model == PedHash.Trevor)
                    player = Protagonist.Trevor;
            }

            reason = ready ? "Waiting for a supported Story Mode protagonist." : "Waiting for an active player.";
            return StoryModeGate.AllowsSession(ready, protagonist, online, transitioning, loading);
        }

        public static bool TryReadClock(out DateTime time, out string reason)
        {
            time = default(DateTime);
            reason = null;
            int year = Function.Call<int>(Hash.GET_CLOCK_YEAR);
            int month = Function.Call<int>(Hash.GET_CLOCK_MONTH) + 1;
            int day = Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH);
            int hour = Function.Call<int>(Hash.GET_CLOCK_HOURS);
            int minute = Function.Call<int>(Hash.GET_CLOCK_MINUTES);
            if (year < 1 || year > 9999 || month < 1 || month > 12 ||
                day < 1 || day > 31 || hour < 0 || hour > 23 || minute < 0 || minute > 59)
            {
                reason = string.Format("Waiting for a valid game clock. Received {0}/{1}/{2} {3}:{4}.",
                    year, month, day, hour, minute);
                return false;
            }

            time = new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)), hour, minute, 0);
            return true;
        }
    }
}
