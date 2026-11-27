using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Native;

namespace BawsaqOffline
{
    public sealed class OfflineExchange : Script
    {
        private readonly string dataDirectory;
        private readonly TradingScreen screen = new TradingScreen();
        private MarketSession market;
        private bool failed;
        private Protagonist player;

        public OfflineExchange()
        {
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localData))
                return;
            dataDirectory = Path.Combine(localData, "BawsaqOffline");

            try
            {
                using (Process process = Process.GetCurrentProcess())
                {
                    FileVersionInfo file = process.MainModule.FileVersionInfo;
                    var version = new Version(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart, file.FilePrivatePart);
                    if (!StoryModeGate.AllowsBuild(Path.GetFileName(file.FileName), version,
                        ModConfiguration.TestBuildEnabled(Path.Combine(dataDirectory, "config.ini"))))
                        return;
                }
            }
            catch (Exception exception)
            {
                Trace.TraceError("BAWSAQ Offline startup: " + exception.Message);
                return;
            }

            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += (sender, args) => Suspend();
        }

        private void OnTick(object sender, EventArgs args)
        {
            Run(() =>
            {
                if (!PrepareMarket())
                    return;
                if (screen.Visible)
                {
                    Function.Call(Hash.DISABLE_ALL_CONTROL_ACTIONS, 0);
                    screen.Draw(market, player);
                }
            });
        }

        private void OnKeyDown(object sender, KeyEventArgs args)
        {
            if (!screen.Visible && args.KeyCode != Keys.F10)
                return;

            Run(() =>
            {
                if (PrepareMarket())
                    screen.HandleKey(args, market, player);
            });
        }

        private bool PrepareMarket()
        {
            Protagonist current;
            DateTime clock;
            if (!TryReadStoryPlayer(out current) || !TryReadClock(out clock))
            {
                Suspend();
                return false;
            }

            if (market == null)
                market = MarketSession.Open(dataDirectory);
            else if (current != player)
                screen.Close();

            player = current;
            market.Observe(clock);
            return true;
        }

        private static bool TryReadStoryPlayer(out Protagonist player)
        {
            player = Protagonist.Michael;
            bool online = Function.Call<bool>(Hash.NETWORK_IS_GAME_IN_PROGRESS) ||
                Function.Call<bool>(Hash.NETWORK_IS_IN_SESSION) ||
                Function.Call<bool>(Hash.NETWORK_IS_SESSION_ACTIVE) ||
                Function.Call<bool>(Hash.NETWORK_IS_SESSION_STARTED);
            bool transitioning = Function.Call<bool>(Hash.NETWORK_IS_IN_TRANSITION) ||
                Function.Call<bool>(Hash.NETWORK_IS_TRANSITION_STARTED);
            bool loading = Function.Call<bool>(Hash.GET_IS_LOADING_SCREEN_ACTIVE) ||
                Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS) ||
                !Function.Call<bool>(Hash.IS_SCREEN_FADED_IN) || Game.IsPaused;
            if (online || transitioning || loading)
                return false;

            int id = Function.Call<int>(Hash.PLAYER_ID);
            bool ready = Function.Call<bool>(Hash.IS_PLAYER_PLAYING, id);
            int ped = Function.Call<int>(Hash.PLAYER_PED_ID);
            bool protagonist = false;
            if (ped != 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, ped))
            {
                int model = Function.Call<int>(Hash.GET_ENTITY_MODEL, ped);
                protagonist = model == Game.GenerateHash("player_zero") ||
                    model == Game.GenerateHash("player_one") || model == Game.GenerateHash("player_two");
                if (model == Game.GenerateHash("player_one"))
                    player = Protagonist.Franklin;
                else if (model == Game.GenerateHash("player_two"))
                    player = Protagonist.Trevor;
            }

            return StoryModeGate.AllowsSession(ready, protagonist, online, transitioning, loading);
        }

        private static bool TryReadClock(out DateTime time)
        {
            time = default(DateTime);
            int year = Function.Call<int>(Hash.GET_CLOCK_YEAR);
            int month = Function.Call<int>(Hash.GET_CLOCK_MONTH) + 1;
            int day = Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH);
            int hour = Function.Call<int>(Hash.GET_CLOCK_HOURS);
            int minute = Function.Call<int>(Hash.GET_CLOCK_MINUTES);
            if (year < 1 || year > 9999 || month < 1 || month > 12 ||
                day < 1 || day > 31 || hour < 0 || hour > 23 || minute < 0 || minute > 59)
                return false;

            time = new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)), hour, minute, 0);
            return true;
        }

        private void Run(Action action)
        {
            if (failed)
                return;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failed = true;
                Suspend();
                Trace.TraceError("BAWSAQ Offline stopped: " + exception.Message);
            }
        }

        private void Suspend()
        {
            screen.Close();
            if (market == null)
                return;
            market.Dispose();
            market = null;
        }
    }
}
